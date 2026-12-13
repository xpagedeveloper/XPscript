using System.Diagnostics;
using System.IO.Compression;
using System.Text;
using System.Xml.Linq;

var repoArgument = args.FirstOrDefault(argument => !argument.StartsWith("--", StringComparison.Ordinal)) ?? ".";
var repo = Path.GetFullPath(repoArgument);
var outputRoot = Environment.GetEnvironmentVariable("XPSCRIPT_TEST_OUTPUT_ROOT") ?? Path.Combine(repo, "temptest", "sessions");
var output = Path.Combine(outputRoot, "spreadsheet-ast-probe-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(output);
var succeeded = false;
var compiler = Path.Combine(repo, "src/XPScript.Compiler/bin/Release/net10.0/xpscriptc.dll");
var referenceCompiler = Environment.GetEnvironmentVariable("XPSCRIPT_SPREADSHEET_REFERENCE_COMPILER") ?? args.Skip(1).FirstOrDefault(argument => argument.StartsWith("--reference-compiler=", StringComparison.Ordinal))?.Substring("--reference-compiler=".Length);
try
{
foreach (var name in new[] { "spreadsheet-runtime", "spreadsheet-reference", "spreadsheet-unused", "spreadsheet-csv-inferred", "spreadsheet-tocsv-inferred", "spreadsheet-fromworksheet" })
{
    Console.WriteLine($"BEGIN AST spreadsheet fixture {name}");
    var source = Copy(name, Path.Combine(repo, "tests/ast-compile-probe", name + ".xps"), "ast");
    var directory = Path.Combine(Path.GetDirectoryName(source)!, "program");
    await Run("dotnet", [compiler, "ast-compile", source, "-o", directory], output);
    var result = await Run("dotnet", [Path.Combine(directory, "Generated.dll")], Path.GetDirectoryName(source)!);
    var expected = name switch
    {
        "spreadsheet-runtime" => "SPREADSHEET_AST_OK", "spreadsheet-reference" => "SPREADSHEET_REFERENCE_OK",
        "spreadsheet-unused" => "XPSpreadsheet XPWorksheet XPCell XPRange ToCsv ToSpreadsheet", _ => "Åsa"
    };
    if (result.Trim() != expected) throw new Exception("Spreadsheet fixture result mismatch: " + name + result);
    var assembly = System.Reflection.Assembly.LoadFile(Path.Combine(directory, "Generated.dll"));
    if (name == "spreadsheet-unused")
    {
        if (assembly.GetType("XPScriptSpreadsheet") is not null) throw new Exception("Unused spreadsheet runtime leaked.");
    }
    else
    {
        if (assembly.GetType("XPScriptSpreadsheet") is null) throw new Exception("Native spreadsheet runtime missing.");
        if (name == "spreadsheet-runtime" && assembly.GetType("XPScriptCsvDocument") is not null) throw new Exception("Spreadsheet-only output pulled in CSV.");
        if (name.EndsWith("inferred") && assembly.GetType("XPScriptCsvDocument") is null) throw new Exception("Inferred CSV interoperability runtime missing.");
    }
    if (assembly.GetReferencedAssemblies().Any(a => a.Name!.StartsWith("ClosedXML") || a.Name.StartsWith("Magick.NET") || a.Name.StartsWith("Microsoft.Data.Sqlite")))
        throw new Exception("Spreadsheet acquired unnecessary addon references.");
    if (name == "spreadsheet-fromworksheet")
    {
        var normalSource = Copy(name, Path.Combine(repo, "tests/ast-compile-probe", name + ".xps"), "normal");
        var normalDirectory = Path.GetDirectoryName(normalSource)!;
        var normalProgram = Path.Combine(normalDirectory, OperatingSystem.IsWindows() ? "program.exe" : "program");
        await Run("dotnet", [compiler, "compile", normalSource, "-o", normalProgram, "--single-file=false", "--runtime=false"], output);
        if ((await RunNormalArtifact(normalProgram, normalDirectory)).Trim() != expected)
            throw new Exception("Static FromWorksheet normal/AST parity failed.");
    }
    Console.WriteLine($"END AST spreadsheet fixture {name}");
}
foreach (var name in new[] { "xpspreadsheet-basic", "xpspreadsheet-worksheets", "xpspreadsheet-styles", "xpspreadsheet-ranges", "xpspreadsheet-formatting", "xpspreadsheet-autofilter", "xpspreadsheet-csv-interop" })
{
    Console.WriteLine($"BEGIN AST/normal spreadsheet demo {name}");
    string? expected = null;
    foreach (var mode in new[] { "ast", "normal" })
    {
        var source = Copy(name, Path.Combine(repo, "demo/spreadsheet", name + ".xps"), mode);
        var directory = Path.GetDirectoryName(source)!;
        var program = Path.Combine(directory, mode == "ast" ? "program" : OperatingSystem.IsWindows() ? "program.exe" : "program");
        await Run("dotnet", [compiler, mode == "ast" ? "ast-compile" : "compile", source, "-o", program, ..(mode == "normal" ? new[] { "--single-file=false", "--runtime=false" } : [])], output);
        var result = mode == "normal" ? await RunNormalArtifact(program, directory) : await Run("dotnet", [Path.Combine(program, "Generated.dll")], directory);
        if (!result.Contains("=OK")) throw new Exception("Spreadsheet demo did not complete: " + name);
        if (expected is not null && expected.Replace("\r\n", "\n") != result.Replace("\r\n", "\n")) throw new Exception("Normal/AST spreadsheet demo output differs: " + name);
        expected = result;
    }
    Console.WriteLine($"END AST/normal spreadsheet demo {name}");
}
if (!string.IsNullOrWhiteSpace(referenceCompiler))
{
    Console.WriteLine("BEGIN pinned 0.9.3/AST Spreadsheet observation parity");
    await ComparePinnedSpreadsheetRuntime(referenceCompiler);
    Console.WriteLine("END pinned 0.9.3/AST Spreadsheet observation parity");
}
// Existing deterministic ZIP safety fixtures, exercised through real AST construction.
var fixtures = Path.Combine(output, "security");
var securityProject = Path.Combine(repo, "tests/SpreadsheetSecurityFixtures/SpreadsheetSecurityFixtures.csproj");
await Run("dotnet", ["build", securityProject, "-c", "Release", "--no-restore", "-p:UseSharedCompilation=false", "-p:UseAppHost=false", "-m:1"], repo);
var securityAssembly = Path.Combine(repo, "tests/SpreadsheetSecurityFixtures/bin/Release/net10.0/SpreadsheetSecurityFixtures.dll");
await Run("dotnet", [securityAssembly, fixtures], repo);
foreach (var name in new[] { "malformed", "missing-workbook", "too-many-parts", "oversized-part" })
{
    var source = Path.Combine(output, "reject-" + name + ".xps");
    await File.WriteAllTextAsync(source, "Sub Main()\nDim book As New XPSpreadsheet(\"" + Path.Combine(fixtures, name + ".xlsx").Replace("\"", "\"\"") + "\")\nEnd Sub");
    var directory = Path.Combine(output, "reject-" + name);
    await Run("dotnet", [compiler, "ast-compile", source, "-o", directory], output);
    var failure = await ExecuteExpectedFailure("dotnet", [Path.Combine(directory, "Generated.dll")], output);
    if (failure.Exit == 0) throw new Exception("Unsafe XLSX accepted: " + name);
    if (!failure.Text.Contains("central directory", StringComparison.OrdinalIgnoreCase)
        && !failure.Text.Contains("InvalidDataException", StringComparison.Ordinal)
        && !failure.Text.Contains("could not open", StringComparison.OrdinalIgnoreCase)
        && !failure.Text.Contains("exceeds", StringComparison.OrdinalIgnoreCase)
        && !failure.Text.Contains("too many parts", StringComparison.OrdinalIgnoreCase))
        throw new Exception("Unsafe XLSX produced an unexpected diagnostic: " + name + "\n" + failure.Text);
}
// Remove the marker from a real workbook: external files must remain read-only.
var original = Directory.GetFiles(output, "roundtrip.xlsx", SearchOption.AllDirectories).Single();
var external = Path.Combine(output, "external.xlsx");
using (var read = ZipFile.OpenRead(original))
using (var write = ZipFile.Open(external, ZipArchiveMode.Create))
    foreach (var entry in read.Entries.Where(e => e.FullName != "docProps/custom.xml"))
    {
        var copy = write.CreateEntry(entry.FullName);
        using var input = entry.Open(); using var target = copy.Open(); input.CopyTo(target);
    }
var before = await File.ReadAllBytesAsync(external);
var externalSource = Path.Combine(output, "external.xps");
await File.WriteAllTextAsync(externalSource, """
Sub Main()
    Dim book As New XPSpreadsheet("external.xlsx")
    If book.CanUpdate Or book.CreatedByXPScript Then Error 9991, "External workbook marked writable"
    Dim code As Long
    Dim bytes As Variant
    On Error Resume Next
    bytes = book.ToBytes()
    code = Err
    On Error GoTo 0
    If code = 0 Then Error 9992, "External workbook serialized"
    On Error Resume Next
    Call book.Save()
    code = Err
    On Error GoTo 0
    If code = 0 Then Error 9993, "External workbook overwritten"
    Call book.SaveAsSimple("converted.xlsx")
    If Not book.CanUpdate Then Error 9994, "Explicit conversion failed"
    Print "EXTERNAL_WORKBOOK_GUARD_OK"
End Sub
""");
await Run("dotnet", [compiler, "ast-compile", externalSource, "-o", Path.Combine(output, "external")], output);
if ((await Run("dotnet", [Path.Combine(output, "external/Generated.dll")], output)).Trim() != "EXTERNAL_WORKBOOK_GUARD_OK") throw new Exception("External workbook guard failed.");
var after = await File.ReadAllBytesAsync(external);
if (!before.SequenceEqual(after)) throw new Exception("External workbook bytes changed.");
// A workbook marked by a newer runtime must also remain read-only.
var newer = Path.Combine(output, "newer-version.xlsx");
File.Copy(original, newer);
using (var archive = ZipFile.Open(newer, ZipArchiveMode.Update))
{
    var entry = archive.GetEntry("docProps/custom.xml") ?? throw new Exception("Generated workbook marker is missing.");
    XDocument document;
    using (var stream = entry.Open()) document = XDocument.Load(stream);
    var version = document.Descendants().FirstOrDefault(element => element.Name.LocalName == "property"
        && (string?)element.Attribute("name") == "XPScriptWorkbookVersion")
        ?? throw new Exception("Generated workbook version property is missing.");
    version.Elements().Single().Value = "3";
    entry.Delete();
    var updatedEntry = archive.CreateEntry("docProps/custom.xml");
    using var updatedStream = updatedEntry.Open();
    document.Save(updatedStream);
}
var newerBefore = await File.ReadAllBytesAsync(newer);
var newerSource = Path.Combine(output, "newer-version.xps");
await File.WriteAllTextAsync(newerSource, """
Sub Main()
    Dim book As New XPSpreadsheet("newer-version.xlsx")
    If book.CanUpdate Or Not book.CreatedByXPScript Or book.XPScriptFormatVersion <> 3 Then Error 9995, "Newer workbook marker was not preserved read-only"
    Dim code As Long
    Dim bytes As Variant
    On Error Resume Next
    bytes = book.ToBytes()
    code = Err
    On Error GoTo 0
    If code = 0 Then Error 9996, "Newer-version workbook serialized"
    On Error Resume Next
    Call book.Save()
    code = Err
    On Error GoTo 0
    If code = 0 Then Error 9997, "Newer-version workbook overwritten"
    Print "NEWER_WORKBOOK_GUARD_OK"
End Sub
""");
await Run("dotnet", [compiler, "ast-compile", newerSource, "-o", Path.Combine(output, "newer-version")], output);
if ((await Run("dotnet", [Path.Combine(output, "newer-version/Generated.dll")], output)).Trim() != "NEWER_WORKBOOK_GUARD_OK")
    throw new Exception("Newer-version workbook guard failed.");
var newerAfter = await File.ReadAllBytesAsync(newer);
if (!newerBefore.SequenceEqual(newerAfter)) throw new Exception("Newer-version workbook bytes changed.");
Console.WriteLine("AST_SPREADSHEET_RUNTIME_OK");
succeeded = true;
}
finally
{
    if (succeeded)
    {
        try { Directory.Delete(output, recursive: true); } catch { }
    }
}

string Copy(string name, string source, string mode)
{
    var directory = Path.Combine(output, name, mode); Directory.CreateDirectory(directory);
    var copy = Path.Combine(directory, name + ".xps"); File.Copy(source, copy); return copy;
}
async Task ComparePinnedSpreadsheetRuntime(string referenceCompilerPath)
{
    var source = Path.Combine(output, "reference-parity.xps");
    await File.WriteAllTextAsync(source, """
Sub Main()
    Dim book As New XPSpreadsheet
    Dim sheet As XPWorksheet
    Set sheet = book.AddWorksheet("Parity")
    sheet.Cell("A1").Value = "Name"
    sheet.Cell("A2").Value = "Åsa"
    sheet.Cell("B1").Value = "Value"
    sheet.Cell("B2").Value = 12.5
    sheet.Cell("C2").Formula = "=B2*2"
    Dim area As XPRange
    Set area = sheet.Range("A1:C2")
    area.Bold = True
    area.NumberFormat = "0.00"
    area.ColumnWidth = 18.5
    area.RowHeight = 24.5
    Call sheet.AutoFilter("A1:C2")
    Call book.SaveAs("reference-parity.xlsx")
    Dim reopened As New XPSpreadsheet("reference-parity.xlsx")
    Set sheet = reopened.Worksheet("Parity")
    Dim values As Variant
    values = sheet.Range("A1:A2").Values
    Print "WORKBOOK=" & CStr(reopened.WorksheetCount)
    Print "SHEET=" & sheet.Name & ":" & CStr(sheet.Index) & ":" & CStr(sheet.UsedRowCount) & ":" & CStr(sheet.UsedColumnCount) & ":" & sheet.AutoFilterRange
    Print "CELLS=" & sheet.Cell("A2").Text & ":" & CStr(sheet.Cell("B2").Value) & ":" & sheet.Cell("C2").Formula
    Print "RANGE=" & area.Address & ":" & CStr(area.RowCount) & ":" & CStr(area.ColumnCount) & ":" & CStr(area.Bold) & ":" & area.NumberFormat & ":" & CStr(area.ColumnWidth) & ":" & CStr(area.RowHeight)
    Print "VALUES=" & CStr(LBound(values)) & ":" & CStr(UBound(values)) & ":" & CStr(values(1))
End Sub
""");
    var referenceDir = Path.Combine(output, "reference-parity", "pinned");
    var astDir = Path.Combine(output, "reference-parity", "ast");
    Directory.CreateDirectory(referenceDir);
    Directory.CreateDirectory(astDir);
    var referenceSource = Path.Combine(referenceDir, "reference-parity.xps");
    var astSource = Path.Combine(astDir, "reference-parity.xps");
    File.Copy(source, referenceSource);
    File.Copy(source, astSource);

    var referenceOutput = Path.Combine(referenceDir, "program");
    await Run("dotnet", [referenceCompilerPath, "compile", referenceSource, "-o", referenceOutput, "--single-file=false", "--runtime=false"], output);
    var referenceAssembly = Directory.Exists(referenceOutput)
        ? Path.Combine(referenceOutput, "Generated.dll")
        : Path.ChangeExtension(referenceOutput, ".dll");
    var referenceResult = NormalizeSpreadsheetOutput(await Run("dotnet", [referenceAssembly], referenceDir));

    var astOutput = Path.Combine(astDir, "program");
    await Run("dotnet", [compiler, "ast-compile", astSource, "-o", astOutput], output);
    var astResult = NormalizeSpreadsheetOutput(await Run("dotnet", [Path.Combine(astOutput, "Generated.dll")], astDir));
    if (!referenceResult.SequenceEqual(astResult, StringComparer.Ordinal))
        throw new Exception("Pinned 0.9.3/AST Spreadsheet observations differ. Reference: [" + string.Join(" | ", referenceResult) + "]; AST: [" + string.Join(" | ", astResult) + "]");
    Console.WriteLine("AST_SPREADSHEET_PINNED_REFERENCE_PARITY_OK");
}
static string[] NormalizeSpreadsheetOutput(string output) => output
    .Replace("\r\n", "\n", StringComparison.Ordinal)
    .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
    .Where(line => !line.StartsWith("XPScript version ", StringComparison.Ordinal))
    .ToArray();
async Task<string> RunNormalArtifact(string program, string directory)
{
    var assembly = Directory.Exists(program) ? Path.Combine(program, "Generated.dll") : Path.ChangeExtension(program, ".dll");
    var command = File.Exists(assembly) ? "dotnet" : program;
    return await Run(command, File.Exists(assembly) ? [assembly] : [], directory);
}
async Task<string> Run(string file, string[] commandArguments, string directory)
{
    var result = await Execute(file, commandArguments, directory);
    if (result.Exit != 0)
    {
        if (string.Equals(file, "dotnet", StringComparison.OrdinalIgnoreCase) &&
            commandArguments.Length >= 4 &&
            Path.GetFileName(commandArguments[0]).Equals("xpscriptc.dll", StringComparison.OrdinalIgnoreCase) &&
            commandArguments[1] is "ast-compile" or "compile")
        {
            var sourcePath = commandArguments[2];
            var debugArguments = commandArguments.Append("--debug").ToArray();
            var debugResult = await Execute(file, debugArguments, directory);
            if (debugResult.Exit == 0)
            {
                Console.WriteLine($"AST_SPREADSHEET_DEBUG_RETRY_RECOVERED source='{sourcePath}' initialExit={result.Exit}");
                Console.WriteLine("AST_SPREADSHEET_DEBUG_RETRY_INITIAL_OUTPUT_BEGIN");
                Console.WriteLine(result.Text);
                Console.WriteLine("AST_SPREADSHEET_DEBUG_RETRY_INITIAL_OUTPUT_END");
                Console.WriteLine("AST_SPREADSHEET_DEBUG_RETRY_OUTPUT_BEGIN");
                Console.WriteLine(debugResult.Text);
                Console.WriteLine("AST_SPREADSHEET_DEBUG_RETRY_OUTPUT_END");
                return debugResult.Text;
            }
            throw new Exception($"Compiler command failed ({result.Exit}) for source '{sourcePath}' (XPscript line details follow). Debug retry exit: {debugResult.Exit}.\nCommand output:\n{result.Text}\nDebug command output:\n{debugResult.Text}");
        }

        throw new Exception($"Process failed ({result.Exit}): {result.Text}");
    }
    return result.Text;
}
async Task<(int Exit, string Text)> Execute(string file, string[] commandArguments, string directory)
{
    var start = new ProcessStartInfo(file) { RedirectStandardOutput = true, RedirectStandardError = true, WorkingDirectory = directory };
    foreach (var argument in commandArguments) start.ArgumentList.Add(argument);
    using var process = Process.Start(start)!;
    var stdout = process.StandardOutput.ReadToEndAsync(); var stderr = process.StandardError.ReadToEndAsync();
    try
    {
        await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(120));
        return (process.ExitCode, await ReadOutput(stdout, stderr));
    }
    catch
    {
        TryKill(process);
        throw;
    }
}

