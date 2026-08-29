using System.IO;
using KompasStampEditor.Models;

namespace KompasStampEditor.Services;

public static class PdfExportPathPlanner
{
    public static IReadOnlyList<DocumentProcessingItem> Plan(
        string sourceRoot,
        string outputRoot,
        IReadOnlyList<string> sourceFiles)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceRoot);
        ArgumentException.ThrowIfNullOrWhiteSpace(outputRoot);
        ArgumentNullException.ThrowIfNull(sourceFiles);

        if (sourceFiles.Count == 0)
        {
            return [];
        }

        var sourceRootFull = Path.GetFullPath(sourceRoot);
        var outputRootFull = Path.GetFullPath(outputRoot);

        var sourceRootPrefix = sourceRootFull.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
            + Path.DirectorySeparatorChar;
        var outputRootPrefix = outputRootFull.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
            + Path.DirectorySeparatorChar;

        var entries = new List<(string SourcePath, string FullSource, string RelDir, string FileNameWithoutExt, string Extension)>(sourceFiles.Count);

        foreach (var file in sourceFiles)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(file);
            var fullSource = Path.GetFullPath(file);

            if (!fullSource.StartsWith(sourceRootPrefix, StringComparison.OrdinalIgnoreCase)
                && !string.Equals(fullSource, sourceRootFull.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar), StringComparison.OrdinalIgnoreCase))
            {
                throw new ArgumentException($"Исходный файл находится вне выбранной папки: {file}");
            }

            var relativePath = Path.GetRelativePath(sourceRootFull, fullSource);
            if (relativePath == ".." || relativePath.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal) || relativePath.StartsWith(".." + Path.AltDirectorySeparatorChar, StringComparison.Ordinal))
            {
                throw new ArgumentException($"Исходный файл находится вне выбранной папки: {file}");
            }

            var relDir = Path.GetDirectoryName(relativePath) ?? string.Empty;
            var fileNameWithoutExt = Path.GetFileNameWithoutExtension(fullSource);
            var ext = Path.GetExtension(fullSource);

            entries.Add((file, fullSource, relDir, fileNameWithoutExt, ext));
        }

        // Group by (relDir, fileNameWithoutExt) case-insensitively to detect collisions
        var collisions = entries
            .GroupBy(
                entry => (entry.RelDir, Stem: entry.FileNameWithoutExt.ToLowerInvariant()),
                entry => entry.Extension.ToLowerInvariant())
            .Where(group => group.Distinct(StringComparer.OrdinalIgnoreCase).Count() > 1)
            .Select(group => group.Key)
            .ToHashSet();

        var results = new List<DocumentProcessingItem>(entries.Count);

        foreach (var entry in entries)
        {
            var isColliding = collisions.Contains((entry.RelDir, entry.FileNameWithoutExt.ToLowerInvariant()));
            var outputFileName = isColliding
                ? $"{entry.FileNameWithoutExt}_{entry.Extension.TrimStart('.').ToLowerInvariant()}.pdf"
                : $"{entry.FileNameWithoutExt}.pdf";

            var relativePdfPath = string.IsNullOrEmpty(entry.RelDir)
                ? outputFileName
                : Path.Combine(entry.RelDir, outputFileName);

            var fullPdfPath = Path.GetFullPath(Path.Combine(outputRootFull, relativePdfPath));

            if (!fullPdfPath.StartsWith(outputRootPrefix, StringComparison.OrdinalIgnoreCase))
            {
                throw new ArgumentException($"Целевой путь PDF выходит за пределы папки назначения: {fullPdfPath}");
            }

            results.Add(new DocumentProcessingItem(entry.SourcePath, fullPdfPath));
        }

        return results;
    }
}
