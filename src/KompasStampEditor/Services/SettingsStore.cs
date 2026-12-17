using System.IO;
using System.Text.Encodings.Web;
using System.Text.Json;
using KompasStampEditor.Models;

namespace KompasStampEditor.Services;

public sealed class SettingsStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public SettingsStore(string? settingsPath = null)
    {
        SettingsPath = settingsPath ?? Path.Combine(
            Environment.GetEnvironmentVariable("STAMPEDITOR_DIAGNOSTIC_CONFIG") ?? Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "KompasStampEditor"),
            "stamp_config.json");
    }

    public string SettingsPath { get; }

    public async Task<SettingsLoadResult> LoadAsync(CancellationToken cancellationToken = default)
    {
        if (!File.Exists(SettingsPath))
        {
            return new(new AppSettings(), null);
        }

        try
        {
            await using var stream = File.OpenRead(SettingsPath);
            var settings = await JsonSerializer.DeserializeAsync<AppSettings>(stream, JsonOptions, cancellationToken);
            if (settings is null)
            {
                return new(new AppSettings(), "Файл настроек пуст. Использованы значения по умолчанию.", false);
            }

            settings.LastValues ??= new(StringComparer.Ordinal);
            if (settings.MaxFilesLimit <= 0)
            {
                settings.MaxFilesLimit = 2000;
            }

            if (settings.DateInputVersion < AppSettings.CurrentDateInputVersion)
            {
                foreach (var field in settings.LastValues.Values)
                {
                    if (field.DateValue is not null)
                    {
                        field.DateValue = string.Empty;
                    }
                }

                settings.DateInputVersion = AppSettings.CurrentDateInputVersion;
            }

            return new(settings, null);
        }
        catch (Exception exception) when (exception is JsonException or IOException or UnauthorizedAccessException)
        {
            return new(
                new AppSettings(),
                $"Не удалось прочитать настройки '{SettingsPath}': {exception.Message}. Использованы значения по умолчанию.",
                false);
        }
    }

    public async Task SaveAsync(AppSettings settings, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(settings);
        settings.DateInputVersion = AppSettings.CurrentDateInputVersion;

        var directory = Path.GetDirectoryName(SettingsPath);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        var temporaryPath = $"{SettingsPath}.{Guid.NewGuid():N}.tmp";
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
                await JsonSerializer.SerializeAsync(stream, settings, JsonOptions, cancellationToken);
            }

            File.Move(temporaryPath, SettingsPath, true);
        }
        finally
        {
            if (File.Exists(temporaryPath))
            {
                File.Delete(temporaryPath);
            }
        }
    }
}
