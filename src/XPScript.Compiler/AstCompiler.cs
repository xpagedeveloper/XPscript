using System.Text;
using System.Collections;
using System.Text.RegularExpressions;
using XPScript.Compiler.Binding;
using XPScript.Compiler.Emission;
using XPScript.Compiler.Syntax;

namespace XPScript.Compiler;

/// <summary>Compiler entry point for XPscript parsing, binding and AST-based code generation.</summary>
public static class AstCompiler
{
    private sealed record NativeDeclareBinding(NativeDeclareDeclarationSyntax Syntax, string Library, string Alias,
        IReadOnlyDictionary<char, string> DefaultTypes)
    {
        public string Kind => Syntax.ProcedureKind.Text;
        public string Name => Syntax.Identifier.Text;
        public string ReturnType => Syntax.ProcedureKind.Kind == SyntaxKind.SubKeyword ? "Void" :
            Syntax.ReturnType?.Text ?? DefTypeMap.Resolve(DefaultTypes, Syntax.Identifier.Text);
        public string ParameterType(NativeDeclareParameterSyntax parameter) =>
            parameter.TypeIdentifier?.Text ?? DefTypeMap.Resolve(DefaultTypes, parameter.Identifier.Text);
        public bool Unicode => Syntax.IsUnicode;
        public IReadOnlyList<NativeDeclareParameterSyntax> Parameters => Syntax.Parameters;
    }

    internal static async Task<IReadOnlyList<NativeDependencyPackager.Dependency>> GetNativeDependenciesAsync(
        string sourcePath, string runtimeIdentifier, CancellationToken cancellationToken = default)
    {
        var source = XPScriptSourceText.ReadFile(sourcePath);
        var expanded = new IncludeSourcePreprocessor().Transform(source, sourcePath);
        return new NativeDependencyPackager(runtimeIdentifier).Collect(expanded.Package, sourcePath);
    }

    public static string EnsureUiComponentHierarchy(string generated)
    {
        ArgumentNullException.ThrowIfNull(generated);
        return generated
            .Replace("internal sealed partial class XPScriptUIForm\r\n{", "internal sealed partial class XPScriptUIForm : XPScriptUIComponent\r\n{", StringComparison.Ordinal)
            .Replace("internal sealed class XPScriptUIForm\r\n{", "internal sealed class XPScriptUIForm : XPScriptUIComponent\r\n{", StringComparison.Ordinal)
            .Replace("internal sealed class XPScriptUIGrid\r\n{", "internal sealed class XPScriptUIGrid : XPScriptUIComponent\r\n{", StringComparison.Ordinal)
            .Replace("internal sealed class XPScriptUITab\r\n{", "internal sealed class XPScriptUITab : XPScriptUIComponent\r\n{", StringComparison.Ordinal)
            .Replace("internal sealed class XPScriptUIButton\r\n{", "internal sealed class XPScriptUIButton : XPScriptUIComponent\r\n{", StringComparison.Ordinal)
            .Replace("internal sealed partial class XPScriptUIForm\n{", "internal sealed partial class XPScriptUIForm : XPScriptUIComponent\n{", StringComparison.Ordinal)
            .Replace("internal sealed class XPScriptUIForm\n{", "internal sealed class XPScriptUIForm : XPScriptUIComponent\n{", StringComparison.Ordinal)
            .Replace("internal sealed class XPScriptUIGrid\n{", "internal sealed class XPScriptUIGrid : XPScriptUIComponent\n{", StringComparison.Ordinal)
            .Replace("internal sealed class XPScriptUITab\n{", "internal sealed class XPScriptUITab : XPScriptUIComponent\n{", StringComparison.Ordinal)
            .Replace("internal sealed class XPScriptUIButton\n{", "internal sealed class XPScriptUIButton : XPScriptUIComponent\n{", StringComparison.Ordinal);
    }

    public static string EnsureAttachmentRuntime(string generated, bool includeNativeDatabaseProviders = true)
    {
        ArgumentNullException.ThrowIfNull(generated);
        var usesAttachmentApi = generated.Contains("XPScriptDatabaseAttachmentApi.", StringComparison.Ordinal);
        if (!usesAttachmentApi && !generated.Contains("XPScriptAttachmentCollectionV3", StringComparison.Ordinal))
            return generated;
        if (generated.Contains("internal static class XPScriptDatabaseAttachmentApi", StringComparison.Ordinal))
            return generated;
        if (generated.Contains("internal sealed class XPScriptAttachmentCollectionV3", StringComparison.Ordinal))
            return generated + Environment.NewLine + DatabaseAttachmentRuntimeV3Source.ApiCode;
        var runtime = generated;
        if (!generated.Contains("XPScriptHttpDbSupabase", StringComparison.Ordinal))
            runtime += Environment.NewLine + HttpCoreRuntimeSource.Code + NativeHttpRuntimeSource.Code + HttpJsonRuntimeSource.Code + HttpDbRuntimeSource.Code +
                (generated.Contains("XPScriptTlsValidationState", StringComparison.Ordinal) ? string.Empty : AstTlsRuntimeCode());
        if (!runtime.Contains("class XPScriptHttpDatabaseDataSourceExtensions", StringComparison.Ordinal))
            runtime += Environment.NewLine + DatabaseUiDataSourceRuntimeSource.BuildHttpDatabaseExtensions();
        if (includeNativeDatabaseProviders && !runtime.Contains("class XPScriptDatabaseDataSourceRuntime", StringComparison.Ordinal))
            runtime += Environment.NewLine + DatabaseUiDataSourceRuntimeSource.Build(true, true, false);
        if (includeNativeDatabaseProviders && !runtime.Contains("class XPScriptDbSqlite", StringComparison.Ordinal))
            runtime += Environment.NewLine + SqliteDbRuntimeSource.Code;
        if (includeNativeDatabaseProviders && !runtime.Contains("class XPScriptDbMsSql", StringComparison.Ordinal))
            runtime += Environment.NewLine + MsSqlDbRuntimeSource.Code;
        if (!runtime.Contains("class XPScriptCaseInsensitiveDynamicObject", StringComparison.Ordinal))
            runtime += Environment.NewLine + CaseInsensitiveDynamicObjectRuntimeSource.Code;
        return runtime + Environment.NewLine + DatabaseAttachmentRuntimeV2Source.Build(
            generated.Contains("XPScriptDbSqlite", StringComparison.Ordinal),
            generated.Contains("XPScriptDbMsSql", StringComparison.Ordinal)) +
            Environment.NewLine + DatabaseAttachmentRuntimeV3Source.Code;
    }

    public static Task<string> CompileAsync(string sourcePath, string outputDirectory, CancellationToken cancellationToken = default)
        => CompileAsync(sourcePath, outputDirectory, null, cancellationToken: cancellationToken);

    /// <summary>Emits validated C# through AST for hosts that own backend packaging.</summary>
    public static Task<string> GenerateSourceAsync(string sourcePath, string outputDirectory,
        string? runtimeIdentifier = null, CancellationToken cancellationToken = default, bool allowDynamicMembers = true)
        => GenerateSourceWithMappedDiagnosticsAsync(sourcePath, outputDirectory, runtimeIdentifier, cancellationToken,
            () => CompileAsync(sourcePath, outputDirectory, runtimeIdentifier, null,
                ApplicationSecurityMode.Off, false, null, false, cancellationToken,
                emitSourceOnly: true, allowDynamicMembers: allowDynamicMembers));

