using ScribbledBudget.Core;

namespace ScribbledBudget.Tests;

class MemoryStore : IBookStore
{
    public Book Load() => new();
    public void Commit(IReadOnlyCollection<IEntity> save, IReadOnlyCollection<IEntity> delete) { }
    public void Replace(Book book) { }
}

static class H
{
    public static DateOnly D(string s) => DateOnly.ParseExact(s, "yyyy-MM-dd");
    public static Ledger New(params Account[] accounts) { var l = new Ledger(new MemoryStore()); l.Save(accounts); return l; }
    public static Account Acc(string name, AccountType type = AccountType.Everyday, decimal opening = 0) =>
        new() { Name = name, Type = type, OpeningBalance = opening, IncludeInSpendable = Account.SpendableByDefault(type) };
    public static Transaction Tx(Account a, string date, decimal amount, string payee, string memo = "") =>
        new() { AccountId = a.Id, Date = D(date), Amount = amount, Payee = payee, Memo = memo };
    /// <summary>Adds an already classified transaction directly.</summary>
    public static Transaction Put(this Ledger l, Account a, string date, decimal amount, string payee, string category)
    {
        var t = Tx(a, date, amount, payee);
        Classifier.Set(t, category);
        l.Save(t);
        return t;
    }
}
