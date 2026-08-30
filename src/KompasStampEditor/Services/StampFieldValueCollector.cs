using KompasStampEditor.Models;

namespace KompasStampEditor.Services;

public static class StampFieldValueCollector
{
    public static Dictionary<string, string> CaptureSelected(IEnumerable<StampFieldInput> fields)
    {
        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var field in fields.Where(field => field.Apply))
        {
            field.Value = StampValueSanitizer.Sanitize(field.Definition.Name, field.Value);
            values[field.Definition.Name] = field.Value;

            if (!field.Definition.HasDate || string.IsNullOrWhiteSpace(field.DateValue))
            {
                continue;
            }

            if (!StampDateValue.TryNormalize(field.DateValue, out var normalizedDate))
            {
                throw new FormatException(
                    $"Некорректная дата в строке «{field.Definition.Name}». Используйте формат ДД.ММ.ГГГГ.");
            }

            field.DateValue = normalizedDate;
            values[field.Definition.DateValueKey] = normalizedDate;
        }

        return values;
    }
}
