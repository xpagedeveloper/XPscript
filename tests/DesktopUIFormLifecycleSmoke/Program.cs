using System.Text.Json;
using System.Diagnostics;
using System.Reflection;
using System.Runtime.Loader;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using XPScript.Compiler;
using XPScript.UI.Desktop;

if (args.Contains("--headless-host-probe", StringComparer.Ordinal))
{
    await RunHeadlessHostProbe();
    return;
}
if (args.Contains("--headless-controls-probe", StringComparer.Ordinal))
{
    await RunHeadlessControlsProbe();
    return;
}
if (args.Contains("--headless-ast-generated", StringComparer.Ordinal))
{
    await RunHeadlessAstGeneratedProbe();
    return;
}
if (args.Contains("--headless-uilistview", StringComparer.Ordinal))
{
    await RunHeadlessUIListViewProbe();
    return;
}
if (args.Contains("--headless-uiform-custom-result", StringComparer.Ordinal))
{
    await RunHeadlessUIFormCustomResultProbe();
    return;
}
if (args.Contains("--headless-uiform-button-hotkey", StringComparer.Ordinal))
{
    await RunHeadlessUIFormButtonHotKeyProbe();
    return;
}
if (args.Contains("--headless-uiform-color-field", StringComparer.Ordinal))
{
    await RunHeadlessUIFormColorFieldProbe();
    return;
}
if (args.Contains("--headless-uiform-icon", StringComparer.Ordinal))
{
    await RunHeadlessUIFormIconProbe();
    return;
}
if (args.Contains("--headless-uiform-textarea", StringComparer.Ordinal))
{
    await RunHeadlessUIFormTextAreaProbe();
    return;
}
if (args.Contains("--headless-uiform-textarea-modal", StringComparer.Ordinal))
{
    await RunHeadlessUIFormTextAreaModalProbe();
    return;
}
if (args.Contains("--headless-uiform-decimal", StringComparer.Ordinal))
{
    await RunHeadlessUIFormDecimalProbe();
    return;
}
if (args.Contains("--headless-uiform-date-picker", StringComparer.Ordinal))
{
    await RunHeadlessUIFormDatePickerProbe();
    return;
}
if (args.Contains("--headless-uiform-lifecycle-date-time", StringComparer.Ordinal))
{
    await RunHeadlessUIFormLifecycleDateTimeProbe();
    return;
}
if (args.Contains("--headless-uiform-lifecycle-color", StringComparer.Ordinal))
{
    await RunHeadlessUIFormLifecycleColorProbe();
    return;
}
if (args.Contains("--headless-uiform-lifecycle-special-text", StringComparer.Ordinal))
{
    await RunHeadlessUIFormLifecycleSpecialTextProbe();
    return;
}
if (args.Contains("--headless-uiform-lifecycle-hidden", StringComparer.Ordinal))
{
    await RunHeadlessUIFormLifecycleHiddenProbe();
    return;
}
if (args.Contains("--headless-uiform-lifecycle-scrollview", StringComparer.Ordinal))
{
    await RunHeadlessUIFormLifecycleScrollViewProbe();
    return;
}
if (args.Contains("--headless-uiform-lifecycle-image", StringComparer.Ordinal))
{
    await RunHeadlessUIFormLifecycleImageProbe();
    return;
}
if (args.Contains("--desktop-image-bounded-download", StringComparer.Ordinal))
{
    await RunDesktopImageBoundedDownloadProbe();
    return;
}
if (args.Contains("--desktop-image-data-size-limit", StringComparer.Ordinal))
{
    RunDesktopImageDataSizeLimitProbe();
    return;
}
if (args.Contains("--headless-uiform-lifecycle-progress", StringComparer.Ordinal))
{
    await RunHeadlessUIFormLifecycleProgressProbe();
    return;
}
if (args.Contains("--headless-uiform-lifecycle-media", StringComparer.Ordinal))
{
    await RunHeadlessUIFormLifecycleMediaProbe();
    return;
}
if (args.Contains("--desktop-document-viewer-source", StringComparer.Ordinal))
{
    RunDesktopDocumentViewerSourceProbe();
    return;
}
if (args.Contains("--headless-uiform-lifecycle-file-fields", StringComparer.Ordinal))
{
    await RunHeadlessUIFormLifecycleFileFieldsProbe();
    return;
}

var parseDetachedRequest = typeof(DesktopFormLifecycleHost).GetMethod(
    "ParseDetachedRequest",
    System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)
    ?? throw new InvalidOperationException("Desktop modeless UI request detachment helper is missing.");

var detachedArguments = new object?[]
{
    "{\"instanceId\":\"detached-smoke\",\"title\":\"Detached request\",\"fields\":[]}",
    null
};

var detachedRoot = (JsonElement)(parseDetachedRequest.Invoke(null, detachedArguments)
    ?? throw new InvalidOperationException("Desktop modeless UI request was not parsed."));

if (!string.Equals(detachedArguments[1] as string, "detached-smoke", StringComparison.Ordinal))
    throw new InvalidOperationException("Desktop modeless UI request instance id was not preserved.");
if (detachedRoot.GetProperty("title").GetString() != "Detached request")
    throw new InvalidOperationException("Desktop modeless UI request remained tied to a disposed JsonDocument.");

var desktopParitySource = await File.ReadAllTextAsync(Path.Combine(
    Directory.GetCurrentDirectory(),
    "tests/DesktopUIFormLifecycleSmoke/desktop-interaction-parity.xps"));
