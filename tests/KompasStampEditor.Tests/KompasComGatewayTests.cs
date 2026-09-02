using KompasStampEditor.Models;
using KompasStampEditor.Services;
using Xunit;

namespace KompasStampEditor.Tests;

public sealed class KompasComGatewayTests
{
    [Fact]
    public void UpdateStamp_UpdatesFragmentAndSavesWhenEveryFieldSucceeds()
    {
        var document = new FakeKompasDocument { DocumentType = 2 };
        var api5 = new FakeKompasApi5(new FakeKompasApplication(document));
        using var gateway = new KompasComGateway(new StubActiveObjectResolver(api5), new StubComActivator(null));

        var result = gateway.UpdateStamp(
            @"D:\fragment.frw",
            new Dictionary<string, string>
            {
                ["Разработал"] = "Иванов",
                ["Литера"] = "А",
            });

        Assert.True(result.Success);
        Assert.Equal("Иванов", document.Stamp.Values[110]);
        Assert.Equal("А", document.Stamp.Values[40]);
        Assert.True(document.Stamp.Updated);
        Assert.True(document.Saved);
        Assert.Equal(0, document.CloseMode);
        Assert.Equal(PdfExportStatus.NotRequested, result.PdfStatus);
    }

    [Fact]
    public void UpdateStamp_WritesSignatureAndChangeDatesToStandardCells()
    {
        var document = new FakeKompasDocument { DocumentType = 1 };
        var api5 = new FakeKompasApi5(new FakeKompasApplication(document));
        using var gateway = new KompasComGateway(new StubActiveObjectResolver(api5), new StubComActivator(null));

        var result = gateway.UpdateStamp(
            @"D:\drawing.cdw",
            new Dictionary<string, string>
            {
                [StampFieldCatalog.Get("Разработал").DateValueKey] = "29.08.2026",
                [StampFieldCatalog.Get("Изм.").DateValueKey] = "01.09.2026",
            });

        Assert.True(result.Success);
        Assert.Equal("29.08.26", document.Stamp.Values[130]);
        Assert.Equal("01.09.26", document.Stamp.Values[180]);
        Assert.True(document.Saved);
    }

    [Fact]
    public void UpdateStamp_WritesChangeFieldsToEveryLayoutSheet()
    {
        var document = new FakeKompasDocument(layoutSheetCount: 3) { DocumentType = 1 };
        var api5 = new FakeKompasApi5(new FakeKompasApplication(document));
        using var gateway = new KompasComGateway(new StubActiveObjectResolver(api5), new StubComActivator(null));

        var result = gateway.UpdateStamp(
            @"D:\drawing.cdw",
            new Dictionary<string, string>
            {
                ["Разработал"] = "Иванов",
                ["Изм."] = "2",
                ["Лист"] = "А1-2Б",
                [StampFieldCatalog.Get("Изм.").DateValueKey] = "01.09.2026",
                ["Номер ИИ"] = "ИИ 123",
            });

        Assert.True(result.Success);
        Assert.All(document.LayoutSheets.Items, sheet =>
        {
            Assert.Equal("2", sheet.Stamp.Values[140]);
            Assert.Equal("А1-2Б", sheet.Stamp.Values[150]);
            Assert.Equal(0, sheet.Stamp.Alignments[150]);
            Assert.Equal("01.09.26", sheet.Stamp.Values[180]);
            Assert.Equal("ИИ 123", sheet.Stamp.Values[160]);
            Assert.True(sheet.Stamp.Updated);
        });
        Assert.Equal("Иванов", document.LayoutSheets.Items[0].Stamp.Values[110]);
        Assert.All(
            document.LayoutSheets.Items.Skip(1),
            sheet => Assert.False(sheet.Stamp.Values.ContainsKey(110)));
        Assert.True(document.Saved);
    }

