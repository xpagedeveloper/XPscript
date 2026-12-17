using System.Reflection;
using System.Runtime.InteropServices;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using XPScript.Compiler;
using XPScript.Compiler.Binding;
using XPScript.Compiler.Emission;
using XPScript.Compiler.Syntax;

if (args.Contains("--exit-do-runtime-only") || args.Contains("--exit-for-runtime-only") || args.Contains("--exit-forall-runtime-only"))
{
    var directory = new DirectoryInfo(AppContext.BaseDirectory);
    while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "AstCompileProbe.csproj"))) directory = directory.Parent;
    var repo = directory!.Parent!.Parent!;
    var fixtures = args.Contains("--exit-forall-runtime-only") ? new[]
    {
        (Name: "exit-forall", Expected: new[] { "COUNT=1", "INNER=1" }),
        (Name: "exit-forall-error-flow", Expected: new[] { "ERROR_FLOW=1", "INNER=1" }),
        (Name: "exit-forall-cross-do", Expected: new[] { "COUNT=1" }),
        (Name: "exit-forall-cross-do-error-flow", Expected: new[] { "ERROR_FLOW=1" })
    } : args.Contains("--exit-for-runtime-only") ? new[]
    {
        (Name: "exit-for", Expected: new[] { "COUNT=11", "OUTER=1" }),
        (Name: "exit-for-error-flow", Expected: new[] { "ERROR_FLOW=11" }),
        (Name: "exit-for-cross-forall", Expected: new[] { "COUNT=1", "OUTER=1" }),
        (Name: "exit-for-cross-forall-error-flow", Expected: new[] { "ERROR_FLOW=1", "OUTER=1" })
    } : new[]
    {
        (Name: "exit-do", Expected: new[] { "INNER=1", "AFTER=1" }),
        (Name: "exit-do-error-flow", Expected: new[] { "ERROR_FLOW=1", "ERROR_AFTER=1" })
    };
    var exitDoReferences = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
        .Select(path => MetadataReference.CreateFromFile(path)).ToArray();
    foreach (var fixture in fixtures)
    {
        var fixturePath = Path.Combine(repo.FullName, "tests", "ast-compile-probe", fixture.Name + ".xps");
        var generatedSource = await AstCompiler.GenerateSourceAsync(fixturePath, Path.Combine(Path.GetTempPath(), "xps-exit-loop-" + Guid.NewGuid().ToString("N")));
        var fixtureCompilation = CSharpCompilation.Create("AstExitLoop" + fixture.Name, [CSharpSyntaxTree.ParseText(generatedSource)], exitDoReferences,
            new CSharpCompilationOptions(OutputKind.ConsoleApplication, mainTypeName: "Program", nullableContextOptions: NullableContextOptions.Enable));
        using var image = new MemoryStream();
        var fixtureEmit = fixtureCompilation.Emit(image);
        if (!fixtureEmit.Success) throw new InvalidOperationException(string.Join(Environment.NewLine, fixtureEmit.Diagnostics));
        var entry = Assembly.Load(image.ToArray()).GetType("Program")!.GetMethod("Main")!;
        using var captured = new StringWriter();
        var previous = Console.Out;
        try { Console.SetOut(captured); entry.Invoke(null, null); }
        finally { Console.SetOut(previous); }
        var actual = captured.ToString().Replace("\r", "", StringComparison.Ordinal).TrimEnd('\n').Split('\n');
        if (!actual.SequenceEqual(fixture.Expected))
            throw new InvalidOperationException($"{fixture.Name}.xps expected [{string.Join("|", fixture.Expected)}], got [{string.Join("|", actual)}].");
        var marker = args.Contains("--exit-forall-runtime-only") ? "AST_EXIT_FORALL_RUNTIME_OK"
            : args.Contains("--exit-for-runtime-only") ? "AST_EXIT_FOR_RUNTIME_OK" : "AST_EXIT_DO_RUNTIME_OK";
        Console.WriteLine($"{marker} {fixture.Name}");
    }
    try
    {
        var target = args.Contains("--exit-forall-runtime-only") ? "exit-forall-outside-loop.xps"
            : args.Contains("--exit-for-runtime-only") ? "exit-for-outside-loop.xps" : "exit-do-outside-loop.xps";
        await AstCompiler.GenerateSourceAsync(Path.Combine(repo.FullName, "tests", "ast-compile-probe", target),
            Path.Combine(Path.GetTempPath(), "xps-exit-invalid-" + Guid.NewGuid().ToString("N")));
        throw new InvalidOperationException($"{target} was accepted.");
    }
    catch (CompilerException exception) when (exception.DiagnosticCode == "XPS1012")
    {
        var marker = args.Contains("--exit-forall-runtime-only") ? "AST_EXIT_FORALL_OUTSIDE_LOOP_REJECTED"
            : args.Contains("--exit-for-runtime-only") ? "AST_EXIT_FOR_OUTSIDE_LOOP_REJECTED" : "AST_EXIT_DO_OUTSIDE_LOOP_REJECTED";
        Console.WriteLine(marker);
    }
    return;
}

if (args.Contains("--multiline-string-replace-runtime-only"))
{
    var directory = new DirectoryInfo(AppContext.BaseDirectory);
    while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "AstCompileProbe.csproj"))) directory = directory.Parent;
    var repo = directory!.Parent!.Parent!;
    var fixture = Path.Combine(repo.FullName, "samples", "multiline-string-literals.xps");
    var output = Path.Combine(Path.GetTempPath(), "xps-multiline-replace-" + Guid.NewGuid().ToString("N"));
    await AstCompiler.CompileAsync(fixture, output, RuntimeInformation.RuntimeIdentifier);
    var assembly = Assembly.LoadFile(Path.Combine(output, "Generated.dll"));
    using var captured = new StringWriter();
    var previous = Console.Out;
    try { Console.SetOut(captured); assembly.GetType("Program")!.GetMethod("Main")!.Invoke(null, null); }
    finally { Console.SetOut(previous); }
    var actual = captured.ToString().Replace("\r", "", StringComparison.Ordinal).TrimEnd('\n');
    if (!actual.Contains("PIPE=first line<LF>second \"quoted\" line<LF>third | pipe", StringComparison.Ordinal) ||
        !actual.Contains("BRACE=alpha<LF>beta \"quoted\" line<LF>gamma } brace", StringComparison.Ordinal) ||
        !actual.EndsWith("MULTILINE-STRING=OK", StringComparison.Ordinal))
        throw new InvalidOperationException("Nested Replace calls did not preserve multiline literal content: " + actual);
    Console.WriteLine("AST_MULTILINE_REPLACE_RUNTIME_OK");
    return;
}

