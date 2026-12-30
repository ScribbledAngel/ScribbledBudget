using ScribbledBudget.Core;

namespace ScribbledBudget.App.Pages;

/// <summary>Every transaction, newest first. Uses a virtualised list because there can be thousands.</summary>
public class ActivityPage : ContentPage
{
    internal class DayGroup(string name, IEnumerable<Transaction> items) : List<Transaction>(items) { public string Name => name; }

    readonly CollectionView _list = new() { IsGrouped = true, SelectionMode = SelectionMode.None };
    readonly SearchBar _search = new() { Placeholder = "Search" };
    readonly Picker _filter = new() { Title = "Show", MinimumHeightRequest = 46 };
    List<Account> _accounts = [];
    bool _filling;

    public ActivityPage(bool unsorted = false)
    {
        Title = "Activity";
        SafeAreaEdges = new SafeAreaEdges(SafeAreaRegions.All);
        Shell.SetNavBarIsVisible(this, unsorted);
        Shell.SetTabBarIsVisible(this, !unsorted);
        _unsortedFirst = unsorted;
        _search.TextChanged += (_, _) => Fill();
        _filter.SelectedIndexChanged += (_, _) => { if (!_filling) Fill(); };
        _list.ItemTemplate = new DataTemplate(() =>
        {
            var holder = new ContentView { Padding = new(16, 2) };
            holder.BindingContextChanged += (_, _) =>
            {
                if (holder.BindingContext is not Transaction t) return;
                var c = Categories.Get(t.CategoryId);
                var account = App.Ledger.Book.Accounts.FirstOrDefault(a => a.Id == t.AccountId)?.Name;
                holder.Content = Ui.Row(c.Emoji, Analysis.Tidy(t.Payee), $"{c.Name} · {account}", (t.Amount > 0 ? "+" : "") + Ui.Nz(t.Amount, true),
                    t.Kind == TxKind.Income ? Pal.Good : t.Kind == TxKind.Transfer ? Pal.Muted : Pal.Ink, async () => await Navigation.PushAsync(new TransactionPage(t)));
            };
            return holder;
        });
        _list.GroupHeaderTemplate = new DataTemplate(() =>
        {
            var l = new Label { FontSize = 13, FontFamily = Ui.Bold, TextColor = Pal.Muted };
            l.SetBinding(Label.TextProperty, static (DayGroup g) => g.Name);
            return new ContentView { Content = l, Padding = new(20, 14, 20, 4) };
        });
        var add = Ui.Btn("+ Add", async () => await Navigation.PushAsync(new AddPage()));
        var import = Ui.Btn("Import", async () => await Navigation.PushAsync(new ImportPage()), true);
        var top = Ui.Stack(6, unsorted ? null : Ui.Split(Ui.Text("Activity", 22, bold: true), import, add), _search, _filter);
        top.Padding = new(16, 12, 16, 4);
        var grid = new Grid { RowDefinitions = [new(GridLength.Auto), new(GridLength.Star)] };
        grid.Add(top); grid.Add(_list, 0, 1);
        Content = grid;
    }
    readonly bool _unsortedFirst;
    bool _opened;

    protected override void OnAppearing()
    {
        base.OnAppearing();
        BackgroundColor = Pal.Bg;
        _search.TextColor = _filter.TextColor = Pal.Ink; _search.PlaceholderColor = Pal.Muted; _search.BackgroundColor = Pal.Card;
        _filling = true;
        var was = _opened ? _filter.SelectedIndex : _unsortedFirst ? 1 : 0;
        _opened = true;
        _accounts = [.. App.Ledger.Book.Accounts];
        _filter.Items.Clear();
        _filter.Items.Add("Everything"); _filter.Items.Add("Needs sorting"); _filter.Items.Add("Transfers");
        foreach (var a in _accounts) _filter.Items.Add(a.Name);
        _filter.SelectedIndex = was < _filter.Items.Count ? Math.Max(0, was) : 0;
        _filling = false;
        Fill();
    }

