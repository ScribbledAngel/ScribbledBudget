using System.Text.RegularExpressions;

namespace ScribbledBudget.Core;

public enum Tone { Good, Info, Heads_up }
public record Insight(string Emoji, string Title, string Body, Tone Tone);
public record Recurring(string Payee, decimal Amount, decimal PreviousAmount, Frequency Frequency, DateOnly Last, DateOnly NextDue, string CategoryId, Guid AccountId)
{
    public decimal PerYear => Amount * Frequency.PerYear();
}
/// <param name="Everyday">Spending without bills and loan repayments, which land in some weeks and not others.</param>
public record WeekReview(DateOnly From, DateOnly To, decimal Earned, decimal Spent, decimal Everyday, decimal UsualEveryday, IReadOnlyList<(Category Category, decimal Amount)> Top,
    IReadOnlyList<Transaction> Unusual, decimal PutAside, IReadOnlyList<DueBill> Upcoming, string Suggestion, bool HasData);

public static partial class Analysis
{
    [GeneratedRegex(@"[\d#*/\\.:-]+")] private static partial Regex Noise();
    [GeneratedRegex(@"\s+")] private static partial Regex Spaces();

    [GeneratedRegex(@"^\s*((\(REVERSAL\)|PENDING |PMT TO|DIRECT DEBIT -|POS|D/C FROM|D/D TO|A/P TO|DC-|AP-|DD-)\s*)+", RegexOptions.IgnoreCase)] private static partial Regex BankPrefix();

    [GeneratedRegex(@"^\s*(POS\s+)?PENDING\s", RegexOptions.IgnoreCase)] private static partial Regex PendingMark();
    public static bool IsPending(string payee) => PendingMark().IsMatch(payee);

    /// <summary>Drops the bank's own shorthand from the front of a payee.</summary>
    public static string Tidy(string payee) { var s = BankPrefix().Replace(payee, "").Trim(); return s == "" ? payee : s; }

    /// <summary>A payee name with card numbers, dates and references removed, for grouping.</summary>
    public static string PayeeKey(string payee) => Spaces().Replace(Noise().Replace(Tidy(payee), " "), " ").Trim().ToUpperInvariant();

    static decimal Median(IEnumerable<decimal> xs)
    {
        var s = xs.Order().ToList();
        return s.Count == 0 ? 0 : s.Count % 2 == 1 ? s[s.Count / 2] : (s[s.Count / 2 - 1] + s[s.Count / 2]) / 2;
    }

    static readonly (Frequency F, int Days, int Slack)[] Rhythms =
        [(Frequency.Weekly, 7, 1), (Frequency.Fortnightly, 14, 2), (Frequency.Monthly, 30, 4), (Frequency.Quarterly, 91, 8), (Frequency.Yearly, 365, 12)];

    /// <summary>Shopping that can look regular by coincidence but is a choice each time, not a commitment.</summary>
    static bool IsHabit(string categoryId) => categoryId is Categories.Groceries or "petrol" || Categories.Get(categoryId).Group == BudgetGroup.Lifestyle;

    /// <summary>Payments that arrive at a steady rhythm for a steady amount, and are still current.</summary>
    public static List<Recurring> FindRecurring(Book book, DateOnly today)
    {
        var found = new List<Recurring>();
        foreach (var g in book.Transactions.Where(t => t.Kind == TxKind.Expense && t.Amount < 0 && !IsHabit(t.CategoryId)).GroupBy(t => (PayeeKey(t.Payee), t.AccountId)))
        {
            var ts = g.OrderBy(t => t.Date).ToList();
            if (ts.Count < 3 || g.Key.Item1 == "") continue;
            var gaps = ts.Zip(ts.Skip(1), (a, b) => b.Date.DayNumber - a.Date.DayNumber).ToList();
            var rhythm = Rhythms.FirstOrDefault(r => gaps.All(x => Math.Abs(x - r.Days) <= r.Slack));
            if (rhythm.Days == 0) continue;
            var median = Median(ts.Select(t => -t.Amount));
            if (ts.Any(t => Math.Abs(-t.Amount - median) > median * 0.35m)) continue;
            var last = ts[^1];
            var next = rhythm.F.Next(last.Date);
            if (next.AddDays(rhythm.Slack + 7) < today) continue; // looks cancelled
            found.Add(new(last.Payee, -last.Amount, -ts[^2].Amount, rhythm.F, last.Date, next, last.CategoryId, last.AccountId));
        }
        return found.OrderByDescending(r => r.PerYear).ToList();
    }

