using System.Runtime.InteropServices;
using KompasStampEditor.Models;

namespace KompasStampEditor.Services;

public sealed class KompasComGatewayFactory(bool hideOuterFrame = false) : IKompasGatewayFactory
{
    public IKompasGateway Create() => new KompasComGateway(
        new RotActiveObjectResolver(),
        new ProgIdComActivator(),
        new KompasPdfExporter(new PdfFilePublisher(), hideOuterFrame));
}

public sealed class KompasComGateway : IKompasGateway
{
    private readonly IActiveObjectResolver _activeObjectResolver;
    private readonly IComActivator _activator;
    private readonly IPdfExporter _pdfExporter;
    private KompasApplicationSession? _session;
    private bool _disposed;

    public KompasComGateway()
        : this(new RotActiveObjectResolver(), new ProgIdComActivator(), new KompasPdfExporter(new PdfFilePublisher()))
    {
    }

    public KompasComGateway(IActiveObjectResolver activeObjectResolver, IComActivator activator)
        : this(activeObjectResolver, activator, new KompasPdfExporter(new PdfFilePublisher()))
    {
    }

    public KompasComGateway(
        IActiveObjectResolver activeObjectResolver,
        IComActivator activator,
        IPdfExporter pdfExporter)
    {
        _activeObjectResolver = activeObjectResolver ?? throw new ArgumentNullException(nameof(activeObjectResolver));
        _activator = activator ?? throw new ArgumentNullException(nameof(activator));
        _pdfExporter = pdfExporter ?? throw new ArgumentNullException(nameof(pdfExporter));
    }

    public ProcessingResult UpdateStamp(
        string filePath,
        IReadOnlyDictionary<string, string> stampValues,
        string? pdfOutputPath = null)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
        ArgumentNullException.ThrowIfNull(stampValues);

        var kindFromPath = DocumentKindExtensions.FromPath(filePath);
        object? documents = null;
        object? document = null;
        object? stamp = null;
        var additionalStamps = new List<object>();

