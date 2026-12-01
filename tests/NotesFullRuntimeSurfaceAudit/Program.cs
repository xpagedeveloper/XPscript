using System.Reflection;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

var repoRoot = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../"));
var samplePaths = new[]
{
    Path.Combine(repoRoot, "samples", "notes-full-domino-runtime-test.xps"),
    Path.Combine(repoRoot, "samples", "notes-full-domino-runtime-base.xps"),
    Path.Combine(repoRoot, "samples", "notes-full-domino-recent-surface.xps"),
    Path.Combine(repoRoot, "samples", "notes-document-metadata-runtime-test.xps"),
    Path.Combine(repoRoot, "samples", "notes-session-database-open-runtime-test.xps"),
    Path.Combine(repoRoot, "samples", "notes-session-full-runtime-test.xps"),
    Path.Combine(repoRoot, "samples", "notes-database-full-runtime-test.xps"),
    Path.Combine(repoRoot, "samples", "notes-database-query-access-runtime-test.xps"),
    Path.Combine(repoRoot, "samples", "notes-database-full-surface-test.xps"),
    Path.Combine(repoRoot, "samples", "notes-document-collection-extended-surface.xps"),
    Path.Combine(repoRoot, "samples", "notes-dbdirectory-runtime-test.xps"),
    Path.Combine(repoRoot, "samples", "notes-extended-surface.xps"),
    Path.Combine(repoRoot, "samples", "notes-modified-documents-runtime-test.xps"),
    Path.Combine(repoRoot, "samples", "notes-mime-entity-surface.xps"),
    Path.Combine(repoRoot, "samples", "notes-richtext-linked-objects-surface.xps"),
    Path.Combine(repoRoot, "samples", "notes-view-native-multikey-dxl.xps")
    ,Path.Combine(repoRoot, "samples", "notes-view-extended-surface.xps")
    ,Path.Combine(repoRoot, "samples", "notes-view-columnnames-domino-runtime-test.xps")
    ,Path.Combine(repoRoot, "samples", "notes-view-navigation-v1-domino-runtime-test.xps")
    ,Path.Combine(repoRoot, "samples", "notes-view-navigation-v2-domino-runtime-test.xps")
    ,Path.Combine(repoRoot, "samples", "notes-view-navigation-v3-domino-runtime-test.xps")
    ,Path.Combine(repoRoot, "samples", "notes-view-navigator-cache-policy-compile.xps")
    ,Path.Combine(repoRoot, "samples", "notes-view-navigator-entry-extended-surface.xps")
    ,Path.Combine(repoRoot, "samples", "notes-richtext-extended-surface.xps")
    ,Path.Combine(repoRoot, "samples", "notes-mail-surface.xps")
    ,Path.Combine(repoRoot, "samples", "notes-mail-no-mime-surface.xps")
    ,Path.Combine(repoRoot, "samples", "notes-stream-runtime-test.xps")
    ,Path.Combine(repoRoot, "samples", "notes-agent-runtime-test.xps")
    ,Path.Combine(repoRoot, "samples", "notes-agent-types-domino-runtime-test.xps")
    ,Path.Combine(repoRoot, "samples", "notes-dxl-import-export-surface.xps")
    ,Path.Combine(repoRoot, "samples", "notes-view-navigator-entry-extended-surface.xps")
};
foreach (var samplePath in samplePaths)
{
    if (!File.Exists(samplePath))
        throw new FileNotFoundException("Notes runtime sample not found.", samplePath);
}

var compilerPath = Path.Combine(AppContext.BaseDirectory, "XPScript.Compiler.Core.dll");
if (!File.Exists(compilerPath))
    throw new FileNotFoundException("XPScript.Compiler.Core.dll was not copied to the audit output directory.", compilerPath);
