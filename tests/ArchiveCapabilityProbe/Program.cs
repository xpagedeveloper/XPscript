using System.Text.Json;
using XPScript.Compiler;

var workspace = Path.GetFullPath(Path.Combine("out", "archive-capability-probe", Guid.NewGuid().ToString("N")));
Directory.CreateDirectory(workspace);

async Task<string> GenerateAsync(string source, string filename)
{
    var path = Path.Combine(workspace, filename);
    await File.WriteAllTextAsync(path, source);
    return await AstCompiler.GenerateSourceAsync(path, workspace);
}

await ExpectExtendedFailure(
    "zip-password",
    """
Option Declare
Sub Main()
    Dim archive As New Archive("secure.zip")
    archive.Password = "secret"
End Sub
""");

await ExpectExtendedFailure(
    "zip-encryption-detection",
    """
Option Declare
Sub Main()
    Dim archive As New Archive("secure.zip", False)
    Print CStr(archive.IsEncrypted)
End Sub
""");

await ExpectExtendedFailure(
    "zip-create-gzip",
    """
Option Declare
Sub Main()
    Dim archive As New Archive("data.gz")
    archive.Create("gzip")
End Sub
""");

var archiveApiTextLiterals = await File.ReadAllTextAsync(Path.GetFullPath(
    Path.Combine("tests", "ast-compat", "archive-api-text-literals.xps")));
var archiveApiTextLiteralsGenerated = await GenerateAsync(archiveApiTextLiterals, "archive-api-text-literals.xps");
if (archiveApiTextLiteralsGenerated.Contains("XPScriptExtendedArchiveWriterFactory", StringComparison.Ordinal))
    throw new Exception("Archive constructor text inside a string or comment injected extended Archive runtime support.");

await ExpectSuccess(
    "extended-password",
    """
Option Declare
Sub Main()
    Dim archive As New Archive("secure.zip", True)
    archive.Password = "secret"
    archive.Open()
End Sub
""");

await ExpectUnsupportedEncryptedZipWrite(
    "extended-password-write",
    """
Option Declare
Sub Main()
    Dim archive As New Archive("secure.zip", True)
    archive.Password = "secret"
    archive.AddText("payload.txt", "hello")
End Sub
""");
const string encryptedArchiveProcedureScope = """
Option Declare
Sub Main()
    Dim archive As New Archive("secure.zip", True)
    archive.Password = "secret"
    Print "End Sub"
    ' End Sub
    archive.AddText("payload.txt", "hello")
End Sub
""";
await ExpectUnsupportedEncryptedZipWrite("archive-end-keyword-literal-scope", encryptedArchiveProcedureScope);
await ExpectMcpDiagnostic(encryptedArchiveProcedureScope, expectedLine: 7,
    expectedDescription: "Password-protected ZIP writing is not supported");

await ExpectSuccess(
    "extended-gzip",
    """
Option Declare
Sub Main()
    Dim archive As New Archive("data.gz", True)
    archive.Create("gzip")
    archive.AddText("payload.txt", "hello")
End Sub
""");

await ExpectContinuedConstructorMcpDiagnostic();
const string archiveElseIfIsEncrypted = """
Option Declare
Sub Main()
    Dim archive As New Archive("data.zip")
    If False Then
        Print "unused"
    ElseIf archive.IsEncrypted Then
        Print "encrypted"
    End If
End Sub
""";
await ExpectExtendedFailure("archive-elseif-is-encrypted", archiveElseIfIsEncrypted);
await ExpectCliDiagnostic(archiveElseIfIsEncrypted, expectedLine: 6,
    expectedDescription: "requires extended archive support");
await ExpectMcpDiagnostic(archiveElseIfIsEncrypted, expectedLine: 6,
    expectedDescription: "requires extended archive support");
const string archiveProtectedMultilineIf = """
Option Declare
Sub Main()
    Dim archive As New Archive("secure.zip", True)
    If True Then
        archive.Password = "secret"
        archive.AddText("payload.txt", "hello")
    End If
End Sub
""";
await ExpectUnsupportedEncryptedZipWrite("archive-protected-multiline-if", archiveProtectedMultilineIf);
await ExpectCliDiagnostic(archiveProtectedMultilineIf, expectedLine: 6,
    expectedDescription: "Password-protected ZIP writing is not supported");
await ExpectMcpDiagnostic(archiveProtectedMultilineIf, expectedLine: 6,
    expectedDescription: "Password-protected ZIP writing is not supported");

foreach (var format in new[] { "rar", "bzip2", "lzip", "xz", "zstd" })
    await ExpectUnsupportedCreate(format);
