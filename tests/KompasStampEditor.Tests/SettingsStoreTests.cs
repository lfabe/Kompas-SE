using System.Text.Json;
using KompasStampEditor.Models;
using KompasStampEditor.Services;
using Xunit;

namespace KompasStampEditor.Tests;

public sealed class SettingsStoreTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), $"KompasStampEditorSettings-{Guid.NewGuid():N}");
    private readonly string _settingsPath;

    public SettingsStoreTests()
    {
        Directory.CreateDirectory(_directory);
        _settingsPath = Path.Combine(_directory, "stamp_config.json");
    }

    [Fact]
    public async Task LoadAsync_ReturnsDefaultsWhenFileIsMissing()
    {
        var result = await new SettingsStore(_settingsPath).LoadAsync();

        Assert.Null(result.Warning);
        Assert.True(result.CanSave);
        Assert.Equal(2000, result.Settings.MaxFilesLimit);
        Assert.True(result.Settings.ProcessDrawings);
        Assert.False(result.Settings.ProcessSpecifications);
    }

    [Fact]
    public async Task SaveAndLoadAsync_RoundTripsLegacyJsonShape()
    {
        var store = new SettingsStore(_settingsPath);
        var settings = new AppSettings
        {
            LastFolder = @"D:\Drawings",
            SearchSubdirs = true,
            MaxFilesLimit = 123,
            ProcessDrawings = false,
            ProcessSpecifications = true,
            SelectedTemplateName = "Проект А",
            LastValues = new Dictionary<string, TemplateFieldState>
            {
                ["Разработал"] = new() { Value = "Иванов", DateValue = "29.08.2026", Apply = true },
            },
        };

        await store.SaveAsync(settings);
        var result = await store.LoadAsync();
        using var json = JsonDocument.Parse(await File.ReadAllTextAsync(_settingsPath));

        Assert.Null(result.Warning);
        Assert.True(result.CanSave);
        Assert.Equal("Иванов", result.Settings.LastValues["Разработал"].Value);
        Assert.Equal("29.08.2026", result.Settings.LastValues["Разработал"].DateValue);
        Assert.Equal("Проект А", result.Settings.SelectedTemplateName);
        Assert.True(json.RootElement.TryGetProperty("last_values", out _));
        Assert.True(json.RootElement.TryGetProperty("selected_template", out _));
        Assert.True(json.RootElement.TryGetProperty("search_subdirs", out _));
        Assert.False(json.RootElement.TryGetProperty("LastValues", out _));
    }

    [Fact]
    public async Task LoadAsync_IgnoresUnknownLegacyProperties()
    {
        await File.WriteAllTextAsync(_settingsPath, """
            {
              "last_folder": "D:/345/КД",
              "dry_run": true,
              "create_backup": false,
              "unexpected": { "nested": true }
            }
            """);

        var result = await new SettingsStore(_settingsPath).LoadAsync();

        Assert.Null(result.Warning);
        Assert.Equal("D:/345/КД", result.Settings.LastFolder);
    }

    [Fact]
    public async Task LoadAsync_ClearsDatesSavedByTheOldAutomaticBehavior()
    {
        await File.WriteAllTextAsync(_settingsPath, """
            {
              "last_values": {
                "Разработал": { "value": "Иванов", "date": "30.08.2026", "apply": true }
              }
            }
            """);

        var result = await new SettingsStore(_settingsPath).LoadAsync();

        Assert.Equal(string.Empty, result.Settings.LastValues["Разработал"].DateValue);
        Assert.Equal(AppSettings.CurrentDateInputVersion, result.Settings.DateInputVersion);
    }

    [Fact]
    public async Task LoadAsync_ReturnsDefaultsAndPreservesCorruptFile()
    {
        const string corruptJson = "{ broken";
        await File.WriteAllTextAsync(_settingsPath, corruptJson);

        var result = await new SettingsStore(_settingsPath).LoadAsync();

        Assert.NotNull(result.Warning);
        Assert.False(result.CanSave);
        Assert.Equal(2000, result.Settings.MaxFilesLimit);
        Assert.Equal(corruptJson, await File.ReadAllTextAsync(_settingsPath));
    }

    [Fact]
    public async Task LoadAsync_NormalizesNullLegacyCollections()
    {
        await File.WriteAllTextAsync(_settingsPath, "{ \"last_values\": null }");

        var result = await new SettingsStore(_settingsPath).LoadAsync();

        Assert.NotNull(result.Settings.LastValues);
        Assert.Empty(result.Settings.LastValues);
        Assert.True(result.CanSave);
    }

    public void Dispose()
    {
        Directory.Delete(_directory, true);
    }
}