var compiler = Assembly.LoadFrom(compilerPath);
var builder = compiler.GetType("XPScript.Compiler.NotesRuntimeSourceBuilder", throwOnError: true)!;
var build = builder.GetMethod("Build", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic, binder: null, Type.EmptyTypes, modifiers: null)
    ?? throw new InvalidOperationException("NotesRuntimeSourceBuilder.Build() not found.");
var source = (string?)build.Invoke(null, null) ?? throw new InvalidOperationException("Notes runtime source was null.");
var sample = string.Join("\n", samplePaths.Select(File.ReadAllText));

var notesPreprocessor = compiler.GetType("XPScript.Compiler.NotesRuntimePreprocessor", throwOnError: true)!;
var transformNotes = notesPreprocessor.GetMethod("Transform")!;
const string input = "Dim view As NotesView\nDim doc As NotesDocument\nSet doc = view.GetDocumentByKey(\"key\", True)\nIf doc Is Nothing Then Print \"nothing\"";
var transformed = (string)transformNotes.Invoke(Activator.CreateInstance(notesPreprocessor, nonPublic: true), [input])!;
if (transformed.Contains("GetFirstDocumentByKey", StringComparison.Ordinal) ||
    !transformed.Contains("XPScriptNotes.NormalizeObjectResult(view.GetDocumentByKey(", StringComparison.Ordinal) ||
    !transformed.Contains("doc Is Nothing", StringComparison.Ordinal))
    throw new InvalidOperationException("Notes key lookup or Nothing identity expression was unexpectedly rewritten.");
Console.WriteLine("NotesView key lookup preprocessing contract: OK");

const string notesSessionConstructors = "Dim directSession As New NotesSession(\"notes-runtime\", \"notes.ini\")\nCall directSession.GetDatabase(\"\", \"names.nsf\")\nCall directSession.Recycle()\nNew NotesSession()\nSet session = New NotesSession(\"notes-runtime\", \"notes.ini\")";
var constructorsAfterPreprocessing = (string)transformNotes.Invoke(
    Activator.CreateInstance(notesPreprocessor, nonPublic: true), [notesSessionConstructors])!;
if (!constructorsAfterPreprocessing.Contains("Dim directSession As New NotesSession(\"notes-runtime\", \"notes.ini\")", StringComparison.OrdinalIgnoreCase) ||
    !constructorsAfterPreprocessing.Contains("New NotesSession()", StringComparison.OrdinalIgnoreCase) ||
    !constructorsAfterPreprocessing.Contains("New NotesSession(\"notes-runtime\", \"notes.ini\")", StringComparison.OrdinalIgnoreCase) ||
    !constructorsAfterPreprocessing.Contains("Call directSession.GetDatabase(\"\", \"names.nsf\")", StringComparison.Ordinal) ||
    !constructorsAfterPreprocessing.Contains("Call XPScriptNotes.RecycleValue(directSession)", StringComparison.Ordinal))
    throw new InvalidOperationException("NotesSession constructor syntax and following lifecycle calls must be retained for AST binding.");
Console.WriteLine("NotesSession constructor and lifecycle syntax preservation: OK");

// DXL log properties return caller-owned MEMHANDLE copies, not DHANDLEs.
// Mixing the two memory APIs can panic inside Notes instead of returning an error.
foreach (var method in new[] { "GetDxlImporterLog", "GetDxlExporterLog" })
{
    var parsed = CSharpSyntaxTree.ParseText(source).GetCompilationUnitRoot();
    var body = parsed.DescendantNodes().OfType<MethodDeclarationSyntax>()
        .Single(m => m.Identifier.ValueText == method).ToString();
    foreach (var api in new[] { "OSMemoryLock", "OSMemoryUnlock", "OSMemoryFree" })
        if (!body.Contains("\"" + api + "\"", StringComparison.Ordinal))
            throw new InvalidOperationException(method + " is missing MEMHANDLE operation " + api);
    if (body.Contains("\"OSLockObject\"", StringComparison.Ordinal) ||
        body.Contains("\"OSMemGetSize\"", StringComparison.Ordinal))
        throw new InvalidOperationException(method + " uses the DHANDLE API for a MEMHANDLE.");
}
Console.WriteLine("DXL log MEMHANDLE lifetime contract: OK");

