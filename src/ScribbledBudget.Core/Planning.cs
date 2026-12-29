namespace ScribbledBudget.Core;

public record LoanPlan(bool PaysOff, int Payments, decimal TotalInterest, DateOnly? Finish);

public static class Planning
{
    /// <summary>Weeks to reach a goal, or null when nothing is being saved towards it.</summary>
    public static int? WeeksToGoal(decimal remaining, decimal weekly) =>
        remaining <= 0 ? 0 : weekly <= 0 || remaining / weekly > 5200 ? null : (int)Math.Ceiling(remaining / weekly);

    public static DateOnly? Finish(Book book, Goal g, DateOnly today, decimal extraPerWeek = 0) =>
        WeeksToGoal(g.Target - book.SavedFor(g), g.WeeklyContribution + extraPerWeek) is { } w ? today.AddDays(w * 7) : null;

    /// <summary>Weekly amount needed to hit the target date, or null when there isn't a future date.</summary>
    public static decimal? RecommendedWeekly(Book book, Goal g, DateOnly today)
    {
        if (g.TargetDate is not { } by || by <= today) return null;
        var remaining = Math.Max(0, g.Target - book.SavedFor(g));
        var weeks = Math.Max(1, (by.DayNumber - today.DayNumber) / 7);
        return Math.Ceiling(remaining / weeks * 100) / 100;
    }

    public static decimal MonthlyToWeekly(decimal monthly) => Money.Round(monthly * 12 / 52);

    /// <summary>Pays a loan down period by period at a constant rate.</summary>
    public static LoanPlan PayOff(decimal owing, decimal annualRatePercent, decimal payment, Frequency frequency, DateOnly from)
    {
        var rate = annualRatePercent / 100 / frequency.PerYear();
        if (owing <= 0) return new(true, 0, 0, from);
        if (payment <= owing * rate) return new(false, 0, 0, null);
        decimal interest = 0;
        var date = from;
        for (var n = 1; n <= 52 * 100; n++)
        {
            var i = Money.Round(owing * rate);
            interest += i;
            owing += i - payment;
            date = frequency.Next(date, from.Day);
            if (owing <= 0) return new(true, n, interest, date);
        }
        return new(false, 0, 0, null);
    }
}
