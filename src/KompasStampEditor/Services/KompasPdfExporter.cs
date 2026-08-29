using System.IO;
using System.Runtime.InteropServices;
using KompasStampEditor.Models;

namespace KompasStampEditor.Services;

public sealed class KompasPdfExporter(PdfFilePublisher publisher) : IPdfExporter
{
    private readonly PdfFilePublisher _publisher = publisher ?? throw new ArgumentNullException(nameof(publisher));

    public PdfExportResult Export(
        object application,
        object document,
        string sourceFilePath,
        DocumentKind kind,
        string outputPath)
    {
        ArgumentNullException.ThrowIfNull(application);
        ArgumentNullException.ThrowIfNull(document);
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceFilePath);
        ArgumentException.ThrowIfNullOrWhiteSpace(outputPath);

        return _publisher.Publish(outputPath, temporaryPath =>
        {
            var converterResult = TryExportWithConverter(application, sourceFilePath, temporaryPath);
            if (converterResult.Success)
            {
                return converterResult;
            }

            var saveAsResult = TryExportWithSaveAs(document, temporaryPath);
            if (saveAsResult.Success)
            {
                return saveAsResult;
            }

            return PdfExportResult.Failed(
                $"Не удалось экспортировать в PDF. Конвертер: {converterResult.Message}; SaveAs: {saveAsResult.Message}");
        });
    }

    private static PdfExportResult TryExportWithConverter(
        object application,
        string sourceFilePath,
        string temporaryPath)
    {
        object? converter = null;
        object? parameters = null;

        try
        {
            var pdf2dPath = KompasPathResolver.ResolvePdf2dPath();
            if (!string.IsNullOrEmpty(pdf2dPath))
            {
                try
                {
                    converter = ComDispatch.InvokeMethod(application, "Converter", pdf2dPath);
                }
                catch
                {
                    // Fall back to default Converter property
                }
            }

            converter ??= ComDispatch.GetProperty(application, "Converter");
            if (converter is null)
            {
                return PdfExportResult.Failed("Интерфейс IConverter недоступен");
            }

            var command = ResolvePdfCommand(converter);

            try
            {
                parameters = ComDispatch.InvokeMethod(converter, "ConverterParameters", command);
                if (parameters is not null)
                {
                    ConfigureConverterParameters(parameters);
                }
            }
            catch
            {
                // Proceed with default parameters if ConverterParameters fails
            }

            // Try first with sourceFilePath (required by Pdf2d.dll), then fallback to string.Empty
            object? convertReturn = null;
            try
            {
                convertReturn = ComDispatch.InvokeMethod(
                    converter,
                    "Convert",
                    sourceFilePath,
                    temporaryPath,
                    command,
                    false);
            }
            catch
            {
                // Try fallback with string.Empty below
            }

            var resultCode = convertReturn is not null ? Convert.ToInt32(convertReturn) : 0;
            if (resultCode != 1 && !File.Exists(temporaryPath))
            {
                convertReturn = ComDispatch.InvokeMethod(
                    converter,
                    "Convert",
                    string.Empty,
                    temporaryPath,
                    command,
                    false);
                resultCode = Convert.ToInt32(convertReturn);
            }

            if (resultCode != 1 && !File.Exists(temporaryPath))
            {
                return PdfExportResult.Failed($"Convert вернул {resultCode}");
            }

            return PdfExportResult.Succeeded();
        }
        catch (Exception exception)
        {
            return PdfExportResult.Failed(exception.Message);
        }
        finally
        {
            ReleaseComObject(parameters);
            ReleaseComObject(converter);
        }
    }

    private static int ResolvePdfCommand(object converter)
    {
        try
        {
            var pdfCmdProp = ComDispatch.GetProperty(converter, "PdfCommand");
            if (pdfCmdProp is not null)
            {
                return Convert.ToInt32(pdfCmdProp);
            }
        }
        catch
        {
            // Fall through to GetFilter enumeration
        }

        for (var candidate = 0; candidate <= 512; candidate++)
        {
            try
            {
                var arguments = new object?[] { candidate, true, 0 };
                var filter = ComDispatch.InvokeMethodWithByRef(converter, "GetFilter", arguments, 2) as string;
                if (!string.IsNullOrWhiteSpace(filter) && filter.Contains("*.pdf", StringComparison.OrdinalIgnoreCase))
                {
                    var command = Convert.ToInt32(arguments[2]);
                    if (command != 0)
                    {
                        return command;
                    }

                    return candidate;
                }
            }
            catch
            {
                // Continue searching next candidate
            }
        }

        return 0;
    }

    private static void ConfigureConverterParameters(object parameters)
    {
        try { ComDispatch.SetProperty(parameters, "AllPages", true); } catch { }
        try { ComDispatch.SetProperty(parameters, "SingleFile", true); } catch { }
        try { ComDispatch.SetProperty(parameters, "Sheets", 0); } catch { }
        try { ComDispatch.SetProperty(parameters, "MultiPageOutput", 1); } catch { }
    }

    private static PdfExportResult TryExportWithSaveAs(object document, string temporaryPath)
    {
        try
        {
            ComDispatch.InvokeMethod(document, "SaveAs", temporaryPath);
            return File.Exists(temporaryPath)
                ? PdfExportResult.Succeeded()
                : PdfExportResult.Failed("Файл не создан");
        }
        catch (Exception exception)
        {
            return PdfExportResult.Failed(exception.Message);
        }
    }

    private static void ReleaseComObject(object? value)
    {
        if (value is not null && Marshal.IsComObject(value))
        {
            Marshal.FinalReleaseComObject(value);
        }
    }
}
