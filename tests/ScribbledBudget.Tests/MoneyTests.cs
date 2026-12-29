using ScribbledBudget.Core;
using static ScribbledBudget.Tests.H;

namespace ScribbledBudget.Tests;

public class MoneyTests
{
    readonly Account main = Acc("Main", opening: 2000), save = Acc("Savings", AccountType.Savings, 500),
        loan = Acc("Mortgage", AccountType.Mortgage, -400_000), fund = Acc("Fund", AccountType.Investment, 9000);

    Ledger Setup(string payday = "2026-05-20")
    {
        var l = New(main, save, loan, fund);
        l.Save(new Settings { Payday = D(payday), PayFrequency = Frequency.Fortnightly });
        return l;
    }

    [Fact]
    public void Spendable_is_cash_less_bills_and_savings()
    {
        var l = Setup();
        l.Save(new Bill { Name = "Mortgage", Amount = 900, NextDue = D("2026-05-15"), AnchorDay = 15 },
               new Bill { Name = "After payday", Amount = 777, NextDue = D("2026-05-20"), AnchorDay = 20 });
        var g = new Goal { Name = "PC", Target = 3000, WeeklyContribution = 50 };
        l.Save(g);
        l.Contribute(g, 400, D("2026-04-01")); // before this pay cycle
        l.Contribute(g, 30, D("2026-05-08"));  // during it
        var s = Money.Spendable(l.Book, D("2026-05-10"));
        Assert.Equal((2500m, 900m, 430m, 70m), (s.Cash, s.Bills, s.SetAside, s.PlannedSaving)); // 2 weeks x 50, less 30 done
        Assert.Equal(1100, s.Available);
    }

    [Fact]
    public void Overdue_and_repeating_bills_are_all_counted()
    {
        var l = Setup();
        l.Save(new Bill { Name = "Gym", Amount = 10, Frequency = Frequency.Weekly, NextDue = D("2026-05-04") });
        Assert.Equal(30, Money.Spendable(l.Book, D("2026-05-10")).Bills); // 4th (overdue), 11th, 18th
    }

    [Fact]
    public void Shortfall_is_shown_as_negative()
    {
        var l = Setup();
        l.Save(new Bill { Name = "Big", Amount = 3000, NextDue = D("2026-05-12") });
        Assert.Equal(-500, Money.Spendable(l.Book, D("2026-05-10")).Available);
    }

    [Fact]
    public void Goal_money_held_outside_spendable_accounts_is_not_subtracted_twice()
    {
        var l = Setup();
        var g = new Goal { Name = "House", Target = 9000, HeldInAccountId = fund.Id };
        l.Save(g); l.Contribute(g, 1000, D("2026-01-01"));
        Assert.Equal(2500, Money.Spendable(l.Book, D("2026-05-10")).Available);
    }

    [Fact]
    public void Paying_a_bill_leaves_spendable_unchanged_and_import_does_not_double_it()
    {
        var l = Setup(); var today = D("2026-05-10");
        var b = new Bill { Name = "Power", MatchText = "Genesis Energy", Amount = 150, NextDue = D("2026-05-11"), AnchorDay = 11, AccountId = main.Id, CategoryId = "utilities" };
        l.Save(b);
        var before = Money.Spendable(l.Book, today).Available;
        l.PayBill(b, today);
        Assert.Equal(before, Money.Spendable(l.Book, today).Available);
        l.Import(l.Preview(main, CsvImport.Parse("Date,Payee,Amount\n2026-05-11,GENESIS ENERGY,-150.00")), null);
        Assert.Equal(before, Money.Spendable(l.Book, today).Available);
        Assert.Equal(D("2026-06-11"), b.NextDue);
    }

    [Fact]
    public void Imported_payment_settles_its_bill_once()
    {
        var l = Setup();
        var b = new Bill { Name = "Netflix", Amount = 20, NextDue = D("2026-05-11"), AnchorDay = 11 };
        l.Save(b);
        l.AddTransaction(Tx(main, "2026-05-12", -20, "NETFLIX.COM"));
        Assert.Equal(D("2026-06-11"), b.NextDue);
    }

