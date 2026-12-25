using System.IO;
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
    private const int WorkTypeCell = 10;
    private const int SpecificationControlCell = 113;
    private const int SpecificationControlDateCell = 133;
    private static readonly StampFieldDefinition TechnicalControl = StampFieldCatalog.Get("Т.контр.");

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
        var signaturePaths = stampValues.Where(pair => pair.Key.StartsWith(SignatureRaster.Prefix, StringComparison.Ordinal))
            .ToDictionary(pair => pair.Key[SignatureRaster.Prefix.Length..], pair => pair.Value, StringComparer.Ordinal);
        var signSpecification = kindFromPath == DocumentKind.Specification && signaturePaths.Count > 0;
        if (signSpecification && string.IsNullOrWhiteSpace(pdfOutputPath))
            return Failure(filePath, kindFromPath, "Для PNG-подписей спецификаций включите экспорт PDF.");
        var pdfOnly = signSpecification && stampValues.Keys.All(IsSignatureOption);
        object? documents = null;
        var restoreSynchronization = false;
        object? document = null;
        object? stamp = null;
        var additionalStamps = new List<object>();

        try
        {
            dynamic application = EnsureApplication();
            documents = application.Documents;
            dynamic dynamicDocuments = documents;
            // With synchronization enabled even a silent "No" can remove unmatched rows.
            if (kindFromPath == DocumentKind.Specification && dynamicDocuments.DocumentSynchronize)
            {
                restoreSynchronization = true;
                dynamicDocuments.DocumentSynchronize = false;
                if (dynamicDocuments.DocumentSynchronize)
                {
                    return Failure(filePath, kindFromPath, "Не удалось отключить синхронизацию спецификации");
                }
            }

            document = dynamicDocuments.Open(filePath, false, pdfOnly);
            if (document is null)
            {
                return Failure(filePath, kindFromPath, "Не удалось открыть документ");
            }

            dynamic dynamicDocument = document;
            if (!pdfOnly && IsReadOnly(dynamicDocument))
            {
                return Failure(filePath, kindFromPath, "Файл только для чтения");
            }

            var documentKind = GetDocumentKind(document);
            if (documentKind is not (DocumentKind.Drawing or DocumentKind.Fragment or DocumentKind.Specification))
            {
                return Failure(filePath, documentKind, $"Неподдерживаемый тип документа ({(int)documentKind})");
            }

            if (signaturePaths.Count > 0 && (kindFromPath != documentKind || documentKind == DocumentKind.Fragment))
                return Failure(filePath, documentKind, "PNG-подписи доступны для CDW и PDF спецификаций SPW.");

            stamp = TryGetStamp(document, documentKind, out var useSpecificationControlRow);
            if (stamp is null)
            {
                return Failure(filePath, documentKind, "Штамп не найден в документе");
            }

            if (useSpecificationControlRow)
            {
                PrepareControlRow(stamp, stampValues);
            }

            Action<string>? signPdf = null;
            if (signSpecification)
            {
                if (!useSpecificationControlRow)
                    return Failure(filePath, documentKind, "Для PNG в PDF спецификации нужно стандартное оформление №17.");
                signPdf = SpecificationPdfSignatures.Prepare(signaturePaths, stampValues, cell => IsOccupied(stamp, cell));
            }

            var failedFields = new List<string>();
            var repeatedUpdates = new List<StampCellUpdate>();
            var dateHeightCells = new List<(string Name, int Cell)>();
            foreach (var (fieldName, rawValue) in stampValues)
            {
                if (IsSignatureOption(fieldName)) continue;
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
                if (useSpecificationControlRow && field == TechnicalControl)
                {
                    cellNumber = isDate ? SpecificationControlDateCell : SpecificationControlCell;
                }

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
                            ApplyStamp(additionalStamp);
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

            if (!pdfOnly) ApplyStamp(stamp);
            foreach (var date in dateHeightCells)
                if (!TryApplyDateTextHeight(stamp, date.Cell, 2.5d))
                    return Failure(filePath, documentKind, $"Не подтверждена высота даты 2,5 мм: {date.Name}");
            if (dateHeightCells.Count > 0) ApplyStamp(stamp);
            string? signatureMessage = null;
            if (signaturePaths.Count > 0 && documentKind == DocumentKind.Drawing)
            {
                var sizes = signaturePaths.Keys.ToDictionary(role => role, role => SignatureRaster.GetSizePercent(stampValues, role));
                var offsets = signaturePaths.Keys.ToDictionary(role => role, role => SignatureRaster.GetVerticalOffset(stampValues, role));
                signatureMessage = SignatureRaster.Insert(document, signaturePaths, sizes,
                    stampValues.TryGetValue(SignatureRaster.ReplaceKey, out var replace) && replace == "true", offsets);
            }
            ProcessingResult WithSignature(ProcessingResult result) => signatureMessage is null ? result : result with { Message = result.Message + "; " + signatureMessage };
            if (!pdfOnly) dynamicDocument.Save();

            if (string.IsNullOrWhiteSpace(pdfOutputPath))
            {
                return WithSignature(ProcessingResult.SuccessWithoutPdf(filePath, documentKind));
            }

            PdfExportResult pdfResult;
            try
            {
                pdfResult = _pdfExporter.Export((object)application, document, filePath, documentKind, pdfOutputPath, signPdf);
            }
            catch (Exception exception)
            {
                pdfResult = PdfExportResult.Failed(exception.Message);
            }

            if (pdfOnly)
                return new ProcessingResult(filePath, documentKind, pdfResult.Success ? ProcessingOutcome.Success : ProcessingOutcome.Failed,
                    pdfResult.Success ? $"Подписи в PDF ({signaturePaths.Count}), исходный SPW не изменён" : pdfResult.Message,
                    pdfOutputPath, pdfResult.Success ? PdfExportStatus.Succeeded : PdfExportStatus.Failed, pdfResult.Message)
                    { PdfOnly = true };

            if (signSpecification && pdfResult.Success) signatureMessage = $"PNG только в PDF ({signaturePaths.Count})";
            return pdfResult.Success
                ? WithSignature(ProcessingResult.SuccessWithPdf(filePath, documentKind, pdfOutputPath, pdfResult.Message))
                : WithSignature(ProcessingResult.PartialPdfFailure(filePath, documentKind, pdfOutputPath, pdfResult.Message));
        }
        catch (Exception exception)
        {
            return Failure(filePath, kindFromPath, exception.Message);
        }
        finally
        {
            CloseWithoutPrompt(document);
            try
            {
                if (restoreSynchronization)
                {
                    ComDispatch.SetProperty(documents!, "DocumentSynchronize", true);
                }
            }
            finally
            {
                foreach (var additionalStamp in additionalStamps)
                {
                    ReleaseComObject(additionalStamp);
                }
                ReleaseComObject(stamp);
                ReleaseComObject(document);
                ReleaseComObject(documents);
            }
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

    private static object? TryGetStamp(object document, DocumentKind documentKind, out bool useSpecificationControlRow)
    {
        useSpecificationControlRow = false;
        if (documentKind == DocumentKind.Specification)
        {
            var layoutStamp = TryGetLayoutStamp(document, documentKind, out useSpecificationControlRow);
            if (layoutStamp is not null)
            {
                return layoutStamp;
            }
        }

        dynamic dynamicDocument = document;
        try
        {
            object? stamp = dynamicDocument.GetStamp();
            if (stamp is not null)
            {
                return stamp;
            }
        }
        catch
        {
            // Fall through to API-specific alternatives.
        }

        if (documentKind != DocumentKind.Specification)
        {
            return TryGetLayoutStamp(document, documentKind, out _);
        }

        object? description = null;
        try
        {
            description = dynamicDocument.SpecificationDescription;
            return description is null ? null : ((dynamic)description).Stamp;
        }
        catch
        {
            return null;
        }
        finally
        {
            ReleaseComObject(description);
        }
    }

    private static object? TryGetLayoutStamp(dynamic document, DocumentKind kind, out bool useSpecificationControlRow)
    {
        useSpecificationControlRow = false;
        object? sheets = null;
        object? sheet = null;
        try
        {
            sheets = document.LayoutSheets;
            dynamic dynamicSheets = sheets;
            sheet = dynamicSheets.Item(0);
            dynamic dynamicSheet = sheet;
            object? stamp = dynamicSheet.Stamp;
            useSpecificationControlRow = stamp is not null &&
                kind == DocumentKind.Specification && IsStandardSpecificationSheet(sheet);
            return stamp;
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

    private static bool IsStandardSpecificationSheet(dynamic sheet)
    {
        try
        {
            var library = Path.GetFileName((string)sheet.LayoutLibraryFileName);
            return Convert.ToDouble(sheet.LayoutStyleNumber) == 17 &&
                (string.Equals(library, "GRAPHIC.LYT", StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(library, "GRAPHIC_2023.LYT", StringComparison.OrdinalIgnoreCase));
        }
        catch
        {
            // Keep the original field mapping for unknown layouts.
            return false;
        }
    }

    // The standard specification has one editable role between "Пров." and "Н.контр.".
    // Drawing cells 112/132 accept text here but are invisible in the printed form.
    private static void PrepareControlRow(object stamp, IReadOnlyDictionary<string, string> values)
    {
        var hasName = values.TryGetValue(TechnicalControl.Name, out var name);
        var hasDate = values.TryGetValue(TechnicalControl.DateValueKey, out var date);
        if (!hasName && !hasDate && !values.ContainsKey(SignatureRaster.Prefix + TechnicalControl.Name))
        {
            return;
        }

        var role = ReadCell(stamp, WorkTypeCell);
        if (!string.IsNullOrWhiteSpace(role))
        {
            var normalizedRole = role.Replace(" ", "").TrimEnd('.');
            if (!normalizedRole.Equals(TechnicalControl.Name.TrimEnd('.'), StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException($"Строка техконтроля занята: «{role}». Штамп не сохранён.");
            }
            return;
        }

        if (!string.IsNullOrWhiteSpace(ReadCell(stamp, SpecificationControlCell)) ||
            !string.IsNullOrWhiteSpace(ReadCell(stamp, SpecificationControlDateCell)))
        {
            throw new InvalidOperationException("В строке без названия уже есть подпись или дата. Штамп не сохранён.");
        }

        if ((!string.IsNullOrWhiteSpace(name) || !string.IsNullOrWhiteSpace(date)) &&
            !TryWriteCell(stamp, WorkTypeCell, TechnicalControl.Name, alignLeft: true))
        {
            throw new InvalidOperationException("Не удалось заполнить название строки техконтроля");
        }
    }

    private static string ReadCell(dynamic stamp, int cellNumber)
    {
        object text = stamp.Text(cellNumber);
        try
        {
            return ((dynamic)text).Str;
        }
        finally
        {
            ReleaseComObject(text);
        }
    }

    private static bool IsSignatureOption(string key) =>
        key == SignatureRaster.ReplaceKey || SignatureRaster.IsSizeKey(key) || SignatureRaster.IsOffsetKey(key) ||
        key.StartsWith(SignatureRaster.Prefix, StringComparison.Ordinal);

    private static bool IsOccupied(dynamic stamp, int cell)
    {
        object text = stamp.Text(cell);
        object? line = null;
        try
        {
            dynamic value = text;
            if (!string.IsNullOrWhiteSpace((string)value.Str) || value.Count > 1) return true;
            if (value.Count == 0) return false;
            line = value.TextLine(0);
            return ((dynamic)line).TextLineType != 1; // ksTLText
        }
        finally
        {
            ReleaseComObject(line);
            ReleaseComObject(text);
        }
    }

    private static void ApplyStamp(object stamp)
    {
        if (ComDispatch.InvokeMethod(stamp, "Update") is false)
        {
            throw new InvalidOperationException("КОМПАС не применил изменения штампа");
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