var parityRoot = Path.Combine(
    Directory.GetCurrentDirectory(),
    "out",
    "xpscript-desktop-parity-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(parityRoot);
var paritySourcePath = Path.Combine(parityRoot, "desktop-parity.xps");
await File.WriteAllTextAsync(paritySourcePath, desktopParitySource);
var compilerPath = Path.GetFullPath(Path.Combine(
    Directory.GetCurrentDirectory(),
    "src/XPScript.Compiler/bin/Release/net10.0/xpscriptc.dll"));
if (!File.Exists(compilerPath))
    throw new InvalidOperationException("Built XPScript compiler was not found: " + compilerPath);
var astOutput = Path.Combine(parityRoot, "ast");
if (args.Contains("--ast-only", StringComparer.Ordinal))
{
    Console.WriteLine("DESKTOP_PARITY_AST_COMPILE_START");
    await RunCompiler("ast-compile", paritySourcePath, "-o", astOutput, "--single-file=false", "--runtime=false");
    Console.WriteLine("DESKTOP_PARITY_AST_COMPILE_OK");
    Console.WriteLine("DESKTOP_PARITY_AST_RUNTIME_START");
    await ProbeDesktopRuntime("AST", "dotnet", Path.Combine(astOutput, "Generated.dll"));
    Console.WriteLine("DESKTOP_PARITY_AST_RUNTIME_OK");
    return;
}
await RunCompiler("ast-compile", paritySourcePath, "-o", astOutput, "--single-file=false", "--runtime=false");
if (!Directory.Exists(astOutput) || !Directory.EnumerateFileSystemEntries(astOutput).Any())
    throw new InvalidOperationException("AST desktop fixture did not produce output.");
var astAssembly = Path.Combine(astOutput, "Generated.dll");
if (!File.Exists(astAssembly))
    throw new InvalidOperationException("Desktop parity AST output is missing Generated.dll.");
Console.WriteLine("DESKTOP_PARITY_AST_RUNTIME_START");
await ProbeDesktopRuntime("AST", "dotnet", astAssembly);
Console.WriteLine("DESKTOP_PARITY_AST_RUNTIME_OK");
Console.WriteLine("DESKTOP_AST_RUNTIME_LAUNCH_OK");

async Task<string> GenerateAsync(string sourceText, string filename)
{
    var path = Path.Combine(parityRoot, filename);
    await File.WriteAllTextAsync(path, sourceText);
    return await AstCompiler.GenerateSourceAsync(path, parityRoot);
}

var modalChildSource = """
Option Declare

Sub Main()
    Dim first As New UIForm("First form", 480, 320, True)
    Call first.AddTextField("name", "Name")
    Call first.AddButtonCallback("hello", "Klicka här", "OpenSecondForm")
    Call first.Show(True)
End Sub

Sub OpenSecondForm(evt As Variant)
    Dim secondForm As New UIForm("Second form", 480, 320, True)
    Call secondForm.AddTextField("value", "Value")
    Call secondForm.AddButtonCallback("close", "Close", "CloseSecondForm")
    Call secondForm.Show(False)
End Sub

Sub CloseSecondForm(evt As Variant)
    Call evt.Form.Close()
End Sub
""";

var generated = await GenerateAsync(modalChildSource, "uiform-modal-child-smoke.xps");
foreach (var expected in new[]
{
    "public void Show(object? modalValue)",
    "XPScriptCallbackRuntime.Invoke(",
    "XPScriptUIDesktopAdapter.Show(this, _fields, _data, ApplyDesktopValue, ApplyDesktopValues);",
    "new XPScriptUIFormEvent(this, \"button\""
})
{
    if (!generated.Contains(expected, StringComparison.Ordinal))
        throw new InvalidOperationException("Generated baseline UIForm surface is missing: " + expected);
}

Console.WriteLine("DESKTOP_UIFORM_DETACHED_REQUEST_OK");

var accessibilitySource = """
Option Declare

Sub Main()
    Dim form As New UIForm("Accessible customer")
    Dim name As Variant
    name = form.AddTextField("name", "Name")
    name.AccessibleName = "Customer name"
    name.AccessibleDescription = "Enter the full name"
    name.TabIndex = 10
    name.IsTabStop = True
    name.Focusable = True
    form.InitialFocus = "name"
    form.ValidationSummary = True
    form.FocusFirstError = True
    form.AnnounceValidationErrors = True
    Call form.SetValidationError("name", "Name is required")
    Call form.Announce("Validation failed", "Assertive")
End Sub
""";

var generatedAccessibility = await GenerateAsync(accessibilitySource, "uiform-accessibility-smoke.xps");
foreach (var expected in new[]
{
    "public string AccessibleName",
    "public int TabIndex",
    "public string InitialFocus",
    "public void FocusFirstInvalid()",
    "public void SetValidationError(object? name, object? message)",
    "public string ValidationError",
    "BuildAccessibilityAttributes(",
    "aria-invalid",
    "aria-describedby",
    "aria-live"
})
{
    if (!generatedAccessibility.Contains(expected, StringComparison.Ordinal))
        throw new InvalidOperationException("Generated UIForm accessibility surface is missing: " + expected);
}
Console.WriteLine("DESKTOP_UIFORM_ACCESSIBILITY_BASELINE_OK");

var schemaAccessibilitySource = string.Join('\n', new[]
{
    "Option Declare",
    "",
    "Sub Main()",
    "    Dim form As New UIForm(\"Schema accessibility\")",
    "    Dim data As XPJsonDocument",
    "    Dim schema As XPJsonSchema",
    "    Set data = XPJson.Parse(\"{\"\"customer\"\":{\"\"address\"\":{\"\"city\"\":\"\"\"\"}}}\")",
    "    Call form.BindData(data)",
    "    Call form.AddTextField(\"customer\", \"Customer\")",
    "    Set schema = XPJsonSchema.Parse(\"{\"\"type\"\": \"\"object\"\", \"\"properties\"\": {\"\"customer\"\": {\"\"type\"\": \"\"object\"\", \"\"properties\"\": {\"\"address\"\": {\"\"type\"\": \"\"object\"\", \"\"properties\"\": {\"\"city\"\": {\"\"minLength\"\": 2}}}}}}}}\")",
    "    Call form.SetValidationSchema(schema)",
    "    form.ValidationSummary = True",
    "End Sub"
});

var generatedSchemaAccessibility = await GenerateAsync(schemaAccessibilitySource, "uiform-schema-accessibility-smoke.xps");
foreach (var expected in new[]
{
    "var validationError = field.ValidationError.Length > 0 ? field.ValidationError : GetValidationError(field.Name);",
    "BuildAccessibilityAttributes(field, name, validationError)",
    "if (validationError.Length > 0) describedBy.Add",
    "if (validationError.Length > 0) html.Append",
    "HtmlEncode(validationError)"
})
{
    if (!generatedSchemaAccessibility.Contains(expected, StringComparison.Ordinal))
        throw new InvalidOperationException("Generated server UIForm schema validation rendering is missing: " + expected);
}

Console.WriteLine("DESKTOP_UIFORM_SCHEMA_ACCESSIBILITY_TRANSPILE_OK");

var webViewSource = """
Option Declare

Sub Main()
    Dim form As New UIForm("WebView", 960, 720, True)
    Dim browser As Variant
    browser = form.AddWebView("browser", "Browser")
    browser.Source = "https://example.com/"
    browser.UserAgent = "XPscript-WebView-Smoke"
    Call form.Show(False)
End Sub
""";

var generatedWebView = await GenerateAsync(webViewSource, "uiform-webview-smoke.xps");
foreach (var expected in new[]
{
    "public XPScriptUIField AddWebView(object? name)",
    "public string Source",
    "public string InvokeScript(object? script)",
    "public string GetCookies()",
    "XPScriptUIDesktopAdapter.WebViewCommand(_owner.InstanceId, Name, command, argument)",
    "WebViewSource",
    "WebViewUserAgent"
})
{
    if (!generatedWebView.Contains(expected, StringComparison.Ordinal))
        throw new InvalidOperationException("Generated UIForm WebView surface is missing: " + expected);
}

Console.WriteLine("DESKTOP_UIFORM_MODAL_CHILD_TRANSPILE_OK");
Console.WriteLine("DESKTOP_UIFORM_ACCESSIBILITY_TRANSPILE_OK");
Console.WriteLine("DESKTOP_UIFORM_WEBVIEW_TRANSPILE_OK");

async Task RunCompiler(params string[] arguments)
{
    var start = new ProcessStartInfo("dotnet")
    {
        WorkingDirectory = parityRoot,
        RedirectStandardOutput = true,
        RedirectStandardError = true
    };
    start.ArgumentList.Add(compilerPath);
    foreach (var argument in arguments)
        start.ArgumentList.Add(argument);
    if (arguments.Length > 0 && arguments[0].Equals("ast-compile", StringComparison.OrdinalIgnoreCase))
        start.ArgumentList.Add("--debug");
    using var process = Process.Start(start) ?? throw new InvalidOperationException("Could not start compiler.");
    var output = await process.StandardOutput.ReadToEndAsync() + await process.StandardError.ReadToEndAsync();
    await process.WaitForExitAsync();
    if (process.ExitCode != 0)
        throw new InvalidOperationException($"Desktop parity compiler invocation failed: {output}");
}

async Task ProbeDesktopRuntime(string label, string file, params string[] arguments)
{
    var launchFile = file;
    var launchArguments = arguments.ToList();
    if (File.Exists(file) && file.EndsWith(".dll", StringComparison.OrdinalIgnoreCase))
    {
        launchFile = "dotnet";
        launchArguments.Insert(0, file);
    }
    if (Directory.Exists(file))
    {
        var appHost = Directory.EnumerateFiles(file)
            .FirstOrDefault(path => !path.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) &&
                                    !path.EndsWith(".json", StringComparison.OrdinalIgnoreCase) &&
                                    !path.EndsWith(".pdb", StringComparison.OrdinalIgnoreCase));
        var generatedAssembly = Path.Combine(file, "Generated.dll");
        if (!string.IsNullOrWhiteSpace(appHost) && OperatingSystem.IsWindows())
            launchFile = appHost;
        else if (File.Exists(generatedAssembly))
        {
            launchFile = "dotnet";
            launchArguments.Insert(0, generatedAssembly);
        }
    }

    var start = new ProcessStartInfo(launchFile)
    {
        WorkingDirectory = parityRoot,
        RedirectStandardOutput = true,
        RedirectStandardError = true
    };
    foreach (var argument in launchArguments)
        start.ArgumentList.Add(argument);
    using var process = Process.Start(start) ?? throw new InvalidOperationException($"Could not start {label} desktop runtime.");
    var outputTask = process.StandardOutput.ReadToEndAsync();
    var errorTask = process.StandardError.ReadToEndAsync();
    var waitTask = process.WaitForExitAsync();
    var completed = await Task.WhenAny(waitTask, Task.Delay(TimeSpan.FromSeconds(5)));
    if (completed != waitTask && !process.HasExited)
    {
        process.Kill(entireProcessTree: true);
        await process.WaitForExitAsync();
    }
    var output = await outputTask + await errorTask;
    if (process.ExitCode != 0 && completed == waitTask)
        throw new InvalidOperationException($"{label} desktop runtime exited unexpectedly: {output}");
}

async Task RunHeadlessHostProbe()
{
    DesktopApplicationHost.TestConfigurator = builder =>
        builder.UseHeadless(new AvaloniaHeadlessPlatformOptions());

    const string instanceId = "headless-uiform-probe";
    var request = "{\"instanceId\":\"" + instanceId + "\",\"title\":\"Headless probe\",\"fields\":[{\"name\":\"name\",\"label\":\"Name\",\"type\":\"TextField\"}]}";
    DesktopApplicationHost.EnsureStarted();
    DesktopFormLifecycleHost.Show(request);
    Dispatcher.UIThread.Invoke(() =>
    {
        var window = DesktopFormLifecycleHost.GetWindowForTests(instanceId)
            ?? throw new InvalidOperationException("Headless UIForm window was not created.");
        var text = window.GetVisualDescendants().OfType<TextBox>().First();
        var close = window.GetVisualDescendants().OfType<Button>().Single(button => button.Content?.ToString() == "Close");
        text.Focus();
        window.KeyTextInput("Alice");
        if (!string.Equals(text.Text, "Alice", StringComparison.Ordinal))
            throw new InvalidOperationException("Headless UIForm text input failed.");
        close.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    });
    if (DesktopFormLifecycleHost.IsVisible(instanceId))
        throw new InvalidOperationException("Headless UIForm close action failed.");
    Console.WriteLine("HEADLESS_UIFORM_TEXT_OK");
    Console.WriteLine("HEADLESS_UIFORM_CLOSE_OK");
    DesktopApplicationHost.SetProcessKeepAlive(false);
    await Task.CompletedTask;
}

async Task RunHeadlessControlsProbe()
{
    DesktopApplicationHost.TestConfigurator = builder => builder.UseHeadless(new AvaloniaHeadlessPlatformOptions());
    var validator = typeof(DesktopFormHost).GetMethod("ValidateEditorValue", BindingFlags.NonPublic | BindingFlags.Static)
        ?? throw new InvalidOperationException("Desktop UIForm field validator was not found.");
    var validationField = new DesktopFormField("color", "Color", "ColorField", false, null, null, null, null, null, Array.Empty<DesktopFormOption>());
    var invalidColorError = validator.Invoke(null, [validationField, new TextBox { Text = "not-a-color" }])?.ToString();
    var validColorError = validator.Invoke(null, [validationField, new TextBox { Text = "#A1B2C3" }])?.ToString();
    if (string.IsNullOrEmpty(invalidColorError) || validColorError is not null)
        throw new InvalidOperationException("Desktop ColorField must reject malformed values and accept #RRGGBB values.");
    const string instanceId = "headless-controls-probe";
    var request = "{\"instanceId\":\"" + instanceId + "\",\"title\":\"Controls\",\"fields\":[" +
        "{\"name\":\"name\",\"type\":\"TextField\"}," +
        "{\"name\":\"enabled\",\"type\":\"CheckBox\"}," +
        "{\"name\":\"mode\",\"type\":\"RadioGroup\",\"options\":[\"Basic\",\"Advanced\"]}," +
        "{\"name\":\"color\",\"type\":\"Select\",\"options\":[\"Red\",\"Blue\"]}," +
        "{\"name\":\"country\",\"type\":\"ListBox\",\"options\":[\"SE\",\"NO\",\"DK\"]}," +
        "{\"name\":\"markets\",\"type\":\"MultiListBox\",\"options\":[\"EU\",\"US\",\"APAC\"]}]}";
    DesktopApplicationHost.EnsureStarted();
    var callbackEvents = new List<string>();
    DesktopFormLifecycleHost.Show(request, (eventType, value) =>
    {
        callbackEvents.Add(eventType + "=" + value);
        return "{}";
    });
    Window? controlsWindow = null;
    for (var attempt = 0; attempt < 50 && controlsWindow is null; attempt++)
    {
        await Task.Delay(20);
        controlsWindow = DesktopFormLifecycleHost.GetWindowForTests(instanceId);
    }
    Dispatcher.UIThread.Invoke(() =>
    {
        var window = controlsWindow ?? throw new InvalidOperationException("Controls window was not created.");
        var text = window.GetVisualDescendants().OfType<TextBox>().First();
        text.Text = "Alice";
        var check = window.GetVisualDescendants().OfType<CheckBox>().Single();
        check.IsChecked = true;
        check.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        var radios = window.GetVisualDescendants().OfType<RadioButton>().ToArray();
        radios.Single(x => Equals(x.Content, "Advanced")).IsChecked = true;
        var combo = window.GetVisualDescendants().OfType<ComboBox>().Single();
        combo.SelectedItem = "Blue";
        var lists = window.GetVisualDescendants().OfType<ListBox>().ToArray();
        lists[0].SelectedItem = "NO";
        lists[1].SelectedItems!.Clear();
        lists[1].SelectedItems!.Add("EU");
        lists[1].SelectedItems!.Add("APAC");
        if (text.Text != "Alice" || check.IsChecked != true || !radios.Single(x => Equals(x.Content, "Advanced")).IsChecked.GetValueOrDefault() ||
            !Equals(combo.SelectedItem, "Blue") || !Equals(lists[0].SelectedItem, "NO") || lists[1].SelectedItems!.Count != 2)
            throw new InvalidOperationException("One or more desktop control values were not applied.");
        if (!callbackEvents.Any(x => x.StartsWith("change:", StringComparison.Ordinal)))
            throw new InvalidOperationException("Desktop control callbacks were not dispatched.");
        window.Close();
    });
    Console.WriteLine("HEADLESS_CONTROLS_TEXT_OK");
    Console.WriteLine("HEADLESS_CONTROLS_CHECKBOX_OK");
    Console.WriteLine("HEADLESS_CONTROLS_RADIO_OK");
    Console.WriteLine("HEADLESS_CONTROLS_COMBO_OK");
    Console.WriteLine("HEADLESS_CONTROLS_LISTBOX_OK");
    Console.WriteLine("HEADLESS_CONTROLS_MULTILISTBOX_OK");
    Console.WriteLine("HEADLESS_CONTROLS_CALLBACKS_OK");
    DesktopApplicationHost.SetProcessKeepAlive(false);
}

