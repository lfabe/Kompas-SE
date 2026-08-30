using System.Text.Json.Serialization;

namespace KompasStampEditor.Models;

public sealed class AppSettings
{
    public const int CurrentDateInputVersion = 1;

    [JsonPropertyName("last_values")]
    public Dictionary<string, TemplateFieldState> LastValues { get; set; } = new(StringComparer.Ordinal);

    [JsonPropertyName("last_folder")]
    public string LastFolder { get; set; } = string.Empty;

    [JsonPropertyName("search_subdirs")]
    public bool SearchSubdirs { get; set; }

    [JsonPropertyName("max_files_limit")]
    public int MaxFilesLimit { get; set; } = 2000;

    [JsonPropertyName("process_drawings")]
    public bool ProcessDrawings { get; set; } = true;

    [JsonPropertyName("process_specifications")]
    public bool ProcessSpecifications { get; set; }

    [JsonPropertyName("selected_template")]
    public string SelectedTemplateName { get; set; } = string.Empty;

    [JsonPropertyName("date_input_version")]
    public int DateInputVersion { get; set; }
}

public sealed record SettingsLoadResult(AppSettings Settings, string? Warning, bool CanSave = true);
