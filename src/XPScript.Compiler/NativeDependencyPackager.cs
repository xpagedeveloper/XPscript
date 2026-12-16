using System.Text.RegularExpressions;
using XPScript.Compiler.Syntax;

namespace XPScript.Compiler;

internal sealed class NativeDependencyPackager
{
    internal sealed record Dependency(string DeclaredPath, string LoadName, string SourcePath, int SourceLine);

    private readonly string _runtimeIdentifier;

    public NativeDependencyPackager(string runtimeIdentifier)
    {
        _runtimeIdentifier = (runtimeIdentifier ?? "").Trim().ToLowerInvariant();
    }

    public IReadOnlyList<Dependency> Collect(IEnumerable<NativeDeclareDeclarationSyntax> declarations, string source,
        SourceMap? sourceMap = null, string sourceName = "input.xps")
    {
        var result = new List<Dependency>();
        var lines = source.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
        foreach (var declaration in declarations)
        {
            var lineNumber = SourceTextMap.GetPosition(source, declaration.Span.Start).Line;
            var sourceLine = lineNumber > 0 && lineNumber <= lines.Length ? lines[lineNumber - 1] : string.Empty;
            var location = sourceMap?.Resolve(lineNumber, sourceName, sourceLine)
                ?? new SourceMap.Location(sourceName, lineNumber, sourceLine);
            var selectedLibrary = NativeDeclareTargetSelection.Library(declaration, _runtimeIdentifier);
            var dependency = TryCollect(selectedLibrary, location, sourceName);
            if (dependency is not null && !result.Any(x => x.DeclaredPath.Equals(dependency.DeclaredPath, StringComparison.OrdinalIgnoreCase)))
                result.Add(dependency);
        }

        return result;
    }

    public IReadOnlyList<Dependency> Collect(IncludeSourcePreprocessor.SourcePackage package, string rootSourcePath)
    {
        var result = new List<Dependency>();
        foreach (var file in package.Files)
        {
            var lines = file.Source.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n').Split('\n');
            foreach (var declaration in file.NativeDeclarations)
            {
                var lineNumber = SourceTextMap.GetPosition(file.Source, declaration.Span.Start).Line;
                var sourceLine = lineNumber > 0 && lineNumber <= lines.Length ? lines[lineNumber - 1] : string.Empty;
                var location = new SourceMap.Location(file.Path, lineNumber, sourceLine, file.IncludeTrace);
                var selectedLibrary = NativeDeclareTargetSelection.Library(declaration, _runtimeIdentifier);
                var dependency = TryCollect(selectedLibrary, location, rootSourcePath);
                if (dependency is not null && !result.Any(x => x.DeclaredPath.Equals(dependency.DeclaredPath, StringComparison.OrdinalIgnoreCase)))
                    result.Add(dependency);
            }
        }

        return result;
    }