async Task VerifyNotesRuntimeTextOnlyAsync()
{
    var fixtureRoot = new DirectoryInfo(AppContext.BaseDirectory);
    while (fixtureRoot is not null && !File.Exists(Path.Combine(fixtureRoot.FullName, "AstCompileProbe.csproj")))
        fixtureRoot = fixtureRoot.Parent;
    var fixture = Path.Combine((fixtureRoot ?? throw new Exception("AST probe fixture directory not found.")).FullName,
        "notes-runtime-text-only-next.xps");
    var output = Path.Combine(Path.GetTempPath(), "xpscript-notes-text-only-" + Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(output);
    try
    {
        var generatedSource = string.Empty;
        try
        {
            await AstCompiler.CompileWithGeneratedSourceTransformAsync(
                fixture, output, "linux-x64",
                generated => { generatedSource = generated; throw new InvalidOperationException("NOTES_TEXT_ONLY_SOURCE_CAPTURED"); });
        }
        catch (InvalidOperationException ex) when (ex.Message == "NOTES_TEXT_ONLY_SOURCE_CAPTURED") { }
        if (!generatedSource.Contains("NotesDocument NotesDatabase NotesItem", StringComparison.Ordinal) ||
            !generatedSource.Contains("COLON_REM_OK", StringComparison.Ordinal) ||
            generatedSource.Contains("internal static class XPScriptNotes\n", StringComparison.Ordinal))
            throw new InvalidOperationException("Notes names in comments or string literals incorrectly selected the Notes runtime, or string content was changed.");
        Console.WriteLine("AST_NOTES_RUNTIME_TEXT_ONLY_OK");
    }
    finally
    {
        try { Directory.Delete(output, recursive: true); } catch { }
    }
}

async Task VerifyNotesVariantSourceDispatchAsync()
{
    var fixtureRoot = new DirectoryInfo(AppContext.BaseDirectory);
    while (fixtureRoot is not null && !File.Exists(Path.Combine(fixtureRoot.FullName, "AstCompileProbe.csproj")))
        fixtureRoot = fixtureRoot.Parent;
    var fixture = Path.Combine((fixtureRoot ?? throw new Exception("AST probe fixture directory not found.")).FullName,
        "notes-variant-document-value-read.xps");
    var output = Path.Combine(Path.GetTempPath(), "xpscript-notes-variant-source-" + Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(output);
    try
    {
        var generatedSource = string.Empty;
        try
        {
            await AstCompiler.CompileWithGeneratedSourceTransformAsync(
                fixture, output, RuntimeInformation.RuntimeIdentifier,
                generated => { generatedSource = generated; throw new InvalidOperationException("NOTES_VARIANT_SOURCE_CAPTURED"); });
        }
        catch (InvalidOperationException ex) when (ex.Message == "NOTES_VARIANT_SOURCE_CAPTURED") { }

        var dynamicMemberCalls = generatedSource.Split('\n')
            .Where(line => line.Contains("dynamic)", StringComparison.Ordinal) || line.Contains("dynamic]", StringComparison.Ordinal))
            .ToArray();
        var indexHelperReferences = System.Text.RegularExpressions.Regex.Matches(generatedSource, @"\bNextValueIndex\b").Count;
        var indexStatements = generatedSource.Split('\n')
            .Where(line => line.Contains("NextValueIndex", StringComparison.Ordinal))
            .ToArray();
        var directItemRead = generatedSource.Split('\n').FirstOrDefault(line =>
            line.Contains("variantItem", StringComparison.Ordinal) && line.Contains("Values", StringComparison.Ordinal));
        var directDocumentRead = generatedSource.Split('\n').FirstOrDefault(line =>
            line.Contains("variantDocument", StringComparison.Ordinal) && line.Contains("GetItemValue", StringComparison.Ordinal));
        if (generatedSource.Length == 0 || !generatedSource.Contains("object variantDocument", StringComparison.Ordinal) ||
            !generatedSource.Contains("object variantItem", StringComparison.Ordinal) ||
            !generatedSource.Contains("variantItem", StringComparison.Ordinal) ||
            !generatedSource.Contains("variantDocument", StringComparison.Ordinal) ||
            directItemRead is null || directDocumentRead is null ||
            !directItemRead.Contains("((dynamic)(variantItem)).Values", StringComparison.Ordinal) ||
            !directDocumentRead.Contains("LSArrayRuntime.Index(((dynamic)(variantDocument)).GetItemValue", StringComparison.Ordinal) ||
            !directDocumentRead.Contains(", 1L)", StringComparison.Ordinal) ||
            !generatedSource.Contains("NextValueIndex", StringComparison.Ordinal) ||
            !generatedSource.Contains("ReadNestedVariantValue", StringComparison.Ordinal) ||
            indexHelperReferences != 3 || indexStatements.Length != 3 ||
            indexStatements.Count(line => line.Contains("NextValueIndex(ref evaluationCount)", StringComparison.Ordinal)) != 2)
            throw new InvalidOperationException("Variant Notes call/index syntax did not retain dynamic AST dispatch in generated C#: " +
                $"NextValueIndex references={indexHelperReferences}; index statements={string.Join(Environment.NewLine, indexStatements)}; dynamic lines={string.Join(Environment.NewLine, dynamicMemberCalls)}");
        Console.WriteLine("AST_NOTES_VARIANT_DYNAMIC_SOURCE_OK");
    }
    finally
    {
        try { Directory.Delete(output, recursive: true); } catch { }
    }
}

async Task VerifyNotesVariantSetNothingSourceAsync()
{
    var fixtureRoot = new DirectoryInfo(AppContext.BaseDirectory);
    while (fixtureRoot is not null && !File.Exists(Path.Combine(fixtureRoot.FullName, "AstCompileProbe.csproj")))
        fixtureRoot = fixtureRoot.Parent;
    var root = fixtureRoot ?? throw new Exception("AST probe fixture directory not found.");
    var fixture = Path.Combine(root.FullName, "notes-variant-set-nothing.xps");
    var output = Path.Combine(Path.GetTempPath(), "xpscript-notes-variant-set-" + Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(output);
    try
    {
        var generatedSource = string.Empty;
        try
        {
            await AstCompiler.CompileWithGeneratedSourceTransformAsync(
                fixture, output, RuntimeInformation.RuntimeIdentifier,
                generated => { generatedSource = generated; throw new InvalidOperationException("NOTES_VARIANT_SET_SOURCE_CAPTURED"); });
        }
        catch (InvalidOperationException ex) when (ex.Message == "NOTES_VARIANT_SET_SOURCE_CAPTURED") { }

        var setStatements = generatedSource.Split('\n')
            .Where(line => line.Contains("AssignVariant", StringComparison.Ordinal) ||
                (line.Contains("dynamic", StringComparison.Ordinal) && line.Contains("replacement", StringComparison.Ordinal)))
            .ToArray();
        if (generatedSource.Length == 0 || !generatedSource.Contains("IsNothing", StringComparison.Ordinal) ||
            !generatedSource.Contains("AssignVariantObject", StringComparison.Ordinal) ||
            !generatedSource.Contains("AssignVariantMember", StringComparison.Ordinal) ||
            !setStatements.Any(line => line.Contains("dynamic", StringComparison.Ordinal) && line.Contains("target", StringComparison.Ordinal)))
            throw new InvalidOperationException("Variant Set or Is Nothing did not retain dynamic/object identity lowering in generated C#.");
        var compile = await AstCompiler.CompileAsync(fixture, output, RuntimeInformation.RuntimeIdentifier);
        if (string.IsNullOrWhiteSpace(compile))
            throw new InvalidOperationException("Variant Set/Nothing fixture did not produce a compiled artifact.");
        Console.WriteLine("AST_NOTES_VARIANT_SET_NOTHING_SOURCE_OK");
    }
    finally
    {
        try { Directory.Delete(output, recursive: true); } catch { }
    }
}

void VerifyTypeDeclarationParser()
{
    const string source = "Option Base 1\nPublic Type Customer\n  Name As String\n  Scores(1 To 3, 2) As Integer\nEnd Type\n";
    var parser = new DeclarationParser(source);
    var unit = parser.ParseCompilationUnit();
    if (parser.Diagnostics.Count != 0 || unit.Declarations.Count != 2 ||
        unit.Declarations[1] is not TypeDeclarationSyntax { Identifier.Text: "Customer", Fields.Count: 2 } declaration ||
        declaration.Fields[0] is not { Identifier.Text: "Name", TypeIdentifier.Text: "String", IsArray: false } ||
        declaration.Fields[1] is not { Identifier.Text: "Scores", TypeIdentifier.Text: "Integer", IsArray: true, ArrayRank: 2 } ||
        string.Join(" ", declaration.Fields[1].Bounds[0].Select(token => token.Text)) != "1 To 3" ||
        declaration.Span.Start != source.IndexOf("Public Type", StringComparison.Ordinal) ||
        declaration.Span.End != source.IndexOf("End Type", StringComparison.Ordinal) + "End Type".Length)
        throw new InvalidOperationException("Type declaration syntax tree failed to preserve fields, array bounds, or source span.");

    var missingEndParser = new DeclarationParser("Type Broken\n Value As Long\n");
    var missingEnd = missingEndParser.ParseCompilationUnit();
    if (missingEndParser.Diagnostics.Count != 1 || missingEndParser.Diagnostics[0].Code != "XPS1012" ||
        missingEnd.Declarations.SingleOrDefault() is not TypeDeclarationSyntax)
        throw new InvalidOperationException("Missing End Type did not produce a source syntax diagnostic.");

    const string contextualNameSource = "Sub Main()\nDim Type As Integer\nType = 2\nPrint Type\nEnd Sub\n";
    var contextualNameParser = new DeclarationParser(contextualNameSource);
    if (contextualNameParser.ParseCompilationUnit().Declarations.SingleOrDefault() is not SubDeclarationSyntax ||
        contextualNameParser.Diagnostics.Count != 0)
        throw new InvalidOperationException("Type was incorrectly reserved as an identifier in procedure source.");
    Console.WriteLine("AST_TYPE_DECLARATION_PARSE_OK");
}

void VerifyModuleArrayBoundsParser()
{
    const string source = "Option Base 1\nPublic Values(3) As Long\nPrivate Matrix(-2 To 1, 4) As Double\n";
    var parser = new DeclarationParser(source);
    var unit = parser.ParseCompilationUnit();
    var fields = unit.Declarations.OfType<ModuleFieldDeclarationSyntax>().SelectMany(declaration => declaration.Fields).ToArray();
    if (parser.Diagnostics.Count != 0 || fields.Length != 2 ||
        fields[0].ArrayBounds.Single() != new ArrayBound(1, 3) ||
        fields[1].ArrayBounds.Count != 2 || fields[1].ArrayBounds[0] != new ArrayBound(-2, 1) ||
        fields[1].ArrayBounds[1] != new ArrayBound(1, 4))
        throw new InvalidOperationException("Module array bounds were not parsed into AST-owned constant bounds.");
    Console.WriteLine("AST_MODULE_ARRAY_BOUNDS_PARSE_OK");
}

async Task VerifyPackageRuntimeFeatureAsync()
{
    var expansionRoot = Path.Combine(Path.GetTempPath(), "xps-package-runtime-" + Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(expansionRoot);
    try
    {
        var source = "Include \"runtime.xps\"\nSub Main()\nEnd Sub\n";
        File.WriteAllText(Path.Combine(expansionRoot, "runtime.xps"), "Dim net As New NetworkTools\nPrint net.ResolveHost(\"localhost\")\n");
        var rootPath = Path.Combine(expansionRoot, "main.xps");
        File.WriteAllText(rootPath, source);
        var output = Path.Combine(expansionRoot, "output");
        try
        {
            await AstCompiler.CompileAsync(rootPath, output, "browser-wasm");
            throw new InvalidOperationException("NetworkTools used in an included top-level statement was accepted for browser-wasm.");
        }
        catch (CompilerException exception) when (exception.DiagnosticCode == CompilerDiagnosticCodes.TargetApiUnavailable &&
                                                   exception.Message.Contains("NetworkTools", StringComparison.Ordinal))
        {
            Console.WriteLine("AST_PACKAGE_RUNTIME_FEATURE_TARGET_REJECTED");
        }

        var warningRoot = Path.Combine(expansionRoot, "warning-root.xps");
        var warningAttribute = Path.Combine(expansionRoot, "warning-attribute.xps");
        var warningUse = Path.Combine(expansionRoot, "warning-use.xps");
        File.WriteAllText(warningRoot, "Include \"warning-attribute.xps\"\nInclude \"warning-use.xps\"\nSub Main()\nEnd Sub\n");
        File.WriteAllText(warningAttribute, "[Platform: browser-wasm]\n");
        File.WriteAllText(warningUse, "Sub UseInventory()\n Dim inventory As SystemInventory\nEnd Sub\n");
        var originalError = Console.Error;
        using var warningOutput = new StringWriter();
        Console.SetError(warningOutput);
        try
        {
            await AstCompiler.GenerateSourceAsync(warningRoot, Path.Combine(expansionRoot, "warning-output"), "browser-wasm");
        }
        finally { Console.SetError(originalError); }
        if (!warningOutput.ToString().Contains("SystemInventory executes on the server", StringComparison.Ordinal))
            throw new InvalidOperationException("SystemInventory web warning was missed when its platform marker and API use were in separate included files.");
        Console.WriteLine("AST_PACKAGE_CROSS_FILE_SYSTEM_INVENTORY_WARNING_OK");
        var defTypeRootPath = Path.Combine(expansionRoot, "deftype-root.xps");
        File.WriteAllText(defTypeRootPath,
            "Sub Main()\n Dim answer\n Print TypeName(answer)\nEnd Sub\nInclude \"deftype-included.xps\"\n");
        File.WriteAllText(Path.Combine(expansionRoot, "deftype-included.xps"), "DefStr A-Z\n");
        var defTypeGenerated = await AstCompiler.GenerateSourceAsync(defTypeRootPath,
            Path.Combine(expansionRoot, "deftype-output"));
        if (!defTypeGenerated.Contains("string answer", StringComparison.Ordinal))
            throw new InvalidOperationException("DefType from an included physical source file was not applied to the root declaration.");
        Console.WriteLine("AST_DEFTYPE_PACKAGE_SYNTAX_OK");
    }
    finally
    {
        try { Directory.Delete(expansionRoot, recursive: true); } catch { }
    }
}

async Task VerifySourceDirectiveParserAsync()
{
    const string source = "Include \"shared.xps\"\nUse \"lib/helper\"\nReference \"deps/a.dll\"\nReferenceNative \"native/a.dll\" Runtime \"win-x64\"\n[Platform: browser-wasm]\n[ServerSide]\n[ServerSide(SpinnerDelay=1000)]\n' Include comment.xps\nDim text As String = \"Include\" & 1\n";
    var parser = new DeclarationParser(source);
    var unit = parser.ParseCompilationUnit();
    var directives = unit.Declarations.OfType<SourceDirectiveDeclarationSyntax>().ToArray();
    var expected = new[]
    {
        SourceDirectiveKind.Include, SourceDirectiveKind.Use, SourceDirectiveKind.Reference,
        SourceDirectiveKind.ReferenceNative, SourceDirectiveKind.Platform, SourceDirectiveKind.ServerSide, SourceDirectiveKind.ServerSide
    };
    if (!directives.Select(node => node.DirectiveKind).SequenceEqual(expected) ||
        directives[0].Arguments.FirstOrDefault()?.Value as string != "shared.xps" ||
        directives[1].Arguments.FirstOrDefault()?.Value as string != "lib/helper" ||
        directives[3].Arguments.Count != 3 || directives[3].Arguments[0].Value as string != "native/a.dll" ||
        directives[3].Arguments[1].Text != "Runtime" || directives[3].Arguments[2].Value as string != "win-x64" ||
        !directives[5].IsValid || directives[5].DirectiveToken.Text.Trim() != "[ServerSide]" || directives[5].Arguments.Count != 0 ||
        !directives[6].IsValid || directives[6].DirectiveToken.Text.Trim() != "[ServerSide(SpinnerDelay=1000)]" ||
        directives[6].Arguments.Count != 3 || directives[6].Arguments[0].Text != "SpinnerDelay" || directives[6].Arguments[1].Kind != XPScript.Compiler.Syntax.SyntaxKind.EqualsToken || directives[6].Arguments[2].Text != "1000" ||
        parser.Diagnostics.Any(diagnostic => diagnostic.Code == "XPS1012") ||
        directives[0].Span.Start != 0 || directives[3].Span.Start != source.IndexOf("ReferenceNative", StringComparison.Ordinal) ||
        directives[4].Span.Start != source.IndexOf("[Platform", StringComparison.Ordinal) ||
        unit.Declarations.Any(node => node is SourceDirectiveDeclarationSyntax directive && directive.DirectiveToken.Text.Contains("fake", StringComparison.Ordinal)))
        throw new InvalidOperationException($"Top-level source directive parse mismatch: diagnostics=[{string.Join(";", parser.Diagnostics.Select(diagnostic => diagnostic.Code + ":" + diagnostic.Message))}], directives=[{string.Join(",", directives.Select(node => node.DirectiveKind + "@" + node.Span.Start + ":" + string.Join("/", node.Arguments.Select(argument => argument.Value ?? argument.Text))))}].");
    Console.WriteLine("AST_SOURCE_DIRECTIVE_PARSE_OK");

    var referenceRuntime = CompilerDriver.CurrentRuntimeIdentifier();
    var referenceSource = $"Reference \"deps/a.dll\"\nReference \"deps/a.dll\"\nReferenceNative \"native/a.dll\" Runtime \"{referenceRuntime}\"\nReferenceNative \"native/other.dll\" Runtime \"{(referenceRuntime.StartsWith("win-", StringComparison.Ordinal) ? "linux-x64" : "win-x64")}\"\n";
    var referenceParser = new DeclarationParser(referenceSource);
    var referenceUnit = referenceParser.ParseCompilationUnit();
    if (referenceParser.Diagnostics.Count != 0)
        throw new InvalidOperationException("Valid dependency directives produced parser diagnostics: " + string.Join(";", referenceParser.Diagnostics.Select(diagnostic => diagnostic.Message)));
    var collectedReferences = new AstDependencyDirectiveCollector(referenceRuntime).Collect(referenceUnit, referenceSource);
    if (collectedReferences.Managed.Count != 1 || collectedReferences.Managed[0].DeclaredPath != Path.Combine("deps", "a.dll") ||
        collectedReferences.Native.Count != 1 || collectedReferences.Native[0].DeclaredPath != Path.Combine("native", "a.dll"))
        throw new InvalidOperationException("AST dependency directive collection must deduplicate managed references and select only the active RID.");
    var mappedSource = "Print 1\nReference \"deps/a.dll\"\n";
    var mappedParser = new DeclarationParser(mappedSource);
    var mappedUnit = mappedParser.ParseCompilationUnit();
    var mappedFile = Path.Combine(Path.GetTempPath(), "included-dependency.xps");
    var mapped = new AstDependencyDirectiveCollector(referenceRuntime).Collect(mappedUnit, mappedSource,
        new SourceMap([new SourceMap.Location(mappedFile, 1, "Print 1", [new SourceMap.IncludeFrame("root.xps", 1, mappedFile)]),
            new SourceMap.Location(mappedFile, 2, "Reference \"deps/a.dll\"", [new SourceMap.IncludeFrame("root.xps", 1, mappedFile)])]), "root.xps");
    if (mapped.Managed.Single().SourcePath != mappedFile || mapped.Managed.Single().SourceLine != 2)
        throw new InvalidOperationException("Reference dependency collection lost included file source path or line mapping.");
    Console.WriteLine("AST_REFERENCE_DIRECTIVE_COLLECTION_OK");

    var invalid = new DeclarationParser("Include shared.xps\n");
    var invalidUnit = invalid.ParseCompilationUnit();
    if (invalidUnit.Declarations.SingleOrDefault() is not SourceDirectiveDeclarationSyntax ||
        invalid.Diagnostics.Count != 1 || invalid.Diagnostics[0].Code != "XPS1012" || invalid.Diagnostics[0].Span.Start != 0)
        throw new InvalidOperationException("Malformed source directives must produce an AST diagnostic at the directive span.");
    var invalidUse = new DeclarationParser("Use \"../escape\"\n");
    if (invalidUse.ParseCompilationUnit().Declarations.OfType<SourceDirectiveDeclarationSyntax>().Single().IsValid == false)
        throw new InvalidOperationException("Use path policy belongs to source graph resolution, not lexical syntax validity.");
    var invalidPlatform = new DeclarationParser("[Platform: unknown]\n");
    if (invalidPlatform.ParseCompilationUnit().Declarations.OfType<SourceDirectiveDeclarationSyntax>().Single() is not { IsValid: false } ||
        invalidPlatform.Diagnostics.Count != 1)
        throw new InvalidOperationException("Unsupported platform tags must be represented and diagnosed by the parser.");
    var invalidServerSide = new DeclarationParser("[ServerSide(Delay=1000)]\n");
    if (invalidServerSide.ParseCompilationUnit().Declarations.OfType<SourceDirectiveDeclarationSyntax>().SingleOrDefault() is not { IsValid: false } ||
        invalidServerSide.Diagnostics.Count != 1 || invalidServerSide.Diagnostics[0].Code != "XPS1012")
        throw new InvalidOperationException("Malformed ServerSide metadata must be represented and diagnosed by the parser.");
    var expansionRoot = Path.Combine(Path.GetTempPath(), "xps-source-directive-" + Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(expansionRoot);
    try
    {
        File.WriteAllText(Path.Combine(expansionRoot, "included.xps"), "Function IncludedValue() As Integer\n Return 7\nEnd Function\n");
        var includeText = "' Include \"comment.xps\"\nDim marker As String = \"Include \\\"fake.xps\\\"\"\nInclude \"included.xps\"\n[ServerSide(SpinnerDelay=1000)]\nSub Main()\n Print IncludedValue()\nEnd Sub\n";
        var expanded = new IncludeSourcePreprocessor().Transform(includeText, Path.Combine(expansionRoot, "main.xps"));
        if (!expanded.ToExpandedCompatibilitySource().Contains("Function IncludedValue", StringComparison.Ordinal) ||
            expanded.ToExpandedCompatibilitySource().Contains("Include \"included.xps\"", StringComparison.Ordinal) || expanded.Dependencies.Count != 2)
            throw new InvalidOperationException("Syntax-driven Include expansion failed to preserve the included source or dependency graph.");
        var includeExecutionRoot = Path.Combine(expansionRoot, "include-execution-root.xps");
        File.WriteAllText(includeExecutionRoot, "Include \"included.xps\"\nSub Main()\n Print IncludedValue()\nEnd Sub\n");
        var includeGenerated = await AstCompiler.GenerateSourceAsync(includeExecutionRoot, Path.Combine(expansionRoot, "include-execution-output"));
        var includeReferences = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
            .Select(path => MetadataReference.CreateFromFile(path)).ToArray();
        var includeCompilation = CSharpCompilation.Create("AstIncludedProcedureProbe", [CSharpSyntaxTree.ParseText(includeGenerated)],
            includeReferences, new CSharpCompilationOptions(OutputKind.ConsoleApplication, mainTypeName: "Program",
                nullableContextOptions: NullableContextOptions.Enable));
        using var includeImage = new MemoryStream();
        var includeEmit = includeCompilation.Emit(includeImage);
        if (!includeEmit.Success) throw new InvalidOperationException(string.Join(Environment.NewLine, includeEmit.Diagnostics));
        var includeAssembly = Assembly.Load(includeImage.ToArray());
        using var includeOutput = new StringWriter();
        var originalConsoleOutput = Console.Out;
        try
        {
            Console.SetOut(includeOutput);
            includeAssembly.GetType("Program")!.GetMethod("Main")!.Invoke(null, null);
        }
        finally { Console.SetOut(originalConsoleOutput); }
        if (includeOutput.ToString().Trim() != "7")
            throw new InvalidOperationException("Root procedure could not bind and execute the function declared in an included physical source file.");
        Console.WriteLine("AST_INCLUDE_CROSS_FILE_PROCEDURE_BINDING_OK");
        var topLevelRoot = Path.Combine(expansionRoot, "top-level-root.xps");
        File.WriteAllText(topLevelRoot, "Dim moduleValue As Long = 3\nmoduleValue += 4\nPrint CStr(moduleValue)\n");
        var topLevelGenerated = await AstCompiler.GenerateSourceAsync(topLevelRoot,
            Path.Combine(expansionRoot, "top-level-output"));
        var topLevelCompilation = CSharpCompilation.Create("AstTopLevelProbe", [CSharpSyntaxTree.ParseText(topLevelGenerated)],
            includeReferences, new CSharpCompilationOptions(OutputKind.ConsoleApplication, mainTypeName: "Program",
                nullableContextOptions: NullableContextOptions.Enable));
        using var topLevelImage = new MemoryStream();
        var topLevelEmit = topLevelCompilation.Emit(topLevelImage);
        if (!topLevelEmit.Success) throw new InvalidOperationException(string.Join(Environment.NewLine, topLevelEmit.Diagnostics));
        var topLevelAssembly = Assembly.Load(topLevelImage.ToArray());
        using var topLevelOutput = new StringWriter();
        originalConsoleOutput = Console.Out;
        try
        {
            Console.SetOut(topLevelOutput);
            topLevelAssembly.GetType("Program")!.GetMethod("Main")!.Invoke(null, null);
        }
        finally { Console.SetOut(originalConsoleOutput); }
        if (topLevelOutput.ToString().Trim() != "7")
            throw new InvalidOperationException("Top-level statements without a procedure did not run in module scope.");
        Console.WriteLine("AST_TOP_LEVEL_STATEMENTS_RUNTIME_OK");
        var topLevelBlockRoot = Path.Combine(expansionRoot, "top-level-block-root.xps");
        File.WriteAllText(topLevelBlockRoot,
            "Public total As Long = 0\nPublic i As Long\nFor i = 1 To 3\n If i > 1 Then\n  total += i\n Else\n  total = 1\n End If\nNext\nPrint CStr(total)\n");
        var topLevelBlockGenerated = await AstCompiler.GenerateSourceAsync(topLevelBlockRoot,
            Path.Combine(expansionRoot, "top-level-block-output"));
        var topLevelBlockCompilation = CSharpCompilation.Create("AstTopLevelBlockProbe",
            [CSharpSyntaxTree.ParseText(topLevelBlockGenerated)], includeReferences,
            new CSharpCompilationOptions(OutputKind.ConsoleApplication, mainTypeName: "Program",
                nullableContextOptions: NullableContextOptions.Enable));
        using var topLevelBlockImage = new MemoryStream();
        var topLevelBlockEmit = topLevelBlockCompilation.Emit(topLevelBlockImage);
        if (!topLevelBlockEmit.Success) throw new InvalidOperationException(string.Join(Environment.NewLine, topLevelBlockEmit.Diagnostics));
        var topLevelBlockAssembly = Assembly.Load(topLevelBlockImage.ToArray());
        using var topLevelBlockOutput = new StringWriter();
        originalConsoleOutput = Console.Out;
        try
        {
            Console.SetOut(topLevelBlockOutput);
            topLevelBlockAssembly.GetType("Program")!.GetMethod("Main")!.Invoke(null, null);
        }
        finally { Console.SetOut(originalConsoleOutput); }
        if (topLevelBlockOutput.ToString().Trim() != "6")
            throw new InvalidOperationException("Multiline top-level loops and nested conditional blocks did not execute correctly: " + topLevelBlockOutput.ToString());
        Console.WriteLine("AST_TOP_LEVEL_MULTILINE_BLOCKS_RUNTIME_OK");

        var topLevelRuntimeErrorRoot = Path.Combine(expansionRoot, "top-level-runtime-error-root.xps");
        File.WriteAllText(topLevelRuntimeErrorRoot, "Error 5\n");
        var topLevelRuntimeErrorOutput = Path.Combine(expansionRoot, "top-level-runtime-error-output");
        await AstCompiler.CompileAsync(topLevelRuntimeErrorRoot, topLevelRuntimeErrorOutput, RuntimeInformation.RuntimeIdentifier);
        var topLevelRuntimeErrorExecutable = Path.Combine(topLevelRuntimeErrorOutput, "Generated.exe");
        if (!File.Exists(topLevelRuntimeErrorExecutable))
            topLevelRuntimeErrorExecutable = Path.Combine(topLevelRuntimeErrorOutput, "Generated.dll");
        var topLevelRuntimeErrorStart = new System.Diagnostics.ProcessStartInfo
        {
            FileName = topLevelRuntimeErrorExecutable.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) ? "dotnet" : topLevelRuntimeErrorExecutable,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true
        };
        if (topLevelRuntimeErrorExecutable.EndsWith(".dll", StringComparison.OrdinalIgnoreCase))
            topLevelRuntimeErrorStart.ArgumentList.Add(topLevelRuntimeErrorExecutable);
        using (var topLevelRuntimeErrorProcess = System.Diagnostics.Process.Start(topLevelRuntimeErrorStart)
               ?? throw new InvalidOperationException("Could not start top-level runtime error probe."))
        {
            var topLevelRuntimeErrorStdout = topLevelRuntimeErrorProcess.StandardOutput.ReadToEndAsync();
            var topLevelRuntimeErrorStderr = topLevelRuntimeErrorProcess.StandardError.ReadToEndAsync();
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            await topLevelRuntimeErrorProcess.WaitForExitAsync(timeout.Token);
            var stderr = await topLevelRuntimeErrorStderr;
            _ = await topLevelRuntimeErrorStdout;
            if (topLevelRuntimeErrorProcess.ExitCode == 0 || !stderr.Contains("error:", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Top-level runtime error did not use the CLI error path and nonzero exit code: " + stderr);
        }
        Console.WriteLine("AST_TOP_LEVEL_RUNTIME_ERROR_HANDLING_OK");
        var topLevelSharedRoot = Path.Combine(expansionRoot, "top-level-shared-root.xps");
        File.WriteAllText(topLevelSharedRoot,
            "Public sharedValue As Long = 2\nsharedValue += 3\nSub Main()\n sharedValue += 4\n Print CStr(sharedValue)\nEnd Sub\n");
        var topLevelSharedGenerated = await AstCompiler.GenerateSourceAsync(topLevelSharedRoot,
            Path.Combine(expansionRoot, "top-level-shared-output"));
        var topLevelSharedCompilation = CSharpCompilation.Create("AstTopLevelSharedProbe",
            [CSharpSyntaxTree.ParseText(topLevelSharedGenerated)], includeReferences,
            new CSharpCompilationOptions(OutputKind.ConsoleApplication, mainTypeName: "Program",
                nullableContextOptions: NullableContextOptions.Enable));
        using var topLevelSharedImage = new MemoryStream();
        var topLevelSharedEmit = topLevelSharedCompilation.Emit(topLevelSharedImage);
        if (!topLevelSharedEmit.Success) throw new InvalidOperationException(string.Join(Environment.NewLine, topLevelSharedEmit.Diagnostics));
        var topLevelSharedAssembly = Assembly.Load(topLevelSharedImage.ToArray());
        using var topLevelSharedOutput = new StringWriter();
        originalConsoleOutput = Console.Out;
        try
        {
            Console.SetOut(topLevelSharedOutput);
            topLevelSharedAssembly.GetType("Program")!.GetMethod("Main")!.Invoke(null, null);
        }
        finally { Console.SetOut(originalConsoleOutput); }
        if (topLevelSharedOutput.ToString().Trim() != "9")
            throw new InvalidOperationException("Top-level statements and a later Sub Main did not share module storage in source order: " + topLevelSharedOutput.ToString().Replace(Environment.NewLine, "|", StringComparison.Ordinal) + "");
        Console.WriteLine("AST_TOP_LEVEL_MODULE_SCOPE_ORDER_OK");

        var orderedIncludeRoot = Path.Combine(expansionRoot, "ordered-include-root.xps");
        File.WriteAllText(Path.Combine(expansionRoot, "ordered-include-part.xps"), "Print \"included\"\n");
        File.WriteAllText(orderedIncludeRoot,
            "Print \"before\"\nInclude \"ordered-include-part.xps\"\nPrint \"after\"\n");
        var orderedIncludeGenerated = await AstCompiler.GenerateSourceAsync(orderedIncludeRoot,
            Path.Combine(expansionRoot, "ordered-include-output"));
        var orderedIncludeCompilation = CSharpCompilation.Create("AstOrderedIncludeProbe",
            [CSharpSyntaxTree.ParseText(orderedIncludeGenerated)], includeReferences,
            new CSharpCompilationOptions(OutputKind.ConsoleApplication, mainTypeName: "Program",
                nullableContextOptions: NullableContextOptions.Enable));
        using var orderedIncludeImage = new MemoryStream();
        var orderedIncludeEmit = orderedIncludeCompilation.Emit(orderedIncludeImage);
        if (!orderedIncludeEmit.Success) throw new InvalidOperationException(string.Join(Environment.NewLine, orderedIncludeEmit.Diagnostics));
        var orderedIncludeAssembly = Assembly.Load(orderedIncludeImage.ToArray());
        using var orderedIncludeOutput = new StringWriter();
        originalConsoleOutput = Console.Out;
        try
        {
            Console.SetOut(orderedIncludeOutput);
            orderedIncludeAssembly.GetType("Program")!.GetMethod("Main")!.Invoke(null, null);
        }
        finally { Console.SetOut(originalConsoleOutput); }
        if (!orderedIncludeOutput.ToString().Replace("\r", "", StringComparison.Ordinal).TrimEnd('\n')
                .Split('\n').SequenceEqual(["before", "included", "after"]))
            throw new InvalidOperationException("Top-level statements around an Include did not execute in expanded source order: " + orderedIncludeOutput.ToString());
        Console.WriteLine("AST_INCLUDE_TOP_LEVEL_EXECUTION_ORDER_OK");
        var duplicateIncludeRoot = Path.Combine(expansionRoot, "duplicate-include-root.xps");
        File.WriteAllText(Path.Combine(expansionRoot, "duplicate-include-part.xps"), "Print \"included-once\"\n");
        File.WriteAllText(duplicateIncludeRoot,
            "Include \"duplicate-include-part.xps\"\nInclude \"duplicate-include-part.xps\"\nSub Main()\nEnd Sub\n");
        var duplicateIncludeGenerated = await AstCompiler.GenerateSourceAsync(duplicateIncludeRoot,
            Path.Combine(expansionRoot, "duplicate-include-output"));
        var duplicateIncludeCompilation = CSharpCompilation.Create("AstDuplicateIncludeProbe",
            [CSharpSyntaxTree.ParseText(duplicateIncludeGenerated)], includeReferences,
            new CSharpCompilationOptions(OutputKind.ConsoleApplication, mainTypeName: "Program",
                nullableContextOptions: NullableContextOptions.Enable));
        using var duplicateIncludeImage = new MemoryStream();
        var duplicateIncludeEmit = duplicateIncludeCompilation.Emit(duplicateIncludeImage);
        if (!duplicateIncludeEmit.Success) throw new InvalidOperationException(string.Join(Environment.NewLine, duplicateIncludeEmit.Diagnostics));
        var duplicateIncludeAssembly = Assembly.Load(duplicateIncludeImage.ToArray());
        using var duplicateIncludeOutput = new StringWriter();
        originalConsoleOutput = Console.Out;
        try
        {
            Console.SetOut(duplicateIncludeOutput);
            duplicateIncludeAssembly.GetType("Program")!.GetMethod("Main")!.Invoke(null, null);
        }
        finally { Console.SetOut(originalConsoleOutput); }
        if (duplicateIncludeOutput.ToString().Trim() != "included-once")
            throw new InvalidOperationException("A repeated Include executed its module-level statements more than once: " + duplicateIncludeOutput.ToString());
        Console.WriteLine("AST_INCLUDE_TOP_LEVEL_DUPLICATE_EXECUTION_OK");

        var includedTopLevelPath = Path.Combine(expansionRoot, "included-top-level-error.xps");
        File.WriteAllText(includedTopLevelPath, "' physical owner\nPrint MissingTopLevelName\n");
        var includedTopLevelRoot = Path.Combine(expansionRoot, "included-top-level-root.xps");
        File.WriteAllText(includedTopLevelRoot, "Include \"included-top-level-error.xps\"\nSub Main()\nEnd Sub\n");
        try
        {
            await AstCompiler.GenerateSourceAsync(includedTopLevelRoot,
                Path.Combine(expansionRoot, "included-top-level-error-output"));
            throw new InvalidOperationException("An unresolved top-level name in an included file should fail binding.");
        }
        catch (CompilerException exception) when (exception.GeneratedDiagnostics.Any(diagnostic =>
                   diagnostic.File == Path.GetFileName(includedTopLevelPath) && diagnostic.Line == 2))
        {
            Console.WriteLine("AST_INCLUDE_TOP_LEVEL_DIAGNOSTIC_SOURCE_OK");
        }
        File.WriteAllText(includedTopLevelPath, "' physical owner\nError 5\n");
        var includedRuntimeErrorOutput = Path.Combine(expansionRoot, "included-top-level-runtime-error-output");
        await AstCompiler.CompileAsync(includedTopLevelRoot, includedRuntimeErrorOutput, RuntimeInformation.RuntimeIdentifier);
        var includedRuntimeErrorExecutable = Path.Combine(includedRuntimeErrorOutput, "Generated.exe");
        if (!File.Exists(includedRuntimeErrorExecutable))
            includedRuntimeErrorExecutable = Path.Combine(includedRuntimeErrorOutput, "Generated.dll");
        var includedRuntimeErrorStart = new System.Diagnostics.ProcessStartInfo
        {
            FileName = includedRuntimeErrorExecutable.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) ? "dotnet" : includedRuntimeErrorExecutable,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true
        };
        includedRuntimeErrorStart.Environment["XPSCRIPT_RUNTIME_DEBUG"] = "1";
        if (includedRuntimeErrorExecutable.EndsWith(".dll", StringComparison.OrdinalIgnoreCase))
            includedRuntimeErrorStart.ArgumentList.Add(includedRuntimeErrorExecutable);
        using (var includedRuntimeErrorProcess = System.Diagnostics.Process.Start(includedRuntimeErrorStart)
               ?? throw new InvalidOperationException("Could not start included top-level runtime error probe."))
        {
            var stdoutTask = includedRuntimeErrorProcess.StandardOutput.ReadToEndAsync();
            var stderrTask = includedRuntimeErrorProcess.StandardError.ReadToEndAsync();
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            await includedRuntimeErrorProcess.WaitForExitAsync(timeout.Token);
            var stderr = await stderrTask;
            _ = await stdoutTask;
            if (includedRuntimeErrorProcess.ExitCode == 0 ||
                !stderr.Contains(Path.GetFileName(includedTopLevelPath) + ":line 2", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Included top-level runtime error did not report its physical source file and line: " + stderr);
        }
        Console.WriteLine("AST_INCLUDE_TOP_LEVEL_RUNTIME_SOURCE_OK");
        var includedErrorPath = Path.Combine(expansionRoot, "included-binding-error.xps");
        File.WriteAllText(includedErrorPath, "Sub IncludedFailure()\n Print MissingIncludedName\nEnd Sub\n");
        File.WriteAllText(Path.Combine(expansionRoot, "included-error-root.xps"), "Include \"included-binding-error.xps\"\nSub Main()\nEnd Sub\n");
        try
        {
            await AstCompiler.GenerateSourceAsync(Path.Combine(expansionRoot, "included-error-root.xps"),
                Path.Combine(expansionRoot, "included-error-output"));
            throw new InvalidOperationException("An unresolved name in an included procedure should fail binding.");
        }
        catch (CompilerException exception) when (exception.GeneratedDiagnostics.Any(diagnostic =>
                   diagnostic.File == Path.GetFileName(includedErrorPath) && diagnostic.Line == 2))
        {
            Console.WriteLine("AST_INCLUDE_BINDING_DIAGNOSTIC_SOURCE_OK");
        }
        var includedOptionalPath = Path.Combine(expansionRoot, "included-optional-error.xps");
        File.WriteAllText(includedOptionalPath, "Sub IncludedOptional(Optional value As Integer = \"wrong\")\nEnd Sub\n");
        File.WriteAllText(Path.Combine(expansionRoot, "included-optional-root.xps"), "Include \"included-optional-error.xps\"\nSub Main()\nEnd Sub\n");
        try
        {
            await AstCompiler.GenerateSourceAsync(Path.Combine(expansionRoot, "included-optional-root.xps"),
                Path.Combine(expansionRoot, "included-optional-output"));
            throw new InvalidOperationException("An incompatible optional default in an included procedure should fail binding.");
        }
        catch (CompilerException exception) when (exception.GeneratedDiagnostics.Any(diagnostic =>
                   diagnostic.File == Path.GetFileName(includedOptionalPath) && diagnostic.Line == 1))
        {
            Console.WriteLine("AST_INCLUDE_OPTIONAL_DIAGNOSTIC_SOURCE_OK");
        }
        var includedClassPath = Path.Combine(expansionRoot, "included-class.xps");
        File.WriteAllText(includedClassPath, "Class IncludedClass\n Public ValueText As String\n Public Sub New(Optional ByVal suffix As String = \"!\")\n  ValueText = \"class\" & suffix\n End Sub\n Public Function Value() As String\n  Value = ValueText\n End Function\nEnd Class\n");
        var includedClassRoot = Path.Combine(expansionRoot, "included-class-root.xps");
        File.WriteAllText(includedClassRoot, "Include \"included-class.xps\"\nSub Main()\n Dim item As New IncludedClass\n Print item.Value()\nEnd Sub\n");
        var includedClassGenerated = await AstCompiler.GenerateSourceAsync(includedClassRoot,
            Path.Combine(expansionRoot, "included-class-output"));
        var includedClassCompilation = CSharpCompilation.Create("AstIncludedClassProbe", [CSharpSyntaxTree.ParseText(includedClassGenerated)],
            includeReferences, new CSharpCompilationOptions(OutputKind.ConsoleApplication, mainTypeName: "Program",
                nullableContextOptions: NullableContextOptions.Enable));
        using var includedClassImage = new MemoryStream();
        var includedClassEmit = includedClassCompilation.Emit(includedClassImage);
        if (!includedClassEmit.Success) throw new InvalidOperationException(string.Join(Environment.NewLine, includedClassEmit.Diagnostics));
        var includedClassAssembly = Assembly.Load(includedClassImage.ToArray());
        using var includedClassOutput = new StringWriter();
        originalConsoleOutput = Console.Out;
        try
        {
            Console.SetOut(includedClassOutput);
            includedClassAssembly.GetType("Program")!.GetMethod("Main")!.Invoke(null, null);
        }
        finally { Console.SetOut(originalConsoleOutput); }
        if (includedClassOutput.ToString().Trim() != "class!")
            throw new InvalidOperationException("An included class constructor or method did not execute correctly.");
        Console.WriteLine("AST_INCLUDE_CLASS_METHOD_BINDING_OK");
        var includedClassErrorPath = Path.Combine(expansionRoot, "included-class-error.xps");
        File.WriteAllText(includedClassErrorPath, "Class IncludedClassError\n Public Sub Fail()\n  Print MissingClassMember\n End Sub\nEnd Class\n");
        var includedClassErrorRoot = Path.Combine(expansionRoot, "included-class-error-root.xps");
        File.WriteAllText(includedClassErrorRoot, "Include \"included-class-error.xps\"\nSub Main()\nEnd Sub\n");
        try
        {
            await AstCompiler.GenerateSourceAsync(includedClassErrorRoot, Path.Combine(expansionRoot, "included-class-error-output"));
            throw new InvalidOperationException("An unresolved name in an included class method should fail binding.");
        }
        catch (CompilerException exception) when (exception.GeneratedDiagnostics.Any(diagnostic =>
                   diagnostic.File == Path.GetFileName(includedClassErrorPath) && diagnostic.Line == 3))
        {
            Console.WriteLine("AST_INCLUDE_CLASS_DIAGNOSTIC_SOURCE_OK");
        }
        var includedConstructorErrorPath = Path.Combine(expansionRoot, "included-constructor-error.xps");
        File.WriteAllText(includedConstructorErrorPath, "Class IncludedConstructorError\n Public Sub New(Optional ByVal value As Integer = \"wrong\")\n End Sub\nEnd Class\n");
        var includedConstructorErrorRoot = Path.Combine(expansionRoot, "included-constructor-error-root.xps");
        File.WriteAllText(includedConstructorErrorRoot, "Include \"included-constructor-error.xps\"\nSub Main()\nEnd Sub\n");
        try
        {
            await AstCompiler.GenerateSourceAsync(includedConstructorErrorRoot,
                Path.Combine(expansionRoot, "included-constructor-error-output"));
            throw new InvalidOperationException("An incompatible optional default in an included constructor should fail binding.");
        }
        catch (CompilerException exception) when (exception.GeneratedDiagnostics.Any(diagnostic =>
                   diagnostic.File == Path.GetFileName(includedConstructorErrorPath) && diagnostic.Line == 2))
        {
            Console.WriteLine("AST_INCLUDE_CONSTRUCTOR_DIAGNOSTIC_SOURCE_OK");
        }
        var includedFieldErrorPath = Path.Combine(expansionRoot, "included-field-error.xps");
        File.WriteAllText(includedFieldErrorPath, "Public Dim IncludedField As Long = MissingFieldInitializer\n");
        var includedFieldErrorRoot = Path.Combine(expansionRoot, "included-field-error-root.xps");
        File.WriteAllText(includedFieldErrorRoot, "Include \"included-field-error.xps\"\nSub Main()\nEnd Sub\n");
        try
        {
            await AstCompiler.GenerateSourceAsync(includedFieldErrorRoot, Path.Combine(expansionRoot, "included-field-error-output"));
            throw new InvalidOperationException("An unresolved name in an included module initializer should fail binding.");
        }
        catch (CompilerException exception) when (exception.GeneratedDiagnostics.Any(diagnostic =>
                   diagnostic.File == Path.GetFileName(includedFieldErrorPath) && diagnostic.Line == 1))
        {
            Console.WriteLine("AST_INCLUDE_MODULE_INITIALIZER_DIAGNOSTIC_SOURCE_OK");
        }
        var includedFieldPath = Path.Combine(expansionRoot, "included-field.xps");
        File.WriteAllText(includedFieldPath, "Public IncludedFieldValue As Long = 12\n");
        var includedFieldRoot = Path.Combine(expansionRoot, "included-field-root.xps");
        File.WriteAllText(includedFieldRoot, "Include \"included-field.xps\"\nSub Main()\n Print IncludedFieldValue\nEnd Sub\n");
        var includedFieldGenerated = await AstCompiler.GenerateSourceAsync(includedFieldRoot,
            Path.Combine(expansionRoot, "included-field-output"));
        var includedFieldCompilation = CSharpCompilation.Create("AstIncludedFieldProbe", [CSharpSyntaxTree.ParseText(includedFieldGenerated)],
            includeReferences, new CSharpCompilationOptions(OutputKind.ConsoleApplication, mainTypeName: "Program",
                nullableContextOptions: NullableContextOptions.Enable));
        using var includedFieldImage = new MemoryStream();
        var includedFieldEmit = includedFieldCompilation.Emit(includedFieldImage);
        if (!includedFieldEmit.Success) throw new InvalidOperationException(string.Join(Environment.NewLine, includedFieldEmit.Diagnostics));
        var includedFieldAssembly = Assembly.Load(includedFieldImage.ToArray());
        using var includedFieldOutput = new StringWriter();
        originalConsoleOutput = Console.Out;
        try
        {
            Console.SetOut(includedFieldOutput);
            includedFieldAssembly.GetType("Program")!.GetMethod("Main")!.Invoke(null, null);
        }
        finally { Console.SetOut(originalConsoleOutput); }
        if (includedFieldOutput.ToString().Trim() != "12")
            throw new InvalidOperationException("An included physical source module initializer did not execute correctly.");
        Console.WriteLine("AST_INCLUDE_MODULE_INITIALIZER_BINDING_OK");
        var includedSyntaxErrorPath = Path.Combine(expansionRoot, "included-syntax-error.xps");
        File.WriteAllText(includedSyntaxErrorPath, "' first line\nSub IncludedSyntaxFailure(\nEnd Sub\n");
        var includedSyntaxRoot = Path.Combine(expansionRoot, "included-syntax-root.xps");
        File.WriteAllText(includedSyntaxRoot, "Include \"included-syntax-error.xps\"\nSub Main()\nEnd Sub\n");
        try
        {
            await AstCompiler.GenerateSourceAsync(includedSyntaxRoot, Path.Combine(expansionRoot, "included-syntax-output"));
            throw new InvalidOperationException("Malformed syntax in an included file should fail parsing.");
        }
        catch (CompilerException exception) when (exception.GeneratedDiagnostics.Any(diagnostic =>
                   diagnostic.File == Path.GetFileName(includedSyntaxErrorPath) && diagnostic.Line is 2 or 3))
        {
            Console.WriteLine("AST_INCLUDE_SYNTAX_DIAGNOSTIC_SOURCE_OK");
        }
        var includedOverridePath = Path.Combine(expansionRoot, "included-override.xps");
        File.WriteAllText(includedOverridePath, "Class IncludedOverride Extend RootBase\n Public Function Value(ByVal number As String) As String\n  Value = number\n End Function\nEnd Class\n");
        var includedOverrideRoot = Path.Combine(expansionRoot, "included-override-root.xps");
        File.WriteAllText(includedOverrideRoot, "Class RootBase\n Public Function Value(ByVal number As Long) As String\n  Value = CStr(number)\n End Function\nEnd Class\nInclude \"included-override.xps\"\nSub Main()\nEnd Sub\n");
        try
        {
            await AstCompiler.GenerateSourceAsync(includedOverrideRoot, Path.Combine(expansionRoot, "included-override-output"));
            throw new InvalidOperationException("An incompatible included class override should fail validation.");
        }
        catch (CompilerException exception) when (exception.GeneratedDiagnostics.Any(diagnostic =>
                   diagnostic.File == Path.GetFileName(includedOverridePath) && diagnostic.Line == 2))
        {
            Console.WriteLine("AST_INCLUDE_CLASS_OVERRIDE_DIAGNOSTIC_SOURCE_OK");
        }
        var includedParentAccessPath = Path.Combine(expansionRoot, "included-parent-access.xps");
        File.WriteAllText(includedParentAccessPath, "Class IncludedParentChild Extend ParentBase\n Public Sub Check()\n  Parent.MissingMember()\n End Sub\nEnd Class\n");
        var includedParentAccessRoot = Path.Combine(expansionRoot, "included-parent-access-root.xps");
        File.WriteAllText(includedParentAccessRoot, "Class ParentBase\nEnd Class\nInclude \"included-parent-access.xps\"\nSub Main()\nEnd Sub\n");
        try
        {
            await AstCompiler.GenerateSourceAsync(includedParentAccessRoot,
                Path.Combine(expansionRoot, "included-parent-access-output"));
            throw new InvalidOperationException("Unknown Parent member in an included class should fail validation.");
        }
        catch (CompilerException exception) when (exception.GeneratedDiagnostics.Any(diagnostic =>
                   diagnostic.File == Path.GetFileName(includedParentAccessPath) && diagnostic.Line == 3))
        {
            Console.WriteLine("AST_INCLUDE_PARENT_ACCESS_DIAGNOSTIC_SOURCE_OK");
        }
        var includedUnknownBasePath = Path.Combine(expansionRoot, "included-unknown-base.xps");
        File.WriteAllText(includedUnknownBasePath, "' first line\nClass IncludedUnknownBase Extend MissingBase\nEnd Class\n");
        var includedUnknownBaseRoot = Path.Combine(expansionRoot, "included-unknown-base-root.xps");
        File.WriteAllText(includedUnknownBaseRoot, "Include \"included-unknown-base.xps\"\nSub Main()\nEnd Sub\n");
        try
        {
            await AstCompiler.GenerateSourceAsync(includedUnknownBaseRoot,
                Path.Combine(expansionRoot, "included-unknown-base-output"));
            throw new InvalidOperationException("Unknown base class in an included file should fail compilation.");
        }
        catch (CompilerException exception) when (exception.GeneratedDiagnostics.Any(diagnostic =>
                   diagnostic.File == Path.GetFileName(includedUnknownBasePath) && diagnostic.Line == 2))
        {
            Console.WriteLine("AST_INCLUDE_UNKNOWN_BASE_DIAGNOSTIC_SOURCE_OK");
        }
        var includedCyclePath = Path.Combine(expansionRoot, "included-cycle.xps");
        File.WriteAllText(includedCyclePath, "' first line\nClass IncludedCycle Extend IncludedCycle\nEnd Class\n");
        var includedCycleRoot = Path.Combine(expansionRoot, "included-cycle-root.xps");
        File.WriteAllText(includedCycleRoot, "Include \"included-cycle.xps\"\nSub Main()\nEnd Sub\n");
        try
        {
            await AstCompiler.GenerateSourceAsync(includedCycleRoot, Path.Combine(expansionRoot, "included-cycle-output"));
            throw new InvalidOperationException("Inheritance cycle in an included file should fail compilation.");
        }
        catch (CompilerException exception) when (exception.GeneratedDiagnostics.Any(diagnostic =>
                   diagnostic.File == Path.GetFileName(includedCyclePath) && diagnostic.Line == 2))
        {
            Console.WriteLine("AST_INCLUDE_INHERITANCE_CYCLE_DIAGNOSTIC_SOURCE_OK");
        }
        var includedTypeBoundPath = Path.Combine(expansionRoot, "included-type-bound-error.xps");
        File.WriteAllText(includedTypeBoundPath, "' first line\nPublic Type IncludedTypeBoundError\n values(0 To boundName) As Long\nEnd Type\n");
        var includedTypeBoundRoot = Path.Combine(expansionRoot, "included-type-bound-root.xps");
        File.WriteAllText(includedTypeBoundRoot, "Include \"included-type-bound-error.xps\"\nSub Main()\nEnd Sub\n");
        try
        {
            await AstCompiler.GenerateSourceAsync(includedTypeBoundRoot,
                Path.Combine(expansionRoot, "included-type-bound-output"));
            throw new InvalidOperationException("A nonconstant Type array bound in an included file should fail lowering.");
        }
        catch (CompilerException exception) when (exception.GeneratedDiagnostics.Any(diagnostic =>
                   diagnostic.File == Path.GetFileName(includedTypeBoundPath) && diagnostic.Line == 3))
        {
            Console.WriteLine("AST_INCLUDE_TYPE_LOWERING_DIAGNOSTIC_SOURCE_OK");
        }
        var includedDeclarationsPath = Path.Combine(expansionRoot, "included-declarations.xps");
        File.WriteAllText(includedDeclarationsPath,
            "Const IncludedAnswer As Long = 42\nEnum IncludedState\n Ready = 10\n Running\nEnd Enum\n");
        var includedDeclarationsRoot = Path.Combine(expansionRoot, "included-declarations-root.xps");
        File.WriteAllText(includedDeclarationsRoot,
            "Include \"included-declarations.xps\"\nSub Main()\n Print CStr(IncludedAnswer)\n Print CStr(IncludedState.Running)\nEnd Sub\n");
        var includedDeclarationsGenerated = await AstCompiler.GenerateSourceAsync(includedDeclarationsRoot,
            Path.Combine(expansionRoot, "included-declarations-output"));
        var includedDeclarationsCompilation = CSharpCompilation.Create("AstIncludedDeclarationsProbe",
            [CSharpSyntaxTree.ParseText(includedDeclarationsGenerated)], includeReferences,
            new CSharpCompilationOptions(OutputKind.ConsoleApplication, mainTypeName: "Program",
                nullableContextOptions: NullableContextOptions.Enable));
        using var includedDeclarationsImage = new MemoryStream();
        var includedDeclarationsEmit = includedDeclarationsCompilation.Emit(includedDeclarationsImage);
        if (!includedDeclarationsEmit.Success)
            throw new InvalidOperationException(string.Join(Environment.NewLine, includedDeclarationsEmit.Diagnostics));
        var includedDeclarationsAssembly = Assembly.Load(includedDeclarationsImage.ToArray());
        using var includedDeclarationsOutput = new StringWriter();
        originalConsoleOutput = Console.Out;
        try
        {
            Console.SetOut(includedDeclarationsOutput);
            includedDeclarationsAssembly.GetType("Program")!.GetMethod("Main")!.Invoke(null, null);
        }
        finally { Console.SetOut(originalConsoleOutput); }
        if (includedDeclarationsOutput.ToString().Trim() != "42" + Environment.NewLine + "11")
            throw new InvalidOperationException("Included physical application constants or enum declarations did not bind and run.");
        Console.WriteLine("AST_INCLUDE_APPLICATION_DECLARATIONS_OK");
        if (!expanded.ToExpandedCompatibilitySource().Contains("[ServerSide(SpinnerDelay=1000)]", StringComparison.Ordinal) ||
            !expanded.Package.Files[0].Directives.Any(directive => directive.DirectiveKind == SourceDirectiveKind.ServerSide && directive.IsValid))
            throw new InvalidOperationException("Include expansion must retain parsed ServerSide metadata for later compiler stages.");
        var includedServerSidePath = Path.Combine(expansionRoot, "included-serverside.xps");
        File.WriteAllText(includedServerSidePath, "[ServerSide]\nFunction IncludedServerValue() As String\n Return \"included\"\nEnd Function\n");
        File.WriteAllText(Path.Combine(expansionRoot, "serverside-root.xps"), "Include \"included-serverside.xps\"\nSub Main()\nEnd Sub\n");
        var includedServerSide = new IncludeSourcePreprocessor().Transform(
            "Include \"included-serverside.xps\"\nSub Main()\nEnd Sub\n", Path.Combine(expansionRoot, "serverside-root.xps"));
        if (!includedServerSide.ToExpandedCompatibilitySource().Contains("[ServerSide]", StringComparison.Ordinal) ||
            !includedServerSide.Package.Directives.Any(directive => directive.DirectiveKind == SourceDirectiveKind.ServerSide))
            throw new InvalidOperationException("Include expansion removed ServerSide metadata from an included syntax fragment.");
        if (expanded.Package.Files.Count != 2 || expanded.Package.Files[0].Path != Path.Combine(expansionRoot, "main.xps") ||
            expanded.Package.Files[0].Syntax is null || expanded.Package.Files[1].Syntax is null ||
            expanded.Package.Files[1].Path != Path.Combine(expansionRoot, "included.xps") ||
            expanded.Package.Files[1].Directives.Count != 0 || expanded.Package.Files[1].IncludeTrace.Count != 1 ||
            !expanded.Package.Files[0].Directives.Any(directive => directive.DirectiveKind == SourceDirectiveKind.Include))
            throw new InvalidOperationException("Source package lost ordered physical files, parsed directives, or include-edge trace.");
        var nativeDeclarePath = Path.Combine(expansionRoot, "native-declare.xps");
        File.WriteAllText(nativeDeclarePath, "Declare Function NativeCall Lib \"native/libfixture.so\" () As Integer\n");
        File.WriteAllText(Path.Combine(expansionRoot, "native-root.xps"), "Include \"native-declare.xps\"\nSub Main()\nEnd Sub\n");
        var nativePackage = new IncludeSourcePreprocessor().Transform(
            "Include \"native-declare.xps\"\nSub Main()\nEnd Sub\n", Path.Combine(expansionRoot, "native-root.xps")).Package;
        var nativePackageDependencies = new NativeDependencyPackager("linux-x64").Collect(nativePackage,
            Path.Combine(expansionRoot, "native-root.xps"));
        if (nativePackage.NativeDeclarations.Count() != 1 || nativePackageDependencies.Count != 1 ||
            nativePackageDependencies[0].DeclaredPath != Path.Combine("native", "libfixture.so") ||
            nativePackageDependencies[0].SourcePath != nativeDeclarePath || nativePackageDependencies[0].SourceLine != 1)
            throw new InvalidOperationException("Native Declare package collection lost the included declaration's path, line, or selected native dependency.");
        Console.WriteLine("AST_NATIVE_DECLARE_PACKAGE_COLLECTION_OK");
        var packageUnit = expanded.Package.ToCompilationUnit();
        var physicalPackageUnit = IncludeSourcePreprocessor.SourcePackage.ToCompilationUnit(expanded.Package.Files);
        var fragmentOnlyPackageUnit = new CompilationUnitSyntax(packageUnit.Declarations, fragments: packageUnit.Fragments);
        var loweredPackageUnit = AstTypeDeclarationLowering.Lower(physicalPackageUnit, 0,
            Path.Combine(expansionRoot, "main.xps"), expanded.ToExpandedCompatibilitySource()).Unit;
        var packageProcedures = physicalPackageUnit.Declarations.OfType<FunctionDeclarationSyntax>()
            .Select(function => function.Identifier.Text).ToArray();
        if (!physicalPackageUnit.IsAggregate || physicalPackageUnit.Fragments.Count != 2 ||
            physicalPackageUnit.SourceFragments.Count != 2 ||
            physicalPackageUnit.SourceFragments[0].SourcePath != Path.Combine(expansionRoot, "main.xps") ||
            physicalPackageUnit.SourceFragments[0].Syntax != physicalPackageUnit.Fragments[0] ||
            !physicalPackageUnit.SourceFragments[0].Source.Contains("Sub Main()", StringComparison.Ordinal) ||
            physicalPackageUnit.SourceFragments[1].SourcePath != Path.Combine(expansionRoot, "included.xps") ||
            physicalPackageUnit.SourceFragments[1].Syntax != physicalPackageUnit.Fragments[1] ||
            !physicalPackageUnit.SourceFragments[1].Source.Contains("Function IncludedValue", StringComparison.Ordinal) ||
            loweredPackageUnit.SourceFragments.Count != physicalPackageUnit.SourceFragments.Count ||
            loweredPackageUnit.SourceFragments[1].SourcePath != physicalPackageUnit.SourceFragments[1].SourcePath ||
            loweredPackageUnit.SourceFragments[1].Source != physicalPackageUnit.SourceFragments[1].Source ||
            !packageProcedures.SequenceEqual(["IncludedValue"], StringComparer.OrdinalIgnoreCase) ||
            RuntimeFeatures.Detect(physicalPackageUnit) != RuntimeFeatures.Detect(fragmentOnlyPackageUnit) ||
            expanded.Map.Count == 0 || !expanded.ToExpandedCompatibilitySource().Contains("Function IncludedValue", StringComparison.Ordinal))
            throw new InvalidOperationException("Physical source package AST aggregation or compatibility source-map adapter was incomplete.");

        File.WriteAllText(Path.Combine(expansionRoot, "option-base.xps"), "Option Base 1\n");
        var optionBasePackage = new IncludeSourcePreprocessor().Transform(
            "Sub Main()\n Dim values(2) As Integer\n Print LBound(values)\nEnd Sub\nInclude \"option-base.xps\"\n",
            Path.Combine(expansionRoot, "option-base-root.xps")).Package;
        var optionBaseMain = optionBasePackage.Files[0].Syntax!.Declarations.OfType<SubDeclarationSyntax>().Single();
        var optionBaseArray = optionBaseMain.Statements.OfType<DimStatementSyntax>().Single();
        if (optionBasePackage.OptionBase != 1 || optionBaseArray.ArrayLowerBound != 1 ||
            optionBaseArray.ArrayBounds.Single().Lower != 1)
            throw new InvalidOperationException("Option Base syntax from an included file was not applied to physical source fragments.");
        Console.WriteLine("AST_OPTION_BASE_PACKAGE_SYNTAX_OK");
        var featureParser = new DeclarationParser("Sub UsesImage()\n Dim image As New XPImage\nEnd Sub\nPrint XPImage.Load(\"unused.png\")\n");
        var featureUnit = featureParser.ParseCompilationUnit();
        var topLevelAggregate = new CompilationUnitSyntax([], fragments: [featureUnit]);
        var featurePackage = new IncludeSourcePreprocessor.SourcePackage(
        [
            new IncludeSourcePreprocessor.ParsedSourceFile(Path.Combine(expansionRoot, "main.xps"),
                "Sub Main()\nEnd Sub\n", new DeclarationParser("Sub Main()\nEnd Sub\n").ParseCompilationUnit(), [], []),
            new IncludeSourcePreprocessor.ParsedSourceFile(Path.Combine(expansionRoot, "included.xps"),
                "Sub UsesImage()\n Dim image As New XPImage\nEnd Sub\nPrint XPImage.Load(\"unused.png\")\n", featureUnit, [], [])
        ], []);
        var featurePackageUnit = featurePackage.ToCompilationUnit();
        var aggregateChecks = new[]
        {
            packageUnit.IsAggregate, packageUnit.Fragments.Count == 2, packageUnit.SourceFragments.Count == 2,
            AstRuntimeFeatureSupport.HasIdentifier(packageUnit, "IncludedValue"),
            AstRuntimeFeatureSupport.HasIdentifier(packageUnit, "Main"),
            !packageUnit.Declarations.OfType<SourceDirectiveDeclarationSyntax>()
                .Any(directive => directive.DirectiveKind is SourceDirectiveKind.Include or SourceDirectiveKind.Use),
            expanded.Package.Directives.Count() == 2 && expanded.Package.Directives.Any(directive => directive.DirectiveKind == SourceDirectiveKind.Include) && expanded.Package.Directives.Any(directive => directive.DirectiveKind == SourceDirectiveKind.ServerSide),
            AstRuntimeFeatureSupport.HasIdentifier(topLevelAggregate, "XPImage"),
            AstRuntimeFeatureSupport.HasCall(topLevelAggregate, "XPImage.Load"),
            AstRuntimeFeatureSupport.HasIdentifier(featurePackageUnit, "XPImage"),
            AstRuntimeFeatureSupport.HasTypeReference(featurePackageUnit, "XPImage"),
            AstRuntimeFeatureSupport.HasTypePrefixReference(featurePackageUnit, "XP"),
            AstRuntimeFeatureSupport.HasCall(featurePackageUnit, "XPImage.Load"),
            AstRuntimeFeatureSupport.HasMemberCallIncludingTopLevel(featurePackageUnit, "Load")
        };
        if (aggregateChecks.Any(check => !check))
            throw new InvalidOperationException("Source package AST aggregate check failed: " + string.Join(",", aggregateChecks));
        var topLevelRuntimeParser = new DeclarationParser("Dim net As New NetworkTools\nPrint net.ResolveHost(\"localhost\")\n");
        var topLevelRuntimePackage = new IncludeSourcePreprocessor.SourcePackage(
            [new IncludeSourcePreprocessor.ParsedSourceFile(Path.Combine(expansionRoot, "runtime.xps"),
                "Dim net As New NetworkTools\nPrint net.ResolveHost(\"localhost\")\n", topLevelRuntimeParser.ParseCompilationUnit(), [], [])],
            [Path.Combine(expansionRoot, "runtime.xps")]).ToCompilationUnit();
        if (!AstNetworkToolsSupport.UsesNetworkTools(topLevelRuntimePackage) ||
            !AstRuntimeFeatureSupport.HasIdentifierIncludingTopLevel(topLevelRuntimePackage, "NetworkTools") ||
            !AstRuntimeFeatureSupport.HasTypeReference(topLevelRuntimePackage, "NetworkTools"))
            throw new InvalidOperationException("Package runtime feature analysis missed a type referenced by a top-level statement.");
        Directory.CreateDirectory(Path.Combine(expansionRoot, "deps"));
        File.WriteAllText(Path.Combine(expansionRoot, "included.xps"), "Reference \"deps/Included.dll\"\nFunction IncludedValue() As Integer\n Return 7\nEnd Function\n");
        var sourceWithRootReference = includeText.Replace("Sub Main()", "Reference \"deps/Root.dll\"\nSub Main()", StringComparison.Ordinal);
        var packageWithReference = new IncludeSourcePreprocessor().Transform(sourceWithRootReference, Path.Combine(expansionRoot, "main.xps")).Package;
        var aggregateReferences = packageWithReference.ToCompilationUnit().Declarations
            .OfType<SourceDirectiveDeclarationSyntax>()
            .Where(directive => directive.DirectiveKind == SourceDirectiveKind.Reference)
            .ToArray();
        if (aggregateReferences.Length != 2 || aggregateReferences.SelectMany(directive => directive.Arguments)
                .Count(argument => argument.Value is "deps/Root.dll" or "deps/Included.dll") != 2)
            throw new InvalidOperationException("Aggregate source package duplicated or lost physical Reference directives.");
        var packageReferences = new AstDependencyDirectiveCollector(CompilerDriver.CurrentRuntimeIdentifier())
            .Collect(packageWithReference, Path.Combine(expansionRoot, "main.xps"));
        var includedReference = packageReferences.Managed.SingleOrDefault(reference => reference.DeclaredPath == Path.Combine("deps", "Included.dll"));
        var rootReference = packageReferences.Managed.SingleOrDefault(reference => reference.DeclaredPath == Path.Combine("deps", "Root.dll"));
        if (includedReference?.SourcePath != Path.Combine(expansionRoot, "included.xps") || includedReference.SourceLine != 1 ||
            rootReference?.SourcePath != Path.Combine(expansionRoot, "main.xps"))
            throw new InvalidOperationException("AST package dependency collection lost per-file-relative paths or source locations.");
        var invalidIncludePath = Path.Combine(expansionRoot, "invalid-include.xps");
        try { new IncludeSourcePreprocessor().Transform("Include missing.txt\n", invalidIncludePath); }
        catch (CompilerException exception) when (exception.Message.Contains("Invalid Include directive", StringComparison.Ordinal)) { }
        var invalidUsePath = Path.Combine(expansionRoot, "invalid-use.xps");
        File.WriteAllText(Path.Combine(expansionRoot, "nested.xps"), "Print 1\n");
        try { new IncludeSourcePreprocessor().Transform("Use \"../escape\"\n", invalidUsePath); }
        catch (CompilerException exception) when (exception.Message.Contains("Use paths may only target", StringComparison.Ordinal)) { goto IncludePolicyChecksPassed; }
        throw new InvalidOperationException("Syntax-driven Use expansion did not enforce its parent traversal policy.");
    IncludePolicyChecksPassed:
        try { new IncludeSourcePreprocessor().Transform("[Compile:folder]\n", Path.Combine(expansionRoot, "compile-tag.xps")); }
        catch (CompilerException exception) when (exception.Message.Contains("[Compile:folder] is not supported", StringComparison.Ordinal)) { goto CompileTagRejected; }
        throw new InvalidOperationException("Unsupported Compile tag was not rejected by source graph expansion.");
    CompileTagRejected:
        File.WriteAllText(Path.Combine(expansionRoot, "cycle-a.xps"), "Include \"cycle-b.xps\"\n");
        File.WriteAllText(Path.Combine(expansionRoot, "cycle-b.xps"), "Include \"cycle-a.xps\"\n");
        try { new IncludeSourcePreprocessor().Transform("Include \"cycle-a.xps\"\n", Path.Combine(expansionRoot, "cycle-root.xps")); }
        catch (CompilerException exception) when (exception.Message.Contains("Include cycle detected", StringComparison.Ordinal)) { goto IncludeCycleRejected; }
        throw new InvalidOperationException("Syntax-driven Include expansion did not reject a recursive cycle.");
    IncludeCycleRejected:;
    }
    finally { Directory.Delete(expansionRoot, recursive: true); }
    Console.WriteLine("AST_INCLUDE_DIRECTIVE_EXPANSION_OK");
    Console.WriteLine("AST_SOURCE_DIRECTIVE_DIAGNOSTIC_OK");
}

void VerifyReservedIdentifierSyntax()
{
    var validatorType = typeof(DeclarationParser).Assembly.GetType("XPScript.Compiler.ReservedIdentifierPreprocessor")
        ?? throw new InvalidOperationException("Reserved identifier validator was not compiled into Compiler.Core.");
    var validator = Activator.CreateInstance(validatorType, nonPublic: true)
        ?? throw new InvalidOperationException("Could not create reserved identifier validator.");
    var validate = validatorType.GetMethod("Validate", BindingFlags.Instance | BindingFlags.Public)
        ?? throw new InvalidOperationException("Reserved identifier syntax validation method was not found.");

    var invalidCases = new[]
    {
        (Name: "local", Source: "Sub Main()\n    Dim __xp_state As Integer\nEnd Sub\n", Line: 2, Column: 9, Token: "__xp_state"),
        (Name: "module-global", Source: "Public Application As String\n", Line: 1, Column: 8, Token: "Application"),
        (Name: "parameter", Source: "Sub Main(Body As String)\nEnd Sub\n", Line: 1, Column: 10, Token: "Body"),
        (Name: "class", Source: "Class XPJsonDocument\nEnd Class\n", Line: 1, Column: 7, Token: "XPJsonDocument"),
        (Name: "enum", Source: "Enum XPJsonDocument\nEnd Enum\n", Line: 1, Column: 6, Token: "XPJsonDocument"),
        (Name: "function", Source: "Function Application() As String\nEnd Function\n", Line: 1, Column: 10, Token: "Application"),
        (Name: "property", Source: "Class ReservedPropertyScope\n    Public Property Get Body() As String\n        Body = \"\"\n    End Property\nEnd Class\n", Line: 2, Column: 25, Token: "Body")
    };

    foreach (var testCase in invalidCases)
    {
        var parser = new DeclarationParser(testCase.Source);
        var syntax = parser.ParseCompilationUnit();
        try
        {
            validate.Invoke(validator, [syntax, testCase.Source, testCase.Name + ".xps"]);
            throw new InvalidOperationException($"Reserved {testCase.Name} identifier was accepted.");
        }
        catch (TargetInvocationException exception) when (exception.InnerException is CompilerException compilerException)
        {
            var diagnostic = compilerException.GeneratedDiagnostics.SingleOrDefault()
                ?? throw new InvalidOperationException($"Reserved {testCase.Name} diagnostic was missing.");
            var foundToken = diagnostic.Properties?.SingleOrDefault(property => property.Name == "foundToken")?.Value;
            var expectedConstruct = diagnostic.Properties?.SingleOrDefault(property => property.Name == "expectedConstruct")?.Value;
            if (compilerException.DiagnosticCode != "XPS1012" || diagnostic.Line != testCase.Line ||
                diagnostic.Position != testCase.Column || foundToken != testCase.Token ||
                expectedConstruct != "non-reserved identifier" || diagnostic.File != testCase.Name + ".xps")
                throw new InvalidOperationException($"Reserved {testCase.Name} diagnostic mismatch: {diagnostic.File}:{diagnostic.Line}:{diagnostic.Position} {foundToken}");
        }
    }

    const string allowedSource = "Class MemberScope\n    Public Application As String\n    Public Body As String\nEnd Class\nPublic Type FieldScope\n    Application As String\n    Body As String\nEnd Type\nEnum EnumMemberScope\n    Application\n    Body\nEnd Enum\n";
    var allowedParser = new DeclarationParser(allowedSource);
    var allowedSyntax = allowedParser.ParseCompilationUnit();
    if (allowedParser.Diagnostics.Count != 0)
        throw new InvalidOperationException("Allowed Application/Body receiver-member syntax did not parse.");
    validate.Invoke(validator, [allowedSyntax, allowedSource, "allowed-members.xps"]);

    const string inertSource = "' Application Body XPJsonDocument\nSub Main()\n    Print \"Application Body XPJsonDocument\"\nEnd Sub\n";
    var inertParser = new DeclarationParser(inertSource);
    var inertSyntax = inertParser.ParseCompilationUnit();
    if (inertParser.Diagnostics.Count != 0)
        throw new InvalidOperationException("Inert reserved-name text did not parse.");
    validate.Invoke(validator, [inertSyntax, inertSource, "inert-text.xps"]);

    var packageRoot = Path.Combine(Path.GetTempPath(), "xps-reserved-include-" + Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(packageRoot);
    try
    {
        var rootPath = Path.Combine(packageRoot, "main.xps");
        var includedPath = Path.Combine(packageRoot, "included.xps");
        var rootSource = "Include \"included.xps\"\nSub Main()\nEnd Sub\n";
        var includedSource = "Sub Included()\n Dim __xp_state As Integer\nEnd Sub\n";
        File.WriteAllText(includedPath, includedSource);
        var package = new IncludeSourcePreprocessor().Transform(rootSource, rootPath).Package;
        try
        {
            validate.Invoke(validator, [package.ToCompilationUnit(), rootSource, rootPath]);
            throw new InvalidOperationException("Reserved identifier in an included physical source file was accepted.");
        }
        catch (TargetInvocationException exception) when (exception.InnerException is CompilerException compilerException)
        {
            var diagnostic = compilerException.GeneratedDiagnostics.SingleOrDefault()
                ?? throw new InvalidOperationException("Included reserved identifier did not produce a structured diagnostic.");
            if (diagnostic.File != "included.xps" || diagnostic.Line != 2 || diagnostic.Position != 6 ||
                diagnostic.SourceCode?.Trim() != "Dim __xp_state As Integer")
                throw new InvalidOperationException($"Included reserved identifier mapped to {diagnostic.File}:{diagnostic.Line}:{diagnostic.Position}.");
        }
    }
    finally
    {
        Directory.Delete(packageRoot, recursive: true);
    }
    Console.WriteLine("AST_RESERVED_IDENTIFIER_SYNTAX_OK");
}

void VerifyRestParameterAttributeParser()
{
    const string source = "Sub Main([FromRoute] ByVal id As Integer, [FromQuery] ByVal verbose As Boolean, [FromHeader:\"X-Request-Id\"] ByVal requestId As String, [FromCookie:\"client-id\"] ByVal clientId As String, [FromBody] ByVal payload As String)\nEnd Sub\n";
    var parser = new DeclarationParser(source);
    var procedure = parser.ParseCompilationUnit().Declarations.SingleOrDefault() as SubDeclarationSyntax;
    var parameters = procedure?.Parameters;
    if (parser.Diagnostics.Count != 0 || parameters?.Count != 5 ||
        parameters[0].Attributes.SingleOrDefault() is not { Name.Text: "FromRoute", Value: null } ||
        parameters[1].Attributes.SingleOrDefault() is not { Name.Text: "FromQuery", Value: null } ||
        parameters[2].Attributes.SingleOrDefault() is not { Name.Text: "FromHeader", Value.Value: "X-Request-Id" } ||
        parameters[3].Attributes.SingleOrDefault() is not { Name.Text: "FromCookie", Value.Value: "client-id" } ||
        parameters[4].Attributes.SingleOrDefault() is not { Name.Text: "FromBody", Value: null } ||
        parameters[0].Span.Start != source.IndexOf("[FromRoute]", StringComparison.Ordinal))
        throw new InvalidOperationException("REST parameter attributes were not retained as parameter syntax with source spans.");
    var unsupported = new DeclarationParser("Sub Main([Unknown] ByVal value As String)\nEnd Sub\n");
    _ = unsupported.ParseCompilationUnit();
    if (unsupported.Diagnostics.SingleOrDefault() is not { Code: "XPS1012", Span.Start: 10 } diagnostic ||
        diagnostic.Message != "Unsupported parameter attribute 'Unknown'.")
        throw new InvalidOperationException("Unknown parameter attributes were accepted instead of receiving a source diagnostic.");
    Console.WriteLine("AST_REST_PARAMETER_ATTRIBUTES_PARSE_OK");
}

void VerifyDefTypeDeclarationParser()
{
    const string source = "DefInt A-C, X-Z ' trailing comment\nSub Main()\nEnd Sub\n";
    var parser = new DeclarationParser(source);
    var unit = parser.ParseCompilationUnit();
    if (parser.Diagnostics.Count != 0 ||
        unit.Declarations[0] is not DefTypeDeclarationSyntax { Keyword: "DefInt", Ranges.Count: 2 } declaration ||
        declaration.Ranges[0] != "A-C" || declaration.Ranges[1] != "X-Z")
        throw new InvalidOperationException("DefType directive was not retained as syntax with its ranges.");

    var invalidParser = new DeclarationParser("DefInt A-1\n");
    _ = invalidParser.ParseCompilationUnit();
    if (invalidParser.Diagnostics.SingleOrDefault() is not { Code: "XPS1012", Span.Start: 7, Span.Length: 3 } diagnostic ||
        diagnostic.Properties?.SingleOrDefault(property => property.Name == "foundToken")?.Value != "A-1")
        throw new InvalidOperationException("Invalid DefType range did not retain its diagnostic and source span.");

    const string mapSource = "DefBool A\nDefByte B\nDefCur C\nDefDbl D\nDefInt E\nDefLng F\nDefSng G\nDefStr H\nDefVar I\nDefInt C-A\n";
    var mapParser = new DeclarationParser(mapSource);
    var mapSyntax = mapParser.ParseCompilationUnit();
    var mapBuilder = typeof(DeclarationParser).Assembly.GetType("XPScript.Compiler.DefTypeMap", true)!
        .GetMethod("Build", BindingFlags.Static | BindingFlags.NonPublic)!;
    var types = (IReadOnlyDictionary<char, string>)mapBuilder.Invoke(null,
        [mapSyntax.Declarations.OfType<DefTypeDeclarationSyntax>()])!;
    var expectedTypes = new Dictionary<char, string>
    {
        ['A'] = "Integer", ['B'] = "Integer", ['C'] = "Integer", ['D'] = "Double",
        ['E'] = "Integer", ['F'] = "Long", ['G'] = "Single", ['H'] = "String", ['I'] = "Variant"
    };
    if (mapParser.Diagnostics.Count != 0 || expectedTypes.Any(pair => types.GetValueOrDefault(pair.Key) != pair.Value))
        throw new InvalidOperationException("DefType did not map all type keywords, reverse ranges, or later overrides correctly.");
    Console.WriteLine("AST_DEFTYPE_DECLARATION_PARSE_OK");
}

async Task VerifyDefTypeNativeEmissionAsync()
{
    var directory = new DirectoryInfo(AppContext.BaseDirectory);
    while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "AstCompileProbe.csproj"))) directory = directory.Parent;
    var repo = directory!.Parent!.Parent!.FullName;
    var output = Path.Combine(Path.GetTempPath(), "xpscript-deftype-native-" + Guid.NewGuid().ToString("N"));
    try
    {
        var generated = await AstCompiler.GenerateSourceAsync(Path.Combine(repo, "tests", "ast-compile-probe", "deftype-native-defaults.xps"), output);
        if (!generated.Contains("private static extern int __NativeAnswer(int p0);", StringComparison.Ordinal))
            throw new InvalidOperationException("DefType defaults were not applied to untyped native parameters and function results.");
        Console.WriteLine("AST_DEFTYPE_NATIVE_EMISSION_OK");
    }
    finally
    {
        try { Directory.Delete(output, true); } catch { }
    }
}

void VerifyNativeDeclareParser()
{
    const string unicodeAliasSource = "Declare Function NativeUnicode Lib \"native-null-abi\" Unicode Alias \"native_unicode\" (ByVal value As String) As String\n";
    var unicodeAliasParser = new DeclarationParser(unicodeAliasSource);
    var unicodeAliasNode = unicodeAliasParser.ParseCompilationUnit().Declarations.SingleOrDefault() as NativeDeclareDeclarationSyntax;
    if (unicodeAliasParser.Diagnostics.Count != 0 || unicodeAliasNode?.IsUnicode != true ||
        unicodeAliasNode.Alias?.Value as string != "native_unicode")
        throw new InvalidOperationException("Native Declare parser did not accept Alias after Unicode.");

    const string source = "Declare Function NativeProcessId Lib \"native-process\" _\n    WindowsLib \"kernel32.dll\" WindowsAlias \"GetCurrentProcessId\" _\n    LinuxLib \"libc.so.6\" LinuxAlias \"getpid\" Unicode _\n    () As Long\n";
    var parser = new DeclarationParser(source);
    var unit = parser.ParseCompilationUnit();
    if (parser.Diagnostics.Count != 0 || unit.Declarations.SingleOrDefault() is not NativeDeclareDeclarationSyntax declaration ||
        declaration.Identifier.Text != "NativeProcessId" || declaration.Library.Value as string != "native-process" ||
        declaration.Options.Count != 4 || declaration.Parameters.Count != 0 || !declaration.IsUnicode ||
        declaration.ReturnType?.Text != "Long" || declaration.Span.End != source.TrimEnd().Length)
        throw new InvalidOperationException($"Native Declare syntax tree mismatch: diagnostics=[{string.Join(";", parser.Diagnostics.Select(diagnostic => diagnostic.Message))}], declarations={unit.Declarations.Count}, options={(unit.Declarations.SingleOrDefault() as NativeDeclareDeclarationSyntax)?.Options.Count}, unicode={(unit.Declarations.SingleOrDefault() as NativeDeclareDeclarationSyntax)?.IsUnicode}, span={(unit.Declarations.SingleOrDefault() as NativeDeclareDeclarationSyntax)?.Span}, expectedEnd={source.TrimEnd().Length}.");

    const string parametersSource = "Declare Sub NativeWrite Lib \"native.dll\" (ByVal value As Long, ByVal text As String)\n";
    var parameterParser = new DeclarationParser(parametersSource);
    var parameterNode = parameterParser.ParseCompilationUnit().Declarations.SingleOrDefault() as NativeDeclareDeclarationSyntax;
    if (parameterParser.Diagnostics.Count != 0 || parameterNode?.Parameters.Count != 2 ||
        parameterNode.Parameters[0].PassingMode?.Kind != XPScript.Compiler.Syntax.SyntaxKind.ByValKeyword ||
        parameterNode.Parameters[0].Identifier.Text != "value" || parameterNode.Parameters[0].TypeIdentifier?.Text != "Long" ||
        parameterNode.Parameters[1].Identifier.Text != "text" || parameterNode.Parameters[1].TypeIdentifier?.Text != "String")
        throw new InvalidOperationException("Native Declare parser did not produce typed parameter nodes.");

    const string targets = "Declare Function NativeProcessId Lib \"native-process\" Alias \"generic\" _\n    WindowsLib \"kernel32.dll\" WindowsAlias \"windows\" _\n    WindowsX64Lib \"kernel32-x64.dll\" WindowsX64Alias \"windows-x64\" _\n    LinuxLib \"libc.so.6\" LinuxAlias \"getpid\" _\n    MacOSLib \"libSystem.B.dylib\" MacOSAlias \"getpid\" _\n    () As Long\n";
    var targetParser = new DeclarationParser(targets);
    var targetNode = targetParser.ParseCompilationUnit().Declarations.SingleOrDefault() as NativeDeclareDeclarationSyntax;
    var targetSelector = typeof(DeclarationParser).Assembly.GetType("XPScript.Compiler.Syntax.NativeDeclareTargetSelection", true)!;
    var selectLibrary = targetSelector.GetMethod("Library", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)!;
    var selectAlias = targetSelector.GetMethod("Alias", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)!;
    var targetMatrix = new Dictionary<string, (string Library, string Alias)>
    {
        ["win-x64"] = ("kernel32-x64.dll", "windows-x64"),
        ["win-arm64"] = ("kernel32.dll", "windows"),
        ["linux-x64"] = ("libc.so.6", "getpid"),
        ["linux-arm64"] = ("libc.so.6", "getpid"),
        ["osx-x64"] = ("libSystem.B.dylib", "getpid"),
        ["osx-arm64"] = ("libSystem.B.dylib", "getpid")
    };
    if (targetParser.Diagnostics.Count != 0 || targetNode is null)
        throw new InvalidOperationException($"Native Declare target matrix fixture did not parse: diagnostics=[{string.Join(";", targetParser.Diagnostics.Select(diagnostic => diagnostic.Code + ":" + diagnostic.Message))}], declarations={targetParser.ParseCompilationUnit().Declarations.Count}.");
    foreach (var (rid, expected) in targetMatrix)
        if ((string)selectLibrary.Invoke(null, [targetNode, rid])! != expected.Library ||
            (string)selectAlias.Invoke(null, [targetNode, rid])! != expected.Alias)
            throw new InvalidOperationException($"Native Declare selected an incorrect library or alias for {rid}.");
    var invalidTargetOption = new DeclarationParser("Declare Function F Lib \"base\" SolarixLib \"unsupported\" () As Long");
    if (invalidTargetOption.ParseCompilationUnit().Declarations.SingleOrDefault() is not NativeDeclareDeclarationSyntax ||
        invalidTargetOption.Diagnostics.Count != 1 || invalidTargetOption.Diagnostics[0].Code != "XPS1012")
        throw new InvalidOperationException($"Native Declare parser did not reject an unsupported target option: {string.Join(";", invalidTargetOption.Diagnostics.Select(diagnostic => diagnostic.Code + ":" + diagnostic.Message))}");
    Console.WriteLine("AST_NATIVE_DECLARE_PARSE_OK");
    Console.WriteLine("AST_NATIVE_DECLARE_TARGET_MATRIX_OK");
}

var runtimeGuard = typeof(DeclarationParser).Assembly.GetType("XPScript.Compiler.AstRuntimeDependencyGuard", true)!.GetMethod("Validate")!;
runtimeGuard.Invoke(null, ["// XPScriptTranspiler\nclass Program { string text = \"NotesSAXParser\"; }", "guard.xps"]);
foreach (var forbidden in new[] { "XPScriptTranspiler", "AdvancedXPScriptTranspiler", "CoreCompatibilityTranspiler", "ExtendedCompatibilityTranspiler", "NotesSAXParser", "NotesSAXAttributeList", "NotesSAXException" })
{
    try
    {
        runtimeGuard.Invoke(null, [$"class Program {{ {forbidden} value; }}", "guard.xps"]);
        throw new Exception("Legacy code guard accepted " + forbidden);
    }
    catch (TargetInvocationException ex) when (ex.InnerException is XPScript.Compiler.CompilerException error && error.Category == "generated-legacy-code") { }
}
if (typeof(DeclarationParser).Assembly.GetType("XPScript.Compiler.XPScriptTranspiler") is not null ||
    typeof(DeclarationParser).Assembly.GetType("XPScript.Compiler.AdvancedXPScriptTranspiler") is not null ||
    typeof(DeclarationParser).Assembly.GetType("XPScript.Compiler.TypeDeclarationPreprocessor") is not null)
    throw new Exception("Legacy transpiler or migrated Type preprocessor remains in the compiler assembly.");
Console.WriteLine("AST_LEGACY_REMOVAL_GUARDS_OK");
if (args.Contains("--legacy-guards-only")) return;
if (args.Contains("--generated-build-failure-diagnostics-only"))
{
    var upstreamDiagnostic = new CompileDiagnostic
    {
        File = "Program.cs",
        Line = 12,
        Position = 8,
        Description = "The name 'MissingMember' does not exist in the current context.",
        DiagnosticCode = "XPS9001",
        UpstreamCode = "CS0103",
        Category = "compiler"
    };
    var generatedFailure = new CompilerException(
        "Generated code failed to compile.\nerror CS0103: The name 'MissingMember' does not exist in the current context.",
        [upstreamDiagnostic]);
    var debugDiagnostics = XPScriptCompilerCommandLine.AddDebugDetails(generatedFailure);
    var debugDetails = debugDiagnostics.Single().Properties?.SingleOrDefault(property => property.Name == "debugDetails")?.Value;
    if (debugDiagnostics.Single().UpstreamCode != "CS0103" ||
        string.IsNullOrWhiteSpace(debugDetails) ||
        !debugDetails.Contains("Generated code failed to compile", StringComparison.Ordinal) ||
        !debugDetails.Contains("CompilerException", StringComparison.Ordinal))
        throw new InvalidOperationException("--debug structured output must retain the actual compiler exception and generated C# diagnostic.");

    var oversizedFailure = new CompilerException(new string('e', 300 * 1024), [new CompileDiagnostic { UpstreamCode = "CS0001" }]);
    var oversizedDetails = XPScriptCompilerCommandLine.AddDebugDetails(oversizedFailure).Single().Properties!
        .Single(property => property.Name == "debugDetails").Value;
    if (oversizedDetails.Length > 256 * 1024 + 128 || !oversizedDetails.Contains("[debug details truncated]", StringComparison.Ordinal))
        throw new InvalidOperationException("--debug structured details must remain bounded.");

    var lines = Enumerable.Range(0, 100).Select(index => $"build log line {index:D3}").ToArray();
    var excerpt = CompilerDriver.FormatBuildFailureExcerpt(string.Join(Environment.NewLine, lines));
    if (!excerpt.StartsWith("Generated project build output (last lines):", StringComparison.Ordinal) ||
        excerpt.Contains("build log line 000", StringComparison.Ordinal) ||
        !excerpt.Contains("build log line 099", StringComparison.Ordinal) ||
        excerpt.Split([ '\r', '\n' ], StringSplitOptions.RemoveEmptyEntries).Length > 41)
        throw new InvalidOperationException("Generated build failure diagnostics must retain a bounded tail of build output.");

    var largeExcerpt = CompilerDriver.FormatBuildFailureExcerpt(new string('x', 20 * 1024));
    if (largeExcerpt.Length > 12 * 1024 + 128)
        throw new InvalidOperationException("Generated build failure diagnostic excerpt exceeded its character bound.");
    var unparsedBuildOutput = "The name 'UnknownGeneratedThing' does not exist in this compiler invocation.";
    var unparsedFailure = new CompilerException("Generated code failed to compile." + Environment.NewLine +
        CompilerDriver.FormatBuildFailureExcerpt(unparsedBuildOutput));
    var unparsedDetails = XPScriptCompilerCommandLine.AddDebugDetails(unparsedFailure).Single()
        .Properties!.Single(property => property.Name == "debugDetails").Value;
    if (!unparsedDetails.Contains("UnknownGeneratedThing", StringComparison.Ordinal) ||
        !unparsedDetails.Contains("CompilerException", StringComparison.Ordinal))
        throw new InvalidOperationException("--debug must preserve the bounded generated build output when no Roslyn diagnostics were parsed.");
    Console.WriteLine("AST_GENERATED_BUILD_FAILURE_DIAGNOSTICS_OK");
    Console.WriteLine("AST_DEBUG_GENERATED_EXCEPTION_DETAILS_OK");
    return;
}
if (args.Contains("--android-prerequisite-validation-only"))
{
    var localAppData = Path.Combine(Path.GetTempPath(), "xps-android-prerequisite-probe", Guid.NewGuid().ToString("N"));
    var defaultSdk = Path.Combine(localAppData, "Android", "Sdk");
    Directory.CreateDirectory(defaultSdk);
    if (TargetPrerequisiteValidator.ResolveAndroidSdkRoot(null, null, localAppData, true) != defaultSdk)
        throw new InvalidOperationException("Windows default Android SDK discovery failed.");
    if (TargetPrerequisiteValidator.ResolveAndroidSdkRoot(null, null, localAppData, false) is not null)
        throw new InvalidOperationException("Unix Android SDK discovery must not use the Windows LocalAppData default.");
    if (TargetPrerequisiteValidator.ResolveAndroidSdkRoot("explicit-sdk", "android-home", localAppData, true) != "explicit-sdk")
        throw new InvalidOperationException("ANDROID_SDK_ROOT precedence failed.");
    if (TargetPrerequisiteValidator.ResolveAndroidToolPath("adb", Path.Combine("C:", "Android", "Sdk"), null, true) != Path.Combine("C:", "Android", "Sdk", "platform-tools", "adb.exe"))
        throw new InvalidOperationException("Windows adb path resolution failed.");
    if (TargetPrerequisiteValidator.ResolveAndroidToolPath("java", null, Path.Combine("C:", "Java", "jdk-21"), true) != Path.Combine("C:", "Java", "jdk-21", "bin", "java.exe"))
        throw new InvalidOperationException("Windows JAVA_HOME path resolution failed.");
    if (TargetPrerequisiteValidator.ResolveAndroidToolPath("java", null, null, true) != "java")
        throw new InvalidOperationException("Java PATH fallback failed.");
    if (TargetPrerequisiteValidator.JavaVersionError("openjdk version \"21.0.4\" 2024-07-16") is not null)
        throw new InvalidOperationException("Valid JDK 21 version was rejected.");
    if (TargetPrerequisiteValidator.JavaVersionError("openjdk version \"25.0.4.1\" 2026-10-15") is null)
        throw new InvalidOperationException("Unsupported JDK 25 version was accepted.");
    if (TargetPrerequisiteValidator.JavaVersionError("unrecognized Java version") is null)
        throw new InvalidOperationException("Unparseable Java version was accepted.");
    Directory.Delete(localAppData, recursive: true);
    Console.WriteLine("AST_ANDROID_PREREQUISITE_VALIDATION_OK");
    return;
}
if (args.Contains("--notes-runtime-text-only"))
{
    await VerifyNotesRuntimeTextOnlyAsync();
    return;
}
if (args.Contains("--notes-variant-source-only"))
{
    await VerifyNotesVariantSourceDispatchAsync();
    await VerifyNotesVariantSetNothingSourceAsync();
    return;
}
if (args.Contains("--type-declaration-parser-only"))
{
    VerifyTypeDeclarationParser();
    VerifyModuleArrayBoundsParser();
    VerifyDefTypeDeclarationParser();
    await VerifyDefTypeNativeEmissionAsync();
    return;
}
if (args.Contains("--source-directive-parser-only"))
{
    await VerifySourceDirectiveParserAsync();
    await VerifyPackageRuntimeFeatureAsync();
    return;
}
if (args.Contains("--serverside-directive-parser-only"))
{
    await VerifySourceDirectiveParserAsync();
    return;
}
if (args.Contains("--package-runtime-feature-only"))
{
    await VerifyPackageRuntimeFeatureAsync();
    return;
}
if (args.Contains("--reserved-identifier-syntax-only"))
{
    VerifyReservedIdentifierSyntax();
    return;
}
if (args.Contains("--rest-parameter-attributes-only"))
{
    VerifyRestParameterAttributeParser();
    return;
}
if (args.Contains("--native-declare-parser-only"))
{
    VerifyNativeDeclareParser();
    return;
}
if (args.Contains("--native-declare-runtime-only"))
{
    var directory = new DirectoryInfo(AppContext.BaseDirectory);
    while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "AstCompileProbe.csproj"))) directory = directory.Parent;
    var repo = directory!.Parent!.Parent!;
    var output = Path.Combine(Path.GetTempPath(), "xpscript-native-ast-" + Guid.NewGuid().ToString("N"));
    var includeRoot = Path.Combine(Path.GetTempPath(), "xpscript-native-include-" + Guid.NewGuid().ToString("N"));
    try
    {
        var nativeGenerated = await AstCompiler.GenerateSourceAsync(Path.Combine(repo.FullName, "samples", "native-scalar-abi.xps"), output);
        if (!nativeGenerated.Contains("XPNativeDeclarations", StringComparison.Ordinal) ||
            nativeGenerated.Contains("Declare Function", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Native Declare AST nodes were not lowered into generated wrappers without rewriting the source before parsing.");
        var nativeReferences = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
            .Select(path => MetadataReference.CreateFromFile(path)).ToArray();
        var nativeCompilation = CSharpCompilation.Create("AstNativeDeclareProbe", [CSharpSyntaxTree.ParseText(nativeGenerated)], nativeReferences,
            new CSharpCompilationOptions(OutputKind.ConsoleApplication, mainTypeName: "Program", allowUnsafe: true,
                nullableContextOptions: NullableContextOptions.Enable));
        using var nativeStream = new MemoryStream();
        var nativeEmit = nativeCompilation.Emit(nativeStream);
        if (!nativeEmit.Success) throw new InvalidOperationException(string.Join(Environment.NewLine, nativeEmit.Diagnostics));
        var assembly = Assembly.Load(nativeStream.ToArray());
        using var writer = new StringWriter();
        var original = Console.Out;
        Console.SetOut(writer);
        try { assembly.GetType("Program")!.GetMethod("Main")!.Invoke(null, null); }
        finally { Console.SetOut(original); }
        if (!writer.ToString().Contains("NATIVE_SCALAR_ABI=OK", StringComparison.Ordinal))
            throw new InvalidOperationException("AST-generated native Declare runtime output mismatch: " + writer);

        Directory.CreateDirectory(includeRoot);
        var includePath = Path.Combine(includeRoot, "native-declaration.xps");
        var rootPath = Path.Combine(includeRoot, "native-declaration-root.xps");
        await File.WriteAllTextAsync(includePath, "Declare Function NativeAbs Lib \"native-abs\" LinuxLib \"libc.so.6\" LinuxAlias \"abs\" (ByVal value As Integer) As Integer\n");
        await File.WriteAllTextAsync(rootPath, "Include \"native-declaration.xps\"\nSub Main()\n Print NativeAbs(-9)\nEnd Sub\n");
        var includedGenerated = await AstCompiler.GenerateSourceAsync(rootPath, output, "linux-x64");
        if (!includedGenerated.Contains("XPNativeDeclarations", StringComparison.Ordinal) ||
            !includedGenerated.Contains(" NativeAbs(", StringComparison.Ordinal))
            throw new InvalidOperationException("Included native Declare was not lowered from package syntax.");
        var byRefPath = Path.Combine(includeRoot, "native-byref.xps");
        var byRefRoot = Path.Combine(includeRoot, "native-byref-root.xps");
        await File.WriteAllTextAsync(byRefPath, "Declare Sub InvalidNative Lib \"native\" (ByRef value As Integer)\n");
        await File.WriteAllTextAsync(byRefRoot, "Include \"native-byref.xps\"\nSub Main()\nEnd Sub\n");
        try
        {
            await AstCompiler.GenerateSourceAsync(byRefRoot, output);
            throw new InvalidOperationException("Included native ByRef declaration unexpectedly compiled.");
        }
        catch (CompilerException exception) when (exception.DiagnosticCode == CompilerDiagnosticCodes.NativeByRefUnsupported &&
            exception.GeneratedDiagnostics.SingleOrDefault()?.File == "native-byref.xps" &&
            exception.GeneratedDiagnostics.Single().Line == 1) { }
        Console.WriteLine("AST_NATIVE_DECLARE_INCLUDED_SOURCE_OK");

        var invalid = Path.Combine(repo.FullName, "samples", "native-byref-error-ast.xps");
        try
        {
            await AstCompiler.GenerateSourceAsync(invalid, output);
            throw new InvalidOperationException("Native ByRef declaration unexpectedly compiled.");
        }
        catch (CompilerException exception) when (exception.DiagnosticCode == "XPS2013") { }
        Console.WriteLine("AST_NATIVE_DECLARE_RUNTIME_OK");
        Console.WriteLine("AST_NATIVE_DECLARE_BYREF_REJECTED_OK");
    }
    finally { try { Directory.Delete(output, recursive: true); } catch { } try { Directory.Delete(includeRoot, recursive: true); } catch { } }
    return;
}
if (args.Contains("--native-declare-packaging-only"))
{
    var probeRoot = Path.Combine(Path.GetTempPath(), "xpscript-native-package-" + Guid.NewGuid().ToString("N"));
    var sourceDirectory = Path.Combine(probeRoot, "source");
    var outputDirectory = Path.Combine(probeRoot, "output");
    var nativeDirectory = Path.Combine(sourceDirectory, "native-local");
    Directory.CreateDirectory(nativeDirectory);
    try
    {
        var libraryBytes = new byte[] { 0, 1, 2, 3, 255 };
        await File.WriteAllBytesAsync(Path.Combine(nativeDirectory, "probe.dll"), libraryBytes);
        var sourcePath = Path.Combine(sourceDirectory, "native-package.xps");
        await File.WriteAllTextAsync(sourcePath, "Declare Function NativeProbe Lib \"native-local/probe.dll\" Alias \"native_probe\" () As Integer\nSub Main()\n Print \"NATIVE_PACKAGE_OK\"\nEnd Sub\n");
        var compile = AstCompiler.CompileAsync(sourcePath, outputDirectory, "win-x64");
        await compile.WaitAsync(TimeSpan.FromSeconds(90));
        var stagedLibrary = Path.Combine(outputDirectory, "probe.dll");
        if (!File.Exists(stagedLibrary) || !File.ReadAllBytes(stagedLibrary).SequenceEqual(libraryBytes))
            throw new InvalidOperationException("AST compiler did not stage the application-local native library beside the generated app.");
        Console.WriteLine("AST_NATIVE_DECLARE_APPLICATION_LOCAL_PACKAGING_OK");
    }
    finally { try { Directory.Delete(probeRoot, recursive: true); } catch { } }
    return;
}
if (args.Contains("--type-lowering-runtime-only"))
{
    var directory = new DirectoryInfo(AppContext.BaseDirectory);
    while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "AstCompileProbe.csproj"))) directory = directory.Parent;
    var repo = directory!.Parent!.Parent!;
    var fixtures = new[]
    {
        (Path: Path.Combine(repo.FullName, "tests", "ast-compile-probe", "type-array-member-index.xps"), Expected: new[] { "42" }),
        (Path: Path.Combine(repo.FullName, "tests", "ast-compile-probe", "type-array-fixed-multidimensional.xps"), Expected: new[] { "1", "2", "22", "33" }),
        (Path: Path.Combine(repo.FullName, "tests", "ast-compile-probe", "type-array-redim-option-base.xps"), Expected: new[] { "1", "3" }),
        (Path: Path.Combine(repo.FullName, "samples", "type-nested-value-copy.xps"), Expected: new[] { "NAME=Fredrik", "CITY=Linkoping", "CODE=A", "VALUE=10" }),
        (Path: Path.Combine(repo.FullName, "samples", "type-value-copy.xps"), Expected: new[] { "FIRST=Changed:99", "SECOND=Alice:40" }),
        (Path: Path.Combine(repo.FullName, "samples", "module-nested-type-value-copy.xps"), Expected: new[] { "Original", "Stockholm", "11122", "10", "20", "Stockholm" }),
        (Path: Path.Combine(repo.FullName, "samples", "type-byval-copy.xps"), Expected: new[] { "10" })
    };
    var metadataReferences = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
        .Select(path => MetadataReference.CreateFromFile(path)).ToArray();
    for (var index = 0; index < fixtures.Length; index++)
    {
        var output = Path.Combine(Path.GetTempPath(), "xpscript-type-ast-" + Guid.NewGuid().ToString("N"));
        var typeGeneratedSource = await AstCompiler.GenerateSourceAsync(fixtures[index].Path, output, allowDynamicMembers: false);
        Directory.CreateDirectory(output);
        await File.WriteAllTextAsync(Path.Combine(output, "Program.cs"), typeGeneratedSource);
        var typeCompilation = CSharpCompilation.Create("AstTypeLowering" + index, [CSharpSyntaxTree.ParseText(typeGeneratedSource)], metadataReferences,
            new CSharpCompilationOptions(OutputKind.ConsoleApplication, mainTypeName: "Program", allowUnsafe: true,
                nullableContextOptions: NullableContextOptions.Enable));
        using var image = new MemoryStream();
        var typeEmit = typeCompilation.Emit(image);
        if (!typeEmit.Success) throw new InvalidOperationException(string.Join(Environment.NewLine, typeEmit.Diagnostics));
        var entryPoint = Assembly.Load(image.ToArray()).GetType("Program")!.GetMethod("Main")!;
        using var outputText = new StringWriter();
        var originalOutput = Console.Out;
        try
        {
            Console.SetOut(outputText);
            entryPoint.Invoke(null, null);
        }
        finally { Console.SetOut(originalOutput); }
        var actual = outputText.ToString().Replace("\r", "", StringComparison.Ordinal).TrimEnd('\n').Split('\n');
        if (!actual.SequenceEqual(fixtures[index].Expected))
            throw new InvalidOperationException($"Type AST runtime mismatch for {Path.GetFileName(fixtures[index].Path)}: expected [{string.Join("|", fixtures[index].Expected)}], got [{string.Join("|", actual)}].");
        Console.WriteLine("AST_TYPE_LOWERING_RUNTIME_OK " + Path.GetFileName(fixtures[index].Path));
    }
    return;
}
if (args.Contains("--source-emission-only"))
{
    var directory = new DirectoryInfo(AppContext.BaseDirectory);
    while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "AstCompileProbe.csproj"))) directory = directory.Parent;
    var fixture = Path.Combine(directory!.FullName, "cli-main.xps");
    var output = Path.Combine(directory.FullName, "out", "source-emission", Guid.NewGuid().ToString("N"));
    var emitted = await XPScript.Compiler.AstCompiler.GenerateSourceAsync(fixture, output);
    if (!emitted.Contains("class Program") || File.Exists(Path.Combine(output, "Generated.dll")))
        throw new Exception("AST source emission did not preserve the source-only contract.");
    var emittedCompilation = CSharpCompilation.Create("SourceOnlyProbe", [CSharpSyntaxTree.ParseText(emitted)],
        ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator).Select(path => MetadataReference.CreateFromFile(path)),
        new CSharpCompilationOptions(OutputKind.ConsoleApplication, allowUnsafe: true));
    using var emittedStream = new MemoryStream();
    var result = emittedCompilation.Emit(emittedStream);
    if (!result.Success) throw new Exception(string.Join("\n", result.Diagnostics));
    Console.WriteLine("AST_SOURCE_EMISSION_OK");
    return;
}
{
    var registry = typeof(DeclarationParser).Assembly.GetType("XPScript.Compiler.AstObjectSupportRegistry", throwOnError: true)!;
    var objects = (System.Collections.IEnumerable)registry.GetField("Objects")!.GetValue(null)!;
    foreach (var item in objects)
    {
        var type = item.GetType();
        var name = type.GetProperty("Name")!.GetValue(item);
        var route = type.GetProperty("Route")!.GetValue(item)!.ToString();
        if (route != "Ast") throw new InvalidOperationException($"Registered object lacks AST support: {name} ({route}).");
        if (args.Contains("--audit-object-routes")) Console.WriteLine($"AST_OBJECT_ROUTE={name}:{route}");
    }
    Console.WriteLine("AST_OBJECT_ROUTES_OK");
    if (args.Contains("--audit-object-routes")) return;
}

