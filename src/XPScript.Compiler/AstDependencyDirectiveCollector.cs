using XPScript.Compiler.Syntax;

namespace XPScript.Compiler;

internal sealed class AstDependencyDirectiveCollector
{
    internal sealed record ManagedReference(string DeclaredPath, string SourcePath, int SourceLine);
    internal sealed record NativeReference(string DeclaredPath, string RuntimeIdentifier, string SourcePath, int SourceLine);
    internal sealed record Result(IReadOnlyList<ManagedReference> Managed, IReadOnlyList<NativeReference> Native);

    private readonly string _runtimeIdentifier;

    public AstDependencyDirectiveCollector(string runtimeIdentifier)
    {
        _runtimeIdentifier = (runtimeIdentifier ?? "").Trim().ToLowerInvariant();
    }

    public Result Collect(CompilationUnitSyntax compilationUnit, string source, SourceMap? sourceMap = null, string sourceName = "input.xps")
    {
        var managed = new List<ManagedReference>();
        var native = new List<NativeReference>();

        foreach (var directive in compilationUnit.Declarations.OfType<SourceDirectiveDeclarationSyntax>())
        {
            var line = 1 + source.AsSpan(0, Math.Clamp(directive.Span.Start, 0, source.Length)).Count('\n');
            var location = sourceMap?.Resolve(line, sourceName)
                ?? new SourceMap.Location(sourceName, line, string.Empty);
            CollectDirective(directive, location, sourceName, managed, native);
        }

        return new Result(managed, native);
    }

    public Result Collect(IncludeSourcePreprocessor.SourcePackage package, string rootSourcePath)
    {
        var managed = new List<ManagedReference>();
        var native = new List<NativeReference>();
        foreach (var file in package.Files)
        {
            foreach (var directive in file.Directives)
            {
                var line = 1 + file.Source.AsSpan(0, Math.Clamp(directive.Span.Start, 0, file.Source.Length)).Count('\n');
                var sourceLine = file.Source.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n')
                    .Split('\n').ElementAtOrDefault(line - 1) ?? string.Empty;
                var location = new SourceMap.Location(file.Path, line, sourceLine, file.IncludeTrace);
                CollectDirective(directive, location, rootSourcePath, managed, native);
            }
        }

        return new Result(managed, native);
    }

    private void CollectDirective(SourceDirectiveDeclarationSyntax directive, SourceMap.Location location, string rootSourcePath,
        List<ManagedReference> managed, List<NativeReference> native)
    {
        if (directive.DirectiveKind is not (SourceDirectiveKind.Reference or SourceDirectiveKind.ReferenceNative))
            return;
        var args = directive.Arguments;

        if (directive.DirectiveKind == SourceDirectiveKind.Reference)
        {
            if (args.Count != 1 || args[0].Kind != SyntaxKind.StringToken)
                throw Error(location, "Invalid managed reference directive.");
            var path = args.FirstOrDefault()?.Value as string ?? string.Empty;
            if (path.Length == 0) throw Error(location, "Managed Reference requires a .NET assembly path.");
            if (!path.EndsWith(".dll", StringComparison.OrdinalIgnoreCase))
                throw Error(location, "Managed Reference must point to a .dll file.");
            var projectPath = NormalizeProjectPath(path, location.SourcePath, rootSourcePath);
            if (!managed.Any(x => x.DeclaredPath.Equals(projectPath, StringComparison.OrdinalIgnoreCase)))
                managed.Add(new ManagedReference(projectPath, location.SourcePath, location.Line));
            return;
        }

        var nativePath = args.FirstOrDefault()?.Value as string ?? string.Empty;
        var runtimeToken = args.Skip(1).FirstOrDefault();
        var rid = args.Skip(2).FirstOrDefault()?.Value as string ?? string.Empty;
        if (args.Count != 3 || args[0].Kind != SyntaxKind.StringToken || args[2].Kind != SyntaxKind.StringToken)
            throw Error(location, "Invalid managed reference directive.");
        if (nativePath.Length == 0) throw Error(location, "ReferenceNative requires a native dependency path.");
        if (runtimeToken?.Text.Equals("Runtime", StringComparison.OrdinalIgnoreCase) != true || rid.Length == 0)
            throw Error(location, "Invalid managed reference directive.");
        if (!CompilerDriver.SupportedRuntimes.Contains(rid, StringComparer.OrdinalIgnoreCase))
            throw Error(location, "ReferenceNative uses an unsupported runtime identifier.");
        var nativeProjectPath = NormalizeProjectPath(nativePath, location.SourcePath, rootSourcePath);
        if (rid.Equals(_runtimeIdentifier, StringComparison.OrdinalIgnoreCase) &&
            !native.Any(x => x.DeclaredPath.Equals(nativeProjectPath, StringComparison.OrdinalIgnoreCase)))
            native.Add(new NativeReference(nativeProjectPath, rid.ToLowerInvariant(), location.SourcePath, location.Line));
    }

    private static string NormalizeProjectPath(string declaredPath, string declaringSourcePath, string rootSourcePath)
    {
        var portable = declaredPath.Replace('/', Path.DirectorySeparatorChar).Replace('\\', Path.DirectorySeparatorChar);
        if (Path.IsPathRooted(portable)) return declaredPath;

        var declaringDirectory = Path.GetFullPath(Path.GetDirectoryName(Path.GetFullPath(declaringSourcePath)) ?? Environment.CurrentDirectory);
        var rootDirectory = Path.GetFullPath(Path.GetDirectoryName(Path.GetFullPath(rootSourcePath)) ?? Environment.CurrentDirectory);
        var resolved = Path.GetFullPath(Path.Combine(declaringDirectory, portable));
        return Path.GetRelativePath(rootDirectory, resolved);
    }

    private static CompilerException Error(SourceMap.Location location, string message) =>
        new($"{location.SourcePath}({location.Line},1): {message}");

}