    [Fact]
    public void UpdateStamp_ClearsExistingDateWhenDateValueIsBlank()
    {
        var document = new FakeKompasDocument { DocumentType = 1 };
        document.Stamp.Values[130] = "29.08.2026";
        var api5 = new FakeKompasApi5(new FakeKompasApplication(document));
        using var gateway = new KompasComGateway(new StubActiveObjectResolver(api5), new StubComActivator(null));

        var result = gateway.UpdateStamp(
            @"D:\drawing.cdw",
            new Dictionary<string, string>
            {
                [StampFieldCatalog.Get("Разработал").DateValueKey] = string.Empty,
            });

        Assert.True(result.Success);
        Assert.Equal(string.Empty, document.Stamp.Values[130]);
        Assert.True(document.Saved);
    }

    [Fact]
    public void UpdateStamp_DoesNotSaveWhenDateIsInvalid()
    {
        var document = new FakeKompasDocument { DocumentType = 1 };
        var api5 = new FakeKompasApi5(new FakeKompasApplication(document));
        using var gateway = new KompasComGateway(new StubActiveObjectResolver(api5), new StubComActivator(null));

        var result = gateway.UpdateStamp(
            @"D:\drawing.cdw",
            new Dictionary<string, string>
            {
                [StampFieldCatalog.Get("Разработал").DateValueKey] = "31.02.2026",
            });

        Assert.False(result.Success);
        Assert.Contains("Разработал (дата)", result.Message);
        Assert.False(document.Saved);
    }

    [Fact]
    public void UpdateStamp_SavesBeforePdfExportAndReturnsPdfSuccess()
    {
        var calls = new List<string>();
        var document = new FakeKompasDocument(calls) { DocumentType = 1 };
        var api5 = new FakeKompasApi5(new FakeKompasApplication(document));
        var pdfExporter = new FakePdfExporter(calls, PdfExportResult.Succeeded("PDF ok"));
        using var gateway = new KompasComGateway(
            new StubActiveObjectResolver(api5),
            new StubComActivator(null),
            pdfExporter);

        var result = gateway.UpdateStamp(
            @"D:\drawing.cdw",
            new Dictionary<string, string> { ["Литера"] = "А" },
            @"E:\PDF\drawing.pdf");

        Assert.Equal(["Save", "PdfExport", "Close"], calls.Where(x => x is "Save" or "PdfExport" or "Close"));
        Assert.Equal(ProcessingOutcome.Success, result.Outcome);
        Assert.Equal(PdfExportStatus.Succeeded, result.PdfStatus);
        Assert.Equal(@"E:\PDF\drawing.pdf", result.PdfPath);
    }

    [Fact]
    public void UpdateStamp_ReturnsPartialSuccessWhenPdfExportFails()
    {
        var calls = new List<string>();
        var document = new FakeKompasDocument(calls) { DocumentType = 1 };
        var api5 = new FakeKompasApi5(new FakeKompasApplication(document));
        var pdfExporter = new FakePdfExporter(calls, PdfExportResult.Failed("disk full"));
        using var gateway = new KompasComGateway(
            new StubActiveObjectResolver(api5),
            new StubComActivator(null),
            pdfExporter);

        var result = gateway.UpdateStamp(
            @"D:\drawing.cdw",
            new Dictionary<string, string> { ["Литера"] = "А" },
            @"E:\PDF\drawing.pdf");

        Assert.Equal(ProcessingOutcome.PartialSuccess, result.Outcome);
        Assert.True(result.StampUpdated);
        Assert.False(result.PdfCreated);
        Assert.Equal(PdfExportStatus.Failed, result.PdfStatus);
        Assert.Equal("disk full", result.PdfMessage);
        Assert.True(document.Saved);
        Assert.Equal(0, document.CloseMode);
    }

