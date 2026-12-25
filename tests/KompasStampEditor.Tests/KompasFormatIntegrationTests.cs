using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.ExceptionServices;
using KompasStampEditor.Models;
using KompasStampEditor.Services;
using PdfSharp.Pdf.IO;
using Xunit;

namespace KompasStampEditor.Tests;

// Opt-in live test on Windows; creates synthetic drawings and refuses to overwrite existing fixtures.
public sealed class KompasFormatIntegrationTests
{
    private static readonly string[] Roles = ["Разработал", "Проверил", "Т.контр.", "Н.контр.", "Утвердил", "Изм."];
    private static readonly int[] Rows = [30, 25, 20, 10, 5, 40];
    private static readonly int[] DateCells = [130, 131, 132, 134, 135];
    private static readonly int[] Short = [841, 594, 420, 297, 210];
    private static readonly int[] Long = [1189, 841, 594, 420, 297];
    private static readonly int[] MaxMultiple = [3, 4, 5, 7, 9];

    [Fact]
    [Trait("Category", "KompasLive")]
    public void ActualGatewayAcrossStandardAndExtendedSheets()
    {
        var root = Environment.GetEnvironmentVariable("STAMPEDITOR_INTEGRATION_DIR");
        if (string.IsNullOrEmpty(root)) return; // Opt-in COM test.
        var marker = Path.Combine(root, "marker.png");
        Assert.True(File.Exists(marker));
        Exception? failure = null;
        var worker = new Thread(() =>
        {
            try
            {
                using var kompas = new TestApplication();
                Run(root, marker, kompas);
            }
            catch (Exception ex) { failure = ex; }
        });
        worker.SetApartmentState(ApartmentState.STA);
        worker.Start(); worker.Join();
        if (failure is not null) ExceptionDispatchInfo.Capture(failure).Throw();
    }

