using System.IO;
using PdfSharp.Drawing;
using PdfSharp.Pdf.IO;

namespace KompasStampEditor.Services;

// KOMPAS v24 accepts a raster text line in a specification stamp, but omits it
// when printing. Draw only on the temporary PDF, before its atomic publication.
internal static class SpecificationPdfSignatures
{
    // GRAPHIC layout 17, first sheet. Bottom edges in mm from the sheet origin.
    private static readonly Dictionary<string, (int Cell, double Bottom)> Rows = new(StringComparer.Ordinal)
    {
        ["Разработал"] = (120, 25),
        ["Проверил"] = (121, 20),
        ["Т.контр."] = (123, 15),
        ["Н.контр."] = (124, 10),
        ["Утвердил"] = (125, 5),
        ["Изм."] = (170, 35),
    };

    private sealed record Placement(byte[] Png, double X, double Y, double Width, double Height);

    internal static Action<string> Prepare(
        IReadOnlyDictionary<string, string> paths,
        IReadOnlyDictionary<string, string> values,
        Func<int, bool> isOccupied)
    {
        var placements = new List<Placement>();
        foreach (var (role, path) in paths)
        {
            if (!Rows.TryGetValue(role, out var row))
                throw new InvalidOperationException($"Неизвестная графа подписи: {role}");
            if (isOccupied(row.Cell))
                throw new InvalidOperationException($"Графа подписи «{role}» в SPW занята. Наложение PNG отменено.");

            var bytes = File.ReadAllBytes(path);
            using var stream = new MemoryStream(bytes);
            var image = SignatureRaster.LoadPng(stream);
            var fit = SignatureRaster.Fit(60, row.Bottom, image.Width, image.Height,
                SignatureRaster.GetSizePercent(values, role), SignatureRaster.GetVerticalOffset(values, role));
            placements.Add(new(bytes, fit.X, fit.Y, fit.Width, fit.Height));
        }
        return pdfPath => Draw(pdfPath, placements);
    }

    private static void Draw(string path, IEnumerable<Placement> placements)
    {
        using var input = new MemoryStream(File.ReadAllBytes(path));
        using var pdf = PdfReader.Open(input, PdfDocumentOpenMode.Modify);
        if (pdf.PageCount == 0) throw new InvalidDataException("В PDF нет страниц.");
        var page = pdf.Pages[0];
        var unit = page.Elements.GetReal("/UserUnit");
        var pointsPerMm = 72d / 25.4 / (unit == 0 ? 1 : unit);
        if (page.Rotate != 0 || page.MediaBox.X1 != 0 || page.MediaBox.Y1 != 0 ||
            Math.Abs(page.Width.Point / pointsPerMm - 210) > 0.2 ||
            Math.Abs(page.Height.Point / pointsPerMm - 297) > 0.2)
            throw new InvalidDataException("PNG для SPW требует первого листа A4 книжной ориентации.");

        using (var graphics = XGraphics.FromPdfPage(page, XGraphicsPdfPageOptions.Append))
        {
            foreach (var placement in placements)
            {
                using var stream = new MemoryStream(placement.Png);
                using var image = XImage.FromStream(stream);
                graphics.DrawImage(image, placement.X * pointsPerMm,
                    page.Height.Point - (placement.Y + placement.Height) * pointsPerMm,
                    placement.Width * pointsPerMm, placement.Height * pointsPerMm);
            }
        }
        pdf.Save(path);
    }
}
