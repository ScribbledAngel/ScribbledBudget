using ScribbledBudget.Core;

namespace ScribbledBudget.App.Pages;

public class BudgetPage() : BasePage("Budget", isTab: true)
{
    public static View LineCard(BudgetLine l, Action tap)
    {
        var (word, color) = l.Pace switch
        {
            Pace.Over => ("Over budget", Pal.Warn), Pace.Tight => ("Running a bit fast", Pal.Warn), Pace.Under => ("Plenty of room", Pal.Good), _ => ("On track", Pal.Good)
        };
        var detail = l.Pace == Pace.Over ? $"{Ui.Nz(-l.Remaining)} over. Other categories may have room to cover it."
            : l.Remaining == 0 ? "All paid for this month."
            : l.IsBilled ? l.Projected > l.Spent ? $"{Ui.Nz(l.Projected - l.Spent)} more in bills due this month." : $"No more bills this month. {Ui.Nz(l.Remaining)} left over."
            : l.DaysLeft == 0 ? $"{Ui.Nz(l.Remaining)} left on the last day."
            : $"{Ui.Nz(l.Remaining)} left for {l.DaysLeft} day{(l.DaysLeft == 1 ? "" : "s")}, about {Ui.Nz(l.SafePerDay)} a day.";
        return Ui.Card(Ui.Stack(8, Ui.Split(Ui.Text($"{l.Category.Emoji}  {l.Category.Name}", bold: true), Ui.Text($"{Ui.Nz(l.Spent)} of {Ui.Nz(l.Limit)}", 14)),
            Ui.Bar(l.Limit == 0 ? 1 : l.Spent / l.Limit, l.Pace is Pace.Over or Pace.Tight ? Pal.Warn : Pal.Primary),
            Ui.Text(word, 13, color, true), Ui.Small(detail)), tap, $"{l.Category.Name}, {word}. {detail}");
    }

    protected override IEnumerable<View?> Build()
    {
        var m = Money.Month(Book, Today);
        yield return Ui.Split(Ui.Text($"{Today:MMMM} budget", 22, bold: true), Ui.Btn("+ Add", () => Go(new BudgetEditPage(null))));
        var ideas = Categories.All.Where(c => c.Kind == TxKind.Expense && !Categories.IsUnsorted(c.Id) && Book.Budgets.All(b => b.CategoryId != c.Id))
            .Select(c => (c, typical: Money.Typical(Book, c.Id, Today))).Where(x => x.typical >= 10).OrderByDescending(x => x.typical).ToList();
        if (m.Lines.Count == 0)
            yield return Ui.Empty("🎨", "A budget that bends", "Set limits for what matters. If you spend less in one place, you'll see what that frees up elsewhere.", ideas.Count > 0 ? null : "Set my first budget", () => Go(new BudgetEditPage(null)));
        else
        {
            yield return Ui.Card(Ui.Stack(8, Ui.Split(Ui.Text(Ui.Nz(m.Planned - m.Spent), 28, bold: true), Ui.Small($"left of {Ui.Nz(m.Planned)}")), Ui.Bar(m.Planned == 0 ? 0 : m.Spent / m.Planned, m.Spent > m.Planned ? Pal.Warn : Pal.Primary),
                Ui.Small(m.Ahead >= 0 ? $"On course to finish {Ui.Nz(m.Ahead)} under." : $"On course to finish {Ui.Nz(-m.Ahead)} over.")));
            if (m.Flex >= 10 && Today.Day >= 5)
                yield return Ui.Card(Ui.Stack(4, Ui.Text($"🤸  {Ui.Nz(m.Flex)} of flexibility", 16, bold: true), Ui.Small($"Mostly from {string.Join(" and ", m.Lines.OrderByDescending(l => l.Flex).Take(2).Where(l => l.Flex > 0).Select(l => l.Category.Name.ToLowerInvariant()))}. Use it for something fun, or boost a goal.", Pal.Ink)), fill: Pal.Soft);
        }
        if (ideas.Count > 0)
            yield return Ui.Card(Ui.Stack(8, Ui.Text("Based on what you usually spend", 16, bold: true), Ui.Small(string.Join(", ", ideas.Take(5).Select(x => $"{x.c.Name} {Ui.Nz(RoundUp(x.typical))}"))),
                Ui.Btn($"Add {ideas.Count} suggested budget{(ideas.Count == 1 ? "" : "s")}", () => Try(() => Ledger.Save(ideas.Select(x => (IEntity)new Budget { CategoryId = x.c.Id, MonthlyLimit = RoundUp(x.typical) }).ToArray())), true)));
        foreach (var g in m.Lines.GroupBy(l => l.Category.Group))
        {
            yield return Ui.Split(Ui.Head(g.Key.ToString()), Ui.Small($"{Ui.Nz(g.Sum(l => l.Spent))} of {Ui.Nz(g.Sum(l => l.Limit))}"));
            foreach (var l in g) yield return LineCard(l, () => Go(new BudgetEditPage(l.Category)));
        }
        var weekly = Book.Goals.Where(g => !g.IsFinished).Sum(g => g.WeeklyContribution);
        if (weekly > 0) { yield return Ui.Head("Savings"); yield return Ui.Card(Ui.Split(Ui.Text("🎯  Planned for goals"), Ui.Text($"{Ui.Nz(weekly)} a week", bold: true)), () => Try(() => Shell.Current.GoToAsync("//goals")), "Goals"); }
    }
    static decimal RoundUp(decimal d) => Math.Ceiling(d / 10) * 10;
}

