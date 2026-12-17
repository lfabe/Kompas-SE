using KompasStampEditor.Models;

namespace KompasStampEditor.Services;

public static class StampFieldValueCollector
{
    public static Dictionary<string, string> CaptureSelected(IEnumerable<StampFieldInput> fields)
    {
        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        var selectedFields = fields.ToArray();
        foreach (var field in selectedFields.Where(field => field.SupportsSignature && field.SignaturePath is not null))
        {
            values[SignatureRaster.Prefix + field.Definition.Name] = field.SignaturePath!;
            values[SignatureRaster.SizeKeyFor(field.Definition.Name)] = field.SignatureSizePercent.ToString(System.Globalization.CultureInfo.InvariantCulture);
            values[SignatureRaster.OffsetKeyFor(field.Definition.Name)] = field.SignatureVerticalOffsetMm.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture);
        }
        foreach (var field in selectedFields.Where(field => field.Apply))
        {
            field.Value = StampValueSanitizer.Sanitize(field.Definition.Name, field.Value);
            values[field.Definition.Name] = field.Value;

            if (!field.Definition.HasDate)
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
