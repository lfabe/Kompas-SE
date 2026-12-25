using System.IO;

namespace KompasStampEditor.Models;

public sealed record ProcessingResult(
    string FilePath,
    DocumentKind DocumentKind,
    ProcessingOutcome Outcome,
    string Message,
    string? PdfPath = null,
    PdfExportStatus PdfStatus = PdfExportStatus.NotRequested,
    string? PdfMessage = null)
{
    public bool PdfOnly { get; init; }
    public bool StampUpdated => !PdfOnly && Outcome is ProcessingOutcome.Success or ProcessingOutcome.PartialSuccess;
    public bool PdfCreated => PdfStatus == PdfExportStatus.Succeeded;
    public bool Success => Outcome == ProcessingOutcome.Success;

    public ProcessingResult(string path, DocumentKind kind, bool success, string message)
        : this(path, kind, success ? ProcessingOutcome.Success : ProcessingOutcome.Failed, message)
    {
    }

    public static ProcessingResult StampFailure(string path, DocumentKind kind, string message) =>
        new(path, kind, ProcessingOutcome.Failed, message);

    public static ProcessingResult SuccessWithoutPdf(string path, DocumentKind kind) =>
        new(path, kind, ProcessingOutcome.Success, "Штамп обновлён");

    public static ProcessingResult SuccessWithPdf(
        string path,
        DocumentKind kind,
        string pdfPath,
        string pdfMessage) =>
        new(path, kind, ProcessingOutcome.Success, "Штамп обновлён; PDF создан", pdfPath,
            PdfExportStatus.Succeeded, pdfMessage);

    public static ProcessingResult PartialPdfFailure(
        string path,
        DocumentKind kind,
        string pdfPath,
        string pdfMessage) =>
        new(path, kind, ProcessingOutcome.PartialSuccess, "Штамп обновлён; PDF не создан", pdfPath,
            PdfExportStatus.Failed, pdfMessage);
}

public sealed record ProcessingProgress(int Current, int Total, ProcessingResult Result);

public static class DocumentKindExtensions
{
    public static DocumentKind FromPath(string filePath) => Path.GetExtension(filePath).ToLowerInvariant() switch
    {
        ".cdw" => DocumentKind.Drawing,
        ".frw" => DocumentKind.Fragment,
        ".spw" => DocumentKind.Specification,
        _ => DocumentKind.Unknown,
    };

    public static string ToDisplayName(this DocumentKind kind) => kind switch
    {
        DocumentKind.Drawing => "Чертеж",
        DocumentKind.Fragment => "Фрагмент",
        DocumentKind.Specification => "Спецификация",
        _ => "Неизвестный",
    };
}
