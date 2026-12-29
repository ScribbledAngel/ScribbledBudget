using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ScribbledBudget.Core;

namespace ScribbledBudget.Data;

/// <summary>
/// A passphrase-protected copy of the whole book. The phone's own database key never leaves the phone,
/// so this is the only way to move data to another device.
/// Layout: "SBB1", 16-byte salt, 12-byte nonce, 16-byte tag, AES-256-GCM ciphertext.
/// </summary>
public static class Backup
{
    const int Iterations = 600_000;
    static readonly byte[] Magic = "SBB1"u8.ToArray();

    public static byte[] Create(Book book, string passphrase)
    {
        if (passphrase.Length < 8) throw new ArgumentException("Use at least 8 characters.");
        var plain = JsonSerializer.SerializeToUtf8Bytes(book);
        byte[] salt = RandomNumberGenerator.GetBytes(16), nonce = RandomNumberGenerator.GetBytes(12), tag = new byte[16], cipher = new byte[plain.Length];
        using var aes = new AesGcm(Key(passphrase, salt), 16);
        aes.Encrypt(nonce, plain, cipher, tag, Magic);
        return [.. Magic, .. salt, .. nonce, .. tag, .. cipher];
    }

    public static Book Open(byte[] file, string passphrase)
    {
        if (file.Length < 48 || !file.AsSpan(0, 4).SequenceEqual(Magic)) throw new InvalidDataException("That isn't a ScribbledBudget backup.");
        var plain = new byte[file.Length - 48];
        using var aes = new AesGcm(Key(passphrase, file[4..20]), 16);
        try { aes.Decrypt(file.AsSpan(20, 12), file.AsSpan(48), file.AsSpan(32, 16), plain, Magic); }
        catch (CryptographicException) { throw new InvalidDataException("Wrong passphrase, or the file is damaged."); }
        return JsonSerializer.Deserialize<Book>(plain) ?? throw new InvalidDataException("The backup is empty.");
    }

    static byte[] Key(string passphrase, byte[] salt) =>
        Rfc2898DeriveBytes.Pbkdf2(Encoding.UTF8.GetBytes(passphrase), salt, Iterations, HashAlgorithmName.SHA256, 32);
}