var userIdResolver = source.IndexOf("private string ResolveUserIdFile()", StringComparison.Ordinal);
if (userIdResolver < 0)
    throw new InvalidOperationException("Notes runtime does not expose the user.id resolver.");
var userIdResolverEnd = source.IndexOf("\n    }", userIdResolver, StringComparison.Ordinal);
if (userIdResolverEnd < 0)
    throw new InvalidOperationException("Notes user.id resolver could not be delimited.");
var userIdResolverBody = source[userIdResolver..userIdResolverEnd];
foreach (var candidate in new[]
{
    "Path.Combine(DataDir, \"user.id\")",
    "Path.Combine(RuntimeDirectory, \"Data\", \"user.id\")",
    "Path.Combine(RuntimeDirectory, \"user.id\")"
})
{
    if (!userIdResolverBody.Contains(candidate, StringComparison.Ordinal))
        throw new InvalidOperationException($"Notes user.id resolution is missing candidate: {candidate}");
}

var userIdAssignment = source.IndexOf("Environment.SetEnvironmentVariable(\"KeyFileName\", userId)", StringComparison.Ordinal);
var notesInitialization = source.IndexOf("Api.Initialize(", StringComparison.Ordinal);
var apiUserIdAssignment = source.IndexOf("Api.SetEnvironmentVariable(\"KeyFileName\", userId)", StringComparison.Ordinal);
if (userIdAssignment < 0 || notesInitialization < 0 || userIdAssignment > notesInitialization || apiUserIdAssignment < notesInitialization)
    throw new InvalidOperationException("Notes initialization does not select user.id before native initialization and restore it in the API environment.");
Console.WriteLine("Notes user.id initialization contract: OK");

var syntaxTree = CSharpSyntaxTree.ParseText(source);
var root = syntaxTree.GetCompilationUnitRoot();
var parseErrors = syntaxTree.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).Take(20).ToArray();
if (parseErrors.Length != 0)
{
    Console.WriteLine("Generated runtime parse diagnostics:");
    foreach (var diagnostic in parseErrors) Console.WriteLine("  " + diagnostic);
    throw new InvalidOperationException("Generated Notes runtime source could not be parsed for the surface audit.");
}