async Task<(int Exit, string Text)> ExecuteExpectedFailure(string file, string[] commandArguments, string directory)
{
    var start = new ProcessStartInfo(file) { RedirectStandardOutput = true, RedirectStandardError = true, WorkingDirectory = directory };
    foreach (var argument in commandArguments) start.ArgumentList.Add(argument);
    using var process = Process.Start(start)!;
    var stdout = process.StandardOutput.ReadToEndAsync();
    var stderr = process.StandardError.ReadToEndAsync();
    try
    {
        await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(30));
        return (process.ExitCode, await ReadOutput(stdout, stderr));
    }
    catch (TimeoutException)
    {
        TryKill(process);
        return (-1, "Expected unsafe XLSX rejection timed out after the child reported its failure.");
    }
}

async Task<string> ReadOutput(Task<string> stdout, Task<string> stderr)
{
    try
    {
        await Task.WhenAll(stdout, stderr).WaitAsync(TimeSpan.FromSeconds(5));
        return await stdout + await stderr;
    }
    catch (TimeoutException)
    {
        return "Process output timed out after the child exited.";
    }
}

static void TryKill(Process process)
{
    try
    {
        if (!process.HasExited) process.Kill(entireProcessTree: true);
    }
    catch (InvalidOperationException) { }
    catch (System.ComponentModel.Win32Exception) { }
}
