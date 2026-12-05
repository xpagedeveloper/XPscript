using System.Text;
using System.Text.RegularExpressions;

namespace XPScript.Compiler;

internal sealed class SourceLineMarkerPreprocessor
{
    internal static string? BuildApplicationExecutableMetadata(string property, string literal, string sourceName, int lineNumber)
    {
        if (!property.StartsWith("Application.", StringComparison.OrdinalIgnoreCase)) return null;
        var member = property["Application.".Length..];
        var value = literal.Trim();
        if (member.Equals("Icon", StringComparison.OrdinalIgnoreCase) ||
            member.Equals("Executable.Icon", StringComparison.OrdinalIgnoreCase))
        {
            if (value.Length == 0) return null;
            try
            {
                var sourcePath = Path.GetFullPath(sourceName);
                var baseDirectory = Path.GetDirectoryName(sourcePath) ?? Environment.CurrentDirectory;
                var resolved = Path.IsPathRooted(value) ? Path.GetFullPath(value) : Path.GetFullPath(value, baseDirectory);
                if (Path.GetExtension(resolved).Equals(".ico", StringComparison.OrdinalIgnoreCase) && !File.Exists(resolved))
                    throw new CompilerException($"{sourceName}({lineNumber},1): Application.Executable.Icon file was not found: {value}");
                return ApplicationBuildMetadataMarkers.BuildIconMarker + resolved;
            }
            catch (CompilerException) { throw; }
            catch { return null; }
        }

        if (member.Equals("Executable.FileDescription", StringComparison.OrdinalIgnoreCase))
            return ApplicationBuildMetadataMarkers.BuildFileDescriptionMarker + value;
        if (member.Equals("Executable.Comments", StringComparison.OrdinalIgnoreCase))
            return ApplicationBuildMetadataMarkers.BuildCommentsMarker + value;
        if (member.Equals("Executable.Product", StringComparison.OrdinalIgnoreCase))
            return ApplicationBuildMetadataMarkers.BuildProductMarker + value;
        if (member.Equals("Executable.Company", StringComparison.OrdinalIgnoreCase))
            return ApplicationBuildMetadataMarkers.BuildCompanyMarker + value;
        if (member.Equals("Executable.Version", StringComparison.OrdinalIgnoreCase))
            return ApplicationBuildMetadataMarkers.BuildVersionMarker + value;
        if (member.Equals("Executable.Copyright", StringComparison.OrdinalIgnoreCase))
            return ApplicationBuildMetadataMarkers.BuildCopyrightMarker + value;
        return null;
    }

    internal static string SafeSourceId(string sourcePath, string rootSourcePath)
    {
        try
        {
            var sourceFull = Path.GetFullPath(sourcePath);
            var rootFull = Path.GetFullPath(rootSourcePath);
            var rootDirectory = Path.GetDirectoryName(rootFull) ?? Environment.CurrentDirectory;
            var relative = Path.GetRelativePath(rootDirectory, sourceFull);
            if (!Path.IsPathRooted(relative) &&
                !relative.Equals("..", StringComparison.Ordinal) &&
                !relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal) &&
                !relative.StartsWith(".." + Path.AltDirectorySeparatorChar, StringComparison.Ordinal))
                return relative.Replace('\\', '/');
            var name = Path.GetFileName(sourceFull);
            return string.IsNullOrWhiteSpace(name) ? "input.xps" : name;
        }
        catch
        {
            try
            {
                var name = Path.GetFileName(sourcePath);
                return string.IsNullOrWhiteSpace(name) ? "input.xps" : name;
            }
            catch { return "input.xps"; }
        }
    }

    internal static bool TryResolveNearestMarker(string sourcePrefix, out int line, out string sourceId)
    {
        line = 0;
        sourceId = string.Empty;
        var prefix = sourcePrefix ?? string.Empty;
        var matches = Regex.Matches(prefix, @"__XPSOURCE_(?<line>\d+)_(?<source>[0-9A-Fa-f]+)");
        if (matches.Count == 0) return false;

        var match = matches[^1];
        var afterMarker = prefix[(match.Index + match.Length)..];
        var markerLineEnd = afterMarker.IndexOf('\n');
        if (markerLineEnd < 0) return false;
        var between = afterMarker[(markerLineEnd + 1)..];
        if (between.Contains('\n')) return false;

        if (!int.TryParse(match.Groups["line"].Value, out line) || line <= 0) return false;
        try
        {
            sourceId = Encoding.UTF8.GetString(Convert.FromHexString(match.Groups["source"].Value));
        }
        catch
        {
            sourceId = string.Empty;
        }
        return true;
    }
}