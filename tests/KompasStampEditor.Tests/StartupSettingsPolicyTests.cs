using KompasStampEditor.Models;
using KompasStampEditor.Services;
using Xunit;

namespace KompasStampEditor.Tests;

public sealed class StartupSettingsPolicyTests
{
    [Fact]
    public void CreateSessionSettings_IgnoresPreviousFormState()
    {
        var previousSettings = new AppSettings
        {
            LastFolder = @"D:\PreviousSession",
            SearchSubdirs = false,
            ProcessDrawings = false,
            ProcessSpecifications = false,
            MaxFilesLimit = 25,
            SelectedTemplateName = "Прошлый шаблон",
            LastValues = new Dictionary<string, TemplateFieldState>
            {
                ["Разработал"] = new()
                {
                    Apply = true,
                    Value = "Иванов",
                    DateValue = "30.08.2026",
                },
            },
        };

        var sessionSettings = StartupSettingsPolicy.CreateSessionSettings(previousSettings);

        Assert.Equal(string.Empty, sessionSettings.LastFolder);
        Assert.True(sessionSettings.SearchSubdirs);
        Assert.True(sessionSettings.ProcessDrawings);
        Assert.True(sessionSettings.ProcessSpecifications);
        Assert.Equal(2000, sessionSettings.MaxFilesLimit);
        Assert.Equal(string.Empty, sessionSettings.SelectedTemplateName);
        Assert.Empty(sessionSettings.LastValues);
    }
}