const string source = "Sub Main()\nDim message As String\nmessage = \"AST_XPS_COMPILE_OK\"\nPrint message\nExit Sub\nEnd Sub\n";
var declaration = new DeclarationParser(source).ParseDeclaration();
if (declaration is not SubDeclarationSyntax sub || declaration is null)
    throw new InvalidOperationException("AST declaration parser did not produce a Sub.");
if (sub.Statements.Count != 4 || sub.Statements[0] is not DimStatementSyntax ||
    sub.Statements[1] is not AssignmentStatementSyntax || sub.Statements[2] is not RuntimeFileStatementSyntax ||
    sub.Statements[3] is not ExitStatementSyntax)
    throw new InvalidOperationException("AST declaration parser did not retain the declaration, assignment and Print statements.");

var symbols = new SymbolTable();
var binder = new StatementBinder(symbols);
var bound = sub.Statements.Select(binder.Bind).OfType<BoundStatement>().ToArray();
if (declaration is null || binder.Diagnostics.Count != 0)
    throw new InvalidOperationException(string.Join("; ", binder.Diagnostics.Select(d => d.Message)));

var method = new BoundMethodEmitter().Emit("Main", typeof(void), bound);
var generated = $$"""
using System;
using System.Linq;
public static class Program
{
    public static class XPScriptRuntime
    {
        public static string PrintText(object? value) => value?.ToString() ?? "Variable is null";
    }
    public static class XPScriptPrintFormattingRuntime
    {
        public static object? Text(object? value) => value;
        public static string Format(params object?[] values) => string.Join("", values.Select(value => value?.ToString() ?? "Variable is null"));
    }
    public static string AstPrintText(object? value) => XPScriptRuntime.PrintText(value);
    {{method}}
}
""";
var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator).Select(path => MetadataReference.CreateFromFile(path));
var compilation = CSharpCompilation.Create("AstXpsCompileProbe", [CSharpSyntaxTree.ParseText(generated)], references, new CSharpCompilationOptions(OutputKind.ConsoleApplication, mainTypeName: "Program"));
using var stream = new MemoryStream();
var emit = compilation.Emit(stream);
if (!emit.Success)
    throw new InvalidOperationException(string.Join("\n", emit.Diagnostics));