await ExpectUnsupportedCreate("rar", continuedConstructor: true);
await ExpectUnsupportedCreate("rar", colonSeparatedConstructor: true);
await ExpectUnsupportedCreate("rar", continuedCreate: true);
await ExpectCompilationSuccess("archive-rem-comment-with-colons", """
Option Declare
Sub Main()
    Rem Dim archive As New Archive("data.rar", True) : archive.Create("rar")
    Dim archive As New Archive()
    archive.Create("zip")
End Sub
""");

const string archiveLocalScopeIsolation = """
Option Declare
Sub First()
    Dim archive As New Archive("secure.zip", True)
    archive.Password = "secret"
End Sub

Sub Second()
    Dim archive As Archive
    archive.Create("rar")
End Sub
""";
await ExpectCompilationSuccess("archive-local-scope-isolation", archiveLocalScopeIsolation);
await ExpectMcpSuccess(archiveLocalScopeIsolation);

var archiveParameterScopeIsolation = await File.ReadAllTextAsync(Path.GetFullPath(
    Path.Combine("tests", "ast-compile-probe", "archive-parameter-scope-isolation.xps")));
await ExpectCompilationSuccess("archive-parameter-scope-isolation", archiveParameterScopeIsolation);
await ExpectMcpSuccess(archiveParameterScopeIsolation);
await ExpectCompilationSuccess("archive-optional-typed-parameter-scope", """
Option Declare
Dim archive As New Archive("secure.zip", True)
Sub Main()
End Sub
Function UsesArchive(Optional ByVal archive As Variant)
    Print archive
End Function
""");
await ExpectCompilationSuccess("archive-property-parameter-scope", """
Option Declare
Dim archive As New Archive("secure.zip", True)
Sub Main()
End Sub
Class Sample
    Property Get Entry(archive As Variant)
        Print archive
    End Property
End Class
""");

await ExpectIteratorSuccess();
await ExpectChainedEntryAliases();
await ExpectRemovedIsDirectory();
await ExpectRemovedChainedIsDirectory();
await ExpectExtendedDiagnosticNormalization();

Console.WriteLine("ARCHIVE-CAPABILITY-PROBE=OK");

async Task ExpectContinuedConstructorMcpDiagnostic()
{
    await ExpectMcpDiagnostic("""
Option Declare
Sub Main()
    Dim archive As New Archive("data.rar", _
        True)
    archive.Create("rar")
End Sub
""", expectedLine: 5);
    await ExpectMcpDiagnostic("""
Option Declare
Sub Main()
    Dim archive As New Archive("data.rar", True) : archive.Create("rar")
End Sub
""", expectedLine: 3);
    await ExpectMcpDiagnostic("""
Option Declare
Sub Main()
    Dim archive As New Archive("data.rar", True)
    archive.Create( _
        "rar")
End Sub
""", expectedLine: 4);
}

async Task ExpectMcpDiagnostic(string source, int expectedLine, string expectedDescription = "is not supported for writing")
{
    var request = JsonSerializer.Serialize(new
    {
        jsonrpc = "2.0",
        id = 1,
        method = "tools/call",
        @params = new
        {
            name = "xpscript_ast_validate",
            arguments = new { source, filename = "archive-continued-constructor.xps" }
        }
    });
    var originalInput = Console.In;
    var originalOutput = Console.Out;
    using var capturedOutput = new StringWriter();
    try
    {
        Console.SetIn(new StringReader(request + Environment.NewLine));
        Console.SetOut(capturedOutput);
        await CompilerMcpServer.RunAsync([]);
    }
    finally
    {
        Console.SetIn(originalInput);
        Console.SetOut(originalOutput);
    }

    using var response = JsonDocument.Parse(capturedOutput.ToString());
    var diagnostic = response.RootElement.GetProperty("result").GetProperty("structuredContent")
        .GetProperty("errors")[0];
    if (diagnostic.GetProperty("line").GetInt32() != expectedLine
        || diagnostic.GetProperty("position").GetInt32() != 1
        || diagnostic.GetProperty("category").GetString() != "semantic"
        || !diagnostic.GetProperty("description").GetString()!.Contains(expectedDescription, StringComparison.Ordinal))
        throw new Exception($"MCP Archive diagnostic mismatch: expected line={expectedLine}, position=1, category=semantic and description containing '{expectedDescription}'; actual={diagnostic.GetRawText()}.");
}

async Task ExpectCliDiagnostic(string source, int expectedLine, string expectedDescription)
{
    try
    {
        _ = await GenerateAsync(source, "archive-procedure-source-span.xps");
        throw new Exception("CLI Archive source-span fixture unexpectedly compiled.");
    }
    catch (CompilerException exception)
    {
        var diagnostic = exception.GeneratedDiagnostics?.FirstOrDefault();
        if (diagnostic is null || diagnostic.Line != expectedLine ||
            !diagnostic.Description.Contains(expectedDescription, StringComparison.Ordinal))
            throw new Exception($"CLI Archive diagnostic mismatch: expected line={expectedLine} and description containing '{expectedDescription}'; actual={diagnostic?.File}:{diagnostic?.Line}:{diagnostic?.Position} {diagnostic?.Description ?? exception.Message}.");
    }
}

