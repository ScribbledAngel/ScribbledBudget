using ScribbledBudget.Core;
using static ScribbledBudget.Tests.H;

namespace ScribbledBudget.Tests;

/// <summary>Shapes seen in real statements, with invented names and numbers.</summary>
public class OwnershipTests
{
    readonly Account incoming = Acc("Incoming"), main = Acc("Main"), card = Acc("Card"), loan = Acc("Loan", AccountType.Mortgage, -1000);

    [Fact]
    public void Numbers_match_however_the_bank_pads_them()
    {
        Assert.Equal(AccountNumber.Find("To 99-0001-0012345-002"), AccountNumber.Find("PMT TO FC99-0001-0012345-02"));
        Assert.Equal(AccountNumber.Find("99-0001-0012345-51"), AccountNumber.Find("Bank 99; Branch 0001; Account 0012345-51 (Everyday)"));
        Assert.Null(AccountNumber.Find("CARD 4999 1234 5678 9010"));
        Assert.Null(AccountNumber.Find("2026-05-01 12-30"));
    }

    [Fact]
    public void Sending_to_my_own_number_is_a_transfer_even_without_the_other_side()
    {
        main.Number = "99-0001-0012345-02";
        var l = New(incoming, main);
        l.AddTransaction(Tx(incoming, "2026-05-01", -500, "To 99-0001-0012345-002"));
        l.AddTransaction(Tx(incoming, "2026-05-01", -500, "To 99-0001-7777777-000"));
        Assert.Equal(500, l.Book.Transactions.Spent());
        Assert.Equal(TxKind.Transfer, l.Book.Transactions[0].Kind);
    }

    [Fact]
    public void Same_customer_number_with_another_suffix_is_mine()
    {
        incoming.Number = "99-0001-0012345-31";
        var l = New(incoming);
        l.AddTransaction(Tx(incoming, "2026-05-01", -500, "To 99-0001-0012345-002"));
        Assert.Equal(0, l.Book.Transactions.Spent());
    }

    [Fact]
    public void Learns_a_number_from_matched_transfers_and_applies_it_backwards()
    {
        var l = New(incoming, card);
        l.AddTransaction(Tx(incoming, "2026-04-01", -800, "To 99-0001-0012345-002"));
        Assert.Equal(800, l.Book.Transactions.Spent()); // nothing to go on yet
        foreach (var (d, amt) in new[] { ("2026-05-01", 700m), ("2026-05-20", 192m) })
        {
            l.AddTransaction(Tx(card, d, -amt, "PMT TO FC99-0001-0012345-31"));
            l.AddTransaction(Tx(incoming, d, amt, "DC- MS A SAMPLE"));
        }
        Assert.Equal("99-0001-0012345-31", incoming.Number);
        Assert.Equal(0, l.Book.Transactions.Spent());
        Assert.Equal(0, l.Book.Transactions.Income());
    }

    [Fact]
    public void One_coincidence_is_not_enough_to_learn_a_number()
    {
        var l = New(incoming, card);
        l.AddTransaction(Tx(card, "2026-05-01", -700, "PMT TO FC99-0001-0012345-31"));
        l.AddTransaction(Tx(incoming, "2026-05-01", 700, "DC- MS A SAMPLE"));
        Assert.Equal("", incoming.Number);
    }

    [Fact]
    public void Money_from_my_own_name_is_a_transfer_in_any_spelling()
    {
        var l = New(card);
        l.Save(new Settings { MyNames = "A B Sample" });
        l.AddTransaction(Tx(card, "2026-05-01", 200, "D/C FROM AB SAMPLE"));
        l.AddTransaction(Tx(card, "2026-05-02", 300, "DC- MISS A B SAMPLE no"));
        l.AddTransaction(Tx(card, "2026-05-02", 40, "D/C FROM C SAMPLE"));
        Assert.Equal([TxKind.Transfer, TxKind.Transfer, TxKind.Unsorted], l.Book.Transactions.Select(t => t.Kind));
    }

    [Fact]
    public void My_name_as_a_bill_reference_does_not_hide_the_bill()
    {
        var l = New(card);
        l.Save(new Settings { MyNames = "A B Sample" });
        l.AddTransaction(Tx(card, "2026-05-01", -56.40m, "A B Sample DUE 010526"));
        Assert.Equal(56.40m, l.Book.Transactions.Spent());
    }

    [Fact]
    public void Warns_when_money_moves_to_an_account_whose_statements_have_run_out()
    {
        main.Number = "99-0001-0012345-02";
        var l = New(incoming, main);
        l.Put(main, "2026-02-01", -20, "Shop", "groceries");
        l.AddTransaction(Tx(incoming, "2026-01-20", -400, "To 99-0001-0012345-002"));
        l.AddTransaction(Tx(incoming, "2026-04-20", -500, "To 99-0001-0012345-002"));
        var b = Assert.Single(new Ownership(l.Book).BlindSpots(l.Book, D("2026-05-01")));
        Assert.Equal(("Main", 500m, (DateOnly?)D("2026-02-01")), (b.Name, b.Moved, b.SeenUntil));
        l.Put(main, "2026-04-30", -480, "Shop", "groceries");
        Assert.Empty(new Ownership(l.Book).BlindSpots(l.Book, D("2026-05-01")));
    }