    /// <summary>Recurring payments that aren't already set up as bills.</summary>
    public static List<Recurring> SuggestBills(Book book, DateOnly today) => FindRecurring(book, today)
        .Where(r => !book.Bills.Any(b => Matches(b, r.Payee))).ToList();

    public static bool Matches(Bill b, string text) => Classifier.ContainsWord(PayeeKey(text), PayeeKey(b.MatchText == "" ? b.Name : b.MatchText));

    /// <summary>Spending far above what is normal for that payee, or for the category when the payee is new.</summary>
    public static List<Transaction> Unusual(Book book, DateOnly from, DateOnly to)
    {
        var history = book.Transactions.Where(t => t.Kind == TxKind.Expense && t.Amount < 0 && t.Date < from && t.Date >= from.AddDays(-180)).ToList();
        var byPayee = history.ToLookup(t => PayeeKey(t.Payee));
        var byCategory = history.ToLookup(t => t.CategoryId);
        return book.Transactions.Between(from, to).Where(t => t.Kind == TxKind.Expense && -t.Amount >= 50).Where(t =>
        {
            var peers = byPayee[PayeeKey(t.Payee)].ToList();
            if (peers.Count < 3) peers = byCategory[t.CategoryId].ToList();
            return peers.Count >= 5 && -t.Amount > 2.5m * Median(peers.Select(p => -p.Amount));
        }).OrderBy(t => t.Amount).ToList();
    }

    public static List<Insight> Insights(Book book, DateOnly today)
    {
        var list = new List<Insight>();
        if (book.Transactions.Count == 0) return list;
        var s = Money.Spendable(book, today);
        var month = Money.Month(book, today);

        if (s.Available < 0)
            list.Add(new("🫧", "Money's a bit tight before payday", $"Bills and savings plans come to {Nz(-s.Available)} more than your cash. Pausing a goal contribution is the easiest lever.", Tone.Heads_up));

        var own = new Ownership(book);
        foreach (var b in own.BlindSpots(book, today).Take(2))
            list.Insert(0, new("🔦", $"I can't see what {b.Name} has spent", $"{Nz(b.Moved)} went into it {(b.SeenUntil is { } d ? $"since its statements stop on {d:d MMM yyyy}" : "in the last year, and it has no statements here")}. Until you import them, your spending looks lower than it is.", Tone.Heads_up));
        var numbers = own.Unknown(book);
        if (numbers.Count > 0)
            list.Add(new("🪪", numbers.Count == 1 ? "Is this account yours?" : $"Are any of these {numbers.Count} accounts yours?", "Tell me once and I'll know whether it's a transfer or a payment.", Tone.Info));

        var unsorted = book.Transactions.Count(t => Categories.IsUnsorted(t.CategoryId) && t.Date >= today.AddDays(-60));
        if (unsorted > 0)
            list.Add(new("🧩", unsorted == 1 ? "1 transaction needs a home" : $"{unsorted} transactions need a home", "Sorting them makes everything here more accurate.", Tone.Info));

        // Compare with the same number of days in earlier months, so an early-month figure isn't judged against a whole month.
        var past = Money.FullMonths(book, today);
        if (past.Count >= 2)
        {
            var now = book.Transactions.Between(today.MonthStart(), today).ToList();
            var drift = Categories.All.Where(c => c.Kind == TxKind.Expense && !Categories.IsUnsorted(c.Id) && !book.Bills.Any(b => b.CategoryId == c.Id)).Select(c =>
            {
                var usual = past.Average(m => book.Transactions.Between(m, new(m.Year, m.Month, Math.Min(today.Day, m.DaysInMonth()))).Where(t => t.CategoryId == c.Id).Spent());
                return (c, usual, diff: now.Where(t => t.CategoryId == c.Id).Spent() - usual);
            }).Where(x => x.usual > 0 && Math.Abs(x.diff) >= 30 && Math.Abs(x.diff) > x.usual * 0.25m).OrderByDescending(x => Math.Abs(x.diff)).Take(3);
            foreach (var (c, _, diff) in drift)
                list.Add(diff > 0
                    ? new(c.Emoji, $"{c.Name} is up {Nz(diff)}", "That's compared with your usual spend by this point in the month.", Tone.Heads_up)
                    : new(c.Emoji, $"{c.Name} is down {Nz(-diff)}", "Nice. That's below your usual spend by this point in the month.", Tone.Good));
        }

        foreach (var t in Unusual(book, today.AddDays(-14), today).Take(2))
            list.Add(new("🔎", $"{Nz(-t.Amount)} at {t.Payee}", $"Larger than usual, on {t.Date:d MMM}. Worth a glance if you don't recognise it.", Tone.Info));

        var recurring = FindRecurring(book, today);
        foreach (var r in recurring.Where(r => r.Last >= today.AddDays(-35) && r.PreviousAmount > 0 && r.Amount > r.PreviousAmount * 1.05m && r.Amount - r.PreviousAmount >= 1).Take(2))
            list.Add(r.CategoryId == "utilities"
                ? new("💡", $"{r.Payee} was higher this time", $"{Nz(r.Amount, true)}, up from {Nz(r.PreviousAmount, true)}. Has your usage changed?", Tone.Info)
                : new("📈", $"{r.Payee} went up", $"From {Nz(r.PreviousAmount, true)} to {Nz(r.Amount, true)}, about {Nz((r.Amount - r.PreviousAmount) * r.Frequency.PerYear())} more a year.", Tone.Heads_up));

        var subs = recurring.Where(r => r.CategoryId == Categories.Subscriptions).ToList();
        if (subs.Count > 0)
            list.Add(new("🔁", $"{subs.Count} subscription{(subs.Count == 1 ? "" : "s")}: {Nz(subs.Sum(r => r.PerYear))} a year", string.Join(", ", subs.Select(r => r.Payee)) + ". Still using them all?", Tone.Info));

        var goal = book.Goals.Where(g => !g.IsFinished && book.SavedFor(g) < g.Target).OrderBy(g => g.Priority).FirstOrDefault();
        if (goal is not null && month.Ahead >= 20 && s.AfterNeeds >= month.Ahead && today.Day >= 10)
            list.Add(new(goal.Emoji, $"You're heading for {Nz(month.Ahead)} under budget", $"{goal.Name} could use it, or keep it for something fun.", Tone.Good));
        return list;
    }

