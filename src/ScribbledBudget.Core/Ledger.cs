namespace ScribbledBudget.Core;

/// <summary>Persists changes. A batch is saved completely or not at all.</summary>
public interface IBookStore
{
    Book Load();
    void Commit(IReadOnlyCollection<IEntity> save, IReadOnlyCollection<IEntity> delete);
    void Replace(Book book);
}

public enum ImportStatus { New, AlreadyImported, ReplacesManual }
public record ImportItem(CsvRow Row, Transaction Transaction, ImportStatus Status, Transaction? Replaces);
public record ImportPreview(Account Account, IReadOnlyList<ImportItem> Items, IReadOnlyList<CsvProblem> Problems, decimal? StatementBalance, AccountNumber? Number = null, AccountType? Type = null)
{
    public int NewCount => Items.Count(i => i.Status != ImportStatus.AlreadyImported);
    public int RepeatCount => Items.Count(i => i.Status == ImportStatus.AlreadyImported);
}

/// <summary>The one place that changes a <see cref="Book"/>, keeping memory and storage in step.</summary>
public class Ledger(IBookStore store)
{
    public Book Book { get; private set; } = store.Load();
    public event Action? Changed;

    public void Save(params IEntity[] items) => Commit(items, []);
    public void Delete(params IEntity[] items) => Commit([], items);

    void Commit(IReadOnlyCollection<IEntity> save, IReadOnlyCollection<IEntity> delete)
    {
        try { store.Commit(save, delete); }
        catch { Book = store.Load(); throw; } // edits were made in memory first; go back to what is really stored
        foreach (var e in delete) Remove(e);
        foreach (var e in save) Upsert(e);
        Changed?.Invoke();
    }

    public void Replace(Book book) { store.Replace(book); Book = book; Changed?.Invoke(); }

    void Upsert(IEntity e)
    {
        switch (e)
        {
            case Account x: Put(Book.Accounts, x); break;
            case Transaction x: Put(Book.Transactions, x); break;
            case Rule x: Put(Book.Rules, x); break;
            case Budget x: Put(Book.Budgets, x); break;
            case Bill x: Put(Book.Bills, x); break;
            case Goal x: Put(Book.Goals, x); break;
            case Contribution x: Put(Book.Contributions, x); break;
            case Review x: Put(Book.Reviews, x); break;
            case Settings x: Book.Settings = x; break;
        }
        static void Put<T>(List<T> list, T item) where T : IEntity
        {
            var i = list.FindIndex(o => o.Id == item.Id);
            if (i < 0) list.Add(item); else list[i] = item;
        }
    }

    void Remove(IEntity e)
    {
        Book.Accounts.RemoveAll(x => x.Id == e.Id); Book.Transactions.RemoveAll(x => x.Id == e.Id);
        Book.Rules.RemoveAll(x => x.Id == e.Id); Book.Budgets.RemoveAll(x => x.Id == e.Id);
        Book.Bills.RemoveAll(x => x.Id == e.Id); Book.Goals.RemoveAll(x => x.Id == e.Id);
        Book.Contributions.RemoveAll(x => x.Id == e.Id); Book.Reviews.RemoveAll(x => x.Id == e.Id);
    }

    public void SetBalance(Account a, decimal current)
    {
        a.OpeningBalance = current - Book.Transactions.Where(t => t.AccountId == a.Id).Sum(t => t.Amount);
        Save(a);
    }

    public void DeleteAccount(Account a)
    {
        var gone = Book.Transactions.Where(t => t.AccountId == a.Id).ToList();
        var goneIds = gone.Select(t => t.Id).ToHashSet();
        var orphans = Book.Transactions.Where(t => t.TransferPairId is { } p && goneIds.Contains(p) && !goneIds.Contains(t.Id)).ToList();
        foreach (var t in orphans) t.TransferPairId = null;
        var bills = Book.Bills.Where(b => b.AccountId == a.Id).ToList();
        foreach (var b in bills) b.AccountId = null;
        var goals = Book.Goals.Where(g => g.HeldInAccountId == a.Id).ToList();
        foreach (var g in goals) g.HeldInAccountId = null;
        Commit([.. orphans, .. bills, .. goals], [a, .. gone]);
    }

