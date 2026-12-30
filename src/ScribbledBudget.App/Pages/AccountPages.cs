using ScribbledBudget.Core;

namespace ScribbledBudget.App.Pages;

public class AccountsPage() : BasePage("Accounts")
{
    public static string Emoji(AccountType t) => t switch { AccountType.Everyday => "💳", AccountType.Savings => "🐷", AccountType.Investment => "📈", AccountType.Mortgage => "🏠", AccountType.Loan => "🧾", _ => "🏡" };
    protected override IEnumerable<View?> Build()
    {
        if (Book.Accounts.Count > 0)
        {
            var net = Book.Accounts.Sum(Book.MineIn);
            yield return Ui.Card(Ui.Stack(2, Ui.Small("Everything you own, less what you owe"), Ui.Text(Ui.Nz(net), 28, bold: true), Ui.Small(Book.Accounts.Any(a => a.IsShared) ? "Only your part of shared accounts. House value isn't included." : "House value isn't included.")));
        }
        foreach (var g in Book.Accounts.GroupBy(a => a.IsDebt ? 2 : a.IsCash ? 0 : 1).OrderBy(g => g.Key))
        {
            yield return Ui.Head(g.Key switch { 0 => "Cash", 1 => "Investments", _ => "Owing" });
            yield return Ui.Card(Ui.Stack(2, g.Select(a => (View?)Ui.Row(Emoji(a.Type), a.Name, a.IsShared ? $"Shared · your {a.SharePercent:0.#}% is {Ui.Nz(Book.MineIn(a))}" : a.IncludeInSpendable ? "Counts as spendable" : a.Type.ToString(), Ui.Nz(Book.BalanceOf(a), true), null, () => Go(new AccountPage(a)))).ToArray()));
        }
        yield return Ui.Btn("Add an account", () => Go(new AccountPage(null)));
    }
}

public class AccountPage(Account? a) : BasePage(a is null ? "New account" : a.Name)
{
    protected override bool Live => false;
    protected override IEnumerable<View?> Build()
    {
        (AccountType Type, string Name)[] types = [(AccountType.Everyday, "Everyday spending"), (AccountType.Savings, "Savings"), (AccountType.Investment, "Investment or fund"),
            (AccountType.Mortgage, "Mortgage"), (AccountType.Loan, "Other loan"), (AccountType.Property, "Property account")];
        var now = a is null ? 0 : Book.BalanceOf(a);
        var name = Ui.Input(a?.Name ?? "", "e.g. Main account");
        var type = Ui.Choose("Type", types, t => t.Name, types.First(t => t.Type == (a?.Type ?? AccountType.Everyday)));
        var balance = Ui.MoneyInput(Math.Abs(now));
        var number = Ui.Input(a?.Number ?? "", "00-0000-0000000-00");
        var overdrawn = a is { IsDebt: false } && now < 0;
        var spend = a?.IncludeInSpendable ?? true;
        var rate = Ui.MoneyInput(a?.AnnualRate); var pay = Ui.MoneyInput(a?.Repayment);
        var paidTo = Ui.Input(a?.PaidTo ?? "", "e.g. Mum");
        var freqs = Enum.GetValues<Frequency>();
        var freq = Ui.Choose("How often", freqs, f => $"Every {Ui.Every(f)}", a?.RepaymentFrequency ?? Frequency.Fortnightly);

        var shared = a?.IsShared ?? false;
        var share = Ui.MoneyInput(a?.SharePercent ?? 50);
        var shareField = Ui.Field("Your share, %", share, "Used for what you own and owe. Paying into it counts as your cost; the rest of what happens in it doesn't.");
        shareField.IsVisible = shared;

        var extra = new VerticalStackLayout { Spacing = 12 };
        void Extra()
        {
            var t = types[Math.Max(0, type.SelectedIndex)].Type;
            extra.Clear();
            if (t is AccountType.Mortgage or AccountType.Loan)
            {
                extra.Add(Ui.Field("Interest rate, % a year", rate)); extra.Add(Ui.Field("Repayment", pay)); extra.Add(Ui.Field("How often", freq));
                extra.Add(Ui.Field("No statements? Who do you pay?", paidTo, "For a loan from family or friends. Payments to this name bring the balance down, after interest."));
            }
            else
            {
                if (t != AccountType.Investment) extra.Add(Ui.Toggle("Count as spendable", spend, v => spend = v, "Turn off for money you don't want to touch"));
                extra.Add(Ui.Toggle("This account is overdrawn", overdrawn, v => overdrawn = v));
            }
        }
        Extra();
        type.SelectedIndexChanged += (_, _) => { spend = Account.SpendableByDefault(types[Math.Max(0, type.SelectedIndex)].Type); Extra(); };

        yield return Ui.Field("Name", name);
        yield return Ui.Field("Type", type);
        yield return Ui.Field("Balance today", balance, "For a mortgage or loan, enter what you still owe.");
        yield return extra;
        yield return Ui.Toggle("Shared with someone", shared, v => { shared = v; shareField.IsVisible = v; }, "A joint account or a loan you owe together");
        yield return shareField;
        yield return Ui.Field("Account number", number, "Optional. Lets me recognise transfers to this account.");
        yield return Ui.Btn("Save", () => Try(async () =>
        {
            if (string.IsNullOrWhiteSpace(name.Text)) { await Say("Name needed", "Give the account a name."); return; }
            decimal b = 0;
            if (!string.IsNullOrWhiteSpace(balance.Text) && !Ui.Read(balance, out b)) { await Say("Check the balance", "That doesn't look like an amount."); return; }
            decimal part = 0;
            if (shared && (!Ui.Read(share, out part) || part is <= 0 or > 100)) { await Say("Check your share", "Enter a percentage from 1 to 100."); return; }
            var typed = AccountNumber.Find(number.Text);
            if (typed is null && !string.IsNullOrWhiteSpace(number.Text)) { await Say("Check the account number", "Use the form 00-0000-0000000-00, or leave it blank."); return; }
            var x = a ?? new Account();
            x.Number = typed?.ToString() ?? "";
            x.Name = name.Text.Trim(); x.Type = types[type.SelectedIndex].Type;
            x.SharePercent = shared ? part : null;
            x.IncludeInSpendable = x.IsCash && spend;
            x.AnnualRate = x.IsDebt && Ui.Read(rate, out var r) ? r : null;
            x.Repayment = x.IsDebt && Ui.Read(pay, out var m) ? m : null;
            x.RepaymentFrequency = freqs[freq.SelectedIndex];
            var signed = x.IsDebt || overdrawn ? -Math.Abs(b) : Math.Abs(b);
            x.PaidTo = x.IsDebt ? paidTo.Text?.Trim() ?? "" : "";
            // A balance typed today already includes earlier payments.
            if (x.PaidTo == "") x.BalanceDate = null; else if (x.BalanceDate is null || signed != now) x.BalanceDate = Today;
            if (signed != now || a is null) Ledger.SetBalance(x, signed);
            Ledger.SaveAndResort(x);
            await Navigation.PopAsync();
        }));
        if (a is null) yield break;
        yield return Ui.Btn("Import a statement", () => Go(new ImportPage(a)), true);
        yield return Ui.Btn("Delete account", () => Try(async () =>
        {
            var n = Book.Transactions.Count(t => t.AccountId == a.Id);
            if (!await Sure($"Delete {a.Name}?", $"This also deletes its {n} transaction{(n == 1 ? "" : "s")}. It can't be undone.", "Delete")) return;
            Ledger.DeleteAccount(a);
            await Navigation.PopAsync();
        }), true, Pal.Warn);
    }
}
