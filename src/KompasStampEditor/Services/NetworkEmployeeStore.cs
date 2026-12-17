using System.IO;
using System.Security.Cryptography;

namespace KompasStampEditor.Services;

// The network ACL, not this application, determines who may write the catalog.
// A shared client-side key only deters casual viewing; it is not access control.
internal sealed class NetworkEmployeeStore
{
    // Configure the same absolute UNC path on each workstation for a shared catalog.
    internal static string DefaultPath
    {
        get
        {
            var configured = Environment.GetEnvironmentVariable("STAMPEDITOR_EMPLOYEE_CATALOG");
            return !string.IsNullOrWhiteSpace(configured) && Path.IsPathFullyQualified(configured)
                ? configured
                : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "KompasStampEditor", "Employees.dat");
        }
    }
    private static readonly byte[] Magic = "SEDIRP01"u8.ToArray();
    // Public format key: obfuscation only, not a secret or access control.
    private static readonly byte[] Key = SHA256.HashData("KompasStampEditor public catalog format v1"u8);
    private const int NonceLength = 12, TagLength = 16, MaxBytes = 48 * 1024 * 1024;
    private readonly string _path;
    private string Folder => Path.GetDirectoryName(_path)!;
    internal NetworkEmployeeStore(string? path = null) => _path = Path.GetFullPath(path ?? DefaultPath);

    internal (EmployeeCatalog Catalog, string? Revision) Read()
    {
        byte[] bytes;
        try
        {
            using var file = new FileStream(_path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            if (file.Length > MaxBytes + Magic.Length + NonceLength + TagLength)
                throw new InvalidDataException("Сетевой справочник слишком большой.");
            bytes = new byte[checked((int)file.Length)];
            file.ReadExactly(bytes);
        }
        catch (FileNotFoundException) { return (EmployeeCatalog.FromEntries([]), null); }
        var plain = Decrypt(bytes);
        try
        {
            using var stream = new MemoryStream(plain, writable: false);
            return (EmployeeCatalog.Read(stream), Convert.ToHexString(SHA256.HashData(bytes)));
        }
        finally { CryptographicOperations.ZeroMemory(plain); }
    }

    // Called only by the explicit editor, not by normal readers or at startup.
    internal void EnsureFolder() => Directory.CreateDirectory(Folder);

    internal bool CanWrite()
    {
        var probe = Path.Combine(Folder, ".stampeditor-" + Guid.NewGuid().ToString("N") + ".tmp");
        try
        {
            using var file = new FileStream(probe, FileMode.CreateNew, FileAccess.Write, FileShare.None, 4096, FileOptions.DeleteOnClose);
            file.WriteByte(0);
            file.Flush(true);
            return true;
        }
        catch (UnauthorizedAccessException) { return false; }
        catch (IOException) { return false; }
    }

    internal string Save(IEnumerable<EmployeeEntry> entries, string? expectedRevision)
    {
        // Serialize before opening the lock; no unencrypted data is written to the share.
        var plain = EmployeeCatalog.Serialize(entries);
        byte[] encoded;
        try { encoded = Encrypt(plain); }
        finally { CryptographicOperations.ZeroMemory(plain); }
        using var gate = new FileStream(_path + ".lock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        var (existing, revision) = Read();
        using (existing)
        {
            if (!string.Equals(revision, expectedRevision, StringComparison.Ordinal))
                throw new InvalidOperationException("Справочник изменён другим пользователем. Откройте его заново; изменения не записаны.");
        }
        var temp = Path.Combine(Folder, ".stampeditor-" + Guid.NewGuid().ToString("N") + ".tmp");
        try
        {
            using (var file = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                file.Write(encoded);
                file.Flush(true);
            }
            // Same-directory rename on the server. No delete-first fallback.
            File.Move(temp, _path, overwrite: revision is not null);
            return Convert.ToHexString(SHA256.HashData(encoded));
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }

    internal static byte[] Encrypt(byte[] plain)
    {
        if (plain.Length > MaxBytes) throw new InvalidDataException("Справочник слишком большой.");
        var bytes = new byte[Magic.Length + NonceLength + TagLength + plain.Length];
        Magic.CopyTo(bytes, 0);
        var nonce = bytes.AsSpan(Magic.Length, NonceLength);
        var tag = bytes.AsSpan(Magic.Length + NonceLength, TagLength);
        var cipher = bytes.AsSpan(Magic.Length + NonceLength + TagLength);
        RandomNumberGenerator.Fill(nonce);
        using var aes = new AesGcm(Key, TagLength);
        aes.Encrypt(nonce, plain, cipher, tag, Magic);
        return bytes;
    }

    internal static byte[] Decrypt(byte[] bytes)
    {
        var header = Magic.Length + NonceLength + TagLength;
        if (bytes.Length < header || bytes.Length > MaxBytes + header || !bytes.AsSpan(0, Magic.Length).SequenceEqual(Magic))
            throw new InvalidDataException("Неизвестный или повреждённый формат сетевого справочника.");
        var plain = new byte[bytes.Length - header];
        try
        {
            using var aes = new AesGcm(Key, TagLength);
            aes.Decrypt(bytes.AsSpan(Magic.Length, NonceLength), bytes.AsSpan(header), bytes.AsSpan(Magic.Length + NonceLength, TagLength), plain, Magic);
            return plain;
        }
        catch (CryptographicException ex)
        {
            CryptographicOperations.ZeroMemory(plain);
            throw new InvalidDataException("Не удалось подтвердить целостность сетевого справочника. Файл не изменён.", ex);
        }
    }
}
