using System.Reflection;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

var sourceRoot = new DirectoryInfo(AppContext.BaseDirectory);
while (sourceRoot is not null && !File.Exists(Path.Combine(sourceRoot.FullName, "MauiWindowLifecycleProbe.csproj"))) sourceRoot = sourceRoot.Parent;
var repoRoot = sourceRoot?.Parent?.Parent ?? throw new InvalidOperationException("Repository root not found for MAUI window lifecycle probe.");
var host = File.ReadAllText(Path.Combine(repoRoot.FullName, "src", "XPScript.Compiler", "MauiWindowsProgramSource.cs"));

static string ExtractMethod(string source, string signature)
{
    var start = source.IndexOf(signature, StringComparison.Ordinal);
    var open = start < 0 ? -1 : source.IndexOf('{', start);
    var depth = 0;
    var end = open;
    for (; end >= 0 && end < source.Length; end++)
    {
        if (source[end] == '{') depth++;
        else if (source[end] == '}' && --depth == 0) { end++; break; }
    }
    if (start < 0 || depth != 0) throw new InvalidOperationException("Production MAUI lifecycle method was not found or did not close: " + signature);
    return source[start..end];
}

var completeDialog = ExtractMethod(host, "    internal static void CompleteDialogWhenWindowDestroyed(")
    .Replace("internal static void CompleteDialogWhenWindowDestroyed", "public static void CompleteDialogWhenWindowDestroyed", StringComparison.Ordinal);
var completeDialogs = ExtractMethod(host, "    internal static void CompletePendingDialogs(")
    .Replace("internal static void CompletePendingDialogs", "public static void CompletePendingDialogs", StringComparison.Ordinal);
var shutdown = ExtractMethod(host, "    internal static void ShutdownFormWindows(")
    .Replace("internal static void ShutdownFormWindows", "public static void ShutdownFormWindows", StringComparison.Ordinal);
var closeRegistered = ExtractMethod(host, "    internal static void CloseRegisteredWindows(")
    .Replace("internal static void CloseRegisteredWindows", "public static void CloseRegisteredWindows", StringComparison.Ordinal);
var probeSource = "using System; using System.Linq; using System.Collections.Generic; using System.Threading.Tasks; " +
    "namespace Microsoft.Maui.Controls { public sealed class Window { public event EventHandler? Destroying; public int CloseCount { get; private set; } public void Close() { CloseCount++; Destroying?.Invoke(this, EventArgs.Empty); } } } " +
    "public static class Probe { private static int _formWindowHostClosed; " + completeDialog + " " + completeDialogs + " " + closeRegistered + " " + shutdown +
    " public static string Verify() { var completion = new TaskCompletionSource<string>(); var dialog = new Microsoft.Maui.Controls.Window(); CompleteDialogWhenWindowDestroyed(dialog, completion); dialog.Close(); if (!completion.Task.IsCompletedSuccessfully || completion.Task.Result != \"{\\\"result\\\":\\\"Cancel\\\"}\") throw new Exception(\"Closing a dialog window did not resolve ShowDialog with Cancel.\"); var children = new[] { new Microsoft.Maui.Controls.Window(), new Microsoft.Maui.Controls.Window(), new Microsoft.Maui.Controls.Window() }; var completions = new Dictionary<Guid, TaskCompletionSource<string>> { [Guid.NewGuid()] = new(), [Guid.NewGuid()] = new(), [Guid.NewGuid()] = new() }; ShutdownFormWindows(completions, children, window => window.Close()); if (completions.Values.Any(pending => !pending.Task.IsCompletedSuccessfully || pending.Task.Result != \"{\\\"result\\\":\\\"Cancel\\\"}\")) throw new Exception(\"Main-window shutdown did not complete every open or pending modal waiter as Cancel.\"); if (children.Any(window => window.CloseCount != 1)) throw new Exception(\"Closing the main window did not close every registered subwindow exactly once.\"); return \"AST_MAUI_DIALOG_CLOSE_AND_MAIN_WINDOW_CHILD_SHUTDOWN_OK\"; } }";
var syntax = CSharpSyntaxTree.ParseText(probeSource);
var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator).Select(path => MetadataReference.CreateFromFile(path));
var compilation = CSharpCompilation.Create("MauiWindowLifecycleProbe" + Guid.NewGuid().ToString("N"), [syntax], references,
    new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));
using var image = new MemoryStream();
var emit = compilation.Emit(image);
if (!emit.Success) throw new InvalidOperationException(string.Join(Environment.NewLine, emit.Diagnostics));
var result = (string)Assembly.Load(image.ToArray()).GetType("Probe")!.GetMethod("Verify")!.Invoke(null, null)!;
if (!host.Contains("window.Destroying += (_, _) => XPScript.MauiWindows.XpsMauiFormHost.CloseAllFormWindows();", StringComparison.Ordinal))
    throw new InvalidOperationException("MAUI main window is not wired to close registered form windows.");
if (!host.Contains("ConcurrentDictionary<Guid, TaskCompletionSource<string>> DialogCompletions", StringComparison.Ordinal) || !host.Contains("var completionId = Guid.NewGuid();", StringComparison.Ordinal) || !host.Contains("DialogCompletions[completionId] = completion;", StringComparison.Ordinal) || !host.Contains("DialogCompletions.TryRemove(completionId, out _);", StringComparison.Ordinal) || !host.Contains("ShutdownFormWindows(DialogCompletions, FormWindows.Values, window =>", StringComparison.Ordinal) || !host.Contains("if (completion.Task.IsCompleted) return;", StringComparison.Ordinal) || !host.Contains("if (System.Threading.Volatile.Read(ref _formWindowHostClosed) != 0) return;", StringComparison.Ordinal) || !host.Contains("return completion.Task.GetAwaiter().GetResult();", StringComparison.Ordinal))
    throw new InvalidOperationException("MAUI main-window close does not release pending dialog calls.");
var adapter = File.ReadAllText(Path.Combine(repoRoot.FullName, "src", "XPScript.Compiler", "MauiWindowsIntegration.cs"));
if (!adapter.Contains("field.Type == \"ListView\" && field.Sortable", StringComparison.Ordinal) || !adapter.Contains("field.Type == \"ListView\" && field.FilterEnabled", StringComparison.Ordinal)) throw new InvalidOperationException("MAUI request omitted embedded ListView sorting/filter flags.");
if (!host.Contains("new Entry { Placeholder = \"Filter\", IsVisible = _filterEnabled", StringComparison.Ordinal) || !host.Contains("rows.Where(row => row.Cells.Any(cell => cell.Contains(_filterText", StringComparison.Ordinal) || !host.Contains("rows.OrderBy(row => row.Cells[columnIndex]", StringComparison.Ordinal) || !host.Contains("listView.SetSortable(sortable.GetBoolean())", StringComparison.Ordinal) || !host.Contains("listView.SetFilterEnabled(filterEnabled.GetBoolean())", StringComparison.Ordinal)) throw new InvalidOperationException("MAUI embedded ListView sorting/filtering or reactive property updates are missing.");
Console.WriteLine(result);
