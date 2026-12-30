using System.Text.RegularExpressions;

namespace ScribbledBudget.Core;

/// <summary>A New Zealand account number. Suffix and base are compared without padding, because banks write them differently.</summary>
public readonly partial record struct AccountNumber(int Bank, int Branch, int Customer, int Suffix)
{
    [GeneratedRegex(@"(?<!\d)(\d{2})[- ](\d{4})[- ](\d{7,8})[- ](\d{2,4})(?!\d)")] private static partial Regex Pattern();
    [GeneratedRegex(@"Bank\s+(\d{1,2})\s*;\s*Branch\s+(\d{1,4})\s*;\s*Account\s+(\d{7,8})-(\d{2,4})", RegexOptions.IgnoreCase)] private static partial Regex Heading();

    public static AccountNumber? Find(string? text)
    {
        if (string.IsNullOrEmpty(text)) return null;
        var m = Pattern().Match(text);
        if (!m.Success) m = Heading().Match(text);
        return m.Success ? new(int.Parse(m.Groups[1].Value), int.Parse(m.Groups[2].Value), int.Parse(m.Groups[3].Value), int.Parse(m.Groups[4].Value)) : null;
    }

    /// <summary>The same customer at the same bank: only the suffix differs between one person's accounts.</summary>
    public bool SameCustomer(AccountNumber o) => (Bank, Branch, Customer) == (o.Bank, o.Branch, o.Customer);
    public override string ToString() => $"{Bank:00}-{Branch:0000}-{Customer:0000000}-{Suffix:00}";
}

/// <summary>An account number seen in statements that nobody has identified yet.</summary>
public record UnknownNumber(AccountNumber Number, int Count, decimal Out, decimal In, DateOnly Last);

/// <summary>Your own money went somewhere the app has no statement for, so any spending from there is invisible.</summary>
public record BlindSpot(string Name, decimal Moved, DateOnly? SeenUntil, Account? Account);

/// <summary>Works out whether the other side of a payment is you.</summary>
public class Ownership
{
    readonly List<(AccountNumber Number, Account Account)> _tracked = [];
    readonly HashSet<AccountNumber> _mine = [], _others = [];
    readonly List<string> _names;

    /// <summary>What paying into a shared account is for, when the payment doesn't say.</summary>
    public string SharedCost { get; }
    readonly HashSet<AccountNumber> _shared = [];

    public Ownership(Book book)
    {
        foreach (var a in book.Accounts)
            if (AccountNumber.Find(a.Number) is { } n) { _tracked.Add((n, a)); _mine.Add(n); if (a.IsShared) _shared.Add(n); }
        SharedCost = book.Accounts.Any(a => a.Type == AccountType.Mortgage && (a.IsShared || AccountNumber.Find(a.Number) is { } n && _shared.Any(n.SameCustomer))) ? Categories.Mortgage : "shared-costs";
        foreach (var s in book.Settings.MyNumbers) if (AccountNumber.Find(s) is { } n) _mine.Add(n);
        foreach (var s in book.Settings.OthersNumbers) if (AccountNumber.Find(s) is { } n) _others.Add(n);
        _names = book.Settings.MyNames.Split([',', '\n'], StringSplitOptions.RemoveEmptyEntries).Select(Letters).Where(n => n.Length >= 5).ToList();
    }

    static string Letters(string s) => new(s.Where(char.IsLetter).Select(char.ToUpperInvariant).ToArray());

    /// <summary>The tracked account a payment names by number, if there is one.</summary>
    public Account? Names(Transaction t) => AccountNumber.Find($"{t.Payee} {t.Memo}") is { } n ? _tracked.FirstOrDefault(x => x.Number == n).Account : null;

    public bool IsMine(AccountNumber n) => !_others.Contains(n) && (_mine.Contains(n) || _mine.Any(n.SameCustomer) && !_shared.Any(n.SameCustomer)); // a joint account's other suffixes may be the co-owner's
    public bool IsOthers(Transaction t) => AccountNumber.Find($"{t.Payee} {t.Memo}") is { } n && _others.Contains(n);

    public bool IsWithMyself(Transaction t)
    {
        // A number is firm evidence either way, so it outranks a name.
        if (AccountNumber.Find($"{t.Payee} {t.Memo}") is { } n) return IsMine(n);
        // On money going out, your name is often just the reference on a bill, so it proves nothing.
        if (t.Amount < 0) return false;
        var text = Letters(t.Payee);
        return _names.Any(text.Contains);
    }

    public List<UnknownNumber> Unknown(Book book) => book.Transactions
        .Where(t => Categories.IsUnsorted(t.CategoryId)).Select(t => (t, n: AccountNumber.Find($"{t.Payee} {t.Memo}"))).Where(x => x.n is { } n && !IsMine(n) && !_others.Contains(n))
        .GroupBy(x => x.n!.Value).Select(g => new UnknownNumber(g.Key, g.Count(), -g.Where(x => x.t.Amount < 0).Sum(x => x.t.Amount), g.Where(x => x.t.Amount > 0).Sum(x => x.t.Amount), g.Max(x => x.t.Date)))
        .OrderByDescending(u => u.Out + u.In).ToList();

    /// <summary>Transfers in the last year to an account of yours after its own statements run out.</summary>
    public List<BlindSpot> BlindSpots(Book book, DateOnly today)
    {
        var shared = book.Accounts.Where(a => a.IsShared).Select(a => a.Id).ToHashSet();
        var last = book.Transactions.GroupBy(t => t.AccountId).ToDictionary(g => g.Key, g => g.Max(t => t.Date));
        return book.Transactions.Where(t => t.Amount < 0 && !shared.Contains(t.AccountId) && t.CategoryId == Categories.Transfer && t.TransferPairId is null && t.Date > today.AddDays(-365))
            .Select(t => (t, n: AccountNumber.Find($"{t.Payee} {t.Memo}"), to: Names(t))).Where(x => x.n is { } n && IsMine(n))
            .Where(x => x.to is null || !last.TryGetValue(x.to.Id, out var seen) || x.t.Date > seen.AddDays(3))
            .GroupBy(x => x.n!.Value).Select(g =>
            {
                var a = g.First().to;
                return new BlindSpot(a?.Name ?? g.Key.ToString(), -g.Sum(x => x.t.Amount), a is not null && last.TryGetValue(a.Id, out var seen) ? seen : null, a);
            }).Where(b => b.Moved >= 100).OrderByDescending(b => b.Moved).ToList();
    }
}
