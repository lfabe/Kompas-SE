using KompasStampEditor.Models;
using KompasStampEditor.Services;
using Xunit;

namespace KompasStampEditor.Tests;

public sealed class ProcessingSummaryTests
{
    [Fact]
    public void From_CountsStampAndPdfOutcomesSeparately()
    {
        var results = new[]
        {
            ProcessingResult.SuccessWithPdf(@"D:\a.cdw", DocumentKind.Drawing, @"E:\a.pdf", "ok"),
            ProcessingResult.PartialPdfFailure(@"D:\b.spw", DocumentKind.Specification, @"E:\b.pdf", "pdf failed"),
            ProcessingResult.StampFailure(@"D:\c.frw", DocumentKind.Fragment, "stamp failed"),
            ProcessingResult.SuccessWithoutPdf(@"D:\d.cdw", DocumentKind.Drawing),
        };

        var summary = ProcessingSummary.From(results);

        Assert.Equal(4, summary.Total);
        Assert.Equal(3, summary.StampsUpdated);
        Assert.Equal(1, summary.PdfsCreated);
        Assert.Equal(1, summary.PdfFailures);
        Assert.Equal(1, summary.StampFailures);
    }
}
