using XPScript.Compiler.Syntax;

namespace XPScript.Compiler;

internal sealed class IncludeSourcePreprocessor
{
    internal sealed record ParsedSourceFile(string Path, string Source, CompilationUnitSyntax? Syntax,
        IReadOnlyList<SourceDirectiveDeclarationSyntax> Directives,
        IReadOnlyList<SourceMap.IncludeFrame> IncludeTrace,
        IReadOnlyList<SyntaxDiagnostic>? Diagnostics = null)
    {
        public IReadOnlyList<NativeDeclareDeclarationSyntax> NativeDeclarations =>
            Syntax?.Declarations.OfType<NativeDeclareDeclarationSyntax>().ToArray() ?? [];
    }
    internal sealed record CompatibilityLine(string Text, SourceMap.Location Location);
    internal sealed record SourcePackage(IReadOnlyList<ParsedSourceFile> Files, IReadOnlyList<string> Dependencies)
    {
        public IReadOnlyList<CompilationUnitTopLevelStatement> OrderedTopLevelStatements { get; init; } = [];
        public IEnumerable<SourceDirectiveDeclarationSyntax> Directives =>
            Files.SelectMany(file => file.Directives);

        public int OptionBase => Files.SelectMany(file => file.Syntax?.Declarations.OfType<OptionBaseDeclarationSyntax>() ?? [])
            .Select(declaration => declaration.Value)
            .FirstOrDefault();

        public IEnumerable<NativeDeclareDeclarationSyntax> NativeDeclarations =>
            Files.SelectMany(file => file.NativeDeclarations);

        public CompilationUnitSyntax ToCompilationUnit() => ToCompilationUnit(Files, OrderedTopLevelStatements);

        public static CompilationUnitSyntax ToCompilationUnit(IEnumerable<ParsedSourceFile> sourceFiles,
            IReadOnlyList<CompilationUnitTopLevelStatement>? orderedStatements = null)
        {
            var physicalFiles = sourceFiles.Where(file => file.Syntax is not null).ToArray();
            var fragments = physicalFiles.Select(file => file.Syntax!).ToArray();
            var declarations = fragments
                .SelectMany(fragment => fragment.Declarations)
                .Where(declaration => declaration is not SourceDirectiveDeclarationSyntax directive ||
                    directive.DirectiveKind is not (SourceDirectiveKind.Include or SourceDirectiveKind.Use))
                .ToArray();
            var topLevelStatements = fragments.SelectMany(fragment => fragment.TopLevelStatements).ToArray();
            var sourceFragments = physicalFiles.Select(file => new CompilationUnitSourceFragment(
                file.Path,
                file.Source,
                file.Syntax!,
                file.IncludeTrace.Select(frame => frame.SourcePath + "(" + frame.Line.ToString(System.Globalization.CultureInfo.InvariantCulture) + ")")
                    .ToArray())).ToArray();
            var orderedTopLevelStatements = orderedStatements ?? [];
            return new CompilationUnitSyntax(declarations, topLevelStatements, fragments, sourceFragments, orderedTopLevelStatements);
        }
    }
    internal sealed record Result(IReadOnlyList<CompatibilityLine> CompatibilityLines, IReadOnlyList<string> Dependencies, SourcePackage Package)
    {
        public SourceMap Map { get; } = new(CompatibilityLines.Select(line => line.Location).ToArray());

        /// <summary>
        /// Temporary compatibility adapter for compiler phases that still require
        /// one source buffer. New analysis should consume <see cref="Package"/>
        /// and its physical syntax fragments directly.
        /// </summary>
        public string ToExpandedCompatibilitySource()
        {
            return string.Join(Environment.NewLine, CompatibilityLines.Select(line => line.Text));
        }
    }
    private sealed record IncludeStackEntry(string Path, string Key);

