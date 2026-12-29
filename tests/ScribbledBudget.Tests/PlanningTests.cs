using ScribbledBudget.Core;
using static ScribbledBudget.Tests.H;

namespace ScribbledBudget.Tests;

public class PlanningTests
{
    readonly Account main = Acc("Main");

    [Theory]
    [InlineData(1000, 50, 20)]
    [InlineData(1000, 100, 10)]
    [InlineData(1001, 100, 11)]
    [InlineData(0, 0, 0)]
    public void Weeks_to_goal(decimal remaining, decimal weekly, int weeks) => Assert.Equal(weeks, Planning.WeeksToGoal(remaining, weekly));

    [Fact] public void No_saving_means_no_finish_date() => Assert.Null(Planning.WeeksToGoal(100, 0));

    [Fact]
    public void Recommended_weekly_reaches_target_on_time()
    {
        var l = New(main); var g = new Goal { Target = 1000, TargetDate = D("2026-03-12") };
        l.Save(g);
        Assert.Equal(100, Planning.RecommendedWeekly(l.Book, g, D("2026-01-01"))); // 70 days = 10 weeks
    }

    [Fact]
    public void Loan_matches_the_standard_formula()
    {
        // $300,000 at 6% over 30 years is $1,798.65 a month, with about $347,515 of interest.
        var p = Planning.PayOff(300_000, 6, 1798.65m, Frequency.Monthly, D("2026-01-01"));
        Assert.True(p.PaysOff);
        Assert.InRange(p.Payments, 360, 361);
        Assert.InRange(p.TotalInterest, 347_400, 347_600);
    }

    [Fact] public void Payment_below_interest_never_pays_off() => Assert.False(Planning.PayOff(300_000, 6, 1500, Frequency.Monthly, D("2026-01-01")).PaysOff);

    Ledger Year()
    {
        var l = New(main);
        for (var m = 1; m <= 5; m++)
        {
            l.Put(main, $"2026-{m:00}-05", m == 5 ? -25.99m : -21.99m, "NETFLIX.COM", "subscriptions");
            for (var d = 2; d <= 14; d += 4) l.Put(main, $"2026-{m:00}-{d:00}", m == 5 ? -50 : -25, $"SUSHI {m}{d}", "eating-out");
        }
        return l;
    }

    [Fact]
    public void Finds_subscriptions_and_price_rises()
    {
        var l = Year();
        var r = Assert.Single(Analysis.FindRecurring(l.Book, D("2026-05-15")));
        Assert.Equal((Frequency.Monthly, 25.99m), (r.Frequency, r.Amount));
        var insights = Analysis.Insights(l.Book, D("2026-05-15"));
        Assert.Contains(insights, i => i.Title == "NETFLIX.COM went up");
        Assert.Contains(insights, i => i.Title == "Eating out is up $100");
    }

    [Fact]
    public void Regular_petrol_stops_are_not_a_subscription()
    {
        var l = New(main);
        foreach (var d in new[] { "2026-05-01", "2026-05-08", "2026-05-15" }) l.Put(main, d, -60, "Petrol station", "petrol");
        Assert.Empty(Analysis.FindRecurring(l.Book, D("2026-05-16")));
    }

    [Fact] public void Cancelled_subscriptions_drop_off() => Assert.Empty(Analysis.FindRecurring(Year().Book, D("2026-07-20")));

    [Fact]
    public void Flags_only_genuinely_unusual_spending()
    {
        var l = Year();
        l.Put(main, "2026-05-15", -190, "NEW RESTAURANT", "eating-out");
        Assert.Equal("NEW RESTAURANT", Assert.Single(Analysis.Unusual(l.Book, D("2026-05-10"), D("2026-05-15"))).Payee);
    }

    [Fact]
    public void Weekly_review_covers_monday_to_sunday()
    {
        var r = Analysis.Review(Year().Book, D("2026-05-13")); // Wednesday
        Assert.Equal((D("2026-05-04"), D("2026-05-10")), (r.From, r.To));
        Assert.Equal(125.99m, r.Spent);
    }

    [Fact]
    public void A_mortgage_week_is_not_called_a_big_spending_week()
    {
        var l = New(main);
        foreach (var d in new[] { "2026-04-14", "2026-04-21", "2026-04-28", "2026-05-05" }) l.Put(main, d, -100, "Shop", "groceries");
        l.Put(main, "2026-05-06", -980, "Home loan", "mortgage");
        var r = Analysis.Review(l.Book, D("2026-05-10"));
        Assert.Equal((1080m, 100m, 100m), (r.Spent, r.Everyday, r.UsualEveryday));
    }

