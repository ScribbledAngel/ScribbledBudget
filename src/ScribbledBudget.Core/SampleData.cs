namespace ScribbledBudget.Core;

/// <summary>An invented household for looking around the app. Nothing here is real.</summary>
public static class SampleData
{
    public static Book Create(DateOnly today)
    {
        var rnd = new Random(7);
        var book = new Book { Settings = new() { IsSample = true, PayFrequency = Frequency.Fortnightly } };
        Account main = new() { Name = "Main account", Type = AccountType.Everyday, IncludeInSpendable = true },
            card = new() { Name = "Everyday spending", Type = AccountType.Everyday, IncludeInSpendable = true },
            save = new() { Name = "Rainy day", Type = AccountType.Savings, IncludeInSpendable = true },
            fund = new() { Name = "Growth fund", Type = AccountType.Investment, OpeningBalance = 6200 },
            loan = new() { Name = "Home loan", Type = AccountType.Mortgage, OpeningBalance = -312_000, AnnualRate = 5.5m, Repayment = 980, RepaymentFrequency = Frequency.Fortnightly };
        book.Accounts.AddRange([main, card, save, fund, loan]);

        var start = today.MonthStart().AddMonths(-4);
        void Tx(Account a, DateOnly d, decimal amount, string payee, string category)
        {
            if (d > today || d < start) return;
            var t = new Transaction { AccountId = a.Id, Date = d, Amount = Money.Round(amount), Payee = payee };
            Classifier.Set(t, category, byUser: true);
            book.Transactions.Add(t);
        }

        // Pay was five days ago, so there is always a cycle in progress.
        var pay = today.AddDays(-5);
        book.Settings.Payday = pay;
        for (var d = pay; d >= start; d = d.AddDays(-14))
        {
            Tx(main, d, 2450, "Sample Employer", "salary");
            Tx(main, d.AddDays(1), -980, "Home loan payment", Categories.Mortgage);
            Tx(main, d.AddDays(1), -520, "Transfer to Everyday", Categories.Transfer);
            Tx(card, d.AddDays(1), 520, "Transfer from Main", Categories.Transfer);
            Tx(main, d.AddDays(2), -100, "Growth fund", "investment");
        }
        for (var m = start; m <= today; m = m.AddMonths(1))
        {
            Tx(main, m.AddDays(2), 900, "Flatmate rent", Categories.Rent);
            Tx(main, m.AddDays(9), -(150 + rnd.Next(0, 60)), "Power company", "utilities");
            Tx(main, m.AddDays(11), -89, "Fibre broadband", "phone");
            Tx(main, m.AddDays(14), -(m.AddMonths(1) > today ? 24.99m : 21.99m), "Movie streaming", Categories.Subscriptions);
            Tx(main, m.AddDays(16), -17.99m, "Music streaming", Categories.Subscriptions);
            Tx(main, m.AddDays(19), -142, "House insurance", "house-insurance");
            Tx(main, m.AddDays(22), -rnd.Next(30, 160), "Hardware store", "repairs");
        }
        string[] cafes = ["Corner Cafe", "Noodle House", "Pizza Night", "Sushi Bar"];
        for (var d = start; d <= today; d = d.AddDays(1))
        {
            if (d.DayOfWeek == DayOfWeek.Saturday) Tx(card, d, -rnd.Next(80, 125), "Supermarket", Categories.Groceries);
            if (d.DayOfWeek == DayOfWeek.Wednesday) Tx(card, d, -rnd.Next(18, 40), "Supermarket", Categories.Groceries);
            if (d.DayOfWeek is DayOfWeek.Friday or DayOfWeek.Tuesday && rnd.Next(4) > 0) Tx(card, d, -rnd.Next(12, 38), cafes[rnd.Next(4)], "eating-out");
            if (d.DayNumber % 13 == 0) Tx(card, d, -rnd.Next(55, 85), "Petrol station", "petrol");
            if (d.DayNumber % 17 == 0) Tx(card, d, -rnd.Next(20, 90), "Homeware shop", "shopping");
            if (d.DayNumber % 23 == 0) Tx(card, d, -rnd.Next(15, 45), "Hobby shop", "hobbies");
        }
        Tx(card, today.AddDays(-3), -42.50m, "Mystery merchant", Categories.UnsortedOut);

        foreach (var (c, limit) in new[] { (Categories.Mortgage, 2200m), (Categories.Groceries, 580m), ("utilities", 200m), ("phone", 90m), ("house-insurance", 145m),
            ("eating-out", 180m), ("shopping", 120m), ("petrol", 170m), ("repairs", 120m), (Categories.Subscriptions, 45m), ("hobbies", 60m) })
            book.Budgets.Add(new() { CategoryId = c, MonthlyLimit = limit });

        Bill B(string name, decimal amount, int day, string category)
        {
            var due = new DateOnly(today.Year, today.Month, day);
            if (due <= today) due = due.AddMonths(1);
            return new() { Name = name, MatchText = name, Amount = amount, NextDue = due, AnchorDay = day, CategoryId = category, AccountId = main.Id };
        }
        book.Bills.AddRange([B("Power company", 180, 10, "utilities"), B("Fibre broadband", 89, 12, "phone"), B("House insurance", 142, 20, "house-insurance"),
            new() { Name = "Home loan payment", MatchText = "Home loan payment", Amount = 980, Frequency = Frequency.Fortnightly, NextDue = pay.AddDays(15), CategoryId = Categories.Mortgage, AccountId = main.Id }]);

        Goal emergency = new() { Name = "Emergency fund", Emoji = "🛟", Target = 5000, WeeklyContribution = 40, Priority = 1 },
            pc = new() { Name = "Gaming PC", Emoji = "🖥️", Target = 3200, WeeklyContribution = 60, Priority = 2, TargetDate = today.AddMonths(8) },
            trip = new() { Name = "Holiday", Emoji = "🏝️", Target = 2400, WeeklyContribution = 25, Priority = 3 };
        book.Goals.AddRange([emergency, pc, trip]);
        for (var i = 3; i >= 0; i--)
            foreach (var g in new[] { emergency, pc, trip })
                book.Contributions.Add(new() { GoalId = g.Id, Date = today.AddDays(-28 * i - 2), Amount = g.WeeklyContribution * 4 });
        for (var i = 1; i <= 3; i++) book.Reviews.Add(new() { WeekEnding = Dates.LastSunday(today).AddDays(-7 * i) });

        // Choose opening balances so that today's balances look sensible.
        foreach (var (a, now) in new[] { (main, 2860.40m), (card, 214.75m), (save, 1850m) })
            a.OpeningBalance = now - book.Transactions.Where(t => t.AccountId == a.Id).Sum(t => t.Amount);
        return book;
    }
}
