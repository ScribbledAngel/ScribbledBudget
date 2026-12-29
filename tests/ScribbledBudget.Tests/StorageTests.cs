using System.Text;
using ScribbledBudget.Core;
using ScribbledBudget.Data;
using static ScribbledBudget.Tests.H;

namespace ScribbledBudget.Tests;

public sealed class StorageTests : IDisposable
{
    readonly string path = Path.Combine(Path.GetTempPath(), $"sb-{Guid.NewGuid():N}.db");
    public void Dispose() => File.Delete(path);

    Ledger Fill()
    {
        var l = new Ledger(new SqliteBookStore(path, "key-one"));
        var a = Acc("Zebra account", opening: 10.01m);
        l.Save(a, new Goal { Name = "PC", Target = 3000 }, new Settings { Payday = D("2026-05-20") });
        l.AddTransaction(Tx(a, "2026-05-01", -0.07m, "Zebra shop"));
        return l;
    }

    [Fact]
    public void Everything_survives_reopening()
    {
        Fill();
        var b = new SqliteBookStore(path, "key-one").Load();
        Assert.Equal(9.94m, b.BalanceOf(b.Accounts.Single()));
        Assert.Equal("PC", b.Goals.Single().Name);
        Assert.Equal(D("2026-05-20"), b.Settings.Payday);
    }

    [Fact]
    public void File_is_encrypted_and_needs_the_right_key()
    {
        Fill();
        var raw = Encoding.Latin1.GetString(File.ReadAllBytes(path));
        Assert.DoesNotContain("Zebra", raw);
        Assert.DoesNotContain("SQLite format", raw);
        Assert.ThrowsAny<Exception>(() => new SqliteBookStore(path, "key-two"));
    }

    [Fact]
    public void Backup_round_trips_and_rejects_a_wrong_passphrase()
    {
        var l = Fill();
        var file = Backup.Create(l.Book, "correct horse");
        Assert.DoesNotContain("Zebra", Encoding.Latin1.GetString(file));
        Assert.Throws<InvalidDataException>(() => Backup.Open(file, "wrong horse"));
        var back = Backup.Open(file, "correct horse");
        l.Replace(back);
        var b = new SqliteBookStore(path, "key-one").Load();
        Assert.Equal(9.94m, b.BalanceOf(b.Accounts.Single()));
        Assert.Single(b.Transactions);
    }
}