    public Result Transform(string rootSource, string rootSourcePath)
    {
        if (string.IsNullOrWhiteSpace(rootSourcePath))
            throw new CompilerException("Include processing requires a source file path.");

        var prepared = ExpandedSourceContext.Current;
        if (prepared is not null && prepared.Matches(rootSource, rootSourcePath))
        {
            var preparedPath = Path.GetFullPath(rootSourcePath);
            var parser = new DeclarationParser(rootSource);
            var syntax = parser.ParseCompilationUnit();
            var preparedDirectives = syntax.Declarations.OfType<SourceDirectiveDeclarationSyntax>().ToArray();
            var preparedTopLevelStatements = syntax.TopLevelStatements.Select(statement =>
                new CompilationUnitTopLevelStatement(preparedPath, rootSource, statement, [])).ToArray();
            var preparedPackage = new SourcePackage([new ParsedSourceFile(preparedPath, rootSource, syntax, preparedDirectives, [], parser.Diagnostics)], [preparedPath])
            {
                OrderedTopLevelStatements = preparedTopLevelStatements
            };
            var preparedLines = NormalizeLines(rootSource);
            var preparedCompatibilityLines = preparedLines.Select((line, index) => new CompatibilityLine(line,
                prepared.Map.Resolve(index + 1, preparedPath))).ToArray();
            return new Result(preparedCompatibilityLines, [preparedPath], preparedPackage);
        }

        var rootPath = Path.GetFullPath(rootSourcePath);
        IncludeSecurityContext.Current?.EnsureAllowed(rootPath, rootPath);

        var pathIdentity = new FileSystemPathIdentity();
        var included = new HashSet<string>(StringComparer.Ordinal);
        var dependencies = new List<string>();
        var stack = new List<IncludeStackEntry>();
        var compatibilityLines = new List<CompatibilityLine>();
        var parsedFiles = new List<ParsedSourceFile>();
        var orderedTopLevelStatements = new List<CompilationUnitTopLevelStatement>();
        Expand(rootPath, rootSource, pathIdentity, included, dependencies, stack, compatibilityLines, [], parsedFiles,
            orderedTopLevelStatements, 0);

        var optionBase = parsedFiles.SelectMany(file => file.Syntax?.Declarations.OfType<OptionBaseDeclarationSyntax>() ?? [])
            .Select(declaration => declaration.Value)
            .FirstOrDefault();
        if (optionBase != 0)
        {
            for (var index = 0; index < parsedFiles.Count; index++)
            {
                var file = parsedFiles[index];
                var parser = new DeclarationParser(file.Source, optionBase: optionBase);
                var syntax = parser.ParseCompilationUnit();
                parsedFiles[index] = file with
                {
                    Syntax = syntax,
                    Directives = syntax.Declarations.OfType<SourceDirectiveDeclarationSyntax>().ToArray(),
                    Diagnostics = parser.Diagnostics
                };
            }
        }
        var package = new SourcePackage(parsedFiles, dependencies.ToArray());
        package = package with { OrderedTopLevelStatements = orderedTopLevelStatements.ToArray() };
        var expanded = new Result(compatibilityLines, dependencies.ToArray(), package);
        return expanded;
    }

