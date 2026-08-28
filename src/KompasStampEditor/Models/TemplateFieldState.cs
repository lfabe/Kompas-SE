using System.Text.Json.Serialization;

namespace KompasStampEditor.Models;

public sealed class TemplateFieldState
{
    [JsonPropertyName("value")]
    public string Value { get; set; } = string.Empty;

    [JsonPropertyName("apply")]
    public bool Apply { get; set; }
}

