namespace ScribbledBudget.Core;

public record DueBill(Bill Bill, DateOnly Due, decimal Amount);

/// <summary>The available-to-spend figure and every number that went into it.</summary>
public record Spendable(decimal Cash, decimal Bills, decimal SetAside, decimal PlannedSaving, decimal EverydayNeeds, PayCycle Cycle, IReadOnlyList<DueBill> DueBills)
{
    public decimal Available => Cash - Bills - SetAside - PlannedSaving;
    /// <summary>What's left once the rest of the grocery and fuel style budgets are also covered.</summary>
    public decimal AfterNeeds => Available - EverydayNeeds;
}

public enum Pace { Under, OnTrack, Tight, Over }

public record BudgetLine(Category Category, decimal Limit, decimal Spent, decimal Projected, int DaysLeft, decimal DailyAverage, decimal Typical, bool IsBilled = false)
{
    public decimal Remaining => Limit - Spent;
    /// <summary>
    /// Likely to be left over at month end, so free for something else. Billed categories offer none:
    /// a light month for a fortnightly bill is followed by a heavy one.
    /// </summary>
    public decimal Flex => IsBilled ? 0 : Math.Max(0, Limit - Projected);
    public decimal SafePerDay => Math.Max(0, Remaining) / Math.Max(1, DaysLeft);
    public Pace Pace => Spent > Limit ? Pace.Over : Projected > Limit * 1.02m ? Pace.Tight : Projected < Limit * 0.9m ? Pace.Under : Pace.OnTrack;
}

public record MonthSummary(decimal Income, decimal Spent, decimal Planned, decimal Projected, IReadOnlyList<BudgetLine> Lines)
{
    /// <summary>Positive means on course to finish under budget.</summary>
    public decimal Ahead => Planned - Projected;
    public decimal Flex => Lines.Sum(l => l.Flex);
}

public record PropertyMonth(DateOnly Month, decimal Income, decimal Costs) { public decimal Net => Income - Costs; }

/// <summary>A typical week in a shared account: who puts money in, and where it goes.</summary>
public record Pot(Account Account, decimal Rent, decimal Mine, decimal Others, decimal Loans, decimal OtherOut, decimal MyLoans)
{
    /// <summary>Your part of the rent, by how much of the property you own.</summary>
    public decimal MyRent => Money.Round(Rent * (Account.SharePercent ?? 100) / 100);
}

public static class Money
{
    public static List<Pot> Pots(Book book, DateOnly today, int weeks = 4)
    {
        var own = new Ownership(book);
        // A loan payment is yours when it lands in a loan you track. A co-owner's loan isn't in the book.
        var landed = book.Transactions.Join(book.Accounts.Where(a => a.IsDebt), t => t.AccountId, a => a.Id, (t, a) => (t.Id, Part: (a.SharePercent ?? 100) / 100)).ToDictionary(x => x.Id, x => x.Part);
        return book.Accounts.Where(a => a.IsShared && a.IsCash).Select(a =>
        {
            var ts = book.Transactions.Where(t => t.AccountId == a.Id).Between(today.AddDays(-7 * weeks), today.AddDays(-1)).ToList(); // today may not be complete yet
            decimal Week(Func<Transaction, bool> f) => Round(ts.Where(f).Sum(t => t.Amount) / weeks);
            bool Mine(Transaction t) => t.Amount > 0 && t.CategoryId != Categories.Rent && own.IsWithMyself(t);
            return new Pot(a, Week(t => t.Amount > 0 && t.CategoryId == Categories.Rent), Week(Mine), Week(t => t.Amount > 0 && t.CategoryId != Categories.Rent && !Mine(t)),
                -Week(t => t.Amount < 0 && t.CategoryId == Categories.Mortgage), -Week(t => t.Amount < 0 && t.CategoryId != Categories.Mortgage),
                -Round(ts.Where(t => t.Amount < 0 && t.TransferPairId is { } p && landed.ContainsKey(p)).Sum(t => t.Amount * landed[t.TransferPairId!.Value]) / weeks));
        }).Where(p => p.Rent + p.Mine + p.Others + p.Loans + p.OtherOut > 0).ToList();
    }

    public static decimal Round(decimal d) => Math.Round(d, 2, MidpointRounding.AwayFromZero);

    /// <summary>Spending as a positive number. Refunds reduce it.</summary>
    public static decimal Spent(this IEnumerable<Transaction> ts) => -ts.Where(t => t.Kind == TxKind.Expense).Sum(t => t.Amount);
    public static decimal Income(this IEnumerable<Transaction> ts) => ts.Where(t => t.Kind == TxKind.Income).Sum(t => t.Amount);
    public static IEnumerable<Transaction> Between(this IEnumerable<Transaction> ts, DateOnly from, DateOnly to) => ts.Where(t => t.Date >= from && t.Date <= to);

    public static IReadOnlyList<DueBill> DueBefore(Book book, DateOnly endExclusive)
    {
        var due = new List<DueBill>();
        foreach (var b in book.Bills)
            // Overdue bills are still owed, so they start from NextDue even when that is in the past.
            for (var d = b.NextDue; d < endExclusive; d = b.Frequency.Next(d, b.AnchorDay))
                due.Add(new(b, d, b.Amount));
        return due.OrderBy(d => d.Due).ToList();
    }

