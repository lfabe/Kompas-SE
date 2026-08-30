using System.Text.Json.Serialization;

namespace KompasStampEditor.Models;

public sealed class NamedTemplateCatalog
{
    public const string DefaultTemplateName = "Основной ГОСТ";
    public const int CurrentVersion = 2;

    [JsonPropertyName("version")]
    public int Version { get; set; } = CurrentVersion;

    [JsonPropertyName("templates")]
    public Dictionary<string, Dictionary<string, TemplateFieldState>> Templates { get; set; } =
        new(StringComparer.OrdinalIgnoreCase);
}