    /// <summary>Generates AST source for a platform destination without building the platform project.</summary>
    public static Task<string> GenerateSourceForDestinationAsync(string sourcePath, string outputDirectory,
        string destination, CancellationToken cancellationToken = default, bool allowDynamicMembers = true)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(destination);
        return GenerateSourceWithMappedDiagnosticsAsync(sourcePath, outputDirectory, null, cancellationToken,
            () => CompileAsync(sourcePath, outputDirectory, null, null,
                ApplicationSecurityMode.Off, false, null, false, cancellationToken,
                destination: destination, emitSourceOnly: true, allowDynamicMembers: allowDynamicMembers));
    }

    public static Task<string> GenerateRestrictedSourceAsync(string source, string sourcePath,
        string outputDirectory, string runtimeIdentifier, IReadOnlyList<string> sourceRoots,
        CancellationToken cancellationToken = default)
        => CompileAsync(sourcePath, outputDirectory, runtimeIdentifier, null,
            ApplicationSecurityMode.Off, true, sourceRoots, false, cancellationToken,
            emitSourceOnly: true, sourceOverride: source);

    /// <summary>
    /// Compiles through the AST pipeline after applying an optional transform to
    /// the generated C# source. This is used by hosts that need to add a host
    /// surface (for example web request/response objects) while keeping parsing,
    /// binding and emission in the AST compiler.
    /// </summary>
    public static Task<string> CompileWithGeneratedSourceTransformAsync(
        string sourcePath,
        string outputDirectory,
        string? runtimeIdentifier,
        Func<string, string>? generatedSourceTransform,
        CancellationToken cancellationToken = default)
        => GenerateSourceWithMappedDiagnosticsAsync(sourcePath, outputDirectory, runtimeIdentifier, cancellationToken,
            () => CompileAsync(sourcePath, outputDirectory, runtimeIdentifier, generatedSourceTransform,
                ApplicationSecurityMode.Off, false, null, false, cancellationToken));

    private static async Task<string> GenerateSourceWithMappedDiagnosticsAsync(string sourcePath, string outputDirectory,
        string? runtimeIdentifier, CancellationToken cancellationToken, Func<Task<string>> generate)
    {
        try { return await generate().ConfigureAwait(false); }
        catch (CompilerException ex)
        {
            throw await RemapIncludeDiagnosticsAsync(ex, sourcePath, cancellationToken).ConfigureAwait(false);
        }
    }

    public static async Task<string> CompileAsync(string sourcePath, string outputDirectory, string? runtimeIdentifier,
        ApplicationSecurityMode securityMode = ApplicationSecurityMode.Off, bool restricted = false,
        IReadOnlyList<string>? sourceRoots = null,
        bool embedAssets = false,
        CancellationToken cancellationToken = default,
        string? destination = null)
    {
        try
        {
            return await CompileAsync(sourcePath, outputDirectory, runtimeIdentifier, null, securityMode, restricted,
                sourceRoots, embedAssets, cancellationToken, destination: destination).ConfigureAwait(false);
        }
        catch (CompilerException ex)
        {
            throw await RemapIncludeDiagnosticsAsync(ex, sourcePath, cancellationToken).ConfigureAwait(false);
        }
    }

    private static async Task<CompilerException> RemapIncludeDiagnosticsAsync(
        CompilerException exception, string sourcePath, CancellationToken cancellationToken)
    {
        // The AST binder reports expanded-source coordinates. Recover physical
        // Include locations for every public AST entry point, including source
        // generation used by CLI validation and MCP.
        var rootSource = XPScriptSourceText.ReadFile(sourcePath);
        var includeResult = new IncludeSourcePreprocessor().Transform(rootSource, sourcePath);
        var remapped = SourceMapDiagnostics.Remap(exception.Message, sourcePath, includeResult.Map);
        var mappedDiagnostics = exception.GeneratedDiagnostics.Select(diagnostic =>
        {
            var rootFileName = Path.GetFileName(sourcePath);
            if (!string.IsNullOrWhiteSpace(diagnostic.File) &&
                !diagnostic.File.Equals(rootFileName, StringComparison.OrdinalIgnoreCase))
            {
                var physicalLocation = Enumerable.Range(1, includeResult.Map.Count)
                    .Select(line => includeResult.Map.Resolve(line, sourcePath))
                    .FirstOrDefault(location => Path.GetFileName(location.SourcePath).Equals(diagnostic.File, StringComparison.OrdinalIgnoreCase) &&
                        location.Line == diagnostic.Line);
                if (physicalLocation is not null)
                {
                    diagnostic.SourceCode = CompilerDiagnosticRedaction.MaskStringLiterals(physicalLocation.SourceText).TrimEnd();
                    diagnostic.MarkedCode = diagnostic.SourceCode + Environment.NewLine +
                        new string(' ', Math.Max(0, diagnostic.Position - 1)) + "^";
                    diagnostic.IncludeTrace = physicalLocation.IncludeTrace is { Count: > 0 } physicalIncludeTrace
                        ? physicalIncludeTrace.Select(frame => new CompileIncludeFrame
                        {
                            File = Path.GetFileName(frame.SourcePath),
                            Line = frame.Line,
                            IncludedFile = Path.GetFileName(frame.IncludedPath)
                        }).ToList()
                        : null;
                    return diagnostic;
                }
            }
            if (diagnostic.Line <= 0 || diagnostic.Line > includeResult.Map.Count) return diagnostic;
            var location = includeResult.Map.Resolve(diagnostic.Line, sourcePath);
            var sourceLine = CompilerDiagnosticRedaction.MaskStringLiterals(location.SourceText).TrimEnd();
            var diagnosticLine = diagnostic.SourceCode?.TrimEnd();
            var sourceLineMatches = !string.IsNullOrWhiteSpace(diagnosticLine) &&
                string.Equals(sourceLine, diagnosticLine, StringComparison.Ordinal);
            if (!sourceLineMatches && !string.IsNullOrWhiteSpace(diagnosticLine))
            {
                var matchingSourceLines = Enumerable.Range(1, includeResult.Map.Count)
                    .Select(line => includeResult.Map.Resolve(line, sourcePath))
                    .Where(candidate => string.Equals(
                        CompilerDiagnosticRedaction.MaskStringLiterals(candidate.SourceText).TrimEnd(),
                        diagnosticLine,
                        StringComparison.Ordinal))
                    .ToArray();
                if (matchingSourceLines.Length == 1)
                    location = matchingSourceLines[0];
            }
            diagnostic.File = Path.GetFileName(location.SourcePath);
            diagnostic.Line = location.Line;
            if (diagnostic.EndLine > 0)
            {
                var endLocation = includeResult.Map.Resolve(diagnostic.EndLine, sourcePath);
                diagnostic.EndLine = string.Equals(endLocation.SourcePath, location.SourcePath,
                    OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal)
                    ? endLocation.Line
                    : location.Line;
            }
            diagnostic.SourceCode = sourceLine;
            diagnostic.MarkedCode = sourceLine + Environment.NewLine +
                new string(' ', Math.Max(0, diagnostic.Position - 1)) + "^";
            diagnostic.IncludeTrace = location.IncludeTrace is { Count: > 0 } includeTrace
                ? includeTrace.Select(frame => new CompileIncludeFrame
            {
                File = Path.GetFileName(frame.SourcePath),
                Line = frame.Line,
                IncludedFile = Path.GetFileName(frame.IncludedPath)
            }).ToList()
                : null;
            return diagnostic;
        }).ToArray();
        if (string.Equals(remapped, exception.Message, StringComparison.Ordinal) && mappedDiagnostics.SequenceEqual(exception.GeneratedDiagnostics))
            return exception;
        return new CompilerException(remapped, exception.DiagnosticCode, exception.Category, mappedDiagnostics);
    }

    private static async Task<string> CompileAsync(string sourcePath, string outputDirectory, string? runtimeIdentifier,
        Func<string, string>? generatedSourceTransform,
        ApplicationSecurityMode securityMode, bool restricted,
        IReadOnlyList<string>? sourceRoots,
        bool embedAssets, CancellationToken cancellationToken, string? destination = null, bool emitSourceOnly = false, string? sourceOverride = null,
        bool allowDynamicMembers = true)
    {
        var phaseTiming = new AstPhaseTiming();
        using var securityScope = ApplicationSecurityModeContext.Push(securityMode);
        using var includeScope = restricted
            ? IncludeSecurityContext.Push(sourceRoots is { Count: > 0 } ? sourceRoots : [Path.GetDirectoryName(sourcePath) ?? Environment.CurrentDirectory])
            : null;
        var source = sourceOverride ?? XPScriptSourceText.ReadFile(sourcePath);
        // Expand Include directives before AST feature detection and parsing so the
        // AST compiler has the same multi-file source contract as the legacy path.
        var includeResult = new IncludeSourcePreprocessor().Transform(source, sourcePath);
        source = includeResult.ToExpandedCompatibilitySource();
        var sourcePackageSyntax = includeResult.Package.ToCompilationUnit();
        if (DanglingLineContinuationValidator.Find(source) is { } continuationDiagnostic)
            throw SyntaxDiagnosticException(continuationDiagnostic, sourcePath, source, source);
        foreach (var fragment in includeResult.Package.Files)
            if (fragment.Diagnostics?.FirstOrDefault() is { } fragmentDiagnostic)
                throw SyntaxDiagnosticException(fragmentDiagnostic, fragment.Path, fragment.Source);
        var optionBase = includeResult.Package.OptionBase;
        var expandedSourceMap = includeResult.Map;
        phaseTiming.Mark("preprocessing");
        IReadOnlyDictionary<string, IReadOnlyDictionary<string, TypeArrayFieldMetadata>> typeArrayFields =
            new Dictionary<string, IReadOnlyDictionary<string, TypeArrayFieldMetadata>>(StringComparer.OrdinalIgnoreCase);
        IReadOnlySet<string> userDefinedValueTypes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var declarationParser = new DeclarationParser(source, optionBase: optionBase);
        var parsedDeclarations = declarationParser.ParseCompilationUnit();
        var usesArchive = AstRuntimeFeatureSupport.HasTypeReferenceIncludingTopLevel(sourcePackageSyntax, "Archive", "ArchiveEntry");
        if (usesArchive)
            new ArchiveCapabilityValidator().ValidateParsed(parsedDeclarations, source, sourcePath);
        new ReservedIdentifierPreprocessor().Validate(sourcePackageSyntax, source, sourcePath);
        NotesCompatibilityAnalyzer.Report(sourcePackageSyntax);
        var cachedArtifact = PersistentAstCompilationCache.TryGet(outputDirectory, sourcePath, source, includeResult,
            runtimeIdentifier, securityMode, restricted, sourceRoots, embedAssets, emitSourceOnly,
            generatedSourceTransform is not null);
        if (cachedArtifact is not null)
        {
            phaseTiming.Mark("persistent_cache");
            phaseTiming.Write(sourcePath);
            return cachedArtifact;
        }
        try
        {
            // Keep declaration-level overload diagnostics identical to the
            // legacy path before AST binding emits generated C#.
            new ClassOverloadValidator().Validate(source, sourcePath, sourcePackageSyntax);
        }
        catch (CompilerException ex)
        {
            var remapped = SourceMapDiagnostics.Remap(ex.Message, sourcePath, includeResult.Map);
            if (string.Equals(remapped, ex.Message, StringComparison.Ordinal)) throw;
            throw new CompilerException(remapped, ex.DiagnosticCode, ex.Category, ex.GeneratedDiagnostics);
        }
        var managedReferences = new AstDependencyDirectiveCollector(runtimeIdentifier ?? CompilerDriver.CurrentRuntimeIdentifier())
            .Collect(includeResult.Package, sourcePath);
        var jsonNameDiagnostic = declarationParser.Diagnostics.FirstOrDefault(diagnostic =>
            diagnostic.Message.Contains("[JsonName]", StringComparison.OrdinalIgnoreCase));
        if (jsonNameDiagnostic is not null)
            throw SyntaxDiagnosticException(jsonNameDiagnostic, sourcePath, source, source);
        // DefType is a compilation-wide semantic directive. Build the map from
        // the physical package syntax so declarations remain owned by their
        // source files instead of relying on the expanded compatibility parse.
        var defaultTypes = DefTypeMap.Build(sourcePackageSyntax.Declarations.OfType<DefTypeDeclarationSyntax>());
        var defTypeDiagnostic = declarationParser.Diagnostics.FirstOrDefault(diagnostic =>
            diagnostic.Message.StartsWith("Invalid Deftype range:", StringComparison.Ordinal));
        if (defTypeDiagnostic is not null)
            throw SyntaxDiagnosticException(defTypeDiagnostic, sourcePath, source, source);
        var nativeSyntaxFiles = includeResult.Package.Files.Where(file => file.Syntax is not null).ToArray();
        foreach (var file in nativeSyntaxFiles)
        {
            var nativeSyntaxDeclarationsInFile = file.NativeDeclarations;
            foreach (var diagnostic in file.Diagnostics ?? [])
                if (nativeSyntaxDeclarationsInFile.Any(nativeDeclaration =>
                        diagnostic.Span.Start < nativeDeclaration.Span.End && diagnostic.Span.End >= nativeDeclaration.Span.Start))
                    throw SyntaxDiagnosticException(diagnostic, file.Path, file.Source, file.Source);
        }
        var nativeSyntaxDeclarations = includeResult.Package.NativeDeclarations.ToArray();
        var nativeDeclarations = new List<NativeDeclareBinding>();
        var activeTarget = runtimeIdentifier ?? CompilerDriver.CurrentRuntimeIdentifier();
        foreach (var nativeDeclaration in nativeSyntaxDeclarations)
        {
            var sourceFile = nativeSyntaxFiles.First(file => file.NativeDeclarations.Contains(nativeDeclaration));
            foreach (var parameter in nativeDeclaration.Parameters)
                if (parameter.PassingMode?.Kind == SyntaxKind.ByRefKeyword)
                    throw MappedDiagnosticFromTransformed(parameter.Span, sourceFile.Path, sourceFile.Source, sourceFile.Source,
                        "Native Declare parameters must be passed ByVal because native ByRef/out marshalling is not supported.",
                        CompilerDiagnosticCodes.NativeByRefUnsupported, "interop");
            var selectedLibrary = NativeDeclareTargetSelection.Library(nativeDeclaration, activeTarget);
            if (string.IsNullOrWhiteSpace(selectedLibrary))
                throw MappedDiagnostic(nativeDeclaration.Library.Span, sourceFile.Path, sourceFile.Source,
                    "Declare requires a native library for the selected target runtime.",
                    CompilerDiagnosticCodes.TargetApiUnavailable, "target");
            nativeDeclarations.Add(new NativeDeclareBinding(nativeDeclaration, selectedLibrary,
                NativeDeclareTargetSelection.Alias(nativeDeclaration, activeTarget), defaultTypes));
        }
        var nativeDependencies = new NativeDependencyPackager(activeTarget)
            .Collect(includeResult.Package, sourcePath);
        AstSystemInventorySupport.WarnForWebExecution(includeResult.Package);
        var usesNetworkTools = AstNetworkToolsSupport.UsesNetworkTools(sourcePackageSyntax);
        var fullSource = source;
        var physicalSyntaxFiles = includeResult.Package.Files.Where(file => file.Syntax is not null).ToArray();
        foreach (var file in physicalSyntaxFiles)
        {
            var fileSyntax = file.Syntax!;
            if (AstRuntimeFeatureSupport.FindIdentifierIncludingTopLevel(
                    fileSyntax, "NotesSAXParser", "NotesSAXAttributeList", "NotesSAXException") is { } saxIdentifier)
                RejectUnsupported(file.Path, file.Source, saxIdentifier.Span,
                    "NotesSAXParser and its SAX support have been removed. Use XPXmlDocument and XPXmlNode instead.");
            if (runtimeIdentifier?.StartsWith("android-", StringComparison.OrdinalIgnoreCase) == true &&
                AstRuntimeFeatureSupport.FindIdentifierIncludingTopLevel(fileSyntax, "XPImage") is { } xpImageIdentifier)
            {
                RejectPlatformUnsupported(file.Path, file.Source, xpImageIdentifier.Span,
                    "XPImage is not supported on Android. Use a UIImage component with a file or URL source.");
            }
        }
        // Any Notes object can require the generated Notes runtime. In
        // particular, NotesMail is valid without an explicit NotesSession
        // variable, so gating runtime emission on NotesSession alone leaves
        // the binder with a type that the generated program cannot resolve.
        var usesNotesRuntime = AstRuntimeFeatureSupport.FindIdentifierIncludingTopLevel(sourcePackageSyntax,
            "NotesSession", "NotesMail", "NotesStream", "NotesAgent", "NotesDXLImporter", "NotesDXLExporter",
            "NotesDatabase", "NotesDatabaseAccess", "NotesView", "NotesNoteCollection", "NotesDateTime", "NotesName",
            "NotesDocument", "NotesDocumentCollection", "NotesItem", "NotesRichTextItem", "NotesRichTextNavigator",
            "NotesRichTextParagraphStyle", "NotesRichTextRange", "NotesRichTextSection", "NotesRichTextStyle",
            "NotesRichTextTab", "NotesRichTextTable", "NotesRichTextDocLink", "NotesMIMEEntity", "NotesMIMEHeader",
            "NotesEmbeddedObject", "NotesViewEntry", "NotesViewEntryCollection") is not null;
        if (usesNotesRuntime)
        {
            foreach (var file in physicalSyntaxFiles)
            {
                if (NotesCompatibilityAnalyzer.FindRemovedViewMethod(file.Syntax!) is { } removedMethod)
                    throw SyntaxDiagnosticException(removedMethod, file.Path, file.Source, file.Source);
                if (NotesCompatibilityAnalyzer.FindUnsupportedDocumentCollectionOperation(file.Syntax!) is { } removedCollectionOperation)
                    throw SyntaxDiagnosticException(removedCollectionOperation, file.Path, file.Source, file.Source);
            }
        }
        var runtimeSyntax = sourcePackageSyntax;
        var runtimeFeatures = RuntimeFeatures.Detect(runtimeSyntax);
        if (usesNetworkTools)
            runtimeFeatures = runtimeFeatures with { NetworkTools = true };
        var usesReferenceStringRuntime = AstRuntimeFeatureSupport.HasIdentifierIncludingTopLevel(runtimeSyntax,
            "Base64Decode", "Base64Encode", "InstrB", "IsList", "LSet", "LeftB", "MidB", "RSet", "RightB",
            "StrConv", "StrLeft", "StrLeftBack", "StrRight", "StrRightBack", "StrToken", "UChr", "Uni");
        var targetRestriction = runtimeFeatures.UnavailableFor(activeTarget).FirstOrDefault();
        if (!string.IsNullOrWhiteSpace(targetRestriction.Symbol))
            throw TargetUnavailable(targetRestriction.Symbol, activeTarget, targetRestriction.AllowedTargets, targetRestriction.Detail);
        // Report source-level target API restrictions before checking SDK workloads.
        // Invalid source should receive its actionable compiler diagnostic even when
        // the selected target's toolchain is not installed on this machine.
        if (runtimeIdentifier is not null)
            TargetPrerequisiteValidator.Validate(runtimeIdentifier.Trim().ToLowerInvariant());
        var usesAi = runtimeFeatures.Ai;
        var usesJsonSchemaRuntime = AstJsonValidationSupport.UsesRuntime(runtimeSyntax);
        var usesUIFormSchema = usesJsonSchemaRuntime || AstJsonValidationSupport.UsesUiFormSchema(runtimeSyntax);
        var httpRuntimeCode = AstHttpSupport.RuntimeCode(runtimeSyntax);
        foreach (var file in physicalSyntaxFiles)
        {
            if (AstObjectSupportRegistry.UsesUnsupportedObjectSyntax(file.Syntax!, out var definition, out var unsupportedIdentifier))
                RejectUnsupported(file.Path, file.Source, unsupportedIdentifier,
                    definition!.Message ?? "The XP object is not implemented by the AST compiler.");
        }
        // Unsupported objects are diagnosed before acquiring the output lock.
        using var outputLock = CompilerDirectoryLock.Acquire(outputDirectory);
        var parsedUnit = parsedDeclarations;
        var usesExtendedArchive = usesArchive && SyntaxNodeTraversal.Descendants(sourcePackageSyntax)
            .OfType<NewExpressionSyntax>()
            .Any(expression => expression.TypeName.Text.Equals("Archive", StringComparison.OrdinalIgnoreCase) &&
                expression.Arguments.Count == 2 &&
                expression.Arguments[1] is LiteralExpressionSyntax { LiteralToken.Kind: SyntaxKind.TrueKeyword });
        var unit = parsedUnit;
        // Global declarations come from the physical package AST. Procedure
        // signatures are compilation-wide; procedure bodies retain the mapped
        // expanded parse below until binding diagnostics are source-owned.
        var packageDeclarations = sourcePackageSyntax.Declarations;
        phaseTiming.Mark("lexing_parsing");
        if (declarationParser.Diagnostics.Count > 0)
            throw SyntaxDiagnosticException(declarationParser.Diagnostics[0], sourcePath, source, fullSource);
        new AiToolCallbackValidator().Validate(source, sourcePath, unit);
        var typeSourceContexts = new Dictionary<TypeDeclarationSyntax, (string SourcePath, string Source)>(ReferenceEqualityComparer.Instance);
        foreach (var fragment in sourcePackageSyntax.SourceFragments)
            foreach (var typeDeclaration in fragment.Syntax.Declarations.OfType<TypeDeclarationSyntax>())
                typeSourceContexts[typeDeclaration] = (fragment.SourcePath, fragment.Source);
        var loweredTypes = AstTypeDeclarationLowering.Lower(unit, optionBase, sourcePath, fullSource, typeSourceContexts);
        unit = loweredTypes.Unit;
        typeArrayFields = loweredTypes.ArrayFields;
        userDefinedValueTypes = loweredTypes.TypeNames;
        var compilationClasses = unit.Declarations.OfType<ClassDeclarationSyntax>()
            .ToDictionary(item => item.Identifier.Text, StringComparer.OrdinalIgnoreCase);
        packageDeclarations = packageDeclarations.Where(item => item is not TypeDeclarationSyntax)
            .Concat(compilationClasses.Values).ToArray();
        foreach (var item in unit.Declarations)
        {
            var parameters = item is SubDeclarationSyntax procedure ? procedure.Parameters
                : item is FunctionDeclarationSyntax routine ? routine.Parameters : [];
        }
        // Application declarations are package-wide, just like procedures and
        // classes. Consume their physical syntax nodes so an Include does not
        // make declaration ownership depend on the compatibility buffer.
        var applicationConstants = packageDeclarations.OfType<ApplicationConstDeclarationSyntax>()
            .Where(declaration => declaration.Identifier is not null && declaration.Value is not null)
            .Select(declaration => (Name: declaration.Identifier!.Text, Value: declaration.Value!))
            .ToArray();
        // Module-level constants are emitted as fields. Procedure-level Const
        // declarations are bound structurally by StatementBinder and remain
        // local to the procedure.
        var allConstants = applicationConstants
            .GroupBy(constant => constant.Name, StringComparer.OrdinalIgnoreCase)
            .Select(group => group.First())
            .ToArray();
        var moduleArrayDeclarations = unit.Declarations.OfType<ModuleFieldDeclarationSyntax>()
            .SelectMany(declaration => declaration.Fields)
            .Where(field => field.IsArray && field.TypeIdentifier is not null)
            .ToArray();
        var topLevelStatementSources = new Dictionary<StatementSyntax, (string Source, string SourcePath, SourceMap SourceMap)>(ReferenceEqualityComparer.Instance);
        foreach (var topLevel in sourcePackageSyntax.OrderedTopLevelStatements)
        {
            var normalizedSource = topLevel.Source.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');
            var topLevelSourceMap = new SourceMap(normalizedSource.Split('\n')
                .Select((line, index) => new SourceMap.Location(topLevel.SourcePath, index + 1, line)).ToArray());
            topLevelStatementSources[topLevel.Statement] = (topLevel.Source, topLevel.SourcePath, topLevelSourceMap);
        }
        var moduleArrayNames = moduleArrayDeclarations.Select(field => field.Identifier.Text)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var moduleArrayRedimRanks = unit.Declarations
            .SelectMany(item => item switch
            {
                SubDeclarationSyntax procedure => (IEnumerable<StatementSyntax>)procedure.Statements,
                FunctionDeclarationSyntax function => function.Statements,
                _ => Enumerable.Empty<StatementSyntax>()
            })
            .SelectMany(statement => FlattenStatements([statement]))
            .OfType<ReDimStatementSyntax>()
            .Where(redim => redim.Identifier is { } identifier && moduleArrayNames.Contains(identifier.Text))
            .GroupBy(redim => redim.Identifier!.Text, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(group => group.Key, group => group.Max(redim => redim.Bounds.Count), StringComparer.OrdinalIgnoreCase);
        // The experimental path keeps going when a non-selected declaration
        // contains syntax outside the current AST slice. Binding diagnostics
        // for the selected procedure remain authoritative below.
        var declaration = packageDeclarations.FirstOrDefault(item => item is SubDeclarationSyntax candidate && candidate.Identifier.Text.Equals("Main", StringComparison.OrdinalIgnoreCase))
            ?? packageDeclarations.FirstOrDefault(item => item is SubDeclarationSyntax or FunctionDeclarationSyntax);
        var sub = declaration as SubDeclarationSyntax;
        var function = declaration as FunctionDeclarationSyntax;
        if (sub is null && function is null && sourcePackageSyntax.TopLevelStatements.Count == 0)
            throw MappedDiagnostic(new TextSpan(0, 0), sourcePath, fullSource,
                "AST experimental compilation currently requires a Sub declaration.", "XPS3001", "ast");

        var symbols = SymbolTable.CreateWithCompilerCatalog();
        symbols.DefaultTypes = defaultTypes;

        if (userDefinedValueTypes.Count > 0)
        {
            symbols.Declare(new TypeSymbol("XPTypeArrayRuntime", typeof(object), XpTypeSymbol.User("XPTypeArrayRuntime")));
            symbols.Declare(new VariableSymbol("XPTypeArrayRuntime", typeof(object), XpTypeSymbol.User("XPTypeArrayRuntime")));
            if (typeArrayFields.Count > 0)
                for (var arity = 2; arity <= 18; arity += 2)
                    DeclareNativeStatic(symbols, "XPTypeArrayRuntime.Create", Enumerable.Repeat(typeof(object), arity).ToArray(), "XPTypeArrayRuntime.Create");
            DeclareNativeStatic(symbols, "XPTypeArrayRuntime.CloneValue", [typeof(object)], "XPTypeArrayRuntime.CloneValue");
        }
        foreach (var rank in typeArrayFields.Values.SelectMany(fields => fields.Values)
                     .Where(field => !field.IsDynamic).Select(field => field.Rank).Distinct())
            DeclareNativeStatic(symbols, $"XPTypeArrayRuntime.CreateFixed{rank}",
                Enumerable.Repeat(typeof(object), 2 + rank * 2).ToArray(), $"XPTypeArrayRuntime.CreateFixed{rank}");
        foreach (var native in nativeDeclarations)
        {
            var parameterTypes = native.Parameters.Select(_ => typeof(object)).ToArray();
            var nativeIsSub = native.Kind.Equals("Sub", StringComparison.OrdinalIgnoreCase);
            var nativeRuntimeReturn = nativeIsSub ? typeof(void) : NativeClrType(native.ReturnType);
            symbols.Declare(new FunctionSymbol(native.Name, nativeRuntimeReturn, parameterTypes,
                nativeIsSub ? null : XpTypeSymbol.FromClr(nativeRuntimeReturn), native.Parameters.Select(_ => XpTypeSymbol.Variant).ToArray())
            { NativeTargetName = $"XPNativeDeclarations.{native.Name}" });
        }
        symbols.Declare(new TypeSymbol("Object", typeof(object), XpTypeSymbol.Object));
        symbols.Declare(new VariableSymbol("Object", typeof(object), XpTypeSymbol.Object));
        foreach (var classDeclaration in packageDeclarations.OfType<ClassDeclarationSyntax>())
            symbols.Declare(new TypeSymbol(classDeclaration.Identifier.Text, typeof(object), XpTypeSymbol.User(classDeclaration.Identifier.Text))
            { IsUserDefinedValueType = userDefinedValueTypes.Contains(classDeclaration.Identifier.Text) });
        foreach (var (typeName, fields) in typeArrayFields)
            foreach (var (fieldName, metadata) in fields)
            {
                var elementType = XpTypeSymbol.FromClr(ResolveRuntimeType(metadata.ElementType));
                var rank = metadata.IsDynamic ? 1 : metadata.Rank;
                var arrayType = XpTypeSymbol.ArrayOf(elementType, rank);
                symbols.Declare(new PropertySymbol($"{typeName}.{fieldName}", typeof(Array), arrayType, IsFieldStorage: true));
            }
        var classes = unit.Declarations.OfType<ClassDeclarationSyntax>()
            .ToDictionary(item => item.Identifier.Text, StringComparer.OrdinalIgnoreCase);
        var classSourceContexts = new Dictionary<ClassDeclarationSyntax, AstClassMethodSupport.SourceContext>(ReferenceEqualityComparer.Instance);
        foreach (var pair in BuildClassSourceContexts(sourcePackageSyntax)) classSourceContexts[pair.Key] = pair.Value;
        foreach (var loweredClass in unit.Declarations.OfType<ClassDeclarationSyntax>())
            if (!classSourceContexts.ContainsKey(loweredClass) &&
                sourcePackageSyntax.Declarations.OfType<TypeDeclarationSyntax>()
                    .FirstOrDefault(type => type.Identifier.Text.Equals(loweredClass.Identifier.Text, StringComparison.OrdinalIgnoreCase)) is { } sourceType &&
                typeSourceContexts.TryGetValue(sourceType, out var typeContext))
            {
                var normalizedSource = typeContext.Source.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');
                classSourceContexts[loweredClass] = new AstClassMethodSupport.SourceContext(typeContext.SourcePath, typeContext.Source,
                    new SourceMap(normalizedSource.Split('\n').Select((line, index) =>
                        new SourceMap.Location(typeContext.SourcePath, index + 1, line)).ToArray()));
            }
        (string SourcePath, string Source) ClassSource(ClassDeclarationSyntax declaration) =>
            classSourceContexts.TryGetValue(declaration, out var context)
                ? (context.SourcePath, context.Source)
                : (sourcePath, fullSource);
        // Validate all edges before any inherited-member walk. This metadata is
        // owned by this compilation's scopes, never shared with another MCP call.
        foreach (var item in classes.Values)
        {
            if (item.BaseType is { } parent && !classes.ContainsKey(parent.Identifier.Text))
            {
                var context = ClassSource(item);
                throw MappedDiagnostic(parent.Span, context.SourcePath, context.Source,
                    $"Unknown base class '{parent.Identifier.Text}'.", CompilerDiagnosticCodes.UnknownSymbol, "semantic");
            }
        }
        foreach (var item in classes.Values)
        {
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (var current = item; current is not null; current = current.BaseType is { } parent ? classes[parent.Identifier.Text] : null)
                if (!seen.Add(current.Identifier.Text))
                {
                    var context = ClassSource(item);
                    throw MappedDiagnostic(item.BaseType?.Span ?? item.Identifier.Span, context.SourcePath, context.Source,
                        $"Inheritance cycle in base chain for class '{item.Identifier.Text}'.", CompilerDiagnosticCodes.InvalidSyntax, "semantic");
                }
            symbols.DeclareUserClassInheritance(item.Identifier.Text, item.BaseType?.Identifier.Text);
        }
        AstClassConstructorSupport.Register(classes, symbols, sourcePath, fullSource, classSourceContexts);
        var classDeclarations = unit.Declarations.OfType<ClassDeclarationSyntax>().ToDictionary(
            declaration => declaration.Identifier.Text, StringComparer.OrdinalIgnoreCase);
        var fieldsByClass = AstClassMethodSupport.CollectFieldNamesByClass(classDeclarations);
        foreach (var classDeclaration in classes.Values)
        {
            for (var current = classDeclaration; current is not null; current = current.BaseType is not null && classes.TryGetValue(current.BaseType.Identifier.Text, out var baseClass) ? baseClass : null)
            {
                foreach (var field in current.Members.OfType<FieldDeclarationSyntax>())
                    if (field.Visibility?.Kind != SyntaxKind.PrivateKeyword)
                    {
                        var fieldType = AstClassMethodSupport.DeclaredType(field.Type, symbols);
                        if (field.IsArray) fieldType = XpTypeSymbol.ArrayOf(fieldType, field.ArrayRank);
                        symbols.Declare(new PropertySymbol($"{classDeclaration.Identifier.Text}.{field.Identifier.Text}", fieldType.RuntimeType, fieldType, IsFieldStorage: true));
                    }
                foreach (var property in AstClassMethodSupport.Properties(current, true, symbols))
                    symbols.Declare(property with { Name = classDeclaration.Identifier.Text + "." + property.Name.Split('.').Last() });
                foreach (var method in current.Members.OfType<SubDeclarationSyntax>())
                    if (method.Visibility?.Kind != SyntaxKind.PrivateKeyword)
                    {
                        if (current != classDeclaration && classDeclaration.Members.OfType<SubDeclarationSyntax>().Any(own => SameClassMethodSignature(own, method)))
                            continue;
                        var parameterTypes = method.Parameters.Select(parameter => ResolveParameterType(parameter, symbols)).ToArray();
                        var qualifiedMethodName = $"{classDeclaration.Identifier.Text}.{method.Identifier.Text}";
                        var alias = AstClassMethodSupport.MethodAlias(fieldsByClass[classDeclaration.Identifier.Text], method.Identifier.Text);
                        symbols.Declare(new FunctionSymbol(qualifiedMethodName, typeof(void), parameterTypes.Select(type => type.RuntimeType).ToArray(), null, parameterTypes, method.Parameters.Select(parameter => parameter.IsByRef).ToArray())
                        { EmittedMemberName = alias, IsUserDefined = true,
                            ParameterNames = method.Parameters.Select(parameter => parameter.Identifier.Text).ToArray(),
                            ParameterTypeNames = method.Parameters.Select(SourceParameterTypeName).ToArray() });
                        DeclareOptionalSignatures(symbols, qualifiedMethodName, typeof(void), method.Parameters, alias, isUserDefined: true);
                    }
                foreach (var method in current.Members.OfType<FunctionDeclarationSyntax>())
                {
                    if (method.Visibility?.Kind == SyntaxKind.PrivateKeyword) continue;
                    if (current != classDeclaration && classDeclaration.Members.OfType<FunctionDeclarationSyntax>().Any(own => SameClassMethodSignature(own, method)))
                        continue;
                    var semanticReturnType = AstClassMethodSupport.DeclaredType(method.ReturnType, symbols, method.Identifier.Text);
                    var returnType = semanticReturnType.RuntimeType;
                    var parameterTypes = method.Parameters.Select(parameter => ResolveParameterType(parameter, symbols)).ToArray();
                    var qualifiedMethodName = $"{classDeclaration.Identifier.Text}.{method.Identifier.Text}";
                    var alias = AstClassMethodSupport.MethodAlias(fieldsByClass[classDeclaration.Identifier.Text], method.Identifier.Text);
                    symbols.Declare(new FunctionSymbol(qualifiedMethodName, returnType, parameterTypes.Select(type => type.RuntimeType).ToArray(), semanticReturnType, parameterTypes, method.Parameters.Select(parameter => parameter.IsByRef).ToArray())
                    { EmittedMemberName = alias, IsUserDefined = true,
                        ParameterNames = method.Parameters.Select(parameter => parameter.Identifier.Text).ToArray(),
                        ParameterTypeNames = method.Parameters.Select(SourceParameterTypeName).ToArray() });
                    DeclareOptionalSignatures(symbols, qualifiedMethodName, returnType, method.Parameters, alias, isUserDefined: true);
                }
            }
        }
        foreach (var classDeclaration in packageDeclarations.OfType<ClassDeclarationSyntax>())
            symbols.Declare(new TypeSymbol(classDeclaration.Identifier.Text, typeof(object), XpTypeSymbol.User(classDeclaration.Identifier.Text))
            { IsUserDefinedValueType = userDefinedValueTypes.Contains(classDeclaration.Identifier.Text) });
        foreach (var procedure in packageDeclarations.OfType<SubDeclarationSyntax>())
        {
            var parameterTypes = procedure.Parameters.Select(parameter => ResolveParameterType(parameter, symbols)).ToArray();
            var types = parameterTypes.Select(type => type.RuntimeType).ToArray();
            symbols.Declare(new FunctionSymbol(procedure.Identifier.Text, typeof(void), types, null, parameterTypes, procedure.Parameters.Select(p => p.IsByRef).ToArray())
            { IsUserDefined = true, ParameterNames = procedure.Parameters.Select(parameter => parameter.Identifier.Text).ToArray(),
                ParameterTypeNames = procedure.Parameters.Select(SourceParameterTypeName).ToArray() });
            DeclareOptionalSignatures(symbols, procedure.Identifier.Text, typeof(void), procedure.Parameters, isUserDefined: true);
        }
        foreach (var procedure in packageDeclarations.OfType<FunctionDeclarationSyntax>())
        {
            var parameterTypes = procedure.Parameters.Select(parameter => ResolveParameterType(parameter, symbols)).ToArray();
            var types = parameterTypes.Select(type => type.RuntimeType).ToArray();
            var semanticReturnType = AstClassMethodSupport.DeclaredType(procedure.ReturnType, symbols, procedure.Identifier.Text);
            var resultType = semanticReturnType.RuntimeType;
            symbols.Declare(new FunctionSymbol(procedure.Identifier.Text, resultType, types, semanticReturnType, parameterTypes, procedure.Parameters.Select(p => p.IsByRef).ToArray())
            { IsUserDefined = true, ParameterNames = procedure.Parameters.Select(parameter => parameter.Identifier.Text).ToArray(),
                ParameterTypeNames = procedure.Parameters.Select(SourceParameterTypeName).ToArray() });
            DeclareOptionalSignatures(symbols, procedure.Identifier.Text, resultType, procedure.Parameters, isUserDefined: true);
        }
        var enumDeclarations = packageDeclarations.OfType<EnumDeclarationSyntax>().ToArray();
        foreach (var enumDeclaration in enumDeclarations)
        {
            symbols.Declare(new VariableSymbol(enumDeclaration.Identifier.Text, typeof(object), XpTypeSymbol.User(enumDeclaration.Identifier.Text)));
            foreach (var member in enumDeclaration.Members)
            {
                symbols.Declare(new VariableSymbol(member.Identifier.Text, typeof(object), XpTypeSymbol.User(enumDeclaration.Identifier.Text)));
                symbols.Declare(new PropertySymbol($"{enumDeclaration.Identifier.Text}.{member.Identifier.Text}", typeof(object), XpTypeSymbol.User(enumDeclaration.Identifier.Text)));
            }
        }
        foreach (var compatibilityName in AstObjectSupportRegistry.CompatibilityNames)
            symbols.Declare(new VariableSymbol(compatibilityName, typeof(object), XpTypeSymbol.Variant));
        if (usesNotesRuntime)
        {
            AstNotesRuntimeSurfaceSupport.ImportTypedRuntimeSurfaces(symbols);
            // Notes declarations currently use Variant carriers. Preserve the
            // known ByRef output contract in the bound call instead of adding
            // ref tokens to generated C# as the legacy postprocessor does.
            symbols.Declare(new FunctionSymbol("Variant.ComputeWithForm", typeof(bool),
                [typeof(object), typeof(object)], XpTypeSymbol.FromClr(typeof(bool)),
                [XpTypeSymbol.Variant, XpTypeSymbol.Variant], [false, false]));
            symbols.Declare(new FunctionSymbol("Variant.ComputeWithForm", typeof(bool),
                [typeof(object), typeof(object), typeof(object)], XpTypeSymbol.FromClr(typeof(bool)),
                [XpTypeSymbol.Variant, XpTypeSymbol.Variant, XpTypeSymbol.Variant], [false, false, true]));
            symbols.Declare(new TypeSymbol("XPScriptNotes", typeof(object), XpTypeSymbol.User("XPScriptNotes")));
            symbols.Declare(new VariableSymbol("XPScriptNotes", typeof(object), XpTypeSymbol.User("XPScriptNotes")));
            DeclareNativeStatic(symbols, "XPScriptNotes.CreateSession", [], "XPScriptNotes.CreateSession", XpTypeSymbol.User("NotesSession"));
            DeclareNativeStatic(symbols, "XPScriptNotes.CreateSession", [typeof(object)], "XPScriptNotes.CreateSession", XpTypeSymbol.User("NotesSession"));
            DeclareNativeStatic(symbols, "XPScriptNotes.CreateSession", [typeof(object), typeof(object)], "XPScriptNotes.CreateSession", XpTypeSymbol.User("NotesSession"));
            DeclareNativeStatic(symbols, "XPScriptNotes.CreateSession", [typeof(object), typeof(object), typeof(object)], "XPScriptNotes.CreateSession", XpTypeSymbol.User("NotesSession"));
            DeclareNativeStatic(symbols, "XPScriptNotes.IsNothing", [typeof(object)], "XPScriptNotes.IsNothing");
            DeclareNativeStatic(symbols, "XPScriptNotes.IsNotNothing", [typeof(object)], "XPScriptNotes.IsNotNothing");
            DeclareNativeStatic(symbols, "XPScriptNotes.RecycleValue", [typeof(object)], "XPScriptNotes.RecycleValue");
            DeclareNativeStatic(symbols, "XPScriptNotes.RecycleForReplacement", [typeof(object), typeof(object)], "XPScriptNotes.RecycleForReplacement");
            DeclareNativeStatic(symbols, "XPScriptNotes.NormalizeObjectResult", [typeof(object)], "XPScriptNotes.NormalizeObjectResult");
            DeclareNativeStatic(symbols, "XPScriptNotes.NothingValue", [], "XPScriptNotes.NothingValue");
        }
        symbols.Declare(new TypeSymbol("XPScriptIncrementRuntime", typeof(object), XpTypeSymbol.User("XPScriptIncrementRuntime")));
        symbols.Declare(new VariableSymbol("XPScriptIncrementRuntime", typeof(object), XpTypeSymbol.User("XPScriptIncrementRuntime")));
        DeclareNativeStatic(symbols, "XPScriptIncrementRuntime.Increment", [typeof(object)], "XPScriptIncrementRuntime.Increment");
        DeclareNativeStatic(symbols, "XPScriptIncrementRuntime.Decrement", [typeof(object)], "XPScriptIncrementRuntime.Decrement");
        if (usesArchive)
        {
            AstArchiveSupport.Import(symbols);
            symbols.Declare(new TypeSymbol("XPScriptArchiveFactory", typeof(object), XpTypeSymbol.User("XPScriptArchiveFactory")));
            DeclareNativeStatic(symbols, "XPScriptArchiveFactory.Create", [], "XPScriptArchiveFactory.Create");
            DeclareNativeStatic(symbols, "XPScriptArchiveFactory.Create", [typeof(object)], "XPScriptArchiveFactory.Create");
            DeclareNativeStatic(symbols, "XPScriptArchiveFactory.Create", [typeof(object), typeof(bool)], "XPScriptArchiveFactory.Create");
            symbols.Declare(new TypeSymbol("XPScriptExtendedArchiveWriterFactory", typeof(object), XpTypeSymbol.User("XPScriptExtendedArchiveWriterFactory")));
            DeclareNativeStatic(symbols, "XPScriptExtendedArchiveWriterFactory.Create", [typeof(object)], "XPScriptExtendedArchiveWriterFactory.Create");
        }
        if (usesNetworkTools)
            AstNetworkToolsSupport.Import(symbols);
        var moduleFieldStorage = AstModuleFieldSupport.Find(
            unit.Declarations.OfType<ModuleFieldDeclarationSyntax>().SelectMany(declaration => declaration.Fields), symbols);
        foreach (var field in moduleFieldStorage)
            symbols.Declare(field.Symbol);
        foreach (var field in moduleFieldStorage)
            symbols.Declare(new FieldSymbol(field.Symbol.Name, field.Symbol.Type, field.Symbol.SemanticType) { IsModuleField = true });
        foreach (var array in moduleArrayDeclarations)
            if (!symbols.LookupAll(array.Identifier.Text).Any())
            {
                var elementRuntimeType = ResolveRuntimeType(array.TypeIdentifier!.Text) ?? typeof(object);
                var dimensions = array.ArrayBounds.Count == 0
                    ? Math.Max(1, moduleArrayRedimRanks.GetValueOrDefault(array.Identifier.Text, 1))
                    : array.ArrayBounds.Count;
                var elementSemanticType = XpTypeSymbol.FromClr(elementRuntimeType);
                symbols.Declare(new VariableSymbol(
                    array.Identifier.Text,
                    array.ArrayBounds.Count == 0 ? typeof(Array) : dimensions == 1 ? elementRuntimeType.MakeArrayType() : elementRuntimeType.MakeArrayType(dimensions),
                    XpTypeSymbol.ArrayOf(elementSemanticType, dimensions))
                { IsDynamicArray = array.ArrayBounds.Count == 0 });
            }
        foreach (var field in moduleArrayDeclarations)
        {
            if (symbols.TryLookup(field.Identifier.Text, out var symbol) && symbol is VariableSymbol variable)
                symbols.Declare(new FieldSymbol(variable.Name, variable.Type, variable.SemanticType) { IsModuleField = true });
        }
        foreach (var match in allConstants)
            symbols.Declare(new VariableSymbol(match.Name, typeof(object), XpTypeSymbol.Variant));
        foreach (var typeName in AstObjectSupportRegistry.VariantTypeNames)
            symbols.Declare(new VariableSymbol(typeName, typeof(object), BoundExpressionEmitter.RuntimeObjectType(typeName) is null ? XpTypeSymbol.Variant : XpTypeSymbol.User(typeName)));
        symbols.Declare(new VariableSymbol("Console", typeof(object), XpTypeSymbol.Variant));
        // Host compilers may inject these globals into the generated module
        // after AST binding (the web compiler is one such host). Declaring them
        // here keeps binding in the AST path instead of requiring a legacy
        // transpiler pass merely to recognize the host surface. Application,
        // Session, and Request also need their typed catalog identities so
        // members such as Request.State bind through the AST catalog.
        foreach (var hostGlobal in new[] { "Request", "Response", "Body", "Server", "RequestScope", "Session", "Application" })
            symbols.Declare(new VariableSymbol(hostGlobal, typeof(object),
                hostGlobal is "Application" or "Session" or "Request"
                    ? XpTypeSymbol.User(hostGlobal)
                    : XpTypeSymbol.Variant));
        symbols.Declare(new VariableSymbol("SEARCH_DEPTH", typeof(long), XpTypeSymbol.Variant));
        symbols.Declare(new VariableSymbol("SEARCH_BREADTH", typeof(long), XpTypeSymbol.Variant));
        symbols.Declare(new FunctionSymbol("AstPrint", typeof(void), []));
        symbols.Declare(new FunctionSymbol("Array", typeof(long[]), [typeof(long), typeof(long)]));
        symbols.Declare(new FunctionSymbol("Array", typeof(object[]), [typeof(object), typeof(object)], XpTypeSymbol.Variant, [XpTypeSymbol.Variant, XpTypeSymbol.Variant]));
        symbols.Declare(new FunctionSymbol("CStr", typeof(string), [typeof(object)], XpTypeSymbol.FromClr(typeof(string)), [XpTypeSymbol.Variant]));
        symbols.Declare(new FunctionSymbol("ListTag", typeof(object), [typeof(object)], XpTypeSymbol.Variant, [XpTypeSymbol.Variant]));
        symbols.Declare(new FunctionSymbol("LBound", typeof(long), [typeof(object)]));
        symbols.Declare(new FunctionSymbol("UBound", typeof(long), [typeof(object)]));
        symbols.Declare(new FunctionSymbol("LBound", typeof(long), [typeof(object), typeof(long)]));
        symbols.Declare(new FunctionSymbol("UBound", typeof(long), [typeof(object), typeof(long)]));
        symbols.Declare(new FunctionSymbol("Base64DecodeBinary", typeof(object), [typeof(string)], XpTypeSymbol.Variant, [XpTypeSymbol.Variant]));
        symbols.Declare(new FunctionSymbol("Len", typeof(long), [typeof(object)], XpTypeSymbol.FromClr(typeof(long)), [XpTypeSymbol.Variant]));
        symbols.Declare(new FunctionSymbol("LenB", typeof(long), [typeof(object)], XpTypeSymbol.FromClr(typeof(long)), [XpTypeSymbol.Variant]));
        symbols.Declare(new FunctionSymbol("TypeName", typeof(string), [typeof(object)], XpTypeSymbol.FromClr(typeof(string)), [XpTypeSymbol.Variant]));
        symbols.Declare(new FunctionSymbol("TypeOf", typeof(string), [typeof(object)], XpTypeSymbol.FromClr(typeof(string)), [XpTypeSymbol.Variant]));
        symbols.Declare(new FunctionSymbol("FileLen", typeof(long), [typeof(string)]));
        symbols.Declare(new FunctionSymbol("FileDateTime", typeof(DateTime), [typeof(string)], XpTypeSymbol.FromClr(typeof(DateTime)), [XpTypeSymbol.FromClr(typeof(string))]));
        symbols.Declare(new FunctionSymbol("GetFileAttr", typeof(long), [typeof(object)], XpTypeSymbol.FromClr(typeof(long)), [XpTypeSymbol.Variant]));
        symbols.Declare(new FunctionSymbol("SetFileAttr", typeof(void), [typeof(object), typeof(object)], null, [XpTypeSymbol.Variant, XpTypeSymbol.Variant]));
        symbols.Declare(new FunctionSymbol("AstFileCopy", typeof(void), [typeof(object), typeof(object)], null, [XpTypeSymbol.Variant, XpTypeSymbol.Variant]));
        symbols.Declare(new FunctionSymbol("AstNameFile", typeof(void), [typeof(object), typeof(object)], null, [XpTypeSymbol.Variant, XpTypeSymbol.Variant]));
        symbols.Declare(new FunctionSymbol("Dir", typeof(string), [], XpTypeSymbol.FromClr(typeof(string)), []));
        for (var dirArgumentCount = 1; dirArgumentCount <= 3; dirArgumentCount++)
            symbols.Declare(new FunctionSymbol("Dir", typeof(string), Enumerable.Repeat(typeof(object), dirArgumentCount).ToArray(), XpTypeSymbol.FromClr(typeof(string)), Enumerable.Repeat(XpTypeSymbol.Variant, dirArgumentCount).ToArray()));
        foreach (var fileFunction in new[] { "ReadFile", "ReadLines", "ReadBytes", "FileHash", "Files", "Directories", "CopyFile", "MoveFile", "FileExists", "DirExists", "IsFile", "IsDir", "FileEquals", "WriteFile", "AppendFile", "WriteLines", "WriteBytes", "FileInfo", "MkDir", "RmDir" })
            for (var parameterCount = 1; parameterCount <= 4; parameterCount++)
            {
                var returnsBoolean = fileFunction is "CopyFile" or "MoveFile" or "FileExists" or "DirExists" or "IsFile" or "IsDir" or "FileEquals" or "WriteFile" or "AppendFile" or "WriteLines" or "WriteBytes" or "MkDir" or "RmDir";
                symbols.Declare(new FunctionSymbol(fileFunction, returnsBoolean ? typeof(bool) : typeof(object), Enumerable.Repeat(typeof(object), parameterCount).ToArray(), returnsBoolean ? XpTypeSymbol.FromClr(typeof(bool)) : XpTypeSymbol.Variant, Enumerable.Repeat(XpTypeSymbol.Variant, parameterCount).ToArray()));
            }
        symbols.Declare(new FunctionSymbol("FreeFile", typeof(long), []));
        symbols.Declare(new FunctionSymbol("Seek", typeof(long), [typeof(object)], XpTypeSymbol.FromClr(typeof(long)), [XpTypeSymbol.Variant]));
        symbols.Declare(new FunctionSymbol("CInt", typeof(long), [typeof(object)], XpTypeSymbol.FromClr(typeof(long)), [XpTypeSymbol.Variant]));
        symbols.Declare(new FunctionSymbol("CLng", typeof(long), [typeof(object)], XpTypeSymbol.FromClr(typeof(long)), [XpTypeSymbol.Variant]));
        symbols.Declare(new FunctionSymbol("CDbl", typeof(double), [typeof(object)], XpTypeSymbol.FromClr(typeof(double)), [XpTypeSymbol.Variant]));
        symbols.Declare(new FunctionSymbol("CBool", typeof(bool), [typeof(object)], XpTypeSymbol.FromClr(typeof(bool)), [XpTypeSymbol.Variant]));
        symbols.Declare(new FunctionSymbol("Chr", typeof(string), [typeof(object)], XpTypeSymbol.FromClr(typeof(string)), [XpTypeSymbol.Variant]));
        symbols.Declare(new FunctionSymbol("Asc", typeof(long), [typeof(object)], XpTypeSymbol.FromClr(typeof(long)), [XpTypeSymbol.Variant]));
        symbols.Declare(new FunctionSymbol("InStr", typeof(long), [typeof(object), typeof(object), typeof(object)], XpTypeSymbol.FromClr(typeof(long)), [XpTypeSymbol.Variant, XpTypeSymbol.Variant, XpTypeSymbol.Variant]));
        symbols.Declare(new FunctionSymbol("InStr", typeof(long), [typeof(object), typeof(object)], XpTypeSymbol.FromClr(typeof(long)), [XpTypeSymbol.Variant, XpTypeSymbol.Variant]));
        symbols.Declare(new FunctionSymbol("JsonStringify", typeof(object), [typeof(object)], XpTypeSymbol.Variant, [XpTypeSymbol.Variant]));
        symbols.Declare(new FunctionSymbol("JsonEncode", typeof(object), [typeof(object)], XpTypeSymbol.Variant, [XpTypeSymbol.Variant]));
        symbols.Declare(new FunctionSymbol("JsonDecode", typeof(object), [typeof(object)], XpTypeSymbol.Variant, [XpTypeSymbol.Variant]));
        symbols.Declare(new FunctionSymbol("Input$", typeof(string), [typeof(object)], XpTypeSymbol.FromClr(typeof(string)), [XpTypeSymbol.Variant]));
        symbols.Declare(new FunctionSymbol("Input$", typeof(string), [typeof(object), typeof(object)], XpTypeSymbol.FromClr(typeof(string)), [XpTypeSymbol.Variant, XpTypeSymbol.Variant]));
        symbols.Declare(new VariableSymbol("Command", typeof(string), XpTypeSymbol.Variant));
        symbols.Declare(new VariableSymbol("Platform", typeof(string), XpTypeSymbol.Variant));
        symbols.Declare(new VariableSymbol("CurDir", typeof(string), XpTypeSymbol.Variant));
        // A native Declare Sub/Function may intentionally use the built-in
        // name (for example Win32 Sleep). In that case the native declaration
        // is the authoritative overload; registering the Variant helper too
        // makes a strongly typed native call ambiguous.
        if (!nativeDeclarations.Any(native => native.Name.Equals("Sleep", StringComparison.OrdinalIgnoreCase)))
            symbols.Declare(new FunctionSymbol("Sleep", typeof(void), [typeof(object)], null, [XpTypeSymbol.Variant]));
        symbols.Declare(new FunctionSymbol("Error", typeof(string), [typeof(object)], XpTypeSymbol.FromClr(typeof(string)), [XpTypeSymbol.Variant]));
        symbols.Declare(new FunctionSymbol("Error", typeof(string), [], XpTypeSymbol.FromClr(typeof(string)), []));
        symbols.Declare(new FunctionSymbol("ErrorValue", typeof(string), [], XpTypeSymbol.FromClr(typeof(string)), []));
        if (!nativeDeclarations.Any(native => native.Name.Equals("GetTickCount", StringComparison.OrdinalIgnoreCase)))
            symbols.Declare(new FunctionSymbol("GetTickCount", typeof(long), [], XpTypeSymbol.FromClr(typeof(long)), []));
        symbols.Declare(new FunctionSymbol("MsgBox", typeof(object), [typeof(object)], XpTypeSymbol.Variant, [XpTypeSymbol.Variant]));
        symbols.Declare(new FunctionSymbol("MsgBox", typeof(object), [typeof(object), typeof(object)], XpTypeSymbol.Variant, [XpTypeSymbol.Variant, XpTypeSymbol.Variant]));
        symbols.Declare(new FunctionSymbol("MsgBox", typeof(object), [typeof(object), typeof(object), typeof(object)], XpTypeSymbol.Variant, [XpTypeSymbol.Variant, XpTypeSymbol.Variant, XpTypeSymbol.Variant]));
        symbols.Declare(new FunctionSymbol("Loc", typeof(long), [typeof(object)], XpTypeSymbol.FromClr(typeof(long)), [XpTypeSymbol.Variant]));
        symbols.Declare(new FunctionSymbol("LOF", typeof(long), [typeof(object)], XpTypeSymbol.FromClr(typeof(long)), [XpTypeSymbol.Variant]));
        symbols.Declare(new FunctionSymbol("Environ", typeof(string), [typeof(object)], XpTypeSymbol.FromClr(typeof(string)), [XpTypeSymbol.Variant]));
        symbols.Declare(new FunctionSymbol("AstUtf8", typeof(object), [typeof(object)], XpTypeSymbol.Variant, [XpTypeSymbol.Variant]));
        symbols.Declare(new FunctionSymbol("AstPut", typeof(void), [typeof(object), typeof(object), typeof(object)], null, [XpTypeSymbol.Variant, XpTypeSymbol.Variant, XpTypeSymbol.Variant]));
        symbols.Declare(new FunctionSymbol("AstGet", typeof(object), [typeof(object), typeof(object), typeof(object)], XpTypeSymbol.Variant, [XpTypeSymbol.Variant, XpTypeSymbol.Variant, XpTypeSymbol.Variant]));
        symbols.Declare(new FunctionSymbol("AstSeek", typeof(void), [typeof(object), typeof(object)], null, [XpTypeSymbol.Variant, XpTypeSymbol.Variant]));
        symbols.Declare(new FunctionSymbol("AstReset", typeof(void), []));
        symbols.Declare(new FunctionSymbol("AstStop", typeof(void), []));
        symbols.Declare(new FunctionSymbol("AstChDrive", typeof(void), [typeof(object)], null, [XpTypeSymbol.Variant]));
        symbols.Declare(new FunctionSymbol("AstChDir", typeof(void), [typeof(object)], null, [XpTypeSymbol.Variant]));
        symbols.Declare(new FunctionSymbol("AstLockBytes", typeof(void), [typeof(object), typeof(object), typeof(object)], null, [XpTypeSymbol.Variant, XpTypeSymbol.Variant, XpTypeSymbol.Variant]));
        symbols.Declare(new FunctionSymbol("AstUnlockBytes", typeof(void), [typeof(object), typeof(object), typeof(object)], null, [XpTypeSymbol.Variant, XpTypeSymbol.Variant, XpTypeSymbol.Variant]));
        symbols.Declare(new FunctionSymbol("AstOpen", typeof(void), [typeof(object), typeof(object), typeof(object)], null, [XpTypeSymbol.Variant, XpTypeSymbol.Variant, XpTypeSymbol.Variant]));
        symbols.Declare(new FunctionSymbol("AstOpenText", typeof(void), [typeof(object), typeof(object), typeof(object), typeof(object), typeof(object)], null, [XpTypeSymbol.Variant, XpTypeSymbol.Variant, XpTypeSymbol.Variant, XpTypeSymbol.Variant, XpTypeSymbol.Variant]));
        symbols.Declare(new FunctionSymbol("AstClose", typeof(void), [typeof(object)], null, [XpTypeSymbol.Variant]));
        symbols.Declare(new FunctionSymbol("AstClose", typeof(void), []));
        symbols.Declare(new FunctionSymbol("AstPrintFile", typeof(void), [typeof(object), typeof(object)], null, [XpTypeSymbol.Variant, XpTypeSymbol.Variant]));
        symbols.Declare(new FunctionSymbol("AstPrintFile", typeof(void), [typeof(object)], null, [XpTypeSymbol.Variant]));
        symbols.Declare(new FunctionSymbol("GetObject", typeof(object), [typeof(object)], XpTypeSymbol.Variant, [XpTypeSymbol.Variant]));
        symbols.Declare(new FunctionSymbol("GetObject", typeof(object), [typeof(object), typeof(object)], XpTypeSymbol.Variant, [XpTypeSymbol.Variant, XpTypeSymbol.Variant]));
        symbols.Declare(new FunctionSymbol("AstLineInput", typeof(string), [typeof(object)], XpTypeSymbol.FromClr(typeof(string)), [XpTypeSymbol.Variant]));
        symbols.Declare(new FunctionSymbol("AstKill", typeof(void), [typeof(object)], null, [XpTypeSymbol.Variant]));
        symbols.Declare(new FunctionSymbol("AstInputChars", typeof(string), [typeof(object), typeof(object)], XpTypeSymbol.FromClr(typeof(string)), [XpTypeSymbol.Variant, XpTypeSymbol.Variant]));
        symbols.Declare(new FunctionSymbol("Delete", typeof(void), [typeof(object)], null, [XpTypeSymbol.Variant]));
        symbols.Declare(new FunctionSymbol("Trim", typeof(string), [typeof(object)], XpTypeSymbol.FromClr(typeof(string)), [XpTypeSymbol.Variant]));
        symbols.Declare(new FunctionSymbol("UCase", typeof(string), [typeof(object)], XpTypeSymbol.FromClr(typeof(string)), [XpTypeSymbol.Variant]));
        symbols.Declare(new FunctionSymbol("LCase", typeof(string), [typeof(object)], XpTypeSymbol.FromClr(typeof(string)), [XpTypeSymbol.Variant]));
        // Keep all arities of LotusScript Replace available to overload resolution.
        // The runtime supplies defaults for start, count, and compare, but the
        // bound call emitter requires an explicit signature for each source arity.
        for (var argumentCount = 3; argumentCount <= 6; argumentCount++)
            DeclareNativeStatic(symbols, "Replace", Enumerable.Repeat(typeof(object), argumentCount).ToArray(), "XPScriptRuntime.Replace",
                XpTypeSymbol.FromClr(typeof(string)));
        symbols.Declare(new FunctionSymbol("ArraySort", typeof(object), [typeof(object)], XpTypeSymbol.Variant, [XpTypeSymbol.Variant]));
        symbols.Declare(new FunctionSymbol("Join", typeof(string), [typeof(object)], XpTypeSymbol.FromClr(typeof(string)), [XpTypeSymbol.Variant]));
        symbols.Declare(new FunctionSymbol("Join", typeof(string), [typeof(object), typeof(object)], XpTypeSymbol.FromClr(typeof(string)), [XpTypeSymbol.Variant, XpTypeSymbol.Variant]));
        symbols.Declare(new FunctionSymbol("CDate", typeof(object), [typeof(object)], XpTypeSymbol.Variant, [XpTypeSymbol.Variant]));
        foreach (var builtin in new[] { "Base64Decode", "Base64Encode", "CByte", "CCur", "CSng", "CVar", "DataType", "DateAdd", "DateDiff", "Day", "FromBase64", "IsArray", "IsDate", "IsObject", "IsScalar", "Month", "Space", "String", "StrReverse", "TimeNumber", "ToBase64", "UrlDecode", "UrlEncode", "MD5", "SHA1", "SHA256", "SHA384", "SHA512", "HMACSHA256", "HMACSHA384", "HMACSHA512" })
            symbols.Declare(new FunctionSymbol(builtin, typeof(object), [typeof(object)], XpTypeSymbol.Variant, [XpTypeSymbol.Variant]));
        symbols.Declare(new FunctionSymbol("InstrB", typeof(object), [typeof(object), typeof(object)], XpTypeSymbol.Variant, [XpTypeSymbol.Variant, XpTypeSymbol.Variant]));
        symbols.Declare(new FunctionSymbol("InstrB", typeof(object), [typeof(object), typeof(object), typeof(object)], XpTypeSymbol.Variant, [XpTypeSymbol.Variant, XpTypeSymbol.Variant, XpTypeSymbol.Variant]));
        symbols.Declare(new FunctionSymbol("LeftB", typeof(object), [typeof(object), typeof(object)], XpTypeSymbol.Variant, [XpTypeSymbol.Variant, XpTypeSymbol.Variant]));
        symbols.Declare(new FunctionSymbol("RightB", typeof(object), [typeof(object), typeof(object)], XpTypeSymbol.Variant, [XpTypeSymbol.Variant, XpTypeSymbol.Variant]));
        symbols.Declare(new FunctionSymbol("Base64Decode", typeof(object), [typeof(object), typeof(object)], XpTypeSymbol.Variant, [XpTypeSymbol.Variant, XpTypeSymbol.Variant]));
        symbols.Declare(new FunctionSymbol("Base64Encode", typeof(object), [typeof(object), typeof(object)], XpTypeSymbol.Variant, [XpTypeSymbol.Variant, XpTypeSymbol.Variant]));
        symbols.Declare(new FunctionSymbol("FromBase64", typeof(object), [typeof(object), typeof(object)], XpTypeSymbol.Variant, [XpTypeSymbol.Variant, XpTypeSymbol.Variant]));
        symbols.Declare(new FunctionSymbol("ToBase64", typeof(object), [typeof(object), typeof(object)], XpTypeSymbol.Variant, [XpTypeSymbol.Variant, XpTypeSymbol.Variant]));
        symbols.Declare(new FunctionSymbol("LSet", typeof(object), [typeof(object), typeof(object)], XpTypeSymbol.Variant, [XpTypeSymbol.Variant, XpTypeSymbol.Variant]));
        symbols.Declare(new FunctionSymbol("RSet", typeof(object), [typeof(object), typeof(object)], XpTypeSymbol.Variant, [XpTypeSymbol.Variant, XpTypeSymbol.Variant]));
        symbols.Declare(new FunctionSymbol("StrLeft", typeof(object), [typeof(object), typeof(object)], XpTypeSymbol.Variant, [XpTypeSymbol.Variant, XpTypeSymbol.Variant]));
        symbols.Declare(new FunctionSymbol("StrLeftBack", typeof(object), [typeof(object), typeof(object)], XpTypeSymbol.Variant, [XpTypeSymbol.Variant, XpTypeSymbol.Variant]));
        symbols.Declare(new FunctionSymbol("StrRight", typeof(object), [typeof(object), typeof(object)], XpTypeSymbol.Variant, [XpTypeSymbol.Variant, XpTypeSymbol.Variant]));
        symbols.Declare(new FunctionSymbol("StrRightBack", typeof(object), [typeof(object), typeof(object)], XpTypeSymbol.Variant, [XpTypeSymbol.Variant, XpTypeSymbol.Variant]));
        symbols.Declare(new FunctionSymbol("StrToken", typeof(object), [typeof(object), typeof(object), typeof(object)], XpTypeSymbol.Variant, [XpTypeSymbol.Variant, XpTypeSymbol.Variant, XpTypeSymbol.Variant]));
        symbols.Declare(new FunctionSymbol("RegexValidate", typeof(bool), [typeof(object), typeof(object)], XpTypeSymbol.FromClr(typeof(bool)), [XpTypeSymbol.Variant, XpTypeSymbol.Variant]));
        // These predicates are Boolean-valued even though the compatibility
        // runtime exposes most legacy built-ins through Variant carriers.
        symbols.Declare(new FunctionSymbol("IsEmpty", typeof(bool), [typeof(object)], XpTypeSymbol.FromClr(typeof(bool)), [XpTypeSymbol.Variant]));
        symbols.Declare(new FunctionSymbol("IsElement", typeof(bool), [typeof(object)], XpTypeSymbol.FromClr(typeof(bool)), [XpTypeSymbol.Variant]));
        symbols.Declare(new FunctionSymbol("String", typeof(object), [typeof(object), typeof(object)], XpTypeSymbol.Variant, [XpTypeSymbol.Variant, XpTypeSymbol.Variant]));
        symbols.Declare(new FunctionSymbol("DateAdd", typeof(object), [typeof(object), typeof(object), typeof(object)], XpTypeSymbol.Variant, [XpTypeSymbol.Variant, XpTypeSymbol.Variant, XpTypeSymbol.Variant]));
        symbols.Declare(new FunctionSymbol("DateDiff", typeof(object), [typeof(object), typeof(object), typeof(object)], XpTypeSymbol.Variant, [XpTypeSymbol.Variant, XpTypeSymbol.Variant, XpTypeSymbol.Variant]));
        symbols.Declare(new FunctionSymbol("TimeNumber", typeof(object), [typeof(object), typeof(object), typeof(object)], XpTypeSymbol.Variant, [XpTypeSymbol.Variant, XpTypeSymbol.Variant, XpTypeSymbol.Variant]));
        symbols.Declare(new FunctionSymbol("DateValue", typeof(object), [typeof(object)], XpTypeSymbol.Variant, [XpTypeSymbol.Variant]));
        symbols.Declare(new FunctionSymbol("TimeValue", typeof(object), [typeof(object)], XpTypeSymbol.Variant, [XpTypeSymbol.Variant]));
        symbols.Declare(new FunctionSymbol("Hour", typeof(object), [typeof(object)], XpTypeSymbol.Variant, [XpTypeSymbol.Variant]));
        symbols.Declare(new FunctionSymbol("Minute", typeof(object), [typeof(object)], XpTypeSymbol.Variant, [XpTypeSymbol.Variant]));
        symbols.Declare(new FunctionSymbol("Second", typeof(object), [typeof(object)], XpTypeSymbol.Variant, [XpTypeSymbol.Variant]));
        symbols.Declare(new FunctionSymbol("DatePart", typeof(object), [typeof(object), typeof(object)], XpTypeSymbol.Variant, [XpTypeSymbol.Variant, XpTypeSymbol.Variant]));
        symbols.Declare(new FunctionSymbol("Weekday", typeof(object), [typeof(object)], XpTypeSymbol.Variant, [XpTypeSymbol.Variant]));
        symbols.Declare(new FunctionSymbol("Weekday", typeof(object), [typeof(object), typeof(object)], XpTypeSymbol.Variant, [XpTypeSymbol.Variant, XpTypeSymbol.Variant]));
        symbols.Declare(new FunctionSymbol("MonthName", typeof(object), [typeof(object)], XpTypeSymbol.Variant, [XpTypeSymbol.Variant]));
        symbols.Declare(new FunctionSymbol("MonthName", typeof(object), [typeof(object), typeof(object)], XpTypeSymbol.Variant, [XpTypeSymbol.Variant, XpTypeSymbol.Variant]));
        symbols.Declare(new FunctionSymbol("WeekdayName", typeof(object), [typeof(object)], XpTypeSymbol.Variant, [XpTypeSymbol.Variant]));
        symbols.Declare(new FunctionSymbol("WeekdayName", typeof(object), [typeof(object), typeof(object)], XpTypeSymbol.Variant, [XpTypeSymbol.Variant, XpTypeSymbol.Variant]));
        symbols.Declare(new FunctionSymbol("Mid", typeof(object), [typeof(object), typeof(object)], XpTypeSymbol.Variant, [XpTypeSymbol.Variant, XpTypeSymbol.Variant]));
        symbols.Declare(new FunctionSymbol("Mid", typeof(object), [typeof(object), typeof(object), typeof(object)], XpTypeSymbol.Variant, [XpTypeSymbol.Variant, XpTypeSymbol.Variant, XpTypeSymbol.Variant]));
        symbols.Declare(new FunctionSymbol("MidB", typeof(object), [typeof(object), typeof(object)], XpTypeSymbol.Variant, [XpTypeSymbol.Variant, XpTypeSymbol.Variant]));
        symbols.Declare(new FunctionSymbol("MidB", typeof(object), [typeof(object), typeof(object), typeof(object)], XpTypeSymbol.Variant, [XpTypeSymbol.Variant, XpTypeSymbol.Variant, XpTypeSymbol.Variant]));
        symbols.Declare(new FunctionSymbol("MidBP", typeof(object), [typeof(object), typeof(object)], XpTypeSymbol.Variant, [XpTypeSymbol.Variant, XpTypeSymbol.Variant]));
        symbols.Declare(new FunctionSymbol("MidBP", typeof(object), [typeof(object), typeof(object), typeof(object)], XpTypeSymbol.Variant, [XpTypeSymbol.Variant, XpTypeSymbol.Variant, XpTypeSymbol.Variant]));
        symbols.Declare(new FunctionSymbol("Split", typeof(object), [typeof(object)], XpTypeSymbol.Variant, [XpTypeSymbol.Variant]));
        symbols.Declare(new FunctionSymbol("Split", typeof(object), [typeof(object), typeof(object)], XpTypeSymbol.Variant, [XpTypeSymbol.Variant, XpTypeSymbol.Variant]));
        symbols.Declare(new FunctionSymbol("Split", typeof(object), [typeof(object), typeof(object), typeof(object)], XpTypeSymbol.Variant, [XpTypeSymbol.Variant, XpTypeSymbol.Variant, XpTypeSymbol.Variant]));
        symbols.Declare(new FunctionSymbol("Split", typeof(object), [typeof(object), typeof(object), typeof(object), typeof(object)], XpTypeSymbol.Variant, [XpTypeSymbol.Variant, XpTypeSymbol.Variant, XpTypeSymbol.Variant, XpTypeSymbol.Variant]));
        symbols.Declare(new FunctionSymbol("Implode", typeof(string), [typeof(object)], XpTypeSymbol.FromClr(typeof(string)), [XpTypeSymbol.Variant]));
        symbols.Declare(new FunctionSymbol("Implode", typeof(string), [typeof(object), typeof(object)], XpTypeSymbol.FromClr(typeof(string)), [XpTypeSymbol.Variant, XpTypeSymbol.Variant]));
        symbols.Declare(new FunctionSymbol("Rnd", typeof(float), [], XpTypeSymbol.FromClr(typeof(float))));
        symbols.Declare(new FunctionSymbol("Rnd", typeof(float), [typeof(object)], XpTypeSymbol.FromClr(typeof(float)), [XpTypeSymbol.Variant]));
        symbols.Declare(new FunctionSymbol("Randomize", typeof(void), []));
        symbols.Declare(new FunctionSymbol("Randomize", typeof(void), [typeof(object)], null, [XpTypeSymbol.Variant]));
        symbols.Declare(new FunctionSymbol("Timer", typeof(float), [], XpTypeSymbol.FromClr(typeof(float)), [])
        { NativeTargetName = "XPScriptRuntime.Timer" });
        symbols.Declare(new FunctionSymbol("ShellId", typeof(long), [typeof(object)], XpTypeSymbol.FromClr(typeof(long)), [XpTypeSymbol.Variant]));
        symbols.Declare(new FunctionSymbol("ShellId", typeof(long), [typeof(object), typeof(object)], XpTypeSymbol.FromClr(typeof(long)), [XpTypeSymbol.Variant, XpTypeSymbol.Variant]));
        symbols.Declare(new FunctionSymbol("ShellExecute", typeof(object), [typeof(object), typeof(object), typeof(object)], XpTypeSymbol.User("XPShellResult"), [XpTypeSymbol.Variant, XpTypeSymbol.Variant, XpTypeSymbol.Variant]));
        symbols.Declare(new FunctionSymbol("ShellExecute", typeof(object), [typeof(object), typeof(object)], XpTypeSymbol.User("XPShellResult"), [XpTypeSymbol.Variant, XpTypeSymbol.Variant]));
        symbols.Declare(new FunctionSymbol("Shell", typeof(long), [typeof(object)], XpTypeSymbol.FromClr(typeof(long)), [XpTypeSymbol.Variant]));
        symbols.Declare(new FunctionSymbol("Shell", typeof(long), [typeof(object), typeof(object)], XpTypeSymbol.FromClr(typeof(long)), [XpTypeSymbol.Variant, XpTypeSymbol.Variant]));
        symbols.Declare(new FunctionSymbol("Shell", typeof(long), [typeof(object), typeof(object), typeof(object)], XpTypeSymbol.FromClr(typeof(long)), [XpTypeSymbol.Variant, XpTypeSymbol.Variant, XpTypeSymbol.Variant]));
        symbols.Declare(new FunctionSymbol("ShellArgs", typeof(long), [typeof(object), typeof(object)], XpTypeSymbol.FromClr(typeof(long)), [XpTypeSymbol.Variant, XpTypeSymbol.Variant]));
        symbols.Declare(new FunctionSymbol("ShellArgs", typeof(long), [typeof(object), typeof(object), typeof(object)], XpTypeSymbol.FromClr(typeof(long)), [XpTypeSymbol.Variant, XpTypeSymbol.Variant, XpTypeSymbol.Variant]));
        symbols.Declare(new FunctionSymbol("StrTemplate", typeof(string), [typeof(object), typeof(object)], XpTypeSymbol.FromClr(typeof(string)), [XpTypeSymbol.Variant, XpTypeSymbol.Variant]));
        symbols.Declare(new FunctionSymbol("StrConv", typeof(string), [typeof(object), typeof(object)], XpTypeSymbol.FromClr(typeof(string)), [XpTypeSymbol.Variant, XpTypeSymbol.Variant]));
        symbols.Declare(new FunctionSymbol("CType", typeof(object), [typeof(object), typeof(object)], XpTypeSymbol.Variant, [XpTypeSymbol.Variant, XpTypeSymbol.Variant]));
        symbols.Declare(new FunctionSymbol("StrCompare", typeof(long), [typeof(object), typeof(object)], XpTypeSymbol.FromClr(typeof(long)), [XpTypeSymbol.Variant, XpTypeSymbol.Variant]));
        symbols.Declare(new FunctionSymbol("StrCompare", typeof(long), [typeof(object), typeof(object), typeof(object)], XpTypeSymbol.FromClr(typeof(long)), [XpTypeSymbol.Variant, XpTypeSymbol.Variant, XpTypeSymbol.Variant]));
        symbols.Declare(new FunctionSymbol("StrComp", typeof(long), [typeof(object), typeof(object)], XpTypeSymbol.FromClr(typeof(long)), [XpTypeSymbol.Variant, XpTypeSymbol.Variant]));
        symbols.Declare(new FunctionSymbol("StrComp", typeof(long), [typeof(object), typeof(object), typeof(object)], XpTypeSymbol.FromClr(typeof(long)), [XpTypeSymbol.Variant, XpTypeSymbol.Variant, XpTypeSymbol.Variant]));
        foreach (var dialog in new[] { "ShowDialog", "LoadFileDialog", "OpenFileDialog", "SaveFileDialog" })
        {
            symbols.Declare(new FunctionSymbol(dialog, typeof(string), [typeof(object)], XpTypeSymbol.FromClr(typeof(string)), [XpTypeSymbol.Variant]));
            symbols.Declare(new FunctionSymbol(dialog, typeof(string), [typeof(object), typeof(object)], XpTypeSymbol.FromClr(typeof(string)), [XpTypeSymbol.Variant, XpTypeSymbol.Variant]));
            symbols.Declare(new FunctionSymbol(dialog, typeof(string), [typeof(object), typeof(object), typeof(object)], XpTypeSymbol.FromClr(typeof(string)), [XpTypeSymbol.Variant, XpTypeSymbol.Variant, XpTypeSymbol.Variant]));
            symbols.Declare(new FunctionSymbol(dialog, typeof(string), [typeof(object), typeof(object), typeof(object), typeof(object)], XpTypeSymbol.FromClr(typeof(string)), [XpTypeSymbol.Variant, XpTypeSymbol.Variant, XpTypeSymbol.Variant, XpTypeSymbol.Variant]));
        }
        for (var argumentCount = 1; argumentCount <= 4; argumentCount++)
            symbols.Declare(new FunctionSymbol("ShowToast", typeof(void), Enumerable.Repeat(typeof(object), argumentCount).ToArray(), null, Enumerable.Repeat(XpTypeSymbol.Variant, argumentCount).ToArray()));
        symbols.Declare(new FunctionSymbol("Abs", typeof(object), [typeof(object)], XpTypeSymbol.Variant, [XpTypeSymbol.Variant]));
        symbols.Declare(new FunctionSymbol("Int", typeof(object), [typeof(object)], XpTypeSymbol.Variant, [XpTypeSymbol.Variant]));
        symbols.Declare(new FunctionSymbol("Fix", typeof(object), [typeof(object)], XpTypeSymbol.Variant, [XpTypeSymbol.Variant]));
        symbols.Declare(new FunctionSymbol("Round", typeof(object), [typeof(object)], XpTypeSymbol.Variant, [XpTypeSymbol.Variant]));
        symbols.Declare(new FunctionSymbol("Round", typeof(object), [typeof(object), typeof(object)], XpTypeSymbol.Variant, [XpTypeSymbol.Variant, XpTypeSymbol.Variant]));
        symbols.Declare(new FunctionSymbol("Sqr", typeof(object), [typeof(object)], XpTypeSymbol.Variant, [XpTypeSymbol.Variant]));
        symbols.Declare(new FunctionSymbol("Sgn", typeof(object), [typeof(object)], XpTypeSymbol.Variant, [XpTypeSymbol.Variant]));
        symbols.Declare(new FunctionSymbol("Sin", typeof(object), [typeof(object)], XpTypeSymbol.Variant, [XpTypeSymbol.Variant]));
        symbols.Declare(new FunctionSymbol("Cos", typeof(object), [typeof(object)], XpTypeSymbol.Variant, [XpTypeSymbol.Variant]));
        symbols.Declare(new FunctionSymbol("Tan", typeof(object), [typeof(object)], XpTypeSymbol.Variant, [XpTypeSymbol.Variant]));
        symbols.Declare(new FunctionSymbol("Hex", typeof(string), [typeof(object)], XpTypeSymbol.FromClr(typeof(string)), [XpTypeSymbol.Variant]));
        symbols.Declare(new FunctionSymbol("Bin", typeof(string), [typeof(object)], XpTypeSymbol.FromClr(typeof(string)), [XpTypeSymbol.Variant]));
        symbols.Declare(new FunctionSymbol("Left", typeof(string), [typeof(object), typeof(object)], XpTypeSymbol.FromClr(typeof(string)), [XpTypeSymbol.Variant, XpTypeSymbol.Variant]));
        symbols.Declare(new FunctionSymbol("Right", typeof(string), [typeof(object), typeof(object)], XpTypeSymbol.FromClr(typeof(string)), [XpTypeSymbol.Variant, XpTypeSymbol.Variant]));
        symbols.Declare(new FunctionSymbol("LTrim", typeof(string), [typeof(object)], XpTypeSymbol.FromClr(typeof(string)), [XpTypeSymbol.Variant]));
        symbols.Declare(new FunctionSymbol("RTrim", typeof(string), [typeof(object)], XpTypeSymbol.FromClr(typeof(string)), [XpTypeSymbol.Variant]));
        symbols.Declare(new FunctionSymbol("Val", typeof(object), [typeof(object)], XpTypeSymbol.Variant, [XpTypeSymbol.Variant]));
        symbols.Declare(new FunctionSymbol("Str", typeof(string), [typeof(object)], XpTypeSymbol.FromClr(typeof(string)), [XpTypeSymbol.Variant]));
        symbols.Declare(new FunctionSymbol("CVDate", typeof(object), [typeof(object)], XpTypeSymbol.Variant, [XpTypeSymbol.Variant]));
        symbols.Declare(new FunctionSymbol("UChr", typeof(string), [typeof(object)], XpTypeSymbol.FromClr(typeof(string)), [XpTypeSymbol.Variant]));
        symbols.Declare(new FunctionSymbol("Uni", typeof(long), [typeof(object)], XpTypeSymbol.FromClr(typeof(long)), [XpTypeSymbol.Variant]));
        symbols.Declare(new FunctionSymbol("Year", typeof(long), [typeof(object)], XpTypeSymbol.FromClr(typeof(long)), [XpTypeSymbol.Variant]));
        symbols.Declare(new FunctionSymbol("IsList", typeof(bool), [typeof(object)], XpTypeSymbol.FromClr(typeof(bool)), [XpTypeSymbol.Variant]));
        symbols.Declare(new FunctionSymbol("IsUnknown", typeof(bool), [typeof(object)], XpTypeSymbol.FromClr(typeof(bool)), [XpTypeSymbol.Variant]));
        symbols.Declare(new FunctionSymbol("IsNumeric", typeof(bool), [typeof(object)], XpTypeSymbol.FromClr(typeof(bool)), [XpTypeSymbol.Variant]));
        symbols.Declare(new FunctionSymbol("IsNull", typeof(bool), [typeof(object)], XpTypeSymbol.FromClr(typeof(bool)), [XpTypeSymbol.Variant]));
        symbols.Declare(new FunctionSymbol("RegexMatch", typeof(object), [typeof(object), typeof(object)], XpTypeSymbol.Variant, [XpTypeSymbol.Variant, XpTypeSymbol.Variant]));
        symbols.Declare(new FunctionSymbol("ArrayAppend", typeof(object), [typeof(object), typeof(object)], XpTypeSymbol.Variant, [XpTypeSymbol.Variant, XpTypeSymbol.Variant]));
        symbols.Declare(new FunctionSymbol("ArrayGetIndex", typeof(object), [typeof(object), typeof(object)], XpTypeSymbol.Variant, [XpTypeSymbol.Variant, XpTypeSymbol.Variant]));
        symbols.Declare(new FunctionSymbol("ArrayUnique", typeof(object), [typeof(object)], XpTypeSymbol.Variant, [XpTypeSymbol.Variant]));
        symbols.Declare(new FunctionSymbol("ArraySlice", typeof(object), [typeof(object), typeof(object)], XpTypeSymbol.Variant, [XpTypeSymbol.Variant, XpTypeSymbol.Variant]));
        symbols.Declare(new FunctionSymbol("ArraySlice", typeof(object), [typeof(object), typeof(object), typeof(object)], XpTypeSymbol.Variant, [XpTypeSymbol.Variant, XpTypeSymbol.Variant, XpTypeSymbol.Variant]));
        symbols.Declare(new FunctionSymbol("ArraySplice", typeof(object), [typeof(object), typeof(object), typeof(object)], XpTypeSymbol.Variant, [XpTypeSymbol.Variant, XpTypeSymbol.Variant, XpTypeSymbol.Variant]));
        symbols.Declare(new FunctionSymbol("ArraySplice", typeof(object), [typeof(object), typeof(object), typeof(object), typeof(object)], XpTypeSymbol.Variant, [XpTypeSymbol.Variant, XpTypeSymbol.Variant, XpTypeSymbol.Variant, XpTypeSymbol.Variant]));
        symbols.Declare(new FunctionSymbol("ArraySplice", typeof(object), [typeof(object), typeof(object), typeof(object), typeof(object), typeof(object)], XpTypeSymbol.Variant, [XpTypeSymbol.Variant, XpTypeSymbol.Variant, XpTypeSymbol.Variant, XpTypeSymbol.Variant, XpTypeSymbol.Variant]));
        for (var argumentCount = 4; argumentCount <= 16; argumentCount += 2)
            symbols.Declare(new FunctionSymbol("ArrayResize", typeof(object), Enumerable.Repeat(typeof(object), argumentCount).ToArray(), XpTypeSymbol.Variant, Enumerable.Repeat(XpTypeSymbol.Variant, argumentCount).ToArray()));
        symbols.Declare(new FunctionSymbol("Explode", typeof(object), [typeof(object), typeof(object)], XpTypeSymbol.Variant, [XpTypeSymbol.Variant, XpTypeSymbol.Variant]));
        symbols.Declare(new FunctionSymbol("FullTrim", typeof(string), [typeof(object)], XpTypeSymbol.FromClr(typeof(string)), [XpTypeSymbol.Variant]));
        // DateNumber returns the boxed XpDate runtime carrier. Keep the source
        // expression Variant so assignments/ByRef arguments to the language
        // Date type insert the normal runtime carrier conversion.
        symbols.Declare(new FunctionSymbol("DateNumber", typeof(object), [typeof(long), typeof(long), typeof(long)],
            XpTypeSymbol.Variant, [XpTypeSymbol.FromClr(typeof(long)), XpTypeSymbol.FromClr(typeof(long)), XpTypeSymbol.FromClr(typeof(long))]));
        symbols.Declare(new VariableSymbol("Debugger", typeof(object), XpTypeSymbol.User("Debugger")));
        symbols.Declare(new FunctionSymbol("Debugger.Print", typeof(void), [typeof(object)], null, [XpTypeSymbol.Variant])
        { NativeTargetName = "XPScriptDebugRuntime.Print" });
        symbols.Declare(new FunctionSymbol("Debugger.UpdateVar", typeof(void), [typeof(string), typeof(object)], null,
            [XpTypeSymbol.FromClr(typeof(string)), XpTypeSymbol.Variant]) { NativeTargetName = "XPScriptDebugRuntime.UpdateDebuggerVar" });
        symbols.Declare(new PropertySymbol("Date.OSDateFormatting", typeof(string), XpTypeSymbol.FromClr(typeof(string))));
        symbols.Declare(new PropertySymbol("Date.OSTimeFormatting", typeof(string), XpTypeSymbol.FromClr(typeof(string))));
        symbols.Declare(new FunctionSymbol("Date.Adjust", typeof(object),
            [typeof(long), typeof(long), typeof(long), typeof(long), typeof(long), typeof(long)],
            XpTypeSymbol.User("Date"),
            [XpTypeSymbol.FromClr(typeof(long)), XpTypeSymbol.FromClr(typeof(long)), XpTypeSymbol.FromClr(typeof(long)),
             XpTypeSymbol.FromClr(typeof(long)), XpTypeSymbol.FromClr(typeof(long)), XpTypeSymbol.FromClr(typeof(long))]));
        symbols.Declare(new FunctionSymbol("Date.Difference", typeof(double), [typeof(object)],
            XpTypeSymbol.FromClr(typeof(double)), [XpTypeSymbol.User("Date")]));
        symbols.Declare(new FunctionSymbol("Format", typeof(object), [typeof(object)], XpTypeSymbol.Variant, [XpTypeSymbol.Variant]));
        symbols.Declare(new FunctionSymbol("Format", typeof(object), [typeof(object), typeof(object)], XpTypeSymbol.Variant, [XpTypeSymbol.Variant, XpTypeSymbol.Variant]));
        foreach (var (name, value) in new[] { ("Jsonelem_type_object", 1L), ("Jsonelem_type_array", 2L), ("Jsonelem_type_string", 3L), ("Jsonelem_type_number", 4L), ("Jsonelem_type_boolean", 5L), ("Jsonelem_type_utf8_bytearray", 6L), ("Jsonelem_type_empty", 64L) })
            symbols.Declare(new VariableSymbol(name, typeof(long), XpTypeSymbol.FromClr(typeof(long))));
        foreach (var name in new[] { "Date", "Date$", "Format$", "ChDrive", "Erase" })
            symbols.Declare(new FunctionSymbol(name, typeof(object), [typeof(object)], XpTypeSymbol.Variant, [XpTypeSymbol.Variant]));
        symbols.Declare(new FunctionSymbol("JsonParse", typeof(object), [typeof(object)], XpTypeSymbol.Variant, [XpTypeSymbol.Variant])
        { NativeTargetName = "XPScriptNativeJson.Parse" });
        symbols.Declare(new FunctionSymbol("Date", typeof(object), [], XpTypeSymbol.Variant, []));
        symbols.Declare(new FunctionSymbol("Date$", typeof(object), [], XpTypeSymbol.Variant, []));
        symbols.Declare(new FunctionSymbol("Now", typeof(object), [], XpTypeSymbol.Variant, []));
        symbols.Declare(new FunctionSymbol("InputBox", typeof(object), [typeof(object)], XpTypeSymbol.Variant, [XpTypeSymbol.Variant]));
        symbols.Declare(new FunctionSymbol("InputBox", typeof(object), [typeof(object), typeof(object)], XpTypeSymbol.Variant, [XpTypeSymbol.Variant, XpTypeSymbol.Variant]));
        symbols.Declare(new FunctionSymbol("InputBox", typeof(object), [typeof(object), typeof(object), typeof(object)], XpTypeSymbol.Variant, [XpTypeSymbol.Variant, XpTypeSymbol.Variant, XpTypeSymbol.Variant]));
        var moduleInitializerAssignments = new List<string>();
        var moduleInitializerEmitter = new BoundExpressionEmitter();
        var moduleFieldsByName = moduleFieldStorage.ToDictionary(field => field.Symbol.Name, StringComparer.OrdinalIgnoreCase);
        var moduleFieldSources = new Dictionary<ModuleFieldDeclaratorSyntax, (string SourcePath, string Source)>(ReferenceEqualityComparer.Instance);
        foreach (var fragment in sourcePackageSyntax.SourceFragments)
            foreach (var declarator in fragment.Syntax.Declarations.OfType<ModuleFieldDeclarationSyntax>().SelectMany(item => item.Fields))
                moduleFieldSources[declarator] = (fragment.SourcePath, fragment.Source);
        foreach (var moduleFieldDeclaration in packageDeclarations.OfType<ModuleFieldDeclarationSyntax>())
        foreach (var declarator in moduleFieldDeclaration.Fields)
        {
            if (declarator.Initializer is null || !moduleFieldsByName.TryGetValue(declarator.Identifier.Text, out var field)) continue;
            var initializerSource = moduleFieldSources.TryGetValue(declarator, out var owner)
                ? owner
                : (SourcePath: sourcePath, Source: fullSource);
            string initializer;
            if (field.Symbol.TypedInitializerLiteral is { } literal)
                initializer = literal;
            else
            {
                var binder = new ExpressionBinder(symbols);
                var bound = binder.Bind(declarator.Initializer);
                if (binder.Diagnostics.Count > 0)
                    throw SyntaxDiagnosticException(binder.Diagnostics[0], initializerSource.SourcePath,
                        initializerSource.Source, initializerSource.Source);
                if (bound.Type == typeof(void))
                    throw MappedDiagnostic(declarator.Initializer.Span, initializerSource.SourcePath, initializerSource.Source,
                        $"Module initializer for '{declarator.Identifier.Text}' must produce a value.",
                        CompilerDiagnosticCodes.TypeMismatch);
                if (field.Symbol.HasTypedStorage &&
                    AstNotesRuntimeSurfaceSupport.IsTypedLocalType(field.Symbol.SemanticType?.Name ?? string.Empty) &&
                    !symbols.ClassifyConversion(bound.SemanticType, field.Symbol.SemanticType!).IsIdentity)
                    throw MappedDiagnostic(declarator.Initializer.Span, initializerSource.SourcePath, initializerSource.Source,
                        $"Module initializer for Notes field '{declarator.Identifier.Text}' must return '{field.Symbol.SemanticType!.Name}'.",
                        CompilerDiagnosticCodes.TypeMismatch);
                if (field.Symbol.HasTypedStorage &&
                    !AstNotesRuntimeSurfaceSupport.IsTypedLocalType(field.Symbol.SemanticType?.Name ?? string.Empty) &&
                    !symbols.ClassifyConversion(bound.SemanticType, field.Symbol.SemanticType!).IsImplicit)
                    throw MappedDiagnostic(declarator.Initializer.Span, initializerSource.SourcePath, initializerSource.Source,
                        $"Cannot assign {bound.SemanticType.Name} to {field.Symbol.SemanticType!.Name}.",
                        CompilerDiagnosticCodes.TypeMismatch);
                initializer = moduleInitializerEmitter.Emit(bound);
            }
            moduleInitializerAssignments.Add($"{field.Symbol.Name} = {initializer};");
        }
        var usesApplication = AstApplicationSupport.UsesApplication(runtimeSyntax);
        var isMauiWindowsTarget = string.Equals(destination, "maui-windows", StringComparison.OrdinalIgnoreCase);
        var reportsConsoleErrors = !emitSourceOnly && generatedSourceTransform is null &&
            runtimeIdentifier is not ("android-arm64" or "android-x64") && !isMauiWindowsTarget;
        var guardPlainMain = reportsConsoleErrors && !usesApplication && !runtimeFeatures.Ui &&
            sub is not null && sub.Identifier.Text.Equals("Main", StringComparison.OrdinalIgnoreCase) && sub.Parameters.Count == 0;
        var usesSqlite = AstSqliteSupport.Uses(runtimeSyntax);
        var usesMySql = AstMySqlSupport.Uses(runtimeSyntax);
        var usesHttpDatabase = AstHttpDatabaseSupport.Uses(runtimeSyntax);
        var usesMsSql = AstMsSqlSupport.Uses(runtimeSyntax);
        var usesSupabase = AstSupabaseSupport.Uses(runtimeSyntax);
        var usesDatabaseAttachments = AstHttpDatabaseSupport.UsesAttachments(runtimeSyntax);
        var usesDatabaseDynamicRuntime = usesSqlite || usesMySql || usesHttpDatabase || usesMsSql || usesSupabase ||
            usesDatabaseAttachments;
        if (usesApplication || guardPlainMain)
            foreach (var mainSymbol in symbols.LookupAll("Main").OfType<FunctionSymbol>())
                mainSymbol.NativeTargetName = usesApplication ? "__xps_application_main" : "__xps_console_main";
        symbols.Declare(new VariableSymbol("RequestScope", typeof(object), XpTypeSymbol.Variant));
        symbols.Declare(new VariableSymbol("Err", typeof(object), XpTypeSymbol.Variant));
        symbols.Declare(new VariableSymbol("Erl", typeof(object), XpTypeSymbol.Variant));
        // Bind class bodies before module entry points so body diagnostics are
        // not masked by a later overload error in Main. Cache the emitted
        // members so constructors and accessors are not emitted twice.
        foreach (var arity in typeArrayFields.Values.SelectMany(fields => fields.Values)
                     .Where(field => !field.IsDynamic).Select(field => 2 + field.Rank * 2).Distinct())
            DeclareNativeStatic(symbols, "XPTypeArrayRuntime.Create", Enumerable.Repeat(typeof(object), arity).ToArray(), "XPTypeArrayRuntime.Create");
        var emittedClassMembers = unit.Declarations.OfType<ClassDeclarationSyntax>().ToDictionary(
            classDeclaration => classDeclaration.Identifier.Text,
            classDeclaration => AstClassMethodSupport.Emit(classDeclaration, symbols, sourcePath, fullSource, includeResult.Map,
                fieldsByClass[classDeclaration.Identifier.Text], classDeclarations, optionBase, classSourceContexts),
            StringComparer.OrdinalIgnoreCase);
        // Bind every procedure in its own scope; declarations are registered
        // before bodies so forward calls and recursion see real signatures.
        var methods = new List<BoundMethodDefinition>();
        var methodSources = new Dictionary<BoundMethodDefinition, (string Source, string SourcePath, SourceMap SourceMap)>();
        var procedureSources = new Dictionary<SyntaxNode, (string Source, string SourcePath, SourceMap SourceMap)>(ReferenceEqualityComparer.Instance);
        foreach (var fragment in sourcePackageSyntax.SourceFragments)
            foreach (var procedure in fragment.Syntax.Declarations.Where(item => item is SubDeclarationSyntax or FunctionDeclarationSyntax))
                procedureSources[procedure] = (fragment.Source, fragment.SourcePath,
                    new SourceMap(fragment.Source.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n').Split('\n')
                        .Select((line, index) => new SourceMap.Location(fragment.SourcePath, index + 1, line)).ToArray()));
        // Keep module/class declarations in the semantic cache context, but
        // remove procedure bodies so an unrelated edit does not invalidate
        // every procedure in the compilation unit.
        var semanticContextBuilder = new StringBuilder();
        foreach (var fragment in sourcePackageSyntax.SourceFragments)
        {
            var fragmentContext = new StringBuilder(fragment.Source);
            foreach (var procedure in fragment.Syntax.Declarations.Where(item => item is SubDeclarationSyntax or FunctionDeclarationSyntax))
            {
                var span = procedure.Span;
                if (span.Start < 0 || span.End > fragmentContext.Length) continue;
                for (var index = span.Start; index < span.End; index++)
                    if (fragmentContext[index] is not '\r' and not '\n') fragmentContext[index] = ' ';
            }
            semanticContextBuilder.Append("\n// SOURCE:").Append(fragment.SourcePath).Append('\n').Append(fragmentContext);
        }
        if (semanticContextBuilder.Length == 0)
            semanticContextBuilder.Append(source);
        // Declaration-level preprocessing can blank the source prefix before
        // the parser sees it. Preserve module constants from the preprocessed
        // full source explicitly so their consumers invalidate correctly.
        foreach (var fragment in sourcePackageSyntax.SourceFragments)
        foreach (var moduleConstant in fragment.Syntax.Declarations.OfType<ApplicationConstDeclarationSyntax>()
                     .Where(declaration => declaration.Identifier is not null && declaration.Value is not null))
            semanticContextBuilder.Append("\n// MODULE-CONST:").Append(fragment.SourcePath).Append(':')
                .Append(moduleConstant.Identifier!.Text).Append('=').Append(moduleConstant.Value);
        var semanticContext = semanticContextBuilder.ToString();
        // Reserve a generated result name against every source identifier,
        // including parameters and declarations not yet bound.
        var identifiers = new Lexer(source).Lex().Select(token => token.Text).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var resultName = "__xpsFunctionResult";
        while (identifiers.Contains(resultName)) resultName += "_";
        foreach (var item in packageDeclarations.Where(item => item is SubDeclarationSyntax or FunctionDeclarationSyntax))
        {
            var procedureSub = item as SubDeclarationSyntax;
            var procedureFunction = item as FunctionDeclarationSyntax;
            var procedureParameters = procedureSub?.Parameters ?? procedureFunction!.Parameters;
            (string Source, string SourcePath, SourceMap SourceMap) procedureSource =
                procedureSources.TryGetValue(item, out var ownedProcedureSource)
                    ? ownedProcedureSource
                    : (source, sourcePath, includeResult.Map);
            ValidateOptionalDeclarations(procedureParameters, procedureSource.SourcePath, procedureSource.Source);
            var scope = symbols.CreateChildScope();
            var parameters = procedureParameters.Select(parameter =>
            {
                var semanticType = ResolveParameterType(parameter, symbols);
                var runtimeType = parameter.IsArray ? typeof(Array) : semanticType.RuntimeType;
                return new ParameterSymbol(parameter.Identifier.Text, runtimeType, parameter.IsByRef, semanticType)
                {
                    IsUserDefinedValueType = symbols.TryLookup(semanticType.Name, out var parameterType) &&
                        parameterType is TypeSymbol { IsUserDefinedValueType: true }
                };
            }).ToArray();
            foreach (var parameter in parameters) scope.Declare(parameter);
            var semanticReturnType = procedureFunction is null ? null : AstClassMethodSupport.DeclaredType(procedureFunction.ReturnType, symbols, procedureFunction.Identifier.Text);
            var returnType = semanticReturnType?.RuntimeType ?? typeof(void);
            var result = procedureFunction is null ? null : new LocalSymbol(resultName, returnType, semanticReturnType);
            var procedureStatements = procedureSub?.Statements ?? procedureFunction!.Statements;
            var bound = BindProcedure(procedureStatements, scope, parameters,
                semanticReturnType, procedureFunction?.Identifier.Text, result,
                (procedureSub?.Identifier.Text ?? procedureFunction!.Identifier.Text).ToUpperInvariant() +
                "(" + string.Join(",", parameters.Select(parameter => (parameter.IsByRef ? "ref:" : "value:") + parameter.Type.FullName + ":" + parameter.SemanticType?.Name)) + ")",
                procedureSource.SourcePath, procedureSource.Source, procedureSource.Source, allowDynamicConversions: allowDynamicMembers,
                dependencies: includeResult.Dependencies, semanticContext: semanticContext, optionBase: optionBase,
                typeArrayFields: typeArrayFields, userDefinedValueTypes: userDefinedValueTypes);
            var name = procedureSub?.Identifier.Text ?? procedureFunction!.Identifier.Text;
            // Roslyn's console entry point is case-sensitive; XPscript is not.
            if (name.Equals("Main", StringComparison.OrdinalIgnoreCase) && parameters.Length == 0)
                name = "Main";
            if (usesApplication && name.Equals("Main", StringComparison.OrdinalIgnoreCase))
                name = "__xps_application_main";
            else if (guardPlainMain && name.Equals("Main", StringComparison.OrdinalIgnoreCase))
                name = "__xps_console_main";
            else if (isMauiWindowsTarget && name.Equals("Main", StringComparison.OrdinalIgnoreCase))
                name = "__xps_user_main";
            else if (sourcePackageSyntax.TopLevelStatements.Count > 0 && name.Equals("Main", StringComparison.OrdinalIgnoreCase))
                name = "__xps_user_main";
            methods.Add(new BoundMethodDefinition(name, returnType, parameters, bound, false, semanticReturnType));
            methodSources[methods[^1]] = procedureSource;
            var defaults = new BoundExpression?[parameters.Length];
            // Defaults are expressions in the procedure's declaration scope:
            // an earlier parameter may be referenced, while locals and later
            // parameters remain unavailable at declaration time.
            var defaultBinder = new ExpressionBinder(scope);
            for (var i = 0; i < parameters.Length; i++)
            {
                if (!procedureParameters[i].IsOptional) continue;
                var type = parameters[i].SemanticType ?? XpTypeSymbol.FromClr(parameters[i].Type);
                var value = procedureParameters[i].DefaultValue is { } syntax
                    ? defaultBinder.Bind(syntax)
                    : new BoundLiteralExpression(type.IsArray ? null : parameters[i].Type == typeof(string) ? "" :
                        parameters[i].Type.IsValueType ? Activator.CreateInstance(parameters[i].Type) : null, parameters[i].Type, type);
                if (defaultBinder.Diagnostics.Count > 0)
                    throw SyntaxDiagnosticException(defaultBinder.Diagnostics[0], procedureSource.SourcePath,
                        procedureSource.Source, procedureSource.Source);
                var conversion = scope.ClassifyConversion(value.SemanticType, type);
                if (!conversion.IsImplicit)
                    throw MappedDiagnostic(procedureParameters[i].Span, procedureSource.SourcePath, procedureSource.Source,
                        $"Default value for Optional parameter '{parameters[i].Name}' is incompatible with its type.",
                        CompilerDiagnosticCodes.TypeMismatch);
                defaults[i] = conversion.IsIdentity ? value : new BoundConversionExpression(value, type, conversion) { Span = value.Span };
            }
            // Forwarding methods have real bodies and call the full signature;
            // they never manufacture a default return or skip procedure work.
            for (var count = parameters.Length - 1; count >= 0 && procedureParameters[count].IsOptional; count--)
                methods.Add(OptionalCallLowering.Forward(name, returnType, parameters, defaults, count));
            foreach (var forwarding in methods.Where(method => method.IsOptionalForwarding &&
                         method.Name.Equals(name, StringComparison.OrdinalIgnoreCase) &&
                         method.Parameters.Count < parameters.Length && !methodSources.ContainsKey(method)))
                methodSources[forwarding] = procedureSource;
        }
        var topLevelMethodName = "__xps_module_main";
        var topLevelMethodNames = new List<string>();
        if (sourcePackageSyntax.TopLevelStatements.Count > 0)
        {
            var topScope = symbols.CreateChildScope();
            var statementSources = sourcePackageSyntax.OrderedTopLevelStatements
                .Select(topLevel => (Statement: topLevel.Statement,
                    Owner: topLevelStatementSources.TryGetValue(topLevel.Statement, out var owner)
                        ? owner
                        : (Source: source, SourcePath: sourcePath, SourceMap: includeResult.Map)))
                .ToArray();
            var boundTopLevelStatements = new List<BoundStatement>();
            for (var start = 0; start < statementSources.Length;)
            {
                var owner = statementSources[start].Owner;
                var end = start + 1;
                while (end < statementSources.Length &&
                       string.Equals(statementSources[end].Owner.SourcePath, owner.SourcePath, StringComparison.OrdinalIgnoreCase) &&
                       string.Equals(statementSources[end].Owner.Source, owner.Source, StringComparison.Ordinal))
                    end++;
                var statements = statementSources[start..end].Select(item => item.Statement).ToArray();
                var bound = BindProcedure(statements, topScope, [], null, null, null,
                    "MODULE(" + owner.SourcePath + ")", owner.SourcePath, owner.Source, owner.Source,
                    allowDynamicConversions: allowDynamicMembers, dependencies: includeResult.Dependencies,
                    semanticContext: semanticContext, optionBase: optionBase,
                    typeArrayFields: typeArrayFields, userDefinedValueTypes: userDefinedValueTypes);
                var methodNameForOwner = topLevelMethodNames.Count == 0 ? topLevelMethodName : topLevelMethodName + "_" + topLevelMethodNames.Count;
                topLevelMethodNames.Add(methodNameForOwner);
                var topMethod = new BoundMethodDefinition(methodNameForOwner, typeof(void), [], bound);
                methods.Add(topMethod);
                methodSources[topMethod] = owner;
                start = end;
            }
        }
        phaseTiming.Mark("binding");
        var methodName = sub?.Identifier.Text ?? function?.Identifier.Text ?? topLevelMethodName;
        var usesMacDesktopUi = runtimeFeatures.Ui &&
            AstRuntimeFeatureSupport.HasIdentifierIncludingTopLevel(runtimeSyntax, "UIForm") &&
            methodName.Equals("Main", StringComparison.OrdinalIgnoreCase) &&
            methods.Any(method => method.Name.Equals("Main", StringComparison.OrdinalIgnoreCase) && method.Parameters.Count == 0);
        if (usesMacDesktopUi)
            methods = methods.Select(method => method.Name.Equals("Main", StringComparison.OrdinalIgnoreCase) && method.Parameters.Count == 0
                ? method with { Name = "__xps_ui_main" }
                : method).ToList();
        string body;
        try
        {
            body = new BoundCompilationUnitEmitter().EmitMembersWithSourceTracking(methods, source, sourcePath, includeResult.Map, methodSources);
        }
        catch (BoundEmissionException ex)
        {
            var span = ex.Span ?? sub?.Span ?? function?.Span ?? new TextSpan(0, 0);
            throw MappedDiagnosticFromTransformed(span, sourcePath, source, fullSource, ex.Message, CompilerDiagnosticCodes.InvalidSyntax, "emission");
        }
        if (moduleInitializerEmitter.ByRefCallHelpers.Count > 0)
            body += Environment.NewLine + string.Join(Environment.NewLine, moduleInitializerEmitter.ByRefCallHelpers);
        var moduleFields = string.Join(Environment.NewLine, moduleFieldStorage.Select(field => field.Declaration));
        moduleFields += Environment.NewLine + string.Join(Environment.NewLine, allConstants
            .Select(constant => $"    public static dynamic {constant.Name} = {ToCSharpLiteral(constant.Value.Trim())};"));
        moduleFields += Environment.NewLine + string.Join(Environment.NewLine, enumDeclarations
            .SelectMany(enumDeclaration => EnumMembers(enumDeclaration)
                .Select(member => (member.Name, member.Value)))
            .GroupBy(member => member.Name, StringComparer.OrdinalIgnoreCase)
            .Select(group => group.First())
            .Select(member => $"    public static dynamic {EscapeCSharpIdentifier(member.Name)} = {member.Value};"));
        moduleFields += Environment.NewLine + string.Join(Environment.NewLine,
            enumDeclarations.Select(enumDeclaration => $"    public static Xp{enumDeclaration.Identifier.Text} {enumDeclaration.Identifier.Text} = new Xp{enumDeclaration.Identifier.Text}();"));
        moduleFields += Environment.NewLine + string.Join(Environment.NewLine, moduleArrayDeclarations
            .Select(field => $"    public static System.Array {field.Identifier.Text} = {ModuleArrayInitializer(field.ArrayBounds, field.TypeIdentifier!.Text)};"));
        moduleFields += Environment.NewLine + "    public static long Jsonelem_type_object = 1L, Jsonelem_type_array = 2L, Jsonelem_type_string = 3L, Jsonelem_type_number = 4L, Jsonelem_type_boolean = 5L, Jsonelem_type_utf8_bytearray = 6L, Jsonelem_type_empty = 64L;";
        const string consoleErrorHandler = """
             catch (Exception ex)
            {
                global::System.Console.Error.WriteLine(global::System.Environment.GetEnvironmentVariable("XPSCRIPT_RUNTIME_DEBUG") == "1" ? ex.ToString() : "error: " + ex.Message);
                global::System.Environment.ExitCode = 1;
            }
            """;
        var applicationMain = methods.Any(m => m.Name == "__xps_application_main" && m.Parameters.Count == 0 && m.ReturnType == typeof(void))
            ? "__xps_application_main();" : "";
        var userMainCall = methods.Any(method => method.Name == "__xps_user_main" && method.Parameters.Count == 0 && method.ReturnType == typeof(void))
            ? "__xps_user_main();" : "";
        var rootBytes = File.ReadAllBytes(sourcePath);
        var charsetName = physicalSyntaxFiles.FirstOrDefault(file => Path.GetFullPath(file.Path).Equals(Path.GetFullPath(sourcePath), StringComparison.OrdinalIgnoreCase))?.Syntax?.CharsetDeclaration?.Name
            ?? "utf-8";
        var charsetInitialization = "XPScriptRuntime.SetCharset(" + Microsoft.CodeAnalysis.CSharp.SymbolDisplay.FormatLiteral(charsetName, true) + ");";
        var applicationMainWithCompletion = "try { " + applicationMain + " } finally { XPScriptDebugRuntime.Complete(); }";
        var moduleMainCall = string.Join(" ", topLevelMethodNames.Select(name => name + "();"));
        var entryPoint = isMauiWindowsTarget
            ? "public static void __xps_maui_start() { " + charsetInitialization + " XPScriptRuntime.SetArgs(global::System.Array.Empty<string>()); " + moduleMainCall + " " + (methods.Any(method => method.Name == "__xps_user_main" && method.Parameters.Count == 0 && method.ReturnType == typeof(void)) ? "__xps_user_main();" : string.Empty) + " }"
            : usesMacDesktopUi
            ? "public static void Main() { try { if (OperatingSystem.IsMacOS()) { var host = Type.GetType(\"XPScript.UI.Desktop.DesktopFormLifecycleHost, XPScript.UI.Desktop\", throwOnError: true)!; host.GetMethod(\"RunMacOS\")!.Invoke(null, new object[] { (Action)__xps_ui_main }); } else __xps_ui_main(); } finally { XPScriptDebugRuntime.Complete(); } }"
            : usesApplication
            ? "public static void Main(string[] args) { " + charsetInitialization + " XPScriptRuntime.SetArgs(args); XPScriptApplicationRuntime.SetArgs(args); " +
                (reportsConsoleErrors ? "try { " + moduleMainCall + " " + applicationMainWithCompletion + " } " + consoleErrorHandler : moduleMainCall + " " + applicationMainWithCompletion) + " }"
            : guardPlainMain
            ? "public static void Main() { " + charsetInitialization + " try { try { " + moduleMainCall + " __xps_console_main(); } finally { XPScriptDebugRuntime.Complete(); } } " + consoleErrorHandler + " }"
            : isMauiWindowsTarget ? string.Empty
            : methodName.Equals("Main", StringComparison.OrdinalIgnoreCase) && moduleMainCall.Length == 0 ? string.Empty
            : moduleMainCall.Length > 0 ? "public static void Main() { " + charsetInitialization + " try { try { " + moduleMainCall + " " + userMainCall + " } finally { XPScriptDebugRuntime.Complete(); } } " + consoleErrorHandler + " }"
            : "    public static void Main() { }\n";
        var androidEntryPoint = runtimeIdentifier is "android-arm64" or "android-x64"
            ? usesApplication
                ? "public static void __xps_android_entry(string[] args) { XPScriptRuntime.SetArgs(args); XPScriptApplicationRuntime.SetArgs(args); " +
                    "try { " + moduleMainCall + " " + applicationMainWithCompletion + " } finally { XPScriptDebugRuntime.Complete(); } }"
                : $"public static void __xps_android_entry(string[] args) {{ XPScriptRuntime.SetArgs(args); try {{ {moduleMainCall} {methodName}(); }} finally {{ XPScriptDebugRuntime.Complete(); }} }}"
            : string.Empty;
        var optionCompareNoCase = runtimeSyntax.Declarations.OfType<OptionCompareDeclarationSyntax>().Any(option => option.IsNoCase);
        var finalizerTestMode = string.Equals(Environment.GetEnvironmentVariable("XPSCRIPT_AST_FINALIZER_TEST"), "1", StringComparison.Ordinal);
        var startupStatements = new List<string>();
        startupStatements.Add(charsetInitialization);
        if (AstRuntimeFeatureSupport.HasIdentifierIncludingTopLevel(runtimeSyntax, "XPImage") || AstSpreadsheetSupport.UsesSpreadsheet(runtimeSyntax))
            startupStatements.Add("XPScriptFileSystemRuntime.SetScriptDirectory(" + Microsoft.CodeAnalysis.CSharp.SymbolDisplay.FormatLiteral(Path.GetDirectoryName(Path.GetFullPath(sourcePath))!, true) + ");");
        if (finalizerTestMode) startupStatements.Add("AstFinalizerTestHook.Enable();");
        startupStatements.AddRange(moduleInitializerAssignments);
        var staticProgramConstructor = startupStatements.Count == 0
            ? string.Empty
            : $"static Program() {{ {string.Join(" ", startupStatements)} }}";
        var userClassSupport = string.Join(Environment.NewLine, unit.Declarations.OfType<ClassDeclarationSyntax>().Select(classDeclaration =>
        {
            var fields = string.Join(" ", classDeclaration.Members.OfType<FieldDeclarationSyntax>().Select(field =>
            {
                var fieldType = field.IsArray
                    ? XpTypeSymbol.ArrayOf(AstClassMethodSupport.DeclaredType(field.Type, symbols), field.ArrayRank)
                    : AstClassMethodSupport.DeclaredType(field.Type, symbols);
                var initializer = fieldType.RuntimeType == typeof(string) ? "string.Empty" : "default!";
                var visibility = field.Visibility?.Kind == SyntaxKind.PrivateKeyword ? "private" : "public";
                var jsonAttribute = field.JsonNameAttribute is null
                    ? string.Empty
                    : $"[global::System.Text.Json.Serialization.JsonPropertyNameAttribute({System.Text.Json.JsonSerializer.Serialize(field.JsonNameAttribute.Name.Value as string ?? string.Empty)})] ";
                return $"{jsonAttribute}{visibility} {BoundMethodEmitter.CSharpType(fieldType)} {field.Identifier.Text} = {initializer};";
            }));
            var properties = string.Empty; // Accessor bodies are emitted with class procedures, never fabricated auto-properties.
            var baseClause = classDeclaration.BaseType is null
                ? string.Empty
                : $" : Xp{classes[classDeclaration.BaseType.Identifier.Text].Identifier.Text}";
            var imageCleanup = string.Join(" ", classDeclaration.Members.OfType<FieldDeclarationSyntax>()
                .Where(field => !field.IsArray && AstImageSupport.IsImage(field.Type.Identifier.Text))
                .Select(field => $"AstImageScope.StoreField(ref this.{field.Identifier.Text}, null);"));
            var finalizerIdField = finalizerTestMode ? "private readonly string __xps_finalizer_id = System.Guid.NewGuid().ToString(\"N\");" : string.Empty;
            var gcCleanup = finalizerTestMode
                ? $"~Xp{classDeclaration.Identifier.Text}() {{ AstFinalizerTestHook.Record(\"{classDeclaration.Identifier.Text}\", __xps_finalizer_id); {imageCleanup} }}"
                : imageCleanup.Length == 0
                    ? string.Empty
                    : $"~Xp{classDeclaration.Identifier.Text}() {{ {imageCleanup} }}";
            var explicitCleanup = imageCleanup.Length == 0
                ? string.Empty
                : imageCleanup + " System.GC.SuppressFinalize(this);";
            var delete = classDeclaration.BaseType is null
                ? "private bool __xps_delete_started; " + $"public virtual void Delete() {{ if (__xps_delete_started) return; __xps_delete_started = true; {explicitCleanup} }}"
                : "private bool __xps_delete_started; " + $"public override void Delete() {{ if (__xps_delete_started) return; __xps_delete_started = true; {explicitCleanup} base.Delete(); }}";
            var memberBodies = emittedClassMembers[classDeclaration.Identifier.Text];
            if (classDeclaration.Members.OfType<DestructorDeclarationSyntax>().Any())
            {
                var cleanup = classDeclaration.BaseType is null ? explicitCleanup
                    : $"try {{ {explicitCleanup} }} finally {{ base.Delete(); }}";
                delete = "private bool __xps_destructor_started; public " + (classDeclaration.BaseType is null ? "virtual" : "override") + " void Delete() { " +
                    "if (__xps_destructor_started) return; __xps_destructor_started = true; " +
                    $"try {{ __xps_destructor_body(); }} finally {{ {cleanup} }} }}";
            }
            // Script classes are assembly-local implementation types, like the native
            // runtime types exposed by their fields and accessor signatures.
            var constructorBody = AstClassConstructorSupport.Emit(classDeclaration, symbols, sourcePath, fullSource, classSourceContexts);
            // Non-virtual cleanup is bound to the constructor's completed ancestry;
            // never dispatch Delete or a not-yet-initialized derived override here.
            var constructionCleanup = classDeclaration.BaseType is null
                ? $"protected void __xps_cleanup_failed_construction() {{ {imageCleanup} System.GC.SuppressFinalize(this); }}"
                : $"protected new void __xps_cleanup_failed_construction() {{ try {{ {imageCleanup} }} finally {{ base.__xps_cleanup_failed_construction(); }} }}";
            return $"internal class Xp{classDeclaration.Identifier.Text}{baseClause} {{ {finalizerIdField} {fields} {properties} {gcCleanup} {constructorBody} {constructionCleanup} {delete} {memberBodies} }}";
        }));
        // A class must be represented by the AST declaration model. A regex
        // fallback would silently emit an incomplete type and bypass binding,
        // inheritance validation, lifecycle handling and source diagnostics.
        if (userClassSupport.Length == 0 && unit.Declarations.OfType<ClassDeclarationSyntax>().Any())
            throw MappedDiagnostic(new TextSpan(0, 0), sourcePath, fullSource,
                "Class declarations must be represented by the AST compiler.", "XPS3001", "ast");
        var classSupport = "namespace __xps_user_classes { using static global::Program; " + userClassSupport + " }" + Environment.NewLine;
        if (finalizerTestMode)
            classSupport = "internal static class AstFinalizerTestHook { private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, int> Counts = new(); private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, byte> Seen = new(); public static void Enable() { System.Console.WriteLine(\"AST_FINALIZER_SEAM_ENABLED\"); } public static void Record(string className, string instanceId) { var count = Counts.AddOrUpdate(className, 1, (_, current) => current + 1); var duplicate = !Seen.TryAdd(instanceId, 0); System.Console.WriteLine(\"AST_FINALIZER_TEST_MARKER=\" + className + \";count=\" + count + \";duplicate=\" + (duplicate ? 1 : 0)); } }" + Environment.NewLine + classSupport;
        classSupport += Environment.NewLine + string.Join(Environment.NewLine, enumDeclarations.Select(enumDeclaration =>
            {
                var values = EnumMembers(enumDeclaration)
                    .Select(value => $"public Xp{enumDeclaration.Identifier.Text} {EscapeCSharpIdentifier(value.Name)} => new({value.Value});");
                return $"public sealed class Xp{enumDeclaration.Identifier.Text} {{ public long Value {{ get; }} public Xp{enumDeclaration.Identifier.Text}() {{ }} private Xp{enumDeclaration.Identifier.Text}(long value) => Value = value; public static implicit operator Xp{enumDeclaration.Identifier.Text}(int value) => new(value); public static implicit operator Xp{enumDeclaration.Identifier.Text}(long value) => new(value); {string.Join(" ", values)} public override string ToString() => Value.ToString(System.Globalization.CultureInfo.InvariantCulture); }}";
            }));
        var nativeCode = nativeDeclarations.Count == 0 ? string.Empty : "internal static class XPNativeDeclarations {" + Environment.NewLine + string.Join(Environment.NewLine, nativeDeclarations.Select(native =>
        {
            var nativeReturn = NativeCSharpType(native.ReturnType);
            var rawParameters = string.Join(", ", native.Parameters.Select((parameter, index) =>
                $"{NativeCSharpType(native.ParameterType(parameter))} p{index}"));
            var wrapperParameters = string.Join(", ", native.Parameters.Select((parameter, index) => $"object? p{index}"));
            var rawArguments = string.Join(", ", native.Parameters.Select((parameter, index) =>
                NativeConversion(native.ParameterType(parameter), $"p{index}")));
            var applicationLocal = NativeDependencyPackager.IsApplicationLocalPath(native.Library);
            var libraryName = applicationLocal ? NativeDependencyPackager.PortableFileName(native.Library) : native.Library;
            var library = libraryName.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("\"", "\\\"", StringComparison.Ordinal);
            var alias = native.Alias.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("\"", "\\\"", StringComparison.Ordinal);
            var wrapperReturn = nativeReturn;
            var invocation = $"__{native.Name}({rawArguments})";
            var charset = native.Unicode ? "Unicode" : "Ansi";
            var ensureLocalLibrary = applicationLocal
                ? $"XPNativeInteropRuntime.EnsureApplicationLocalLibrary(\"{library}\"); "
                : string.Empty;
            return $"[System.Runtime.InteropServices.DllImport(\"{library}\", EntryPoint = \"{alias}\", CharSet = System.Runtime.InteropServices.CharSet.{charset})] private static extern {nativeReturn} __{native.Name}({rawParameters}); public static {wrapperReturn} {native.Name}({wrapperParameters}) {{ {ensureLocalLibrary}{(wrapperReturn == "void" ? invocation + ";" : "return " + invocation + ";")} }}";
        })) + Environment.NewLine + "}";
        var typeCloneSupport = userDefinedValueTypes.Count > 0
            ? BuildTypeCloneSupport(unit.Declarations.OfType<ClassDeclarationSyntax>(), userDefinedValueTypes, typeArrayFields)
            : (Dispatch: string.Empty, Cloners: string.Empty);
        var nativeInteropRuntime = nativeDeclarations.Any(native => NativeDependencyPackager.IsApplicationLocalPath(native.Library))
            ? NativeInteropRuntimeSource.Code.Replace("typeof(Script)", "typeof(Program)", StringComparison.Ordinal)
            : string.Empty;
        var generated = $$"""
using System;
using __xps_user_classes;
using System.Collections.Generic;
using System.Collections;
using System.Dynamic;
using System.Text;
using System.Globalization;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.RegularExpressions;
using System.IO;
using System.Linq;
using XpJsonDocument = XPScriptJsonDocument;
using XpJsonObject = XPScriptJsonObject;
using XpJsonArray = XPScriptJsonArray;
using XpJsonElement = XPScriptJsonElement;
{{AstJsonRuntimeSource.Code}}
{{AstPrintFormattingRuntimeSource.Code}}
{{(usesReferenceStringRuntime ? ReferenceRuntimeExtensionsSource.Code : "")}}
{{(AstDialogSupport.UsesRuntime(runtimeSyntax) ? UIDialogRuntimeSource.Code : "")}}
{{(runtimeFeatures.Ui ? UIExtensionRuntimeSource.Code + (AstRuntimeFeatureSupport.HasIdentifierIncludingTopLevel(runtimeSyntax, "UIListView") ? UIListViewRuntimeSource.Code : "") + (usesUIFormSchema ? Environment.NewLine + UIFormValidationRuntimeSource.Code : "") : "")}}
{{(usesArchive ? ArchiveRuntimeSource.Code + ArchiveMemoryRuntimeSource.Code + ArchiveIteratorRuntimeSource.Code : "")}}
{{(usesExtendedArchive ? ArchiveExtendedReaderRuntimeSource.Code + ArchiveExtendedWriterRuntimeSource.Code + ArchiveExtendedWriterFactoryRuntimeSource.Code : "")}}
{{(usesNetworkTools ? NetworkToolsRuntimeSource.Code : "")}}
{{((usesJsonSchemaRuntime || usesUIFormSchema || usesAi) ? JsonSchemaRuntimeSource.Code : "")}}
{{AstRuntimeSource.Code}}
{{(usesNotesRuntime ? NotesRuntimeSourceBuilder.Build() : "")}}
{{OperatorArrayCompatibilityRuntimeSource.Code}}
{{VariantIndexRuntimeSource.Code}}
{{AstImageSupport.RuntimeCode(runtimeSyntax)}}
{{AstCsvSupport.RuntimeCode(runtimeSyntax)}}
{{AstXmlSupport.RuntimeCode(runtimeSyntax)}}
{{AstSpreadsheetSupport.RuntimeCode(runtimeSyntax)}}
{{AstApplicationSupport.RuntimeCode(runtimeSyntax)}}
{{(AstSystemInventorySupport.Uses(runtimeSyntax) ? SystemInventoryRuntimeSource.Code : "")}}
{{(usesDatabaseDynamicRuntime ? CaseInsensitiveDynamicObjectRuntimeSource.Code : "")}}
{{(usesSqlite ? SqliteDbRuntimeSource.Code : "")}}
{{(usesMsSql ? MsSqlDbRuntimeSource.Code : "")}}
{{(usesSupabase ? SupabaseDbRuntimeSource.Code : "")}}
{{(usesDatabaseDynamicRuntime ? DatabaseUiDataSourceRuntimeSource.Build(usesSqlite, usesMsSql, true) : "")}}
{{((usesDatabaseDynamicRuntime || usesDatabaseAttachments) ? HttpCoreRuntimeSource.Code + NativeHttpRuntimeSource.Code + HttpJsonRuntimeSource.Code + HttpDbRuntimeSource.Code + AstTlsRuntimeCode() + DatabaseAttachmentRuntimeV2Source.Build(usesSqlite, usesMsSql) + DatabaseAttachmentRuntimeV3Source.Code : "")}}
{{httpRuntimeCode}}
{{(AstNotesJsonSupport.Uses(runtimeSyntax) ? JsonHttpCompatibilityRuntimeSource.Code + (httpRuntimeCode.Contains("XPScriptTlsValidationState", StringComparison.Ordinal) || runtimeFeatures.Http ? "" : AstTlsRuntimeCode()) : "")}}
{{FileSystemPortabilityRuntimeSource.Code}}
{{XPScriptListRuntimeSource.Code}}
{{AstArrayRuntimeCode()}}
{{(userDefinedValueTypes.Count > 0 ? UdtArrayRuntimeSource.ForUserTypes(typeCloneSupport.Dispatch, typeCloneSupport.Cloners) : "")}}
{{AstFileRuntimeCode()}}
{{TextIoCompatibilityRuntimeSource.Code}}
{{AstCallbackRuntimeCode()}}
{{((runtimeFeatures.Http || usesAi) && !httpRuntimeCode.Contains("XPScriptTlsValidationState", StringComparison.Ordinal) ? AstTlsRuntimeCode() : "")}}
{{AstErrorRuntimeCode()}}
{{nativeCode}}
{{nativeInteropRuntime}}
internal static class LSCoreCompare
{
    public static bool Equal(object? left, object? right) => string.Equals(left?.ToString(), right?.ToString(), StringComparison.Ordinal);
    public static bool Between(object? value, object? low, object? high) => Convert.ToDouble(value) >= Convert.ToDouble(low) && Convert.ToDouble(value) <= Convert.ToDouble(high);
    public static bool Rel(object? value, string op, object? other) => op switch
    {
        "=" => Equal(value, other), "<>" => !Equal(value, other),
        ">" => Convert.ToDouble(value) > Convert.ToDouble(other), ">=" => Convert.ToDouble(value) >= Convert.ToDouble(other),
        "<" => Convert.ToDouble(value) < Convert.ToDouble(other), "<=" => Convert.ToDouble(value) <= Convert.ToDouble(other), _ => false
    };
}
{{ForAllRuntimeSource.Code}}
{{classSupport}}
internal sealed class LSConsoleRuntime
{
    public Action<string, bool>? AndroidLog { get; set; }

    public void WriteLine(object? value)
    {
        var text = Convert.ToString(value, CultureInfo.InvariantCulture) ?? string.Empty;
        if (AndroidLog is not null) AndroidLog(text, false);
        else System.Console.WriteLine(text);
    }

    public void Write(object? value)
    {
        var text = Convert.ToString(value, CultureInfo.InvariantCulture) ?? string.Empty;
        if (AndroidLog is not null) AndroidLog(text, false);
        else System.Console.Write(text);
    }

    public string ReadLine() => System.Console.ReadLine() ?? string.Empty;
    public void Beep() => System.Console.Beep();
}
internal static class Program
{
    {{staticProgramConstructor}}
    private static readonly bool OptionCompareNoCase = {{optionCompareNoCase.ToString().ToLowerInvariant()}};
    public static bool True = true;
    public static bool False = false;
    public static LSConsoleRuntime Console = new();
    public static string AstPrintText(object? value) => XPScriptNullRuntime.IsNull(value) ? "Variable is null" : value is ILSObjectReference reference && reference.IsNothing ? "Variable is Nothing" : value is DateTime date ? date.ToString(CultureInfo.InvariantCulture) : Convert.ToString(value, CultureInfo.InvariantCulture) ?? string.Empty;
    public sealed class XpsAstRequestScope
    {
        private readonly Dictionary<string, object?> _values = new(StringComparer.OrdinalIgnoreCase);
        public void Set(object? key, object? value) => _values[Convert.ToString(key, CultureInfo.InvariantCulture) ?? string.Empty] = value;
        public void Add(object? key, object? value) => Set(key, value);
        public object? Get(object? key) => _values.TryGetValue(Convert.ToString(key, CultureInfo.InvariantCulture) ?? string.Empty, out var value) ? value : null;
        public bool Exists(object? key) => _values.ContainsKey(Convert.ToString(key, CultureInfo.InvariantCulture) ?? string.Empty);
        public bool Remove(object? key) => _values.Remove(Convert.ToString(key, CultureInfo.InvariantCulture) ?? string.Empty);
        public void Clear() => _values.Clear();
    }
    public static XpsAstRequestScope RequestScope = new();
    public static dynamic Err => XPScriptErrorRuntime.Err;
    public static dynamic Erl => XPScriptErrorRuntime.Erl;
    public static dynamic SEARCH_BREADTH = 1723L;
    public static dynamic SEARCH_DEPTH = 1724L;
    public static dynamic Command => XPScriptRuntime.Command();
    public static dynamic Platform => System.OperatingSystem.IsAndroid() ? "Android" : System.Runtime.InteropServices.RuntimeInformation.IsOSPlatform(System.Runtime.InteropServices.OSPlatform.Windows) ? "Windows" : System.Runtime.InteropServices.RuntimeInformation.IsOSPlatform(System.Runtime.InteropServices.OSPlatform.OSX) ? "MacOS" : System.Runtime.InteropServices.RuntimeInformation.IsOSPlatform(System.Runtime.InteropServices.OSPlatform.Linux) ? "Linux" : "Unknown";
    public static dynamic CurDir => XPScriptRuntime.CurDir();
    public static string CStr(object? value) => XPScriptRuntime.CStr(value);
    public static string StrTemplate(object? template, object? values)
    {
        var items = values switch
        {
            Array array => array.Cast<object?>().ToArray(),
            IEnumerable enumerable => enumerable.Cast<object?>().ToArray(),
            _ => throw new XPScriptRuntimeException(13, "StrTemplate values must be an array or list.")
        };
        var text = CStr(template);
        text = Regex.Replace(text, @"(?<!\\)\{(\d+)\}", match =>
        {
            var index = int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture);
            if ((uint)index >= (uint)items.Length) throw new XPScriptRuntimeException(9, "StrTemplate placeholder index is outside the supplied values array.");
            return CStr(items[index]);
        });
        return text.Replace("\\{", "{", StringComparison.Ordinal).Replace("\\}", "}", StringComparison.Ordinal);
    }
    // The shared List runtime requires the date coercion entry point too.
    // Preserve existing XPscript date wrappers and numeric OLE date values.
    public static DateTime CDat(object? value)
    {
        if (value is XpDate date) return date.Value;
        if (value is DateTime dateTime) return dateTime;
        if (value is null) return new DateTime(1899, 12, 30);
        if (value is IConvertible && value is not string)
            return DateTime.FromOADate(Convert.ToDouble(value, CultureInfo.CurrentCulture));
        var text = CStr(value).Trim();
        return double.TryParse(text, System.Globalization.NumberStyles.Any, CultureInfo.CurrentCulture, out var number)
            ? DateTime.FromOADate(number) : DateTime.Parse(text, CultureInfo.CurrentCulture);
    }
    public static long LBound(object value) => LSArrayRuntime.LBound(value);
    public static long UBound(object value) => LSArrayRuntime.UBound(value);
    public static object Base64DecodeBinary(object value) => Convert.FromBase64String(CStr(value));
    public static void AstPrint() => Console.WriteLine("AST_XPS_COMPILE_OK");
    public static long[] Array(long first, long second) => [first, second];
    public static object[] Array(object first, object second) => [first, second];
    public static object[] Array(params object?[] values) => values!;
    public static long Len(object? value) => XPScriptRuntime.Len(value);
    public static long LenB(object? value) => XPScriptRuntime.LenB(value);
    public static string TypeName(object? value) => XPScriptNullRuntime.TypeName(value);
    public static string TypeOf(object? value)
    {
        if (value is null) return string.Empty;
        var name = value.GetType().Name;
        if (!name.StartsWith("XPScript", StringComparison.Ordinal)) return name;
        var suffix = name[8..];
        return suffix.StartsWith("Ai", StringComparison.Ordinal) ||
            suffix.StartsWith("Json", StringComparison.Ordinal) ||
            suffix.StartsWith("Xml", StringComparison.Ordinal) ||
            suffix.StartsWith("Csv", StringComparison.Ordinal) ||
            suffix.StartsWith("Http", StringComparison.Ordinal) ||
            suffix.StartsWith("Db", StringComparison.Ordinal) ||
            suffix.StartsWith("Archive", StringComparison.Ordinal) ||
            suffix.StartsWith("Spreadsheet", StringComparison.Ordinal) ||
            suffix.StartsWith("Worksheet", StringComparison.Ordinal) ||
            suffix.StartsWith("Cell", StringComparison.Ordinal) ||
            suffix.StartsWith("Range", StringComparison.Ordinal) ||
            suffix.StartsWith("Attachment", StringComparison.Ordinal) ||
            suffix.StartsWith("Date", StringComparison.Ordinal) ||
            suffix.StartsWith("NetworkTools", StringComparison.Ordinal)
            ? "XP" + suffix
            : suffix;
    }
    public static long FileLen(string path) => new System.IO.FileInfo(RequireExistingFilePath(path)).Length;
    public static DateTime FileDateTime(string path) => System.IO.File.GetLastWriteTime(RequireExistingFilePath(path));
    public static long GetFileAttr(object? path) => (long)System.IO.File.GetAttributes(RequireExistingFilePath(path));
    public static void SetFileAttr(object? path, object? attributes) => System.IO.File.SetAttributes(RequireExistingFilePath(path), (System.IO.FileAttributes)XPScriptRuntime.CLng(attributes));
    private static System.Collections.Generic.IEnumerator<string>? __xpsDirEnumerator;
    public static string Dir(params object?[] args)
    {
        if (args.Length > 0 && args[0] is not null)
        {
            var raw = CStr(args[0]);
            var directory = System.IO.Path.GetDirectoryName(raw);
            if (string.IsNullOrEmpty(directory)) directory = System.Environment.CurrentDirectory;
            var mask = System.IO.Path.GetFileName(raw);
            if (string.IsNullOrEmpty(mask)) mask = "*";
            __xpsDirEnumerator?.Dispose();
            __xpsDirEnumerator = System.IO.Directory.EnumerateFileSystemEntries(directory, mask)
                .Select(System.IO.Path.GetFileName).Where(value => value is not null).Cast<string>().GetEnumerator();
        }
        if (__xpsDirEnumerator is null || !__xpsDirEnumerator.MoveNext())
        {
            __xpsDirEnumerator?.Dispose();
            __xpsDirEnumerator = null;
            return string.Empty;
        }
        return __xpsDirEnumerator.Current;
    }
    public static object ReadFile(params object?[] a) => XPScriptTextFileRuntime.ReadFile(a[0], a.Length > 1 ? a[1] : null);
    public static object ReadLines(params object?[] a) => System.IO.File.ReadAllLines(RequireExistingFilePath(a[0]));
    public static object ReadBytes(params object?[] a) => System.IO.File.ReadAllBytes(RequireExistingFilePath(a[0]));
    public static object FileHash(params object?[] a) {
        using System.Security.Cryptography.HashAlgorithm h = (a.Length > 1 ? CStr(a[1]).ToUpperInvariant() : "SHA256") switch {
            "SHA384" => System.Security.Cryptography.SHA384.Create(),
            "SHA512" => System.Security.Cryptography.SHA512.Create(),
            _ => System.Security.Cryptography.SHA256.Create()
        };
        return Convert.ToHexString(h.ComputeHash(System.IO.File.ReadAllBytes(RequireExistingFilePath(a[0])))).ToLowerInvariant();
    }

    private static string Digest(string algorithm, object? value) {
        using System.Security.Cryptography.HashAlgorithm hash = algorithm switch {
            "MD5" => System.Security.Cryptography.MD5.Create(), "SHA1" => System.Security.Cryptography.SHA1.Create(),
            "SHA256" => System.Security.Cryptography.SHA256.Create(), "SHA384" => System.Security.Cryptography.SHA384.Create(),
            _ => System.Security.Cryptography.SHA512.Create() };
        return Convert.ToHexString(hash.ComputeHash(System.Text.Encoding.UTF8.GetBytes(CStr(value)))).ToLowerInvariant();
    }
    public static object MD5(object? value) => Digest("MD5", value);
    public static object SHA1(object? value) => Digest("SHA1", value);
    public static object SHA256(object? value) => Digest("SHA256", value);
    public static object SHA384(object? value) => Digest("SHA384", value);
    public static object SHA512(object? value) => Digest("SHA512", value);
    private static string Hmac(string algorithm, object? value, object? key) {
        using System.Security.Cryptography.HMAC h = algorithm switch {
            "SHA256" => new System.Security.Cryptography.HMACSHA256(System.Text.Encoding.UTF8.GetBytes(CStr(key))),
            "SHA384" => new System.Security.Cryptography.HMACSHA384(System.Text.Encoding.UTF8.GetBytes(CStr(key))),
            _ => new System.Security.Cryptography.HMACSHA512(System.Text.Encoding.UTF8.GetBytes(CStr(key))) };
        return Convert.ToHexString(h.ComputeHash(System.Text.Encoding.UTF8.GetBytes(CStr(value)))).ToLowerInvariant();
    }
    public static object HMACSHA256(object? value, object? key) => Hmac("SHA256", value, key);
    public static object HMACSHA384(object? value, object? key) => Hmac("SHA384", value, key);
    public static object HMACSHA512(object? value, object? key) => Hmac("SHA512", value, key);
    public static object Files(params object?[] a) => System.IO.Directory.GetFiles(CStr(a[0]), a.Length > 1 ? CStr(a[1]) : "*", a.Length > 2 && Convert.ToBoolean(a[2]) ? System.IO.SearchOption.AllDirectories : System.IO.SearchOption.TopDirectoryOnly);
    public static object Directories(params object?[] a) => System.IO.Directory.GetDirectories(CStr(a[0]));
    public static bool IsFile(params object?[] a) => System.IO.File.Exists(CStr(a[0]));
    public static bool IsDir(params object?[] a) => System.IO.Directory.Exists(NormalizeDirectoryProbe(CStr(a[0])));
    public static bool FileExists(params object?[] a) => System.IO.File.Exists(CStr(a[0]));
    public static bool DirExists(params object?[] a) => System.IO.Directory.Exists(NormalizeDirectoryProbe(CStr(a[0])));
    private static string NormalizeDirectoryProbe(string path) =>
        OperatingSystem.IsWindows() && path.Length == 2 && char.IsLetter(path[0]) && path[1] == ':'
            ? path + System.IO.Path.DirectorySeparatorChar
            : path;
    public static bool FileEquals(params object?[] a) => System.Linq.Enumerable.SequenceEqual(System.IO.File.ReadAllBytes(RequireExistingFilePath(a[0])), System.IO.File.ReadAllBytes(RequireExistingFilePath(a[1])));
    public static bool CopyFile(params object?[] a) {
        var source = RequireExistingFilePath(a[0]); var target = RequireWritableFilePath(a[1]); var action = a.Length > 2 ? Convert.ToInt32(a[2]) : 1;
        if (System.IO.File.Exists(target)) { if (action == 3) return false; if (action != 2) return false; }
        System.IO.File.Copy(source, target, action == 2); return true;
    }
    public static bool MoveFile(params object?[] a) {
        var source = RequireExistingFilePath(a[0]); var target = RequireWritableFilePath(a[1]); var action = a.Length > 2 ? Convert.ToInt32(a[2]) : 1;
        if (System.IO.File.Exists(target)) { if (action == 3) return false; if (action != 2) return false; }
        System.IO.File.Move(source, target, action == 2); return true;
    }
    public static bool WriteFile(params object?[] a) { System.IO.File.WriteAllText(RequireWritableFilePath(a[0]), CStr(a[1])); return true; }
    public static bool AppendFile(params object?[] a) { System.IO.File.AppendAllText(RequireWritableFilePath(a[0]), CStr(a[1])); return true; }
    public static bool WriteLines(params object?[] a) { System.IO.File.WriteAllLines(RequireWritableFilePath(a[0]), ((System.Collections.IEnumerable)a[1]!).Cast<object?>().Select(CStr)); return true; }
    public static bool WriteBytes(params object?[] a) { System.IO.File.WriteAllBytes(RequireWritableFilePath(a[0]), (byte[])a[1]!); return true; }
    private static string RequireExistingFilePath(object? value) { var p = System.IO.Path.GetFullPath(CStr(value)); if (!System.IO.File.Exists(p)) throw new FileNotFoundException("File not found.", p); return p; }
    private static string RequireWritableFilePath(object? value) { var p = System.IO.Path.GetFullPath(CStr(value)); var parent = System.IO.Path.GetDirectoryName(p); if (string.IsNullOrWhiteSpace(parent) || !System.IO.Directory.Exists(parent)) throw new DirectoryNotFoundException("Destination directory does not exist."); return p; }
    public sealed class XpFileInfo {
        public string Name { get; init; } = string.Empty;
        public string FullPath { get; init; } = string.Empty;
        public string Extension { get; init; } = string.Empty;
        public long Length { get; init; }
        public bool IsFile { get; init; }
        public bool IsDirectory { get; init; }
        public bool IsLink { get; init; }
        public long Attributes { get; init; }
        public DateTime Created { get; init; }
        public DateTime Modified { get; init; }
        public DateTime Accessed { get; init; }
    }
    public sealed class XpPath {
        private readonly string _path;
        public XpPath(object? path) { _path = XPScriptRuntime.CStr(path); }
        public string FileName() => System.IO.Path.GetFileName(_path);
        public string FileNameWithoutExtension() => System.IO.Path.GetFileNameWithoutExtension(_path);
        public string Extension() => System.IO.Path.GetExtension(_path);
        public string Directory() => System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(_path)) ?? string.Empty;
        public string Root() => System.IO.Path.GetPathRoot(System.IO.Path.GetFullPath(_path)) ?? string.Empty;
        public bool Exists() => System.IO.File.Exists(_path) || System.IO.Directory.Exists(_path);
        public string Parent() => System.IO.Path.GetDirectoryName(_path) ?? string.Empty;
        public string Absolute() => System.IO.Path.GetFullPath(_path);
        public string Normalize() => System.IO.Path.GetFullPath(_path);
        public string ChangeExtension(object? extension) => System.IO.Path.ChangeExtension(_path, XPScriptRuntime.CStr(extension)) ?? string.Empty;
        public bool IsAbsolute() => System.IO.Path.IsPathRooted(_path);
        public string Relative(object? other) => System.IO.Path.GetRelativePath(System.IO.Path.GetFullPath(_path), System.IO.Path.GetFullPath(XPScriptRuntime.CStr(other)));
        public string Combine(object? child) => System.IO.Path.Combine(_path, XPScriptRuntime.CStr(child));
    }
    public static object FileInfo(params object?[] a) {
        var path = System.IO.Path.GetFullPath(CStr(a[0]));
        if (System.IO.Directory.Exists(path)) {
            var directory = new System.IO.DirectoryInfo(path);
            return new XpFileInfo { Name = directory.Name, FullPath = directory.FullName, Extension = string.Empty,
                Length = 0, IsFile = false, IsDirectory = true, IsLink = directory.LinkTarget is not null,
                Attributes = (long)directory.Attributes, Created = directory.CreationTime,
                Modified = directory.LastWriteTime, Accessed = directory.LastAccessTime };
        }
        if (!System.IO.File.Exists(path)) throw new FileNotFoundException("Path not found.", path);
        var info = new System.IO.FileInfo(path);
        return new XpFileInfo { Name = info.Name, FullPath = info.FullName, Extension = info.Extension,
            Length = info.Exists ? info.Length : 0, IsFile = info.Exists, IsDirectory = false,
            IsLink = info.LinkTarget is not null, Attributes = (long)info.Attributes,
            Created = info.CreationTime, Modified = info.LastWriteTime, Accessed = info.LastAccessTime };
    }
    public static bool MkDir(params object?[] a) { System.IO.Directory.CreateDirectory(CStr(a[0])); return true; }
    public static bool RmDir(params object?[] a) { System.IO.Directory.Delete(CStr(a[0]), true); return true; }
    public static long FreeFile() => LSFileRuntime.FreeFile();
    public static long Seek(object? file) => LSFileRuntime.Seek(checked((int)XPScriptRuntime.CLng(file)));
    public static long CInt(object value) => XPScriptRuntime.CInt(value);
    public static long CLng(object value) => XPScriptRuntime.CLng(value);
    public static double CDbl(object value) => XPScriptRuntime.CDbl(value);
    public static bool CBool(object value) => XPScriptRuntime.CBool(value);
    public static string Chr(object value) => Convert.ToChar(value).ToString();
    public static long Asc(object value) => Convert.ToChar(value);
    public static string Replace(string value, string oldValue, string newValue) => value.Replace(oldValue, newValue, StringComparison.Ordinal);
    public static long InStr(object? start, object? value, object? search) { var source = value?.ToString() ?? string.Empty; var needle = search?.ToString() ?? string.Empty; var offset = Math.Max(0, Convert.ToInt32(start) - 1); var index = source.IndexOf(needle, offset, StringComparison.OrdinalIgnoreCase); return index < 0 ? 0 : index + 1; }
    public static long InStr(object? value, object? search) => InStr(1L, value, search);
    public static string Trim(object? value) => XPScriptRuntime.Trim(value);
    public static string UCase(object? value) => XPScriptRuntime.UCase(value);
    public static string LCase(object? value) => XPScriptRuntime.LCase(value);
    public static object? ArraySort(object? value) {
        if (value is not IEnumerable values) return value;
        if (value is string[] strings) { var clone = (string[])strings.Clone(); System.Array.Sort(clone, StringComparer.OrdinalIgnoreCase); return clone; }
        var result = values.Cast<object?>().ToArray();
        result = result.Where(item => item is not null).ToArray();
        if (result.Any(item => item is string))
            result = result.OrderBy(CStr, StringComparer.OrdinalIgnoreCase).ToArray();
        else if (result.All(item => item is IConvertible && item is not DateTime && item is not XpDate))
            result = result.OrderBy(item => Convert.ToDouble(item, System.Globalization.CultureInfo.InvariantCulture)).ToArray();
        else
            System.Array.Sort(result, Comparer<object?>.Create((left, right) =>
                left is XpDate leftDate && right is XpDate rightDate ? leftDate.CompareTo(rightDate) :
                left is IComparable comparable ? comparable.CompareTo(right) : 0));
        if (value.GetType().IsArray) {
            var typed = System.Array.CreateInstance(value.GetType().GetElementType()!, result.Length);
            result.CopyTo(typed, 0); return typed;
        }
        return result;
    }
    public static string Join(object? value, object? separator = null) => value is System.Collections.IEnumerable items ? string.Join(separator is null ? " " : CStr(separator), items.Cast<object?>().Where(item => item is not null).Select(CStr)) : string.Empty;
    public static string Implode(object? value, object? separator = null) => Join(value, separator);
    public static object CDate(object value) => new XpDate(XPScriptRuntime.CDate(value));
    public static object Base64Decode(params object?[] values) => values.Length == 0 ? string.Empty : XPScriptTextIO.FromBase64(values[0], values.ElementAtOrDefault(1));
    public static object Base64Encode(params object?[] values) => values.Length == 0 ? string.Empty : XPScriptTextIO.ToBase64(values[0], values.ElementAtOrDefault(1));
    public static byte CByte(object value) => XPScriptRuntime.CByte(value);
    public static object CCur(object value) => XPScriptRuntime.CCur(value);
    public static object CSng(object value) => XPScriptRuntime.CSng(value);
    public static object CVar(object value) => XPScriptRuntime.CVar(value);
    public static object DataType(object value) => XPScriptNullRuntime.DataType(value);
    public static object DateAdd(params object?[] values) => values.Length > 2
        ? new XpDate(XPScriptRuntime.DateAdd(CStr(values[0]), Convert.ToDouble(values[1]), ToDateTime(values[2])))
        : new XpDate(DateTime.Now);
    public static object DateDiff(params object?[] values) => values.Length > 2
        ? XPScriptRuntime.DateDiff(CStr(values[0]), ToDateTime(values[1]), ToDateTime(values[2]))
        : 0L;
    public static object DatePart(object? interval, object? value) => XPScriptRuntime.DatePart(CStr(interval), ToDateTime(value));
    public static object Weekday(object? value, object? firstDay = null) => value is DBNull
        ? DBNull.Value
        : XPScriptRuntime.Weekday(ToDateTime(value), firstDay is null ? 1 : Convert.ToInt32(firstDay));
    public static object MonthName(object? month, object? abbreviate = null) => XPScriptRuntime.MonthName(Convert.ToInt32(month), abbreviate is not null && Convert.ToBoolean(abbreviate));
    public static object WeekdayName(object? weekday, object? abbreviate = null) => XPScriptRuntime.WeekdayName(Convert.ToInt32(weekday), abbreviate is not null && Convert.ToBoolean(abbreviate));
    public static object Day(object value) => ToDateTime(value).Day;
    public static object FromBase64(object value) => XPScriptTextIO.FromBase64(value);
    public static object FromBase64(object value, object charset) => XPScriptTextIO.FromBase64(value, charset);
    public static object IsArray(object value) => XPScriptRuntime.IsArray(value);
    public static object IsDate(object value) => DateTime.TryParse(CStr(value), out _);
    public static object IsElement(object value) => value is not null;
    public static bool IsEmpty(object value) => value is null;
    public static object IsObject(object value) => XPScriptNullRuntime.IsObject(value);
    public static object IsScalar(object value) => XPScriptNullRuntime.IsScalar(value);
    public static object ListTag(object value) => value is System.Collections.DictionaryEntry entry ? CStr(entry.Key) : value.GetType().GetProperty("Key")?.GetValue(value)?.ToString() ?? string.Empty;
    public static object LSet(object value, object width) => CStr(value).PadRight(Convert.ToInt32(width));
    public static object Mid(object value, object start, object? count = null)
    {
        return count is null ? XPScriptRuntime.Mid(value, Convert.ToInt32(start)) : XPScriptRuntime.Mid(value, Convert.ToInt32(start), Convert.ToInt32(count));
    }
    public static object MidBP(object value, object start, object? count = null) => Mid(value, start, count);
    public static object Month(object value) => ToDateTime(value).Month;
    public static object Hour(object? value) => XPScriptRuntime.Hour(ToDateTime(value));
    public static object Minute(object? value) => XPScriptRuntime.Minute(ToDateTime(value));
    public static object Second(object? value) => XPScriptRuntime.Second(ToDateTime(value));
    private static readonly System.TimeSpan RegexTimeout = System.TimeSpan.FromMilliseconds(250);
    private static System.Text.RegularExpressions.Regex CompileRegex(object? pattern)
    {
        var value = CStr(pattern);
        if (value.Length > 4096)
            throw new XPScriptRuntimeException(5, "Regex pattern must contain at most 4096 characters.");
        if (value.Any(char.IsControl))
            throw new XPScriptRuntimeException(5, "Regex pattern contains a control character.");
        try
        {
            return new System.Text.RegularExpressions.Regex(
                value,
                System.Text.RegularExpressions.RegexOptions.CultureInvariant,
                RegexTimeout);
        }
        catch (System.ArgumentException ex)
        {
            throw new XPScriptRuntimeException(5, "Regex pattern is invalid: " + ex.Message);
        }
    }
    public static bool RegexValidate(object? value, object? pattern) => CompileRegex(pattern).IsMatch(CStr(value));
    public static float Rnd(object? value = null) => value is null
        ? XPScriptRuntime.Rnd()
        : XPScriptRuntime.Rnd(Convert.ToDouble(value));
    public static void Randomize() => XPScriptRuntime.Randomize();
    public static void Randomize(object? seed) => XPScriptRuntime.Randomize(seed);
    public static long ShellId(object? program, object? windowStyle = null)
    {
        var file = XPScriptRuntime.CStr(program).Trim();
        if (file.Length == 0)
            throw new XPScriptRuntimeException(5, "Shell requires a program or script name.");
        try
        {
            using var process = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(file)
            {
                UseShellExecute = false,
                CreateNoWindow = true
            }) ?? throw new XPScriptRuntimeException(5, "Shell could not start the program.");
            return process.Id;
        }
        catch (System.ComponentModel.Win32Exception ex)
        {
            throw new XPScriptRuntimeException(53, ex.Message);
        }
    }
    public static long Shell(object? command, object? windowStyle = null, object? unused = null)
    {
        var text = CStr(command).Trim();
        if (text.Length == 0) throw new XPScriptRuntimeException(5, "Shell requires a program or script name.");
        var startInfo = OperatingSystem.IsWindows()
            ? new System.Diagnostics.ProcessStartInfo("cmd.exe", "/c " + text)
            : new System.Diagnostics.ProcessStartInfo("/bin/sh", "-c \"" + text.Replace("\\\"", "\\\\\"", StringComparison.Ordinal) + "\"");
        startInfo.UseShellExecute = false;
        using var process = System.Diagnostics.Process.Start(startInfo) ?? throw new XPScriptRuntimeException(5, "Shell could not start the command.");
        return process.Id;
    }
    public static long ShellArgs(object? executable, object? arguments, object? windowStyle = null)
    {
        var file = CStr(executable).Trim();
        if (file.Length == 0) throw new XPScriptRuntimeException(5, "ShellArgs requires a program name.");
        var startInfo = new System.Diagnostics.ProcessStartInfo(file) { UseShellExecute = false };
        if (arguments is Array array)
            foreach (var item in array) startInfo.ArgumentList.Add(CStr(item));
        else if (arguments is IEnumerable enumerable)
            foreach (var item in enumerable) startInfo.ArgumentList.Add(CStr(item));
        else throw new XPScriptRuntimeException(5, "ShellArgs arguments must be an array or list.");
        using var process = System.Diagnostics.Process.Start(startInfo) ?? throw new XPScriptRuntimeException(5, "ShellArgs could not start the command.");
        return process.Id;
    }
    public sealed class XpShellResult { public int ExitCode { get; init; } public string Output { get; init; } = string.Empty; public string Error { get; init; } = string.Empty; public bool TimedOut { get; init; } }
    public static XpShellResult ShellExecute(object? executable, object? arguments, object? timeoutMilliseconds = null)
    {
        var file = CStr(executable).Trim();
        if (file.Length == 0) throw new XPScriptRuntimeException(5, "ShellExecute requires a program name.");
        var timeout = timeoutMilliseconds is null ? 0 : Convert.ToInt32(timeoutMilliseconds);
        if (timeout < 0) throw new XPScriptRuntimeException(5, "ShellExecute timeoutMilliseconds must be zero or greater.");
        if (arguments is string || arguments is not IEnumerable)
            throw new XPScriptRuntimeException(5, "ShellExecute arguments must be an array or list, not a command string.");
        var startInfo = new System.Diagnostics.ProcessStartInfo
        {
            FileName = file,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true
        };
        foreach (var argument in (IEnumerable)arguments)
            startInfo.ArgumentList.Add(CStr(argument));
        using var process = new System.Diagnostics.Process { StartInfo = startInfo };
        try
        {
            if (!process.Start()) throw new XPScriptRuntimeException(5, "ShellExecute could not start the program.");
            var output = process.StandardOutput.ReadToEndAsync(); var error = process.StandardError.ReadToEndAsync();
            var completed = timeout == 0 ? process.WaitForExitAsync().Wait(TimeSpan.FromMinutes(10)) : process.WaitForExit(timeout);
            if (!completed) { try { process.Kill(true); } catch { } return new XpShellResult { ExitCode = -1, Output = output.Result, Error = error.Result, TimedOut = true }; }
            return new XpShellResult { ExitCode = process.ExitCode, Output = output.Result, Error = error.Result, TimedOut = false };
        }
        catch (System.ComponentModel.Win32Exception ex) { throw new XPScriptRuntimeException(53, ex.Message); }
    }
    public static string[] Split(object? value, object? delimiter = null, object? count = null, object? compare = null)
    {
        var text = CStr(value);
        var separator = delimiter is null ? " " : CStr(delimiter);
        var limit = count is null ? -1 : Convert.ToInt32(count);
        if (limit == 0) return [];
        var comparisonMode = compare is null ? 0 : Convert.ToInt32(compare);
        var comparison = comparisonMode is 1 or 5 ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        if (separator.Length == 0) return limit < 0 ? [text] : [text];
        var parts = new List<string>();
        var position = 0;
        while (position <= text.Length && (limit < 0 || parts.Count < limit - 1))
        {
            var found = text.IndexOf(separator, position, comparison);
            if (found < 0) break;
            parts.Add(text[position..found]);
            position = found + separator.Length;
        }
        parts.Add(text[position..]);
        return parts.ToArray();
    }
    public static object RSet(object value, object width) => CStr(value).PadLeft(Convert.ToInt32(width));
    public static object Space(object value) => new string(' ', Math.Max(0, Convert.ToInt32(value)));
    public static object StrCompare(object left, object right, object? compare = null) => StrComp(left, right, compare);
    public static object String(object count, object value) => new string(CStr(value).FirstOrDefault(), Math.Max(0, Convert.ToInt32(count)));
    public static object StrLeft(object value, object count) => Left(value, count);
    public static object StrLeftBack(object value, object count) => Left(value, count);
    public static object StrReverse(object value) => new string(CStr(value).Reverse().ToArray());
    public static object StrRight(object value, object count) => Right(value, count);
    public static object StrRightBack(object value, object count) => Right(value, count);
    public static object StrToken(object value, object token) => CStr(value).Split(CStr(token))[0];
    public static object TimeNumber(object hour, object minute, object second) => new XpDate(XPScriptRuntime.TimeNumber(Convert.ToInt32(hour), Convert.ToInt32(minute), Convert.ToInt32(second)));
    public static object ToBase64(object value) => XPScriptTextIO.ToBase64(value);
    public static object ToBase64(object value, object charset) => XPScriptTextIO.ToBase64(value, charset);
    public static object UrlDecode(object value) => Uri.UnescapeDataString(CStr(value));
    public static object UrlEncode(object value) => Uri.EscapeDataString(CStr(value));
    public static string StrConv(object value, object style) => Convert.ToString(value) ?? string.Empty;
    public static object CType(object value, object typeName) => typeName?.ToString()?.Equals("Integer", StringComparison.OrdinalIgnoreCase) == true ? Convert.ToInt64(value) : value;
    public static long StrComp(object? left, object? right, object? compare = null)
    {
        var mode = compare is null ? (OptionCompareNoCase ? 1 : 0) : Convert.ToInt32(compare);
        var comparison = mode is 1 or 5 ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        return Math.Sign(string.Compare(left?.ToString(), right?.ToString(), comparison));
    }
    public static object Abs(object value) => Math.Abs(Convert.ToDouble(value));
    public static object Int(object value) => Math.Floor(Convert.ToDouble(value));
    public static object Fix(object value) => Math.Truncate(Convert.ToDouble(value));
    public static object Round(object value) => Math.Round(Convert.ToDouble(value));
    public static object Round(object value, object digits)
    {
        var number = Convert.ToDouble(value);
        var places = Convert.ToInt32(digits);
        if (places >= 0)
            return Math.Round(number, places, MidpointRounding.ToEven);
        if (places < -308)
            return Math.Round(number, MidpointRounding.ToEven);
        var scale = Math.Pow(10d, -places);
        return Math.Round(number / scale, MidpointRounding.ToEven) * scale;
    }
    public static object Sqr(object value)
    {
        var number = Convert.ToDouble(value);
        if (number < 0 || double.IsNaN(number))
            throw new XPScriptRuntimeException(5, "Invalid procedure call or argument.");
        return Math.Sqrt(number);
    }
    public static object Sgn(object value) => Math.Sign(Convert.ToDouble(value));
    public static object Sin(object value) => Math.Sin(Convert.ToDouble(value));
    public static object Cos(object value) => Math.Cos(Convert.ToDouble(value));
    public static object Tan(object value) => Math.Tan(Convert.ToDouble(value));
    public static string Hex(object value) => Convert.ToInt64(value).ToString("X");
    public static string Bin(object value) => Convert.ToString(Convert.ToInt64(value), 2) ?? "0";
    public static string Left(object value, object count) => XPScriptRuntime.Left(value, Convert.ToInt32(count));
    public static string Right(object value, object count) => XPScriptRuntime.Right(value, Convert.ToInt32(count));
    public static string LTrim(object? value) => value?.ToString()?.TrimStart() ?? string.Empty;
    public static string RTrim(object? value) => value?.ToString()?.TrimEnd() ?? string.Empty;
    public static object Val(object value) => double.TryParse(value?.ToString(), out var result) ? result : 0d;
    public static string Str(object value) => XPScriptRuntime.Str(value);
    public static object CVDate(object value) => new XpDate(Convert.ToDateTime(value));
    public static string UChr(object value) => char.ConvertFromUtf32(Convert.ToInt32(value));
    public static long Uni(object value) => char.ConvertToUtf32((value?.ToString() ?? "\0"), 0);
    public static long Year(object value) => ToDateTime(value).Year;
    public static bool IsList(object? value) => value is System.Collections.IDictionary;
    public static bool IsUnknown(object? value) => value is null;
    public static bool IsNumeric(object? value) => XPScriptRuntime.IsNumeric(value);
    public static bool IsNull(object? value) => value is null;
    public static object RegexMatch(object? value, object? pattern) => CompileRegex(pattern).Matches(CStr(value)).Select(match => match.Value).ToArray();
    public static object ArrayAppend(object? value, object? item)
    {
        if (value is System.Array source && source.Rank == 1)
        {
            var lower = source.GetLowerBound(0);
            var result = System.Array.CreateInstance(typeof(object), [source.Length + 1], [lower]);
            for (var i = 0; i < source.Length; i++) result.SetValue(source.GetValue(lower + i), lower + i);
            result.SetValue(item, lower + source.Length);
            return result;
        }
        return value is System.Collections.IEnumerable values ? values.Cast<object?>().Append(item).ToArray() : new object?[] { item };
    }
    public static object? ArrayGetIndex(object? value, object? item)
    {
        if (value is System.Array source && source.Rank == 1)
        {
            var lower = source.GetLowerBound(0);
            for (var i = lower; i <= source.GetUpperBound(0); i++)
            {
                var candidate = source.GetValue(i);
                if (candidate is string left && item is string right
                    ? string.Equals(left, right, OptionCompareNoCase ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal)
                    : Equals(candidate, item)) return (long)i;
            }
            return null;
        }
        if (value is not System.Collections.IEnumerable values) return null;
        var index = 0L;
        foreach (var candidate in values)
        {
            if (candidate is string left && item is string right
                ? string.Equals(left, right, OptionCompareNoCase ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal)
                : Equals(candidate, item)) return index;
            index++;
        }
        return null;
    }
    public static object ArrayUnique(object? value)
    {
        if (value is not System.Collections.IEnumerable values) return System.Array.Empty<object?>();
        var result = new List<object?>();
        foreach (var candidate in values)
            if (!result.Any(existing => existing is string left && candidate is string right
                ? string.Equals(left, right, OptionCompareNoCase ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal)
                : Equals(existing, candidate))) result.Add(candidate);
        return result.ToArray();
    }
    public static object ArraySlice(object? value, object? start) => ArraySlice(value, start, int.MaxValue);
    public static object ArraySlice(object? value, object? start, object? end)
    {
        var values = ValuesForArray(value);
        var from = NormalizeArrayStart(Convert.ToInt32(start), values.Count);
        var rawEnd = Convert.ToInt32(end);
        var to = rawEnd == int.MaxValue ? values.Count : NormalizeArrayStart(rawEnd, values.Count);
        if (to < from) to = from;
        return values.Skip(from).Take(to - from).ToArray();
    }
    public static object ArraySplice(object? value, object? start, object? count) => ArraySpliceCore(value, start, count, []);
    public static object ArraySplice(object? value, object? start, object? count, object? replacement) => ArraySpliceCore(value, start, count, [replacement]);
    public static object ArraySplice(object? value, object? start, object? count, object? first, object? second) => ArraySpliceCore(value, start, count, [first, second]);
    private static object ArraySpliceCore(object? value, object? start, object? count, object?[] replacements)
    {
        var values = ValuesForArray(value);
        var position = NormalizeArrayStart(Convert.ToInt32(start), values.Count);
        var remove = Math.Clamp(Convert.ToInt32(count), 0, values.Count - position);
        var removed = values.GetRange(position, remove);
        values.RemoveRange(position, remove);
        values.InsertRange(position, replacements);
        ReplaceArrayContents(value, values);
        return removed.ToArray();
    }
    private static List<object?> ValuesForArray(object? value) => value is System.Collections.IEnumerable values ? values.Cast<object?>().ToList() : [];
    private static int NormalizeArrayStart(int index, int length) => index < 0 ? Math.Max(length + index, 0) : Math.Min(index, length);
    private static void ReplaceArrayContents(object? value, IReadOnlyList<object?> values)
    {
        if (value is not System.Array array || array.Rank != 1 || array.Length < values.Count) return;
        var lower = array.GetLowerBound(0);
        for (var i = 0; i < values.Count; i++) array.SetValue(values[i], lower + i);
    }
    public static Array ArrayResize(object? value, object? upper, object? preserve, object? lower = null)
    {
        var lowerBound = lower is null ? 0 : Convert.ToInt32(lower);
        var upperBound = Convert.ToInt32(upper);
        return LSArrayRuntime.ReDimManaged(value, Convert.ToBoolean(preserve), lowerBound, upperBound);
    }
    public static Array ArrayResize(object? value, object? upper1, object? preserve, object? lower1, object? upper2, object? lower2)
        => LSArrayRuntime.ReDimManaged(value, Convert.ToBoolean(preserve), Convert.ToInt32(upper1), Convert.ToInt32(lower1), Convert.ToInt32(upper2), Convert.ToInt32(lower2));
    public static Array ArrayResize(object? value, object? upper1, object? preserve, object? lower1, object? upper2, object? lower2, object? upper3, object? lower3)
        => LSArrayRuntime.ReDimManaged(value, Convert.ToBoolean(preserve), Convert.ToInt32(upper1), Convert.ToInt32(lower1), Convert.ToInt32(upper2), Convert.ToInt32(lower2), Convert.ToInt32(upper3), Convert.ToInt32(lower3));
    public static Array ArrayResize(object? value, object? upper1, object? preserve, object? lower1, object? upper2, object? lower2, object? upper3, object? lower3, object? upper4, object? lower4)
        => LSArrayRuntime.ReDimManaged(value, Convert.ToBoolean(preserve), Convert.ToInt32(upper1), Convert.ToInt32(lower1), Convert.ToInt32(upper2), Convert.ToInt32(lower2), Convert.ToInt32(upper3), Convert.ToInt32(lower3), Convert.ToInt32(upper4), Convert.ToInt32(lower4));
    public static object Explode(object? separator, object? value) => (value?.ToString() ?? string.Empty).Split(separator?.ToString() ?? ",");
    public static string FullTrim(object? value) => value?.ToString()?.Trim() ?? string.Empty;
    public static object JsonEncode(object? value) => XPScriptNativeJson.Stringify(value);
    public static object JsonDecode(object? value) => XPScriptNativeJson.Parse(value);
    public static string Input(object? file) => LSFileRuntime.Input(checked((int)XPScriptRuntime.CLng(file)));
    public static string Input(object? count, object? file) => LSFileRuntime.Input(checked((int)XPScriptRuntime.CLng(file)));
    public static void Sleep(object? milliseconds) => System.Threading.Thread.Sleep(Math.Max(0, Convert.ToInt32(milliseconds)));
    public static void AstPut(object? file, object? position, object? value) => LSFileRuntime.Put(checked((int)XPScriptRuntime.CLng(file)), position, value, value switch { byte => "byte", bool => "boolean", short or int => "integer", long => "long", float => "single", double => "double", decimal => "currency", DateTime => "date", _ => "string" });
    public static object? AstGet(object? file, object? position, object? current) => LSFileRuntime.GetValue(checked((int)XPScriptRuntime.CLng(file)), position, current switch { byte => "byte", bool => "boolean", short or int => "integer", long => "long", float => "single", double => "double", decimal => "currency", DateTime => "date", _ => "string" }, current);
    public static void AstSeek(object? file, object? position) => LSFileRuntime.SeekSet(checked((int)XPScriptRuntime.CLng(file)), XPScriptRuntime.CLng(position));
    public static void AstReset() => LSFileRuntime.Close();
    public static void AstChDrive(object? drive) => LSFileRuntime.ChDrive(drive);
    public static void AstLockBytes(object? file, object? start, object? end) => LSFileRuntime.LockBytes(checked((int)XPScriptRuntime.CLng(file)), XPScriptRuntime.CLng(start), XPScriptRuntime.CLng(end));
    public static void AstUnlockBytes(object? file, object? start, object? end) => LSFileRuntime.UnlockBytes(checked((int)XPScriptRuntime.CLng(file)), XPScriptRuntime.CLng(start), XPScriptRuntime.CLng(end));
    public static void AstOpen(object? path, object? mode, object? file) => LSFileRuntime.Open(path, mode, checked((int)XPScriptRuntime.CLng(file)));
    public static void AstOpenText(object? path, object? mode, object? file, object? charset, object? encoding) => XPScriptTextIO.OpenText(path, mode, file, charset, encoding);
    public static void AstClose(object? file) { var number = checked((int)XPScriptRuntime.CLng(file)); if (XPScriptTextIO.IsTextOpen(number)) XPScriptTextIO.CloseFile(number); else LSFileRuntime.Close(number); }
    public static void AstClose() { LSFileRuntime.Close(); XPScriptTextIO.CloseAll(); }
    public static void AstPrintFile(object? file, object? value = null) { var number = checked((int)XPScriptRuntime.CLng(file)); if (XPScriptTextIO.IsTextOpen(number)) XPScriptTextIO.PrintFile(number, value); else LSFileRuntime.PrintFile(number, value); }
    public static object? GetObject(object? value) => GetObjectCore(value, null);
    public static object? GetObject(object? value, object? context) => GetObjectCore(value, context);
    private static object? GetObjectCore(object? pathname, object? className)
    {
        if (!OperatingSystem.IsWindows())
            throw new XPScriptRuntimeException(5, "GetObject is available only on Windows in XPScript.");
        var path = pathname is null ? string.Empty : XPScriptRuntime.CStr(pathname).Trim();
        var progId = className is null ? string.Empty : XPScriptRuntime.CStr(className).Trim();
        try
        {
            if (path.Length > 0)
                return System.Runtime.InteropServices.Marshal.BindToMoniker(path);
            if (progId.Length > 0)
            {
                var type = Type.GetTypeFromProgID(progId, throwOnError: true)
                    ?? throw new System.Runtime.InteropServices.COMException("COM class was not found.");
                return Activator.CreateInstance(type);
            }
            throw new XPScriptRuntimeException(5, "GetObject requires a pathname or COM ProgID.");
        }
        catch (Exception ex) when (ex is not XPScriptRuntimeException)
        {
            throw new XPScriptRuntimeException(5, "COM GetObject activation failed.");
        }
    }
    public static string AstLineInput(object? file) { var number = checked((int)XPScriptRuntime.CLng(file)); return XPScriptTextIO.IsTextOpen(number) ? XPScriptTextIO.LineInput(number) : LSFileRuntime.LineInput(number); }
    public static void AstKill(object? path) => File.Delete(CStr(path));
    public static void AstFileCopy(object? source, object? destination) => File.Copy(CStr(source), CStr(destination), true);
    public static void AstNameFile(object? source, object? destination) => XPScriptFileSystemRuntime.MoveFile(source, destination);
    public static string AstInputChars(object? count, object? file) { var number = checked((int)XPScriptRuntime.CLng(file)); return XPScriptTextIO.IsTextOpen(number) ? XPScriptTextIO.InputChars(number, checked((int)XPScriptRuntime.CLng(count))) : LSFileRuntime.InputChars(number, checked((int)XPScriptRuntime.CLng(count))); }
    public static void AstStop() => throw new XPScriptRuntimeException(5, "Stop statement reached.");
    public sealed class XpDate : IComparable<XpDate> {
        public DateTime Value { get; }
        public XpDate() : this(default) { }
        public XpDate(DateTime value) { Value = value; }
        public XpDate Adjust(long years, long months, long days, long hours, long minutes, long seconds) => new(Value.AddYears((int)years).AddMonths((int)months).AddDays(days).AddHours(hours).AddMinutes(minutes).AddSeconds(seconds));
        public double Difference(object? other) => (other as XpDate)?.Value is DateTime date ? (date - Value).TotalSeconds : 0;
        public string OSDateFormatting => "yyyy-MM-dd";
        public string OSTimeFormatting => "HH:mm:ss";
        public int CompareTo(XpDate? other) => other is null ? 1 : Value.CompareTo(other.Value);
        public override string ToString() => Value.ToString(System.Globalization.CultureInfo.CurrentCulture);
        public static bool operator >(XpDate a, XpDate b) => a.Value > b.Value;
        public static bool operator >=(XpDate a, XpDate b) => a.Value >= b.Value;
        public static bool operator <(XpDate a, XpDate b) => a.Value < b.Value;
        public static bool operator <=(XpDate a, XpDate b) => a.Value <= b.Value;
        public static bool operator ==(XpDate? a, XpDate? b) => Equals(a?.Value, b?.Value);
        public static bool operator !=(XpDate? a, XpDate? b) => !(a == b);
        public override bool Equals(object? obj) => obj is XpDate other && Value == other.Value;
        public override int GetHashCode() => Value.GetHashCode();
    }
    public static object DateNumber(long year, long month, long day) => new XpDate(XPScriptRuntime.DateNumber((int)year, (int)month, (int)day));
    public static XpDate DateValue(object? value) => new XpDate(XPScriptRuntime.DateValue(value));
    public static XpDate TimeValue(object? value) => new XpDate(XPScriptRuntime.TimeValue(value));
    private static DateTime ToDateTime(object? value) => value is XpDate date ? date.Value : Convert.ToDateTime(value);
    public static object Date() => new XpDate(DateTime.Today);
    public static object Now() => new XpDate(DateTime.Now);
    public static object Format(object? value, object? pattern = null) => XPScriptRuntime.Format(value is XpDate date ? date.Value : value, pattern is null ? null : CStr(pattern));
    public static object InputBox(object? prompt = null, object? title = null, object? defaultValue = null) => XPScriptRuntime.InputBox(prompt);
    public static object MsgBox(object? prompt = null, object? boxType = null, object? title = null) => XPScriptRuntime.MsgBox(prompt);
    public static object ChDrive(object? drive) { LSFileRuntime.ChDrive(drive); return true; }
    public static void AstChDir(object? path) => System.Environment.CurrentDirectory = System.IO.Path.GetFullPath(CStr(path));
    public static object Erase(object? value) { LSArrayRuntime.Erase(value); return true; }
    public static object JsonParse(object? value) => XPScriptNativeJson.Parse(value);
    public static object JsonStringify(object? value) => XPScriptNativeJson.Stringify(value);
    public static long GetTickCount() => Environment.TickCount64;
    public static string Environ(object? name) => XPScriptRuntime.Environ(name);
    public static object AstUtf8(object? value) => Encoding.UTF8.GetBytes(Convert.ToString(value) ?? string.Empty);
    public static long Loc(object? file) => LSFileRuntime.Loc(checked((int)XPScriptRuntime.CLng(file)));
    public static long LOF(object? file) => LSFileRuntime.LOF(checked((int)XPScriptRuntime.CLng(file)));
    public static string Error(object? number) => XPScriptErrorRuntime.Error(checked((int)XPScriptRuntime.CLng(number)));
    public static string Error() => XPScriptErrorRuntime.Error();
    public static string ErrorValue() => XPScriptErrorRuntime.Description;
    public static class AstCompatibilityHelpers
    {
        public static long GetTickCount() => Environment.TickCount64;
        public static long Loc(object? file) => Program.Loc(file);
        public static string Error(object? number) => Program.Error(number);
        public static string Error() => Program.Error();
        public static string ErrorValue() => XPScriptErrorRuntime.Description;
        private static string InvokeDialog(string methodName, object?[] args)
        {
            var type = Type.GetType("XPScriptUIDialogRuntime", throwOnError: false);
            System.Reflection.MethodInfo? method = null;
            if (type is not null)
            {
                foreach (var candidate in type.GetMethods(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static))
                {
                    if (candidate.Name == methodName && candidate.GetParameters().Length == args.Length)
                    {
                        method = candidate;
                        break;
                    }
                }
            }
            if (method is null)
                throw new XPScriptRuntimeException(5, "XPScript desktop dialog backend is unavailable.");
            return Convert.ToString(method.Invoke(null, args), System.Globalization.CultureInfo.InvariantCulture) ?? string.Empty;
        }
        public static string ShowDialog(object? message, object? title = null, object? kind = null, object? values = null) => InvokeDialog("ShowDialog", [message, title, kind, values]);
        public static string LoadFileDialog(object? title = null, object? initialPath = null, object? filter = null) => InvokeDialog("LoadFileDialog", [title, initialPath, filter]);
        public static string OpenFileDialog(object? title = null, object? initialPath = null, object? filter = null) => InvokeDialog("OpenFileDialog", [title, initialPath, filter]);
        public static string SaveFileDialog(object? title = null, object? initialPath = null, object? filter = null) => InvokeDialog("SaveFileDialog", [title, initialPath, filter]);
        public static void ShowToast(object? message) => InvokeDialog("ShowToast", [message]);
        public static void ShowToast(object? message, object? kind) => InvokeDialog("ShowToast", [message, kind]);
        public static void ShowToast(object? message, object? kind, object? position) => InvokeDialog("ShowToast", [message, kind, position]);
        public static void ShowToast(object? message, object? kind, object? position, object? durationSeconds) => InvokeDialog("ShowToast", [message, kind, position, durationSeconds]);
        public static bool Like(string value, string pattern) => LSOperatorArrayRuntime.Like(value, pattern, !OptionCompareNoCase);
    }
{{moduleFields}}
{{body}}
{{entryPoint}}
{{androidEntryPoint}}
}
""";
        generated = EnsureAttachmentRuntime(generated);
        if (AstRuntimeFeatureSupport.HasIdentifierIncludingTopLevel(runtimeSyntax, "XPImage"))
        {
            generated += Environment.NewLine + XPImageArrayRuntimeSource.Code;
            if (runtimeFeatures.Ui)
                generated += Environment.NewLine + """
internal sealed partial class XPScriptUIField
{
    static partial void EncodeImageSource(object? value, ref string? source)
    {
        if (value is XPImage image)
            source = "data:image/png;base64," + Convert.ToBase64String(image.ToBytes("png"));
    }

    static partial void EncodeCarouselImage(object? item, ref string? encoded)
    {
        if (item is XPImage image) encoded = image;
    }
}
""";
        }
        if (usesNetworkTools)
            generated = NetworkToolsPhase2RuntimePostProcessor.Transform(generated);
        generated += Environment.NewLine + AstHttpSupport.ExceptionCode;
        if (runtimeFeatures.Ui && AstRuntimeFeatureSupport.HasIdentifierIncludingTopLevel(runtimeSyntax, "UIForm"))
        {
            // The legacy UIForm postprocessors intentionally keep their historical
            var isAndroidTarget = runtimeIdentifier?.StartsWith("android-", StringComparison.OrdinalIgnoreCase) == true;
            var isBrowserTarget = string.Equals(runtimeIdentifier, "browser-wasm", StringComparison.OrdinalIgnoreCase);
            var singleVisibleFormMode = isMauiWindowsTarget || isAndroidTarget || isBrowserTarget ||
                string.Equals(runtimeIdentifier, "webiis", StringComparison.OrdinalIgnoreCase);
            // Android has its own Avalonia form host. The desktop postprocessor
            // installs desktop window/layout rendering and assumes the legacy
            // desktop renderer is present, which is not true for the Android
            // AST runtime. Android receives the shared model/runtime extensions
            // below without applying the desktop rendering pipeline.
            if (isAndroidTarget)
                generated = UIFormModalBridgeInstaller.InstallModalBridge(generated) + Environment.NewLine + UIExtensionDesktopRuntimeSource.Code;
            else if (!isAndroidTarget && (isBrowserTarget || isMauiWindowsTarget || (!singleVisibleFormMode && generatedSourceTransform is null)))
                generated = UIFormModalBridgeInstaller.InstallModalBridge(generated);
            generated = new UIFormActionModelPostProcessor().Transform(generated);
            generated = new UIFormCallbackModelPostProcessor().Transform(generated);
            if (isMauiWindowsTarget)
                generated = new UIFormWindowLifecyclePostProcessor().Transform(generated);
            else if (isBrowserTarget || !singleVisibleFormMode)
            {
                generated += Environment.NewLine + UIExtensionDesktopRuntimeSource.Code;
                generated = new UIFormWindowLifecyclePostProcessor().Transform(generated);
            }
            generated = new UIFormAdditionalFieldPreparePostProcessor().Transform(generated);
            generated = new UIFormAdditionalFieldsPostProcessor().Transform(generated);
            generated = new UIFormAdditionalFieldFixupPostProcessor().Transform(generated);
            generated = new UIFormMediaButtonsPostProcessor(runtimeIdentifier).Transform(generated);
            if (!isAndroidTarget && !isMauiWindowsTarget)
                generated = new UIFormAccessibilityPostProcessor().Transform(generated, fullSource);
            if (isAndroidTarget && !generated.Contains("public void Show(object? modalValue)", StringComparison.Ordinal))
            {
                const string mobileFormApi = "    public void Show(object? modalValue) { _modal = Convert.ToBoolean(modalValue, System.Globalization.CultureInfo.CurrentCulture); XPScriptUI.Activate(this); }\n    public void RefreshForm() => XPScriptUI.Activate(this);\n    public void Hide() => XPScriptUI.Deactivate(this);\n";
                generated = generated.Replace("internal sealed partial class XPScriptUIForm\n{\n", "internal sealed partial class XPScriptUIForm\n{\n" + mobileFormApi, StringComparison.Ordinal)
                    .Replace("internal sealed class XPScriptUIForm\n{\n", "internal sealed class XPScriptUIForm\n{\n" + mobileFormApi, StringComparison.Ordinal);
            }
            generated = generated.Replace("internal static bool SingleVisibleFormMode { get; set; }", $"internal static bool SingleVisibleFormMode {{ get; set; }} = {singleVisibleFormMode.ToString().ToLowerInvariant()};", StringComparison.Ordinal);
            generated = EnsureUiComponentHierarchy(generated)
                .Replace("internal sealed class XPScriptUIForm\n{", "internal sealed class XPScriptUIForm : XPScriptUIComponent\n{", StringComparison.Ordinal)
                .Replace("internal sealed partial class XPScriptUIForm\n{", "internal sealed partial class XPScriptUIForm : XPScriptUIComponent\n{", StringComparison.Ordinal)
                .Replace("internal sealed class XPScriptUITab\n{", "internal sealed class XPScriptUITab : XPScriptUIComponent\n{\n    public XPScriptUITab(XPScriptUIForm? form = null) : base(form, \"Tab\") { }", StringComparison.Ordinal)
                .Replace("internal sealed class XPScriptUIButton\n{", "internal sealed class XPScriptUIButton : XPScriptUIComponent\n{\n    public XPScriptUIButton(XPScriptUIForm? form = null) : base(form, \"Button\") { }", StringComparison.Ordinal)
                .Replace("internal sealed class XPScriptUIGrid\n{", "internal sealed class XPScriptUIGrid : XPScriptUIComponent\n{", StringComparison.Ordinal)
                .Replace("internal XPScriptUIGrid(XPScriptUIForm form, int columns, string name = \"\")\n    {", "internal XPScriptUIGrid(XPScriptUIForm form, int columns, string name = \"\") : base(form, \"Grid\")\n    {", StringComparison.Ordinal)
                .Replace("_grids.Add(gridName, grid);", "_grids.Add(gridName, grid); RegisterComponent(grid);", StringComparison.Ordinal)
                .Replace("_tabs.Add(tab);", "_tabs.Add(tab); RegisterComponent(tab);", StringComparison.Ordinal)
                .Replace("field.GridName = name;", "field.GridName = name; field.Parent = _grids[name];", StringComparison.Ordinal)
                .Replace("_modal = false;\n        _visible = true;", "_modal = false;\n        XPScriptUI.Activate(this);", StringComparison.Ordinal)
                .Replace("public void Hide() => Close();", "public void Hide() { XPScriptUI.Deactivate(this); }", StringComparison.Ordinal);
            if (isAndroidTarget && !generated.Contains("public void Show(object? modalValue)", StringComparison.Ordinal))
            {
                const string mobileFormApi = "    public void Show(object? modalValue) { _modal = Convert.ToBoolean(modalValue, System.Globalization.CultureInfo.CurrentCulture); XPScriptUI.Activate(this); }\n    public void RefreshForm() => XPScriptUI.Activate(this);\n    public void Hide() => XPScriptUI.Deactivate(this);\n";
                generated = generated.Replace("internal sealed partial class XPScriptUIForm : XPScriptUIComponent\n{\n", "internal sealed partial class XPScriptUIForm : XPScriptUIComponent\n{\n" + mobileFormApi, StringComparison.Ordinal)
                    .Replace("internal sealed class XPScriptUIForm : XPScriptUIComponent\n{\n", "internal sealed class XPScriptUIForm : XPScriptUIComponent\n{\n" + mobileFormApi, StringComparison.Ordinal);
                if (!generated.Contains("public void Show(object? modalValue)", StringComparison.Ordinal))
                {
                    var formStart = generated.IndexOf("internal sealed partial class XPScriptUIForm", StringComparison.Ordinal);
                    if (formStart < 0) formStart = generated.IndexOf("internal sealed class XPScriptUIForm\n", StringComparison.Ordinal);
                    var formBrace = formStart < 0 ? -1 : generated.IndexOf('{', formStart);
                    if (formBrace >= 0) generated = generated.Insert(formBrace + 1, "\n" + mobileFormApi);
                }
            }
            if (isAndroidTarget)
            {
                generated = generated.Replace(
                    "    public void RefreshForm()\n    {\n        XPScriptUI.Activate(this);\n        if (XPScriptUIDesktopAdapter.IsAvailable)\n        {\n            XPScriptUIDesktopAdapter.Show(this, _fields, _data, ApplyDesktopValue, ApplyDesktopValues);\n            return;\n        }\n        if (XPScriptUIWebAdapter.IsAvailable)\n            XPScriptUIWebAdapter.WriteHtml(RenderWebForm(false));\n    }",
                    "    public void RefreshForm() => XPScriptUI.Activate(this);",
                    StringComparison.Ordinal);
            }
            if (!generated.Contains("class XPScriptHttpClient", StringComparison.Ordinal))
                generated += Environment.NewLine + NativeHttpRuntimeSource.Code;
            if (generated.Contains("XPScriptTlsValidationState", StringComparison.Ordinal) &&
                !generated.Contains("internal sealed class XPScriptTlsValidationState", StringComparison.Ordinal))
                generated += Environment.NewLine + AstTlsRuntimeCode();
            if (generated.Contains("XPScriptHttpCoreHelpers", StringComparison.Ordinal) &&
                !generated.Contains("internal static class XPScriptHttpCoreHelpers", StringComparison.Ordinal))
                generated += Environment.NewLine + HttpCoreRuntimeSource.Code + HttpJsonRuntimeSource.Code;
        }
        using var assetScope = UIFormAssetCompileContext.Push(embedAssets);
        generated = UIFormAppAssets.InstallEmbeddedAssets(generated, sourcePath);
        if (usesAi)
        {
            generated += Environment.NewLine + AiRuntimeSource.Code + Environment.NewLine + AiToolRuntimeSource.Code;
            generated = new AiSessionRuntimePostProcessor().Transform(generated);
            generated = new AiPromptSchemaRuntimePostProcessor().Transform(generated);
        }
        generated = RemoveDuplicateTlsRuntime(generated);
        if (runtimeFeatures.Ui && AstRuntimeFeatureSupport.HasIdentifierIncludingTopLevel(runtimeSyntax, "UIForm"))
        {
            if (!generated.Contains("public bool IsDataValid => ValidateData().Valid", StringComparison.Ordinal))
                generated += Environment.NewLine + (usesUIFormSchema ? UIFormValidationRuntimeSource.Code : UIFormValidationRuntimeSource.SchemaFreeCode);
            if (!generated.Contains("public string ValidationError { get; internal set; }", StringComparison.Ordinal))
                generated = generated.Replace("    public List<string> Options { get; } = [];\n",
                    "    public List<string> Options { get; } = [];\n    public string ValidationError { get; internal set; } = string.Empty;\n", StringComparison.Ordinal);
            generated = new UIFormEventDispatcherPostProcessor().Transform(generated);
        }
        if (usesUIFormSchema &&
            !generated.Contains("internal sealed class XPScriptJsonSchema", StringComparison.Ordinal))
            generated += Environment.NewLine + JsonSchemaRuntimeSource.Code;
        if (generatedSourceTransform is not null)
            generated = generatedSourceTransform(generated);
        if (string.Equals(destination, "maui-windows", StringComparison.OrdinalIgnoreCase))
        {
            generated = generated
                .Replace("XPScriptUIDesktopAdapter.Show(this, _fields, _data, ApplyDesktopValue, ApplyDesktopValues)",
                    "XPScriptUIMauiAdapter.Show(this, ApplyDesktopValue)", StringComparison.Ordinal)
                .Replace("XPScriptUIDesktopAdapter.ShowDialog(this, _fields, _data, ApplyDesktopValue, ApplyDesktopValues)",
                    "XPScriptUIMauiAdapter.ShowDialog(this, ApplyDesktopValue)", StringComparison.Ordinal)
                .Replace("XPScriptUIDesktopAdapter.ShowDialog(this, _fields, _data, null, null)",
                    "XPScriptUIMauiAdapter.ShowDialog(this, (_, _) => { })", StringComparison.Ordinal)
                .Replace("if (!XPScriptUIDesktopAdapter.IsAvailable)", "if (!XPScriptUIMauiAdapter.IsAvailable)", StringComparison.Ordinal)
                .Replace("if (XPScriptUIDesktopAdapter.IsAvailable)", "if (XPScriptUIMauiAdapter.IsAvailable)", StringComparison.Ordinal)
                .Replace("XPScriptUIDesktopAdapter.Close(_instanceId)", "XPScriptUIMauiAdapter.Close(_instanceId)", StringComparison.Ordinal)
                .Replace("XPScriptUIDesktopAdapter.TryIsVisible(_instanceId, _visible)", "XPScriptUIMauiAdapter.TryIsVisible(_instanceId, _visible)", StringComparison.Ordinal);
            generated = generated
                .Replace("public void FocusNext() => MoveFocus(1);", "public void FocusNext() { var current = XPScriptUIMauiAdapter.GetFocusedField(InstanceId); var next = XPScriptUIMauiAdapter.FocusNext(InstanceId, current, 1); if (next.Length > 0) FocusHostTarget(next); else MoveFocus(1); }", StringComparison.Ordinal)
                .Replace("public void FocusPrevious() => MoveFocus(-1);", "public void FocusPrevious() { var current = XPScriptUIMauiAdapter.GetFocusedField(InstanceId); var next = XPScriptUIMauiAdapter.FocusNext(InstanceId, current, -1); if (next.Length > 0) FocusHostTarget(next); else MoveFocus(-1); }", StringComparison.Ordinal);
            generated = MauiWindowsIntegration.TransformGeneratedSource(generated);
        }
        phaseTiming.Mark("emission");
        // AST applications emit a static Program container. UI
        // post-processors share runtime snippets with the legacy Script
        // container, so normalize any late-injected type references after all
        // post-processors have run and before Roslyn sees the generated source.
        if (generated.Contains("internal static class Program", StringComparison.Ordinal))
            generated = generated.Replace("typeof(Script)", "typeof(Program)", StringComparison.Ordinal);
        if (isMauiWindowsTarget && generated.Contains("Program.Array(", StringComparison.Ordinal))
            generated = generated.Replace("Program.Array(", "global::System.Array(", StringComparison.Ordinal);
        if (isMauiWindowsTarget)
            generated = generated.Replace("XPScriptUIDesktopAdapter.TryGetFocusedField(InstanceId, _initialFocus)", "XPScriptUIMauiAdapter.TryGetFocusedField(InstanceId, _initialFocus)", StringComparison.Ordinal)
                .Replace("XPScriptUIDesktopAdapter.FocusField(InstanceId, target.Name)", "XPScriptUIMauiAdapter.FocusField(InstanceId, target.Name)", StringComparison.Ordinal)
                .Replace("XPScriptUIDesktopAdapter.FocusField(InstanceId, name)", "XPScriptUIMauiAdapter.FocusField(InstanceId, name)", StringComparison.Ordinal)
                .Replace("XPScriptUIDesktopAdapter.Announce(InstanceId, _announcement, _announcementPriority)", "XPScriptUIMauiAdapter.Announce(InstanceId, _announcement, _announcementPriority)", StringComparison.Ordinal)
                .Replace("XPScriptUIDesktopAdapter.Center(_instanceId)", "XPScriptUIMauiAdapter.Center(_instanceId)", StringComparison.Ordinal)
                .Replace("XPScriptUIDesktopAdapter.BringToFront(_instanceId)", "XPScriptUIMauiAdapter.BringToFront(_instanceId)", StringComparison.Ordinal);
        if (isMauiWindowsTarget)
            generated = generated.Replace("XPScriptUIDesktopAdapter.WebViewCommand(", "XPScriptUIMauiAdapter.WebViewCommand(", StringComparison.Ordinal);
        if ((generated.Contains("XPScriptUIAdditionalFieldRuntime.", StringComparison.Ordinal) ||
             generated.Contains("XPScriptUIRemoteOption", StringComparison.Ordinal)) &&
            !generated.Contains("internal static class XPScriptUIAdditionalFieldRuntime", StringComparison.Ordinal))
            generated += Environment.NewLine + UIFormAdditionalFieldsPostProcessor.RuntimeSupportCode;
        if (generated.Contains("XPScriptUIDesktopAdapter", StringComparison.Ordinal) &&
            !isMauiWindowsTarget && !generated.Contains("class XPScriptHttpClient", StringComparison.Ordinal))
            generated += Environment.NewLine + HttpCoreRuntimeSource.Code + NativeHttpRuntimeSource.Code +
                HttpJsonRuntimeSource.Code + AstTlsRuntimeCode();
        if (isMauiWindowsTarget && generated.Contains("XPScriptUIDesktopAdapter", StringComparison.Ordinal))
            generated += Environment.NewLine + UIExtensionAstCompatibilitySource.Code;
        if (runtimeFeatures.Ui && !isMauiWindowsTarget && !generated.Contains("internal static class XPScriptUIDesktopAdapter", StringComparison.Ordinal))
            generated += Environment.NewLine + UIExtensionAstCompatibilitySource.Code;
        if (!generated.Contains("internal static class XPScriptDebugRuntime", StringComparison.Ordinal))
            generated += Environment.NewLine + SourceLineRuntimeSource.Code;
        AstRuntimeDependencyGuard.Validate(generated, sourcePath);
        var applicationMarkers = AstApplicationSupport.BuildMarkers(unit, fullSource, sourcePath);
        if (emitSourceOnly)
            return generated + Environment.NewLine + applicationMarkers;
        string outputResult;
        if (applicationMarkers.Length != 0)
            outputResult = await RunCompiler.CompileGeneratedWithDependenciesAsync(generated + Environment.NewLine + applicationMarkers, outputDirectory, CompilerDiagnosticMode.Debug, cancellationToken, runtimeIdentifier, managedReferences.Managed, sourcePath, generatedSourceTransform is not null ? "Script" : null, destination).ConfigureAwait(false);
        else if (runtimeIdentifier is not null || destination is not null || CompilePublishLayoutContext.IsConfigured)
            outputResult = await RunCompiler.CompileGeneratedWithDependenciesAsync(generated, outputDirectory, CompilerDiagnosticMode.Debug, cancellationToken, runtimeIdentifier, managedReferences.Managed, sourcePath, generatedSourceTransform is not null ? "Script" : null, destination).ConfigureAwait(false);
        else
            outputResult = await RunRoslynCompiler.CompileAsync(generated, outputDirectory, cancellationToken: cancellationToken).ConfigureAwait(false);
        phaseTiming.Mark("roslyn_build");
        phaseTiming.Write(sourcePath);
        new NativeDependencyPackager(runtimeIdentifier ?? CompilerDriver.CurrentRuntimeIdentifier()).Stage(sourcePath, outputDirectory, nativeDependencies);
        if (!emitSourceOnly)
            PersistentAstCompilationCache.Store(outputDirectory, sourcePath, source, includeResult,
                runtimeIdentifier, securityMode, restricted, sourceRoots, embedAssets, emitSourceOnly,
                generatedSourceTransform is not null, outputResult);
        return outputResult;
    }

    private static (string Dispatch, string Cloners) BuildTypeCloneSupport(IEnumerable<ClassDeclarationSyntax> declarations,
        IReadOnlySet<string> valueTypeNames,
        IReadOnlyDictionary<string, IReadOnlyDictionary<string, TypeArrayFieldMetadata>> typeArrayFields)
    {
        var typeClasses = declarations
            .Where(declaration => valueTypeNames.Contains(declaration.Identifier.Text))
            .ToArray();
        var dispatch = string.Join(Environment.NewLine, typeClasses.Select(declaration =>
            $"        __xps_user_classes.Xp{declaration.Identifier.Text} typedValue => Clone{declaration.Identifier.Text}(typedValue),"));
        var clones = string.Join(Environment.NewLine, typeClasses.Select(declaration =>
        {
            var typeName = declaration.Identifier.Text;
            var statements = new List<string>();
            foreach (var field in declaration.Members.OfType<FieldDeclarationSyntax>())
            {
                var fieldName = EscapeCSharpIdentifier(field.Identifier.Text);
                var source = $"source.{fieldName}";
                var clone = typeArrayFields.TryGetValue(typeName, out var arrays) && arrays.ContainsKey(field.Identifier.Text)
                    ? $"CloneArray({source})"
                    : valueTypeNames.Contains(field.Type.Identifier.Text)
                        ? $"(__xps_user_classes.Xp{field.Type.Identifier.Text})CloneValue({source})!"
                        : source;
                statements.Add($"        copy.{fieldName} = {clone};");
            }
            return $"    private static __xps_user_classes.Xp{typeName} Clone{typeName}(__xps_user_classes.Xp{typeName} source)\n    {{\n        var copy = new __xps_user_classes.Xp{typeName}();\n{string.Join(Environment.NewLine, statements)}\n        return copy;\n    }}";
        }));
        return (dispatch, clones);
    }

    private static string AstArrayRuntimeCode()
    {
        const string startMarker = "internal interface IXPScriptArrayStorage";
        const string endMarker = "internal sealed class LSByRefValue";
        var source = CoreCompatibilityRuntimeSource.Code;
        var start = source.IndexOf(startMarker, StringComparison.Ordinal);
        var end = source.IndexOf(endMarker, start, StringComparison.Ordinal);
        if (start < 0 || end < 0)
            throw new InvalidOperationException("AST array runtime source markers are missing.");
        return source[start..end]
            .Replace("value is ILSObjectReference reference && reference.IsNothing", "value is null", StringComparison.Ordinal)
            .Replace("ILSObjectReference reference when reference.IsNothing => NothingArray(),", "null => NothingArray(),", StringComparison.Ordinal)
            .Replace("null => NothingArray(),\n        null => NothingArray(),", "null => NothingArray(),", StringComparison.Ordinal);
    }

    private static string AstFileRuntimeCode()
    {
        var source = CoreCompatibilityRuntimeSource.Code;
        var start = source.IndexOf("internal static class LSFileRuntime", StringComparison.Ordinal);
        var end = source.IndexOf("// Legacy marker helpers are retained", start, StringComparison.Ordinal);
        if (start < 0 || end < 0)
            throw new InvalidOperationException("AST file runtime source markers are missing.");
        return source[start..end];
    }

    private static string AstCallbackRuntimeCode()
        => CallbackRuntimeSource.Code.Replace("typeof(Script)", "typeof(Program)", StringComparison.Ordinal);

    private static string AstTlsRuntimeCode()
    {
        var source = CoreCompatibilityRuntimeSource.Code;
        var start = source.IndexOf("internal sealed class XPScriptTlsValidationState", StringComparison.Ordinal);
        var end = source.IndexOf("internal sealed class XPScriptRuntimeException", start, StringComparison.Ordinal);
        if (start < 0 || end < 0)
            throw new InvalidOperationException("AST TLS runtime source markers are missing.");
        return source[start..end];
    }

    private static string RemoveDuplicateTlsRuntime(string generated)
    {
        var tlsCode = AstTlsRuntimeCode();
        var first = generated.IndexOf(tlsCode, StringComparison.Ordinal);
        if (first < 0) return generated;
        var search = first + tlsCode.Length;
        while (true)
        {
            var duplicate = generated.IndexOf(tlsCode, search, StringComparison.Ordinal);
            if (duplicate < 0) return generated;
            generated = generated.Remove(duplicate, tlsCode.Length);
            search = duplicate;
        }
    }

    private static string AstErrorRuntimeCode()
    {
        var source = CoreCompatibilityRuntimeSource.Code;
        var start = source.IndexOf("internal static class XPScriptErrorRuntime", StringComparison.Ordinal);
        var end = source.IndexOf("internal static class LSCoreCompare", start, StringComparison.Ordinal);
        var normalizeSource = ExtendedCompatibilityRuntimeSource.Code;
        var normalizeEnd = normalizeSource.IndexOf("internal static class LSExtendedRuntime", StringComparison.Ordinal);
        return source[start..end] + normalizeSource[..normalizeEnd];
    }

    private static IReadOnlyDictionary<ClassDeclarationSyntax, AstClassMethodSupport.SourceContext> BuildClassSourceContexts(
        CompilationUnitSyntax packageSyntax)
    {
        var contexts = new Dictionary<ClassDeclarationSyntax, AstClassMethodSupport.SourceContext>(ReferenceEqualityComparer.Instance);
        foreach (var fragment in packageSyntax.SourceFragments)
        {
            var normalizedSource = fragment.Source.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');
            var sourceMap = new SourceMap(normalizedSource.Split('\n')
                .Select((line, index) => new SourceMap.Location(fragment.SourcePath, index + 1, line)).ToArray());
            foreach (var declaration in fragment.Syntax.Declarations.OfType<ClassDeclarationSyntax>())
                contexts[declaration] = new AstClassMethodSupport.SourceContext(fragment.SourcePath, fragment.Source, sourceMap);
        }
        return contexts;
    }

    internal static IReadOnlyList<BoundStatement> BindProcedure(IReadOnlyList<StatementSyntax> procedureStatements, SymbolTable scope,
        IReadOnlyList<ParameterSymbol> parameters, XpTypeSymbol? returnType, string? functionName, LocalSymbol? result,
        string identity, string sourcePath, string transformedSource, string fullSource, bool allowDynamicConversions = true,
        IReadOnlyList<string>? dependencies = null, string? semanticContext = null,
        BoundExpression? implicitReceiver = null, int optionBase = 0,
        IReadOnlyDictionary<string, IReadOnlyDictionary<string, TypeArrayFieldMetadata>>? typeArrayFields = null,
        IReadOnlySet<string>? userDefinedValueTypes = null)
    {
            var signature = string.Join(";", parameters.Select(parameter =>
                $"{parameter.Name}:{parameter.Type.FullName}:{parameter.SemanticType?.Name}:{parameter.IsByRef}"))
                + $"|return:{returnType?.Name}|function:{functionName}|result:{result?.Name}";
            var procedureStart = procedureStatements.Count == 0 ? 0 : procedureStatements.Min(statement => statement.Span.Start);
            var procedureEnd = procedureStatements.Count == 0 ? 0 : procedureStatements.Max(statement => statement.Span.End);
            var procedureSource = procedureStart >= 0 && procedureEnd >= procedureStart && procedureEnd <= transformedSource.Length
                ? transformedSource[procedureStart..procedureEnd]
                : identity;
            var cacheKey = BoundTreeCache.CreateKey(identity, procedureSource,
                BoundTreeCache.DependencyFingerprint(dependencies, sourcePath), semanticContext ?? string.Empty,
                signature, allowDynamicConversions);
            if (BoundTreeCache.TryGet(cacheKey, out var cachedTree))
                return cachedTree;
            var allProcedureStatements = FlattenStatements(procedureStatements).ToArray();
            var labels = allProcedureStatements.OfType<LabelStatementSyntax>()
                .GroupBy(label => label.Identifier.Text, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(group => group.Key, group => group.First(), StringComparer.OrdinalIgnoreCase);
            var duplicateLabel = allProcedureStatements.OfType<LabelStatementSyntax>()
                .GroupBy(label => label.Identifier.Text, StringComparer.OrdinalIgnoreCase)
                .FirstOrDefault(group => group.Count() > 1)?.Skip(1).FirstOrDefault();
            if (duplicateLabel is not null)
                throw MappedDiagnosticFromTransformed(duplicateLabel.Span, sourcePath, transformedSource, fullSource, $"Duplicate label '{duplicateLabel.Identifier.Text}'.");
            foreach (var transfer in allProcedureStatements.OfType<GoToStatementSyntax>().Where(transfer => !transfer.IsGoSub))
                if (!labels.ContainsKey(transfer.Target.Text))
                    throw MappedDiagnosticFromTransformed(transfer.Span, sourcePath, transformedSource, fullSource, $"Unknown label '{transfer.Target.Text}'.");
            foreach (var control in allProcedureStatements)
            {
                var target = control switch
                {
                    OnErrorStatementSyntax error when error.ActionKeyword.Kind != SyntaxKind.ResumeKeyword && error.TargetToken?.Text != "0" => error.TargetToken,
                    ResumeStatementSyntax resume when resume.TargetToken?.Kind == SyntaxKind.IdentifierToken => resume.TargetToken,
                    _ => null
                };
                if (target is not null && !labels.ContainsKey(target.Text))
                    throw MappedDiagnosticFromTransformed(control.Span, sourcePath, transformedSource, fullSource, $"Unknown label '{target.Text}'.");
            }
            ValidateLoopEntryTransfers(procedureStatements, labels, sourcePath, transformedSource, fullSource);
            var goSubTargets = FlattenStatements(procedureStatements).OfType<GoToStatementSyntax>()
                .Where(item => item.IsGoSub)
                .Select(item => item.Target.Text)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
            var topLevelLabels = goSubTargets.Count > 0
                ? procedureStatements
                    .Select((statement, index) => (statement, index))
                    .Where(item => item.statement is LabelStatementSyntax label && goSubTargets.Contains(label.Identifier.Text))
                    .Select(item => (Label: (LabelStatementSyntax)item.statement, item.index))
                    .ToArray()
                : [];
            var goSubLabels = topLevelLabels.Select(item => item.Label.Identifier.Text)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
            var mainSyntax = new List<StatementSyntax>();
            var helperSyntax = new Dictionary<string, IReadOnlyList<StatementSyntax>>(StringComparer.OrdinalIgnoreCase);
            for (var index = 0; index < procedureStatements.Count;)
            {
                if (procedureStatements[index] is LabelStatementSyntax label && goSubLabels.Contains(label.Identifier.Text))
                {
                    var end = index + 1;
                    while (end < procedureStatements.Count && procedureStatements[end] is not LabelStatementSyntax)
                        end++;
                    helperSyntax[label.Identifier.Text] = procedureStatements.Skip(index + 1).Take(end - index - 1).ToArray();
                    index = end;
                    continue;
                }
                mainSyntax.Add(procedureStatements[index]);
                index++;
            }
            foreach (var transfer in FlattenStatements(mainSyntax).OfType<GoToStatementSyntax>().Where(item => item.IsGoSub))
                if (!helperSyntax.ContainsKey(transfer.Target.Text))
                    throw MappedDiagnosticFromTransformed(transfer.Span, sourcePath, transformedSource, fullSource, $"Unknown GoSub label '{transfer.Target.Text}'.");
            var binder = new StatementBinder(scope, returnType, returnType is not null, allowDynamicConversions, functionName, result, identity,
                allowDynamicConversions: allowDynamicConversions, implicitReceiver: implicitReceiver, optionBase: optionBase,
                typeArrayFields: typeArrayFields, userDefinedValueTypes: userDefinedValueTypes);
            var bound = mainSyntax.Select(binder.Bind).OfType<BoundStatement>().ToList();
            if (binder.Diagnostics.Count > 0)
                throw SyntaxDiagnosticsException(binder.Diagnostics, sourcePath, transformedSource, fullSource);
            var boundHelpers = new Dictionary<string, IReadOnlyList<BoundStatement>>(StringComparer.OrdinalIgnoreCase);
            var bindingHelpers = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            IReadOnlyList<BoundStatement> InlineErrorHandlers(IReadOnlyList<BoundStatement> statements)
            {
                var inlinedStatements = statements.ToList();
                var existing = BoundStatementTraversal.Descendants(inlinedStatements).OfType<BoundLabelStatement>()
                    .Select(item => item.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
                foreach (var handler in BoundStatementTraversal.Descendants(inlinedStatements).OfType<BoundOnErrorStatement>()
                             .Where(item => item.Target is not null).ToArray())
                {
                    if (existing.Contains(handler.Target!)) continue;
                    if (helperSyntax.TryGetValue(handler.Target!, out _))
                    {
                        inlinedStatements.Add(new BoundLabelStatement(handler.Target!));
                        inlinedStatements.AddRange(BindGoSubHelper(handler.Target!));
                    }
                    else if (labels.TryGetValue(handler.Target!, out var handlerLabel))
                    {
                        var handlerIndex = -1;
                        for (var index = 0; index < procedureStatements.Count; index++)
                            if (ReferenceEquals(procedureStatements[index], handlerLabel)) { handlerIndex = index; break; }
                        if (handlerIndex < 0) continue;
                        var handlerEnd = procedureStatements.Count;
                        for (var index = handlerIndex + 1; index < procedureStatements.Count; index++)
                        {
                            if (procedureStatements[index] is LabelStatementSyntax) { handlerEnd = index; break; }
                        }
                        var handlerSyntax = procedureStatements.Skip(handlerIndex + 1).Take(handlerEnd - handlerIndex - 1).ToArray();
                        var handlerBinder = new StatementBinder(scope, returnType, returnType is not null, allowDynamicConversions, functionName, result, identity,
                            allowDynamicConversions: allowDynamicConversions, allowGoSubReturn: true, implicitReceiver: implicitReceiver, optionBase: optionBase,
                            typeArrayFields: typeArrayFields, userDefinedValueTypes: userDefinedValueTypes);
                        var handlerBound = handlerSyntax.Select(handlerBinder.Bind).OfType<BoundStatement>().ToArray();
                        if (handlerBinder.Diagnostics.Count > 0)
                            throw SyntaxDiagnosticsException(handlerBinder.Diagnostics, sourcePath, transformedSource, fullSource);
                        inlinedStatements.Add(new BoundLabelStatement(handler.Target!));
                        inlinedStatements.AddRange(handlerBound);
                    }
                    else continue;
                    existing.Add(handler.Target!);
                }
                return inlinedStatements;
            }
            IReadOnlyList<BoundStatement> BindGoSubHelper(string name)
            {
                if (boundHelpers.TryGetValue(name, out var cached))
                    return cached;
                if (!helperSyntax.TryGetValue(name, out var syntax))
                    throw MappedDiagnosticFromTransformed(bound.First(statement => statement is BoundGoSubStatement call &&
                        call.Target.Equals(name, StringComparison.OrdinalIgnoreCase)).Span!.Value,
                        sourcePath, transformedSource, fullSource, $"Unknown GoSub label '{name}'.");
                if (!bindingHelpers.Add(name))
                    throw MappedDiagnosticFromTransformed(syntax[0].Span, sourcePath, transformedSource, fullSource,
                        $"Recursive GoSub helper cycle involving '{name}' is not supported.");
                var helperBinder = new StatementBinder(scope, returnType, returnType is not null, allowDynamicConversions, functionName, result, identity,
                    allowDynamicConversions: allowDynamicConversions, allowGoSubReturn: true, implicitReceiver: implicitReceiver, optionBase: optionBase,
                    typeArrayFields: typeArrayFields, userDefinedValueTypes: userDefinedValueTypes);
                var helperBound = syntax.Select(helperBinder.Bind).OfType<BoundStatement>().ToArray();
                if (helperBinder.Diagnostics.Count > 0)
                    throw SyntaxDiagnosticsException(helperBinder.Diagnostics, sourcePath, transformedSource, fullSource);
                foreach (var call in BoundStatementTraversal.Descendants(helperBound).OfType<BoundGoSubStatement>())
                    call.Body = BindGoSubHelper(call.Target);
                helperBound = InlineErrorHandlers(helperBound).ToArray();
                bindingHelpers.Remove(name);
                boundHelpers[name] = helperBound;
                return helperBound;
            }
            foreach (var call in BoundStatementTraversal.Descendants(bound).OfType<BoundGoSubStatement>())
                call.Body = BindGoSubHelper(call.Target);
            bound = InlineErrorHandlers(bound).ToList();
            foreach (var call in BoundStatementTraversal.Descendants(bound).OfType<BoundGoSubStatement>())
                if (call.Body is null)
                    throw MappedDiagnosticFromTransformed(call.Span!.Value, sourcePath, transformedSource, fullSource, $"GoSub label '{call.Target}' could not be lowered.");
            if (result is not null)
            {
                // Function-name assignment is ordinary state mutation, never
                // an early return. Fall-through returns the same slot as Exit.
                bound.Insert(0, new BoundVariableDeclarationStatement(result, result.Type == typeof(object)
                    ? new BoundLiteralExpression(null, typeof(object), result.SemanticType) : null));
                bound.Add(new BoundReturnStatement(new BoundNameExpression(result)));
            }
        BoundTreeCache.Store(cacheKey, bound);
        return bound;
    }

    internal static IReadOnlyList<BoundStatement> BindProcedure(IReadOnlyList<StatementSyntax> procedureStatements, SymbolTable scope,
        IReadOnlyList<ParameterSymbol> parameters, XpTypeSymbol? returnType, string? functionName, LocalSymbol? result,
        string identity, string sourcePath, string fullSource) =>
        BindProcedure(procedureStatements, scope, parameters, returnType, functionName, result, identity, sourcePath, fullSource, fullSource, true);

    internal static IEnumerable<StatementSyntax> FlattenStatements(IEnumerable<StatementSyntax> statements)
    {
        foreach (var statement in statements)
        {
            yield return statement;
            // Labels belong to this procedure, including branch clauses that are
            // not themselves statements. Never search the full source for targets.
            IEnumerable<StatementSyntax> children = statement switch
            {
                IfStatementSyntax value => value.ThenStatements.Concat(value.ElseIfClauses.SelectMany(clause => clause.Statements)).Concat(value.ElseStatements),
                WhileStatementSyntax value => value.Statements,
                DoStatementSyntax value => value.Statements,
                ForStatementSyntax value => value.Statements,
                ForAllStatementSyntax value => value.Statements,
                SelectStatementSyntax value => value.Cases.SelectMany(clause => clause.Statements),
                _ => []
            };
            foreach (var child in children)
                foreach (var nested in FlattenStatements([child]))
                    yield return nested;
        }
    }

    private static void ValidateLoopEntryTransfers(IEnumerable<StatementSyntax> statements,
        IReadOnlyDictionary<string, LabelStatementSyntax> labels, string sourcePath, string transformedSource, string fullSource)
    {
        var scopes = FlattenStatements(statements)
            .Where(statement => statement is ForStatementSyntax or ForAllStatementSyntax)
            .ToArray();
        foreach (var transfer in FlattenStatements(statements).OfType<GoToStatementSyntax>().Where(item => !item.IsGoSub))
        {
            if (!labels.TryGetValue(transfer.Target.Text, out var label)) continue;
            if (label.Span.Start > transfer.Span.Start &&
                FlattenStatements(statements).OfType<DimStatementSyntax>().Any(declaration =>
                    declaration.Span.Start > transfer.Span.Start && declaration.Span.End < label.Span.Start && declaration.Initializer is not null))
                throw MappedDiagnosticFromTransformed(transfer.Span, sourcePath, transformedSource, fullSource,
                    $"GoTo cannot jump over local declaration to label '{label.Identifier.Text}'. Move the declaration before the GoTo or move the label before the declaration.");
            var sourceScope = InnermostContaining(scopes, transfer.Span);
            var targetScope = InnermostContaining(scopes, label.Span);
            if (!ReferenceEquals(sourceScope, targetScope))
                throw MappedDiagnosticFromTransformed(transfer.Span, sourcePath, transformedSource, fullSource,
                    $"GoTo target '{label.Identifier.Text}' is outside the current For/ForAll scope. GoTo is only allowed within the same loop scope.");
        }
    }

    private static StatementSyntax? InnermostContaining(IEnumerable<StatementSyntax> scopes, TextSpan span)
        => scopes.Where(scope => scope.Span.Start <= span.Start && scope.Span.End >= span.End)
            .OrderBy(scope => scope.Span.Length).FirstOrDefault();

    private static void DeclareNativeStatic(SymbolTable symbols, string name, IReadOnlyList<Type> parameterTypes, string targetName, XpTypeSymbol? semanticReturnType = null)
    {
        var function = new FunctionSymbol(name, typeof(object), parameterTypes, semanticReturnType ?? XpTypeSymbol.Variant,
            parameterTypes.Select(type => type == typeof(byte) ? XpTypeSymbol.FromClr(type) : XpTypeSymbol.Variant).ToArray())
        {
            IsNativeStatic = true,
            NativeTargetName = targetName
        };
        symbols.Declare(function);
    }

    private static void DeclareOptionalSignatures(SymbolTable symbols, string name, Type returnType, IReadOnlyList<ParameterSyntax> parameters,
        string? emittedMemberName = null, bool isUserDefined = false)
    {
        // Only a trailing Optional suffix can be omitted by a shorter call.
        // Explicit empty argument slots require separate call-syntax lowering.
        for (var count = parameters.Count - 1; count >= 0 && parameters[count].IsOptional; count--)
        {
            var shortenedTypes = parameters.Take(count).Select(parameter => ResolveParameterType(parameter, symbols)).ToArray();
            var shortenedModes = parameters.Take(count).Select(p => p.IsByRef).ToArray();
            if (symbols.LookupAll(name).OfType<FunctionSymbol>().Any(existing =>
                existing.ParameterTypes.SequenceEqual(shortenedTypes.Select(type => type.RuntimeType)) &&
                existing.ByRefParameters is not null && existing.ByRefParameters.SequenceEqual(shortenedModes)))
                continue;
            symbols.Declare(new FunctionSymbol(name, returnType,
                shortenedTypes.Select(type => type.RuntimeType).ToArray(), null, shortenedTypes, shortenedModes)
                {
                    IsOptionalForwarding = true,
                    EmittedMemberName = emittedMemberName,
                    IsUserDefined = isUserDefined,
                    ParameterNames = parameters.Take(count).Select(parameter => parameter.Identifier.Text).ToArray(),
                    ParameterTypeNames = parameters.Take(count).Select(SourceParameterTypeName).ToArray()
                });
        }
    }

    private static string SourceParameterTypeName(ParameterSyntax parameter)
    {
        if (parameter.IsList) return "List";
        var typeName = parameter.Type?.Identifier.Text ?? "Variant";
        typeName = typeName.Equals("Int", StringComparison.OrdinalIgnoreCase) ? "Integer"
            : typeName.Equals("Bool", StringComparison.OrdinalIgnoreCase) ? "Boolean"
            : typeName;
        return parameter.IsArray ? typeName + "()" : typeName;
    }

    private static bool SameClassMethodSignature(SubDeclarationSyntax left, SubDeclarationSyntax right) =>
        left.Identifier.Text.Equals(right.Identifier.Text, StringComparison.OrdinalIgnoreCase) &&
        left.Parameters.Count == right.Parameters.Count &&
        left.Parameters.Zip(right.Parameters, (a, b) => a.IsByRef == b.IsByRef &&
            string.Equals(a.Type?.Identifier.Text, b.Type?.Identifier.Text, StringComparison.OrdinalIgnoreCase)).All(match => match);

    private static bool SameClassMethodSignature(FunctionDeclarationSyntax left, FunctionDeclarationSyntax right) =>
        left.Identifier.Text.Equals(right.Identifier.Text, StringComparison.OrdinalIgnoreCase) &&
        left.Parameters.Count == right.Parameters.Count &&
        left.Parameters.Zip(right.Parameters, (a, b) => a.IsByRef == b.IsByRef &&
            string.Equals(a.Type?.Identifier.Text, b.Type?.Identifier.Text, StringComparison.OrdinalIgnoreCase)).All(match => match);

    internal static XpTypeSymbol ResolveParameterType(ParameterSyntax parameter, SymbolTable? symbols)
    {
        var element = symbols is null ? ResolveValueType(parameter.Type) : AstClassMethodSupport.DeclaredType(parameter.Type, symbols);
        if (parameter.IsList) return XpTypeSymbol.ListOf(element);
        return parameter.IsArray ? XpTypeSymbol.ArrayOf(element, parameter.ArrayRank) : element;
    }

    private static XpTypeSymbol ResolveValueType(TypeSyntax? type)
    {
        if (type is null || type.Identifier.Text.Equals("Variant", StringComparison.OrdinalIgnoreCase))
            return XpTypeSymbol.Variant;

        var name = type.Identifier.Text.Trim().ToUpperInvariant();
        if (name is "BYTE" or "BOOLEAN" or "STRING" or "INTEGER" or "LONG" or "SINGLE" or "DOUBLE" or "CURRENCY")
            return XpTypeSymbol.FromClr(ResolveRuntimeType(name));

        return BoundExpressionEmitter.RuntimeObjectType(type.Identifier.Text) is not null
            ? XpTypeSymbol.User(type.Identifier.Text)
            : XpTypeSymbol.FromClr(ResolveRuntimeType(type.Identifier.Text));
    }

    internal static void ValidateOptionalDeclarations(IReadOnlyList<ParameterSyntax> parameters, string sourcePath, string source)
    {
        var optionalSeen = false;
        foreach (var parameter in parameters)
        {
            if (parameter.IsOptional)
            {
                optionalSeen = true;
                continue;
            }

            if (optionalSeen)
                throw OptionalDiagnostic(parameter, sourcePath, source,
                    $"Required parameter '{parameter.Identifier.Text}' cannot follow an Optional parameter.");
            if (parameter.DefaultValue is not null)
                throw OptionalDiagnostic(parameter, sourcePath, source,
                    $"Parameter '{parameter.Identifier.Text}' must be declared Optional when it has a default value.");
        }
    }

    private static CompilerException OptionalDiagnostic(ParameterSyntax parameter, string sourcePath, string source, string message)
    {
        var start = SourceTextMap.GetPosition(source, parameter.Span.Start);
        var end = SourceTextMap.GetPosition(source, parameter.Span.End);
        var diagnostic = new CompileDiagnostic
        {
            File = Path.GetFileName(sourcePath), Line = start.Line, Position = start.Column,
            EndLine = end.Line, EndColumn = end.Column, Description = message,
            DiagnosticCode = CompilerDiagnosticCodes.InvalidSyntax, Severity = "error",
            Category = "semantic"
        };
        return new CompilerException(message, CompilerDiagnosticCodes.InvalidSyntax, "semantic", [diagnostic]);
    }

    internal static CompilerException SyntaxDiagnosticException(SyntaxDiagnostic diagnostic, string sourcePath, string source)
        => SyntaxDiagnosticException(diagnostic, sourcePath, source, source);

    internal static CompilerException SyntaxDiagnosticException(SyntaxDiagnostic diagnostic, string sourcePath, string transformedSource, string fullSource)
        => SyntaxDiagnosticsException([diagnostic], sourcePath, transformedSource, fullSource);

    private static CompilerException SyntaxDiagnosticsException(IReadOnlyList<SyntaxDiagnostic> diagnostics, string sourcePath, string transformedSource, string fullSource)
    {
        var diagnostic = diagnostics[0];
        var span = MapTransformedSpan(diagnostic.Span, transformedSource, fullSource);
        span = PreserveProcedureArityLocation(diagnostic, span, fullSource);
        var start = SourceTextMap.GetPosition(fullSource, span.Start);
        var end = SourceTextMap.GetPosition(fullSource, span.End);
        var diagnosticProperties = diagnostic.Properties?.ToList();
        if (diagnostic.Code == "XPS1006" && diagnosticProperties is null)
        {
            diagnosticProperties = [new() { Name = "foundToken", Value = "end-of-file" }, new() { Name = "expectedConstruct", Value = "\"" }];
            start = start with { Column = end.Column };
            end = start with { Column = start.Column + 1 };
        }
        var mapped = new CompileDiagnostic
        {
            File = Path.GetFileName(sourcePath), Line = start.Line, Position = start.Column,
            EndLine = end.Line, EndColumn = end.Column, Description = diagnostic.Message,
            DiagnosticCode = diagnostic.Code, Severity = "error",
            Category = CompilerDiagnosticCatalog.Find(diagnostic.Code)?.Category
                ?? (diagnostic.Code.StartsWith("XPS2", StringComparison.Ordinal) ? "semantic" : "syntax"),
            Properties = diagnosticProperties,
            SourceCode = CompilerDiagnosticRedaction.MaskStringLiterals(GetSourceLine(fullSource, span.Start)),
            MarkedCode = CompilerDiagnosticRedaction.MaskStringLiterals(GetSourceLine(fullSource, span.Start)) + Environment.NewLine +
                new string(' ', Math.Max(0, start.Column - 1)) + "^"
        };
        var mappedDiagnostics = diagnostics.Select(item =>
        {
            var itemSpan = MapTransformedSpan(item.Span, transformedSource, fullSource);
            itemSpan = PreserveProcedureArityLocation(item, itemSpan, fullSource);
            var itemStart = SourceTextMap.GetPosition(fullSource, itemSpan.Start);
            var itemEnd = SourceTextMap.GetPosition(fullSource, itemSpan.End);
            var itemProperties = item.Properties?.ToList();
            if (item.Code == "XPS1006" && itemProperties is null)
            {
                itemProperties = [new() { Name = "foundToken", Value = "end-of-file" }, new() { Name = "expectedConstruct", Value = "\"" }];
                itemEnd = itemStart with { Column = itemStart.Column + 1 };
            }
            var sourceLine = CompilerDiagnosticRedaction.MaskStringLiterals(GetSourceLine(fullSource, itemSpan.Start));
            return new CompileDiagnostic
            {
                File = Path.GetFileName(sourcePath), Line = itemStart.Line, Position = itemStart.Column,
                EndLine = itemEnd.Line, EndColumn = itemEnd.Column, Description = item.Message,
                DiagnosticCode = item.Code, Severity = "error",
                Category = CompilerDiagnosticCatalog.Find(item.Code)?.Category
                    ?? (item.Code.StartsWith("XPS2", StringComparison.Ordinal) ? "semantic" : "syntax"),
                Properties = itemProperties, SourceCode = sourceLine,
                MarkedCode = sourceLine + Environment.NewLine + new string(' ', Math.Max(0, itemStart.Column - 1)) + "^"
            };
        }).ToArray();
        return new CompilerException(diagnostic.Message, diagnostic.Code, mapped.Category, mappedDiagnostics);
    }

    private static TextSpan PreserveProcedureArityLocation(SyntaxDiagnostic diagnostic, TextSpan span, string source)
    {
        if (diagnostic.Code != CompilerDiagnosticCodes.ArgumentCountMismatch ||
            diagnostic.Properties?.Any(property => property.Name == "actualArgumentCount") != true)
            return span;

        var line = SourceTextMap.GetPosition(source, span.Start).Line;
        var lineStart = LineStartAtLine(source, line).Start;
        return new TextSpan(lineStart, 0);
    }

    internal static CompilerException MappedDiagnostic(TextSpan span, string sourcePath, string source, string message,
        string code = CompilerDiagnosticCodes.InvalidSyntax, string category = "semantic",
        IReadOnlyList<CompileDiagnosticProperty>? properties = null)
        => MappedDiagnosticFromTransformed(span, sourcePath, source, source, message, code, category, properties);

    internal static CompilerException MappedDiagnosticFromTransformed(TextSpan span, string sourcePath, string transformedSource, string fullSource, string message,
        string code = CompilerDiagnosticCodes.InvalidSyntax, string category = "semantic",
        IReadOnlyList<CompileDiagnosticProperty>? properties = null)
    {
        var mappedSpan = MapTransformedSpan(span, transformedSource, fullSource);
        var start = SourceTextMap.GetPosition(fullSource, mappedSpan.Start);
        var end = SourceTextMap.GetPosition(fullSource, mappedSpan.End);
        var mapped = new CompileDiagnostic
        {
            File = Path.GetFileName(sourcePath), Line = start.Line, Position = start.Column,
            EndLine = end.Line, EndColumn = end.Column, Description = message,
            DiagnosticCode = code, Severity = "error", Category = category,
            Properties = properties?.ToList(),
            SourceCode = CompilerDiagnosticRedaction.MaskStringLiterals(GetSourceLine(fullSource, mappedSpan.Start))
        };
        mapped.MarkedCode = mapped.SourceCode + Environment.NewLine + new string(' ', Math.Max(0, start.Column - 1)) + "^";
        return new CompilerException(message, code, category, [mapped]);
    }

    private static TextSpan MapTransformedSpan(TextSpan span, string transformedSource, string fullSource)
    {
        if (ReferenceEquals(transformedSource, fullSource) || string.Equals(transformedSource, fullSource, StringComparison.Ordinal))
            return span;

        var transformedLine = LineStartAtOffset(transformedSource, span.Start);
        var originalLine = LineStartAtLine(fullSource, SourceTextMap.GetPosition(transformedSource, span.Start).Line);
        if (transformedLine.Text is null || originalLine.Text is null)
            return span;

        var localStart = Math.Clamp(span.Start - transformedLine.Start, 0, transformedLine.Text.Length);
        var token = Regex.Match(transformedLine.Text, $@"(?<![A-Za-z0-9_]){Regex.Escape(TokenAt(transformedLine.Text, localStart))}(?![A-Za-z0-9_])");
        if (!token.Success || string.IsNullOrEmpty(token.Value))
            return originalLine.Start + Math.Min(localStart, originalLine.Text.Length) is var fallback ? new TextSpan(fallback, span.Length) : span;

        var originalToken = Regex.Match(originalLine.Text, $@"(?<![A-Za-z0-9_]){Regex.Escape(token.Value)}(?![A-Za-z0-9_])", RegexOptions.IgnoreCase);
        if (!originalToken.Success)
            return span;
        return new TextSpan(originalLine.Start + originalToken.Index, span.Length);
    }

    private static string TokenAt(string line, int offset)
    {
        if (line.Length == 0) return string.Empty;
        var index = Math.Min(offset, line.Length - 1);
        if (!char.IsLetterOrDigit(line[index]) && line[index] != '_')
            index = Math.Min(index + 1, line.Length - 1);
        var start = index;
        while (start > 0 && (char.IsLetterOrDigit(line[start - 1]) || line[start - 1] == '_')) start--;
        var end = index;
        while (end < line.Length && (char.IsLetterOrDigit(line[end]) || line[end] == '_')) end++;
        return line[start..end];
    }

    private static (int Start, string? Text) LineStartAtOffset(string source, int offset)
    {
        var line = SourceTextMap.GetPosition(source, offset).Line;
        return LineStartAtLine(source, line);
    }

    private static (int Start, string? Text) LineStartAtLine(string source, int line)
    {
        var current = 1;
        var start = 0;
        while (current < line && start < source.Length)
        {
            if (source[start++] == '\n') current++;
        }
        if (current != line) return (0, null);
        var end = source.IndexOf('\n', start);
        if (end < 0) end = source.Length;
        return (start, source[start..end].TrimEnd('\r'));
    }

    private static void RejectUnsupported(string sourcePath, string source, TextSpan occurrence, string message)
    {
        var start = SourceTextMap.GetPosition(source, occurrence.Start);
        var end = SourceTextMap.GetPosition(source, occurrence.End);
        var diagnostic = new CompileDiagnostic
        {
            File = Path.GetFileName(sourcePath), Line = start.Line, Position = start.Column,
            EndLine = end.Line, EndColumn = end.Column, Description = message,
            DiagnosticCode = CompilerDiagnosticCodes.InvalidSyntax, Severity = "error", Category = "semantic"
        };
        throw new CompilerException(message, CompilerDiagnosticCodes.InvalidSyntax, "semantic", [diagnostic]);
    }

    private static void RejectPlatformUnsupported(string sourcePath, string source, TextSpan occurrence, string message)
    {
        var start = SourceTextMap.GetPosition(source, occurrence.Start);
        var end = SourceTextMap.GetPosition(source, occurrence.End);
        var diagnostic = new CompileDiagnostic
        {
            File = Path.GetFileName(sourcePath), Line = start.Line, Position = start.Column,
            EndLine = end.Line, EndColumn = end.Column, Description = message,
            DiagnosticCode = CompilerDiagnosticCodes.TargetApiUnavailable, Severity = "error", Category = "platform"
        };
        throw new CompilerException(message, CompilerDiagnosticCodes.TargetApiUnavailable, "platform", [diagnostic]);
    }

    private static CompilerException TargetUnavailable(string symbol, string target, string allowedTargets, string? detail)
    {
        var message = $"'{symbol}' is not available for target '{target}'." + (string.IsNullOrWhiteSpace(detail) ? "" : " " + detail);
        var diagnostic = new CompileDiagnostic
        {
            Description = message,
            DiagnosticCode = CompilerDiagnosticCodes.TargetApiUnavailable,
            Category = "target",
            Properties =
            [
                new() { Name = "symbol", Value = symbol },
                new() { Name = "target", Value = target },
                new() { Name = "allowedTargets", Value = allowedTargets }
            ]
        };
        return new CompilerException(message, CompilerDiagnosticCodes.TargetApiUnavailable, "target", [diagnostic]);
    }

    internal static Type ResolveRuntimeType(string? name) => name?.Trim().ToUpperInvariant() switch
    {
        "BOOLEAN" => typeof(bool), "BYTE" => typeof(byte), "STRING" => typeof(string), "INTEGER" or "LONG" => typeof(long),
        "SINGLE" or "DOUBLE" => typeof(double), "CURRENCY" => typeof(decimal), _ => typeof(object)
    };
    private static string CSharpType(Type type) => type == typeof(void) ? "void" : type == typeof(byte) ? "byte" : type == typeof(int) ? "int" : type == typeof(long) ? "long" : type == typeof(double) ? "double" : type == typeof(float) ? "float" : type == typeof(decimal) ? "decimal" : type == typeof(bool) ? "bool" : type == typeof(string) ? "string" : type == typeof(DateTime) ? "System.DateTime" : "object";

    private static Type NativeClrType(string type) => type.Trim().ToUpperInvariant() switch
    {
        "VOID" => typeof(void), "STRING" => typeof(string), "INTEGER" => typeof(int), "LONG" => typeof(long),
        "DOUBLE" => typeof(double), "SINGLE" => typeof(float), "BOOLEAN" => typeof(bool), "BYTE" => typeof(byte),
        "CURRENCY" => typeof(decimal), "DATE" => typeof(DateTime), _ => typeof(object)
    };

    private static string NativeCSharpType(string type) => CSharpType(NativeClrType(type)) switch
    {
        "object" when !type.Equals("Variant", StringComparison.OrdinalIgnoreCase) => "object",
        var value => value
    };

    private static string GetSourceLine(string source, int offset)
    {
        offset = Math.Clamp(offset, 0, source.Length);
        var start = offset;
        while (start > 0 && source[start - 1] is not '\r' and not '\n') start--;
        var end = offset;
        while (end < source.Length && source[end] is not '\r' and not '\n') end++;
        return source[start..end];
    }

    private static string NativeConversion(string type, string value) => type.Trim().ToUpperInvariant() switch
    {
        "STRING" => $"Convert.ToString({value})!", "INTEGER" => $"Convert.ToInt32({value})", "LONG" => $"Convert.ToInt64({value})",
        "DOUBLE" => $"Convert.ToDouble({value})", "SINGLE" => $"Convert.ToSingle({value})", "BOOLEAN" => $"Convert.ToBoolean({value})",
        "BYTE" => $"Convert.ToByte({value})", "CURRENCY" => $"Convert.ToDecimal({value})", "DATE" => $"Convert.ToDateTime({value})",
        _ => value
    };
    private static string ToCSharpLiteral(string value)
    {
        if (value.Equals("True", StringComparison.OrdinalIgnoreCase)) return "true";
        if (value.Equals("False", StringComparison.OrdinalIgnoreCase)) return "false";
        if (value.StartsWith("\"", StringComparison.Ordinal) && value.EndsWith("\"", StringComparison.Ordinal))
        {
            var text = value[1..^1].Replace("\"\"", "\"", StringComparison.Ordinal);
            return "\"" + text.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("\"", "\\\"", StringComparison.Ordinal) + "\"";
        }
        return value;
    }

    private static string EscapeCSharpIdentifier(string identifier) =>
        Microsoft.CodeAnalysis.CSharp.SyntaxFacts.GetKeywordKind(identifier) == Microsoft.CodeAnalysis.CSharp.SyntaxKind.None
            ? identifier
            : "@" + identifier;

    private static IReadOnlyList<(string Name, long Value)> EnumMembers(EnumDeclarationSyntax enumeration)
    {
        var members = new List<(string Name, long Value)>();
        var nextValue = 0L;
        foreach (var member in enumeration.Members)
        {
            var value = member.ExplicitValue is { } explicitValue
                ? long.Parse(explicitValue, System.Globalization.CultureInfo.InvariantCulture)
                : nextValue;
            members.Add((member.Identifier.Text, value));
            nextValue = value + 1;
        }
        return members;
    }

    private static string ModuleArrayInitializer(IReadOnlyList<ArrayBound> bounds, string typeName)
    {
        var elementType = typeName.Trim().ToUpperInvariant() switch
        {
            "BYTE" => "byte",
            "INTEGER" or "LONG" => "long",
            "SINGLE" or "DOUBLE" => "double",
            "CURRENCY" => "decimal",
            "BOOLEAN" => "bool",
            "STRING" => "string",
            _ => "object"
        };
        if (bounds.Count == 0) return $"System.Array.Empty<{elementType}>()";
        var parsed = bounds.Select(bound => (Lower: (long)bound.Lower, Length: checked((long)bound.Upper - bound.Lower + 1))).ToArray();
        var lengths = string.Join(", ", parsed.Select(item => item.Length));
        var lowers = string.Join(", ", parsed.Select(item => item.Lower));
        return $"LSArrayRuntime.CreateManaged<{elementType}>(new[] {{ {lengths} }}, new[] {{ {lowers} }})";
    }
}
