using System.IO;
using System.Text.Json;

namespace KompasStampEditor.Services;

internal sealed record EmployeeEntry(string FullName, string StampName, int Scale, byte[] Png, double VerticalOffsetMm = 0)
{
    public string DisplayName => $"{FullName} — {StampName} ({Scale}%)";
}

// Shared catalogs are read from the network. The legacy empty resource and draft
// reader remain for migration. Only an explicitly selected PNG is materialized,
// because the KOMPAS API requires a file path.
internal sealed class EmployeeCatalog : IDisposable
{
    internal const string ResourceName = "KompasStampEditor.Employees.json";
    internal const int MaxImageBytes = 2 * 1024 * 1024;
    private string? _sessionDirectory;
    private readonly Dictionary<EmployeeEntry, string> _paths = new();
    public IReadOnlyList<EmployeeEntry> Entries { get; }

    private EmployeeCatalog(IReadOnlyList<EmployeeEntry> entries) => Entries = entries;

    public static EmployeeCatalog LoadEmbedded()
    {
        using var stream = typeof(EmployeeCatalog).Assembly.GetManifestResourceStream(ResourceName)
            ?? throw new InvalidOperationException("Встроенный справочник сотрудников не найден.");
        return Read(stream);
    }

    internal static EmployeeCatalog Read(Stream stream)
    {
        using var json = JsonDocument.Parse(stream);
        var entries = new List<EmployeeEntry>();
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        long totalBytes = 0;
        foreach (var item in json.RootElement.EnumerateArray())
        {
            var fullName = item.GetProperty("fullName").GetString()?.Trim() ?? "";
            var stampName = item.GetProperty("stampName").GetString()?.Trim() ?? "";
            var scale = item.GetProperty("scale").GetInt32();
            var offset = item.TryGetProperty("verticalOffsetMm", out var offsetElement) ? offsetElement.GetDouble() : 0d;
            if (fullName.Length is 0 or > 150 || fullName.Any(char.IsControl) || !names.Add(fullName) ||
                stampName.Length is 0 or > 20 || StampValueSanitizer.Sanitize("Разработал", stampName) != stampName ||
                scale is < SignatureRaster.MinSizePercent or > SignatureRaster.MaxSizePercent || !SignatureRaster.IsValidOffset(offset))
                throw new InvalidDataException("Некорректная или повторяющаяся запись справочника.");
            var png = item.GetProperty("png").GetBytesFromBase64();
            if (png.Length < 8 || png.Length > MaxImageBytes || !png.AsSpan(0, 8).SequenceEqual(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }))
                throw new InvalidDataException("Некорректный PNG в справочнике.");
            totalBytes += png.Length;
            if (entries.Count >= 1000 || totalBytes > 32L * 1024 * 1024)
                throw new InvalidDataException("Превышен допустимый размер справочника.");
            entries.Add(new(fullName, stampName, scale, png, offset));
        }
        return new EmployeeCatalog(entries.OrderBy(x => x.FullName, StringComparer.CurrentCultureIgnoreCase).ToArray());
    }

    internal static string DraftPath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "StampEditorDev", "EmployeeCatalogInput", "Employees.json");

    internal static EmployeeCatalog LoadDraftOrEmbedded()
    {
        if (!File.Exists(DraftPath)) return LoadEmbedded();
        using var stream = File.OpenRead(DraftPath);
        if (stream.Length > 48L * 1024 * 1024) throw new InvalidDataException("Справочник слишком большой.");
        return Read(stream);
    }

    internal static byte[] Serialize(IEnumerable<EmployeeEntry> entries)
    {
        var bytes = JsonSerializer.SerializeToUtf8Bytes(entries.Select(x => new
        {
            fullName = x.FullName, stampName = x.StampName, scale = x.Scale, png = x.Png, verticalOffsetMm = x.VerticalOffsetMm
        }).ToArray());
        using var stream = new MemoryStream(bytes);
        using var validated = Read(stream);
        return bytes;
    }

    internal static void SaveDraft(string path, IEnumerable<EmployeeEntry> entries)
    {
        var bytes = Serialize(entries);
        var directory = Path.GetDirectoryName(Path.GetFullPath(path))!;
        Directory.CreateDirectory(directory);
        var temporary = Path.Combine(directory, Guid.NewGuid().ToString("N") + ".tmp");
        try
        {
            File.WriteAllBytes(temporary, bytes);
            File.Move(temporary, path, overwrite: true);
        }
        finally { File.Delete(temporary); }
    }

    internal static EmployeeCatalog FromEntries(IEnumerable<EmployeeEntry> entries)
    {
        using var stream = new MemoryStream(Serialize(entries));
        return Read(stream);
    }

    public string GetSignaturePath(EmployeeEntry employee)
    {
        if (!Entries.Contains(employee)) throw new InvalidOperationException("Сотрудник не входит в справочник.");
        if (_paths.TryGetValue(employee, out var existing)) return existing;
        _sessionDirectory ??= Directory.CreateTempSubdirectory("StampEditorEmployees_").FullName;
        var path = Path.Combine(_sessionDirectory, Guid.NewGuid().ToString("N") + ".png");
        try
        {
            File.WriteAllBytes(path, employee.Png);
            SignatureRaster.ValidatePng(path);
            _paths.Add(employee, path);
            return path;
        }
        catch
        {
            File.Delete(path);
            throw;
        }
    }

    public void Dispose()
    {
        _paths.Clear();
        if (_sessionDirectory is null) return;
        try { Directory.Delete(_sessionDirectory, recursive: true); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        _sessionDirectory = null;
    }
}
