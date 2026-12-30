namespace ScribbledBudget.Core;

public enum AccountType { Everyday, Savings, Investment, Mortgage, Loan, Property }

/// <summary>What a transaction means for the budget. Only Income and Expense affect it.</summary>
public enum TxKind
{
    Income,
    Expense,
    /// <summary>Money moving between places you own.</summary>
    Transfer,
    Investment,
    /// <summary>A deposit nobody has explained yet. Never assumed to be income.</summary>
    Unsorted
}

public enum BudgetGroup { Essentials, Lifestyle, Transport, Household, Personal, Savings, Investments, Income, Other }

public enum Frequency { Weekly, Fortnightly, Monthly, Quarterly, Yearly }

public enum Direction { Any, In, Out }

public interface IEntity { Guid Id { get; } }

public class Account : IEntity
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "";
    public AccountType Type { get; set; }
    /// <summary>Balance before the first recorded transaction. Debts are negative.</summary>
    public decimal OpeningBalance { get; set; }
    public bool IncludeInSpendable { get; set; }
    /// <summary>Bank account number, so payments that quote it are recognised as your own money moving.</summary>
    public string Number { get; set; } = "";
    /// <summary>Loans only: annual interest rate as a percentage, e.g. 5.79.</summary>
    public decimal? AnnualRate { get; set; }
    public decimal? Repayment { get; set; }
    public Frequency RepaymentFrequency { get; set; } = Frequency.Fortnightly;
    /// <summary>For a loan with no statements, such as one from family: the name its payments go to in your other accounts.</summary>
    public string PaidTo { get; set; } = "";
    /// <summary>The day the balance was entered. Payments after it bring the balance down.</summary>
    public DateOnly? BalanceDate { get; set; }

    /// <summary>Your part of an account owned with someone else, as a percentage. Null means it is all yours.</summary>
    public decimal? SharePercent { get; set; }

    public bool IsShared => SharePercent is not null;
    public bool IsDebt => Type is AccountType.Mortgage or AccountType.Loan;
    public bool IsCash => Type is AccountType.Everyday or AccountType.Savings or AccountType.Property;
    public static bool SpendableByDefault(AccountType type) => type is AccountType.Everyday or AccountType.Savings;
}

public class Transaction : IEntity
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid AccountId { get; set; }
    public DateOnly Date { get; set; }
    /// <summary>Signed: money in is positive, money out is negative.</summary>
    public decimal Amount { get; set; }
    public string Payee { get; set; } = "";
    public string Memo { get; set; } = "";
    public string CategoryId { get; set; } = Categories.UnsortedOut;
    public TxKind Kind { get; set; } = TxKind.Expense;
    public bool IsProperty { get; set; }
    /// <summary>The user classified this by hand, so automation must leave it alone.</summary>
    public bool IsUserClassified { get; set; }
    /// <summary>Typed in rather than imported; a later import of the same payment replaces it.</summary>
    public bool IsManualEntry { get; set; }
    public Guid? TransferPairId { get; set; }
    /// <summary>Identity of the bank row this came from, used to skip repeats on re-import.</summary>
    public string ImportKey { get; set; } = "";
}

public class Rule : IEntity
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Contains { get; set; } = "";
    public Direction Direction { get; set; }
    public string CategoryId { get; set; } = "";
    /// <summary>User rules are checked before built-in ones.</summary>
    public bool IsUser { get; set; } = true;
}

public class Budget : IEntity
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string CategoryId { get; set; } = "";
    public decimal MonthlyLimit { get; set; }
}

public class Bill : IEntity
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "";
    public decimal Amount { get; set; }
    public Frequency Frequency { get; set; } = Frequency.Monthly;
    public DateOnly NextDue { get; set; }
    /// <summary>Day of month to return to after short months, so the 31st stays the 31st.</summary>
    public int AnchorDay { get; set; }
    public string CategoryId { get; set; } = Categories.UnsortedOut;
    public Guid? AccountId { get; set; }
    /// <summary>Text that identifies the payment in a bank statement.</summary>
    public string MatchText { get; set; } = "";
}