    [Fact]
    public void Mortgage_money_passing_through_my_accounts_is_counted_once_when_it_reaches_the_lender()
    {
        var l = New(incoming, main);
        l.AddTransaction(Tx(incoming, "2026-05-01", -300, "PM TRANSFER", "MORTGAGE"));
        l.AddTransaction(Tx(main, "2026-05-01", 300, "PM TRANSFER"));
        l.AddTransaction(Tx(main, "2026-05-01", -300, "SIMPLICITY FHMF"));
        Assert.Equal(["transfer", "transfer", "mortgage"], l.Book.Transactions.Select(t => t.CategoryId));
    }

    [Fact]
    public void Rent_paid_by_a_property_manager_is_income_and_a_reversal_is_a_refund()
    {
        var l = New(main);
        l.AddTransaction(Tx(main, "2026-05-01", 500, "AGENCY", "Owner payrun TFR IN"));
        l.AddTransaction(Tx(main, "2026-05-02", -22, "POS webshop GBR"));
        l.AddTransaction(Tx(main, "2026-05-03", 11, "POS (REVERSAL) webshop GBR"));
        l.Recategorise(l.Book.Transactions[1], "shopping", false);
        l.SaveAndResort();
        Assert.Equal((500m, 11m), (l.Book.Transactions.Income(), l.Book.Transactions.Spent()));
    }

    [Fact]
    public void Paying_my_own_mortgage_account_is_a_cost()
    {
        loan.Number = "99-0001-0012345-90";
        var l = New(main, loan);
        l.AddTransaction(Tx(main, "2026-05-01", -300, "To 99-0001-0012345-090"));
        Assert.Equal(("mortgage", 300m), (l.Book.Transactions[0].CategoryId, l.Book.Transactions.Spent()));
    }

    [Fact]
    public void A_named_destination_is_never_paired_with_a_different_account()
    {
        main.Number = "99-0001-0012345-02";
        var l = New(incoming, main, card);
        l.AddTransaction(Tx(incoming, "2026-05-01", -100, "To 99-0001-0012345-002"));
        l.AddTransaction(Tx(card, "2026-05-02", 100, "MB TRANSFER"));
        Assert.All(l.Book.Transactions, t => Assert.Null(t.TransferPairId));
    }

    [Fact]
    public void Someone_elses_number_is_spending_and_stops_being_asked_about()
    {
        var l = New(card);
        l.AddTransaction(Tx(card, "2026-05-01", -182, "PMT TO FC99-0002-0054321-51"));
        Assert.Single(new Ownership(l.Book).Unknown(l.Book));
        l.SaveAndResort(new Settings { OthersNumbers = ["99-0002-0054321-51"] });
        Assert.Empty(new Ownership(l.Book).Unknown(l.Book));
        Assert.Equal(182, l.Book.Transactions.Spent());
        l.SaveAndResort(new Settings { MyNumbers = ["99-0002-0054321-51"] });
        Assert.Equal(0, l.Book.Transactions.Spent());
    }

    [Fact]
    public void Expense_claims_are_not_income_but_salary_from_the_same_payer_is()
    {
        var l = New(incoming);
        l.Save(new Rule { Contains = "WIDGET CO", CategoryId = "salary", Direction = Direction.In });
        l.AddTransaction(Tx(incoming, "2026-05-01", 738.20m, "DC- WIDGET CO LIMIT EXP CL"));
        l.AddTransaction(Tx(incoming, "2026-05-01", 2000, "DC- WIDGET CO LIMIT Salary"));
        Assert.Equal(2000, l.Book.Transactions.Income());
        Assert.Equal(0, l.Book.Transactions.Spent());
    }

    [Fact]
    public void A_refund_reduces_spending_where_it_was_spent()
    {
        var l = New(card);
        l.AddTransaction(Tx(card, "2026-05-01", -284, "PMT TO Gadget Place"));
        l.Recategorise(l.Book.Transactions[0], "hobbies", false);
        l.AddTransaction(Tx(card, "2026-05-05", 284, "D/C FROM Gadget Place"));
        Assert.Equal("hobbies", l.Book.Transactions[1].CategoryId);
        Assert.Equal(0, l.Book.Transactions.Spent());
    }

    [Fact]
    public void Resorting_never_changes_what_was_sorted_by_hand()
    {
        main.Number = "99-0001-0012345-02";
        var l = New(incoming, main);
        l.AddTransaction(Tx(incoming, "2026-05-01", -50, "To 99-0001-0012345-002"));
        l.Recategorise(l.Book.Transactions[0], "hobbies", false);
        l.SaveAndResort(main);
        Assert.Equal("hobbies", l.Book.Transactions[0].CategoryId);
    }
}
