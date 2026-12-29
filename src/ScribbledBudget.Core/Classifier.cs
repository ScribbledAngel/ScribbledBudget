using System.Text.RegularExpressions;

namespace ScribbledBudget.Core;

/// <summary>Decides what a transaction is. Anything the user classified by hand is left alone.</summary>
public static partial class Classifier
{
    static Rule R(string text, string category, Direction dir = Direction.Out) =>
        new() { Contains = text, CategoryId = category, Direction = dir, IsUser = false };

    /// <summary>Starter rules for common New Zealand payees. User rules always come first.</summary>
    public static readonly IReadOnlyList<Rule> BuiltIn =
    [
        // Money sent to Simplicity is a loan repayment; money coming back is your own money moving.
        R("simplicity", Categories.Mortgage), R("simplicity", Categories.Transfer, Direction.In),
        R("salary", "salary", Direction.In), R("wages", "salary", Direction.In), R("payroll", "salary", Direction.In),
        R("rent", Categories.Rent, Direction.In), R("interest", "interest", Direction.In),
        R("home loan", Categories.Mortgage), R("mortgage", Categories.Mortgage),
        R("countdown", "groceries"), R("woolworths", "groceries"), R("pak n save", "groceries"), R("paknsave", "groceries"),
        R("pak'nsave", "groceries"), R("new world", "groceries"), R("four square", "groceries"), R("freshchoice", "groceries"),
        R("supervalue", "groceries"), R("fresh choice", "groceries"),
        R("genesis energy", "utilities"), R("mercury", "utilities"), R("contact energy", "utilities"), R("meridian", "utilities"),
        R("electric kiwi", "utilities"), R("powershop", "utilities"), R("frank energy", "utilities"), R("watercare", "utilities"),
        R("spark", "phone"), R("one nz", "phone"), R("2degrees", "phone"), R("skinny", "phone"), R("orcon", "phone"),
        R("council", "rates"), R("house insurance", "house-insurance"),
        R("ami insurance", "insurance"), R("state insurance", "insurance"), R("tower insurance", "insurance"), R("aa insurance", "insurance"),
        R("pharmacy", "health"), R("chemist", "health"), R("medical", "health"), R("dental", "health"), R("dentist", "health"),
        R("uber eats", "eating-out"), R("ubereats", "eating-out"), R("mcdonald", "eating-out"), R("kfc", "eating-out"),
        R("burger", "eating-out"), R("pizza", "eating-out"), R("sushi", "eating-out"), R("cafe", "eating-out"),
        R("restaurant", "eating-out"), R("takeaway", "eating-out"), R("bakery", "eating-out"), R("doordash", "eating-out"),
        R("event cinemas", "entertainment"), R("hoyts", "entertainment"), R("ticketek", "entertainment"), R("ticketmaster", "entertainment"),
        R("the warehouse", "shopping"), R("kmart", "shopping"), R("farmers", "shopping"), R("briscoes", "shopping"), R("trade me", "shopping"),
        R("air new zealand", "travel"), R("jetstar", "travel"), R("booking.com", "travel"), R("airbnb", "travel"),
        R("z energy", "petrol"), R("bp connect", "petrol"), R("bp 2go", "petrol"), R("mobil", "petrol"), R("gull", "petrol"), R("waitomo", "petrol"), R("npd", "petrol"),
        R("vtnz", "vehicle"), R("nzta", "vehicle"), R("repco", "vehicle"), R("supercheap", "vehicle"),
        R("uber", "transit"), R("parking", "transit"), R("wilson park", "transit"),
        R("bunnings", "supplies"), R("mitre 10", "supplies"), R("plumb", "repairs"), R("kings plant", "garden"),
        R("les mills", "fitness"), R("cityfitness", "fitness"), R("city fitness", "fitness"), R("gym", "fitness"),
        R("netflix", Categories.Subscriptions), R("spotify", Categories.Subscriptions), R("disney", Categories.Subscriptions),
        R("neon", Categories.Subscriptions), R("youtube", Categories.Subscriptions), R("microsoft", Categories.Subscriptions),
        R("apple.com", Categories.Subscriptions), R("claude", Categories.Subscriptions), R("openai", Categories.Subscriptions),
        R("sharesies", "investment"), R("kernel wealth", "investment"), R("investnow", "investment"),
        R("sharesies", Categories.Transfer, Direction.In), R("kernel wealth", Categories.Transfer, Direction.In),
    ];

