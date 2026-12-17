using System.Text;
using KompasStampEditor.Services;
using PdfSharp.Pdf.IO;
using Xunit;

namespace KompasStampEditor.Tests;

public sealed class PdfOuterFrameTests
{
    [Theory]
    [InlineData("KompasV24_A4_Color.pdf")]
    [InlineData("KompasV24_A3H.pdf")]
    [InlineData("KompasV24_A1x4H.pdf")]
    [InlineData("KompasV24_A4x4H.pdf")]
    [InlineData("KompasV24_A4x4V.pdf")]
    public void RemovesOnlyVerifiedOuterContourAndKeepsPageDimensions(string fixture)
    {
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".pdf");
        File.Copy(Path.Combine(AppContext.BaseDirectory, "Fixtures", fixture), path);
        try
        {
            var before = Read(path);
            var expected = PdfOuterFrame.RemoveVerifiedBlock(before.Bytes, before.Width, before.Height, before.Unit);
            Assert.Equal(1, PdfOuterFrame.RemoveFromFile(path));
            var after = Read(path);
            // PDFsharp serializes page boxes with finite decimal precision.
            // Permit at most 1 micrometre, not a visible geometry change.
            const double tolerancePoints = 0.001 * 72.0 / 25.4;
            Assert.InRange(Math.Abs(before.Width - after.Width), 0.0, tolerancePoints);
            Assert.InRange(Math.Abs(before.Height - after.Height), 0.0, tolerancePoints);
            Assert.Equal(expected, after.Bytes);
            Assert.Equal(before.Unit, after.Unit);
            Assert.Contains(before.Unit == 2 ? "7 w\n236 " : "14 w\n472 ", Encoding.Latin1.GetString(after.Bytes));
            Assert.Throws<InvalidDataException>(() => PdfOuterFrame.RemoveFromFile(path));
            Assert.Equal(after.Bytes, Read(path).Bytes);
        }
        finally { File.Delete(path); }
    }

    [Theory]
    [InlineData("KompasV24_A4x4H.pdf", "19724", "19723")]
    [InlineData("KompasV24_A4x4V.pdf", "19724", "19723")]
    public void RejectsInnerContourBeyondOneGridStep(string fixture, string coordinate, string invalid)
    {
        var before = Read(Path.Combine(AppContext.BaseDirectory, "Fixtures", fixture));
        var text = Encoding.Latin1.GetString(before.Bytes);
        var altered = text.Replace(coordinate, invalid, StringComparison.Ordinal);
        Assert.NotEqual(text, altered);
        Assert.Throws<InvalidDataException>(() => PdfOuterFrame.RemoveVerifiedBlock(
            Encoding.Latin1.GetBytes(altered), before.Width, before.Height, before.Unit));
    }

    [Fact]
    public void RejectsUnknownOrAmbiguousContourWithoutChangingInput()
    {
        var input = Encoding.ASCII.GetBytes("0.12 0 0 -0.12 0 842.03998 cm\n0 0 m\n4961 0 l\ns\n");
        var clone = input.ToArray();
        Assert.Throws<InvalidDataException>(() => PdfOuterFrame.RemoveVerifiedBlock(input, 595.44, 842.04));
        Assert.Equal(clone, input);
    }

    private static (double Width, double Height, byte[] Bytes, double Unit) Read(string path)
    {
        using var doc = PdfReader.Open(path, PdfDocumentOpenMode.Modify);
        var page = doc.Pages[0];
        byte[]? bytes = null;
        foreach (var content in page.Contents) bytes = content.Stream.UnfilteredValue;
        var unit = page.Elements.GetReal("/UserUnit");
        return (page.Width.Point, page.Height.Point, bytes!, unit == 0 ? 1 : unit);
    }
}
