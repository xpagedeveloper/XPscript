using System.Reflection;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using XPScript.Compiler;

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
    Path.Combine(repoRoot, "samples", "notes-note-collection-surface.xps"),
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
    ,Path.Combine(repoRoot, "samples", "notes-session-password-local-open-runtime-test.xps")
    ,Path.Combine(repoRoot, "samples", "notes-ping-server-runtime-test.xps")
    ,Path.Combine(repoRoot, "tests", "ast-compile-probe", "notes-session-identity.xps")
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
if (source.Contains("XPScriptNotesAgentResult", StringComparison.Ordinal) ||
    source.Contains("public XPScriptNotesAgentResult? RunAgent(object?", StringComparison.Ordinal))
    throw new InvalidOperationException("Removed NotesDatabase.RunAgent and NotesAgentResult must not be present in the generated Notes runtime.");
Console.WriteLine("Removed NotesDatabase.RunAgent and NotesAgentResult are absent from generated runtime: OK");
if (!source.Contains("Environment.GetEnvironmentVariable(\"KeyFileName\")", StringComparison.Ordinal) ||
    !source.Contains("GetEnvironmentString(\"Directory\")", StringComparison.Ordinal) ||
    !source.Contains("Path.Combine(dataDirectory, idFile)", StringComparison.Ordinal))
    throw new InvalidOperationException("NotesSession password authentication must resolve relative ID filenames against the Notes data directory.");
Console.WriteLine("NotesSession password ID path resolution: OK");
if (!source.Contains("TryResolve<NSPingServerDelegate>(\"NSPingServer\"", StringComparison.Ordinal) ||
    !source.Contains("ToServerNameLmbcs(serverName)", StringComparison.Ordinal) ||
    !source.Contains("ping(serverText.Pointer, 0, 0)", StringComparison.Ordinal) ||
    !source.Contains("value.Any(character => character <= 0x1f || character >= 0x80)", StringComparison.Ordinal) ||
    !source.Contains("Encoding.UTF8.GetBytes(value)", StringComparison.Ordinal) ||
    !source.Contains("ServerUnavailableStatus = 0x09de", StringComparison.Ordinal) ||
    !source.Contains("ServerRestrictedStatus = 0x09fc", StringComparison.Ordinal) ||
    !source.Contains("error == ServerUnavailableStatus || error == ServerRestrictedStatus", StringComparison.Ordinal))
    throw new InvalidOperationException("NotesSession.PingServer must pass the original server name as null-terminated LMBCS, pass null for unused optional outputs, and treat busy/restricted statuses as reachable.");
Console.WriteLine("NotesSession PingServer C API binding and reachable status handling: OK");
if (!source.Contains("public long Size { get { EnsureAlive(); RequireOpenNoteHandle(); return Session.Api.GetDocumentSize(_handle); } }", StringComparison.Ordinal) ||
    !source.Contains("public long SizeBytes { get { EnsureAlive(); RequireOpenNoteHandle(); return Session.Api.GetDocumentSize(_handle); } }", StringComparison.Ordinal) ||
    !source.Contains("public long Size { get { EnsureAlive(); return IsOpen ? Session.Api.GetDatabaseSpaceUsage(_handle).Size : 0L; } }", StringComparison.Ordinal) ||
    !source.Contains("public long SizeBytes { get { EnsureAlive(); return IsOpen ? Session.Api.GetDatabaseSpaceUsage(_handle).Size : 0L; } }", StringComparison.Ordinal))
    throw new InvalidOperationException("NotesDocument.Size and NotesDatabase.Size must retain their C API storage-byte behavior alongside explicit SizeBytes properties.");
Console.WriteLine("Notes document/database Size and SizeBytes storage-byte compatibility: OK");

var notesPreprocessor = compiler.GetType("XPScript.Compiler.NotesRuntimePreprocessor", throwOnError: true)!;
var transformNotes = notesPreprocessor.GetMethod("Transform")!;
const string notesNamesInTextOnly = "Sub Main()\r\n    Print \"NotesDocument NotesSession\"\r\n    ' NotesMail NotesDatabase\r\nEnd Sub\r\n";
var notesTextOnlyResult = (string)transformNotes.Invoke(
    Activator.CreateInstance(notesPreprocessor, nonPublic: true), [notesNamesInTextOnly])!;
if (notesTextOnlyResult != notesNamesInTextOnly)
    throw new InvalidOperationException("Notes names in strings/comments changed source without an executable Notes identifier.");
Console.WriteLine("Notes text-only source preservation: OK");

const string removedNotesAgentResult = "Sub Main()\r\n    Dim result As NotesAgentResult\r\nEnd Sub\r\n";
var removedNotesAgentResultOutput = (string)transformNotes.Invoke(
    Activator.CreateInstance(notesPreprocessor, nonPublic: true), [removedNotesAgentResult])!;
if (removedNotesAgentResultOutput != removedNotesAgentResult)
    throw new InvalidOperationException("Removed NotesAgentResult must not activate Notes compatibility rewriting.");
Console.WriteLine("Removed NotesAgentResult is not treated as a Notes runtime type: OK");

var astNotesSurfaceSupport = compiler.GetType("XPScript.Compiler.AstNotesRuntimeSurfaceSupport", throwOnError: true)!;
var astNotesRuntimeClasses = astNotesSurfaceSupport.GetField("RuntimeClasses", BindingFlags.Static | BindingFlags.NonPublic)?.GetValue(null) as Array
    ?? throw new InvalidOperationException("AST Notes runtime surfaces were not parsed.");
var astNotesRuntimeTypeNames = astNotesRuntimeClasses.Cast<object>()
    .Select(runtimeClass => runtimeClass.GetType().GetProperty("Identifier")?.GetValue(runtimeClass))
    .Select(identifier => identifier?.GetType().GetProperty("ValueText")?.GetValue(identifier)?.ToString())
    .Where(name => name is not null)
    .ToHashSet(StringComparer.OrdinalIgnoreCase);
foreach (var runtimeType in new[] { "XPScriptNotesSession", "XPScriptNotesDatabase", "XPScriptNotesDocument", "XPScriptNotesView", "XPScriptNotesName", "XPScriptNotesStream", "XPScriptNotesMail", "XPScriptNotesRichTextTab", "XPScriptNotesRichTextDocLink", "XPScriptNotesEmbeddedObject", "XPScriptNotesRichTextSection", "XPScriptNotesRichTextTable", "XPScriptNotesRichTextNavigator", "XPScriptNotesRichTextRange", "XPScriptNotesRichTextParagraphStyle" })
    if (!astNotesRuntimeTypeNames.Contains(runtimeType))
        throw new InvalidOperationException($"AST Notes runtime surface is missing {runtimeType}.");
Console.WriteLine("AST NotesSession, NotesDatabase, NotesDocument, NotesView, NotesName, NotesStream, NotesMail, NotesRichTextTab, NotesRichTextDocLink, NotesEmbeddedObject, NotesRichTextSection, NotesRichTextTable, NotesRichTextNavigator, NotesRichTextRange and NotesRichTextParagraphStyle runtime surfaces: OK");

const string typedNotesMail = "Sub Main()\nDim session As NotesSession\nDim mail As NotesMail\nSet mail = session.CreateMail()\nmail.Subject = \"AST compile only\"\nPrint mail.Subject\nSet mail = Nothing\nCall mail.Recycle()\nEnd Sub";
var typedNotesMailPath = Path.Combine(Path.GetTempPath(), "xpscript-notes-typed-mail.xps");
await File.WriteAllTextAsync(typedNotesMailPath, typedNotesMail);
var typedNotesMailSource = await AstCompiler.GenerateSourceAsync(
    typedNotesMailPath,
    Path.Combine(Path.GetTempPath(), "xpscript-notes-typed-mail-source"),
    "linux-x64");
