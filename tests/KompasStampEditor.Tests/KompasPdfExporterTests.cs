using System.IO;
using System.Text;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using PdfSharp.Pdf.IO;
using KompasStampEditor.Models;
using KompasStampEditor.Services;
using Xunit;

namespace KompasStampEditor.Tests;

public sealed class KompasPdfExporterTests : IDisposable
{
    private readonly string _testDirectory;
    private readonly string _outputPath;

    public KompasPdfExporterTests()
    {
        _testDirectory = Path.Combine(Path.GetTempPath(), "KompasPdfExporterTests_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_testDirectory);
        _outputPath = Path.Combine(_testDirectory, "output.pdf");
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_testDirectory))
            {
                Directory.Delete(_testDirectory, recursive: true);
            }
        }
        catch
        {
            // Ignore test cleanup errors
        }
    }

    [Fact]
    public void SpecificationPngOnly_DrawsImageInPdfWithoutSavingSource()
    {
        var (document, result) = ExportSpecification("KompasV24_A4_Color.pdf");
        Assert.True(result.Success, result.Message);
        Assert.True(result.PdfCreated);
        Assert.False(result.StampUpdated);
        Assert.False(document.Saved);
        Assert.False(document.Stamp.Updated);
        Assert.Empty(document.Stamp.Values);
        Assert.Equal(0, document.CloseMode);

        using var pdf = PdfReader.Open(_outputPath, PdfDocumentOpenMode.Modify);
        var contents = pdf.Pages[0].Contents;
        Assert.True(contents.Elements.Count > 1);
        var overlay = string.Empty;
        foreach (var content in contents) overlay = Encoding.ASCII.GetString(content.Stream.UnfilteredValue);
        Assert.Contains(" Do", overlay);
    }

    [Fact]
    public void SpecificationPngOnly_RejectsWrongPageSizeAndPreservesPreviousPdf()
    {
        File.WriteAllText(_outputPath, "previous");
        var (document, result) = ExportSpecification("KompasV24_A3H.pdf");
        Assert.False(result.Success);
        Assert.Contains("A4", result.Message);
        Assert.Equal(PdfExportStatus.Failed, result.PdfStatus);
        Assert.False(document.Saved);
        Assert.Equal("previous", File.ReadAllText(_outputPath));
    }

    private (FakeKompasDocument Document, ProcessingResult Result) ExportSpecification(string fixture)
    {
        var png = Path.Combine(_testDirectory, "marker.png");
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(BitmapSource.Create(2, 1, 96, 96, PixelFormats.Rgb24,
            null, new byte[] { 0, 0, 255, 0, 0, 255 }, 6)));
        using (var stream = File.Create(png)) encoder.Save(stream);

        var document = new FakeKompasDocument { DocumentType = 3, ReadOnly = true };
        document.LayoutSheets.Item(0).LayoutLibraryFileName = "GRAPHIC_2023.LYT";
        var application = new FakeKompasApplication(document)
        {
            Converter = new FakePdfConverter { Fixture = Path.Combine(AppContext.BaseDirectory, "Fixtures", fixture) },
        };
        using var gateway = new KompasComGateway(
            new StubActiveObjectResolver(new FakeKompasApi5(application)), new StubComActivator(null));
        var result = gateway.UpdateStamp(@"D:\spec.spw",
            new Dictionary<string, string> { ["PNG: Разработал"] = png }, _outputPath);
        return (document, result);
    }

    [Fact]
    public void Export_UsesConverterWithoutDialogAndForcesAllPagesIntoOneFile()
    {
        var converter = new FakePdfConverter { PdfCommand = 37 };
        var application = new FakePdfApplication(converter);
        var document = new FakePdfDocument();
        var exporter = new KompasPdfExporter(new PdfFilePublisher());

        var result = exporter.Export(application, document, @"D:\source.spw", DocumentKind.Specification, _outputPath);

        Assert.True(result.Success);
        Assert.Equal(37, converter.ConvertCommand);
        Assert.False(converter.ShowParameters);
        Assert.True(converter.Parameters.AllPages);
        Assert.True(converter.Parameters.SingleFile);
        Assert.Equal(1, converter.ColorAtConvert);
        Assert.False(converter.GrayAtConvert);
        Assert.Equal(3, converter.Parameters.ColorType);
        Assert.True(converter.Parameters.GrayScale);
        Assert.Equal(300, converter.ResolutionAtConvert);
        Assert.False(converter.CropAtConvert);
        var drawing = exporter.Export(application, document, @"D:\source.cdw", DocumentKind.Drawing, _outputPath);
        Assert.True(drawing.Success, drawing.Message);
        Assert.Equal(600, converter.ResolutionAtConvert);
        Assert.True(converter.CropAtConvert);
        Assert.Equal(300, converter.Parameters.Resolution);
        Assert.False(converter.Parameters.CutByFormat);
        Assert.Equal(0, converter.Parameters.FilterFlags);
        Assert.True(File.Exists(_outputPath));
    }

    [Fact]
    public void Export_DrawingDoesNotFallBackToUnsafeSaveAsWhenConverterIsUnavailable()
    {
        var application = new FakePdfApplication(converter: null);
        var document = new FakePdfDocument { SaveAsWritesPdf = true };
        var exporter = new KompasPdfExporter(new PdfFilePublisher());

        var result = exporter.Export(application, document, @"D:\source.cdw", DocumentKind.Drawing, _outputPath);

        Assert.False(result.Success);
        Assert.False(document.SaveAsCalled);
        Assert.False(File.Exists(_outputPath));
    }

    [Fact]
    public void Export_ReturnsFailureWhenBothConverterAndSaveAsFail()
    {
        var application = new FakePdfApplication(converter: null);
        var document = new FakePdfDocument { SaveAsWritesPdf = false };
        var exporter = new KompasPdfExporter(new PdfFilePublisher());

        var result = exporter.Export(application, document, @"D:\source.cdw", DocumentKind.Drawing, _outputPath);

        Assert.False(result.Success);
        Assert.False(File.Exists(_outputPath));
    }
}