    private void Expand(
        string sourcePath,
        string source,
        FileSystemPathIdentity pathIdentity,
        HashSet<string> included,
        List<string> dependencies,
        List<IncludeStackEntry> stack,
        List<CompatibilityLine> compatibilityLines,
        IReadOnlyList<SourceMap.IncludeFrame> includeTrace,
        List<ParsedSourceFile> parsedFiles,
        List<CompilationUnitTopLevelStatement> orderedTopLevelStatements,
        int inheritedOptionBase)
    {
        sourcePath = Path.GetFullPath(sourcePath);
        var sourceKey = pathIdentity.ComparisonKey(sourcePath);

        var cycleIndex = stack.FindIndex(entry => string.Equals(entry.Key, sourceKey, StringComparison.Ordinal));
        if (cycleIndex >= 0)
        {
            var cycle = stack.Skip(cycleIndex).Select(entry => entry.Path).Concat([sourcePath]).Select(Path.GetFileName);
            throw new CompilerException("Include cycle detected: " + string.Join(" -> ", cycle));
        }

        if (!included.Add(sourceKey)) return;
        dependencies.Add(sourcePath);

        stack.Add(new IncludeStackEntry(sourcePath, sourceKey));
        try
        {
            var parsedFile = ParseSourceFile(sourcePath, source, includeTrace, inheritedOptionBase);
            parsedFiles.Add(parsedFile);
            var optionBase = inheritedOptionBase != 0 ? inheritedOptionBase :
                parsedFile.Syntax?.Declarations.OfType<OptionBaseDeclarationSyntax>().FirstOrDefault()?.Value ?? 0;
            var lines = NormalizeLines(source);
            var sourceDirectory = Path.GetDirectoryName(sourcePath)
                ?? throw new CompilerException("Unable to resolve Include base directory for " + Path.GetFileName(sourcePath) + ".");
            var parsedDirectives = parsedFile.Directives;
            var directivesByLine = parsedDirectives.ToDictionary(directive => SourceTextMap.GetPosition(source, directive.Span.Start).Line);

            for (var i = 0; i < lines.Length; i++)
            {
                var raw = lines[i];
                directivesByLine.TryGetValue(i + 1, out var directive);
                if (directive?.DirectiveKind == SourceDirectiveKind.Platform)
                {
                    AddCompatibilityLine(compatibilityLines, string.Empty, sourcePath, i + 1, includeTrace);
                    continue;
                }
                if (directive?.DirectiveKind == SourceDirectiveKind.Compile)
                    throw IncludeError(sourcePath, i + 1, "[Compile:folder] is not supported. Use Include \"file.xps\" to combine source files.");
                if (directive?.DirectiveKind is not (SourceDirectiveKind.Include or SourceDirectiveKind.Use))
                {
                    AddCompatibilityLine(compatibilityLines, raw, sourcePath, i + 1, includeTrace);
                    foreach (var statement in parsedFile.Syntax?.TopLevelStatements.Where(statement =>
                                 SourceTextMap.GetPosition(source, statement.Span.Start).Line == i + 1) ?? [])
                        orderedTopLevelStatements.Add(new CompilationUnitTopLevelStatement(sourcePath, source, statement,
                            includeTrace.Select(frame => frame.SourcePath + "(" + frame.Line.ToString(System.Globalization.CultureInfo.InvariantCulture) + ")").ToArray()));
                    continue;
                }

                if (!directive.IsValid)
                    throw IncludeError(sourcePath, i + 1, directive.DirectiveKind == SourceDirectiveKind.Include
                        ? "Invalid Include directive. Expected Include \"file.xps\"."
                        : "Invalid Use directive. Expected Use \"file\".");
                var isUse = directive.DirectiveKind == SourceDirectiveKind.Use;
                var declaredPath = directive.PathOperand ?? string.Empty;
                declaredPath = declaredPath.Trim();
                if (declaredPath.Length == 0)
                    throw IncludeError(sourcePath, i + 1, isUse ? "Use requires a source name." : "Include requires an .xps source path.");
                if (isUse)
                {
                    if (Path.IsPathRooted(declaredPath) || declaredPath.Contains(':', StringComparison.Ordinal))
                        throw IncludeError(sourcePath, i + 1, "Use paths must be relative to the containing file.");
                    if (Path.GetExtension(declaredPath).Length > 0)
                        throw IncludeError(sourcePath, i + 1, "Use names must omit the .xps extension: " + SafePath(declaredPath));
                    var segments = declaredPath.Split(['/', '\\'], StringSplitOptions.RemoveEmptyEntries);
                    if (segments.Any(segment => segment is "." or ".."))
                        throw IncludeError(sourcePath, i + 1, "Use paths may only target the containing directory or a subdirectory.");
                    declaredPath += ".xps";
                }
                else if (!Path.GetExtension(declaredPath).Equals(".xps", StringComparison.OrdinalIgnoreCase))
                    throw IncludeError(sourcePath, i + 1, "Include source files must use the .xps extension: " + SafePath(declaredPath));

                string includePath;
                try { includePath = Path.GetFullPath(declaredPath, sourceDirectory); }
                catch { throw IncludeError(sourcePath, i + 1, "Invalid Include path: " + SafePath(declaredPath)); }

                try
                {
                    IncludeSecurityContext.Current?.EnsureAllowed(includePath, declaredPath);
                }
                catch (CompilerException ex)
                {
                    throw IncludeError(sourcePath, i + 1, ex.Message);
                }

                var includeKey = pathIdentity.ComparisonKey(includePath);
                var nestedCycleIndex = stack.FindIndex(entry => string.Equals(entry.Key, includeKey, StringComparison.Ordinal));
                if (nestedCycleIndex >= 0)
                {
                    var cycle = stack.Skip(nestedCycleIndex).Select(entry => entry.Path).Concat([includePath]).Select(Path.GetFileName);
                    throw IncludeError(sourcePath, i + 1, "Include cycle detected: " + string.Join(" -> ", cycle));
                }

                if (included.Contains(includeKey))
                {
                    AddCompatibilityLine(compatibilityLines, string.Empty, sourcePath, i + 1, includeTrace);
                    continue;
                }

                if (!File.Exists(includePath))
                        throw IncludeError(sourcePath, i + 1, (isUse ? "Used" : "Included") + " source file was not found: " + SafePath(declaredPath));

                string includeSource;
                try { includeSource = XPScriptSourceText.ReadFile(includePath); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    throw IncludeError(sourcePath, i + 1, "Unable to read included source file: " + SafePath(declaredPath));
                }

                var nestedTrace = includeTrace.Concat([new SourceMap.IncludeFrame(sourcePath, i + 1, includePath)]).ToArray();
                Expand(includePath, includeSource, pathIdentity, included, dependencies, stack, compatibilityLines, nestedTrace,
                    parsedFiles, orderedTopLevelStatements, optionBase);
            }
        }
        finally
        {
            stack.RemoveAt(stack.Count - 1);
        }
    }

