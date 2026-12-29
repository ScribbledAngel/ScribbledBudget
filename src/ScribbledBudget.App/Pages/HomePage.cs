using ScribbledBudget.Core;

namespace ScribbledBudget.App.Pages;

public class HomePage() : BasePage("Home", isTab: true)
{
    protected override IEnumerable<View?> Build()
    {
        var hour = DateTime.Now.Hour;
        yield return Ui.Split(Ui.Text(hour < 12 ? "Good morning ☀️" : hour < 18 ? "Good afternoon 🌤️" : "Good evening 🌙", 22, bold: true),
            Ui.Tap(Ui.Text("⚙️", 22), () => Go(new SettingsPage()), "Settings"));

        if (Book.Accounts.Count == 0)
        {
            yield return Ui.Empty("🌱", "Let's see what you've got", "Add your accounts and their balances. Everything stays encrypted on this phone.", "Add an account", () => Go(new AccountPage(null)));
            yield return Ui.Btn("Look around with sample data", () => Try(() => Ledger.Replace(SampleData.Create(Today))), quiet: true);
            yield return Ui.Btn("Restore a backup", () => Go(new SettingsPage()), quiet: true);
            yield break;
        }
        if (Book.Settings.IsSample)
            yield return Ui.Card(Ui.Split(Ui.Small("You're looking at sample data.", Pal.Ink), Ui.Text("Start mine", 14, Pal.Primary, true)), () => Try(ClearSample), "Clear sample data and start your own", Pal.Soft);

        var s = Money.Spendable(Book, Today);
        var month = Money.Month(Book, Today);

        // 1. How much can I spend?
        var days = s.Cycle.DaysLeft(Today);
        var hero = Ui.Card(Ui.Stack(4,
            Ui.Text(s.Available < 0 ? "SHORT BY" : "AVAILABLE TO SPEND", 13, Pal.HeroMuted, true),
            Ui.Text(Ui.Nz(Math.Abs(s.Available), true), 42, Pal.HeroText, true),
            Ui.Text(s.Available < 0 ? "Bills and savings are more than your cash right now."
                : s.EverydayNeeds > 0 && s.AfterNeeds > 0 ? $"About {Ui.Nz(s.AfterNeeds)} for fun once groceries and fuel are covered."
                : s.EverydayNeeds > 0 ? $"You'll likely need all of it: groceries and fuel usually take about {Ui.Nz(s.EverydayNeeds)}."
                : $"About {Ui.Nz(s.Available / days)} a day.", 14, Pal.HeroText),
            Ui.Text($"{(s.Cycle.IsAssumed ? "Until the end of the month" : days == 1 ? "Payday is tomorrow" : $"{days} days until payday")} · See how it adds up ›", 13, Pal.Butter)),
            () => Go(new BreakdownPage()), "Available to spend. Opens the breakdown.");
        hero.Background = Pal.Hero; hero.Padding = 20;
        yield return hero;
        if (s.Cycle.IsAssumed)
            yield return Ui.Card(Ui.Text("📅  Add your payday for a more accurate figure ›", 14, Pal.Primary, true), () => Go(new SettingsPage()), "Add your payday", Pal.Soft);

        // 2. How much do I have? 3. Am I on track?
        var cash = Book.Accounts.Where(a => a.IsCash).Sum(Book.BalanceOf);
        // Don't claim to be on track when a month of spending could be hiding in an account without statements.
        var blind = new Ownership(Book).BlindSpots(Book, Today).Count > 0;
        yield return Ui.Even(
            Ui.Card(Ui.Stack(2, Ui.Small("Total cash"), Ui.Text(Ui.Nz(cash), 22, bold: true), Ui.Small($"{Book.Accounts.Count} account{(Book.Accounts.Count == 1 ? "" : "s")} ›")), () => Go(new AccountsPage()), "Total cash. Opens accounts."),
            Ui.Card(month.Lines.Count == 0
                ? Ui.Stack(2, Ui.Small("On track?"), Ui.Text("Set a budget", 18, Pal.Primary, true), Ui.Small("Takes a minute ›"))
                : Ui.Stack(2, Ui.Small("On track?"), Ui.Text(blind ? "? Partly" : month.Ahead >= 0 ? "✓ Yes" : "! Not quite", 22, blind || month.Ahead < 0 ? Pal.Warn : Pal.Good, true),
                    Ui.Small(blind ? "A statement is missing" : $"Heading {Ui.Nz(Math.Abs(month.Ahead))} {(month.Ahead >= 0 ? "under" : "over")}")), () => Go(new HealthPage()), "Budget health"));
        yield return Ui.Card(Ui.Stack(10,
            Ui.Split(Ui.Text($"{Today:MMMM}", 16, bold: true), Ui.Small($"day {Today.Day} of {Today.DaysInMonth()}")),
            Ui.Split(Ui.Text("Income"), Ui.Text(Ui.Nz(month.Income), 16, bold: true)),
            Ui.Split(Ui.Text("Expenses"), Ui.Text(month.Planned > 0 ? $"{Ui.Nz(month.Spent)} of {Ui.Nz(month.Planned)}" : Ui.Nz(month.Spent), 16, bold: true)),
            month.Planned > 0 ? Ui.Bar(month.Spent / month.Planned, month.Spent > month.Planned ? Pal.Warn : Pal.Primary) : null));

        yield return Ui.Even(Ui.Btn("+ Add", () => Go(new AddPage())), Ui.Btn("Import", () => Go(new ImportPage()), true), Ui.Btn("Property", () => Go(new PropertyPage()), true));

        yield return Ui.Even(Ui.Btn("💸  Payday plan", () => Go(new PaydayPage()), true), Ui.Btn("🗓️  History", () => Go(new HistoryPage()), true));

        yield return Ui.Split(Ui.Head("Next 14 days"), Ui.Tap(Ui.Text("All bills ›", 14, Pal.Primary, true), () => Go(new BillsPage()), "All bills"));
        var due = Money.DueBefore(Book, Today.AddDays(15));
        var suggested = Analysis.SuggestBills(Book, Today).Count;
        if (due.Count == 0)
            yield return Ui.Card(Ui.Text(Book.Bills.Count > 0 ? "Nothing due. Enjoy it. 🎉" : suggested > 0 ? $"I spotted {suggested} regular payment{(suggested == 1 ? "" : "s")} you could add as bills ›" : "Add your bills so they're never a surprise ›", 14, Pal.Muted), () => Go(new BillsPage()), "Bills");
        else
            yield return Ui.Card(Ui.Stack(2, due.Take(5).Select(d => (View?)Ui.Row(Categories.Get(d.Bill.CategoryId).Emoji, d.Bill.Name, d.Due < Today ? $"Overdue since {d.Due:d MMM}" : Ui.When(d.Due), Ui.Nz(d.Amount, true), d.Due < Today ? Pal.Warn : null)).ToArray()), () => Go(new BillsPage()), "Upcoming bills");

        var goals = Book.Goals.Where(g => !g.IsFinished).OrderBy(g => g.Priority).Take(3).ToList();
        if (goals.Count > 0)
        {
            yield return Ui.Head("Goals");
            yield return Ui.Card(Ui.Stack(14, goals.Select(g => (View?)GoalsPage.Progress(g)).ToArray()), () => Try(() => Shell.Current.GoToAsync("//goals")), "Goals");
        }
        if (Analysis.Insights(Book, Today).FirstOrDefault() is { } i)
        {
            yield return Ui.Head("Worth knowing");
            yield return InsightsPage.Show(i, () => Try(() => Shell.Current.GoToAsync("//insights")));
        }
    }

