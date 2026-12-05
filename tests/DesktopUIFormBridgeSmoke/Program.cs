using System.Text.Json;
using XPScript.Compiler;
using XPScript.UI.Desktop;

var requestJson = """
{
  "title": "Bridge smoke",
  "width": 640,
  "height": 480,
  "resizable": true,
  "fields": [
    {
      "name": "name",
      "label": "Name",
      "type": "TextField",
      "required": true,
      "value": "Kalle",
      "minLength": 2,
      "maxLength": 100,
      "minimum": null,
      "maximum": null,
      "options": []
    },
    {
      "name": "age",
      "label": "Age",
      "type": "NumberField",
      "required": false,
      "value": "42",
      "minLength": null,
      "maxLength": null,
      "minimum": 0,
      "maximum": 150,
      "options": []
    },
    {
      "name": "country",
      "label": "Country",
      "type": "Select",
      "required": true,
      "value": "SE",
      "minLength": null,
      "maxLength": null,
      "minimum": null,
      "maximum": null,
      "options": ["SE", "NO", "DK"]
    }
  ]
}
""";

var request = XpsUIDesktopRuntimeBridge.ParseRequest(requestJson);
if (request.Title != "Bridge smoke" || request.Width != 640 || request.Height != 480 || !request.Resizable)
    throw new InvalidOperationException("Desktop UIForm request metadata did not round-trip.");
if (request.Fields.Count != 3)
    throw new InvalidOperationException("Desktop UIForm field count mismatch.");
if (request.Fields[0].Name != "name" || request.Fields[0].MinLength != 2 || request.Fields[0].MaxLength != 100)
    throw new InvalidOperationException("Desktop UIForm text field metadata mismatch.");
if (request.Fields[1].Minimum != 0 || request.Fields[1].Maximum != 150)
    throw new InvalidOperationException("Desktop UIForm numeric range metadata mismatch.");
if (!request.Fields[2].Options.SequenceEqual(["SE", "NO", "DK"]))
    throw new InvalidOperationException("Desktop UIForm options metadata mismatch.");

var values = new Dictionary<string, JsonElement>(StringComparer.OrdinalIgnoreCase)
{
    ["name"] = JsonSerializer.SerializeToElement("Sven"),
    ["age"] = JsonSerializer.SerializeToElement(43m),
    ["enabled"] = JsonSerializer.SerializeToElement(true)
};
var resultJson = XpsUIDesktopRuntimeBridge.SerializeResult(new DesktopFormResult("OK", values));
using var result = JsonDocument.Parse(resultJson);
var root = result.RootElement;
if (root.GetProperty("result").GetString() != "OK")
    throw new InvalidOperationException("Desktop UIForm result mismatch.");
if (root.GetProperty("values").GetProperty("name").GetString() != "Sven")
    throw new InvalidOperationException("Desktop UIForm string result mismatch.");
if (root.GetProperty("values").GetProperty("age").ValueKind != JsonValueKind.Number || root.GetProperty("values").GetProperty("age").GetDecimal() != 43m)
    throw new InvalidOperationException("Desktop UIForm numeric result mismatch.");
if (root.GetProperty("values").GetProperty("enabled").ValueKind != JsonValueKind.True)
    throw new InvalidOperationException("Desktop UIForm Boolean result mismatch.");

var configuredOutputRoot = Environment.GetEnvironmentVariable("XPSCRIPT_TEST_OUTPUT_ROOT");
var workspaceRoot = string.IsNullOrWhiteSpace(configuredOutputRoot)
    ? Path.Combine("temptest", "sessions")
    : configuredOutputRoot;
var workspace = Path.GetFullPath(Path.Combine(workspaceRoot, "desktop-uiform-bridge-" + Guid.NewGuid().ToString("N")));
Directory.CreateDirectory(workspace);

async Task<string> GenerateAsync(string sourceText, string filename)
{
    var path = Path.Combine(workspace, filename);
    await File.WriteAllTextAsync(path, sourceText);
    return await AstCompiler.GenerateSourceAsync(path, workspace);
}

var source = """
Sub Main()
    Dim form As New UIForm("Dialog declaration")
    Dim answer As String
    Dim fileName As String
    Call ShowToast("Toast from compiler probe", "Warning", "TopLeft", 5)
    answer = ShowDialog("Save?", "Confirm", "YesNo")
    answer = ShowDialog("Environment", "Choose", "List", "Dev|Test|Prod")
    fileName = LoadFileDialog("Load", "", "JSON|*.json")
    fileName = OpenFileDialog("Open")
    fileName = SaveFileDialog("Save", "report.json", "JSON|*.json")
End Sub
""";
var generated = await GenerateAsync(source, "ui-dialog-smoke.xps");
foreach (var expected in new[]
{
    "AstCompatibilityHelpers.ShowDialog(",
    "AstCompatibilityHelpers.LoadFileDialog(",
    "AstCompatibilityHelpers.OpenFileDialog(",
    "AstCompatibilityHelpers.SaveFileDialog(",
    "AstCompatibilityHelpers.ShowToast(",
    "internal static class XPScriptUIDialogRuntime",
    "internal static class XPScriptUIDesktopAdapter"
})
{
    if (!generated.Contains(expected, StringComparison.Ordinal))
        throw new InvalidOperationException("Generated desktop dialog runtime is missing: " + expected);
}
if (!generated.Contains("public string ShowDialog()", StringComparison.Ordinal))
    throw new InvalidOperationException("UIForm.ShowDialog method declaration was incorrectly rewritten.");

