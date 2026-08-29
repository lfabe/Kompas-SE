using System.IO;
using System.Text;
using KompasStampEditor.Models;

namespace KompasStampEditor.Services;

public sealed class PdfFilePublisher
{
    private static readonly byte[] PdfHeader = "%PDF-"u8.ToArray();

    public PdfExportResult Publish(string outputPath, Func<string, PdfExportResult> exportToTemporaryPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(outputPath);
        ArgumentNullException.ThrowIfNull(exportToTemporaryPath);

        var directory = Path.GetDirectoryName(outputPath)
            ?? throw new ArgumentException("Не удалось определить папку для PDF.", nameof(outputPath));

        try
        {
            Directory.CreateDirectory(directory);
        }
        catch (Exception exception)
        {
            return PdfExportResult.Failed($"Не удалось создать папку PDF: {exception.Message}");
        }

        var stem = Path.GetFileNameWithoutExtension(outputPath);
        var temporaryPath = Path.Combine(directory, $".{stem}.{Guid.NewGuid():N}.tmp.pdf");

        try
        {
            var exportResult = exportToTemporaryPath(temporaryPath);
            if (!exportResult.Success)
            {
                return exportResult;
            }

            if (!File.Exists(temporaryPath))
            {
                return PdfExportResult.Failed("Временный файл PDF не был создан конвертером.");
            }

            var fileInfo = new FileInfo(temporaryPath);
            if (fileInfo.Length < PdfHeader.Length)
            {
                return PdfExportResult.Failed("Созданный PDF-файл пуст или повреждён.");
            }

            using (var stream = File.OpenRead(temporaryPath))
            {
                var buffer = new byte[PdfHeader.Length];
                var bytesRead = stream.Read(buffer, 0, buffer.Length);
                if (bytesRead < PdfHeader.Length || !buffer.SequenceEqual(PdfHeader))
                {
                    return PdfExportResult.Failed("Созданный файл не является корректным PDF (неверная сигнатура).");
                }
            }

            File.Move(temporaryPath, outputPath, overwrite: true);
            return exportResult;
        }
        catch (Exception exception)
        {
            return PdfExportResult.Failed($"Ошибка публикации PDF: {exception.Message}");
        }
        finally
        {
            try
            {
                if (File.Exists(temporaryPath))
                {
                    File.Delete(temporaryPath);
                }
            }
            catch
            {
                // Best-effort cleanup of temporary file
            }
        }
    }
}