if (!typedNotesMailSource.Contains("XPScriptNotesMail mail", StringComparison.Ordinal) ||
    !typedNotesMailSource.Contains("session.CreateMail()", StringComparison.Ordinal) ||
    !typedNotesMailSource.Contains("mail.Subject =", StringComparison.Ordinal) ||
    !typedNotesMailSource.Contains("XPScriptNotes.RecycleValue(mail)", StringComparison.Ordinal))
    throw new InvalidOperationException("NotesMail locals must retain typed storage and bind factory, property and lifecycle members. Generated references: " +
        string.Join(" | ", typedNotesMailSource.Split('\n').Where(line => line.Contains("mail", StringComparison.OrdinalIgnoreCase) || line.Contains("CreateMail", StringComparison.Ordinal))));
Console.WriteLine("Typed NotesMail factory, property and lifecycle binding: OK");

const string typedNotesAgent = "Sub Main()\nDim db As NotesDatabase\nDim agent As NotesAgent\nDim doc As NotesDocument\nDim status As Integer\nSet agent = db.GetAgent(\"CompileProbeAgent\")\nstatus = agent.Run()\nstatus = agent.Run(\"00000001\")\nstatus = agent.RunOnServer()\nstatus = agent.RunOnServer(\"00000001\")\nstatus = agent.RunWithDocumentContext(doc)\nPrint agent.ReturnMessage\nCall agent.Recycle()\nEnd Sub";
var typedNotesAgentPath = Path.Combine(Path.GetTempPath(), "xpscript-notes-typed-agent.xps");
await File.WriteAllTextAsync(typedNotesAgentPath, typedNotesAgent);
var typedNotesAgentSource = await AstCompiler.GenerateSourceAsync(
    typedNotesAgentPath,
    Path.Combine(Path.GetTempPath(), "xpscript-notes-typed-agent-source"),
    "linux-x64");
if (!typedNotesAgentSource.Contains("agent.Run()", StringComparison.Ordinal) ||
    !typedNotesAgentSource.Contains("agent.Run(\"00000001\")", StringComparison.Ordinal) ||
    !typedNotesAgentSource.Contains("agent.RunOnServer()", StringComparison.Ordinal) ||
    !typedNotesAgentSource.Contains("agent.RunOnServer(\"00000001\")", StringComparison.Ordinal) ||
    !typedNotesAgentSource.Contains("agent.RunWithDocumentContext(", StringComparison.Ordinal) ||
    !typedNotesAgentSource.Contains("agent.ReturnMessage", StringComparison.Ordinal) ||
    !typedNotesAgentSource.Contains("XPScriptNotes.RecycleValue(agent)", StringComparison.Ordinal))
    throw new InvalidOperationException("NotesAgent locals must bind Run, both RunOnServer overloads, document context, ReturnMessage and lifecycle members.");
Console.WriteLine("Typed NotesAgent Run, RunOnServer and document-context binding: OK");
var notesAgentOnServerSource = File.ReadAllText(Path.Combine(repoRoot, "src", "XPScript.Compiler", "NotesAgentPostProcessor.cs"));
if (!notesAgentOnServerSource.Contains("ClientRunServerAgentDelegate", StringComparison.Ordinal) ||
    !notesAgentOnServerSource.Contains("internal int RunAgentOnServer(nint db, uint agentNoteId, uint parameterNoteId)", StringComparison.Ordinal) ||
    !notesAgentOnServerSource.Contains("parameterNoteId, 0, 1)", StringComparison.Ordinal) ||
    !notesAgentOnServerSource.Contains("Session.Api.RunAgentOnServer(_database.Handle, _noteId, noteId)", StringComparison.Ordinal) ||
    !notesAgentOnServerSource.Contains("RunAgent(_database.Handle, _name, 0, noteId)", StringComparison.Ordinal))
    throw new InvalidOperationException("NotesAgent.RunOnServer must dispatch remote database calls through ClientRunServerAgent.");
Console.WriteLine("NotesAgent remote RunOnServer uses ClientRunServerAgent: OK");
if (!notesAgentOnServerSource.Contains("return Run(\"\");", StringComparison.Ordinal) ||
    !notesAgentOnServerSource.Contains("return RunOnServer(\"\");", StringComparison.Ordinal) ||
    !notesAgentOnServerSource.Contains("if (text.Length == 0) return 0;", StringComparison.Ordinal))
    throw new InvalidOperationException("NotesAgent no-argument Run and RunOnServer must forward an empty string that maps to the native empty Note ID.");
Console.WriteLine("NotesAgent omitted and empty-string parameter handling: OK");

const string typedNotesRichTextTab = "Sub Main()\nDim style As NotesRichTextParagraphStyle\nDim tab As NotesRichTextTab\nSet tab = style.SetTab(1440, 0)\nPrint tab.Position\nPrint tab.Type\nCall tab.Recycle()\nEnd Sub";
var typedNotesRichTextTabPath = Path.Combine(Path.GetTempPath(), "xpscript-notes-typed-richtext-tab.xps");
await File.WriteAllTextAsync(typedNotesRichTextTabPath, typedNotesRichTextTab);
var typedNotesRichTextTabSource = await AstCompiler.GenerateSourceAsync(
    typedNotesRichTextTabPath,
    Path.Combine(Path.GetTempPath(), "xpscript-notes-typed-richtext-tab-source"),
    "linux-x64");
if (!typedNotesRichTextTabSource.Contains("XPScriptNotesRichTextTab tab", StringComparison.Ordinal) ||
    !typedNotesRichTextTabSource.Contains("SetTab(", StringComparison.Ordinal) ||
    !typedNotesRichTextTabSource.Contains("tab.Position", StringComparison.Ordinal) ||
    !typedNotesRichTextTabSource.Contains("tab.Type", StringComparison.Ordinal) ||
    !typedNotesRichTextTabSource.Contains("XPScriptNotes.RecycleValue(tab)", StringComparison.Ordinal))
    throw new InvalidOperationException("NotesRichTextTab locals must retain typed storage and bind SetTab results, numeric properties and lifecycle members. Generated references: " +
        string.Join(" | ", typedNotesRichTextTabSource.Split('\n').Where(line => line.Contains("tab", StringComparison.OrdinalIgnoreCase) || line.Contains("SetTab", StringComparison.Ordinal))));
Console.WriteLine("Typed NotesRichTextTab SetTab, numeric properties and lifecycle binding: OK");

const string typedNotesRichTextDocLink = "Sub Main()\nDim link As NotesRichTextDocLink\nPrint link.DbReplicaID\nPrint link.ViewUNID\nPrint link.DocUNID\nPrint link.DisplayComment\nPrint link.ServerHint\nPrint link.HotSpotText\nCall link.Recycle()\nEnd Sub";
var typedNotesRichTextDocLinkPath = Path.Combine(Path.GetTempPath(), "xpscript-notes-typed-richtext-doclink.xps");
await File.WriteAllTextAsync(typedNotesRichTextDocLinkPath, typedNotesRichTextDocLink);
var typedNotesRichTextDocLinkSource = await AstCompiler.GenerateSourceAsync(
    typedNotesRichTextDocLinkPath,
    Path.Combine(Path.GetTempPath(), "xpscript-notes-typed-richtext-doclink-source"),
    "linux-x64");
if (!typedNotesRichTextDocLinkSource.Contains("XPScriptNotesRichTextDocLink link", StringComparison.Ordinal) ||
    !typedNotesRichTextDocLinkSource.Contains("link.DocUNID", StringComparison.Ordinal) ||
    !typedNotesRichTextDocLinkSource.Contains("link.HotSpotText", StringComparison.Ordinal) ||
    !typedNotesRichTextDocLinkSource.Contains("XPScriptNotes.RecycleValue(link)", StringComparison.Ordinal))
    throw new InvalidOperationException("NotesRichTextDocLink locals must retain typed storage and bind metadata properties and lifecycle members.");
Console.WriteLine("Typed NotesRichTextDocLink metadata and lifecycle binding: OK");