async Task ExpectExtendedFailure(string name, string source)
{
    try
    {
        _ = await GenerateAsync(source, name + ".xps");
        throw new Exception(name + " unexpectedly compiled without extended Archive support.");
    }
    catch (CompilerException ex)
    {
        if (!ex.Message.Contains("requires extended archive support", StringComparison.Ordinal)
            || !ex.Message.Contains("New Archive(..., True)", StringComparison.Ordinal)
            || ex.Message.Contains("SharpCompress", StringComparison.OrdinalIgnoreCase))
            throw new Exception(name + " returned the wrong compile diagnostic: " + ex.Message);
    }
}

async Task ExpectUnsupportedEncryptedZipWrite(string name, string source)
{
    try
    {
        _ = await GenerateAsync(source, name + ".xps");
        throw new Exception(name + " unexpectedly compiled password-protected ZIP writing.");
    }
    catch (CompilerException ex)
    {
        if (!ex.Message.Contains("Password-protected ZIP writing is not supported", StringComparison.Ordinal)
            || ex.Message.Contains("SharpCompress", StringComparison.OrdinalIgnoreCase))
            throw new Exception(name + " returned the wrong encrypted ZIP write diagnostic: " + ex.Message);
    }
}

async Task ExpectUnsupportedCreate(string format, bool continuedConstructor = false, bool colonSeparatedConstructor = false, bool continuedCreate = false)
{
    var constructor = continuedConstructor
        ? $"Dim archive As New Archive(\"data.{format}\", _\n    True)"
        : $"Dim archive As New Archive(\"data.{format}\", True)";
    var createCall = continuedCreate
        ? $"archive.Create( _\n        \"{format}\")"
        : $"archive.Create(\"{format}\")";
    var colonSeparatedCreate = colonSeparatedConstructor ? " : " + createCall : "";
    var separateCreate = colonSeparatedConstructor ? "" : "    " + createCall;
    var source = $$"""
Option Declare
Sub Main()
    {{constructor}}{{colonSeparatedCreate}}
{{separateCreate}}
End Sub
""";

    try
    {
        _ = await GenerateAsync(source, "unsupported-create-" + format + ".xps");
        throw new Exception(format + " unexpectedly compiled as a writable Archive format.");
    }
    catch (CompilerException ex)
    {
        if (!ex.Message.Contains("is not supported for writing", StringComparison.Ordinal)
            || !ex.Message.Contains("can only be opened/read", StringComparison.Ordinal)
            || ex.Message.Contains("SharpCompress", StringComparison.OrdinalIgnoreCase))
            throw new Exception(format + " returned the wrong write capability diagnostic: " + ex.Message);
    }
}

async Task ExpectSuccess(string name, string source)
{
    var generated = await GenerateAsync(source, name + ".xps");
    if (!generated.Contains("XPScriptExtendedArchiveWriterFactory", StringComparison.Ordinal))
        throw new Exception(name + " did not emit extended Archive support.");
}

async Task ExpectCompilationSuccess(string name, string source)
{
    _ = await GenerateAsync(source, name + ".xps");
}

async Task ExpectIteratorSuccess()
{
    const string source = """
Option Declare
Sub Main()
    Dim archive As New arCHive()
    archive.cReAtE("zip")
    archive.aDdTeXt("one.txt", "1")
    archive.ADDTEXT("two.txt", "2")

    Dim count As Integer
    Dim item As Variant
    ForAll item In archive.eNtRiEs
        count = count + 1
    End ForAll

    Dim entry As aRcHiVeEnTrY
    Set entry = archive.gEtFiRsTeNtRy()
    While entry Is Not Nothing
        If entry.iSfIlE Then Print entry.fUlLnAmE
        If entry.ISFOLDER Then Print entry.FullName
        Set entry = archive.GETNEXTENTRY(entry)
    Wend
End Sub
""";

    var generated = await GenerateAsync(source, "archive-iterator-probe.xps");
    if (!generated.Contains("XPScriptArchiveIteratorRuntime.GetFirstEntry", StringComparison.Ordinal)
        || !generated.Contains("XPScriptArchiveIteratorRuntime.GetNextEntry", StringComparison.Ordinal)
        || !generated.Contains("ConditionalWeakTable<object, IteratorState>", StringComparison.Ordinal))
        throw new Exception("Archive stable iterator runtime was not emitted for mixed-case API usage.");
    if (!generated.Contains(".IsFile", StringComparison.Ordinal)
        || !generated.Contains(".IsFolder", StringComparison.Ordinal))
        throw new Exception("ArchiveEntry IsFile/IsFolder aliases were not bound to the runtime properties.");
    if (!generated.Contains(".eNtRiEs", StringComparison.OrdinalIgnoreCase))
        throw new Exception("Existing Archive.Entries surface disappeared while enabling iterator aliases.");
}