    void Fill()
    {
        var q = _search.Text?.Trim() ?? "";
        var i = _filter.SelectedIndex;
        var ts = App.Ledger.Book.Transactions.Where(t => i switch
        {
            <= 0 => true, 1 => Categories.IsUnsorted(t.CategoryId), 2 => t.Kind == TxKind.Transfer, _ => t.AccountId == _accounts[i - 3].Id
        }).Where(t => q == "" || $"{t.Payee} {t.Memo} {Categories.Get(t.CategoryId).Name} {Math.Abs(t.Amount):0.00}".Contains(q, StringComparison.OrdinalIgnoreCase));
        _list.ItemsSource = ts.GroupBy(t => t.Date).OrderByDescending(g => g.Key)
            .Select(g => new DayGroup(g.Key == App.Today ? "Today" : g.Key == App.Today.AddDays(-1) ? "Yesterday" : $"{g.Key:dddd d MMMM yyyy}", g)).ToList();
        _list.EmptyView = Ui.Empty(i == 1 ? "✨" : "🧾", i == 1 ? "All sorted" : "Nothing here", i == 1 ? "Every transaction has a home." : "Import a statement or add a transaction to get going.");
    }
}

public class TransactionPage(Transaction t) : BasePage("Transaction")
{
    protected override bool Live => false;
    protected override IEnumerable<View?> Build()
    {
        yield return Ui.Card(Ui.Stack(4, Ui.Text(Ui.Nz(t.Amount, true), 32, bold: true), Ui.Text(t.Payee, 17, bold: true), t.Memo == "" ? null : Ui.Small(t.Memo),
            Ui.Small($"{t.Date:dddd d MMMM yyyy} · {Book.Accounts.FirstOrDefault(a => a.Id == t.AccountId)?.Name}")));
        if (t.TransferPairId is not null) yield return Ui.Card(Ui.Text(t.Kind == TxKind.Expense ? "🤝  Matched with the account it went to. This is your part of the cost, so it counts as spending." : "↔️  Matched with the other side of this transfer, so it isn't counted as income or spending.", 14), fill: Pal.Soft);

        var cats = Categories.All.Where(c => t.Amount > 0 || c.Kind != TxKind.Income && c.Id != Categories.UnsortedIn).ToList();
        var pick = Ui.Choose("Category", cats, c => $"{c.Emoji}  {c.Name}", Categories.Get(t.CategoryId));
        var remember = false; var property = t.IsProperty; var touched = false;
        yield return Ui.Field("What was it?", pick);
        yield return Ui.Toggle($"Always do this for {t.Payee}", false, v => remember = v, "Also updates earlier ones you haven't sorted by hand");
        yield return Ui.Toggle("Counts towards the property", property, v => { property = v; touched = true; });
        yield return Ui.Btn("Save", () => Try(async () =>
        {
            var id = pick.SelectedIndex < 0 ? t.CategoryId : cats[pick.SelectedIndex].Id;
            var others = id != t.CategoryId || remember ? Ledger.Recategorise(t, id, remember) : 0;
            if (touched) { t.IsProperty = property; t.IsUserClassified = true; Ledger.Save(t); }
            if (others > 0) await Say("Remembered", $"Updated {others} other transaction{(others == 1 ? "" : "s")} too.");
            await Navigation.PopAsync();
        }));
        yield return Ui.Btn("Delete", () => Try(async () =>
        {
            if (!await Sure("Delete this transaction?", "The account balance will change by the same amount.", "Delete")) return;
            Ledger.DeleteTransaction(t);
            await Navigation.PopAsync();
        }), true, Pal.Warn);
    }
}

