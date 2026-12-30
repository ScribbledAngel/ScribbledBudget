using ScribbledBudget.Core;

namespace ScribbledBudget.App.Pages;

public class GoalsPage() : BasePage("Goals", isTab: true)
{
    static Book B => App.Ledger.Book;
    public static View Progress(Goal g)
    {
        var saved = B.SavedFor(g);
        var done = saved >= g.Target;
        return Ui.Stack(6, Ui.Split(Ui.Text($"{g.Emoji}  {g.Name}", bold: true), Ui.Text($"{Ui.Nz(saved)} of {Ui.Nz(g.Target)}", 14)),
            Ui.Bar(g.Target <= 0 ? 0 : saved / g.Target, done ? Pal.Good : Pal.Primary),
            Ui.Small(done ? "Fully funded 🎉" : Planning.Finish(B, g, App.Today) is { } f ? $"Ready around {f:MMMM yyyy} at {Ui.Nz(g.WeeklyContribution)} a week" : "Add a weekly amount to see when you'll get there"));
    }

    protected override IEnumerable<View?> Build()
    {
        yield return Ui.Split(Ui.Text("Savings goals", 22, bold: true), Ui.Btn("+ Add", () => Go(new GoalEditPage(null))));
        var open = Book.Goals.Where(g => !g.IsFinished).OrderBy(g => g.Priority).ThenBy(g => g.Name).ToList();
        if (open.Count == 0) yield return Ui.Empty("🏝️", "What are you saving for?", "A new PC, a holiday, a cushion for bad days. Give it a pot and watch it fill.", "Start a goal", () => Go(new GoalEditPage(null)));
        else yield return Ui.Card(Ui.Stack(2, Ui.Small("Set aside so far"), Ui.Text(Ui.Nz(open.Sum(Book.SavedFor)), 28, bold: true), Ui.Small($"Adding {Ui.Nz(open.Sum(g => g.WeeklyContribution))} a week")));
        foreach (var g in open) yield return Ui.Card(Progress(g), () => Go(new GoalPage(g)), g.Name);
        if (open.Count > 0) yield return Ui.Btn("🔮  What if…?", () => Go(new WhatIfPage(null)), true);
        var done = Book.Goals.Where(g => g.IsFinished).ToList();
        if (done.Count > 0) { yield return Ui.Head("Achieved"); yield return Ui.Card(Ui.Stack(2, done.Select(g => (View?)Ui.Row(g.Emoji, g.Name, "Done and dusted", Ui.Nz(g.Target))).ToArray())); }
    }
}

public class GoalPage(Goal g) : BasePage(g.Name)
{
    protected override IEnumerable<View?> Build()
    {
        var saved = Book.SavedFor(g);
        yield return Ui.Card(GoalsPage.Progress(g));
        if (Planning.RecommendedWeekly(Book, g, Today) is { } need && saved < g.Target)
            yield return Ui.Card(Ui.Text(need <= g.WeeklyContribution ? $"✓ On pace for {g.TargetDate:d MMM yyyy}." : $"To make {g.TargetDate:d MMM yyyy}, save {Ui.Nz(need, true)} a week.", 14, need <= g.WeeklyContribution ? Pal.Good : Pal.Ink, true), fill: Pal.Soft);

        var amount = Ui.MoneyInput(g.WeeklyContribution);
        yield return Ui.Field("Amount", amount, "This earmarks money you already have. It doesn't move anything at your bank.");
        yield return Ui.Even(Ui.Btn("Add to pot", () => Try(() => Move(amount, 1))), Ui.Btn("Take out", () => Try(() => Move(amount, -1)), true));
        yield return Ui.Btn("🔮  What if…?", () => Go(new WhatIfPage(g)), true);
        if (saved > 0) yield return Ui.Btn("🎉  I bought it", () => Try(async () =>
        {
            if (!await Sure($"Finish {g.Name}?", $"This releases the {Ui.Nz(saved)} you set aside, because the purchase itself comes out of your account.", "Finish goal")) return;
            Ledger.FinishGoal(g); await Navigation.PopAsync();
        }), true);
        yield return Ui.Btn("Edit goal", () => Go(new GoalEditPage(g)), true);
        var log = Book.Contributions.Where(c => c.GoalId == g.Id).OrderByDescending(c => c.Date).Take(12).ToList();
        if (log.Count > 0) { yield return Ui.Head("History"); yield return Ui.Card(Ui.Stack(8, log.Select(c => (View?)Ui.Split(Ui.Text($"{c.Date:d MMM yyyy}"), Ui.Text((c.Amount > 0 ? "+" : "") + Ui.Nz(c.Amount, true), bold: true))).ToArray())); }
    }

