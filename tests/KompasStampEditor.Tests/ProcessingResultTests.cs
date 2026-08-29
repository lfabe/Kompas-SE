using KompasStampEditor.Models;
using Xunit;

namespace KompasStampEditor.Tests;

public sealed class ProcessingResultTests
{
    [Fact]
    public void PartialResult_ReportsSavedStampAndFailedPdf()
    {
        var result = new ProcessingResult(
            @"D:\a.cdw",
            DocumentKind.Drawing,
            ProcessingOutcome.PartialSuccess,
            "Штамп обновлён; PDF не создан",
            @"E:\PDF\a.pdf",
            PdfExportStatus.Failed,
            "converter failed");

        Assert.True(result.StampUpdated);
        Assert.False(result.PdfCreated);
        Assert.False(result.Success);
        Assert.Equal(PdfExportStatus.Failed, result.PdfStatus);
        Assert.Equal(@"E:\PDF\a.pdf", result.PdfPath);
        Assert.Equal("converter failed", result.PdfMessage);
    }

    [Fact]
    public void FailedStamp_DoesNotReportPdfFailure()
    {
        var result = ProcessingResult.StampFailure(
            @"D:\a.cdw",
            DocumentKind.Drawing,
            "stamp failed");

        Assert.False(result.StampUpdated);
        Assert.False(result.PdfCreated);
        Assert.False(result.Success);
        Assert.Equal(PdfExportStatus.NotRequested, result.PdfStatus);
        Assert.Null(result.PdfPath);
        Assert.Null(result.PdfMessage);
    }

    [Fact]
    public void SuccessWithPdf_ReportsBothSuccessful()
    {
        var result = ProcessingResult.SuccessWithPdf(
            @"D:\a.cdw",
            DocumentKind.Drawing,
            @"E:\PDF\a.pdf",
            "PDF создан");

        Assert.True(result.StampUpdated);
        Assert.True(result.PdfCreated);
        Assert.True(result.Success);
        Assert.Equal(PdfExportStatus.Succeeded, result.PdfStatus);
        Assert.Equal(@"E:\PDF\a.pdf", result.PdfPath);
    }

    [Fact]
    public void SuccessWithoutPdf_ReportsStampSuccessOnly()
    {
        var result = ProcessingResult.SuccessWithoutPdf(@"D:\a.cdw", DocumentKind.Drawing);

        Assert.True(result.StampUpdated);
        Assert.False(result.PdfCreated);
        Assert.True(result.Success);
        Assert.Equal(PdfExportStatus.NotRequested, result.PdfStatus);
    }
}