    public static Spendable Spendable(Book book, DateOnly today)
    {
        var cycle = PayCycle.For(book.Settings, today);
        var spendable = book.Accounts.Where(a => a.IncludeInSpendable && a.IsCash).ToList();
        var ids = spendable.Select(a => a.Id).ToHashSet();
        var bills = DueBefore(book, cycle.NextPayday)
            .Where(d => d.Bill.AccountId is not { } acc || ids.Contains(acc)).ToList();

        decimal setAside = 0, planned = 0;
        foreach (var g in book.Goals.Where(g => !g.IsFinished))
        {
            var saved = book.SavedFor(g);
            if (g.HeldInAccountId is not { } held || ids.Contains(held)) setAside += Math.Max(0, saved);
            var inCycle = book.Contributions.Where(c => c.GoalId == g.Id && c.Date >= cycle.Start && c.Amount > 0).Sum(c => c.Amount);
            var want = Math.Min(Round(g.WeeklyContribution * cycle.Days / 7m) - inCycle, g.Target - saved);
            planned += Math.Max(0, want);
        }

        var month = Month(book, today);
        var billed = book.Bills.Select(b => b.CategoryId).ToHashSet();
        var needs = month.Lines
            .Where(l => l.Category.Group is BudgetGroup.Essentials or BudgetGroup.Transport && !billed.Contains(l.Category.Id))
            .Sum(l => Math.Min(l.Limit / today.DaysInMonth() * cycle.DaysLeft(today), l.Limit));

        return new(spendable.Sum(book.MineIn), bills.Sum(b => b.Amount), setAside, planned, Round(needs), cycle, bills);
    }

    /// <summary>Average monthly spend in a category over up to three full months that have any data.</summary>
    public static decimal Typical(Book book, string categoryId, DateOnly today)
    {
        var months = FullMonths(book, today);
        return months.Count == 0 ? 0 : Round(months.Average(m =>
            book.Transactions.Between(m, m.AddMonths(1).AddDays(-1)).Where(t => t.CategoryId == categoryId).Spent()));
    }

    public static List<DateOnly> FullMonths(Book book, DateOnly today, int max = 3)
    {
        if (book.Transactions.Count == 0) return [];
        var first = book.Transactions.Min(t => t.Date);
        return Enumerable.Range(1, max).Select(i => today.MonthStart().AddMonths(-i)).Where(m => first <= m.AddDays(6)).ToList();
    }

    public static MonthSummary Month(Book book, DateOnly today)
    {
        var start = today.MonthStart();
        var end = start.AddMonths(1);
        var month = book.Transactions.Between(start, today).ToList();
        var due = DueBefore(book, end);
        var lines = book.Budgets.Select(b => Line(book, b, month, due, today))
            .OrderBy(l => l.Category.Group).ThenByDescending(l => l.Limit).ToList();

        // Spending in categories without a budget still counts against the month.
        var budgeted = lines.Select(l => l.Category.Id).ToHashSet();
        var loose = month.Where(t => !budgeted.Contains(t.CategoryId)).Spent()
            + due.Where(d => !budgeted.Contains(d.Bill.CategoryId)).Sum(d => d.Amount);
        return new(month.Income(), month.Spent(), lines.Sum(l => l.Limit), lines.Sum(l => l.Projected) + loose, lines);
    }

    static BudgetLine Line(Book book, Budget b, List<Transaction> month, IReadOnlyList<DueBill> due, DateOnly today)
    {
        var spent = month.Where(t => t.CategoryId == b.CategoryId).Spent();
        int days = today.DaysInMonth(), left = days - today.Day;
        var average = spent / today.Day;
        var typical = Typical(book, b.CategoryId, today);
        decimal projected;
        var billed = book.Bills.Any(x => x.CategoryId == b.CategoryId);
        if (billed)
            // Billed categories arrive in lumps, so a daily average would mislead.
            projected = spent + due.Where(d => d.Bill.CategoryId == b.CategoryId).Sum(d => d.Amount);
        else
        {
            // Early in the month a few days say little; lean on past months, or the budget, until there is evidence.
            var usual = (typical > 0 ? typical : b.MonthlyLimit) / days;
            var weight = (decimal)today.Day / days;
            projected = spent + left * (weight * average + (1 - weight) * usual);
        }
        return new(Categories.Get(b.CategoryId), b.MonthlyLimit, spent, Round(projected), left, Round(average), typical, billed);
    }

    public static List<PropertyMonth> Property(Book book, DateOnly today, int months = 6) =>
        Enumerable.Range(0, months).Select(i => today.MonthStart().AddMonths(i - months + 1)).Select(m =>
        {
            var ts = book.Transactions.Where(t => t.IsProperty).Between(m, m.AddMonths(1).AddDays(-1)).ToList();
            return new PropertyMonth(m, ts.Income(), ts.Spent());
        }).ToList();
}