public class Goal : IEntity
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "";
    public string Emoji { get; set; } = "🌟";
    public decimal Target { get; set; }
    public DateOnly? TargetDate { get; set; }
    public decimal WeeklyContribution { get; set; }
    /// <summary>1 is the most important.</summary>
    public int Priority { get; set; } = 2;
    /// <summary>Where the money sits. Null means somewhere in your spendable accounts.</summary>
    public Guid? HeldInAccountId { get; set; }
    public bool IsFinished { get; set; }
}

/// <summary>Money set aside for a goal (positive) or taken back out (negative).</summary>
public class Contribution : IEntity
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid GoalId { get; set; }
    public DateOnly Date { get; set; }
    public decimal Amount { get; set; }
}

/// <summary>A completed weekly review, identified by the Sunday it covers.</summary>
public class Review : IEntity
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public DateOnly WeekEnding { get; set; }
}

public class Settings : IEntity
{
    public static readonly Guid FixedId = new("5c1bb1ed-0000-4000-8000-000000000001");
    public Guid Id { get; set; } = FixedId;
    /// <summary>Any known payday; later ones are worked out from it.</summary>
    public DateOnly? Payday { get; set; }
    public Frequency PayFrequency { get; set; } = Frequency.Fortnightly;
    public bool LockEnabled { get; set; }
    public bool RemindersEnabled { get; set; }
    public bool IsSample { get; set; }
    /// <summary>Names your own payments arrive under, comma separated.</summary>
    public string MyNames { get; set; } = "";
    /// <summary>Accounts that are yours but not tracked in the app.</summary>
    public List<string> MyNumbers { get; set; } = [];
    public List<string> OthersNumbers { get; set; } = [];
    /// <summary>Which version of the automatic sorting last ran over the book.</summary>
    public int SortedBy { get; set; }
    public decimal? PropertyValue { get; set; }
    public decimal? SellingCosts { get; set; }
}

/// <summary>Everything the app knows, held in memory.</summary>
public class Book
{
    public List<Account> Accounts { get; set; } = [];
    public List<Transaction> Transactions { get; set; } = [];
    public List<Rule> Rules { get; set; } = [];
    public List<Budget> Budgets { get; set; } = [];
    public List<Bill> Bills { get; set; } = [];
    public List<Goal> Goals { get; set; } = [];
    public List<Contribution> Contributions { get; set; } = [];
    public List<Review> Reviews { get; set; } = [];
    public Settings Settings { get; set; } = new();

    public decimal BalanceOf(Account a) => a is { IsDebt: true, PaidTo: not "", BalanceDate: { } from }
        ? FamilyLoan(a, from) : a.OpeningBalance + Transactions.Where(t => t.AccountId == a.Id).Sum(t => t.Amount);

    /// <summary>Adds daily interest up to each payment, then takes the payment off.</summary>
    decimal FamilyLoan(Account a, DateOnly from)
    {
        var owing = -a.OpeningBalance;
        foreach (var t in Transactions.Where(t => t.AccountId != a.Id && t.Amount < 0 && t.Date > from && Classifier.ContainsWord($"{t.Payee} {t.Memo}", a.PaidTo)).OrderBy(t => t.Date))
        {
            owing += owing * (a.AnnualRate ?? 0) / 100 * (t.Date.DayNumber - from.DayNumber) / 365 + t.Amount;
            from = t.Date;
        }
        return -Money.Round(owing);
    }
    /// <summary>Your part of the balance.</summary>
    public decimal MineIn(Account a) => Money.Round(BalanceOf(a) * (a.SharePercent ?? 100) / 100);
    public decimal SavedFor(Goal g) => Contributions.Where(c => c.GoalId == g.Id).Sum(c => c.Amount);
}