var classes = new[]
{
    (Runtime: "XPScriptNotesSession", Surface: "NotesSession", Anchor: (string?)null),
    (Runtime: "XPScriptNotesDocument", Surface: "NotesDocument", Anchor: (string?)"NoteID"),
    (Runtime: "XPScriptNotesDatabase", Surface: "NotesDatabase", Anchor: (string?)"QueryAccess"),
    (Runtime: "XPScriptNotesDatabaseAccess", Surface: "NotesDatabaseAccess", Anchor: (string?)null),
    (Runtime: "XPScriptNotesItem", Surface: "NotesItem", Anchor: (string?)null),
    (Runtime: "XPScriptNotesView", Surface: "NotesView", Anchor: (string?)null),
    (Runtime: "XPScriptNotesDocumentCollection", Surface: "NotesDocumentCollection", Anchor: (string?)null),
    (Runtime: "XPScriptNotesViewNavigator", Surface: "NotesViewNavigator", Anchor: (string?)null),
    (Runtime: "XPScriptNotesViewEntry", Surface: "NotesViewEntry", Anchor: (string?)null),
    (Runtime: "XPScriptNotesViewEntryCollection", Surface: "NotesViewEntryCollection", Anchor: (string?)null),
    (Runtime: "XPScriptNotesRichTextItem", Surface: "NotesRichTextItem", Anchor: (string?)null),
    (Runtime: "XPScriptNotesRichTextNavigator", Surface: "NotesRichTextNavigator", Anchor: (string?)null),
    (Runtime: "XPScriptNotesRichTextRange", Surface: "NotesRichTextRange", Anchor: (string?)null),
    (Runtime: "XPScriptNotesRichTextSection", Surface: "NotesRichTextSection", Anchor: (string?)null),
    (Runtime: "XPScriptNotesRichTextTable", Surface: "NotesRichTextTable", Anchor: (string?)null),
    (Runtime: "XPScriptNotesRichTextDocLink", Surface: "NotesRichTextDocLink", Anchor: (string?)null),
    (Runtime: "XPScriptNotesEmbeddedObject", Surface: "NotesEmbeddedObject", Anchor: (string?)null),
    (Runtime: "XPScriptNotesRichTextStyle", Surface: "NotesRichTextStyle", Anchor: (string?)null),
    (Runtime: "XPScriptNotesRichTextParagraphStyle", Surface: "NotesRichTextParagraphStyle", Anchor: (string?)null),
    (Runtime: "XPScriptNotesRichTextTab", Surface: "NotesRichTextTab", Anchor: (string?)null),
    (Runtime: "XPScriptNotesMIMEEntity", Surface: "NotesMIMEEntity", Anchor: (string?)null),
    (Runtime: "XPScriptNotesMIMEHeader", Surface: "NotesMIMEHeader", Anchor: (string?)null),
    (Runtime: "XPScriptNotesColorObject", Surface: "NotesColorObject", Anchor: (string?)null),
    (Runtime: "XPScriptNotesMail", Surface: "NotesMail", Anchor: (string?)"Send"),
    (Runtime: "XPScriptNotesStream", Surface: "NotesStream", Anchor: (string?)"ReadText"),
    (Runtime: "XPScriptNotesAgent", Surface: "NotesAgent", Anchor: (string?)"Run"),
    (Runtime: "XPScriptNotesDXLImporter", Surface: "NotesDXLImporter", Anchor: (string?)"Import"),
    (Runtime: "XPScriptNotesDXLExporter", Surface: "NotesDXLExporter", Anchor: (string?)"ExportDatabaseDesign")
};

var requestedSurfaces = new HashSet<string>(args, StringComparer.OrdinalIgnoreCase);
if (requestedSurfaces.Count != 0)
{
    var knownSurfaces = classes.Select(item => item.Surface).ToHashSet(StringComparer.OrdinalIgnoreCase);
    var unknownSurfaces = requestedSurfaces.Where(surface => !knownSurfaces.Contains(surface)).OrderBy(surface => surface).ToArray();
    if (unknownSurfaces.Length != 0)
        throw new InvalidOperationException("Unknown Notes surface audit target(s): " + string.Join(", ", unknownSurfaces));
}
var selectedClasses = requestedSurfaces.Count == 0
    ? classes
    : classes.Where(item => requestedSurfaces.Contains(item.Surface)).ToArray();

var ignoredMembers = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
{
    "Dispose", "TryGetMember", "TrySetMember", "TryInvokeMember"
};

// These methods are implemented for the native Body MIME item but contain an
// intentional runtime guard rejecting document-level MIME item names other than Body.
// The guard text is not a placeholder and must not make the surface audit fail.
var allowedGuardedMembers = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
{
    "NotesDocument.CreateMIMEEntity",
    "NotesDocument.GetMIMEEntity",
    "NotesItem.GetMIMEEntity",
    // The native MIME iterator deliberately implements SEARCH_DEPTH only;
    // other search modes are rejected explicitly rather than silently ignored.
    "NotesMIMEEntity.GetNextEntity"
};

// These are documented native search flags, not placeholder implementations.
// Their constant-valued bodies are intentional and should not be reported as
// suspicious constant members by the surface audit.
var allowedConstantMembers = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
{
    "NotesRichTextNavigator.RT_FIND_CASEINSENSITIVE",
    "NotesRichTextNavigator.RT_FIND_CASESENSITIVE",
    "NotesRichTextNavigator.RT_FIND_ACCENTINSENSITIVE",
    "NotesRichTextNavigator.RT_FIND_PITCHINSENSITIVE"
};

