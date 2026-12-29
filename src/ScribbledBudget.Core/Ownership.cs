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

/// <summary>Works out whether the other side of a payment is you.</summary>
public class Ownership
{
    readonly List<(AccountNumber Number, Account Account)> _tracked = [];
    readonly HashSet<AccountNumber> _mine = [], _others = [];
    readonly List<string> _names;

    public Ownership(Book book)
    {
        foreach (var a in book.Accounts)
            if (AccountNumber.Find(a.Number) is { } n) { _tracked.Add((n, a)); _mine.Add(n); }
        foreach (var s in book.Settings.MyNumbers) if (AccountNumber.Find(s) is { } n) _mine.Add(n);
        foreach (var s in book.Settings.OthersNumbers) if (AccountNumber.Find(s) is { } n) _others.Add(n);
        _names = book.Settings.MyNames.Split([',', '\n'], StringSplitOptions.RemoveEmptyEntries).Select(Letters).Where(n => n.Length >= 5).ToList();
    }

    static string Letters(string s) => new(s.Where(char.IsLetter).Select(char.ToUpperInvariant).ToArray());

    /// <summary>The tracked account a payment names by number, if there is one.</summary>
    public Account? Names(Transaction t) => AccountNumber.Find($"{t.Payee} {t.Memo}") is { } n ? _tracked.FirstOrDefault(x => x.Number == n).Account : null;

    public bool IsMine(AccountNumber n) => !_others.Contains(n) && (_mine.Contains(n) || _mine.Any(n.SameCustomer));
    public bool IsOthers(Transaction t) => AccountNumber.Find($"{t.Payee} {t.Memo}") is { } n && _others.Contains(n);

    public bool IsWithMyself(Transaction t)
    {
        // A number is firm evidence either way, so it outranks a name.
        if (AccountNumber.Find($"{t.Payee} {t.Memo}") is { } n) return IsMine(n);
        var text = Letters(t.Payee);
        return _names.Any(text.Contains);
    }

    public List<UnknownNumber> Unknown(Book book) => book.Transactions
        .Select(t => (t, n: AccountNumber.Find($"{t.Payee} {t.Memo}"))).Where(x => x.n is { } n && !IsMine(n) && !_others.Contains(n))
        .GroupBy(x => x.n!.Value).Select(g => new UnknownNumber(g.Key, g.Count(), -g.Where(x => x.t.Amount < 0).Sum(x => x.t.Amount), g.Where(x => x.t.Amount > 0).Sum(x => x.t.Amount), g.Max(x => x.t.Date)))
        .OrderByDescending(u => u.Out + u.In).ToList();
}
