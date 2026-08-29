using System.Diagnostics;
using System.IO;
using Microsoft.Win32;

namespace KompasStampEditor.Services;

public static class KompasPathResolver
{
    private static string? s_cachedPdf2dPath;

    public static string? ResolvePdf2dPath()
    {
        if (s_cachedPdf2dPath is not null && File.Exists(s_cachedPdf2dPath))
        {
            return s_cachedPdf2dPath;
        }

        // 1. Check Registry HKLM / HKCU for CurrentExe
        var regKeys = new[]
        {
            @"SOFTWARE\ASCON\KOMPAS-3D",
            @"SOFTWARE\ASCON\KOMPAS-3D v24",
            @"SOFTWARE\ASCON\KOMPAS-3D v23",
            @"SOFTWARE\ASCON\KOMPAS-3D v22",
            @"SOFTWARE\WOW6432Node\ASCON\KOMPAS-3D",
        };

        foreach (var subKey in regKeys)
        {
            try
            {
                using var key = Registry.LocalMachine.OpenSubKey(subKey) ?? Registry.CurrentUser.OpenSubKey(subKey);
                if (key?.GetValue("CurrentExe") is string exePath && !string.IsNullOrWhiteSpace(exePath))
                {
                    var dir = Path.GetDirectoryName(exePath);
                    if (!string.IsNullOrEmpty(dir))
                    {
                        var candidate = Path.Combine(dir, "Pdf2d.dll");
                        if (File.Exists(candidate))
                        {
                            s_cachedPdf2dPath = candidate;
                            return candidate;
                        }
                    }
                }
            }
            catch
            {
                // Continue to next strategy
            }
        }

        // 2. Check running KOMPAS processes
        try
        {
            var processes = Process.GetProcessesByName("KOMPAS");
            foreach (var process in processes)
            {
                try
                {
                    var exePath = process.MainModule?.FileName;
                    if (!string.IsNullOrEmpty(exePath))
                    {
                        var dir = Path.GetDirectoryName(exePath);
                        if (!string.IsNullOrEmpty(dir))
                        {
                            var candidate = Path.Combine(dir, "Pdf2d.dll");
                            if (File.Exists(candidate))
                            {
                                s_cachedPdf2dPath = candidate;
                                return candidate;
                            }
                        }
                    }
                }
                catch
                {
                    // Ignore security/access exceptions on foreign processes
                }
            }
        }
        catch
        {
            // Ignore process enumeration failures
        }

        // 3. Search common installation directories
        var programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        if (!string.IsNullOrEmpty(programFiles))
        {
            var asconDir = Path.Combine(programFiles, "ASCON");
            if (Directory.Exists(asconDir))
            {
                try
                {
                    var candidates = Directory.GetFiles(asconDir, "Pdf2d.dll", SearchOption.AllDirectories);
                    var candidate = candidates.FirstOrDefault(File.Exists);
                    if (candidate is not null)
                    {
                        s_cachedPdf2dPath = candidate;
                        return candidate;
                    }
                }
                catch
                {
                    // Ignore directory search exceptions
                }
            }
        }

        return null;
    }
}
