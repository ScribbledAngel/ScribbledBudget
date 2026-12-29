using ScribbledBudget.Core;
using static ScribbledBudget.Tests.H;

namespace ScribbledBudget.Tests;

public class ImportTests
{
    const string WithHeading = """
        Created date / time : 12 May 2026 / 10:11:12
        Bank 12; Branch 0000; Account 0000000-00 (Streamline)
        Ledger Balance : 1,234.56 as of 20260512
        Date,Unique Id,Tran Type,Cheque Number,Payee,Memo,Amount

        2026/05/01,2026050101,EFTPOS,,"PAK N SAVE","CARD 1234, FOOD",-82.10
        2026/05/02,2026050201,D/C,,"ACME LTD","SALARY",2600.00
        """;

    [Fact]
    public void Reads_a_statement_with_heading_lines()
    {
        var r = CsvImport.Parse(WithHeading);
        Assert.Empty(r.Problems);
        Assert.Equal(1234.56m, r.StatementBalance);
        Assert.Equal((D("2026-05-01"), -82.10m, "PAK N SAVE"), (r.Rows[0].Date, r.Rows[0].Amount, r.Rows[0].Payee));
        Assert.Contains("CARD 1234, FOOD", r.Rows[0].Memo);
        Assert.Equal(2, r.Rows.Count);
    }

    [Theory]
    [InlineData("Date,Amount,Other Party,Description,Reference\n03/04/2026,-12.50,Shop,EFTPOS,x")]
    [InlineData("Type,Details,Particulars,Code,Reference,Amount,Date\nVisa,Shop,,,,-12.50,3/04/2026")]
    [InlineData("Transaction Date,Description,Debit,Credit,Balance\n3 Apr 2026,Shop,12.50,,100.00")]
    [InlineData("\uFEFFDate,Payee,Amount\r\n2026-04-03,Shop,\"-$12.50\"\r\n")]
    [InlineData("Date,Payee,Amount\n03-Apr-26,Shop,(12.50)")]
    public void Copes_with_different_bank_layouts(string csv)
    {
        var row = Assert.Single(CsvImport.Parse(csv).Rows);
        Assert.Equal((D("2026-04-03"), -12.50m, "Shop"), (row.Date, row.Amount, row.Payee)); // 3 April, not 4 March
    }

    [Fact]
    public void Reports_bad_rows_by_line_and_keeps_the_good_ones()
    {
        var r = CsvImport.Parse("Date,Payee,Amount\n2026-04-03,Shop,-1.00\nnonsense,Shop,-2.00\n2026-04-04,Shop,abc");
        Assert.Single(r.Rows);
        Assert.Equal([3, 4], r.Problems.Select(p => p.Line));
    }

    [Fact]
    public void Unrecognised_file_gives_a_reason() => Assert.NotEmpty(CsvImport.Parse("hello\nworld").Problems);

    [Fact]
    public void Importing_twice_adds_nothing_but_identical_purchases_both_stay()
    {
        var a = Acc("Main"); var l = New(a);
        var csv = CsvImport.Parse("Date,Payee,Amount\n2026-04-03,Cafe,-5.00\n2026-04-03,Cafe,-5.00");
        l.Import(l.Preview(a, csv), null);
        Assert.Equal(2, l.Book.Transactions.Count);
        var again = l.Preview(a, csv);
        Assert.Equal((0, 2), (again.NewCount, again.RepeatCount));
        l.Import(again, null);
        Assert.Equal(-10, l.Book.BalanceOf(a));
    }

    [Fact]
    public void Imported_payment_replaces_the_one_typed_in()
    {
        var a = Acc("Main", opening: 100); var l = New(a);
        var typed = Tx(a, "2026-04-02", -5, "coffee with Sam");
        l.AddTransaction(typed);
        l.Recategorise(typed, "hobbies", false);
        l.Import(l.Preview(a, CsvImport.Parse("Date,Payee,Amount\n2026-04-03,CAFE 123,-5.00")), null);
        var t = Assert.Single(l.Book.Transactions);
        Assert.Equal(("CAFE 123", "hobbies"), (t.Payee, t.CategoryId));
        Assert.Equal(95, l.Book.BalanceOf(a));
    }

    [Fact]
    public void History_can_be_added_without_disturbing_a_known_balance()
    {
        var a = Acc("Main", opening: 1000); var l = New(a);
        l.Import(l.Preview(a, CsvImport.Parse("Date,Payee,Amount\n2026-04-03,Cafe,-5.00")), 1000);
        Assert.Equal(1000, l.Book.BalanceOf(a));
    }
}