const string typedNotesEmbeddedObject = "Sub Main()\nDim richText As NotesRichTextItem\nDim embedded As NotesEmbeddedObject\nSet embedded = richText.GetEmbeddedObject(\"sample.bin\")\nPrint embedded.FileEncoding\nPrint embedded.FileSize\nPrint embedded.Name\nPrint embedded.Source\nPrint embedded.Type\nCall embedded.ExtractFile(\"sample.bin\")\nCall embedded.Recycle()\nEnd Sub";
var typedNotesEmbeddedObjectPath = Path.Combine(Path.GetTempPath(), "xpscript-notes-typed-embedded-object.xps");
await File.WriteAllTextAsync(typedNotesEmbeddedObjectPath, typedNotesEmbeddedObject);
var typedNotesEmbeddedObjectSource = await AstCompiler.GenerateSourceAsync(
    typedNotesEmbeddedObjectPath,
    Path.Combine(Path.GetTempPath(), "xpscript-notes-typed-embedded-object-source"),
    "linux-x64");
if (!typedNotesEmbeddedObjectSource.Contains("XPScriptNotesEmbeddedObject embedded", StringComparison.Ordinal) ||
    !typedNotesEmbeddedObjectSource.Contains("richText.GetEmbeddedObject(", StringComparison.Ordinal) ||
    !typedNotesEmbeddedObjectSource.Contains("embedded.FileSize", StringComparison.Ordinal) ||
    !typedNotesEmbeddedObjectSource.Contains("embedded.ExtractFile(", StringComparison.Ordinal) ||
    !typedNotesEmbeddedObjectSource.Contains("XPScriptNotes.RecycleValue(embedded)", StringComparison.Ordinal))
    throw new InvalidOperationException("NotesEmbeddedObject locals must retain typed storage and bind rich-text factory, metadata, extraction and lifecycle members.");
Console.WriteLine("Typed NotesEmbeddedObject factory, metadata and lifecycle binding: OK");

const string typedNotesRichTextSection = "Sub Main()\nDim section As NotesRichTextSection\nDim color As NotesColorObject\nDim style As NotesRichTextStyle\nPrint section.Title\nPrint section.IsExpanded\nSet color = section.BarColor\nPrint color.NotesColor\nSet style = section.TitleStyle\nPrint style.FontSize\nstyle.NotesColor = 0\nCall section.Recycle()\nEnd Sub";
var typedNotesRichTextSectionPath = Path.Combine(Path.GetTempPath(), "xpscript-notes-typed-richtext-section.xps");
await File.WriteAllTextAsync(typedNotesRichTextSectionPath, typedNotesRichTextSection);
var typedNotesRichTextSectionSource = await AstCompiler.GenerateSourceAsync(
    typedNotesRichTextSectionPath,
    Path.Combine(Path.GetTempPath(), "xpscript-notes-typed-richtext-section-source"),
    "linux-x64",
    allowDynamicMembers: false);
if (!typedNotesRichTextSectionSource.Contains("XPScriptNotesRichTextSection section", StringComparison.Ordinal) ||
    !typedNotesRichTextSectionSource.Contains("section.Title", StringComparison.Ordinal) ||
    !typedNotesRichTextSectionSource.Contains("section.IsExpanded", StringComparison.Ordinal) ||
    !typedNotesRichTextSectionSource.Contains("color.NotesColor", StringComparison.Ordinal) ||
    !typedNotesRichTextSectionSource.Contains("style.FontSize", StringComparison.Ordinal) ||
    !typedNotesRichTextSectionSource.Contains("XPScriptNotes.RecycleValue(section)", StringComparison.Ordinal))
    throw new InvalidOperationException("NotesRichTextSection locals must retain typed storage and bind metadata properties and lifecycle members.");
Console.WriteLine("Typed NotesRichTextSection metadata and lifecycle binding: OK");

const string typedNotesRichTextTable = "Sub Main()\nDim table As NotesRichTextTable\nPrint table.RowCount\nPrint table.ColumnCount\nPrint table.RightToLeft\nPrint table.Style\nCall table.Recycle()\nEnd Sub";
var typedNotesRichTextTablePath = Path.Combine(Path.GetTempPath(), "xpscript-notes-typed-richtext-table.xps");
await File.WriteAllTextAsync(typedNotesRichTextTablePath, typedNotesRichTextTable);
var typedNotesRichTextTableSource = await AstCompiler.GenerateSourceAsync(
    typedNotesRichTextTablePath,
    Path.Combine(Path.GetTempPath(), "xpscript-notes-typed-richtext-table-source"),
    "linux-x64",
    allowDynamicMembers: false);
if (!typedNotesRichTextTableSource.Contains("XPScriptNotesRichTextTable table", StringComparison.Ordinal) ||
    !typedNotesRichTextTableSource.Contains("table.RowCount", StringComparison.Ordinal) ||
    !typedNotesRichTextTableSource.Contains("table.ColumnCount", StringComparison.Ordinal) ||
    !typedNotesRichTextTableSource.Contains("table.RightToLeft", StringComparison.Ordinal) ||
    !typedNotesRichTextTableSource.Contains("table.Style", StringComparison.Ordinal) ||
    !typedNotesRichTextTableSource.Contains("XPScriptNotes.RecycleValue(table)", StringComparison.Ordinal))
    throw new InvalidOperationException("NotesRichTextTable locals must retain typed storage and bind metadata and lifecycle members.");
Console.WriteLine("Typed NotesRichTextTable metadata and lifecycle binding: OK");

const string typedNotesRichTextNavigator = "Sub Main()\nDim navigator As NotesRichTextNavigator\nDim clone As NotesRichTextNavigator\nPrint navigator.RTELEM_TYPE_SECTION\nPrint navigator.FindFirstElement(6)\nPrint navigator.FindFirstString(\"section\")\nCall navigator.SetCharOffset(0)\nSet clone = navigator.Clone()\nCall clone.Recycle()\nCall navigator.Recycle()\nEnd Sub";
var typedNotesRichTextNavigatorPath = Path.Combine(Path.GetTempPath(), "xpscript-notes-typed-richtext-navigator.xps");
await File.WriteAllTextAsync(typedNotesRichTextNavigatorPath, typedNotesRichTextNavigator);
var typedNotesRichTextNavigatorSource = await AstCompiler.GenerateSourceAsync(
    typedNotesRichTextNavigatorPath,
    Path.Combine(Path.GetTempPath(), "xpscript-notes-typed-richtext-navigator-source"),
    "linux-x64",
    allowDynamicMembers: false);
if (!typedNotesRichTextNavigatorSource.Contains("XPScriptNotesRichTextNavigator navigator", StringComparison.Ordinal) ||
    !typedNotesRichTextNavigatorSource.Contains("navigator.RTELEM_TYPE_SECTION", StringComparison.Ordinal) ||
    !typedNotesRichTextNavigatorSource.Contains("navigator.FindFirstElement", StringComparison.Ordinal) ||
    !typedNotesRichTextNavigatorSource.Contains("navigator.FindFirstString", StringComparison.Ordinal) ||
    !typedNotesRichTextNavigatorSource.Contains("navigator.SetCharOffset", StringComparison.Ordinal) ||
    !typedNotesRichTextNavigatorSource.Contains("navigator.Clone()", StringComparison.Ordinal) ||
    !typedNotesRichTextNavigatorSource.Contains("XPScriptNotes.RecycleValue(clone)", StringComparison.Ordinal) ||
    !typedNotesRichTextNavigatorSource.Contains("XPScriptNotes.RecycleValue(navigator)", StringComparison.Ordinal))
    throw new InvalidOperationException("NotesRichTextNavigator locals must bind search, constants, cloning and lifecycle without dynamic fallback.");
Console.WriteLine("Typed NotesRichTextNavigator search, constants, clone and lifecycle binding: OK");