        try
        {
            dynamic application = EnsureApplication();
            documents = application.Documents;
            dynamic dynamicDocuments = documents;
            document = dynamicDocuments.Open(filePath, false, false);
            if (document is null)
            {
                return Failure(filePath, kindFromPath, "Не удалось открыть документ");
            }

            dynamic dynamicDocument = document;
            if (IsReadOnly(dynamicDocument))
            {
                return Failure(filePath, kindFromPath, "Файл только для чтения");
            }

            DocumentKind documentKind = GetDocumentKind(dynamicDocument);
            if (documentKind is not (DocumentKind.Drawing or DocumentKind.Fragment or DocumentKind.Specification))
            {
                return Failure(filePath, documentKind, $"Неподдерживаемый тип документа ({(int)documentKind})");
            }

            stamp = TryGetStamp(dynamicDocument, documentKind);
            if (stamp is null)
            {
                return Failure(filePath, documentKind, "Штамп не найден в документе");
            }

            var signaturePaths = stampValues.Where(pair => pair.Key.StartsWith(SignatureRaster.Prefix, StringComparison.Ordinal))
                .ToDictionary(pair => pair.Key[SignatureRaster.Prefix.Length..], pair => pair.Value, StringComparer.Ordinal);
            if (signaturePaths.Count > 0 && documentKind != DocumentKind.Drawing)
                return Failure(filePath, documentKind, "PNG-подписи поддерживаются только в CDW.");
            var signatureSizes = signaturePaths.Keys.ToDictionary(role => role, role => SignatureRaster.GetSizePercent(stampValues, role), StringComparer.Ordinal);
            var signatureOffsets = signaturePaths.Keys.ToDictionary(role => role, role => SignatureRaster.GetVerticalOffset(stampValues, role), StringComparer.Ordinal);
            var failedFields = new List<string>();
            var repeatedUpdates = new List<StampCellUpdate>();
            var dateHeightCells = new List<(string Name, int Cell)>();
            foreach (var (fieldName, rawValue) in stampValues)
            {
                if (fieldName == SignatureRaster.ReplaceKey || SignatureRaster.IsSizeKey(fieldName) || SignatureRaster.IsOffsetKey(fieldName) || fieldName.StartsWith(SignatureRaster.Prefix, StringComparison.Ordinal)) continue;
                var field = StampFieldCatalog.All.FirstOrDefault(item =>
                    string.Equals(item.Name, fieldName, StringComparison.Ordinal) ||
                    string.Equals(item.DateValueKey, fieldName, StringComparison.Ordinal));
                if (field is null)
                {
                    failedFields.Add(fieldName);
                    continue;
                }

                var isDate = string.Equals(field.DateValueKey, fieldName, StringComparison.Ordinal);
                var cellNumber = isDate ? field.DateCellNumber : field.CellNumber;
                string value;
                if (isDate)
                {
                    if (!StampDateValue.TryNormalize(rawValue, out value))
                    {
                        failedFields.Add(fieldName);
                        continue;
                    }
                }
                else
                {
                    value = StampValueSanitizer.Sanitize(field.Name, rawValue);
                }

                var alignLeft = !isDate &&
                    (field.AlwaysLeftAlign ||
                     (documentKind == DocumentKind.Specification && field.LeftAlignInSpecifications));
                if (cellNumber is not int resolvedCellNumber)
                {
                    failedFields.Add(fieldName);
                    continue;
                }

                if (!TryWriteCell(
                        stamp,
                        resolvedCellNumber,
                        value,
                        alignLeft))
                {
                    failedFields.Add(fieldName);
                }
                else
                {
                    if (isDate && !string.IsNullOrEmpty(value) && documentKind == DocumentKind.Drawing &&
                        Marshal.IsComObject(stamp) && (resolvedCellNumber is 130 or 131 or 132 or 134 or 135))
                    {
                        dateHeightCells.Add((fieldName, resolvedCellNumber));
                    }

                    if (field.RepeatOnAllSheets)
                    {
                        repeatedUpdates.Add(new(fieldName, resolvedCellNumber, value, alignLeft, isDate));
                    }
                }
            }

            if (failedFields.Count == 0 &&
                repeatedUpdates.Count > 0 &&
                documentKind != DocumentKind.Fragment)
            {
                if (!TryCollectAdditionalStamps(dynamicDocument, additionalStamps))
                {
                    failedFields.AddRange(repeatedUpdates.Select(update => update.FieldName));
                }
                else
                {
                    foreach (var additionalStamp in additionalStamps)
                    {
                        var stampFailed = false;
                        foreach (var update in repeatedUpdates)
                        {
                            if (TryWriteCell(
                                    additionalStamp,
                                    update.CellNumber,
                                    update.Value,
                                    update.AlignLeft))
                            {
                                continue;
                            }

                            failedFields.Add(update.FieldName);
                            stampFailed = true;
                        }

                        if (!stampFailed)
                        {
                            dynamic dynamicAdditionalStamp = additionalStamp;
                            dynamicAdditionalStamp.Update();
                        }
                    }
                }
            }

            if (failedFields.Count > 0)
            {
                return Failure(
                    filePath,
                    documentKind,
                    $"Не удалось обновить поля: {string.Join(", ", failedFields)}");
            }

            dynamic dynamicStamp = stamp;
            dynamicStamp.Update();
            foreach (var date in dateHeightCells)
                if (!TryApplyDateTextHeight(stamp, date.Cell, 2.5d))
                    return Failure(filePath, documentKind, $"Не подтверждена высота даты 2,5 мм: {date.Name}");
            if (dateHeightCells.Count > 0) dynamicStamp.Update();
            string? signatureMessage = signaturePaths.Count > 0 ? SignatureRaster.Insert(document, signaturePaths, signatureSizes, stampValues.TryGetValue(SignatureRaster.ReplaceKey, out var replace) && replace == "true", signatureOffsets) : null;
            ProcessingResult WithSignature(ProcessingResult result) => signatureMessage is null ? result : result with { Message = result.Message + "; " + signatureMessage };
            dynamicDocument.Save();

            if (string.IsNullOrWhiteSpace(pdfOutputPath))
            {
                return WithSignature(ProcessingResult.SuccessWithoutPdf(filePath, documentKind));
            }

            try
            {
                var pdfResult = _pdfExporter.Export((object)application, document, filePath, documentKind, pdfOutputPath);
                return pdfResult.Success
                    ? WithSignature(ProcessingResult.SuccessWithPdf(filePath, documentKind, pdfOutputPath, pdfResult.Message))
                    : WithSignature(ProcessingResult.PartialPdfFailure(filePath, documentKind, pdfOutputPath, pdfResult.Message));
            }
            catch (Exception exception)
            {
                return WithSignature(ProcessingResult.PartialPdfFailure(filePath, documentKind, pdfOutputPath, exception.Message));
            }
        }
        catch (Exception exception)
        {
            return Failure(filePath, kindFromPath, exception.Message);
        }
        finally
        {
            CloseWithoutPrompt(document);
            foreach (var additionalStamp in additionalStamps)
            {
                ReleaseComObject(additionalStamp);
            }
            ReleaseComObject(stamp);
            ReleaseComObject(document);
            ReleaseComObject(documents);
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _session?.Dispose();
        _session = null;
    }