async Task RunHeadlessAstGeneratedProbe()
{
    DesktopApplicationHost.TestConfigurator = builder =>
        builder.UseHeadless(new AvaloniaHeadlessPlatformOptions());

    var root = Path.Combine(Path.GetTempPath(), "xpscript-headless-ast-" + Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(root);
    var sourcePath = Path.Combine(root, "headless-ast.xps");
    await File.WriteAllTextAsync(sourcePath, "Option Declare\n\nPublic currentForm As UIForm\n\nSub Main()\n    Dim form As New UIForm(\"AST headless\", 480, 320, True)\n    Set currentForm = form\n    Dim name As New UIText(\"name\")\n    name.Label = \"Name\"\n    Dim closeButton As New UIButton(\"close\")\n    closeButton.Label = \"Close AST form\"\n    closeButton.OnClick = CloseForm\n    Call form.Add(name)\n    Call form.Add(closeButton)\n    Call form.ShowDialog()\nEnd Sub\n\nSub CloseForm(evt As UIEventObject)\n    Call evt.Form.Close()\nEnd Sub\n");
    var compilerPath = Path.GetFullPath(Path.Combine(Directory.GetCurrentDirectory(), "src/XPScript.Compiler/bin/Release/net10.0/xpscriptc.dll"));
    var output = Path.Combine(root, "ast");
    var compiler = Process.Start(new ProcessStartInfo("dotnet")
    {
        WorkingDirectory = root,
        RedirectStandardOutput = true,
        RedirectStandardError = true,
        ArgumentList = { compilerPath, "ast-compile", sourcePath, "-o", output, "--target-framework", "10", "--single-file=false", "--runtime=false", "--debug" }
    }) ?? throw new InvalidOperationException("Could not start AST compiler.");
    var compilerStdout = compiler.StandardOutput.ReadToEndAsync();
    var compilerStderr = compiler.StandardError.ReadToEndAsync();
    await compiler.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(60));
    await Task.WhenAll(compilerStdout, compilerStderr);
    var compilerOutput = await compilerStdout + await compilerStderr;
    if (compiler.ExitCode != 0) throw new InvalidOperationException("AST headless fixture compilation failed: " + compilerOutput);

    var assembly = AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.Combine(output, "Generated.dll"));
    var entryPoint = assembly.GetType("Program", throwOnError: true)!.GetMethod("Main", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)
        ?? throw new InvalidOperationException("AST generated Program.Main was not found.");
    var getDialogWindow = typeof(DesktopFormHost).GetMethod("GetWindowForTests", BindingFlags.NonPublic | BindingFlags.Static)
        ?? throw new InvalidOperationException("Desktop modal test window accessor was not found.");
    var entryTask = Task.Run(() => entryPoint.Invoke(null, entryPoint.GetParameters().Length == 0 ? null : new object?[] { Array.Empty<string>() }));
    Window? window = null;
    for (var attempt = 0; attempt < 100 && window is null; attempt++)
    {
        await Task.Delay(50);
        window = getDialogWindow.Invoke(null, null) as Window;
    }
    if (window is null)
    {
        DesktopApplicationHost.SetProcessKeepAlive(false);
        throw new InvalidOperationException("AST generated headless window was not created. " + entryTask.Exception);
    }
    Console.WriteLine("HEADLESS_AST_GENERATED_WINDOW_OK");
    var generatedForm = assembly.GetType("Program")!.GetField("currentForm", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)?.GetValue(null)
        ?? throw new InvalidOperationException("AST generated UIForm instance was not retained for focus verification.");
    generatedForm.GetType().GetMethod("Focus", BindingFlags.Instance | BindingFlags.Public, null, [typeof(object)], null)!.Invoke(generatedForm, ["name"]);
    var focusedField = generatedForm.GetType().GetProperty("FocusedField", BindingFlags.Instance | BindingFlags.Public)!.GetValue(generatedForm)?.ToString();
    if (!string.Equals(focusedField, "name", StringComparison.OrdinalIgnoreCase))
        throw new InvalidOperationException("AST generated UIForm Focus(name) did not focus the native editor.");
    Console.WriteLine("HEADLESS_AST_GENERATED_FOCUS_OK");
    var astWindowVisibleAfterClick = Dispatcher.UIThread.Invoke(() =>
    {
        var text = window.GetVisualDescendants().OfType<TextBox>().Single();
        text.Focus();
        window.KeyTextInput("Alice");
        if (!string.Equals(text.Text, "Alice", StringComparison.Ordinal))
            throw new InvalidOperationException("AST generated UIForm text input failed.");
        return window.IsVisible;
    });
    if (!astWindowVisibleAfterClick)
        throw new InvalidOperationException("AST generated UIForm closed unexpectedly after focus verification.");
    Console.WriteLine("HEADLESS_AST_GENERATED_TEXT_OK");
    Console.WriteLine("HEADLESS_AST_GENERATED_FOCUS_LIFECYCLE_OK");
    Dispatcher.UIThread.Invoke(() => window.Close());
    try
    {
        await entryTask.WaitAsync(TimeSpan.FromSeconds(5));
    }
    finally
    {
        DesktopApplicationHost.SetProcessKeepAlive(false);
    }
    Console.WriteLine("HEADLESS_AST_GENERATED_OK");
}

async Task RunHeadlessUIFormCustomResultProbe()
{
    DesktopApplicationHost.TestConfigurator = builder =>
        builder.UseHeadless(new AvaloniaHeadlessPlatformOptions());

    const string request = """{"title":"Custom result","instanceId":"custom-result","fields":[{"name":"name","label":"Name","type":"TextField","value":"Ada"}],"buttons":[{"name":"save","label":"Save","result":"save","visible":true,"enabled":true}],"showValidationErrors":false}""";
    var handlerValues = string.Empty;
    var dialogTask = Task.Run(() => DesktopFormHost.ShowDialog(request, (token, values) =>
    {
        if (token == "button:save") handlerValues = values;
        return "{}";
    }));
    Window? window = null;
    for (var attempt = 0; attempt < 100 && window is null; attempt++)
    {
        await Task.Delay(50);
        window = DesktopFormHost.GetWindowForTests();
    }
    if (window is null) throw new InvalidOperationException("Headless UIForm window was not created.");
    Dispatcher.UIThread.Invoke(() =>
    {
        var editor = window.GetVisualDescendants().OfType<TextBox>().Single(textBox => textBox.Text == "Ada");
        editor.Text = "Grace";
        var save = window.GetVisualDescendants().OfType<Button>().Single(button => button.Content?.ToString() == "Save");
        save.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    });
    var result = JsonDocument.Parse(await dialogTask.WaitAsync(TimeSpan.FromSeconds(5)));
    if (result.RootElement.GetProperty("result").GetString() != "save" ||
        result.RootElement.GetProperty("values").GetProperty("name").GetString() != "Grace" ||
        JsonDocument.Parse(handlerValues).RootElement.GetProperty("name").GetString() != "Grace")
        throw new InvalidOperationException("Custom UIForm action did not run its handler with submitted field values before returning its result.");
    DesktopApplicationHost.SetProcessKeepAlive(false);
    Console.WriteLine("HEADLESS_UIFORM_CUSTOM_RESULT_OK");
}