    [Fact]
    public void UpdateStamp_DoesNotInvokePdfExportWhenStampFails()
    {
        var calls = new List<string>();
        var document = new FakeKompasDocument(calls) { DocumentType = 1 };
        document.Stamp.FailingCells.Add(110);
        var api5 = new FakeKompasApi5(new FakeKompasApplication(document));
        var pdfExporter = new FakePdfExporter(calls, PdfExportResult.Succeeded());
        using var gateway = new KompasComGateway(
            new StubActiveObjectResolver(api5),
            new StubComActivator(null),
            pdfExporter);

        var result = gateway.UpdateStamp(
            @"D:\drawing.cdw",
            new Dictionary<string, string> { ["Разработал"] = "Иванов" },
            @"E:\PDF\drawing.pdf");

        Assert.Equal(ProcessingOutcome.Failed, result.Outcome);
        Assert.False(document.Saved);
        Assert.DoesNotContain("PdfExport", calls);
        Assert.Equal(PdfExportStatus.NotRequested, result.PdfStatus);
    }

    [Fact]
    public void UpdateStamp_LeftAlignsConfiguredFieldsInSpecification()
    {
        var document = new FakeKompasDocument { DocumentType = 3 };
        var leftAlignedFields = new Dictionary<string, int>
        {
            ["Разработал"] = 110,
            ["Проверил"] = 111,
            ["Т.контр."] = 112,
            ["Н.контр."] = 114,
            ["Утвердил"] = 115,
            ["Номер ИИ"] = 160,
        };
        foreach (var cellNumber in leftAlignedFields.Values)
        {
            document.Stamp.Alignments[cellNumber] = 1;
        }

        document.Stamp.Alignments[9] = 1;
        var api5 = new FakeKompasApi5(new FakeKompasApplication(document));
        using var gateway = new KompasComGateway(new StubActiveObjectResolver(api5), new StubComActivator(null));

        var values = leftAlignedFields.Keys.ToDictionary(fieldName => fieldName, _ => "Иванов");
        values["Организация"] = "КОМПАС";
        var result = gateway.UpdateStamp(@"D:\specification.spw", values);

        Assert.True(result.Success);
        Assert.All(leftAlignedFields.Values, cellNumber => Assert.Equal(0, document.Stamp.Alignments[cellNumber]));
        Assert.Equal(1, document.Stamp.Alignments[9]);
    }

    [Fact]
    public void UpdateStamp_DoesNotChangePersonFieldAlignmentInDrawing()
    {
        var document = new FakeKompasDocument { DocumentType = 1 };
        document.Stamp.Alignments[110] = 1;
        var api5 = new FakeKompasApi5(new FakeKompasApplication(document));
        using var gateway = new KompasComGateway(new StubActiveObjectResolver(api5), new StubComActivator(null));

        var result = gateway.UpdateStamp(
            @"D:\drawing.cdw",
            new Dictionary<string, string> { ["Разработал"] = "Иванов" });

        Assert.True(result.Success);
        Assert.Equal(1, document.Stamp.Alignments[110]);
    }

    [Fact]
    public void UpdateStamp_SavesSpecificationWhenPersonFieldCannotBeLeftAligned()
    {
        var document = new FakeKompasDocument { DocumentType = 3 };
        document.Stamp.FailingAlignmentCells.Add(110);
        var api5 = new FakeKompasApi5(new FakeKompasApplication(document));
        using var gateway = new KompasComGateway(new StubActiveObjectResolver(api5), new StubComActivator(null));

        var result = gateway.UpdateStamp(
            @"D:\specification.spw",
            new Dictionary<string, string> { ["Разработал"] = "Иванов" });

        Assert.True(result.Success);
        Assert.Equal("Иванов", document.Stamp.Values[110]);
        Assert.Equal(1, document.Stamp.Alignments.GetValueOrDefault(110, 1));
        Assert.True(document.Saved);
    }

    [Fact]
    public void UpdateStamp_DoesNotSaveWhenAnyFieldCannotBeWritten()
    {
        var document = new FakeKompasDocument { DocumentType = 1 };
        document.Stamp.FailingCells.Add(111);
        var api5 = new FakeKompasApi5(new FakeKompasApplication(document));
        using var gateway = new KompasComGateway(new StubActiveObjectResolver(api5), new StubComActivator(null));

        var result = gateway.UpdateStamp(
            @"D:\drawing.cdw",
            new Dictionary<string, string>
            {
                ["Разработал"] = "Иванов",
                ["Проверил"] = "Петров",
            });

        Assert.False(result.Success);
        Assert.Contains("Проверил", result.Message);
        Assert.False(document.Saved);
        Assert.Equal(0, document.CloseMode);
    }