    private object EnsureApplication()
    {
        _session ??= KompasApplicationSession.Connect(_activeObjectResolver, _activator);
        return _session.Api7;
    }

    private static bool IsReadOnly(dynamic document)
    {
        try
        {
            return Convert.ToBoolean(document.ReadOnly);
        }
        catch
        {
            return false;
        }
    }

    private static DocumentKind GetDocumentKind(dynamic document)
    {
        try
        {
            return Convert.ToInt32(document.DocumentType) switch
            {
                1 => DocumentKind.Drawing,
                2 => DocumentKind.Fragment,
                3 => DocumentKind.Specification,
                _ => DocumentKind.Unknown,
            };
        }
        catch
        {
            return DocumentKind.Unknown;
        }
    }

    private static object? TryGetStamp(dynamic document, DocumentKind documentKind)
    {
        try
        {
            object? stamp = document.GetStamp();
            if (stamp is not null)
            {
                return stamp;
            }
        }
        catch
        {
            // Fall through to API-specific alternatives.
        }

        if (documentKind == DocumentKind.Specification)
        {
            object? description = null;
            try
            {
                description = document.SpecificationDescription;
                if (description is not null)
                {
                    dynamic dynamicDescription = description;
                    object? stamp = dynamicDescription.Stamp;
                    if (stamp is not null)
                    {
                        return stamp;
                    }
                }
            }
            catch
            {
                // Fall through to layout sheets.
            }
            finally
            {
                ReleaseComObject(description);
            }
        }

        object? sheets = null;
        object? sheet = null;
        try
        {
            sheets = document.LayoutSheets;
            dynamic dynamicSheets = sheets;
            sheet = dynamicSheets.Item(0);
            dynamic dynamicSheet = sheet;
            return dynamicSheet.Stamp;
        }
        catch
        {
            return null;
        }
        finally
        {
            ReleaseComObject(sheet);
            ReleaseComObject(sheets);
        }
    }

    private static bool TryCollectAdditionalStamps(dynamic document, ICollection<object> stamps)
    {
        object? sheets = null;
        object? sheet = null;
        try
        {
            sheets = document.LayoutSheets;
            if (sheets is null)
            {
                return false;
            }

            dynamic dynamicSheets = sheets;
            var count = Convert.ToInt32(dynamicSheets.Count);
            for (var index = 1; index < count; index++)
            {
                sheet = dynamicSheets.Item(index);
                if (sheet is null)
                {
                    return false;
                }

                dynamic dynamicSheet = sheet;
                object? additionalStamp = dynamicSheet.Stamp;
                if (additionalStamp is null)
                {
                    return false;
                }

                stamps.Add(additionalStamp);
                ReleaseComObject(sheet);
                sheet = null;
            }

            return true;
        }
        catch
        {
            return false;
        }
        finally
        {
            ReleaseComObject(sheet);
            ReleaseComObject(sheets);
        }
    }

