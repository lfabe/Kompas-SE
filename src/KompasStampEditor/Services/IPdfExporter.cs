using KompasStampEditor.Models;

namespace KompasStampEditor.Services;

public interface IPdfExporter
{
    PdfExportResult Export(
        object application,
        object document,
        string sourceFilePath,
        DocumentKind kind,
        string outputPath,
        Action<string>? finishPdf = null);
}
