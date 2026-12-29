using System.Globalization;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using ScribbledBudget.Core;

namespace ScribbledBudget.Data;

/// <summary>
/// The book in one encrypted SQLite file. Transactions get real columns with amounts in whole cents;
/// the handful of other records are stored as JSON.
/// </summary>
public class SqliteBookStore : IBookStore
{
    readonly string _connection;

    static SqliteBookStore() => SQLitePCL.Batteries_V2.Init();

    public SqliteBookStore(string path, string key)
    {
        if (string.IsNullOrEmpty(key)) throw new ArgumentException("An encryption key is required.", nameof(key));
        _connection = new SqliteConnectionStringBuilder { DataSource = path, Password = key, Pooling = false }.ToString();
        using var db = Open();
        Run(db, """
            CREATE TABLE IF NOT EXISTS docs (id TEXT PRIMARY KEY, type TEXT NOT NULL, json TEXT NOT NULL);
            CREATE TABLE IF NOT EXISTS transactions (
                id TEXT PRIMARY KEY, account TEXT NOT NULL, date TEXT NOT NULL, cents INTEGER NOT NULL,
                payee TEXT NOT NULL, memo TEXT NOT NULL, category TEXT NOT NULL, kind INTEGER NOT NULL,
                property INTEGER NOT NULL, user_classified INTEGER NOT NULL, manual INTEGER NOT NULL,
                pair TEXT, import_key TEXT NOT NULL);
            PRAGMA user_version = 1;
            """);
    }

    SqliteConnection Open() { var db = new SqliteConnection(_connection); db.Open(); return db; }

    static void Run(SqliteConnection db, string sql, SqliteTransaction? tx = null, params (string, object?)[] args)
    {
        using var c = db.CreateCommand();
        c.CommandText = sql; c.Transaction = tx;
        foreach (var (n, v) in args) c.Parameters.AddWithValue(n, v ?? DBNull.Value);
        c.ExecuteNonQuery();
    }

    public Book Load()
    {
        var book = new Book();
        using var db = Open();
        using (var c = db.CreateCommand())
        {
            c.CommandText = "SELECT type, json FROM docs ORDER BY rowid";
            using var r = c.ExecuteReader();
            while (r.Read())
            {
                var json = r.GetString(1);
                switch (r.GetString(0))
                {
                    case nameof(Account): book.Accounts.Add(From<Account>(json)); break;
                    case nameof(Rule): book.Rules.Add(From<Rule>(json)); break;
                    case nameof(Budget): book.Budgets.Add(From<Budget>(json)); break;
                    case nameof(Bill): book.Bills.Add(From<Bill>(json)); break;
                    case nameof(Goal): book.Goals.Add(From<Goal>(json)); break;
                    case nameof(Contribution): book.Contributions.Add(From<Contribution>(json)); break;
                    case nameof(Review): book.Reviews.Add(From<Review>(json)); break;
                    case nameof(Settings): book.Settings = From<Settings>(json); break;
                }
            }
        }
        using (var c = db.CreateCommand())
        {
            c.CommandText = "SELECT id, account, date, cents, payee, memo, category, kind, property, user_classified, manual, pair, import_key FROM transactions";
            using var r = c.ExecuteReader();
            while (r.Read())
                book.Transactions.Add(new()
                {
                    Id = Guid.Parse(r.GetString(0)), AccountId = Guid.Parse(r.GetString(1)),
                    Date = DateOnly.ParseExact(r.GetString(2), "yyyy-MM-dd", CultureInfo.InvariantCulture),
                    Amount = r.GetInt64(3) / 100m, Payee = r.GetString(4), Memo = r.GetString(5), CategoryId = r.GetString(6),
                    Kind = (TxKind)r.GetInt32(7), IsProperty = r.GetBoolean(8), IsUserClassified = r.GetBoolean(9), IsManualEntry = r.GetBoolean(10),
                    TransferPairId = r.IsDBNull(11) ? null : Guid.Parse(r.GetString(11)), ImportKey = r.GetString(12)
                });
        }
        return book;
    }

    static T From<T>(string json) => JsonSerializer.Deserialize<T>(json)!;

    public void Commit(IReadOnlyCollection<IEntity> save, IReadOnlyCollection<IEntity> delete)
    {
        using var db = Open();
        using var tx = db.BeginTransaction();
        foreach (var e in delete)
            Run(db, $"DELETE FROM {(e is Transaction ? "transactions" : "docs")} WHERE id = $id", tx, ("$id", e.Id.ToString()));
        foreach (var e in save) Write(db, tx, e);
        tx.Commit();
    }

    public void Replace(Book b)
    {
        using var db = Open();
        using var tx = db.BeginTransaction();
        Run(db, "DELETE FROM docs; DELETE FROM transactions;", tx);
        foreach (var e in new IEntity[] { b.Settings }.Concat(b.Accounts).Concat(b.Rules).Concat(b.Budgets).Concat(b.Bills)
            .Concat(b.Goals).Concat(b.Contributions).Concat(b.Reviews).Concat(b.Transactions)) Write(db, tx, e);
        tx.Commit();
    }

    static void Write(SqliteConnection db, SqliteTransaction tx, IEntity e)
    {
        if (e is Transaction t)
            Run(db, "INSERT OR REPLACE INTO transactions VALUES ($id,$ac,$d,$c,$p,$m,$cat,$k,$pr,$u,$man,$pair,$key)", tx,
                ("$id", t.Id.ToString()), ("$ac", t.AccountId.ToString()), ("$d", t.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)),
                ("$c", (long)(Money.Round(t.Amount) * 100)), ("$p", t.Payee), ("$m", t.Memo), ("$cat", t.CategoryId), ("$k", (int)t.Kind),
                ("$pr", t.IsProperty), ("$u", t.IsUserClassified), ("$man", t.IsManualEntry), ("$pair", t.TransferPairId?.ToString()), ("$key", t.ImportKey));
        else
            Run(db, "INSERT INTO docs (id, type, json) VALUES ($id,$t,$j) ON CONFLICT(id) DO UPDATE SET json = excluded.json", tx,
                ("$id", e.Id.ToString()), ("$t", e.GetType().Name), ("$j", JsonSerializer.Serialize(e, e.GetType())));
    }
}