var program = Assembly.Load(stream.ToArray()).GetType("Program")!;
program.GetMethod("Main")!.Invoke(null, null);

const string unitSource = "Sub Main()\nCall Worker()\nEnd Sub\nSub Worker()\nExit Sub\nEnd Sub\n";
var unitParser = new DeclarationParser(unitSource);
var unit = unitParser.ParseCompilationUnit();
if (unitParser.Diagnostics.Count != 0 || unit.Declarations.Count != 2)
    throw new InvalidOperationException("Compilation-unit declarations failed to parse.");
var unitSymbols = new SymbolTable();
foreach (var procedure in unit.Declarations.OfType<SubDeclarationSyntax>())
    unitSymbols.Declare(new FunctionSymbol(procedure.Identifier.Text, typeof(void), []));
var definitions = new List<BoundMethodDefinition>();
foreach (var procedure in unit.Declarations.OfType<SubDeclarationSyntax>())
{
    var procedureBinder = new StatementBinder(unitSymbols);
    var body = procedure.Statements.Select(procedureBinder.Bind).OfType<BoundStatement>().ToArray();
    if (procedureBinder.Diagnostics.Count != 0)
        throw new InvalidOperationException(string.Join("; ", procedureBinder.Diagnostics.Select(d => d.Message)));
    definitions.Add(new BoundMethodDefinition(procedure.Identifier.Text, typeof(void), [], body));
}
var unitCode = new BoundCompilationUnitEmitter().Emit(definitions);
var unitCompilation = CSharpCompilation.Create("AstCompilationUnitProbe", [CSharpSyntaxTree.ParseText(unitCode)], references,
    new CSharpCompilationOptions(OutputKind.ConsoleApplication, mainTypeName: "Program"));