    async Task ClearSample()
    {
        if (await Sure("Start your own budget?", "This clears the sample data and any changes you made to it.", "Clear it")) Ledger.Replace(new Book());
    }
}

public class BreakdownPage() : BasePage("How it adds up")
{
    protected override IEnumerable<View?> Build()
    {
        var s = Money.Spendable(Book, Today);
        View Line(string label, decimal v, string sub) => Ui.Split(Ui.Stack(1, Ui.Text(label, bold: true), Ui.Small(sub)), Ui.Text(Ui.Nz(v, true), 16, bold: true));
        View Rule() => new BoxView { Color = Pal.Line, HeightRequest = 1 };
        yield return Ui.Card(Ui.Stack(14,
            Line("Cash", s.Cash, "In accounts marked as spendable"),
            Line("Bills", -s.Bills, $"{s.DueBills.Count} due before {s.Cycle.NextPayday:d MMM}"),
            Line("Set aside", -s.SetAside, "Already in your savings goals"),
            Line("Planned saving", -s.PlannedSaving, "Goal contributions still to make this pay cycle"),
            Rule(), Line("Available to spend", s.Available, s.Cycle.IsAssumed ? "Until the end of the month" : $"Until payday on {s.Cycle.NextPayday:d MMM}")));
        if (s.EverydayNeeds > 0)
            yield return Ui.Card(Ui.Stack(14, Line("Everyday needs", -s.EverydayNeeds, "Estimate from your grocery, fuel and similar budgets"), Rule(), Line("Left for fun", s.AfterNeeds, "What's truly optional")));
        if (s.DueBills.Count > 0)
        {
            yield return Ui.Head("Bills counted");
            yield return Ui.Card(Ui.Stack(2, s.DueBills.Select(d => (View?)Ui.Row(Categories.Get(d.Bill.CategoryId).Emoji, d.Bill.Name, Ui.When(d.Due), Ui.Nz(d.Amount, true))).ToArray()));
        }
        yield return Ui.Small("Home loans and investments are never counted as cash.");
    }
}

