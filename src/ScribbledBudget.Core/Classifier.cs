using System.Text.RegularExpressions;

namespace ScribbledBudget.Core;

/// <summary>Decides what a transaction is. Anything the user classified by hand is left alone.</summary>
public static partial class Classifier
{
    static Rule R(string text, string category, Direction dir = Direction.Out) =>
        new() { Contains = text, CategoryId = category, Direction = dir, IsUser = false };

    /// <summary>Starter rules for common New Zealand payees. User rules always come first.</summary>
    public static readonly IReadOnlyList<Rule> BuiltIn = new[]
    {
        // Simplicity labels its home loan debits "FHM"; anything else sent there is investing. Money coming back is your own.
        R("fhm", Categories.Mortgage), R("fhmf", Categories.Mortgage), R("simplicity", "investment"), R("simplicity", Categories.Transfer, Direction.In),
        R("salary", "salary", Direction.In), R("wages", "salary", Direction.In), R("payroll", "salary", Direction.In),
        R("rent", Categories.Rent, Direction.In), R("owner payrun", Categories.Rent, Direction.In), // how property managers pay landlords
        R("interest", "interest", Direction.In),
        R("home loan", Categories.Mortgage), R("loan pymnt", Categories.Mortgage), R("rates", "rates"), R("mortgage", Categories.Mortgage),
        R("countdown", "groceries"), R("woolworths", "groceries"), R("pak n save", "groceries"), R("paknsave", "groceries"),
        R("pak'nsave", "groceries"), R("new world", "groceries"), R("four square", "groceries"), R("freshchoice", "groceries"),
        R("supervalue", "groceries"), R("fresh choice", "groceries"),
        R("genesis energy", "utilities"), R("mercury", "utilities"), R("contact energy", "utilities"), R("meridian", "utilities"),
        R("electric kiwi", "utilities"), R("powershop", "utilities"), R("frank energy", "utilities"), R("watercare", "utilities"),
        R("spark", "phone"), R("one nz", "phone"), R("2degrees", "phone"), R("skinny", "phone"), R("orcon", "phone"),
        R("council", "rates"), R("house insurance", "house-insurance"), R("insurance", "insurance"),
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
        // Employers paying back an expense claim. Not income.
        R("exp cl", Categories.Work, Direction.In), R("expense claim", Categories.Work, Direction.In), R("expenses claim", Categories.Work, Direction.In), R("reimburse", Categories.Work, Direction.In),
        // Banks cut long names short, hence "counci".
        R("city counci", "rates"), R("district counci", "rates"),
        R("southern cross pet", "pets"), R("vet", "pets"), R("animates", "pets"), R("petstock", "pets"), R("pet insurance", "pets"),
        R("pb tech", "shopping"), R("savemart", "shopping"), R("op shop", "shopping"), R("look sharp", "shopping"), R("vending direct", "eating-out"),
        // Supermarkets sell fuel, so this has to beat the shop's name.
        R("fuel", "petrol"), R("caltex", "petrol"), R("intercity", "transit"),
        R("supermarket", "groceries"), R("milkrun", "groceries"), R("bin inn", "groceries"),
        R("dairy", "snacks"), R("superette", "snacks"), R("starbucks", "coffee"), R("robert harris", "coffee"), R("liquor", "coffee"), R("coffee", "coffee"),
        R("subway", "eating-out"), R("noodle", "eating-out"), R("kebab", "eating-out"), R("dominos", "eating-out"), R("pita pit", "eating-out"), R("wendys", "eating-out"),
        R("popeyes", "eating-out"), R("st pierre", "eating-out"), R("thai", "eating-out"), R("tavern", "eating-out"), R("eatery", "eating-out"), R("steakhouse", "eating-out"),
        R("glassons", "shopping"), R("noel leeming", "shopping"), R("aliexpress", "shopping"), R("whitcoulls", "shopping"), R("spotlight", "hobbies"),
        R("anytimefitness", "fitness"), R("anytime fitness", "fitness"), R("ring basic", Categories.Subscriptions), R("github", Categories.Subscriptions),
        R("just cuts", "personal-care"), R("chemist warehouse", "personal-care"), R("lotto", "gifts"),
        R("regional c", "rates"), R("district c", "rates"), R("typo", "shopping"), R("afterpay", "shopping"), R("lush", "personal-care"), R("mylotto", "gifts"),
        R("ezypay", "fitness"), R("events cinemas", "entertainment"), R("tax on interest", "bank-fees"), R("withholding tax", "bank-fees"), R("offshoreservicemargins", "bank-fees"), R("fee", "bank-fees"),
    }.OrderByDescending(r => r.Contains is "fhm" or "fhmf" or "mortgage" or "home loan" or "fuel").ThenByDescending(r => r.Contains.Length).ToList();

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

