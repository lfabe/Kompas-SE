using KompasStampEditor.Models;
using KompasStampEditor.Services;
using Xunit;

namespace KompasStampEditor.Tests;

public sealed class TemplateStoreTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), $"KompasStampEditorTemplate-{Guid.NewGuid():N}");
    private readonly string _templatePath;

    public TemplateStoreTests()
    {
        Directory.CreateDirectory(_directory);
        _templatePath = Path.Combine(_directory, "template.json");
    }

    [Fact]
    public async Task SaveAndLoadAsync_RoundTripsLegacyTemplateShape()
    {
        var fields = new Dictionary<string, TemplateFieldState>
        {
            ["Разработал"] = new() { Value = "Иванов", DateValue = "29.08.2026", Apply = true },
            ["Литера"] = new() { Value = "а1", Apply = false },
        };

        await TemplateStore.SaveAsync(_templatePath, fields);
        var loaded = await TemplateStore.LoadAsync(_templatePath);

        Assert.Equal("Иванов", loaded["Разработал"].Value);
        Assert.Equal("29.08.2026", loaded["Разработал"].DateValue);
        Assert.Equal("А1", loaded["Литера"].Value);
        Assert.False(loaded["Литера"].Apply);
    }

    [Fact]
    public async Task LoadAsync_KeepsLegacyTemplateWithoutDateCompatible()
    {
        await File.WriteAllTextAsync(_templatePath, """
            {
              "Разработал": { "value": "Иванов", "apply": true }
            }
            """);

        var loaded = await TemplateStore.LoadAsync(_templatePath);

        Assert.Null(loaded["Разработал"].DateValue);
    }

    [Fact]
    public async Task LoadAsync_IgnoresUnknownFields()
    {
        await File.WriteAllTextAsync(_templatePath, """
            {
              "Разработал": { "value": "Иванов", "apply": true },
              "Неизвестное поле": { "value": "test", "apply": true }
            }
            """);

        var loaded = await TemplateStore.LoadAsync(_templatePath);

        Assert.Single(loaded);
        Assert.True(loaded.ContainsKey("Разработал"));
    }

    public void Dispose() => Directory.Delete(_directory, true);
}