    public void DeleteTransaction(Transaction t)
    {
        var pair = Book.Transactions.FirstOrDefault(x => x.Id == t.TransferPairId);
        if (pair is not null) pair.TransferPairId = null;
        Commit(pair is null ? [] : [pair], [t]);
    }

    public void AddTransaction(Transaction t)
    {
        t.IsManualEntry = true;
        AddAll([t], []);
    }

    /// <summary>Applies the user's choice, optionally remembering it for this payee from now on.</summary>
    public int Recategorise(Transaction t, string categoryId, bool remember)
    {
        var changed = new List<IEntity> { t };
        if (Book.Transactions.FirstOrDefault(x => x.Id == t.TransferPairId) is { } pair && categoryId != Categories.Transfer)
        {
            pair.TransferPairId = null; t.TransferPairId = null;
            Classifier.Classify(pair, AccountOf(pair), Book.Rules, new Ownership(Book));
            changed.Add(pair);
        }
        Classifier.Set(t, categoryId, byUser: true);
        if (AccountOf(t).IsShared) Classifier.InPot(t);

        var others = 0;
        if (remember)
        {
            var key = RuleText(t.Payee);
            var dir = t.Amount > 0 ? Direction.In : Direction.Out;
            var rule = Book.Rules.FirstOrDefault(r => r.Direction == dir && string.Equals(r.Contains, key, StringComparison.OrdinalIgnoreCase))
                ?? new Rule { Contains = key, Direction = dir };
            rule.CategoryId = categoryId;
            changed.Add(rule);
            foreach (var o in Book.Transactions.Where(o => o.Id != t.Id && !o.IsUserClassified && o.TransferPairId is null
                && (o.Amount > 0) == (t.Amount > 0) && Classifier.ContainsWord($"{o.Payee} {o.Memo}", key)))
            {
                Classifier.Set(o, categoryId);
                if (AccountOf(o).IsShared) Classifier.InPot(o);
                changed.Add(o);
                others++;
            }
            // The new rule may also explain payments that had been matched as transfers.
            Upsert(rule);
            var more = Resort().Where(e => changed.All(c => c.Id != e.Id)).ToList();
            others += more.Count(e => e is Transaction o && o.CategoryId == categoryId);
            changed.AddRange(more);
        }
        Commit(changed, []);
        return others;
    }

    /// <summary>The leading words of a payee without trailing store or card numbers.</summary>
    static string RuleText(string payee)
    {
        var words = payee.Split(' ', StringSplitOptions.RemoveEmptyEntries).TakeWhile((w, i) => i == 0 || !w.Any(char.IsDigit)).ToArray();
        return string.Join(' ', words);
    }

    Account AccountOf(Transaction t) => Book.Accounts.First(a => a.Id == t.AccountId);

    static string KeyOf(CsvRow r) => $"{r.Date:yyyyMMdd}|{r.Amount:0.00}|{r.Payee}|{r.Memo}|{r.BankId}".ToUpperInvariant();

    public ImportPreview Preview(Account account, CsvResult csv)
    {
        var mine = Book.Transactions.Where(t => t.AccountId == account.Id).ToList();
        // Count rather than just look up, so two identical coffees on one day both survive.
        var seen = mine.Where(t => t.ImportKey != "").GroupBy(t => t.ImportKey).ToDictionary(g => g.Key, g => g.Count());
        var manual = mine.Where(t => t.IsManualEntry).ToList();
        var items = new List<ImportItem>();
        var own = new Ownership(Book);
        foreach (var r in csv.Rows)
        {
            var key = KeyOf(r);
            var t = new Transaction { AccountId = account.Id, Date = r.Date, Amount = r.Amount, Payee = r.Payee, Memo = r.Memo, ImportKey = key,
                // A pending card payment shows up again under its final name, which should replace this one rather than sit beside it.
                IsManualEntry = Analysis.IsPending(r.Payee) };
            if (seen.GetValueOrDefault(key) is > 0 and var n) { seen[key] = n - 1; items.Add(new(r, t, ImportStatus.AlreadyImported, null)); continue; }

            var typed = manual.Where(m => m.Amount == r.Amount && Math.Abs(m.Date.DayNumber - r.Date.DayNumber) <= 3)
                .MinBy(m => Math.Abs(m.Date.DayNumber - r.Date.DayNumber));
            if (typed is not null) manual.Remove(typed);
            Classifier.Classify(t, account, Book.Rules, own);
            if (typed is not null && !Categories.IsUnsorted(typed.CategoryId))
                (t.CategoryId, t.Kind, t.IsProperty, t.IsUserClassified) = (typed.CategoryId, typed.Kind, typed.IsProperty, typed.IsUserClassified);
            items.Add(new(r, t, typed is null ? ImportStatus.New : ImportStatus.ReplacesManual, typed));
        }
        return new(account, items, csv.Problems, csv.StatementBalance, csv.Number, csv.Type);
    }