const string typedNotesRichTextRange = "Sub Main()\nDim richText As NotesRichTextItem\nDim navigator As NotesRichTextNavigator\nDim textRange As NotesRichTextRange\nDim rangeNavigator As NotesRichTextNavigator\nDim rangeStyle As NotesRichTextStyle\nDim rangeClone As NotesRichTextRange\nSet textRange = richText.CreateRange()\nCall textRange.SetBegin(navigator)\nCall textRange.SetEnd(navigator)\nPrint textRange.Type\nPrint textRange.TextRun\nPrint textRange.TextParagraph\nSet rangeNavigator = textRange.Navigator\nSet rangeStyle = textRange.Style\nPrint rangeStyle.FontSize\nSet rangeClone = textRange.Clone()\nCall rangeClone.Reset()\nCall rangeClone.Recycle()\nCall rangeStyle.Recycle()\nCall rangeNavigator.Recycle()\nCall textRange.Recycle()\nEnd Sub";
var typedNotesRichTextRangePath = Path.Combine(Path.GetTempPath(), "xpscript-notes-typed-richtext-range.xps");
await File.WriteAllTextAsync(typedNotesRichTextRangePath, typedNotesRichTextRange);
var typedNotesRichTextRangeSource = await AstCompiler.GenerateSourceAsync(
    typedNotesRichTextRangePath,
    Path.Combine(Path.GetTempPath(), "xpscript-notes-typed-richtext-range-source"),
    "linux-x64",
    allowDynamicMembers: false);
if (!typedNotesRichTextRangeSource.Contains("XPScriptNotesRichTextRange textRange", StringComparison.Ordinal) ||
    !typedNotesRichTextRangeSource.Contains("richText.CreateRange()", StringComparison.Ordinal) ||
    !typedNotesRichTextRangeSource.Contains("textRange.SetBegin", StringComparison.Ordinal) ||
    !typedNotesRichTextRangeSource.Contains("textRange.SetEnd", StringComparison.Ordinal) ||
    !typedNotesRichTextRangeSource.Contains("textRange.TextRun", StringComparison.Ordinal) ||
    !typedNotesRichTextRangeSource.Contains("textRange.TextParagraph", StringComparison.Ordinal) ||
    !typedNotesRichTextRangeSource.Contains("textRange.Navigator", StringComparison.Ordinal) ||
    !typedNotesRichTextRangeSource.Contains("textRange.Style", StringComparison.Ordinal) ||
    !typedNotesRichTextRangeSource.Contains("textRange.Clone()", StringComparison.Ordinal) ||
    !typedNotesRichTextRangeSource.Contains("XPScriptNotes.RecycleValue(textRange)", StringComparison.Ordinal))
    throw new InvalidOperationException("NotesRichTextRange locals must bind typed creation, boundaries, text/style access, clone and lifecycle without dynamic fallback.");
Console.WriteLine("Typed NotesRichTextRange factory, boundaries, text/style, clone and lifecycle binding: OK");

const string typedNotesRichTextParagraphStyle = "Sub Main()\nDim session As NotesSession\nDim paragraphStyle As NotesRichTextParagraphStyle\nDim tab As NotesRichTextTab\nSet paragraphStyle = session.CreateRichTextParagraphStyle()\nparagraphStyle.Alignment = 1\nparagraphStyle.LeftMargin = 1440\nparagraphStyle.RightMargin = 1440\nparagraphStyle.FirstLineLeftMargin = 0\nparagraphStyle.Pagination = 1\nSet tab = paragraphStyle.SetTab(1440, 0)\nPrint tab.Position\nCall paragraphStyle.ClearAllTabs()\nCall tab.Recycle()\nCall paragraphStyle.Recycle()\nEnd Sub";
var typedNotesRichTextParagraphStylePath = Path.Combine(Path.GetTempPath(), "xpscript-notes-typed-richtext-paragraph-style.xps");
await File.WriteAllTextAsync(typedNotesRichTextParagraphStylePath, typedNotesRichTextParagraphStyle);
var typedNotesRichTextParagraphStyleSource = await AstCompiler.GenerateSourceAsync(
    typedNotesRichTextParagraphStylePath,
    Path.Combine(Path.GetTempPath(), "xpscript-notes-typed-richtext-paragraph-style-source"),
    "linux-x64",
    allowDynamicMembers: false);
if (!typedNotesRichTextParagraphStyleSource.Contains("XPScriptNotesRichTextParagraphStyle paragraphStyle", StringComparison.Ordinal) ||
    !typedNotesRichTextParagraphStyleSource.Contains("session.CreateRichTextParagraphStyle()", StringComparison.Ordinal) ||
    !typedNotesRichTextParagraphStyleSource.Contains("paragraphStyle.Alignment = Convert.ToInt32(1L)", StringComparison.Ordinal) ||
    !typedNotesRichTextParagraphStyleSource.Contains("paragraphStyle.SetTab", StringComparison.Ordinal) ||
    !typedNotesRichTextParagraphStyleSource.Contains("paragraphStyle.ClearAllTabs", StringComparison.Ordinal) ||
    !typedNotesRichTextParagraphStyleSource.Contains("XPScriptNotes.RecycleValue(paragraphStyle)", StringComparison.Ordinal))
    throw new InvalidOperationException("NotesRichTextParagraphStyle locals must bind typed creation, numeric properties, tab methods and lifecycle without dynamic fallback.");
Console.WriteLine("Typed NotesRichTextParagraphStyle factory, numeric properties, tabs and lifecycle binding: OK");

const string typedNotesStream = "Sub Main()\nDim stream As NotesStream\nstream.Position = 0\nCall stream.ReadText()\nSet stream = Nothing\nCall stream.Recycle()\nEnd Sub";
var typedNotesStreamPath = Path.Combine(Path.GetTempPath(), "xpscript-notes-typed-stream.xps");
await File.WriteAllTextAsync(typedNotesStreamPath, typedNotesStream);
var typedNotesStreamSource = await AstCompiler.GenerateSourceAsync(
    typedNotesStreamPath,
    Path.Combine(Path.GetTempPath(), "xpscript-notes-typed-stream-source"),
    "linux-x64");
if (!typedNotesStreamSource.Contains("XPScriptNotesStream stream", StringComparison.Ordinal) ||
    !typedNotesStreamSource.Contains("stream.Position = Convert.ToInt32(0L)", StringComparison.Ordinal) ||
    !typedNotesStreamSource.Contains("stream.ReadText()", StringComparison.Ordinal) ||
    !typedNotesStreamSource.Contains("RecycleForReplacement(stream", StringComparison.Ordinal) ||
    !typedNotesStreamSource.Contains("IsNothing(", StringComparison.Ordinal) ||
    !typedNotesStreamSource.Contains("RecycleValue(stream)", StringComparison.Ordinal))
    throw new InvalidOperationException("NotesStream locals must bind typed storage, Int32 properties, ReadText, Set-to-Nothing replacement and Recycle lifecycle semantics.");
Console.WriteLine("Typed NotesStream storage, Int32 property assignment, ReadText and lifecycle binding: OK");

var richTextRuntimeClass = astNotesRuntimeClasses.Cast<object>()
    .Single(runtimeClass =>
    {
        var identifier = runtimeClass.GetType().GetProperty("Identifier")?.GetValue(runtimeClass);
        return identifier?.GetType().GetProperty("ValueText")?.GetValue(identifier)?.ToString() == "XPScriptNotesRichTextItem";
    });
var richTextProperties = richTextRuntimeClass.GetType().GetProperty("Members")?.GetValue(richTextRuntimeClass) as System.Collections.IEnumerable;
if (richTextProperties?.Cast<object>().Any(member =>
        member.GetType().GetProperty("Identifier")?.GetValue(member)?.ToString() == "DateTimeValue") == true)
    throw new InvalidOperationException("DateTimeValue must be exposed on NotesItem, not NotesRichTextItem.");
Console.WriteLine("DateTimeValue NotesItem ownership: OK");

const string input = "Dim view As NotesView\nDim doc As NotesDocument\nSet doc = view.GetDocumentByKey(\"key\", True)\nIf doc Is Nothing Then Print \"nothing\"";
var transformed = (string)transformNotes.Invoke(Activator.CreateInstance(notesPreprocessor, nonPublic: true), [input])!;
if (transformed.Contains("GetFirstDocumentByKey", StringComparison.Ordinal) ||
    !transformed.Contains("Set doc = view.GetDocumentByKey(\"key\", True)", StringComparison.Ordinal) ||
    !transformed.Contains("doc Is Nothing", StringComparison.Ordinal))
    throw new InvalidOperationException("Typed Notes module fields must retain lookup, assignment and Nothing syntax for AST binding.");
