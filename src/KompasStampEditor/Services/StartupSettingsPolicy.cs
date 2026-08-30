using KompasStampEditor.Models;

namespace KompasStampEditor.Services;

public static class StartupSettingsPolicy
{
    public static AppSettings CreateSessionSettings(AppSettings previousSettings)
    {
        _ = previousSettings;

        return new AppSettings
        {
            SearchSubdirs = true,
            ProcessDrawings = true,
            ProcessSpecifications = true,
        };
    }
}