async Task RunHeadlessUIFormButtonHotKeyProbe()
{
    DesktopApplicationHost.TestConfigurator = builder => builder.UseHeadless(new AvaloniaHeadlessPlatformOptions());
    const string request = """{"title":"Keyboard navigation","instanceId":"hotkey-probe","fields":[{"name":"first","label":"First","type":"TextField","tabIndex":30,"value":"Ada"},{"name":"disabled","label":"Disabled","type":"TextField","tabIndex":15,"enabled":false,"value":"Skip"},{"name":"tieAnchor","label":"Tie anchor","type":"TextField","tabIndex":20,"value":"Anchor","siblingIndex":2},{"name":"tieAfterButton","label":"Tie after button","type":"TextField","tabIndex":20,"value":"Inserted","siblingIndex":4}],"buttons":[{"name":"save","label":"Save","result":"save","visible":true,"enabled":true,"tabIndex":20,"hotKey":"Ctrl+S","onClick":"SaveCustomer","siblingIndex":3}],"showValidationErrors":false}""";
    var handler = new TaskCompletionSource<(string Token, string Values)>(TaskCreationOptions.RunContinuationsAsynchronously);
    var dialogTask = Task.Run(() => DesktopFormHost.ShowDialog(request, (token, values) =>
    {
        if (token == "click:save") handler.TrySetResult((token, values));
        return "{}";
    }));
    Window? window = null;
    for (var attempt = 0; attempt < 100 && window is null; attempt++)
    {
        await Task.Delay(50);
        window = DesktopFormHost.GetWindowForTests();
    }
    if (window is null) throw new InvalidOperationException("Headless UIForm hotkey window was not created.");
    Dispatcher.UIThread.Invoke(() =>
    {
        var editor = window.GetVisualDescendants().OfType<TextBox>().Single(textBox => textBox.Text == "Ada");
        var save = window.GetVisualDescendants().OfType<Button>().Single(button => button.Content?.ToString() == "Save");
        var disabled = window.GetVisualDescendants().OfType<TextBox>().Single(textBox => textBox.Text == "Skip");
        var tieAnchor = window.GetVisualDescendants().OfType<TextBox>().Single(textBox => textBox.Text == "Anchor");
        var tieInserted = window.GetVisualDescendants().OfType<TextBox>().Single(textBox => textBox.Text == "Inserted");
        if (editor.TabIndex != 30 || disabled.TabIndex != 15 || tieAnchor.TabIndex != 20 || tieInserted.TabIndex != 20 || save.TabIndex != 20)
            throw new InvalidOperationException("UIForm TabIndex was not applied to desktop fields and buttons.");
        var ordered = DesktopFormHost.OrderTabTargets(new[]
        {
            (Target: (Control)editor, TabIndex: editor.TabIndex, Order: 5, Eligible: true),
            (Target: (Control)disabled, TabIndex: disabled.TabIndex, Order: 1, Eligible: false),
            (Target: (Control)tieAnchor, TabIndex: tieAnchor.TabIndex, Order: 2, Eligible: true),
            (Target: (Control)tieInserted, TabIndex: tieInserted.TabIndex, Order: 4, Eligible: true),
            (Target: (Control)save, TabIndex: save.TabIndex, Order: 3, Eligible: true)
        });
        if (!ordered.SequenceEqual(new Control[] { tieAnchor, save, tieInserted, editor }))
            throw new InvalidOperationException("Desktop Tab order did not sort numeric priorities, skip disabled fields, and preserve mixed field/button insertion order for equal priorities.");
        editor.Focus();
        window.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.S, KeyModifiers = KeyModifiers.Control });
        if (window.IsVisible == false)
            throw new InvalidOperationException("Ctrl+S did not dispatch the button's OnClick action while keeping the event form open.");
        window.Close();
    });
    var invoked = await handler.Task.WaitAsync(TimeSpan.FromSeconds(5));
    await dialogTask.WaitAsync(TimeSpan.FromSeconds(5));
    if (invoked.Token != "click:save")
        throw new InvalidOperationException("HotKey did not dispatch the configured button click handler.");
    DesktopApplicationHost.SetProcessKeepAlive(false);
    Console.WriteLine("HEADLESS_DESKTOP_TABINDEX_DISABLED_TIE_BUTTON_AND_HOTKEY_OK");
}

async Task RunHeadlessUIFormColorFieldProbe()
{
    DesktopApplicationHost.TestConfigurator = builder => builder.UseHeadless(new AvaloniaHeadlessPlatformOptions());
    const string request = """{"title":"Color field","width":420,"height":280,"fields":[{"name":"color","label":"Color","type":"ColorField","value":"#112233","options":[]}],"buttons":[{"name":"save","label":"Save","result":"saved","visible":true,"enabled":true}]}""";
    var dialogTask = Task.Run(() => DesktopFormHost.ShowDialog(request));
    Window? window = null;
    for (var attempt = 0; attempt < 100 && window is null; attempt++)
    {
        await Task.Delay(50);
        window = DesktopFormHost.GetWindowForTests();
    }
    if (window is null) throw new InvalidOperationException("Headless ColorField window was not created.");
    Dispatcher.UIThread.Invoke(() =>
    {
        var editor = window.GetVisualDescendants().OfType<TextBox>().Single();
        var preview = window.GetVisualDescendants().OfType<Button>().Single(button => AutomationProperties.GetName(button) == "Choose color #112233");
        preview.Focus();
        preview.RaiseEvent(new Avalonia.Input.KeyEventArgs
        {
            RoutedEvent = InputElement.KeyDownEvent,
            Key = Key.Down,
            KeyModifiers = KeyModifiers.Alt
        });
        if (window.GetVisualDescendants().OfType<Button>().All(button => AutomationProperties.GetName(button) != "Select #FF0000"))
            throw new InvalidOperationException("Desktop ColorField picker did not open from the keyboard.");
        var save = window.GetVisualDescendants().OfType<Button>().Single(button => button.Content?.ToString() == "Save");
        var swatch = window.GetVisualDescendants().OfType<Button>().First(button => AutomationProperties.GetName(button) == "Select #FF0000");
        swatch.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        if (editor.Text != "#FF0000") throw new InvalidOperationException("Desktop ColorField swatch did not update its value editor.");
        save.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    });
    using var result = JsonDocument.Parse(await dialogTask.WaitAsync(TimeSpan.FromSeconds(5)));
    if (result.RootElement.GetProperty("result").GetString() != "saved" || result.RootElement.GetProperty("values").GetProperty("color").GetString() != "#ff0000")
        throw new InvalidOperationException("Desktop ColorField did not submit the selected #RRGGBB value.");
    DesktopApplicationHost.SetProcessKeepAlive(false);
    Console.WriteLine("DESKTOP_COLORFIELD_PICKER_SUBMIT_OK");
}

async Task RunHeadlessUIFormIconProbe()
{
    DesktopApplicationHost.TestConfigurator = builder => builder.UseHeadless(new AvaloniaHeadlessPlatformOptions());
    const string instanceId = "headless-icon-probe";
    var request = "{\"instanceId\":\"" + instanceId + "\",\"title\":\"Icon\",\"fields\":[" +
        "{\"name\":\"favorite\",\"label\":\"Favorite\",\"type\":\"Icon\",\"icon\":\"star\",\"fontSize\":34,\"accessibleName\":\"Favorite marker\",\"isDisplayOnly\":true," +
        "\"focusable\":true,\"isTabStop\":true}],\"showValidationErrors\":false}";
    DesktopFormLifecycleHost.Show(request, (_, _) => string.Empty);
    Window? window = null;
    for (var attempt = 0; attempt < 50 && window is null; attempt++)
    {
        await Task.Delay(20);
        window = DesktopFormLifecycleHost.GetWindowForTests(instanceId);
    }
    Dispatcher.UIThread.Invoke(() =>
    {
        var icon = window?.GetVisualDescendants().OfType<TextBlock>().SingleOrDefault(text => text.Text == "star")
            ?? throw new InvalidOperationException("Desktop UIIcon glyph was not rendered.");
        if (icon.FontSize != 34 || icon.Focusable || icon.IsTabStop || icon.IsHitTestVisible ||
            AutomationProperties.GetName(icon) != "Favorite marker")
            throw new InvalidOperationException("Desktop UIIcon sizing, display-only focus or accessible name failed.");
        window.Close();
    });
    DesktopApplicationHost.SetProcessKeepAlive(false);
    Console.WriteLine("DESKTOP_UIFORM_ICON_DISPLAY_ONLY_OK");
}

async Task RunHeadlessUIFormTextAreaProbe()
{
    DesktopApplicationHost.TestConfigurator = builder => builder.UseHeadless(new AvaloniaHeadlessPlatformOptions());
    const string instanceId = "headless-uiform-textarea";
    const string request = "{\"instanceId\":\"headless-uiform-textarea\",\"title\":\"TextArea\",\"fields\":[" +
        "{\"name\":\"notes\",\"label\":\"Notes\",\"type\":\"TextArea\",\"value\":\"start\",\"width\":360,\"height\":144," +
        "\"fontSize\":18,\"accessibleName\":\"Meeting notes\",\"accessibleDescription\":\"Write the discussion summary\",\"focusable\":true,\"isTabStop\":true}]}";
    DesktopApplicationHost.EnsureStarted();
    DesktopFormLifecycleHost.Show(request, (_, _) => """{"fields":[{"name":"date","value":"2026-07-20"},{"name":"time","value":"09:30:00"},{"name":"meeting","value":"2026-07-20T09:30:00"},{"name":"month","value":"2026-07"}]}""");
    Window? window = null;
    for (var attempt = 0; attempt < 50 && window is null; attempt++)
    {
        await Task.Delay(20);
        window = DesktopFormLifecycleHost.GetWindowForTests(instanceId);
    }
    Dispatcher.UIThread.Invoke(() =>
    {
        var editor = window?.GetVisualDescendants().OfType<TextBox>().SingleOrDefault()
            ?? throw new InvalidOperationException("Desktop TextArea editor was not rendered.");
        if (!editor.AcceptsReturn || editor.Text != "start" || editor.Width != 360 || editor.Height != 144 || editor.FontSize != 18 ||
            !editor.Focusable || !editor.IsTabStop || AutomationProperties.GetName(editor) != "Meeting notes" ||
            AutomationProperties.GetHelpText(editor) != "Write the discussion summary")
            throw new InvalidOperationException($"Desktop TextArea lost multiline, value, sizing, focus or accessibility settings: {editor.Width}x{editor.Height}, font={editor.FontSize}, focus={editor.Focusable}/{editor.IsTabStop}, name={AutomationProperties.GetName(editor)}, help={AutomationProperties.GetHelpText(editor)}.");
        window.Close();
    });
    DesktopApplicationHost.SetProcessKeepAlive(false);
    Console.WriteLine("DESKTOP_UIFORM_TEXTAREA_ACCESSIBILITY_SIZING_OK");
}

async Task RunHeadlessUIFormTextAreaModalProbe()
{
    DesktopApplicationHost.TestConfigurator = builder => builder.UseHeadless(new AvaloniaHeadlessPlatformOptions());
    const string request = """{"instanceId":"textarea-modal","title":"TextArea","fields":[{"name":"notes","label":"Notes","type":"TextArea","value":"start","width":360,"height":144,"fontSize":18,"accessibleName":"Meeting notes","accessibleDescription":"Write the discussion summary","focusable":true,"isTabStop":true}],"buttons":[{"name":"save","label":"Save","result":"save","visible":true,"enabled":true}]}""";
    var dialogTask = Task.Run(() => DesktopFormHost.ShowDialog(request, (_, _) => "{}"));
    Window? window = null;
    for (var attempt = 0; attempt < 100 && window is null; attempt++)
    {
        await Task.Delay(20);
        window = DesktopFormHost.GetWindowForTests();
    }
    if (window is null) throw new InvalidOperationException("Desktop modal TextArea window was not created.");
    Dispatcher.UIThread.Invoke(() =>
    {
        var editor = window.GetVisualDescendants().OfType<TextBox>().SingleOrDefault()
            ?? throw new InvalidOperationException("Desktop modal TextArea editor was not rendered.");
        if (!editor.AcceptsReturn || editor.Text != "start" || editor.Width != 360 || editor.Height != 144 || editor.FontSize != 18 ||
            !editor.Focusable || !editor.IsTabStop || AutomationProperties.GetName(editor) != "Meeting notes" ||
            AutomationProperties.GetHelpText(editor) != "Write the discussion summary")
            throw new InvalidOperationException("Desktop modal TextArea lost multiline, value, sizing, focus or accessibility settings.");
        window.GetVisualDescendants().OfType<Button>().Single(button => button.Content?.ToString() == "Save")
            .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    });
    var result = JsonDocument.Parse(await dialogTask.WaitAsync(TimeSpan.FromSeconds(5)));
    if (result.RootElement.GetProperty("values").GetProperty("notes").GetString() != "start")
        throw new InvalidOperationException("Desktop modal TextArea value was not submitted.");
    DesktopApplicationHost.SetProcessKeepAlive(false);
    Console.WriteLine("DESKTOP_UIFORM_TEXTAREA_MODAL_OK");
}

