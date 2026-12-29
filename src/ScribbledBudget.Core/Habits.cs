namespace ScribbledBudget.Core;

public record Achievement(string Emoji, string Name, string About, decimal Progress) { public bool Earned => Progress >= 1; }
public record Challenge(Category Category, decimal Target, decimal Spent) { public bool Winning => Spent <= Target; }

public static class Habits
{
    /// <summary>Weeks in a row with a completed review. This week's still being open doesn't break it.</summary>
    public static int Streak(Book book, DateOnly today)
    {
        var done = book.Reviews.Select(r => r.WeekEnding).ToHashSet();
        var week = Dates.LastSunday(today);
        if (!done.Contains(week)) week = week.AddDays(-7);
        var n = 0;
        for (; done.Contains(week); week = week.AddDays(-7)) n++;
        return n;
    }

    public static bool ReviewDone(Book book, DateOnly today) => book.Reviews.Any(r => r.WeekEnding == Dates.LastSunday(today));

    /// <summary>
    /// Days this month without fun or personal spending. Bills and groceries don't count against you,
    /// and days after the newest transaction aren't counted, because there's no data to say.
    /// </summary>
    public static int NoSpendDays(Book book, DateOnly today)
    {
        var start = today.MonthStart();
        if (book.Transactions.Count == 0) return 0;
        var first = book.Transactions.Min(t => t.Date);
        var last = book.Transactions.Max(t => t.Date);
        if (last > today) last = today;
        if (first > start) start = first;
        var spendy = book.Transactions.Where(t => t.Kind == TxKind.Expense && t.Amount < 0
            && Categories.Get(t.CategoryId).Group is BudgetGroup.Lifestyle or BudgetGroup.Personal or BudgetGroup.Other
            && !book.Bills.Any(b => Analysis.Matches(b, t.Payee))).Select(t => t.Date).ToHashSet();
        return Enumerable.Range(0, Math.Max(0, last.DayNumber - start.DayNumber + 1)).Count(i => !spendy.Contains(start.AddDays(i)));
    }

    /// <summary>A gentle monthly challenge: spend 10% less than usual on your biggest lifestyle category.</summary>
    public static Challenge? MonthlyChallenge(Book book, DateOnly today)
    {
        var pick = Categories.All.Where(c => c.Group == BudgetGroup.Lifestyle).Select(c => (c, typical: Money.Typical(book, c.Id, today)))
            .Where(x => x.typical >= 40).OrderByDescending(x => x.typical).FirstOrDefault();
        if (pick.c is null) return null;
        var spent = book.Transactions.Between(today.MonthStart(), today).Where(t => t.CategoryId == pick.c.Id).Spent();
        return new(pick.c, Math.Floor(pick.typical * 0.9m / 5) * 5, spent);
    }

    public static List<Achievement> Achievements(Book book, DateOnly today)
    {
        var saved = book.Contributions.Where(c => c.Amount > 0).Sum(c => c.Amount);
        var months = Enumerable.Range(0, 3).Count(i =>
        {
            var m = today.MonthStart().AddMonths(-i);
            return book.Contributions.Where(c => c.Date >= m && c.Date < m.AddMonths(1)).Sum(c => c.Amount) > 0;
        });
        var best = LongestStreak(book);
        var goal = book.Goals.Count == 0 ? 0 : book.Goals.Max(g => g.IsFinished ? 1 : g.Target <= 0 ? 0 : book.SavedFor(g) / g.Target);
        static decimal P(decimal x, decimal of) => Math.Clamp(x / of, 0, 1);
        return
        [
            new("👋", "Getting started", "Add your first transactions", book.Transactions.Count > 0 ? 1 : 0),
            new("🏆", "First $1,000", "Set aside $1,000 across your goals", P(saved, 1000)),
            new("🔥", "Four-week streak", "Four weekly reviews in a row", P(best, 4)),
            new("🌱", "Growing savings", "Save something three months running", P(months, 3)),
            new("🎯", "Goal achieved", "Fill a savings pot", Math.Clamp(goal, 0, 1)),
            new("🧘", "Quiet week", "Seven no-spend days in a month", P(NoSpendDays(book, today), 7)),
        ];
    }

    static int LongestStreak(Book book)
    {
        int best = 0, run = 0;
        DateOnly? prev = null;
        foreach (var w in book.Reviews.Select(r => r.WeekEnding).Distinct().Order())
        {
            run = prev?.AddDays(7) == w ? run + 1 : 1;
            best = Math.Max(best, run);
            prev = w;
        }
        return best;
    }
}
