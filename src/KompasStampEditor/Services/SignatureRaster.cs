using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Media.Imaging;

namespace KompasStampEditor.Services;

// CDW signatures: accept only verified sheet and title-block geometry.
internal static class SignatureRaster
{
    internal const string Prefix = "PNG: ";
    private const double CellWidth = 15d;
    private const double CellHeight = 5d;
    private const double TargetSignatureWidth = 14.4d;
    private const double TargetSignatureHeight = 4.6d;
    internal const string ReplaceKey = "PNG.ReplaceExisting";
    internal const string SizePercentKey = "PNG.SizePercent";
    internal const int DefaultSizePercent = 100;
    internal const int MinSizePercent = 10;
    internal const int MaxSizePercent = 300;
    internal const double MaxVerticalOffsetMm = 2d;
    internal const double VerticalOffsetStepMm = 0.1d;
    internal const string OffsetKey = "PNG.OffsetY";
    internal static string OffsetKeyFor(string role) => OffsetKey + ": " + role;
    internal static bool IsOffsetKey(string key) => key.StartsWith(OffsetKey + ": ", StringComparison.Ordinal);
    internal static bool IsValidOffset(double value) => double.IsFinite(value) && Math.Abs(value) <= MaxVerticalOffsetMm && Math.Abs(value * 10 - Math.Round(value * 10)) < 0.000001;
    internal static double GetVerticalOffset(IReadOnlyDictionary<string, string> values, string role)
    {
        if (!values.TryGetValue(OffsetKeyFor(role), out var raw)) return 0d;
        if (!double.TryParse(raw, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var offset) || !IsValidOffset(offset))
            throw new InvalidOperationException("PNG: смещение должно быть от −2 до +2 мм с шагом 0,1 мм.");
        return offset;
    }

    internal static string SizeKeyFor(string role) => SizePercentKey + ": " + role;
    internal static bool IsSizeKey(string key) => key == SizePercentKey || key.StartsWith(SizePercentKey + ": ", StringComparison.Ordinal);

    internal static int GetSizePercent(IReadOnlyDictionary<string, string> values, string? role = null)
    {
        string? raw;
        if (role is null || !values.TryGetValue(SizeKeyFor(role), out raw))
        {
            if (!values.TryGetValue(SizePercentKey, out raw)) return DefaultSizePercent;
        }
        if (!int.TryParse(raw, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var percent) || percent is < MinSizePercent or > MaxSizePercent)
            throw new InvalidOperationException("PNG: размер должен быть от 10 до 300%.");
        return percent;
    }
    private static readonly Dictionary<string, double> Rows = new(StringComparer.Ordinal)
    {
        ["Разработал"] = 30, ["Проверил"] = 25, ["Т.контр."] = 20,
        ["Н.контр."] = 10, ["Утвердил"] = 5,
        // First revision row above the header (header y=35..40; row y=40..45).
        ["Изм."] = 40,
    };

    internal static bool SupportsRole(string role) => Rows.ContainsKey(role);

    internal static double GetLeft(int format, bool vertical, int multiple, double left, double right, double bottom, double top)
    {
        int[] shortSides = [841, 594, 420, 297, 210];
        int[] longSides = [1189, 841, 594, 420, 297];
        int[] maxMultiples = [3, 4, 5, 7, 9];
        if (format < 0 || format > 4 || multiple < 1 || multiple > maxMultiples[format] ||
            (multiple == 2 && format != 0) || (multiple == 1 && format == 4 && !vertical))
            throw new InvalidOperationException("PNG: непроверенный формат листа.");
        var width = multiple == 1 ? (vertical ? shortSides[format] : longSides[format])
            : (vertical ? longSides[format] : shortSides[format] * multiple);
        var height = multiple == 1 ? (vertical ? longSides[format] : shortSides[format])
            : (vertical ? shortSides[format] * multiple : longSides[format]);
        var tolerance = multiple > 1 ? 2.01 : 0.05;
        // GetPlaceInsideFrames describes the remaining usable drawing area, not the
        // stamp itself. Technical requirements or other layout elements may raise
        // its bottom edge (observed 538.5089303864 on an A2×4 landscape drawing).
        // For verified layout 1 on the first sheet, the stamp stays at the sheet's
        // lower right. Do not shift the signature rows to the free-area bottom.
        if (!double.IsFinite(left) || !double.IsFinite(right) || !double.IsFinite(bottom) || !double.IsFinite(top) ||
            Math.Abs(left - 20) > 0.05 || bottom < 60 - 0.05 || bottom >= top || top > height + tolerance ||
            Math.Abs(right + 5 - width) > tolerance)
            throw new InvalidOperationException($"PNG: геометрия первого штампа не подтверждена: A{format}×{multiple}, ориентация={(vertical ? "V" : "H")}, Left={left:0.###}, Right={right:0.###}, Bottom={bottom:0.###}, Top={top:0.###}, ширина по рамке={right + 5:0.###}, ожидаемая={width:0.###} мм. Требуются Left=20, корректная ширина и свободная область выше штампа.");
        return right - 145d;
    }