async Task RunHeadlessUIFormDecimalProbe()
{
    var validator = typeof(DesktopFormHost).GetMethod("ValidateEditorValue", BindingFlags.NonPublic | BindingFlags.Static)
        ?? throw new InvalidOperationException("Desktop UIForm validator missing.");
    var serializer = typeof(DesktopFormHost).GetMethod("ReadEditorValue", BindingFlags.NonPublic | BindingFlags.Static)
        ?? throw new InvalidOperationException("Desktop UIForm value serializer missing.");
    foreach (var (name, type, value) in new[]
    {
        ("amount", "DecimalField", "123456789012345.6789"),
        ("price", "CurrencyField", "0.0000000000000000001234")
    })
    {
        var definition = new DesktopFormField(name, name, type, true, null, null, null, null, null, Array.Empty<DesktopFormOption>());
        var invalid = validator.Invoke(null, [definition, new TextBox { Text = "12x" }, null])?.ToString();
        if (string.IsNullOrWhiteSpace(invalid)) throw new InvalidOperationException($"Desktop {type} accepted invalid numeric input.");
        var editor = new TextBox { Text = value };
        if (validator.Invoke(null, [definition, editor, null]) is not null)
            throw new InvalidOperationException($"Desktop {type} rejected invariant decimal input.");
        var raw = (JsonElement?)serializer.Invoke(null, [definition, editor]);
        if (raw is null || raw.Value.ValueKind != JsonValueKind.Number || raw.Value.GetDecimal().ToString(System.Globalization.CultureInfo.InvariantCulture) != value)
            throw new InvalidOperationException($"Desktop {type} did not serialize exact decimal JSON number {value}.");
    }
    Console.WriteLine("DESKTOP_UIFORM_DECIMAL_CURRENCY_EXACT_JSON_OK");
}

async Task RunHeadlessUIFormDatePickerProbe()
{
    var createPicker = typeof(DesktopFormHost).GetMethod("CreateDatePicker", BindingFlags.NonPublic | BindingFlags.Static)
        ?? throw new InvalidOperationException("Desktop UIForm date picker factory missing.");
    var definition = new DesktopFormField("visit", "Visit", "DateField", true, "2026-06-15", null, null,
        null, null, Array.Empty<DesktopFormOption>())
    {
        DateMinimum = "2026-01-01",
        DateMaximum = "2026-12-31"
    };
    var picker = createPicker.Invoke(null, [definition]) as CalendarDatePicker
        ?? throw new InvalidOperationException("Desktop DateField did not create a CalendarDatePicker.");
    if (picker.DisplayDateStart != new DateTime(2026, 1, 1) || picker.DisplayDateEnd != new DateTime(2026, 12, 31) ||
        picker.SelectedDate != new DateTime(2026, 6, 15))
        throw new InvalidOperationException("Desktop DateField picker did not apply minimum, maximum and selected date.");
    Console.WriteLine("DESKTOP_UIFORM_DATE_PICKER_BOUNDS_OK");
}

async Task RunHeadlessUIFormLifecycleDateTimeProbe()
{
    DesktopApplicationHost.TestConfigurator = builder => builder.UseHeadless(new AvaloniaHeadlessPlatformOptions());
    const string instanceId = "headless-uiform-lifecycle-dates";
    const string request = """{"instanceId":"headless-uiform-lifecycle-dates","title":"Dates","fields":[{"name":"date","label":"Date","type":"DateField","value":"2026-06-15","dateMinimum":"2026-01-01","dateMaximum":"2026-12-31"},{"name":"time","label":"Time","type":"TimeField","value":"14:05:06","timeMinimum":"08:00:00","timeMaximum":"18:00:00"},{"name":"meeting","label":"Meeting","type":"DateTimeField","value":"2026-06-15T14:05:06","dateTimeMinimum":"2026-01-01T08:00:00","dateTimeMaximum":"2026-12-31T18:00:00"},{"name":"month","label":"Month","type":"MonthField","value":"2026-06","monthMinimum":"2026-01","monthMaximum":"2026-12"}],"buttons":[{"name":"update","label":"Update","visible":true,"enabled":true}]}""";
    DesktopApplicationHost.EnsureStarted();
    var callbackCount = 0;
    var changedValues = new Dictionary<string, string>(StringComparer.Ordinal);
    DesktopFormLifecycleHost.Show(request, (token, eventValue) =>
    {
        callbackCount++;
        changedValues[token] = eventValue;
        return "{}";
    });
    Window? window = null;
    for (var attempt = 0; attempt < 50 && window is null; attempt++)
    {
        await Task.Delay(20);
        window = DesktopFormLifecycleHost.GetWindowForTests(instanceId);
    }
    if (window is null) throw new InvalidOperationException("Desktop modeless date/time UIForm window was not created.");
    Dispatcher.UIThread.Invoke(() =>
    {
        var datePickers = window.GetVisualDescendants().OfType<CalendarDatePicker>().ToArray();
        var timePickers = window.GetVisualDescendants().OfType<TimePicker>().ToArray();
        if (datePickers.Length != 2 || timePickers.Length != 2)
            throw new InvalidOperationException($"Modeless date/time fields rendered unexpected controls: dates={datePickers.Length}, times={timePickers.Length}.");
        var datePicker = datePickers.FirstOrDefault(picker => picker.DisplayDateStart == new DateTime(2026, 1, 1));
        var timePicker = timePickers.FirstOrDefault(picker => picker.SelectedTime == new TimeSpan(14, 5, 6));
        if (datePicker is null || datePicker.DisplayDateEnd != new DateTime(2026, 12, 31) || datePicker.SelectedDate != new DateTime(2026, 6, 15) || timePicker is null)
            throw new InvalidOperationException($"Modeless native date/time values or DateField bounds were not applied: dates={string.Join(';', datePickers.Select(p => $"{p.SelectedDate:yyyy-MM-dd}[{p.DisplayDateStart:yyyy-MM-dd},{p.DisplayDateEnd:yyyy-MM-dd}]"))}; times={string.Join(';', timePickers.Select(p => p.SelectedTime?.ToString() ?? "null"))}.");
        var dateTimeEditor = window.GetVisualDescendants().OfType<StackPanel>().FirstOrDefault(panel => panel.Children.Count == 2 && panel.Children[0] is CalendarDatePicker && panel.Children[1] is TimePicker)
            ?? throw new InvalidOperationException("Modeless DateTimeField did not render date and time controls together.");
        var monthEditor = window.GetVisualDescendants().OfType<StackPanel>().FirstOrDefault(panel => panel.Children.Count == 2 && panel.Children[0] is NumericUpDown && panel.Children[1] is ComboBox)
            ?? throw new InvalidOperationException("Modeless MonthField did not render year and month controls together.");
        var dateTimeDatePicker = (CalendarDatePicker)dateTimeEditor.Children[0]!;
        var monthYearEditor = (NumericUpDown)monthEditor.Children[0]!;
        var monthValueEditor = (ComboBox)monthEditor.Children[1]!;
        if (dateTimeDatePicker.DisplayDateStart != new DateTime(2026, 1, 1) || dateTimeDatePicker.DisplayDateEnd != new DateTime(2026, 12, 31) ||
            monthYearEditor.Minimum != 2026 || monthYearEditor.Maximum != 2026 || monthValueEditor.Items.Count != 12)
            throw new InvalidOperationException("Modeless DateTimeField/MonthField temporal bounds were not applied.");
        var readEditor = typeof(DesktopFormLifecycleHost).GetMethod("ReadEditor", BindingFlags.NonPublic | BindingFlags.Static)
            ?? throw new InvalidOperationException("Modeless editor value reader missing.");
        if ((string?)readEditor.Invoke(null, [dateTimeEditor]) != "2026-06-15T14:05:06" ||
            (string?)readEditor.Invoke(null, [monthEditor]) != "2026-06")
            throw new InvalidOperationException("Modeless DateTimeField or MonthField did not serialize its invariant value.");
        datePicker.SelectedDate = new DateTime(2026, 8, 21);
        timePicker.SelectedTime = new TimeSpan(10, 15, 0);
        ((CalendarDatePicker)dateTimeEditor.Children[0]!).SelectedDate = new DateTime(2026, 8, 21);
        ((TimePicker)dateTimeEditor.Children[1]!).SelectedTime = new TimeSpan(10, 15, 0);
        ((NumericUpDown)monthEditor.Children[0]!).Value = 2026;
        ((ComboBox)monthEditor.Children[1]!).SelectedIndex = 6;
        var dateText = readEditor.Invoke(null, [datePicker])?.ToString();
        var timeText = readEditor.Invoke(null, [timePicker])?.ToString();
        if (dateText != "2026-08-21" || timeText != "10:15:00")
            throw new InvalidOperationException("Modeless DateField or TimeField change values were not serialized invariantly.");
        if (changedValues.GetValueOrDefault("change:date") != "2026-08-21" ||
            changedValues.GetValueOrDefault("change:time") != "10:15:00" ||
            changedValues.GetValueOrDefault("change:meeting") != "2026-08-21T10:15:00" ||
            changedValues.GetValueOrDefault("change:month") != "2026-07")
            throw new InvalidOperationException($"Modeless date/time change event tokens or invariant values were not dispatched (count={callbackCount}; values={string.Join(';', changedValues.Select(pair => pair.Key + '=' + pair.Value))}).");
        window.Close();
    });
    DesktopApplicationHost.SetProcessKeepAlive(false);
    Console.WriteLine("DESKTOP_UIFORM_LIFECYCLE_DATE_TIME_PICKERS_OK");
}

