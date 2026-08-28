using KompasStampEditor.Services;
using Xunit;

namespace KompasStampEditor.Tests;

public sealed class DocumentFileFinderTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), $"KompasStampEditorTests-{Guid.NewGuid():N}");

    public DocumentFileFinderTests()
    {
        Directory.CreateDirectory(_directory);
    }

    [Fact]
    public void Find_FiltersSelectedDocumentTypesCaseInsensitively()
    {
        File.WriteAllText(Path.Combine(_directory, "a.CDW"), string.Empty);
        File.WriteAllText(Path.Combine(_directory, "b.frw"), string.Empty);
        File.WriteAllText(Path.Combine(_directory, "c.SPW"), string.Empty);
        File.WriteAllText(Path.Combine(_directory, "ignored.cdw.bak"), string.Empty);

        var drawings = DocumentFileFinder.Find(_directory, false, true, false);
        var specifications = DocumentFileFinder.Find(_directory, false, false, true);

        Assert.Equal(["a.CDW", "b.frw"], drawings.Select(Path.GetFileName));
        Assert.Equal(["c.SPW"], specifications.Select(Path.GetFileName));
    }

    [Fact]
    public void Find_OnlyIncludesSubdirectoriesWhenRequested()
    {
        var nested = Directory.CreateDirectory(Path.Combine(_directory, "nested"));
        File.WriteAllText(Path.Combine(_directory, "root.cdw"), string.Empty);
        File.WriteAllText(Path.Combine(nested.FullName, "nested.cdw"), string.Empty);

        var topLevel = DocumentFileFinder.Find(_directory, false, true, false);
        var recursive = DocumentFileFinder.Find(_directory, true, true, false);

        Assert.Single(topLevel);
        Assert.Equal(2, recursive.Count);
    }

    [Fact]
    public void Find_ReturnsEmptyWhenNoDocumentTypeIsSelected()
    {
        File.WriteAllText(Path.Combine(_directory, "drawing.cdw"), string.Empty);

        Assert.Empty(DocumentFileFinder.Find(_directory, true, false, false));
    }

    public void Dispose()
    {
        Directory.Delete(_directory, true);
    }
}

