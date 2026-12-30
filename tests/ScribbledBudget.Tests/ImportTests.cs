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

    // Invented figures in the layout of Simplicity's two exports.
    const string Loan = "\uFEFF\"Balance\",\"Date\",\"Notes\",\"Reference\",\"Value\",\"EffectiveDate\",\"Credit\",\"Debit\",\"Pay\",\"Int\",\"type\"\n"
        + "\"900.5\",\"2026-05-06T00:00:00Z\",\"Payment\",\"Payment\",\"-110\",\"2026-05-06T00:00:00Z\",\"-110\",\"\",\"-110\",\"\",\"homeLoan\"\n"
        + "\"1010.5\",\"2026-05-05T00:00:00Z\",\"Interest at 4.55%\",\"Interest\",\"10.5\",\"2026-05-05T00:00:00Z\",\"\",\"10.5\",\"\",\"10.5\",\"homeLoan\"";
    const string Fund = "TransactionSourceType,Units,Price,EffectiveDate,TransactionDisplayName,TransactionTypeDescription,TransactionDescription,Value,key,Amount,type\n"
        + "Provider,-10.5,2.0011,2026-05-12 0:00:00,Withdrawal,RED,,-21.01,k2,-21.01,default\nProvider,100,1.5,2026-05-05T00:00:00,Contribution,APP,Direct Credit,150,k1,150,default";

    [Fact]
    public void Reads_a_home_loan_export_from_the_borrowers_side()
    {
        var r = CsvImport.Parse(Loan);
        Assert.Empty(r.Problems);
        Assert.Equal((-900.5m, AccountType.Mortgage), (r.StatementBalance, r.Type));
        Assert.Equal([(D("2026-05-06"), 110m, "Payment", ""), (D("2026-05-05"), -10.5m, "Interest at 4.55%", "Interest")], r.Rows.Select(x => (x.Date, x.Amount, x.Payee, x.Memo)));
    }

    [Fact]
    public void Reads_an_investment_fund_export_and_values_it()
    {
        var r = CsvImport.Parse(Fund);
        Assert.Empty(r.Problems);
        Assert.Equal((179.10m, AccountType.Investment), (r.StatementBalance, r.Type)); // 89.5 units at 2.0011
        Assert.Equal([(D("2026-05-12"), -21.01m, "Withdrawal", "k2"), (D("2026-05-05"), 150m, "Contribution", "k1")], r.Rows.Select(x => (x.Date, x.Amount, x.Payee, x.BankId)));
    }

    [Fact]
    public void Loan_and_fund_histories_do_not_change_spending_or_income()
    {
        Account main = Acc("Main"), loan = Acc("Loan", AccountType.Mortgage), fund = Acc("Fund", AccountType.Investment);
        var l = New(main, loan, fund);
        l.AddTransaction(Tx(main, "2026-05-05", -110, "SIMPLICITY INVE 99-0002-0000001-00"));
        l.AddTransaction(Tx(main, "2026-05-05", -150, "SIMPLICITY INVE 99-0002-0000001-00"));
        l.AddTransaction(Tx(main, "2026-05-06", -150, "Garage"));
        l.AddTransaction(Tx(main, "2026-05-13", 21.01m, "SIMPLICITY"));
        l.Import(l.Preview(loan, CsvImport.Parse(Loan)), -900.5m);
        l.Import(l.Preview(fund, CsvImport.Parse(Fund)), 179.10m);
        // The repayment is a cost, the garage bill isn't mistaken for the investment, and nothing counts as income.
        Assert.Equal(["mortgage", "investment", Categories.UnsortedOut, "transfer"], l.Book.Transactions.Where(t => t.AccountId == main.Id).Select(t => t.CategoryId));
        Assert.Equal((260m, 0m), (l.Book.Transactions.Spent(), l.Book.Transactions.Income()));
        Assert.Equal((-900.5m, 179.10m), (l.Book.BalanceOf(loan), l.Book.BalanceOf(fund)));
        Assert.Equal(("", ""), (loan.Number, fund.Number));
    }

    [Fact]
    public void Same_amount_on_the_same_day_does_not_make_a_payment_an_investment()
    {
        Account main = Acc("Main"), fund = Acc("Fund", AccountType.Investment);
        var l = New(main, fund);
        l.AddTransaction(Tx(main, "2026-05-05", -600, "A Friend 99-0003-0000002-00"));
        l.AddTransaction(Tx(fund, "2026-05-05", 600, "Contribution"));
        Assert.Equal(600, l.Book.Transactions.Spent());
    }

    [Fact]
    public void Fund_withdrawal_does_not_hide_a_payment_of_the_same_size()
    {
        Account main = Acc("Main"), save = Acc("Rainy day");
        var l = New(main, save);
        l.AddTransaction(Tx(save, "2026-05-18", 700, "SIMPLICITY IF AP"));
        l.AddTransaction(Tx(main, "2026-05-19", -700, "A Relative"));
        Assert.Equal(700, l.Book.Transactions.Spent());
    }

    [Fact]
    public void Pending_payment_is_replaced_when_it_settles()
    {
        var a = Acc("Main"); var l = New(a);
        l.Import(l.Preview(a, CsvImport.Parse("Date,Payee,Amount\n2026-04-03,POS PENDING CORNER SHOP,-5.00")), null);
        l.Import(l.Preview(a, CsvImport.Parse("Date,Payee,Amount\n2026-04-03,POS Corner Shop,-5.00")), null);
        Assert.Equal("POS Corner Shop", Assert.Single(l.Book.Transactions).Payee);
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