public class HealthPage() : BasePage("Financial health")
{
    protected override IEnumerable<View?> Build()
    {
        var m = Money.Month(Book, Today);
        if (m.Lines.Count == 0) { yield return Ui.Empty("🎯", "No budgets yet", "Set a few limits and I'll tell you whether you're ahead or behind.", "Set budgets", () => Try(async () => { await Navigation.PopAsync(); await Shell.Current.GoToAsync("//budget"); })); yield break; }
        yield return Ui.Card(Ui.Stack(8, Ui.Text(m.Ahead >= 0 ? $"You're heading for {Ui.Nz(m.Ahead)} under budget." : $"You're heading for {Ui.Nz(-m.Ahead)} over budget.", 20, m.Ahead >= 0 ? Pal.Good : Pal.Warn, true),
            Ui.Small($"Budgeted {Ui.Nz(m.Planned)}. Spent {Ui.Nz(m.Spent)} so far, and about {Ui.Nz(m.Projected)} expected by month end.")));
        var cash = Book.Accounts.Where(a => a.IsCash).Sum(Book.BalanceOf);
        var months = Money.FullMonths(Book, Today);
        if (months.Count > 0)
        {
            var typical = months.Average(x => Book.Transactions.Between(x, x.AddMonths(1).AddDays(-1)).Spent());
            if (typical > 0) yield return Ui.Card(Ui.Stack(4, Ui.Text($"Your cash would last about {cash / typical:0.0} months", 17, bold: true), Ui.Small($"At your usual {Ui.Nz(typical)} a month. Three months is a common target for an emergency fund.")));
        }
        var watch = m.Lines.Where(l => l.Pace is Pace.Tight or Pace.Over).ToList();
        if (watch.Count > 0) { yield return Ui.Head("Worth watching"); foreach (var l in watch) yield return BudgetPage.LineCard(l, () => Go(new BudgetEditPage(l.Category))); }
    }
}