async Task ExpectChainedEntryAliases()
{
    const string source = """
Option Declare
Sub Main()
    Dim archive As New Archive()
    archive.Create("zip")
    archive.AddText("one.txt", "1")
    If archive.GetEntry("one.txt").IsFile Then Print "file"
    If archive.GetEntry("one.txt").IsFolder Then Print "folder"
    If archive.GetFirstEntry().IsFile Then Print "first-file"
End Sub
""";

    var generated = await GenerateAsync(source, "archive-entry-chained-aliases.xps");
    if (!generated.Contains(".IsFile", StringComparison.Ordinal)
        || !generated.Contains(".IsFolder", StringComparison.Ordinal))
        throw new Exception("Chained ArchiveEntry IsFile/IsFolder aliases were not bound to the runtime properties.");
}

async Task ExpectRemovedIsDirectory()
{
    const string source = """
Option Declare
Sub Main()
    Dim archive As New Archive()
    archive.Create("zip")
    archive.AddText("one.txt", "1")
    Dim entry As ArchiveEntry
    Set entry = archive.GetFirstEntry()
    If entry Is Not Nothing Then Print CStr(entry.IsDirectory)
End Sub
""";

    await ExpectRemovedIsDirectoryDiagnostic("archive-entry-isdirectory.xps", source);
}

async Task ExpectRemovedChainedIsDirectory()
{
    const string source = """
Option Declare
Sub Main()
    Dim archive As New Archive()
    archive.Create("zip")
    archive.AddText("one.txt", "1")
    If archive.GetEntry("one.txt").IsDirectory Then Print "directory"
End Sub
""";

    await ExpectRemovedIsDirectoryDiagnostic("archive-entry-chained-isdirectory.xps", source);
}

async Task ExpectRemovedIsDirectoryDiagnostic(string fileName, string source)
{
    try
    {
        _ = await GenerateAsync(source, fileName);
        throw new Exception("ArchiveEntry.IsDirectory unexpectedly remained public.");
    }
    catch (CompilerException ex)
    {
        if (!ex.Message.Contains("ArchiveEntry.IsDirectory is not available", StringComparison.Ordinal)
            || !ex.Message.Contains("IsFile", StringComparison.Ordinal)
            || !ex.Message.Contains("IsFolder", StringComparison.Ordinal))
            throw new Exception("ArchiveEntry.IsDirectory returned the wrong diagnostic: " + ex.Message);
    }
}

async Task ExpectExtendedDiagnosticNormalization()
{
    const string source = """
Option Declare
Sub Main()
    Dim archive As New Archive("data.7z", True)
    archive.Open()
End Sub
""";

    var generated = await GenerateAsync(source, "archive-diagnostic-normalization.xps");
    if (!generated.Contains("return new XPScriptExtendedArchiveV5(value);", StringComparison.Ordinal)
        || !generated.Contains("return new XPScriptExtendedMemoryArchiveV4(value);", StringComparison.Ordinal)
        || !generated.Contains("message.Contains(\"SharpCompress\"", StringComparison.Ordinal)
        || !generated.Contains("Unable to process the extended archive.", StringComparison.Ordinal))
        throw new Exception("Extended Archive diagnostic normalization is not wired through the public factory.");
}

async Task ExpectMcpSuccess(string source)
{
    var request = JsonSerializer.Serialize(new
    {
        jsonrpc = "2.0",
        id = 2,
        method = "tools/call",
        @params = new
        {
            name = "xpscript_ast_validate",
            arguments = new { source, filename = "archive-local-scope-isolation.xps" }
        }
    });
    var originalInput = Console.In;
    var originalOutput = Console.Out;
    using var capturedOutput = new StringWriter();
    try
    {
        Console.SetIn(new StringReader(request + Environment.NewLine));
        Console.SetOut(capturedOutput);
        await CompilerMcpServer.RunAsync([]);
    }
    finally
    {
        Console.SetIn(originalInput);
        Console.SetOut(originalOutput);
    }

    using var response = JsonDocument.Parse(capturedOutput.ToString());
    var result = response.RootElement.GetProperty("result").GetProperty("structuredContent");
    if (result.GetProperty("result").GetString() != "ok")
        throw new Exception("MCP rejected the Archive local-scope fixture: " + result.GetProperty("errors").GetRawText());
}
