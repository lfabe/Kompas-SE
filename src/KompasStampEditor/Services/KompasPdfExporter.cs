using System.IO;
using System.Runtime.InteropServices;
using KompasStampEditor.Models;

namespace KompasStampEditor.Services;

public sealed class KompasPdfExporter(PdfFilePublisher publisher, bool hideOuterFrame = false) : IPdfExporter
{
    private readonly PdfFilePublisher _publisher = publisher ?? throw new ArgumentNullException(nameof(publisher));

    public PdfExportResult Export(
        object application,
        object document,
        string sourceFilePath,
        DocumentKind kind,
        string outputPath,
        Action<string>? finishPdf = null)
    {
        ArgumentNullException.ThrowIfNull(application);
        ArgumentNullException.ThrowIfNull(document);
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceFilePath);
        ArgumentException.ThrowIfNullOrWhiteSpace(outputPath);

        if (hideOuterFrame && kind != DocumentKind.Drawing)
            return PdfExportResult.Failed("Скрытие внешней рамки пока поддерживается только в CDW.");

        return _publisher.Publish(outputPath, temporaryPath =>
        {
            // Never sign the active document as a fallback for a failed file conversion.
            var converterResult = TryExportWithConverter(application, sourceFilePath, temporaryPath,
                drawing: kind == DocumentKind.Drawing, placingSignatures: finishPdf is not null);
            if (converterResult.Success)
            {
                finishPdf?.Invoke(temporaryPath);
                if (!hideOuterFrame) return converterResult;
                var count = PdfOuterFrame.RemoveFromFile(temporaryPath);
                return PdfExportResult.Succeeded($"{converterResult.Message}; внешняя рамка удалена: {count} лист(ов), без смещения");
            }
            // Never silently fall back to a differently configured PDF when hiding a frame.
            if (hideOuterFrame || kind == DocumentKind.Drawing || finishPdf is not null) return converterResult;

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
        string temporaryPath,
        bool drawing, bool placingSignatures)
    {
        object? converter = null;
        object? parameters = null;
        object? originalColor = null;
        object? originalGray = null;
        object? originalFlags = null;
        object? originalCrop = null;
        object? originalResolution = null;
        var colorConfigured = false;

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
                    originalColor = ComDispatch.GetProperty(parameters, "ColorType");
                    originalGray = ComDispatch.GetProperty(parameters, "GrayScale");
                    if (originalColor is not null && originalGray is not null)
                    {
                        ConfigureConverterParameters(parameters);
                        colorConfigured = Convert.ToInt32(ComDispatch.GetProperty(parameters, "ColorType")) == 1 &&
                            !Convert.ToBoolean(ComDispatch.GetProperty(parameters, "GrayScale"));
                    }
                }
            }
            catch
            {
                // Proceed with default parameters if ConverterParameters fails
            }

            if (drawing || placingSignatures)
            {
                if (parameters is null || !colorConfigured)
                    return PdfExportResult.Failed("PDF: режим цвета не подтверждён.");
                originalFlags = ComDispatch.GetProperty(parameters, "FilterFlags");
                originalCrop = ComDispatch.GetProperty(parameters, "CutByFormat");
                if (originalFlags is null || originalCrop is null)
                    return PdfExportResult.Failed("PDF: параметры рамки и формата недоступны.");
                // Match the 0.12 pt grid used to validate the CDW frame. Both exports
                // must have identical geometry regardless of the user's PDF preset.
                if (drawing)
                {
                    originalResolution = ComDispatch.GetProperty(parameters, "Resolution");
                    if (originalResolution is null || !TrySet(parameters, "Resolution", 600) ||
                        Convert.ToInt32(ComDispatch.GetProperty(parameters, "Resolution")) != 600)
                        return PdfExportResult.Failed("PDF: конвертер не подтвердил разрешение 600 dpi.");
                }
                var flags = Convert.ToInt32(originalFlags) | 2;
                if (!TrySet(parameters, "FilterFlags", flags) || !TrySet(parameters, "CutByFormat", true) ||
                    Convert.ToInt32(ComDispatch.GetProperty(parameters, "FilterFlags")) != flags ||
                    !Convert.ToBoolean(ComDispatch.GetProperty(parameters, "CutByFormat")))
                    return PdfExportResult.Failed("PDF: не удалось подтвердить штатный экспорт с внешней рамкой.");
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
            if (!drawing && !placingSignatures && !File.Exists(temporaryPath))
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

            if (!File.Exists(temporaryPath))
            {
                return PdfExportResult.Failed($"Convert вернул {resultCode}, PDF не создан.");
            }

            return PdfExportResult.Succeeded(colorConfigured
                ? "PDF создан; ColorType=1, GrayScale=False"
                : "PDF создан; режим цвета конвертера не подтверждён");
        }
        catch (Exception exception)
        {
            return PdfExportResult.Failed(exception.Message);
        }
        finally
        {
            if (parameters is not null)
            {
                if (originalResolution is not null) TrySet(parameters, "Resolution", originalResolution);
                if (originalFlags is not null) TrySet(parameters, "FilterFlags", originalFlags);
                if (originalCrop is not null) TrySet(parameters, "CutByFormat", originalCrop);
                if (originalColor is not null) TrySet(parameters, "ColorType", originalColor);
                if (originalGray is not null) TrySet(parameters, "GrayScale", originalGray);
            }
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
        TrySet(parameters, "AllPages", true);
        TrySet(parameters, "SingleFile", true);
        TrySet(parameters, "Sheets", 0);
        TrySet(parameters, "MultiPageOutput", 1);

        // Verified against KOMPAS-3D v24 exported PDF: black vector graphics and colored rasters.
        TrySet(parameters, "ColorType", 1);
        TrySet(parameters, "GrayScale", false);
        // Leave frame and other export filters to the existing KOMPAS settings.
    }

    private static bool TrySet(object target, string propertyName, object value)
    {
        try
        {
            ComDispatch.SetProperty(target, propertyName, value);
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static PdfExportResult TryExportWithSaveAs(object document, string temporaryPath)
    {
        try
        {
            ComDispatch.InvokeMethod(document, "SaveAs", temporaryPath);
            return File.Exists(temporaryPath)
                ? PdfExportResult.Succeeded("PDF создан через SaveAs; режим цвета не подтверждён")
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