    async Task Move(Entry e, int sign)
    {
        if (!Ui.Read(e, out var v) || v <= 0) { await Say("Amount needed", "Enter an amount above zero."); return; }
        var saved = Book.SavedFor(g);
        if (sign < 0 && v > saved) { await Say("Not that much in there", $"This pot holds {Ui.Nz(saved, true)}."); return; }
        if (sign > 0 && Money.Spendable(Book, Today) is var s && v > s.Available + s.PlannedSaving
            && !await Sure("That's more than you have spare", $"You have {Ui.Nz(s.Available, true)} available. Add it anyway?", "Add anyway")) return;
        Ledger.Contribute(g, v * sign, Today);
        if (saved < g.Target && saved + v * sign >= g.Target) await Say("🎉 You did it!", $"{g.Name} is fully funded.");
    }
}

public class GoalEditPage(Goal? g) : BasePage(g is null ? "New goal" : $"Edit {g.Name}")
{
    protected override bool Live => false;
    protected override IEnumerable<View?> Build()
    {
        (string E, string N)[] icons = [("🛟", "Emergency"), ("🖥️", "Tech"), ("🏝️", "Holiday"), ("🏡", "Home"), ("🚗", "Car"), ("🎉", "Fun"), ("🎁", "Gifts"), ("🌟", "Other")];
        var name = Ui.Input(g?.Name ?? "", "e.g. Gaming PC");
        var icon = Ui.Choose("Icon", icons, i => $"{i.E}  {i.N}", icons.FirstOrDefault(i => i.E == g?.Emoji) is { E: not null } f ? f : icons[^1]);
        var target = Ui.MoneyInput(g?.Target); var weekly = Ui.MoneyInput(g?.WeeklyContribution);
        var hasDate = g?.TargetDate is not null;
        var date = Ui.Day(g?.TargetDate ?? Today.AddMonths(6));
        var dateField = Ui.Field("Target date", date); dateField.IsVisible = hasDate;
        string[] pri = ["High", "Medium", "Low"];
        var priority = Ui.Choose("Priority", pri, p => p, pri[Math.Clamp((g?.Priority ?? 2) - 1, 0, 2)]);
        var places = new List<Account?> { null }; places.AddRange(Book.Accounts.Where(a => !a.IsDebt));
        var held = Ui.Choose("Where it sits", places, a => a?.Name ?? "In my spendable accounts", null);
        held.SelectedIndex = Math.Max(0, places.FindIndex(a => a?.Id == g?.HeldInAccountId));
        yield return Ui.Field("Name", name);
        yield return Ui.Field("Icon", icon);
        yield return Ui.Field("Target", target);
        yield return Ui.Field("Save each week", weekly);
        yield return Ui.Toggle("I have a date in mind", hasDate, v => { hasDate = v; dateField.IsVisible = v; });
        yield return dateField;
        yield return Ui.Field("Priority", priority);
        yield return Ui.Field("Where the money sits", held);
        yield return Ui.Btn("Save", () => Try(async () =>
        {
            if (string.IsNullOrWhiteSpace(name.Text) || !Ui.Read(target, out var t) || t <= 0) { await Say("Almost there", "A goal needs a name and a target above zero."); return; }
            var x = g ?? new Goal();
            (x.Name, x.Emoji, x.Target, x.Priority) = (name.Text.Trim(), icons[Math.Max(0, icon.SelectedIndex)].E, t, priority.SelectedIndex + 1);
            x.TargetDate = hasDate ? date.Value() : null;
            x.HeldInAccountId = places[Math.Max(0, held.SelectedIndex)]?.Id;
            x.WeeklyContribution = Ui.Read(weekly, out var w) && w > 0 ? w : 0;
            if (x.WeeklyContribution == 0 && Planning.RecommendedWeekly(Book, x, Today) is { } r && await Sure("Weekly amount", $"{Ui.Nz(r, true)} a week would get you there on time. Use that?", "Use it")) x.WeeklyContribution = r;
            Ledger.Save(x);
            await Navigation.PopAsync();
        }));
        if (g is not null) yield return Ui.Btn("Delete goal", () => Try(async () => { if (await Sure($"Delete {g.Name}?", "The money goes back to available to spend.", "Delete")) { Ledger.DeleteGoal(g); await Shell.Current.Navigation.PopToRootAsync(); } }), true, Pal.Warn);
    }
}