Console.WriteLine("Typed Notes module-field lookup syntax: OK");

const string notesNothingSet = "Sub Main()\nDim doc As NotesDocument\nSet doc = Nothing\nEnd Sub";
var notesNothingSetAfterPreprocessing = (string)transformNotes.Invoke(
    Activator.CreateInstance(notesPreprocessor, nonPublic: true), [notesNothingSet])!;
if (!notesNothingSetAfterPreprocessing.Contains("Dim doc As NotesDocument", StringComparison.OrdinalIgnoreCase) ||
    !notesNothingSetAfterPreprocessing.Contains("Set doc = Nothing", StringComparison.OrdinalIgnoreCase) ||
    notesNothingSetAfterPreprocessing.Contains("XPScriptNotes.NothingValue", StringComparison.Ordinal))
    throw new InvalidOperationException("Typed Notes Set Nothing must remain syntax for AST binding.");
Console.WriteLine("Typed Notes Set Nothing preservation: OK");

const string typedNotesLocalNothing = "Sub Main()\nDim document As NotesDocument = Nothing\nPrint document.UniversalID\nEnd Sub";
var typedNotesLocalNothingAfterPreprocessing = (string)transformNotes.Invoke(
    Activator.CreateInstance(notesPreprocessor, nonPublic: true), [typedNotesLocalNothing])!;
if (!typedNotesLocalNothingAfterPreprocessing.Contains("Dim document As NotesDocument = Nothing", StringComparison.OrdinalIgnoreCase) ||
    !typedNotesLocalNothingAfterPreprocessing.Contains("Print document.UniversalID", StringComparison.Ordinal) ||
    typedNotesLocalNothingAfterPreprocessing.Contains("Dim document As Variant", StringComparison.OrdinalIgnoreCase))
    throw new InvalidOperationException("Nothing-initialized typed Notes locals must remain AST syntax.");
Console.WriteLine("Nothing-initialized typed Notes local preservation: OK");
var typedNotesLocalNothingPath = Path.Combine(Path.GetTempPath(), "xpscript-notes-typed-local-nothing.xps");
await File.WriteAllTextAsync(typedNotesLocalNothingPath, typedNotesLocalNothing);
var typedNotesLocalNothingSource = await AstCompiler.GenerateSourceAsync(
    typedNotesLocalNothingPath,
    Path.Combine(Path.GetTempPath(), "xpscript-notes-typed-local-nothing-source"),
    "linux-x64");
if (!typedNotesLocalNothingSource.Contains("XPScriptNotesDocument document", StringComparison.Ordinal) ||
    !typedNotesLocalNothingSource.Contains("UniversalID", StringComparison.Ordinal) ||
    !typedNotesLocalNothingSource.Contains("document is null", StringComparison.Ordinal))
    throw new InvalidOperationException("Nothing-initialized Notes locals must lower with their runtime type and AST member access.");
Console.WriteLine("Nothing-initialized typed Notes local AST generation: OK");

const string typedRichTextSet = "Sub Main()\nDim item As NotesRichTextItem\nSet item = Nothing\nEnd Sub";
var typedRichTextSetAfterPreprocessing = (string)transformNotes.Invoke(
    Activator.CreateInstance(notesPreprocessor, nonPublic: true), [typedRichTextSet])!;
if (!typedRichTextSetAfterPreprocessing.Contains("Dim item As NotesRichTextItem", StringComparison.OrdinalIgnoreCase) ||
    !typedRichTextSetAfterPreprocessing.Contains("Set item = Nothing", StringComparison.OrdinalIgnoreCase) ||
    typedRichTextSetAfterPreprocessing.Contains("Dim item As Variant", StringComparison.OrdinalIgnoreCase))
    throw new InvalidOperationException("NotesRichTextItem Set assignments must remain typed AST syntax.");
Console.WriteLine("Typed NotesRichTextItem Set preservation: OK");
var typedRichTextLocalPath = Path.Combine(Path.GetTempPath(), "xpscript-notes-typed-richtext-local.xps");
await File.WriteAllTextAsync(typedRichTextLocalPath, typedRichTextSet);
var typedRichTextLocalSource = await AstCompiler.GenerateSourceAsync(
    typedRichTextLocalPath,
    Path.Combine(Path.GetTempPath(), "xpscript-notes-typed-richtext-local-source"),
    "linux-x64");
if (!typedRichTextLocalSource.Contains("XPScriptNotesRichTextItem item", StringComparison.Ordinal) ||
    !typedRichTextLocalSource.Contains("RecycleForReplacement(item", StringComparison.Ordinal))
    throw new InvalidOperationException("Typed NotesRichTextItem locals must retain runtime storage and replacement cleanup in AST emission.");
Console.WriteLine("Typed NotesRichTextItem storage and replacement cleanup: OK");

const string typedViewNavigation = "Sub Main()\nDim navigator As NotesViewNavigator\nDim entry As NotesViewEntry\nDim entries As NotesViewEntryCollection\nPrint navigator.Count\nPrint entry.NoteID\nPrint entries.Count\nEnd Sub";
var typedViewNavigationPath = Path.Combine(Path.GetTempPath(), "xpscript-notes-typed-view-navigation.xps");
await File.WriteAllTextAsync(typedViewNavigationPath, typedViewNavigation);
var typedViewNavigationSource = await AstCompiler.GenerateSourceAsync(
    typedViewNavigationPath,
    Path.Combine(Path.GetTempPath(), "xpscript-notes-typed-view-navigation-source"),
    "linux-x64");
foreach (var runtimeType in new[] { "XPScriptNotesViewNavigator", "XPScriptNotesViewEntry", "XPScriptNotesViewEntryCollection" })
{
    if (!typedViewNavigationSource.Contains(runtimeType, StringComparison.Ordinal))
        throw new InvalidOperationException($"Typed Notes view navigation local '{runtimeType}' must retain generated runtime storage in AST emission.");
}
Console.WriteLine("Typed Notes view navigator, entry and entry-collection storage: OK");

const string typedDxl = "Sub Main()\nDim importer As NotesDXLImporter\nDim exporter As NotesDXLExporter\nPrint importer.Log\nPrint exporter.Log\nEnd Sub";
var typedDxlPath = Path.Combine(Path.GetTempPath(), "xpscript-notes-typed-dxl.xps");
await File.WriteAllTextAsync(typedDxlPath, typedDxl);
var typedDxlSource = await AstCompiler.GenerateSourceAsync(
    typedDxlPath,
    Path.Combine(Path.GetTempPath(), "xpscript-notes-typed-dxl-source"),
    "linux-x64");
foreach (var runtimeType in new[] { "XPScriptNotesDXLImporter", "XPScriptNotesDXLExporter" })
{
    if (!typedDxlSource.Contains(runtimeType, StringComparison.Ordinal))
        throw new InvalidOperationException($"Typed DXL Notes local '{runtimeType}' must retain generated runtime storage in AST emission.");
}
Console.WriteLine("Typed Notes DXL importer and exporter storage: OK");

const string typedNoteCollection = "Sub Main()\nDim notes As NotesNoteCollection\nPrint notes.Count\nPrint notes.GetFirstNoteID()\nEnd Sub";
var typedNoteCollectionPath = Path.Combine(Path.GetTempPath(), "xpscript-notes-typed-note-collection.xps");
await File.WriteAllTextAsync(typedNoteCollectionPath, typedNoteCollection);
var typedNoteCollectionSource = await AstCompiler.GenerateSourceAsync(
    typedNoteCollectionPath,
    Path.Combine(Path.GetTempPath(), "xpscript-notes-typed-note-collection-source"),
    "linux-x64");
if (!typedNoteCollectionSource.Contains("XPScriptNotesNoteCollection", StringComparison.Ordinal))
    throw new InvalidOperationException("Typed NotesNoteCollection locals must retain generated runtime storage in AST emission.");
