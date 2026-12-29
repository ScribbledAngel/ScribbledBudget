namespace ScribbledBudget.Core;

public static class Dates
{
    public static DateOnly MonthStart(this DateOnly d) => new(d.Year, d.Month, 1);
    public static int DaysInMonth(this DateOnly d) => DateTime.DaysInMonth(d.Year, d.Month);

    public static DateOnly Next(this Frequency f, DateOnly from, int anchorDay = 0) => f switch
    {
        Frequency.Weekly => from.AddDays(7),
        Frequency.Fortnightly => from.AddDays(14),
        Frequency.Monthly => AddMonths(from, 1, anchorDay),
        Frequency.Quarterly => AddMonths(from, 3, anchorDay),
        _ => AddMonths(from, 12, anchorDay)
    };

    static DateOnly AddMonths(DateOnly from, int months, int anchorDay)
    {
        var m = from.MonthStart().AddMonths(months);
        return new(m.Year, m.Month, Math.Min(anchorDay > 0 ? anchorDay : from.Day, m.DaysInMonth()));
    }

    public static int PerYear(this Frequency f) => f switch
    {
        Frequency.Weekly => 52, Frequency.Fortnightly => 26, Frequency.Monthly => 12, Frequency.Quarterly => 4, _ => 1
    };

    /// <summary>The Sunday that closed the most recent full week (today, if today is Sunday).</summary>
    public static DateOnly LastSunday(DateOnly today) => today.AddDays(-(int)today.DayOfWeek);
}

/// <summary>The stretch between one payday and the next.</summary>
public record PayCycle(DateOnly Start, DateOnly NextPayday, bool IsAssumed)
{
    public int Days => NextPayday.DayNumber - Start.DayNumber;
    public int DaysLeft(DateOnly today) => Math.Max(1, NextPayday.DayNumber - today.DayNumber);

    public static PayCycle For(Settings s, DateOnly today)
    {
        if (s.Payday is not { } known)
            return new(today.MonthStart(), today.MonthStart().AddMonths(1), true);

        var anchor = known.Day;
        var start = known;
        // A payday in the future: step back to the cycle containing today.
        while (start > today)
            start = s.PayFrequency switch
            {
                Frequency.Weekly => start.AddDays(-7),
                Frequency.Fortnightly => start.AddDays(-14),
                _ => MonthsBack(start, 12 / s.PayFrequency.PerYear(), anchor)
            };
        var next = s.PayFrequency.Next(start, anchor);
        while (next <= today) { start = next; next = s.PayFrequency.Next(start, anchor); }
        return new(start, next, false);
    }

    static DateOnly MonthsBack(DateOnly d, int months, int anchor)
    {
        var m = d.MonthStart().AddMonths(-months);
        return new(m.Year, m.Month, Math.Min(anchor, m.DaysInMonth()));
    }
}