    private static bool TryWriteCell(object stamp, int cellNumber, string value, bool alignLeft)
    {
        object? text = null;
        try
        {
            dynamic dynamicStamp = stamp;
            text = dynamicStamp.Text(cellNumber);
            if (text is not null)
            {
                dynamic dynamicText = text;
                dynamicText.Str = value;
                if (alignLeft)
                {
                    TryAlignLeft(text);
                }

                return true;
            }
        }
        catch
        {
            // Try the API5-compatible setters below.
        }
        finally
        {
            ReleaseComObject(text);
        }

        try
        {
            dynamic dynamicStamp = stamp;
            dynamicStamp.ksSetStampColumnText(cellNumber, value);
            return true;
        }
        catch
        {
            // Try the final setter.
        }

        try
        {
            dynamic dynamicStamp = stamp;
            dynamicStamp.SetText(cellNumber, value);
            return true;
        }
        catch
        {
            return false;
        }
    }


    private static bool TryApplyDateTextHeight(object stamp, int cellNumber, double height)
    {
        try
        {
            static object At(object target, string name, int index) => target.GetType().InvokeMember(name,
                System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.IgnoreCase |
                System.Reflection.BindingFlags.OptionalParamBinding | System.Reflection.BindingFlags.GetProperty,
                null, target, [index]) ?? throw new InvalidOperationException(name);
            var text = At(stamp, "Text", cellNumber);
            var items = 0;
            for (var i = 0; i < Convert.ToInt32(ComDispatch.GetProperty(text, "Count")); i++)
            {
                var line = At(text, "TextLine", i);
                for (var j = 0; j < Convert.ToInt32(ComDispatch.GetProperty(line, "Count")); j++)
                {
                    var item = At(line, "TextItem", j);
                    var font = (IStampTextFont)item;
                    font.Height = height;
                    if (!Convert.ToBoolean(ComDispatch.InvokeMethod(item, "Update")) || Math.Abs(font.Height - height) > 0.001)
                        return false;
                    items++;
                }
            }
            return items > 0;
        }
        catch { return false; }
    }

    [ComImport, Guid("a6ad008d-58d1-48b5-bd29-e6795289fe4b"), InterfaceType(ComInterfaceType.InterfaceIsIDispatch)]
    private interface IStampTextFont
    {
        [DispId(2)] double Height { get; set; }
    }

    private static bool TryAlignLeft(object text)
    {
        object? textLine = null;
        try
        {
            dynamic dynamicText = text;
            try
            {
                textLine = dynamicText.TextLine(0);
            }
            catch
            {
                textLine = dynamicText.GetTextLine(0);
            }

            if (textLine is null)
            {
                return false;
            }

            dynamic dynamicTextLine = textLine;
            try
            {
                dynamicTextLine.Align = 0;
            }
            catch
            {
                dynamicTextLine.SetAlign(0);
            }

            return true;
        }
        catch
        {
            return false;
        }
        finally
        {
            ReleaseComObject(textLine);
        }
    }

    private static void CloseWithoutPrompt(object? document)
    {
        if (document is null)
        {
            return;
        }

        try
        {
            dynamic dynamicDocument = document;
            dynamicDocument.Close(0);
        }
        catch
        {
            // The original processing error is more useful than a close error.
        }
    }

    private static void ReleaseComObject(object? value)
    {
        if (value is not null && Marshal.IsComObject(value))
        {
            Marshal.FinalReleaseComObject(value);
        }
    }

    private static ProcessingResult Failure(string filePath, DocumentKind kind, string message) =>
        ProcessingResult.StampFailure(filePath, kind, message);

    private sealed record StampCellUpdate(
        string FieldName,
        int CellNumber,
        string Value,
        bool AlignLeft,
        bool IsDate);
}