Console.WriteLine("Typed NotesNoteCollection storage: OK");

const string typedDbDirectory = "Sub Main()\nDim session As NotesSession\nDim directory As NotesDBDirectory\nDim database As NotesDatabase\nSet directory = session.GetDbDirectory(\"\")\nPrint directory.Name\nSet database = directory.GetFirstDatabase(1247)\nSet database = directory.GetNextDatabase()\nCall directory.Recycle()\nEnd Sub";
var typedDbDirectoryPath = Path.Combine(Path.GetTempPath(), "xpscript-notes-typed-dbdirectory.xps");
await File.WriteAllTextAsync(typedDbDirectoryPath, typedDbDirectory);
var typedDbDirectorySource = await AstCompiler.GenerateSourceAsync(
    typedDbDirectoryPath,
    Path.Combine(Path.GetTempPath(), "xpscript-notes-typed-dbdirectory-source"),
    "linux-x64");
if (!typedDbDirectorySource.Contains("XPScriptNotesDbDirectory", StringComparison.Ordinal))
    throw new InvalidOperationException("Typed NotesDBDirectory locals must retain generated runtime storage in AST emission.");
Console.WriteLine("Typed NotesDBDirectory storage: OK");

const string typedViewColumn = "Sub Main()\nDim column As NotesViewColumn\nPrint column.Parent.Name\nPrint column.Title\nPrint column.IsFormula\nCall column.Recycle()\nEnd Sub";
var typedViewColumnPath = Path.Combine(Path.GetTempPath(), "xpscript-notes-typed-view-column.xps");
await File.WriteAllTextAsync(typedViewColumnPath, typedViewColumn);
var typedViewColumnSource = await AstCompiler.GenerateSourceAsync(
    typedViewColumnPath,
    Path.Combine(Path.GetTempPath(), "xpscript-notes-typed-view-column-source"),
    "linux-x64");
if (!typedViewColumnSource.Contains("XPScriptNotesViewColumn", StringComparison.Ordinal))
    throw new InvalidOperationException("Typed NotesViewColumn locals must retain generated runtime storage in AST emission.");
Console.WriteLine("Typed NotesViewColumn storage: OK");

const string typedLocalFactoryInitializer = "Sub Main()\nDim session As NotesSession\nDim noteName As NotesName = session.CreateName(\"CN=AST Local/OU=Factory/O=Example\")\nPrint noteName.Canonical\nEnd Sub";
var typedLocalFactoryInitializerPath = Path.Combine(Path.GetTempPath(), "xpscript-notes-typed-local-factory-initializer.xps");
await File.WriteAllTextAsync(typedLocalFactoryInitializerPath, typedLocalFactoryInitializer);
var typedLocalFactoryInitializerSource = await AstCompiler.GenerateSourceAsync(
    typedLocalFactoryInitializerPath,
    Path.Combine(Path.GetTempPath(), "xpscript-notes-typed-local-factory-initializer-source"),
    "linux-x64");
if (!typedLocalFactoryInitializerSource.Contains("XPScriptNotesName", StringComparison.Ordinal))
    throw new InvalidOperationException("Notes factory-initialized local must retain its generated Notes type in AST emission.");
Console.WriteLine("Typed Notes local factory initializer storage: OK");

const string typedLocalMemberInitializer = "Sub Main()\nDim session As NotesSession\nDim noteName As NotesName = session.UserNameObject\nPrint noteName.Canonical\nEnd Sub";
var typedLocalMemberInitializerPath = Path.Combine(Path.GetTempPath(), "xpscript-notes-typed-local-member-initializer.xps");
await File.WriteAllTextAsync(typedLocalMemberInitializerPath, typedLocalMemberInitializer);
var typedLocalMemberInitializerSource = await AstCompiler.GenerateSourceAsync(
    typedLocalMemberInitializerPath,
    Path.Combine(Path.GetTempPath(), "xpscript-notes-typed-local-member-initializer-source"),
    "linux-x64");
if (!typedLocalMemberInitializerSource.Contains("XPScriptNotesName", StringComparison.Ordinal))
    throw new InvalidOperationException("Notes member-initialized local must retain its generated Notes type in AST emission.");
Console.WriteLine("Typed Notes local member initializer storage: OK");

const string reusedNotesLocalName = "Sub First()\nDim item As NotesItem\nEnd Sub\nSub Second()\nDim item As NotesRichTextItem\nSet item = Nothing\nEnd Sub";
var reusedNotesLocalNameAfterPreprocessing = (string)transformNotes.Invoke(
    Activator.CreateInstance(notesPreprocessor, nonPublic: true), [reusedNotesLocalName])!;
if (!reusedNotesLocalNameAfterPreprocessing.Contains("Dim item As NotesRichTextItem", StringComparison.OrdinalIgnoreCase) ||
    !reusedNotesLocalNameAfterPreprocessing.Contains("Set item = Nothing", StringComparison.OrdinalIgnoreCase) ||
    reusedNotesLocalNameAfterPreprocessing.Contains("Dim item As Variant", StringComparison.OrdinalIgnoreCase))
    throw new InvalidOperationException("Reused NotesRichTextItem local names must remain typed AST syntax.");
Console.WriteLine("Reused typed NotesRichTextItem local name: OK");

const string notesSessionConstructors = "Dim directSession As New NotesSession(\"notes-runtime\", \"notes.ini\")\nCall directSession.GetDatabase(\"\", \"names.nsf\")\nCall directSession.Recycle()\nNew NotesSession()\nSet session = New NotesSession(\"notes-runtime\", \"notes.ini\")\nSet session = New NotesSession(\"notes.ini\")\nSet session = New NotesSession(\"notes.ini\", \"password\")";
var constructorsAfterPreprocessing = (string)transformNotes.Invoke(
    Activator.CreateInstance(notesPreprocessor, nonPublic: true), [notesSessionConstructors])!;
if (!constructorsAfterPreprocessing.Contains("Dim directSession As New NotesSession(\"notes-runtime\", \"notes.ini\")", StringComparison.OrdinalIgnoreCase) ||
    !constructorsAfterPreprocessing.Contains("New NotesSession()", StringComparison.OrdinalIgnoreCase) ||
    !constructorsAfterPreprocessing.Contains("New NotesSession(\"notes-runtime\", \"notes.ini\")", StringComparison.OrdinalIgnoreCase) ||
    !constructorsAfterPreprocessing.Contains("New NotesSession(\"notes.ini\")", StringComparison.OrdinalIgnoreCase) ||
    !constructorsAfterPreprocessing.Contains("New NotesSession(\"notes.ini\", \"password\")", StringComparison.OrdinalIgnoreCase) ||
    !constructorsAfterPreprocessing.Contains("Call directSession.GetDatabase(\"\", \"names.nsf\")", StringComparison.Ordinal) ||
    !constructorsAfterPreprocessing.Contains("Call directSession.Recycle()", StringComparison.Ordinal))
    throw new InvalidOperationException("NotesSession constructor syntax and following lifecycle calls must be retained for AST binding.");
Console.WriteLine("NotesSession constructor and lifecycle syntax preservation: OK");

const string convertMimeAssignment = "Sub Main()\nDim session As NotesSession\nsession.ConvertMIME = False\nEnd Sub";
var convertMimeAfterPreprocessing = (string)transformNotes.Invoke(
    Activator.CreateInstance(notesPreprocessor, nonPublic: true), [convertMimeAssignment])!;
if (!convertMimeAfterPreprocessing.Contains("session.ConvertMIME = False", StringComparison.Ordinal) ||
    convertMimeAfterPreprocessing.Contains("SetConvertMIME", StringComparison.Ordinal) ||
    convertMimeAfterPreprocessing.Contains("Dim session As Variant", StringComparison.OrdinalIgnoreCase))
    throw new InvalidOperationException("NotesSession ConvertMIME assignment must remain typed AST syntax for binding.");
