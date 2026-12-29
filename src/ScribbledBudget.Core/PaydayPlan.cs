namespace ScribbledBudget.Core;

/// <summary>How to split one pay: enough for bills, an amount to live on, goals, and the rest to savings.</summary>
public record PaydayPlan(decimal Pay, Frequency Every, decimal Bills, decimal Everyday, decimal Goals)
{
    public decimal Spare => Pay - Bills - Everyday - Goals;

    /// <summary>Null until there is a salary to work from.</summary>
    public static PaydayPlan? For(Book book, DateOnly today)
    {
        var every = book.Settings.PayFrequency;
        var pay = TypicalPay(book, today);
        if (pay <= 0) return null;
        // Spreading yearly and quarterly bills over every pay is the point: the money is there when they land.
        var bills = book.Bills.Sum(b => b.Amount * b.Frequency.PerYear()) / every.PerYear();
        var billed = book.Bills.Select(b => b.CategoryId).ToHashSet();
        var everyday = book.Budgets.Where(b => !billed.Contains(b.CategoryId)).Sum(b => b.MonthlyLimit) * 12 / every.PerYear();
        var goals = book.Goals.Where(g => !g.IsFinished && book.SavedFor(g) < g.Target).Sum(g => g.WeeklyContribution) * 52 / every.PerYear();
        return new(pay, every, Up(bills), Up(everyday), Money.Round(goals));
    }

    /// <summary>The middle of the last few salary payments, so one odd pay doesn't skew the plan.</summary>
    public static decimal TypicalPay(Book book, DateOnly today)
    {
        var pays = book.Transactions.Where(t => t.CategoryId == "salary" && t.Amount > 0 && t.Date <= today && t.Date > today.AddDays(-120))
            .OrderByDescending(t => t.Date).Take(5).Select(t => t.Amount).Order().ToList();
        return pays.Count == 0 ? 0 : pays[(pays.Count - 1) / 2];
    }

    static decimal Up(decimal d) => Math.Ceiling(d);
}

public record MonthTotal(DateOnly Month, decimal Income, decimal Spent) { public decimal Left => Income - Spent; }

public static class History
{
    public static List<MonthTotal> Months(Book book, DateOnly today, int max = 12)
    {
        if (book.Transactions.Count == 0) return [];
        var first = book.Transactions.Min(t => t.Date).MonthStart();
        return Enumerable.Range(0, max).Select(i => today.MonthStart().AddMonths(-i)).Where(m => m >= first).Reverse()
            .Select(m => { var ts = book.Transactions.Between(m, m.AddMonths(1).AddDays(-1)).ToList(); return new MonthTotal(m, ts.Income(), ts.Spent()); }).ToList();
    }

    /// <summary>Average monthly spend per category over full months only, so a part month doesn't drag it down.</summary>
    public static List<(Category Category, decimal Average)> Averages(Book book, DateOnly today)
    {
        var months = Money.FullMonths(book, today, 12);
        if (months.Count == 0) return [];
        return book.Transactions.Where(t => t.Kind == TxKind.Expense && months.Contains(t.Date.MonthStart())).GroupBy(t => t.CategoryId)
            .Select(g => (Categories.Get(g.Key), Money.Round(g.Spent() / months.Count))).Where(x => x.Item2 > 0).OrderByDescending(x => x.Item2).ToList();
    }
}