public class BudgetEditPage(Category? c) : BasePage(c?.Name ?? "New budget")
{
    protected override bool Live => false;
    protected override IEnumerable<View?> Build()
    {
        var existing = c is null ? null : Book.Budgets.FirstOrDefault(b => b.CategoryId == c.Id);
        var cats = c is not null ? [c] : Categories.All.Where(x => x.Kind == TxKind.Expense && !Categories.IsUnsorted(x.Id) && Book.Budgets.All(b => b.CategoryId != x.Id)).ToList();
        var pick = Ui.Choose("Category", cats, x => $"{x.Emoji}  {x.Name}", c);
        var limit = Ui.MoneyInput(existing?.MonthlyLimit);
        var hint = Ui.Small("");
        void Hint()
        {
            if (pick.SelectedIndex < 0) return;
            var t = Money.Typical(Book, cats[pick.SelectedIndex].Id, Today);
            hint.Text = t > 0 ? $"You usually spend about {Ui.Nz(t)} a month." : "There isn't enough history yet to say what's usual.";
        }
        pick.SelectedIndexChanged += (_, _) => Hint(); Hint();
        if (c is null) yield return Ui.Field("Category", pick);
        yield return Ui.Field("Monthly limit", limit);
        yield return hint;
        yield return Ui.Btn("Save", () => Try(async () =>
        {
            if (pick.SelectedIndex < 0 || !Ui.Read(limit, out var v) || v <= 0) { await Say("Almost there", "Choose a category and a limit above zero."); return; }
            var b = existing ?? new Budget { CategoryId = cats[pick.SelectedIndex].Id };
            b.MonthlyLimit = v; Ledger.Save(b);
            await Navigation.PopAsync();
        }));
        if (existing is not null) yield return Ui.Btn("Remove budget", () => Try(async () => { Ledger.Delete(existing); await Navigation.PopAsync(); }), true, Pal.Warn);
    }
}