using var unitStream = new MemoryStream();
var unitEmit = unitCompilation.Emit(unitStream);
if (!unitEmit.Success) throw new InvalidOperationException(string.Join("\n", unitEmit.Diagnostics));
Assembly.Load(unitStream.ToArray()).GetType("Program")!.GetMethod("Main")!.Invoke(null, null);
Console.WriteLine("AST_COMPILATION_UNIT_OK");

// Compile the production reference helper itself; never reproduce its address arithmetic in a test helper.
var runtimeSource = XPScript.Compiler.CoreCompatibilityRuntimeSource.Code;
var referenceStart = runtimeSource.IndexOf("internal static class LSArrayRuntime", StringComparison.Ordinal);
var referenceEnd = runtimeSource.IndexOf("    public static LSArray Fixed", referenceStart, StringComparison.Ordinal);
var referenceProbe = $$"""
using System;
using System.Linq;
using System.Collections.Generic;
internal interface IXPScriptArrayStorage
{
    int Rank { get; }
    bool IsAllocated { get; }
    object? Get(params object?[] indices);
    void Set(object? value, params object?[] indices);
    int LBound(int dimension = 1);
    int UBound(int dimension = 1);
    void Erase();
}
internal static class XPScriptRuntime
{
    public static int CInt(object? value) => Convert.ToInt32(value);
    public static byte CByte(object? value) => Convert.ToByte(value);
}
{{runtimeSource[referenceStart..referenceEnd]}}
}
public static class Guard
{
    private static void Reject(Action action, Type expected)
    {
        try { action(); } catch (Exception ex) when (ex.GetType() == expected) { return; }
        throw new Exception("Array reference guard failed: " + expected.Name);
    }
    public static void Main()
    {
        Reject(() => LSArrayRuntime.RequireArray<long>(new object[] { 1L }, 1), typeof(InvalidCastException));
        Reject(() => LSArrayRuntime.RequireArray<object>(new string[] { "x" }, 1), typeof(InvalidCastException));
        Reject(() => LSArrayRuntime.RequireArray<long>(new long[1, 1], 1), typeof(InvalidCastException));
        if (LSArrayRuntime.RequireArray<long>(null, 1) is not null)
            throw new Exception("A null array conversion allocated storage.");
        Reject(() => { ref var slot = ref LSArrayRuntime.Reference<long>(new object[] { 1L }, 0); }, typeof(InvalidCastException));
        Reject(() => { ref var slot = ref LSArrayRuntime.Reference<object>(new string[] { "x" }, 0); }, typeof(InvalidCastException));
        Reject(() => { ref var slot = ref LSArrayRuntime.Reference<long>(null, 0); }, typeof(InvalidCastException));
        Reject(() => { ref var slot = ref LSArrayRuntime.Reference<long>(new long[0], 0); }, typeof(IndexOutOfRangeException));
        Reject(() => { ref var slot = ref LSArrayRuntime.Reference<long>(new long[1], -1); }, typeof(IndexOutOfRangeException));
        Reject(() => { ref var slot = ref LSArrayRuntime.Reference<long>(new long[1], 1); }, typeof(IndexOutOfRangeException));
        Reject(() => { ref var slot = ref LSArrayRuntime.Reference<long>(new long[1,1], 0); }, typeof(IndexOutOfRangeException));
        for (var rank = 1; rank <= 8; rank++)
        {
            var lengths = Enumerable.Repeat(2, rank).ToArray();
            var lower = Enumerable.Repeat(-1, rank).ToArray();
            var array = Array.CreateInstance(typeof(long), lengths, lower);
            if (!ReferenceEquals(array, LSArrayRuntime.RequireArray<long>(array, rank)))
                throw new Exception("Array conversion lost physical storage identity.");
            var emptyStrings = LSArrayRuntime.CreateManaged<string>(lengths, lower);
            if (emptyStrings.Cast<string>().Any(value => value != string.Empty) || emptyStrings.GetLowerBound(0) != -1)
                throw new Exception("Ranked String allocation lost default values or bounds.");
            var last = Enumerable.Repeat<object?>(0, rank).ToArray();
            ref var slot = ref LSArrayRuntime.Reference<long>(array, last);
            slot = 41;
            if ((long)array.GetValue(new int[rank])! != 41 || (long)array.GetValue(lower)! != 0)
                throw new Exception("Array reference layout/bounds failed.");
            ref var same = ref LSArrayRuntime.Reference<long>(array, last);
            same++;
            if (slot != 42) throw new Exception("Array shared reference failed.");
        }
        var strings = new[] { "a" };
        ref var text = ref LSArrayRuntime.Reference<string>(strings, 0);
        text = "changed";
        if (strings[0] != "changed") throw new Exception("Reference-valued array slot failed.");
        var bytes = new byte[2];
        if (!ReferenceEquals(bytes, LSArrayRuntime.ByteVector(bytes)))
            throw new Exception("Native Byte vector conversion copied a zero-based vector.");
        var boundedBytes = LSArrayRuntime.CreateManaged<byte>([2], [-3]);
        boundedBytes.SetValue((byte)9, -3);
        if (!LSArrayRuntime.ByteVector(boundedBytes)!.SequenceEqual(new byte[] { 9, 0 }))
            throw new Exception("Native Byte vector conversion lost bounded elements.");
        Reject(() => LSArrayRuntime.ByteVector(new byte[1, 1]), typeof(InvalidCastException));
        LSArrayRuntime.Reference<byte>(bytes, 1) = 7;
        var flags = new bool[2];
        LSArrayRuntime.Reference<bool>(flags, 1) = true;
        var doubles = new double[2];
        LSArrayRuntime.Reference<double>(doubles, 1) = 0.5;
        if (bytes[0] != 0 || bytes[1] != 7 || flags[0] || !flags[1] || doubles[0] != 0 || doubles[1] != 0.5)
            throw new Exception("Scalar element layout failed.");
    }
}
""";
var guardCompilation = CSharpCompilation.Create("AstArrayReferenceGuards", [CSharpSyntaxTree.ParseText(referenceProbe)], references,
    new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
using var guardStream = new MemoryStream();
var guardEmit = guardCompilation.Emit(guardStream);
if (!guardEmit.Success) throw new InvalidOperationException(string.Join("\n", guardEmit.Diagnostics));
Assembly.Load(guardStream.ToArray()).GetType("Guard")!.GetMethod("Main")!.Invoke(null, null);
Console.WriteLine("AST_BYREF_STORAGE_GUARDS_OK");

var fixtureRoot = new DirectoryInfo(AppContext.BaseDirectory);
while (fixtureRoot is not null && !File.Exists(Path.Combine(fixtureRoot.FullName, "AstCompileProbe.csproj")))
    fixtureRoot = fixtureRoot.Parent;
var toolingFixture = Path.Combine((fixtureRoot ?? throw new Exception("AST probe fixture directory not found.")).FullName, "go-to-definition-next.xps");
toolingFixture = Path.GetFullPath(toolingFixture);
var toolingSource = await File.ReadAllTextAsync(toolingFixture);
var definition = XPScript.Compiler.AstTooling.GoToDefinition(toolingSource, toolingFixture, 6, 10)
    ?? throw new InvalidOperationException("Go-to-definition did not resolve Helper.");
if (definition.Name != "Helper" || definition.Kind != "Sub" || definition.Line != 1 || definition.Column != 5)
    throw new InvalidOperationException($"Go-to-definition returned {definition.File}:{definition.Line}:{definition.Column}.");
Console.WriteLine("AST_GOTO_DEFINITION_OK");

var schemaFreeFixture = Path.Combine(fixtureRoot.FullName, "dependency-schema-free-next.xps");
schemaFreeFixture = Path.GetFullPath(schemaFreeFixture);
var schemaFreeOutput = Path.Combine(Path.GetTempPath(), "xpscript-schema-free-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(schemaFreeOutput);
try
{
    var schemaFreeGenerated = string.Empty;
    try
    {
        await XPScript.Compiler.AstCompiler.CompileWithGeneratedSourceTransformAsync(
            schemaFreeFixture, schemaFreeOutput, "linux-x64",
            generated => { schemaFreeGenerated = generated; throw new InvalidOperationException("SCHEMA_FREE_SOURCE_CAPTURED"); });
    }
    catch (InvalidOperationException ex) when (ex.Message == "SCHEMA_FREE_SOURCE_CAPTURED") { }
    if (schemaFreeGenerated.Contains("internal sealed class XPScriptJsonSchema", StringComparison.Ordinal) ||
        schemaFreeGenerated.Contains("internal sealed class XPScriptHttpClient", StringComparison.Ordinal))
        throw new InvalidOperationException("Schema-free AST source included JSON or HTTP runtime providers.");
    Console.WriteLine("AST_SCHEMA_FREE_DEPENDENCIES_MINIMAL_OK");
}
finally
{
    try { Directory.Delete(schemaFreeOutput, recursive: true); } catch { }
}

var schemaTextOnlySource = Path.Combine(schemaFreeOutput, "schema-text-only.xps");
Directory.CreateDirectory(schemaFreeOutput);
try
{
    await File.WriteAllTextAsync(schemaTextOnlySource,
        "Sub Main()\n    Print \"XPJsonSchema.Parse(\\\"true\\\")\"\n    Rem XPJsonSchema.FromJson(value)\nEnd Sub");
    var schemaTextOnlyGenerated = string.Empty;
    try
    {
        await XPScript.Compiler.AstCompiler.CompileWithGeneratedSourceTransformAsync(
            schemaTextOnlySource, schemaFreeOutput, "linux-x64",
            generated => { schemaTextOnlyGenerated = generated; throw new InvalidOperationException("SCHEMA_TEXT_ONLY_SOURCE_CAPTURED"); });
    }
    catch (InvalidOperationException ex) when (ex.Message == "SCHEMA_TEXT_ONLY_SOURCE_CAPTURED") { }
    if (schemaTextOnlyGenerated.Contains("internal sealed class XPScriptJsonSchema", StringComparison.Ordinal) ||
        schemaTextOnlyGenerated.Contains("internal sealed class XPScriptJsonValidationResult", StringComparison.Ordinal))
        throw new InvalidOperationException("JSON Schema text in a comment or string selected the runtime provider.");
    Console.WriteLine("AST_SCHEMA_TEXT_ONLY_DEPENDENCIES_MINIMAL_OK");
}
finally
{
    try { Directory.Delete(schemaFreeOutput, recursive: true); } catch { }
}

await VerifyNotesRuntimeTextOnlyAsync();
await VerifyNotesVariantSourceDispatchAsync();
await VerifyNotesVariantSetNothingSourceAsync();

var schemaEnabledFixture = Path.Combine(fixtureRoot.FullName, "dependency-schema-enabled-next.xps");
schemaEnabledFixture = Path.GetFullPath(schemaEnabledFixture);
var schemaEnabledOutput = Path.Combine(Path.GetTempPath(), "xpscript-schema-enabled-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(schemaEnabledOutput);
try
{
    var schemaEnabledGenerated = string.Empty;
    try
    {
        await XPScript.Compiler.AstCompiler.CompileWithGeneratedSourceTransformAsync(
            schemaEnabledFixture, schemaEnabledOutput, "linux-x64",
            generated => { schemaEnabledGenerated = generated; throw new InvalidOperationException("SCHEMA_ENABLED_SOURCE_CAPTURED"); });
    }
    catch (InvalidOperationException ex) when (ex.Message == "SCHEMA_ENABLED_SOURCE_CAPTURED") { }
    if (!schemaEnabledGenerated.Contains("class XPScriptJsonSchema", StringComparison.Ordinal) ||
        !schemaEnabledGenerated.Contains("XPScriptJsonSchema.Parse(\"true\")", StringComparison.Ordinal) ||
        !schemaEnabledGenerated.Contains("class XPScriptJsonValidationResult", StringComparison.Ordinal))
        throw new InvalidOperationException("Schema-enabled AST source omitted its provider or bound XPJsonSchema factory target.");
    Console.WriteLine("AST_SCHEMA_ENABLED_DEPENDENCIES_COMPLETE_OK");
}

finally
{
    try { Directory.Delete(schemaEnabledOutput, recursive: true); } catch { }
}

var listEventFixture = Path.Combine(fixtureRoot.FullName, "ui-list-view-event-dispatch.xps");
listEventFixture = Path.GetFullPath(listEventFixture);
var listEventOutput = Path.Combine(Path.GetTempPath(), "xpscript-ui-list-event-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(listEventOutput);
try
{
    await XPScript.Compiler.AstCompiler.CompileAsync(listEventFixture, listEventOutput, RuntimeInformation.RuntimeIdentifier);
    var listAssembly = Assembly.LoadFile(Path.Combine(listEventOutput, "Generated.dll"));
    var listProgram = listAssembly.GetType("Program") ?? throw new InvalidOperationException("UIListView AST Program type missing.");
    listProgram.GetMethod("Main")!.Invoke(null, null);
    var currentList = listProgram.GetField("CurrentList", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)?.GetValue(null)
        ?? throw new InvalidOperationException("UIListView AST module field was not populated.");
    var dispatch = currentList.GetType().GetMethod("DispatchRegisteredEvent", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
        ?? throw new InvalidOperationException("UIListView event dispatcher was not installed.");
    dispatch.Invoke(currentList, ["select", "0"]);
    var eventValue = listProgram.GetField("CallbackEvent", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)?.GetValue(null)?.ToString();
    var contextValue = listProgram.GetField("CallbackContext", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)?.GetValue(null)?.ToString();
    if (eventValue != "select" || contextValue != "probe-context")
        throw new InvalidOperationException($"UIListView callback dispatch returned '{eventValue}|{contextValue}'.");
    Console.WriteLine("AST_UI_LIST_VIEW_EVENT_DISPATCH_OK");
}
finally
{
    try { Directory.Delete(listEventOutput, recursive: true); } catch { }
}

var targetFixture = Path.Combine(fixtureRoot.FullName, "target-specific-generated-code-next.xps");
targetFixture = Path.GetFullPath(targetFixture);
var targetOutput = Path.Combine(Path.GetTempPath(), "xpscript-target-source-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(targetOutput);
try
{
    foreach (var rid in new[] { "win-x64", "linux-x64", "osx-x64" })
    {
        Console.WriteLine($"AST_TARGET_GENERATED_START={rid}");
        var captured = string.Empty;
        try
        {
            var compileTask = XPScript.Compiler.AstCompiler.CompileWithGeneratedSourceTransformAsync(
                targetFixture, Path.Combine(targetOutput, rid), rid,
                generated =>
                {
                    captured = generated;
                    throw new InvalidOperationException("TARGET_SOURCE_CAPTURED");
                });
            if (await Task.WhenAny(compileTask, Task.Delay(TimeSpan.FromSeconds(60))) != compileTask)
                throw new TimeoutException($"Target-specific generated-source probe timed out for {rid}.");
            await compileTask;
        }
        catch (InvalidOperationException ex) when (ex.Message == "TARGET_SOURCE_CAPTURED") { }
        if (captured.Length == 0 || !captured.Contains("Main(", StringComparison.Ordinal))
            throw new InvalidOperationException($"Desktop target {rid} lost its generated Main entry point.");
        if (captured.Contains("__xps_android_entry", StringComparison.Ordinal))
            throw new InvalidOperationException($"Desktop target {rid} received the Android entry point.");
        Console.WriteLine($"AST_TARGET_GENERATED_DONE={rid}");
    }
    Console.WriteLine("AST_TARGET_GENERATED_DESKTOP_OK");
    Console.WriteLine("AST_TARGET_GENERATED_ANDROID_SKIPPED=ANDROID_PREREQUISITES_NOT_REQUESTED");
    Console.WriteLine("AST_TARGET_GENERATED_BROWSER_SKIPPED=WASM_WORKLOAD_NOT_REQUESTED");
}
finally
{
    try { Directory.Delete(targetOutput, recursive: true); } catch { }
}
