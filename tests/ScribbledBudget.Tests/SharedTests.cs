using ScribbledBudget.Core;
using static ScribbledBudget.Tests.H;

namespace ScribbledBudget.Tests;

/// <summary>A house owned with someone else: rent and both owners' money go into one account, and the loans come out of it.</summary>
public class SharedTests
{
    readonly Account main = Acc("Main"), pot = Acc("House", opening: 100), loan = Acc("House loan", AccountType.Mortgage, -1000);

    Ledger Setup()
    {
        pot.SharePercent = loan.SharePercent = 50;
        pot.Number = "99-0001-0012345-06";
        var l = New(main, pot, loan);
        l.Save(new Settings { MyNames = "A B Sample" });
        l.AddTransaction(Tx(main, "2026-05-06", -80, "Ann Sample DUE 060526"));
        l.AddTransaction(Tx(main, "2026-05-06", -56, "Ann Sample DUE 060526"));
        l.AddTransaction(Tx(main, "2026-05-06", -6, "Bakery stall"));
        l.AddTransaction(Tx(pot, "2026-05-06", 80, "Direct Credit SAMPLE A B SAMPLE"));
        l.AddTransaction(Tx(pot, "2026-05-06", 56, "Direct Credit Rates A B SAMPLE"));
        l.AddTransaction(Tx(pot, "2026-05-06", 6, "Automatic Payment C D OTHER"));
        l.AddTransaction(Tx(pot, "2026-05-06", 480, "Automatic Payment rent E FLATMATE"));
        l.AddTransaction(Tx(pot, "2026-05-07", -420, "TO C D OTHER, A B SAMPLE - 07 LOAN PYMNT"));
        l.AddTransaction(Tx(loan, "2026-05-07", 420, "FROM C D OTHER, A B SAMPLE - 06 LOAN PYMNT"));
        return l;
    }

    [Fact]
    public void Only_what_I_put_in_counts_as_mine()
    {
        var l = Setup();
        Assert.Equal((0m, 142m), (l.Book.Transactions.Income(), l.Book.Transactions.Spent()));
        // The stall isn't mistaken for the other owner's identical deposit.
        Assert.Equal(["mortgage", "rates"], l.Book.Transactions.Where(t => t.AccountId == main.Id).Take(2).Select(t => t.CategoryId));
        Assert.Null(l.Book.Transactions[2].TransferPairId);
        var p = Assert.Single(Money.Pots(l.Book, D("2026-05-07"), 1));
        Assert.Equal((480m, 136m, 6m, 420m, 0m), (p.Rent, p.Mine, p.Others, p.Loans, p.OtherOut));
    }

    [Fact]
    public void Balances_count_my_share()
    {
        var l = Setup();
        Assert.Equal((151m, -290m), (l.Book.MineIn(pot), l.Book.MineIn(loan)));
    }

    [Fact]
    public void Other_owners_account_at_the_same_bank_is_not_mine()
    {
        var l = Setup();
        l.AddTransaction(Tx(main, "2026-05-08", -30, "C Other 99-0001-0012345-000"));
        Assert.Equal(172, l.Book.Transactions.Spent());
    }

    [Fact]
    public void Turning_sharing_on_and_off_updates_choices_made_by_hand()
    {
        var l = Setup();
        var rent = l.Book.Transactions.Single(t => t.Amount == 480);
        l.Recategorise(rent, Categories.Rent, false);
        Assert.Equal(0, l.Book.Transactions.Income());
        pot.SharePercent = null;
        l.SaveAndResort(pot);
        Assert.Equal(480, l.Book.Transactions.Income());
        pot.SharePercent = 50;
        l.SaveAndResort(pot);
        Assert.Equal(0, l.Book.Transactions.Income());
    }
}