public class AddPage() : BasePage("Add a transaction")
{
    protected override bool Live => false;
    protected override IEnumerable<View?> Build()
    {
        if (Book.Accounts.Count == 0) { yield return Ui.Empty("🏦", "Add an account first", "Transactions need somewhere to live.", "Add an account", () => Go(new AccountPage(null))); yield break; }
        var isIn = false;
        var amount = Ui.MoneyInput(); amount.FontSize = 28;
        var payee = Ui.Input("", "e.g. Corner cafe");
        var accounts = Book.Accounts.ToList();
        var account = Ui.Choose("Account", accounts, a => a.Name, accounts.FirstOrDefault(a => a.Type == AccountType.Everyday) ?? accounts[0]);
        var cats = Categories.All.Where(c => !Categories.IsUnsorted(c.Id)).ToList();
        var category = Ui.Choose("Work it out for me", cats, c => $"{c.Emoji}  {c.Name}", null);
        var date = Ui.Day(Today);
        yield return Ui.Field("Amount", amount);
        yield return Ui.Toggle("This is money coming in", false, v => isIn = v);
        yield return Ui.Field("Who or what", payee);
        yield return Ui.Field("Category", category, "Leave blank and I'll guess from the name.");
        yield return Ui.Field("Account", account);
        yield return Ui.Field("Date", date);
        yield return Ui.Btn("Save", () => Try(async () =>
        {
            if (!Ui.Read(amount, out var v) || v <= 0) { await Say("Amount needed", "Enter an amount above zero."); return; }
            if (string.IsNullOrWhiteSpace(payee.Text)) { await Say("Name needed", "Say who or what it was for."); return; }
            var t = new Transaction { AccountId = accounts[account.SelectedIndex].Id, Date = date.Value(), Amount = isIn ? v : -v, Payee = payee.Text.Trim() };
            if (category.SelectedIndex >= 0) Classifier.Set(t, cats[category.SelectedIndex].Id, byUser: true);
            Ledger.AddTransaction(t);
            await Navigation.PopAsync();
        }));
        yield return Ui.Small("When you later import a statement with the same payment, it replaces this one instead of doubling up.");
    }
}

public class ImportPage : BasePage
{
    Account? _account;
    ImportPreview? _preview;
    bool _keep, _useFile;
    public ImportPage(Account? account = null) : base("Import a statement") => _account = account;
    protected override bool Live => false;

    protected override IEnumerable<View?> Build()
    {
        var accounts = Book.Accounts.ToList();
        if (accounts.Count == 0) { yield return Ui.Empty("🏦", "Add an account first", "Then you can import its statement.", "Add an account", () => Go(new AccountPage(null))); yield break; }
        if (_preview is { } p) { foreach (var v in Preview(p)) yield return v; yield break; }

        var pick = Ui.Choose("Account", accounts, a => a.Name, _account is null ? null : accounts.FirstOrDefault(a => a.Id == _account.Id));
        yield return Ui.Card(Ui.Stack(8, Ui.Text("Bring in your bank history", 18, bold: true),
            Ui.Text("In your bank's website, export the account as a CSV file. Then choose it here. The file is read on this phone and never uploaded.", 14, Pal.Muted)));
        yield return Ui.Field("Which account is it for?", pick);
        yield return Ui.Btn("Choose CSV file", () => Try(async () =>
        {
            if (pick.SelectedIndex < 0) { await Say("Which account?", "Pick the account this statement belongs to."); return; }
            _account = accounts[pick.SelectedIndex];
            var file = await FilePicker.Default.PickAsync(new PickOptions { PickerTitle = "Choose a CSV statement" });
            if (file is null) return;
            string text;
            using (var reader = new StreamReader(await file.OpenReadAsync())) text = await reader.ReadToEndAsync();
            var (account, ledger) = (_account, Ledger);
            // Some banks only put the account number in the file name.
            var parsed = CsvImport.Parse(text);
            parsed = parsed with { Number = parsed.Number ?? AccountNumber.Find(file.FileName) };
            if (parsed.Number is { } n && AccountNumber.Find(account.Number) is { } expected && n != expected
                && !await Sure("Is this the right account?", $"The file looks like it's for {n}, but {account.Name} is {expected}.", "Use it anyway")) return;
            if (parsed.Type is { } type && account.Type != type && !await Sure("Is this the right account?", $"This looks like {(type == AccountType.Mortgage ? "a home loan" : "an investment fund")}, but {account.Name} isn't set up as one. Add {(type == AccountType.Mortgage ? "a Mortgage" : "an Investment")} account for it first, or your spending and income will be wrong.", "Use it anyway")) return;
            _preview = await Task.Run(() => ledger.Preview(account, parsed));
            // First import into an account whose balance was typed in: that balance already includes this history.
            _keep = !Book.Transactions.Any(t => t.AccountId == account.Id);
            _useFile = parsed.Type is not null && parsed.StatementBalance is not null && !Book.Transactions.Any(t => t.AccountId == account.Id && t.Date > parsed.Rows.Max(r => r.Date));
            Render();
        }));
        yield return Ui.Small("Overlapping dates are fine. Anything already imported is skipped.");
    }