    [Fact]
    public void Streak_survives_until_the_week_is_missed()
    {
        var l = New(main);
        foreach (var d in new[] { "2026-05-03", "2026-05-10" }) l.CompleteReview(D(d));
        Assert.Equal(2, Habits.Streak(l.Book, D("2026-05-18"))); // 17th still open
        Assert.Equal(0, Habits.Streak(l.Book, D("2026-05-25"))); // 17th missed
    }

    [Fact]
    public void No_spend_days_stop_at_the_newest_data()
    {
        var l = New(main);
        l.Put(main, "2026-05-01", -10, "Cafe", "eating-out"); l.Put(main, "2026-05-04", -80, "Shop", "groceries");
        Assert.Equal(3, Habits.NoSpendDays(l.Book, D("2026-05-30")));
    }

    [Fact]
    public void Insights_cope_with_an_empty_book()
    {
        var b = new Book();
        Assert.Empty(Analysis.Insights(b, D("2026-05-30")));
        Assert.False(Analysis.Review(b, D("2026-05-30")).HasData);
        Assert.Equal(0, Money.Spendable(b, D("2026-05-30")).Available);
        Assert.NotEmpty(Habits.Achievements(b, D("2026-05-30")));
    }
}

public class SampleTests
{
    [Fact]
    public void Sample_household_works_on_any_day_of_the_year()
    {
        for (var d = D("2027-01-01"); d.Year == 2027; d = d.AddDays(1))
        {
            var b = SampleData.Create(d);
            Assert.True(Money.Spendable(b, d).Available > 0, d.ToString());
            Assert.NotEmpty(Analysis.Insights(b, d));
            Money.Month(b, d); Analysis.Review(b, d); Habits.Achievements(b, d); Habits.MonthlyChallenge(b, d);
        }
    }
}

public class TrackerIdeaTests
{
    readonly Account main = Acc("Main");

    [Fact]
    public void Payday_plan_spreads_bills_over_every_pay()
    {
        var l = New(main);
        Assert.Null(PaydayPlan.For(l.Book, D("2026-05-20")));
        foreach (var (d, a) in new[] { ("2026-04-01", 2000m), ("2026-04-15", 2000m), ("2026-04-29", 5000m) }) l.Put(main, d, a, "Work", "salary");
        l.Save(new Bill { Name = "Rates", Amount = 2600, Frequency = Frequency.Yearly, CategoryId = "rates" }, new Bill { Name = "Loan", Amount = 300, Frequency = Frequency.Weekly, CategoryId = "mortgage" },
            new Budget { CategoryId = "groceries", MonthlyLimit = 650 }, new Budget { CategoryId = "mortgage", MonthlyLimit = 1300 }, new Goal { Target = 1000, WeeklyContribution = 50 });
        var p = PaydayPlan.For(l.Book, D("2026-05-01"))!;
        Assert.Equal((2000m, 700m, 300m, 100m, 900m), (p.Pay, p.Bills, p.Everyday, p.Goals, p.Spare));
    }

    [Fact]
    public void Keyword_list_becomes_rules_and_reports_what_it_cannot_place()
    {
        var r = RuleList.Parse("Keyword,Category\nCORNER BAKERY,Snacks\nACME,Salary\nFluffy,Fluffy\n\"Old Pub \",\"Dining Out (Restaurants, Takeout)\"\n");
        Assert.Equal([("CORNER BAKERY", "snacks", Direction.Out), ("ACME", "salary", Direction.In), ("Old Pub", "eating-out", Direction.Out)], r.Rules.Select(x => (x.Contains, x.CategoryId, x.Direction)));
        Assert.Equal(["Fluffy"], r.UnknownCategories);
        var l = New(main);
        l.AddTransaction(Tx(main, "2026-05-01", -9, "OLD PUB 12"));
        Assert.Equal(1, l.AddRules(r.Rules));
        Assert.Equal(0, l.AddRules(RuleList.Parse("OLD PUB,Dining Out").Rules));
        Assert.Equal(3, l.Book.Rules.Count);
    }

    [Fact]
    public void History_leaves_out_transfers_and_averages_full_months()
    {
        var l = New(main);
        l.Put(main, "2026-03-01", 1000, "Work", "salary"); l.Put(main, "2026-03-05", -300, "Shop", "groceries"); l.Put(main, "2026-04-05", -100, "Shop", "groceries");
        l.Put(main, "2026-04-06", -5000, "Mine", "transfer"); l.Put(main, "2026-05-01", -70, "Shop", "groceries");
        var m = History.Months(l.Book, D("2026-05-10"));
        Assert.Equal([700m, -100m, -70m], m.Select(x => x.Left));
        Assert.Equal(200, Assert.Single(History.Averages(l.Book, D("2026-05-10"))).Average);
    }
}
