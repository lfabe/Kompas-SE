using System.IO;
using System.Text;
using KompasStampEditor.Models;
using KompasStampEditor.Services;
using Xunit;

namespace KompasStampEditor.Tests;

public sealed class PdfFilePublisherTests : IDisposable
{
    private readonly string _testDirectory;
    private readonly string _outputPath;

    public PdfFilePublisherTests()
    {
        _testDirectory = Path.Combine(Path.GetTempPath(), "PdfPublisherTests_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_testDirectory);
        _outputPath = Path.Combine(_testDirectory, "sub", "test.pdf");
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
            // Ignore cleanup failures in test teardown
        }
    }

    [Fact]
    public void Publish_ReplacesExistingPdfOnlyAfterValidTemporaryPdf()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_outputPath)!);
        File.WriteAllText(_outputPath, "old content");
        var publisher = new PdfFilePublisher();

        var result = publisher.Publish(_outputPath, temporaryPath =>
        {
            File.WriteAllBytes(temporaryPath, Encoding.ASCII.GetBytes("%PDF-1.7\nnew stream data"));
            return PdfExportResult.Succeeded();
        });

        Assert.True(result.Success);
        Assert.StartsWith("%PDF-", File.ReadAllText(_outputPath));
        var tempFiles = Directory.GetFiles(Path.GetDirectoryName(_outputPath)!, "*.tmp.pdf");
        Assert.Empty(tempFiles);
    }

    [Fact]
    public void Publish_PreservesExistingPdfWhenExportFails()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_outputPath)!);
        File.WriteAllText(_outputPath, "old content");
        var publisher = new PdfFilePublisher();

        var result = publisher.Publish(_outputPath, _ => PdfExportResult.Failed("converter failed"));

        Assert.False(result.Success);
        Assert.Equal("old content", File.ReadAllText(_outputPath));
    }

    [Fact]
    public void Publish_PreservesExistingPdfWhenSignatureIsInvalid()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_outputPath)!);
        File.WriteAllText(_outputPath, "old content");
        var publisher = new PdfFilePublisher();

        var result = publisher.Publish(_outputPath, temporaryPath =>
        {
            File.WriteAllBytes(temporaryPath, Encoding.ASCII.GetBytes("NOT_A_PDF"));
            return PdfExportResult.Succeeded();
        });

        Assert.False(result.Success);
        Assert.Contains("неверная сигнатура", result.Message);
        Assert.Equal("old content", File.ReadAllText(_outputPath));
        var tempFiles = Directory.GetFiles(Path.GetDirectoryName(_outputPath)!, "*.tmp.pdf");
        Assert.Empty(tempFiles);
    }

    [Fact]
    public void Publish_PreservesExistingPdfWhenOutputFileIsLocked()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_outputPath)!);
        File.WriteAllText(_outputPath, "old content");
        var publisher = new PdfFilePublisher();

        using (var lockStream = File.Open(_outputPath, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            var result = publisher.Publish(_outputPath, temporaryPath =>
            {
                File.WriteAllBytes(temporaryPath, Encoding.ASCII.GetBytes("%PDF-1.7\nvalid"));
                return PdfExportResult.Succeeded();
            });

            Assert.False(result.Success);
            Assert.Contains("Ошибка публикации PDF", result.Message);
        }

        Assert.Equal("old content", File.ReadAllText(_outputPath));
        var tempFiles = Directory.GetFiles(Path.GetDirectoryName(_outputPath)!, "*.tmp.pdf");
        Assert.Empty(tempFiles);
    }
}