var missing = new List<string>();
var placeholders = new List<string>();
var suspiciousConstants = new List<string>();
var allClassDeclarations = root.DescendantNodes()
    .OfType<ClassDeclarationSyntax>()
    .Where(c => c.Parent is CompilationUnitSyntax)
    .ToArray();

foreach (var item in selectedClasses)
{
    var declarations = item.Anchor is null
        ? allClassDeclarations.Where(c => c.Identifier.ValueText.Equals(item.Runtime, StringComparison.Ordinal)).ToArray()
        : allClassDeclarations
            .Where(c => c.Identifier.ValueText.Equals(item.Runtime, StringComparison.Ordinal))
            .Where(c => c.Members.Any(member => member.Modifiers.Any(SyntaxKind.PublicKeyword) && GetMemberName(member)?.Equals(item.Anchor, StringComparison.OrdinalIgnoreCase) == true))
            .Where(c => item.Surface != "NotesDocument" || c.Members.Any(member => member.Modifiers.Any(SyntaxKind.PublicKeyword) && GetMemberName(member)?.Equals("NoteIdHex", StringComparison.OrdinalIgnoreCase) == true))
            .ToArray();

    if (declarations.Length == 0)
        throw new InvalidOperationException("Generated runtime class was not found: " + item.Surface);
    if (declarations.Length > 1)
        throw new InvalidOperationException($"Generated runtime class resolution for {item.Surface} was ambiguous: {declarations.Length} classes matched.");

    var members = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
    foreach (var declaration in declarations)
    {
        foreach (var member in declaration.Members)
        {
            if (!member.Modifiers.Any(SyntaxKind.PublicKeyword)) continue;
            var name = GetMemberName(member);
            if (string.IsNullOrEmpty(name) || ignoredMembers.Contains(name)) continue;
            members.Add(name);
            var memberText = member.ToFullString();
            var qualifiedName = item.Surface + "." + name;
            if (!allowedGuardedMembers.Contains(qualifiedName) &&
                Regex.IsMatch(memberText, @"NotImplementedException|NotSupportedException|Unsupported|not supported", RegexOptions.IgnoreCase))
                placeholders.Add(qualifiedName);
            if (!allowedConstantMembers.Contains(qualifiedName) &&
                Regex.IsMatch(memberText, "=>\\s*(?:false|true|0|\"\")\\s*;", RegexOptions.IgnoreCase))
                suspiciousConstants.Add(qualifiedName);
        }
    }

    Console.WriteLine($"{item.Surface}: {members.Count} declared public members");
    foreach (var member in members)
    {
        var covered = Regex.IsMatch(sample, @"\.\s*" + Regex.Escape(member) + @"\b", RegexOptions.IgnoreCase);
        Console.WriteLine($"  {(covered ? "OK" : "MISSING")} {member}");
        if (!covered) missing.Add(item.Surface + "." + member);
    }
}

Console.WriteLine();
Console.WriteLine("PLACEHOLDER-LIKE MEMBERS:");
foreach (var value in placeholders.Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(x => x)) Console.WriteLine("  " + value);
Console.WriteLine("SUSPICIOUS CONSTANT MEMBERS:");
foreach (var value in suspiciousConstants.Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(x => x)) Console.WriteLine("  " + value);
Console.WriteLine("MISSING FULLTEST COVERAGE:");
foreach (var value in missing.OrderBy(x => x)) Console.WriteLine("  " + value);

if (placeholders.Count != 0 || missing.Count != 0)
    Environment.ExitCode = 1;

static string? GetMemberName(MemberDeclarationSyntax member) => member switch
{
    PropertyDeclarationSyntax property => property.Identifier.ValueText,
    MethodDeclarationSyntax method => method.Identifier.ValueText,
    _ => null
};
