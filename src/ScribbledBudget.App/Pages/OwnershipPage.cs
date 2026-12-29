using ScribbledBudget.Core;

namespace ScribbledBudget.App.Pages;

/// <summary>Where you tell the app which names and account numbers are you.</summary>
public class OwnershipPage() : BasePage("My accounts and names")
{
    protected override bool Live => false;
    protected override IEnumerable<View?> Build()
    {
        var s = Book.Settings;
        yield return Ui.Card(Ui.Text("Moving money between your own accounts isn't spending or income. This is how I tell the difference.", 14, Pal.Muted));

        var names = Ui.Input(s.MyNames, "e.g. A B Smith, Alex Smith");
        yield return Ui.Field("Names you pay yourself under", names, "Separate with commas. Spaces and titles don't matter.");
        yield return Ui.Btn("Save names", () => Try(async () => { s.MyNames = names.Text?.Trim() ?? ""; await Apply(); }));

        var unknown = new Ownership(Book).Unknown(Book);
        yield return Ui.Head("Are these yours?");
        if (unknown.Count == 0) yield return Ui.Card(Ui.Text("No unidentified account numbers. 👍", 14, Pal.Muted));
        foreach (var u in unknown)
        {
            var flow = string.Join(", ", new[] { u.Out > 0 ? $"{Ui.Nz(u.Out)} out" : "", u.In > 0 ? $"{Ui.Nz(u.In)} in" : "" }.Where(x => x != ""));
            yield return Ui.Card(Ui.Stack(8, Ui.Text(u.Number.ToString(), 16, bold: true), Ui.Small($"{u.Count} payment{(u.Count == 1 ? "" : "s")}, {flow}. Last on {u.Last:d MMM yyyy}."),
                Ui.Even(Ui.Btn("Mine", () => Try(async () => { s.MyNumbers.Add(u.Number.ToString()); await Apply(); })),
                    Ui.Btn("Someone else's", () => Try(async () => { s.OthersNumbers.Add(u.Number.ToString()); await Apply(); }), true))));
        }

        if (s.MyNumbers.Count + s.OthersNumbers.Count > 0 || Book.Accounts.Any(a => a.Number != ""))
        {
            yield return Ui.Head("Already identified");
            yield return Ui.Card(Ui.Stack(2,
                [.. Book.Accounts.Where(a => a.Number != "").Select(a => (View?)Ui.Row(AccountsPage.Emoji(a.Type), a.Name, a.Number)),
                 .. s.MyNumbers.Select(n => (View?)Known(n, "Mine, not tracked here", s.MyNumbers)), .. s.OthersNumbers.Select(n => (View?)Known(n, "Someone else's", s.OthersNumbers))]));
        }
    }

    View Known(string n, string what, List<string> list) => Ui.Split(Ui.Row("🪪", n, what), Ui.Btn("Undo", () => Try(async () => { list.Remove(n); await Apply(); }), true));

    async Task Apply()
    {
        var before = Book.Transactions.Count(t => t.Kind == TxKind.Transfer);
        Ledger.SaveAndResort(Book.Settings);
        var moved = Book.Transactions.Count(t => t.Kind == TxKind.Transfer) - before;
        Render();
        if (moved != 0) await Say("Sorted again", moved > 0 ? $"{moved} more transaction{(moved == 1 ? "" : "s")} recognised as your own transfers." : $"{-moved} transaction{(moved == -1 ? "" : "s")} no longer treated as transfers.");
    }
}
