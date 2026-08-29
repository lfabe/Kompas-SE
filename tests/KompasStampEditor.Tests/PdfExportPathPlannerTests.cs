using KompasStampEditor.Services;
using Xunit;

namespace KompasStampEditor.Tests;

public sealed class PdfExportPathPlannerTests
{
    [Fact]
    public void Plan_PreservesRelativeDirectories()
    {
        var result = PdfExportPathPlanner.Plan(
            @"D:\Source",
            @"E:\PDF",
            [@"D:\Source\Узел\Деталь.cdw"]);

        Assert.Single(result);
        Assert.Equal(@"E:\PDF\Узел\Деталь.pdf", result[0].PdfOutputPath);
        Assert.Equal(@"D:\Source\Узел\Деталь.cdw", result[0].SourcePath);
    }

    [Fact]
    public void Plan_AddsSourceExtensionsOnlyForCollidingNames()
    {
        var result = PdfExportPathPlanner.Plan(
            @"D:\Source",
            @"E:\PDF",
            [@"D:\Source\Деталь.cdw", @"D:\Source\Деталь.frw", @"D:\Source\Узел\Ось.cdw"]);

        Assert.Equal(3, result.Count);
        Assert.Equal(@"E:\PDF\Деталь_cdw.pdf", result[0].PdfOutputPath);
        Assert.Equal(@"E:\PDF\Деталь_frw.pdf", result[1].PdfOutputPath);
        Assert.Equal(@"E:\PDF\Узел\Ось.pdf", result[2].PdfOutputPath);
    }

    [Fact]
    public void Plan_DetectsCollisionsCaseInsensitively()
    {
        var result = PdfExportPathPlanner.Plan(
            @"D:\Source",
            @"E:\PDF",
            [@"D:\Source\ДЕТАЛЬ.CDW", @"D:\Source\деталь.frw"]);

        Assert.Equal(2, result.Count);
        Assert.Equal(@"E:\PDF\ДЕТАЛЬ_cdw.pdf", result[0].PdfOutputPath);
        Assert.Equal(@"E:\PDF\деталь_frw.pdf", result[1].PdfOutputPath);
    }

    [Fact]
    public void Plan_RejectsSourceOutsideRoot()
    {
        Assert.Throws<ArgumentException>(() => PdfExportPathPlanner.Plan(
            @"D:\Source",
            @"E:\PDF",
            [@"D:\Other\Деталь.cdw"]));
    }

    [Fact]
    public void Plan_HandlesEmptyList()
    {
        var result = PdfExportPathPlanner.Plan(
            @"D:\Source",
            @"E:\PDF",
            []);

        Assert.Empty(result);
    }
}