    [Fact]
    public void UpdateStamp_ClosesReadOnlyDocumentWithoutSaving()
    {
        var document = new FakeKompasDocument { DocumentType = 3, ReadOnly = true };
        var api5 = new FakeKompasApi5(new FakeKompasApplication(document));
        using var gateway = new KompasComGateway(new StubActiveObjectResolver(api5), new StubComActivator(null));

        var result = gateway.UpdateStamp(
            @"D:\specification.spw",
            new Dictionary<string, string> { ["Литера"] = "Б" });

        Assert.False(result.Success);
        Assert.Contains("только для чтения", result.Message);
        Assert.False(document.Saved);
        Assert.Equal(0, document.CloseMode);
    }

    [Fact]
    public void Session_ReusesRunningApplicationSuppressesMessagesAndRestoresState()
    {
        var api7 = new FakeKompasApplication(new FakeKompasDocument()) { HideMessage = 4 };
        var api5 = new FakeKompasApi5(api7);
        var resolver = new StubActiveObjectResolver(api5);
        var activator = new StubComActivator(null);
        var gateway = new KompasComGateway(resolver, activator);

        gateway.UpdateStamp(@"D:\drawing.cdw", new Dictionary<string, string> { ["Литера"] = "А" });

        Assert.Equal(1, api7.HideMessage);
        Assert.False(api7.Visible);
        gateway.Dispose();
        Assert.Equal(4, api7.HideMessage);
        Assert.False(api5.QuitCalled);
        Assert.Equal(1, resolver.Calls);
        Assert.Equal(0, activator.Calls);
    }

    [Fact]
    public void Session_StartsAndQuitsOwnedApplicationWhenNoActiveObjectExists()
    {
        var api7 = new FakeKompasApplication(new FakeKompasDocument()) { HideMessage = 0 };
        var api5 = new FakeKompasApi5(api7);
        var gateway = new KompasComGateway(
            new StubActiveObjectResolver(null),
            new StubComActivator(api5));

        gateway.UpdateStamp(@"D:\drawing.cdw", new Dictionary<string, string> { ["Литера"] = "А" });
        Assert.Equal(1, api7.HideMessage);

        gateway.Dispose();

        Assert.Equal(0, api7.HideMessage);
        Assert.True(api5.QuitCalled);
    }

    [Fact]
    public void Session_QuitsOwnedApplicationWhenSilentModeInitializationFails()
    {
        var api5 = new FakeKompasApi5(new FakeKompasApplication(new FakeKompasDocument()))
        {
            Application7Exception = new InvalidOperationException("API7 unavailable"),
        };
        using var gateway = new KompasComGateway(
            new StubActiveObjectResolver(null),
            new StubComActivator(api5));

        var result = gateway.UpdateStamp(
            @"D:\drawing.cdw",
            new Dictionary<string, string> { ["Литера"] = "А" });

        Assert.False(result.Success);
        Assert.True(api5.QuitCalled);
    }
}

public sealed class FakePdfExporter(List<string>? callLog, PdfExportResult result) : IPdfExporter
{
    public PdfExportResult Export(
        object application,
        object document,
        string sourceFilePath,
        DocumentKind kind,
        string outputPath)
    {
        callLog?.Add("PdfExport");
        return result;
    }
}

public sealed class FakeKompasApplication
{
    public FakeKompasApplication(FakeKompasDocument document)
    {
        Documents = new(document);
    }

    public bool Visible { get; set; }

    public int HideMessage { get; set; }

    public FakeKompasDocuments Documents { get; }
}

public sealed class FakeKompasApi5(FakeKompasApplication api7)
{
    public Exception? Application7Exception { get; init; }

    public bool QuitCalled { get; private set; }

    public object ksGetApplication7()
    {
        if (Application7Exception is not null)
        {
            throw Application7Exception;
        }

        return api7;
    }