    internal void Stage(string sourcePath, string outputDirectory, IReadOnlyList<Dependency> dependencies)
    {
        var sourceDirectory = Path.GetFullPath(Path.GetDirectoryName(Path.GetFullPath(sourcePath)) ?? Environment.CurrentDirectory);
        var seen = new HashSet<string>(OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
        foreach (var dependency in dependencies)
        {
            var source = CompilerPathSecurity.ResolveApplicationLocalNativeFile(sourceDirectory, dependency.DeclaredPath);
            var target = Path.Combine(outputDirectory, dependency.LoadName);
            if (!seen.Add(dependency.LoadName))
                throw new CompilerException("Multiple native dependencies would use the same file name: " + dependency.LoadName);
            if (!File.Exists(source))
                throw new CompilerException("Application-local native dependency was not found: " + dependency.LoadName);
            CompilerSecureFileCopy.CopyValidatedRegularFile(source, target, "Native dependency");
            CompilerPathSecurity.HardenTemporaryFile(target);
        }
    }

    public static bool IsApplicationLocalPath(string value)
    {
        if (string.IsNullOrWhiteSpace(value)) return false;
        return value.Contains('/') || value.Contains('\\') || value.StartsWith(".", StringComparison.Ordinal);
    }

    public static string PortableFileName(string value)
    {
        var normalized = value.Replace('\\', '/');
        var slash = normalized.LastIndexOf('/');
        return slash >= 0 ? normalized[(slash + 1)..] : normalized;
    }

    private Dependency? TryCollect(string selectedLibrary, SourceMap.Location location, string rootSourcePath)
    {
        if (string.IsNullOrWhiteSpace(selectedLibrary) || !IsApplicationLocalPath(selectedLibrary)) return null;
        if (IsAbsolutePortablePath(selectedLibrary))
            throw Error(location, "Application-local native dependency paths must be relative to the XPScript source directory: " + selectedLibrary);

        var loadName = PortableFileName(selectedLibrary);
        if (string.IsNullOrWhiteSpace(loadName))
            throw Error(location, "Application-local native library path must end with a file name: " + selectedLibrary);

        ValidateTargetFileName(loadName, selectedLibrary, location);
        var projectPath = NormalizeProjectPath(selectedLibrary, location.SourcePath, rootSourcePath);
        return new Dependency(projectPath, loadName, location.SourcePath, location.Line);
    }

    private static string NormalizeProjectPath(string declaredPath, string declaringSourcePath, string rootSourcePath)
    {
        var portable = declaredPath.Replace('/', Path.DirectorySeparatorChar).Replace('\\', Path.DirectorySeparatorChar);
        var declaringDirectory = Path.GetFullPath(Path.GetDirectoryName(Path.GetFullPath(declaringSourcePath)) ?? Environment.CurrentDirectory);
        var rootDirectory = Path.GetFullPath(Path.GetDirectoryName(Path.GetFullPath(rootSourcePath)) ?? Environment.CurrentDirectory);
        var resolved = Path.GetFullPath(Path.Combine(declaringDirectory, portable));
        return Path.GetRelativePath(rootDirectory, resolved);
    }

    private static bool IsAbsolutePortablePath(string value)
    {
        var normalized = value.Replace('\\', '/');
        return normalized.StartsWith("/", StringComparison.Ordinal) ||
               normalized.StartsWith("//", StringComparison.Ordinal) ||
               Regex.IsMatch(normalized, @"^[A-Za-z]:/");
    }

    private void ValidateTargetFileName(string loadName, string declaredPath, SourceMap.Location location)
    {
        var valid = _runtimeIdentifier switch
        {
            var rid when rid.StartsWith("win-", StringComparison.OrdinalIgnoreCase) =>
                loadName.EndsWith(".dll", StringComparison.OrdinalIgnoreCase),
            var rid when rid.StartsWith("linux-", StringComparison.OrdinalIgnoreCase) =>
                Regex.IsMatch(loadName, @"\.so(?:\.\d+(?:\.\d+)*)?$", RegexOptions.IgnoreCase),
            var rid when rid.StartsWith("osx-", StringComparison.OrdinalIgnoreCase) =>
                loadName.EndsWith(".dylib", StringComparison.OrdinalIgnoreCase),
            _ => true
        };

        if (valid) return;
        var expected = _runtimeIdentifier.StartsWith("win-", StringComparison.OrdinalIgnoreCase) ? ".dll" :
            _runtimeIdentifier.StartsWith("linux-", StringComparison.OrdinalIgnoreCase) ? ".so or versioned .so.N" :
            _runtimeIdentifier.StartsWith("osx-", StringComparison.OrdinalIgnoreCase) ? ".dylib" : "a native-library file";
        var message = $"Application-local native dependency '{declaredPath}' does not match target runtime '{_runtimeIdentifier}'. Expected {expected}.";
        throw TargetError(location, message, declaredPath, expected);
    }

    private CompilerException TargetError(SourceMap.Location location, string message, string symbol, string expected)
    {
        var diagnostic = new CompileDiagnostic
        {
            File = location.SourcePath,
            Line = location.Line,
            Position = 1,
            Description = message,
            DiagnosticCode = CompilerDiagnosticCodes.TargetApiUnavailable,
            Category = "target",
            SourceCode = location.SourceText,
            Properties =
            [
                new() { Name = "symbol", Value = symbol },
                new() { Name = "target", Value = _runtimeIdentifier },
                new() { Name = "allowedTargets", Value = expected }
            ]
        };
        return new CompilerException(message, CompilerDiagnosticCodes.TargetApiUnavailable, "target", [diagnostic]);
    }

    private static CompilerException Error(SourceMap.Location location, string message) =>
        new($"{location.SourcePath}({location.Line},1): {message}");

}