    [GeneratedRegex(@"\b(transfer|tfr|trf|xfer|internal)\b", RegexOptions.IgnoreCase)]
    private static partial Regex TransferWords();

    public static void Set(Transaction t, string categoryId, bool byUser = false)
    {
        var c = Categories.Get(categoryId);
        t.CategoryId = c.Id;
        t.Kind = c.Kind;
        t.IsProperty = c.IsProperty;
        t.IsUserClassified = byUser;
    }

    public static Rule? Match(Transaction t, IEnumerable<Rule> userRules)
    {
        var text = $"{t.Payee} {t.Memo}";
        // Longest text first, so "uber eats" beats "uber" and "mortgage top up" beats "mortgage".
        return userRules.OrderByDescending(r => r.Contains.Length).FirstOrDefault(Hits)
            ?? BuiltIn.OrderByDescending(r => r.Contains.Length).FirstOrDefault(Hits);

        bool Hits(Rule r) => r.Contains.Length > 0
            && (r.Direction == Direction.Any || (r.Direction == Direction.In) == (t.Amount > 0))
            && ContainsWord(text, r.Contains);
    }

    /// <summary>Matches only at the start of a word, so "rent" does not match "Current" and "neon" is not found in "Someone On".</summary>
    public static bool ContainsWord(string text, string find)
    {
        find = find.Trim();
        if (find.Length == 0) return false;
        for (var i = text.IndexOf(find, StringComparison.OrdinalIgnoreCase); i >= 0; i = text.IndexOf(find, i + 1, StringComparison.OrdinalIgnoreCase))
        {
            var end = i + find.Length;
            // Short words must match whole ("rent" is not "Rentokil"); longer ones may be prefixes ("mcdonald" / "McDonalds").
            if ((i == 0 || !char.IsLetterOrDigit(text[i - 1]))
                && (find.Length > 5 || end == text.Length || !char.IsLetter(text[end]))) return true;
        }
        return false;
    }

    public static void Classify(Transaction t, Account account, IReadOnlyCollection<Rule> userRules)
    {
        if (t.IsUserClassified || t.TransferPairId is not null) return;

        if (Match(t, userRules) is { } rule) { Set(t, rule.CategoryId); return; }

        // Money arriving in or leaving a loan or investment account is your own money moving, not income or spending.
        if (!account.IsCash || TransferWords().IsMatch($"{t.Payee} {t.Memo}")) { Set(t, Categories.Transfer); return; }

        Set(t, t.Amount > 0 ? Categories.UnsortedIn : Categories.UnsortedOut);
    }

    /// <summary>
    /// Pairs equal and opposite movements between two of your accounts within three days.
    /// A coincidence in amounts is not enough: a side must read like a transfer, name the other account,
    /// or both sides must be unexplained and on the same day.
    /// </summary>
    public static List<Transaction> PairTransfers(Book book)
    {
        var accounts = book.Accounts.ToDictionary(a => a.Id);
        var open = book.Transactions.Where(t => t.TransferPairId is null && !t.IsUserClassified && t.Amount != 0 && accounts.ContainsKey(t.AccountId)).ToList();
        var deposits = open.Where(t => t.Amount > 0).ToLookup(t => t.Amount);

        var candidates =
            from o in open.Where(t => t.Amount < 0)
            from i in deposits[-o.Amount]
            let gap = Math.Abs(i.Date.DayNumber - o.Date.DayNumber)
            where i.AccountId != o.AccountId && gap <= 3 && Plausible(o, i, gap)
            orderby gap, o.Date
            select (o, i);

        var changed = new List<Transaction>();
        foreach (var (o, i) in candidates)
        {
            if (o.TransferPairId is not null || i.TransferPairId is not null) continue;
            Set(o, Categories.Transfer); Set(i, Categories.Transfer);
            o.TransferPairId = i.Id; i.TransferPairId = o.Id;
            changed.Add(o); changed.Add(i);
        }
        return changed;

        bool Plausible(Transaction o, Transaction i, int gap)
        {
            // Something a rule positively identified as spending or earnings stays that way.
            if (!Loose(o) || !Loose(i)) return false;
            return Reads(o, accounts[i.AccountId]) || Reads(i, accounts[o.AccountId]) || gap == 0;
        }
        static bool Loose(Transaction t) => t.Kind == TxKind.Transfer || Categories.IsUnsorted(t.CategoryId);
        static bool Reads(Transaction t, Account other) =>
            t.Kind == TxKind.Transfer || (other.Name.Length > 2 && ContainsWord($"{t.Payee} {t.Memo}", other.Name));
    }
}
