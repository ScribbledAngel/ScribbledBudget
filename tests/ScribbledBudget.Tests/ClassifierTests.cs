using ScribbledBudget.Core;
using static ScribbledBudget.Tests.H;

namespace ScribbledBudget.Tests;

public class ClassifierTests
{
    readonly Account main = Acc("Main"), save = Acc("Rainy day", AccountType.Savings), fund = Acc("Fund", AccountType.Investment);

    [Theory]
    [InlineData(2600, "ACME LTD", "SALARY", "salary", TxKind.Income)]
    [InlineData(-300, "DIRECT DEBIT - SIMPLICITY FHM", "", "mortgage", TxKind.Expense)]
    [InlineData(-300, "Simplicity", "mortgage", "mortgage", TxKind.Expense)]
    [InlineData(-50, "SIMPLICITY INVE", "", "investment", TxKind.Investment)]
    [InlineData(-108, "Pak n Save Anytown Fuel", "", "petrol", TxKind.Expense)]
    [InlineData(150, "Simplicity", "withdrawal", "transfer", TxKind.Transfer)]
    [InlineData(-82.10, "PAK N SAVE", "", "groceries", TxKind.Expense)]
    [InlineData(-140, "Genesis Energy", "", "utilities", TxKind.Expense)]
    [InlineData(480, "J TENANT", "RENT", "rental-income", TxKind.Income)]
    [InlineData(-31, "UBER EATS", "", "eating-out", TxKind.Expense)]
    [InlineData(-18, "UBER TRIP", "", "transit", TxKind.Expense)]
    [InlineData(75, "Somebody", "", "unsorted-in", TxKind.Unsorted)]
    [InlineData(-75, "Somebody", "", "unsorted-out", TxKind.Expense)]
    public void Knows_what_a_transaction_means(decimal amount, string payee, string memo, string category, TxKind kind)
    {
        var t = Tx(main, "2026-05-01", amount, payee, memo);
        Classifier.Classify(t, main, []);
        Assert.Equal((category, kind), (t.CategoryId, t.Kind));
    }

    [Fact]
    public void Money_into_an_investment_account_is_never_income()
    {
        var t = Tx(fund, "2026-05-01", 300, "J SCRIBBLE");
        Classifier.Classify(t, fund, []);
        Assert.Equal(TxKind.Transfer, t.Kind);
    }

    [Theory]
    [InlineData("CURRENT ACCOUNT", "rent", false)]
    [InlineData("RENTOKIL", "rent", false)]
    [InlineData("WEEKLY RENT", "rent", true)]
    [InlineData("MCDONALDS HAMILTON", "mcdonald", true)]
    [InlineData("SPARK2024", "spark", true)]
    public void Rules_match_on_word_boundaries(string text, string find, bool expected) =>
        Assert.Equal(expected, Classifier.ContainsWord(text, find));

    [Fact]
    public void Pairs_transfers_between_own_accounts()
    {
        var l = New(main, save);
        l.AddTransaction(Tx(main, "2026-05-01", -200, "TFR to savings"));
        l.AddTransaction(Tx(save, "2026-05-02", 200, "From main"));
        Assert.All(l.Book.Transactions, t => Assert.Equal(TxKind.Transfer, t.Kind));
        Assert.All(l.Book.Transactions, t => Assert.NotNull(t.TransferPairId));
        Assert.Equal(0, l.Book.Transactions.Income());
        Assert.Equal(0, l.Book.Transactions.Spent());
    }

    [Fact]
    public void Does_not_pair_a_shop_with_an_unrelated_deposit_of_the_same_amount()
    {
        var l = New(main, save);
        l.AddTransaction(Tx(main, "2026-05-01", -50, "PAK N SAVE"));
        l.AddTransaction(Tx(save, "2026-05-01", 50, "Birthday"));
        Assert.Equal("groceries", l.Book.Transactions[0].CategoryId);
        Assert.Null(l.Book.Transactions[0].TransferPairId);
    }

    [Fact]
    public void Does_not_pair_unexplained_amounts_on_different_days()
    {
        var l = New(main, save);
        l.AddTransaction(Tx(main, "2026-05-01", -50, "Alice"));
        l.AddTransaction(Tx(save, "2026-05-03", 50, "Bob"));
        Assert.All(l.Book.Transactions, t => Assert.Null(t.TransferPairId));
    }

    [Fact]
    public void Mortgage_payment_stays_an_expense_when_the_lender_account_is_tracked_too()
    {
        var l = New(main, fund);
        l.AddTransaction(Tx(main, "2026-05-01", -300, "SIMPLICITY FHM"));
        l.AddTransaction(Tx(fund, "2026-05-01", 300, "Payment received"));
        Assert.Equal(300, l.Book.Transactions.Spent());
        Assert.Equal(0, l.Book.Transactions.Income());
    }

    [Fact]
    public void Remembering_a_choice_also_corrects_payments_wrongly_matched_as_transfers()
    {
        var other = Acc("Other");
        var l = New(main, other);
        var old = Tx(main, "2026-05-01", -700, "A Relative"); var next = Tx(main, "2026-06-01", -700, "A Relative");
        l.AddTransaction(old); l.AddTransaction(Tx(other, "2026-05-01", 700, "Transfer")); l.AddTransaction(next);
        Assert.NotNull(old.TransferPairId);
        Assert.Equal(1, l.Recategorise(next, "mortgage", true));
        Assert.Equal((1400m, (Guid?)null), (l.Book.Transactions.Spent(), old.TransferPairId));
    }

    [Fact]
    public void Remembering_a_choice_updates_others_but_not_hand_sorted_ones()
    {
        var l = New(main);
        var a = Tx(main, "2026-05-01", -20, "CORNER DAIRY 12"); var b = Tx(main, "2026-05-02", -20, "CORNER DAIRY 99"); var c = Tx(main, "2026-05-03", -20, "CORNER DAIRY 12");
        foreach (var t in new[] { a, b, c }) l.AddTransaction(t);
        l.Recategorise(c, "hobbies", false);
        Assert.Equal(1, l.Recategorise(a, "groceries", true));
        Assert.Equal("groceries", b.CategoryId);
        Assert.Equal("hobbies", c.CategoryId);
        var later = Tx(main, "2026-05-09", -9, "CORNER DAIRY 7");
        l.AddTransaction(later);
        Assert.Equal("groceries", later.CategoryId);
    }

    [Fact]
    public void Unpairing_a_transfer_frees_the_other_side()
    {
        var l = New(main, save);
        var o = Tx(main, "2026-05-01", -200, "transfer"); var i = Tx(save, "2026-05-01", 200, "mystery");
        l.AddTransaction(o); l.AddTransaction(i);
        l.Recategorise(o, "shopping", false);
        Assert.Null(i.TransferPairId);
        Assert.Equal(TxKind.Unsorted, i.Kind);
    }
}