async Task RunHeadlessUIFormLifecycleColorProbe()
{
    DesktopApplicationHost.TestConfigurator = builder => builder.UseHeadless(new AvaloniaHeadlessPlatformOptions());
    const string instanceId = "headless-uiform-lifecycle-color";
    const string request = """{"instanceId":"headless-uiform-lifecycle-color","title":"Color","fields":[{"name":"color","label":"Color","type":"ColorField","value":"#112233"}]}""";
    var changed = string.Empty;
    DesktopApplicationHost.EnsureStarted();
    DesktopFormLifecycleHost.Show(request, (token, value) => { if (token == "change:color") changed = value; return "{}"; });
    Window? window = null;
    for (var attempt = 0; attempt < 50 && window is null; attempt++)
    {
        await Task.Delay(20);
        window = DesktopFormLifecycleHost.GetWindowForTests(instanceId);
    }
    if (window is null) throw new InvalidOperationException("Desktop modeless ColorField window was not created.");
    Dispatcher.UIThread.Invoke(() =>
    {
        var editor = window.GetVisualDescendants().OfType<DesktopColorFieldEditor>().SingleOrDefault()
            ?? throw new InvalidOperationException("Modeless ColorField did not render the shared picker control.");
        if (editor.ValueEditor.Text != "#112233" || AutomationProperties.GetName(editor.PreviewButton) != "Choose color #112233")
            throw new InvalidOperationException("Modeless ColorField initial value or accessible picker name was lost.");
        editor.PreviewButton.Focus();
        editor.PreviewButton.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Down, KeyModifiers = KeyModifiers.Alt });
        if (!editor.PickerPopup.IsOpen) throw new InvalidOperationException("Modeless ColorField picker did not open from the keyboard.");
        if (changed != "#112233") throw new InvalidOperationException("Modeless ColorField initial popup callback did not preserve the current value.");
        var swatch = editor.Swatches.Children.OfType<Button>().First(button => AutomationProperties.GetName(button) == "Select #FF0000");
        swatch.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        if (editor.ValueEditor.Text != "#FF0000")
            throw new InvalidOperationException($"Modeless ColorField swatch selection or change event failed: value={editor.ValueEditor.Text}; callback={changed}.");
        window.Close();
    });
    DesktopApplicationHost.SetProcessKeepAlive(false);
    Console.WriteLine("DESKTOP_UIFORM_LIFECYCLE_COLOR_PICKER_OK");
}

async Task RunHeadlessUIFormLifecycleSpecialTextProbe()
{
    DesktopApplicationHost.TestConfigurator = builder => builder.UseHeadless(new AvaloniaHeadlessPlatformOptions());
    const string instanceId = "headless-uiform-lifecycle-special-text";
    const string request = """{"instanceId":"headless-uiform-lifecycle-special-text","title":"Contact","fields":[{"name":"email","label":"Email","type":"EmailField","value":"ada@example.com","placeholder":"Email address","tooltip":"Email help","maxLength":48},{"name":"site","label":"Website","type":"UrlField","value":"https://example.com","placeholder":"Website URL","tooltip":"Website help","maxLength":96},{"name":"secret","label":"Secret","type":"PasswordField","value":"s3cret","placeholder":"Password","tooltip":"Password help","maxLength":32}]}""";
    DesktopApplicationHost.EnsureStarted();
    DesktopFormLifecycleHost.Show(request, (_, _) => "{}");
    Window? window = null;
    for (var attempt = 0; attempt < 50 && window is null; attempt++)
    {
        await Task.Delay(20);
        window = DesktopFormLifecycleHost.GetWindowForTests(instanceId);
    }
    if (window is null) throw new InvalidOperationException("Desktop modeless EmailField/UrlField window was not created.");
    Dispatcher.UIThread.Invoke(() =>
    {
        var editors = window.GetVisualDescendants().OfType<TextBox>().ToArray();
        var email = editors.SingleOrDefault(editor => editor.Text == "ada@example.com");
        var site = editors.SingleOrDefault(editor => editor.Text == "https://example.com");
        var password = editors.SingleOrDefault(editor => editor.PasswordChar == '•');
        if (email is null || site is null || password is null || email.PlaceholderText != "Email address" || site.PlaceholderText != "Website URL" || email.MaxLength != 48 || site.MaxLength != 96)
            throw new InvalidOperationException("Desktop EmailField/UrlField lost initial values, placeholder or maximum length.");
        if (password.Text != "s3cret" || password.PlaceholderText != "Password" || password.MaxLength != 32)
            throw new InvalidOperationException("Desktop PasswordField did not retain its actual value and configured input properties.");
        if ((string?)ToolTip.GetTip(email) != "Email help" || (string?)ToolTip.GetTip(site) != "Website help" || (string?)ToolTip.GetTip(password) != "Password help")
            throw new InvalidOperationException("Desktop special text field tooltip metadata was not applied.");
        email.Text = "new@example.net";
        site.Focus();
        site.Text = "https://new.example.net";
        window.Focus();
        var readEditor = typeof(DesktopFormLifecycleHost).GetMethod("ReadEditor", BindingFlags.NonPublic | BindingFlags.Static)
            ?? throw new InvalidOperationException("Modeless editor value reader missing.");
        if ((string?)readEditor.Invoke(null, [email]) != "new@example.net" || (string?)readEditor.Invoke(null, [site]) != "https://new.example.net" || (string?)readEditor.Invoke(null, [password]) != "s3cret")
            throw new InvalidOperationException("Desktop EmailField/UrlField values did not round-trip.");
        window.Close();
    });
    DesktopApplicationHost.SetProcessKeepAlive(false);
    Console.WriteLine("DESKTOP_UIFORM_LIFECYCLE_SPECIAL_TEXT_OK");
}

async Task RunHeadlessUIFormLifecycleHiddenProbe()
{
    DesktopApplicationHost.TestConfigurator = builder => builder.UseHeadless(new AvaloniaHeadlessPlatformOptions());
    const string instanceId = "headless-uiform-lifecycle-hidden";
    const string request = """{"instanceId":"headless-uiform-lifecycle-hidden","title":"Hidden value","fields":[{"name":"token","label":"Token","type":"HiddenField","value":"retained-token"}],"buttons":[{"name":"continue","label":"Continue","visible":true,"enabled":true}]}""";
    string callbackValue = string.Empty;
    DesktopApplicationHost.EnsureStarted();
    DesktopFormLifecycleHost.Show(request, (token, value) => { if (token == "button:continue") callbackValue = value; return "{}"; });
    Window? window = null;
    for (var attempt = 0; attempt < 50 && window is null; attempt++)
    {
        await Task.Delay(20);
        window = DesktopFormLifecycleHost.GetWindowForTests(instanceId);
    }
    if (window is null) throw new InvalidOperationException("Desktop modeless hidden-field window was not created.");
    Dispatcher.UIThread.Invoke(() =>
    {
        if (window.GetVisualDescendants().OfType<TextBox>().Any())
            throw new InvalidOperationException("Desktop modeless HiddenField rendered a visible text editor.");
        var button = window.GetVisualDescendants().OfType<Button>().Single(control => control.Content?.ToString() == "Continue");
        button.Command?.Execute(null);
        using var value = JsonDocument.Parse(callbackValue);
        if (value.RootElement.GetProperty("token").GetString() != "retained-token")
            throw new InvalidOperationException("Desktop modeless HiddenField value was missing from callback state.");
        window.Close();
    });
    DesktopApplicationHost.SetProcessKeepAlive(false);
    Console.WriteLine("DESKTOP_UIFORM_LIFECYCLE_HIDDEN_VALUE_OK");
}