    /// <param name="balanceNow">The account's true balance after this import. Null adds the new amounts to the current balance.</param>
    public void Import(ImportPreview preview, decimal? balanceNow)
    {
        var use = preview.Items.Where(i => i.Status != ImportStatus.AlreadyImported).ToList();
        var replaced = use.Where(i => i.Replaces is not null).Select(i => i.Replaces!).ToList();
        AddAll(use.Select(i => i.Transaction).ToList(), replaced, preview.Account, balanceNow, preview.Number);
    }

    void AddAll(List<Transaction> added, List<Transaction> removed, Account? account = null, decimal? balanceNow = null, AccountNumber? number = null)
    {
        var save = new List<IEntity>(added);
        var goneIds = removed.Select(r => r.Id).ToHashSet();
        foreach (var t in Book.Transactions.Where(t => t.TransferPairId is { } p && goneIds.Contains(p))) { t.TransferPairId = null; save.Add(t); }

        Book.Transactions.RemoveAll(t => goneIds.Contains(t.Id));
        Book.Transactions.AddRange(added);
        if (account is { IsCash: true, Number: "" } && number is { } n) { account.Number = n.ToString(); save.Add(account); }
        // New rows can explain old ones (the other half of a transfer, an account number), so look at everything again.
        save.AddRange(Resort());
        save.AddRange(SettleBills(added));
        if (account is not null && balanceNow is { } b)
        {
            account.OpeningBalance = b - Book.Transactions.Where(t => t.AccountId == account.Id).Sum(t => t.Amount);
            save.Add(account);
        }
        Commit(save.DistinctBy(e => e.Id).ToList(), removed);
    }

    /// <summary>Raise this when the automatic sorting improves, so existing books are sorted again once.</summary>
    const int SorterVersion = 11;

    /// <summary>Brings a book sorted by an older version of the app up to date.</summary>
    public void Upgrade()
    {
        if (Book.Settings.SortedBy >= SorterVersion || Book.Settings.IsSample) return;
        Book.Settings.SortedBy = SorterVersion;
        Commit([Book.Settings, .. Resort()], []);
    }

    /// <summary>Adds rules from a list, replacing any for the same words. Returns how many transactions changed.</summary>
    public int AddRules(IEnumerable<Rule> rules)
    {
        var items = new List<IEntity>();
        foreach (var r in rules)
        {
            if (Book.Rules.FirstOrDefault(x => x.Direction == r.Direction && x.Contains.Equals(r.Contains, StringComparison.OrdinalIgnoreCase)) is { } old) r.Id = old.Id;
            items.Add(r);
        }
        foreach (var e in items) Upsert(e);
        var sorted = Resort();
        Commit([.. items, .. sorted], []);
        return sorted.Count(e => e is Transaction);
    }

    /// <summary>Saves changes to who owns what, then sorts every transaction again with that knowledge.</summary>
    public void SaveAndResort(params IEntity[] items)
    {
        foreach (var e in items) Upsert(e);
        Commit([.. items, .. Resort()], []);
    }