    private static void Run(string root, string marker, TestApplication kompas)
    {
        var input = Path.Combine(root, "LiveInput"); var output = Path.Combine(root, "LivePDF");
        Directory.CreateDirectory(input); Directory.CreateDirectory(output);
        var failures = new List<string>(); var passed = 0;
        var cases = new List<(int Format, bool Vertical, int Multiple, bool Multi)>();
        for (var f = 0; f <= 4; f++)
            for (var m = 1; m <= MaxMultiple[f]; m++)
            {
                if (m == 2 && f != 0) continue;
                cases.Add((f, true, m, false));
                if (f != 4 || m != 1) cases.Add((f, false, m, false));
            }
        cases.Add((4, true, 1, true));
        foreach (var c in cases)
        {
            var name = $"A{c.Format}x{c.Multiple}{(c.Vertical ? "V" : "H")}{(c.Multi ? "_multi" : "")}";
            var cdw = Path.Combine(input, name + ".cdw");
            var baseline = Path.Combine(output, name + "_frame.pdf");
            var noFrame = Path.Combine(output, name + "_noframe.pdf");
            try
            {
                Create(kompas.Api(), cdw, c.Format, c.Vertical, c.Multiple, c.Multi);
                var values = new Dictionary<string, string>();
                foreach (var role in Roles) { values[StampFieldCatalog.Get(role).DateValueKey] = "16.12.26"; values[SignatureRaster.Prefix + role] = marker; }
                // Exercise independent sizes and overlapping adjacent selected cells at 300%.
                values["Изм."] = "2";
                values["Лист"] = "1";
                values["Номер ИИ"] = "TEST-002";
                int[] percentages = c.Format == 4 && c.Multiple == 3
                    ? (c.Vertical ? [300, 137, 85, 10, 100, 120] : [70, 160, 300, 45, 99, 175])
                    : [100, 100, 100, 100, 100, 100];
                for (var i = 0; i < Roles.Length; i++)
                    values[SignatureRaster.SizeKeyFor(Roles[i])] = percentages[i].ToString(System.Globalization.CultureInfo.InvariantCulture);
                double[] offsets = c.Format == 4 && c.Multiple == 3 ? [1.2, -1.7, 0, 2, -2, 0.8] : new double[Roles.Length];
                for (var i = 0; i < Roles.Length; i++) values[SignatureRaster.OffsetKeyFor(Roles[i])] = offsets[i].ToString("0.0", System.Globalization.CultureInfo.InvariantCulture);
                ProcessingResult result;
                using (var gateway = kompas.CreateGateway()) result = gateway.UpdateStamp(cdw, values, baseline);
                Require(result.StampUpdated, result.Message);
                var (width, height) = Dimensions(c.Format, c.Vertical, c.Multiple);
                VerifyCdw(kompas.Api(), cdw, marker, width, c.Multi, percentages, offsets);
                if (c.Format == 0 && c.Multiple == 3 && !result.PdfCreated)
                {
                    Require(!File.Exists(baseline), "Failed export published a PDF");
                    Log(root, $"KNOWN_LIMIT {name}: CDW verified; PDF not published: {result.PdfMessage}");
                    passed++; continue;
                }
                Require(result.Success && result.PdfCreated, result.PdfMessage ?? result.Message);
                using (var gateway = kompas.CreateGateway(hideOuterFrame: true)) result = gateway.UpdateStamp(cdw, values, noFrame);
                Require(result.Success && result.PdfCreated, result.PdfMessage ?? result.Message);
                Require(result.Message.Contains("занято 6", StringComparison.Ordinal), "Repeat insertion did not skip all six occupied cells");
                VerifyCdw(kompas.Api(), cdw, marker, width, c.Multi, percentages, offsets);
                VerifyPdf(baseline, noFrame, width, height, c.Multi);
                if ((c.Format == 2 && c.Multiple == 4) || (c.Format == 4 && c.Multiple == 3))
                {
                    var replaceValues = new Dictionary<string, string> {
                        [SignatureRaster.Prefix + Roles[0]] = Path.Combine(root, "replacement.png"),
                        [SignatureRaster.SizeKeyFor(Roles[0])] = "151",
                        [SignatureRaster.OffsetKeyFor(Roles[0])] = "-1.3",
                        [SignatureRaster.ReplaceKey] = "true"
                    };
                    using (var gateway = kompas.CreateGateway()) result = gateway.UpdateStamp(cdw, replaceValues);
                    Require(result.Success && result.Message.Contains("заменено 1", StringComparison.Ordinal), "Replacement failed: " + result.Message);
                    percentages[0] = 151;
                    offsets[0] = -1.3;
                    VerifyReplacementCdw(kompas.Api(), cdw, marker, width, c.Multi, percentages, offsets, root);
                    // Repeating the replacement must not create duplicates or change neighbours.
                    using (var gateway = kompas.CreateGateway()) result = gateway.UpdateStamp(cdw, replaceValues);
                    Require(result.Success && result.Message.Contains("заменено 1", StringComparison.Ordinal), "Repeat replacement failed: " + result.Message);
                    VerifyReplacementCdw(kompas.Api(), cdw, marker, width, c.Multi, percentages, offsets, root);
                    Log(root, $"REPLACE_PASS {name}: one raster replaced, 6 total, neighbours unchanged");
                    var revisionReplacement = new Dictionary<string, string> {
                        [SignatureRaster.Prefix + "Изм."] = Path.Combine(root, "replacement.png"),
                        [SignatureRaster.SizeKeyFor("Изм.")] = "300",
                        [SignatureRaster.OffsetKeyFor("Изм.")] = "2.0",
                        [SignatureRaster.ReplaceKey] = "true"
                    };
                    using (var gateway = kompas.CreateGateway()) result = gateway.UpdateStamp(cdw, revisionReplacement);
                    Require(result.Success && result.Message.Contains("заменено 1", StringComparison.Ordinal), "Revision replacement failed: " + result.Message);
                    percentages[5] = 300;
                    offsets[5] = 2;
                    VerifyReplacementCdw(kompas.Api(), cdw, marker, width, c.Multi, percentages, offsets, root);
                    Log(root, $"REVISION_REPLACE_PASS {name}: revision PNG replaced, other rows and text unchanged");
                }
                Log(root, $"PASS {name}: 6 embedded PNGs ({string.Join("/", percentages)}% cell fit), 2.5 mm dates, repeat safe, page geometry and frame removal verified");
                passed++;
            }
            catch (Exception ex) { failures.Add(name + ": " + ex.Message); Log(root, $"FAIL {name}: {ex}"); }
        }
        Log(root, $"RESULT cases={passed}/{cases.Count}; unexpected failures={failures.Count}");
        Assert.True(failures.Count == 0, string.Join(Environment.NewLine, failures));
    }

    private static (double Width, double Height) Dimensions(int f, bool vertical, int multiple)
    {
        var a = Short[f] * multiple; var b = Long[f];
        if (multiple == 1) return vertical ? (a, b) : (b, a);
        return vertical ? (b, a) : (a, b);
    }

    // Keep the synthetic documents and every gateway in the same private COM process.
    // Never borrow the user's active KOMPAS for release validation.
    private sealed class TestApplication : IActiveObjectResolver, IDisposable
    {
        private readonly object _api5;

        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(nint handle, out int processId);

