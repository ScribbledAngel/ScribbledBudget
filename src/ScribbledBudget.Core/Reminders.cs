namespace ScribbledBudget.Core;

public record Reminder(int Id, string Title, string Body);

/// <summary>What is worth a notification this morning. Usually nothing.</summary>
public static class Reminders
{
    /// <param name="discreet">Leave out names and amounts, for people who lock the app.</param>
    public static List<Reminder> For(Book book, DateOnly today, bool discreet)
    {
        var list = new List<Reminder>();
        // Tomorrow's bills give time to move money; anything due today or missed yesterday gets one more nudge.
        var due = book.Bills.Where(b => b.NextDue >= today.AddDays(-1) && b.NextDue <= today.AddDays(1)).OrderBy(b => b.NextDue).ToList();
        if (due.Count > 0)
        {
            var when = due.All(b => b.NextDue == today.AddDays(1)) ? "due tomorrow" : due.All(b => b.NextDue == today) ? "due today" : "due about now";
            var title = due.Count == 1 ? $"{(discreet ? "A bill is" : due[0].Name + " is")} {when}" : $"{due.Count} bills are {when}";
            var available = Money.Spendable(book, today).Available;
            var body = discreet ? "Open ScribbledBudget for the details."
                : (due.Count == 1 ? Analysis.Nz(due[0].Amount, true) : $"{string.Join(", ", due.Select(b => b.Name))}: {Analysis.Nz(due.Sum(b => b.Amount), true)}")
                  + (available >= 0 ? ". It's already set aside in your figures." : ". Money's tight, so check there's enough in the account.");
            list.Add(new(1, title, body));
        }
        if (today.DayOfWeek == DayOfWeek.Sunday && book.Transactions.Count > 0 && !Habits.ReviewDone(book, today))
        {
            var streak = Habits.Streak(book, today);
            list.Add(new(2, "Your weekly review is ready", streak > 0 ? $"A minute keeps your {streak}-week streak going." : "A minute is all it takes."));
        }
        return list;
    }
}
