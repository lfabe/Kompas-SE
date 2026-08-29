namespace KompasStampEditor.Models;

public enum ProcessingOutcome
{
    Success,
    PartialSuccess,
    Failed,
}

public enum PdfExportStatus
{
    NotRequested,
    Succeeded,
    Failed,
}

public sealed record DocumentProcessingItem(string SourcePath, string? PdfOutputPath);

public sealed record PdfExportResult(bool Success, string Message)
{
    public static PdfExportResult Succeeded(string message = "PDF создан") => new(true, message);
    public static PdfExportResult Failed(string message) => new(false, message);
}
