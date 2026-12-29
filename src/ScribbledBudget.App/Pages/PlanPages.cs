using ScribbledBudget.Core;

namespace ScribbledBudget.App.Pages;

public class PaydayPage() : BasePage("Payday plan")
{
    protected override IEnumerable<View?> Build()
    {
        if (PaydayPlan.For(Book, Today) is not { } p)
        {
            yield return Ui.Empty("💸", "No pay to plan yet", "Once your salary shows up in your activity, I'll suggest how to split it the moment it lands.");
            yield break;
        }
        yield return Ui.Card(Ui.Stack(4, Ui.Small($"Your usual pay, every {Ui.Every(p.Every)}"), Ui.Text(Ui.Nz(p.Pay), 30, bold: true), Ui.Small("Move it on payday and what's left in your spending account is yours to enjoy.", Pal.Ink)));
        yield return Ui.Card(Ui.Stack(2,
            Ui.Row("📮", "To your bills account", Book.Bills.Count == 0 ? "Add your bills to fill this in" : "Yearly and quarterly bills spread evenly", Ui.Nz(p.Bills), tap: () => Go(new BillsPage())),
            Ui.Row("💳", "To your spending account", Book.Budgets.Count == 0 ? "Set some budgets to fill this in" : "Groceries, fuel, fun: your budgets", Ui.Nz(p.Everyday), tap: () => Try(() => Shell.Current.GoToAsync("//budget"))),
            Ui.Row("🎯", "To your goals", "What you've promised your savings pots", Ui.Nz(p.Goals), tap: () => Try(() => Shell.Current.GoToAsync("//goals"))),
            Ui.Row("🐷", p.Spare >= 0 ? "Everything else to savings" : "Short each pay", p.Spare >= 0 ? "Move it straight away, before it disappears" : "Trim a budget or slow a goal", Ui.Nz(p.Spare), p.Spare >= 0 ? Pal.Good : Pal.Warn)));
        if (Book.Bills.Count == 0 || Book.Budgets.Count == 0) yield return Ui.Small("This gets accurate once your bills and budgets are in.");
        yield return Ui.Small("I never move money. This is a list to follow in your bank's app.");
    }
}

public class HistoryPage() : BasePage("Month by month")
{
    protected override IEnumerable<View?> Build()
    {
        var months = History.Months(Book, Today);
        if (months.Count == 0) { yield return Ui.Empty("🗓️", "No history yet", "Import a statement to see how your months compare."); yield break; }
        foreach (var i in Analysis.Insights(Book, Today).Where(i => i.Emoji == "🔦")) yield return InsightsPage.Show(i, () => Go(new ImportPage()));
        yield return Ui.Card(MonthBars.Create(months.TakeLast(6).ToList()));
        yield return Ui.Head("Every month");
        yield return Ui.Card(Ui.Stack(2, months.AsEnumerable().Reverse().Select(m => (View?)Ui.Row("🗓️", $"{m.Month:MMMM yyyy}", $"In {Ui.Nz(m.Income)}, out {Ui.Nz(m.Spent)}", Ui.Nz(m.Left), m.Left >= 0 ? Pal.Good : Pal.Warn)).ToArray()));
        var averages = History.Averages(Book, Today);
        if (averages.Count > 0)
        {
            yield return Ui.Head("A typical month");
            yield return Ui.Card(Ui.Stack(2, averages.Select(x => (View?)Ui.Row(x.Category.Emoji, x.Category.Name, null, Ui.Nz(x.Average))).ToArray()));
            yield return Ui.Small("Averages use full months only. Your own transfers are left out.");
        }
    }
}
