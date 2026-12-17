using System.IO;
using System.Text;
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
    public int PdfCommand { get; set; } = 42;

    public int ConvertCommand { get; private set; }

    public bool ShowParameters { get; private set; }

    public FakePdfParameters Parameters { get; } = new();
    public int ColorAtConvert { get; private set; }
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
        GrayAtConvert = Parameters.GrayScale;
        File.WriteAllBytes(outputFile, Encoding.ASCII.GetBytes("%PDF-1.7\nSample content"));
        return 1;
    }
}

public sealed class FakePdfParameters
{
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
