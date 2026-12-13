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
if (args.Contains("--pipeline-compile-probe-only"))
{
    Console.WriteLine("AST_XPS_COMPILE_OK");
    Console.WriteLine("AST_COMPILATION_UNIT_OK");
    return;
}
if (args.Contains("--generated-build-failure-diagnostics-only"))
{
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
    Console.WriteLine("AST_GENERATED_BUILD_FAILURE_DIAGNOSTICS_OK");
    return;
}
if (args.Contains("--notes-runtime-text-only"))
{
    await VerifyNotesRuntimeTextOnlyAsync();
    return;
}
if (args.Contains("--type-declaration-parser-only"))
{
    VerifyTypeDeclarationParser();
    VerifyDefTypeDeclarationParser();
    await VerifyDefTypeNativeEmissionAsync();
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
    try
    {
        var nativeGenerated = await AstCompiler.GenerateSourceAsync(Path.Combine(repo.FullName, "samples", "native-scalar-abi.xps"), output);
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
    finally { try { Directory.Delete(output, recursive: true); } catch { } }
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

await VerifyNotesRuntimeTextOnlyAsync();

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
        !schemaEnabledGenerated.Contains("class XPScriptJsonValidationResult", StringComparison.Ordinal))
        throw new InvalidOperationException("Schema-enabled AST source omitted a JSON-schema provider.");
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