var desktopDialogHostSource = File.ReadAllText(Path.Combine("src", "XPScript.UI.Desktop", "DesktopDialogHost.cs"));
if (!desktopDialogHostSource.Contains("window.ShowDialog(owner)", StringComparison.Ordinal) ||
    !desktopDialogHostSource.Contains("modalTask.GetAwaiter().GetResult()", StringComparison.Ordinal))
    throw new InvalidOperationException("Desktop standalone dialogs must use a blocking owner-modal window.");
foreach (var toastContract in new[] { "public static void ShowToast(string requestJson)", "WindowDecorations = WindowDecorations.None", "Dispatcher.UIThread.Post(() => ShowToastCore(request))", "PositionToastStack(request.Position, stack)" })
    if (!desktopDialogHostSource.Contains(toastContract, StringComparison.Ordinal))
        throw new InvalidOperationException("Desktop toast must be a separate nonblocking borderless window at its requested position: " + toastContract);
if (!desktopDialogHostSource.Contains("SizeToContent = SizeToContent.Height", StringComparison.Ordinal) ||
    !desktopDialogHostSource.Contains("RowDefinitions = new RowDefinitions(\"*,Auto\")", StringComparison.Ordinal) ||
    !desktopDialogHostSource.Contains("public int DurationSeconds { get; set; } = 5", StringComparison.Ordinal) ||
    !desktopDialogHostSource.Contains("foreach (var window in visible.Reverse())", StringComparison.Ordinal) ||
    !desktopDialogHostSource.Contains("Math.Max(1, height - 10)", StringComparison.Ordinal) ||
    !desktopDialogHostSource.Contains("area.Bottom - height - offset", StringComparison.Ordinal) ||
    !desktopDialogHostSource.Contains("screen.Scaling", StringComparison.Ordinal))
    throw new InvalidOperationException("Desktop dialogs must size to their content, keep actions at the bottom, and default toast duration to five seconds.");
var androidHostSource = File.ReadAllText(Path.Combine("src", "XPScript.Compiler", "AndroidUIHostSource.cs"));
var browserHostSource = File.ReadAllText(Path.Combine("src", "XPScript.UI.Browser", "BrowserFormHost.cs"));
var webToastSource = File.ReadAllText(Path.Combine("src", "XPScript.Web.Runtime", "XpsUIWebRuntimeBridge.cs"));
if (!androidHostSource.Contains("toast.ZIndex = Interlocked.Increment(ref _toastSequence)", StringComparison.Ordinal) ||
    !androidHostSource.Contains("region.Children.Insert(0, toast)", StringComparison.Ordinal) ||
    !androidHostSource.Contains("region.Children.Add(toast)", StringComparison.Ordinal) ||
    !browserHostSource.Contains("PrependChild(region, toast)", StringComparison.Ordinal) ||
    !browserHostSource.Contains("AppendChild(region, toast)", StringComparison.Ordinal) ||
    !webToastSource.Contains("else region.prepend(toast)", StringComparison.Ordinal) ||
    !webToastSource.Contains("region.appendChild(toast)", StringComparison.Ordinal) ||
    !webToastSource.Contains("marginTop':'marginBottom", StringComparison.Ordinal) ||
    !browserHostSource.Contains("margin-top:-18px", StringComparison.Ordinal) ||
    !browserHostSource.Contains("margin-bottom:-18px", StringComparison.Ordinal) ||
    !androidHostSource.Contains("BoxShadow = new BoxShadows", StringComparison.Ordinal) ||
    !desktopDialogHostSource.Contains("BoxShadow = new BoxShadows", StringComparison.Ordinal))
    throw new InvalidOperationException("Toast placement and 10-pixel overlap must use the same newest-at-corner stack order on desktop, Android, WebUI and Browser-WASM.");
var desktopFormHostSource = File.ReadAllText(Path.Combine("src", "XPScript.UI.Desktop", "DesktopFormHost.cs"));
var desktopRequestSource = File.ReadAllText(Path.Combine("src", "XPScript.Compiler", "UIExtensionDesktopRuntimeSource.cs"));
var dialogRuntimeSource = File.ReadAllText(Path.Combine("src", "XPScript.Compiler", "UIDialogRuntimeSource.cs"));
var browserToastHostSource = File.ReadAllText(Path.Combine("src", "XPScript.UI.Browser", "BrowserFormHost.cs"));
var androidToastHostSource = File.ReadAllText(Path.Combine("src", "XPScript.Compiler", "AndroidUIHostSource.cs"));
if (!dialogRuntimeSource.Contains("ShowToast(message, \"Normal\", \"TopRight\", 5)", StringComparison.Ordinal) ||
    !browserToastHostSource.Contains("public int DurationSeconds { get; set; } = 5", StringComparison.Ordinal) ||
    !androidToastHostSource.Contains("? seconds : 5", StringComparison.Ordinal))
    throw new InvalidOperationException("Toast defaults must expire after five seconds across desktop, WebUI, Browser-WASM and Android.");