    public void Quit() => QuitCalled = true;
}

public sealed class StubActiveObjectResolver(object? instance) : IActiveObjectResolver
{
    public int Calls { get; private set; }

    public object? TryGet(string progId)
    {
        Calls++;
        return instance;
    }
}

public sealed class StubComActivator(object? instance) : IComActivator
{
    public int Calls { get; private set; }

    public object Create(string progId)
    {
        Calls++;
        return instance ?? throw new InvalidOperationException("Activator should not be called.");
    }
}

public sealed class FakeKompasDocuments(FakeKompasDocument document)
{
    public FakeKompasDocument Open(string path, bool visible, bool readOnly) => document;
}

public sealed class FakeKompasDocument
{
    private readonly List<string>? _callLog;

    public FakeKompasDocument(List<string>? callLog = null, int layoutSheetCount = 1)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(layoutSheetCount, 1);
        _callLog = callLog;
        LayoutSheets = new(Stamp, layoutSheetCount);
    }

    public bool ReadOnly { get; set; }

    public int DocumentType { get; set; }

    public FakeStamp Stamp { get; } = new();

    public FakeLayoutSheets LayoutSheets { get; }

    public bool Saved { get; private set; }

    public int? CloseMode { get; private set; }

    public FakeStamp GetStamp() => Stamp;

    public void Save()
    {
        Saved = true;
        _callLog?.Add("Save");
    }

    public void Close(int mode)
    {
        CloseMode = mode;
        _callLog?.Add("Close");
    }
}

public sealed class FakeLayoutSheets
{
    public FakeLayoutSheets(FakeStamp primaryStamp, int count)
    {
        var items = new List<FakeLayoutSheet> { new(primaryStamp) };
        for (var index = 1; index < count; index++)
        {
            items.Add(new(new FakeStamp()));
        }

        Items = items;
    }

    public IReadOnlyList<FakeLayoutSheet> Items { get; }

    public int Count => Items.Count;

    public FakeLayoutSheet Item(int index) => Items[index];
}

public sealed class FakeLayoutSheet(FakeStamp stamp)
{
    public FakeStamp Stamp { get; } = stamp;
}

public sealed class FakeStamp
{
    public Dictionary<int, string> Values { get; } = [];

    public Dictionary<int, int> Alignments { get; } = [];

    public HashSet<int> FailingCells { get; } = [];

    public HashSet<int> FailingAlignmentCells { get; } = [];

    public bool Updated { get; private set; }

    public FakeStampText Text(int cellNumber)
    {
        if (FailingCells.Contains(cellNumber))
        {
            throw new InvalidOperationException("Text failed");
        }

        return new(Values, Alignments, FailingAlignmentCells, cellNumber);
    }

    public void ksSetStampColumnText(int cellNumber, string value)
    {
        if (FailingCells.Contains(cellNumber))
        {
            throw new InvalidOperationException("ksSetStampColumnText failed");
        }

        Values[cellNumber] = value;
    }

    public void SetText(int cellNumber, string value)
    {
        if (FailingCells.Contains(cellNumber))
        {
            throw new InvalidOperationException("SetText failed");
        }

        Values[cellNumber] = value;
    }

    public void Update() => Updated = true;
}

public sealed class FakeStampText(
    Dictionary<int, string> values,
    Dictionary<int, int> alignments,
    HashSet<int> failingAlignmentCells,
    int cellNumber)
{
    public string Str
    {
        get => values.GetValueOrDefault(cellNumber, string.Empty);
        set => values[cellNumber] = value;
    }

    public FakeStampTextLine TextLine(int index)
    {
        if (index != 0 || failingAlignmentCells.Contains(cellNumber))
        {
            throw new ArgumentOutOfRangeException(nameof(index));
        }

        return new(alignments, cellNumber);
    }
}

public sealed class FakeStampTextLine(Dictionary<int, int> alignments, int cellNumber)
{
    public int Align
    {
        get => alignments.GetValueOrDefault(cellNumber, 1);
        set => alignments[cellNumber] = value;
    }
}
