using KompasStampEditor.Models;
using KompasStampEditor.Services;
using Xunit;

namespace KompasStampEditor.Tests;

public sealed class NamedTemplateStoreTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), $"KompasStampEditorNamedTemplates-{Guid.NewGuid():N}");
    private readonly string _storePath;

    public NamedTemplateStoreTests()
    {
        Directory.CreateDirectory(_directory);
        _storePath = Path.Combine(_directory, "templates.json");
    }

    [Fact]
    public async Task LoadAsync_ReturnsEmptyCatalogWithoutCreatingAFile()
    {
        var catalog = await new NamedTemplateStore(_storePath).LoadAsync();

        Assert.False(File.Exists(_storePath));
        Assert.Empty(catalog.Templates);
    }

    [Fact]
    public async Task SaveAndLoadAsync_RoundTripsNamedTemplates()
    {
        var store = new NamedTemplateStore(_storePath);
        var catalog = await store.LoadAsync();
        catalog.Templates["Проект А"] = new(StringComparer.Ordinal)
        {
            ["Литера"] = new() { Value = "А", Apply = true },
        };

        await store.SaveAsync(catalog);
        var loaded = await store.LoadAsync();

        Assert.Equal("А", loaded.Templates["Проект А"]["Литера"].Value);
        Assert.True(loaded.Templates["Проект А"]["Литера"].Apply);
    }

    [Fact]
    public async Task LoadAsync_RemovesGeneratedMainGostFromVersionOneCatalog()
    {
        await File.WriteAllTextAsync(_storePath, """
            {
              "version": 1,
              "templates": {
                "Основной ГОСТ": {
                  "Разработал": { "value": "", "date": "30.08.2026", "apply": true }
                }
              }
            }
            """);

        var catalog = await new NamedTemplateStore(_storePath).LoadAsync();

        Assert.Equal(NamedTemplateCatalog.CurrentVersion, catalog.Version);
        Assert.Empty(catalog.Templates);
    }

    public void Dispose() => Directory.Delete(_directory, true);
}