if (!desktopFormHostSource.Contains("window.Background = Brush.Parse(request.Background)", StringComparison.Ordinal) ||
    !desktopRequestSource.Contains("background = form.Background", StringComparison.Ordinal))
    throw new InvalidOperationException("Desktop UIForm background must reach both the form window and active-toast runtime request.");

var desktopLifecycleHostSource = File.ReadAllText(Path.Combine("src", "XPScript.UI.Desktop", "DesktopFormLifecycleHost.cs"));
var desktopIconSource = File.ReadAllText(Path.Combine("src", "XPScript.UI.Desktop", "DesktopWindowIcon.cs"));
if (!desktopFormHostSource.Contains("Icon = DesktopWindowIcon.Load(request.ApplicationIcon)", StringComparison.Ordinal) ||
    !desktopLifecycleHostSource.Contains("Icon = DesktopWindowIcon.Load(Read(root, \"applicationIcon\", string.Empty))", StringComparison.Ordinal) ||
    !desktopIconSource.Contains("new WindowIcon(candidate)", StringComparison.Ordinal))
    throw new InvalidOperationException("Application.Icon must be applied to desktop modal and modeless UIForm windows.");
foreach (var layoutContract in new[]
{
    "var formLayout = new Grid();",
    "formLayout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Star });",
    "var scroll = new ScrollViewer { Content = panel };",
    "Grid.SetRow(footer, 1);",
    "Content = formLayout"
})
{
    if (!desktopFormHostSource.Contains(layoutContract, StringComparison.Ordinal) ||
        !desktopLifecycleHostSource.Contains(layoutContract, StringComparison.Ordinal))
        throw new InvalidOperationException("Desktop UIForm must keep its action footer anchored while fields scroll: " + layoutContract);
}

var multiWindowSource = """
Sub Main()
    Dim first As New UIForm("First", 480, 320, True)
    Dim second As New UIForm("Second", 480, 320, True)
    Call first.Show(False)
    Call second.Show(False)
End Sub
""";
var generatedMultiWindow = await GenerateAsync(multiWindowSource, "uiform-multiwindow-smoke.xps");
foreach (var expected in new[]
{
    "public void Show() => Show(false);",
    "public void Show(object? modalValue)",
    "public void Close()",
    "private readonly string _instanceId = Guid.NewGuid().ToString(\"N\")",
    "XPScriptUIDesktopAdapter.Show(this, _fields, _data, ApplyDesktopValue, ApplyDesktopValues);",
    "XPScriptUIDesktopAdapter.Close(_instanceId);"
})
{
    if (!generatedMultiWindow.Contains(expected, StringComparison.Ordinal))
        throw new InvalidOperationException("Generated modeless UIForm lifecycle is missing: " + expected);
}

var applicationHostType = typeof(DesktopFormHost).Assembly.GetType("XPScript.UI.Desktop.DesktopApplicationHost", throwOnError: false);
if (applicationHostType is null ||
    applicationHostType.GetMethod("EnsureStarted", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static) is null ||
    applicationHostType.GetMethod("SetProcessKeepAlive", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static) is null)
    throw new InvalidOperationException("Desktop modeless UI dispatcher host is missing its lifecycle API.");

var listSource = """
Sub Main()
    Dim rows As New XPJsonArray
    Dim row As New XPJsonObject
    Dim list As New UIListView("Customers")
    Call row.Set("id", "1001")
    Call row.Set("name", "Kalle")
    Call rows.Add(row)
    Call list.BindData(rows)
    Call list.AddColumn("name", "Name")
    Call list.SetKeyField("id")
End Sub
""";
var generatedList = await GenerateAsync(listSource, "ui-list-smoke.xps");
foreach (var expected in new[]
{
    "internal static class XPScriptUIList",
    "internal sealed class XPScriptUIListView",
    "XPScriptUIList.CreateListView("
})
{
    if (!generatedList.Contains(expected, StringComparison.Ordinal))
        throw new InvalidOperationException("Generated UIListView runtime is missing: " + expected);
}

Console.WriteLine("DESKTOP_UIFORM_BRIDGE_OK");
Console.WriteLine("DESKTOP_DIALOG_TRANSPILE_OK");
Console.WriteLine("DESKTOP_UIFORM_MULTIWINDOW_TRANSPILE_OK");
Console.WriteLine("DESKTOP_UILISTVIEW_TRANSPILE_OK");
