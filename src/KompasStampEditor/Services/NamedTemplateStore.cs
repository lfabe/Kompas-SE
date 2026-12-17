using System.IO;
using System.Text.Encodings.Web;
using System.Text.Json;
using KompasStampEditor.Models;

namespace KompasStampEditor.Services;

public sealed class NamedTemplateStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public NamedTemplateStore(string? storePath = null)
    {
        StorePath = storePath ?? Path.Combine(
            Environment.GetEnvironmentVariable("STAMPEDITOR_DIAGNOSTIC_CONFIG") ?? Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "KompasStampEditor"),
            "templates.json");
    }

    public string StorePath { get; }

    public async Task<NamedTemplateCatalog> LoadAsync(CancellationToken cancellationToken = default)
    {
        if (!File.Exists(StorePath))
        {
            return new NamedTemplateCatalog();
        }

        NamedTemplateCatalog loaded;
        await using (var stream = File.OpenRead(StorePath))
        {
            loaded = await JsonSerializer.DeserializeAsync<NamedTemplateCatalog>(
                stream,
                JsonOptions,
                cancellationToken) ?? throw new InvalidDataException("Файл именованных шаблонов пуст.");
        }

        loaded.Templates ??= new(StringComparer.OrdinalIgnoreCase);
        loaded.Templates = loaded.Templates.ToDictionary(
            item => item.Key,
            item => CloneFields(item.Value),
            StringComparer.OrdinalIgnoreCase);

        var requiresMigration = loaded.Version < NamedTemplateCatalog.CurrentVersion;
        if (requiresMigration &&
            loaded.Templates.Count == 1 &&
            loaded.Templates.ContainsKey(NamedTemplateCatalog.DefaultTemplateName))
        {
            loaded.Templates.Clear();
        }

        loaded.Version = NamedTemplateCatalog.CurrentVersion;
        if (requiresMigration)
        {
            await SaveAsync(loaded, cancellationToken);
        }

        return loaded;
    }

    public async Task SaveAsync(NamedTemplateCatalog catalog, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        catalog.Version = NamedTemplateCatalog.CurrentVersion;

        var directory = Path.GetDirectoryName(StorePath);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        var temporaryPath = $"{StorePath}.{Guid.NewGuid():N}.tmp";
        try
        {
            await using (var stream = new FileStream(
                temporaryPath,
                FileMode.CreateNew,
                FileAccess.Write,
                FileShare.None,
                4096,
                FileOptions.Asynchronous))
            {
                await JsonSerializer.SerializeAsync(stream, catalog, JsonOptions, cancellationToken);
            }

            File.Move(temporaryPath, StorePath, true);
        }
        finally
        {
            if (File.Exists(temporaryPath))
            {
                File.Delete(temporaryPath);
            }
        }
    }

    private static Dictionary<string, TemplateFieldState> CloneFields(
        IReadOnlyDictionary<string, TemplateFieldState> fields) => fields.ToDictionary(
        item => item.Key,
        item => new TemplateFieldState
        {
            Value = item.Value.Value,
            DateValue = item.Value.DateValue,
            Apply = item.Value.Apply,
        },
        StringComparer.Ordinal);
}