    private static ParsedSourceFile ParseSourceFile(string sourcePath, string source,
        IReadOnlyList<SourceMap.IncludeFrame> includeTrace, int optionBase)
    {
        var parser = new DeclarationParser(source, optionBase: optionBase);
        var syntax = parser.ParseCompilationUnit();
        var directives = syntax.Declarations.OfType<SourceDirectiveDeclarationSyntax>().ToArray();
        var firstDirectiveDiagnostic = parser.Diagnostics.FirstOrDefault(diagnostic =>
            directives.Any(directive => directive.Span.Start <= diagnostic.Span.Start && directive.Span.End >= diagnostic.Span.End));
        if (firstDirectiveDiagnostic is not null)
            throw IncludeError(sourcePath, SourceTextMap.GetPosition(source, firstDirectiveDiagnostic.Span.Start).Line, firstDirectiveDiagnostic.Message);

        return new ParsedSourceFile(sourcePath, source, syntax, directives, includeTrace, parser.Diagnostics);
    }

    private static void AddCompatibilityLine(
        List<CompatibilityLine> compatibilityLines,
        string text,
        string path,
        int line,
        IReadOnlyList<SourceMap.IncludeFrame> includeTrace) =>
        compatibilityLines.Add(new CompatibilityLine(text, new SourceMap.Location(path, line, text, includeTrace)));

    private static string[] NormalizeLines(string source) =>
        source.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n').Split('\n');

    private static CompilerException IncludeError(string sourcePath, int line, string message) =>
        new($"{Path.GetFileName(sourcePath)}({line},1): {message}");

    private static string SafePath(string path)
    {
        try { return Path.GetFileName(path); }
        catch { return "<invalid-path>"; }
    }
}