    internal static (double X, double Y, double Width, double Height) Fit(double left, double bottom, double width, double height, int sizePercent = DefaultSizePercent, double verticalOffsetMm = 0)
    {
        if (!IsValidOffset(verticalOffsetMm)) throw new ArgumentOutOfRangeException(nameof(verticalOffsetMm));
        if (!double.IsFinite(width) || !double.IsFinite(height) || width <= 0 || height <= 0)
            throw new InvalidOperationException("PNG: неверные размеры растра.");
        // Normalize the PNG to the cell, independently of its native DPI.
        if (sizePercent is < MinSizePercent or > MaxSizePercent) throw new ArgumentOutOfRangeException(nameof(sizePercent));
        var k = sizePercent / 100d * Math.Min(TargetSignatureWidth / width, TargetSignatureHeight / height);
        width *= k; height *= k;
        return (left + (CellWidth - width) / 2, bottom + (CellHeight - height) / 2 + verticalOffsetMm, width, height);
    }

    internal static bool Overlaps(double left, double bottom, double x, double y, double w, double h) =>
        Intersects(left, bottom, CellWidth, CellHeight, x, y, w, h);

    private static bool Intersects(double ax, double ay, double aw, double ah, double bx, double by, double bw, double bh) =>
        bx < ax + aw && bx + bw > ax && by < ay + ah && by + bh > ay;

    internal static void ValidatePng(string path) => _ = LoadPng(path);