    [Theory]
    [InlineData("2026-05-20", "2026-05-10", "2026-05-06", "2026-05-20")]
    [InlineData("2026-01-07", "2026-05-13", "2026-05-13", "2026-05-27")] // today is payday: count to the next one
    public void Pay_cycle_rolls_forward_and_back(string known, string today, string start, string next)
    {
        var c = PayCycle.For(new() { Payday = D(known) }, D(today));
        Assert.Equal((D(start), D(next)), (c.Start, c.NextPayday));
    }

    [Fact]
    public void Month_end_dates_return_to_their_day() =>
        Assert.Equal(D("2026-03-31"), Frequency.Monthly.Next(Frequency.Monthly.Next(D("2026-01-31"), 31), 31));

    [Fact]
    public void Grocery_example_is_on_track()
    {
        var l = Setup();
        l.Save(new Budget { CategoryId = "groceries", MonthlyLimit = 600 });
        l.Put(main, "2026-06-10", -440, "Shop", "groceries");
        l.Put(main, "2026-06-11", 20, "Shop refund", "groceries");
        var line = Assert.Single(Money.Month(l.Book, D("2026-06-22")).Lines);
        Assert.Equal((420m, 8, Pace.OnTrack), (line.Spent, line.DaysLeft, line.Pace));
        Assert.Equal(22.5m, line.SafePerDay);
    }

    [Fact]
    public void Lump_sum_bills_are_not_extrapolated()
    {
        var l = Setup();
        l.Save(new Budget { CategoryId = "mortgage", MonthlyLimit = 900 }, new Bill { Name = "Mortgage", CategoryId = "mortgage", Amount = 900, NextDue = D("2026-07-01"), AnchorDay = 1 });
        l.Put(main, "2026-06-01", -900, "Mortgage", "mortgage");
        Assert.Equal(900, Money.Month(l.Book, D("2026-06-02")).Lines[0].Projected);
        l.Save(new Budget { Id = l.Book.Budgets[0].Id, CategoryId = "mortgage", MonthlyLimit = 1400 });
        Assert.Equal(0, Money.Month(l.Book, D("2026-06-02")).Flex); // spare mortgage budget isn't fun money
    }

    [Fact]
    public void Property_cash_flow_uses_only_property_transactions()
    {
        var l = Setup();
        l.Put(main, "2026-06-01", 2000, "Tenant", "rental-income"); l.Put(main, "2026-06-02", -1500, "Loan", "mortgage"); l.Put(main, "2026-06-03", -90, "Food", "groceries");
        Assert.Equal(500, Money.Property(l.Book, D("2026-06-20"))[^1].Net);
    }

    [Fact]
    public void Deleting_an_account_releases_what_pointed_at_it()
    {
        var l = Setup();
        l.AddTransaction(Tx(main, "2026-05-01", -200, "transfer")); l.AddTransaction(Tx(save, "2026-05-01", 200, "transfer"));
        l.Save(new Bill { Name = "x", AccountId = save.Id });
        l.DeleteAccount(save);
        Assert.Null(Assert.Single(l.Book.Transactions).TransferPairId);
        Assert.Null(l.Book.Bills[0].AccountId);
    }
}

public class ReminderTests
{
    [Fact]
    public void Reminds_the_day_before_and_keeps_details_private_when_locked()
    {
        var b = new Book { Accounts = { Acc("Main", opening: 500) }, Bills = { new() { Name = "Power", Amount = 150, NextDue = D("2026-05-12"), AnchorDay = 12 } } };
        Assert.Empty(Reminders.For(b, D("2026-05-09"), false));
        var r = Assert.Single(Reminders.For(b, D("2026-05-11"), false));
        Assert.Equal("Power is due tomorrow", r.Title);
        Assert.Contains("$150.00", r.Body);
        var hidden = Assert.Single(Reminders.For(b, D("2026-05-11"), true));
        Assert.DoesNotContain("Power", hidden.Title + hidden.Body);
        Assert.DoesNotContain("150", hidden.Title + hidden.Body);
    }
}
