using System.IO;
using System.Text;
using System.Globalization;
using System.Text.RegularExpressions;
using PdfSharp.Pdf.IO;

namespace KompasStampEditor.Services;

// Deliberately narrow: the exact Haru content layout verified with KOMPAS v24 standard and extended sheets.
// Never guess from a bounding box or remove arbitrary paths. Reject unknown layouts.
internal static class PdfOuterFrame
{
    internal static int RemoveFromFile(string path)
    {
        var output = path + ".noframe.pdf";
        try
        {
            int pages;
            using (var document = PdfReader.Open(path, PdfDocumentOpenMode.Modify))
            {
                pages = document.PageCount;
                if (pages == 0) throw new InvalidDataException("PDF: нет листов.");
                for (var i = 0; i < pages; i++)
                {
                    var page = document.Pages[i];
                    if (page.Rotate != 0 || page.Contents.Elements.Count != 1)
                        throw new InvalidDataException($"PDF: лист {i + 1}, неизвестная структура страницы.");
                    foreach (var content in page.Contents)
                    {
                        var before = content.Stream.UnfilteredValue;
                        var unit = page.Elements.GetReal("/UserUnit");
                        var after = RemoveVerifiedBlock(before, page.Width.Point, page.Height.Point, unit == 0 ? 1 : unit);
                        content.Elements.Remove("/Filter");
                        content.Elements.Remove("/DecodeParms");
                        content.Stream.Value = after;
                    }
                }
                document.Save(output);
            }
            File.Move(output, path, overwrite: true);
            return pages;
        }
        finally
        {
            if (File.Exists(output)) File.Delete(output);
        }
    }

    internal static byte[] RemoveVerifiedBlock(byte[] bytes, double pageWidth, double pageHeight, double userUnit = 1)
    {
        // KOMPAS Haru uses raw PDF units, and UserUnit=2 on large sheets.
        if (userUnit != 1 && userUnit != 2 || !double.IsFinite(pageWidth) || !double.IsFinite(pageHeight))
            throw new InvalidDataException("PDF: неизвестный масштаб единиц страницы.");
        var text = Encoding.Latin1.GetString(bytes);
        var matrix = Regex.Match(text, @"\A0\.12 0 0 -0\.12 0 ([0-9.]+) cm\n");
        if (!matrix.Success || !double.TryParse(matrix.Groups[1].Value, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var matrixHeight) || Math.Abs(matrixHeight - pageHeight) > 0.01)
            throw new InvalidDataException("PDF: неизвестная матрица координат.");
        var contour = Regex.Match(text, @"\n0 (\d+) m\n0 0 l\ns\n0 0 m\n(\d+) 0 l\ns\n");
        if (!contour.Success || !int.TryParse(contour.Groups[1].Value, out var h) || !int.TryParse(contour.Groups[2].Value, out var w))
            throw new InvalidDataException("PDF: нет контура по границам листа.");
        var margin = userUnit == 2 ? 59 : 118;
        var left = margin * 4;
        var innerWidth = userUnit == 2 ? 7 : 14;
        if (w <= left + margin || h <= 2 * margin || Math.Abs(pageWidth - (w + 1) * 0.12) > 0.121 || Math.Abs(pageHeight - (h + 1) * 0.12) > 0.121)
            throw new InvalidDataException("PDF: неизвестные размеры контура.");
        var outer = $"0 {h} m\n0 0 l\ns\n0 0 m\n{w} 0 l\ns\n{w} 0 m\n{w} {h} l\ns\n{w} {h} m\n0 {h} l\ns\n";
        // Haru rounds the outer and inner endpoints independently. A4x4 has
        // 19843 on its long outer edge and 19724 on the inner edge (119, not 118).
        // Accept at most one raw grid step of additional rounding on the far
        // edges, but still require the complete, ordered, closed inner contour.
        var start = -1;
        for (var dr = 0; dr <= 1; dr++)
        for (var db = 0; db <= 1; db++)
        {
            var r = w - margin - dr;
            var b = h - margin - db;
            var inner = $"{innerWidth} w\n{left} {b} m\n{left} {margin} l\ns\n{left} {margin} m\n{r} {margin} l\ns\n{r} {margin} m\n{r} {b} l\ns\n{r} {b} m\n{left} {b} l\ns\n";
            var pattern = "\n" + outer + inner;
            var candidate = text.IndexOf(pattern, StringComparison.Ordinal);
            if (candidate < 0) continue;
            if (start >= 0 || text.IndexOf(pattern, candidate + 1, StringComparison.Ordinal) >= 0)
                throw new InvalidDataException("PDF: внешняя рамка не распознана однозначно; файл не опубликован.");
            start = candidate;
        }
        if (start < 0)
            throw new InvalidDataException("PDF: внешняя рамка не распознана однозначно; файл не опубликован.");
        return Encoding.Latin1.GetBytes(text.Remove(start + 1, outer.Length));
    }
}