    internal static BitmapSource LoadPng(string path)
    {
        if (!string.Equals(Path.GetExtension(path), ".png", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Выберите PNG-файл.");
        using var stream = File.OpenRead(path);
        return LoadPng(stream);
    }

    internal static BitmapSource LoadPng(Stream stream)
    {
        var decoder = new PngBitmapDecoder(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
        if (decoder.Frames.Count != 1 || decoder.Frames[0].PixelWidth <= 0 || decoder.Frames[0].PixelHeight <= 0)
            throw new InvalidOperationException("Некорректное PNG-изображение.");
        var image = decoder.Frames[0];
        if (!double.IsFinite(image.Width) || !double.IsFinite(image.Height) || image.Width <= 0 || image.Height <= 0)
            throw new InvalidOperationException("PNG: некорректные физические размеры.");
        image.Freeze();
        return image;
    }

    internal static string Insert(object document, IReadOnlyDictionary<string, string> paths, IReadOnlyDictionary<string, int> percentages, bool replaceExisting = false, IReadOnlyDictionary<string, double>? offsets = null)
    {
        var images = new Dictionary<string, BitmapSource>(StringComparer.Ordinal);
        foreach (var (role, path) in paths)
        {
            if (!SupportsRole(role)) throw new InvalidOperationException($"Неизвестная графа PNG: {role}");
            if (percentages[role] is < MinSizePercent or > MaxSizePercent) throw new ArgumentOutOfRangeException(nameof(percentages));
            images[role] = LoadPng(path);
        }
        var sheets = Get(document, "LayoutSheets");
        var count = Convert.ToInt32(Get(sheets, "Count"));
        if (count < 1) throw new InvalidOperationException("PNG: нет листов.");
        var sheet = Item(sheets, "Item", 0);
        if (Convert.ToDouble(Get(sheet, "LayoutStyleNumber")) != 1)
            throw new InvalidOperationException("PNG: требуется оформление первого листа №1.");
        for (var i = 1; i < count; i++)
            if (Convert.ToDouble(Get(Item(sheets, "Item", i), "LayoutStyleNumber")) != 2)
                throw new InvalidOperationException("PNG: последующие листы должны иметь оформление №2.");
        var format = Get(sheet, "Format");
        object?[] frame = [0d, 0d, 0d, 0d];
        Check(ComDispatch.InvokeMethodWithByRef(sheet, "GetPlaceInsideFrames", frame, 0, 1, 2, 3), "границы первого листа");
        var left = GetLeft(Convert.ToInt32(Get(format, "Format")), Convert.ToBoolean(Get(format, "VerticalOrientation")),
            Convert.ToInt32(Get(format, "FormatMultiplicity")), Convert.ToDouble(frame[0]), Convert.ToDouble(frame[2]), Convert.ToDouble(frame[3]), Convert.ToDouble(frame[1]));
        var views = Get(Get(document, "ViewsAndLayersManager"), "Views");
        var view = Item(views, "ViewByNumber", 0);
        if (Convert.ToInt32(Get(view, "Number")) != 0)
            throw new InvalidOperationException("PNG: системный вид не найден.");
        var rasters = ((IDrawingContainerRaster)view).Rasters;
        var bounds = new List<(object Raster, double X, double Y, double W, double H, string? Role)>();
        for (var i = 0; i < Convert.ToInt32(Get(rasters, "Count")); i++)
        {
            var raster = Item(rasters, "Raster", i);
            var b = ReadBounds(raster);
            var role = Convert.ToBoolean(Get(raster, "InsertionType")) && Convert.ToBoolean(Get(raster, "Valid"))
                ? CenteredRole(left, b.X, b.Y, b.W, b.H) : null;
            bounds.Add((raster, b.X, b.Y, b.W, b.H, role));
        }
        var added = new List<string>();
        var sizes = new List<string>();
        var skipped = new List<string>();
        var replaced = new List<string>();
        var pendingRemoval = new List<object>();
        foreach (var (role, path) in paths)
        {
            var bottom = Rows[role];
            var sizePercent = percentages[role];
            var offset = offsets is not null && offsets.TryGetValue(role, out var dy) ? dy : 0d;
            var image = images[role];
            var expected = Fit(left, bottom, image.Width, image.Height, sizePercent, offset);
            // Match by centre, not overlap: large signatures can cross neighbouring cells.
            // Legacy embedded raster filenames do not reliably identify the signer.
            var candidates = bounds.Where(b => b.Role == role).ToArray();
            if (replaceExisting && candidates.Length > 1)
                throw new InvalidOperationException($"PNG: {role}: несколько растров в центре графы; замена неоднозначна.");
            if (bounds.Any(b => (!replaceExisting || b.Role is null) && (Overlaps(left, bottom, b.X, b.Y, b.W, b.H) ||
                Intersects(expected.X, expected.Y, expected.Width, expected.Height, b.X, b.Y, b.W, b.H))))
            {
                if (replaceExisting) throw new InvalidOperationException($"PNG: {role}: посторонний или нераспознанный растр пересекает графу; замена отменена.");
                skipped.Add(role);
                continue;
            }
            var raster = ComDispatch.InvokeMethod(rasters, "Add") ?? throw new InvalidOperationException("PNG: Rasters.Add вернул null.");
            Set(raster, "InsertionType", true); Set(raster, "FileName", path); Set(raster, "InsertionType", true); Set(raster, "Scale", 1d);
            Place(raster, left + 0.3, bottom + 0.2);
            var width = Convert.ToDouble(Get(raster, "Width")); var height = Convert.ToDouble(Get(raster, "Height"));
            var fit = Fit(left, bottom, width, height, sizePercent, offset);
            if (Math.Abs(fit.Width - expected.Width) > 0.02 || Math.Abs(fit.Height - expected.Height) > 0.02)
                throw new InvalidOperationException("PNG: пропорции КОМПАС отличаются от предпросмотра.");
            if (Math.Abs(fit.Width - width) > 0.00001)
            {
                Set(raster, "Scale", Convert.ToDouble(Get(raster, "Scale")) * fit.Width / width);
                Check(ComDispatch.InvokeMethod(raster, "Update"), "масштабирование");
            }
            width = Convert.ToDouble(Get(raster, "Width")); height = Convert.ToDouble(Get(raster, "Height"));
            if (!double.IsFinite(width) || !double.IsFinite(height) || width <= 0 || height <= 0 || Math.Abs(width - fit.Width) > 0.02 || Math.Abs(height - fit.Height) > 0.02)
                throw new InvalidOperationException("PNG: не удалось установить требуемый размер растра.");
            Place(raster, left + (CellWidth - width) / 2, bottom + (CellHeight - height) / 2 + offset);
            if (!Convert.ToBoolean(Get(raster, "InsertionType")) || !Convert.ToBoolean(Get(raster, "Valid")))
                throw new InvalidOperationException("PNG: внедрение растра не подтверждено.");
            _ = ReadBounds(raster);
            if (replaceExisting && candidates.Length == 1)
            {
                pendingRemoval.Add(candidates[0].Raster);
                replaced.Add(role);
            }
            else added.Add(role);
            sizes.Add($"{role}: {sizePercent}%, Y={offset:+0.0;-0.0;0.0} мм, Scale={Convert.ToDouble(Get(raster, "Scale")):0.###}, {width:0.##}×{height:0.##} мм");
        }
        // Create and verify every new raster before deleting any old raster. The gateway
        // saves only after this method succeeds; Close(0) discards a failed unsaved edit.
        foreach (var old in pendingRemoval)
            Check(ComDispatch.InvokeMethod(old, "Delete"), "удаление прежней подписи");
        return $"PNG: заменено {replaced.Count} ({string.Join(", ", replaced)}); добавлено {added.Count} ({string.Join(", ", added)}); занято {skipped.Count} ({string.Join(", ", skipped)}); {string.Join("; ", sizes)}";
    }

    internal static string? CenteredRole(double left, double x, double y, double w, double h)
    {
        if (!double.IsFinite(x) || !double.IsFinite(y) || !double.IsFinite(w) || !double.IsFinite(h) ||
            w <= 0 || h <= 0 || w > TargetSignatureWidth * MaxSizePercent / 100 + 0.05 || h > TargetSignatureHeight * MaxSizePercent / 100 + 0.05 ||
            Math.Abs(x + w / 2 - left - CellWidth / 2) > 0.05) return null;
        foreach (var (role, bottom) in Rows)
            {
            var offset = y + h / 2 - bottom - CellHeight / 2;
            // Legacy centred images and new shifted images. The ±2 mm range
            // is strictly smaller than half the 5 mm row pitch.
            if (Math.Abs(offset) <= 0.05 || (Math.Abs(offset) <= MaxVerticalOffsetMm + 0.025 && Math.Abs(offset * 10 - Math.Round(offset * 10)) <= 0.25)) return role;
        }
        return null;
    }

    private static (double X, double Y, double W, double H) ReadBounds(object raster)
    {
        object?[] args = [0d, 0d, 0d, false];
        Check(ComDispatch.InvokeMethodWithByRef(raster, "GetPlacement", args, 0, 1, 2, 3), "координаты");
        var x = Convert.ToDouble(args[0]); var y = Convert.ToDouble(args[1]);
        var angle = Convert.ToDouble(args[2]); var w = Convert.ToDouble(Get(raster, "Width")); var h = Convert.ToDouble(Get(raster, "Height"));
        if (!double.IsFinite(x) || !double.IsFinite(y) || !double.IsFinite(angle) || !double.IsFinite(w) || !double.IsFinite(h) || w <= 0 || h <= 0 || Math.Abs(angle) > 0.000001 || Convert.ToBoolean(args[3]))
            throw new InvalidOperationException("PNG: невозможно безопасно определить границы существующего растра.");
        return (x, y, w, h);
    }

    private static void Place(object raster, double x, double y)
    {
        Check(ComDispatch.InvokeMethod(raster, "SetPlacement", x, y, 0d, false), "размещение");
        Check(ComDispatch.InvokeMethod(raster, "Update"), "обновление");
    }
    private static void Check(object? result, string operation)
    {
        if (!Convert.ToBoolean(result)) throw new InvalidOperationException($"PNG: сбой операции «{operation}».");
    }
    private static object Get(object obj, string name) => ComDispatch.GetProperty(obj, name) ?? throw new InvalidOperationException($"PNG: отсутствует {name}.");
    private static void Set(object obj, string name, object value) => ComDispatch.SetProperty(obj, name, value);
    private static object Item(object obj, string name, int index)
    {
        object? result;
        try { result = obj.GetType().InvokeMember(name, BindingFlags.Public | BindingFlags.Instance | BindingFlags.IgnoreCase | BindingFlags.OptionalParamBinding | BindingFlags.GetProperty, null, obj, [index]); }
        catch { result = ComDispatch.InvokeMethod(obj, name, index); }
        return result ?? throw new InvalidOperationException($"PNG: отсутствует {name}[{index}].");
    }
    [ComImport, Guid("d603fec9-75b7-4fa5-918f-47074c45b848"), InterfaceType(ComInterfaceType.InterfaceIsIDispatch)]
    private interface IDrawingContainerRaster
    {
        [DispId(5014)] object Rasters { [return: MarshalAs(UnmanagedType.IDispatch)] get; }
    }
}
