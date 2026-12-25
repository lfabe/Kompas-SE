using KompasStampEditor.Models;

namespace KompasStampEditor.Services;

public sealed record ProcessingSummary(
    int Total,
    int StampsUpdated,
    int PdfsCreated,
    int PdfFailures,
    int StampFailures)
{
    public static ProcessingSummary From(IReadOnlyList<ProcessingResult> results) => new(
        results.Count,
        results.Count(x => x.StampUpdated),
        results.Count(x => x.PdfCreated),
        results.Count(x => x.PdfStatus == PdfExportStatus.Failed),
        results.Count(x => !x.PdfOnly && x.Outcome == ProcessingOutcome.Failed));
}