    IEnumerable<View?> Preview(ImportPreview p)
    {
        if (p.Items.Count == 0)
        {
            yield return Ui.Empty("🤔", "Couldn't read that file", p.Problems.FirstOrDefault()?.Reason ?? "There were no transactions in it.", "Try another file", () => { _preview = null; Render(); });
            yield break;
        }
        var unsorted = p.Items.Count(i => i.Status != ImportStatus.AlreadyImported && Categories.IsUnsorted(i.Transaction.CategoryId));
        yield return Ui.Card(Ui.Stack(4, Ui.Text($"{p.NewCount} new transaction{(p.NewCount == 1 ? "" : "s")}", 22, bold: true),
            Ui.Small($"For {p.Account.Name}, {p.Items.Min(i => i.Row.Date):d MMM yyyy} to {p.Items.Max(i => i.Row.Date):d MMM yyyy}"),
            p.RepeatCount > 0 ? Ui.Small($"{p.RepeatCount} already imported, skipped") : null,
            unsorted > 0 ? Ui.Small($"{unsorted} will need you to sort them") : null,
            p.Problems.Count > 0 ? Ui.Text($"{p.Problems.Count} line{(p.Problems.Count == 1 ? "" : "s")} couldn't be read, starting at line {p.Problems[0].Line}: {p.Problems[0].Reason}", 13, Pal.Warn) : null));

        var current = Book.BalanceOf(p.Account);
        if (p.NewCount > 0 && p.Type is not null && p.StatementBalance is { } closing)
        {
            yield return Ui.Card(Ui.Toggle(closing < 0 ? $"Set what I owe to {Ui.Nz(-closing, true)}" : $"Set the balance to {Ui.Nz(closing, true)}", _useFile, v => _useFile = v,
                closing < 0 ? "The latest balance in the file" : "Units held at the file's latest price. Right if the file goes back to your first payment."));
            yield return Ui.Btn($"Import {p.NewCount}", () => Try(async () => { Ledger.Import(p, _useFile ? closing : current); await Navigation.PopAsync(); }));
        }
        else if (p.NewCount > 0)
        {
            var after = Ui.Small("");
            void Update() => after.Text = $"Balance afterwards: {Ui.Nz(_keep ? current : current + p.Items.Where(i => i.Status != ImportStatus.AlreadyImported).Sum(i => i.Transaction.Amount - (i.Replaces?.Amount ?? 0)), true)}";
            Update();
            yield return Ui.Card(Ui.Stack(8, Ui.Toggle("My balance is already right", _keep, v => { _keep = v; Update(); }, $"Keep it at {Ui.Nz(current, true)} and just add the history"), after,
                p.StatementBalance is { } b ? Ui.Small($"The statement itself says {Ui.Nz(b, true)}.") : null));
            yield return Ui.Btn($"Import {p.NewCount}", () => Try(async () => { Ledger.Import(p, _keep ? current : null); await Navigation.PopAsync(); }));
        }
        yield return Ui.Btn("Choose a different file", () => { _preview = null; Render(); }, true);
        yield return Ui.Head("Preview");
        yield return Ui.Card(Ui.Stack(2, p.Items.Take(40).Select(i =>
        {
            var c = Categories.Get(i.Transaction.CategoryId);
            var note = i.Status switch { ImportStatus.AlreadyImported => "Already imported", ImportStatus.ReplacesManual => $"{c.Name} · matches one you typed", _ => c.Name };
            return (View?)Ui.Row(c.Emoji, i.Row.Payee, $"{i.Row.Date:d MMM} · {note}", Ui.Nz(i.Row.Amount, true), i.Status == ImportStatus.AlreadyImported ? Pal.Muted : null);
        }).ToArray()));
        if (p.Items.Count > 40) yield return Ui.Small($"And {p.Items.Count - 40} more.");
    }
}