    /// <summary>Sorts everything the user hasn't sorted by hand and returns what changed.</summary>
    List<IEntity> Resort()
    {
        var ts = Book.Transactions;
        var before = ts.ToDictionary(t => t.Id, State);
        var numbers = Book.Accounts.ToDictionary(a => a.Id, a => a.Number);
        var byId = ts.ToDictionary(t => t.Id);
        for (var pass = 0; pass < 2; pass++)
        {
            // Leave a pair alone when either half was confirmed by hand.
            foreach (var t in ts.Where(t => t.TransferPairId is { } p && !(t.IsUserClassified || byId.TryGetValue(p, out var o) && o.IsUserClassified)).ToList()) t.TransferPairId = null;
            var own = new Ownership(Book);
            foreach (var t in ts) Classifier.Classify(t, AccountOf(t), Book.Rules, own);
            Classifier.PairTransfers(Book);
            if (!Classifier.LearnNumbers(Book)) break; // a newly learned number may explain more, so go round once more
        }
        Classifier.MatchRefunds(Book);
        // Choices made by hand keep their category, but whether they count follows the account.
        var pots = Book.Accounts.Where(a => a.IsShared).Select(a => a.Id).ToHashSet();
        foreach (var t in ts.Where(t => t.IsUserClassified))
            if (pots.Contains(t.AccountId)) Classifier.InPot(t);
            else if (t.Kind != Categories.Get(t.CategoryId).Kind) t.Kind = Categories.Get(t.CategoryId).Kind;
        return [.. ts.Where(t => before[t.Id] != State(t)), .. Book.Accounts.Where(a => numbers[a.Id] != a.Number)];

        static (string, TxKind, bool, Guid?) State(Transaction t) => (t.CategoryId, t.Kind, t.IsProperty, t.TransferPairId);
    }

    /// <summary>Moves a bill on when a payment that looks like it turns up near its due date.</summary>
    List<Bill> SettleBills(List<Transaction> added)
    {
        var moved = new List<Bill>();
        foreach (var b in Book.Bills)
            foreach (var t in added.Where(t => t.Amount < 0 && t.Kind != TxKind.Transfer).OrderBy(t => t.Date))
            {
                // At most half a period either side, so one payment can't settle two instalments.
                var window = Math.Min(7, (365 / b.Frequency.PerYear() - 1) / 2);
                if (Math.Abs(t.Date.DayNumber - b.NextDue.DayNumber) > window || !Analysis.Matches(b, $"{t.Payee} {t.Memo}")) continue;
                if (Math.Abs(-t.Amount - b.Amount) > b.Amount * 0.5m) continue;
                b.NextDue = b.Frequency.Next(b.NextDue, b.AnchorDay);
                if (!moved.Contains(b)) moved.Add(b);
            }
        return moved;
    }

    /// <summary>Records a bill as paid today. If it has an account, the payment is entered there too, so cash stays right.</summary>
    public void PayBill(Bill b, DateOnly today)
    {
        var due = b.NextDue;
        b.NextDue = b.Frequency.Next(due, b.AnchorDay);
        var save = new List<IEntity> { b };
        if (b.AccountId is { } acc)
        {
            var t = new Transaction { AccountId = acc, Date = today, Amount = -b.Amount, Payee = b.MatchText == "" ? b.Name : b.MatchText, Memo = "Marked as paid", IsManualEntry = true };
            Classifier.Set(t, b.CategoryId, byUser: true);
            save.Add(t);
        }
        Commit(save, []);
    }

    public void Contribute(Goal g, decimal amount, DateOnly today) =>
        Save(new Contribution { GoalId = g.Id, Date = today, Amount = Money.Round(amount) });

    /// <summary>The thing was bought: release the money set aside so the purchase isn't counted twice.</summary>
    public void FinishGoal(Goal g) { g.IsFinished = true; Save(g); }

    public void DeleteGoal(Goal g) => Commit([], [g, .. Book.Contributions.Where(c => c.GoalId == g.Id)]);

    public void CompleteReview(DateOnly today)
    {
        var w = Dates.LastSunday(today);
        if (!Book.Reviews.Any(r => r.WeekEnding == w)) Save(new Review { WeekEnding = w });
    }
}
