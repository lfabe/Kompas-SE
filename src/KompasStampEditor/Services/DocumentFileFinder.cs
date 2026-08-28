using System.IO;

namespace KompasStampEditor.Services;

public static class DocumentFileFinder
{
    public static IReadOnlyList<string> Find(
        string folder,
        bool includeSubdirectories,
        bool processDrawings,
        bool processSpecifications)
    {
        if (!processDrawings && !processSpecifications)
        {
            return [];
        }

        var extensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (processDrawings)
        {
            extensions.Add(".cdw");
            extensions.Add(".frw");
        }

        if (processSpecifications)
        {
            extensions.Add(".spw");
        }

        var searchOption = includeSubdirectories ? SearchOption.AllDirectories : SearchOption.TopDirectoryOnly;
        return Directory
            .EnumerateFiles(folder, "*", searchOption)
            .Where(path => extensions.Contains(Path.GetExtension(path)))
            .OrderBy(path => path, StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }
}
