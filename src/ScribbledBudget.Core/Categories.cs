namespace ScribbledBudget.Core;

public record Category(string Id, string Name, string Emoji, BudgetGroup Group, TxKind Kind, bool IsProperty = false);

public static class Categories
{
    public const string UnsortedOut = "unsorted-out", UnsortedIn = "unsorted-in", Transfer = "transfer",
        Mortgage = "mortgage", Groceries = "groceries", Work = "work-expenses", Rent = "rental-income", Subscriptions = "subscriptions";

    public static readonly IReadOnlyList<Category> All =
    [
        new("salary", "Salary", "💼", BudgetGroup.Income, TxKind.Income),
        new(Rent, "Rental income", "🏡", BudgetGroup.Income, TxKind.Income, true),
        new("interest", "Interest", "🪙", BudgetGroup.Income, TxKind.Income),
        new("other-income", "Other income", "🎁", BudgetGroup.Income, TxKind.Income),

        new(Mortgage, "Mortgage", "🏠", BudgetGroup.Essentials, TxKind.Expense, true),
        new(Groceries, "Groceries", "🛒", BudgetGroup.Essentials, TxKind.Expense),
        new("utilities", "Power & water", "💡", BudgetGroup.Essentials, TxKind.Expense),
        new("phone", "Internet & phone", "📶", BudgetGroup.Essentials, TxKind.Expense),
        new("insurance", "Insurance", "☂️", BudgetGroup.Essentials, TxKind.Expense),
        new("house-insurance", "House insurance", "🛡️", BudgetGroup.Essentials, TxKind.Expense, true),
        new("shared-costs", "Shared costs", "🤝", BudgetGroup.Essentials, TxKind.Expense),
        new("rates", "Rates", "🏛️", BudgetGroup.Essentials, TxKind.Expense, true),
        new("health", "Health", "🩺", BudgetGroup.Essentials, TxKind.Expense),
        new("bank-fees", "Bank fees & tax", "🏦", BudgetGroup.Essentials, TxKind.Expense),

        new("eating-out", "Eating out", "🍜", BudgetGroup.Lifestyle, TxKind.Expense),
        new("coffee", "Coffee & drinks", "☕", BudgetGroup.Lifestyle, TxKind.Expense),
        new("snacks", "Snacks", "🍫", BudgetGroup.Lifestyle, TxKind.Expense),
        new("entertainment", "Entertainment", "🎬", BudgetGroup.Lifestyle, TxKind.Expense),
        new("shopping", "Shopping", "🛍️", BudgetGroup.Lifestyle, TxKind.Expense),
        new("travel", "Travel", "✈️", BudgetGroup.Lifestyle, TxKind.Expense),

        new("petrol", "Petrol", "⛽", BudgetGroup.Transport, TxKind.Expense),
        new("vehicle", "Vehicle", "🔧", BudgetGroup.Transport, TxKind.Expense),
        new("transit", "Bus, taxi & parking", "🚌", BudgetGroup.Transport, TxKind.Expense),

        new("repairs", "Repairs & maintenance", "🛠️", BudgetGroup.Household, TxKind.Expense, true),
        new("improvements", "Home improvements", "🎨", BudgetGroup.Household, TxKind.Expense, true),
        new("garden", "Garden", "🌿", BudgetGroup.Household, TxKind.Expense),
        new("supplies", "Household supplies", "🧺", BudgetGroup.Household, TxKind.Expense),

        new("personal-care", "Personal care", "🧴", BudgetGroup.Personal, TxKind.Expense),
        new("gifts", "Gifts & donations", "💝", BudgetGroup.Personal, TxKind.Expense),
        new("pets", "Pets", "🐾", BudgetGroup.Personal, TxKind.Expense),
        new("fitness", "Fitness", "🏃", BudgetGroup.Personal, TxKind.Expense),
        new("hobbies", "Hobbies", "🎲", BudgetGroup.Personal, TxKind.Expense),
        new(Subscriptions, "Subscriptions", "🔁", BudgetGroup.Personal, TxKind.Expense),

        new("investment", "Investing", "📈", BudgetGroup.Investments, TxKind.Investment),
        // Neither spending nor income: you pay, then work pays you back.
        new(Work, "Work expenses", "🧾", BudgetGroup.Other, TxKind.Transfer),
        new(Transfer, "Transfer", "↔️", BudgetGroup.Other, TxKind.Transfer),
        new(UnsortedOut, "Unsorted spending", "❔", BudgetGroup.Other, TxKind.Expense),
        new(UnsortedIn, "Unsorted deposit", "❔", BudgetGroup.Other, TxKind.Unsorted),
    ];

    static readonly Dictionary<string, Category> ById = All.ToDictionary(c => c.Id);
    public static Category Get(string id) => ById.GetValueOrDefault(id) ?? ById[UnsortedOut];
    public static bool IsUnsorted(string id) => id is UnsortedOut or UnsortedIn;
}
