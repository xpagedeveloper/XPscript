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
if (!host.Contains("new Entry { Placeholder = \"Filter\", IsVisible = _filterEnabled", StringComparison.Ordinal) || !host.Contains("rows = rows.Where(row => MatchesFilter(row, filterText));", StringComparison.Ordinal) || !host.Contains("Comparer<string>.Create((left, right) =>", StringComparison.Ordinal) || !host.Contains("if (!value) _filter.Text = _filterText = string.Empty;", StringComparison.Ordinal) || !host.Contains("listView.SetSortable(sortable.GetBoolean())", StringComparison.Ordinal) || !host.Contains("listView.SetFilterEnabled(filterEnabled.GetBoolean())", StringComparison.Ordinal)) throw new InvalidOperationException("MAUI embedded ListView sorting/filtering or reactive property updates are missing.");
var comparator = ExtractMethod(host, "        private static int CompareValues(string left, string right)").Replace("private static int CompareValues", "public static int CompareValues", StringComparison.Ordinal);
var sortProbe = CSharpSyntaxTree.ParseText("using System; using System.Linq; using System.Collections.Generic; public static class SortProbe { " + comparator + " public static string Verify() { var compare = Comparer<string>.Create((left, right) => CompareValues(left, right)); var values = new[] { \"10\", \"2\", \"02\" }.Select((value, index) => (value, index)).OrderBy(item => item.value, compare).ThenBy(item => item.index).Select(item => item.value).ToArray(); var descending = new[] { \"10\", \"2\", \"02\" }.Select((value, index) => (value, index)).OrderBy(item => item.value, Comparer<string>.Create((left, right) => CompareValues(right, left))).ThenBy(item => item.index).Select(item => item.value).ToArray(); if (!values.SequenceEqual(new[] { \"2\", \"02\", \"10\" }) || !descending.SequenceEqual(new[] { \"10\", \"2\", \"02\" }) || CompareValues(\"false\", \"true\") >= 0 || CompareValues(\"2025-01-01\", \"2026-01-01\") >= 0 || CompareValues(\"alpha\", \"Beta\") >= 0) throw new Exception(\"MAUI UIListView typed sort behavior does not match desktop numeric, boolean, date and text ordering.\"); return \"AST_MAUI_LISTVIEW_TYPED_SORT_OK\"; } }");
var sortCompilation = CSharpCompilation.Create("MauiListViewSortProbe" + Guid.NewGuid().ToString("N"), [sortProbe], references, new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
using var sortImage = new MemoryStream();
var sortEmit = sortCompilation.Emit(sortImage);
if (!sortEmit.Success) throw new InvalidOperationException(string.Join(Environment.NewLine, sortEmit.Diagnostics));
var sortResult = (string)Assembly.Load(sortImage.ToArray()).GetType("SortProbe")!.GetMethod("Verify")!.Invoke(null, null)!;
Console.WriteLine(sortResult);
var matchesFilter = ExtractMethod(host, "        private static bool MatchesFilter(MauiListRow row, string filterText)");
var matchesBody = matchesFilter.IndexOf("=>", StringComparison.Ordinal);
var matchesTerminator = matchesFilter.IndexOf(';', matchesBody);
if (matchesBody < 0 || matchesTerminator < 0) throw new InvalidOperationException("Production MAUI filter matcher body was not found.");
matchesFilter = matchesFilter[..(matchesTerminator + 1)].Replace("private static bool MatchesFilter", "public static bool MatchesFilter", StringComparison.Ordinal);
var normalizeFilterText = ExtractMethod(host, "        private static string NormalizeFilterText(string filterText)");
var normalizeBody = normalizeFilterText.IndexOf("=>", StringComparison.Ordinal);
var normalizeTerminator = normalizeFilterText.IndexOf(';', normalizeBody);
if (normalizeBody < 0 || normalizeTerminator < 0) throw new InvalidOperationException("Production MAUI filter normalization body was not found.");
normalizeFilterText = normalizeFilterText[..(normalizeTerminator + 1)].Replace("private static string NormalizeFilterText", "public static string NormalizeFilterText", StringComparison.Ordinal);
var filterProbe = CSharpSyntaxTree.ParseText("using System; using System.Linq; public sealed class MauiListRow(string[] cells) { public string[] Cells { get; } = cells; } public static class FilterProbe { " + matchesFilter + " " + normalizeFilterText + " public static string Verify() { var row = new MauiListRow(new[] { \"South America\", \"Active\" }); if (!MatchesFilter(row, NormalizeFilterText(\"south\")) || !MatchesFilter(row, NormalizeFilterText(\" America \")) || MatchesFilter(row, NormalizeFilterText(\"north\"))) throw new Exception(\"MAUI UIListView filter should match case-insensitively after the query is normalized.\"); return \"AST_MAUI_LISTVIEW_FILTER_TRIM_RUNTIME_OK\"; } }");
var filterCompilation = CSharpCompilation.Create("MauiListViewFilterProbe" + Guid.NewGuid().ToString("N"), [filterProbe], references, new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
using var filterImage = new MemoryStream();
var filterEmit = filterCompilation.Emit(filterImage);
if (!filterEmit.Success) throw new InvalidOperationException(string.Join(Environment.NewLine, filterEmit.Diagnostics));
var filterResult = (string)Assembly.Load(filterImage.ToArray()).GetType("FilterProbe")!.GetMethod("Verify")!.Invoke(null, null)!;
if (!host.Contains("var filterText = NormalizeFilterText(_filterText);", StringComparison.Ordinal) || !host.Contains("rows = rows.Where(row => MatchesFilter(row, filterText));", StringComparison.Ordinal))
    throw new InvalidOperationException("MAUI UIListView does not trim filter input before matching rows.");
Console.WriteLine(filterResult);
var fileFieldStart = host.IndexOf("    private sealed class FileFieldView : VerticalStackLayout", StringComparison.Ordinal);
var fileFieldEnd = host.IndexOf("    private sealed class CameraPreviewFieldView", fileFieldStart, StringComparison.Ordinal);
if (fileFieldStart < 0 || fileFieldEnd < 0) throw new InvalidOperationException("Production MAUI FileField class was not found.");
var fileFieldSource = host[fileFieldStart..fileFieldEnd];
if (!fileFieldSource.Contains("ValueChanged?.Invoke();", StringComparison.Ordinal))
    throw new InvalidOperationException("MAUI FileField does not dispatch a value change after a successful file selection.");
var chooseFilesStart = fileFieldSource.IndexOf("        private async Task ChooseFilesAsync()", StringComparison.Ordinal);
var chooseFilesEnd = fileFieldSource.IndexOf("        private static bool AcceptsFile", chooseFilesStart, StringComparison.Ordinal);
if (chooseFilesStart < 0 || chooseFilesEnd < 0) throw new InvalidOperationException("Production MAUI FileField selection method was not found.");
var chooseFiles = fileFieldSource[chooseFilesStart..chooseFilesEnd];
var updatePosition = chooseFiles.IndexOf("_files.AddRange(parsed);", StringComparison.Ordinal);
var dispatchPosition = chooseFiles.IndexOf("ValueChanged?.Invoke();", StringComparison.Ordinal);
var cancelPosition = chooseFiles.IndexOf("if (picked is null) return;", StringComparison.Ordinal);
var catchPosition = chooseFiles.IndexOf("catch (Exception exception)", StringComparison.Ordinal);
if (updatePosition < 0 || dispatchPosition <= updatePosition || cancelPosition < 0 || cancelPosition > updatePosition || catchPosition <= dispatchPosition)
    throw new InvalidOperationException("MAUI FileField must dispatch once after storing a successful selection while cancellation and rejected selection remain callback-free.");
Console.WriteLine("AST_MAUI_FILEFIELD_CHANGE_DISPATCH_RUNTIME_OK");
var normalizeFiles = ExtractMethod(host, "        private static JsonElement[] NormalizeFiles(JsonElement value, bool multiple)")
    .Replace("private static JsonElement[] NormalizeFiles", "public static JsonElement[] NormalizeFiles", StringComparison.Ordinal);
var fileNormalizeProbe = CSharpSyntaxTree.ParseText("using System; using System.Linq; using System.Text.Json; public static class FileNormalizeProbe { " + normalizeFiles + " public static string Verify() { using var document = JsonDocument.Parse(\"[{\\\"fileName\\\":\\\"one.txt\\\"},{\\\"fileName\\\":\\\"two.txt\\\"}]\"); var values = document.RootElement; var single = NormalizeFiles(values, false); var many = NormalizeFiles(values, true); using var emptyDocument = JsonDocument.Parse(\"null\"); var empty = NormalizeFiles(emptyDocument.RootElement, true); if (single.Length != 1 || single[0].GetProperty(\"fileName\").GetString() != \"one.txt\" || many.Length != 2 || empty.Length != 0) throw new Exception(\"MAUI FileField did not normalize single, multiple and empty values correctly.\"); return \"AST_MAUI_FILEFIELD_REACTIVE_VALUES_RUNTIME_OK\"; } }");
var fileNormalizeCompilation = CSharpCompilation.Create("MauiFileFieldNormalizeProbe" + Guid.NewGuid().ToString("N"), [fileNormalizeProbe], references, new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
using var fileNormalizeImage = new MemoryStream();
var fileNormalizeEmit = fileNormalizeCompilation.Emit(fileNormalizeImage);
if (!fileNormalizeEmit.Success) throw new InvalidOperationException(string.Join(Environment.NewLine, fileNormalizeEmit.Diagnostics));
var fileNormalizeResult = (string)Assembly.Load(fileNormalizeImage.ToArray()).GetType("FileNormalizeProbe")!.GetMethod("Verify")!.Invoke(null, null)!;
if (!fileFieldSource.Contains("SetFiles(field.Value);", StringComparison.Ordinal) || !host.Contains("if (editor is FileFieldView fileField) { fileField.SetFiles(value); return; }", StringComparison.Ordinal))
    throw new InvalidOperationException("MAUI FileField initial and reactive values do not update through SetFiles.");
Console.WriteLine(fileNormalizeResult);
var cameraClassStart = host.IndexOf("    private sealed class CameraPreviewFieldView", StringComparison.Ordinal);
var cameraClassEnd = host.IndexOf("    internal static double NormalizeProgress", cameraClassStart, StringComparison.Ordinal);
if (cameraClassStart < 0 || cameraClassEnd < 0) throw new InvalidOperationException("Production MAUI CameraPreview class was not found.");
var cameraClass = host[cameraClassStart..cameraClassEnd];
var setPath = ExtractMethod(cameraClass, "        public void SetPath(string value)")
    .Replace("public void SetPath", "public void SetPath", StringComparison.Ordinal);
var cameraProbe = CSharpSyntaxTree.ParseText("using System; public sealed class Label { public string Text { get; set; } = string.Empty; public bool IsVisible { get; set; } } public sealed class CameraProbe { public string Value { get; private set; } = \"old.png\"; private readonly Label _path = new() { Text = \"old.png\" }; private readonly Label _error = new() { Text = \"picker failed\", IsVisible = true }; " + setPath + " public static string Verify() { var probe = new CameraProbe(); probe.SetPath(\"C:\\\\Images\\\\new.png\"); if (probe.Value != \"C:\\\\Images\\\\new.png\" || probe._path.Text != probe.Value || probe._error.IsVisible || probe._error.Text.Length != 0) throw new Exception(\"MAUI CameraPreview reactive path did not update its value and label or clear stale error.\"); probe.SetPath(string.Empty); if (probe.Value.Length != 0 || probe._path.Text.Length != 0) throw new Exception(\"MAUI CameraPreview could not clear a reactive path.\"); return \"AST_MAUI_CAMERAPREVIEW_REACTIVE_PATH_RUNTIME_OK\"; } }");
var cameraCompilation = CSharpCompilation.Create("MauiCameraPreviewPathProbe" + Guid.NewGuid().ToString("N"), [cameraProbe], references, new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
using var cameraImage = new MemoryStream();
var cameraEmit = cameraCompilation.Emit(cameraImage);
if (!cameraEmit.Success) throw new InvalidOperationException(string.Join(Environment.NewLine, cameraEmit.Diagnostics));
var cameraResult = (string)Assembly.Load(cameraImage.ToArray()).GetType("CameraProbe")!.GetMethod("Verify")!.Invoke(null, null)!;
if (!host.Contains("if (editor is CameraPreviewFieldView cameraPreview) { cameraPreview.SetPath(text); return; }", StringComparison.Ordinal))
    throw new InvalidOperationException("MAUI CameraPreview reactive values are not applied through SetPath.");
Console.WriteLine(cameraResult);

var visibilityMethod = ExtractMethod(host, "    private static void ApplyOwnVisibleState(")
    .Replace("private static void ApplyOwnVisibleState", "public static void ApplyOwnVisibleState", StringComparison.Ordinal);
var stateStart = host.IndexOf("    private sealed class EnabledState(", StringComparison.Ordinal);
var stateOpen = host.IndexOf('{', stateStart);
var stateDepth = 0;
var stateEnd = stateOpen;
for (; stateEnd < host.Length; stateEnd++)
{
    if (host[stateEnd] == '{') stateDepth++;
    else if (host[stateEnd] == '}' && --stateDepth == 0) { stateEnd++; break; }
}
if (stateStart < 0 || stateDepth != 0) throw new InvalidOperationException("MAUI visibility state holder was not found or did not close.");
var stateClass = host[stateStart..stateEnd].Replace("private sealed class EnabledState(", "public sealed class EnabledState(", StringComparison.Ordinal);
var focusPropertiesClass = ExtractMethod(host, "    private sealed class FocusProperties(")
    .Replace("private sealed class FocusProperties(", "public sealed class FocusProperties(", StringComparison.Ordinal);
var visibilitySource = "using System; using System.Collections.Generic; using System.Linq; namespace MauiVisibilityProbe { " + focusPropertiesClass +
    "public sealed class FormRequest { public FormField[] Fields { get; set; } = Array.Empty<FormField>(); public FormGrid[] Grids { get; set; } = Array.Empty<FormGrid>(); public FormButton[] Buttons { get; set; } = Array.Empty<FormButton>(); public FormTab[] Tabs { get; set; } = Array.Empty<FormTab>(); public string ActiveTab { get; set; } = string.Empty; } public sealed class FormField { public string Name { get; set; } = string.Empty; public string ParentId { get; set; } = string.Empty; public string TabName { get; set; } = string.Empty; } public sealed class FormGrid { public string Id { get; set; } = string.Empty; public string ParentId { get; set; } = string.Empty; public string TabName { get; set; } = string.Empty; } public sealed class FormButton { public string Name { get; set; } = string.Empty; public string ParentId { get; set; } = string.Empty; public string TabName { get; set; } = string.Empty; } public sealed class FormTab { public string Name { get; set; } = string.Empty; } public class View { public bool IsEnabled { get; set; } public bool IsVisible { get; set; } = true; } public class Button : View { } public class Grid : View { } " + stateClass +
    " public static class Host { " + visibilityMethod + " } public static class Probe { public static bool[] Verify() { var child = new View(); var hiddenChild = new View(); var container = new View(); var button = new Button(); var outer = new Grid(); var inner = new Grid(); var state = new EnabledState(new FormRequest(),new Dictionary<string,View>{{\"field\",child},{\"hiddenField\",hiddenChild}},new Dictionary<string,View>{{\"field\",container},{\"hiddenField\",new View()}},new Dictionary<string,Button>{{\"button\",button}},new Dictionary<string,Grid>{{\"outer\",outer},{\"inner\",inner}},new Dictionary<string,Grid>(),new Dictionary<string,bool>(),new Dictionary<string,bool>(),new Dictionary<string,bool>(),new Dictionary<string,bool>{{\"field\",true},{\"hiddenField\",false}},new Dictionary<string,bool>{{\"button\",true}},new Dictionary<string,bool>{{\"outer\",true},{\"inner\",true}},new Dictionary<string,string>{{\"field\",\"inner\"},{\"hiddenField\",\"inner\"}},new Dictionary<string,string>{{\"button\",\"inner\"}},new Dictionary<string,string>{{\"inner\",\"outer\"}},new Dictionary<string,string>{{\"field\",\"field-id\"},{\"hiddenField\",\"hidden-field-id\"}},new Dictionary<string,bool>(),new Dictionary<string,FocusProperties>{{\"field\",new FocusProperties(true,true,false,0)},{\"hiddenField\",new FocusProperties(true,true,false,2)}},new Dictionary<string,FocusProperties>{{\"button\",new FocusProperties(true,true,false,1)}},new Dictionary<string,View>{{\"field\",child},{\"hiddenField\",hiddenChild},{\"button\",button}}); Host.ApplyOwnVisibleState(state); var initial = child.IsVisible && !hiddenChild.IsVisible && button.IsVisible && inner.IsVisible; state.GridOwnVisible[\"outer\"] = false; Host.ApplyOwnVisibleState(state); var hidden = !child.IsVisible && !hiddenChild.IsVisible && !button.IsVisible && !inner.IsVisible && !outer.IsVisible; state.FieldOwnVisible[\"field\"] = false; state.ButtonOwnVisible[\"button\"] = false; state.GridOwnVisible[\"outer\"] = true; Host.ApplyOwnVisibleState(state); var ownHidden = !child.IsVisible && !hiddenChild.IsVisible && !button.IsVisible && inner.IsVisible && outer.IsVisible; state.FieldOwnVisible[\"field\"] = true; state.ButtonOwnVisible[\"button\"] = true; Host.ApplyOwnVisibleState(state); var restored = child.IsVisible && !hiddenChild.IsVisible && container.IsVisible && button.IsVisible && inner.IsVisible && outer.IsVisible; return new[]{initial,hidden,ownHidden,restored}; } } }";
var visibilitySyntax = CSharpSyntaxTree.ParseText(visibilitySource);
var visibilityCompilation = CSharpCompilation.Create("MauiVisibilityStateProbe" + Guid.NewGuid().ToString("N"), [visibilitySyntax], references,
    new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));
using var visibilityImage = new MemoryStream();
var visibilityEmit = visibilityCompilation.Emit(visibilityImage);
if (!visibilityEmit.Success) throw new InvalidOperationException(string.Join(Environment.NewLine, visibilityEmit.Diagnostics));
var visibilityResults = (bool[])Assembly.Load(visibilityImage.ToArray()).GetType("MauiVisibilityProbe.Probe")!.GetMethod("Verify")!.Invoke(null, null)!;
if (!visibilityResults.All(value => value)) throw new InvalidOperationException("MAUI inherited visibility transitions failed: " + string.Join(",", visibilityResults));
Console.WriteLine("AST_MAUI_INHERITED_VISIBILITY_RUNTIME_OK");
Console.WriteLine(result);
