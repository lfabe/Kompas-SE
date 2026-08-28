using System.IO;

namespace KompasStampEditor.Models;

public sealed record ProcessingResult(
    string FilePath,
    DocumentKind DocumentKind,
    bool Success,
    string Message);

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