public class BillsPage() : BasePage("Bills")
{
    protected override IEnumerable<View?> Build()
    {
        var found = Analysis.SuggestBills(Book, Today);
        if (Book.Bills.Count == 0 && found.Count == 0)
            yield return Ui.Empty("📮", "No bills yet", "Add regular payments so their money is spoken for before you spend it.");
        if (Book.Bills.Count > 0)
        {
            var yearly = Book.Bills.Sum(b => b.Amount * b.Frequency.PerYear());
            yield return Ui.Card(Ui.Stack(2, Ui.Text($"{Ui.Nz(yearly / 12)} a month", 24, bold: true), Ui.Small("What your bills average out to")));
            foreach (var b in Book.Bills.OrderBy(b => b.NextDue))
                yield return Ui.Card(Ui.Split(Ui.Row(Categories.Get(b.CategoryId).Emoji, b.Name, $"{(b.NextDue < Today ? "Overdue, " : "")}{Ui.When(b.NextDue)} · every {Ui.Every(b.Frequency)}", Ui.Nz(b.Amount, true), b.NextDue < Today ? Pal.Warn : null, () => Go(new BillPage(b))),
                    Ui.Btn("Paid", () => Try(() => Ledger.PayBill(b, Today)), true)));
            yield return Ui.Small("Imported payments mark their bill as paid automatically.");
        }
        if (found.Count > 0)
        {
            yield return Ui.Head("These look regular");
            yield return Ui.Card(Ui.Stack(2, found.Select(r => (View?)Ui.Split(Ui.Row(Categories.Get(r.CategoryId).Emoji, r.Payee, $"every {Ui.Every(r.Frequency)}", Ui.Nz(r.Amount, true)),
                Ui.Btn("Add", () => Try(() => Ledger.Save(new Bill { Name = r.Payee, MatchText = Analysis.PayeeKey(r.Payee), Amount = r.Amount, Frequency = r.Frequency, NextDue = r.NextDue, AnchorDay = r.NextDue.Day, CategoryId = r.CategoryId, AccountId = r.AccountId })), true))).ToArray()));
        }
        yield return Ui.Btn("Add a bill", () => Go(new BillPage(null)));
    }
}

public class BillPage(Bill? b) : BasePage(b?.Name ?? "New bill")
{
    protected override bool Live => false;
    protected override IEnumerable<View?> Build()
    {
        var name = Ui.Input(b?.Name ?? "", "e.g. Power");
        var amount = Ui.MoneyInput(b?.Amount);
        var freqs = Enum.GetValues<Frequency>();
        var freq = Ui.Choose("How often", freqs, f => $"Every {Ui.Every(f)}", b?.Frequency ?? Frequency.Monthly);
        var due = Ui.Day(b?.NextDue ?? Today.AddDays(7));
        var cats = Categories.All.Where(c => c.Kind == TxKind.Expense && !Categories.IsUnsorted(c.Id)).ToList();
        var cat = Ui.Choose("Category", cats, c => $"{c.Emoji}  {c.Name}", b is null ? null : cats.FirstOrDefault(c => c.Id == b.CategoryId));
        var accounts = Book.Accounts.Where(a => a.IsCash).ToList();
        var acc = Ui.Choose("Paid from", accounts, a => a.Name, accounts.FirstOrDefault(a => a.Id == b?.AccountId) ?? accounts.FirstOrDefault());
        var match = Ui.Input(b?.MatchText ?? "", "Name on your statement");
        yield return Ui.Field("Name", name);
        yield return Ui.Field("Amount", amount);
        yield return Ui.Field("How often", freq);
        yield return Ui.Field("Next due", due);
        yield return Ui.Field("Category", cat);
        yield return Ui.Field("Paid from", acc);
        yield return Ui.Field("Appears on statements as", match, "Optional. Helps match the payment when you import.");
        yield return Ui.Btn("Save", () => Try(async () =>
        {
            if (string.IsNullOrWhiteSpace(name.Text) || !Ui.Read(amount, out var v) || v <= 0 || cat.SelectedIndex < 0) { await Say("Almost there", "A bill needs a name, an amount and a category."); return; }
            var x = b ?? new Bill();
            var next = due.Value();
            if (next != x.NextDue) x.AnchorDay = next.Day;
            (x.Name, x.Amount, x.Frequency, x.NextDue, x.CategoryId, x.MatchText) = (name.Text.Trim(), v, freqs[freq.SelectedIndex], next, cats[cat.SelectedIndex].Id, match.Text?.Trim() ?? "");
            x.AccountId = acc.SelectedIndex < 0 ? null : accounts[acc.SelectedIndex].Id;
            Ledger.Save(x);
            await Navigation.PopAsync();
        }));
        if (b is not null) yield return Ui.Btn("Delete bill", () => Try(async () => { if (await Sure($"Delete {b.Name}?", "Past payments stay in your activity.", "Delete")) { Ledger.Delete(b); await Navigation.PopAsync(); } }), true, Pal.Warn);
    }
}