var convertMimeAssignmentPath = Path.Combine(Path.GetTempPath(), "xpscript-notes-convertmime-ast.xps");
await File.WriteAllTextAsync(convertMimeAssignmentPath, convertMimeAssignment);
var convertMimeAssignmentSource = await AstCompiler.GenerateSourceAsync(
    convertMimeAssignmentPath,
    Path.Combine(Path.GetTempPath(), "xpscript-notes-convertmime-ast-source"),
    "linux-x64",
    allowDynamicMembers: false);
if (!convertMimeAssignmentSource.Contains("XPScriptNotesSession session =", StringComparison.Ordinal) ||
    !convertMimeAssignmentSource.Contains("session.ConvertMIME = (bool)(false)", StringComparison.Ordinal) ||
    convertMimeAssignmentSource.Contains("SetConvertMIME", StringComparison.Ordinal))
    throw new InvalidOperationException("NotesSession ConvertMIME must bind and emit as a typed AST property assignment. Relevant generated lines: " +
        string.Join(" | ", convertMimeAssignmentSource.Split('\n').Where(line => line.Contains("session", StringComparison.OrdinalIgnoreCase) || line.Contains("ConvertMIME", StringComparison.Ordinal))));
Console.WriteLine("NotesSession ConvertMIME binds through typed AST syntax: OK");

const string convertMimeMixedAssignment = "Dim session As NotesSession\nDim item As NotesItem\nSub Main()\nsession.ConvertMIME = False\nEnd Sub";
var convertMimeMixedAfterPreprocessing = (string)transformNotes.Invoke(
    Activator.CreateInstance(notesPreprocessor, nonPublic: true), [convertMimeMixedAssignment])!;
if (!convertMimeMixedAfterPreprocessing.Contains("session.ConvertMIME = False", StringComparison.Ordinal) ||
    convertMimeMixedAfterPreprocessing.Contains("SetConvertMIME", StringComparison.Ordinal))
    throw new InvalidOperationException("Typed Notes module fields must preserve ConvertMIME assignments as AST syntax.");
Console.WriteLine("Typed Notes module ConvertMIME binding: OK");

const string tabbedModuleNotesSession = "Dim\tmoduleSession As NotesSession\nSub Main()\nmoduleSession.ConvertMIME = False\nEnd Sub";
var tabbedModuleNotesSessionAfterPreprocessing = (string)transformNotes.Invoke(
    Activator.CreateInstance(notesPreprocessor, nonPublic: true), [tabbedModuleNotesSession])!;
if (!tabbedModuleNotesSessionAfterPreprocessing.Contains("Dim\tmoduleSession As NotesSession", StringComparison.Ordinal) ||
    !tabbedModuleNotesSessionAfterPreprocessing.Contains("moduleSession.ConvertMIME = False", StringComparison.Ordinal) ||
    tabbedModuleNotesSessionAfterPreprocessing.Contains("SetConvertMIME", StringComparison.Ordinal))
    throw new InvalidOperationException("Uninitialized typed Notes module fields and member assignments must remain AST syntax.");
Console.WriteLine("Typed Notes module-field syntax preservation: OK");

const string nothingInitializedNotesModuleField = "Dim moduleDocument As NotesDocument = Nothing\nSub Main()\nPrint moduleDocument.UniversalID\nEnd Sub";
var nothingInitializedNotesModuleFieldAfterPreprocessing = (string)transformNotes.Invoke(
    Activator.CreateInstance(notesPreprocessor, nonPublic: true), [nothingInitializedNotesModuleField])!;
if (!nothingInitializedNotesModuleFieldAfterPreprocessing.Contains(
        "Dim moduleDocument As NotesDocument = Nothing", StringComparison.OrdinalIgnoreCase) ||
    !nothingInitializedNotesModuleFieldAfterPreprocessing.Contains(
        "Print moduleDocument.UniversalID", StringComparison.Ordinal) ||
    nothingInitializedNotesModuleFieldAfterPreprocessing.Contains("Dim moduleDocument As Variant", StringComparison.OrdinalIgnoreCase))
    throw new InvalidOperationException("Nothing-initialized Notes module fields must remain AST syntax.");
Console.WriteLine("Nothing-initialized Notes module field preservation: OK");

const string typedNotesModuleValueReads = "Dim moduleItem As NotesItem = Nothing\nDim moduleDocument As NotesDocument = Nothing\nSub Main()\nPrint moduleItem.Values(1)\nPrint moduleDocument.GetItemValue(\"Subject\")(1)\nEnd Sub";
var typedNotesModuleValueReadsAfterPreprocessing = (string)transformNotes.Invoke(
    Activator.CreateInstance(notesPreprocessor, nonPublic: true), [typedNotesModuleValueReads])!;
if (!typedNotesModuleValueReadsAfterPreprocessing.Contains("Print moduleItem.Values(1)", StringComparison.Ordinal) ||
    !typedNotesModuleValueReadsAfterPreprocessing.Contains("Print moduleDocument.GetItemValue(\"Subject\")(1)", StringComparison.Ordinal) ||
    typedNotesModuleValueReadsAfterPreprocessing.Contains("XPScriptNotesValueApi.Get", StringComparison.Ordinal))
    throw new InvalidOperationException("Typed Notes module item/document value reads must remain syntax for AST binding.");
Console.WriteLine("Typed Notes module field value reads remain AST syntax: OK");

var moduleFieldFixturePath = Path.Combine(repoRoot, "tests", "ast-compile-probe", "notes-session-identity.xps");
var generatedModuleFieldSource = await AstCompiler.GenerateSourceAsync(
    moduleFieldFixturePath,
    Path.Combine(Path.GetTempPath(), "xpscript-notes-module-field-audit"),
    "linux-x64");
if (!generatedModuleFieldSource.Contains(
        "public static XPScriptNotesDocument moduleNote = default!;",
        StringComparison.Ordinal) ||
    !generatedModuleFieldSource.Contains("moduleNote = null;", StringComparison.Ordinal) ||
    !generatedModuleFieldSource.Contains(
        "public static XPScriptNotesName moduleName = default!;",
        StringComparison.Ordinal) ||
    !generatedModuleFieldSource.Contains(
        "moduleName = initializedModuleSession.CreateName(\"CN=Module Initializer/OU=AST/O=Example\")",
        StringComparison.Ordinal) ||
    !generatedModuleFieldSource.Contains(
        "public static XPScriptNotesName moduleUserName = default!;",
        StringComparison.Ordinal) ||
    !generatedModuleFieldSource.Contains(
        "moduleUserName = initializedModuleSession.UserNameObject",
        StringComparison.Ordinal) ||
    !generatedModuleFieldSource.Contains(
        "public static dynamic defaultModuleSession = null;",
        StringComparison.Ordinal) ||
    !generatedModuleFieldSource.Contains(
        "defaultModuleSession = XPScriptNotes.CreateSession()",
        StringComparison.Ordinal) ||
    !generatedModuleFieldSource.Contains(
        "public static XPScriptNotesSession initializedModuleSession = default!;",
        StringComparison.Ordinal) ||
    !generatedModuleFieldSource.Contains(
        "initializedModuleSession = XPScriptNotes.CreateSession(\"notes.ini\")",
        StringComparison.Ordinal) ||
    !generatedModuleFieldSource.Contains(
        "moduleView.GetDocumentByKey(\"XPSCRIPT-MISSING-MODULE-KEY\", true)",
        StringComparison.Ordinal) ||
    generatedModuleFieldSource.Contains(
        "NormalizeObjectResult((object)(moduleView.GetDocumentByKey",
        StringComparison.Ordinal) ||
    !generatedModuleFieldSource.Contains("moduleItem.DateTimeValue", StringComparison.Ordinal) ||
    generatedModuleFieldSource.Contains(
        "NormalizeObjectResult((object)(moduleItem.DateTimeValue",
        StringComparison.Ordinal) ||
    generatedModuleFieldSource.Contains(
        "NormalizeObjectResult((object)(moduleNote.GetFirstItem",
        StringComparison.Ordinal) ||
    !generatedModuleFieldSource.Contains("GetFirstItem", StringComparison.Ordinal))
    throw new InvalidOperationException("Notes module fields must retain typed storage for Nothing and compatible explicit New/factory-call/member initializers lowered through AST while preserving the parameterless NotesSession fallback. Generated references: " +
        string.Join(" | ", generatedModuleFieldSource.Split('\n').Where(line => line.Contains("moduleNote", StringComparison.OrdinalIgnoreCase) || line.Contains("moduleName", StringComparison.OrdinalIgnoreCase) || line.Contains("moduleUserName", StringComparison.OrdinalIgnoreCase))));
