using System.IO;
using System.Text.Encodings.Web;
using System.Text.Json;
using KompasStampEditor.Models;

namespace KompasStampEditor.Services;

public static class TemplateStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public static async Task SaveAsync(
        string filePath,
        IReadOnlyDictionary<string, TemplateFieldState> fields,
        CancellationToken cancellationToken = default)
    {
        await using var stream = new FileStream(
            filePath,
            FileMode.Create,
            FileAccess.Write,
            FileShare.None,
            4096,
            FileOptions.Asynchronous);
        await JsonSerializer.SerializeAsync(stream, fields, JsonOptions, cancellationToken);
    }

    public static async Task<IReadOnlyDictionary<string, TemplateFieldState>> LoadAsync(
        string filePath,
        CancellationToken cancellationToken = default)
    {
        await using var stream = File.OpenRead(filePath);
        var loaded = await JsonSerializer.DeserializeAsync<Dictionary<string, TemplateFieldState>>(
            stream,
            JsonOptions,
            cancellationToken) ?? throw new InvalidDataException("Файл шаблона пуст.");

        var knownNames = StampFieldCatalog.All.Select(field => field.Name).ToHashSet(StringComparer.Ordinal);
        return loaded
            .Where(item => knownNames.Contains(item.Key) && item.Value is not null)
            .ToDictionary(
                item => item.Key,
                item => new TemplateFieldState
                {
                    Value = StampValueSanitizer.Sanitize(item.Key, item.Value.Value),
                    DateValue = StampFieldCatalog.Get(item.Key).HasDate
                        ? NormalizeDate(item.Key, item.Value.DateValue)
                        : null,
                    Apply = item.Value.Apply,
                },
                StringComparer.Ordinal);
    }

    private static string? NormalizeDate(string fieldName, string? value)
    {
        if (value is null)
        {
            return null;
        }

        if (StampDateValue.TryNormalize(value, out var normalized))
        {
            return normalized;
        }

        throw new InvalidDataException($"Некорректная дата для поля «{fieldName}»: {value}");
    }
}