async Task RunHeadlessUIFormLifecycleScrollViewProbe()
{
    DesktopApplicationHost.TestConfigurator = builder => builder.UseHeadless(new AvaloniaHeadlessPlatformOptions());
    const string instanceId = "headless-uiform-lifecycle-scrollview";
    const string request = """{"instanceId":"headless-uiform-lifecycle-scrollview","title":"Nested scrolling","fields":[{"name":"outer","label":"Outer panel","type":"Panel","enabled":false,"cornerRadius":9,"padding":16,"background":"#E8F0FF"},{"name":"hidden","label":"Hidden panel","type":"Panel","visible":false},{"name":"scroll","label":"Scrollable","type":"ScrollView","parentId":"outer","padding":6,"background":"#F0F0F0"},{"name":"notes","label":"Notes","type":"TextArea","parentId":"layout-id","value":"inside","height":180,"layoutRow":2,"layoutColumn":2,"columnSpan":2}],"grids":[{"name":"layout","id":"layout-id","parentId":"scroll","columns":3,"layoutRow":1,"layoutColumn":1}]}""";
    DesktopApplicationHost.EnsureStarted();
    DesktopFormLifecycleHost.Show(request);
    Window? window = null;
    for (var attempt = 0; attempt < 50 && window is null; attempt++)
    {
        await Task.Delay(20);
        window = DesktopFormLifecycleHost.GetWindowForTests(instanceId);
    }
    if (window is null) throw new InvalidOperationException("Desktop modeless nested ScrollView window was not created.");
    Dispatcher.UIThread.Invoke(() =>
    {
        var scroll = window.GetVisualDescendants().OfType<ScrollViewer>().FirstOrDefault(viewer => viewer.MaxHeight == 320)
            ?? throw new InvalidOperationException("Modeless ScrollView did not render as a bounded ScrollViewer.");
        var scrollBorder = scroll.GetVisualAncestors().OfType<Border>().FirstOrDefault(border => string.Equals(border.Background?.ToString(), "#fff0f0f0", StringComparison.OrdinalIgnoreCase));
        if (scrollBorder is null || scrollBorder.Padding != new Thickness(6))
            throw new InvalidOperationException("Modeless ScrollView background or padding was not applied.");
        var borders = window.GetVisualDescendants().OfType<Border>().ToArray();
        var card = borders.SingleOrDefault(border => border.CornerRadius.TopLeft == 9)
            ?? throw new InvalidOperationException("Modeless Card/Panel corner radius was not applied.");
        if (card.Padding != new Thickness(16) || !string.Equals(card.Background?.ToString(), "#ffe8f0ff", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Modeless Card/Panel padding or background was not applied.");
        if (borders.All(border => border.IsVisible)) throw new InvalidOperationException("Modeless hidden Panel visibility was not applied.");
        var editor = scroll.GetVisualDescendants().OfType<TextBox>().SingleOrDefault(text => text.Text == "inside")
            ?? throw new InvalidOperationException("Modeless ScrollView child was not attached inside the ScrollViewer.");
        var editorContainer = editor.Parent as Control ?? throw new InvalidOperationException("Modeless grid child editor has no parent container.");
        var grid = scroll.GetVisualDescendants().OfType<Grid>().FirstOrDefault(candidate => candidate.Children.Contains(editorContainer))
            ?? scroll.GetVisualDescendants().OfType<Grid>().FirstOrDefault(candidate => candidate.Children.Any(child => child.GetVisualDescendants().Contains(editor)))
            ?? throw new InvalidOperationException("Modeless named grid was not attached inside the ScrollView.");
        if (editor.Height != 180 || !scroll.IsEffectivelyVisible || editor.IsEnabled || card.IsEnabled || Grid.GetRow(editorContainer) != 1 || Grid.GetColumn(editorContainer) != 1 || Grid.GetColumnSpan(editorContainer) != 2 || grid.ColumnDefinitions.Count != 3)
            throw new InvalidOperationException("Modeless ScrollView/grid child sizing, parent enabled inheritance, position or span was not preserved.");
        window.Close();
    });
    DesktopApplicationHost.SetProcessKeepAlive(false);
    Console.WriteLine("DESKTOP_UIFORM_LIFECYCLE_SCROLLVIEW_OK");
}

async Task RunHeadlessUIFormLifecycleImageProbe()
{
    DesktopApplicationHost.TestConfigurator = builder => builder.UseHeadless(new AvaloniaHeadlessPlatformOptions());
    const string instanceId = "headless-uiform-lifecycle-image";
    const string onePixelPng = "data:image/png;base64,iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+jXioAAAAASUVORK5CYII=";
    var linkedRoot = Path.Combine(Path.GetTempPath(), "xpscript-image-link-root-" + Guid.NewGuid().ToString("N"));
    var outsideRoot = Path.Combine(Path.GetTempPath(), "xpscript-image-link-outside-" + Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(linkedRoot);
    Directory.CreateDirectory(outsideRoot);
    await File.WriteAllBytesAsync(Path.Combine(outsideRoot, "outside.png"), Convert.FromBase64String(onePixelPng[(onePixelPng.IndexOf(',') + 1)..]));
    var linkCreated = false;
    try
    {
        Directory.CreateSymbolicLink(Path.Combine(linkedRoot, "linked"), outsideRoot);
        linkCreated = true;
    }
    catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or PlatformNotSupportedException)
    {
        Console.WriteLine("DESKTOP_IMAGE_SYMLINK_CHECK_SKIPPED: " + ex.Message);
    }

    try
    {
        if (linkCreated)
        {
            try
            {
                _ = DesktopImageHost.Create(Path.Combine(linkedRoot, "linked", "outside.png"), "Linked image");
                throw new InvalidOperationException("Desktop image host followed a symlinked parent directory outside the allowed root.");
            }
            catch (InvalidOperationException ex) when (ex.Message.Contains("symbolic links", StringComparison.Ordinal))
            {
            }
        }
    }
    finally
    {
        Directory.Delete(linkedRoot, recursive: true);
        Directory.Delete(outsideRoot, recursive: true);
    }

    var request = JsonSerializer.Serialize(new
    {
        instanceId,
        title = "Image",
        fields = new[] { new { name = "logo", label = "Logo", type = "Image", value = onePixelPng, imageSource = onePixelPng, imageAltText = "Company logo", accessibleName = "Company logo" } }
    });
    DesktopApplicationHost.EnsureStarted();
    Dispatcher.UIThread.Invoke(() =>
    {
        var failedImage = DesktopImageHost.Create("data:image/png;base64,not-valid-base64", "Missing logo");
        if (failedImage is not Border failedBorder || AutomationProperties.GetName(failedBorder) != "Missing logo (image unavailable)" ||
            !failedBorder.GetVisualDescendants().OfType<TextBlock>().Any(text => text.Text == "Missing logo (image unavailable)"))
            throw new InvalidOperationException("Desktop modeless image failure did not produce an accessible placeholder.");
    });
    Console.WriteLine("DESKTOP_UIFORM_LIFECYCLE_IMAGE_ERROR_PLACEHOLDER_OK");
    DesktopFormLifecycleHost.Show(request);
    Window? window = null;
    for (var attempt = 0; attempt < 50 && window is null; attempt++)
    {
        await Task.Delay(20);
        window = DesktopFormLifecycleHost.GetWindowForTests(instanceId);
    }
    if (window is null) throw new InvalidOperationException("Desktop modeless Image window was not created.");
    Dispatcher.UIThread.Invoke(() =>
    {
        var image = window.GetVisualDescendants().OfType<Image>().SingleOrDefault()
            ?? throw new InvalidOperationException("Desktop modeless Image field did not render an image control.");
        if (image.Source is null || AutomationProperties.GetName(image) != "Company logo")
            throw new InvalidOperationException($"Desktop modeless Image source or accessible alternative text was not applied: source={image.Source is not null}; name={AutomationProperties.GetName(image)}.");
        window.Close();
    });
    DesktopApplicationHost.SetProcessKeepAlive(false);
    Console.WriteLine("DESKTOP_UIFORM_LIFECYCLE_IMAGE_OK");
}

async Task RunHeadlessUIFormLifecycleProgressProbe()
{
    DesktopApplicationHost.TestConfigurator = builder => builder.UseHeadless(new AvaloniaHeadlessPlatformOptions());
    const string instanceId = "headless-uiform-lifecycle-progress";
    const string request = """{"instanceId":"headless-uiform-lifecycle-progress","title":"Progress","fields":[{"name":"download","label":"Download","type":"ProgressBar","progressValue":42.5,"progressIndeterminate":false},{"name":"busy","label":"Busy","type":"ActivityIndicator","activityRunning":false}]}""";
    DesktopApplicationHost.EnsureStarted();
    DesktopFormLifecycleHost.Show(request);
    Window? window = null;
    for (var attempt = 0; attempt < 50 && window is null; attempt++)
    {
        await Task.Delay(20);
        window = DesktopFormLifecycleHost.GetWindowForTests(instanceId);
    }
    if (window is null) throw new InvalidOperationException("Desktop modeless progress fields window was not created.");
    Dispatcher.UIThread.Invoke(() =>
    {
        var bars = window.GetVisualDescendants().OfType<ProgressBar>().ToArray();
        var progress = bars.FirstOrDefault(bar => bar.Value == 42.5 && !bar.IsIndeterminate)
            ?? throw new InvalidOperationException("Desktop modeless ProgressBar did not apply its value/state.");
        var activity = bars.FirstOrDefault(bar => !bar.IsIndeterminate && !bar.IsVisible);
        if (activity is null || !progress.IsVisible)
            throw new InvalidOperationException($"Desktop modeless ActivityIndicator running state was not applied: {string.Join(';', bars.Select(bar => $"value={bar.Value},indeterminate={bar.IsIndeterminate},visible={bar.IsVisible}"))}.");
        window.Close();
    });
    DesktopApplicationHost.SetProcessKeepAlive(false);
    Console.WriteLine("DESKTOP_UIFORM_LIFECYCLE_PROGRESS_OK");
}

async Task RunDesktopImageBoundedDownloadProbe()
{
    using var listener = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
    listener.Start();
    var endpoint = (System.Net.IPEndPoint)listener.LocalEndpoint;
    var server = Task.Run(async () =>
    {
        try
        {
            using var client = await listener.AcceptTcpClientAsync().WaitAsync(TimeSpan.FromSeconds(5));
            await using var stream = client.GetStream();
            using var reader = new StreamReader(stream, System.Text.Encoding.ASCII, leaveOpen: true);
            while (!string.IsNullOrEmpty(await reader.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(5)))) { }
            await stream.WriteAsync(System.Text.Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\nContent-Type: image/png\r\nTransfer-Encoding: chunked\r\nConnection: close\r\n\r\n"));
            var chunkHeader = System.Text.Encoding.ASCII.GetBytes("10000\r\n");
            var chunk = new byte[65536];
            var bytesRemaining = 33L * 1024 * 1024;
            while (bytesRemaining > 0)
            {
                var count = (int)Math.Min(chunk.Length, bytesRemaining);
                await stream.WriteAsync(chunkHeader);
                await stream.WriteAsync(chunk.AsMemory(0, count));
                await stream.WriteAsync(System.Text.Encoding.ASCII.GetBytes("\r\n"));
                bytesRemaining -= count;
            }
            await stream.WriteAsync(System.Text.Encoding.ASCII.GetBytes("0\r\n\r\n"));
        }
        catch (IOException) { }
    });

    try
    {
        try
        {
            _ = DesktopImageHost.ToWebSource($"http://127.0.0.1:{endpoint.Port}/oversized.png");
            throw new InvalidOperationException("Desktop image host accepted a chunked response larger than 32 MiB.");
        }
        catch (InvalidOperationException ex) when (ex.Message.Contains("32 MiB", StringComparison.Ordinal))
        {
        }
    }
    finally
    {
        listener.Stop();
    }

    await server.WaitAsync(TimeSpan.FromSeconds(10));
    Console.WriteLine("DESKTOP_IMAGE_BOUNDED_DOWNLOAD_OK");
}

void RunDesktopImageDataSizeLimitProbe()
{
    var oversizedImage = "data:image/png;base64," + new string('A', ((32 * 1024 * 1024 + 2) / 3) * 4) + "AAAA";
    try
    {
        _ = DesktopImageHost.ToWebSource(oversizedImage);
        throw new InvalidOperationException("Desktop image host accepted an oversized data:image source.");
    }
    catch (InvalidOperationException ex) when (ex.Message.Contains("32 MiB", StringComparison.Ordinal))
    {
    }
    var placeholder = DesktopImageHost.Create(oversizedImage, "Oversized image");
    if (placeholder is not Border { Child: TextBlock { Text: "Oversized image (image unavailable)" } })
        throw new InvalidOperationException("Desktop image host did not replace an oversized data:image source with its accessible placeholder.");

    Console.WriteLine("DESKTOP_IMAGE_DATA_SIZE_LIMIT_OK");
    Console.WriteLine("DESKTOP_IMAGE_OVERSIZED_PLACEHOLDER_OK");
}

async Task RunHeadlessUIFormLifecycleMediaProbe()
{
    DesktopApplicationHost.TestConfigurator = builder => builder.UseHeadless(new AvaloniaHeadlessPlatformOptions());
    const string instanceId = "headless-uiform-lifecycle-media";
    const string request = """{"instanceId":"headless-uiform-lifecycle-media","title":"Media","fields":[{"name":"sound","label":"Audio label","type":"Audio","source":"https://example.com/sound.mp3","onPlay":"HandlePlay","onPause":"HandlePause","onEnded":"HandleEnded","onError":"HandleError"},{"name":"movie","label":"Video label","type":"Video","source":"https://example.com/movie.mp4"}]}""";
    DesktopApplicationHost.EnsureStarted();
    DesktopFormLifecycleHost.Show(request, (_, _) => "{}");
    Window? window = null;
    for (var attempt = 0; attempt < 50 && window is null; attempt++)
    {
        await Task.Delay(20);
        window = DesktopFormLifecycleHost.GetWindowForTests(instanceId);
    }
    if (window is null) throw new InvalidOperationException("Desktop modeless media window was not created.");
    Dispatcher.UIThread.Invoke(() =>
    {
        var audio = DesktopWebViewHost.GetForTests(instanceId, "sound")
            ?? throw new InvalidOperationException("Desktop modeless Audio did not create its media WebView.");
        var video = DesktopWebViewHost.GetForTests(instanceId, "movie")
            ?? throw new InvalidOperationException("Desktop modeless Video did not create its media WebView.");
        if (!window.GetVisualDescendants().OfType<NativeWebView>().Contains(audio) || !window.GetVisualDescendants().OfType<NativeWebView>().Contains(video) || audio.MinHeight != 240 || video.MinHeight != 240)
            throw new InvalidOperationException("Desktop modeless Audio/Video controls were not attached to the form.");
        var resolve = typeof(DesktopMediaHost).GetMethod("ResolveMediaSource", BindingFlags.NonPublic | BindingFlags.Static)
            ?? throw new InvalidOperationException("Desktop media source resolver missing.");
        var local = (string?)resolve.Invoke(null, [Path.Combine(Directory.GetCurrentDirectory(), "samples", "android-audio-api.xps")]);
        var data = (string?)resolve.Invoke(null, ["data:audio/mpeg;base64,AA=="]);
        var remote = (string?)resolve.Invoke(null, ["https://example.com/media.mp3"]);
        if (local is null || !local.StartsWith("file:", StringComparison.OrdinalIgnoreCase) || data != "data:audio/mpeg;base64,AA==" || remote != "https://example.com/media.mp3")
            throw new InvalidOperationException("Desktop media source resolver did not preserve local, data and HTTPS source forms.");
        window.Close();
    });
    DesktopApplicationHost.SetProcessKeepAlive(false);
    Console.WriteLine("DESKTOP_UIFORM_LIFECYCLE_MEDIA_OK");
}

void RunDesktopDocumentViewerSourceProbe()
{
    var resolver = typeof(DesktopWebViewHost).GetMethod("ResolveSourceUri", BindingFlags.NonPublic | BindingFlags.Static)
        ?? throw new InvalidOperationException("Desktop WebView source resolver is missing.");
    var directory = Path.Combine(AppContext.BaseDirectory, "document-viewer-source-probe");
    Directory.CreateDirectory(directory);
    var fileName = "document-" + Guid.NewGuid().ToString("N") + ".pdf";
    var documentPath = Path.Combine(directory, fileName);
    File.WriteAllBytes(documentPath, "%PDF-probe"u8.ToArray());
    try
    {
        Uri Resolve(string source, bool documentViewer) => (Uri)(resolver.Invoke(null, [source, documentViewer])
            ?? throw new InvalidOperationException("Desktop WebView source resolver returned null."));
        var url = Resolve("https://example.com/manual.pdf", true);
        var absoluteDocument = Resolve(documentPath, true);
        var relativeDocument = Resolve(Path.Combine("document-viewer-source-probe", fileName), true);
        if (url.AbsoluteUri != "https://example.com/manual.pdf" || absoluteDocument.LocalPath != documentPath || relativeDocument.LocalPath != documentPath)
            throw new InvalidOperationException("Desktop DocumentViewer did not preserve URL and absolute/relative local document sources.");
        try
        {
            _ = Resolve(documentPath, false);
            throw new InvalidOperationException("Ordinary Desktop WebView accepted an absolute local path outside its app asset root.");
        }
        catch (TargetInvocationException ex) when (ex.InnerException is InvalidOperationException) { }
        try
        {
            _ = Resolve(Path.Combine("document-viewer-source-probe", "..", fileName), true);
            throw new InvalidOperationException("Desktop DocumentViewer accepted parent traversal.");
        }
        catch (TargetInvocationException ex) when (ex.InnerException is InvalidOperationException) { }
        Console.WriteLine("DESKTOP_DOCUMENT_VIEWER_SOURCE_PATH_POLICY_OK");
    }
    finally
    {
        File.Delete(documentPath);
        Directory.Delete(directory, recursive: false);
    }
}

async Task RunHeadlessUIFormLifecycleFileFieldsProbe()
{
    DesktopApplicationHost.TestConfigurator = builder => builder.UseHeadless(new AvaloniaHeadlessPlatformOptions());
    const string instanceId = "headless-uiform-lifecycle-file-fields";
    const string request = """{"instanceId":"headless-uiform-lifecycle-file-fields","title":"Files","fields":[{"name":"upload","label":"Upload","type":"FileField","accept":".txt","maxFileBytes":4096},{"name":"photo","label":"Photo","type":"CameraPreview"}],"buttons":[{"name":"save","label":"Save","visible":true,"enabled":true}]}""";
    string callbackValue = string.Empty;
    DesktopApplicationHost.EnsureStarted();
    DesktopFormLifecycleHost.Show(request, (_, value) => { callbackValue = value; return "{}"; });
    Window? window = null;
    for (var attempt = 0; attempt < 50 && window is null; attempt++)
    {
        await Task.Delay(20);
        window = DesktopFormLifecycleHost.GetWindowForTests(instanceId);
    }
    if (window is null) throw new InvalidOperationException("Desktop modeless file-fields window was not created.");
    Dispatcher.UIThread.Invoke(() =>
    {
        var buttons = window.GetVisualDescendants().OfType<Button>().ToArray();
        var upload = buttons.SingleOrDefault(button => button.Content?.ToString() == "Upload")
            ?? throw new InvalidOperationException("Desktop modeless FileField did not render its picker button.");
        var photo = buttons.SingleOrDefault(button => button.Content?.ToString() == "Photo")
            ?? throw new InvalidOperationException("Desktop modeless CameraPreview did not render its picker button.");
        upload.Tag = JsonDocument.Parse("""{"fileName":"note.txt","contentType":"text/plain","length":4,"base64":"dGVzdA=="}""").RootElement.Clone();
        photo.Tag = "C:\\images\\photo.png";
        buttons.Single(button => button.Content?.ToString() == "Save").Command?.Execute(null);
        using var payload = JsonDocument.Parse(callbackValue);
        if (payload.RootElement.GetProperty("upload").GetProperty("fileName").GetString() != "note.txt" || payload.RootElement.GetProperty("photo").GetString() != "C:\\images\\photo.png")
            throw new InvalidOperationException("Desktop modeless FileField/CameraPreview values were not preserved in callback state.");
        window.Close();
    });
    DesktopApplicationHost.SetProcessKeepAlive(false);
    Console.WriteLine("DESKTOP_UIFORM_LIFECYCLE_FILE_FIELDS_OK");
}

async Task RunHeadlessUIListViewProbe()
{
    DesktopApplicationHost.TestConfigurator = builder =>
        builder.UseHeadless(new AvaloniaHeadlessPlatformOptions());

    var callbackCount = 0;
    var callbackContext = string.Empty;
    var request = JsonSerializer.Serialize(new
    {
        title = "Headless list probe",
        selectedIndex = -1,
        sortable = false,
        filterEnabled = false,
        hasRowAction = false,
        hasOnSelect = true,
        hasOnDoubleClick = false,
        rowActions = Array.Empty<object>(),
        columns = new[]
        {
            new { name = "id", label = "ID", width = 120 },
            new { name = "name", label = "Name", width = 180 }
        },
        rows = new[]
        {
            new { index = 0, values = new Dictionary<string, string> { ["id"] = "1001", ["name"] = "Kalle" } },
            new { index = 1, values = new Dictionary<string, string> { ["id"] = "1002", ["name"] = "Anna" } }
        }
    });

    var liveState = JsonSerializer.Serialize(new
    {
        selectedIndex = 1,
        sortable = false,
        filterEnabled = false,
        columns = new[]
        {
            new { name = "id", label = "Selected ID", width = 120 },
            new { name = "name", label = "Name", width = 180 }
        },
        rows = new[]
        {
            new { index = 0, href = (string?)null, values = new[] { "1001", "Kalle" }, actions = (object?)null },
            new { index = 1, href = (string?)null, values = new[] { "1002", "Anna" }, actions = (object?)null }
        }
    });

    DesktopApplicationHost.EnsureStarted();
    var dialogTask = Task.Run(() => DesktopListViewHost.ShowDialog(request, (eventType, context) =>
    {
        callbackCount++;
        callbackContext = eventType + ":" + context;
        return liveState;
    }));

    Window? window = null;
    for (var attempt = 0; attempt < 100 && window is null; attempt++)
    {
        await Task.Delay(50);
        window = DesktopListViewHost.GetWindowForTests();
    }
    if (window is null)
        throw new InvalidOperationException("Headless UIListView window was not created.");

    Console.WriteLine("HEADLESS_UILISTVIEW_WINDOW_OK");
    Dispatcher.UIThread.Invoke(() =>
    {
        var list = window.GetVisualDescendants().OfType<ListBox>().Single();
        list.SelectedIndex = 1;
        if (list.SelectedItem is null)
            throw new InvalidOperationException("Headless UIListView row selection failed.");
        var headers = window.GetVisualDescendants().OfType<TextBlock>().Select(text => text.Text).ToArray();
        if (!headers.Contains("Selected ID", StringComparer.Ordinal))
            throw new InvalidOperationException("Headless UIListView live update failed.");
        var ok = window.GetVisualDescendants().OfType<Button>().Single(button => string.Equals(button.Content?.ToString(), "OK", StringComparison.Ordinal));
        ok.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    });

    var result = await dialogTask.WaitAsync(TimeSpan.FromSeconds(5));
    if (callbackCount != 1 || callbackContext != "select:1")
        throw new InvalidOperationException($"Headless UIListView callback failed: {callbackContext} ({callbackCount}).");
    if (!result.Contains("\"Result\":\"OK\"", StringComparison.OrdinalIgnoreCase) ||
        !result.Contains("\"SelectedIndex\":1", StringComparison.OrdinalIgnoreCase))
        throw new InvalidOperationException("Headless UIListView result did not preserve selection.");

    DesktopApplicationHost.SetProcessKeepAlive(false);
    Console.WriteLine("HEADLESS_UILISTVIEW_SELECT_OK");
    Console.WriteLine("HEADLESS_UILISTVIEW_OK");
}