public sealed class FakePdfApplication(FakePdfConverter? converter)
{
    public FakePdfConverter? Converter => converter;
}

public sealed class FakePdfConverter
{
    public string? Fixture { get; init; }
    public int PdfCommand { get; set; } = 42;

    public int ConvertCommand { get; private set; }

    public bool ShowParameters { get; private set; }

    public FakePdfParameters Parameters { get; } = new();
    public int ColorAtConvert { get; private set; }
    public int ResolutionAtConvert { get; private set; }
    public bool CropAtConvert { get; private set; }
    public bool GrayAtConvert { get; private set; }

    public string GetFilter(int docType, bool saveAs, ref int command)
    {
        if (docType == 1)
        {
            command = PdfCommand;
            return "Adobe PDF (*.pdf)|*.pdf|";
        }

        return string.Empty;
    }

    public FakePdfParameters ConverterParameters(int command) => Parameters;

    public int Convert(string inputFile, string outputFile, int command, bool showParam)
    {
        ConvertCommand = command;
        ShowParameters = showParam;
        ColorAtConvert = Parameters.ColorType;
        ResolutionAtConvert = Parameters.Resolution;
        CropAtConvert = Parameters.CutByFormat;
        GrayAtConvert = Parameters.GrayScale;
        if (Fixture is null) File.WriteAllBytes(outputFile, Encoding.ASCII.GetBytes("%PDF-1.7\nSample content"));
        else File.Copy(Fixture, outputFile);
        return 1;
    }
}

public sealed class FakePdfParameters
{
    public int Resolution { get; set; } = 300;
    public int FilterFlags { get; set; }
    public bool CutByFormat { get; set; }
    public bool AllPages { get; set; }

    public bool SingleFile { get; set; }

    public int Sheets { get; set; }

    public int MultiPageOutput { get; set; }
    public int ColorType { get; set; } = 3;
    public bool GrayScale { get; set; } = true;
}

public sealed class FakePdfDocument
{
    public bool SaveAsCalled { get; private set; }

    public bool SaveAsWritesPdf { get; set; }

    public void SaveAs(string path)
    {
        SaveAsCalled = true;
        if (SaveAsWritesPdf)
        {
            File.WriteAllBytes(path, Encoding.ASCII.GetBytes("%PDF-1.7\nSaveAs content"));
        }
    }
}