public class WhatIfPage(Goal? start) : BasePage("What if…?")
{
    protected override bool Live => false;
    protected override IEnumerable<View?> Build()
    {
        var goals = Book.Goals.Where(g => !g.IsFinished).OrderBy(g => g.Priority).ToList();
        if (goals.Count == 0) { yield return Ui.Empty("🔮", "Start a goal first", "Then you can see how small changes shift its finish date."); yield break; }
        var pick = Ui.Choose("Goal", goals, g => $"{g.Emoji}  {g.Name}", start is null ? goals[0] : goals.FirstOrDefault(g => g.Id == start.Id) ?? goals[0]);
        var slider = new Slider(0, 200, 50) { MinimumTrackColor = Pal.Primary, MaximumTrackColor = Pal.Line, ThumbColor = Pal.Primary, MinimumHeightRequest = 48 };
        SemanticProperties.SetDescription(slider, "Extra to save each week");
        var amount = Ui.Text("", 24, bold: true); var result = Ui.Text("", 18, bold: true); var detail = Ui.Small("");
        void Work()
        {
            var g = goals[Math.Max(0, pick.SelectedIndex)];
            var extra = (decimal)Math.Round(slider.Value / 5) * 5;
            amount.Text = $"{Ui.Nz(extra)} a week";
            var left = Math.Max(0, g.Target - Book.SavedFor(g));
            var before = Planning.WeeksToGoal(left, g.WeeklyContribution); var after = Planning.WeeksToGoal(left, g.WeeklyContribution + extra);
            result.Text = left == 0 ? "It's already fully funded 🎉" : after is null ? "Nothing's being saved yet" : before is null ? $"Ready around {Today.AddDays(after.Value * 7):MMMM yyyy}"
                : before == after ? "No change to the finish date" : $"{before - after} week{(before - after == 1 ? "" : "s")} sooner";
            detail.Text = left == 0 ? "" : $"Now: {(before is { } b ? $"{Today.AddDays(b * 7):d MMM yyyy}" : "no finish date")}. With the change: {(after is { } a ? $"{Today.AddDays(a * 7):d MMM yyyy}" : "no finish date")}. That's about {Ui.Nz(extra * 52 / 12)} less to spend each month.";
        }
        pick.SelectedIndexChanged += (_, _) => Work(); slider.ValueChanged += (_, _) => Work(); Work();
        yield return Ui.Field("For", pick);
        yield return Ui.Card(Ui.Stack(8, Ui.Text("If I save an extra…"), amount, slider));
        yield return Ui.Card(Ui.Stack(6, result, detail), fill: Pal.Soft);

        var cut = Ui.MoneyInput(200); var cutResult = Ui.Text("", 15, bold: true);
        void Cut()
        {
            var g = goals[Math.Max(0, pick.SelectedIndex)];
            if (!Ui.Read(cut, out var v) || v <= 0) { cutResult.Text = ""; return; }
            var w = Planning.MonthlyToWeekly(v);
            cutResult.Text = Planning.Finish(Book, g, Today, w) is { } f ? $"That's {Ui.Nz(w)} a week. {g.Name} would be ready around {f:MMMM yyyy}, and it adds up to {Ui.Nz(v * 12)} over a year." : "";
        }
        cut.TextChanged += (_, _) => Cut(); pick.SelectedIndexChanged += (_, _) => Cut(); Cut();
        yield return Ui.Head("If I spend less each month…");
        yield return Ui.Field("Amount per month", cut);
        yield return cutResult;
        yield return Ui.Small("Estimates only. Nothing changes until you edit the goal.");
    }
}