    /// <summary>Keeps the category for looking inside a shared account, but leaves it out of personal income and spending.</summary>
    public static void InPot(Transaction t) { t.Kind = TxKind.Transfer; t.IsProperty = false; }

    public static Rule? Match(Transaction t, IEnumerable<Rule> userRules)
    {
        var text = $"{t.Payee} {t.Memo}";
        // Longest text first, so "uber eats" beats "uber" and "mortgage top up" beats "mortgage".
        var user = userRules.OrderByDescending(r => r.Contains.Length).FirstOrDefault(Hits);
        // "Everything from my employer is salary" shouldn't swallow an expense claim that says it is one.
        if (user is { CategoryId: "salary" } && BuiltIn.FirstOrDefault(r => r.CategoryId == Categories.Work && Hits(r)) is { } claim) return claim;
        return user ?? BuiltIn.FirstOrDefault(Hits);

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

    public static void Classify(Transaction t, Account account, IReadOnlyCollection<Rule> userRules, Ownership? own = null)
    {
        if (t.IsUserClassified || t.TransferPairId is not null) return;

        // Money arriving in or leaving a loan or investment account is your own money moving, not income or spending.
        if (!account.IsCash) { Set(t, Categories.Transfer); return; }

        // A shared account is a pot. What you put in is your cost; what happens inside it, including other people's money, isn't yours alone.
        if (account.IsShared) { Set(t, Match(t, userRules)?.CategoryId ?? Categories.Transfer); InPot(t); return; }

        var rule = Match(t, userRules);
        if (rule is not { IsUser: true } && own?.IsWithMyself(t) == true)
        {
            // Paying your own mortgage or loan account is a real cost; moving money anywhere else of yours isn't.
            var to = own.Names(t);
            Set(t, to is { IsShared: true, IsCash: true } ? own.SharedCost : t.Amount < 0 && to is { Type: AccountType.Mortgage } ? Categories.Mortgage : Categories.Transfer);
            return;
        }
        if (rule is not null) { Set(t, rule.CategoryId); return; }

        if (TransferWords().IsMatch($"{t.Payee} {t.Memo}") && own?.IsOthers(t) != true) { Set(t, Categories.Transfer); return; }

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
        var own = new Ownership(book);
        var open = book.Transactions.Where(t => t.TransferPairId is null && !t.IsUserClassified && t.Amount != 0 && accounts.ContainsKey(t.AccountId)).ToList();
        var deposits = open.Where(t => t.Amount > 0).ToLookup(t => t.Amount);

        var candidates =
            from o in open.Where(t => t.Amount < 0)
            from i in deposits[-o.Amount]
            let gap = Math.Abs(i.Date.DayNumber - o.Date.DayNumber)
            where i.AccountId != o.AccountId && gap <= 3 && Plausible(o, i, gap)
            orderby Into(o, i) is null, gap, o.Date // a payment already known to be a repayment or an investment gets first pick
            select (o, i);

        var changed = new List<Transaction>();
        foreach (var (o, i) in candidates)
        {
            if (o.TransferPairId is not null || i.TransferPairId is not null) continue;
            var (from, to) = (accounts[o.AccountId], accounts[i.AccountId]);
            Set(o, Into(o, i) ?? (to is { IsShared: true, IsCash: true } && !from.IsShared ? PotCost(i) : Categories.Transfer));
            Set(i, from is { IsShared: true, IsCash: true } && !to.IsShared && to.IsCash ? PotCost(o) : Categories.Transfer); // taking money back out reduces the cost
            if (from.IsShared) InPot(o);
            if (to.IsShared) InPot(i);
            o.TransferPairId = i.Id; i.TransferPairId = o.Id;
            changed.Add(o); changed.Add(i);
        }
        return changed;

        // The pot's own statement often says what a payment was for ("Rates") when yours only has your name.
        string PotCost(Transaction inPot) =>
            Match(new Transaction { Payee = inPot.Payee, Memo = inPot.Memo, Amount = -1 }, book.Rules) is { } r && Categories.Get(r.CategoryId).Kind == TxKind.Expense ? r.CategoryId : own.SharedCost;

        bool Plausible(Transaction o, Transaction i, int gap)
        {
            // Something a rule positively identified as spending or earnings stays that way.
            if (Into(o, i) is null && !Loose(o) && !Staging(o, i) || !Loose(i) || own.IsOthers(o) || own.IsOthers(i)) return false;
            // When a side says which account it means, believe it.
            if (own.Names(o) is { } to && to.Id != i.AccountId || own.Names(i) is { } from && from.Id != o.AccountId) return false;
            if (Into(o, i) is not null) return true;
            // Every line in a loan or fund reads as a transfer, so that side proves nothing: the bank side has to say so itself.
            if (!accounts[i.AccountId].IsCash) return Reads(o, accounts[i.AccountId]);
            if (!accounts[o.AccountId].IsCash) return Reads(i, accounts[o.AccountId]);
            // A withdrawal from a fund says where it came from, so it isn't the other half of an unexplained payment of the same size.
            if (Match(i, book.Rules) is { CategoryId: Categories.Transfer } && !Reads(o, accounts[i.AccountId])) return false;
            // Likewise a deposit into a shared account may be from the other owner.
            if (accounts[i.AccountId].IsShared) return Reads(o, accounts[i.AccountId]) || own.IsWithMyself(i);
            if (accounts[o.AccountId].IsShared) return Reads(i, accounts[o.AccountId]);
            return Reads(o, accounts[i.AccountId]) || Reads(i, accounts[o.AccountId]) || gap == 0;
        }
        // Landing in your mortgage proves a payment was a repayment, whatever the bank called it. It is still a real cost.
        string? Into(Transaction o, Transaction i) => o.CategoryId is Categories.Mortgage or "investment"
            ? accounts[i.AccountId].Type switch { AccountType.Mortgage => Categories.Mortgage, AccountType.Investment when o.CategoryId == "investment" => "investment", _ => null } : null;
        // Moving the mortgage money between your own cash accounts first: only the payment that reaches the lender is the cost.
        bool Staging(Transaction o, Transaction i) => o.CategoryId == Categories.Mortgage && accounts[i.AccountId].IsCash
            && i.CategoryId == Categories.Transfer && TransferWords().IsMatch(o.Payee) && TransferWords().IsMatch(i.Payee);
        static bool Loose(Transaction t) => t.CategoryId == Categories.Transfer || Categories.IsUnsorted(t.CategoryId);
        static bool Reads(Transaction t, Account other) =>
            t.CategoryId == Categories.Transfer || (other.Name.Length > 2 && ContainsWord($"{t.Payee} {t.Memo}", other.Name));
    }

    /// <summary>
    /// Works out an account's own number from the evidence: when payments quoting a number keep landing
    /// in the same tracked account, that number is that account's.
    /// </summary>
    public static bool LearnNumbers(Book book)
    {
        var own = new Ownership(book);
        var byId = book.Transactions.Where(t => t.TransferPairId is not null).ToDictionary(t => t.Id);
        var learned = false;
        foreach (var g in byId.Values.Where(t => t.Amount < 0 && byId.ContainsKey(t.TransferPairId!.Value))
            .Select(t => (n: AccountNumber.Find($"{t.Payee} {t.Memo}"), to: byId[t.TransferPairId!.Value].AccountId))
            .Where(x => x.n is not null).GroupBy(x => x.n!.Value))
        {
            var target = g.First().to;
            if (g.Count() < 2 || g.Any(x => x.to != target)) continue;
            var a = book.Accounts.FirstOrDefault(a => a.Id == target);
            // Loan and fund providers collect everyone's payments in one account, so that number isn't yours.
            if (a is null || !a.IsCash || a.Number != "" || book.Accounts.Any(x => AccountNumber.Find(x.Number) == g.Key)) continue;
            a.Number = g.Key.ToString();
            learned = true;
        }
        return learned;
    }

    /// <summary>A deposit from somewhere you recently paid at least that much is money coming back, not income.</summary>
    public static void MatchRefunds(Book book)
    {
        var spent = book.Transactions.Where(t => t.Kind == TxKind.Expense && t.Amount < 0).ToLookup(t => Analysis.PayeeKey(t.Payee));
        foreach (var t in book.Transactions.Where(t => t.CategoryId == Categories.UnsortedIn && !t.IsUserClassified))
        {
            var key = Analysis.PayeeKey(t.Payee);
            var from = key.Length < 3 ? null : spent[key].Where(s => s.Date <= t.Date && s.Date >= t.Date.AddDays(-90) && -s.Amount >= t.Amount).MaxBy(s => s.Date);
            if (from is null) continue;
            var property = from.IsProperty;
            Set(t, from.CategoryId);
            t.IsProperty = property;
        }
    }
}