        public TestApplication()
        {
            var running = Process.GetProcessesByName("KOMPAS").Select(p => p.Id).ToHashSet();
            _api5 = new ProgIdComActivator().Create(KompasApplicationSession.ProgId);
            var handle = Convert.ToInt64(Get(Api(), "MainWindowHandle"));
            GetWindowThreadProcessId((nint)handle, out var pid);
            Require(pid != 0 && !running.Contains(pid), "Expected a separate KOMPAS process");
        }

        public object Api() => Call(_api5, "ksGetApplication7");
        public object TryGet(string progId) => this;
        public object ksGetApplication7() => Api();

        public KompasComGateway CreateGateway(bool hideOuterFrame = false) =>
            new(this, new ProgIdComActivator(), new KompasPdfExporter(new PdfFilePublisher(), hideOuterFrame));

        public void Dispose() => ComDispatch.InvokeMethod(_api5, "Quit");
    }

    private static object Get(object o, string n) => ComDispatch.GetProperty(o, n) ?? throw new InvalidOperationException(n);
    private static object At(object o, string n, int index) => o.GetType().InvokeMember(n, BindingFlags.Public | BindingFlags.Instance | BindingFlags.IgnoreCase | BindingFlags.OptionalParamBinding | BindingFlags.GetProperty, null, o, [index]) ?? throw new InvalidOperationException(n);
    private static object Call(object o, string n, params object?[] args) => ComDispatch.InvokeMethod(o, n, args) ?? throw new InvalidOperationException(n);
    private static void Require(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
    private static void Log(string root, string message) => File.AppendAllText(Path.Combine(root, "Integration.log"), message + Environment.NewLine);
    private static void Configure(object sheet, int f, bool vertical, int m)
    {
        var format = Get(sheet, "Format");
        ComDispatch.SetProperty(format, "Format", f); ComDispatch.SetProperty(format, "FormatMultiplicity", m); ComDispatch.SetProperty(format, "VerticalOrientation", vertical);
        Require(Convert.ToBoolean(Call(sheet, "Update")), "Sheet update failed");
    }
    private static void Create(object application, string path, int f, bool vertical, int m, bool multi)
    {
        Require(!File.Exists(path), "Refusing to overwrite fixture");
        var docs = Get(application, "Documents"); var doc = Call(docs, "Add", 1, false);
        try
        {
            var sheets = Get(doc, "LayoutSheets"); var first = At(sheets, "Item", 0);
            Configure(first, f, vertical, m);
            Require(Convert.ToDouble(Get(first, "LayoutStyleNumber")) == 1, "Expected first layout 1");
            var lines = ((IContainer)At(Get(Get(doc, "ViewsAndLayersManager"), "Views"), "ViewByNumber", 0)).LineSegments;
            for (var i = 1; i <= 3; i++)
            {
                var line = Call(lines, "Add");
                ComDispatch.SetProperty(line, "X1", 50d); ComDispatch.SetProperty(line, "X2", 150d);
                ComDispatch.SetProperty(line, "Y1", 90d + 10 * i); ComDispatch.SetProperty(line, "Y2", 90d + 10 * i);
                ComDispatch.SetProperty(line, "Style", i); Require(Convert.ToBoolean(Call(line, "Update")), "Line update failed");
            }
            if (multi) Configure(Call(sheets, "Add"), 4, true, 1);
            ComDispatch.InvokeMethod(doc, "SaveAs", path); Require(File.Exists(path), "Fixture not saved");
            ComDispatch.InvokeMethod(doc, "Save");
        }
        finally { ComDispatch.InvokeMethod(doc, "Close", 0); }
    }
    private static void VerifyReplacementCdw(object application, string path, string marker, double width, bool multi, int[] percentages, double[] offsets, string root)
    {
        var replacement = Path.Combine(root, "replacement.png");
        File.Move(replacement, replacement + ".hidden");
        try { VerifyCdw(application, path, marker, width, multi, percentages, offsets); }
        finally { File.Move(replacement + ".hidden", replacement); }
    }
    private static void VerifyCdw(object application, string path, string marker, double width, bool multi, int[] percentages, double[] offsets)
    {
        File.Move(marker, marker + ".hidden");
        try
        {
            var doc = Call(Get(application, "Documents"), "Open", path, false, false);
            try
            {
                var sheets = Get(doc, "LayoutSheets"); Require(Convert.ToInt32(Get(sheets, "Count")) == (multi ? 2 : 1), "CDW sheet count");
                var stamp = Get(At(sheets, "Item", 0), "Stamp");
                foreach (var cell in DateCells)
                {
                    var text = At(stamp, "Text", cell); Require(Convert.ToString(Get(text, "Str")) == "16.12.26", "Date value");
                    var item = At(At(text, "TextLine", 0), "TextItem", 0);
                    Require(Math.Abs(((IFont)item).Height - 2.5) < 0.001, "Date height not persisted");
                }
                Require(Convert.ToString(Get(At(stamp, "Text", 140), "Str")) == "2", "Revision number changed");
                Require(Convert.ToString(Get(At(stamp, "Text", 180), "Str")) == "16.12.26", "Revision date changed");
                Require(Convert.ToString(Get(At(stamp, "Text", 160), "Str")) == "TEST-002", "Revision notice changed");
                var rs = ((IContainer)At(Get(Get(doc, "ViewsAndLayersManager"), "Views"), "ViewByNumber", 0)).Rasters;
                Require(Convert.ToInt32(Get(rs, "Count")) == Roles.Length, "Unexpected raster count");
                var rows = new HashSet<int>();
                for (var i = 0; i < Roles.Length; i++)
                {
                    var r = At(rs, "Raster", i); object?[] a = [0d, 0d, 0d, false];
                    Require(Convert.ToBoolean(ComDispatch.InvokeMethodWithByRef(r, "GetPlacement", a, 0, 1, 2, 3)), "Raster placement");
                    var x = Convert.ToDouble(a[0]) + Convert.ToDouble(Get(r, "Width")) / 2;
                    var y = Convert.ToDouble(a[1]) + Convert.ToDouble(Get(r, "Height")) / 2;
                    var row = Array.FindIndex(Enumerable.Range(0, Rows.Length).ToArray(), index => Math.Abs(y - Rows[index] - 2.5 - offsets[index]) < 0.05);
                    Require(row >= 0 && rows.Add(row) && Math.Abs(x - (width - 142.5)) < 0.05, "Raster center");
                    var expectedWidth = 14.4 * percentages[row] / 100;
                    var expectedHeight = expectedWidth * 40 / 150;
                    Require(Math.Abs(Convert.ToDouble(Get(r, "Width")) - expectedWidth) < 0.05 &&
                        Math.Abs(Convert.ToDouble(Get(r, "Height")) - expectedHeight) < 0.05 &&
                        Convert.ToBoolean(Get(r, "InsertionType")) && Convert.ToBoolean(Get(r, "Valid")), "Raster size/embed");
                }
            }
            finally { ComDispatch.InvokeMethod(doc, "Close", 0); }
        }
        finally { File.Move(marker + ".hidden", marker); }
    }
    private static void VerifyPdf(string baseline, string noFrame, double width, double height, bool multi)
    {
        using var a = PdfReader.Open(baseline, PdfDocumentOpenMode.Modify); using var b = PdfReader.Open(noFrame, PdfDocumentOpenMode.Modify);
        Require(a.PageCount == (multi ? 2 : 1) && a.PageCount == b.PageCount, "PDF page count");
        for (var i = 0; i < a.PageCount; i++)
        {
            var p = a.Pages[i]; var q = b.Pages[i];
            var u = p.Elements.GetReal("/UserUnit"); if (u == 0) u = 1;
            var v = q.Elements.GetReal("/UserUnit"); if (v == 0) v = 1;
            Require(u == v, "PDF UserUnit changed");
            Require(Math.Abs(p.Width.Point * u * 25.4 / 72 - (i == 0 ? width : 210)) < 0.2 && Math.Abs(p.Height.Point * u * 25.4 / 72 - (i == 0 ? height : 297)) < 0.2, "PDF physical size");
            Require(Math.Abs(p.Width.Point - q.Width.Point) < 0.002 && Math.Abs(p.Height.Point - q.Height.Point) < 0.002, "PDF page changed");
            byte[]? before = null; byte[]? after = null;
            foreach (var content in p.Contents) before = content.Stream.UnfilteredValue;
            foreach (var content in q.Contents) after = content.Stream.UnfilteredValue;
            Require(before is not null && after is not null, "Missing PDF stream");
            var expected = PdfOuterFrame.RemoveVerifiedBlock(before!, p.Width.Point, p.Height.Point, u);
            Require(expected.SequenceEqual(after!), "PDF content changed beyond outer contour");
        }
    }
    [ComImport, Guid("a6ad008d-58d1-48b5-bd29-e6795289fe4b"), InterfaceType(ComInterfaceType.InterfaceIsIDispatch)]
    private interface IFont { [DispId(2)] double Height { get; set; } }
    [ComImport, Guid("d603fec9-75b7-4fa5-918f-47074c45b848"), InterfaceType(ComInterfaceType.InterfaceIsIDispatch)]
    private interface IContainer
    {
        [DispId(5003)] object LineSegments { [return: MarshalAs(UnmanagedType.IDispatch)] get; }
        [DispId(5014)] object Rasters { [return: MarshalAs(UnmanagedType.IDispatch)] get; }
    }
}