public class PropertyPage() : BasePage("Property")
{
    protected override IEnumerable<View?> Build()
    {
        var months = Money.Property(Book, Today);
        var now = months[^1];
        if (months.All(m => m.Income == 0 && m.Costs == 0))
            yield return Ui.Empty("🏡", "Is your place paying its way?", "Rent, mortgage, rates, house insurance and repairs show up here once they're in your activity. You can include any other transaction too.");
        else
        {
            yield return Ui.Card(Ui.Stack(4, Ui.Small($"{Today:MMMM} so far"), Ui.Text($"{Ui.Nz(now.Net)}", 28, now.Net >= 0 ? Pal.Good : Pal.Ink, true),
                Ui.Text(now.Net >= 0 ? "Positive cash flow this month." : "You're topping it up this month.", 14), Ui.Small($"In {Ui.Nz(now.Income)}, out {Ui.Nz(now.Costs)}")));
            yield return Ui.Card(MonthBars.Create(months.Select(m => new MonthTotal(m.Month, m.Income, m.Costs)).ToList()));
            var from = Today.MonthStart().AddMonths(-5);
            var costs = Book.Transactions.Where(t => t.IsProperty && t.Kind == TxKind.Expense && t.Date >= from && t.Date <= Today).GroupBy(t => t.CategoryId).Select(g => (Categories.Get(g.Key), g.Spent())).OrderByDescending(x => x.Item2).ToList();
            if (costs.Count > 0) { yield return Ui.Head("Costs, last 6 months"); yield return Ui.Card(Ui.Stack(2, costs.Select(x => (View?)Ui.Row(x.Item1.Emoji, x.Item1.Name, null, Ui.Nz(x.Item2))).ToArray())); }
        }

        foreach (var p in Money.Pots(Book, Today))
        {
            yield return Ui.Head($"{p.Account.Name}, a typical week");
            yield return Ui.Card(Ui.Stack(2, Ui.Row("🔑", "Rent", $"Your {p.Account.SharePercent:0.#}% is {Ui.Nz(p.MyRent, true)}", Ui.Nz(p.Rent, true)), Ui.Row("🙋", "You put in", null, Ui.Nz(p.Mine, true)), Ui.Row("👥", "Others put in", null, Ui.Nz(p.Others, true)),
                p.MyLoans > 0 ? Ui.Row("🏠", "Your loan", null, Ui.Nz(-p.MyLoans, true)) : null, p.Loans > p.MyLoans ? Ui.Row("🏘️", p.MyLoans > 0 ? "The other owner's loan" : "Loan payments", null, Ui.Nz(p.MyLoans - p.Loans, true)) : null, p.OtherOut > 0 ? Ui.Row("📤", "Other money out", null, Ui.Nz(-p.OtherOut, true)) : null,
                p.MyLoans > 0 ? Ui.Small($"Your part of the rent covers {Math.Round(p.MyRent / p.MyLoans * 100)}% of your loan. Averaged over the last 4 weeks.") : null));
        }

        yield return Ui.Head("Equity");
        var loans = -Book.Accounts.Where(a => a.Type == AccountType.Mortgage).Sum(Book.MineIn);
        if (Book.Settings.PropertyValue is not { } value)
            yield return Ui.Card(Ui.Text("Add what it's worth to see your equity ›", 14, Pal.Primary, true), () => Go(new EquityPage()), "Add property value");
        else
        {
            var costs = Book.Settings.SellingCosts ?? 0;
            yield return Ui.Card(Ui.Stack(8, Ui.Split(Ui.Text("If you sold today"), Ui.Text(Ui.Nz(value - loans - costs), 22, bold: true)),
                Ui.Small($"Worth about {Ui.Nz(value)}, less {Ui.Nz(loans)} owing and {Ui.Nz(costs)} to sell."), loans == 0 ? Ui.Small("Add your mortgage as an account so it's counted.", Pal.Warn) : null,
                value > 0 ? Ui.Small($"Equity before selling costs: {Math.Round((value - loans) / value * 100)}%") : null), () => Go(new EquityPage()), "Equity");
        }

        foreach (var a in Book.Accounts.Where(a => a.IsDebt))
        {
            yield return Ui.Head(a.Name);
            var owing = -Book.BalanceOf(a);
            if (a.IsShared) yield return Ui.Small($"Shared. Your {a.SharePercent:0.#}% is {Ui.Nz(-Book.MineIn(a))}.");
            if (a.AnnualRate is not { } rate || a.Repayment is not { } pay) { yield return Ui.Card(Ui.Text("Add the interest rate and repayment to see when it'll be gone ›", 14, Pal.Primary, true), () => Go(new AccountPage(a)), a.Name); continue; }
            var plan = Planning.PayOff(owing, rate, pay, a.RepaymentFrequency, Today); var more = Planning.PayOff(owing, rate, pay + 20, a.RepaymentFrequency, Today);
            yield return Ui.Card(Ui.Stack(6, Ui.Split(Ui.Text("Still owing"), Ui.Text(Ui.Nz(owing), 17, bold: true)),
                Ui.Text(plan.PaysOff ? $"Paid off around {plan.Finish:MMMM yyyy}, with {Ui.Nz(plan.TotalInterest)} more interest." : "These repayments don't cover the interest, so the balance won't go down.", 14, plan.PaysOff ? null : Pal.Warn),
                plan.PaysOff && more.PaysOff ? Ui.Small($"An extra $20 every {Ui.Every(a.RepaymentFrequency)} would save about {Ui.Nz(plan.TotalInterest - more.TotalInterest)} in interest.") : null, Ui.Small("Assumes today's rate never changes.")), () => Go(new AccountPage(a)), a.Name);
        }
        if (Book.Goals.All(g => g.Name != "Home maintenance"))
            yield return Ui.Card(Ui.Stack(8, Ui.Text("🛠️  Start a maintenance fund", 16, bold: true), Ui.Small("A little each week means a broken hot water cylinder doesn't wreck your month.", Pal.Ink),
                Ui.Btn("Set it up", () => Go(new GoalEditPage(new Goal { Name = "Home maintenance", Emoji = "🏡", Target = 2000, WeeklyContribution = 20 })), true)));
    }
}

public class EquityPage() : BasePage("Property value")
{
    protected override bool Live => false;
    protected override IEnumerable<View?> Build()
    {
        var value = Ui.MoneyInput(Book.Settings.PropertyValue); var costs = Ui.MoneyInput(Book.Settings.SellingCosts);
        yield return Ui.Field("What's your property worth?", value, "If you have more than one, add them up. For a shared one, count only your part.");
        yield return Ui.Field("Cost to sell", costs, "Your part of agent, legal and marketing costs. Optional.");
        yield return Ui.Btn("Save", () => Try(async () =>
        {
            var s = Book.Settings;
            s.PropertyValue = Ui.Read(value, out var v) && v > 0 ? v : null; s.SellingCosts = Ui.Read(costs, out var c) && c > 0 ? c : null;
            Ledger.Save(s);
            await Navigation.PopAsync();
        }));
    }
}
