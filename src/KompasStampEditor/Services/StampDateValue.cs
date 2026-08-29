using System.Globalization;

namespace KompasStampEditor.Services;

public static class StampDateValue
{
    private static readonly string[] SupportedFormats =
    [
        "dd.MM.yyyy",
        "d.M.yyyy",
    ];

    public static bool TryNormalize(string? value, out string normalized)
    {
        var text = value?.Trim() ?? string.Empty;
        if (text.Length == 0)
        {
            normalized = string.Empty;
            return true;
        }

        if (DateOnly.TryParseExact(
                text,
                SupportedFormats,
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out var date))
        {
            normalized = date.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture);
            return true;
        }

        normalized = string.Empty;
        return false;
    }
}