    public static WeekReview Review(Book book, DateOnly today)
    {
        var to = Dates.LastSunday(today);
        var from = to.AddDays(-6);
        var week = book.Transactions.Between(from, to).ToList();
        var spent = week.Spent();
        var billed = book.Bills.Select(b => b.CategoryId).ToHashSet();
        var first = book.Transactions.Count == 0 ? today : book.Transactions.Min(t => t.Date);
        var earlier = Enumerable.Range(1, 8).Select(i => from.AddDays(-7 * i)).Where(d => d >= first)
            .Select(d => Everyday(book.Transactions.Between(d, d.AddDays(6)))).ToList();
        var usual = Money.Round(Median(earlier));
        decimal Everyday(IEnumerable<Transaction> ts) => ts.Where(t => t.CategoryId != Categories.Mortgage && !billed.Contains(t.CategoryId)).Spent();
        var top = week.Where(t => t.Kind == TxKind.Expense).GroupBy(t => t.CategoryId).Select(g => (Categories.Get(g.Key), g.Spent()))
            .Where(x => x.Item2 > 0).OrderByDescending(x => x.Item2).Take(4).ToList();

        var month = Money.Month(book, today);
        var worst = month.Lines.Where(l => l.Pace is Pace.Over or Pace.Tight).OrderByDescending(l => l.Projected - l.Limit).FirstOrDefault();
        var suggestion = week.Count == 0 ? "No transactions for this week yet. Import your latest statement for a proper review."
            : worst is { Pace: Pace.Over } ? $"{worst.Category.Name} is over its budget by {Nz(-worst.Remaining)}. " + (month.Flex >= -worst.Remaining
                ? $"You have {Nz(month.Flex)} of slack in other categories that could cover it." : "If that keeps happening, the limit may simply be too low.")
            : worst is not null ? $"Keep {worst.Category.Name.ToLowerInvariant()} to about {Nz(worst.SafePerDay)} a day and you'll finish the month on budget."
            : month.Lines.Count == 0 ? "Set a budget for one or two categories to see how you're tracking."
            : "Everything's on track. Keep doing what you're doing.";

        return new(from, to, week.Income(), spent, Everyday(week), usual, top, Unusual(book, from, to),
            book.Contributions.Where(c => c.Date >= from && c.Date <= to).Sum(c => c.Amount),
            Money.DueBefore(book, today.AddDays(8)), suggestion, week.Count > 0);
    }

    static readonly System.Globalization.CultureInfo NzCulture = System.Globalization.CultureInfo.GetCultureInfo("en-NZ");
    public static string Nz(decimal d, bool cents = false) => (d < 0 ? "−$" : "$") + Math.Abs(d).ToString(cents ? "N2" : "N0", NzCulture);
}