Console.WriteLine("Notes module field initializer AST lowering: OK");

const string typedNotesValues = "Sub Main()\nDim item As NotesItem\nDim document As NotesDocument\nPrint item.Values(1)\nPrint document.GetItemValue(\"Subject\")(1)\nSet document = item.Values(2)\nEnd Sub";
var typedNotesValuesAfterPreprocessing = (string)transformNotes.Invoke(
    Activator.CreateInstance(notesPreprocessor, nonPublic: true), [typedNotesValues])!;
if (!typedNotesValuesAfterPreprocessing.Contains("Print item.Values(1)", StringComparison.Ordinal) ||
    !typedNotesValuesAfterPreprocessing.Contains("Print document.GetItemValue(\"Subject\")(1)", StringComparison.Ordinal) ||
    !typedNotesValuesAfterPreprocessing.Contains("Set document = item.Values(2)", StringComparison.Ordinal) ||
    typedNotesValuesAfterPreprocessing.Contains("XPScriptNotesValueApi.Get", StringComparison.Ordinal))
    throw new InvalidOperationException("Typed Notes value reads must remain syntax for AST binding.");
Console.WriteLine("Typed Notes value reads remain AST syntax: OK");
const string variantNotesValues = "Sub Main()\nDim item As Variant\nDim document As Variant\nSet item = Nothing\nSet document = Nothing\nPrint item.Values(item.Values(1))\nPrint document.GetItemValue(\"Subject\")(1)\nEnd Sub";
var variantNotesValuesAfterPreprocessing = (string)transformNotes.Invoke(
    Activator.CreateInstance(notesPreprocessor, nonPublic: true), [variantNotesValues])!;
if (!variantNotesValuesAfterPreprocessing.Contains("Print item.Values(item.Values(1))", StringComparison.Ordinal) ||
    variantNotesValuesAfterPreprocessing.Contains("XPScriptNotesValueApi.Get", StringComparison.Ordinal))
    throw new InvalidOperationException("Declared Variant Notes receivers currently bypass type-selected source rewriting; their dynamic Notes value semantics remain an open migration gap.");
Console.WriteLine("Declared Variant Notes value receiver gap recorded: OK");
const string typedRichTextValues = "Sub Main()\nDim item As NotesRichTextItem\nPrint item.Values(item.Values(1))\nEnd Sub";
var typedRichTextValuesAfterPreprocessing = (string)transformNotes.Invoke(
    Activator.CreateInstance(notesPreprocessor, nonPublic: true), [typedRichTextValues])!;
if (!typedRichTextValuesAfterPreprocessing.Contains("Dim item As NotesRichTextItem", StringComparison.OrdinalIgnoreCase) ||
    !typedRichTextValuesAfterPreprocessing.Contains("Print item.Values(item.Values(1))", StringComparison.Ordinal) ||
    typedRichTextValuesAfterPreprocessing.Contains("XPScriptNotesValueApi.Get", StringComparison.Ordinal))
    throw new InvalidOperationException("NotesRichTextItem value reads must remain typed AST syntax.");
Console.WriteLine("Typed NotesRichTextItem value reads: OK");

const string nothingReturningMembers = "Sub Main()\nDim document As NotesDocument\nDim item As NotesItem\nPrint document.GetFirstItem(\"Subject\")\nPrint item.DateTimeValue\nEnd Sub";
var nothingReturningMembersAfterPreprocessing = (string)transformNotes.Invoke(
    Activator.CreateInstance(notesPreprocessor, nonPublic: true), [nothingReturningMembers])!;
if (!nothingReturningMembersAfterPreprocessing.Contains("Print document.GetFirstItem(\"Subject\")", StringComparison.Ordinal) ||
    !nothingReturningMembersAfterPreprocessing.Contains("Print item.DateTimeValue", StringComparison.Ordinal) ||
    nothingReturningMembersAfterPreprocessing.Contains("XPScriptNotes.NormalizeObjectResult", StringComparison.Ordinal))
    throw new InvalidOperationException("Typed Notes local Nothing-returning members must be selected from syntax nodes.");
Console.WriteLine("Typed Notes local Nothing-returning binding: OK");

const string nestedNothingReturningMembers = "Dim view As NotesView\nDim database As NotesDatabase\nDim item As NotesItem\nSub Main()\nPrint view.GetDocumentByKey(database.GetDocumentByUNID(item.DateTimeValue))\nEnd Sub";
var nestedNothingReturningAfterPreprocessing = (string)transformNotes.Invoke(
    Activator.CreateInstance(notesPreprocessor, nonPublic: true), [nestedNothingReturningMembers])!;
if (!nestedNothingReturningAfterPreprocessing.Contains(
        "Print view.GetDocumentByKey(database.GetDocumentByUNID(item.DateTimeValue))",
        StringComparison.Ordinal) ||
    nestedNothingReturningAfterPreprocessing.Contains("XPScriptNotes.NormalizeObjectResult", StringComparison.Ordinal))
    throw new InvalidOperationException("Typed Notes module member chains must remain syntax for AST binding.");
Console.WriteLine("Typed Notes module member chains remain AST syntax: OK");

const string typedNothingReturningMembers = "Sub Main()\nDim document As NotesDocument\nDim item As NotesItem\nPrint document.GetFirstItem(\"Subject\")\nPrint item.DateTimeValue\nEnd Sub";
var typedNothingReturningMembersAfterPreprocessing = (string)transformNotes.Invoke(
    Activator.CreateInstance(notesPreprocessor, nonPublic: true), [typedNothingReturningMembers])!;
if (!typedNothingReturningMembersAfterPreprocessing.Contains("Print document.GetFirstItem(\"Subject\")", StringComparison.Ordinal) ||
    !typedNothingReturningMembersAfterPreprocessing.Contains("Print item.DateTimeValue", StringComparison.Ordinal) ||
    typedNothingReturningMembersAfterPreprocessing.Contains("XPScriptNotes.NormalizeObjectResult", StringComparison.Ordinal))
    throw new InvalidOperationException("Typed Notes Nothing-returning members must remain syntax for AST binding.");
Console.WriteLine("Typed Notes Nothing-returning members remain AST syntax: OK");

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
    (Runtime: "XPScriptNotesDbDirectory", Surface: "NotesDBDirectory", Anchor: (string?)null),
    (Runtime: "XPScriptNotesDocument", Surface: "NotesDocument", Anchor: (string?)"NoteID"),
    (Runtime: "XPScriptNotesDatabase", Surface: "NotesDatabase", Anchor: (string?)"QueryAccess"),
    (Runtime: "XPScriptNotesItem", Surface: "NotesItem", Anchor: (string?)null),
    (Runtime: "XPScriptNotesView", Surface: "NotesView", Anchor: (string?)null),
    (Runtime: "XPScriptNotesViewColumn", Surface: "NotesViewColumn", Anchor: (string?)null),
    (Runtime: "XPScriptNotesName", Surface: "NotesName", Anchor: (string?)null),
    (Runtime: "XPScriptNotesDocumentCollection", Surface: "NotesDocumentCollection", Anchor: (string?)null),
    (Runtime: "XPScriptNotesViewNavigator", Surface: "NotesViewNavigator", Anchor: (string?)null),
    (Runtime: "XPScriptNotesViewEntry", Surface: "NotesViewEntry", Anchor: (string?)null),
    (Runtime: "XPScriptNotesViewEntryCollection", Surface: "NotesViewEntryCollection", Anchor: (string?)null),
    (Runtime: "XPScriptNotesNoteCollection", Surface: "NotesNoteCollection", Anchor: (string?)null),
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
