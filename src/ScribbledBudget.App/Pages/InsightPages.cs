using ScribbledBudget.Core;

namespace ScribbledBudget.App.Pages;

public class InsightsPage() : BasePage("Insights", isTab: true)
{
    public static View Show(Insight i, Action? tap = null) => Ui.Card(Ui.Row(i.Emoji, i.Title, i.Body), tap, i.Title);

    protected override IEnumerable<View?> Build()
    {
        yield return Ui.Text("Insights", 22, bold: true);
        if (Book.Transactions.Count == 0) { yield return Ui.Empty("🔎", "Nothing to look at yet", "Import a statement and I'll start spotting patterns.", "Import", () => Go(new ImportPage())); yield break; }

        var r = Analysis.Review(Book, Today);
        var done = Habits.ReviewDone(Book, Today);
        var streak = Habits.Streak(Book, Today);
        var week = Ui.Card(Ui.Stack(4, Ui.Text(done ? "✓ Weekly review done" : "Your weekly review is ready", 18, Pal.HeroText, true), Ui.Text($"{r.From:d MMM} to {r.To:d MMM} · {Ui.Nz(r.Spent)} spent", 14, Pal.HeroText),
            Ui.Text(streak > 0 ? $"🔥 {streak}-week streak · Open ›" : "Takes a minute · Open ›", 13, Pal.Butter)), () => Go(new ReviewPage()), "Weekly review");
        week.Background = Pal.Hero;
        yield return week;

        yield return Ui.Head("Worth knowing");
        var insights = Analysis.Insights(Book, Today);
        if (insights.Count == 0) yield return Ui.Card(Ui.Text("Nothing unusual. That's a good thing.", 14, Pal.Muted));
        foreach (var i in insights) yield return Show(i, i.Emoji switch { "🧩" => () => Go(new ActivityPage(true)), "🪪" => () => Go(new OwnershipPage()), "🔦" => () => Go(new ImportPage()), _ => (Action?)null });

        var spend = Book.Transactions.Between(Today.MonthStart(), Today).Where(t => t.Kind == TxKind.Expense).GroupBy(t => Categories.Get(t.CategoryId).Group)
            .Select(g => (g.Key, Amount: g.Spent())).Where(x => x.Amount > 0).OrderByDescending(x => x.Amount).ToList();
        if (spend.Count > 0)
        {
            yield return Ui.Head($"Where {Today:MMMM} went");
            yield return Ui.Card(Ui.Stack(12, spend.Select(x => (View?)Ui.Stack(4, Ui.Split(Ui.Text(x.Key == BudgetGroup.Other ? "Unsorted" : x.Key.ToString(), 14), Ui.Text(Ui.Nz(x.Amount), 14, bold: true)), Ui.Bar(x.Amount / spend[0].Amount, Pal.Primary, 8))).ToArray()));
        }

        yield return Ui.Head("Habits");
        yield return Ui.Even(Ui.Card(Ui.Stack(2, Ui.Text($"🔥 {streak}", 24, bold: true), Ui.Small("week streak"))), Ui.Card(Ui.Stack(2, Ui.Text($"🧘 {Habits.NoSpendDays(Book, Today)}", 24, bold: true), Ui.Small("no-spend days this month"))));
        if (Habits.MonthlyChallenge(Book, Today) is { } c)
            yield return Ui.Card(Ui.Stack(8, Ui.Text($"{Today:MMMM} challenge", 16, bold: true), Ui.Small($"Keep {c.Category.Name.ToLowerInvariant()} under {Ui.Nz(c.Target)}, a touch below your usual.", Pal.Ink), Ui.Bar(c.Target <= 0 ? 1 : c.Spent / c.Target, c.Winning ? Pal.Primary : Pal.Warn),
                Ui.Small(c.Winning ? $"{Ui.Nz(c.Target - c.Spent)} to go. You've got this." : "Not this time. There's always next month.")));
        yield return Ui.Head("Achievements");
        yield return Ui.Card(Ui.Stack(12, Habits.Achievements(Book, Today).Select(a => (View?)Ui.Stack(4, Ui.Row(a.Emoji, a.Name, a.About, a.Earned ? "✓" : $"{Math.Floor(a.Progress * 100)}%", a.Earned ? Pal.Good : Pal.Muted), a.Earned ? null : Ui.Bar(a.Progress, Pal.Primary, 6))).ToArray()));
        yield return Ui.Small("Insights are worked out on this phone. They're pointers, not financial advice.");
    }
}

public class ReviewPage() : BasePage("Weekly review")
{
    protected override IEnumerable<View?> Build()
    {
        var r = Analysis.Review(Book, Today);
        yield return Ui.Text($"{r.From:d MMMM} to {r.To:d MMMM}", 20, bold: true);
        yield return Ui.Even(Ui.Card(Ui.Stack(2, Ui.Small("Earned"), Ui.Text(Ui.Nz(r.Earned), 22, bold: true))), Ui.Card(Ui.Stack(2, Ui.Small("Spent"), Ui.Text(Ui.Nz(r.Spent), 22, bold: true))));
        if (r.HasData && r.UsualEveryday > 0)
            yield return Ui.Card(Ui.Stack(2, Ui.Text(Math.Abs(r.Everyday - r.UsualEveryday) < r.UsualEveryday * 0.05m ? "Everyday spending was about usual." : $"Everyday spending was {Ui.Nz(Math.Abs(r.Everyday - r.UsualEveryday))} {(r.Everyday > r.UsualEveryday ? "more" : "less")} than usual."), Ui.Small($"{Ui.Nz(r.Everyday)} this week, leaving out bills and loan repayments.")));
        if (r.Top.Count > 0) { yield return Ui.Head("Where it went"); yield return Ui.Card(Ui.Stack(2, r.Top.Select(x => (View?)Ui.Row(x.Category.Emoji, x.Category.Name, null, Ui.Nz(x.Amount, true))).ToArray())); }
        if (r.Unusual.Count > 0) { yield return Ui.Head("Out of the ordinary"); yield return Ui.Card(Ui.Stack(2, r.Unusual.Select(t => (View?)Ui.Row("🔎", t.Payee, $"{t.Date:d MMM}", Ui.Nz(-t.Amount, true))).ToArray())); }
        if (r.PutAside != 0) yield return Ui.Card(Ui.Text(r.PutAside > 0 ? $"🌱  You put {Ui.Nz(r.PutAside)} towards goals." : $"You took {Ui.Nz(-r.PutAside)} out of goals."));
        if (r.Upcoming.Count > 0) { yield return Ui.Head("Coming up"); yield return Ui.Card(Ui.Stack(2, r.Upcoming.Select(d => (View?)Ui.Row(Categories.Get(d.Bill.CategoryId).Emoji, d.Bill.Name, Ui.When(d.Due), Ui.Nz(d.Amount, true))).ToArray())); }
        yield return Ui.Head("One suggestion");
        yield return Ui.Card(Ui.Text(r.Suggestion), fill: Pal.Soft);
        if (Habits.ReviewDone(Book, Today)) yield return Ui.Text("✓ Reviewed. See you next week.", 15, Pal.Good, true, TextAlignment.Center);
        else yield return Ui.Btn("Done reviewing", () => Try(async () =>
        {
            Ledger.CompleteReview(Today);
            var n = Habits.Streak(Book, Today);
            await Say(n == 4 ? "🔥 Four in a row!" : "Nice one", n == 1 ? "That's week one of your streak." : $"That's {n} weeks in a row.");
        }));
    }
}
