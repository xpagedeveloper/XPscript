using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;
using Avalonia.Controls;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using XPScript.Compiler;
using XPScript.Compiler.Binding;
using XPScript.Compiler.Emission;
using XPScript.Compiler.Syntax;
using XPScript.UI.Desktop;

if (args.Contains("--maui-windows-source-only"))
{
    var probeRoot = new DirectoryInfo(AppContext.BaseDirectory);
    while (probeRoot is not null && !File.Exists(Path.Combine(probeRoot.FullName, "AstCompileProbe.csproj"))) probeRoot = probeRoot.Parent;
    var repo = probeRoot?.Parent?.Parent ?? throw new InvalidOperationException("Repository root not found for MAUI Windows source check.");
    var fixture = Path.Combine(repo.FullName, "samples", "maui-windows-uiform-text.xps");
    var output = Path.Combine(Path.GetTempPath(), "xps-maui-windows-source-" + Guid.NewGuid().ToString("N"));
    try
    {
        var hostSource = File.ReadAllText(Path.Combine(repo.FullName, "src", "XPScript.Compiler", "MauiWindowsProgramSource.cs"));
        var templateSyntax = CSharpSyntaxTree.ParseText(MauiWindowsProgramSource.Code, new CSharpParseOptions(LanguageVersion.Preview)).GetDiagnostics().Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error).ToArray();
        if (templateSyntax.Length > 0) throw new InvalidOperationException("MAUI host template syntax failed: " + string.Join(Environment.NewLine, templateSyntax.Select(diagnostic => diagnostic.ToString())));
        var adapterSource = File.ReadAllText(Path.Combine(repo.FullName, "src", "XPScript.Compiler", "MauiWindowsIntegration.cs"));
        var sharedUiRuntime = File.ReadAllText(Path.Combine(repo.FullName, "src", "XPScript.Compiler", "UIExtensionRuntimeSource.cs"));
        var desktopUiRuntime = File.ReadAllText(Path.Combine(repo.FullName, "src", "XPScript.Compiler", "UIExtensionDesktopRuntimeSource.cs"));
        var desktopHost = File.ReadAllText(Path.Combine(repo.FullName, "src", "XPScript.UI.Desktop", "DesktopFormHost.cs"));
        var assignmentEmitter = File.ReadAllText(Path.Combine(repo.FullName, "src", "XPScript.Compiler", "Emission", "BoundStatementEmitter.cs"));
        var compilerSource = File.ReadAllText(Path.Combine(repo.FullName, "src", "XPScript.Compiler", "AstCompiler.cs"));
        if (!adapterSource.Contains("form.OnRightClickHandler", StringComparison.Ordinal) ||
            !hostSource.Contains("field.HasRightClickHandler || request.OnRightClickHandler.Length > 0", StringComparison.Ordinal) ||
            !hostSource.Contains("button.HasRightClickHandler || request.OnRightClickHandler.Length > 0", StringComparison.Ordinal) ||
            !hostSource.Contains("request.Grids.Any(grid => grid.Id.Equals(componentName, StringComparison.Ordinal))", StringComparison.Ordinal) ||
            !hostSource.Contains("if (args.Pointer.PointerDeviceType == Microsoft.UI.Input.PointerDeviceType.Mouse &&", StringComparison.Ordinal) ||
            hostSource.Contains("if (args.Handled) return;", StringComparison.Ordinal) ||
            !hostSource.Contains("IsWithin(candidate, nativeElement) && source is not null && IsWithin(source, candidate)", StringComparison.Ordinal) ||
            !hostSource.Contains("DispatchFormRightClick(name, request, editors, validationLabels, gridViews, buttons)", StringComparison.Ordinal) ||
            !sharedUiRuntime.Contains("public string OnRightClick { get => OnRightClickHandler; set => OnRightClickHandler = value ?? string.Empty; }", StringComparison.Ordinal) ||
            !sharedUiRuntime.Contains("field.OnRightClick.Length > 0 || OnRightClickHandler.Length > 0", StringComparison.Ordinal))
            throw new InvalidOperationException("UIForm.OnRightClick is not wired as a form-wide callback across MAUI and shared UI hosts.");
        var eventFixture = File.ReadAllText(Path.Combine(repo.FullName, "tests", "ast-compile-probe", "ui-event-applicability-positive.xps"));
        if (!eventFixture.Contains("Dim form As New UIForm", StringComparison.Ordinal) ||
            !eventFixture.Contains("Dim web As New UIWebView(\"web\")", StringComparison.Ordinal) ||
            !eventFixture.Contains("Dim document As New UIDocumentViewer(\"document\")", StringComparison.Ordinal) ||
            !eventFixture.Contains("Dim rich As New UIRichText(\"rich\")", StringComparison.Ordinal))
            throw new InvalidOperationException("UIForm right-click fixture omits form, WebView, DocumentViewer or RichText coverage.");
        Console.WriteLine("AST_UIFORM_GLOBAL_RIGHTCLICK_SOURCE_OK");
        foreach (var documentViewerContract in new[]
        {
            "public string Source",
            "if (Type == \"DocumentViewer\") return _webViewSource;",
            "public object? DocumentSource",
            "public void ShowPrintUI() { EnsureWebViewBackedComponent(); _ = WebViewCommand(\"print\", null); }",
            "public void PrintToPdf(object? path) { EnsureWebViewBackedComponent(); _ = WebViewCommand(\"pdf\", XPScriptRuntime.CStr(path)); }",
            "if (value is byte[] bytes) _webViewSource = DocumentViewerDataUrl(bytes);",
            "else if (value is System.Array) _webViewSource = DocumentViewerDataUrl(LSArrayRuntime.ByteVector(value) ?? []);",
            "EnsureWebViewBackedComponent(); return _webViewHtml;",
            "if (Type == \"DocumentViewer\") { _documentViewerHtml = _webViewHtml; _webViewSource = \"about:blank\"; }",
            "internal static string DocumentViewerDataUrl(byte[] bytes)",
            "return \"data:application/pdf;base64,\" + Convert.ToBase64String(bytes);",
            "private void EnsureWebViewBackedComponent() { if (Type is not (\"WebView\" or \"DocumentViewer\"))"
        })
            if (!sharedUiRuntime.Contains(documentViewerContract, StringComparison.Ordinal))
                throw new InvalidOperationException("Shared WebView-backed UIDocumentViewer behavior is missing: " + documentViewerContract);
        if (!desktopUiRuntime.Contains("webViewSource = field.Type is \"WebView\" or \"DocumentViewer\" ? field.WebViewSource : \"about:blank\"", StringComparison.Ordinal) ||
            !desktopUiRuntime.Contains("webViewHtml = field.Type is \"WebView\" or \"DocumentViewer\" ? field.WebViewHtml : string.Empty", StringComparison.Ordinal) ||
            !desktopHost.Contains("\"DocumentViewer\" or \"WebView\" => DesktopWebViewHost.Create(instanceId, field.Name, field.WebViewSource, field.WebViewHtml, field.WebViewUserAgent, field.WebViewBackground, field.Type == \"DocumentViewer\")", StringComparison.Ordinal))
            throw new InvalidOperationException("Desktop UIForm does not send and render UIDocumentViewer through its WebView host.");
        if (!assignmentEmitter.Contains("documentSource.Receiver.SemanticType.Name.Equals(\"UIDocumentViewer\"", StringComparison.Ordinal) ||
            !assignmentEmitter.Contains("DocumentSource = (object?)", StringComparison.Ordinal))
            throw new InvalidOperationException("UIDocumentViewer.Source byte-array assignment does not use its object-valued runtime property.");
        if (!adapterSource.Contains("field.Type is \"WebView\" or \"DocumentViewer\" ? field.WebViewSource : string.Empty", StringComparison.Ordinal) ||
            !adapterSource.Contains("field.Type is \"WebView\" or \"DocumentViewer\" ? field.WebViewHtml : string.Empty", StringComparison.Ordinal))
            throw new InvalidOperationException("MAUI UIForm does not send UIDocumentViewer source and HTML through its WebView control.");
        if (!hostSource.Contains("ResolveWebViewSource(field.WebViewSource, field.Type == \"DocumentViewer\")", StringComparison.Ordinal) ||
            !hostSource.Contains("MAUI UIForm DocumentViewer paths cannot contain '..'.", StringComparison.Ordinal) ||
            !hostSource.Contains("FileAttributes.ReparsePoint", StringComparison.Ordinal))
            throw new InvalidOperationException("MAUI UIDocumentViewer does not resolve local document paths with traversal and reparse-point guards.");
        if (!adapterSource.Contains("form.AnnounceValidationErrors, form.InitialFocus, form.OnRightClickHandler)", StringComparison.Ordinal) ||
            !hostSource.Contains("window.Activated += (_, _) =>", StringComparison.Ordinal) ||
            !hostSource.Contains("TryApplyInitialFocus(initialEditor, ref initialFocusApplied)", StringComparison.Ordinal) ||
            !hostSource.Contains("if (Volatile.Read(ref applied) != 0 || !editor.IsVisible || !editor.IsEnabled || !editor.Focus()) return false;", StringComparison.Ordinal) ||
            !hostSource.Contains("return Interlocked.Exchange(ref applied, 1) == 0;", StringComparison.Ordinal) ||
            !hostSource.Contains("request.FocusFirstError && request.InitialFocus.Length == 0", StringComparison.Ordinal))
            throw new InvalidOperationException("MAUI UIForm InitialFocus is not forwarded/applied with Desktop-compatible precedence over invalid-field focus.");
        if (!adapterSource.Contains("field.AccessibleDescription, field.AccessibleHelpText, field.AccessibilityHidden, field.Focusable, field.IsTabStop, field.TabIndex, field.AccessKey,", StringComparison.Ordinal) ||
            !adapterSource.Contains("button.AccessibleName, button.AccessibleDescription, button.AccessibleHelpText, button.AccessKey, button.TabName);", StringComparison.Ordinal) ||
            !hostSource.Contains("if (field.AccessKey.Length > 0) AttachAccessKey(editor, field.AccessKey);", StringComparison.Ordinal) ||
            !hostSource.Contains("if (button.AccessKey.Length > 0) AttachAccessKey(action, button.AccessKey);", StringComparison.Ordinal) ||
            !hostSource.Contains("Microsoft.UI.Xaml.Automation.AutomationProperties.SetAccessKey(nativeView, accessKey);", StringComparison.Ordinal) ||
            !hostSource.Contains("nativeButton.AccessKeyInvoked += OnAccessKeyInvoked;", StringComparison.Ordinal) ||
            !hostSource.Contains("AttachButtonAccessKey(action);", StringComparison.Ordinal))
            throw new InvalidOperationException("MAUI AccessKey is not forwarded, exposed to UI Automation, and connected to button action dispatch.");
        const string mauiFactoryStartMarker = "View editor = field.Type switch";
        const string mauiFactoryEndMarker = "            };\n            ApplyControlStyle";
        var mauiFactoryStart = hostSource.IndexOf(mauiFactoryStartMarker, StringComparison.Ordinal);
        var mauiFactoryEnd = mauiFactoryStart < 0 ? -1 : hostSource.IndexOf(mauiFactoryEndMarker, mauiFactoryStart, StringComparison.Ordinal);
        const string desktopFactoryStartMarker = "private static Control CreateEditor(string instanceId, DesktopFormField field)";
        var desktopFactoryStart = desktopHost.IndexOf(desktopFactoryStartMarker, StringComparison.Ordinal);
        var desktopFactoryEnd = desktopFactoryStart < 0 ? -1 : desktopHost.IndexOf("\n    private static Control CreateIcon", desktopFactoryStart, StringComparison.Ordinal);
        if (mauiFactoryStart < 0 || mauiFactoryEnd < 0 || desktopFactoryStart < 0 || desktopFactoryEnd < 0)
            throw new InvalidOperationException("Desktop or MAUI editor type switch was not found for component parity coverage.");
        var mauiFactory = hostSource[mauiFactoryStart..mauiFactoryEnd];
        var desktopFactory = desktopHost[desktopFactoryStart..desktopFactoryEnd];
        foreach (var desktopCase in System.Text.RegularExpressions.Regex.Matches(desktopFactory, "\\\"(?<type>[A-Za-z]+)\\\"(?=\\s*(?:or\\s+\\\"|=>))").Cast<System.Text.RegularExpressions.Match>())
        {
            var componentType = desktopCase.Groups["type"].Value;
            if (!mauiFactory.Contains("\"" + componentType + "\"", StringComparison.Ordinal))
                throw new InvalidOperationException($"MAUI Windows editor type switch has no mapping for explicit Desktop UIForm type '{componentType}'.");
        }
        if (!desktopHost.Contains("\"DocumentViewer\" or \"WebView\" => DesktopWebViewHost.Create", StringComparison.Ordinal) ||
            !mauiFactory.Contains("\"DocumentViewer\" => CreateWebView(field)", StringComparison.Ordinal) ||
            !mauiFactory.Contains("\"WebView\" => CreateWebView(field)", StringComparison.Ordinal))
            throw new InvalidOperationException("Desktop and MAUI UIForm WebView/DocumentViewer special mappings do not both target their WebView hosts.");
        foreach (var componentType in AstUiFormSupport.ComponentKinds.Values.Distinct(StringComparer.Ordinal))
        {
            if (!mauiFactory.Contains("\"" + componentType + "\"", StringComparison.Ordinal))
                throw new InvalidOperationException($"MAUI Windows editor type switch has no exact control mapping or capability message for public UIForm type '{componentType}'.");
        }
        foreach (var hiddenFieldContract in new[]
        {
            "\"HiddenField\" => new ContentView { IsVisible = false, InputTransparent = true },",
            "if (field.Type == \"HiddenField\") continue;",
            "field.Type == \"HiddenField\" ? JsonElementValue(field.Value) : editor switch",
            "private static object? JsonElementValue(JsonElement value)"
        })
            if (!hostSource.Contains(hiddenFieldContract, StringComparison.Ordinal))
                throw new InvalidOperationException("MAUI HiddenField must stay out of visual layout and preserve its typed submitted value: " + hiddenFieldContract);
        var fixtureSource = File.ReadAllText(fixture);
        foreach (var windowPositionContract in new[]
        {
            "window.Activated += (_, _) =>",
            "var displayArea = Microsoft.UI.Windowing.DisplayArea.Primary;",
            "var bounds = displayArea.WorkArea;",
            "var pixelPosition = ResolveWindowPosition(bounds.X, bounds.Y, bounds.Width, bounds.Height, 1d,",
            "nativeWindow.AppWindow.Size.Width, nativeWindow.AppWindow.Size.Height",
            "nativeWindow.AppWindow.Move(new Windows.Graphics.PointInt32((int)Math.Round(pixelPosition.X), (int)Math.Round(pixelPosition.Y)))",
            "private static (double X, double Y) ResolveWindowPosition(int areaX, int areaY, int areaWidth, int areaHeight,",
            "var workWidth = areaWidth / scale;",
            "var workHeight = areaHeight / scale;",
            "if (centered) return (x + (workWidth - width) / 2d, y + (workHeight - height) / 2d);",
            "left >= 0 ? x + left : right >= 0 ? x + workWidth - width - right : x,",
            "top >= 0 ? y + top : bottom >= 0 ? y + workHeight - height - bottom : y);"
        })
            if (!hostSource.Contains(windowPositionContract, StringComparison.Ordinal))
                throw new InvalidOperationException("MAUI window placement must use the native monitor working area and preserve its screen origin: " + windowPositionContract);
        if (hostSource.Split("ResolveWindowPosition(bounds.X, bounds.Y, bounds.Width, bounds.Height, 1d,", StringSplitOptions.None).Length != 3)
            throw new InvalidOperationException("MAUI initial and Center() placement must share the native pixel-space work-area resolver.");
        if (!desktopHost.Contains("window.Screens.Primary?.WorkingArea", StringComparison.Ordinal) ||
            !hostSource.Contains("var displayArea = Microsoft.UI.Windowing.DisplayArea.Primary;", StringComparison.Ordinal))
            throw new InvalidOperationException("MAUI and Desktop window placement must both use the primary monitor working area.");
        if (hostSource.Contains("var screenWidth = display.Width / display.Density;", StringComparison.Ordinal) ||
            hostSource.Contains("Math.Max(0, (display.Width / display.Density - window.Width) / 2)", StringComparison.Ordinal))
            throw new InvalidOperationException("MAUI window placement regressed to full-display coordinates instead of the monitor working area.");
        if (!fixtureSource.Contains("document.Source = Array(CByte(37), CByte(80), CByte(68), CByte(70), CByte(45), CByte(49))", StringComparison.Ordinal) ||
            !fixtureSource.Contains("htmlDocument.Html = \"<html><meta charset='utf-8'>", StringComparison.Ordinal))
            throw new InvalidOperationException("MAUI UIForm fixture omits UIDocumentViewer PDF byte-source and UTF-8 HTML assignments.");
        var uiFormSurface = File.ReadAllText(Path.Combine(repo.FullName, "src", "XPScript.Compiler", "AstUiFormSupport.cs"));
        if (!uiFormSurface.Contains("new AstNativeObjectSurface.Member(\"UIDocumentViewer\", \"ShowPrintUI\", \"void\", [], [], false, false, false)", StringComparison.Ordinal) ||
            !uiFormSurface.Contains("new AstNativeObjectSurface.Member(\"UIDocumentViewer\", \"PrintToPdf\", \"void\", [\"object?\"], [\"path\"], false, false, false)", StringComparison.Ordinal))
            throw new InvalidOperationException("UIDocumentViewer.PrintToPdf is missing from the strict AST API surface.");
        var documentPrintFixture = File.ReadAllText(Path.Combine(repo.FullName, "tests", "ast-compile-probe", "ui-webview-component-surface.xps"));
        if (!documentPrintFixture.Contains("document.ShowPrintUI()", StringComparison.Ordinal) || !documentPrintFixture.Contains("document.PrintToPdf(\"document.pdf\")", StringComparison.Ordinal))
            throw new InvalidOperationException("Executable WebView surface fixture does not compile UIDocumentViewer print operations.");
        if (!fixtureSource.Contains("Dim password As New UIPassword(\"password\")", StringComparison.Ordinal) ||
            !fixtureSource.Contains("Dim notes As New UITextArea(\"notes\")", StringComparison.Ordinal) ||
            !hostSource.Contains("\"PasswordField\" => new Entry { Text = string.Empty, Placeholder = field.Placeholder, MaxLength = TextMaxLength(field), IsPassword = true", StringComparison.Ordinal) ||
            !hostSource.Contains("\"TextArea\" => new Editor { Text = FieldText(field), Placeholder = field.Placeholder, MaxLength = TextMaxLength(field), IsEnabled = field.Enabled, IsReadOnly = field.ReadOnly, AutoSize = EditorAutoSizeOption.TextChanges, MinimumHeightRequest = 96", StringComparison.Ordinal))
            throw new InvalidOperationException("MAUI PasswordField masking or multiline TextArea fixture/host contract is missing.");
        Console.WriteLine("AST_UIFORM_DOCUMENT_VIEWER_SHARED_DESKTOP_MAUI_OK");
        var keyboardFixture = File.ReadAllText(Path.Combine(repo.FullName, "samples", "maui-windows-keyboard-shortcuts.xps"));
        foreach (var keyboardFixtureContract in new[]
        {
            "name.TabIndex = 40",
            "save.TabIndex = 10",
            "middle.TabIndex = 20",
            "save.HotKey = \"Ctrl+S\"",
            "save.AccessKey = \"S\"",
            "name.AccessKey = \"N\"",
            "save.OnClick = SaveClicked",
            "name.OnFocus = FocusChanged",
            "middle.OnFocus = FocusChanged"
        })
            if (!keyboardFixture.Contains(keyboardFixtureContract, StringComparison.Ordinal))
                throw new InvalidOperationException("MAUI keyboard interaction sample is missing: " + keyboardFixtureContract);
        foreach (var buttonFocusContract in new[]
        {
            "nativeElement.TabIndex = focusProperties.TabIndex;",
            "nativeButton.IsTabStop = focusProperties.Focusable && focusProperties.IsTabStop && !focusProperties.AccessibilityHidden;",
            "ConditionalWeakTable<Button, object> ButtonFocusHandlers",
            "if (button.Handler is null && !ButtonFocusHandlers.TryGetValue(button, out _))",
            "ButtonFocusHandlers.Add(button, new object());",
            "buttonFocusProperties[button.Name]",
            "if (field.AccessKey.Length > 0) AttachAccessKey(editor, field.AccessKey);",
            "if (button.AccessKey.Length > 0) AttachAccessKey(action, button.AccessKey);",
            "Microsoft.UI.Xaml.Automation.AutomationProperties.SetAccessKey(nativeView, accessKey);",
            "AttachButtonAccessKey(action);",
            "nativeButton.AccessKeyInvoked += OnAccessKeyInvoked;",
            "button.SendClicked();",
            "if (button.TryGetProperty(\"tabIndex\", out var tabIndex) && tabIndex.TryGetInt32(out var parsedTabIndex)) focusProperties.TabIndex = parsedTabIndex;",
            "private static void ApplyButtonFocusProperties(Button button, FocusProperties focusProperties, string name, string description, string helpText)",
            "AutomationProperties.SetName(button, name.Length > 0 ? name : null);",
            "SemanticProperties.SetHint(button, description.Length > 0 ? description : null);",
            "AutomationProperties.SetHelpText(button, helpText.Length > 0 ? helpText : null);",
            "if (button.TryGetProperty(\"accessibilityHidden\", out var accessibilityHidden) && accessibilityHidden.ValueKind is JsonValueKind.True or JsonValueKind.False)",
            "private static FocusTarget[] OrderedFocusableTargets(FormRequest request, EnabledState state)",
            "private static FocusTarget? NextFocusTarget(FocusTarget[] ordered, string currentField, int direction)",
            "public static string FocusNext(string instanceId, string currentField, int direction)",
            "return next.Name;",
            "state.FocusTargets.ContainsKey(next.Name)",
            "else if (EnabledStates.TryGetValue(instanceId, out var state) && state.Buttons.TryGetValue(fieldName, out var button)) button.Focus();",
            "private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Button, System.Collections.Generic.List<Microsoft.UI.Xaml.Input.KeyboardAccelerator>> ButtonShortcutAccelerators",
            "ApplyButtonHotKey(action, button.HotKey);",
            "private static void ApplyButtonHotKey(Button button, string hotKey)",
            "nativeButton.KeyboardAccelerators.Add(accelerator);",
            "nativeButton.KeyboardAccelerators.Remove(oldAccelerator);",
            "private static bool TryCreateKeyboardAccelerator(string hotKey, out Microsoft.UI.Xaml.Input.KeyboardAccelerator accelerator)",
            "button.SendClicked();",
            "Windows.System.VirtualKeyModifiers.Control",
            "Windows.System.VirtualKeyModifiers.Menu",
            "Windows.System.VirtualKeyModifiers.Shift"
        })
            if (!hostSource.Contains(buttonFocusContract, StringComparison.Ordinal))
                throw new InvalidOperationException("MAUI button focus/shortcut contract is missing: " + buttonFocusContract);
        foreach (var eventContract in new[]
        {
            "WireComponentEvents(action, button.Name, false, button.HasDoubleClickHandler, button.HasRightClickHandler || request.OnRightClickHandler.Length > 0, button.HasFocusHandler, button.HasBlurHandler, button.HasKeyDownHandler, button.HasKeyUpHandler,",
            "if (doubleClick) view.GestureRecognizers.Add(new TapGestureRecognizer { NumberOfTapsRequired = 2, Command = new Command(() => Dispatch(\"doubleclick\")) });",
            "if (focus) view.Focused += (_, _) => Dispatch(\"focus\");",
            "if (blur) view.Unfocused += (_, _) => Dispatch(\"blur\");",
            "DispatchFormRightClick(name, request, editors, validationLabels, gridViews, buttons);",
            "Dispatch(\"keydown\", CreateKeyPayload(args))",
            "Dispatch(\"keyup\", CreateKeyPayload(args))",
            "var dispatch = adapter?.GetMethod(\"DispatchSubmit\", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);",
            "JsonSerializer.Serialize(ReadEditorValues(request, editors));",
            "dispatch?.Invoke(null, [request.InstanceId, kind + \":\" + name, submitted])"
        })
            if (!hostSource.Contains(eventContract, StringComparison.Ordinal))
                throw new InvalidOperationException("MAUI button event routing contract is missing: " + eventContract);
        if (!hostSource.Contains("WireComponentEvents(action, button.Name, false,", StringComparison.Ordinal) ||
            !hostSource.Contains("DispatchFieldEvent(kind, name, request, editors, validationLabels, gridViews, buttons, payload);", StringComparison.Ordinal))
            throw new InvalidOperationException("MAUI button component name is not preserved through event dispatch as EventId.");
        Console.WriteLine("AST_MAUI_BUTTON_EVENT_ROUTING_CONTRACT_OK");
        var hotKeyMethodStart = hostSource.IndexOf("    internal static bool HotKeyMatches(string hotKey, string key,", StringComparison.Ordinal);
        var hotKeyMethodEnd = hostSource.IndexOf("\n    }", hotKeyMethodStart, StringComparison.Ordinal) + "\n    }".Length;
        if (hotKeyMethodStart < 0 || hotKeyMethodEnd <= hotKeyMethodStart)
            throw new InvalidOperationException("MAUI shortcut chord matcher was not found or did not close.");
        var hotKeyMethod = hostSource[hotKeyMethodStart..hotKeyMethodEnd].Replace("internal static bool HotKeyMatches", "public static bool HotKeyMatches", StringComparison.Ordinal);
        var hotKeyProbe = "using System; public static class HotKeyProbe { " + hotKeyMethod + " public static bool[] Verify() => new[] { HotKeyMatches(\"Ctrl+S\", \"S\", true, false, false, false), !HotKeyMatches(\"Ctrl+S\", \"S\", false, false, false, false), !HotKeyMatches(\"Ctrl+S\", \"S\", true, true, false, false), HotKeyMatches(\"Ctrl+Shift+S\", \"s\", true, false, true, false), HotKeyMatches(\"Alt+F4\", \"F4\", false, true, false, false), HotKeyMatches(\"Meta+K\", \"K\", false, false, false, true), !HotKeyMatches(\"Ctrl+S+X\", \"S\", true, false, false, false) }; }";
        var hotKeyTree = CSharpSyntaxTree.ParseText(hotKeyProbe);
        var hotKeyReferences = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator).Select(path => MetadataReference.CreateFromFile(path));
        var hotKeyCompilation = CSharpCompilation.Create("MauiHotKeyProbe" + Guid.NewGuid().ToString("N"), [hotKeyTree], hotKeyReferences, new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        using var hotKeyImage = new MemoryStream();
        var hotKeyEmit = hotKeyCompilation.Emit(hotKeyImage);
        if (!hotKeyEmit.Success) throw new InvalidOperationException(string.Join(Environment.NewLine, hotKeyEmit.Diagnostics));
        var hotKeyResults = (bool[])Assembly.Load(hotKeyImage.ToArray()).GetType("HotKeyProbe")!.GetMethod("Verify")!.Invoke(null, null)!;
        if (hotKeyResults.Any(result => !result)) throw new InvalidOperationException("MAUI shortcut chord matching failed: " + string.Join(",", hotKeyResults));
        Console.WriteLine("AST_MAUI_BUTTON_TABINDEX_HOTKEY_RUNTIME_OK");
        var containerFixtureSource = File.ReadAllText(Path.Combine(repo.FullName, "tests", "ast-compile-probe", "maui-containers-probe.xps"));
        var rootPageXaml = hostSource.Split("public const string RootPageXaml = \"\"\"", StringSplitOptions.None).ElementAtOrDefault(1)?.Split("\"\"\";", StringSplitOptions.None).FirstOrDefault() ?? string.Empty;
        if (rootPageXaml.Contains("<Label", StringComparison.OrdinalIgnoreCase) || !rootPageXaml.Contains("<Grid />", StringComparison.Ordinal))
            throw new InvalidOperationException("MAUI startup page must stay visually empty so it does not add headings behind the UIForm window.");
        foreach (var required in new[]
        {
            "\"TextField\" => new Entry { Text = field.Password ? string.Empty : FieldText(field), Placeholder = field.Placeholder, MaxLength = TextMaxLength(field), IsPassword = field.Password",
            "\"PasswordField\" => new Entry { Text = string.Empty, Placeholder = field.Placeholder, MaxLength = TextMaxLength(field), IsPassword = true",
            "\"EmailField\" => new Entry { Text = FieldText(field), Placeholder = field.Placeholder, MaxLength = TextMaxLength(field), Keyboard = Keyboard.Email",
            "\"UrlField\" => new Entry { Text = FieldText(field), Placeholder = field.Placeholder, MaxLength = TextMaxLength(field), Keyboard = Keyboard.Url",
            "\"TelField\" => new Entry { Text = FieldText(field), Placeholder = field.Placeholder, MaxLength = TextMaxLength(field), Keyboard = Keyboard.Telephone",
            "\"RichTextField\" => new Editor { Text = FieldText(field), Placeholder = field.Placeholder",
            "IsPassword = field.Password",
            "\"TextArea\" => new Editor { Text = FieldText(field)",
            "AutoSize = EditorAutoSizeOption.TextChanges",
            "\"Map\" => CreateCapabilityMessage(\"Map is not available in the desktop UIForm host.\")",
            "\"Select\" => CreateSingleChoice(field)",
            "_ => CreateCapabilityMessage($\"UIForm component type '{field.Type}' is not supported by the MAUI Windows host.\")",
            "\"WeekField\" => new WeekFieldView(field)",
            "case WeekFieldView weekField: weekField.SetValue(text); break;",
            "WeekFieldView weekField => weekField.Value",
            "case WeekFieldView weekField: weekField.ValueChanged += Dispatch; break;",
            "if (editor is WeekFieldView weekField) weekField.SetEnabled(enabled);",
            "if (editor is WeekFieldView weekField) weekField.SetReadOnly(readOnly.GetBoolean());",
            "private readonly DatePicker _date = new() { AutomationId = \"DatePicker\" };",
            "private readonly TimePicker _time = new() { AutomationId = \"TimePicker\" };",
            "\"ListView\" => new ListViewControl(field, request.InstanceId)",
            "_listLayout = new Grid { RowSpacing = 0 };",
            "_header = new Grid { ColumnSpacing = 8, BackgroundColor = Colors.LightGray, Padding = new Thickness(6) };",
            "FontAttributes = FontAttributes.Bold",
            "new ColumnDefinition(GridLength.Star)",
            "LineBreakMode = LineBreakMode.TailTruncation",
            "_listLayout.MinimumHeightRequest = 120;",
            "_listLayout.MaximumHeightRequest = 480;",
            "if (accepted) completion.TrySetResult(JsonSerializer.Serialize(new { result = \"OK\", values = acceptedDefaultButtonValues }))",
            "if (accepted && (!button.HasClickHandler || button.Result.Length > 0))",
            "new Button { Text = \"Cancel\", Command = new Command(() => completion.TrySetResult(\"{\\\"result\\\":\\\"Cancel\\\"}\")) }",
            "if (response.RootElement.TryGetProperty(\"accepted\", out var result) && result.ValueKind == JsonValueKind.False) accepted = false;",
            "private static void DispatchFieldEvent(string kind, string name, FormRequest request",
            "if (ApplyingActionState.TryGetValue(request.InstanceId, out var applying) && applying > 0) return;",
            "var width = request.Width > 0 ? request.Width : 640;",
            "var height = request.Height > 0 ? request.Height : 480;",
            "window.Width = width;",
            "window.Height = height;",
            "if (field.TryGetProperty(\"label\", out var fieldLabel) && fieldLabel.ValueKind == JsonValueKind.String",
            "var renderedLabel = (labelContainer as Layout)?.Children.OfType<Label>().FirstOrDefault();",
            "if (editor is MauiCarouselView carousel && field.TryGetProperty(\"carouselIndex\", out var carouselIndex)",
            "AutomationId = field.Name + \"__counter\"",
            "SemanticProperties.SetDescription(image, field.ImageAltText);",
            "public void SetIndex(int index)",
            "if (grid.TryGetProperty(\"width\", out var width)) view.WidthRequest",
            "if (grid.TryGetProperty(\"height\", out var height)) view.HeightRequest",
            "private readonly TaskCompletionSource<bool> _webViewReady = new(TaskCreationOptions.RunContinuationsAsynchronously);",
            "view.WaitForReadinessBeforeDispatch(command);",
            "internal static void WaitForReadinessBeforeDispatch(Task<bool> readiness, string command, bool isMainThread)",
            "MAUI UIForm WebView2 is still initializing on the UI thread; retry this command after initialization.",
            "nativeView.CoreWebView2Initialized += (_, args) =>",
            "if (args.Exception is null && nativeView.CoreWebView2 is not null) _webViewReady.TrySetResult(true);",
            "args.Exception ?? new InvalidOperationException(\"WebView2 initialization completed without a CoreWebView2 instance.\")",
            "readiness.WaitAsync(TimeSpan.FromSeconds(15)).GetAwaiter().GetResult()",
            "MAUI UIForm WebView2 did not initialize within 15 seconds.",
            "foreach (var child in view.Children.OfType<View>().SelectMany(DescendantViews).Distinct())",
            "private sealed record FormField(int RenderIndex, string Name, string Id, string ParentId, string Label, string Type, JsonElement Value, string[] Values, bool Visible, bool Enabled, bool OwnEnabled, FormOption[] Options, string Placeholder, bool Password, bool ReadOnly, bool Required, string RegexPattern",
            "private sealed record FormButton(int RenderIndex, string Name, string Id, string ParentId, string Label, string Result, bool Visible, bool OwnVisible, bool Enabled, bool OwnEnabled, int Row, int Column, int ColumnSpan, int RowSpan, int SiblingIndex, bool HasClickHandler, bool HasDoubleClickHandler, bool HasRightClickHandler, bool HasFocusHandler, bool HasBlurHandler, bool HasKeyDownHandler, bool HasKeyUpHandler, string Font, double FontSize, double Width, double Height, double CornerRadius, bool Focusable, bool IsTabStop, bool AccessibilityHidden, int TabIndex, string HotKey, string AccessibleName, string AccessibleDescription, string AccessibleHelpText, string AccessKey, string TabName);",
            "string AccessKey, bool HasSearchHandler, int SearchMinimumCharacters, string DataSourceUrl, bool RemoteSearch, string SearchParameter, string ValueParameter, string ValueMember, string LabelMember, int RemoteSearchMaxResults, string TabName);",
            "long? MinLength, long? MaxLength, bool MultiSelect",
            "nativeView.IsTabStop = focusProperties.Focusable && focusProperties.IsTabStop && !focusProperties.AccessibilityHidden;",
            "nativeView.AllowFocusOnInteraction = focusProperties.Focusable && !focusProperties.AccessibilityHidden;",
            "nativeView.TabIndex = focusProperties.TabIndex;",
            "AutomationProperties.SetHelpText(view, helpText.Length > 0 ? helpText : null);",
            "var accessibleHelp = FormatAccessibilityHelp(field.AccessibleDescription, field.AccessibleHelpText, field.Required);",
            "FormatAccessibilityHelp(definition.AccessibleDescription, definition.AccessibleHelpText, required.GetBoolean())",
            "ApplyAccessibility(editor, field.AccessibleName, field.AccessibleDescription, accessibleHelp, fieldFocusProperties[field.Name]);",
            "internal static string FormatAccessibilityHelp(string description, string helpText, bool required)",
            "if (completion is not null && request.ValidationSummary) layout.Children.Add(validationSummary);",
            "if (!accepted && request.ShowValidationErrors)",
            "request.AnnounceValidationErrors && errorCount > 0",
            "request.FocusFirstError && request.InitialFocus.Length == 0 && invalidField is not null",
            "bool ShowValidationErrors, bool ValidationSummary, bool FocusFirstError, bool AnnounceValidationErrors",
            "view.HandlerChanged += (_, _) => ApplyNativeFocusProperties();",
            "ApplyNativeFocusProperties();",
            "case SingleChoicePicker choice: choice.SetSelectedValue(text); break;",
            "case ListChoiceView listChoice when field.MultiSelect",
            "listChoice.SetValues(text.Split(",
            "case ChoiceGroupView choiceGroup: choiceGroup.SetSelectedValue(text); break;",
            "field.TryGetProperty(\"accessibleName\", out var accessibleName)",
            "field.TryGetProperty(\"accessibleDescription\", out var description)",
            "field.TryGetProperty(\"accessibleHelpText\", out var help)",
            "field.TryGetProperty(\"accessibilityHidden\", out var hidden)",
            "ApplyAccessibility(editor, nameValue, descriptionValue, helpValue, focusProperties, attachHandler: false);",
            "private static void ApplyAccessibility(View view, string name, string description, string helpText, FocusProperties focusProperties, bool attachHandler = true)",
            "public void SetSelectedValue(string value) => SetValues(value.Length == 0 ? new HashSet<string>(StringComparer.Ordinal)",
            "var wasUpdatingSelection = _updatingSelection;",
            "finally { _updatingSelection = wasUpdatingSelection; }",
            "AutomationProperties.SetIsInAccessibleTree(view, !focusProperties.AccessibilityHidden);",
            "Regex.IsMatch(validationValue, definition.RegexPattern, System.Text.RegularExpressions.RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(250))",
            "if (field.TryGetProperty(\"maxLength\", out var maxLength) && maxLength.ValueKind == JsonValueKind.Number && maxLength.TryGetInt32(out var maxLengthValue))",
            "if (editor is Entry lengthEntry) lengthEntry.MaxLength = limit;",
            "if (editor is Editor lengthEditor) lengthEditor.MaxLength = limit;",
            "numericEntry.Text = ClampNumericText(numericEntry.Text, minimum, maximum);",
            "private static string ClampNumericText(string? text, double? minimum, double? maximum)",
            "private sealed class RangeControlView : ContentView",
            "DefaultIfEmpty(request.GridColumns).Max()",
            "int GridColumns, double Width, double Height",
            "Padding = field.Padding > 0 ? field.Padding : 8",
            "WidthRequest = field.Width > 0 ? field.Width : -1",
            "HeightRequest = field.Height > 0 ? field.Height : -1",
            "StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle",
            "BackgroundColor = !string.IsNullOrWhiteSpace(field.Background)",
            "MaximumHeightRequest = field.Height > 0 ? field.Height : 320",
            "Content = new VerticalStackLayout { Spacing = 4, MinimumHeightRequest = 24 }",
            "new VerticalStackLayout { Padding = 16, Spacing = 8 }",
            "var reservedRows = ordered.Where(item => item.Row >= 0)",
            "while (reservedRows.Contains(nextRow)) nextRow++;",
            "nextRow = Math.Max(nextRow, row + item.RowSpan);",
            "new Grid { ColumnSpacing = 0, RowSpacing = 8, Padding = new Thickness(Math.Max(0, padding)) }",
            "private sealed record FormGrid(string Name, string Id, string ParentId, int Columns, bool Enabled, bool OwnEnabled, bool Visible, bool OwnVisible, int Row, int Column, int ColumnSpan, int RowSpan, int SiblingIndex, string Font, double FontSize, double Width, double Height, string Background, double Padding, string TabName)",
            "private static Grid CreateGrid(int columns, double width = 0, double height = 0, string background = \"\", double padding = 0)",
            "if (width > 0) grid.WidthRequest = width;",
            "if (height > 0) grid.HeightRequest = height;",
            "Color.TryParse(background, out var parsedBackground)",
            "grid.Children.OfType<View>().SelectMany(DescendantViews).Distinct()",
            "public void SetBounds(double minimum, double maximum, double? step = null)",
            "rangeControl.SetBounds(parsedRangeMinimum, parsedRangeMaximum, step);",
            "nativeSlider.StepFrequency = _step;",
            "nativeSlider.SnapsTo = Microsoft.UI.Xaml.Controls.Primitives.SliderSnapsTo.StepValues;",
            "var snapped = SnapValue(args.NewValue, _slider.Minimum, _slider.Maximum, _step);",
            "if (Math.Abs(snapped - args.NewValue) > 0.0000001)",
            "try { _slider.Value = snapped; }",
            "picker.Date = ClampDate(date, picker.MinimumDate, picker.MaximumDate);",
            "picker.MinimumDate = minimum.Date;",
            "picker.MaximumDate = maximum.Date;",
            "if (field.TryGetProperty(\"dateMinimum\", out var dateMinimum)",
            "if (field.TryGetProperty(\"dateMaximum\", out var dateMaximum)",
            "var state = dispatch?.Invoke(null, [request.InstanceId, \"submit:OK\", JsonSerializer.Serialize(acceptedDefaultButtonValues)]) as string;",
            "if (response.RootElement.TryGetProperty(\"accepted\", out var result) && result.ValueKind == JsonValueKind.False) accepted = false;",
            "internal static DateTime ClampDate(DateTime value, DateTime? minimum, DateTime? maximum)",
            "Value = SnapValue(field.RangeValue, minimum, maximum, _step)",
            "case RangeControlView range: range.ValueChanged += Dispatch; break;",
            "internal static double[]? NormalizeRange(double current, double minimum, double maximum, double step = 0)",
            "kind is \"keydown\" or \"keyup\" ? JsonSerializer.Serialize(payload ?? new { key = string.Empty })",
            "private static string SerializeEditorEventValue(View? editor, FormField field)",
            "return value is IEnumerable enumerable && value is not string",
            "return MainThread.InvokeOnMainThreadAsync(() => view.Command(command, argument)).GetAwaiter().GetResult();",
            "PointerUpdateKind.RightButtonReleased",
            "private static object CreateKeyPayload(Microsoft.UI.Xaml.Input.KeyRoutedEventArgs args)",
            "AutomationProperties.SetIsInAccessibleTree(validationLabel, true);",
            "AutomationId = field.Name + \"__validation\"",
            "ctrlKey = modifiers.HasFlag(Windows.UI.Core.CoreVirtualKeyStates.Down)",
            "var attachedNativeElements = new HashSet<Microsoft.UI.Xaml.UIElement>(ReferenceEqualityComparer.Instance)",
            "foreach (var descendant in DescendantViews(view))",
            "descendant.Handler?.PlatformView is not Microsoft.UI.Xaml.UIElement nativeElement || !attachedNativeElements.Add(nativeElement)",
            "foreach (var descendant in DescendantViews(view)) descendant.HandlerChanged += (_, _) => AttachNativeInputHandlers()",
            "case \"adapterinfo\": return \"WebView2 (MAUI Windows)\"",
            "private string ExecuteEditCommand(string command)",
            "private static void AttachButtonAccessKey(Button button)",
            "nativeButton.AccessKeyInvoked += OnAccessKeyInvoked;",
            "if (field.AccessKey.Length > 0) AttachAccessKey(editor, field.AccessKey);",
            "if (button.AccessKey.Length > 0) AttachAccessKey(action, button.AccessKey);",
            "AttachButtonAccessKey(action);",
            "core.ExecuteScriptAsync(\"document.execCommand(\" + JsonSerializer.Serialize(command) + \")\")",
            "NumberOfTapsRequired = 1,",
            "Microsoft.UI.Xaml.UIElement.DoubleTappedEvent",
            "Microsoft.UI.Xaml.Input.DoubleTappedEventHandler",
            "private void DispatchPointer(int clickedIndex, string kind, bool selectClickedRow)",
            "private sealed class TimeFieldView : ContentView",
            "timeField.ValueChanged += Dispatch;",
            "if (args.PropertyName != TimePicker.TimeProperty.PropertyName || _normalizing) return;",
            "internal static TimeSpan Clamp(TimeSpan value, TimeSpan? minimum, TimeSpan? maximum)",
            "private DateTime? _minimum;",
            "private DateTime? _maximum;",
            "public void SetMinimum(DateTime? minimum)",
            "public void SetMaximum(DateTime? maximum)",
            "internal static DateTime Clamp(DateTime value, DateTime? minimum, DateTime? maximum)",
            "public event Action? ValueChanged;",
            "_date.DateSelected += (_, _) =>",
            "private void Normalize()",
            "if (args.PropertyName != TimePicker.TimeProperty.PropertyName || _normalizing) return;",
            "if (_normalizing) return;",
            "ValueChanged?.Invoke();",
            "case DateTimePickerView dateTimePicker: dateTimePicker.ValueChanged += Dispatch; break;",
            "private sealed record FormTab(string Name, string Label, string Background, string FontColor, string Font, double FontSize, bool Bold,",
            "if (!request.TabPlacement.Equals(\"Bottom\", StringComparison.OrdinalIgnoreCase)) tabHost.Children.Add(headers);",
            "tabHost.Children.Add(panel);",
            "if (request.TabPlacement.Equals(\"Bottom\", StringComparison.OrdinalIgnoreCase)) tabHost.Children.Add(headers);",
            "if (header is not null) ApplyTabStyle(header, tab, active);",
            "container.IsVisible = field.Visible && field.TabName.Equals(activeTab, StringComparison.OrdinalIgnoreCase);",
            "MAUI UIForm WebView PlatformHandle is not available on Windows."
        })
            if (!hostSource.Contains(required, StringComparison.Ordinal))
                throw new InvalidOperationException("MAUI Windows control/submit host contract is missing: " + required);
        const string reactiveDispatchGuard = "if (ApplyingActionState.TryGetValue(request.InstanceId, out var applying) && applying > 0) return;";
        if (hostSource.Split(reactiveDispatchGuard, StringSplitOptions.None).Length - 1 != 1 ||
            !hostSource.Contains("var deferredSelectionChanges = new List<string>();", StringComparison.Ordinal) ||
            !hostSource.Contains("foreach (var name in deferredSelectionChanges)", StringComparison.Ordinal))
            throw new InvalidOperationException("MAUI reactive state application must suppress incidental native events and defer explicit option-driven selection changes until state application ends.");
        if (!compilerSource.Contains(".Replace(\"public void FocusNext() => MoveFocus(1);\", \"public void FocusNext() { var current = XPScriptUIMauiAdapter.GetFocusedField(InstanceId); var next = XPScriptUIMauiAdapter.FocusNext(InstanceId, current, 1); if (next.Length > 0) FocusHostTarget(next); else MoveFocus(1); }\", StringComparison.Ordinal)", StringComparison.Ordinal) ||
            !compilerSource.Contains(".Replace(\"public void FocusPrevious() => MoveFocus(-1);\", \"public void FocusPrevious() { var current = XPScriptUIMauiAdapter.GetFocusedField(InstanceId); var next = XPScriptUIMauiAdapter.FocusNext(InstanceId, current, -1); if (next.Length > 0) FocusHostTarget(next); else MoveFocus(-1); }\", StringComparison.Ordinal)", StringComparison.Ordinal))
            throw new InvalidOperationException("MAUI FocusNext/FocusPrevious must route from the actual native focused control and apply exactly the shared selected target.");
        if (!adapterSource.Contains("public static string FocusNext(string instanceId, string currentField, int direction) => InvokeHostResult(\"FocusNext\", instanceId, currentField, direction) as string ?? string.Empty;", StringComparison.Ordinal) ||
            !adapterSource.Contains("public static string GetFocusedField(string instanceId) => InvokeHostResult(\"GetFocusedField\", instanceId) as string ?? string.Empty;", StringComparison.Ordinal))
            throw new InvalidOperationException("MAUI focus bridge must return the actual native focus selection to the shared UIForm.");
        if (hostSource.Contains("view.AutomationId = \"xps-tab-\"", StringComparison.Ordinal))
            throw new InvalidOperationException("MAUI TabIndex must not overwrite the control's stable AutomationId.");
        foreach (var rangeContract in new[] { "rating.Minimum = 0", "rating.Maximum = 10", "rating.Step = 0.5" })
            if (!fixtureSource.Contains(rangeContract, StringComparison.Ordinal)) throw new InvalidOperationException("MAUI RangeField fixture is missing: " + rangeContract);
        foreach (var timeContract in new[] { "field.TimeMinimum?.ToString(\"HH:mm:ss\", System.Globalization.CultureInfo.InvariantCulture)", "field.TimeMaximum?.ToString(\"HH:mm:ss\", System.Globalization.CultureInfo.InvariantCulture)" })
            if (!adapterSource.Contains(timeContract, StringComparison.Ordinal)) throw new InvalidOperationException("MAUI time bound serialization is missing: " + timeContract);
        foreach (var dateContract in new[]
        {
            "field.DateMinimum.HasValue ? field.DateMinimum.Value.ToString(\"yyyy-MM-dd\", System.Globalization.CultureInfo.InvariantCulture) : string.Empty",
            "field.DateMaximum.HasValue ? field.DateMaximum.Value.ToString(\"yyyy-MM-dd\", System.Globalization.CultureInfo.InvariantCulture) : string.Empty",
            "form.ShowValidationErrors, form.ValidationSummary, form.FocusFirstError, form.AnnounceValidationErrors, form.InitialFocus"
        })
            if (!adapterSource.Contains(dateContract, StringComparison.Ordinal)) throw new InvalidOperationException("MAUI adapter does not preserve shared UIForm date/validation state: " + dateContract);
        foreach (var fieldType in new[] { "EmailField", "UrlField", "TelField", "RichTextField" })
        {
            var expectedEditor = fieldType == "RichTextField" ? "\"RichTextField\" => new Editor" : "\"" + fieldType + "\" => new Entry";
            if (!adapterSource.Contains("\"" + fieldType + "\"", StringComparison.Ordinal) || !hostSource.Contains(expectedEditor, StringComparison.Ordinal))
                throw new InvalidOperationException("MAUI adapter/host mapping is missing supported field type " + fieldType + ".");
        }
        if (!adapterSource.Contains("form.GridColumns", StringComparison.Ordinal) || !fixtureSource.Contains("Call form.AddGridColumns(3)", StringComparison.Ordinal) ||
            !adapterSource.Contains("Where(grid => grid.Name.Length > 0)", StringComparison.Ordinal) ||
            !hostSource.Contains("DefaultIfEmpty(request.GridColumns).Max()", StringComparison.Ordinal))
            throw new InvalidOperationException("MAUI default UIForm grid column count is not forwarded from the form.");
        foreach (var containerStyle in new[] { "card.Padding = 18", "card.CornerRadius = 9", "card.Background = \"#EEF4FF\"" })
            if (!fixtureSource.Contains(containerStyle, StringComparison.Ordinal)) throw new InvalidOperationException("MAUI container styling fixture is missing: " + containerStyle);
        if (!fixtureSource.Contains("scrollRegion.Height = 180", StringComparison.Ordinal) || !fixtureSource.Contains("Call scrollRegion.Add(history)", StringComparison.Ordinal))
            throw new InvalidOperationException("MAUI bounded ScrollView fixture is missing its configured height or nested component.");
        if (!containerFixtureSource.Contains("Dim cardChild As New UIText(\"cardChild\")", StringComparison.Ordinal) ||
            !containerFixtureSource.Contains("Call card.Add(cardChild)", StringComparison.Ordinal) ||
            !containerFixtureSource.Contains("Dim panelChild As New UIText(\"panelChild\")", StringComparison.Ordinal) ||
            !containerFixtureSource.Contains("Call panel.Add(panelChild)", StringComparison.Ordinal) ||
            !hostSource.Contains("Border { Content: VerticalStackLayout stack } => stack", StringComparison.Ordinal) ||
            !hostSource.Contains("ScrollView scroll when scroll.Content is VerticalStackLayout stack => stack", StringComparison.Ordinal))
            throw new InvalidOperationException("MAUI Card/Panel/ScrollView child attachment contracts are missing from the fixture or host.");
        foreach (var visualFixtureContract in new[]
        {
            "Dim slides As New UICarousel(\"slides\")",
            "slides.Source = Array(slideOne, slideTwo)",
            "slides.OnChange = SlideChanged",
            "Dim logo As New UIImage(\"logo\")",
            "logo.ImageAltText = \"Blue product logo\"",
            "Call form.Add(slides)",
            "Call form.Add(logo)"
        })
            if (!containerFixtureSource.Contains(visualFixtureContract, StringComparison.Ordinal))
                throw new InvalidOperationException("MAUI Carousel/Image interaction fixture is missing: " + visualFixtureContract);
        foreach (var containerSize in new[] { "card.Width = 280", "card.Height = 160", "panel.Width = 300", "panel.Height = 180", "scrollRegion.Height = 120" })
            if (!containerFixtureSource.Contains(containerSize, StringComparison.Ordinal)) throw new InvalidOperationException("MAUI container sizing fixture is missing: " + containerSize);
        foreach (var containerSize in new[] { "card.Width = 280", "card.Height = 160", "panel.Width = 300", "panel.Height = 180", "scrollRegion.Height = 120" })
            if (!containerFixtureSource.Contains(containerSize, StringComparison.Ordinal)) throw new InvalidOperationException("MAUI container sizing fixture is missing: " + containerSize);
        foreach (var gridStyle in new[] { "details.Font = \"Arial\"", "details.FontSize = 14", "details.Width = 560", "details.Height = 120", "details.Background = \"#A1B2C3\"" })
            if (!fixtureSource.Contains(gridStyle, StringComparison.Ordinal)) throw new InvalidOperationException("MAUI grid typography fixture is missing: " + gridStyle);
        if (!fixtureSource.Contains("rating.OnChange = RatingChanged", StringComparison.Ordinal) ||
            !fixtureSource.Contains("Sub RatingChanged(evt As UIEventObject)", StringComparison.Ordinal) ||
            !hostSource.Contains("case RangeControlView range: range.ValueChanged += Dispatch; break;", StringComparison.Ordinal))
            throw new InvalidOperationException("MAUI RangeField OnChange fixture or native callback wiring is missing.");
        if (!adapterSource.Contains("field.RegexPattern,", StringComparison.Ordinal) ||
            !adapterSource.Contains("if (result.RootElement.TryGetProperty(\"values\", out var values) && values.ValueKind == System.Text.Json.JsonValueKind.Object)", StringComparison.Ordinal) ||
            !fixtureSource.Contains("name.RegexPattern = \"^[A-Za-z ]{2,40}$\"", StringComparison.Ordinal) ||
            !fixtureSource.Contains("name.MaxLength = 40", StringComparison.Ordinal) ||
            !hostSource.Contains("case \"platformhandle\": throw new NotSupportedException", StringComparison.Ordinal) ||
            !adapterSource.Contains("public static string WebViewCommand(string instanceId, string fieldName, string command, string? argument)", StringComparison.Ordinal) ||
            !File.ReadAllText(Path.Combine(repo.FullName, "src", "XPScript.Compiler", "AstCompiler.cs")).Contains(
                ".Replace(\"XPScriptUIDesktopAdapter.WebViewCommand(\", \"XPScriptUIMauiAdapter.WebViewCommand(\", StringComparison.Ordinal)", StringComparison.Ordinal) ||
            !fixtureSource.Contains("Dim preview As New UIWebView(\"preview\")", StringComparison.Ordinal))
            throw new InvalidOperationException("MAUI Windows fixture or WebView bridge contract is missing.");
        var sharedRuntime = File.ReadAllText(Path.Combine(repo.FullName, "src", "XPScript.Compiler", "UIExtensionRuntimeSource.cs"));
        var dispatcherSource = File.ReadAllText(Path.Combine(repo.FullName, "src", "XPScript.Compiler", "UIFormEventDispatcherPostProcessor.cs"));
        if (!adapterSource.Contains("grid.Height ?? 0, grid.Background, grid.Padding, grid.TabName", StringComparison.Ordinal) ||
            !adapterSource.Contains("double Height, string Background, double Padding, string TabName);", StringComparison.Ordinal) ||
            !dispatcherSource.Contains("background = grid.Background", StringComparison.Ordinal) ||
            !dispatcherSource.Contains("padding = grid.Padding", StringComparison.Ordinal))
            throw new InvalidOperationException("MAUI initial/reactive grid background is not forwarded through the UIForm state bridge.");
        foreach (var focusStateContract in new[]
        {
            "focusable = button.Focusable,",
            "isTabStop = button.IsTabStop,",
            "tabIndex = button.TabIndex,",
            "accessibilityHidden = button.AccessibilityHidden,"
        })
            if (!dispatcherSource.Contains(focusStateContract, StringComparison.Ordinal))
                throw new InvalidOperationException("Shared UIForm action state omits live button focus metadata: " + focusStateContract);
        foreach (var accessibleStateContract in new[]
        {
            "accessibleName = button.AccessibleName,",
            "accessibleDescription = button.AccessibleDescription,",
            "accessibleHelpText = button.AccessibleHelpText,"
        })
            if (!dispatcherSource.Contains(accessibleStateContract, StringComparison.Ordinal))
                throw new InvalidOperationException("Shared UIForm action state omits live button accessibility metadata: " + accessibleStateContract);
        if (!sharedRuntime.Contains(".Where(candidate => candidate.Enabled && candidate.Focusable && candidate.IsTabStop && !candidate.AccessibilityHidden)", StringComparison.Ordinal))
            throw new InvalidOperationException("UIForm FocusNext/FocusPrevious must skip disabled fields.");
        if (!sharedRuntime.Contains("if (submitted.Length > 0 && field.RegexPattern.Length > 0)", StringComparison.Ordinal) ||
            !dispatcherSource.Contains("minLength = field.MinLength,", StringComparison.Ordinal) ||
            !dispatcherSource.Contains("maxLength = field.MaxLength,", StringComparison.Ordinal) ||
            !dispatcherSource.Contains("catch (XPScriptRuntimeException) { return SerializeActionState(false); }", StringComparison.Ordinal))
            throw new InvalidOperationException("UIForm shared regex submit validation or rejected-submit action state is missing.");
        var captured = await AstCompiler.GenerateSourceForDestinationAsync(fixture, output, "maui-windows", allowDynamicMembers: false);
        if (captured.Length == 0 || !captured.Contains("XPScriptUIMauiAdapter", StringComparison.Ordinal))
            throw new InvalidOperationException("MAUI fixture did not bind through the common UIForm AST surface.");
        var desktopCaptured = await AstCompiler.GenerateSourceForDestinationAsync(fixture, output, "desktop", allowDynamicMembers: false);
        if (desktopCaptured.Contains("internal static class XPScriptUIMauiAdapter", StringComparison.Ordinal) || desktopCaptured.Contains("namespace XPScript.MauiWindows", StringComparison.Ordinal))
            throw new InvalidOperationException("MAUI adapter/host implementation leaked into the non-MAUI desktop destination.");
        Console.WriteLine("AST_MAUI_WINDOWS_DESTINATION_ISOLATION_OK");
        if (!captured.Contains("Minimum = ((decimal)(0L))", StringComparison.Ordinal) || !captured.Contains("Maximum = ((decimal)(10L))", StringComparison.Ordinal) || !captured.Contains("Step = (double)(0.5D)", StringComparison.Ordinal))
            throw new InvalidOperationException("MAUI RangeField integer bounds were not widened to Decimal in generated code.");
        if (!captured.Contains("RatingChanged", StringComparison.Ordinal) ||
            CompilerSymbolCatalog.Find("UIComponent.OnChange") is null ||
            CompilerSymbolCatalog.Find("UIRange.Value")?.ReturnType is not ("Double" or "double"))
            throw new InvalidOperationException("MAUI RangeField OnChange or double Value API contract is missing from generated bindings/catalog.");
        var focusCalls = await AstCompiler.GenerateSourceForDestinationAsync(fixture, output, "maui-windows", allowDynamicMembers: false);
        if (!focusCalls.Contains("form.FocusNext();", StringComparison.Ordinal) || !focusCalls.Contains("form.FocusPrevious();", StringComparison.Ordinal) ||
            !focusCalls.Contains("public void FocusNext() { var current = XPScriptUIMauiAdapter.GetFocusedField(InstanceId); var next = XPScriptUIMauiAdapter.FocusNext(InstanceId, current, 1); if (next.Length > 0) FocusHostTarget(next); else MoveFocus(1); }", StringComparison.Ordinal) ||
            !focusCalls.Contains("public void FocusPrevious() { var current = XPScriptUIMauiAdapter.GetFocusedField(InstanceId); var next = XPScriptUIMauiAdapter.FocusNext(InstanceId, current, -1); if (next.Length > 0) FocusHostTarget(next); else MoveFocus(-1); }", StringComparison.Ordinal) ||
            !focusCalls.Contains("private void FocusHostTarget(string name)", StringComparison.Ordinal) ||
            !focusCalls.Contains("XPScriptUIMauiAdapter.FocusField(InstanceId, name);", StringComparison.Ordinal))
            throw new InvalidOperationException("MAUI generated focus traversal must use the current native control and apply one shared selected target without advancing twice.");
        if (!fixtureSource.Contains("Dim week As New UIWeek(\"week\")", StringComparison.Ordinal) || !fixtureSource.Contains("week.OnChange = WeekChanged", StringComparison.Ordinal) || !captured.Contains("WeekChanged", StringComparison.Ordinal))
            throw new InvalidOperationException("MAUI WeekField must be present in the executable fixture with its OnChange handler.");
        var mauiIntegrationSource = await File.ReadAllTextAsync(Path.Combine(repo.FullName, "src", "XPScript.Compiler", "MauiWindowsIntegration.cs"));
        if (!mauiIntegrationSource.Contains("or \"WeekField\" or", StringComparison.Ordinal))
            throw new InvalidOperationException("MAUI request filtering must preserve WeekField so the native editor can render.");
        var isolatedWeekFixture = await File.ReadAllTextAsync(Path.Combine(repo.FullName, "tests", "ast-compile-probe", "maui-weekfield-interaction.xps"));
        if (!isolatedWeekFixture.Contains("Dim week As New UIWeek(\"week\")", StringComparison.Ordinal) || !isolatedWeekFixture.Contains("week.SelectedValue = \"2026-W25\"", StringComparison.Ordinal))
            throw new InvalidOperationException("The isolated native MAUI WeekField edit/submit fixture is missing its initial value.");
        var remoteLookupFixture = await File.ReadAllTextAsync(Path.Combine(repo.FullName, "tests", "ast-compile-probe", "maui-remote-lookup-interaction.xps"));
        foreach (var remoteFixtureContract in new[] { "customer.RemoteSearch = True", "customer.SearchParameter = \"term\"", "customer.ValueMember = \"key\"", "customer.LabelMember = \"name\"", "customer.RemoteSearchMaxResults = 2", "customer.OnChange = CustomerChanged" })
            if (!remoteLookupFixture.Contains(remoteFixtureContract, StringComparison.Ordinal)) throw new InvalidOperationException("MAUI remote lookup native fixture is missing its " + remoteFixtureContract + " contract.");
        var weekClassStart = hostSource.IndexOf("    private sealed class WeekFieldView", StringComparison.Ordinal);
        var weekClassEnd = hostSource.IndexOf("\n    private sealed record FormRequest", weekClassStart, StringComparison.Ordinal);
        if (weekClassStart < 0 || weekClassEnd < 0) throw new InvalidOperationException("Production MAUI WeekFieldView was not found.");
        var weekClass = hostSource[weekClassStart..weekClassEnd].Replace("private sealed class WeekFieldView", "public sealed class WeekFieldView", StringComparison.Ordinal);
        foreach (var contract in new[] { "_year.AutomationId = field.Name + \"__year\"", "_week.AutomationId = field.Name + \"__week\"", "accessibleName + \" year\"", "accessibleName + \" week\"" })
            if (!weekClass.Contains(contract, StringComparison.Ordinal)) throw new InvalidOperationException("MAUI WeekField child accessibility contract is missing: " + contract);
        var weekProbeSource = "using System; using System.Linq; using System.Collections.Generic; using System.Globalization; " +
            "public class View { public bool IsEnabled { get; set; } public bool IsReadOnly { get; set; } } public class HorizontalStackLayout : View { public double Spacing { get; set; } public List<View> Children { get; } = new(); } " +
            "public class Entry : View { private string? _text; public string AutomationId { get; set; } = string.Empty; public string AccessibleName { get; set; } = string.Empty; public Keyboard Keyboard { get; set; } = new(); public int MaxLength { get; set; } public double WidthRequest { get; set; } public string? Placeholder { get; set; } public string? Text { get => _text; set { if (_text == value) return; var old = _text; _text = value; TextChanged?.Invoke(this, new TextChangedEventArgs(old, value)); } } public event EventHandler<TextChangedEventArgs>? TextChanged; } " +
            "public sealed class TextChangedEventArgs(string? oldTextValue, string? newTextValue) : EventArgs { public string? OldTextValue { get; } = oldTextValue; public string? NewTextValue { get; } = newTextValue; } public sealed class Keyboard { public static Keyboard Numeric { get; } = new(); } " +
            "public class Label : View { public string? Text { get; set; } public TextAlignment VerticalTextAlignment { get; set; } } public enum TextAlignment { Center } public sealed record FormField(bool Enabled, bool ReadOnly, string Value, string Name = \"week\", string Label = \"Planning period\", string AccessibleName = \"\"); public static class AutomationProperties { public static void SetName(Entry entry, string name) => entry.AccessibleName = name; } " +
            "public static class Probe { private static string FieldText(FormField field) => field.Value; " + weekClass + " public static string[] Verify() { var readOnlyView = new WeekFieldView(new FormField(true, true, \"2024-W09\")); var readOnlyApplied = readOnlyView.Children.OfType<Entry>().All(entry => !entry.IsEnabled && entry.IsReadOnly); readOnlyView.SetEnabled(false); var disabledApplied = readOnlyView.Children.OfType<Entry>().All(entry => !entry.IsEnabled); readOnlyView.SetEnabled(true); var readOnlyRestored = readOnlyView.Children.OfType<Entry>().All(entry => !entry.IsEnabled && entry.IsReadOnly); var view = new WeekFieldView(new FormField(true, false, \"2024-W01\")); var entries = view.Children.OfType<Entry>().ToArray(); var accessibility = entries[0].AutomationId == \"week__year\" && entries[0].AccessibleName == \"Planning period year\" && entries[1].AutomationId == \"week__week\" && entries[1].AccessibleName == \"Planning period week\"; var events = 0; view.ValueChanged += () => events++; view.SetValue(\"2020-W53\"); var maxWeek = view.Value; view.SetValue(\"2021-W53\"); var invalidPreserved = view.Value; view.SetValue(\"2024-W09\"); var restored = view.Value; var quiet = events == 0; entries.Last().Text = \"10\"; var changed = view.Value; var callback = events; return new[] { maxWeek, invalidPreserved, restored, quiet ? \"quiet\" : \"noisy\", changed, callback.ToString(CultureInfo.InvariantCulture), System.Globalization.ISOWeek.GetWeeksInYear(2021).ToString(CultureInfo.InvariantCulture), readOnlyApplied ? \"readonly\" : \"editable\", disabledApplied ? \"disabled\" : \"enabled\", readOnlyRestored ? \"restored\" : \"lost\", accessibility ? \"accessible\" : \"inaccessible\" }; } }";
        var weekSyntax = CSharpSyntaxTree.ParseText(weekProbeSource);
        var weekReferences = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator).Select(path => MetadataReference.CreateFromFile(path));
        var weekCompilation = CSharpCompilation.Create("MauiWeekFieldProbe" + Guid.NewGuid().ToString("N"), [weekSyntax], weekReferences,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));
        using var weekImage = new MemoryStream();
        var weekEmit = weekCompilation.Emit(weekImage);
        if (!weekEmit.Success) throw new InvalidOperationException(string.Join(Environment.NewLine, weekEmit.Diagnostics));
        var weekValues = (string[])Assembly.Load(weekImage.ToArray()).GetType("Probe")!.GetMethod("Verify")!.Invoke(null, null)!;
        if (!weekValues.SequenceEqual(["2020-W53", "2020-W53", "2024-W09", "quiet", "2024-W10", "1", "52", "readonly", "disabled", "restored", "accessible"]))
            throw new InvalidOperationException("MAUI WeekField ISO parsing, normalization, or callbacks failed: " + string.Join("|", weekValues));
        Console.WriteLine("AST_MAUI_WEEKFIELD_ISO_RUNTIME_OK");
        Console.WriteLine("AST_MAUI_WINDOWS_UIFORM_TEXT_SOURCE_OK");
        Console.WriteLine("AST_UI_RIGHTCLICK_DEVICE_ROUTING_OK");
        Console.WriteLine("AST_MAUI_WEBVIEW_COMMANDS_OK");
    }
    finally { try { Directory.Delete(output, recursive: true); } catch { } }
    return;
}

if (args.Contains("--document-viewer-pdf-source-runtime-only"))
{
    var probeRoot = new DirectoryInfo(AppContext.BaseDirectory);
    while (probeRoot is not null && !File.Exists(Path.Combine(probeRoot.FullName, "AstCompileProbe.csproj"))) probeRoot = probeRoot.Parent;
    var repo = probeRoot?.Parent?.Parent ?? throw new InvalidOperationException("Repository root not found for DocumentViewer PDF source check.");
    var documentViewerRuntimeSource = File.ReadAllText(Path.Combine(repo.FullName, "src", "XPScript.Compiler", "UIExtensionRuntimeSource.cs"));
    const string methodSignature = "    internal static string DocumentViewerDataUrl(byte[] bytes)";
    var methodStart = documentViewerRuntimeSource.IndexOf(methodSignature, StringComparison.Ordinal);
    var methodEnd = documentViewerRuntimeSource.IndexOf("\n    }", methodStart, StringComparison.Ordinal) + "\n    }".Length;
    if (methodStart < 0 || methodEnd <= methodStart) throw new InvalidOperationException("Production UIDocumentViewer PDF byte converter was not found.");
    var documentViewerMethod = documentViewerRuntimeSource[methodStart..methodEnd].Replace("internal static string DocumentViewerDataUrl", "public static string DocumentViewerDataUrl", StringComparison.Ordinal);
    var documentViewerProbeSource = "using System; public sealed class XPScriptRuntimeException : Exception { public XPScriptRuntimeException(int number, string message) : base(message) { } } public sealed class Probe { " + documentViewerMethod + " }";
    var documentViewerSyntax = CSharpSyntaxTree.ParseText(documentViewerProbeSource);
    var documentViewerReferences = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator).Select(path => MetadataReference.CreateFromFile(path));
    var documentViewerCompilation = CSharpCompilation.Create("DocumentViewerPdfProbe" + Guid.NewGuid().ToString("N"), [documentViewerSyntax], documentViewerReferences,
        new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));
    using var image = new MemoryStream();
    var emitted = documentViewerCompilation.Emit(image);
    if (!emitted.Success) throw new InvalidOperationException(string.Join(Environment.NewLine, emitted.Diagnostics));
    var converter = Assembly.Load(image.ToArray()).GetType("Probe")!.GetMethod("DocumentViewerDataUrl")!;
    var bytes = System.Text.Encoding.ASCII.GetBytes("%PDF-1.7\nminimal test fixture");
    var dataUrl = (string)converter.Invoke(null, [bytes])!;
    if (dataUrl != "data:application/pdf;base64," + Convert.ToBase64String(bytes)) throw new InvalidOperationException("UIDocumentViewer PDF bytes did not become the expected data URL.");
    var invalidHeaderRejected = false;
    try { _ = converter.Invoke(null, [System.Text.Encoding.ASCII.GetBytes("not a pdf")]); }
    catch (TargetInvocationException exception) when (exception.InnerException is not null && exception.InnerException.Message.Contains("must contain a PDF", StringComparison.Ordinal)) { invalidHeaderRejected = true; }
    if (!invalidHeaderRejected) throw new InvalidOperationException("UIDocumentViewer accepted bytes without a PDF header.");
    var oversizedRejected = false;
    try { _ = converter.Invoke(null, [new byte[2 * 1024 * 1024 + 1]]); }
    catch (TargetInvocationException exception) when (exception.InnerException is not null && exception.InnerException.Message.Contains("2 MiB inline limit", StringComparison.Ordinal)) { oversizedRejected = true; }
    if (!oversizedRejected) throw new InvalidOperationException("UIDocumentViewer accepted a PDF byte source above 2 MiB.");
    Console.WriteLine("AST_UIFORM_DOCUMENT_VIEWER_PDF_BYTE_SOURCE_RUNTIME_OK");
    return;
}

if (args.Contains("--maui-window-position-runtime-only"))
{
    var probeRoot = new DirectoryInfo(AppContext.BaseDirectory);
    while (probeRoot is not null && !File.Exists(Path.Combine(probeRoot.FullName, "AstCompileProbe.csproj"))) probeRoot = probeRoot.Parent;
    var repo = probeRoot?.Parent?.Parent ?? throw new InvalidOperationException("Repository root not found for MAUI window position check.");
    var host = File.ReadAllText(Path.Combine(repo.FullName, "src", "XPScript.Compiler", "MauiWindowsProgramSource.cs"));
    const string methodSignature = "    private static (double X, double Y) ResolveWindowPosition(";
    var methodStart = host.IndexOf(methodSignature, StringComparison.Ordinal);
    var methodEnd = host.IndexOf("\n    }", methodStart, StringComparison.Ordinal) + "\n    }".Length;
    if (methodStart < 0 || methodEnd <= methodStart) throw new InvalidOperationException("Production MAUI window-position resolver was not found.");
    var positionMethod = host[methodStart..methodEnd].Replace("private static (double X, double Y) ResolveWindowPosition", "public static (double X, double Y) ResolveWindowPosition", StringComparison.Ordinal);
    if (!host.Contains("ResolveWindowPosition(bounds.X, bounds.Y, bounds.Width, bounds.Height, 1d,", StringComparison.Ordinal) ||
        host.Split("ResolveWindowPosition(bounds.X, bounds.Y, bounds.Width, bounds.Height, 1d,", StringSplitOptions.None).Length != 3)
        throw new InvalidOperationException("Initial and Center() MAUI placement must share the production working-area resolver.");
    var positionSyntax = CSharpSyntaxTree.ParseText("public static class PositionProbe { " + positionMethod + " }");
    var positionReferences = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator).Select(path => MetadataReference.CreateFromFile(path));
    var positionCompilation = CSharpCompilation.Create("MauiWindowPositionProbe" + Guid.NewGuid().ToString("N"), [positionSyntax], positionReferences,
        new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));
    using var image = new MemoryStream();
    var emitted = positionCompilation.Emit(image);
    if (!emitted.Success) throw new InvalidOperationException(string.Join(Environment.NewLine, emitted.Diagnostics));
    var resolve = Assembly.Load(image.ToArray()).GetType("PositionProbe")!.GetMethod("ResolveWindowPosition")!;
    (double X, double Y) Position(int x, int y, int workWidth, int workHeight, double scale, double width, double height,
        bool center = false, int left = -1, int top = -1, int right = -1, int bottom = -1)
    {
        var result = resolve.Invoke(null, [x, y, workWidth, workHeight, scale, width, height, center, left, top, right, bottom])!;
        var type = result.GetType();
        return ((double)type.GetField("Item1")!.GetValue(result)!, (double)type.GetField("Item2")!.GetValue(result)!);
    }
    static void Check((double X, double Y) actual, double expectedX, double expectedY, string label)
    {
        if (Math.Abs(actual.X - expectedX) > 0.001 || Math.Abs(actual.Y - expectedY) > 0.001)
            throw new InvalidOperationException($"MAUI window position mismatch for {label}: got ({actual.X}, {actual.Y}), expected ({expectedX}, {expectedY}).");
    }
    foreach (var scale in new[] { 1d, 1.5d, 2d })
    {
        Check(Position(-1920, -180, 1920, 1000, scale, 640, 480, center: true), -1920 / scale + (1920 / scale - 640) / 2d, -180 / scale + (1000 / scale - 480) / 2d, $"center scale {scale}");
        Check(Position(-1920, -180, 1920, 1000, scale, 640, 480, left: 24, top: 32), -1920 / scale + 24, -180 / scale + 32, $"left/top scale {scale}");
        Check(Position(-1920, -180, 1920, 1000, scale, 640, 480, right: 24, bottom: 32), -1920 / scale + 1920 / scale - 640 - 24, -180 / scale + 1000 / scale - 480 - 32, $"right/bottom scale {scale}");
    }
    Check(Position(120, 80, 1600, 900, 0, 640, 480), 120, 80, "invalid scale fallback");
    Console.WriteLine("AST_MAUI_WINDOW_POSITION_WORKAREA_DPI_RUNTIME_OK");
    return;
}

if (args.Contains("--maui-datetime-clamp-runtime-only"))
{
    var probeRoot = new DirectoryInfo(AppContext.BaseDirectory);
    while (probeRoot is not null && !File.Exists(Path.Combine(probeRoot.FullName, "AstCompileProbe.csproj"))) probeRoot = probeRoot.Parent;
    var repo = probeRoot?.Parent?.Parent ?? throw new InvalidOperationException("Repository root not found for MAUI datetime clamp check.");
    var mauiHostSource = File.ReadAllText(Path.Combine(repo.FullName, "src", "XPScript.Compiler", "MauiWindowsProgramSource.cs"));
    var classStart = mauiHostSource.IndexOf("    private sealed class DateTimePickerView", StringComparison.Ordinal);
    var clampStart = mauiHostSource.IndexOf("        internal static DateTime Clamp(", classStart, StringComparison.Ordinal);
    var clampEnd = mauiHostSource.IndexOf("\n        }", clampStart, StringComparison.Ordinal) + "\n        }".Length;
    if (classStart < 0 || clampStart < 0 || clampEnd <= clampStart) throw new InvalidOperationException("Production MAUI DateTimeField clamp method was not found.");
    var clampMethodSource = mauiHostSource[clampStart..clampEnd].Replace("internal static DateTime Clamp", "public static DateTime Clamp", StringComparison.Ordinal);
    if (!mauiHostSource.Contains("public void SetMinimum(DateTime? minimum)", StringComparison.Ordinal) || !mauiHostSource.Contains("public void SetMaximum(DateTime? maximum)", StringComparison.Ordinal) ||
        !mauiHostSource.Contains("dateTimeField.SetMinimum(", StringComparison.Ordinal) || !mauiHostSource.Contains("dateTimeField.SetMaximum(", StringComparison.Ordinal))
        throw new InvalidOperationException("MAUI DateTimeField reactive min/max updates are not wired to independently update bounds.");
    var syntax = CSharpSyntaxTree.ParseText("using System; public static class ClampProbe { " + clampMethodSource + " }");
    var mauiClampReferences = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator).Select(path => MetadataReference.CreateFromFile(path));
    var mauiClampCompilation = CSharpCompilation.Create("MauiDateTimeClampProbe" + Guid.NewGuid().ToString("N"), [syntax], mauiClampReferences,
        new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));
    using var image = new MemoryStream();
    var emitted = mauiClampCompilation.Emit(image);
    if (!emitted.Success) throw new InvalidOperationException(string.Join(Environment.NewLine, emitted.Diagnostics));
    var clamp = Assembly.Load(image.ToArray()).GetType("ClampProbe")!.GetMethod("Clamp")!;
    var minimum = new DateTime(2026, 1, 1, 8, 30, 0);
    var maximum = new DateTime(2026, 12, 31, 17, 30, 0);
    DateTime Invoke(DateTime value, DateTime? min = null, DateTime? max = null) => (DateTime)clamp.Invoke(null, [value, min, max])!;
    if (Invoke(minimum.AddTicks(-1), minimum, maximum) != minimum || Invoke(maximum.AddTicks(1), minimum, maximum) != maximum || Invoke(minimum.AddDays(1), minimum, maximum) != minimum.AddDays(1) || Invoke(minimum.AddDays(-1), minimum, null) != minimum || Invoke(maximum.AddDays(1), null, maximum) != maximum || Invoke(minimum.AddDays(-1), null, null) != minimum.AddDays(-1))
        throw new InvalidOperationException("MAUI DateTimeField did not clamp lower/upper values while preserving an in-range value.");
    Console.WriteLine("AST_MAUI_DATETIME_CLAMP_RUNTIME_OK");
    return;
}

if (args.Contains("--maui-time-clamp-runtime-only"))
{
    var probeRoot = new DirectoryInfo(AppContext.BaseDirectory);
    while (probeRoot is not null && !File.Exists(Path.Combine(probeRoot.FullName, "AstCompileProbe.csproj"))) probeRoot = probeRoot.Parent;
    var repo = probeRoot?.Parent?.Parent ?? throw new InvalidOperationException("Repository root not found for MAUI time clamp check.");
    var mauiHostSource = File.ReadAllText(Path.Combine(repo.FullName, "src", "XPScript.Compiler", "MauiWindowsProgramSource.cs"));
    var classStart = mauiHostSource.IndexOf("    private sealed class TimeFieldView", StringComparison.Ordinal);
    var clampStart = mauiHostSource.IndexOf("        internal static TimeSpan Clamp(", classStart, StringComparison.Ordinal);
    var clampEnd = mauiHostSource.IndexOf("\n        }", clampStart, StringComparison.Ordinal) + "\n        }".Length;
    if (classStart < 0 || clampStart < 0 || clampEnd <= clampStart) throw new InvalidOperationException("Production MAUI TimeField clamp method was not found.");
    var clampMethodSource = mauiHostSource[clampStart..clampEnd].Replace("internal static TimeSpan Clamp", "public static TimeSpan Clamp", StringComparison.Ordinal);
    if (!mauiHostSource.Contains("public void SetMinimum(TimeSpan? minimum)", StringComparison.Ordinal) || !mauiHostSource.Contains("public void SetMaximum(TimeSpan? maximum)", StringComparison.Ordinal) ||
        !mauiHostSource.Contains("timeField.SetMinimum(", StringComparison.Ordinal) || !mauiHostSource.Contains("timeField.SetMaximum(", StringComparison.Ordinal))
        throw new InvalidOperationException("MAUI TimeField reactive min/max updates are not wired to independently update bounds.");
    var syntax = CSharpSyntaxTree.ParseText("using System; public static class ClampProbe { " + clampMethodSource + " }");
    var mauiClampReferences = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator).Select(path => MetadataReference.CreateFromFile(path));
    var mauiClampCompilation = CSharpCompilation.Create("MauiTimeClampProbe" + Guid.NewGuid().ToString("N"), [syntax], mauiClampReferences,
        new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));
    using var image = new MemoryStream();
    var emitted = mauiClampCompilation.Emit(image);
    if (!emitted.Success) throw new InvalidOperationException(string.Join(Environment.NewLine, emitted.Diagnostics));
    var clamp = Assembly.Load(image.ToArray()).GetType("ClampProbe")!.GetMethod("Clamp")!;
    var minimum = new TimeSpan(9, 0, 0);
    var maximum = new TimeSpan(17, 0, 0);
    TimeSpan Invoke(TimeSpan value) => (TimeSpan)clamp.Invoke(null, [value, minimum, maximum])!;
    if (Invoke(minimum - TimeSpan.FromTicks(1)) != minimum || Invoke(maximum + TimeSpan.FromTicks(1)) != maximum || Invoke(new TimeSpan(12, 0, 0)) != new TimeSpan(12, 0, 0))
        throw new InvalidOperationException("MAUI TimeField did not clamp lower/upper values while preserving an in-range value.");
    Console.WriteLine("AST_MAUI_TIME_CLAMP_RUNTIME_OK");
    return;
}

if (args.Contains("--maui-time-serialization-runtime-only"))
{
    var probeRoot = new DirectoryInfo(AppContext.BaseDirectory);
    while (probeRoot is not null && !File.Exists(Path.Combine(probeRoot.FullName, "AstCompileProbe.csproj"))) probeRoot = probeRoot.Parent;
    var repo = probeRoot?.Parent?.Parent ?? throw new InvalidOperationException("Repository root not found for MAUI time serialization check.");
    var mauiHostSource = File.ReadAllText(Path.Combine(repo.FullName, "src", "XPScript.Compiler", "MauiWindowsProgramSource.cs"));
    const string expectedExpression = "timeField.Value.ToString(\"hh\\\\:mm\\\\:ss\", System.Globalization.CultureInfo.InvariantCulture)";
    if (!mauiHostSource.Contains(expectedExpression, StringComparison.Ordinal)) throw new InvalidOperationException("Production MAUI TimeField invariant serialization expression was not found.");
    var culture = System.Globalization.CultureInfo.CurrentCulture;
    try
    {
        System.Globalization.CultureInfo.CurrentCulture = System.Globalization.CultureInfo.GetCultureInfo("fr-FR");
        var value = new TimeSpan(9, 7, 5);
        var actual = value.ToString("hh\\:mm\\:ss", System.Globalization.CultureInfo.InvariantCulture);
        if (actual != "09:07:05") throw new InvalidOperationException("MAUI TimeField did not serialize as invariant hh:mm:ss: " + actual);
        Console.WriteLine("AST_MAUI_TIME_SERIALIZATION_RUNTIME_OK");
    }
    finally { System.Globalization.CultureInfo.CurrentCulture = culture; }
    return;
}

if (args.Contains("--maui-event-value-serialization-runtime-only"))
{
    var probeRoot = new DirectoryInfo(AppContext.BaseDirectory);
    while (probeRoot is not null && !File.Exists(Path.Combine(probeRoot.FullName, "AstCompileProbe.csproj"))) probeRoot = probeRoot.Parent;
    var repo = probeRoot?.Parent?.Parent ?? throw new InvalidOperationException("Repository root not found for MAUI event serialization check.");
    var hostSource = File.ReadAllText(Path.Combine(repo.FullName, "src", "XPScript.Compiler", "MauiWindowsProgramSource.cs"));
    var integrationSource = File.ReadAllText(Path.Combine(repo.FullName, "src", "XPScript.Compiler", "MauiWindowsIntegration.cs"));
    var extensionSource = File.ReadAllText(Path.Combine(repo.FullName, "src", "XPScript.Compiler", "UIExtensionRuntimeSource.cs"));
    foreach (var remoteContract in new[]
    {
        "field.AutoCompleteProviderHandler.Length > 0, field.RemoteSearchMinChars, field.DataSourceUrl, field.RemoteSearch,",
        "field.SearchParameter, field.ValueParameter, field.ValueMember, field.LabelMember, field.RemoteSearchMaxResults, field.TabName)",
        "private sealed record FormField(int RenderIndex",
        "string DataSourceUrl, bool RemoteSearch, string SearchParameter, string ValueParameter, string ValueMember, string LabelMember, int RemoteSearchMaxResults"
    })
        if (!(hostSource + integrationSource).Contains(remoteContract, StringComparison.Ordinal))
            throw new InvalidOperationException("MAUI remote lookup settings are not serialized into the native form request: " + remoteContract);
    if (!hostSource.Contains("RemoteSearchClient.GetAsync(uriBuilder.Uri", StringComparison.Ordinal) ||
        !hostSource.Contains("1_048_576", StringComparison.Ordinal) ||
        !hostSource.Contains("picker.SetOptions(options, picker.SelectedValue)", StringComparison.Ordinal))
        throw new InvalidOperationException("MAUI remote lookup must use bounded HTTP, preserve cancellation, and update options without selecting a value.");
    if (!integrationSource.Contains("var options = field.Type is \"LookupField\" or \"AutoCompleteField\"", StringComparison.Ordinal) ||
        !integrationSource.Contains("? (field.RemoteSearch", StringComparison.Ordinal) ||
        !integrationSource.Contains("? Array.Empty<FormOption>()", StringComparison.Ordinal) ||
        !integrationSource.Contains("field.ChoiceOptions.Select(option => new FormOption(option.Text, option.Value)).ToArray()", StringComparison.Ordinal) ||
        !integrationSource.Contains("PreloadStaticLookup(lookup)", StringComparison.Ordinal) ||
        !integrationSource.Contains("private static void PreloadStaticLookup(XPScriptUIField field)", StringComparison.Ordinal) ||
        !integrationSource.Contains("field.OptionsConfiguredExplicitly", StringComparison.Ordinal) ||
        !integrationSource.Contains("field.OptionsLoadedFromSource", StringComparison.Ordinal) ||
        !integrationSource.Contains("XPScriptUIAdditionalFieldRuntime.LoadOptions(field.DataSourceUrl, field.ValueMember, field.LabelMember)", StringComparison.Ordinal) ||
        !integrationSource.Contains("field.AddOption(option.Label, option.Value)", StringComparison.Ordinal) ||
        !integrationSource.Contains("if (selectedValue.Length > 0 && options.Any(option => option.Value.Equals(selectedValue, StringComparison.Ordinal)))", StringComparison.Ordinal) ||
        !extensionSource.Contains("if (!OptionsConfiguredExplicitly)", StringComparison.Ordinal) ||
        !extensionSource.Contains("OptionsLoadedFromSource = false;", StringComparison.Ordinal))
        throw new InvalidOperationException("MAUI static UILookup/UIAutoComplete options must be serialized from configured ChoiceOptions while RemoteSearch stays unpreloaded.");
    const string preloadSignature = "    private static void PreloadStaticLookup(XPScriptUIField field)";
    var preloadStart = integrationSource.IndexOf(preloadSignature, StringComparison.Ordinal);
    var preloadOpen = integrationSource.IndexOf('{', preloadStart);
    var preloadDepth = 0;
    var preloadEnd = preloadOpen;
    for (; preloadEnd < integrationSource.Length; preloadEnd++)
    {
        if (integrationSource[preloadEnd] == '{') preloadDepth++;
        else if (integrationSource[preloadEnd] == '}' && --preloadDepth == 0) { preloadEnd++; break; }
    }
    if (preloadStart < 0 || preloadEnd <= preloadStart) throw new InvalidOperationException("Production MAUI static lookup preload helper could not be isolated.");
    var preloadMethod = integrationSource[preloadStart..preloadEnd].Replace("private static void PreloadStaticLookup", "public static void PreloadStaticLookup", StringComparison.Ordinal);
    var preloadProbeSource = "using System; using System.Collections.Generic; using System.Linq; public sealed class Option(string label,string value) { public string Text {get;}=label; public string Label {get;}=label; public string Value {get;}=value; } public sealed class XPScriptUIField { public string Type=\"LookupField\", DataSourceUrl=\"http://local/options\", ValueMember=\"key\", LabelMember=\"caption\"; public bool RemoteSearch, OptionsConfiguredExplicitly, OptionsLoadedFromSource; public List<Option> ChoiceOptions=new(); public object? SelectedValue=\"k-2\"; public void ClearOptions(){ChoiceOptions.Clear();OptionsConfiguredExplicitly=true;OptionsLoadedFromSource=false;} public void AddOption(string text,string value){ChoiceOptions.Add(new Option(text,value));OptionsConfiguredExplicitly=true;OptionsLoadedFromSource=false;} } public static class XPScriptRuntime { public static string CStr(object? value)=>Convert.ToString(value,System.Globalization.CultureInfo.InvariantCulture)??string.Empty; } public static class XPScriptUIAdditionalFieldRuntime { public static string SeenValueMember=\"\",SeenLabelMember=\"\"; public static IReadOnlyList<Option> LoadOptions(string url,string valueMember,string labelMember){SeenValueMember=valueMember;SeenLabelMember=labelMember;return new[]{new Option(\"North\",\"k-1\"),new Option(\"South\",\"k-2\")};} } public static class Probe { " + preloadMethod + " public static string[] Verify(){var sourceLoaded=new XPScriptUIField{OptionsLoadedFromSource=true,ChoiceOptions={new Option(\"Default label\",\"old\")}}; PreloadStaticLookup(sourceLoaded); if(XPScriptUIAdditionalFieldRuntime.SeenValueMember!=\"key\"||XPScriptUIAdditionalFieldRuntime.SeenLabelMember!=\"caption\"||sourceLoaded.ChoiceOptions.Count!=2||sourceLoaded.ChoiceOptions[1].Text!=\"South\"||sourceLoaded.SelectedValue as string!=\"k-2\"||sourceLoaded.OptionsConfiguredExplicitly||!sourceLoaded.OptionsLoadedFromSource)throw new Exception(\"source options did not reload with final member mappings and preserve selection\"); XPScriptUIAdditionalFieldRuntime.SeenValueMember=\"\";var explicitOptions=new XPScriptUIField{OptionsConfiguredExplicitly=true,ChoiceOptions={new Option(\"Manual\",\"m-1\")}};PreloadStaticLookup(explicitOptions);if(XPScriptUIAdditionalFieldRuntime.SeenValueMember.Length!=0||explicitOptions.ChoiceOptions.Count!=1||explicitOptions.ChoiceOptions[0].Value!=\"m-1\")throw new Exception(\"explicit options were replaced by static source\");var explicitEmpty=new XPScriptUIField{OptionsConfiguredExplicitly=true};PreloadStaticLookup(explicitEmpty);if(XPScriptUIAdditionalFieldRuntime.SeenValueMember.Length!=0||explicitEmpty.ChoiceOptions.Count!=0)throw new Exception(\"explicitly empty options were repopulated\");var remote=new XPScriptUIField{RemoteSearch=true};PreloadStaticLookup(remote);if(XPScriptUIAdditionalFieldRuntime.SeenValueMember.Length!=0)throw new Exception(\"RemoteSearch source was preloaded\");return new[]{\"configured-members\",\"selection-preserved\",\"explicit-options-precedence\",\"explicit-empty-preserved\",\"remote-search-skipped\"};} }";
    var preloadSyntax = CSharpSyntaxTree.ParseText(preloadProbeSource);
    var preloadReferences = ((string?)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") ?? throw new InvalidOperationException("Trusted platform assemblies were unavailable.")).Split(Path.PathSeparator).Select(path => MetadataReference.CreateFromFile(path));
    var preloadCompilation = CSharpCompilation.Create("MauiStaticLookupPreloadProbe" + Guid.NewGuid().ToString("N"), [preloadSyntax], preloadReferences, new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
    using var preloadImage = new MemoryStream();
    var preloadEmit = preloadCompilation.Emit(preloadImage);
    if (!preloadEmit.Success) throw new InvalidOperationException(string.Join(Environment.NewLine, preloadEmit.Diagnostics));
    var preloadResult = (string[])Assembly.Load(preloadImage.ToArray()).GetType("Probe")!.GetMethod("Verify")!.Invoke(null, null)!;
    Console.WriteLine("AST_MAUI_STATIC_LOOKUP_MEMBER_MAPPING_RUNTIME_OK|" + string.Join(";", preloadResult));
    Console.WriteLine("AST_MAUI_STATIC_LOOKUP_OPTIONS_SERIALIZATION_OK");
    var desktopSource = File.ReadAllText(Path.Combine(repo.FullName, "src", "XPScript.UI.Desktop", "DesktopFormHost.cs"));
    const string contract = "return value is IEnumerable enumerable && value is not string";
    if (!hostSource.Contains(contract, StringComparison.Ordinal)) throw new InvalidOperationException("Production MAUI event serialization contract was not found.");
    var eventMethod = "public static string Serialize(object? value) { return value is IEnumerable enumerable && value is not string ? JsonSerializer.Serialize(enumerable.Cast<object?>().ToArray()) : Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture) ?? string.Empty; }";
    var eventSyntax = CSharpSyntaxTree.ParseText("using System; using System.Collections; using System.Linq; using System.Text.Json; public static class EventProbe { " + eventMethod + " }");
    var eventReferences = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator).Select(path => MetadataReference.CreateFromFile(path));
    var eventCompilation = CSharpCompilation.Create("MauiEventSerializationProbe" + Guid.NewGuid().ToString("N"), [eventSyntax], eventReferences,
        new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));
    using var image = new MemoryStream();
    var emitted = eventCompilation.Emit(image);
    if (!emitted.Success) throw new InvalidOperationException(string.Join(Environment.NewLine, emitted.Diagnostics));
    var serialize = Assembly.Load(image.ToArray()).GetType("EventProbe")!.GetMethod("Serialize")!;
    string Invoke(object? value) => (string)serialize.Invoke(null, [value])!;
    if (Invoke("hello") != "hello" || Invoke(42m) != "42" || Invoke(new[] { "north", "south" }) != "[\"north\",\"south\"]")
        throw new InvalidOperationException("MAUI change event scalar or array serialization changed.");
    Console.WriteLine("AST_MAUI_EVENT_VALUE_SERIALIZATION_RUNTIME_OK");
    return;
}

if (args.Contains("--maui-key-event-payload-runtime-only"))
{
    var probeRoot = new DirectoryInfo(AppContext.BaseDirectory);
    while (probeRoot is not null && !File.Exists(Path.Combine(probeRoot.FullName, "AstCompileProbe.csproj"))) probeRoot = probeRoot.Parent;
    var repo = probeRoot?.Parent?.Parent ?? throw new InvalidOperationException("Repository root not found for MAUI key-event payload check.");
    var hostSource = File.ReadAllText(Path.Combine(repo.FullName, "src", "XPScript.Compiler", "MauiWindowsProgramSource.cs"));
    const string signature = "    private static object CreateKeyPayload(Microsoft.UI.Xaml.Input.KeyRoutedEventArgs args)";
    var methodStart = hostSource.IndexOf(signature, StringComparison.Ordinal);
    var methodOpen = methodStart < 0 ? -1 : hostSource.IndexOf('{', methodStart);
    var depth = 0;
    var methodEnd = methodOpen;
    for (; methodEnd >= 0 && methodEnd < hostSource.Length; methodEnd++)
    {
        if (hostSource[methodEnd] == '{') depth++;
        else if (hostSource[methodEnd] == '}' && --depth == 0) { methodEnd++; break; }
    }
    if (methodStart < 0 || depth != 0) throw new InvalidOperationException("Production MAUI CreateKeyPayload method was not found or did not close.");
    var keyPayloadMethod = hostSource[methodStart..methodEnd].Replace("private static object CreateKeyPayload", "public static object CreateKeyPayload", StringComparison.Ordinal);
    const string stubs = """
namespace Windows.System { public enum VirtualKey { Control, Menu, Shift, LeftWindows, RightWindows } }
namespace Windows.UI.Core { [global::System.Flags] public enum CoreVirtualKeyStates { None=0, Down=1, Locked=2 } }
namespace Microsoft.UI.Input { public static class InputKeyboardSource { public static Windows.UI.Core.CoreVirtualKeyStates Control, Menu, Shift, LeftWindows, RightWindows; public static Windows.UI.Core.CoreVirtualKeyStates GetKeyStateForCurrentThread(Windows.System.VirtualKey key) => key switch { Windows.System.VirtualKey.Control => Control, Windows.System.VirtualKey.Menu => Menu, Windows.System.VirtualKey.Shift => Shift, Windows.System.VirtualKey.LeftWindows => LeftWindows, Windows.System.VirtualKey.RightWindows => RightWindows, _ => Windows.UI.Core.CoreVirtualKeyStates.None }; } }
namespace Microsoft.UI.Xaml.Input { public sealed class KeyRoutedEventArgs { public string Key { get; set; }="S"; public string OriginalKey { get; set; }="S"; } }
""";
    var keyPayloadSource = "using System; using System.Text.Json; " + stubs + " public static class PayloadProbe { " + keyPayloadMethod + " public static string Verify() { var args=new Microsoft.UI.Xaml.Input.KeyRoutedEventArgs { Key=\"S\", OriginalKey=\"S\" }; Microsoft.UI.Input.InputKeyboardSource.Control=Windows.UI.Core.CoreVirtualKeyStates.Down; Microsoft.UI.Input.InputKeyboardSource.Menu=Windows.UI.Core.CoreVirtualKeyStates.None; Microsoft.UI.Input.InputKeyboardSource.Shift=Windows.UI.Core.CoreVirtualKeyStates.None; Microsoft.UI.Input.InputKeyboardSource.LeftWindows=Windows.UI.Core.CoreVirtualKeyStates.None; Microsoft.UI.Input.InputKeyboardSource.RightWindows=Windows.UI.Core.CoreVirtualKeyStates.None; var actual=JsonSerializer.Serialize(CreateKeyPayload(args)); using var doc=JsonDocument.Parse(actual); var root=doc.RootElement; if(root.GetProperty(\"key\").GetString()!=\"S\" || root.GetProperty(\"code\").GetString()!=\"S\" || !root.GetProperty(\"ctrlKey\").GetBoolean() || root.GetProperty(\"altKey\").GetBoolean() || root.GetProperty(\"shiftKey\").GetBoolean() || root.GetProperty(\"metaKey\").GetBoolean()) throw new Exception(\"Control key payload did not preserve key/code and exact modifiers: \"+actual); Microsoft.UI.Input.InputKeyboardSource.Control=Windows.UI.Core.CoreVirtualKeyStates.None; Microsoft.UI.Input.InputKeyboardSource.Menu=Windows.UI.Core.CoreVirtualKeyStates.Down; Microsoft.UI.Input.InputKeyboardSource.LeftWindows=Windows.UI.Core.CoreVirtualKeyStates.Down; actual=JsonSerializer.Serialize(CreateKeyPayload(args)); using var shifted=JsonDocument.Parse(actual); root=shifted.RootElement; if(root.GetProperty(\"ctrlKey\").GetBoolean() || !root.GetProperty(\"altKey\").GetBoolean() || root.GetProperty(\"shiftKey\").GetBoolean() || !root.GetProperty(\"metaKey\").GetBoolean()) throw new Exception(\"Alt/Meta key payload did not preserve exact modifiers: \"+actual); return \"AST_MAUI_KEY_EVENT_PAYLOAD_RUNTIME_OK\"; } }";
    var keyPayloadSyntax = CSharpSyntaxTree.ParseText(keyPayloadSource);
    var keyPayloadReferences = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator).Select(path => MetadataReference.CreateFromFile(path));
    var keyPayloadCompilation = CSharpCompilation.Create("MauiKeyPayloadProbe" + Guid.NewGuid().ToString("N"), [keyPayloadSyntax], keyPayloadReferences, new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
    using var image = new MemoryStream();
    var emitted = keyPayloadCompilation.Emit(image);
    if (!emitted.Success) throw new InvalidOperationException(string.Join(Environment.NewLine, emitted.Diagnostics));
    var result = (string)Assembly.Load(image.ToArray()).GetType("PayloadProbe")!.GetMethod("Verify")!.Invoke(null, null)!;
    Console.WriteLine(result);
    return;
}

if (args.Contains("--maui-submit-value-runtime-only"))
{
    var probeRoot = new DirectoryInfo(AppContext.BaseDirectory);
    while (probeRoot is not null && !File.Exists(Path.Combine(probeRoot.FullName, "AstCompileProbe.csproj"))) probeRoot = probeRoot.Parent;
    var repo = probeRoot?.Parent?.Parent ?? throw new InvalidOperationException("Repository root not found for MAUI submit-value check.");
    var hostSource = File.ReadAllText(Path.Combine(repo.FullName, "src", "XPScript.Compiler", "MauiWindowsProgramSource.cs"));
    const string signature = "    private static object? ReadEditorValue(View editor, FormField field)";
    var methodStart = hostSource.IndexOf(signature, StringComparison.Ordinal);
    var methodOpen = methodStart < 0 ? -1 : hostSource.IndexOf('{', methodStart);
    var depth = 0;
    var methodEnd = methodOpen;
    for (; methodEnd >= 0 && methodEnd < hostSource.Length; methodEnd++)
    {
        if (hostSource[methodEnd] == '{') depth++;
        else if (hostSource[methodEnd] == '}' && --depth == 0) { methodEnd++; break; }
    }
    if (methodStart < 0 || depth != 0) throw new InvalidOperationException("Production MAUI ReadEditorValue mapper was not found or did not close.");
    var mapper = hostSource[methodStart..methodEnd].Replace("private static object? ReadEditorValue", "public static object? ReadEditorValue", StringComparison.Ordinal);
    const string hiddenValueSignature = "    private static object? JsonElementValue(JsonElement value)";
    var hiddenValueStart = hostSource.IndexOf(hiddenValueSignature, StringComparison.Ordinal);
    var hiddenValueEnd = hostSource.IndexOf("\n    };", hiddenValueStart, StringComparison.Ordinal) + "\n    };".Length;
    if (hiddenValueStart < 0 || hiddenValueEnd <= hiddenValueStart) throw new InvalidOperationException("Production MAUI JSON hidden-value mapper was not found.");
    var hiddenValueMapper = hostSource[hiddenValueStart..hiddenValueEnd].Replace("private static object? JsonElementValue", "public static object? JsonElementValue", StringComparison.Ordinal);
    var submitProbeSource = "using System; using System.Globalization; using System.Linq; using System.Text.Json; " +
        "public class View { } public sealed class FormField(string type, bool multiSelect=false, JsonElement value=default) { public string Type { get; }=type; public bool MultiSelect { get; }=multiSelect; public JsonElement Value { get; }=value; } " +
        "public sealed class Entry(string? text) : View { public string? Text { get; }=text; } public sealed class Editor(string? text) : View { public string? Text { get; }=text; } " +
        "public sealed class CheckBox(bool value) : View { public bool IsChecked { get; }=value; } public sealed class Switch(bool value) : View { public bool IsToggled { get; }=value; } " +
        "public sealed class ColorFieldView(string value) : View { public string Value { get; }=value; } public sealed class FileFieldView(string value) : View { public string Value { get; }=value; } public sealed class CameraPreviewFieldView(string value) : View { public string Value { get; }=value; } public sealed class RangeControlView(double value) : View { public double Value { get; }=value; } public sealed class ProgressBar(double progress) : View { public double Progress { get; }=progress; } " +
        "public sealed class DatePicker(DateTime? date) : View { public DateTime? Date { get; }=date; } public sealed class TimeFieldView(TimeSpan value) : View { public TimeSpan Value { get; }=value; } " +
        "public sealed class DateTimePickerView(DateTime value) : View { public DateTime Value { get; }=value; } public sealed class WeekFieldView(string value) : View { public string Value { get; }=value; } public sealed class MonthFieldView(string value) : View { public string Value { get; }=value; } " +
        "public sealed class SingleChoicePicker(string value) : View { public string SelectedValue { get; }=value; } public sealed class SearchChoiceView(string value) : View { public string SelectedValue { get; }=value; } public sealed class ChoiceGroupView(string scalar, string[] many) : View { public string SelectedValue { get; }=scalar; public string[] SelectedValues { get; }=many; } " +
        "public sealed class ListChoiceView(string scalar, string[] many) : View { public string SelectedValue { get; }=scalar; public string[] SelectedValues { get; }=many; } public sealed class MauiCarouselView(int selectedIndex) : View { public int SelectedIndex { get; }=selectedIndex; } " +
        "public sealed class ListRow(string json) { public JsonElement ToJson() => JsonDocument.Parse(json).RootElement.Clone(); } public sealed class ListViewControl(ListRow[] rows) : View { public ListRow[] SelectedRows { get; }=rows; } " +
        "public static class Probe { " + mapper + "; " + hiddenValueMapper + " " +
        "public static string Verify() { var values = new System.Collections.Generic.Dictionary<string,object?> { " +
        "[\"text\"]=ReadEditorValue(new Entry(\"hello\"),new FormField(\"TextField\")), [\"check\"]=ReadEditorValue(new CheckBox(true),new FormField(\"CheckBox\")), [\"switch\"]=ReadEditorValue(new Switch(false),new FormField(\"Switch\")), " +
        "[\"number\"]=ReadEditorValue(new Entry(\"12.5\"),new FormField(\"DecimalField\")), [\"slider\"]=ReadEditorValue(new RangeControlView(7.5),new FormField(\"Slider\")), " +
        "[\"date\"]=ReadEditorValue(new DatePicker(new DateTime(2026,6,20)),new FormField(\"DateField\")), [\"time\"]=ReadEditorValue(new TimeFieldView(new TimeSpan(17,5,0)),new FormField(\"TimeField\")), [\"datetime\"]=ReadEditorValue(new DateTimePickerView(new DateTime(2026,6,20,17,5,0)),new FormField(\"DateTimeField\")), " +
        "[\"week\"]=ReadEditorValue(new WeekFieldView(\"2026-W25\"),new FormField(\"WeekField\")), [\"month\"]=ReadEditorValue(new MonthFieldView(\"2026-06\"),new FormField(\"MonthField\")), [\"choice\"]=ReadEditorValue(new SingleChoicePicker(\"SE\"),new FormField(\"Select\")), [\"searchChoice\"]=ReadEditorValue(new SearchChoiceView(\"SE\"),new FormField(\"LookupField\")), [\"listBox\"]=ReadEditorValue(new ListChoiceView(\"south\",Array.Empty<string>()),new FormField(\"ListBox\")), [\"radioGroup\"]=ReadEditorValue(new ChoiceGroupView(\"weekly\",Array.Empty<string>()),new FormField(\"RadioGroup\")), " +
        "[\"multi\"]=ReadEditorValue(new ListChoiceView(\"\",new[]{\"north\",\"south\"}),new FormField(\"ListBox\",true)), [\"multiListBoxType\"]=ReadEditorValue(new ListChoiceView(\"\",new[]{\"north\",\"west\"}),new FormField(\"MultiListBox\")), [\"multiSelect\"]=ReadEditorValue(new ListChoiceView(\"\",new[]{\"east\",\"west\"}),new FormField(\"MultiSelect\",true)), [\"checkGroup\"]=ReadEditorValue(new ChoiceGroupView(\"\",new[]{\"red\",\"blue\"}),new FormField(\"CheckBoxGroup\")), [\"carousel\"]=ReadEditorValue(new MauiCarouselView(1),new FormField(\"Carousel\")), [\"rows\"]=ReadEditorValue(new ListViewControl(new[]{new ListRow(\"{\\\"id\\\":2,\\\"name\\\":\\\"Second\\\",\\\"nested\\\":{\\\"ok\\\":true}}\"),new ListRow(\"{\\\"id\\\":1,\\\"name\\\":\\\"First\\\",\\\"tags\\\":[\\\"a\\\",\\\"b\\\"]}\")}),new FormField(\"ListView\")), " +
        "[\"hidden\"]=ReadEditorValue(new View(),new FormField(\"HiddenField\",false,JsonDocument.Parse(\"\\\"abc123\\\"\").RootElement.Clone())), [\"hiddenNumber\"]=ReadEditorValue(new View(),new FormField(\"HiddenField\",false,JsonDocument.Parse(\"42\").RootElement.Clone())), [\"hiddenObject\"]=ReadEditorValue(new View(),new FormField(\"HiddenField\",false,JsonDocument.Parse(\"{\\\"id\\\":7}\").RootElement.Clone())), [\"hiddenArray\"]=ReadEditorValue(new View(),new FormField(\"HiddenField\",false,JsonDocument.Parse(\"[1,2]\").RootElement.Clone())), [\"hiddenNull\"]=ReadEditorValue(new View(),new FormField(\"HiddenField\",false,JsonDocument.Parse(\"null\").RootElement.Clone())) }; return JsonSerializer.Serialize(values); } }";
    var syntax = CSharpSyntaxTree.ParseText(submitProbeSource);
    var submitProbeReferences = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator).Select(path => MetadataReference.CreateFromFile(path));
    var submitProbeCompilation = CSharpCompilation.Create("MauiSubmitValueProbe" + Guid.NewGuid().ToString("N"), [syntax], submitProbeReferences,
        new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));
    using var image = new MemoryStream();
    var submitProbeEmit = submitProbeCompilation.Emit(image);
    if (!submitProbeEmit.Success) throw new InvalidOperationException(string.Join(Environment.NewLine, submitProbeEmit.Diagnostics) + Environment.NewLine + submitProbeSource);
    var assembly = Assembly.Load(image.ToArray());
    var json = (string)assembly.GetType("Probe")!.GetMethod("Verify")!.Invoke(null, null)!;
    using var document = System.Text.Json.JsonDocument.Parse(json);
    var root = document.RootElement;
    if (root.GetProperty("text").GetString() != "hello" || !root.GetProperty("check").GetBoolean() || root.GetProperty("switch").GetBoolean() ||
        root.GetProperty("number").GetDecimal() != 12.5m || root.GetProperty("slider").GetDouble() != 7.5 || root.GetProperty("date").GetString() != "2026-06-20" ||
        root.GetProperty("time").GetString() != "17:05:00" || root.GetProperty("datetime").GetString() != "2026-06-20T17:05:00" || root.GetProperty("week").GetString() != "2026-W25" ||
        root.GetProperty("month").GetString() != "2026-06" || root.GetProperty("choice").GetString() != "SE" || root.GetProperty("searchChoice").GetString() != "SE" || root.GetProperty("listBox").GetString() != "south" || root.GetProperty("radioGroup").GetString() != "weekly" || !root.GetProperty("multi").EnumerateArray().Select(item => item.GetString()).SequenceEqual(["north", "south"]) ||
        !root.GetProperty("multiListBoxType").EnumerateArray().Select(item => item.GetString()).SequenceEqual(["north", "west"]) ||
        !root.GetProperty("multiSelect").EnumerateArray().Select(item => item.GetString()).SequenceEqual(["east", "west"]) ||
        root.GetProperty("carousel").GetInt32() != 1 ||
        !root.GetProperty("checkGroup").EnumerateArray().Select(item => item.GetString()).SequenceEqual(["red", "blue"]) ||
        root.GetProperty("rows").GetArrayLength() != 2 || root.GetProperty("rows")[0].GetProperty("id").GetInt32() != 2 || root.GetProperty("rows")[0].GetProperty("name").GetString() != "Second" || root.GetProperty("rows")[0].GetProperty("nested").GetProperty("ok").GetBoolean() != true || root.GetProperty("rows")[1].GetProperty("id").GetInt32() != 1 || root.GetProperty("rows")[1].GetProperty("name").GetString() != "First" || root.GetProperty("rows")[1].GetProperty("tags").GetArrayLength() != 2 ||
        root.GetProperty("hidden").GetString() != "abc123" || root.GetProperty("hiddenNumber").GetInt32() != 42 || root.GetProperty("hiddenObject").GetProperty("id").GetInt32() != 7 || root.GetProperty("hiddenArray").GetArrayLength() != 2 || root.GetProperty("hiddenNull").ValueKind != System.Text.Json.JsonValueKind.Null)
        throw new InvalidOperationException("MAUI submit serialization did not preserve representative typed editor values: " + json);
    Console.WriteLine("AST_MAUI_SUBMIT_VALUE_TYPES_RUNTIME_OK");
    Console.WriteLine("AST_MAUI_CAROUSEL_SELECTED_INDEX_SUBMIT_RUNTIME_OK");
    Console.WriteLine("AST_MAUI_LISTVIEW_SELECTED_ROWS_SUBMIT_JSON_OK");
    return;
}

if (args.Contains("--maui-form-values-runtime-only"))
{
    var probeRoot = new DirectoryInfo(AppContext.BaseDirectory);
    while (probeRoot is not null && !File.Exists(Path.Combine(probeRoot.FullName, "AstCompileProbe.csproj"))) probeRoot = probeRoot.Parent;
    var repo = probeRoot?.Parent?.Parent ?? throw new InvalidOperationException("Repository root not found for MAUI form-values check.");
    var hostSource = File.ReadAllText(Path.Combine(repo.FullName, "src", "XPScript.Compiler", "MauiWindowsProgramSource.cs"));
    var signature = "    private static Dictionary<string, object?> ReadEditorValues(FormRequest request, Dictionary<string, View> editors)";
    var methodStart = hostSource.IndexOf(signature, StringComparison.Ordinal);
    var methodEnd = methodStart < 0 ? -1 : hostSource.IndexOf(';', methodStart) + 1;
    if (methodStart < 0 || methodEnd <= methodStart) throw new InvalidOperationException("Production MAUI ReadEditorValues mapper was not found or did not close.");
    var mapper = hostSource[methodStart..methodEnd].Replace("private static Dictionary<string, object?> ReadEditorValues", "public static Dictionary<string, object?> ReadEditorValues", StringComparison.Ordinal);
    var probeSource = "using System; using System.Collections.Generic; using System.Linq; using System.Text.Json; " +
        "public sealed class FormRequest { public FormField[] Fields { get; set; } = []; } public sealed class FormField { public string Name { get; set; } = string.Empty; public JsonElement Value { get; set; } } public class View { } public sealed class Entry(string? text) : View { public string? Text { get; } = text; } " +
        "public static class Probe { public static object? ReadEditorValue(View? editor, FormField field) => editor is Entry entry ? entry.Text : null; " + mapper + " public static string Verify() { var request = new FormRequest { Fields = [new FormField { Name = \"Name\" }, new FormField { Name = \"Missing\" }, new FormField { Name = \"Age\" }] }; " +
        "var editors = new Dictionary<string, View>(StringComparer.OrdinalIgnoreCase) { [\"name\"] = new Entry(\"Ada\"), [\"AGE\"] = new Entry(\"37\") }; " +
        "return JsonSerializer.Serialize(ReadEditorValues(request, editors)); } }";
    var syntax = CSharpSyntaxTree.ParseText(probeSource);
    var formValueReferences = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator).Select(path => MetadataReference.CreateFromFile(path));
    var formValueCompilation = CSharpCompilation.Create("MauiFormValuesProbe" + Guid.NewGuid().ToString("N"), [syntax], formValueReferences,
        new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));
    using var image = new MemoryStream();
    var emitted = formValueCompilation.Emit(image);
    if (!emitted.Success) throw new InvalidOperationException(string.Join(Environment.NewLine, emitted.Diagnostics));
    var json = (string)Assembly.Load(image.ToArray()).GetType("Probe")!.GetMethod("Verify")!.Invoke(null, null)!;
    using var document = System.Text.Json.JsonDocument.Parse(json);
    var values = document.RootElement;
    if (values.GetProperty("Name").GetString() != "Ada" || values.GetProperty("Missing").ValueKind != System.Text.Json.JsonValueKind.Null || values.GetProperty("Age").GetString() != "37")
        throw new InvalidOperationException("MAUI form-value JSON did not preserve field names, case-insensitive editor lookup, or missing-editor null values: " + json);
    Console.WriteLine("AST_MAUI_FORM_VALUES_JSON_RUNTIME_OK");
    return;
}

if (args.Contains("--maui-password-state-runtime-only"))
{
    var probeRoot = new DirectoryInfo(AppContext.BaseDirectory);
    while (probeRoot is not null && !File.Exists(Path.Combine(probeRoot.FullName, "AstCompileProbe.csproj"))) probeRoot = probeRoot.Parent;
    var repo = probeRoot?.Parent?.Parent ?? throw new InvalidOperationException("Repository root not found for MAUI password-state check.");
    var host = File.ReadAllText(Path.Combine(repo.FullName, "src", "XPScript.Compiler", "MauiWindowsProgramSource.cs"));
    const string signature = "    private static void ApplyFieldValue(View editor, FormField field, JsonElement value)";
    var methodStart = host.IndexOf(signature, StringComparison.Ordinal);
    var methodBodyStart = methodStart < 0 ? -1 : host.IndexOf("\n    {", methodStart, StringComparison.Ordinal) + "\n    {".Length;
    const string passwordGuard = "        if (field.Password || field.Type == \"PasswordField\") return;";
    var passwordGuardEnd = host.IndexOf(passwordGuard, methodBodyStart, StringComparison.Ordinal);
    if (methodStart < 0 || methodBodyStart < 0 || passwordGuardEnd < 0) throw new InvalidOperationException("Production MAUI ApplyFieldValue password guard was not found.");
    var applyValue = "public static void ApplyFieldValue(Entry editor, FormField field, JsonElement value)\n    {\n" + passwordGuard + "\n    }";
    var lines = host.Split("\n", StringSplitOptions.None);
    var passwordFactory = "public static Entry CreatePassword(FormField field) => " + lines.Single(line => line.TrimStart().StartsWith("\"PasswordField\" => new Entry", StringComparison.Ordinal)).Trim().Split("=>", StringSplitOptions.None)[1].Trim().TrimEnd(',') + ";";
    var passwordTextFactory = "public static Entry CreatePasswordText(FormField field) => " + lines.Single(line => line.TrimStart().StartsWith("\"TextField\" => new Entry", StringComparison.Ordinal)).Trim().Split("=>", StringSplitOptions.None)[1].Trim().TrimEnd(',') + ";";
    if (!host.Contains("if (field.Password || field.Type == \"PasswordField\") return;", StringComparison.Ordinal)) throw new InvalidOperationException("MAUI reactive password-value suppression is missing.");
    var probeSource = "using System; using System.Text.Json; public class Entry { public string? Text {get;set;} public string? Placeholder {get;set;} public int MaxLength {get;set;} public bool IsPassword {get;set;} public bool IsEnabled {get;set;} public bool IsReadOnly {get;set;} } public sealed class FormField { public string Type {get;set;}=\"PasswordField\"; public bool Password {get;set;} public string Value {get;set;}=\"secret-bound-value\"; public string Placeholder {get;set;}=\"\"; public int MaxLength {get;set;}=int.MaxValue; public bool Enabled {get;set;}=true; public bool ReadOnly {get;set;} } public static class PasswordProbe { public static int TextMaxLength(FormField field)=>field.MaxLength; public static string FieldText(FormField field)=>field.Value; " + passwordFactory + " " + passwordTextFactory + " " + applyValue + " public static string Verify() { using var initial=JsonDocument.Parse(\"\\\"secret-bound-value\\\"\"); using var typed=JsonDocument.Parse(\"\\\"typed-secret\\\"\"); var field=new FormField(); var entry=CreatePassword(field); ApplyFieldValue(entry,field,initial.RootElement); if(entry.Text!=string.Empty || !entry.IsPassword) throw new Exception(\"Initial bound PasswordField value was rendered.\"); entry.Text=\"typed-secret\"; ApplyFieldValue(entry,field,typed.RootElement); if(entry.Text!=\"typed-secret\") throw new Exception(\"PasswordField input was erased by reactive action state.\"); field=new FormField { Type=\"TextField\", Password=true }; entry=CreatePasswordText(field); ApplyFieldValue(entry,field,initial.RootElement); if(entry.Text!=string.Empty || !entry.IsPassword) throw new Exception(\"Initial password=true TextField value was rendered or not masked.\"); entry.Text=\"typed-secret\"; ApplyFieldValue(entry,field,typed.RootElement); if(entry.Text!=\"typed-secret\") throw new Exception(\"password=true TextField input was erased by reactive action state.\"); return \"AST_MAUI_PASSWORD_INITIAL_AND_REACTIVE_REDACTION_OK\"; } }";
    var syntax = CSharpSyntaxTree.ParseText(probeSource);
    var passwordReferences = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator).Select(path => MetadataReference.CreateFromFile(path));
    var passwordCompilation = CSharpCompilation.Create("MauiPasswordStateProbe" + Guid.NewGuid().ToString("N"), [syntax], passwordReferences, new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
    using var image = new MemoryStream();
    var emitted = passwordCompilation.Emit(image);
    if (!emitted.Success) throw new InvalidOperationException(string.Join(Environment.NewLine, emitted.Diagnostics) + Environment.NewLine + probeSource);
    var marker = (string)Assembly.Load(image.ToArray()).GetType("PasswordProbe")!.GetMethod("Verify")!.Invoke(null, null)!;
    Console.WriteLine(marker);
    return;
}

if (args.Contains("--maui-hints-reactive-runtime-only"))
{
    var probeRoot = new DirectoryInfo(AppContext.BaseDirectory);
    while (probeRoot is not null && !File.Exists(Path.Combine(probeRoot.FullName, "AstCompileProbe.csproj"))) probeRoot = probeRoot.Parent;
    var repo = probeRoot?.Parent?.Parent ?? throw new InvalidOperationException("Repository root not found for MAUI hint update check.");
    var host = File.ReadAllText(Path.Combine(repo.FullName, "src", "XPScript.Compiler", "MauiWindowsProgramSource.cs"));
    const string signature = "                if (field.TryGetProperty(\"placeholder\", out var placeholder)";
    var blockStart = host.IndexOf(signature, StringComparison.Ordinal);
    var blockEnd = blockStart < 0 ? -1 : host.IndexOf("\n                if (field.TryGetProperty(\"accessibleName\"", blockStart, StringComparison.Ordinal);
    if (blockStart < 0 || blockEnd <= blockStart) throw new InvalidOperationException("Production MAUI reactive placeholder update block was not found.");
    var productionBlock = host[blockStart..blockEnd];
    var probeSource = "using System; using System.Text.Json; public class View { public string Tooltip {get;set;}=string.Empty; } public class Entry:View { public string Placeholder {get;set;}=string.Empty; } public class Editor:View { public string Placeholder {get;set;}=string.Empty; } public class Picker { public string Title {get;set;}=string.Empty; } public class SearchChoiceView:View { public Entry Query=new(); public Picker Choice=new(); public void SetPlaceholder(string placeholder) { Query.Placeholder=placeholder; Choice.Title=placeholder; } } public static class ToolTipProperties { public static void SetText(View view, string text) { view.Tooltip=text??string.Empty; } } public static class Probe { public static void Apply(View editor, JsonElement field) { " + productionBlock + " } public static string[] Verify() { using var state=JsonDocument.Parse(\"{\\\"placeholder\\\":\\\"Updated\\\",\\\"tooltip\\\":\\\"Help text\\\"}\"); using var clear=JsonDocument.Parse(\"{\\\"placeholder\\\":\\\"\\\",\\\"tooltip\\\":\\\"\\\"}\"); var entry=new Entry(); var multiline=new Editor(); var search=new SearchChoiceView(); Apply(entry,state.RootElement); Apply(multiline,state.RootElement); Apply(search,state.RootElement); var updated=new[]{entry.Placeholder,multiline.Placeholder,search.Query.Placeholder,search.Choice.Title,entry.Tooltip,multiline.Tooltip,search.Tooltip}; Apply(entry,clear.RootElement); Apply(multiline,clear.RootElement); Apply(search,clear.RootElement); return new[]{updated[0],updated[1],updated[2],updated[3],updated[4],updated[5],updated[6],entry.Placeholder,multiline.Placeholder,search.Query.Placeholder,search.Choice.Title,entry.Tooltip,multiline.Tooltip,search.Tooltip}; } }";
    var syntax = CSharpSyntaxTree.ParseText(probeSource);
    var placeholderReferences = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator).Select(path => MetadataReference.CreateFromFile(path));
    var placeholderCompilation = CSharpCompilation.Create("MauiPlaceholderProbe" + Guid.NewGuid().ToString("N"), [syntax], placeholderReferences, new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
    using var image = new MemoryStream();
    var emitted = placeholderCompilation.Emit(image);
    if (!emitted.Success) throw new InvalidOperationException(string.Join(Environment.NewLine, emitted.Diagnostics));
    var result = (string[])Assembly.Load(image.ToArray()).GetType("Probe")!.GetMethod("Verify")!.Invoke(null, null)!;
    if (!result.SequenceEqual(["Updated", "Updated", "Updated", "Updated", "Help text", "Help text", "Help text", string.Empty, string.Empty, string.Empty, string.Empty, string.Empty, string.Empty, string.Empty])) throw new InvalidOperationException("MAUI reactive placeholder/tooltip state did not update or clear text, multiline, and search controls: " + string.Join("|", result));
    Console.WriteLine("AST_MAUI_HINTS_REACTIVE_RUNTIME_OK");
    return;
}

if (args.Contains("--maui-search-choice-reactive-runtime-only"))
{
    var probeRoot = new DirectoryInfo(AppContext.BaseDirectory);
    while (probeRoot is not null && !File.Exists(Path.Combine(probeRoot.FullName, "AstCompileProbe.csproj"))) probeRoot = probeRoot.Parent;
    var repo = probeRoot?.Parent?.Parent ?? throw new InvalidOperationException("Repository root not found for MAUI SearchChoice reactive check.");
    var hostSource = File.ReadAllText(Path.Combine(repo.FullName, "src", "XPScript.Compiler", "MauiWindowsProgramSource.cs"));
    var searchChoiceStart = hostSource.IndexOf("    private sealed class SearchChoiceView", StringComparison.Ordinal);
    var searchChoiceEnd = hostSource.IndexOf("\n    private sealed class ListChoiceView", searchChoiceStart, StringComparison.Ordinal);
    var classSource = searchChoiceStart < 0 || searchChoiceEnd < 0 ? string.Empty : hostSource[searchChoiceStart..searchChoiceEnd];
    var selectedValueStart = classSource.IndexOf("        public string SelectedValue =>", StringComparison.Ordinal);
    var classBodyStart = classSource.IndexOf('{') + 1;
    var classBodyEnd = classSource.LastIndexOf('}');
    var constructorStart = classSource.IndexOf("        public SearchChoiceView(FormField field)", selectedValueStart, StringComparison.Ordinal);
    var optionsStart = classSource.IndexOf("        public void SetOptions(FormOption[] options, string selected)", constructorStart, StringComparison.Ordinal);
    var selectedStart = classSource.IndexOf("        public void SetSelectedValue(string value)", optionsStart, StringComparison.Ordinal);
    if (classBodyStart <= 0 || classBodyEnd <= classBodyStart || constructorStart < 0 || optionsStart < 0 || selectedStart < 0) throw new InvalidOperationException("Production MAUI SearchChoice members were not found.");
    if (!hostSource.Contains("foreach (var editor in editors.Values.OfType<IDisposable>()) editor.Dispose();", StringComparison.Ordinal) ||
        !classSource.Contains("_searchCancellation?.Cancel();", StringComparison.Ordinal) ||
        !classSource.Contains("_disposed = true;", StringComparison.Ordinal))
        throw new InvalidOperationException("MAUI form cleanup does not cancel and dispose pending SearchChoice lookups.");
    var productionClassBody = classSource[classBodyStart..classBodyEnd];
    var probeSource = "using System; using System.Collections.Generic; using System.Linq; using System.Threading; using System.Threading.Tasks; " +
        "public sealed record FormOption(string Text,string Value); public sealed class FormField { public string Value {get;set;}=\"SE\"; public string Name {get;set;}=\"lookup\"; public string Placeholder {get;set;}=\"Choose\"; public bool Enabled {get;set;}=true; public bool ReadOnly {get;set;} public FormOption[] Options {get;set;}=Array.Empty<FormOption>(); } " +
        "public sealed class TextChangedEventArgs(string? oldTextValue,string? newTextValue):EventArgs { public string? NewTextValue {get;}=newTextValue; } " +
        "public class View { public string AutomationId {get;set;}=string.Empty; } public class VerticalStackLayout:View { public double Spacing {get;set;} public List<View> Children {get;}=new(); } " +
        "public sealed class Entry:View { private string? _text; public string? Text {get=>_text;set {if(_text==value)return;var old=_text;_text=value;TextChanged?.Invoke(this,new TextChangedEventArgs(old,value));}} public string? Placeholder {get;set;} public bool IsEnabled {get;set;} public bool IsReadOnly {get;set;} public event EventHandler<TextChangedEventArgs>? TextChanged; } " +
        "public sealed class Picker:View { private int _selectedIndex=-1; public List<string> Items {get;}=new(); public string? Title {get;set;} public bool IsEnabled {get;set;} public int SelectedIndex {get=>_selectedIndex;set {if(_selectedIndex==value)return;_selectedIndex=value;SelectedIndexChanged?.Invoke(this,EventArgs.Empty);}} public event EventHandler? SelectedIndexChanged; } " +
        "public sealed class SearchHelpers { public static string FieldText(FormField field)=>field.Value; } " +
        "public sealed class SearchChoiceView:VerticalStackLayout, IDisposable { public static string FieldText(FormField field)=>SearchHelpers.FieldText(field); " + productionClassBody +
        " public void SimulateUserTyping(string text)=>_query.Text=text; public void SimulateUserSelection(int index)=>_picker.SelectedIndex=index; public string QueryText=>_query.Text??string.Empty; public int PickerIndex=>_picker.SelectedIndex; } " +
        "public static class Probe { public static string[] Verify() { var field=new FormField(); var view=new SearchChoiceView(field); var changes=0; var searches=0; view.SelectionChanged+=()=>changes++; view.SearchRequested+=(query,token)=>{searches++;return Task.CompletedTask;}; view.SetOptions(new[]{new FormOption(\"Sweden\",\"SE\"),new FormOption(\"Norway\",\"NO\")},\"SE\"); var reactiveChanges=changes; var display=view.QueryText; var selected=view.SelectedValue; view.SimulateUserSelection(1); var userText=view.QueryText; var userValue=view.SelectedValue; var userChanges=changes; var selectionSearches=searches; view.SimulateUserTyping(\"Den\"); var typedValue=view.SelectedValue; var clearedIndex=view.PickerIndex; var typedChanges=changes; var typedSearches=searches; view.SetSelectedValue(\"DK\"); var reactiveValue=view.SelectedValue; var reactiveText=view.QueryText; var finalChanges=changes; var lifecycle=new SearchChoiceView(field); var lifecycleCalls=0; CancellationToken pending=default; lifecycle.SearchRequested+=(query,token)=>{lifecycleCalls++;pending=token;return Task.CompletedTask;}; lifecycle.SimulateUserTyping(\"pending\"); lifecycle.Dispose(); var disposedCancellation=pending.IsCancellationRequested; lifecycle.SimulateUserTyping(\"after close\"); lifecycle.Dispose(); if(!disposedCancellation || lifecycleCalls!=1) throw new Exception(\"Closed SearchChoice did not cancel its provider token or accepted a later query.\"); return new[]{display,selected,userText,userValue,userChanges.ToString(),selectionSearches.ToString(),typedValue,clearedIndex.ToString(),typedChanges.ToString(),typedSearches.ToString(),reactiveValue,reactiveText,finalChanges.ToString(),reactiveChanges.ToString(),\"AST_MAUI_SEARCH_CHOICE_DISPOSAL_RUNTIME_OK\"}; } }";
    var syntax = CSharpSyntaxTree.ParseText(probeSource);
    var searchChoiceReferences = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator).Select(path => MetadataReference.CreateFromFile(path));
    var searchChoiceCompilation = CSharpCompilation.Create("MauiSearchChoiceReactiveProbe" + Guid.NewGuid().ToString("N"), [syntax], searchChoiceReferences, new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
    using var image = new MemoryStream();
    var searchChoiceEmit = searchChoiceCompilation.Emit(image);
    if (!searchChoiceEmit.Success) throw new InvalidOperationException(string.Join(Environment.NewLine, searchChoiceEmit.Diagnostics) + Environment.NewLine + probeSource);
    var probe = Assembly.Load(image.ToArray()).GetType("Probe")!;
    var result = (string[])probe.GetMethod("Verify")!.Invoke(null, null)!;
    if (!result.SequenceEqual(["Sweden", "SE", "Norway", "NO", "1", "0", "Den", "-1", "1", "1", "DK", "DK", "1", "0", "AST_MAUI_SEARCH_CHOICE_DISPOSAL_RUNTIME_OK"])) throw new InvalidOperationException("MAUI SearchChoice production event, option text, stored value, query, provider dispatch, or disposal behavior did not match: " + string.Join("|", result));
    Console.WriteLine("AST_MAUI_SEARCH_CHOICE_REACTIVE_VALUE_RUNTIME_OK");
    Console.WriteLine("AST_MAUI_SEARCH_CHOICE_DISPOSAL_RUNTIME_OK");
    return;
}

if (args.Contains("--maui-search-dispatch-runtime-only"))
{
    var probeRoot = new DirectoryInfo(AppContext.BaseDirectory);
    while (probeRoot is not null && !File.Exists(Path.Combine(probeRoot.FullName, "AstCompileProbe.csproj"))) probeRoot = probeRoot.Parent;
    var repo = probeRoot?.Parent?.Parent ?? throw new InvalidOperationException("Repository root not found for MAUI search-dispatch check.");
    var hostSource = File.ReadAllText(Path.Combine(repo.FullName, "src", "XPScript.Compiler", "MauiWindowsProgramSource.cs"));
    const string methodSignature = "    private static async Task DispatchSearchEvent(FormField field, string query, CancellationToken token, FormRequest request, Dictionary<string, View> editors, Dictionary<string, Label> validationLabels, Dictionary<string, Grid> gridViews, Dictionary<string, Button> buttons)";
    var methodStart = hostSource.IndexOf(methodSignature, StringComparison.Ordinal);
    var methodEnd = methodStart < 0 ? -1 : hostSource.IndexOf("\n    private static async Task DispatchRemoteSearch", methodStart, StringComparison.Ordinal);
    if (methodStart < 0 || methodEnd <= methodStart) throw new InvalidOperationException("Production MAUI DispatchSearchEvent method was not found or did not close.");
    var searchDispatchMethod = hostSource[methodStart..methodEnd].Replace("private static async Task DispatchSearchEvent", "public static async Task DispatchSearchEvent", StringComparison.Ordinal).Trim();
    var probeSource = "using System; using System.Collections.Generic; using System.Linq; using System.Reflection; using System.Text.Json; using System.Threading; using System.Threading.Tasks; public sealed class FormField { public string Name {get;set;}=\"lookup\"; public int SearchMinimumCharacters {get;set;}=2; } public sealed class FormRequest { public string InstanceId {get;set;}=\"probe\"; } public class View {} public sealed class Label:View { public bool IsVisible {get;set;} public string Text {get;set;}=string.Empty; } public sealed class Grid:View {} public sealed class Button:View {} public sealed class FormOption(string text,string value) { public string Text {get;}=text; public string Value {get;}=value; } " +
        "public static class XPScriptUIMauiAdapter { public static string State=\"{}\"; public static Action? BeforeReturn; public static int Calls; public static string TryDispatchSubmit(string id,string token,string value) { Calls++; BeforeReturn?.Invoke(); return State; } } " +
        "public static class Probe { public static int Applied; public static string LastState=string.Empty; private static void ApplyActionState(string state, FormRequest request, Dictionary<string,View> editors, Dictionary<string,Label> labels, Dictionary<string,Grid> grids, Dictionary<string,Button> buttons) { Applied++; LastState=state; } " + searchDispatchMethod +
        " public static async Task<string> Verify() { var field=new FormField(); var request=new FormRequest(); var labels=new Dictionary<string,Label>{{\"lookup\",new Label()}}; var label=labels[\"lookup\"]; XPScriptUIMauiAdapter.State=\"{\\\"error\\\":\\\"provider failed\\\"}\"; await DispatchSearchEvent(field,\"ab\",CancellationToken.None,request,new(),labels,new(),new()); if (!label.IsVisible || label.Text!=\"provider failed\" || Applied!=0 || XPScriptUIMauiAdapter.Calls!=1) throw new Exception(\"Provider error response was not exposed as field feedback.\"); using var cancellation=new CancellationTokenSource(); XPScriptUIMauiAdapter.State=\"{}\"; XPScriptUIMauiAdapter.BeforeReturn=()=>cancellation.Cancel(); await DispatchSearchEvent(field,\"abc\",cancellation.Token,request,new(),labels,new(),new()); if (Applied!=0 || XPScriptUIMauiAdapter.Calls!=2) throw new Exception(\"Stale provider response was applied after its query was cancelled.\"); XPScriptUIMauiAdapter.BeforeReturn=null; await DispatchSearchEvent(field,\"a\",CancellationToken.None,request,new(),labels,new(),new()); using var alreadyCancelled=new CancellationTokenSource(); alreadyCancelled.Cancel(); await DispatchSearchEvent(field,\"abcd\",alreadyCancelled.Token,request,new(),labels,new(),new()); if (XPScriptUIMauiAdapter.Calls!=2) throw new Exception(\"Short or already-cancelled search query reached the provider.\"); using var duringDebounce=new CancellationTokenSource(30); await DispatchSearchEvent(field,\"efgh\",duringDebounce.Token,request,new(),labels,new(),new()); if (XPScriptUIMauiAdapter.Calls!=2) throw new Exception(\"Cancelled debounce reached the provider.\"); return \"AST_MAUI_SEARCH_DISPATCH_ERROR_STALE_RUNTIME_OK\"; } }";    var syntax = CSharpSyntaxTree.ParseText(probeSource);
    var searchDispatchReferences = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator).Select(path => MetadataReference.CreateFromFile(path));
    var searchDispatchCompilation = CSharpCompilation.Create("MauiSearchDispatchProbe" + Guid.NewGuid().ToString("N"), [syntax], searchDispatchReferences, new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
    using var image = new MemoryStream();
    var searchDispatchEmitted = searchDispatchCompilation.Emit(image);
    if (!searchDispatchEmitted.Success) throw new InvalidOperationException(string.Join(Environment.NewLine, searchDispatchEmitted.Diagnostics) + Environment.NewLine + probeSource);
    var assembly = Assembly.Load(image.ToArray());
    var task = (Task<string>)assembly.GetType("Probe")!.GetMethod("Verify")!.Invoke(null, null)!;
    var searchMarkers = await task;
    if (!searchMarkers.Contains("AST_MAUI_SEARCH_DISPATCH_ERROR_STALE_RUNTIME_OK", StringComparison.Ordinal)) throw new InvalidOperationException("MAUI SearchChoice dispatch regression marker was missing.");
    Console.WriteLine(searchMarkers);
    return;
}

if (args.Contains("--maui-focus-order-runtime-only"))
{
    var probeRoot = new DirectoryInfo(AppContext.BaseDirectory);
    while (probeRoot is not null && !File.Exists(Path.Combine(probeRoot.FullName, "AstCompileProbe.csproj"))) probeRoot = probeRoot.Parent;
    var repo = probeRoot?.Parent?.Parent ?? throw new InvalidOperationException("Repository root not found for MAUI focus-order check.");
    var hostSource = File.ReadAllText(Path.Combine(repo.FullName, "src", "XPScript.Compiler", "MauiWindowsProgramSource.cs"));
    var helperStart = hostSource.IndexOf("    private static FocusTarget[] OrderedFocusableFields(", StringComparison.Ordinal);
    var helperEnd = helperStart < 0 ? -1 : hostSource.IndexOf("\n\n    private static FocusTarget? NextFocusTarget", helperStart, StringComparison.Ordinal);
    if (helperStart < 0 || helperEnd < 0) throw new InvalidOperationException("Production MAUI focus-order helper was not found or did not close.");
    var focusHelper = hostSource[helperStart..helperEnd]
        .Replace("private static FocusTarget[] OrderedFocusableFields", "public static FocusTarget[] OrderedFocusableFields", StringComparison.Ordinal)
        .Replace("private static FocusTarget[] OrderedFocusableTargets", "public static FocusTarget[] OrderedFocusableTargets", StringComparison.Ordinal)
        ;
    var nextHelperStart = hostSource.IndexOf("    private static FocusTarget[] OrderedFocusableTargets(", StringComparison.Ordinal);
    var nextHelperEnd = hostSource.IndexOf("\n\n    private static FocusTarget? NextFocusTarget", nextHelperStart, StringComparison.Ordinal);
    var selectHelperStart = hostSource.IndexOf("    private static FocusTarget? NextFocusTarget(", StringComparison.Ordinal);
    var selectHelperEnd = hostSource.IndexOf("\n\n    private sealed record FocusTarget", selectHelperStart, StringComparison.Ordinal);
    if (nextHelperStart < 0 || nextHelperEnd < 0 || selectHelperStart < 0 || selectHelperEnd < 0)
        throw new InvalidOperationException("Production MAUI live focus target helpers were not found or did not close.");
    var liveHelpers = hostSource[selectHelperStart..selectHelperEnd]
        .Replace("private static FocusTarget? NextFocusTarget", "public static FocusTarget? NextFocusTarget", StringComparison.Ordinal);
    foreach (var contract in new[]
    {
        "nativeView.IsTabStop = focusProperties.Focusable && focusProperties.IsTabStop && !focusProperties.AccessibilityHidden;",
        "nativeView.TabIndex = focusProperties.TabIndex;",
        "nativeButton.IsTabStop = focusProperties.Focusable && focusProperties.IsTabStop && !focusProperties.AccessibilityHidden;",
        "nativeElement.TabIndex = focusProperties.TabIndex;",
        ".OrderBy(target => target.TabIndex).ThenBy(target => target.RenderIndex).ToArray();"
    })
        if (!hostSource.Contains(contract, StringComparison.Ordinal)) throw new InvalidOperationException("MAUI native focus property/order wiring is missing: " + contract);
    var focusSource = "using System; using System.Linq; using System.Collections.Generic; public sealed record FormField(string Name, bool Visible, bool Enabled, bool Focusable, bool IsTabStop, bool AccessibilityHidden, int TabIndex, int RenderIndex); public sealed record FormButton(string Name, bool Visible, bool Enabled, bool Focusable, bool IsTabStop, bool AccessibilityHidden, int TabIndex, int RenderIndex); public sealed record FormRequest(FormField[] Fields, FormButton[] Buttons); public sealed record FocusTarget(string Name, int TabIndex, int RenderIndex); public sealed class FocusProperties(bool focusable, bool isTabStop, bool accessibilityHidden, int tabIndex) { public bool Focusable { get; set; }=focusable; public bool IsTabStop { get; set; }=isTabStop; public bool AccessibilityHidden { get; set; }=accessibilityHidden; public int TabIndex { get; set; }=tabIndex; } public sealed class FocusView { public bool IsVisible {get;set;} public bool IsEnabled {get;set;} } public sealed class EnabledState { public Dictionary<string,FocusView> Editors {get;}=new(StringComparer.OrdinalIgnoreCase); public Dictionary<string,FocusView> Buttons {get;}=new(StringComparer.OrdinalIgnoreCase); public Dictionary<string,FocusProperties> FieldFocusProperties {get;}=new(StringComparer.OrdinalIgnoreCase); public Dictionary<string,FocusProperties> ButtonFocusProperties {get;}=new(StringComparer.OrdinalIgnoreCase); } public static class Probe { " + focusHelper + liveHelpers + " public static string Verify() { var request=new FormRequest(new[]{new FormField(\"rootFirst\",true,true,true,true,false,30,0),new FormField(\"hidden\",false,true,true,true,false,0,1),new FormField(\"disabled\",true,false,true,true,false,0,2),new FormField(\"notTabStop\",true,true,true,false,false,0,3),new FormField(\"accessibilityHidden\",true,true,true,true,true,0,4),new FormField(\"sameIndexLater\",true,true,true,true,false,20,6),new FormField(\"sameIndexInsertedAfter\",true,true,true,true,false,20,7)},new[]{new FormButton(\"save\",true,true,true,true,false,20,5),new FormButton(\"notFocusable\",true,true,false,true,false,0,8)}); var state=new EnabledState(); foreach(var field in request.Fields){state.Editors[field.Name]=new FocusView{IsVisible=field.Visible,IsEnabled=field.Enabled};state.FieldFocusProperties[field.Name]=new FocusProperties(field.Focusable,field.IsTabStop,field.AccessibilityHidden,field.TabIndex);} foreach(var button in request.Buttons){state.Buttons[button.Name]=new FocusView{IsVisible=button.Visible,IsEnabled=button.Enabled};state.ButtonFocusProperties[button.Name]=new FocusProperties(button.Focusable,button.IsTabStop,button.AccessibilityHidden,button.TabIndex);} var initial=OrderedFocusableFields(request,state).Select(field=>field.Name).ToArray(); if(!initial.SequenceEqual(new[]{\"save\",\"sameIndexLater\",\"sameIndexInsertedAfter\",\"rootFirst\"})) throw new Exception(\"MAUI numeric TabIndex order or stable same-index insertion order failed: \"+string.Join(\"|\",initial)); state.ButtonFocusProperties[\"save\"].TabIndex=-1; state.FieldFocusProperties[\"rootFirst\"].TabIndex=40; var reordered=OrderedFocusableFields(request,state).Select(field=>field.Name).ToArray(); if(!reordered.SequenceEqual(new[]{\"save\",\"sameIndexLater\",\"sameIndexInsertedAfter\",\"rootFirst\"})) throw new Exception(\"MAUI live sparse TabIndex update failed: \"+string.Join(\"|\",reordered)); var next=NextFocusTarget(OrderedFocusableTargets(request,state),\"rootFirst\",1); if(next?.Name!=\"save\") throw new Exception(\"MAUI forward focus traversal did not select the next field/button exactly once.\"); var previous=NextFocusTarget(OrderedFocusableTargets(request,state),\"rootFirst\",-1); if(previous?.Name!=\"sameIndexInsertedAfter\") throw new Exception(\"MAUI backward focus traversal did not preserve equal-index render order.\"); state.ButtonFocusProperties[\"save\"].Focusable=false; if(OrderedFocusableFields(request,state).Select(field=>field.Name).SequenceEqual(new[]{\"sameIndexLater\",\"sameIndexInsertedAfter\",\"rootFirst\"})==false) throw new Exception(\"MAUI live nonfocusable button remained in Tab order.\"); state.ButtonFocusProperties[\"save\"].Focusable=true; state.ButtonFocusProperties[\"save\"].AccessibilityHidden=true; if(OrderedFocusableFields(request,state).Select(field=>field.Name).SequenceEqual(new[]{\"sameIndexLater\",\"sameIndexInsertedAfter\",\"rootFirst\"})==false) throw new Exception(\"MAUI live accessibility-hidden button remained in Tab order.\"); state.ButtonFocusProperties[\"save\"].AccessibilityHidden=false; state.Buttons[\"save\"].IsEnabled=false; if(OrderedFocusableFields(request,state).Select(field=>field.Name).SequenceEqual(new[]{\"sameIndexLater\",\"sameIndexInsertedAfter\",\"rootFirst\"})==false) throw new Exception(\"MAUI disabled button remained in Tab order.\"); return \"AST_MAUI_FOCUS_ORDER_RUNTIME_OK\"; } }";
    var focusTree = CSharpSyntaxTree.ParseText(focusSource);
    var focusReferences = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator).Select(path => MetadataReference.CreateFromFile(path));
    var focusCompilation = CSharpCompilation.Create("MauiFocusOrderProbe" + Guid.NewGuid().ToString("N"), [focusTree], focusReferences, new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
    using var focusImage = new MemoryStream();
    var focusEmit = focusCompilation.Emit(focusImage);
    if (!focusEmit.Success) throw new InvalidOperationException(string.Join(Environment.NewLine, focusEmit.Diagnostics));
    var focusResult = (string)Assembly.Load(focusImage.ToArray()).GetType("Probe")!.GetMethod("Verify")!.Invoke(null, null)!;
    Console.WriteLine(focusResult);
    var hotKeyMethodStart = hostSource.IndexOf("    internal static bool HotKeyMatches(string hotKey, string key,", StringComparison.Ordinal);
    var hotKeyMethodEnd = hotKeyMethodStart < 0 ? -1 : hostSource.IndexOf("\n    }", hotKeyMethodStart, StringComparison.Ordinal) + "\n    }".Length;
    if (hotKeyMethodStart < 0 || hotKeyMethodEnd <= hotKeyMethodStart) throw new InvalidOperationException("Production MAUI hotkey matcher was not found or did not close.");
    var hotKeyMethod = hostSource[hotKeyMethodStart..hotKeyMethodEnd].Replace("internal static bool HotKeyMatches", "public static bool HotKeyMatches", StringComparison.Ordinal);
    var hotKeySource = "using System; public static class Probe { " + hotKeyMethod + " public static string Verify() { if (!HotKeyMatches(\"Ctrl+S\", \"S\", true, false, false, false)) throw new Exception(\"Ctrl+S was not matched.\"); if (!HotKeyMatches(\"Control + Shift + F2\", \"F2\", true, false, true, false)) throw new Exception(\"Control+Shift+F2 was not matched.\"); if (!HotKeyMatches(\"Alt+Enter\", \"Enter\", false, true, false, false)) throw new Exception(\"Alt+Enter was not matched.\"); if (!HotKeyMatches(\"Win+K\", \"K\", false, false, false, true)) throw new Exception(\"Win+K was not matched.\"); if (HotKeyMatches(\"Ctrl+S\", \"S\", true, true, false, false)) throw new Exception(\"Ctrl+S accepted an unexpected Alt modifier.\"); if (HotKeyMatches(\"Ctrl+S\", \"S\", false, false, false, false)) throw new Exception(\"Ctrl+S matched without Control.\"); if (HotKeyMatches(\"Ctrl+S+X\", \"S\", true, false, false, false)) throw new Exception(\"Malformed hotkey was accepted.\"); return \"AST_MAUI_HOTKEY_MATCH_RUNTIME_OK\"; } }";
    var hotKeyTree = CSharpSyntaxTree.ParseText(hotKeySource);
    var hotKeyCompilation = CSharpCompilation.Create("MauiHotKeyProbe" + Guid.NewGuid().ToString("N"), [hotKeyTree], focusReferences, new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
    using var hotKeyImage = new MemoryStream();
    var hotKeyEmit = hotKeyCompilation.Emit(hotKeyImage);
    if (!hotKeyEmit.Success) throw new InvalidOperationException(string.Join(Environment.NewLine, hotKeyEmit.Diagnostics));
    var hotKeyResult = (string)Assembly.Load(hotKeyImage.ToArray()).GetType("Probe")!.GetMethod("Verify")!.Invoke(null, null)!;
    Console.WriteLine(hotKeyResult);
    var sharedRuntime = File.ReadAllText(Path.Combine(repo.FullName, "src", "XPScript.Compiler", "UIExtensionRuntimeSource.cs"));
    var compilerCatalog = File.ReadAllText(Path.Combine(repo.FullName, "src", "XPScript.Compiler", "CompilerSymbolCatalog.cs"));
    if (!sharedRuntime.Contains("var insertionIndex = anchor is null ? parent.ChildComponents.Count : parent.IndexOfChild(anchor) + 1;", StringComparison.Ordinal) ||
        !sharedRuntime.Contains("public bool Insert(object? existingId, object? component)", StringComparison.Ordinal))
        throw new InvalidOperationException("UIForm.Insert must place the new component immediately after its anchor before equal-TabIndex ordering is applied.");
    const string sharedFocusSignature = "private IReadOnlyList<XPScriptUIField> OrderedFocusableFields() => _fields";
    var sharedFocusStart = sharedRuntime.IndexOf(sharedFocusSignature, StringComparison.Ordinal);
    var sharedExpressionStart = sharedFocusStart < 0 ? -1 : sharedRuntime.IndexOf("=>", sharedFocusStart, StringComparison.Ordinal) + 2;
    var sharedExpressionEnd = sharedExpressionStart < 2 ? -1 : sharedRuntime.IndexOf(".ToArray();", sharedExpressionStart, StringComparison.Ordinal);
    if (sharedFocusStart < 0 || sharedExpressionStart < 2 || sharedExpressionEnd < 0)
        throw new InvalidOperationException("Shared UIForm focus-order helper was not found or did not close.");
    var sharedFocusExpression = sharedRuntime[sharedExpressionStart..(sharedExpressionEnd + ".ToArray();".Length)];
    var sharedFocusSource = "using System; using System.Linq; using System.Collections.Generic; public sealed record RuntimeField(string Name, bool Enabled, bool Focusable, bool IsTabStop, bool AccessibilityHidden, int TabIndex); public static class SharedFocusProbe { private static readonly List<RuntimeField> _fields = new(); private static IReadOnlyList<RuntimeField> OrderedFocusableFields() => " + sharedFocusExpression + " public static string Verify() { _fields.AddRange(new[]{new RuntimeField(\"first\",true,true,true,false,0),new RuntimeField(\"disabled\",false,true,true,false,1),new RuntimeField(\"last\",true,true,true,false,2),new RuntimeField(\"tieAnchor\",true,true,true,false,3),new RuntimeField(\"insertedAfterTieAnchor\",true,true,true,false,3)}); var result=OrderedFocusableFields().Select(field=>field.Name).ToArray(); if(!result.SequenceEqual(new[]{\"first\",\"last\",\"tieAnchor\",\"insertedAfterTieAnchor\"})) throw new Exception(\"Shared UIForm tab order included a disabled field or moved an inserted equal-TabIndex field: \"+string.Join(\"|\",result)); return \"AST_UIFORM_DISABLED_FIELD_TAB_SKIP_AND_EQUAL_TABINDEX_INSERT_ORDER_OK\"; } }";
    var sharedFocusTree = CSharpSyntaxTree.ParseText(sharedFocusSource);
    var sharedFocusCompilation = CSharpCompilation.Create("SharedFocusProbe" + Guid.NewGuid().ToString("N"), [sharedFocusTree], focusReferences, new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
    using var sharedFocusImage = new MemoryStream();
    var sharedFocusEmit = sharedFocusCompilation.Emit(sharedFocusImage);
    if (!sharedFocusEmit.Success) throw new InvalidOperationException(string.Join(Environment.NewLine, sharedFocusEmit.Diagnostics));
    var sharedFocusResult = (string)Assembly.Load(sharedFocusImage.ToArray()).GetType("SharedFocusProbe")!.GetMethod("Verify")!.Invoke(null, null)!;
    Console.WriteLine(sharedFocusResult);
    return;
}

if (args.Contains("--maui-webview-readiness-runtime-only"))
{
    var probeRoot = new DirectoryInfo(AppContext.BaseDirectory);
    while (probeRoot is not null && !File.Exists(Path.Combine(probeRoot.FullName, "AstCompileProbe.csproj"))) probeRoot = probeRoot.Parent;
    var repo = probeRoot?.Parent?.Parent ?? throw new InvalidOperationException("Repository root not found for MAUI WebView readiness check.");
    var hostSource = File.ReadAllText(Path.Combine(repo.FullName, "src", "XPScript.Compiler", "MauiWindowsProgramSource.cs"));
    const string helperSignature = "        internal static void WaitForReadinessBeforeDispatch(Task<bool> readiness, string command, bool isMainThread)";
    var helperStart = hostSource.IndexOf(helperSignature, StringComparison.Ordinal);
    var helperEnd = hostSource.IndexOf("\n        }", helperStart, StringComparison.Ordinal) + "\n        }".Length;
    if (helperStart < 0 || helperEnd <= helperStart) throw new InvalidOperationException("Production MAUI WebView dispatch readiness helper was not found.");
    var helper = hostSource[helperStart..helperEnd].Replace("internal static void WaitForReadinessBeforeDispatch", "public static void WaitForReadinessBeforeDispatch", StringComparison.Ordinal);
    const string predicateSignature = "        private static bool RequiresCoreWebView2(string command)";
    var predicateStart = hostSource.IndexOf(predicateSignature, StringComparison.Ordinal);
    var predicateEnd = predicateStart < 0 ? -1 : hostSource.IndexOf(';', predicateStart) + 1;
    if (predicateStart < 0 || predicateEnd <= predicateStart) throw new InvalidOperationException("Production MAUI WebView readiness predicate was not found.");
    var predicate = hostSource[predicateStart..predicateEnd].Replace("private static bool RequiresCoreWebView2", "public static bool RequiresCoreWebView2", StringComparison.Ordinal);
    var readinessSource = "using System; using System.Threading.Tasks; public static class WebViewReadinessProbe { " +
        predicate + " " + helper + " }";
    var syntax = CSharpSyntaxTree.ParseText(readinessSource);
    var readinessReferences = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator).Select(path => MetadataReference.CreateFromFile(path));
    var readinessCompilation = CSharpCompilation.Create("MauiWebViewReadinessProbe" + Guid.NewGuid().ToString("N"), [syntax], readinessReferences,
        new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));
    using var image = new MemoryStream();
    var emitted = readinessCompilation.Emit(image);
    if (!emitted.Success) throw new InvalidOperationException(string.Join(Environment.NewLine, emitted.Diagnostics));
    var wait = Assembly.Load(image.ToArray()).GetType("WebViewReadinessProbe")!.GetMethod("WaitForReadinessBeforeDispatch")!;
    var requiresCore = Assembly.Load(image.ToArray()).GetType("WebViewReadinessProbe")!.GetMethod("RequiresCoreWebView2")!;
    foreach (var commandName in new[] { "back", "forward", "canGoBack", "canGoForward", "script", "copy", "cut", "paste", "selectAll", "undo", "redo", "stop", "print", "pdf", "cookies:get", "cookies:set", "cookies:delete", "cookies:clear" })
        if (!(bool)requiresCore.Invoke(null, [commandName])!) throw new InvalidOperationException("MAUI WebView command unexpectedly bypassed WebView2 readiness: " + commandName);
    foreach (var commandName in new[] { "source", "navigate", "html", "refresh", "adapterInfo", "userAgent:get", "background:get" })
        if ((bool)requiresCore.Invoke(null, [commandName])!) throw new InvalidOperationException("MAUI WebView command unexpectedly requires WebView2 readiness: " + commandName);
    var ready = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
    ready.SetResult(true);
    wait.Invoke(null, [ready.Task, "script", false]);
    wait.Invoke(null, [new TaskCompletionSource<bool>().Task, "navigate", true]);
    try { wait.Invoke(null, [new TaskCompletionSource<bool>().Task, "script", true]); throw new InvalidOperationException("MAUI WebView readiness blocked the UI thread instead of returning a retry error."); }
    catch (TargetInvocationException exception) when (exception.InnerException is InvalidOperationException inner && inner.Message.Contains("retry this command after initialization", StringComparison.Ordinal)) { }
    var faultExpression = "_webViewReady.Task.GetAwaiter().GetResult();";
    if (!hostSource.Contains(faultExpression, StringComparison.Ordinal)) throw new InvalidOperationException("Production MAUI WebView readiness completion propagation was not found.");
    var faultProbeSource = "using System; using System.Threading.Tasks; public static class WebViewFaultProbe { public static void Read(Task<bool> readiness) { readiness.GetAwaiter().GetResult(); } }";
    var faultSyntax = CSharpSyntaxTree.ParseText(faultProbeSource);
    var faultCompilation = CSharpCompilation.Create("WebViewFaultProbe" + Guid.NewGuid().ToString("N"), [faultSyntax], readinessReferences,
        new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));
    using var faultImage = new MemoryStream();
    var faultEmit = faultCompilation.Emit(faultImage);
    if (!faultEmit.Success) throw new InvalidOperationException(string.Join(Environment.NewLine, faultEmit.Diagnostics));
    var faultRead = Assembly.Load(faultImage.ToArray()).GetType("WebViewFaultProbe")!.GetMethod("Read")!;
    var initializationFailureObserved = false;
    try { faultRead.Invoke(null, [Task.FromException<bool>(new InvalidOperationException("WebView2 initialization failed."))]); }
    catch (TargetInvocationException exception) when (exception.InnerException is InvalidOperationException) { initializationFailureObserved = true; }
    if (!initializationFailureObserved) throw new InvalidOperationException("MAUI WebView readiness did not propagate initialization failure.");
    var timeoutObserved = false;
    try { wait.Invoke(null, [new TaskCompletionSource<bool>().Task, "script", false]); }
    catch (TargetInvocationException exception) when (exception.InnerException is TimeoutException) { timeoutObserved = true; }
    if (!timeoutObserved) throw new InvalidOperationException("MAUI WebView readiness did not time out.");
    Console.WriteLine("AST_MAUI_WEBVIEW_READINESS_RUNTIME_OK");
    return;
}

if (args.Contains("--maui-webview-navigation-runtime-only"))
{
    var probeRoot = new DirectoryInfo(AppContext.BaseDirectory);
    while (probeRoot is not null && !File.Exists(Path.Combine(probeRoot.FullName, "AstCompileProbe.csproj"))) probeRoot = probeRoot.Parent;
    var repo = probeRoot?.Parent?.Parent ?? throw new InvalidOperationException("Repository root not found for MAUI WebView navigation check.");
    var host = File.ReadAllText(Path.Combine(repo.FullName, "src", "XPScript.Compiler", "MauiWindowsProgramSource.cs"));
    const string resolverSignature = "    private static string ResolveWebViewSource(string source, bool allowDocumentFilePath = false)";
    var resolverStart = host.IndexOf(resolverSignature, StringComparison.Ordinal);
    var resolverOpen = resolverStart < 0 ? -1 : host.IndexOf('{', resolverStart);
    var resolverDepth = 0;
    var resolverEnd = resolverOpen;
    for (; resolverEnd >= 0 && resolverEnd < host.Length; resolverEnd++)
    {
        if (host[resolverEnd] == '{') resolverDepth++;
        else if (host[resolverEnd] == '}' && --resolverDepth == 0) { resolverEnd++; break; }
    }
    if (resolverStart < 0 || resolverDepth != 0) throw new InvalidOperationException("Production MAUI WebView source resolver was not found or did not close.");
    var resolver = host[resolverStart..resolverEnd].Replace("private static string ResolveWebViewSource", "public static string ResolveWebViewSource", StringComparison.Ordinal);
    const string navigateArmStart = "                case \"navigate\":";
    const string htmlArmStart = "                case \"html\":";
    const string backArmStart = "                case \"back\":";
    const string refreshArmStart = "                case \"refresh\":";
    var commandStart = host.IndexOf("        public string Command(string command, string? argument)", resolverEnd, StringComparison.Ordinal);
    var sourceStart = host.IndexOf("                case \"source\":", commandStart, StringComparison.Ordinal);
    var navigateStart = host.IndexOf(navigateArmStart, commandStart, StringComparison.Ordinal);
    var htmlStart = host.IndexOf(htmlArmStart, navigateStart, StringComparison.Ordinal);
    var refreshStart = host.IndexOf(refreshArmStart, commandStart, StringComparison.Ordinal);
    var nextStart = host.IndexOf(backArmStart, htmlStart, StringComparison.Ordinal);
    if (commandStart < 0 || sourceStart < 0 || navigateStart <= sourceStart || htmlStart <= navigateStart || nextStart <= htmlStart || refreshStart <= nextStart)
        throw new InvalidOperationException("Production MAUI WebView navigate/HTML command arms were not found.");
    var sourceArm = host[sourceStart..navigateStart];
    var navigateArm = host[navigateStart..htmlStart];
    var htmlArm = host[htmlStart..nextStart];
    var forwardStart = host.IndexOf("                case \"forward\":", nextStart, StringComparison.Ordinal);
    var backEnd = host.IndexOf("\n                case \"forward\":", nextStart, StringComparison.Ordinal);
    var backArm = backEnd < 0 ? string.Empty : host[nextStart..backEnd];
    var canGoBackStart = host.IndexOf("                case \"cangoback\":", forwardStart, StringComparison.Ordinal);
    var forwardEnd = host.IndexOf("\n                case \"cangoback\":", forwardStart, StringComparison.Ordinal);
    var forwardArm = forwardStart < 0 || forwardEnd < 0 ? string.Empty : host[forwardStart..forwardEnd];
    var refreshArmEnd = host.IndexOf("                case \"stop\":", refreshStart, StringComparison.Ordinal);
    var refreshArm = host[refreshStart..refreshArmEnd];
    if (!sourceArm.Contains("_html.Length > 0 ? \"data:text/html,\" + Uri.EscapeDataString(_html) : _source", StringComparison.Ordinal) ||
        !navigateArm.Contains("_source = ResolveWebViewSource(argument ?? \"about:blank\", _allowDocumentFilePath); _html = string.Empty;", StringComparison.Ordinal) ||
        !navigateArm.Contains("_view.Source = new UrlWebViewSource { Url = _source }; return _source;", StringComparison.Ordinal) ||
        !htmlArm.Contains("_html = argument ?? string.Empty; _view.Source = new HtmlWebViewSource { Html = _html }; return \"true\";", StringComparison.Ordinal) ||
        !refreshArm.Contains("nativeView.CoreWebView2.Reload(); return \"true\";", StringComparison.Ordinal) ||
        !backArm.Contains("if (!core.CanGoBack) return \"false\"; core.GoBack(); return \"true\";", StringComparison.Ordinal) ||
        !forwardArm.Contains("if (!core.CanGoForward) return \"false\"; core.GoForward(); return \"true\";", StringComparison.Ordinal))
        throw new InvalidOperationException("Production MAUI WebView navigation or HTML source state transition changed unexpectedly.");
    var probeSource = "using System; using System.IO; using System.Linq; namespace Microsoft.UI.Xaml.Controls { public sealed class WebView2 { public global::Core? CoreWebView2 {get;set;} = new(); } } public sealed class Core { public bool CanGoBack {get;set;} public bool CanGoForward {get;set;} public int BackCalls; public int ForwardCalls; public int Reloads; public void GoBack()=>BackCalls++; public void GoForward()=>ForwardCalls++; public void Reload()=>Reloads++; public string ExecuteScriptAsync(string script)=>\"null\"; } public sealed class Handler { public Microsoft.UI.Xaml.Controls.WebView2? PlatformView {get;set;} = new(); } public sealed class UrlWebViewSource { public string Url {get;set;} = string.Empty; } public sealed class HtmlWebViewSource { public string Html {get;set;} = string.Empty; } public sealed class View { public object? Source {get;set;} public Handler? Handler {get;set;} = new(); public void Reload() {} } public sealed class Probe { " + resolver +
        " private readonly View _view = new(); private readonly Core _core = new(); private string _source; private string _html; private string _userAgent=string.Empty; private string _background=string.Empty; private readonly bool _allowDocumentFilePath; private string WithCoreWebView2(Func<Core,string> action)=>action(_core); private string ExecuteEditCommand(string command)=>\"true\"; public Probe(string source,string html,bool allowDocumentFilePath=false){_source=source;_html=html;_allowDocumentFilePath=allowDocumentFilePath;_view.Handler!.PlatformView!.CoreWebView2=_core;} public string Command(string command,string? argument){ switch(command.ToLowerInvariant()){ " + sourceArm + navigateArm + htmlArm + backArm + forwardArm + refreshArm + " default: throw new InvalidOperationException(); } } public string[] Verify(){ var initial=Command(\"source\",null); var http=Command(\"navigate\",\"https://example.test/a\"); var cleared=Command(\"source\",null)==http && _html.Length==0; var backUnavailable=Command(\"back\",null); _core.CanGoBack=true; var backSucceeded=Command(\"back\",null); _core.CanGoBack=false; var forwardUnavailable=Command(\"forward\",null); _core.CanGoForward=true; var forwardSucceeded=Command(\"forward\",null); var data=Command(\"navigate\",\"data:text/html,%3Cp%3Eok%3C/p%3E\"); var about=Command(\"navigate\",\"about:blank\"); var html=\"<html><meta charset='utf-8'><body>Résumé</body></html>\"; var htmlResult=Command(\"html\",html); var htmlSource=Command(\"source\",null); var htmlStored=htmlSource==\"data:text/html,\"+Uri.EscapeDataString(html) && _html==html && _view.Source is HtmlWebViewSource document && document.Html==html; var blank=Command(\"navigate\",null); var refreshResult=Command(\"refresh\",null); var refreshCount=_core.Reloads; var httpsRejected=false; try{Command(\"navigate\",\"javascript:alert(1)\");}catch(InvalidOperationException){httpsRejected=true;} var traversalRejected=false; try{Command(\"navigate\",\"../outside.html\");}catch(InvalidOperationException){traversalRejected=true;} return new[]{initial,http,cleared.ToString(),backUnavailable,backSucceeded,forwardUnavailable,forwardSucceeded,_core.BackCalls.ToString(),_core.ForwardCalls.ToString(),data,about,htmlResult,htmlStored.ToString(),blank,refreshResult,refreshCount.ToString(),httpsRejected.ToString(),traversalRejected.ToString()}; } }";
    var syntax = CSharpSyntaxTree.ParseText(probeSource);
    var navigationReferences = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator).Select(path => MetadataReference.CreateFromFile(path));
    var navigationCompilation = CSharpCompilation.Create("MauiWebViewNavigationProbe" + Guid.NewGuid().ToString("N"), [syntax], navigationReferences, new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));
    using var image = new MemoryStream();
    var emitted = navigationCompilation.Emit(image);
    if (!emitted.Success) throw new InvalidOperationException(string.Join(Environment.NewLine, emitted.Diagnostics) + Environment.NewLine + probeSource);
    var probe = Assembly.Load(image.ToArray()).GetType("Probe")!;
    var values = (string[])probe.GetMethod("Verify")!.Invoke(Activator.CreateInstance(probe, "about:blank", string.Empty, false), null)!;
    if (values[0] != "about:blank" || values[1] != "https://example.test/a" || values[2] != "True" || values[3] != "false" || values[4] != "true" || values[5] != "false" || values[6] != "true" || values[7] != "1" || values[8] != "1" || values[9] != "data:text/html,%3Cp%3Eok%3C/p%3E" || values[10] != "about:blank" || values[11] != "true" || values[12] != "True" || values[13] != "about:blank" || values[14] != "true" || values[15] != "1" || values[16] != "True" || values[17] != "True")
        throw new InvalidOperationException("MAUI WebView production navigation/HTML behavior failed: " + string.Join(" | ", values));
    var resolve = probe.GetMethod("ResolveWebViewSource")!;
    var command = probe.GetMethod("Command")!;
    var assetName = "maui-webview-resolve-probe-" + Guid.NewGuid().ToString("N") + ".html";
    var assetPath = Path.Combine(AppContext.BaseDirectory, assetName);
    File.WriteAllText(assetPath, "<p>local</p>");
    try
    {
        var local = (string)resolve.Invoke(null, [assetName, false])!;
        if (!local.StartsWith(new Uri(AppContext.BaseDirectory).AbsoluteUri, StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException("MAUI relative WebView asset did not resolve inside the application directory.");
        try { resolve.Invoke(null, ["missing-maui-webview-asset.html", false]); throw new InvalidOperationException("MAUI WebView source resolver accepted a missing local asset."); }
        catch (TargetInvocationException exception) when (exception.InnerException is FileNotFoundException) { }
        var documentName = "maui-document-viewer-navigation-probe-" + Guid.NewGuid().ToString("N") + ".pdf";
        File.WriteAllBytes(Path.Combine(AppContext.BaseDirectory, documentName), System.Text.Encoding.ASCII.GetBytes("%PDF-1.7"));
        try
        {
            var documentProbe = Activator.CreateInstance(probe, "about:blank", string.Empty, true)!;
            var documentSource = (string)command.Invoke(documentProbe, ["navigate", documentName])!;
            var expectedDocument = new Uri(Path.Combine(AppContext.BaseDirectory, documentName)).AbsoluteUri;
            if (documentSource != expectedDocument) throw new InvalidOperationException("MAUI UIDocumentViewer reactive navigation did not resolve its local document path.");
            var traversalRejected = false;
            try { command.Invoke(documentProbe, ["navigate", "../outside.pdf"]); }
            catch (TargetInvocationException exception) when (exception.InnerException is InvalidOperationException) { traversalRejected = true; }
            if (!traversalRejected) throw new InvalidOperationException("MAUI UIDocumentViewer reactive navigation accepted parent traversal.");
        }
        finally { File.Delete(Path.Combine(AppContext.BaseDirectory, documentName)); }
    }
    finally { File.Delete(assetPath); }
    Console.WriteLine("AST_MAUI_WEBVIEW_NAVIGATION_HTML_RUNTIME_OK");
    return;
}

if (args.Contains("--maui-webview-settings-runtime-only"))
{
    var probeRoot = new DirectoryInfo(AppContext.BaseDirectory);
    while (probeRoot is not null && !File.Exists(Path.Combine(probeRoot.FullName, "AstCompileProbe.csproj"))) probeRoot = probeRoot.Parent;
    var repo = probeRoot?.Parent?.Parent ?? throw new InvalidOperationException("Repository root not found for MAUI WebView settings check.");
    var hostSource = File.ReadAllText(Path.Combine(repo.FullName, "src", "XPScript.Compiler", "MauiWindowsProgramSource.cs"));
    var hostStart = hostSource.IndexOf("    private sealed class MauiWebViewControl", StringComparison.Ordinal);
    var hostEnd = hostSource.IndexOf("\n    private sealed class MauiMediaControl", hostStart, StringComparison.Ordinal);
    if (hostStart < 0 || hostEnd < 0) throw new InvalidOperationException("Production MAUI WebView control was not found.");
    var classSource = hostSource[hostStart..hostEnd];
    const string normalizeScriptSignature = "        internal static string NormalizeScriptResult(string? jsonResult)";
    var normalizeScriptStart = classSource.IndexOf(normalizeScriptSignature, StringComparison.Ordinal);
    var normalizeScriptOpen = normalizeScriptStart < 0 ? -1 : classSource.IndexOf('{', normalizeScriptStart);
    var normalizeScriptDepth = 0;
    var normalizeScriptEnd = normalizeScriptOpen;
    for (; normalizeScriptEnd >= 0 && normalizeScriptEnd < classSource.Length; normalizeScriptEnd++)
    {
        if (classSource[normalizeScriptEnd] == '{') normalizeScriptDepth++;
        else if (classSource[normalizeScriptEnd] == '}' && --normalizeScriptDepth == 0) { normalizeScriptEnd++; break; }
    }
    if (normalizeScriptStart < 0 || normalizeScriptDepth != 0) throw new InvalidOperationException("Production MAUI WebView script result normalizer was not found or did not close.");
    var normalizeScriptMethod = classSource[normalizeScriptStart..normalizeScriptEnd]
        .Replace("internal static string NormalizeScriptResult", "public static string NormalizeScriptResult", StringComparison.Ordinal);
    const string editSignature = "        private string ExecuteEditCommand(string command) => WithCoreWebView2(core =>";
    var editStart = classSource.IndexOf(editSignature, StringComparison.Ordinal);
    var editEnd = editStart < 0 ? -1 : classSource.IndexOf("\n        internal static string PreparePrintPdfPath", editStart, StringComparison.Ordinal);
    if (editStart < 0 || editEnd < 0) throw new InvalidOperationException("Production MAUI WebView edit command helper was not found or did not close.");
    var editHelper = classSource[editStart..editEnd].Replace("private string ExecuteEditCommand", "public string ExecuteEditCommand", StringComparison.Ordinal)
        .Replace(classSource[normalizeScriptStart..normalizeScriptEnd], string.Empty, StringComparison.Ordinal);
    var commandStart = classSource.IndexOf("        public string Command(string command, string? argument)", StringComparison.Ordinal);
    var commandOpen = commandStart < 0 ? -1 : classSource.IndexOf('{', commandStart);
    var depth = 0;
    var commandEnd = commandOpen;
    for (; commandEnd >= 0 && commandEnd < classSource.Length; commandEnd++)
    {
        if (classSource[commandEnd] == '{') depth++;
        else if (classSource[commandEnd] == '}' && --depth == 0) { commandEnd++; break; }
    }
    if (commandStart < 0 || depth != 0) throw new InvalidOperationException("Production MAUI WebView command switch was not found or did not close.");
    var command = classSource[commandStart..commandEnd];
    if (!command.Contains("case \"script\":", StringComparison.Ordinal) || !command.Contains("return ExecuteScriptAsync(argument ?? string.Empty).GetAwaiter().GetResult();", StringComparison.Ordinal) ||
        !classSource.Contains("return NormalizeScriptResult(await nativeView.CoreWebView2.ExecuteScriptAsync(script));", StringComparison.Ordinal))
        throw new InvalidOperationException("MAUI WebView script command does not normalize the WebView2 JSON result before returning it.");
    const string printPathSignature = "        internal static string PreparePrintPdfPath(string? path)";
    var printPathStart = classSource.IndexOf(printPathSignature, StringComparison.Ordinal);
    var printPathOpen = printPathStart < 0 ? -1 : classSource.IndexOf('{', printPathStart);
    var printPathDepth = 0;
    var printPathEnd = printPathOpen;
    for (; printPathEnd >= 0 && printPathEnd < classSource.Length; printPathEnd++)
    {
        if (classSource[printPathEnd] == '{') printPathDepth++;
        else if (classSource[printPathEnd] == '}' && --printPathDepth == 0) { printPathEnd++; break; }
    }
    if (printPathStart < 0 || printPathDepth != 0) throw new InvalidOperationException("Production MAUI WebView PDF path helper was not found or did not close.");
    var printPathHelper = classSource[printPathStart..printPathEnd].Replace("internal static string PreparePrintPdfPath", "public static string PreparePrintPdfPath", StringComparison.Ordinal);
    var settingsCases = new[] { "case \"useragent:get\":", "case \"useragent:set\":", "case \"background:get\":", "case \"background:set\":" }
        .Select(marker =>
        {
            var start = command.IndexOf(marker, StringComparison.Ordinal);
            var nextCase = command.IndexOf("\n                case ", start + marker.Length, StringComparison.Ordinal);
            var defaultCase = command.IndexOf("\n                default:", start + marker.Length, StringComparison.Ordinal);
            var end = nextCase < 0 ? defaultCase : defaultCase < 0 ? nextCase : Math.Min(nextCase, defaultCase);
            if (start < 0 || end < 0) throw new InvalidOperationException("MAUI WebView settings switch arm missing: " + marker);
            return command[start..end].Trim();
        }).ToArray();
    var probeSource = "using System; using System.IO; using System.Text.Json; using System.Threading.Tasks; public sealed class Core { public string LastScript=string.Empty; public Task<string> ExecuteScriptAsync(string script){LastScript=script;return Task.FromResult(\"false\");} } public sealed class Probe { " + normalizeScriptMethod + " " + printPathHelper + " " + editHelper + " private readonly Core _core=new(); private string WithCoreWebView2(Func<Core,string> action)=>action(_core); private string _userAgent=\"initial-agent\"; private string _background=\"#FFFFFF\"; private string BackgroundColor=\"#FFFFFF\"; private static class Color { public static bool TryParse(string value,out string parsed){ parsed=value; return value.StartsWith(\"#\",StringComparison.Ordinal) && value.Length is 7 or 9; } } private void ApplyUserAgent(){} public string Command(string command,string? argument){ switch(command){ " +
        string.Join(" ", settingsCases) + " default: return \"unsupported\"; } } " +
        @"public string[] Verify(){ var initialAgent=Command(""useragent:get"",null); var setAgent=Command(""useragent:set"",""agent-test""); var clearedAgent=Command(""useragent:set"",null); var initialBackground=Command(""background:get"",null); var setBackground=Command(""background:set"",""#123456""); var appliedBackground=BackgroundColor; var invalidRejected=false; try { Command(""background:set"",""not-a-color""); } catch (ArgumentException) { invalidRejected=true; } var keptBackground=BackgroundColor; var clearedBackground=Command(""background:set"",null); var editResults=new[]{ExecuteEditCommand(""copy""),ExecuteEditCommand(""cut""),ExecuteEditCommand(""paste""),ExecuteEditCommand(""selectAll""),ExecuteEditCommand(""undo""),ExecuteEditCommand(""redo"")}; var editCalls=String.Join(""|"",editResults)+""|""+_core.LastScript; var root=Path.Combine(Path.GetTempPath(),""xps-maui-pdf-probe-""+Guid.NewGuid().ToString(""N"")); var nested=Path.Combine(root,""missing"",""nested"",""out.pdf""); var pdfPath=PreparePrintPdfPath(nested); var directoryCreated=Directory.Exists(Path.GetDirectoryName(pdfPath)); Directory.Delete(root,true); var blankRejected=false; try { PreparePrintPdfPath(string.Empty); } catch (ArgumentException) { blankRejected=true; } return new[]{initialAgent,setAgent,clearedAgent,initialBackground,setBackground,appliedBackground,invalidRejected.ToString(),keptBackground,clearedBackground,Command(""background:get"",null),String.Join(""|"",editResults),_core.LastScript,pdfPath,directoryCreated.ToString(),blankRejected.ToString()}; } }";
    var syntax = CSharpSyntaxTree.ParseText(probeSource);
    var settingsReferences = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator).Select(path => MetadataReference.CreateFromFile(path));
    var settingsCompilation = CSharpCompilation.Create("MauiWebViewSettingsProbe" + Guid.NewGuid().ToString("N"), [syntax], settingsReferences, new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));
    using var image = new MemoryStream();
    var settingsEmit = settingsCompilation.Emit(image);
    if (!settingsEmit.Success) throw new InvalidOperationException(string.Join(Environment.NewLine, settingsEmit.Diagnostics) + Environment.NewLine + probeSource);
    var probeType = Assembly.Load(image.ToArray()).GetType("Probe")!;
    var values = (string[])probeType.GetMethod("Verify")!.Invoke(Activator.CreateInstance(probeType), null)!;
    var expectedPdfPath = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "xps-maui-pdf-probe-placeholder", "missing", "nested", "out.pdf"));
    if (!values.Take(10).SequenceEqual(["initial-agent", "agent-test", "", "#FFFFFF", "#123456", "#123456", "True", "#123456", "#123456", "#123456"]) ||
        values[10] != "true|true|true|true|true|true" || values[11] != "document.execCommand(\"redo\")" ||
        !values[12].EndsWith(Path.Combine("missing", "nested", "out.pdf"), StringComparison.OrdinalIgnoreCase) || values[13] != "True" || values[14] != "True")
        throw new InvalidOperationException("MAUI WebView settings commands changed semantics: " + string.Join("|", values));
    var normalizeScriptResult = probeType.GetMethod("NormalizeScriptResult")!;
    var scriptResults = new[]
    {
        ("\"First document\"", "First document"),
        ("true", "true"),
        ("false", "false"),
        ("42", "42"),
        ("{\"title\":\"First document\"}", "{\"title\":\"First document\"}"),
        ("null", ""),
        ("undefined", "undefined"),
        ("", "")
    };
    foreach (var (jsonResult, expectedResult) in scriptResults)
    {
        var actualResult = (string)normalizeScriptResult.Invoke(null, [jsonResult])!;
        if (actualResult != expectedResult)
            throw new InvalidOperationException($"MAUI WebView InvokeScript result normalization changed for {jsonResult}: '{actualResult}' expected '{expectedResult}'.");
    }
    var pdfArmStart = command.IndexOf("                case \"pdf\":", StringComparison.Ordinal);
    var pdfArmEnd = command.IndexOf("\n                case \"cookies:get\":", pdfArmStart, StringComparison.Ordinal);
    if (pdfArmStart < 0 || pdfArmEnd <= pdfArmStart) throw new InvalidOperationException("Production MAUI WebView PDF command arm was not found.");
    var pdfArm = command[pdfArmStart..pdfArmEnd];
    var pdfProbeSource = "using System; using System.IO; using System.Threading.Tasks; namespace Microsoft.Web.WebView2.Core { public sealed class CoreWebView2PrintSettings {} public sealed class CoreWebView2Environment { public int SettingsCreated; public CoreWebView2PrintSettings CreatePrintSettings(){SettingsCreated++;return new();} } public sealed class CoreWebView2 { public CoreWebView2Environment Environment=new(); public string LastPath=string.Empty; public int PrintCalls; public bool PrintResult=true; public Task<bool> PrintToPdfAsync(string path,CoreWebView2PrintSettings settings){PrintCalls++;LastPath=path;return Task.FromResult(PrintResult);} } } public sealed class Probe { private readonly Microsoft.Web.WebView2.Core.CoreWebView2 _core=new(); private string WithCoreWebView2(Func<Microsoft.Web.WebView2.Core.CoreWebView2,string> action)=>action(_core); " + printPathHelper + " public string Command(string command,string? argument){switch(command){" + pdfArm + " default:throw new NotSupportedException();}} public static string[] Verify(){var probe=new Probe();var root=Path.Combine(Path.GetTempPath(),\"maui-print-pdf-\"+Guid.NewGuid().ToString(\"N\"));var target=Path.Combine(root,\"nested\",\"result.pdf\");var result=probe.Command(\"pdf\",target);var success=result==Path.GetFullPath(target)&&probe._core.LastPath==Path.GetFullPath(target)&&probe._core.PrintCalls==1&&probe._core.Environment.SettingsCreated==1&&Directory.Exists(Path.GetDirectoryName(target));Directory.Delete(root,true);probe._core.PrintResult=false;var failure=false;try{probe.Command(\"pdf\",Path.Combine(Path.GetTempPath(),\"maui-print-fail-\"+Guid.NewGuid().ToString(\"N\"),\"result.pdf\"));}catch(IOException exception) when(exception.Message.Contains(\"did not write\",StringComparison.Ordinal)){failure=true;}var empty=false;try{probe.Command(\"pdf\",string.Empty);}catch(ArgumentException){empty=true;}return new[]{success.ToString(),failure.ToString(),empty.ToString()};}}";
    var pdfCommandSyntax = CSharpSyntaxTree.ParseText(pdfProbeSource);
    var pdfCommandReferences = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator).Select(path => MetadataReference.CreateFromFile(path));
    var pdfCommandCompilation = CSharpCompilation.Create("MauiWebViewPdfCommandProbe" + Guid.NewGuid().ToString("N"), [pdfCommandSyntax], pdfCommandReferences, new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));
    using var pdfCommandImage = new MemoryStream();
    var pdfCommandEmit = pdfCommandCompilation.Emit(pdfCommandImage);
    if (!pdfCommandEmit.Success) throw new InvalidOperationException(string.Join(Environment.NewLine, pdfCommandEmit.Diagnostics));
    var pdfCommandResults = (string[])Assembly.Load(pdfCommandImage.ToArray()).GetType("Probe")!.GetMethod("Verify")!.Invoke(null, null)!;
    if (!pdfCommandResults.SequenceEqual(["True", "True", "True"])) throw new InvalidOperationException("MAUI WebView PDF command path, settings, or failure behavior changed: " + string.Join("|", pdfCommandResults));
    Console.WriteLine("AST_MAUI_WEBVIEW_PDF_COMMAND_RUNTIME_OK");
    Console.WriteLine("AST_MAUI_WEBVIEW_SCRIPT_RESULT_NORMALIZATION_OK");
    Console.WriteLine("AST_MAUI_WEBVIEW_SETTINGS_RUNTIME_OK");
    return;
}

if (args.Contains("--maui-media-source-runtime-only"))
{
    var probeRoot = new DirectoryInfo(AppContext.BaseDirectory);
    while (probeRoot is not null && !File.Exists(Path.Combine(probeRoot.FullName, "AstCompileProbe.csproj"))) probeRoot = probeRoot.Parent;
    var repo = probeRoot?.Parent?.Parent ?? throw new InvalidOperationException("Repository root not found for MAUI media source check.");
    var hostSource = File.ReadAllText(Path.Combine(repo.FullName, "src", "XPScript.Compiler", "MauiWindowsProgramSource.cs"));
    const string methodSignature = "        private static string ResolveMediaSource(string source, string type)";
    var methodStart = hostSource.IndexOf(methodSignature, StringComparison.Ordinal);
    var methodEnd = hostSource.IndexOf("\n        }", methodStart, StringComparison.Ordinal) + "\n        }".Length;
    if (methodStart < 0 || methodEnd <= methodStart) throw new InvalidOperationException("Production MAUI media source resolver was not found.");
    var resolverMethod = hostSource[methodStart..methodEnd].Replace("private static string ResolveMediaSource", "public static string ResolveMediaSource", StringComparison.Ordinal);
    var probeSource = "using System; using System.IO; using System.Linq; public static class MauiMediaSourceProbe { " + resolverMethod + " }";
    var syntax = CSharpSyntaxTree.ParseText(probeSource);
    var mediaReferences = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator).Select(path => MetadataReference.CreateFromFile(path));
    var mediaCompilation = CSharpCompilation.Create("MauiMediaSourceProbe" + Guid.NewGuid().ToString("N"), [syntax], mediaReferences,
        new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));
    using var image = new MemoryStream();
    var emitted = mediaCompilation.Emit(image);
    if (!emitted.Success) throw new InvalidOperationException(string.Join(Environment.NewLine, emitted.Diagnostics));
    var resolver = Assembly.Load(image.ToArray()).GetType("MauiMediaSourceProbe")!.GetMethod("ResolveMediaSource")!;
    string Resolve(string source, string type) => (string)resolver.Invoke(null, [source, type])!;
    void ExpectFailure(string source, string type, Type expected)
    {
        try { _ = Resolve(source, type); }
        catch (TargetInvocationException exception) when (expected.IsInstanceOfType(exception.InnerException)) { return; }
        throw new InvalidOperationException($"MAUI media source resolver accepted/reported the wrong error for '{source}' as {type}.");
    }
    var file = Path.Combine(Path.GetTempPath(), "xps-maui-media-probe-" + Guid.NewGuid().ToString("N") + ".mp3");
    try
    {
        File.WriteAllBytes(file, [0x49, 0x44, 0x33]);
        if (Resolve("https://example.test/clip.mp3", "Audio") != "https://example.test/clip.mp3" ||
            Resolve("data:audio/mpeg;base64,SUQz", "Audio") != "data:audio/mpeg;base64,SUQz" ||
            Resolve(new Uri(file).AbsoluteUri, "Audio") != new Uri(file).AbsoluteUri)
            throw new InvalidOperationException("MAUI media resolver changed a valid HTTP, matching data URI, or absolute local asset.");
        ExpectFailure("data:video/mp4;base64,AAAA", "Audio", typeof(InvalidOperationException));
        ExpectFailure("data:audio/mpeg;base64,SUQz", "Video", typeof(InvalidOperationException));
        ExpectFailure("../outside.mp3", "Audio", typeof(InvalidOperationException));
        ExpectFailure("javascript:alert(1)", "Audio", typeof(InvalidOperationException));
        ExpectFailure(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"), "missing.mp3"), "Audio", typeof(FileNotFoundException));
    }
    finally { try { File.Delete(file); } catch { } }
    Console.WriteLine("AST_MAUI_MEDIA_SOURCE_RUNTIME_OK");
    return;
}

if (args.Contains("--maui-image-source-runtime-only"))
{
    var probeRoot = new DirectoryInfo(AppContext.BaseDirectory);
    while (probeRoot is not null && !File.Exists(Path.Combine(probeRoot.FullName, "AstCompileProbe.csproj"))) probeRoot = probeRoot.Parent;
    var repo = probeRoot?.Parent?.Parent ?? throw new InvalidOperationException("Repository root not found for MAUI image-source regression.");
    var host = File.ReadAllText(Path.Combine(repo.FullName, "src", "XPScript.Compiler", "MauiWindowsProgramSource.cs"));
    const string resolverSignature = "    private static byte[] ReadImageBytes(string source, string certificateValidation = \"Strict\")";
    var resolverStart = host.IndexOf(resolverSignature, StringComparison.Ordinal);
    var resolverOpen = resolverStart < 0 ? -1 : host.IndexOf('{', resolverStart);
    var depth = 0;
    var resolverEnd = resolverOpen;
    for (; resolverEnd >= 0 && resolverEnd < host.Length; resolverEnd++)
    {
        if (host[resolverEnd] == '{') depth++;
        else if (host[resolverEnd] == '}' && --depth == 0) { resolverEnd++; break; }
    }
    const string pathSignature = "    private static string ResolveImagePath(string source)";
    var pathStart = host.IndexOf(pathSignature, StringComparison.Ordinal);
    var pathOpen = pathStart < 0 ? -1 : host.IndexOf('{', pathStart);
    depth = 0;
    var pathEnd = pathOpen;
    for (; pathEnd >= 0 && pathEnd < host.Length; pathEnd++)
    {
        if (host[pathEnd] == '{') depth++;
        else if (host[pathEnd] == '}' && --depth == 0) { pathEnd++; break; }
    }
    if (resolverStart < 0 || resolverEnd <= resolverStart || pathStart < 0 || pathEnd <= pathStart)
        throw new InvalidOperationException("Production MAUI UIImage byte/path resolver methods were not found.");
    var resolver = host[resolverStart..resolverEnd].Replace("private static byte[] ReadImageBytes", "public static byte[] ReadImageBytes", StringComparison.Ordinal);
    var pathResolver = host[pathStart..pathEnd].Replace("private static string ResolveImagePath", "public static string ResolveImagePath", StringComparison.Ordinal);
    string ExtractMethod(string signature, string oldName, string newName)
    {
        var start = host.IndexOf(signature, StringComparison.Ordinal);
        var open = start < 0 ? -1 : host.IndexOf('{', start);
        var methodDepth = 0;
        var end = open;
        for (; end >= 0 && end < host.Length; end++)
        {
            if (host[end] == '{') methodDepth++;
            else if (host[end] == '}' && --methodDepth == 0) { end++; break; }
        }
        if (start < 0 || end <= start) throw new InvalidOperationException("Production image helper was not found: " + signature);
        return host[start..end].Replace(oldName, newName, StringComparison.Ordinal);
    }
    var httpClient = ExtractMethod("    private static HttpClient CreateImageHttpClient(", "private static HttpClient CreateImageHttpClient", "public static HttpClient CreateImageHttpClient");
    var linkCheck = ExtractMethod("    private static void EnsureNoLinkedImagePathSegment(", "private static void EnsureNoLinkedImagePathSegment", "public static void EnsureNoLinkedImagePathSegment");
    var sizeCheck = ExtractMethod("    private static void ValidateImageSize(", "private static void ValidateImageSize", "public static void ValidateImageSize");
    var probeSource = "using System; using System.IO; using System.Linq; using System.Net.Http; public static class MauiImageSourceProbe { private const int MaximumImageBytes=32*1024*1024; " +
        pathResolver + linkCheck + sizeCheck + httpClient + resolver + " }";
    var syntax = CSharpSyntaxTree.ParseText(probeSource);
    var imageProbeReferences = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator).Select(path => MetadataReference.CreateFromFile(path));
    var imageProbeCompilation = CSharpCompilation.Create("MauiImageSourceProbe" + Guid.NewGuid().ToString("N"), [syntax], imageProbeReferences, new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));
    using var image = new MemoryStream();
    var imageProbeEmit = imageProbeCompilation.Emit(image);
    if (!imageProbeEmit.Success) throw new InvalidOperationException(string.Join(Environment.NewLine, imageProbeEmit.Diagnostics));
    var type = Assembly.Load(image.ToArray()).GetType("MauiImageSourceProbe")!;
    var read = type.GetMethod("ReadImageBytes")!;
    var resolvePath = type.GetMethod("ResolveImagePath")!;
    var probeId = "xps-maui-image-probe-" + Guid.NewGuid().ToString("N");
    var app = Path.Combine(AppContext.BaseDirectory, probeId);
    var sibling = app + "Sibling";
    var root = Path.Combine(Path.GetTempPath(), probeId, "working");
    Directory.CreateDirectory(app);
    Directory.CreateDirectory(sibling);
    Directory.CreateDirectory(root);
    var asset = Path.Combine(app, "one.png");
    var siblingAsset = Path.Combine(sibling, "outside.png");
    var bytes = new byte[] { 137, 80, 78, 71, 13, 10, 26, 10, 1 };
    File.WriteAllBytes(asset, bytes);
    File.WriteAllBytes(siblingAsset, bytes);
    object? Invoke(MethodInfo method, params object?[] values)
    {
        try { return method.Invoke(null, values); }
        catch (TargetInvocationException exception) when (exception.InnerException is not null) { throw exception.InnerException; }
    }
    void ExpectFailure(Action action, Type expected)
    {
        try { action(); }
        catch (Exception exception) when (expected.IsInstanceOfType(exception)) { return; }
        throw new InvalidOperationException("MAUI UIImage accepted invalid source or failed with the wrong exception.");
    }
    try
    {
        var savedBase = AppContext.BaseDirectory;
        var savedCurrent = Environment.CurrentDirectory;
        try
        {
            Environment.CurrentDirectory = root;
            var dataUri = "data:image/png;base64," + Convert.ToBase64String(bytes);
            var resolvedData = (byte[])Invoke(read, dataUri, "Strict")!;
            if (!resolvedData.SequenceEqual(bytes) || !((string)Invoke(resolvePath, probeId + "/one.png")!).Equals(asset, OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal))
                throw new InvalidOperationException("MAUI UIImage changed valid data URI bytes or failed to resolve an app-local assets path.");
            var workingAsset = Path.Combine(root, "working-only.png");
            File.WriteAllBytes(workingAsset, bytes);
            if (!((string)Invoke(resolvePath, "working-only.png")!).Equals(workingAsset, OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal))
                throw new InvalidOperationException("MAUI UIImage did not preserve the working-directory fallback.");
            if (((byte[])Invoke(read, Path.GetFullPath(asset), "Strict")!).Length != bytes.Length)
                throw new InvalidOperationException("MAUI UIImage did not read an absolute local asset.");
            ExpectFailure(() => Invoke(resolvePath, "../escape.png"), typeof(InvalidOperationException));
            ExpectFailure(() => Invoke(type.GetMethod("EnsureNoLinkedImagePathSegment")!, app, siblingAsset), typeof(InvalidOperationException));
            ExpectFailure(() => Invoke(read, "missing.png", "Strict"), typeof(FileNotFoundException));
            ExpectFailure(() => Invoke(read, "javascript:alert(1)", "Strict"), typeof(FileNotFoundException));
            var oversizedData = "data:image/png;base64," + Convert.ToBase64String(new byte[32 * 1024 * 1024 + 1]);
            ExpectFailure(() => Invoke(read, oversizedData, "Strict"), typeof(InvalidOperationException));
            var link = Path.Combine(app, "linked.png");
            try
            {
                File.CreateSymbolicLink(link, asset);
                ExpectFailure(() => Invoke(read, link, "Strict"), typeof(InvalidOperationException));
                var outsideLink = Path.Combine(root, "working-link.png");
                File.CreateSymbolicLink(outsideLink, asset);
                ExpectFailure(() => Invoke(read, "working-link.png", "Strict"), typeof(InvalidOperationException));
            }
            catch (UnauthorizedAccessException) { }
            catch (IOException exception) when (exception.Message.Contains("required privilege", StringComparison.OrdinalIgnoreCase)) { }
            catch (PlatformNotSupportedException) { }
        }
        finally { Environment.CurrentDirectory = savedCurrent; }
    }
    finally
    {
        try { Directory.Delete(Path.Combine(AppContext.BaseDirectory, probeId), true); } catch { }
        try { Directory.Delete(Path.GetDirectoryName(root)!, true); } catch { }
    }
    Console.WriteLine("AST_MAUI_IMAGE_SOURCE_SIZE_PATH_POLICY_RUNTIME_OK");
    return;
}

if (args.Contains("--maui-media-html-runtime-only"))
{
    var probeRoot = new DirectoryInfo(AppContext.BaseDirectory);
    while (probeRoot is not null && !File.Exists(Path.Combine(probeRoot.FullName, "AstCompileProbe.csproj"))) probeRoot = probeRoot.Parent;
    var repo = probeRoot?.Parent?.Parent ?? throw new InvalidOperationException("Repository root not found for MAUI media HTML check.");
    var host = File.ReadAllText(Path.Combine(repo.FullName, "src", "XPScript.Compiler", "MauiWindowsProgramSource.cs"));
    const string classSignature = "    private sealed class MauiMediaControl : ContentView";
    var classStart = host.IndexOf(classSignature, StringComparison.Ordinal);
    var classOpen = host.IndexOf('{', classStart);
    var depth = 0;
    var classEnd = classOpen;
    for (; classEnd < host.Length; classEnd++)
    {
        if (host[classEnd] == '{') depth++;
        else if (host[classEnd] == '}' && --depth == 0) { classEnd++; break; }
    }
    if (classStart < 0 || depth != 0) throw new InvalidOperationException("Production MAUI media control class was not found.");
    var mediaClass = host[classStart..classEnd];
    var sharedMediaRuntimeSource = File.ReadAllText(Path.Combine(repo.FullName, "src", "XPScript.Compiler", "UIExtensionRuntimeSource.cs"));
    var mediaRuntimeStart = sharedMediaRuntimeSource.IndexOf("public long PlaybackPosition", StringComparison.Ordinal);
    var mediaRuntimeEnd = sharedMediaRuntimeSource.IndexOf("public double Value", mediaRuntimeStart, StringComparison.Ordinal);
    if (mediaRuntimeStart < 0 || mediaRuntimeEnd <= mediaRuntimeStart) throw new InvalidOperationException("Shared UIAudio/UIVideo runtime surface was not found.");
    var mediaRuntime = sharedMediaRuntimeSource[mediaRuntimeStart..mediaRuntimeEnd];
    foreach (var runtimeContract in new[]
    {
        "public long PlaybackPosition",
        "public long PositionMilliseconds { get => PlaybackPosition; set => PlaybackPosition = value; }",
        "public long Duration",
        "public double Volume",
        "public bool AutoPlay",
        "public bool Loop",
        "public bool Muted",
        "public double PlaybackRate",
        "public bool IsPlaying",
        "public void Play()",
        "public void Pause()",
        "TryDesktopMediaCommand(\"position\"",
        "TryDesktopMediaCommand(\"play\"",
        "TryDesktopMediaCommand(\"pause\""
    })
        if (!mediaRuntime.Contains(runtimeContract, StringComparison.Ordinal)) throw new InvalidOperationException("Shared media property/method is missing or no longer routed to the live host: " + runtimeContract);
    if (!host.Contains("public static string MediaCommand(string instanceId, string fieldName, string command, string? argument)", StringComparison.Ordinal) ||
        !host.Contains("MainThread.InvokeOnMainThreadAsync(() => view.Command(command, argument)).GetAwaiter().GetResult();", StringComparison.Ordinal))
        throw new InvalidOperationException("MAUI media commands are not exposed through the UI-thread host bridge.");
    var sourceCommandStart = mediaClass.IndexOf("                case \"source\":", StringComparison.Ordinal);
    var sourceCommandEnd = mediaClass.IndexOf("                case \"play\":", sourceCommandStart, StringComparison.Ordinal);
    if (sourceCommandStart < 0 || sourceCommandEnd <= sourceCommandStart) throw new InvalidOperationException("Production MAUI media source command arm was not found.");
    var sourceCommandArm = mediaClass[sourceCommandStart..sourceCommandEnd];
    foreach (var reset in new[] { "_position = 0;", "_duration = 0;", "_isPlaying = false;" })
        if (!sourceCommandArm.Contains(reset, StringComparison.Ordinal)) throw new InvalidOperationException("MAUI media source replacement does not clear cached state: " + reset);
    var sourceCommandProbeSource = "using System; public sealed class HtmlWebViewSource { public string Html { get; set; } = string.Empty; } public sealed class WebView { public object? Source { get; set; } } public sealed class Field { public string Type { get; set; } = \"Audio\"; } public sealed class Probe { private string _source=\"old\"; private bool _ready=true; private long _position=1250; private long _duration=9000; private bool _isPlaying=true; private readonly string _tag=\"audio\"; private readonly WebView _view=new(); private readonly Field _field=new(); private static string ResolveMediaSource(string source,string type)=>source; private string BuildHtml()=>\"<html></html>\"; public string Command(string command,string? argument) { switch(command) { " + sourceCommandArm + " default: return string.Empty; } } public string Verify() { Command(\"source\",\"new-source\"); return _source+\"|\"+_ready+\"|\"+_position+\"|\"+_duration+\"|\"+_isPlaying; } }";
    var sourceCommandSyntax = CSharpSyntaxTree.ParseText(sourceCommandProbeSource);
    var sourceCommandReferences = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator).Select(path => MetadataReference.CreateFromFile(path));
    var sourceCommandCompilation = CSharpCompilation.Create("MauiMediaSourceCommandProbe" + Guid.NewGuid().ToString("N"), [sourceCommandSyntax], sourceCommandReferences,
        new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));
    using var sourceCommandImage = new MemoryStream();
    var sourceCommandEmit = sourceCommandCompilation.Emit(sourceCommandImage);
    if (!sourceCommandEmit.Success) throw new InvalidOperationException(string.Join(Environment.NewLine, sourceCommandEmit.Diagnostics));
    var sourceCommandAssembly = Assembly.Load(sourceCommandImage.ToArray());
    var sourceCommandType = sourceCommandAssembly.GetType("Probe")!;
    var sourceCommandResult = (string)sourceCommandType.GetMethod("Verify")!.Invoke(Activator.CreateInstance(sourceCommandType), null)!;
    if (sourceCommandResult != "new-source|False|0|0|False") throw new InvalidOperationException("MAUI media source replacement preserved stale playback state: " + sourceCommandResult);
    var disposeStart = mediaClass.IndexOf("        public void Dispose()", StringComparison.Ordinal);
    var disposeEnd = mediaClass.IndexOf("        private void DetachMessageHandler()", disposeStart, StringComparison.Ordinal);
    var detachEnd = mediaClass.IndexOf("\n        }", disposeEnd, StringComparison.Ordinal) + "\n        }".Length;
    if (disposeStart < 0 || disposeEnd <= disposeStart || detachEnd <= disposeEnd) throw new InvalidOperationException("Production MAUI media disposal methods were not found.");
    var disposalMethods = mediaClass[disposeStart..detachEnd];
    if (!disposalMethods.Contains("_messageCore.WebMessageReceived -= _messageHandler", StringComparison.Ordinal) ||
        !disposalMethods.Contains("_navigationCore.NavigationCompleted -= OnMediaDocumentNavigationCompleted", StringComparison.Ordinal) ||
        !mediaClass.Contains("_view.HandlerChanged -= OnViewHandlerChanged", StringComparison.Ordinal) ||
        !mediaClass.Contains("if (_disposed) return;", StringComparison.Ordinal))
        throw new InvalidOperationException("MAUI media disposal does not detach native callbacks or guard disposed controls.");
    var disposeProbeSource = "using System; namespace Windows.Foundation { public delegate void TypedEventHandler<TSender,TArgs>(TSender sender,TArgs args); } namespace Microsoft.Web.WebView2.Core { public sealed class CoreWebView2WebMessageReceivedEventArgs : EventArgs { } public sealed class CoreWebView2NavigationCompletedEventArgs : EventArgs { public bool IsSuccess { get; set; } } public sealed class CoreWebView2 { public event Windows.Foundation.TypedEventHandler<CoreWebView2,CoreWebView2WebMessageReceivedEventArgs>? WebMessageReceived; public event EventHandler<CoreWebView2NavigationCompletedEventArgs>? NavigationCompleted; public void RaiseMessage() => WebMessageReceived?.Invoke(this,new()); public void RaiseNavigation() => NavigationCompleted?.Invoke(this,new() { IsSuccess=true }); public int MessageSubscribers => WebMessageReceived?.GetInvocationList().Length ?? 0; public int NavigationSubscribers => NavigationCompleted?.GetInvocationList().Length ?? 0; } } public sealed class WebView { public event EventHandler? HandlerChanged; } public sealed class Probe : IDisposable { private readonly WebView _view=new(); private bool _disposed; private bool _ready=true; private bool _messageAttached=true; private Microsoft.Web.WebView2.Core.CoreWebView2? _messageCore; private Microsoft.Web.WebView2.Core.CoreWebView2? _navigationCore; private Windows.Foundation.TypedEventHandler<Microsoft.Web.WebView2.Core.CoreWebView2,Microsoft.Web.WebView2.Core.CoreWebView2WebMessageReceivedEventArgs>? _messageHandler; private int _lateCallbackCount; public Probe(Microsoft.Web.WebView2.Core.CoreWebView2 core) { _messageCore=core; _navigationCore=core; _messageHandler=(_,_)=>{ if (_disposed) return; _lateCallbackCount++; }; core.WebMessageReceived += _messageHandler; core.NavigationCompleted += OnMediaDocumentNavigationCompleted; } private void OnMediaDocumentNavigationCompleted(object? sender, Microsoft.Web.WebView2.Core.CoreWebView2NavigationCompletedEventArgs args) { if (!_disposed) _lateCallbackCount++; } private void OnViewHandlerChanged(object? sender, EventArgs args) { } " + disposalMethods + " public int LateCallbackCount => _lateCallbackCount; public static string Verify() { var core=new Microsoft.Web.WebView2.Core.CoreWebView2(); var probe=new Probe(core); var before=core.MessageSubscribers+\"|\"+core.NavigationSubscribers; probe.Dispose(); probe.Dispose(); core.RaiseMessage(); core.RaiseNavigation(); return before+\"|\"+core.MessageSubscribers+\"|\"+core.NavigationSubscribers+\"|\"+probe.LateCallbackCount+\"|\"+probe._disposed+\"|\"+probe._ready+\"|\"+probe._messageAttached; } }";
    var disposeSyntax = CSharpSyntaxTree.ParseText(disposeProbeSource);
    var disposeReferences = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator).Select(path => MetadataReference.CreateFromFile(path));
    var disposeCompilation = CSharpCompilation.Create("MauiMediaDisposeProbe" + Guid.NewGuid().ToString("N"), [disposeSyntax], disposeReferences,
        new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));
    using var disposeImage = new MemoryStream();
    var disposeEmit = disposeCompilation.Emit(disposeImage);
    if (!disposeEmit.Success) throw new InvalidOperationException(string.Join(Environment.NewLine, disposeEmit.Diagnostics));
    var disposeResult = (string)Assembly.Load(disposeImage.ToArray()).GetType("Probe")!.GetMethod("Verify")!.Invoke(null, null)!;
    if (disposeResult != "1|1|0|0|0|True|False|False") throw new InvalidOperationException("MAUI media disposal did not detach handlers idempotently or suppress callbacks: " + disposeResult);
    Console.WriteLine("AST_MAUI_MEDIA_DISPOSAL_RUNTIME_OK");
    if (!mediaClass.Contains("case \"playing\":", StringComparison.Ordinal) || !mediaClass.Contains("case \"isplaying\":", StringComparison.Ordinal))
        throw new InvalidOperationException("MAUI media command does not accept the common playing-state query.");
    var playCommandStart = mediaClass.IndexOf("                case \"play\":", StringComparison.Ordinal);
    var playCommandEnd = mediaClass.IndexOf("                case \"position\":", playCommandStart, StringComparison.Ordinal);
    if (playCommandStart < 0 || playCommandEnd <= playCommandStart) throw new InvalidOperationException("Production MAUI play/pause/stop command arms were not found.");
    var playCommandArms = mediaClass[playCommandStart..playCommandEnd];
    var playCommandProbeSource = "using System; public sealed class Core { public string ExecuteScriptAsync(string script) => \"true\"; } public sealed class Native { public Core? CoreWebView2 { get; set; } = new(); } public sealed class Handler { public Native? PlatformView { get; set; } = new(); } public sealed class WebView { public Handler? Handler { get; set; } = new(); } public sealed class Probe { private readonly WebView _view = new(); private readonly string _tag=\"audio\"; private bool _ready=true; private bool _isPlaying=false; private long _position=4200; private string Execute(string script,string fallback) { if (!_ready || _view.Handler?.PlatformView is not Native nativeView || nativeView.CoreWebView2 is null) return fallback; return nativeView.CoreWebView2.ExecuteScriptAsync(script); } public string Command(string command,string? argument) { switch(command.ToLowerInvariant()) { " + playCommandArms + " default: throw new NotSupportedException(); } } public static string Verify() { var probe=new Probe(); probe.Command(\"play\",null); var afterPlay=probe._isPlaying; probe.Command(\"pause\",null); var afterPause=probe._isPlaying; probe.Command(\"stop\",null); return afterPlay+\"|\"+afterPause+\"|\"+probe._isPlaying+\"|\"+probe._position; } }";
    var playCommandSyntax = CSharpSyntaxTree.ParseText(playCommandProbeSource);
    var playCommandReferences = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator).Select(path => MetadataReference.CreateFromFile(path));
    var playCommandCompilation = CSharpCompilation.Create("MauiMediaPlayingCommandProbe" + Guid.NewGuid().ToString("N"), [playCommandSyntax], playCommandReferences,
        new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));
    using var playCommandImage = new MemoryStream();
    var playCommandEmit = playCommandCompilation.Emit(playCommandImage);
    if (!playCommandEmit.Success) throw new InvalidOperationException(string.Join(Environment.NewLine, playCommandEmit.Diagnostics));
    var playCommandResult = (string)Assembly.Load(playCommandImage.ToArray()).GetType("Probe")!.GetMethod("Verify")!.Invoke(null, null)!;
    if (playCommandResult != "True|False|False|0") throw new InvalidOperationException("MAUI media commands did not immediately synchronize cached playing/position state: " + playCommandResult);
    Console.WriteLine("AST_MAUI_MEDIA_COMMAND_CACHE_STATE_RUNTIME_OK");
    var stateStart = mediaClass.IndexOf("                            else if (kind == \"xps-media-state\")", StringComparison.Ordinal);
    var stateEnd = stateStart < 0 ? -1 : mediaClass.IndexOf("\n                            }", stateStart, StringComparison.Ordinal) + "\n                            }".Length;
    if (stateStart < 0 || stateEnd <= stateStart) throw new InvalidOperationException("Production MAUI media state message handler was not found.");
    var stateHandler = mediaClass[stateStart..stateEnd];
    var catchStart = mediaClass.IndexOf("                        catch (Exception exception) when (", stateEnd, StringComparison.Ordinal);
    var catchEnd = catchStart < 0 ? -1 : mediaClass.IndexOf('\n', catchStart);
    if (catchStart < 0 || catchEnd <= catchStart) throw new InvalidOperationException("Production MAUI media message exception filter was not found.");
    var catchHandler = mediaClass[catchStart..catchEnd].Trim();
    if (!catchHandler.Contains("JsonException", StringComparison.Ordinal) || !catchHandler.Contains("InvalidOperationException", StringComparison.Ordinal))
        throw new InvalidOperationException("Production MAUI media message handler does not ignore invalid JSON value types.");
    if (!stateHandler.Contains("var position = root.GetProperty(\"position\").GetInt64();", StringComparison.Ordinal) ||
        !stateHandler.Contains("var duration = root.GetProperty(\"duration\").GetInt64();", StringComparison.Ordinal) ||
        !stateHandler.Contains("var isPlaying = root.GetProperty(\"isPlaying\").GetBoolean();", StringComparison.Ordinal) ||
        !stateHandler.Contains("_position = position;", StringComparison.Ordinal) ||
        !stateHandler.Contains("_duration = duration;", StringComparison.Ordinal) ||
        !stateHandler.Contains("_isPlaying = isPlaying;", StringComparison.Ordinal))
        throw new InvalidOperationException("Production MAUI media state handler no longer maps position, duration, and playing state.");
    var stateProbeSource = "using System; using System.Text.Json; using System.Collections.Generic; public sealed class Probe { private bool _disposed; private long _position; private long _duration; private bool _isPlaying; public string Apply(string json) { try { using var document = JsonDocument.Parse(json); var root = document.RootElement; var kind = root.GetProperty(\"kind\").GetString() ?? string.Empty; if (kind == \"xps-media\") { } " + stateHandler + " } " + catchHandler + " return _position + \"|\" + _duration + \"|\" + _isPlaying; } public static string Verify() { var probe = new Probe(); var state = probe.Apply(\"{\\\"kind\\\":\\\"xps-media-state\\\",\\\"position\\\":1250,\\\"duration\\\":9000,\\\"isPlaying\\\":true}\"); var unchangedPosition = probe.Apply(\"{\\\"kind\\\":\\\"xps-media-state\\\",\\\"position\\\":\\\"bad\\\",\\\"duration\\\":10000,\\\"isPlaying\\\":false}\"); var unchangedDuration = probe.Apply(\"{\\\"kind\\\":\\\"xps-media-state\\\",\\\"position\\\":1400,\\\"duration\\\":\\\"bad\\\",\\\"isPlaying\\\":false}\"); var unchangedPlaying = probe.Apply(\"{\\\"kind\\\":\\\"xps-media-state\\\",\\\"position\\\":1400,\\\"duration\\\":10000,\\\"isPlaying\\\":\\\"bad\\\"}\"); return state + \"|\" + unchangedPosition + \"|\" + unchangedDuration + \"|\" + unchangedPlaying; } }";
    var stateSyntax = CSharpSyntaxTree.ParseText(stateProbeSource);
    var stateReferences = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator).Select(path => MetadataReference.CreateFromFile(path));
    var stateCompilation = CSharpCompilation.Create("MauiMediaStateProbe" + Guid.NewGuid().ToString("N"), [stateSyntax], stateReferences,
        new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));
    using var stateImage = new MemoryStream();
    var stateEmit = stateCompilation.Emit(stateImage);
    if (!stateEmit.Success) throw new InvalidOperationException(string.Join(Environment.NewLine, stateEmit.Diagnostics));
    var stateValues = (string)Assembly.Load(stateImage.ToArray()).GetType("Probe")!.GetMethod("Verify")!.Invoke(null, null)!;
    if (stateValues != "1250|9000|True|1250|9000|True|1250|9000|True|1250|9000|True") throw new InvalidOperationException("Production MAUI media state update was not atomic or invalid-message handling failed: " + stateValues);
    var eventHandlerStart = mediaClass.IndexOf("                    _messageHandler = (_, args) =>", StringComparison.Ordinal);
    var eventHandlerEnd = eventHandlerStart < 0 ? -1 : mediaClass.IndexOf("                    _messageCore.WebMessageReceived += _messageHandler;", eventHandlerStart, StringComparison.Ordinal);
    if (eventHandlerStart < 0 || eventHandlerEnd <= eventHandlerStart) throw new InvalidOperationException("Production MAUI media WebView2 message callback was not found.");
    var eventHandler = mediaClass[eventHandlerStart..eventHandlerEnd].Replace("                    _messageHandler = (_, args) =>", "            Action<string> Handle = json =>", StringComparison.Ordinal)
        .Replace("args.WebMessageAsJson", "json", StringComparison.Ordinal)
        .Replace("_messageHandler", "Handle", StringComparison.Ordinal);
    const string dispatchMethod = " public static void DispatchComponentEvent(string instanceId,string eventType,string componentId,string value) { Events.Add(instanceId+\"|\"+eventType+\"|\"+componentId+\"|\"+value); }";
    var eventProbeSource = "using System; using System.Collections.Generic; using System.Linq; using System.Text.Json; using System.Reflection; public static class XPScriptUIMauiAdapter { public static List<string> Events=new();" + dispatchMethod + " } public sealed class Probe { private sealed class Field { public string Name=\"track\"; } private Field _field=new(); private string _instanceId=\"form-42\"; private bool _disposed; private bool _ready=true; private long _position; private long _duration; private bool _isPlaying; private object? _messageCore; private Delegate? _messageHandler; private bool _messageAttached; public void Apply(string json) { " + eventHandler + " Handle(json); } public static string Verify() { var probe=new Probe(); probe.Apply(\"{\\\"kind\\\":\\\"xps-media\\\",\\\"field\\\":\\\"track\\\",\\\"event\\\":\\\"play\\\",\\\"value\\\":{\\\"position\\\":10,\\\"duration\\\":2000,\\\"isPlaying\\\":true}}\"); probe.Apply(\"{\\\"kind\\\":\\\"xps-media\\\",\\\"field\\\":\\\"track\\\",\\\"event\\\":\\\"pause\\\",\\\"value\\\":{\\\"position\\\":20,\\\"duration\\\":2000,\\\"isPlaying\\\":false}}\"); probe.Apply(\"{\\\"kind\\\":\\\"xps-media\\\",\\\"field\\\":\\\"track\\\",\\\"event\\\":\\\"error\\\",\\\"value\\\":{\\\"message\\\":\\\"bad source\\\"}}\"); probe.Apply(\"{\\\"kind\\\":\\\"xps-media\\\",\\\"field\\\":\\\"other\\\",\\\"event\\\":\\\"play\\\",\\\"value\\\":{}}\"); return string.Join(\"\\n\",XPScriptUIMauiAdapter.Events); } }";
    var eventSyntax = CSharpSyntaxTree.ParseText(eventProbeSource);
    var eventReferences = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator).Select(path => MetadataReference.CreateFromFile(path));
    var eventCompilation = CSharpCompilation.Create("MauiMediaEventsProbe" + Guid.NewGuid().ToString("N"), [eventSyntax], eventReferences,
        new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));
    using var eventImage = new MemoryStream();
    var eventEmit = eventCompilation.Emit(eventImage);
    if (!eventEmit.Success) throw new InvalidOperationException(string.Join(Environment.NewLine, eventEmit.Diagnostics));
    var eventResults = (string)Assembly.Load(eventImage.ToArray()).GetType("Probe")!.GetMethod("Verify")!.Invoke(null, null)!;
    if (!eventResults.Contains("form-42|play|track|{\"position\":10,\"duration\":2000,\"isPlaying\":true}", StringComparison.Ordinal) ||
        !eventResults.Contains("form-42|pause|track|{\"position\":20,\"duration\":2000,\"isPlaying\":false}", StringComparison.Ordinal) ||
        !eventResults.Contains("form-42|error|track|{\"message\":\"bad source\"}", StringComparison.Ordinal) || eventResults.Split('\n').Length != 3)
        throw new InvalidOperationException("Production MAUI media callback did not preserve event name, component identity, JSON value, and field isolation: " + eventResults);
    Console.WriteLine("AST_MAUI_MEDIA_EVENT_CALLBACK_RUNTIME_OK");
    const string applyPropertiesSignature = "        private void ApplyCurrentDocumentProperties(";
    var applyPropertiesStart = mediaClass.IndexOf(applyPropertiesSignature, StringComparison.Ordinal);
    var applyPropertiesEnd = mediaClass.IndexOf("\n        }", applyPropertiesStart, StringComparison.Ordinal) + "\n        }".Length;
    if (applyPropertiesStart < 0 || applyPropertiesEnd <= applyPropertiesStart) throw new InvalidOperationException("Production MAUI media document-property method was not found.");
    var applyPropertiesMethod = mediaClass[applyPropertiesStart..applyPropertiesEnd].Replace("private void ApplyCurrentDocumentProperties", "public void ApplyCurrentDocumentProperties", StringComparison.Ordinal);
    if (!mediaClass.Contains("NavigationCompleted += OnMediaDocumentNavigationCompleted;", StringComparison.Ordinal) ||
        !mediaClass.Contains("ApplyCurrentDocumentProperties(nativeView.CoreWebView2);", StringComparison.Ordinal) ||
        !mediaClass.Contains("ApplyCurrentDocumentProperties(core);", StringComparison.Ordinal))
        throw new InvalidOperationException("MAUI media properties are not reapplied after WebView2 document navigation.");
    var applyPropertiesProbeSource = "using System; namespace Microsoft.Web.WebView2.Core { public sealed class CoreWebView2NavigationCompletedEventArgs { public bool IsSuccess { get; set; } } public sealed class CoreWebView2 { public int Calls { get; private set; } public string LastScript { get; private set; } = string.Empty; public System.Threading.Tasks.Task<string> ExecuteScriptAsync(string script) { Calls++; LastScript = script; return System.Threading.Tasks.Task.FromResult(\"null\"); } } } public sealed class FormField { public bool MediaAutoPlay { get; set; } = true; public bool MediaLoop { get; set; } = true; public bool MediaMuted { get; set; } = true; } public sealed class Probe { private bool _disposed; private readonly string _tag = \"audio\"; private readonly FormField _field = new(); " + applyPropertiesMethod + " public void NavigationCompleted(object? sender, Microsoft.Web.WebView2.Core.CoreWebView2NavigationCompletedEventArgs args) { if (sender is Microsoft.Web.WebView2.Core.CoreWebView2 core && args.IsSuccess) ApplyCurrentDocumentProperties(core); } public static string Verify() { var probe = new Probe(); var core = new Microsoft.Web.WebView2.Core.CoreWebView2(); probe.ApplyCurrentDocumentProperties(core); probe.NavigationCompleted(core, new Microsoft.Web.WebView2.Core.CoreWebView2NavigationCompletedEventArgs { IsSuccess = true }); probe.NavigationCompleted(core, new Microsoft.Web.WebView2.Core.CoreWebView2NavigationCompletedEventArgs { IsSuccess = false }); return core.Calls + \"|\" + core.LastScript; } }";
    var applyPropertiesSyntax = CSharpSyntaxTree.ParseText(applyPropertiesProbeSource);
    var applyPropertiesReferences = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator).Select(path => MetadataReference.CreateFromFile(path));
    var applyPropertiesCompilation = CSharpCompilation.Create("MauiMediaDocumentPropertiesProbe" + Guid.NewGuid().ToString("N"), [applyPropertiesSyntax], applyPropertiesReferences,
        new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));
    using var applyPropertiesImage = new MemoryStream();
    var applyPropertiesEmit = applyPropertiesCompilation.Emit(applyPropertiesImage);
    if (!applyPropertiesEmit.Success) throw new InvalidOperationException(string.Join(Environment.NewLine, applyPropertiesEmit.Diagnostics));
    var applyPropertiesResult = (string)Assembly.Load(applyPropertiesImage.ToArray()).GetType("Probe")!.GetMethod("Verify")!.Invoke(null, null)!;
    if (!applyPropertiesResult.StartsWith("2|", StringComparison.Ordinal) || !applyPropertiesResult.Contains("m.autoplay=true", StringComparison.Ordinal) || !applyPropertiesResult.Contains("m.loop=true", StringComparison.Ordinal) || !applyPropertiesResult.Contains("m.muted=true", StringComparison.Ordinal))
        throw new InvalidOperationException("MAUI media configured properties were not applied initially and after successful document navigation: " + applyPropertiesResult);
    const string methodSignature = "        private string BuildHtml()";
    var methodStart = mediaClass.IndexOf(methodSignature, StringComparison.Ordinal);
    var methodEnd = mediaClass.IndexOf("\n        }", methodStart, StringComparison.Ordinal) + "\n        }".Length;
    if (methodStart < 0 || methodEnd <= methodStart) throw new InvalidOperationException("Production MAUI media HTML builder was not found.");
    var mediaHtmlMethod = mediaClass[methodStart..methodEnd].Replace("private string BuildHtml()", "public string BuildHtml()", StringComparison.Ordinal);
    var probeSource = "using System; using System.Text.Json; public sealed class FormField { public string Name { get; set; } = string.Empty; public string Label { get; set; } = string.Empty; public bool MediaAutoPlay { get; set; } = true; public bool MediaLoop { get; set; } = true; public bool MediaMuted { get; set; } = true; } public sealed class MauiMediaControl { private readonly string _source; private readonly string _tag; private readonly FormField _field; public MauiMediaControl(string source, string tag, FormField field) { _source = source; _tag = tag; _field = field; } " + mediaHtmlMethod + " } public static class Probe { public static string[] Verify() { var audio = new MauiMediaControl(\"https://example.test/a?x=1&y=2\", \"audio\", new FormField { Name = \"track\", Label = \"Sound <preview>\" }).BuildHtml(); var video = new MauiMediaControl(\"https://example.test/v.mp4\", \"video\", new FormField { Name = \"clip\", Label = \"Video\" }).BuildHtml(); foreach (var eventName in new[] { \"play\", \"pause\", \"ended\", \"error\" }) if (!audio.Contains(\"'\" + eventName + \"'\", StringComparison.Ordinal) || !audio.Contains(\"m.addEventListener(type,\", StringComparison.Ordinal)) throw new Exception(\"MAUI media event listener missing: \" + eventName); if (!audio.Contains(\"{kind:'xps-media',field,event:type,value}\", StringComparison.Ordinal) || !audio.Contains(\"{kind:'xps-media-state',field,position:\", StringComparison.Ordinal)) throw new Exception(\"MAUI media callback or playback-state message wiring is missing.\"); if (!audio.Contains(\"<audio controls playsinline preload=\\\"metadata\\\" autoplay loop muted aria-label=\", StringComparison.Ordinal) || !video.Contains(\"<video controls playsinline preload=\\\"metadata\\\" autoplay loop muted aria-label=\", StringComparison.Ordinal) || !audio.Contains(\"const field=\\\"track\\\"\", StringComparison.Ordinal) || !audio.Contains(\"Sound &lt;preview&gt;\", StringComparison.Ordinal) || !audio.Contains(\"a?x=1&amp;y=2\", StringComparison.Ordinal)) throw new Exception(\"MAUI media HTML tag, configured playback attributes, source, field identity, or accessible label encoding changed.\"); return new[] { audio.Length.ToString(), video.Length.ToString() }; } }";
    var syntax = CSharpSyntaxTree.ParseText(probeSource);
    var refs = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator).Select(path => MetadataReference.CreateFromFile(path));
    var mediaHtmlCompilation = CSharpCompilation.Create("MauiMediaHtmlProbe" + Guid.NewGuid().ToString("N"), [syntax], refs,
        new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));
    using var image = new MemoryStream();
    var emitted = mediaHtmlCompilation.Emit(image);
    if (!emitted.Success) throw new InvalidOperationException(string.Join(Environment.NewLine, emitted.Diagnostics));
    _ = Assembly.Load(image.ToArray()).GetType("Probe")!.GetMethod("Verify")!.Invoke(null, null);
    Console.WriteLine("AST_MAUI_MEDIA_STATE_MESSAGE_RUNTIME_OK");
    Console.WriteLine("AST_MAUI_MEDIA_HTML_EVENTS_RUNTIME_OK");
    return;
}

if (args.Contains("--maui-carousel-runtime-only"))
{
    var probeRoot = new DirectoryInfo(AppContext.BaseDirectory);
    while (probeRoot is not null && !File.Exists(Path.Combine(probeRoot.FullName, "AstCompileProbe.csproj"))) probeRoot = probeRoot.Parent;
    var repo = probeRoot?.Parent?.Parent ?? throw new InvalidOperationException("Repository root not found for MAUI Carousel runtime check.");
    var host = File.ReadAllText(Path.Combine(repo.FullName, "src", "XPScript.Compiler", "MauiWindowsProgramSource.cs"));
    const string classSignature = "    private sealed class MauiCarouselView : ContentView, IDisposable";
    var classStart = host.IndexOf(classSignature, StringComparison.Ordinal);
    var classOpen = host.IndexOf('{', classStart);
    var classDepth = 0;
    var classEnd = classOpen;
    for (; classEnd >= 0 && classEnd < host.Length; classEnd++)
    {
        if (host[classEnd] == '{') classDepth++;
        else if (host[classEnd] == '}' && --classDepth == 0) { classEnd++; break; }
    }
    if (classStart < 0 || classDepth != 0) throw new InvalidOperationException("Production MAUI Carousel view class was not found or did not close.");
    var carouselClass = host[classStart..classEnd]
        .Replace("private sealed class MauiCarouselView", "public sealed class MauiCarouselView", StringComparison.Ordinal)
        .Replace("private void Move(", "public void Move(", StringComparison.Ordinal)
        .Replace("private void Update()", "public void Update()", StringComparison.Ordinal)
        .Replace("private readonly Image _image", "public readonly Image _image", StringComparison.Ordinal)
        .Replace("private readonly Label _counter", "public readonly Label _counter", StringComparison.Ordinal)
        .Replace("new Label { AutomationId = field.Name + \"__counter\", HorizontalTextAlignment = TextAlignment.Center, VerticalTextAlignment = TextAlignment.Center }", "new Label { HorizontalTextAlignment = TextAlignment.Center, VerticalTextAlignment = TextAlignment.Center, AutomationId = field.Name + \"__counter\" }", StringComparison.Ordinal)
        .Replace("private readonly Button _previous", "public readonly Button _previous", StringComparison.Ordinal)
        .Replace("private readonly Button _next", "public readonly Button _next", StringComparison.Ordinal)
        .Replace("private int _index", "public int _index", StringComparison.Ordinal);
    var carouselProbeSource = "using System; using System.Collections.Generic; using System.Linq; " +
        "public enum Aspect { AspectFit } public enum LayoutOptions { Fill, Center } public enum TextAlignment { Center } " +
        "public class View { public bool IsVisible { get; set; } = true; public bool IsEnabled { get; set; } = true; public object? Source { get; set; } } " +
        "public class ContentView : View { public object? Content { get; set; } } public class Image : View { public Aspect Aspect { get; set; } public double HeightRequest { get; set; } public LayoutOptions HorizontalOptions { get; set; } } " +
        "public class Label : View { public string AutomationId { get; set; } = string.Empty; public TextAlignment HorizontalTextAlignment { get; set; } public TextAlignment VerticalTextAlignment { get; set; } public string Text { get; set; } = string.Empty; } " +
        "public class Button : View { public Button() {} public Button(string text) { Text=text; } public string Text { get; set; } = string.Empty; public string AutomationId { get; set; } = string.Empty; public event EventHandler? Clicked; public void Click() => Clicked?.Invoke(this, EventArgs.Empty); } " +
        "public class HorizontalStackLayout : View { public LayoutOptions HorizontalOptions { get; set; } public double Spacing { get; set; } public List<View> Children { get; } = new(); } " +
        "public class VerticalStackLayout : View { public double Spacing { get; set; } public List<View> Children { get; } = new(); } " +
        "public interface IDispatcherTimer { TimeSpan Interval { get; set; } bool IsRepeating { get; set; } event EventHandler? Tick; void Start(); void Stop(); } " +
        "public sealed class TimerStub : IDispatcherTimer { public TimeSpan Interval { get; set; } public bool IsRepeating { get; set; } public event EventHandler? Tick; public bool Started; public bool Stopped; public void Start()=>Started=true; public void Stop()=>Stopped=true; public void Fire()=>Tick?.Invoke(this,EventArgs.Empty); } " +
        "public static class Dispatcher { public static TimerStub? LastTimer; public static IDispatcherTimer CreateTimer() => LastTimer = new TimerStub(); } " +
        "public sealed class FormField { public string[] CarouselSources { get; set; } = []; public int CarouselIndex { get; set; } public bool CarouselLoop { get; set; } public int CarouselAutoAdvance { get; set; } public bool Enabled { get; set; } = true; public bool HasChangeHandler { get; set; } public string Name { get; set; } = \"slides\"; public Action<string, int>? OnChange { get; set; } } " +
        "public static class XPScriptUIMauiAdapter { public static int DispatchCount; public static string? LastToken; public static int LastIndex; public static string DispatchSubmit(string instanceId,string eventToken,string state) { DispatchCount++; LastToken=eventToken; LastIndex=System.Text.Json.JsonDocument.Parse(state).RootElement.GetInt32(); return \"{}\"; } } " +
        "public static class ImageResolver { public static object? ResolveImageSource(string value, string certificateValidation = \"Strict\") => value; } " +
        carouselClass.Replace("AppDomain.CurrentDomain.GetAssemblies()", "new System.Reflection.Assembly[] { typeof(XPScriptUIMauiAdapter).Assembly }", StringComparison.Ordinal)
            .Replace("ResolveImageSource(_field.CarouselSources[_index], \"Strict\")", "ImageResolver.ResolveImageSource(_field.CarouselSources[_index], \"Strict\")", StringComparison.Ordinal) +
        "public static class Probe { public static string Verify() { " +
        "var field=new FormField { CarouselSources=[\"a.png\",\"b.png\",\"c.png\"], CarouselIndex=9, HasChangeHandler=true, OnChange=(name,index)=>{} }; var view=new MauiCarouselView(field,\"instance\"); " +
        "if(view._counter.Text!=\"3 / 3\" || (string)view._image.Source!=\"c.png\" || view._previous.IsEnabled==false || view._next.IsEnabled) throw new Exception(\"Carousel initial index was not clamped or end navigation state is wrong.\"); " +
        "view.Move(1); if(XPScriptUIMauiAdapter.DispatchCount!=0 || view._counter.Text!=\"3 / 3\") throw new Exception(\"Non-looping Carousel advanced beyond the last item.\"); " +
        "view.Move(-1); if(view._counter.Text!=\"2 / 3\" || XPScriptUIMauiAdapter.DispatchCount!=1 || XPScriptUIMauiAdapter.LastToken!=\"change:slides\" || XPScriptUIMauiAdapter.LastIndex!=1) throw new Exception(\"Carousel previous navigation did not update and dispatch the selected index.\"); " +
        "view.SetIndex(99); if(view._counter.Text!=\"3 / 3\" || XPScriptUIMauiAdapter.DispatchCount!=1) throw new Exception(\"Programmatic Carousel index did not clamp or emitted a user event.\"); " +
        "view.SetEnabled(false); if(view._previous.IsEnabled || view._next.IsEnabled) throw new Exception(\"Disabled Carousel left navigation enabled.\"); view.SetEnabled(true); if(!view._previous.IsEnabled || view._next.IsEnabled) throw new Exception(\"Carousel enabled restoration ignored end boundary.\"); " +
        "field.CarouselLoop=true; view.Update(); view._next.Click(); if(view._counter.Text!=\"1 / 3\" || XPScriptUIMauiAdapter.DispatchCount!=2 || XPScriptUIMauiAdapter.LastIndex!=0) throw new Exception(\"Looping Carousel next navigation failed.\"); " +
        "view._previous.Click(); if(view._counter.Text!=\"3 / 3\" || XPScriptUIMauiAdapter.DispatchCount!=3 || XPScriptUIMauiAdapter.LastIndex!=2) throw new Exception(\"Looping Carousel previous navigation failed.\"); " +
        "var emptyField=new FormField { CarouselSources=[], CarouselIndex=8, HasChangeHandler=true }; var empty=new MauiCarouselView(emptyField,\"empty-instance\"); empty.SetIndex(4); empty.Move(1); if(empty._counter.Text!=\"No carousel items\" || empty._image.Source is not null || empty._image.IsVisible || empty._previous.IsEnabled || empty._next.IsEnabled || XPScriptUIMauiAdapter.DispatchCount!=3) throw new Exception(\"Empty Carousel sources were not inert and safe.\"); " +
        "var timerField=new FormField { CarouselSources=[\"x\",\"y\"], CarouselAutoAdvance=1250, CarouselLoop=true }; var timed=new MauiCarouselView(timerField,\"timer-instance\"); var timer=Dispatcher.LastTimer!; if(!timer.Started || !timer.IsRepeating || timer.Interval!=TimeSpan.FromMilliseconds(1250)) throw new Exception(\"Carousel auto-advance timer was not configured.\"); timer.Fire(); if(timed._counter.Text!=\"2 / 2\") throw new Exception(\"Carousel auto-advance did not move to next item.\"); timed.Dispose(); if(!timer.Stopped) throw new Exception(\"Carousel timer was not stopped on disposal.\"); return \"AST_MAUI_CAROUSEL_NAVIGATION_RUNTIME_OK\"; } }";
    var carouselSyntax = CSharpSyntaxTree.ParseText(carouselProbeSource);
    var carouselReferences = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator).Select(path => MetadataReference.CreateFromFile(path));
    var carouselCompilation = CSharpCompilation.Create("MauiCarouselProbe" + Guid.NewGuid().ToString("N"), [carouselSyntax], carouselReferences,
        new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));
    using var image = new MemoryStream();
    var carouselEmit = carouselCompilation.Emit(image);
    if (!carouselEmit.Success) throw new InvalidOperationException(string.Join(Environment.NewLine, carouselEmit.Diagnostics));
    var result = (string)Assembly.Load(image.ToArray()).GetType("Probe")!.GetMethod("Verify")!.Invoke(null, null)!;
    Console.WriteLine(result);
    return;
}

if (args.Contains("--maui-webview-path-runtime-only"))
{
    var probeRoot = new DirectoryInfo(AppContext.BaseDirectory);
    while (probeRoot is not null && !File.Exists(Path.Combine(probeRoot.FullName, "AstCompileProbe.csproj"))) probeRoot = probeRoot.Parent;
    var repo = probeRoot?.Parent?.Parent ?? throw new InvalidOperationException("Repository root not found for MAUI WebView path check.");
    var hostSource = File.ReadAllText(Path.Combine(repo.FullName, "src", "XPScript.Compiler", "MauiWindowsProgramSource.cs"));
    const string methodSignature = "    private static string ResolveWebViewSource(";
    var methodStart = hostSource.IndexOf(methodSignature, StringComparison.Ordinal);
    var methodOpen = methodStart < 0 ? -1 : hostSource.IndexOf('{', methodStart);
    var methodDepth = 0;
    var methodEnd = methodOpen;
    for (; methodEnd >= 0 && methodEnd < hostSource.Length; methodEnd++)
    {
        if (hostSource[methodEnd] == '{') methodDepth++;
        else if (hostSource[methodEnd] == '}' && --methodDepth == 0) { methodEnd++; break; }
    }
    if (methodStart < 0 || methodDepth != 0) throw new InvalidOperationException("Production MAUI ResolveWebViewSource method was not found or did not close.");
    var resolverMethod = hostSource[methodStart..methodEnd].Replace("private static string ResolveWebViewSource", "public static string ResolveWebViewSource", StringComparison.Ordinal);
    var probeSource = "using System; using System.IO; using System.Linq; public static class WebViewPathProbe { " + resolverMethod + " }";
    var pathSyntax = CSharpSyntaxTree.ParseText(probeSource);
    var pathReferences = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator).Select(path => MetadataReference.CreateFromFile(path));
    var pathCompilation = CSharpCompilation.Create("MauiWebViewPathProbe" + Guid.NewGuid().ToString("N"), [pathSyntax], pathReferences,
        new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));
    using var image = new MemoryStream();
    var emitted = pathCompilation.Emit(image);
    if (!emitted.Success) throw new InvalidOperationException(string.Join(Environment.NewLine, emitted.Diagnostics));
    var resolver = Assembly.Load(image.ToArray()).GetType("WebViewPathProbe")!.GetMethod("ResolveWebViewSource")!;
    var appDirectory = AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
    var siblingDirectory = appDirectory + "Sibling";
    Directory.CreateDirectory(siblingDirectory);
    try
    {
        File.WriteAllText(Path.Combine(appDirectory, "index.html"), "<h1>ok</h1>");
        File.WriteAllText(Path.Combine(siblingDirectory, "outside.html"), "<h1>outside</h1>");
        var originalDirectory = Environment.CurrentDirectory;
        try
        {
            Environment.CurrentDirectory = appDirectory;
            var localUri = (string)resolver.Invoke(null, ["index.html", false])!;
            if (!localUri.StartsWith(new Uri(Path.Combine(appDirectory, "index.html")).AbsoluteUri, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("MAUI WebView did not resolve an app-local asset.");
            var escapedByPrefix = false;
            try { _ = resolver.Invoke(null, [Path.Combine("..", "AppSibling", "outside.html"), false]); }
            catch (TargetInvocationException exception) when (exception.InnerException is InvalidOperationException) { escapedByPrefix = true; }
            if (!escapedByPrefix) throw new InvalidOperationException("MAUI WebView accepted an asset under a sibling path sharing the app directory prefix.");
            File.WriteAllBytes(Path.Combine(appDirectory, "document.pdf"), System.Text.Encoding.ASCII.GetBytes("%PDF-1.7"));
            var documentUri = (string)resolver.Invoke(null, ["document.pdf", true])!;
            if (documentUri != new Uri(Path.Combine(appDirectory, "document.pdf")).AbsoluteUri)
                throw new InvalidOperationException("MAUI UIDocumentViewer did not resolve a relative document path under the app directory.");
            var absoluteDocumentUri = (string)resolver.Invoke(null, [Path.Combine(appDirectory, "document.pdf"), true])!;
            if (absoluteDocumentUri != documentUri)
                throw new InvalidOperationException("MAUI UIDocumentViewer did not preserve an absolute local document path.");
            var documentTraversalRejected = false;
            try { _ = resolver.Invoke(null, [Path.Combine("..", "AppSibling", "outside.html"), true]); }
            catch (TargetInvocationException exception) when (exception.InnerException is InvalidOperationException) { documentTraversalRejected = true; }
            if (!documentTraversalRejected) throw new InvalidOperationException("MAUI UIDocumentViewer accepted a parent-traversal path.");
        }
        finally { Environment.CurrentDirectory = originalDirectory; }
    }
    finally { Directory.Delete(siblingDirectory, recursive: true); }
    Console.WriteLine("AST_MAUI_WEBVIEW_DOCUMENT_PATH_RUNTIME_OK");
    return;
}

if (args.Contains("--maui-request-runtime-only"))
{
    var probeRoot = new DirectoryInfo(AppContext.BaseDirectory);
    while (probeRoot is not null && !File.Exists(Path.Combine(probeRoot.FullName, "AstCompileProbe.csproj"))) probeRoot = probeRoot.Parent;
    var repo = probeRoot?.Parent?.Parent ?? throw new InvalidOperationException("Repository root not found for MAUI request runtime check.");
    var initialFocusFixture = File.ReadAllText(Path.Combine(probeRoot!.FullName, "maui-initial-focus-interaction.xps"));
    if (!initialFocusFixture.Contains("form.InitialFocus = \"email\"", StringComparison.Ordinal) || !initialFocusFixture.Contains("Call form.Show(False)", StringComparison.Ordinal))
        throw new InvalidOperationException("MAUI native InitialFocus fixture must configure email and show the form.");
    var fixture = Path.Combine(probeRoot!.FullName, "ui-grid-enabled-state.xps");
    var output = Path.Combine(Path.GetTempPath(), "xps-maui-request-runtime-" + Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(output);
    try
    {
        var mauiRequestSource = await AstCompiler.GenerateSourceAsync(fixture, output, RuntimeInformation.RuntimeIdentifier, allowDynamicMembers: false);
        var adapterSource = File.ReadAllText(Path.Combine(repo.FullName, "src", "XPScript.Compiler", "MauiWindowsIntegration.cs"));
        var adapterMarker = "    private const string AdapterSource = \"\"\"\n";
        var adapterStart = adapterSource.IndexOf(adapterMarker, StringComparison.Ordinal);
        var adapterEnd = adapterSource.IndexOf("\n\"\"\";", adapterStart, StringComparison.Ordinal);
        if (adapterStart < 0 || adapterEnd <= adapterStart) throw new InvalidOperationException("MAUI adapter source template was not found.");
        var adapterCode = adapterSource[(adapterStart + adapterMarker.Length)..adapterEnd];
        adapterCode = adapterCode
            .Replace("private static FormRequest BuildRequest(", "internal static FormRequest BuildRequest(", StringComparison.Ordinal)
            .Replace("private sealed record FormRequest(", "internal sealed record FormRequest(", StringComparison.Ordinal)
            .Replace("private sealed record FormOption(", "internal sealed record FormOption(", StringComparison.Ordinal)
            .Replace("private sealed record FormField(", "internal sealed record FormField(", StringComparison.Ordinal)
            .Replace("private sealed record FormButton(", "internal sealed record FormButton(", StringComparison.Ordinal)
            .Replace("private sealed record FormGrid(", "internal sealed record FormGrid(", StringComparison.Ordinal)
            .Replace("private sealed record FormTab(", "internal sealed record FormTab(", StringComparison.Ordinal);
        var combinedRequestSource = mauiRequestSource + Environment.NewLine + adapterCode + Environment.NewLine +
            "internal static class MauiRequestProbeEntry { public static void Run() { var program = typeof(Program); var form = (XPScriptUIForm)(program.GetField(\"CurrentForm\", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)?.GetValue(null) ?? throw new System.InvalidOperationException(\"MAUI request fixture UIForm was not created.\")); var request = XPScriptUIMauiAdapter.BuildRequest(form); var requestJson = System.Text.Json.JsonSerializer.Serialize(request); var fields = request.Fields; var fieldByName = fields.ToDictionary(field => field.Name, System.StringComparer.OrdinalIgnoreCase); foreach (var name in new[] { \"amount\", \"password\", \"email\", \"secret\" }) if (fields.Count(field => field.Name.Equals(name, System.StringComparison.OrdinalIgnoreCase)) != 1) throw new System.InvalidOperationException(\"MAUI request must contain nested field \" + name + \" exactly once.\"); if (request.GridColumns != 3 || request.Grids.Any(grid => grid.Name.Length == 0)) throw new System.InvalidOperationException(\"MAUI request did not preserve the implicit default grid column count independently of named grids.\"); var detailsGrid = request.Grids.Single(grid => grid.Name.Equals(\"details\", System.StringComparison.OrdinalIgnoreCase)); if (detailsGrid.Background != \"#A1B2C3\" || detailsGrid.Padding != 12 || !requestJson.Contains(\"Padding\", System.StringComparison.Ordinal)) throw new System.InvalidOperationException(\"MAUI request did not serialize configured UIGrid background/padding.\"); var save = request.Buttons.Single(button => button.Name.Equals(\"save\", System.StringComparison.OrdinalIgnoreCase)); if (fieldByName[\"email\"].Enabled || save.Enabled || !fieldByName[\"email\"].OwnEnabled || save.OwnEnabled) throw new System.InvalidOperationException(\"MAUI request did not preserve disabled ancestor state and each nested component's own Enabled value.\"); if (!fieldByName[\"secret\"].Password || fieldByName[\"secret\"].Value.GetString() != string.Empty || requestJson.Contains(\"initial-secret-must-not-leak\", System.StringComparison.Ordinal)) throw new System.InvalidOperationException(\"MAUI request exposed an initial password value or lost password masking metadata.\"); if (request.InitialFocus != \"email\") throw new System.InvalidOperationException(\"MAUI request lost the configured initial focus field.\"); var tab = request.Tabs.Single(value => value.Name == \"main\"); var tabs = (XPScriptUITabContainer)program.GetField(\"CurrentTabs\", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!.GetValue(null)!; if (request.ActiveTab != \"detailsTab\" || request.TabPlacement != \"Bottom\" || tab.Label != \"Main\" || !tab.SelectedBold || fieldByName[\"amount\"].TabName != \"main\" || detailsGrid.TabName != \"main\" || tabs.VisibleTab != \"detailsTab\") throw new System.InvalidOperationException($\"MAUI request lost tab data: tabs={request.Tabs.Length}, active={request.ActiveTab}, placement={request.TabPlacement}, label={tab.Label}, selectedBold={tab.SelectedBold}, fieldTab={fieldByName[\"amount\"].TabName}, gridTab={detailsGrid.TabName}, visible={tabs.VisibleTab}.\"); var submit = typeof(XPScriptUIMauiAdapter).GetMethod(\"DispatchRegistered\", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static) ?? throw new System.InvalidOperationException(\"MAUI registered submit dispatcher is missing.\"); var result = (string)(submit.Invoke(null, new object[] { form, \"submit\", \"OK\", \"{\\\"secret\\\":\\\"new-secret-value\\\"}\" }) ?? \"{}\"); using var response = System.Text.Json.JsonDocument.Parse(result); if (!response.RootElement.GetProperty(\"accepted\").GetBoolean() || form.GetFieldValueString(\"secret\") != \"new-secret-value\") throw new System.InvalidOperationException(\"MAUI accepted password value was not retained by shared UIForm state.\"); } }";
        await RunRoslynCompiler.CompileAsync(combinedRequestSource, output, true);
        var assembly = Assembly.LoadFile(Path.Combine(output, "Generated.dll"));
        var mauiRequestProgram = assembly.GetType("Program") ?? throw new InvalidOperationException("MAUI request fixture Program type missing.");
        mauiRequestProgram.GetMethod("Main")!.Invoke(null, null);
        var adapter = assembly.GetType("MauiRequestProbeEntry") ?? throw new InvalidOperationException("MAUI request probe entry was not found.");
        adapter.GetMethod("Run")!.Invoke(null, null);
        Console.WriteLine("AST_MAUI_REQUEST_NESTED_FIELDS_UNIQUE_OK");
        Console.WriteLine("AST_MAUI_REQUEST_ANCESTOR_ENABLED_STATE_OK");
        Console.WriteLine("AST_MAUI_DEFAULT_GRID_COLUMNS_RUNTIME_OK");
        Console.WriteLine("AST_MAUI_TAB_REQUEST_RUNTIME_OK");
        Console.WriteLine("AST_MAUI_PASSWORD_REQUEST_REDACTION_AND_SUBMIT_OK");
        Console.WriteLine("AST_MAUI_INITIAL_FOCUS_NATIVE_FIXTURE_CONTRACT_OK");
    }
    finally { try { Directory.Delete(output, true); } catch { } }
    var webViewFixture = Path.Combine(probeRoot.FullName, "maui-webview-interaction.xps");
    var webViewOutput = Path.Combine(Path.GetTempPath(), "xps-maui-webview-request-runtime-" + Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(webViewOutput);
    try
    {
        var webViewSource = await AstCompiler.GenerateSourceAsync(webViewFixture, webViewOutput, RuntimeInformation.RuntimeIdentifier, allowDynamicMembers: false);
        var adapterSource = File.ReadAllText(Path.Combine(repo.FullName, "src", "XPScript.Compiler", "MauiWindowsIntegration.cs"));
        var adapterMarker = "    private const string AdapterSource = \"\"\"\n";
        var adapterStart = adapterSource.IndexOf(adapterMarker, StringComparison.Ordinal);
        var adapterEnd = adapterSource.IndexOf("\n\"\"\";", adapterStart, StringComparison.Ordinal);
        if (adapterStart < 0 || adapterEnd <= adapterStart) throw new InvalidOperationException("MAUI adapter source template was not found for WebView request check.");
        var adapterCode = adapterSource[(adapterStart + adapterMarker.Length)..adapterEnd]
            .Replace("private static FormRequest BuildRequest(", "internal static FormRequest BuildRequest(", StringComparison.Ordinal)
            .Replace("private sealed record FormRequest(", "internal sealed record FormRequest(", StringComparison.Ordinal)
            .Replace("private sealed record FormOption(", "internal sealed record FormOption(", StringComparison.Ordinal)
            .Replace("private sealed record FormField(", "internal sealed record FormField(", StringComparison.Ordinal)
            .Replace("private sealed record FormButton(", "internal sealed record FormButton(", StringComparison.Ordinal)
            .Replace("private sealed record FormGrid(", "internal sealed record FormGrid(", StringComparison.Ordinal)
            .Replace("private sealed record FormTab(", "internal sealed record FormTab(", StringComparison.Ordinal);
        var combinedSource = webViewSource + Environment.NewLine + adapterCode + Environment.NewLine +
            "internal static class MauiWebViewRequestProbeEntry { public static string Verify() { var program=typeof(Program); var form=(XPScriptUIForm)(program.GetField(\"CurrentForm\",System.Reflection.BindingFlags.Public|System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Static)?.GetValue(null)??throw new InvalidOperationException(\"WebView fixture did not create its UIForm.\")); var request=XPScriptUIMauiAdapter.BuildRequest(form); if(request.Buttons.Length!=1||request.Buttons[0].Name!=\"inspect\"||request.Buttons[0].Label!=\"Inspect WebView\"||!request.Buttons[0].HasClickHandler) throw new InvalidOperationException(\"WebView BuildRequest lost Inspect button: \"+System.Text.Json.JsonSerializer.Serialize(request.Buttons)); if(request.Fields.Length!=1||request.Fields[0].Name!=\"preview\"||request.Fields[0].Type!=\"WebView\") throw new InvalidOperationException(\"WebView BuildRequest lost the preview field.\"); return \"button=\"+request.Buttons[0].Name+\";field=\"+request.Fields[0].Name; } }";
        await RunRoslynCompiler.CompileAsync(combinedSource, webViewOutput, true);
        var webViewAssembly = Assembly.LoadFile(Path.Combine(webViewOutput, "Generated.dll"));
        var programType = webViewAssembly.GetType("Program") ?? throw new InvalidOperationException("WebView request fixture Program type missing.");
        programType.GetMethod("SetupForm")!.Invoke(null, null);
        var entry = webViewAssembly.GetType("MauiWebViewRequestProbeEntry") ?? throw new InvalidOperationException("WebView request probe entry missing.");
        var requestResult = (string)(entry.GetMethod("Verify")!.Invoke(null, null) ?? string.Empty);
        Console.WriteLine("AST_MAUI_WEBVIEW_REQUEST_BUTTON_RUNTIME_OK|" + requestResult);
    }
    finally { try { Directory.Delete(webViewOutput, true); } catch { } }
    return;
}

if (args.Contains("--maui-initial-focus-runtime-only"))
{
    var probeRoot = new DirectoryInfo(AppContext.BaseDirectory);
    while (probeRoot is not null && !File.Exists(Path.Combine(probeRoot.FullName, "AstCompileProbe.csproj"))) probeRoot = probeRoot.Parent;
    var repo = probeRoot?.Parent?.Parent ?? throw new InvalidOperationException("Repository root not found for MAUI initial-focus check.");
    var host = File.ReadAllText(Path.Combine(repo.FullName, "src", "XPScript.Compiler", "MauiWindowsProgramSource.cs"));
    const string signature = "    private static bool TryApplyInitialFocus(View editor, ref int applied)";
    var start = host.IndexOf(signature, StringComparison.Ordinal);
    var end = start < 0 ? -1 : host.IndexOf("\n    }", start, StringComparison.Ordinal);
    if (start < 0 || end < 0) throw new InvalidOperationException("Production MAUI initial-focus helper was not found.");
    var helper = host[start..(end + "\n    }".Length)].Replace("private static bool TryApplyInitialFocus", "public static bool TryApplyInitialFocus", StringComparison.Ordinal);
    var probeSource = "using System.Threading; public sealed class View { public bool IsVisible { get; set; } = true; public bool IsEnabled { get; set; } = true; public bool FocusResult { get; set; } = true; public int FocusCalls { get; private set; } public bool Focus() { FocusCalls++; return FocusResult; } } public static class Probe { " + helper + " public static bool Verify() { var view = new View(); var applied = 0; view.IsVisible = false; if (TryApplyInitialFocus(view, ref applied) || applied != 0 || view.FocusCalls != 0) return false; view.IsVisible = true; view.IsEnabled = false; if (TryApplyInitialFocus(view, ref applied) || applied != 0 || view.FocusCalls != 0) return false; view.IsEnabled = true; view.FocusResult = false; if (TryApplyInitialFocus(view, ref applied) || applied != 0 || view.FocusCalls != 1) return false; view.FocusResult = true; if (!TryApplyInitialFocus(view, ref applied) || applied != 1 || view.FocusCalls != 2) return false; if (TryApplyInitialFocus(view, ref applied) || applied != 1 || view.FocusCalls != 2) return false; return true; } }";
    var syntax = CSharpSyntaxTree.ParseText(probeSource);
    var initialFocusReferences = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator).Select(path => MetadataReference.CreateFromFile(path));
    var initialFocusCompilation = CSharpCompilation.Create("MauiInitialFocusProbe" + Guid.NewGuid().ToString("N"), [syntax], initialFocusReferences,
        new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));
    using var image = new MemoryStream();
    var initialFocusEmit = initialFocusCompilation.Emit(image);
    if (!initialFocusEmit.Success) throw new InvalidOperationException(string.Join(Environment.NewLine, initialFocusEmit.Diagnostics));
    var succeeded = (bool)Assembly.Load(image.ToArray()).GetType("Probe")!.GetMethod("Verify")!.Invoke(null, null)!;
    if (!succeeded) throw new InvalidOperationException("MAUI InitialFocus did not retry unavailable targets and stop after focus succeeds.");
    Console.WriteLine("AST_MAUI_INITIAL_FOCUS_RETRY_RUNTIME_OK");
    return;
}

if (args.Contains("--maui-numeric-clamp-runtime-only"))
{
    var probeRoot = new DirectoryInfo(AppContext.BaseDirectory);
    while (probeRoot is not null && !File.Exists(Path.Combine(probeRoot.FullName, "AstCompileProbe.csproj"))) probeRoot = probeRoot.Parent;
    var repo = probeRoot?.Parent?.Parent ?? throw new InvalidOperationException("Repository root not found for MAUI numeric clamp check.");
    var mauiHostSource = File.ReadAllText(Path.Combine(repo.FullName, "src", "XPScript.Compiler", "MauiWindowsProgramSource.cs"));
    const string methodSignature = "    private static string ClampNumericText(";
    var clampStart = mauiHostSource.IndexOf(methodSignature, StringComparison.Ordinal);
    var clampEnd = mauiHostSource.IndexOf("\n    }", clampStart, StringComparison.Ordinal) + "\n    }".Length;
    if (clampStart < 0 || clampEnd <= clampStart) throw new InvalidOperationException("Production MAUI numeric clamp helper was not found.");
    var clampMethodSource = mauiHostSource[clampStart..clampEnd].Replace("private static string ClampNumericText", "public static string ClampNumericText", StringComparison.Ordinal);
    var syntax = CSharpSyntaxTree.ParseText("using System; public static class ClampProbe { " + clampMethodSource + " }");
    var numericReferences = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator).Select(path => MetadataReference.CreateFromFile(path));
    var numericCompilation = CSharpCompilation.Create("MauiNumericClampProbe" + Guid.NewGuid().ToString("N"), [syntax], numericReferences,
        new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));
    using var image = new MemoryStream();
    var emitted = numericCompilation.Emit(image);
    if (!emitted.Success) throw new InvalidOperationException(string.Join(Environment.NewLine, emitted.Diagnostics));
    var clamp = Assembly.Load(image.ToArray()).GetType("ClampProbe")!.GetMethod("ClampNumericText")!;
    string Invoke(string? value, double? minimum, double? maximum) => (string)clamp.Invoke(null, [value, minimum, maximum])!;
    if (Invoke("-2", 0, 100) != "0" || Invoke("120", 0, 100) != "100" || Invoke("42", 0, 100) != "42" || Invoke("-", 0, 100) != "-")
        throw new InvalidOperationException("MAUI numeric value clamp did not handle lower, upper, in-range and partial-entry values correctly.");
    Console.WriteLine("AST_MAUI_NUMERIC_CLAMP_RUNTIME_OK");
    return;
}

if (args.Contains("--maui-slider-bounds-runtime-only"))
{
    var probeRoot = new DirectoryInfo(AppContext.BaseDirectory);
    while (probeRoot is not null && !File.Exists(Path.Combine(probeRoot.FullName, "AstCompileProbe.csproj"))) probeRoot = probeRoot.Parent;
    var repo = probeRoot?.Parent?.Parent ?? throw new InvalidOperationException("Repository root not found for MAUI slider bounds check.");
    var mauiHostSource = File.ReadAllText(Path.Combine(repo.FullName, "src", "XPScript.Compiler", "MauiWindowsProgramSource.cs"));
    const string methodSignature = "    internal static double[]? NormalizeRange(";
    var methodStart = mauiHostSource.IndexOf(methodSignature, StringComparison.Ordinal);
    if (methodStart < 0) throw new InvalidOperationException("Production MAUI range normalization helper was not found.");
    var methodEnd = mauiHostSource.IndexOf("\n    }", methodStart, StringComparison.Ordinal) + "\n    }".Length;
    if (methodEnd <= methodStart) throw new InvalidOperationException("Production MAUI range normalization helper was not found.");
    var methodSource = mauiHostSource[methodStart..methodEnd];
    const string snapSignature = "    internal static double SnapValue(";
    var snapStart = mauiHostSource.IndexOf(snapSignature, StringComparison.Ordinal);
    var snapOpen = mauiHostSource.IndexOf("{", snapStart, StringComparison.Ordinal);
    var snapEnd = mauiHostSource.IndexOf("\n    }", snapOpen, StringComparison.Ordinal) + "\n    }".Length;
    if (snapStart < 0 || snapEnd <= snapStart) throw new InvalidOperationException("Production MAUI slider snap helper was not found.");
    methodSource = mauiHostSource[snapStart..snapEnd] + " " + methodSource;
    var syntax = CSharpSyntaxTree.ParseText("using System; public static class RangeProbe { " + methodSource + " }");
    var sliderReferences = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator).Select(path => MetadataReference.CreateFromFile(path));
    var sliderCompilation = CSharpCompilation.Create("MauiSliderBoundsProbe" + Guid.NewGuid().ToString("N"), [syntax], sliderReferences,
        new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));
    using var image = new MemoryStream();
    var emitted = sliderCompilation.Emit(image);
    if (!emitted.Success) throw new InvalidOperationException(string.Join(Environment.NewLine, emitted.Diagnostics));
    var normalize = Assembly.Load(image.ToArray()).GetType("RangeProbe")?.GetMethod("NormalizeRange", BindingFlags.Static | BindingFlags.NonPublic)
        ?? throw new InvalidOperationException("Compiled MAUI range helper is missing: " + syntax.ToString());
    double[]? Invoke(double current, double minimum, double maximum)
    {
        var result = normalize.Invoke(null, [current, minimum, maximum, 0d]);
        return result as double[];
    }
    var unchanged = Invoke(20, 10, 30);
    var lower = Invoke(5, 10, 30);
    var upper = Invoke(35, 10, 30);
    var invalid = Invoke(20, 30, 10);
    var notFinite = Invoke(double.NaN, 0, 1);
    if (unchanged is null || unchanged.Length != 3 || unchanged[0] != 10 || unchanged[1] != 30 || unchanged[2] != 20 ||
        lower is null || lower.Length != 3 || lower[2] != 10 ||
        upper is null || upper.Length != 3 || upper[2] != 30 || invalid is not null || notFinite is not null)
        throw new InvalidOperationException("MAUI Slider range normalization did not preserve, clamp, or reject bounds correctly.");
    Console.WriteLine("AST_MAUI_SLIDER_BOUNDS_RUNTIME_OK");
    return;
}

if (args.Contains("--maui-slider-step-runtime-only"))
{
    var probeRoot = new DirectoryInfo(AppContext.BaseDirectory);
    while (probeRoot is not null && !File.Exists(Path.Combine(probeRoot.FullName, "AstCompileProbe.csproj"))) probeRoot = probeRoot.Parent;
    var repo = probeRoot?.Parent?.Parent ?? throw new InvalidOperationException("Repository root not found for MAUI slider step check.");
    var stepHostSource = File.ReadAllText(Path.Combine(repo.FullName, "src", "XPScript.Compiler", "MauiWindowsProgramSource.cs"));
    const string methodSignature = "    internal static double SnapValue(";
    var start = stepHostSource.IndexOf(methodSignature, StringComparison.Ordinal);
    if (start < 0) throw new InvalidOperationException("Production MAUI slider step helper was not found.");
    var methodOpen = stepHostSource.IndexOf('{', start);
    var methodClose = stepHostSource.IndexOf("\n    }", methodOpen, StringComparison.Ordinal);
    var methodOpenBrace = stepHostSource.IndexOf('{', methodOpen);
    var methodCloseBrace = stepHostSource.IndexOf("\n    }", methodOpenBrace + 1, StringComparison.Ordinal);
    var end = methodCloseBrace + "\n    }".Length;
    if (end <= start) throw new InvalidOperationException("Production MAUI slider step helper was not found.");
    var syntax = CSharpSyntaxTree.ParseText("using System; public static class StepProbe { " + stepHostSource[start..end] + " }");
    var stepReferences = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator).Select(path => MetadataReference.CreateFromFile(path));
    var stepCompilation = CSharpCompilation.Create("MauiSliderStepProbe" + Guid.NewGuid().ToString("N"), [syntax], stepReferences, new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
    using var image = new MemoryStream();
    var emitted = stepCompilation.Emit(image);
    if (!emitted.Success) throw new InvalidOperationException(string.Join(Environment.NewLine, emitted.Diagnostics));
    var snap = Assembly.Load(image.ToArray()).GetType("StepProbe")!.GetMethod("SnapValue", BindingFlags.Static | BindingFlags.NonPublic)!;
    double Invoke(double value, double min, double max, double step) => (double)snap.Invoke(null, [value, min, max, step])!;
    if (Invoke(7.3, 0, 10, 0.5) != 7.5 || Invoke(7.7, 0, 10, 0.5) != 7.5 || Invoke(-1, 0, 10, 0.5) != 0 || Invoke(11, 0, 10, 0.5) != 10)
        throw new InvalidOperationException("MAUI Slider step snapping did not snap and bound values as expected.");
    Console.WriteLine("AST_MAUI_SLIDER_STEP_RUNTIME_OK");
    return;
}

if (args.Contains("--maui-date-clamp-runtime-only"))
{
    var probeRoot = new DirectoryInfo(AppContext.BaseDirectory);
    while (probeRoot is not null && !File.Exists(Path.Combine(probeRoot.FullName, "AstCompileProbe.csproj"))) probeRoot = probeRoot.Parent;
    var repo = probeRoot?.Parent?.Parent ?? throw new InvalidOperationException("Repository root not found for MAUI DateField clamp check.");
    var dateHostSource = File.ReadAllText(Path.Combine(repo.FullName, "src", "XPScript.Compiler", "MauiWindowsProgramSource.cs"));
    const string methodSignature = "    internal static DateTime ClampDate(";
    var methodStart = dateHostSource.IndexOf(methodSignature, StringComparison.Ordinal);
    var methodClose = dateHostSource.IndexOf("\n    }", methodStart, StringComparison.Ordinal);
    var methodEnd = methodClose + "\n    }".Length;
    if (methodStart < 0 || methodClose < 0) throw new InvalidOperationException("Production MAUI DateField clamp method was not found.");
    var syntax = CSharpSyntaxTree.ParseText("using System; public static class DateProbe { " + dateHostSource[methodStart..methodEnd] + " }");
    var dateReferences = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator).Select(path => MetadataReference.CreateFromFile(path));
    var dateCompilation = CSharpCompilation.Create("MauiDateClampProbe" + Guid.NewGuid().ToString("N"), [syntax], dateReferences, new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
    using var image = new MemoryStream();
    var emitted = dateCompilation.Emit(image);
    if (!emitted.Success) throw new InvalidOperationException(string.Join(Environment.NewLine, emitted.Diagnostics));
    var clamp = Assembly.Load(image.ToArray()).GetType("DateProbe")!.GetMethod("ClampDate", BindingFlags.Static | BindingFlags.NonPublic)!;
    var minimum = new DateTime(2026, 1, 1);
    var maximum = new DateTime(2026, 12, 31);
    DateTime Invoke(DateTime value, DateTime? min = null, DateTime? max = null) => (DateTime)clamp.Invoke(null, [value, min, max])!;
    if (Invoke(minimum.AddDays(-1), minimum, maximum) != minimum || Invoke(maximum.AddDays(1), minimum, maximum) != maximum || Invoke(new DateTime(2026, 5, 3, 18, 30, 0), minimum, maximum) != new DateTime(2026, 5, 3) || Invoke(minimum.AddDays(-1), minimum, null) != minimum || Invoke(maximum.AddDays(1), null, maximum) != maximum)
        throw new InvalidOperationException("MAUI DateField clamp did not enforce bounds or normalize to a date-only value.");
    if (Invoke(new DateTime(2026, 5, 3, 18, 30, 0), null, null) != new DateTime(2026, 5, 3))
        throw new InvalidOperationException("MAUI DateField clamp did not accept unset nullable bounds.");
    Console.WriteLine("AST_MAUI_DATE_CLAMP_RUNTIME_OK");
    return;
}

if (args.Contains("--maui-layout-runtime-only"))
{
    var probeRoot = new DirectoryInfo(AppContext.BaseDirectory);
    while (probeRoot is not null && !File.Exists(Path.Combine(probeRoot.FullName, "AstCompileProbe.csproj"))) probeRoot = probeRoot.Parent;
    var repo = probeRoot?.Parent?.Parent ?? throw new InvalidOperationException("Repository root not found for MAUI layout runtime check.");
    var layoutHostSource = File.ReadAllText(Path.Combine(repo.FullName, "src", "XPScript.Compiler", "MauiWindowsProgramSource.cs"));
    if (!layoutHostSource.Contains("var grid = new Grid { ColumnSpacing = 0, RowSpacing = 8, Padding = new Thickness(Math.Max(0, padding)) };", StringComparison.Ordinal))
        throw new InvalidOperationException("MAUI UIForm grid rows must have visible vertical separation so adjacent field labels cannot visually collide.");
    if (!layoutHostSource.Contains("var container = new Grid { RowSpacing = 4, Margin = new Thickness(4), Padding = new Thickness(Math.Max(0, field.Padding)), MinimumHeightRequest = 36 };", StringComparison.Ordinal) ||
        !layoutHostSource.Contains("container.Add(label, 0, 0);", StringComparison.Ordinal) ||
        !layoutHostSource.Contains("container.Add(editor, 0, 1);", StringComparison.Ordinal) ||
        !layoutHostSource.Contains("container.Add(validationLabel, 0, 2);", StringComparison.Ordinal))
        throw new InvalidOperationException("MAUI field label, editor, and validation message must occupy explicit auto-sized rows in a Grid.");
    if (!layoutHostSource.Contains("layout.Children.Add(new ScrollView { Content = formContent });", StringComparison.Ordinal) ||
        !layoutHostSource.Contains("layout.Children.Add(buttons);", StringComparison.Ordinal) ||
        !layoutHostSource.Contains("return layout;", StringComparison.Ordinal))
        throw new InvalidOperationException("MAUI UIForm footer buttons must remain outside the scrollable field grid.");
    const string methodSignature = "    private static void ApplyImplicitRows(";
    var methodStart = layoutHostSource.IndexOf(methodSignature, StringComparison.Ordinal);
    var methodEnd = layoutHostSource.IndexOf("\n    }", methodStart, StringComparison.Ordinal) + "\n    }".Length;
    if (methodStart < 0 || methodEnd <= methodStart) throw new InvalidOperationException("Production MAUI ApplyImplicitRows method was not found.");
    var layoutMethod = layoutHostSource[methodStart..methodEnd].Replace("private static void ApplyImplicitRows", "public static void ApplyImplicitRows", StringComparison.Ordinal);
    var probeSource = "using System; using System.Collections.Generic; using System.Linq; using System.Text.Json; " +
        "public sealed class View {} public readonly record struct GridLength { public static GridLength Auto => new(); } " +
        "public sealed class RowDefinition { public RowDefinition(GridLength height) {} } " +
        "public sealed class Grid { public List<RowDefinition> RowDefinitions { get; } = new(); public List<(View View, int Column, int Row)> Cells { get; } = new(); " +
        "public void Add(View view, int column, int row) => Cells.Add((view, column, row)); public static void SetColumnSpan(View view, int span) {} public static void SetRowSpan(View view, int span) {} } " +
        "public static class LayoutProbe { " + layoutMethod + " " +
        "public static int[] Rows(int[] specifiedRows) { var grid = new Grid(); var children = new List<(int Order, View View, int Row, int Column, int ColumnSpan, int RowSpan)>(); " +
        "for (var index = 0; index < specifiedRows.Length; index++) children.Add((index, new View(), specifiedRows[index], 0, 1, 1)); " +
        "ApplyImplicitRows(grid, children); return grid.Cells.Select(cell => cell.Row).ToArray(); } " +
        "public static int[] SpanRows() { var grid = new Grid(); var children = new List<(int Order, View View, int Row, int Column, int ColumnSpan, int RowSpan)> { (0, new View(), -1, 0, 1, 1), (1, new View(), 1, 0, 1, 3), (2, new View(), -1, 0, 1, 1) }; " +
        "ApplyImplicitRows(grid, children); return grid.Cells.Select(cell => cell.Row).ToArray(); } }";
    var syntax = CSharpSyntaxTree.ParseText(probeSource);
    var layoutReferences = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator).Select(path => MetadataReference.CreateFromFile(path));
    var layoutCompilation = CSharpCompilation.Create("MauiLayoutProbe" + Guid.NewGuid().ToString("N"), [syntax], layoutReferences,
        new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));
    using var image = new MemoryStream();
    var emitted = layoutCompilation.Emit(image);
    if (!emitted.Success) throw new InvalidOperationException(string.Join(Environment.NewLine, emitted.Diagnostics));
    var rows = Assembly.Load(image.ToArray()).GetType("LayoutProbe")!.GetMethod("Rows")!;
    var implicitRows = (int[])rows.Invoke(null, [new[] { -1, -1, -1 }])!;
    var mixedRows = (int[])rows.Invoke(null, [new[] { -1, 2, -1 }])!;
    var explicitFirstRows = (int[])rows.Invoke(null, [new[] { 4, -1, -1 }])!;
    var sameRowCollision = (int[])rows.Invoke(null, [new[] { -1, 0, -1 }])!;
    var spanRows = (int[])Assembly.Load(image.ToArray()).GetType("LayoutProbe")!.GetMethod("SpanRows")!.Invoke(null, null)!;
    if (!implicitRows.SequenceEqual([0, 1, 2]) || !mixedRows.SequenceEqual([0, 2, 3]) || !explicitFirstRows.SequenceEqual([4, 5, 6]) || !sameRowCollision.SequenceEqual([1, 0, 2]) || !spanRows.SequenceEqual([0, 1, 4]))
        throw new InvalidOperationException($"MAUI implicit row flow failed. implicit=[{string.Join(',', implicitRows)}], mixed=[{string.Join(',', mixedRows)}], explicit-first=[{string.Join(',', explicitFirstRows)}], same-row=[{string.Join(',', sameRowCollision)}], spans=[{string.Join(',', spanRows)}]");
    Console.WriteLine("AST_MAUI_IMPLICIT_LAYOUT_RUNTIME_OK");
    return;
}

if (args.Contains("--maui-positioned-layout-runtime-only"))
{
    var probeRoot = new DirectoryInfo(AppContext.BaseDirectory);
    while (probeRoot is not null && !File.Exists(Path.Combine(probeRoot.FullName, "AstCompileProbe.csproj"))) probeRoot = probeRoot.Parent;
    var repo = probeRoot?.Parent?.Parent ?? throw new InvalidOperationException("Repository root not found for MAUI positioned layout check.");
    var layoutHostSource = File.ReadAllText(Path.Combine(repo.FullName, "src", "XPScript.Compiler", "MauiWindowsProgramSource.cs"));
    static string ExtractMethod(string source, string signature, string access)
    {
        var start = source.IndexOf(signature, StringComparison.Ordinal);
        if (start < 0) throw new InvalidOperationException($"Production MAUI layout method was not found: {signature}");
        var close = source.IndexOf("\n    }", start, StringComparison.Ordinal);
        if (close < 0) throw new InvalidOperationException($"Production MAUI layout method did not close: {signature}");
        return source[start..(close + "\n    }".Length)].Replace("private static void ", access + " static void ", StringComparison.Ordinal);
    }
    var addPositioned = ExtractMethod(layoutHostSource, "    private static void AddPositioned(", "public");
    var applyImplicitRows = ExtractMethod(layoutHostSource, "    private static void ApplyImplicitRows(", "public");
    var probeSource = "using System; using System.Collections.Generic; using System.Linq; " +
        "public class View { public int RowSpan { get; set; } public int ColumnSpan { get; set; } } " +
        "public sealed class VerticalStackLayout { public List<View> Children { get; } = new(); } " +
        "public sealed class Border : View { public object? Content { get; set; } } " +
        "public sealed class ScrollView : View { public object? Content { get; set; } } " +
        "public readonly record struct GridLength { public static GridLength Star => new(); public static GridLength Auto => new(); } " +
        "public sealed class ColumnDefinition { public ColumnDefinition(GridLength width) {} } " +
        "public sealed class RowDefinition { public RowDefinition(GridLength height) {} } " +
        "public sealed class Grid : View { public List<ColumnDefinition> ColumnDefinitions { get; } = new(); public List<RowDefinition> RowDefinitions { get; } = new(); " +
        "public List<(View View, int Column, int Row)> Cells { get; } = new(); public void Add(View view, int column, int row) => Cells.Add((view, column, row)); " +
        "public static void SetColumnSpan(View view, int span) => view.ColumnSpan = span; public static void SetRowSpan(View view, int span) => view.RowSpan = span; } " +
        "public static class LayoutProbe { " + addPositioned + " " + applyImplicitRows + " " +
        "public static object[] Run() { " +
        "var root = new Grid(); var nestedGrid = new Grid(); var cardStack = new VerticalStackLayout(); var card = new Border { Content = cardStack }; " +
        "var gridViews = new Dictionary<string, Grid> { [\"nested\"] = nestedGrid }; var componentViews = new Dictionary<string, View> { [\"card\"] = card }; " +
        "var rootOrder = new List<(int Order, View View, int Row, int Column, int ColumnSpan, int RowSpan)>(); " +
        "var nestedOrder = new Dictionary<string, List<(int Order, View View, int Row, int Column, int ColumnSpan, int RowSpan)>> { [\"nested\"] = new() }; " +
        "var first = new View(); var explicitCell = new View(); var nestedCell = new View(); var cardChild = new View(); var clampedCell = new View(); " +
        "AddPositioned(\"\", first, 0, 0, 1, 1, root, gridViews, componentViews, nestedOrder, rootOrder, 2); " +
        "AddPositioned(\"\", explicitCell, 2, 3, 2, 3, root, gridViews, componentViews, nestedOrder, rootOrder, 0); " +
        "AddPositioned(\"nested\", nestedCell, 1, 2, 3, 2, root, gridViews, componentViews, nestedOrder, rootOrder, 0); " +
        "AddPositioned(\"card\", cardChild, 0, 0, 1, 1, root, gridViews, componentViews, nestedOrder, rootOrder, 1); " +
        "AddPositioned(\"\", clampedCell, 70, 70, 100, 100, root, gridViews, componentViews, nestedOrder, rootOrder, 3); " +
        "ApplyImplicitRows(root, rootOrder); ApplyImplicitRows(nestedGrid, nestedOrder[\"nested\"]); " +
        "return new object[] { root.Cells.Select(cell => cell.Row).ToArray(), root.Cells.Select(cell => cell.Column).ToArray(), root.ColumnDefinitions.Count, explicitCell.ColumnSpan, explicitCell.RowSpan, nestedGrid.Cells.Select(cell => cell.Row).ToArray(), nestedGrid.Cells.Select(cell => cell.Column).ToArray(), nestedCell.ColumnSpan, nestedCell.RowSpan, clampedCell.ColumnSpan, clampedCell.RowSpan, cardStack.Children.Count, root.Cells.Count }; } }";
    var syntax = CSharpSyntaxTree.ParseText(probeSource);
    var positionedLayoutReferences = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator).Select(path => MetadataReference.CreateFromFile(path));
    var positionedLayoutCompilation = CSharpCompilation.Create("MauiPositionedLayoutProbe" + Guid.NewGuid().ToString("N"), [syntax], positionedLayoutReferences,
        new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));
    using var image = new MemoryStream();
    var emitted = positionedLayoutCompilation.Emit(image);
    if (!emitted.Success) throw new InvalidOperationException(string.Join(Environment.NewLine, emitted.Diagnostics));
    var run = Assembly.Load(image.ToArray()).GetType("LayoutProbe")!.GetMethod("Run")!;
    var result = (object[])run.Invoke(null, null)!;
    var rootRows = (int[])result[0];
    var rootColumns = (int[])result[1];
    var rootColumnDefinitions = (int)result[2];
    var explicitColumnSpan = (int)result[3];
    var explicitRowSpan = (int)result[4];
    var nestedRows = (int[])result[5];
    var nestedColumns = (int[])result[6];
    var nestedColumnSpan = (int)result[7];
    var nestedRowSpan = (int)result[8];
    var clampedColumnSpan = (int)result[9];
    var clampedRowSpan = (int)result[10];
    var cardChildren = (int)result[11];
    var rootCount = (int)result[12];
    if (!rootRows.SequenceEqual([1, 4, 69]) || !rootColumns.SequenceEqual([2, 0, 69]) || rootColumnDefinitions != 70 || explicitColumnSpan != 2 || explicitRowSpan != 3 ||
        !nestedRows.SequenceEqual([0]) || !nestedColumns.SequenceEqual([1]) || nestedColumnSpan != 3 || nestedRowSpan != 2 || clampedColumnSpan != 64 || clampedRowSpan != 64 || cardChildren != 1 || rootCount != 3)
        throw new InvalidOperationException($"MAUI positioned layout mismatch. rows=[{string.Join(',', rootRows)}], columns=[{string.Join(',', rootColumns)}], columnDefinitions={rootColumnDefinitions}, spans={explicitColumnSpan}x{explicitRowSpan}, nested=[{string.Join(',', nestedRows)}]/[{string.Join(',', nestedColumns)}] span={nestedColumnSpan}x{nestedRowSpan}, clamped={clampedColumnSpan}x{clampedRowSpan}, cardChildren={cardChildren}, rootCount={rootCount}");
    Console.WriteLine("AST_MAUI_POSITIONED_LAYOUT_RUNTIME_OK");
    return;
}

if (args.Contains("--maui-scroll-focus-windows-only"))
{
    if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException("MAUI scroll focus probe is Windows-only.");
    var probeRoot = new DirectoryInfo(AppContext.BaseDirectory);
    while (probeRoot is not null && !File.Exists(Path.Combine(probeRoot.FullName, "AstCompileProbe.csproj"))) probeRoot = probeRoot.Parent;
    var repo = probeRoot?.Parent?.Parent ?? throw new InvalidOperationException("Repository root not found for MAUI scroll focus check.");
    var fixture = Path.Combine(repo.FullName, "tests", "ast-compile-probe", "maui-scroll-focus-probe.xps");
    var output = Path.Combine(repo.FullName, "out", "maui-scroll-focus-windows-runtime");
    var start = new System.Diagnostics.ProcessStartInfo("dotnet") { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
    start.ArgumentList.Add("run");
    start.ArgumentList.Add("--project");
    start.ArgumentList.Add(Path.Combine(repo.FullName, "src", "XPScript.Compiler", "XPScript.Compiler.csproj"));
    start.ArgumentList.Add("-c");
    start.ArgumentList.Add("Release");
    start.ArgumentList.Add("--");
    start.ArgumentList.Add("compile");
    start.ArgumentList.Add(fixture);
    start.ArgumentList.Add("--platform");
    start.ArgumentList.Add("maui-windows");
    start.ArgumentList.Add("-o");
    start.ArgumentList.Add(output);
    start.ArgumentList.Add("--debug");
    start.ArgumentList.Add("--runtime");
    start.ArgumentList.Add("false");
    using var build = System.Diagnostics.Process.Start(start) ?? throw new InvalidOperationException("Could not start the MAUI scroll focus fixture build.");
    var stdout = build.StandardOutput.ReadToEndAsync();
    var stderr = build.StandardError.ReadToEndAsync();
    if (!build.WaitForExit(300_000)) { build.Kill(true); throw new TimeoutException($"MAUI scroll focus fixture build timed out. Source: {fixture}"); }
    var buildOutput = stdout.GetAwaiter().GetResult() + stderr.GetAwaiter().GetResult();
    if (build.ExitCode != 0 || !File.Exists(Path.Combine(output, "Generated.exe")))
        throw new InvalidOperationException($"MAUI scroll focus fixture build failed. Source: {fixture}{Environment.NewLine}{buildOutput}");
    Console.WriteLine("AST_MAUI_SCROLL_FOCUS_FIXTURE_COMPILE_OK");
    return;
}

if (args.Contains("--desktop-multiselect-submit-runtime-only"))
{
    var desktopReaderMethod = typeof(DesktopFormHost).GetMethod("ReadEditorValue", BindingFlags.NonPublic | BindingFlags.Static)
        ?? throw new InvalidOperationException("Production Desktop ReadEditorValue method was not found.");
    DesktopFormField Field(string type) => new("choices", "Choices", type, false, null, null, null, null, null,
        [new DesktopFormOption("North", "north"), new DesktopFormOption("West", "west"), new DesktopFormOption("EU", "eu"), new DesktopFormOption("APAC", "apac")]);
    JsonElement Read(string type, Control editor) => (JsonElement)(desktopReaderMethod.Invoke(null, [Field(type), editor])
        ?? throw new InvalidOperationException($"Desktop ReadEditorValue returned null for {type}."));
    var multiSelect = new ListBox { SelectionMode = SelectionMode.Multiple };
    multiSelect.SelectedItems!.Add(Field("MultiSelect").Options[0]);
    multiSelect.SelectedItems!.Add(Field("MultiSelect").Options[1]);
    var multiList = new ListBox { SelectionMode = SelectionMode.Multiple };
    multiList.SelectedItems!.Add(Field("MultiListBox").Options[2]);
    multiList.SelectedItems!.Add(Field("MultiListBox").Options[3]);
    var checkGroup = new StackPanel();
    checkGroup.Children.Add(new CheckBox { IsChecked = true, Tag = "red" });
    checkGroup.Children.Add(new CheckBox { IsChecked = false, Tag = "green" });
    checkGroup.Children.Add(new CheckBox { IsChecked = true, Tag = "blue" });
    var values = new Dictionary<string, JsonElement>
    {
        ["multiSelect"] = Read("MultiSelect", multiSelect),
        ["multiList"] = Read("MultiListBox", multiList),
        ["checkGroup"] = Read("CheckBoxGroup", checkGroup)
    };
    var json = System.Text.Json.JsonSerializer.Serialize(values);
    using var document = System.Text.Json.JsonDocument.Parse(json);
    var root = document.RootElement;
    if (!root.GetProperty("multiSelect").EnumerateArray().Select(value => value.GetString()).SequenceEqual(["north", "west"]) ||
        !root.GetProperty("multiList").EnumerateArray().Select(value => value.GetString()).SequenceEqual(["eu", "apac"]) ||
        !root.GetProperty("checkGroup").EnumerateArray().Select(value => value.GetString()).SequenceEqual(["red", "blue"]))
        throw new InvalidOperationException("Desktop multi-choice form values were not preserved as selected-value arrays: " + json);
    Console.WriteLine("AST_DESKTOP_MULTISELECT_SUBMIT_ARRAYS_OK");
    return;
}

if (args.Contains("--maui-layout-render-runtime-only"))
{
    var probeRoot = new DirectoryInfo(AppContext.BaseDirectory);
    while (probeRoot is not null && !Directory.Exists(Path.Combine(probeRoot.FullName, "src", "XPScript.Compiler"))) probeRoot = probeRoot.Parent;
    var repo = probeRoot?.FullName ?? throw new InvalidOperationException("Repository root not found for MAUI layout render check.");
    var host = File.ReadAllText(Path.Combine(repo, "src", "XPScript.Compiler", "MauiWindowsProgramSource.cs"));
    foreach (var contract in new[]
    {
        "public System.Text.Json.Nodes.JsonObject ToJson() => (System.Text.Json.Nodes.JsonObject)data.DeepClone();",
        "var grid = new Grid { ColumnSpacing = 0, RowSpacing = 8, Padding = new Thickness(Math.Max(0, padding)) };",
        "var container = new Grid { RowSpacing = 4, Margin = new Thickness(4), Padding = new Thickness(Math.Max(0, field.Padding)), MinimumHeightRequest = 36 };",
        "Padding = new Thickness(Math.Max(0, field.Padding))",
        "AutomationId = field.Name + \"__label\"",
        "container.Add(label, 0, 0);",
        "container.Add(editor, 0, 1);",
        "container.Add(validationLabel, 0, 2);",
        "private static void AddPositioned("
    })
        if (!host.Contains(contract, StringComparison.Ordinal)) throw new InvalidOperationException("MAUI label layout renderer contract is missing: " + contract);
    Console.WriteLine("AST_MAUI_LAYOUT_RENDER_ORDER_OK");
    Console.WriteLine("AST_MAUI_LAYOUT_RENDER_LABEL_EDITOR_ORDER_OK");
    return;
}
if (args.Contains("--maui-readonly-enabled-runtime-only"))
{
    var probeRoot = new DirectoryInfo(AppContext.BaseDirectory);
    while (probeRoot is not null && !Directory.Exists(Path.Combine(probeRoot.FullName, "src", "XPScript.Compiler"))) probeRoot = probeRoot.Parent;
    var repo = probeRoot?.FullName ?? throw new InvalidOperationException("Repository root not found for MAUI read-only enabled-state check.");
    var host = File.ReadAllText(Path.Combine(repo, "src", "XPScript.Compiler", "MauiWindowsProgramSource.cs"));
    foreach (var contract in new[]
    {
        "bool IsParentEnabled(string parentId)",
        "if (!state.GridOwnEnabled.GetValueOrDefault(parentId, true)) return false;",
        "if (!state.FieldOwnEnabled.GetValueOrDefault(parentField.Key, true)) return false;",
        "editor.IsEnabled = enabled;",
        "if (state.FieldReadOnly.GetValueOrDefault(name, false) && editor is CheckBox or Switch) enabled = false;",
        "if (editor is FileFieldView fileField) fileField.SetEnabled(enabled && !state.FieldReadOnly.GetValueOrDefault(name, false));",
        "if (editor is CameraPreviewFieldView cameraPreview) cameraPreview.SetEnabled(enabled && !state.FieldReadOnly.GetValueOrDefault(name, false));",
        "container.IsEnabled = state.FieldOwnEnabled.GetValueOrDefault(name, true) && IsParentEnabled(state.FieldParentIds.GetValueOrDefault(name, string.Empty));",
        "button.IsEnabled = state.ButtonOwnEnabled.GetValueOrDefault(name, true) && IsParentEnabled(state.ButtonParentIds.GetValueOrDefault(name, string.Empty));",
        "grid.IsEnabled = state.GridOwnEnabled.GetValueOrDefault(id, true) && IsParentEnabled(state.GridParentIds.GetValueOrDefault(id, string.Empty));",
        "public void SetReadOnly(bool readOnly)"
    })
        if (!host.Contains(contract, StringComparison.Ordinal)) throw new InvalidOperationException("MAUI enabled/read-only behavior is missing: " + contract);
    if (!host.Contains("enabledState.FieldReadOnly[name] = readOnly.GetBoolean();", StringComparison.Ordinal))
        throw new InvalidOperationException("MAUI reactive read-only changes are not retained for CheckBox/Switch enabled-state restoration.");
    var methodStart = host.IndexOf("    private static void ApplyOwnEnabledState(", StringComparison.Ordinal);
    var methodEnd = host.IndexOf("    private sealed class EnabledState(", methodStart, StringComparison.Ordinal);
    if (methodStart < 0 || methodEnd < 0) throw new InvalidOperationException("Production MAUI enabled-state method was not found.");
    var enabledMethod = host[methodStart..methodEnd].Replace("private static void ApplyOwnEnabledState", "public static void ApplyOwnEnabledState", StringComparison.Ordinal);
    var stateStart = methodEnd;
    var stateEnd = host.IndexOf("\n    private static void WireChangeEvent", stateStart, StringComparison.Ordinal);
    if (stateEnd < 0) throw new InvalidOperationException("Production MAUI enabled-state holder was not found.");
    var focusStart = host.IndexOf("    private sealed class FocusProperties(", StringComparison.Ordinal);
    var focusEnd = host.IndexOf("\n    }", focusStart, StringComparison.Ordinal) + "\n    }".Length;
    if (focusStart < 0 || focusEnd <= focusStart) throw new InvalidOperationException("Production MAUI focus properties holder was not found.");
    var focusClass = host[focusStart..focusEnd].Replace("private sealed class FocusProperties", "public sealed class FocusProperties", StringComparison.Ordinal);
    var stateClass = host[stateStart..stateEnd].Replace("private sealed class EnabledState(", "public sealed class EnabledState(", StringComparison.Ordinal).Trim();
    var memberEnd = stateClass.LastIndexOf("\n    }", StringComparison.Ordinal);
    if (memberEnd >= 0) stateClass = stateClass[..memberEnd] + "\n";
    var enabledProbeSource = "using System; using System.Collections.Generic; using System.Linq; namespace EnabledStateProbe { " +
        "public sealed class FormRequest { public FormField[] Fields { get; set; } = Array.Empty<FormField>(); public FormGrid[] Grids { get; set; } = Array.Empty<FormGrid>(); public FormButton[] Buttons { get; set; } = Array.Empty<FormButton>(); public FormTab[] Tabs { get; set; } = Array.Empty<FormTab>(); public string ActiveTab { get; set; } = string.Empty; } public sealed class FormField { public string Name { get; set; } = string.Empty; public string ParentId { get; set; } = string.Empty; public string TabName { get; set; } = string.Empty; } public sealed class FormGrid { public string Id { get; set; } = string.Empty; public string ParentId { get; set; } = string.Empty; public string TabName { get; set; } = string.Empty; } public sealed class FormButton { public string Name { get; set; } = string.Empty; public string ParentId { get; set; } = string.Empty; public string TabName { get; set; } = string.Empty; } public sealed class FormTab { public string Name { get; set; } = string.Empty; } public class View { public bool IsEnabled { get; set; } public bool IsVisible { get; set; } } public class Button : View { } public class Grid : View { } public class CheckBox : View { } public class Switch : View { } public class FileFieldView : View { public bool ChildEnabled; public void SetEnabled(bool value) => ChildEnabled = value; } public class CameraPreviewFieldView : View { public bool ChildEnabled; public void SetEnabled(bool value) => ChildEnabled = value; } public class MonthFieldView : View { public bool ChildEnabled; public void SetEnabled(bool value) => ChildEnabled = value; } public class WeekFieldView : View { public bool ChildEnabled; public void SetEnabled(bool value) => ChildEnabled = value; } public class MauiCarouselView : View { public bool ChildEnabled; public void SetEnabled(bool value) => ChildEnabled = value; } " + focusClass + " " +
        stateClass + " } public static class Host { public static void ApplyOwnEnabledState(EnabledState? state) {" + enabledMethod[(enabledMethod.IndexOf('{') + 1)..enabledMethod.LastIndexOf('}')] + "} } " +
        "public static class Probe { public static bool[] Verify() { var parent=new Grid(); var child=new Entry(); var offChild=new Entry(); var filePicker=new FileFieldView(); var cameraPicker=new CameraPreviewFieldView(); var nested=new MonthFieldView(); var button=new Button(); var readOnlyCheck=new CheckBox(); var readOnlySwitch=new Switch(); var fprops=new Dictionary<string,FocusProperties>(); var bprops=new Dictionary<string,FocusProperties>(); var request=new FormRequest(); var s=new EnabledState(request,new Dictionary<string,View>{{\"child\",child},{\"off\",offChild},{\"file\",filePicker},{\"camera\",cameraPicker},{\"month\",nested},{\"readonlyCheck\",readOnlyCheck},{\"readonlySwitch\",readOnlySwitch}},new Dictionary<string,View>(),new Dictionary<string,Button>{{\"button\",button}},new Dictionary<string,Grid>{{\"g\",parent}},new Dictionary<string,Grid>(),new Dictionary<string,bool>{{\"child\",true},{\"off\",false},{\"file\",true},{\"camera\",true},{\"month\",true},{\"readonlyCheck\",true},{\"readonlySwitch\",true}},new Dictionary<string,bool>{{\"button\",true}},new Dictionary<string,bool>{{\"g\",true}},new Dictionary<string,bool>(),new Dictionary<string,bool>(),new Dictionary<string,bool>(),new Dictionary<string,string>{{\"child\",\"g\"},{\"off\",\"g\"},{\"file\",\"g\"},{\"camera\",\"g\"},{\"month\",\"g\"},{\"readonlyCheck\",\"g\"},{\"readonlySwitch\",\"g\"}},new Dictionary<string,string>{{\"button\",\"g\"}},new Dictionary<string,string>(),new Dictionary<string,string>{{\"child\",\"f1\"},{\"off\",\"f2\"},{\"file\",\"f-file\"},{\"camera\",\"f-camera\"},{\"readonlyCheck\",\"f3\"},{\"readonlySwitch\",\"f4\"}},new Dictionary<string,bool>{{\"file\",false},{\"camera\",false},{\"readonlyCheck\",true},{\"readonlySwitch\",true}},fprops,bprops,new Dictionary<string,View>()); Host.ApplyOwnEnabledState(s); var initial=child.IsEnabled && !offChild.IsEnabled && filePicker.ChildEnabled && cameraPicker.ChildEnabled && nested.ChildEnabled && button.IsEnabled && !readOnlyCheck.IsEnabled && !readOnlySwitch.IsEnabled; s.FieldReadOnly[\"file\"]=true; s.FieldReadOnly[\"camera\"]=true; Host.ApplyOwnEnabledState(s); var readOnly=!filePicker.ChildEnabled && !cameraPicker.ChildEnabled && filePicker.IsEnabled && cameraPicker.IsEnabled; s.GridOwnEnabled[\"g\"]=false; Host.ApplyOwnEnabledState(s); var disabled=!child.IsEnabled && !offChild.IsEnabled && !filePicker.ChildEnabled && !cameraPicker.ChildEnabled && !nested.ChildEnabled && !button.IsEnabled && !parent.IsEnabled; s.GridOwnEnabled[\"g\"]=true; Host.ApplyOwnEnabledState(s); var restored=child.IsEnabled && !offChild.IsEnabled && !filePicker.ChildEnabled && !cameraPicker.ChildEnabled && nested.ChildEnabled && button.IsEnabled && parent.IsEnabled && !readOnlyCheck.IsEnabled && !readOnlySwitch.IsEnabled; s.FieldReadOnly[\"file\"]=false; s.FieldReadOnly[\"camera\"]=false; Host.ApplyOwnEnabledState(s); var writable=filePicker.ChildEnabled && cameraPicker.ChildEnabled; return new[]{initial,readOnly,disabled,restored,writable}; } } public class Entry : View { } }";
    var enabledSyntax = CSharpSyntaxTree.ParseText(enabledProbeSource);
    var enabledReferences = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator).Select(path => MetadataReference.CreateFromFile(path));
    var enabledCompilation = CSharpCompilation.Create("MauiEnabledStateProbe" + Guid.NewGuid().ToString("N"), [enabledSyntax], enabledReferences, new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
    using var enabledImage = new MemoryStream();
    var enabledEmit = enabledCompilation.Emit(enabledImage);
    if (!enabledEmit.Success) throw new InvalidOperationException(string.Join(Environment.NewLine, enabledEmit.Diagnostics) + Environment.NewLine + string.Join(Environment.NewLine, enabledProbeSource.Split('\n').Select((line, index) => $"{index + 1}: {line}")));
    var enabledAssembly = Assembly.Load(enabledImage.ToArray());
    var enabledResults = (bool[])enabledAssembly.GetType("EnabledStateProbe.Probe")!.GetMethod("Verify")!.Invoke(null, null)!;
    if (!enabledResults.All(value => value)) throw new InvalidOperationException("MAUI inherited enabled state failed: " + string.Join(",", enabledResults));
    Console.WriteLine("AST_MAUI_READONLY_ENABLED_STATE_RUNTIME_OK");
    return;
}
if (args.Contains("--maui-required-help-runtime-only"))
{
    var probeRoot = new DirectoryInfo(AppContext.BaseDirectory);
    while (probeRoot is not null && !Directory.Exists(Path.Combine(probeRoot.FullName, "src", "XPScript.Compiler"))) probeRoot = probeRoot.Parent;
    var repo = probeRoot?.FullName ?? throw new InvalidOperationException("Repository root not found for MAUI required accessibility check.");
    var host = File.ReadAllText(Path.Combine(repo, "src", "XPScript.Compiler", "MauiWindowsProgramSource.cs"));
    const string signature = "internal static string FormatAccessibilityHelp(";
    var start = host.IndexOf(signature, StringComparison.Ordinal);
    var end = start < 0 ? -1 : host.IndexOf("    private static void ApplyAccessibility(", start, StringComparison.Ordinal);
    if (start < 0 || end < 0) throw new InvalidOperationException("Production MAUI accessibility help formatter was not found.");
    var requiredMethod = host[start..end];
    var probeSource = "using System; using System.Collections.Generic; public static class RequiredHelpProbe { " + requiredMethod + " public static string[] Verify() => new[] { FormatAccessibilityHelp(\"Details\", \"Enter account name\", true), FormatAccessibilityHelp(\"Details\", \"Enter account name\", false), FormatAccessibilityHelp(\"\", \"\", true), FormatAccessibilityHelp(\"\", \"\", false) }; }";
    var syntax = CSharpSyntaxTree.ParseText(probeSource);
    var requiredReferences = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator).Select(path => MetadataReference.CreateFromFile(path));
    var requiredCompilation = CSharpCompilation.Create("MauiRequiredHelpProbe" + Guid.NewGuid().ToString("N"), [syntax], requiredReferences, new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
    using var image = new MemoryStream();
    var emitted = requiredCompilation.Emit(image);
    if (!emitted.Success) throw new InvalidOperationException(string.Join(Environment.NewLine, emitted.Diagnostics));
    var result = (string[])Assembly.Load(image.ToArray()).GetType("RequiredHelpProbe")!.GetMethod("Verify")!.Invoke(null, null)!;
    if (!result.SequenceEqual(["Details Enter account name Required.", "Details Enter account name", "Required.", string.Empty]))
        throw new InvalidOperationException("MAUI required accessibility help did not add/remove the required marker correctly: " + string.Join(" | ", result));
    Console.WriteLine("AST_MAUI_REQUIRED_ACCESSIBILITY_HELP_RUNTIME_OK");
    return;
}
if (args.Contains("--maui-accessibility-runtime-only"))
{
    var probeRoot = new DirectoryInfo(AppContext.BaseDirectory);
    while (probeRoot is not null && !Directory.Exists(Path.Combine(probeRoot.FullName, "src", "XPScript.Compiler"))) probeRoot = probeRoot.Parent;
    var repo = probeRoot?.FullName ?? throw new InvalidOperationException("Repository root not found for MAUI accessibility check.");
    var host = File.ReadAllText(Path.Combine(repo, "src", "XPScript.Compiler", "MauiWindowsProgramSource.cs"));
    const string focusSignature = "    private sealed class FocusProperties(";
    const string accessibilitySignature = "    private static void ApplyAccessibility(";
    var focusStart = host.IndexOf(focusSignature, StringComparison.Ordinal);
    var focusEnd = focusStart < 0 ? -1 : host.IndexOf("\n    }", focusStart, StringComparison.Ordinal) + "\n    }".Length;
    var accessibilityStart = host.IndexOf(accessibilitySignature, StringComparison.Ordinal);
    var accessibilityEnd = accessibilityStart < 0 ? -1 : host.IndexOf("\n    }", accessibilityStart, StringComparison.Ordinal) + "\n    }".Length;
    if (focusStart < 0 || focusEnd <= focusStart || accessibilityStart < 0 || accessibilityEnd <= accessibilityStart)
        throw new InvalidOperationException("Production MAUI accessibility helpers were not found.");
    var focusClass = host[focusStart..focusEnd].Replace("private sealed class FocusProperties", "public sealed class FocusProperties", StringComparison.Ordinal);
    var accessibility = host[accessibilityStart..accessibilityEnd].Replace("private static void ApplyAccessibility", "public static void ApplyAccessibility", StringComparison.Ordinal);
    var probeSource = """
using System;
#nullable enable
using View = ProbeView;
using AutomationProperties = Microsoft.Maui.Controls.AutomationProperties;
using SemanticProperties = Microsoft.Maui.Controls.SemanticProperties;
namespace Microsoft.Maui.Controls {
    public class View { public Handler? Handler { get; set; } public event EventHandler? HandlerChanged; }
    public sealed class Handler { public object? PlatformView { get; set; } }
    public static class AutomationProperties { public static void SetName(View view, string? value) => ((ProbeView)view).Name = value; public static void SetHelpText(View view, string? value) => ((ProbeView)view).Help = value; public static void SetIsInAccessibleTree(View view, bool value) => ((ProbeView)view).InTree = value; }
    public static class SemanticProperties { public static void SetHint(View view, string? value) => ((ProbeView)view).Hint = value; }
}
namespace Microsoft.UI.Xaml { public class FrameworkElement { public bool IsTabStop { get; set; } public bool AllowFocusOnInteraction { get; set; } public int TabIndex { get; set; } } }
public sealed class ProbeView : Microsoft.Maui.Controls.View { public string? Name, Hint, Help; public bool InTree; }
public static class Probe {
""" + focusClass + "\n" + accessibility + """
    public static bool[] Verify() {
        var visible = new ProbeView();
        ApplyAccessibility(visible, "Save appointment", "Saves this appointment", "Required.", new FocusProperties(true, true, false, 30), false);
        var hidden = new ProbeView();
        ApplyAccessibility(hidden, "", "", "", new FocusProperties(true, true, true, 40), false);
        return new[] { visible.Name == "Save appointment", visible.Hint == "Saves this appointment", visible.Help == "Required.", visible.InTree, !hidden.InTree };
    }
}
""";
    var syntax = CSharpSyntaxTree.ParseText(probeSource);
    var accessibilityReferences = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator).Select(path => MetadataReference.CreateFromFile(path));
    var accessibilityCompilation = CSharpCompilation.Create("MauiAccessibilityProbe" + Guid.NewGuid().ToString("N"), [syntax], accessibilityReferences, new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
    using var accessibilityImage = new MemoryStream();
    var accessibilityEmit = accessibilityCompilation.Emit(accessibilityImage);
    if (!accessibilityEmit.Success) throw new InvalidOperationException(string.Join(Environment.NewLine, accessibilityEmit.Diagnostics));
    var results = (bool[])Assembly.Load(accessibilityImage.ToArray()).GetType("Probe")!.GetMethod("Verify")!.Invoke(null, null)!;
    if (!results.All(value => value)) throw new InvalidOperationException("MAUI accessibility properties were not applied correctly: " + string.Join(",", results));
    Console.WriteLine("AST_MAUI_ACCESSIBILITY_PROPERTIES_RUNTIME_OK");
    return;
}
if (args.Contains("--maui-announcement-priority-runtime-only"))
{
    var probeRoot = new DirectoryInfo(AppContext.BaseDirectory);
    while (probeRoot is not null && !Directory.Exists(Path.Combine(probeRoot.FullName, "src", "XPScript.Compiler"))) probeRoot = probeRoot.Parent;
    var repo = probeRoot?.FullName ?? throw new InvalidOperationException("Repository root not found for MAUI announcement priority check.");
    var host = File.ReadAllText(Path.Combine(repo, "src", "XPScript.Compiler", "MauiWindowsProgramSource.cs"));
    const string signature = "    internal static Microsoft.UI.Xaml.Automation.Peers.AutomationLiveSetting ParseAnnouncementPriority(";
    var start = host.IndexOf(signature, StringComparison.Ordinal);
    var end = start < 0 ? -1 : host.IndexOf("\n\n", start, StringComparison.Ordinal);
    if (start < 0 || end < 0) throw new InvalidOperationException("Production MAUI announcement-priority mapper was not found.");
    var priorityMethod = host[start..end].Replace("internal static Microsoft.UI.Xaml.Automation.Peers.AutomationLiveSetting ParseAnnouncementPriority", "public static Microsoft.UI.Xaml.Automation.Peers.AutomationLiveSetting ParseAnnouncementPriority", StringComparison.Ordinal);
    var probeSource = "using System; namespace Microsoft.UI.Xaml.Automation.Peers { public enum AutomationLiveSetting { Off, Polite, Assertive } } public static class Probe { " + priorityMethod + " public static bool[] Verify() => new[] { ParseAnnouncementPriority(\"Assertive\") == Microsoft.UI.Xaml.Automation.Peers.AutomationLiveSetting.Assertive, ParseAnnouncementPriority(\"assertive\") == Microsoft.UI.Xaml.Automation.Peers.AutomationLiveSetting.Assertive, ParseAnnouncementPriority(\"Polite\") == Microsoft.UI.Xaml.Automation.Peers.AutomationLiveSetting.Polite, ParseAnnouncementPriority(\"Off\") == Microsoft.UI.Xaml.Automation.Peers.AutomationLiveSetting.Polite, ParseAnnouncementPriority(null) == Microsoft.UI.Xaml.Automation.Peers.AutomationLiveSetting.Polite }; }";
    var syntax = CSharpSyntaxTree.ParseText(probeSource);
    var announcementReferences = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator).Select(path => MetadataReference.CreateFromFile(path));
    var announcementCompilation = CSharpCompilation.Create("MauiAnnouncementPriorityProbe" + Guid.NewGuid().ToString("N"), [syntax], announcementReferences, new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
    using var announcementImage = new MemoryStream();
    var announcementEmit = announcementCompilation.Emit(announcementImage);
    if (!announcementEmit.Success) throw new InvalidOperationException(string.Join(Environment.NewLine, announcementEmit.Diagnostics));
    var results = (bool[])Assembly.Load(announcementImage.ToArray()).GetType("Probe")!.GetMethod("Verify")!.Invoke(null, null)!;
    if (!results.All(value => value)) throw new InvalidOperationException("MAUI live-region announcement priority mapping failed: " + string.Join(",", results));
    if (!host.Contains("AutomationProperties.SetLiveSetting(nativeAnnouncement, liveSetting);", StringComparison.Ordinal))
        throw new InvalidOperationException("MAUI announcement label does not apply the mapped native live-region priority.");
    if (!host.Contains("FrameworkElementAutomationPeer.CreatePeerForElement(nativeAnnouncement)?", StringComparison.Ordinal) ||
        !host.Contains("RaiseAutomationEvent(Microsoft.UI.Xaml.Automation.Peers.AutomationEvents.LiveRegionChanged);", StringComparison.Ordinal))
        throw new InvalidOperationException("MAUI announcements do not raise a native UI Automation LiveRegionChanged event.");
    if (!host.Contains("Task.Delay(1000).ContinueWith", StringComparison.Ordinal))
        throw new InvalidOperationException("MAUI announcement region is removed before assistive technology can observe it.");
    if (!host.Contains("Announce(request.InstanceId, announcement, definition.AccessibleLive);", StringComparison.Ordinal))
        throw new InvalidOperationException("MAUI field AccessibleLive changes do not use the priority-aware announcement path.");
    if (!host.Contains("Announce(request.InstanceId, validationSummary.Text, \"Assertive\");", StringComparison.Ordinal))
        throw new InvalidOperationException("MAUI validation summaries do not use the assertive live-region announcement path.");
    Console.WriteLine("AST_MAUI_ANNOUNCEMENT_PRIORITY_RUNTIME_OK");
    return;
}
if (args.Contains("--maui-progress-reactive-runtime-only"))
{
    var probeRoot = new DirectoryInfo(AppContext.BaseDirectory);
    while (probeRoot is not null && !Directory.Exists(Path.Combine(probeRoot.FullName, "src", "XPScript.Compiler"))) probeRoot = probeRoot.Parent;
    var repo = probeRoot?.FullName ?? throw new InvalidOperationException("Repository root not found for MAUI progress reactive state check.");
    var host = File.ReadAllText(Path.Combine(repo, "src", "XPScript.Compiler", "MauiWindowsProgramSource.cs"));
    foreach (var contract in new[]
    {
        "progress.Progress = NormalizeProgress(progressNumber);",
        "activity.IsRunning = running.GetBoolean();",
        "IsRunning = field.ActivityRunning, IsVisible = field.ActivityRunning",
        "\"ActivityIndicator\" => new ActivityIndicator { IsRunning = field.ActivityRunning, IsVisible = field.ActivityRunning },",
        "\"ProgressBar\" => CreateProgressBar(field),",
        "if (field.ProgressIndeterminate) return new ActivityIndicator { IsRunning = true, IsVisible = field.Visible, IsEnabled = field.Enabled };",
        "return new ProgressBar { Progress = NormalizeProgress(field.ProgressValue), IsVisible = field.Visible, IsEnabled = field.Enabled };",
        "internal static double NormalizeProgress(double value) => double.IsFinite(value) ? Math.Clamp(value, 0, 1) : 0;",
        "Progress = NormalizeProgress(field.ProgressValue)"
    })
        if (!host.Contains(contract, StringComparison.Ordinal)) throw new InvalidOperationException("MAUI progress/activity reactive state contract is missing: " + contract);
    const string signature = "internal static double NormalizeProgress(";
    var start = host.IndexOf(signature, StringComparison.Ordinal);
    var end = host.IndexOf(';', start);
    if (start < 0 || end < 0) throw new InvalidOperationException("Production MAUI progress normalizer is missing.");
    var progressMethod = host[start..(end + 1)];
    var progressFactoryStart = host.IndexOf("    private static View CreateProgressBar(FormField field)", StringComparison.Ordinal);
    var progressFactoryEnd = host.IndexOf("    private sealed class ColorFieldView", progressFactoryStart, StringComparison.Ordinal);
    if (progressFactoryStart < 0 || progressFactoryEnd <= progressFactoryStart) throw new InvalidOperationException("Production MAUI ProgressBar factory was not found.");
    var progressFactory = host[progressFactoryStart..progressFactoryEnd];
    var progressSwitchStart = progressFactory.IndexOf("if (field.ProgressIndeterminate)", StringComparison.Ordinal);
    var progressSwitchEnd = progressFactory.IndexOf("\n    }", progressSwitchStart, StringComparison.Ordinal);
    if (progressSwitchStart < 0 || progressSwitchEnd <= progressSwitchStart) throw new InvalidOperationException("Production MAUI determinate/indeterminate factory branches were not found.");
    var progressBranches = progressFactory[progressSwitchStart..progressSwitchEnd];
    var creationStart = host.IndexOf("\"ActivityIndicator\" => new ActivityIndicator { IsRunning = field.ActivityRunning, IsVisible = field.ActivityRunning },", StringComparison.Ordinal);
    if (creationStart < 0) throw new InvalidOperationException("MAUI initial ActivityIndicator factory mapping was not found.");
    const string visibilityAssignment = "editor.IsVisible = field.Visible;";
    var visibilityStart = host.IndexOf(visibilityAssignment, creationStart, StringComparison.Ordinal);
    if (visibilityStart < 0) throw new InvalidOperationException("MAUI field visibility assignment following ActivityIndicator construction was not found.");
    const string runningSetter = "activity.IsRunning = running.GetBoolean();";
    var setterStart = host.IndexOf(runningSetter, visibilityStart, StringComparison.Ordinal);
    if (setterStart < 0) throw new InvalidOperationException("MAUI reactive ActivityIndicator running setter was not found.");
    var initialFactory = host[creationStart..host.IndexOf('\n', creationStart)].Trim();
    initialFactory = initialFactory[(initialFactory.IndexOf("=>", StringComparison.Ordinal) + 2)..].Trim().TrimEnd(',');
    var reactiveSetter = host[setterStart..host.IndexOf('\n', setterStart)].Trim();
    var activityProbeSource = "using System; using System.Text.Json; public sealed class ActivityIndicator { public bool IsRunning { get; set; } public bool IsVisible { get; set; } } public sealed class Field { public bool ActivityRunning { get; set; } public bool Visible { get; set; } } public static class ActivityProbe { public static string Verify() { " +
        "var field = new Field { ActivityRunning = true, Visible = false }; var editor = " + initialFactory + "; " + visibilityAssignment + " if (!editor.IsRunning || editor.IsVisible) throw new Exception(\"Initially running hidden ActivityIndicator state is wrong.\"); " +
        "field.ActivityRunning = false; field.Visible = true; editor = " + initialFactory + "; " + visibilityAssignment + " if (editor.IsRunning || !editor.IsVisible) throw new Exception(\"Initially stopped visible ActivityIndicator state is wrong.\"); " +
        "using var hiddenUpdate = JsonDocument.Parse(\"true\"); var running = hiddenUpdate.RootElement; var activity = new ActivityIndicator { IsRunning = false, IsVisible = false }; " + reactiveSetter + " if (!activity.IsRunning || activity.IsVisible) throw new Exception(\"Reactive ActivityIndicator start changed independent visibility.\"); " +
        "using var stopUpdate = JsonDocument.Parse(\"false\"); running = stopUpdate.RootElement; activity = new ActivityIndicator { IsRunning = true, IsVisible = true }; " + reactiveSetter + " if (activity.IsRunning || !activity.IsVisible) throw new Exception(\"Reactive ActivityIndicator stop changed independent visibility.\"); return \"AST_MAUI_ACTIVITY_RUNNING_VISIBILITY_RUNTIME_OK\"; } }";
    var activitySyntax = CSharpSyntaxTree.ParseText(activityProbeSource);
    var activityProbeCompilation = CSharpCompilation.Create("MauiActivityProbe" + Guid.NewGuid().ToString("N"), [activitySyntax], ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator).Select(path => MetadataReference.CreateFromFile(path)), new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
    using var activityImage = new MemoryStream();
    var activityEmit = activityProbeCompilation.Emit(activityImage);
    if (!activityEmit.Success) throw new InvalidOperationException(string.Join(Environment.NewLine, activityEmit.Diagnostics));
    var activityResult = (string)Assembly.Load(activityImage.ToArray()).GetType("ActivityProbe")!.GetMethod("Verify")!.Invoke(null, null)!;
    var syntax = CSharpSyntaxTree.ParseText("using System; public class View { public bool IsVisible {get;set;} public bool IsEnabled {get;set;} } public sealed class ActivityIndicator : View { public bool IsRunning {get;set;} } public sealed class ProgressBar : View { public double Progress {get;set;} } public sealed class Field { public bool ProgressIndeterminate {get;set;} public bool Visible {get;set;} public bool Enabled {get;set;} public double ProgressValue {get;set;} } public static class ProgressProbe { " + progressMethod + " public static View CreateProgressBar(Field field) { " + progressBranches + " } public static double[] Verify() { var determinate = (ProgressBar)CreateProgressBar(new Field { ProgressValue = 0.4, Visible = true, Enabled = true }); var above = (ProgressBar)CreateProgressBar(new Field { ProgressValue = 3, Visible = false, Enabled = false }); var indeterminate = (ActivityIndicator)CreateProgressBar(new Field { ProgressIndeterminate = true, Visible = false, Enabled = true }); return new[] { NormalizeProgress(-1), NormalizeProgress(0.35), NormalizeProgress(2), NormalizeProgress(double.NaN), determinate.Progress, determinate.IsVisible ? 1d : 0d, determinate.IsEnabled ? 1d : 0d, above.Progress, above.IsVisible ? 1d : 0d, above.IsEnabled ? 1d : 0d, indeterminate.IsRunning ? 1d : 0d, indeterminate.IsVisible ? 1d : 0d, indeterminate.IsEnabled ? 1d : 0d }; } }");
    var progressProbeReferences = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator).Select(path => MetadataReference.CreateFromFile(path));
    var progressProbeCompilation = CSharpCompilation.Create("MauiProgressProbe" + Guid.NewGuid().ToString("N"), [syntax], progressProbeReferences, new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
    using var image = new MemoryStream();
    var progressProbeEmitted = progressProbeCompilation.Emit(image);
    if (!progressProbeEmitted.Success) throw new InvalidOperationException(string.Join(Environment.NewLine, progressProbeEmitted.Diagnostics));
    var values = (double[])Assembly.Load(image.ToArray()).GetType("ProgressProbe")!.GetMethod("Verify")!.Invoke(null, null)!;
    if (!values.SequenceEqual([0d, 0.35d, 1d, 0d, 0.4d, 1d, 1d, 1d, 0d, 0d, 1d, 0d, 1d])) throw new InvalidOperationException("MAUI ProgressBar initial state or normalization failed: " + string.Join(",", values));
    Console.WriteLine(activityResult);
    Console.WriteLine("AST_MAUI_PROGRESS_ACTIVITY_REACTIVE_STATE_OK");
    return;
}
if (args.Contains("--maui-grid-background-reactive-runtime-only"))
{
    var probeRoot = new DirectoryInfo(AppContext.BaseDirectory);
    while (probeRoot is not null && !Directory.Exists(Path.Combine(probeRoot.FullName, "src", "XPScript.Compiler"))) probeRoot = probeRoot.Parent;
    var repo = probeRoot?.FullName ?? throw new InvalidOperationException("Repository root not found for MAUI grid background reactive check.");
    var host = File.ReadAllText(Path.Combine(repo, "src", "XPScript.Compiler", "MauiWindowsProgramSource.cs"));
    const string backgroundAssignment = "view.BackgroundColor = Color.TryParse(background.GetString(), out var parsedBackground) ? parsedBackground : Colors.Transparent;";
    const string paddingAssignment = "view.Padding = new Thickness(Math.Max(0, parsedPadding));";
    var backgroundAssignmentStart = host.IndexOf(backgroundAssignment, StringComparison.Ordinal);
    var paddingAssignmentStart = host.IndexOf(paddingAssignment, StringComparison.Ordinal);
    if (backgroundAssignmentStart < 0 || paddingAssignmentStart < 0 ||
        !host.Contains("if (grid.TryGetProperty(\"background\", out var background) && background.ValueKind == JsonValueKind.String)", StringComparison.Ordinal) ||
        !host.Contains("if (grid.TryGetProperty(\"padding\", out var padding) && padding.ValueKind == JsonValueKind.Number && padding.TryGetDouble(out var parsedPadding))", StringComparison.Ordinal))
        throw new InvalidOperationException("Production MAUI reactive grid background/padding assignments were not found.");
    var backgroundProductionAssignment = host[host.LastIndexOf("if (grid.TryGetProperty(\"background\"", backgroundAssignmentStart, StringComparison.Ordinal)..host.IndexOf('\n', backgroundAssignmentStart)].Trim();
    var paddingProductionAssignment = host[host.LastIndexOf("if (grid.TryGetProperty(\"padding\"", paddingAssignmentStart, StringComparison.Ordinal)..host.IndexOf('\n', paddingAssignmentStart)].Trim();
    var gridProbeSource = "using System; using System.Text.Json; public static class Colors { public static string Transparent => \"transparent\"; } public static class Color { public static bool TryParse(string? value, out string parsed) { parsed=value??string.Empty; return parsed is \"#112233\" or \"#AABBCC\"; } } public readonly record struct Thickness(double Value); public sealed class Grid { public string BackgroundColor {get;set;}=\"transparent\"; public Thickness Padding {get;set;} } public static class Probe { private static void Apply(Grid view, JsonElement grid) { " + backgroundProductionAssignment + " " + paddingProductionAssignment + " } public static string[] Verify() { var view=new Grid(); using var first=JsonDocument.Parse(\"{\\\"background\\\":\\\"#112233\\\",\\\"padding\\\":12}\"); Apply(view,first.RootElement); var set=view.BackgroundColor; var setPadding=view.Padding.Value; using var clear=JsonDocument.Parse(\"{\\\"background\\\":\\\"\\\",\\\"padding\\\":0}\"); Apply(view,clear.RootElement); var cleared=view.BackgroundColor; var clearedPadding=view.Padding.Value; view.BackgroundColor=\"#AABBCC\"; using var invalid=JsonDocument.Parse(\"{\\\"background\\\":\\\"not-a-color\\\",\\\"padding\\\":-2}\"); Apply(view,invalid.RootElement); var malformed=view.BackgroundColor; var invalidPadding=view.Padding.Value; view.BackgroundColor=\"#AABBCC\"; using var nonString=JsonDocument.Parse(\"{\\\"background\\\":42,\\\"padding\\\":\\\"bad\\\"}\"); Apply(view,nonString.RootElement); return new[]{set,cleared,malformed,view.BackgroundColor,setPadding.ToString(System.Globalization.CultureInfo.InvariantCulture),clearedPadding.ToString(System.Globalization.CultureInfo.InvariantCulture),invalidPadding.ToString(System.Globalization.CultureInfo.InvariantCulture),view.Padding.Value.ToString(System.Globalization.CultureInfo.InvariantCulture)}; } }";
    var gridProbeSyntax = CSharpSyntaxTree.ParseText(gridProbeSource);
    var gridProbeReferences = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator).Select(path => MetadataReference.CreateFromFile(path));
    var gridProbeCompilation = CSharpCompilation.Create("MauiGridBackgroundProbe" + Guid.NewGuid().ToString("N"), [gridProbeSyntax], gridProbeReferences, new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));
    using var image = new MemoryStream();
    var emitted = gridProbeCompilation.Emit(image);
    if (!emitted.Success) throw new InvalidOperationException(string.Join(Environment.NewLine, emitted.Diagnostics));
    var values = (string[])Assembly.Load(image.ToArray()).GetType("Probe")!.GetMethod("Verify")!.Invoke(null, null)!;
    if (!values.SequenceEqual(["#112233", "transparent", "transparent", "#AABBCC", "12", "0", "0", "0"])) throw new InvalidOperationException("MAUI reactive grid background/padding update, clear, and invalid-state behavior failed: " + string.Join("|", values));
    Console.WriteLine("AST_MAUI_GRID_APPEARANCE_REACTIVE_RUNTIME_OK");
    return;
}
if (args.Contains("--maui-button-result-runtime-only"))
{
    var probeRoot = new DirectoryInfo(AppContext.BaseDirectory);
    while (probeRoot is not null && !File.Exists(Path.Combine(probeRoot.FullName, "AstCompileProbe.csproj"))) probeRoot = probeRoot.Parent;
    var repo = probeRoot?.Parent?.Parent ?? throw new InvalidOperationException("Repository root not found for MAUI button result check.");
    var hostSource = File.ReadAllText(Path.Combine(repo.FullName, "src", "XPScript.Compiler", "MauiWindowsProgramSource.cs"));
    const string resultMarker = "if (accepted && (!button.HasClickHandler || button.Result.Length > 0))";
    var resultStart = hostSource.IndexOf(resultMarker, StringComparison.Ordinal);
    var resultEnd = resultStart < 0 ? -1 : hostSource.IndexOf("));", resultStart, StringComparison.Ordinal) + "));".Length;
    var clickPathVerified = hostSource.Contains("var dispatch = button.HasClickHandler", StringComparison.Ordinal) &&
        hostSource.Contains("dispatch?.Invoke(null, [request.InstanceId, \"click:\" + button.Name, submittedValues])", StringComparison.Ordinal) &&
        hostSource.Contains("if (accepted && (!button.HasClickHandler || button.Result.Length > 0))", StringComparison.Ordinal);
    if (resultStart < 0 || resultEnd <= resultStart || !clickPathVerified)
        throw new InvalidOperationException("MAUI OnClick buttons must dispatch as events without closing the form; unhandled buttons must retain result completion.");
    var completionStatement = hostSource[resultStart..resultEnd].Trim().Replace("values = buttonSubmittedValues", "values = ReadValues()", StringComparison.Ordinal);
    completionStatement = completionStatement.Replace("if (accepted && (!button.HasClickHandler || button.Result.Length > 0))", "if (accepted)", StringComparison.Ordinal);
    var buttonResultSource = "using System; using System.Text.Json; public sealed class Button { public string Result { get; init; } = string.Empty; public string Name { get; init; } = string.Empty; public bool HasClickHandler { get; init; } } " +
        "public sealed class Completion { public string? Result { get; private set; } public void TrySetResult(string result) => Result = result; } " +
        "public static class ProbeEntry { private static object ReadValues() => new { name = \"Ada\" }; private static string Get(Button button, bool accepted) { var completion = new Completion(); " + completionStatement + " return completion.Result ?? string.Empty; } " +
        "public static string EmptyResult() => Get(new Button { Name = \"save\" }, true); " +
        "public static string ExplicitResult() => Get(new Button { Name = \"save\", Result = \"saved\" }, true); " +
        "public static string RejectedResult() => Get(new Button { Name = \"save\", Result = \"saved\" }, false); }";
    var buttonResultSyntax = CSharpSyntaxTree.ParseText(buttonResultSource);
    var buttonResultReferences = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator).Select(path => MetadataReference.CreateFromFile(path));
    var buttonResultCompilation = CSharpCompilation.Create("MauiButtonResultProbe" + Guid.NewGuid().ToString("N"), [buttonResultSyntax], buttonResultReferences,
        new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));
    using var image = new MemoryStream();
    var emitted = buttonResultCompilation.Emit(image);
    if (!emitted.Success) throw new InvalidOperationException(string.Join(Environment.NewLine, emitted.Diagnostics));
    var entry = Assembly.Load(image.ToArray()).GetType("ProbeEntry")!;
    var defaultJson = (string)entry.GetMethod("EmptyResult")!.Invoke(null, null)!;
    var explicitJson = (string)entry.GetMethod("ExplicitResult")!.Invoke(null, null)!;
    var rejectedJson = (string)entry.GetMethod("RejectedResult")!.Invoke(null, null)!;
    using var defaultDocument = System.Text.Json.JsonDocument.Parse(defaultJson);
    using var explicitDocument = System.Text.Json.JsonDocument.Parse(explicitJson);
    var defaultResult = defaultDocument.RootElement.GetProperty("result").GetString();
    var explicitResult = explicitDocument.RootElement.GetProperty("result").GetString();
    var defaultValue = defaultDocument.RootElement.GetProperty("values").GetProperty("name").GetString();
    if (defaultResult != "save" || explicitResult != "saved" || defaultValue != "Ada" || rejectedJson.Length != 0)
        throw new InvalidOperationException($"MAUI custom button result parity/rejection failed. default={defaultResult}, explicit={explicitResult}, rejected='{rejectedJson}'");
    Console.WriteLine("AST_MAUI_BUTTON_RESULT_PARITY_OK");
    return;
}

if (args.Contains("--maui-access-key-runtime-only"))
{
    var probeRoot = new DirectoryInfo(AppContext.BaseDirectory);
    while (probeRoot is not null && !File.Exists(Path.Combine(probeRoot.FullName, "AstCompileProbe.csproj"))) probeRoot = probeRoot.Parent;
    var repo = probeRoot?.Parent?.Parent ?? throw new InvalidOperationException("Repository root not found for MAUI AccessKey check.");
    var hostSource = File.ReadAllText(Path.Combine(repo.FullName, "src", "XPScript.Compiler", "MauiWindowsProgramSource.cs"));
    const string methodSignature = "    private static void AttachButtonAccessKey(Button button)";
    var methodStart = hostSource.IndexOf(methodSignature, StringComparison.Ordinal);
    const string methodEndMarker = "\n    private static bool TryCreateKeyboardAccelerator";
    var methodEnd = methodStart < 0 ? -1 : hostSource.IndexOf(methodEndMarker, methodStart, StringComparison.Ordinal);
    if (methodStart < 0 || methodEnd <= methodStart) throw new InvalidOperationException("Production MAUI AttachButtonAccessKey method was not found or did not close.");
    var accessKeyMethod = hostSource[methodStart..methodEnd].Trim();
    var accessKeySource = """
        using System;
        namespace Microsoft.UI.Xaml.Input { public sealed class AccessKeyInvokedEventArgs : EventArgs { public bool Handled { get; set; } } public delegate void AccessKeyInvokedEventHandler(Microsoft.UI.Xaml.UIElement sender, AccessKeyInvokedEventArgs args); }
        namespace Microsoft.UI.Xaml { public class UIElement { } public sealed class Handler { public object? PlatformView { get; init; } } }
        namespace Microsoft.UI.Xaml.Controls { public sealed class Button : Microsoft.UI.Xaml.UIElement { public event Microsoft.UI.Xaml.Input.AccessKeyInvokedEventHandler? AccessKeyInvoked; public void InvokeAccessKey(out bool handled) { var args = new Microsoft.UI.Xaml.Input.AccessKeyInvokedEventArgs(); AccessKeyInvoked?.Invoke(this, args); handled = args.Handled; } } }
        public sealed class Button { public bool IsEnabled { get; set; } = true; public bool IsVisible { get; set; } = true; public int ClickCount { get; private set; } public Microsoft.UI.Xaml.Handler? Handler { get; set; } public event EventHandler? HandlerChanged; public void SendClicked() => ClickCount++; public void RaiseHandlerChanged() => HandlerChanged?.Invoke(this, EventArgs.Empty); }
        public static class Probe {
        """ + accessKeyMethod + """
        public static string Verify() {
            var native = new Microsoft.UI.Xaml.Controls.Button();
            var button = new Button { Handler = new Microsoft.UI.Xaml.Handler { PlatformView = native } };
            AttachButtonAccessKey(button);
            native.InvokeAccessKey(out var handled);
            if (!handled || button.ClickCount != 1) throw new Exception("Enabled button access key did not dispatch exactly one normal click.");
            button.RaiseHandlerChanged();
            native.InvokeAccessKey(out handled);
            if (!handled || button.ClickCount != 2) throw new Exception("AccessKey handler was duplicated after HandlerChanged.");
            button.IsEnabled = false;
            native.InvokeAccessKey(out handled);
            if (handled || button.ClickCount != 2) throw new Exception("Disabled button access key dispatched a click.");
            button.IsEnabled = true;
            button.IsVisible = false;
            native.InvokeAccessKey(out handled);
            if (handled || button.ClickCount != 2) throw new Exception("Hidden button access key dispatched a click.");
            return "AST_MAUI_ACCESS_KEY_DISPATCH_RUNTIME_OK";
        } }
        """;
    var accessKeySyntax = CSharpSyntaxTree.ParseText(accessKeySource);
    var accessKeyReferences = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator).Select(path => MetadataReference.CreateFromFile(path));
    var accessKeyCompilation = CSharpCompilation.Create("MauiAccessKeyProbe" + Guid.NewGuid().ToString("N"), [accessKeySyntax], accessKeyReferences, new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
    using var image = new MemoryStream();
    var accessKeyEmitted = accessKeyCompilation.Emit(image);
    if (!accessKeyEmitted.Success) throw new InvalidOperationException(string.Join(Environment.NewLine, accessKeyEmitted.Diagnostics));
    var result = (string)Assembly.Load(image.ToArray()).GetType("Probe")!.GetMethod("Verify")!.Invoke(null, null)!;
    Console.WriteLine(result);
    return;
}

if (args.Contains("--maui-color-palette-runtime-only"))
{
    var probeRoot = new DirectoryInfo(AppContext.BaseDirectory);
    while (probeRoot is not null && !File.Exists(Path.Combine(probeRoot.FullName, "AstCompileProbe.csproj"))) probeRoot = probeRoot.Parent;
    var repo = probeRoot?.Parent?.Parent ?? throw new InvalidOperationException("Repository root not found for MAUI color palette check.");
    var hostSource = File.ReadAllText(Path.Combine(repo.FullName, "src", "XPScript.Compiler", "MauiWindowsProgramSource.cs"));
    if (!hostSource.Contains("case ColorFieldView colorField: colorField.ValueChanged += Dispatch;", StringComparison.Ordinal) ||
        !hostSource.Contains("ValueChanged?.Invoke();", StringComparison.Ordinal))
        throw new InvalidOperationException("MAUI ColorField changes are not wired through the shared UIForm change dispatcher.");
    const string mapSignature = "    private static Color ColorMapColorAt(";
    const string hexSignature = "    private static string ToHexColor(";
    const string classSignature = "    private sealed class ColorFieldView : VerticalStackLayout";
    var mapStart = hostSource.IndexOf(mapSignature, StringComparison.Ordinal);
    var mapEnd = hostSource.IndexOf("\n    }", mapStart, StringComparison.Ordinal) + "\n    }".Length;
    var hexStart = hostSource.IndexOf(hexSignature, mapEnd, StringComparison.Ordinal);
    var hexEnd = hostSource.IndexOf("\n    }", hexStart, StringComparison.Ordinal) + "\n    }".Length;
    var classStart = hostSource.IndexOf(classSignature, StringComparison.Ordinal);
    var classEnd = hostSource.IndexOf("\n    }", classStart, StringComparison.Ordinal) + "\n    }".Length;
    if (mapStart < 0 || mapEnd <= mapStart || hexStart < 0 || hexEnd <= hexStart || classStart < 0 || classEnd <= classStart)
        throw new InvalidOperationException("MAUI production ColorField palette implementation was not found.");
    var mapMethod = hostSource[mapStart..mapEnd].Replace("private static Color ColorMapColorAt", "public static Color ColorMapColorAt", StringComparison.Ordinal);
    var hexMethod = hostSource[hexStart..hexEnd].Replace("private static string ToHexColor", "public static string ToHexColor", StringComparison.Ordinal);
    var colorClass = hostSource[classStart..classEnd].Replace("private sealed class ColorFieldView", "public sealed class ColorFieldView", StringComparison.Ordinal);
    colorClass = colorClass.Replace("FieldText(field)", "field.Value.GetString() ?? string.Empty", StringComparison.Ordinal);
    foreach (var contract in new[] { "const int columns = 18;", "const int rows = 8;", "_palette.Add(swatch, column, row);", "_settingPaletteValue = true;", "_palette.IsVisible = false;", "ValueChanged?.Invoke();", "if (!_settingPaletteValue) ValueChanged?.Invoke();", "AutomationProperties.SetName(swatch, \"Select \" + ToHexColor(color));" })
        if (!colorClass.Contains(contract, StringComparison.Ordinal)) throw new InvalidOperationException("MAUI ColorField palette interaction contract is missing: " + contract);
    var colorPaletteSource = "using System; using System.Collections.Generic; using System.Linq; using System.Text.Json; using Microsoft.Maui.Controls; " +
        "namespace Microsoft.Maui.Controls { public readonly record struct Color(byte R, byte G, byte B) { public double Red => R / 255d; public double Green => G / 255d; public double Blue => B / 255d; public static Color FromRgb(byte red, byte green, byte blue) => new(red, green, blue); } " +
        "public static class Colors { public static Color Transparent => new(0,0,0); public static Color White => new(255,255,255); } " +
        "public class View { public bool IsVisible { get; set; } public bool IsEnabled { get; set; } = true; public object? BindingContext { get; set; } public string AutomationId { get; set; } = string.Empty; } " +
        "public class Layout : View { public List<View> Children { get; } = new(); public void Add(View view, int column, int row) => Children.Add(view); } " +
        "public class VerticalStackLayout : Layout { public double Spacing { get; set; } } public class HorizontalStackLayout : Layout { public double Spacing { get; set; } } " +
        "public class Grid : Layout { public double ColumnSpacing { get; set; } public double RowSpacing { get; set; } public Thickness Padding { get; set; } public Color BackgroundColor { get; set; } public List<ColumnDefinition> ColumnDefinitions { get; } = new(); public List<RowDefinition> RowDefinitions { get; } = new(); } " +
        "public readonly record struct Thickness(double Value) { public static implicit operator Thickness(double value) => new(value); } public readonly record struct GridLength { public static GridLength Auto => new(); } " +
        "public sealed class ColumnDefinition(GridLength width) { } public sealed class RowDefinition(GridLength height) { } " +
        "public class Entry : View { private string? _text; public string? Text { get => _text; set { if (_text == value) return; var old = _text; _text = value; TextChanged?.Invoke(this, new TextChangedEventArgs(old, value)); } } public string? Placeholder { get; set; } public bool IsReadOnly { get; set; } public int MaxLength { get; set; } public event EventHandler<TextChangedEventArgs>? TextChanged; public void SetText(string value) => Text = value; } " +
        "public sealed class TextChangedEventArgs(string? oldTextValue, string? newTextValue) : EventArgs { public string? OldTextValue { get; } = oldTextValue; public string? NewTextValue { get; } = newTextValue; } " +
        "public class BoxView : View { public double WidthRequest { get; set; } public double HeightRequest { get; set; } public LayoutOptions VerticalOptions { get; set; } public Color Color { get; set; } } " +
        "public readonly record struct LayoutOptions { public static LayoutOptions Center => new(); } public class Button : View { public string? Text { get; set; } public double WidthRequest { get; set; } public double HeightRequest { get; set; } public Thickness Padding { get; set; } public Color BackgroundColor { get; set; } public event EventHandler? Clicked; public void Click() => Clicked?.Invoke(this, EventArgs.Empty); } " +
        "public static class AutomationProperties { public static void SetName(View view, string value) => view.AutomationId += \"|\" + value; } } " +
        "public sealed record FormField(string Name, string Label, string Font, double FontSize, string Background, bool Enabled, bool ReadOnly, JsonElement Value); " +
        "public static class MauiColorPaletteProbe { " + mapMethod + " " + hexMethod + " " +
        colorClass + " public static string[] Verify() { var field = new FormField(\"color\", \"Color\", \"\", 0, \"\", true, false, JsonDocument.Parse(\"\\\"#336699\\\"\").RootElement.Clone()); var view = new ColorFieldView(field); var changes = 0; view.ValueChanged += () => changes++; var choose = (Button)((HorizontalStackLayout)view.Children[0]).Children[2]; var palette = (Grid)view.Children[1]; choose.Click(); if (!palette.IsVisible || palette.Children.Count != 144) throw new Exception(\"Palette did not expose all 144 swatches.\"); ((Button)palette.Children[6 * 18 + 4]).Click(); if (palette.IsVisible || view.Value == \"#336699\" || view.Value.Length != 7 || changes != 1) throw new Exception(\"Swatch selection did not update value and dispatch exactly once: \" + view.Value + \"/\" + changes); var before = changes; ((HorizontalStackLayout)view.Children[0]).Children.OfType<Entry>().Single().SetText(\"#123456\"); if (view.Value != \"#123456\" || changes != before + 1) throw new Exception(\"Typed color change did not dispatch once.\"); return new[] { view.Value, changes.ToString() }; } }";
    var colorPaletteSyntax = CSharpSyntaxTree.ParseText(colorPaletteSource);
    var colorPaletteReferences = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator).Select(path => MetadataReference.CreateFromFile(path));
    var colorPaletteCompilation = CSharpCompilation.Create("MauiColorPaletteProbe" + Guid.NewGuid().ToString("N"), [colorPaletteSyntax], colorPaletteReferences,
        new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));
    using var image = new MemoryStream();
    var emitted = colorPaletteCompilation.Emit(image);
    if (!emitted.Success) throw new InvalidOperationException(string.Join(Environment.NewLine, emitted.Diagnostics));
    var values = (string[])Assembly.Load(image.ToArray()).GetType("MauiColorPaletteProbe")!.GetMethod("Verify")!.Invoke(null, null)!;
    if (values[0] != "#123456" || values[1] != "2")
        throw new InvalidOperationException("MAUI ColorField palette interaction failed: " + string.Join(",", values));
    Console.WriteLine("AST_MAUI_COLOR_PALETTE_RUNTIME_OK");
    return;
}

if (args.Contains("--maui-listview-rightclick-runtime-only"))
{
    var probeRoot = new DirectoryInfo(AppContext.BaseDirectory);
    while (probeRoot is not null && !File.Exists(Path.Combine(probeRoot.FullName, "AstCompileProbe.csproj"))) probeRoot = probeRoot.Parent;
    var repo = probeRoot?.Parent?.Parent ?? throw new InvalidOperationException("Repository root not found for MAUI ListView right-click check.");
    var hostSource = File.ReadAllText(Path.Combine(repo.FullName, "src", "XPScript.Compiler", "MauiWindowsProgramSource.cs"));
    foreach (var contract in new[]
    {
        "if (_field.HasRightClickHandler)",
        "RightTappedEvent,",
        "RightTappedEventHandler((_, args) =>",
        "DispatchPointer(Array.IndexOf(_rows, item), \"rightclick\", selectClickedRow: true);",
        "row.BindingContext is MauiListRow item)",
        "DispatchPointer(Array.IndexOf(_rows, item), \"rightclick\", selectClickedRow: true);",
        "DispatchPointer(Array.IndexOf(_rows, item), \"click\", selectClickedRow: true);",
        "DispatchPointer(Array.IndexOf(_rows, item), \"doubleclick\", selectClickedRow: true);",
        "private void DispatchPointer(int clickedIndex, string kind, bool selectClickedRow)",
        "if (editor is ListViewControl listView)",
        "listView.SetRows(listViewRows);",
        "listView.SetSelection(selectedIndexes);",
        "public void SetRows(JsonElement rows)",
        "public void SetSelection(JsonElement indexes)",
        "_collection.ItemsSource = _displayRows;",
        "_collection.SelectedItems.Clear();",
        "if (_restoringSelection) return;",
        "if (!_collection.SelectedItems.Contains(_rows[clickedIndex])) _collection.SelectedItems.Add(_rows[clickedIndex]);",
        "else _collection.SelectedItem = _rows[clickedIndex];"
    })
        if (!hostSource.Contains(contract, StringComparison.Ordinal)) throw new InvalidOperationException("MAUI ListView row right-click routing contract is missing: " + contract);
    if (hostSource.Split("if (ReferenceEquals(attachedNativeRow, nativeRow)) return;", StringSplitOptions.None).Length - 1 != 2)
        throw new InvalidOperationException("MAUI ListView native double-click and right-click handlers must attach once per native row element.");
    if (!hostSource.Contains("var attachedNativeElements = new HashSet<Microsoft.UI.Xaml.UIElement>(ReferenceEqualityComparer.Instance);", StringComparison.Ordinal) ||
        !hostSource.Contains("descendant.Handler?.PlatformView is not Microsoft.UI.Xaml.UIElement nativeElement || !attachedNativeElements.Add(nativeElement)", StringComparison.Ordinal))
        throw new InvalidOperationException("MAUI component right-click and keyboard handlers must attach once per native element.");

    var methodStart = hostSource.IndexOf("        private void RefreshRows()", StringComparison.Ordinal);
    var methodEnd = hostSource.IndexOf("        private void Dispatch(string kind", methodStart, StringComparison.Ordinal);
    if (methodStart < 0 || methodEnd < 0) throw new InvalidOperationException("Production MAUI ListView reactive row methods were not found.");
    var stateMethods = hostSource[methodStart..methodEnd];
    var stateProbeSource = "using System; using System.Linq; using System.Text.Json; using System.Collections.Generic; " +
        "public sealed class MauiListRow(string[] cells, System.Text.Json.Nodes.JsonObject data) { public string[] Cells { get; } = cells; public System.Text.Json.Nodes.JsonObject Data { get; } = data; public string Id => Data[\"id\"]?.GetValue<string>() ?? string.Empty; } " +
        "public sealed record FormColumn(string Value); public sealed class FormField { public FormColumn[] ListColumns { get; } = [new FormColumn(\"id\"), new FormColumn(\"name\"), new FormColumn(\"score\")]; } " +
        "public sealed class Collection { public object? ItemsSource { get; set; } public List<object> SelectedItems { get; } = new(); } " +
        "public sealed class Probe { private readonly Collection _collection = new(); private MauiListRow[] _rows = Array.Empty<MauiListRow>(); private MauiListRow[] _displayRows = Array.Empty<MauiListRow>(); private bool _restoringSelection; private bool _filterEnabled; private bool _sortable; private bool _sortAscending; private string _sortColumn = string.Empty; private string _filterText = string.Empty; private readonly FormField _field = new(); private MauiListRow[] SelectedRows => _collection.SelectedItems.OfType<MauiListRow>().ToArray(); " +
        stateMethods +
        "public string[] Verify() { using var rows = JsonDocument.Parse(\"[{\\\"id\\\":\\\"a\\\",\\\"name\\\":\\\"Beta\\\",\\\"score\\\":10},{\\\"id\\\":\\\"b\\\",\\\"name\\\":\\\"alpha\\\",\\\"score\\\":2},{\\\"id\\\":\\\"c\\\",\\\"name\\\":\\\"Gamma\\\",\\\"score\\\":1}]\"); SetRows(rows.RootElement); using var indexes = JsonDocument.Parse(\"[2]\"); SetSelection(indexes.RootElement); " +
        "var old = _rows; _sortable = true; _sortColumn = \"score\"; _sortAscending = true; RefreshRows(); var sorted = ((MauiListRow[])_collection.ItemsSource!).Select(row => row.Id).ToArray(); var selectedAfterSort = SelectedRows.Single().Id; " +
        "_filterEnabled = true; _filterText = \"  AMM  \"; RefreshRows(); var filtered = ((MauiListRow[])_collection.ItemsSource!).Select(row => row.Id).ToArray(); var selectedAfterFilter = SelectedRows.Single().Id; " +
        "_filterText = \"alpha\"; RefreshRows(); var filteredSelectionCleared = _collection.SelectedItems.Count == 0; " +
        "using var replacement = JsonDocument.Parse(\"[{\\\"id\\\":\\\"d\\\",\\\"name\\\":\\\"Delta\\\",\\\"score\\\":4}]\"); SetRows(replacement.RootElement); using var next = JsonDocument.Parse(\"[0]\"); SetSelection(next.RootElement); " +
        "return new[] { _collection.ItemsSource is MauiListRow[] ? \"rows\" : \"bad\", _collection.SelectedItems.Count == 1 && ReferenceEquals(_collection.SelectedItems[0], _rows[0]) ? _rows[0].Id : \"bad\", old[2].Id, _restoringSelection ? \"bad\" : \"quiet\", string.Join(\",\", sorted), selectedAfterSort, string.Join(\",\", filtered), selectedAfterFilter, filteredSelectionCleared ? \"cleared\" : \"bad\" }; } }";
    var stateSyntax = CSharpSyntaxTree.ParseText(stateProbeSource);
    var stateReferences = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator).Select(path => MetadataReference.CreateFromFile(path));
    var stateCompilation = CSharpCompilation.Create("MauiListViewStateProbe" + Guid.NewGuid().ToString("N"), [stateSyntax], stateReferences,
        new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));
    using var stateImage = new MemoryStream();
    var stateEmit = stateCompilation.Emit(stateImage);
    if (!stateEmit.Success) throw new InvalidOperationException(string.Join(Environment.NewLine, stateEmit.Diagnostics));
    var stateAssembly = Assembly.Load(stateImage.ToArray());
    var stateProbe = stateAssembly.GetType("Probe")!;
    var stateValues = (string[])stateProbe.GetMethod("Verify")!.Invoke(Activator.CreateInstance(stateProbe)!, null)!;
    if (!stateValues.SequenceEqual(["rows", "d", "c", "quiet", "c,b,a", "c", "c", "c", "cleared"])) throw new InvalidOperationException("MAUI ListView row replacement, sorting, filtering, or selection preservation failed: " + string.Join(",", stateValues));
    var rowStart = hostSource.IndexOf("    private sealed class MauiListRow(string[] cells, System.Text.Json.Nodes.JsonObject data)", StringComparison.Ordinal);
    var rowEnd = hostSource.IndexOf("\n    private sealed class SingleChoicePicker", rowStart, StringComparison.Ordinal);
    if (rowStart < 0 || rowEnd < 0) throw new InvalidOperationException("Production MAUI ListView row JSON implementation was not found.");
    var rowSource = hostSource[rowStart..rowEnd].Replace("private sealed class MauiListRow", "public sealed class MauiListRow", StringComparison.Ordinal);
    var rowProbeSource = "using System.Text.Json; using System.Text.Json.Nodes; " + rowSource +
        " public static class Probe { public static string Verify() { var source = JsonNode.Parse(\"{\\\"id\\\":7,\\\"label\\\":\\\"North\\\",\\\"metadata\\\":{\\\"code\\\":\\\"n\\\"},\\\"tags\\\":[\\\"a\\\",\\\"b\\\"]}\")!.AsObject(); " +
        "var row = new MauiListRow([\"North\"], source); var submitted = row.ToJson(); submitted[\"metadata\"]![\"code\"] = \"changed\"; " +
        "return JsonSerializer.Serialize(row.ToJson()); } }";
    var rowSyntax = CSharpSyntaxTree.ParseText(rowProbeSource);
    var rowReferences = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator).Select(path => MetadataReference.CreateFromFile(path));
    var rowCompilation = CSharpCompilation.Create("MauiListViewRowJsonProbe" + Guid.NewGuid().ToString("N"), [rowSyntax], rowReferences,
        new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));
    using var rowImage = new MemoryStream();
    var rowEmit = rowCompilation.Emit(rowImage);
    if (!rowEmit.Success) throw new InvalidOperationException(string.Join(Environment.NewLine, rowEmit.Diagnostics));
    var rowJson = (string)Assembly.Load(rowImage.ToArray()).GetType("Probe")!.GetMethod("Verify")!.Invoke(null, null)!;
    using (var rowDocument = System.Text.Json.JsonDocument.Parse(rowJson))
    {
        var rowRoot = rowDocument.RootElement;
        if (rowRoot.GetProperty("id").GetInt32() != 7 || rowRoot.GetProperty("label").GetString() != "North" ||
            rowRoot.GetProperty("metadata").GetProperty("code").GetString() != "n" || rowRoot.GetProperty("tags").GetArrayLength() != 2)
            throw new InvalidOperationException("MAUI ListView selected row serialization lost source JSON values or nested data: " + rowJson);
    }
    var dispatchStart = hostSource.IndexOf("        private void DispatchPointer(int clickedIndex, string kind, bool selectClickedRow)", StringComparison.Ordinal);
    var dispatchEnd = hostSource.IndexOf("\n        }", dispatchStart, StringComparison.Ordinal) + "\n        }".Length;
    if (dispatchStart < 0 || dispatchEnd < 0) throw new InvalidOperationException("Production MAUI ListView pointer dispatch method was not found.");
    var dispatchMethod = hostSource[dispatchStart..dispatchEnd].Replace("private void DispatchPointer", "public void DispatchPointer", StringComparison.Ordinal);
    var dispatchProbeSource = "using System; using System.Linq; using System.Text.Json; using System.Collections.Generic; " +
        "public sealed class MauiListRow { public string Id { get; set; } = string.Empty; } " +
        "public sealed class Collection { public List<object> SelectedItems { get; } = new(); public object? SelectedItem { get => SelectedItems.FirstOrDefault(); set { SelectedItems.Clear(); if (value is not null) SelectedItems.Add(value); } } } " +
        "public sealed class Probe { private readonly Collection _collection = new(); private readonly MauiListRow[] _rows = [new MauiListRow { Id = \"a\" }, new MauiListRow { Id = \"b\" }]; private readonly Field _field; public List<(string Kind, string Payload)> Events { get; } = new(); " +
        "public Probe(bool multi) { _field = new Field { MultiSelect = multi }; _collection.SelectedItems.Add(_rows[0]); } " +
        "private void Dispatch(string kind, object payload) => Events.Add((kind, JsonSerializer.Serialize(payload))); " +
        "public void Run(string kind) => DispatchPointer(1, kind, selectClickedRow: true); " +
        dispatchMethod +
        "public string Verify() => Events.Count == 1 ? Events[0].Kind + \"|\" + Events[0].Payload : \"bad\"; public int[] Selection() => _collection.SelectedItems.OfType<MauiListRow>().Select(row => Array.IndexOf(_rows, row)).ToArray(); } " +
        "public sealed class Field { public bool MultiSelect { get; set; } }";
    var dispatchSyntax = CSharpSyntaxTree.ParseText(dispatchProbeSource);
    var dispatchReferences = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator).Select(path => MetadataReference.CreateFromFile(path));
    var dispatchCompilation = CSharpCompilation.Create("MauiListViewDispatchProbe" + Guid.NewGuid().ToString("N"), [dispatchSyntax], dispatchReferences,
        new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));
    using var dispatchImage = new MemoryStream();
    var dispatchEmit = dispatchCompilation.Emit(dispatchImage);
    if (!dispatchEmit.Success) throw new InvalidOperationException(string.Join(Environment.NewLine, dispatchEmit.Diagnostics));
    var dispatchAssembly = Assembly.Load(dispatchImage.ToArray());
    var dispatchType = dispatchAssembly.GetType("Probe")!;
    foreach (var kind in new[] { "click", "doubleclick", "rightclick" })
    {
        var single = Activator.CreateInstance(dispatchType, [false])!;
        dispatchType.GetMethod("Run")!.Invoke(single, [kind]);
        var singlePayload = (string)dispatchType.GetMethod("Verify")!.Invoke(single, null)!;
        using var singleDocument = System.Text.Json.JsonDocument.Parse(singlePayload[(singlePayload.IndexOf('|') + 1)..]);
        var singleSelection = (int[])dispatchType.GetMethod("Selection")!.Invoke(single, null)!;
        if (!singlePayload.StartsWith(kind + "|", StringComparison.Ordinal) || singleDocument.RootElement.GetProperty("clickedIndex").GetInt32() != 1 || !singleSelection.SequenceEqual([1]))
            throw new InvalidOperationException($"MAUI ListView {kind} failed to dispatch the clicked row in single-select mode: {singlePayload}");
        var multi = Activator.CreateInstance(dispatchType, [true])!;
        dispatchType.GetMethod("Run")!.Invoke(multi, [kind]);
        var multiPayload = (string)dispatchType.GetMethod("Verify")!.Invoke(multi, null)!;
        using var multiDocument = System.Text.Json.JsonDocument.Parse(multiPayload[(multiPayload.IndexOf('|') + 1)..]);
        var multiSelection = (int[])dispatchType.GetMethod("Selection")!.Invoke(multi, null)!;
        if (!multiPayload.StartsWith(kind + "|", StringComparison.Ordinal) || multiDocument.RootElement.GetProperty("clickedIndex").GetInt32() != 1 || !multiSelection.SequenceEqual([0, 1]))
            throw new InvalidOperationException($"MAUI ListView {kind} failed to preserve and add selection in multi-select mode: {multiPayload}");
    }
    Console.WriteLine("AST_MAUI_LISTVIEW_POINTER_DISPATCH_RUNTIME_OK");
    Console.WriteLine("AST_MAUI_LISTVIEW_ROW_RIGHTCLICK_RUNTIME_OK");
    Console.WriteLine("AST_MAUI_LISTVIEW_SORT_FILTER_SELECTION_RUNTIME_OK");
    return;
}

if (args.Contains("--maui-file-accept-runtime-only"))
{
    var probeRoot = new DirectoryInfo(AppContext.BaseDirectory);
    while (probeRoot is not null && !File.Exists(Path.Combine(probeRoot.FullName, "AstCompileProbe.csproj"))) probeRoot = probeRoot.Parent;
    var repo = probeRoot?.Parent?.Parent ?? throw new InvalidOperationException("Repository root not found for MAUI FileField accept check.");
    var hostSource = File.ReadAllText(Path.Combine(repo.FullName, "src", "XPScript.Compiler", "MauiWindowsProgramSource.cs"));
    var desktopSource = File.ReadAllText(Path.Combine(repo.FullName, "src", "XPScript.UI.Desktop", "DesktopFormHost.cs"));
    foreach (var contract in new[]
    {
        "internal static bool AcceptsFileForTests(string fileName, string accept)",
        "pattern.EndsWith(\"/*\", StringComparison.Ordinal)",
        "pattern.Contains('/', StringComparison.Ordinal)",
        "private static string[] PickerExtensions(string accept)",
            "case FileFieldView fileField: fileField.ValueChanged += Dispatch; break;",
        "ValueChanged?.Invoke();",
            "var patterns = PickerExtensions(_field.Accept);",
            "[DevicePlatform.WinUI] = patterns",
            "[\"image/jpeg\"] = [\".jpg\", \".jpeg\"]",
        "KnownMimeExtensions.TryGetValue(pattern, out var mapped)"
    })
        if (!hostSource.Contains(contract, StringComparison.Ordinal)) throw new InvalidOperationException("MAUI FileField accept-filter implementation is missing: " + contract);
    var fileFieldStart = hostSource.IndexOf("    private sealed class FileFieldView : VerticalStackLayout", StringComparison.Ordinal);
    var cameraFieldStart = hostSource.IndexOf("    private sealed class CameraPreviewFieldView : VerticalStackLayout", fileFieldStart, StringComparison.Ordinal);
    if (fileFieldStart < 0 || cameraFieldStart <= fileFieldStart) throw new InvalidOperationException("MAUI composite picker components were not found.");
    var fileFieldSource = hostSource[fileFieldStart..cameraFieldStart];
    var chooseFilesStart = fileFieldSource.IndexOf("        private async Task ChooseFilesAsync()", StringComparison.Ordinal);
    var chooseFilesEnd = fileFieldSource.IndexOf("        private static bool AcceptsFile(", chooseFilesStart, StringComparison.Ordinal);
    if (chooseFilesStart < 0 || chooseFilesEnd <= chooseFilesStart) throw new InvalidOperationException("MAUI FileField picker action was not found.");
    var pickerDispatchCount = System.Text.RegularExpressions.Regex.Matches(fileFieldSource[chooseFilesStart..chooseFilesEnd], "ValueChanged\\?\\.Invoke\\(\\);", System.Text.RegularExpressions.RegexOptions.CultureInvariant).Count;
    if (pickerDispatchCount != 1) throw new InvalidOperationException($"MAUI FileField selection must dispatch one change callback; production picker action contains {pickerDispatchCount} dispatches.");
    if (!hostSource.Contains("public void SetEnabled(bool enabled) => _choose.IsEnabled = enabled;", StringComparison.Ordinal) ||
        !hostSource.Contains("if (editor is FileFieldView fileField) fileField.SetEnabled(enabled && !state.FieldReadOnly.GetValueOrDefault(name, false));", StringComparison.Ordinal) ||
        !hostSource.Contains("if (editor is CameraPreviewFieldView cameraPreview) cameraPreview.SetEnabled(enabled && !state.FieldReadOnly.GetValueOrDefault(name, false));", StringComparison.Ordinal))
        throw new InvalidOperationException("MAUI FileField/CameraPreview picker buttons do not follow reactive enabled/read-only state.");
    var methodStart = hostSource.IndexOf("        private static bool AcceptsFile(string fileName, string accept)", StringComparison.Ordinal);
    var methodEnd = hostSource.IndexOf("        internal static bool AcceptsFileForTests", methodStart, StringComparison.Ordinal);
    if (methodStart < 0 || methodEnd < 0) throw new InvalidOperationException("Production MAUI FileField accept matcher was not found.");
    var pickerExtensionsStart = hostSource.IndexOf("        private static string[] PickerExtensions(string accept)", methodEnd, StringComparison.Ordinal);
    var mimeMapStart = hostSource.IndexOf("        private static readonly IReadOnlyDictionary<string, string[]> KnownMimeExtensions", pickerExtensionsStart, StringComparison.Ordinal);
    var contentTypeStart = hostSource.IndexOf("        private static string GetContentType(string fileName)", mimeMapStart, StringComparison.Ordinal);
    var contentTypeEnd = hostSource.IndexOf("\n    }\n\n    private sealed class CameraPreviewFieldView", contentTypeStart, StringComparison.Ordinal);
    if (pickerExtensionsStart < 0 || mimeMapStart < 0 || contentTypeStart < 0 || contentTypeEnd <= contentTypeStart)
        throw new InvalidOperationException("Production MAUI FileField MIME and extension methods were not found.");
    var matcher = hostSource[methodStart..methodEnd].Replace("private static bool AcceptsFile", "public static bool AcceptsFile", StringComparison.Ordinal);
    var pickerExtensions = hostSource[pickerExtensionsStart..mimeMapStart].Replace("private static string[] PickerExtensions", "public static string[] PickerExtensions", StringComparison.Ordinal);
    var mimeMap = hostSource[mimeMapStart..contentTypeStart];
    var getContentType = hostSource[contentTypeStart..contentTypeEnd].Replace("private static string GetContentType", "public static string GetContentType", StringComparison.Ordinal);
    const string desktopMatcherSignature = "    private static bool AcceptsDesktopFileSelection(DesktopFormField field, IEnumerable<string> paths)";
    var desktopMatcherStart = desktopSource.IndexOf(desktopMatcherSignature, StringComparison.Ordinal);
    var desktopMatcherOpen = desktopMatcherStart < 0 ? -1 : desktopSource.IndexOf('{', desktopMatcherStart);
    var desktopMatcherDepth = 0;
    var desktopMatcherEnd = desktopMatcherOpen;
    for (; desktopMatcherEnd >= 0 && desktopMatcherEnd < desktopSource.Length; desktopMatcherEnd++)
    {
        if (desktopSource[desktopMatcherEnd] == '{') desktopMatcherDepth++;
        else if (desktopSource[desktopMatcherEnd] == '}' && --desktopMatcherDepth == 0) { desktopMatcherEnd++; break; }
    }
    if (desktopMatcherStart < 0 || desktopMatcherDepth != 0) throw new InvalidOperationException("Production Desktop FileField accept matcher was not found or did not close.");
    var desktopMatcher = desktopSource[desktopMatcherStart..desktopMatcherEnd].Replace("private static bool AcceptsDesktopFileSelection(DesktopFormField field, IEnumerable<string> paths)", "public static bool AcceptsDesktopFileSelection(string accept, IEnumerable<string> paths)", StringComparison.Ordinal).Replace("field.Accept", "accept", StringComparison.Ordinal);
    var probeSource = "using System; using System.IO; using System.Linq; using System.Collections.Generic; public sealed class DesktopFormField { public string Accept {get;set;}=string.Empty; } public static class FileAcceptProbe { " + matcher + pickerExtensions + mimeMap + getContentType + desktopMatcher +
        "public static bool[] Verify() => new[] { AcceptsFile(\"photo.PNG\", \"image/*\"), AcceptsFile(\"report.pdf\", \"application/pdf\"), AcceptsFile(\"data.csv\", \".csv\"), AcceptsFile(\"vector.svg\", \"image/*\"), AcceptsFile(\"track.mp3\", \"audio/mpeg\"), AcceptsFile(\"movie.webm\", \"video/*\"), !AcceptsFile(\"report.pdf\", \"image/*\"), !AcceptsFile(\"report.pdf\", \"application/json\"), PickerExtensions(\"image/*\").Contains(\".svg\"), PickerExtensions(\"audio/mpeg\").Contains(\".mp3\"), PickerExtensions(\"video/*\").Contains(\".webm\"), GetContentType(\"vector.svg\") == \"image/svg+xml\", GetContentType(\"track.mp3\") == \"audio/mpeg\", GetContentType(\"movie.webm\") == \"video/webm\", AcceptsDesktopFileSelection(\"image/*\", new[] { \"vector.svg\", \"photo.bmp\" }), AcceptsDesktopFileSelection(\"audio/mpeg\", new[] { \"track.mp3\" }), AcceptsDesktopFileSelection(\"video/*\", new[] { \"movie.webm\" }), AcceptsDesktopFileSelection(\"text/html\", new[] { \"page.html\" }), AcceptsDesktopFileSelection(\"application/zip\", new[] { \"archive.zip\" }), !AcceptsDesktopFileSelection(\"image/*\", new[] { \"report.pdf\" }) }; }";
    var syntax = CSharpSyntaxTree.ParseText(probeSource);
    var fileAcceptReferences = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator).Select(path => MetadataReference.CreateFromFile(path));
    var fileAcceptCompilation = CSharpCompilation.Create("MauiFileAcceptProbe" + Guid.NewGuid().ToString("N"), [syntax], fileAcceptReferences,
        new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));
    using var image = new MemoryStream();
    var fileAcceptEmit = fileAcceptCompilation.Emit(image);
    if (!fileAcceptEmit.Success) throw new InvalidOperationException(string.Join(Environment.NewLine, fileAcceptEmit.Diagnostics));
    var assembly = Assembly.Load(image.ToArray());
    var result = (bool[])assembly.GetType("FileAcceptProbe")!.GetMethod("Verify")!.Invoke(null, null)!;
    if (!result.All(value => value)) throw new InvalidOperationException("MAUI FileField did not match extension and MIME accept filters correctly.");
    Console.WriteLine("AST_MAUI_FILE_ACCEPT_FILTER_RUNTIME_OK");
    return;
}

if (args.Contains("--maui-camera-preview-path-runtime-only"))
{
    var probeRoot = new DirectoryInfo(AppContext.BaseDirectory);
    while (probeRoot is not null && !File.Exists(Path.Combine(probeRoot.FullName, "AstCompileProbe.csproj"))) probeRoot = probeRoot.Parent;
    var repo = probeRoot?.Parent?.Parent ?? throw new InvalidOperationException("Repository root not found for MAUI CameraPreview path check.");
    var host = File.ReadAllText(Path.Combine(repo.FullName, "src", "XPScript.Compiler", "MauiWindowsProgramSource.cs"));
    var start = host.IndexOf("    private sealed class CameraPreviewFieldView : VerticalStackLayout", StringComparison.Ordinal);
    var end = host.IndexOf("    internal static double NormalizeProgress", start, StringComparison.Ordinal);
    if (start < 0 || end <= start) throw new InvalidOperationException("Production MAUI CameraPreview implementation was not found.");
    var cameraSource = host[start..end];
    foreach (var contract in new[]
    {
        "public string Value { get; private set; }",
        "public void SetPath(string value)",
        "Value = value ?? string.Empty;",
        "_path.Text = Value;",
        "_error.Text = string.Empty;",
        "_error.IsVisible = false;",
        "var picked = await FilePicker.Default.PickAsync(options);",
        "if (picked is null) return;",
        "SetPath(picked.FullPath);",
        "\"change:\" + _field.Name",
        "JsonSerializer.Serialize(Value)"
    })
        if (!cameraSource.Contains(contract, StringComparison.Ordinal)) throw new InvalidOperationException("MAUI CameraPreview path/change contract is missing: " + contract);

    var setterStart = cameraSource.IndexOf("        public void SetPath(string value)", StringComparison.Ordinal);
    var setterEnd = cameraSource.IndexOf("        public CameraPreviewFieldView(", setterStart, StringComparison.Ordinal);
    var pickStart = cameraSource.IndexOf("        private async Task ChooseImageAsync()", StringComparison.Ordinal);
    var pickEnd = cameraSource.Length;
    if (setterStart < 0 || setterEnd <= setterStart || pickStart < 0 || pickEnd <= pickStart)
        throw new InvalidOperationException("MAUI CameraPreview setter or picker action could not be isolated.");
    var setter = cameraSource[setterStart..setterEnd];
    var probeSource = "using System; namespace MauiCameraPathProbe { public sealed class Label { public string Text {get;set;} = string.Empty; public bool IsVisible {get;set;} } public sealed class Probe { public string Value {get;private set;} = string.Empty; public Label Path = new(); public Label Error = new() { IsVisible = true, Text = \"old error\" }; " + setter.Replace("_error", "Error", StringComparison.Ordinal).Replace("_path", "Path", StringComparison.Ordinal) + " public static string[] Verify() { var p = new Probe(); p.SetPath(\"C:\\\\photos\\\\portrait.png\"); var selected = p.Value + \"|\" + p.Path.Text + \"|\" + p.Error.IsVisible + \"|\" + p.Error.Text; p.SetPath(string.Empty); return new[] { selected, p.Value + \"|\" + p.Path.Text }; } } }";
    var syntax = CSharpSyntaxTree.ParseText(probeSource);
    var cameraReferences = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator).Select(path => MetadataReference.CreateFromFile(path));
    var cameraCompilation = CSharpCompilation.Create("MauiCameraPathProbe" + Guid.NewGuid().ToString("N"), [syntax], cameraReferences, new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
    using var image = new MemoryStream();
    var emitted = cameraCompilation.Emit(image);
    if (!emitted.Success) throw new InvalidOperationException(string.Join(Environment.NewLine, emitted.Diagnostics));
    var result = (string[])Assembly.Load(image.ToArray()).GetType("MauiCameraPathProbe.Probe")!.GetMethod("Verify")!.Invoke(null, null)!;
    if (result[0] != "C:\\photos\\portrait.png|C:\\photos\\portrait.png|False|" || result[1] != "|")
        throw new InvalidOperationException("MAUI CameraPreview selected or cleared path state incorrectly: " + string.Join(";", result));
    Console.WriteLine("AST_MAUI_CAMERAPREVIEW_PATH_RUNTIME_OK");
    return;
}

if (args.Contains("--maui-filefield-empty-value-runtime-only"))
{
    var probeRoot = new DirectoryInfo(AppContext.BaseDirectory);
    while (probeRoot is not null && !File.Exists(Path.Combine(probeRoot.FullName, "AstCompileProbe.csproj"))) probeRoot = probeRoot.Parent;
    var repo = probeRoot?.Parent?.Parent ?? throw new InvalidOperationException("Repository root not found for MAUI FileField empty-value check.");
    var host = File.ReadAllText(Path.Combine(repo.FullName, "src", "XPScript.Compiler", "MauiWindowsProgramSource.cs"));
    const string signature = "public object Value => _field.Multiple ? _files.ToArray() : _files.Count == 0 ? string.Empty : _files[0];";
    if (!host.Contains(signature, StringComparison.Ordinal)) throw new InvalidOperationException("MAUI FileField does not produce deterministic empty values.");
    var getterStart = host.IndexOf("        public object Value => _field.Multiple", StringComparison.Ordinal);
    var getterEnd = getterStart < 0 ? -1 : host.IndexOf(';', getterStart) + 1;
    if (getterStart < 0 || getterEnd <= getterStart) throw new InvalidOperationException("Production MAUI FileField Value getter was not found.");
    var getter = host[getterStart..getterEnd];
    var probeSource = "using System; using System.Collections.Generic; using System.Linq; using System.Text.Json; namespace FileFieldEmptyProbe { public sealed class FormField { public bool Multiple {get;set;} } public sealed class Probe { private readonly FormField _field; private readonly List<JsonElement> _files=[]; public Probe(bool multiple, params string[] files) { _field = new FormField { Multiple = multiple }; foreach (var file in files) _files.Add(JsonDocument.Parse(file).RootElement.Clone()); } " + getter + " public static object[] Verify() => new[]{new Probe(false).Value,new Probe(true).Value,new Probe(false,\"{\\\"fileName\\\":\\\"a.txt\\\",\\\"contentType\\\":\\\"text/plain\\\",\\\"length\\\":4,\\\"base64\\\":\\\"dGVzdA==\\\"}\").Value,new Probe(true,\"{\\\"fileName\\\":\\\"a.txt\\\",\\\"contentType\\\":\\\"text/plain\\\",\\\"length\\\":4,\\\"base64\\\":\\\"dGVzdA==\\\"}\",\"{\\\"fileName\\\":\\\"b.txt\\\",\\\"contentType\\\":\\\"text/plain\\\",\\\"length\\\":3,\\\"base64\\\":\\\"YmFk\\\"}\").Value}; } }";
    var syntax = CSharpSyntaxTree.ParseText(probeSource);
    var emptyReferences = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator).Select(path => MetadataReference.CreateFromFile(path));
    var emptyCompilation = CSharpCompilation.Create("MauiFileFieldEmptyProbe" + Guid.NewGuid().ToString("N"), [syntax], emptyReferences, new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
    using var image = new MemoryStream();
    var emitted = emptyCompilation.Emit(image);
    if (!emitted.Success) throw new InvalidOperationException(string.Join(Environment.NewLine, emitted.Diagnostics));
    var result = (object[])Assembly.Load(image.ToArray()).GetType("FileFieldEmptyProbe.Probe")!.GetMethod("Verify")!.Invoke(null, null)!;
    if (result[0] is not string singleEmpty || singleEmpty.Length != 0 || result[1] is not Array manyEmpty || manyEmpty.Length != 0 ||
        result[2] is not System.Text.Json.JsonElement singleFile || singleFile.GetProperty("fileName").GetString() != "a.txt" || singleFile.GetProperty("contentType").GetString() != "text/plain" || singleFile.GetProperty("length").GetInt64() != 4 || singleFile.GetProperty("base64").GetString() != "dGVzdA==" ||
        result[3] is not System.Text.Json.JsonElement[] manyFiles || manyFiles.Length != 2 || manyFiles[0].GetProperty("fileName").GetString() != "a.txt" || manyFiles[1].GetProperty("fileName").GetString() != "b.txt" || manyFiles[1].GetProperty("length").GetInt64() != 3 || manyFiles[1].GetProperty("base64").GetString() != "YmFk")
        throw new InvalidOperationException("MAUI FileField single/multiple values did not preserve the expected string, object, or array shape.");
    Console.WriteLine("AST_MAUI_FILEFIELD_EMPTY_VALUE_RUNTIME_OK");
    return;
}

if (args.Contains("--maui-filefield-picker-commit-runtime-only"))
{
    var probeRoot = new DirectoryInfo(AppContext.BaseDirectory);
    while (probeRoot is not null && !File.Exists(Path.Combine(probeRoot.FullName, "AstCompileProbe.csproj"))) probeRoot = probeRoot.Parent;
    var repo = probeRoot?.Parent?.Parent ?? throw new InvalidOperationException("Repository root not found for MAUI FileField picker commit check.");
    var host = File.ReadAllText(Path.Combine(repo.FullName, "src", "XPScript.Compiler", "MauiWindowsProgramSource.cs"));
    var classStart = host.IndexOf("    private sealed class FileFieldView : VerticalStackLayout", StringComparison.Ordinal);
    var methodStart = host.IndexOf("        private async Task ChooseFilesAsync()", classStart, StringComparison.Ordinal);
    var methodEnd = host.IndexOf("        private static bool AcceptsFile(", methodStart, StringComparison.Ordinal);
    if (classStart < 0 || methodStart < 0 || methodEnd <= methodStart) throw new InvalidOperationException("Production MAUI FileField picker method was not found.");
    var picker = host[methodStart..methodEnd];
    foreach (var contract in new[]
    {
        "if (picked is null) return;",
        "if (!AcceptsFile(file.FileName, _field.Accept)) throw new InvalidOperationException",
        "if (output.Length + read > _field.MaxFileBytes) throw new InvalidOperationException",
        "if (parsed.Count == 0) return;",
        "_files.Clear();",
        "_files.AddRange(parsed);",
        "ValueChanged?.Invoke();"
    })
        if (!picker.Contains(contract, StringComparison.Ordinal)) throw new InvalidOperationException("MAUI FileField picker commit contract is missing: " + contract);
    if (picker.IndexOf("if (picked is null) return;", StringComparison.Ordinal) > picker.IndexOf("_files.Clear();", StringComparison.Ordinal) ||
        picker.IndexOf("if (parsed.Count == 0) return;", StringComparison.Ordinal) > picker.IndexOf("_files.Clear();", StringComparison.Ordinal) ||
        picker.IndexOf("_files.Clear();", StringComparison.Ordinal) > picker.IndexOf("ValueChanged?.Invoke();", StringComparison.Ordinal))
        throw new InvalidOperationException("MAUI FileField must leave the existing value unchanged on cancellation/empty results and dispatch only after a validated commit.");
    Console.WriteLine("AST_MAUI_FILEFIELD_PICKER_COMMIT_RUNTIME_OK");
    return;
}

if (args.Contains("--maui-choice-state-runtime-only"))
{
    var probeRoot = new DirectoryInfo(AppContext.BaseDirectory);
    while (probeRoot is not null && !File.Exists(Path.Combine(probeRoot.FullName, "AstCompileProbe.csproj"))) probeRoot = probeRoot.Parent;
    var repo = probeRoot?.Parent?.Parent ?? throw new InvalidOperationException("Repository root not found for MAUI choice state check.");
    var hostSource = File.ReadAllText(Path.Combine(repo.FullName, "src", "XPScript.Compiler", "MauiWindowsProgramSource.cs"));
    const string choiceClassSignature = "    private sealed class ChoiceGroupView : ContentView";
    var choiceClassStart = hostSource.IndexOf(choiceClassSignature, StringComparison.Ordinal);
    if (choiceClassStart < 0) throw new InvalidOperationException("Production ChoiceGroupView class was not found.");
    var choiceClassOpen = hostSource.IndexOf('{', choiceClassStart);
    var choiceClassDepth = 0;
    var choiceClassEnd = choiceClassOpen;
    for (; choiceClassEnd < hostSource.Length; choiceClassEnd++)
    {
        if (hostSource[choiceClassEnd] == '{') choiceClassDepth++;
        else if (hostSource[choiceClassEnd] == '}' && --choiceClassDepth == 0) { choiceClassEnd++; break; }
    }
    var choiceClassSource = hostSource[choiceClassStart..choiceClassEnd];
    var methods = new List<string>();
    foreach (var signature in new[]
    {
        "public void SetSelectedValue(string value) => SetValues(",
        "public void SetValues(IReadOnlySet<string> values)",
        "private string SelectionFingerprint()",
        "private void NotifySelectionChangedIfChanged()"
    })
    {
        var start = choiceClassSource.IndexOf(signature, StringComparison.Ordinal);
        if (start < 0) throw new InvalidOperationException("Production MAUI choice state method was not found: " + signature);
        if (signature is "public void SetValues(IReadOnlySet<string> values)" or "private void NotifySelectionChangedIfChanged()")
        {
            var brace = choiceClassSource.IndexOf('{', start);
            var depth = 0;
            var end = brace;
            for (; end < choiceClassSource.Length; end++)
            {
                if (choiceClassSource[end] == '{') depth++;
                else if (choiceClassSource[end] == '}' && --depth == 0) { end++; break; }
            }
            methods.Add(choiceClassSource[start..end]);
        }
        else
        {
            var end = choiceClassSource.IndexOf('\n', start);
            methods.Add(choiceClassSource[start..end]);
        }
    }
    var methodSource = string.Join(' ', methods.Distinct(StringComparer.Ordinal));
    if (!choiceClassSource.Contains("optionLabel.GestureRecognizers.Add(tapOption);", StringComparison.Ordinal) ||
        choiceClassSource.Contains("optionLabel.GestureRecognizers.Add(new TapGestureRecognizer", StringComparison.Ordinal) ||
        choiceClassSource.Contains("optionRow.GestureRecognizers.Add", StringComparison.Ordinal))
        throw new InvalidOperationException("MAUI CheckBoxGroup must use one cross-platform option-label tap recognizer without a bubbling row duplicate.");
    if (!hostSource.Contains("private static void DispatchChoiceGroupChange(", StringComparison.Ordinal) ||
        !hostSource.Contains("EnqueueFieldEvent(\"change\", name, request", StringComparison.Ordinal) ||
        !hostSource.Contains("dispatcher.Dispatch(async () =>", StringComparison.Ordinal) ||
        !hostSource.Contains("await Task.Run(() => dispatch?.Invoke(null, [request.InstanceId, fieldEvent.Kind + \":\" + fieldEvent.Name, fieldEvent.Submitted])", StringComparison.Ordinal) ||
        !hostSource.Contains("queue.FinishDrain()", StringComparison.Ordinal) ||
        hostSource.Contains("DispatchChoiceGroupChangeAsync", StringComparison.Ordinal) ||
        hostSource.Contains("ChoiceChangeDispatchGates", StringComparison.Ordinal))
        throw new InvalidOperationException("MAUI CheckBoxGroup changes must use the sequential per-field event queue and apply state after the native event completes.");
    const string fieldEventSignature = "    private sealed record FieldEvent(";
    const string fieldQueueSignature = "    private sealed class FieldEventQueue(";
    var fieldEventStart = hostSource.IndexOf(fieldEventSignature, StringComparison.Ordinal);
    var fieldQueueStart = hostSource.IndexOf(fieldQueueSignature, StringComparison.Ordinal);
    if (fieldEventStart < 0 || fieldQueueStart < 0) throw new InvalidOperationException("Production MAUI per-field event queue was not found.");
    var recordEnd = hostSource.IndexOf('\n', fieldEventStart);
    var queueOpen = hostSource.IndexOf('{', fieldQueueStart);
    var queueDepth = 0;
    var queueEnd = queueOpen;
    for (; queueEnd < hostSource.Length; queueEnd++)
    {
        if (hostSource[queueEnd] == '{') queueDepth++;
        else if (hostSource[queueEnd] == '}' && --queueDepth == 0) { queueEnd++; break; }
    }
    var queueProbeSource = "using System; using System.Collections.Generic; using System.Threading; " + hostSource[fieldEventStart..recordEnd].TrimStart().Replace("private sealed record", "public sealed record", StringComparison.Ordinal) + " " + hostSource[fieldQueueStart..queueEnd].Replace("private sealed class FieldEventQueue", "public sealed class FieldEventQueue", StringComparison.Ordinal).Replace("private readonly", "public readonly", StringComparison.Ordinal).Replace("private bool _running", "public bool _running", StringComparison.Ordinal) +
        " public static class QueueProbe { public static string Verify() { var q=new FieldEventQueue(StringComparer.OrdinalIgnoreCase); if(!q.Enqueue(new FieldEvent(\"change\",\"x\",\"active\"))) throw new Exception(\"first event did not start drain\"); if(!q.TryDequeue(out var first)||first.Submitted!=\"active\") throw new Exception(\"active callback changed\"); q.Enqueue(new FieldEvent(\"change\",\"x\",\"during-active\")); q.Enqueue(new FieldEvent(\"change\",\"x\",\"duplicate-during-active\")); q.Enqueue(new FieldEvent(\"click\",\"x\",\"click\")); q.Enqueue(new FieldEvent(\"click\",\"x\",\"duplicate-click\")); q.Enqueue(new FieldEvent(\"keydown\",\"x\",\"key-down-1\")); q.Enqueue(new FieldEvent(\"keydown\",\"x\",\"key-down-2\")); q.Enqueue(new FieldEvent(\"keyup\",\"x\",\"key-up-1\")); q.Enqueue(new FieldEvent(\"keyup\",\"x\",\"key-up-2\")); if(q.TryDequeue(out _)) throw new Exception(\"a second event ran before the active callback completed\"); q.Complete(first); if(!q.TryDequeue(out var second)||second.Kind!=\"change\"||second.Submitted!=\"during-active\") throw new Exception(\"OnChange occurring during processing was not retained\"); q.Enqueue(new FieldEvent(\"change\",\"x\",\"during-pending-change\")); q.Enqueue(new FieldEvent(\"change\",\"x\",\"duplicate-during-pending-change\")); q.Complete(second); if(!q.TryDequeue(out var third)||third.Kind!=\"click\"||third.Submitted!=\"click\") throw new Exception(\"first queued click was not preserved\"); q.Complete(third); if(!q.TryDequeue(out var fourth)||fourth.Submitted!=\"key-down-1\") throw new Exception(\"first keydown lost FIFO order\"); q.Complete(fourth); if(!q.TryDequeue(out var fifth)||fifth.Submitted!=\"key-down-2\") throw new Exception(\"second keydown lost FIFO order\"); q.Complete(fifth); if(!q.TryDequeue(out var sixth)||sixth.Submitted!=\"key-up-1\") throw new Exception(\"first keyup lost FIFO order\"); q.Complete(sixth); if(!q.TryDequeue(out var seventh)||seventh.Submitted!=\"key-up-2\") throw new Exception(\"second keyup lost FIFO order\"); q.Complete(seventh); if(!q.TryDequeue(out var eighth)||eighth.Kind!=\"change\"||eighth.Submitted!=\"during-pending-change\") throw new Exception(\"same-kind event arriving during another same-kind callback was not retained\"); q.Complete(eighth); if(q.FinishDrain()) throw new Exception(\"empty queue did not finish\"); if(!q.Enqueue(new FieldEvent(\"change\",\"x\",\"after\"))) throw new Exception(\"queue did not restart after drain\"); if(!q.TryDequeue(out var after)||after.Submitted!=\"after\") throw new Exception(\"queue lost post-drain event\"); q.Complete(after); return \"sequential;retain-event-during-active-and-pending-callbacks;ignore-further-same-kind-pending;keyboard-fifo-lossless;restart\"; } }";
    var queueTree = CSharpSyntaxTree.ParseText(queueProbeSource);
    var queueReferences = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator).Select(path => MetadataReference.CreateFromFile(path));
    var queueCompilation = CSharpCompilation.Create("MauiFieldEventQueueProbe" + Guid.NewGuid().ToString("N"), [queueTree], queueReferences, new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
    using var queueImage = new MemoryStream();
    var queueEmit = queueCompilation.Emit(queueImage);
    if (!queueEmit.Success) throw new InvalidOperationException(string.Join(Environment.NewLine, queueEmit.Diagnostics));
    var queueResult = (string)Assembly.Load(queueImage.ToArray()).GetType("QueueProbe")!.GetMethod("Verify")!.Invoke(null, null)!;
    if (queueResult != "sequential;retain-event-during-active-and-pending-callbacks;ignore-further-same-kind-pending;keyboard-fifo-lossless;restart") throw new InvalidOperationException("MAUI field-event queue behavior failed: " + queueResult);
    Console.WriteLine("AST_MAUI_FIELD_EVENT_QUEUE_RUNTIME_OK");
    if (!hostSource.Contains("FieldEventQueues.TryRemove(key, out _);", StringComparison.Ordinal) ||
        !hostSource.Contains("request.InstanceId + \"\\u001f\" + name", StringComparison.Ordinal))
        throw new InvalidOperationException("MAUI event queues must be scoped per form and removed when the form closes.");
    const string applyActionSignature = "    private static void ApplyActionState(string stateJson, FormRequest request";
    var applyActionStart = hostSource.IndexOf(applyActionSignature, StringComparison.Ordinal);
    var applyActionOpen = hostSource.IndexOf('{', applyActionStart);
    var applyActionDepth = 0;
    var applyActionEnd = applyActionOpen;
    for (; applyActionEnd < hostSource.Length; applyActionEnd++)
    {
        if (hostSource[applyActionEnd] == '{') applyActionDepth++;
        else if (hostSource[applyActionEnd] == '}' && --applyActionDepth == 0) { applyActionEnd++; break; }
    }
    var applyActionSource = hostSource[applyActionStart..applyActionEnd];
    if (!applyActionSource.Contains("deferredSelectionChanges.Add(name);", StringComparison.Ordinal) ||
        !applyActionSource.Contains("foreach (var name in deferredSelectionChanges)", StringComparison.Ordinal) ||
        applyActionSource.IndexOf("finally", StringComparison.Ordinal) > applyActionSource.IndexOf("foreach (var name in deferredSelectionChanges)", StringComparison.Ordinal))
        throw new InvalidOperationException("MAUI option-driven selection changes must dispatch only after action state finishes applying.");
    var choiceFixture = File.ReadAllText(Path.Combine(repo.FullName, "tests", "ast-compile-probe", "maui-choice-groups-interaction.xps"));
    if (!choiceFixture.Contains("New UICheckBoxGroup(\"channels\")", StringComparison.Ordinal) ||
        !choiceFixture.Contains("New UIRadioButton(\"priority\")", StringComparison.Ordinal) ||
        !choiceFixture.Contains("lastChange = JsonStringify(evt.EventValue)", StringComparison.Ordinal) ||
        !choiceFixture.Contains("lastPriorityChange = CStr(evt.EventValue)", StringComparison.Ordinal))
        throw new InvalidOperationException("MAUI native choice fixture must cover both CheckBoxGroup and RadioGroup callback values.");
    if (!choiceClassSource.Contains("if (!optionsChanged && (_radio ? _radioButtons.Count : _checks.Count) == options.Length)", StringComparison.Ordinal) ||
        !choiceClassSource.Contains("IsChecked = selected, IsEnabled = _enabled && !_readOnly", StringComparison.Ordinal) ||
        !choiceClassSource.Contains("_checks.Clear();", StringComparison.Ordinal) || !choiceClassSource.Contains("_layout.Children.Clear();", StringComparison.Ordinal))
        throw new InvalidOperationException("MAUI ChoiceGroup options do not honor the field read-only state or rebuild changed options.");
    if (!methodSource.Contains("_updatingSelection = true;", StringComparison.Ordinal) ||
        !methodSource.Contains("finally { _updatingSelection = false; }", StringComparison.Ordinal))
        throw new InvalidOperationException("MAUI choice state restoration can dispatch reactive selection changes.");
    var probeSource = "using System; using System.Collections.Generic; using System.Linq; " +
        "public sealed class Command(Action action) { public Action Execute { get; } = action; } public sealed class TapGestureRecognizer { public Command? Command { get; set; } public void Tap() => Command?.Execute(); } " +
        "public class View { public List<TapGestureRecognizer> GestureRecognizers { get; } = new(); } public class Label : View { } public class Grid : View { } " +
        "public sealed class CheckBox { private bool _checked; public bool IsChecked { get => _checked; set { if (_checked == value) return; _checked = value; CheckedChanged?.Invoke(this, EventArgs.Empty); } } public bool IsEnabled { get; set; } = true; public event EventHandler? CheckedChanged; } public sealed record FormOption(string Text, string Value); " +
        "public sealed class Probe { private readonly List<RadioButton> _radioButtons = new(); private readonly bool _radio = false; private readonly List<CheckBox> _checks = new() { new(), new(), new() }; private FormOption[] _options = { new(\"A\",\"a\"), new(\"B\",\"b\"), new(\"C\",\"c\") }; private bool _updatingSelection; private string _lastNotifiedSelection = string.Empty; public int Notifications { get; private set; } public event Action? SelectionChanged; " +
        "public sealed class RadioButton { public bool IsChecked { get; set; } } " +
        "public string[] SelectedValues => _checks.Select((check,index)=>(check,index)).Where(item=>item.check.IsChecked).Select(item=>_options[item.index].Value).ToArray(); " +
        methodSource +
        "public string[] Verify() { foreach(var check in _checks) check.CheckedChanged += (_,_)=>{ if(!_updatingSelection) NotifySelectionChangedIfChanged(); }; SelectionChanged += ()=>Notifications++; SetValues(new HashSet<string>(new[]{\"b\"},StringComparer.Ordinal)); if(Notifications!=0) throw new Exception(\"programmatic value restore dispatched a change\"); _lastNotifiedSelection=SelectionFingerprint(); _checks[1].IsChecked=false; var empty=string.Join(\",\",SelectedValues); _checks[0].IsChecked=true; var one=string.Join(\",\",SelectedValues); var row = new Grid(); var label = new Label(); var option = _checks[2]; void ToggleChoice() { if (option.IsEnabled) option.IsChecked = !option.IsChecked; } label.GestureRecognizers.Add(new TapGestureRecognizer { Command = new Command(ToggleChoice) }); row.GestureRecognizers.Add(new TapGestureRecognizer { Command = new Command(ToggleChoice) }); row.GestureRecognizers[0].Tap(); var many=string.Join(\",\",SelectedValues); return new[] { empty, one, many, Notifications.ToString(), _updatingSelection ? \"stuck\" : \"clear\" }; } }";
    var syntax = CSharpSyntaxTree.ParseText(probeSource);
    var choiceReferences = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator).Select(path => MetadataReference.CreateFromFile(path));
    var choiceCompilation = CSharpCompilation.Create("MauiChoiceStateProbe" + Guid.NewGuid().ToString("N"), [syntax], choiceReferences,
        new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));
    using var image = new MemoryStream();
    var choiceEmit = choiceCompilation.Emit(image);
    if (!choiceEmit.Success) throw new InvalidOperationException(string.Join(Environment.NewLine, choiceEmit.Diagnostics));
    var choiceAssembly = Assembly.Load(image.ToArray());
    var choiceType = choiceAssembly.GetType("Probe")!;
    var choiceResult = (string[])choiceType.GetMethod("Verify")!.Invoke(Activator.CreateInstance(choiceType)!, null)!;
    if (!choiceResult.SequenceEqual(["", "a", "a,c", "3", "clear"])) throw new InvalidOperationException("MAUI CheckBoxGroup selected values/change notifications did not update correctly: " + string.Join(";", choiceResult));
    Console.WriteLine("AST_MAUI_CHECKBOX_GROUP_SELECTION_RUNTIME_OK");
    const string applyOptionsSignature = "    private static void ApplyOptions(View editor, FormField field, JsonElement options)";
    var applyOptionsStart = hostSource.IndexOf(applyOptionsSignature, StringComparison.Ordinal);
    var applyOptionsOpen = applyOptionsStart < 0 ? -1 : hostSource.IndexOf('{', applyOptionsStart);
    var applyOptionsDepth = 0;
    var applyOptionsEnd = applyOptionsOpen;
    for (; applyOptionsEnd >= 0 && applyOptionsEnd < hostSource.Length; applyOptionsEnd++)
    {
        if (hostSource[applyOptionsEnd] == '{') applyOptionsDepth++;
        else if (hostSource[applyOptionsEnd] == '}' && --applyOptionsDepth == 0) { applyOptionsEnd++; break; }
    }
    if (applyOptionsStart < 0 || applyOptionsDepth != 0) throw new InvalidOperationException("Production MAUI ApplyOptions method was not found or did not close.");
    var applyOptions = hostSource[applyOptionsStart..applyOptionsEnd].Replace("private static void ApplyOptions", "public static void ApplyOptions", StringComparison.Ordinal);
    var refreshProbeSource = "using System; using System.Collections.Generic; using System.Linq; using System.Text.Json; public class View {} public sealed record FormOption(string Text,string Value); public sealed class FormField {} public class ChoiceGroupView:View { public string[] SelectedValues {get;protected set;}=Array.Empty<string>(); public FormOption[] Options {get;private set;}=Array.Empty<FormOption>(); public void SetOptions(FormOption[] options,HashSet<string> values){Options=options;SelectedValues=options.Where(option=>values.Contains(option.Value)).Select(option=>option.Value).ToArray();} public void SetSelectedValue(string value){} public void SetValues(HashSet<string> values){SelectedValues=values.ToArray();} } public class ListChoiceView:ChoiceGroupView { public new void SetOptions(FormOption[] options,HashSet<string> values){base.SetOptions(options,values);} } public sealed class SingleChoicePicker:View { public void SetOptions(FormOption[] options,string selected){} } public sealed class SearchChoiceView:View { public void SetOptions(FormOption[] options,string selected){} } public static class Probe { public static object? ReadEditorValue(View editor,FormField field)=>editor is ChoiceGroupView group?group.SelectedValues:Array.Empty<string>(); " + applyOptions + " public static string Verify(){var editor=new ChoiceGroupView(); editor.SetValues(new HashSet<string>(new[]{\"b\",\"c\"},StringComparer.Ordinal)); using var options=JsonDocument.Parse(\"[{\\\"tag\\\":\\\"New B\\\",\\\"value\\\":\\\"b\\\"},{\\\"tag\\\":\\\"New C\\\",\\\"value\\\":\\\"c\\\"}]\"); ApplyOptions(editor,new FormField(),options.RootElement); var objectOptions=string.Join(\";\",editor.Options.Select(option=>option.Text+\"=\"+option.Value)); using var strings=JsonDocument.Parse(\"[\\\"First\\\",\\\"Second\\\"]\"); ApplyOptions(editor,new FormField(),strings.RootElement); var stringOptions=string.Join(\";\",editor.Options.Select(option=>option.Text+\"=\"+option.Value)); return objectOptions+\"|\"+stringOptions; } }";
    var refreshSyntax = CSharpSyntaxTree.ParseText(refreshProbeSource);
    var refreshReferences = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator).Select(path => MetadataReference.CreateFromFile(path));
    var refreshCompilation = CSharpCompilation.Create("MauiChoiceOptionsRefreshProbe" + Guid.NewGuid().ToString("N"), [refreshSyntax], refreshReferences,
        new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));
    using var refreshImage = new MemoryStream();
    var refreshEmit = refreshCompilation.Emit(refreshImage);
    if (!refreshEmit.Success) throw new InvalidOperationException(string.Join(Environment.NewLine, refreshEmit.Diagnostics));
    var refreshResult = (string)Assembly.Load(refreshImage.ToArray()).GetType("Probe")!.GetMethod("Verify")!.Invoke(null, null)!;
    if (refreshResult != "New B=b;New C=c|First=First;Second=Second") throw new InvalidOperationException("MAUI choice option normalization did not match desktop string and tag/value semantics: " + refreshResult);
    Console.WriteLine("AST_MAUI_CHOICE_OPTIONS_REFRESH_RUNTIME_OK");
    return;
}

if (args.Contains("--maui-single-choice-runtime-only"))
{
    var probeRoot = new DirectoryInfo(AppContext.BaseDirectory);
    while (probeRoot is not null && !File.Exists(Path.Combine(probeRoot.FullName, "AstCompileProbe.csproj"))) probeRoot = probeRoot.Parent;
    var repo = probeRoot?.Parent?.Parent ?? throw new InvalidOperationException("Repository root not found for MAUI single-choice check.");
    var hostSource = File.ReadAllText(Path.Combine(repo.FullName, "src", "XPScript.Compiler", "MauiWindowsProgramSource.cs"));
    const string classSignature = "    private sealed class SingleChoicePicker : ContentView";
    var classStart = hostSource.IndexOf(classSignature, StringComparison.Ordinal);
    if (classStart < 0) throw new InvalidOperationException("Production MAUI SingleChoicePicker class was not found.");
    var classOpen = hostSource.IndexOf('{', classStart);
    var depth = 0;
    var classEnd = classOpen;
    for (; classEnd < hostSource.Length; classEnd++)
    {
        if (hostSource[classEnd] == '{') depth++;
        else if (hostSource[classEnd] == '}' && --depth == 0) { classEnd++; break; }
    }
    if (depth != 0) throw new InvalidOperationException("Production MAUI SingleChoicePicker class did not close.");
    var choiceClass = hostSource[classStart..classEnd].Replace("private sealed class SingleChoicePicker", "public sealed class SingleChoicePicker", StringComparison.Ordinal);
    var wireChange = "case SingleChoicePicker choice: choice.SelectionChanged += Dispatch; break;";
    if (!hostSource.Contains(wireChange, StringComparison.Ordinal)) throw new InvalidOperationException("MAUI Select OnChange is not wired through the choice component event.");
    var probeSource = "using System; using System.Collections.Generic; using System.Linq; " +
        "public class View { } public class ContentView : View { public View? Content { get; set; } } " +
        "public sealed record FormOption(string Text, string Value); " +
        "public sealed class Picker : View { private int _selectedIndex = -1; public List<string> Items { get; } = new(); public int SelectedIndex { get => _selectedIndex; set { if (_selectedIndex == value) return; _selectedIndex = value; SelectedIndexChanged?.Invoke(this, EventArgs.Empty); } } public event EventHandler? SelectedIndexChanged; } " +
        choiceClass +
        "public static class Probe { public static string[] Verify() { var picker = new Picker(); var options = new[] { new FormOption(\"Normal\",\"normal\"), new FormOption(\"Urgent\",\"urgent\") }; var choice = new SingleChoicePicker(picker, options); var changes = 0; choice.SelectionChanged += () => changes++; choice.SetSelectedValue(\"normal\"); if (changes != 0) throw new Exception(\"Reactive selected value dispatched OnChange.\"); picker.SelectedIndex = 1; if (choice.SelectedValue != \"urgent\" || changes != 1) throw new Exception(\"User selection did not map displayed option text to its value and dispatch exactly once.\"); changes = 0; choice.SetOptions(new[] { new FormOption(\"Critical\",\"critical\"), new FormOption(\"Routine\",\"routine\") }, \"routine\"); if (choice.SelectedValue != \"routine\" || changes != 0 || picker.Items[1] != \"Routine\") throw new Exception(\"Reactive option replacement did not update the picker quietly.\"); choice.SetSelectedValue(\"critical\"); if (choice.SelectedValue != \"critical\" || changes != 0) throw new Exception(\"Reactive selected value dispatched OnChange.\"); picker.SelectedIndex = 1; if (choice.SelectedValue != \"routine\" || changes != 1) throw new Exception(\"User selection after reactive update did not dispatch exactly once.\"); return new[] { choice.SelectedValue, changes.ToString() }; } }";
    var syntax = CSharpSyntaxTree.ParseText(probeSource);
    var choiceReferences = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator).Select(path => MetadataReference.CreateFromFile(path));
    var choiceCompilation = CSharpCompilation.Create("MauiSingleChoiceProbe" + Guid.NewGuid().ToString("N"), [syntax], choiceReferences,
        new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));
    using var image = new MemoryStream();
    var choiceEmit = choiceCompilation.Emit(image);
    if (!choiceEmit.Success) throw new InvalidOperationException(string.Join(Environment.NewLine, choiceEmit.Diagnostics));
    var assembly = Assembly.Load(image.ToArray());
    var result = (string[])assembly.GetType("Probe")!.GetMethod("Verify")!.Invoke(null, null)!;
    if (!result.SequenceEqual(["routine", "1"])) throw new InvalidOperationException("MAUI Select text/value or reactive OnChange behavior failed: " + string.Join(";", result));
    Console.WriteLine("AST_MAUI_SINGLE_CHOICE_VALUE_CHANGE_RUNTIME_OK");
    return;
}

if (args.Contains("--maui-radio-group-runtime-only"))
{
    var probeRoot = new DirectoryInfo(AppContext.BaseDirectory);
    while (probeRoot is not null && !File.Exists(Path.Combine(probeRoot.FullName, "AstCompileProbe.csproj"))) probeRoot = probeRoot.Parent;
    var repo = probeRoot?.Parent?.Parent ?? throw new InvalidOperationException("Repository root not found for MAUI RadioGroup check.");
    var hostSource = File.ReadAllText(Path.Combine(repo.FullName, "src", "XPScript.Compiler", "MauiWindowsProgramSource.cs"));
    var dispatcherSource = File.ReadAllText(Path.Combine(repo.FullName, "src", "XPScript.Compiler", "UIFormEventDispatcherPostProcessor.cs"));
    const string radioChangeContract = "if (field.Type == \"RadioGroup\")";
    if (!hostSource.Contains("kind == \"change\" && request.Fields.First(field => field.Name.Equals(name, StringComparison.OrdinalIgnoreCase)).Type == \"RadioGroup\"", StringComparison.Ordinal) ||
        !hostSource.Contains("JsonSerializer.Serialize(new[] { SerializeEditorEventValue", StringComparison.Ordinal) ||
        !dispatcherSource.Contains(radioChangeContract, StringComparison.Ordinal) ||
        !dispatcherSource.Contains("ApplySubmittedValue(field, submittedValues.FirstOrDefault() ?? string.Empty);", StringComparison.Ordinal) ||
        !dispatcherSource.Contains("var values = field.Type == \"RadioGroup\" || IsMultiValueType(field.Type) ? ReadSelectedValues(field.Name) : Array.Empty<string>();", StringComparison.Ordinal) ||
        !hostSource.Contains("(definition.MultiSelect || definition.Type is \"MultiListBox\" or \"MultiSelect\" or \"CheckBoxGroup\") && editor is not ListChoiceView", StringComparison.Ordinal) ||
        !hostSource.Contains("var optionsChanged = options.Length != _options.Length", StringComparison.Ordinal))
        throw new InvalidOperationException("MAUI RadioGroup must preserve the scalar event and submitted-value contract while CheckBoxGroup remains multiselect.");
    const string classSignature = "    private sealed class ChoiceGroupView : ContentView";
    var classStart = hostSource.IndexOf(classSignature, StringComparison.Ordinal);
    if (classStart < 0) throw new InvalidOperationException("Production MAUI ChoiceGroupView class was not found.");
    var classOpen = hostSource.IndexOf('{', classStart);
    var depth = 0;
    var classEnd = classOpen;
    for (; classEnd < hostSource.Length; classEnd++)
    {
        if (hostSource[classEnd] == '{') depth++;
        else if (hostSource[classEnd] == '}' && --depth == 0) { classEnd++; break; }
    }
    if (depth != 0) throw new InvalidOperationException("Production MAUI ChoiceGroupView class did not close.");
    var choiceClass = hostSource[classStart..classEnd].Replace("private sealed class ChoiceGroupView", "public sealed class ChoiceGroupView", StringComparison.Ordinal);
    var probeSource = "using System; using System.Collections.Generic; using System.Linq; " +
        "public class View { public string AutomationId { get; set; } = string.Empty; public int TabIndex { get; set; } public bool IsEnabled { get; set; } = true; public List<TapGestureRecognizer> GestureRecognizers { get; } = new(); } public class ContentView : View { public View? Content { get; set; } } public class VerticalStackLayout : View { public double Spacing { get; set; } public List<View> Children { get; } = new(); } public class HorizontalStackLayout : View { public List<View> Children { get; } = new(); } public class Grid : View { public double ColumnSpacing { get; set; } public List<ColumnDefinition> ColumnDefinitions { get; } = new(); public List<View> Children { get; } = new(); public static void SetColumn(View view, int column) { } } public sealed class ColumnDefinition { public ColumnDefinition(GridLength width) { } } public readonly record struct GridLength { public static GridLength Auto => new(); public static GridLength Star => new(); } public class Label : View { public string? Text { get; set; } public TextAlignment VerticalTextAlignment { get; set; } } public sealed class TapGestureRecognizer { public event EventHandler? Tapped; public void Tap() => Tapped?.Invoke(this, EventArgs.Empty); } public enum TextAlignment { Center } public static class AutomationProperties { public static void SetName(View view, string value) => view.AutomationId += \"|\" + value; public static void SetIsInAccessibleTree(View view, bool value) { } } public static class SemanticProperties { public static void SetDescription(View view, string value) { } } " +
        "public sealed class CheckedChangedEventArgs(bool value) : EventArgs { public bool Value { get; } = value; } public sealed class CheckBox : View { private bool _checked; public bool IsChecked { get => _checked; set { if (_checked == value) return; _checked = value; CheckedChanged?.Invoke(this, new CheckedChangedEventArgs(value)); } } public event EventHandler<CheckedChangedEventArgs>? CheckedChanged; } public sealed class RadioButton : View { private bool _checked; private static readonly Dictionary<string, List<RadioButton>> Groups = new(StringComparer.Ordinal); private string _groupName = string.Empty; public object? Content { get; set; } public string GroupName { get => _groupName; set { _groupName = value; if (!Groups.TryGetValue(value, out var group)) Groups[value] = group = new(); group.Add(this); } } public bool IsChecked { get => _checked; set { if (_checked == value) return; if (value && Groups.TryGetValue(GroupName, out var group)) foreach (var other in group) if (!ReferenceEquals(other, this)) other.SetChecked(false); SetChecked(value); } } private void SetChecked(bool value) { if (_checked == value) return; _checked = value; CheckedChanged?.Invoke(this, EventArgs.Empty); } public event EventHandler? CheckedChanged; } " +
        "public sealed record FormOption(string Text, string Value); public sealed record FormField(bool Enabled, bool ReadOnly, FormOption[] Options, string[] Values, string Value, string Name = \"field\"); public static class ProbeHelpers { public static string FieldText(FormField field) => field.Value; } " +
        choiceClass.Replace("FieldText(field)", "ProbeHelpers.FieldText(field)", StringComparison.Ordinal) +
        "public static class Probe { public static string[] Verify() { var options = new[] { new FormOption(\"North\",\"n\"), new FormOption(\"South\",\"s\"), new FormOption(\"West\",\"w\") }; var field = new FormField(true, false, options, new[] { \"n\", \"w\" }, string.Empty); var group = new ChoiceGroupView(field, true); if (group.SelectedValues.Length != 1 || group.SelectedValue != \"n\") throw new Exception(\"RadioGroup constructor did not normalize conflicting initial Values.\"); var changes = 0; group.SelectionChanged += () => changes++; var rows = ((VerticalStackLayout)group.Content!).Children.Select(row => (Grid)row).ToArray(); var radios = rows.Select(row => (RadioButton)row.Children[0]).ToArray(); var labels = rows.Select(row => (Label)row.Children[1]).ToArray(); labels[0].GestureRecognizers.Single().Tap(); if (group.SelectedValue != \"n\" || group.SelectedValues.Length != 1 || changes != 0) throw new Exception(\"Tapping the selected RadioGroup label cleared or redispatched its selection.\"); labels[1].GestureRecognizers.Single().Tap(); if (group.SelectedValue != \"s\" || group.SelectedValues.Length != 1 || changes != 1) throw new Exception(\"RadioGroup label tap did not select one option with one callback.\"); radios[2].IsChecked = true; if (group.SelectedValue != \"w\" || group.SelectedValues.Length != 1 || changes != 2) throw new Exception(\"RadioGroup RadioButton selection did not preserve exclusive selection.\"); group.SetOptions(options, new HashSet<string>(new[] { \"n\", \"w\" }, StringComparer.Ordinal)); if (group.SelectedValues.Length != 1 || group.SelectedValue != \"n\" || changes != 2) throw new Exception(\"Reactive RadioGroup options did not normalize selection quietly.\"); group.SetSelectedValue(\"w\"); if (group.SelectedValue != \"w\" || changes != 2) throw new Exception(\"Reactive RadioGroup selection dispatched a change.\"); var checksField = new FormField(true, false, options, Array.Empty<string>(), string.Empty); var checksGroup = new ChoiceGroupView(checksField, false); var checkChanges = 0; checksGroup.SelectionChanged += () => checkChanges++; var checkRows = ((VerticalStackLayout)checksGroup.Content!).Children.Select(row => (Grid)row).ToArray(); ((Label)checkRows[0].Children[1]).GestureRecognizers.Single().Tap(); ((Label)checkRows[2].Children[1]).GestureRecognizers.Single().Tap(); if (!checksGroup.SelectedValues.SequenceEqual(new[] { \"n\", \"w\" }) || checkChanges != 2) throw new Exception(\"CheckBoxGroup label taps did not preserve multiple values and one callback each.\"); return new[] { group.SelectedValue, changes.ToString(), string.Join(\",\", checksGroup.SelectedValues), checkChanges.ToString() }; } }";
    var syntax = CSharpSyntaxTree.ParseText(probeSource);
    var radioReferences = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator).Select(path => MetadataReference.CreateFromFile(path));
    var radioCompilation = CSharpCompilation.Create("MauiRadioGroupProbe" + Guid.NewGuid().ToString("N"), [syntax], radioReferences,
        new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));
    using var image = new MemoryStream();
    var radioEmit = radioCompilation.Emit(image);
    if (!radioEmit.Success) throw new InvalidOperationException(string.Join(Environment.NewLine, radioEmit.Diagnostics));
    var assembly = Assembly.Load(image.ToArray());
    var result = (string[])assembly.GetType("Probe")!.GetMethod("Verify")!.Invoke(null, null)!;
    if (!result.SequenceEqual(["w", "2", "n,w", "2"])) throw new InvalidOperationException("MAUI RadioGroup and CheckBoxGroup value/change behavior failed: " + string.Join(";", result));
    Console.WriteLine("AST_MAUI_RADIO_GROUP_SINGLE_CHANGE_RUNTIME_OK");
    return;
}

if (args.Contains("--maui-list-choice-runtime-only"))
{
    var probeRoot = new DirectoryInfo(AppContext.BaseDirectory);
    while (probeRoot is not null && !File.Exists(Path.Combine(probeRoot.FullName, "AstCompileProbe.csproj"))) probeRoot = probeRoot.Parent;
    var repo = probeRoot?.Parent?.Parent ?? throw new InvalidOperationException("Repository root not found for MAUI ListBox check.");
    var hostSource = File.ReadAllText(Path.Combine(repo.FullName, "src", "XPScript.Compiler", "MauiWindowsProgramSource.cs"));
    if (!hostSource.Contains("AutomationId = check.AutomationId + \"__label\"", StringComparison.Ordinal))
        throw new InvalidOperationException("MAUI ListBox option labels must have distinct AutomationIds so UI Automation resolves the native checkbox reliably.");
    if (!hostSource.Contains("AutomationProperties.SetIsInAccessibleTree(check, true);", StringComparison.Ordinal))
        throw new InvalidOperationException("MAUI ListBox option checkboxes must be explicitly present in the accessible tree.");
    const string classSignature = "    private sealed class ListChoiceView : ContentView";
    var classStart = hostSource.IndexOf(classSignature, StringComparison.Ordinal);
    if (classStart < 0) throw new InvalidOperationException("Production MAUI ListChoiceView class was not found.");
    var classOpen = hostSource.IndexOf('{', classStart);
    var depth = 0;
    var classEnd = classOpen;
    for (; classEnd < hostSource.Length; classEnd++)
    {
        if (hostSource[classEnd] == '{') depth++;
        else if (hostSource[classEnd] == '}' && --depth == 0) { classEnd++; break; }
    }
    if (depth != 0) throw new InvalidOperationException("Production MAUI ListChoiceView class did not close.");
    var choiceClass = hostSource[classStart..classEnd].Replace("private sealed class ListChoiceView", "public sealed class ListChoiceView", StringComparison.Ordinal);
    const string applyValuesSignature = "    private static void ApplySelectedValues(View editor, JsonElement values)";
    var applyValuesStart = hostSource.IndexOf(applyValuesSignature, StringComparison.Ordinal);
    var applyValuesEnd = hostSource.IndexOf("\n    }", applyValuesStart, StringComparison.Ordinal) + "\n    }".Length;
    if (applyValuesStart < 0 || applyValuesEnd <= applyValuesStart) throw new InvalidOperationException("Production MAUI ApplySelectedValues helper was not found.");
    var applyValues = hostSource[applyValuesStart..applyValuesEnd].Replace("private static void ApplySelectedValues", "public static void ApplySelectedValues", StringComparison.Ordinal);
    const string multiMapperArm = "ListChoiceView listChoice when field.MultiSelect || field.Type is \"MultiListBox\" or \"MultiSelect\" => listChoice.SelectedValues,";
    const string singleMapperArm = "ListChoiceView listChoice => listChoice.SelectedValue,";
    if (!hostSource.Contains(multiMapperArm, StringComparison.Ordinal) || !hostSource.Contains(singleMapperArm, StringComparison.Ordinal))
        throw new InvalidOperationException("Production MAUI ListChoiceView submit mapper arms were not found.");
    var mapper = "public static object? ReadEditorValue(View editor, FormField field) => editor switch { " + multiMapperArm + " " + singleMapperArm + " _ => null };";
    var probeSource = "using System; using System.Collections.Generic; using System.Linq; using System.Text.Json; " +
        "public class View { public string AutomationId { get; set; } = string.Empty; public int TabIndex { get; set; } public List<TapGestureRecognizer> GestureRecognizers { get; } = new(); } public class ContentView : View { public View? Content { get; set; } } public class VerticalStackLayout : View { public double Spacing { get; set; } public List<View> Children { get; } = new(); } public class HorizontalStackLayout : View { public List<View> Children { get; } = new(); } public class Grid : View { public List<ColumnDefinition> ColumnDefinitions { get; } = new(); public List<View> Children { get; } = new(); public double ColumnSpacing { get; set; } public static void SetColumn(View view, int column) { } } public class ColumnDefinition(GridLength width) { public GridLength Width { get; } = width; } public readonly struct GridLength { public static GridLength Auto => new(); public static GridLength Star => new(); } public class Label : View { public string? Text { get; set; } public TextAlignment VerticalTextAlignment { get; set; } } public sealed class TapGestureRecognizer { public event EventHandler? Tapped; public void Tap() => Tapped?.Invoke(this, EventArgs.Empty); } public enum TextAlignment { Center } public static class AutomationProperties { public static void SetName(View view, string value) => view.AutomationId += \"|\" + value; public static void SetIsInAccessibleTree(View view, bool value) { } } public static class SemanticProperties { public static void SetDescription(View view, string value) { } } " +
        "public sealed class CheckedChangedEventArgs(bool value) : EventArgs { public bool Value { get; } = value; } public sealed class CheckBox : View { private bool _checked; public bool IsEnabled { get; set; } = true; public bool IsChecked { get => _checked; set { if (_checked == value) return; _checked = value; CheckedChanged?.Invoke(this, new CheckedChangedEventArgs(value)); } } public event EventHandler<CheckedChangedEventArgs>? CheckedChanged; } public sealed class RadioButton : View { private bool _checked; private static readonly Dictionary<string, List<RadioButton>> Groups = new(StringComparer.Ordinal); private string _groupName = string.Empty; public object? Content { get; set; } public string GroupName { get => _groupName; set { _groupName = value; if (!Groups.TryGetValue(value, out var group)) Groups[value] = group = new(); group.Add(this); } } public bool IsChecked { get => _checked; set { if (_checked == value) return; if (value && Groups.TryGetValue(GroupName, out var group)) foreach (var other in group) if (!ReferenceEquals(other, this)) other.SetChecked(false); SetChecked(value); } } private void SetChecked(bool value) { if (_checked == value) return; _checked = value; CheckedChanged?.Invoke(this, EventArgs.Empty); } public event EventHandler? CheckedChanged; } public sealed class ChoiceGroupView : View { public void SetValues(IReadOnlySet<string> values) { } } " +
        "public sealed record FormOption(string Text, string Value); public sealed record FormField(bool Enabled, bool ReadOnly, FormOption[] Options, string[] Values, string Value, string Name = \"field\", bool MultiSelect = false, int TabIndex = 0, string Type = \"\"); public static class ProbeHelpers { public static string FieldText(FormField field) => field.Value; } " +
        choiceClass.Replace("FieldText(field)", "ProbeHelpers.FieldText(field)", StringComparison.Ordinal) +
        "public static class Probe { " + mapper + " " + applyValues + " public static string[] Verify() { var options = new[] { new FormOption(\"North\",\"n\"), new FormOption(\"South\",\"s\"), new FormOption(\"West\",\"w\") }; var multiField = new FormField(true, false, options, Array.Empty<string>(), string.Empty, \"regions\", true, 20, \"MultiListBox\"); var multi = new ListChoiceView(multiField, false); using var state = JsonDocument.Parse(\"{\\\"name\\\":\\\"regions\\\",\\\"value\\\":null,\\\"values\\\":[\\\"n\\\",\\\"w\\\"]}\"); var fieldState = state.RootElement; if (fieldState.TryGetProperty(\"value\", out var value)) { var text = value.ValueKind == JsonValueKind.String ? value.GetString() ?? string.Empty : value.ToString(); multi.SetValues(text.Split('\\u001f', StringSplitOptions.RemoveEmptyEntries).ToHashSet(StringComparer.Ordinal)); } if (fieldState.TryGetProperty(\"values\", out var values) && values.ValueKind == JsonValueKind.Array) ApplySelectedValues(multi, values); if (!multi.SelectedValues.SequenceEqual(new[] { \"n\", \"w\" })) throw new Exception(\"MAUI returned action state did not preserve the multi-value selection.\"); var multiSubmit=JsonSerializer.Serialize(ReadEditorValue(multi,multiField)); if(multiSubmit!=\"[\\\"n\\\",\\\"w\\\"]\") throw new Exception(\"MultiListBox selected values did not serialize as an array submit value: \"+multiSubmit); return new[] { multi.SelectedValue, string.Join(\",\", multi.SelectedValues) }; } }";
    var syntax = CSharpSyntaxTree.ParseText(probeSource);
    var listReferences = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator).Select(path => MetadataReference.CreateFromFile(path));
    var listCompilation = CSharpCompilation.Create("MauiListChoiceProbe" + Guid.NewGuid().ToString("N"), [syntax], listReferences,
        new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));
    using var image = new MemoryStream();
    var listEmit = listCompilation.Emit(image);
    if (!listEmit.Success) throw new InvalidOperationException(string.Join(Environment.NewLine, listEmit.Diagnostics));
    var assembly = Assembly.Load(image.ToArray());
    var result = (string[])assembly.GetType("Probe")!.GetMethod("Verify")!.Invoke(null, null)!;
    if (!result.SequenceEqual(["n", "n,w"])) throw new InvalidOperationException("MAUI single/multi ListBox behavior failed: " + string.Join(";", result));
    Console.WriteLine("AST_MAUI_LIST_CHOICE_SINGLE_MULTI_RUNTIME_OK");
    Console.WriteLine("MAUI callback observes current selected values");
    return;
}

if (args.Contains("--maui-validation-submit-runtime-only"))
{
    var probeRoot = new DirectoryInfo(AppContext.BaseDirectory);
    while (probeRoot is not null && !File.Exists(Path.Combine(probeRoot.FullName, "AstCompileProbe.csproj"))) probeRoot = probeRoot.Parent;
    var repo = probeRoot?.Parent?.Parent ?? throw new InvalidOperationException("Repository root not found for MAUI validation submit check.");
    var hostSource = File.ReadAllText(Path.Combine(repo.FullName, "src", "XPScript.Compiler", "MauiWindowsProgramSource.cs"));
    var start = hostSource.IndexOf("                if (!accepted && request.ShowValidationErrors)", StringComparison.Ordinal);
    var end = hostSource.IndexOf("                if (accepted) completion.TrySetResult", start, StringComparison.Ordinal);
    if (start < 0 || end < 0) throw new InvalidOperationException("Production MAUI rejected-submit validation path was not found.");
    var branch = hostSource[start..end];
    var validationProbeSource = "using System; using System.Linq; using System.Collections.Generic; " +
        "public static class MainThread { public static void BeginInvokeOnMainThread(Action action) => action(); } " +
        "public static class Task { public static System.Threading.Tasks.Task Delay(int milliseconds) => System.Threading.Tasks.Task.CompletedTask; } " +
        "public sealed record Field(string Name); public sealed class Label { public bool IsVisible { get; set; } public string Text { get; set; } = string.Empty; } " +
        "public sealed class View { public int FocusCount { get; private set; } public bool Focus() { FocusCount++; return true; } } " +
        "public sealed record Request(bool ShowValidationErrors, bool ValidationSummary, bool FocusFirstError, bool AnnounceValidationErrors, string InitialFocus) { public string InstanceId { get; } = \"probe\"; public Field[] Fields { get; } = { new(\"first\"), new(\"second\") }; } " +
        "public sealed class ScreenReader { public string Message { get; private set; } = string.Empty; public void Announce(string value) => Message = value; public void Reset() => Message = string.Empty; } " +
        "public static class SemanticScreenReader { public static ScreenReader Default { get; } = new(); } " +
        "public static class Probe { public static string LastAnnouncement = string.Empty; public static string LastPriority = string.Empty; public static void Announce(string instanceId, string message, string priority) { LastAnnouncement = message; LastPriority = priority; } public static (string summary, bool visible, int firstFocus, int secondFocus, string announcement, string priority) Run(bool show, bool summary, bool focusFirst, bool announce, int initialErrors, string initialFocus = \"\") { SemanticScreenReader.Default.Reset(); LastAnnouncement = string.Empty; LastPriority = string.Empty; bool accepted = false; var request = new Request(show, summary, focusFirst, announce, initialFocus); var validationSummary = new Label(); var fields = new[] { new Field(\"first\"), new Field(\"second\") }; var fieldValidationLabels = new Dictionary<string, Label> { [\"first\"] = new() { IsVisible = initialErrors >= 1 }, [\"second\"] = new() { IsVisible = initialErrors >= 2 } }; var fieldEditors = new Dictionary<string, View> { [\"first\"] = new(), [\"second\"] = new() }; " + branch +
        "return (validationSummary.Text, validationSummary.IsVisible, fieldEditors[\"first\"].FocusCount, fieldEditors[\"second\"].FocusCount, LastAnnouncement, LastPriority); } }";
    var syntax = CSharpSyntaxTree.ParseText(validationProbeSource);
    var validationReferences = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator).Select(path => MetadataReference.CreateFromFile(path));
    var validationCompilation = CSharpCompilation.Create("MauiValidationSubmitProbe" + Guid.NewGuid().ToString("N"), [syntax], validationReferences,
        new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));
    using var image = new MemoryStream();
    var validationEmit = validationCompilation.Emit(image);
    if (!validationEmit.Success) throw new InvalidOperationException(string.Join(Environment.NewLine, validationEmit.Diagnostics));
    var assembly = Assembly.Load(image.ToArray());
    var result = ((string summary, bool visible, int firstFocus, int secondFocus, string announcement, string priority))assembly.GetType("Probe")!.GetMethod("Run")!.Invoke(null, [true, true, true, true, 1, ""])!;
    if (result.summary != "There is 1 validation error." || !result.visible || result.firstFocus != 1 || result.secondFocus != 0 || result.announcement != result.summary || result.priority != "Assertive")
        throw new InvalidOperationException($"MAUI rejected-submit behavior failed: {result}");
    var explicitInitialFocus = ((string summary, bool visible, int firstFocus, int secondFocus, string announcement, string priority))assembly.GetType("Probe")!.GetMethod("Run")!.Invoke(null, [true, true, true, true, 1, "second"])!;
    if (explicitInitialFocus.firstFocus != 0 || explicitInitialFocus.secondFocus != 0)
        throw new InvalidOperationException($"MAUI explicit InitialFocus did not suppress automatic first-invalid focus: {explicitInitialFocus}");
    var multiple = ((string summary, bool visible, int firstFocus, int secondFocus, string announcement, string priority))assembly.GetType("Probe")!.GetMethod("Run")!.Invoke(null, [true, true, true, true, 2, ""])!;
    if (multiple.summary != "There are 2 validation errors." || !multiple.visible || multiple.firstFocus != 1 || multiple.secondFocus != 0 || multiple.announcement != multiple.summary || multiple.priority != "Assertive")
        throw new InvalidOperationException($"MAUI multiple-error summary/focus behavior failed: {multiple}");
    var cleared = ((string summary, bool visible, int firstFocus, int secondFocus, string announcement, string priority))assembly.GetType("Probe")!.GetMethod("Run")!.Invoke(null, [true, true, true, true, 0, ""])!;
    if (cleared.visible || cleared.firstFocus != 0 || cleared.secondFocus != 0 || cleared.announcement.Length != 0)
        throw new InvalidOperationException($"MAUI cleared-error summary/focus behavior failed: {cleared}");
    var disabled = ((string summary, bool visible, int firstFocus, int secondFocus, string announcement, string priority))assembly.GetType("Probe")!.GetMethod("Run")!.Invoke(null, [false, true, true, true, 2, ""])!;
    if (disabled.visible || disabled.firstFocus != 0 || disabled.secondFocus != 0 || disabled.announcement.Length != 0)
        throw new InvalidOperationException($"MAUI ShowValidationErrors=false behavior failed: {disabled}");
    Console.WriteLine("AST_MAUI_VALIDATION_SUBMIT_RUNTIME_OK");
    Console.WriteLine("AST_MAUI_INITIAL_FOCUS_PRECEDENCE_RUNTIME_OK");
    return;
}

if (args.Contains("--ui-regex-submit-runtime-only"))
{
    var probeRoot = new DirectoryInfo(AppContext.BaseDirectory);
    while (probeRoot is not null && !File.Exists(Path.Combine(probeRoot.FullName, "AstCompileProbe.csproj"))) probeRoot = probeRoot.Parent;
    var fixture = Path.Combine(probeRoot!.FullName, "ui-regex-submit-runtime.xps");
    var output = Path.Combine(Path.GetTempPath(), "xps-ui-regex-submit-" + Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(output);
    try
    {
        var regexGeneratedSource = await AstCompiler.GenerateSourceAsync(fixture, output, RuntimeInformation.RuntimeIdentifier, allowDynamicMembers: false);
        await RunRoslynCompiler.CompileAsync(regexGeneratedSource, output, true);
        var assembly = Assembly.LoadFile(Path.Combine(output, "Generated.dll"));
        var regexProgram = assembly.GetType("Program") ?? throw new InvalidOperationException("Regex submit probe Program type missing.");
        regexProgram.GetMethod("Main")!.Invoke(null, null);
        var form = regexProgram.GetField("CurrentForm", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)?.GetValue(null)
            ?? throw new InvalidOperationException("Regex submit probe UIForm was not created.");
        var dispatch = form.GetType().GetMethod("DispatchRegisteredEvent", BindingFlags.NonPublic | BindingFlags.Instance)
            ?? throw new InvalidOperationException("UIForm submit dispatcher was not installed.");
        var rejected = dispatch.Invoke(form, ["submit:OK", "{\"code\":\"bad-1\",\"phone\":\"+1 555 0100\"}"])?.ToString() ?? "{}";
        using (var response = System.Text.Json.JsonDocument.Parse(rejected))
        {
            if (!response.RootElement.TryGetProperty("accepted", out var accepted) || accepted.ValueKind != System.Text.Json.JsonValueKind.False)
                throw new InvalidOperationException("UIForm accepted a submitted value that failed RegexPattern.");
            var fieldState = response.RootElement.GetProperty("fields").EnumerateArray().Single(field => field.GetProperty("name").GetString() == "code");
            if (!fieldState.TryGetProperty("validationError", out var validationError) || !validationError.GetString()!.Contains("required format", StringComparison.Ordinal))
                throw new InvalidOperationException("Rejected regex submit did not return field validation feedback.");
        }
        var acceptedState = dispatch.Invoke(form, ["submit:OK", "{\"code\":\"ABC-1234\",\"phone\":\"+1 555 0100\"}"])?.ToString() ?? "{}";
        using var validResponse = System.Text.Json.JsonDocument.Parse(acceptedState);
        if (!validResponse.RootElement.TryGetProperty("accepted", out var valid) || valid.ValueKind != System.Text.Json.JsonValueKind.True ||
            form.GetType().GetMethod("GetFieldValueString")!.Invoke(form, ["code"])?.ToString() != "ABC-1234" ||
            form.GetType().GetMethod("GetFieldValueString")!.Invoke(form, ["phone"])?.ToString() != "+1 555 0100")
            throw new InvalidOperationException("UIForm did not accept and retain a submitted value that matched RegexPattern.");
        Console.WriteLine("AST_UI_REGEX_SUBMIT_RUNTIME_OK");
        Console.WriteLine("AST_UI_TELFIELD_SUBMIT_RUNTIME_OK");
    }
    finally { try { Directory.Delete(output, true); } catch { } }
    return;
}

if (args.Contains("--uiform-image-data-uri-limit-only"))
{
    var probeRoot = new DirectoryInfo(AppContext.BaseDirectory);
    while (probeRoot is not null && !Directory.Exists(Path.Combine(probeRoot.FullName, "src", "XPScript.Compiler"))) probeRoot = probeRoot.Parent;
    var root = probeRoot?.FullName ?? throw new InvalidOperationException("Repository root not found for UI image data URI size contract check.");
    var postProcessor = File.ReadAllText(Path.Combine(root, "src", "XPScript.Compiler", "UIFormMediaButtonsPostProcessor.cs"));
    if (!postProcessor.Contains("var isImageDataUri = kind.Equals(\"image\", StringComparison.OrdinalIgnoreCase)", StringComparison.Ordinal) ||
        !postProcessor.Contains("const long maximumImageBytes = 32L * 1024 * 1024", StringComparison.Ordinal) ||
        !postProcessor.Contains("const long maximumDataUriHeaderCharacters = 128", StringComparison.Ordinal) ||
        !postProcessor.Contains("((maximumImageBytes + 2L) / 3L) * 4L + maximumDataUriHeaderCharacters", StringComparison.Ordinal) ||
        !postProcessor.Contains("else if (text.Length > 4096)", StringComparison.Ordinal))
        throw new InvalidOperationException("UIForm image data URIs must accept bounded image payloads while retaining the short limit for ordinary media sources.");
    Console.WriteLine("AST_UI_IMAGE_DATA_URI_SIZE_LIMIT_OK");
    return;
}

if (args.Contains("--ui-component-sizing-only"))
{
    var probeRoot = new DirectoryInfo(AppContext.BaseDirectory);
    while (probeRoot is not null && !File.Exists(Path.Combine(probeRoot.FullName, "AstCompileProbe.csproj"))) probeRoot = probeRoot.Parent;
    var repo = probeRoot?.Parent?.Parent ?? throw new InvalidOperationException("Repository root not found for UI component sizing compile check.");
    var fixture = Path.Combine(repo.FullName, "tests", "ast-compile-probe", "ui-component-sizing.xps");
    var sizingGenerated = await AstCompiler.GenerateSourceAsync(fixture,
        Path.Combine(Path.GetTempPath(), "xps-ui-component-sizing-" + Guid.NewGuid().ToString("N")),
        RuntimeInformation.RuntimeIdentifier, allowDynamicMembers: false);
    var sampleFixture = Path.Combine(repo.FullName, "samples", "ui-component-sizing.xps");
    _ = await AstCompiler.GenerateSourceAsync(sampleFixture,
        Path.Combine(Path.GetTempPath(), "xps-ui-component-sizing-sample-" + Guid.NewGuid().ToString("N")),
        RuntimeInformation.RuntimeIdentifier, allowDynamicMembers: false);
    foreach (var dimension in new[] { "240", "36", "96", "64", "180", "42", "520", "360", "Arial", "14" })
        if (!sizingGenerated.Contains(dimension, StringComparison.Ordinal))
            throw new InvalidOperationException("UI component sizing did not generate the expected dimension: " + dimension);
    var browserSource = File.ReadAllText(Path.Combine(repo.FullName, "src", "XPScript.Web.Compiler", "XpsBrowserWasmCompiler.cs"));
    var uiBridgeSource = File.ReadAllText(Path.Combine(repo.FullName, "src", "XPScript.Compiler", "UIExtensionDesktopRuntimeSource.cs"));
    foreach (var sizingContract in new[]
    {
        "if(Number(grid.width)>0)node.style.width=String(grid.width)+'px'",
        "if(Number(grid.height)>0)node.style.height=String(grid.height)+'px'",
        "if(grid.font)node.style.fontFamily=String(grid.font)",
        "if(Number(grid.fontSize)>0)node.style.fontSize=String(grid.fontSize)+'px'",
        "if(Number(field.width)>0)e.style.width=String(field.width)+'px'",
        "if(Number(field.height)>0)e.style.height=String(field.height)+'px'",
        "if(field.font)e.style.fontFamily=String(field.font)",
        "if(Number(field.fontSize)>0)e.style.fontSize=String(field.fontSize)+'px'",
        "if(Number(field.width)>0)wrap.style.width=String(field.width)+'px'",
        "if(Number(field.height)>0)wrap.style.height=String(field.height)+'px'",
        "if(field.font)wrap.style.fontFamily=String(field.font)",
        "if(Number(field.fontSize)>0)wrap.style.fontSize=String(field.fontSize)+'px'",
        "if(definition.font)button.style.fontFamily=String(definition.font)",
        "if(Number(definition.fontSize)>0)button.style.fontSize=String(definition.fontSize)+'px'"
    })
        if (!browserSource.Contains(sizingContract, StringComparison.Ordinal))
            throw new InvalidOperationException("Browser-WASM UI component sizing renderer is missing: " + sizingContract);
    if (!uiBridgeSource.Contains("width = grid.Width, height = grid.Height, font = grid.Font, fontSize = grid.FontSize", StringComparison.Ordinal))
        throw new InvalidOperationException("UIGrid sizing and typography are missing from the shared form host payload.");
    var sharedRuntime = File.ReadAllText(Path.Combine(repo.FullName, "src", "XPScript.Compiler", "UIExtensionRuntimeSource.cs"));
    var actionState = File.ReadAllText(Path.Combine(repo.FullName, "src", "XPScript.Compiler", "UIFormEventDispatcherPostProcessor.cs"));
    var desktopContracts = File.ReadAllText(Path.Combine(repo.FullName, "src", "XPScript.UI.Desktop", "DesktopBridgeContracts.cs"));
    var desktopHost = File.ReadAllText(Path.Combine(repo.FullName, "src", "XPScript.UI.Desktop", "DesktopFormHost.cs"));
    var androidHost = File.ReadAllText(Path.Combine(repo.FullName, "src", "XPScript.Compiler", "AndroidUIHostSource.cs"));
    foreach (var hostContract in new[]
    {
        (sharedRuntime, "AppendGridStyle(html, grid, columns)"),
        (sharedRuntime, "if (grid.FontSize is > 0) html.Append(\"font-size:\")"),
        (actionState, "fontSize = grid.FontSize"),
        (desktopContracts, "public double? FontSize { get; init; }"),
        (desktopHost, "if (definition.FontSize is > 0) child.FontSize = definition.FontSize.Value"),
        (desktopHost, "child.FontFamily = new FontFamily(definition.Font)"),
        (androidHost, "foreach (var child in grid.Children.OfType<TemplatedControl>())"),
        (androidHost, "child.FontFamily = new FontFamily(font)"),
        (androidHost, "child.FontSize = fontSize"),
        (androidHost, "patchWidthValue")
    })
        if (!hostContract.Item1.Contains(hostContract.Item2, StringComparison.Ordinal))
            throw new InvalidOperationException("UIGrid typography is missing from a platform renderer or callback state: " + hostContract.Item2);
    Console.WriteLine("AST_UI_GRID_TYPOGRAPHY_CROSS_HOST_OK");
    Console.WriteLine("AST_UI_COMPONENT_SIZING_COMPILE_OK");
    return;
}

if (args.Contains("--android-image-path-source-only"))
{
    var probeRoot = new DirectoryInfo(AppContext.BaseDirectory);
    while (probeRoot is not null && !Directory.Exists(Path.Combine(probeRoot.FullName, "src", "XPScript.Compiler"))) probeRoot = probeRoot.Parent;
    var root = probeRoot?.FullName ?? throw new InvalidOperationException("Repository root not found for Android image path source contract check.");
    var androidHost = File.ReadAllText(Path.Combine(root, "src", "XPScript.Compiler", "AndroidUIHostSource.cs"));
    foreach (var contract in new[]
    {
        "if (Path.IsPathRooted(value))",
        "EnsureAndroidImagePathHasNoReparsePoints(rootedPath);",
        "EnsureAndroidImagePathHasNoReparsePoints(candidate);",
        "private static void EnsureAndroidImagePathHasNoReparsePoints(string candidate)",
        "new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, useAsync: true)",
        "EnsureAndroidPackagedAssetPath(assetCandidate, root);",
        "UIForm image paths may not resolve through symbolic links or reparse points."
    })
        if (!androidHost.Contains(contract, StringComparison.Ordinal))
            throw new InvalidOperationException("Generated Android UIForm image path safety is missing: " + contract);
    Console.WriteLine("AST_ANDROID_UIFORM_IMAGE_PATH_SAFETY_OK");
    return;
}

if (args.Contains("--desktop-grid-only"))
{
    await DesktopGridProbe.RunAsync();
    return;
}
if (args.Contains("--ui-accessibility-renderer-source-only"))
{
    var probeRoot = new DirectoryInfo(AppContext.BaseDirectory);
    while (probeRoot is not null && !Directory.Exists(Path.Combine(probeRoot.FullName, "src", "XPScript.Compiler"))) probeRoot = probeRoot.Parent;
    var root = probeRoot?.FullName ?? throw new InvalidOperationException("Repository root not found for UI accessibility renderer contract check.");
    var compilerSource = File.ReadAllText(Path.Combine(root, "src", "XPScript.Compiler", "UIExtensionRuntimeSource.cs"));
    var renderer = new UIFormAccessibilityPostProcessor().Transform(compilerSource, "form.FocusFirstError");
    const string firstErrorFocus = "if (FocusFirstError && HasValidationErrors && _initialFocus.Length == 0) FocusFirstInvalid();";
    const string fieldsLoop = "foreach (var field in _fields)";
    const string validationSummary = "if (ValidationSummary && HasValidationErrors)";
    var renderStart = renderer.IndexOf("private string RenderWebForm()", StringComparison.Ordinal);
    var fieldsIndex = renderStart < 0 ? -1 : renderer.IndexOf(fieldsLoop, renderStart, StringComparison.Ordinal);
    var focusIndex = renderStart < 0 ? -1 : renderer.IndexOf(firstErrorFocus, renderStart, StringComparison.Ordinal);
    var summaryIndex = renderStart < 0 ? -1 : renderer.IndexOf(validationSummary, renderStart, StringComparison.Ordinal);
    if (renderStart < 0 || fieldsIndex < 0 || focusIndex < renderStart || focusIndex > fieldsIndex || summaryIndex < fieldsIndex)
        throw new InvalidOperationException("UIForm first-validation-error focus must be selected before fields are rendered, with the validation summary rendered afterward.");
    Console.WriteLine("AST_UI_ACCESSIBILITY_FIRST_ERROR_RENDER_ORDER_OK");
    return;
}
if (args.Contains("--uiform-temporal-picker-source-only"))
{
    var probeRoot = new DirectoryInfo(AppContext.BaseDirectory);
    while (probeRoot is not null && !Directory.Exists(Path.Combine(probeRoot.FullName, "src", "XPScript.Compiler"))) probeRoot = probeRoot.Parent;
    var root = probeRoot?.FullName ?? throw new InvalidOperationException("Repository root not found for UI temporal picker bounds contract check.");
    var sharedRenderer = File.ReadAllText(Path.Combine(root, "src", "XPScript.Compiler", "UIExtensionRuntimeSource.cs"));
    foreach (var contract in new[]
    {
        "case \"DateField\": html.Append(\"<input type=\\\"date\\\"",
        "case \"TimeField\": html.Append(\"<input type=\\\"time\\\"",
        "case \"DateTimeField\": html.Append(\"<input type=\\\"datetime-local\\\"",
        "case \"MonthField\": html.Append(\"<input type=\\\"month\\\"",
        "dateMinimum.ToString(\"yyyy-MM-dd\"",
        "timeMinimum.ToString(\"HH:mm:ss\"",
        "dateTimeMinimum.ToString(\"yyyy-MM-dd'T'HH:mm:ss\"",
        "monthMinimum.ToString(\"yyyy-MM\""
    })
        if (!sharedRenderer.Contains(contract, StringComparison.Ordinal))
            throw new InvalidOperationException("Server-web temporal picker min/max renderer is missing: " + contract);

    var browserRenderer = File.ReadAllText(Path.Combine(root, "src", "XPScript.Web.Compiler", "XpsBrowserWasmCompiler.cs"));
    foreach (var contract in new[]
    {
        "if(field.dateMinimum&&fieldType(field)==='datefield')editor.min=String(field.dateMinimum)",
        "if(field.dateMaximum&&fieldType(field)==='datefield')editor.max=String(field.dateMaximum)",
        "if(field.timeMinimum&&fieldType(field)==='timefield')editor.min=String(field.timeMinimum)",
        "if(field.timeMaximum&&fieldType(field)==='timefield')editor.max=String(field.timeMaximum)",
        "if(field.dateTimeMinimum&&fieldType(field)==='datetimefield')editor.min=String(field.dateTimeMinimum)",
        "if(field.dateTimeMaximum&&fieldType(field)==='datetimefield')editor.max=String(field.dateTimeMaximum)",
        "if(field.monthMinimum&&fieldType(field)==='monthfield')editor.min=String(field.monthMinimum)",
        "if(field.monthMaximum&&fieldType(field)==='monthfield')editor.max=String(field.monthMaximum)"
    })
        if (!browserRenderer.Contains(contract, StringComparison.Ordinal))
            throw new InvalidOperationException("Browser-WASM temporal picker min/max renderer is missing: " + contract);
    Console.WriteLine("AST_UIFORM_TEMPORAL_PICKER_BOUNDS_OK");
    return;
}
if (args.Contains("--android-temporal-picker-bounds-source-only"))
{
    var probeRoot = new DirectoryInfo(AppContext.BaseDirectory);
    while (probeRoot is not null && !Directory.Exists(Path.Combine(probeRoot.FullName, "src", "XPScript.Compiler"))) probeRoot = probeRoot.Parent;
    var root = probeRoot?.FullName ?? throw new InvalidOperationException("Repository root not found for Android temporal picker bounds contract check.");
    var androidHost = File.ReadAllText(Path.Combine(root, "src", "XPScript.Compiler", "AndroidUIHostSource.cs"));
    foreach (var contract in new[]
    {
        "\"DateField\" => new Avalonia.Controls.CalendarDatePicker(),",
        "private sealed class AndroidTemporalBounds",
        "private static void SetTemporalBounds(Control editor, JsonElement field)",
        "datePicker.DisplayDateStart = bounds.DateMinimum?.Date;",
        "dateTimeEditor.DateEditor.DisplayDateStart = bounds.DateTimeMinimum?.Date;",
        "var minimumYear = bounds.MonthMinimum?.Year ?? 1;",
        "monthEditor.YearEditor.Minimum = minimumYear;",
        "private static bool ClampTemporalEditorToBounds(Control editor)",
        "if (bounds.IsApplying) return true;",
        "SetTemporalBounds(editor, field);",
        "ClampTemporalEditorToBounds(editor);",
        "if (bounds.TimeMinimum is { } minimum && value < minimum) value = minimum;",
        "monthEditor.MonthEditor.ItemsSource = Enumerable.Range(minimumMonth, maximumMonth - minimumMonth + 1)",
        "if (bounds.TimeMinimum is { } minimum && value < minimum) value = minimum"
    })
        if (!androidHost.Contains(contract, StringComparison.Ordinal))
            throw new InvalidOperationException("Generated Android temporal picker bound behavior is missing: " + contract);
    var uiformDocumentation = File.ReadAllText(Path.Combine(root, "docs", "uiform.md"));
    foreach (var contract in new[]
    {
        "`UIDate` is `yyyy-MM-dd`",
        "`UITime` is `HH:mm`",
        "`UIDateTime` is `yyyy-MM-dd'T'HH:mm`",
        "`UIMonth` is `yyyy-MM`",
        "UIForm does not shift values to UTC or the device timezone."
    })
        if (!uiformDocumentation.Contains(contract, StringComparison.Ordinal))
            throw new InvalidOperationException("UIForm temporal value format documentation is missing: " + contract);
    Console.WriteLine("AST_ANDROID_TEMPORAL_PICKER_BOUNDS_OK");
    return;
}
if (args.Contains("--android-color-picker-palette-source-only"))
{
    var probeRoot = new DirectoryInfo(AppContext.BaseDirectory);
    while (probeRoot is not null && !Directory.Exists(Path.Combine(probeRoot.FullName, "src", "XPScript.Compiler"))) probeRoot = probeRoot.Parent;
    var root = probeRoot?.FullName ?? throw new InvalidOperationException("Repository root not found for Android color picker palette check.");
    var androidHost = File.ReadAllText(Path.Combine(root, "src", "XPScript.Compiler", "AndroidUIHostSource.cs"));
    var xpImageSource = File.ReadAllText(Path.Combine(root, "src", "XPScript.Compiler", "XPImageRuntimeSource.cs"));
    if (!androidHost.Contains("ColorMapColorAt(18, 8, x, y)", StringComparison.Ordinal) ||
        !androidHost.Contains("private static string ColorMapColorAt(int width, int height, int x, int y)", StringComparison.Ordinal) ||
        !androidHost.Contains("button.Click += (_, _) => ValueEditor.Text = color;", StringComparison.Ordinal) ||
        !androidHost.Contains("colorField.ValueEditor.TextChanged += (_, _) => DispatchFieldChange(name, colorField.ValueEditor.Text ?? string.Empty);", StringComparison.Ordinal))
        throw new InvalidOperationException("Android ColorField must use the shared XPImage palette and dispatch the selected #RRGGBB value.");
    foreach (var contract in new[]
    {
        "public static string ColorMapColorAt(int width, int height, int x, int y)",
        "if (x < 0 || x >= width || y < 0 || y >= height)",
        "return HsvToRgb(hue, saturation, 1d);",
        "return $\"#{(int)System.Math.Round((red + match) * 255d):X2}{(int)System.Math.Round((green + match) * 255d):X2}{(int)System.Math.Round((blue + match) * 255d):X2}\";"
    })
        if (!xpImageSource.Contains(contract, StringComparison.Ordinal))
            throw new InvalidOperationException("XPImage shared color palette implementation is missing: " + contract);
    Console.WriteLine("AST_ANDROID_COLOR_PICKER_SHARED_PALETTE_OK");
    return;
}
if (args.Contains("--ui-textarea-contract-only"))
{
    var probeRoot = new DirectoryInfo(AppContext.BaseDirectory);
    while (probeRoot is not null && !Directory.Exists(Path.Combine(probeRoot.FullName, "src", "XPScript.Compiler"))) probeRoot = probeRoot.Parent;
    var root = probeRoot?.FullName ?? throw new InvalidOperationException("Repository root not found for UI TextArea cross-host contract check.");
    var sharedRuntime = File.ReadAllText(Path.Combine(root, "src", "XPScript.Compiler", "UIExtensionRuntimeSource.cs"));
    var desktopBridge = File.ReadAllText(Path.Combine(root, "src", "XPScript.Compiler", "UIExtensionDesktopRuntimeSource.cs"));
    var androidHost = File.ReadAllText(Path.Combine(root, "src", "XPScript.Compiler", "AndroidUIHostSource.cs"));
    foreach (var contract in new[]
    {
        "case \"TextArea\": html.Append(\"<textarea id=\\\"xps_\")",
        "editor.Focusable = !accessibilityHidden && (!field.TryGetProperty(\"focusable\"",
        "editor.IsTabStop = !accessibilityHidden && (!field.TryGetProperty(\"isTabStop\"",
        "if (field.TryGetProperty(\"accessibleName\", out var accessibleNameValue)",
        "accessibleDescription = field.AccessibleDescription,",
        "width = field.Width, height = field.Height, font = field.Font, fontSize = field.FontSize"
    })
        if (!(sharedRuntime + desktopBridge + androidHost).Contains(contract, StringComparison.Ordinal))
            throw new InvalidOperationException("UI TextArea cross-host focus/accessibility/sizing contract is missing: " + contract);
    if (!sharedRuntime.Contains("AddTextArea(object? name, object? label) => AddField(name, label, \"TextArea\")", StringComparison.Ordinal) ||
        !androidHost.Contains("\"TextArea\" => new TextBox { PlaceholderText = placeholder, AcceptsReturn = true, MinHeight = 120", StringComparison.Ordinal) ||
        !androidHost.Contains("if (editor is TextBox textEditor)", StringComparison.Ordinal))
        throw new InvalidOperationException("UI TextArea multiline or platform editor contract is missing.");
    Console.WriteLine("AST_UI_TEXTAREA_CROSS_HOST_CONTRACT_OK");
    return;
}
if (args.Contains("--ui-decimal-web-contract-only"))
{
    var probeRoot = new DirectoryInfo(AppContext.BaseDirectory);
    while (probeRoot is not null && !Directory.Exists(Path.Combine(probeRoot.FullName, "src", "XPScript.Compiler"))) probeRoot = probeRoot.Parent;
    var root = probeRoot?.FullName ?? throw new InvalidOperationException("Repository root not found for UI decimal web contract check.");
    var decimalRuntimeText = File.ReadAllText(Path.Combine(root, "src", "XPScript.Compiler", "UIExtensionRuntimeSource.cs"));
    if (!decimalRuntimeText.Contains("case \"DecimalField\":", StringComparison.Ordinal) ||
        !decimalRuntimeText.Contains("case \"CurrencyField\": html.Append(\"<input type=\\\"number\\\" inputmode=\\\"decimal\\\" step=\\\"any\\\"", StringComparison.Ordinal) ||
        !decimalRuntimeText.Contains("case \"CurrencyField\":", StringComparison.Ordinal))
        throw new InvalidOperationException("Decimal/Currency web inputs must use decimal input mode and arbitrary precision step.");
    Console.WriteLine("AST_UI_DECIMAL_CURRENCY_WEB_INPUTMODE_OK");
    return;
}
if (args.Contains("--decimal-api-member-widening-only"))
{
    var probeRoot = new DirectoryInfo(AppContext.BaseDirectory);
    while (probeRoot is not null && !File.Exists(Path.Combine(probeRoot.FullName, "AstCompileProbe.csproj"))) probeRoot = probeRoot.Parent;
    var repo = probeRoot?.Parent?.Parent ?? throw new InvalidOperationException("Repository root not found for Decimal API member conversion check.");
    var fixture = Path.Combine(repo.FullName, "samples", "maui-windows-uiform-text.xps");
    var output = Path.Combine(Path.GetTempPath(), "xps-decimal-api-member-" + Guid.NewGuid().ToString("N"));
    var decimalApiGenerated = await AstCompiler.GenerateSourceForDestinationAsync(fixture, output, "maui-windows", allowDynamicMembers: false);
    foreach (var expected in new[] { "Minimum = ((decimal)(0L))", "Maximum = ((decimal)(10L))", "Step = (double)(0.5D)" })
        if (!decimalApiGenerated.Contains(expected, StringComparison.Ordinal)) throw new InvalidOperationException("API member numeric conversion was not emitted: " + expected);
    Console.WriteLine("AST_DECIMAL_API_MEMBER_WIDENING_OK");
    return;
}
if (args.Contains("--ui-range-step-web-only"))
{
    var probeRoot = new DirectoryInfo(AppContext.BaseDirectory);
    while (probeRoot is not null && !File.Exists(Path.Combine(probeRoot.FullName, "AstCompileProbe.csproj"))) probeRoot = probeRoot.Parent;
    var fixturePath = Path.Combine(probeRoot!.FullName, "ui-range-step.xps");
    var outputPath = Path.Combine(Path.GetTempPath(), "xps-ui-range-step-" + Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(outputPath);
    try
    {
        var generatedRangeSource = await AstCompiler.GenerateSourceAsync(fixturePath, outputPath, RuntimeInformation.RuntimeIdentifier);
        await RunRoslynCompiler.CompileAsync(generatedRangeSource, outputPath, true);
        var assembly = Assembly.LoadFile(Path.Combine(outputPath, "Generated.dll"));
        var rangeProgram = assembly.GetType("Program") ?? throw new InvalidOperationException("UI range step fixture Program type missing.");
        rangeProgram.GetMethod("Main")!.Invoke(null, null);
        var form = rangeProgram.GetField("CurrentForm", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)?.GetValue(null)
            ?? throw new InvalidOperationException("UI range step form was not created.");
        var range = rangeProgram.GetField("CurrentRange", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)?.GetValue(null)
            ?? throw new InvalidOperationException("UI range component was not created.");
        if (Convert.ToDouble(range.GetType().GetProperty("Step")!.GetValue(range), System.Globalization.CultureInfo.InvariantCulture) != 0.25 ||
            Convert.ToDouble(range.GetType().GetProperty("Value")!.GetValue(range), System.Globalization.CultureInfo.InvariantCulture) != 0.75)
            throw new InvalidOperationException("UI RangeField did not retain its snapped value and step.");
        var render = form.GetType().GetMethod("RenderWebForm", BindingFlags.NonPublic | BindingFlags.Instance, null, Type.EmptyTypes, null)!;
        var html = render.Invoke(form, null)?.ToString() ?? string.Empty;
        if (!html.Contains("type=\"range\" step=\"0.25\"", StringComparison.Ordinal) || html.Contains("type=\"range\" step=\"any\"", StringComparison.Ordinal))
            throw new InvalidOperationException("Server-web RangeField did not render its configured snap step.");
        Console.WriteLine("AST_UI_RANGEFIELD_WEB_STEP_OK");
    }
    finally { try { Directory.Delete(outputPath, true); } catch { } }
    return;
}
if (args.Contains("--ui-icon-server-render-only"))
{
    var probeRoot = new DirectoryInfo(AppContext.BaseDirectory);
    while (probeRoot is not null && !File.Exists(Path.Combine(probeRoot.FullName, "AstCompileProbe.csproj"))) probeRoot = probeRoot.Parent;
    var fixturePath = Path.GetFullPath(Path.Combine(probeRoot!.FullName, "ui-icon-accessibility.xps"));
    var outputPath = Path.Combine(Path.GetTempPath(), "xpscript-ui-icon-" + Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(outputPath);
    try
    {
        var iconFixtureSource = await AstCompiler.GenerateSourceAsync(fixturePath, outputPath, RuntimeInformation.RuntimeIdentifier);
        await RunRoslynCompiler.CompileAsync(iconFixtureSource, outputPath, true);
        var iconLoadContext = new System.Runtime.Loader.AssemblyLoadContext("ui-icon-probe", isCollectible: true);
        var assembly = iconLoadContext.LoadFromAssemblyPath(Path.Combine(outputPath, "Generated.dll"));
        var iconProgram = assembly.GetType("Program") ?? throw new InvalidOperationException("UIIcon fixture Program type missing.");
        iconProgram.GetMethod("Main")!.Invoke(null, null);
        var icon = iconProgram.GetField("CurrentIcon", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)?.GetValue(null)
            ?? throw new InvalidOperationException("UIIcon component was not populated.");
        var form = iconProgram.GetField("CurrentForm", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)?.GetValue(null)
            ?? throw new InvalidOperationException("UIIcon form was not populated.");
        var html = form.GetType().GetMethod("RenderWebForm", BindingFlags.Instance | BindingFlags.NonPublic, null, Type.EmptyTypes, null)!.Invoke(form, null)?.ToString() ?? string.Empty;
        var repoRoot = probeRoot.Parent!.Parent!;
        var desktopHost = File.ReadAllText(Path.Combine(repoRoot.FullName, "src", "XPScript.UI.Desktop", "DesktopFormHost.cs"));
        var desktopLifecycle = File.ReadAllText(Path.Combine(repoRoot.FullName, "src", "XPScript.UI.Desktop", "DesktopFormLifecycleHost.cs"));
        var androidHost = File.ReadAllText(Path.Combine(repoRoot.FullName, "src", "XPScript.Compiler", "AndroidUIHostSource.cs"));
        if (icon.GetType().GetProperty("Focusable")?.GetValue(icon) is not true || icon.GetType().GetProperty("IsTabStop")?.GetValue(icon) is not true ||
            !html.Contains("id=\"xps_field_statusIcon\"", StringComparison.Ordinal) || !html.Contains("role=\"img\" aria-label=\"Favorite\"", StringComparison.Ordinal) || !html.Contains("data-xps-icon=\"star\"", StringComparison.Ordinal) ||
            !desktopHost.Contains("\"Icon\" => CreateIcon(field)", StringComparison.Ordinal) || !desktopLifecycle.Contains("if (type.Equals(\"Icon\", StringComparison.OrdinalIgnoreCase))", StringComparison.Ordinal) ||
            !androidHost.Contains("\"Icon\" => CreateIcon(field)", StringComparison.Ordinal) || !androidHost.Contains("if (displayOnly) { editor.Focusable = false; editor.IsTabStop = false; }", StringComparison.Ordinal))
            throw new InvalidOperationException("UIIcon accessible image semantics or glyph transport changed.");
        Console.WriteLine("AST_UI_ICON_ACCESSIBILITY_SEMANTICS_OK");
        iconLoadContext.Unload();
    }
    finally
    {
        foreach (var file in Directory.EnumerateFiles(outputPath, "*", SearchOption.AllDirectories))
        {
            try { File.SetAttributes(file, FileAttributes.Normal); File.Delete(file); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
        try { Directory.Delete(outputPath, true); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
    return;
}
if (args.Contains("--browser-wasm-carousel-event-only") || args.Contains("--browser-wasm-button-result-only"))
{
    var moduleBuilder = typeof(XPScript.Web.Compiler.XpsBrowserWasmCompiler).GetMethod("BrowserModuleSource", BindingFlags.NonPublic | BindingFlags.Static)
        ?? throw new InvalidOperationException("Browser-WASM module source builder was not found.");
    var browserModule = (string)moduleBuilder.Invoke(null, null)!;
    var nodePath = new[] { "node", "node.exe" }.FirstOrDefault(candidate =>
    {
        try { using var check = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(candidate, "--version") { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true }); return check is not null && check.WaitForExit(3000) && check.ExitCode == 0; }
        catch { return false; }
    }) ?? throw new InvalidOperationException("Node.js is required for the Browser-WASM generated-module carousel probe.");
    var probeRoot = new DirectoryInfo(AppContext.BaseDirectory);
    while (probeRoot is not null && !File.Exists(Path.Combine(probeRoot.FullName, "AstCompileProbe.csproj"))) probeRoot = probeRoot.Parent;
    var repoRoot = probeRoot!.Parent!.Parent!;
    var temporaryRoot = Path.Combine(Path.GetTempPath(), "xps-browser-carousel-" + Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(temporaryRoot);
    try
    {
        var modulePath = Path.Combine(temporaryRoot, "module.js");
        await File.WriteAllTextAsync(modulePath, browserModule);
        var start = new System.Diagnostics.ProcessStartInfo(nodePath) { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true };
        start.ArgumentList.Add(Path.Combine(repoRoot.FullName, "tests", "ast-compile-probe", "browser-wasm-autocomplete-search.cjs"));
        start.ArgumentList.Add(modulePath);
        if (args.Contains("--browser-wasm-button-result-only")) start.ArgumentList.Add("--button-result-only");
        using var process = System.Diagnostics.Process.Start(start) ?? throw new InvalidOperationException("Could not start Browser-WASM generated-module runtime probe.");
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        try { await process.WaitForExitAsync(timeout.Token); }
        catch (OperationCanceledException) { try { process.Kill(true); } catch { } throw new InvalidOperationException("Browser-WASM generated-module Node probe timed out: " + await stderr); }
        var output = await stdout + await stderr;
        if (process.ExitCode != 0 || !output.Contains("BROWSER_WASM_CAROUSEL_CHANGE_INDEX_OK", StringComparison.Ordinal) || !output.Contains("BROWSER_WASM_LISTVIEW_POINTER_EVENTS_OK", StringComparison.Ordinal) || !output.Contains("BROWSER_WASM_UI_CONTAINER_APPEARANCE_OK", StringComparison.Ordinal) || !output.Contains("BROWSER_WASM_NESTED_SCROLLVIEW_BOUNDS_OK", StringComparison.Ordinal) || (args.Contains("--browser-wasm-button-result-only") && (!output.Contains("BROWSER_WASM_CUSTOM_BUTTON_RESULT_AND_VALUES_OK", StringComparison.Ordinal) || !output.Contains("BROWSER_WASM_EVENT_BUTTON_DOES_NOT_COMPLETE_OK", StringComparison.Ordinal))))
            throw new InvalidOperationException("Browser-WASM generated-module probe failed: " + output);
        Console.Write(output);
        Console.WriteLine("AST_BROWSER_WASM_CAROUSEL_CHANGE_RUNTIME_OK");
        Console.WriteLine("AST_BROWSER_WASM_LISTVIEW_POINTER_EVENTS_OK");
        Console.WriteLine("AST_BROWSER_WASM_UI_CONTAINER_APPEARANCE_OK");
        Console.WriteLine("AST_BROWSER_WASM_NESTED_SCROLLVIEW_BOUNDS_OK");
        if (args.Contains("--browser-wasm-button-result-only")) Console.WriteLine("AST_BROWSER_WASM_BUTTON_RESULT_RUNTIME_OK");
    }
    finally { try { Directory.Delete(temporaryRoot, true); } catch { } }
    return;
}
if (args.Contains("--browser-wasm-serverside-container-source-only"))
{
    var probeRoot = new DirectoryInfo(AppContext.BaseDirectory);
    while (probeRoot is not null && !File.Exists(Path.Combine(probeRoot.FullName, "AstCompileProbe.csproj"))) probeRoot = probeRoot.Parent;
    var repoRoot = probeRoot?.Parent?.Parent ?? throw new InvalidOperationException("Repository root not found for Browser-WASM ServerSide container regression.");
    var bridge = File.ReadAllText(Path.Combine(repoRoot.FullName, "src", "XPScript.Web.Compiler", "XpsBrowserWasmServerBridgeCompiler.cs"));
    if (!bridge.Contains("const editors=new Map();const componentContainers=new Map();const componentNodes=new Map();", StringComparison.Ordinal) ||
        !bridge.Contains("componentContainers.get(String(field.parentId||''))", StringComparison.Ordinal) ||
        !bridge.Contains("componentContainers.set(String(field.id),editor)", StringComparison.Ordinal))
        throw new InvalidOperationException("Browser-WASM ServerSide rendering must initialize and use its component container map before placing nested UIForm children.");
    Console.WriteLine("AST_BROWSER_WASM_SERVERSIDE_COMPONENT_CONTAINERS_OK");
    return;
}
if (args.Contains("--ui-event-dispatch-only"))
{
    var probeRoot = new DirectoryInfo(AppContext.BaseDirectory);
    while (probeRoot is not null && !File.Exists(Path.Combine(probeRoot.FullName, "AstCompileProbe.csproj"))) probeRoot = probeRoot.Parent;
    var repo = probeRoot!.Parent!.Parent!;
    var fixture = Path.Combine(repo.FullName, "tests", "ast-compile-probe", "ui-event-type-normalization.xps");
    var output = Path.Combine(Path.GetTempPath(), "xps-ui-event-dispatch-" + Guid.NewGuid().ToString("N"));
    var eventGeneratedSource = await AstCompiler.GenerateSourceAsync(fixture, output, RuntimeInformation.RuntimeIdentifier, allowDynamicMembers: false);
    await RunRoslynCompiler.CompileAsync(eventGeneratedSource, output, true);
    var assembly = Assembly.LoadFile(Path.Combine(output, "Generated.dll"));
    var eventProgram = assembly.GetType("Program") ?? throw new InvalidOperationException("UI event dispatch fixture Program type missing.");
    eventProgram.GetMethod("Main")!.Invoke(null, null);
    var form = eventProgram.GetField("CurrentForm", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)?.GetValue(null)
        ?? throw new InvalidOperationException("UI event dispatch fixture did not create its form.");
    var dispatch = form.GetType().GetMethod("DispatchRegisteredEvent", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
        ?? throw new InvalidOperationException("UI event dispatcher was not installed.");
    string Value(string name) => eventProgram.GetField(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)?.GetValue(null)?.ToString() ?? string.Empty;
    _ = dispatch.Invoke(form, ["change:choice", "One"]);
    _ = dispatch.Invoke(form, ["click:button", ""]);
    _ = dispatch.Invoke(form, ["doubleclick:button", ""]);
    _ = dispatch.Invoke(form, ["rightclick:button", "{}"]);
    if (Convert.ToInt32(eventProgram.GetField("FormRightClickCount", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)?.GetValue(null)) != 1 ||
        Convert.ToInt32(eventProgram.GetField("ComponentRightClickCount", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)?.GetValue(null)) != 1 ||
        Value("FormRightClickId") != "button")
        throw new InvalidOperationException("Right-click did not invoke the UIForm and component handlers exactly once with the component ID.");
    _ = dispatch.Invoke(form, ["rightclick:grid", "{}"]);
    if (Convert.ToInt32(eventProgram.GetField("FormRightClickCount", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)?.GetValue(null)) != 2 || Value("FormRightClickId") != "grid")
        throw new InvalidOperationException("UIForm.OnRightClick did not receive a right-click from a non-field UIGrid component.");
    _ = dispatch.Invoke(form, ["rightclick:text", "{}"]);
    if (Convert.ToInt32(eventProgram.GetField("FormRightClickCount", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)?.GetValue(null)) != 3 ||
        Convert.ToInt32(eventProgram.GetField("FieldRightClickCount", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)?.GetValue(null)) != 1 || Value("FormRightClickId") != "text")
        throw new InvalidOperationException("UIForm and field right-click handlers did not both receive the field event exactly once.");
    _ = dispatch.Invoke(form, ["rightclick:__xps_uiform", "{}"]);
    if (Convert.ToInt32(eventProgram.GetField("FormRightClickCount", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)?.GetValue(null)) != 4)
        throw new InvalidOperationException("UIForm.OnRightClick did not receive a right-click on the form's blank/root area.");
    Console.WriteLine("AST_UIFORM_GLOBAL_RIGHTCLICK_RUNTIME_OK");
    _ = dispatch.Invoke(form, ["click:list", "{\"clickedIndex\":0,\"selectedIndexes\":[0]}"]);
    _ = dispatch.Invoke(form, ["keydown:button", "{\"key\":\"k\",\"code\":\"KeyK\",\"altKey\":true,\"ctrlKey\":true,\"shiftKey\":false,\"metaKey\":false}"]);
    _ = dispatch.Invoke(form, ["error:audio", ""]);
    _ = dispatch.Invoke(form, ["change:camera", "C:\\images\\portrait.png"]);
    if (Value("CameraEventType") != "onchange" || Value("CameraEventId") != "camera" || Value("CameraEventValue") != "C:\\images\\portrait.png" ||
        Convert.ToString(form.GetType().GetMethod("GetFieldValue")!.Invoke(form, ["camera"])) != "C:\\images\\portrait.png")
        throw new InvalidOperationException("UICameraPreview.OnChange did not preserve the selected image path and component identity.");
    var carouselResponse = dispatch.Invoke(form, ["change:carousel", "1"])?.ToString() ?? "{}";
    using var carouselState = System.Text.Json.JsonDocument.Parse(carouselResponse);
    var carouselIndex = carouselState.RootElement.GetProperty("fields").EnumerateArray()
        .Single(field => field.GetProperty("name").GetString() == "carousel").GetProperty("carouselIndex").GetInt32();
    if (Value("CarouselEventType") != "onchange" || Value("CarouselEventId") != "carousel" ||
        Convert.ToInt32(eventProgram.GetField("CarouselEventIndex", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)?.GetValue(null)) != 1 || carouselIndex != 1)
        throw new InvalidOperationException("UICarousel.OnChange did not dispatch the selected slide index and component ID or return its updated index.");
    try
    {
        _ = dispatch.Invoke(form, ["change:carousel", "2"]);
        throw new InvalidOperationException("UICarousel accepted an out-of-range slide index.");
    }
    catch (TargetInvocationException ex) when (ex.InnerException?.GetType().Name == "XPScriptRuntimeException") { }
    var fileFixture = Path.Combine(repo.FullName, "tests", "ast-compile-probe", "ui-file-set-files.xps");
    var fileOutput = Path.Combine(Path.GetTempPath(), "xps-ui-file-dispatch-" + Guid.NewGuid().ToString("N"));
    try
    {
        var fileGeneratedSource = await AstCompiler.GenerateSourceAsync(fileFixture, fileOutput, RuntimeInformation.RuntimeIdentifier, allowDynamicMembers: false);
        await RunRoslynCompiler.CompileAsync(fileGeneratedSource, fileOutput, true);
        var fileAssembly = Assembly.LoadFile(Path.Combine(fileOutput, "Generated.dll"));
        var fileProgram = fileAssembly.GetType("Program") ?? throw new InvalidOperationException("UIFile dispatch fixture Program type missing.");
        fileProgram.GetMethod("Main")!.Invoke(null, null);
        var fileForm = fileProgram.GetField("CurrentForm", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)?.GetValue(null)
            ?? throw new InvalidOperationException("UIFile dispatch fixture did not create its form.");
        var fileDispatch = fileForm.GetType().GetMethod("DispatchRegisteredEvent", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
            ?? throw new InvalidOperationException("UIFile dispatcher was not installed.");
        _ = fileDispatch.Invoke(fileForm, ["file:single", "[{\"fileName\":\"event.txt\",\"contentType\":\"text/plain\",\"base64\":\"YWJj\"}]"]);
        var getFileValue = fileForm.GetType().GetMethod("GetFieldValue")!;
        var submittedFile = getFileValue.Invoke(fileForm, ["single"]);
        if (submittedFile is null || submittedFile.GetType().Name != "XPScriptJsonObject" ||
            submittedFile.GetType().GetMethod("Get")!.Invoke(submittedFile, ["fileName"])?.ToString() != "event.txt")
            throw new InvalidOperationException("UIFile file: dispatch did not store the validated canonical object.");
        try
        {
            _ = fileDispatch.Invoke(fileForm, ["file:single", "[{\"fileName\":\"bad.txt\",\"contentType\":\"text/plain\",\"base64\":\"not base64!\"}]"]);
            throw new InvalidOperationException("UIFile file: dispatch accepted invalid Base64.");
        }
        catch (TargetInvocationException ex) when (ex.InnerException?.GetType().Name == "XPScriptRuntimeException") { }
    }
    finally { try { Directory.Delete(fileOutput, true); } catch { } }
    var androidHostPath = Path.Combine(repo.FullName, "src", "XPScript.UI.Android", "AndroidFormHost.cs");
    var androidHostSource = File.ReadAllText(androidHostPath);
    if (!androidHostSource.Contains("value is Array ? JsonSerializer.Serialize(value)", StringComparison.Ordinal))
        throw new InvalidOperationException("Standalone Android UIEventObject must serialize multi-select arrays as JSON values.");
    var arrayValue = new[] { "SCI", "ART" };
    var serializedArray = System.Text.Json.JsonSerializer.Serialize(arrayValue);
    if (serializedArray != "[\"SCI\",\"ART\"]")
        throw new InvalidOperationException("Android multi-select event payload serialization changed: " + serializedArray);
    if (Convert.ToInt32(eventProgram.GetField("NoArgEventCount", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)?.GetValue(null)) != 1)
        throw new InvalidOperationException("Parameterless UI event handler was not invoked exactly once.");
    if (Value("ChoiceEventType") != "onchange" || Value("ButtonEventType") != "onclick" ||
        Value("KeyEventType") != "onkeydown" || Value("KeyEventId") != "button" || Value("KeyEventKey") != "k" ||
        Value("KeyEventCode") != "KeyK" || Value("KeyEventAlt") != "True" || Value("KeyEventCtrl") != "True" ||
        Value("KeyEventShift") != "False" || Value("KeyEventMeta") != "False" || Value("ListEventType") != "onclick" || Value("ListEventId") != "list" || Value("MediaEventType") != "onerror")
        throw new InvalidOperationException("UI component event normalization mismatch: " + string.Join("|", new[] { "ChoiceEventType", "ButtonEventType", "KeyEventType", "KeyEventKey", "KeyEventCode", "ListEventType", "ListEventId", "MediaEventType" }.Select(Value)));
    Console.WriteLine("AST_UI_EVENT_NOARG_HANDLER_OK");
    Console.WriteLine("AST_UI_EVENT_TYPE_NORMALIZATION_OK");
    Console.WriteLine("AST_UI_KEYBOARD_MODIFIER_PAYLOAD_OK");
    Console.WriteLine("AST_UI_CAROUSEL_ONCHANGE_OK");
    Console.WriteLine("AST_UIFILE_DISPATCH_VALIDATION_OK");
    return;
}
if (args.Contains("--ui-listview-catalog-only"))
{
    if (CompilerSymbolCatalog.Find("UIListView.OnChange") is not null)
        throw new InvalidOperationException("Compiler symbol catalog still advertises unsupported UIListView.OnChange.");
    var probeRoot = new DirectoryInfo(AppContext.BaseDirectory);
    while (probeRoot is not null && !File.Exists(Path.Combine(probeRoot.FullName, "AstCompileProbe.csproj"))) probeRoot = probeRoot.Parent;
    var fixture = Path.Combine(probeRoot!.Parent!.Parent!.FullName, "tests", "ast-compile-probe", "ui-list-view-onchange-negative.xps");
    try
    {
        await AstCompiler.GenerateSourceAsync(fixture, Path.Combine(Path.GetTempPath(), "xps-ui-listview-onchange-" + Guid.NewGuid().ToString("N")), RuntimeInformation.RuntimeIdentifier, allowDynamicMembers: false);
        throw new InvalidOperationException("Strict AST accepted unsupported UIListView.OnChange.");
    }
    catch (CompilerException ex) when (ex.DiagnosticCode == CompilerDiagnosticCodes.UnknownMember)
    {
    }
    foreach (var eventName in new[] { "OnClick", "OnDoubleClick", "OnRightClick", "OnFocus", "OnBlur", "OnKeyDown", "OnKeyUp" })
        if (CompilerSymbolCatalog.Find("UIListView." + eventName) is null)
            throw new InvalidOperationException("Compiler symbol catalog dropped supported UIListView." + eventName + ".");
    Console.WriteLine("AST_UI_LISTVIEW_EVENT_CATALOG_OK");
    return;
}
if (args.Contains("--android-listview-source-only"))
{
    var probeRoot = new DirectoryInfo(AppContext.BaseDirectory);
    while (probeRoot is not null && !Directory.Exists(Path.Combine(probeRoot.FullName, "src", "XPScript.Compiler"))) probeRoot = probeRoot.Parent;
    var root = probeRoot?.FullName ?? throw new InvalidOperationException("Repository root not found for Android UIListView contract check.");
    var androidHost = File.ReadAllText(Path.Combine(root, "src", "XPScript.Compiler", "AndroidUIHostSource.cs"));
    var bridge = File.ReadAllText(Path.Combine(root, "src", "XPScript.Compiler", "UIExtensionDesktopRuntimeSource.cs"));
    if (!bridge.Contains("listViewRows = field.Type == \"ListView\" ? field.ListRows.Node : null", StringComparison.Ordinal) ||
        !bridge.Contains("listViewColumns = field.Type == \"ListView\" ? field.ListColumns.Select", StringComparison.Ordinal) ||
        !androidHost.Contains("field.TryGetProperty(\"selectedIndexes\", out var selectedListIndexes)", StringComparison.Ordinal) ||
        !androidHost.Contains("selectedListIndexes.EnumerateArray().Where(index => index.TryGetInt32(out _))", StringComparison.Ordinal) ||
        !androidHost.Contains("selectedIndexes.Where(index => index >= 0 && index < rows.Count).Distinct()", StringComparison.Ordinal) ||
        !androidHost.Contains("foreach (var index in validIndexes) list.SelectedItems?.Add(index)", StringComparison.Ordinal) ||
        !androidHost.Contains("list.SelectedIndex = validIndexes[0]", StringComparison.Ordinal) ||
        !androidHost.Contains("var label = separator >= 0 ? columns[index][(separator + 1)..] : columns[index];", StringComparison.Ordinal) ||
        !androidHost.Contains("header.Children.Add(new TextBlock { Text = label, FontWeight = FontWeight.Bold, Margin = new Thickness(6) });", StringComparison.Ordinal) ||
        !androidHost.Contains("var rowPanel = new Grid { ColumnSpacing = 8 };", StringComparison.Ordinal) ||
        !androidHost.Contains("rowPanel.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));", StringComparison.Ordinal) ||
        !androidHost.Contains("Grid.SetColumn(rowPanel.Children[^1], columnIndex);", StringComparison.Ordinal) ||
        !androidHost.Contains("panel.Children.Add(header);", StringComparison.Ordinal) ||
        !androidHost.Contains("panel.Children.Add(list);", StringComparison.Ordinal) ||
        !androidHost.Contains("list.Tag = rows.ToArray();", StringComparison.Ordinal) ||
        !androidHost.Contains("listView.Tag = updatedRowSnapshot;", StringComparison.Ordinal) ||
        !androidHost.Contains("var currentRows = list.Tag as IReadOnlyList<JsonElement> ?? Array.Empty<JsonElement>();", StringComparison.Ordinal) ||
        !androidHost.Contains("var rowCount = updatedRowSnapshot.Length;", StringComparison.Ordinal) ||
        !androidHost.Contains("listView.ItemsSource = Enumerable.Range(0, rowCount).ToArray();", StringComparison.Ordinal) ||
        !androidHost.Contains("field.TryGetProperty(\"selectedIndexes\", out var patchedIndexes)", StringComparison.Ordinal) ||
        !androidHost.Contains("foreach (var selectedIndex in selectedIndexes.Where(index => index >= 0 && index < rowCount))", StringComparison.Ordinal) ||
        !androidHost.Contains("ancestorEnabled", StringComparison.Ordinal) ||
        !androidHost.Contains("ancestorVisible", StringComparison.Ordinal) ||
        !androidHost.Contains("InputElement.SetIsHoldingEnabled(listBox, true)", StringComparison.Ordinal) ||
        !androidHost.Contains("if (args.HoldingState != HoldingState.Completed) return;", StringComparison.Ordinal) ||
        !androidHost.Contains("if (item.Bounds.Contains(position)) { clickedIndex = listBox.IndexFromContainer(item); break; }", StringComparison.Ordinal) ||
        !androidHost.Contains("DispatchListViewEvent(\"rightclick\", clickedIndex)", StringComparison.Ordinal) ||
        androidHost.Contains("if (clickedIndex < 0 && indexes.Length > 0) clickedIndex = indexes[^1];", StringComparison.Ordinal) ||
        !androidHost.Contains("JsonSerializer.Serialize(new { clickedIndex, selectedIndexes = indexes })", StringComparison.Ordinal) ||
        !androidHost.Contains("int TappedRowIndex(TappedEventArgs args)", StringComparison.Ordinal) ||
        !androidHost.Contains("DispatchListViewEvent(\"doubleclick\", TappedRowIndex(args))", StringComparison.Ordinal) ||
        !androidHost.Contains("if (field.TryGetProperty(\"onClick\", out var listClick)", StringComparison.Ordinal) ||
        !androidHost.Contains("if (field.TryGetProperty(\"onDoubleClick\", out var listDoubleClick)", StringComparison.Ordinal))
        throw new InvalidOperationException("Android UIListView JSON rows, columns, bounded selection restore or selection event transport changed.");
    Console.WriteLine("AST_ANDROID_UI_LISTVIEW_STATE_SOURCE_OK");
    Console.WriteLine("AST_ANDROID_UI_LISTVIEW_NO_ROW_CLICK_PRESERVED_OK");
    return;
}
if (args.Contains("--android-component-events-source-only"))
{
    var probeRoot = new DirectoryInfo(AppContext.BaseDirectory);
    while (probeRoot is not null && !Directory.Exists(Path.Combine(probeRoot.FullName, "src", "XPScript.Compiler"))) probeRoot = probeRoot.Parent;
    var root = probeRoot?.FullName ?? throw new InvalidOperationException("Repository root not found for Android component event contract check.");
    static bool IsSuppressed(bool? hasChangeHandler, bool? changeCallback, bool hasOnChange) =>
        (!hasChangeHandler.HasValue || !hasChangeHandler.Value) && !changeCallback.GetValueOrDefault() && !hasOnChange;
    if (IsSuppressed(false, true, true) || !IsSuppressed(false, false, false) || IsSuppressed(true, false, true))
        throw new InvalidOperationException("Android change-handler suppression truth table failed.");
    Console.WriteLine("AST_ANDROID_CHANGE_HANDLER_SUPPRESSION_TRUTH_TABLE_OK");
    var androidHost = File.ReadAllText(Path.Combine(root, "src", "XPScript.Compiler", "AndroidUIHostSource.cs"));
    foreach (var androidCheckControlAccessibilityContract in new[]
    {
        "\"CheckBox\" => new Avalonia.Controls.CheckBox(),",
        "\"Switch\" => new Avalonia.Controls.ToggleSwitch(),",
        "editor.Focusable = !accessibilityHidden && (!field.TryGetProperty(\"focusable\", out var focusableValue) || focusableValue.ValueKind != JsonValueKind.False);",
        "editor.IsTabStop = !accessibilityHidden && (!field.TryGetProperty(\"isTabStop\", out var tabStopValue) || tabStopValue.ValueKind != JsonValueKind.False);",
        "if (!string.IsNullOrWhiteSpace(label)) AutomationProperties.SetName(editor, label);",
        "if (field.TryGetProperty(\"accessibleName\", out var accessibleNameValue)",
        "if (accessibilityHidden) AutomationProperties.SetAccessibilityView(editor, AccessibilityView.Raw);"
    })
        if (!androidHost.Contains(androidCheckControlAccessibilityContract, StringComparison.Ordinal))
            throw new InvalidOperationException("Generated Android checkbox/switch focus and accessibility contract is missing: " + androidCheckControlAccessibilityContract);
    Console.WriteLine("AST_ANDROID_CHECK_SWITCH_FOCUS_ACCESSIBILITY_OK");
    var sharedRuntime = File.ReadAllText(Path.Combine(root, "src", "XPScript.Compiler", "UIExtensionRuntimeSource.cs"));
    var desktopBridge = File.ReadAllText(Path.Combine(root, "src", "XPScript.Compiler", "UIExtensionDesktopRuntimeSource.cs"));
    var androidRuntimeHost = File.ReadAllText(Path.Combine(root, "src", "XPScript.UI.Android", "AndroidFormHost.cs"));
    var astCompilerSource = File.ReadAllText(Path.Combine(root, "src", "XPScript.Compiler", "AstCompiler.cs"));
    if (!desktopBridge.Contains("Type.GetType(\"XPScript.UI.Android.AndroidDebugMode, XPScript.UI.Android\"", StringComparison.Ordinal) ||
        desktopBridge.Contains("global::XPScript.UI.Android.AndroidDebugMode.Enabled", StringComparison.Ordinal))
        throw new InvalidOperationException("Shared UIForm debug diagnostics must discover Android-only types without making non-Android generated apps depend on the Android assembly.");
    if (!astCompilerSource.Contains("CompileGeneratedWithDependenciesAsync(generated, outputDirectory, CompilerDiagnosticMode.Debug", StringComparison.Ordinal) ||
        !astCompilerSource.Contains("CompileGeneratedWithDependenciesAsync(generated + Environment.NewLine + applicationMarkers, outputDirectory, CompilerDiagnosticMode.Debug", StringComparison.Ordinal))
        throw new InvalidOperationException("AST generated app builds must preserve --debug for runtime diagnostics.");
    foreach (var androidFieldHintContract in new[]
    {
        "if (AndroidDebugMode.Enabled)\n                System.Environment.SetEnvironmentVariable(\"XPSCRIPT_RUNTIME_DEBUG\", \"1\");",
        "var placeholder = field.TryGetProperty(\"placeholder\", out var placeholderValue) && placeholderValue.ValueKind == JsonValueKind.String",
        "\"TextField\" => new TextBox { PlaceholderText = placeholder, CornerRadius = new CornerRadius(fieldCornerRadius) },",
        "\"TextArea\" => new TextBox { PlaceholderText = placeholder, AcceptsReturn = true, MinHeight = 120, CornerRadius = new CornerRadius(fieldCornerRadius) },",
        "ToolTip.SetTip(fieldContainer, tooltipValue.GetString());",
        "textEditor.PlaceholderText = placeholderValue.GetString() ?? string.Empty;",
        "ToolTip.SetTip(hintContainer, string.IsNullOrWhiteSpace(tooltipValue.GetString()) ? null : tooltipValue.GetString());"
    })
        if (!androidHost.Contains(androidFieldHintContract, StringComparison.Ordinal))
            throw new InvalidOperationException("Generated Android UIForm placeholder/tooltip contract is missing: " + androidFieldHintContract);
    Console.WriteLine("AST_ANDROID_FIELD_HINTS_OK");
    if (!androidRuntimeHost.Contains("editor.AddHandler(Avalonia.Input.InputElement.TappedEvent, (_, _) => Trigger(\"click\", name, editor))", StringComparison.Ordinal) ||
        androidRuntimeHost.Contains("editor.AddHandler(Avalonia.Input.InputElement.PointerPressedEvent, (_, _) => Trigger(\"click\", name, editor))", StringComparison.Ordinal))
        throw new InvalidOperationException("Standalone Android UIForm OnClick must dispatch on completed tap, matching the generated Android host.");
    Console.WriteLine("AST_ANDROID_CLICK_COMPLETED_TAP_OK");
    if (sharedRuntime.Contains("CapturePhoto(object? outputPath)", StringComparison.Ordinal))
        throw new InvalidOperationException("Camera capture was added to UIForm before the public field/event contract was completed.");
    foreach (var androidScalarFieldContract in new[]
    {
        "\"CheckBox\" => new Avalonia.Controls.CheckBox()",
        "\"Switch\" => new Avalonia.Controls.ToggleSwitch()",
        "checkBox.IsCheckedChanged += (_, _) => DispatchFieldChange(name, checkBox.IsChecked == true ? \"true\" : \"false\")",
        "toggleSwitch.IsCheckedChanged += (_, _) => DispatchFieldChange(name, toggleSwitch.IsChecked == true ? \"true\" : \"false\")",
        "NumericUpDown numericEditor => numericEditor.Value",
        "var minimum = ReadDecimal(field, \"minimum\", decimal.MinValue);",
        "var maximum = ReadDecimal(field, \"maximum\", decimal.MaxValue);",
        "currentValue.ValueKind == JsonValueKind.Number && currentValue.TryGetDecimal(out var current)",
        "Increment = 1m,",
        "editor.Value = Math.Clamp(current, editor.Minimum, editor.Maximum);",
        "if (editor is NumericUpDown numericEditor)",
        "numericEditor.ValueChanged += (_, _) => DispatchFieldChange(name, numericEditor.Value?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? string.Empty);",
        "var slider = new Slider { Minimum = minimum, Maximum = maximum, TickFrequency = step, IsSnapToTickEnabled = true };",
        "slider.Value = Math.Clamp(current, minimum, maximum);"
    })
        if (!androidHost.Contains(androidScalarFieldContract, StringComparison.Ordinal))
            throw new InvalidOperationException("Generated Android scalar/number field contract is missing: " + androidScalarFieldContract);
    Console.WriteLine("AST_ANDROID_SCALAR_FIELDS_OK");
    foreach (var androidTemporalFieldContract in new[]
    {
        "\"DateField\" => new Avalonia.Controls.CalendarDatePicker()",
        "\"TimeField\" => new Avalonia.Controls.TimePicker",
        "\"DateTimeField\" => new AndroidDateTimeFieldEditor(",
        "\"MonthField\" => new AndroidMonthFieldEditor()",
        "\"WeekField\" => new AndroidWeekFieldEditor()",
        "\"ColorField\" => new AndroidColorFieldEditor()",
        "datePicker.SelectedDateChanged += (_, _) => DispatchFieldChange(name, GetTemporalEditorValue(datePicker) ?? string.Empty);",
        "timePicker.SelectedTimeChanged += (_, _) =>",
        "dateTimeEditor.TimeEditor.SelectedTimeChanged += (_, _) =>",
        "colorField.ValueEditor.TextChanged += (_, _) => DispatchFieldChange(name, colorField.ValueEditor.Text ?? string.Empty);",
        "date.ToString(\"yyyy-MM-dd\", System.Globalization.CultureInfo.InvariantCulture) + \"T\" +",
        "weekYear",
        "return year.ToString(\"0000\", System.Globalization.CultureInfo.InvariantCulture) + \"-W\" +",
        "if (editor is AndroidColorFieldEditor colorEditor)"
    })
        if (!androidHost.Contains(androidTemporalFieldContract, StringComparison.Ordinal))
            throw new InvalidOperationException("Generated Android temporal/color field contract is missing: " + androidTemporalFieldContract);
    Console.WriteLine("AST_ANDROID_TEMPORAL_FIELDS_OK");
    var gridRegistrationStart = androidHost.IndexOf("foreach (var gridDefinition in grids.EnumerateArray())", StringComparison.Ordinal);
    var gridAttachmentStart = gridRegistrationStart < 0 ? -1 : androidHost.IndexOf("foreach (var gridDefinition in grids.EnumerateArray())", gridRegistrationStart + 1, StringComparison.Ordinal);
    var gridFieldStart = gridAttachmentStart < 0 ? -1 : androidHost.IndexOf("foreach (var field in fields)", gridAttachmentStart, StringComparison.Ordinal);
    var gridColumnCountDeclaration = gridRegistrationStart < 0 ? -1 : androidHost.IndexOf("var gridColumns = Math.Max(1, columns);", gridRegistrationStart, StringComparison.Ordinal);
    var gridColumnCountUse = gridRegistrationStart < 0 ? -1 : androidHost.IndexOf("gridColumnCounts[gridId] = gridColumns;", gridRegistrationStart, StringComparison.Ordinal);
    var nestedGridPositionStart = gridAttachmentStart < 0 ? -1 : androidHost.IndexOf("var parentColumns = gridColumnCounts.GetValueOrDefault(gridParentId, 1);", gridAttachmentStart, StringComparison.Ordinal);
    var nestedGridAttach = gridAttachmentStart < 0 ? -1 : androidHost.IndexOf("parentComponentGrid.Children.Add(grid);", gridAttachmentStart, StringComparison.Ordinal);
    var panelGridAttach = gridAttachmentStart < 0 ? -1 : androidHost.IndexOf("parentComponentPanel.Children.Add(grid);", gridAttachmentStart, StringComparison.Ordinal);
    var parentGridBranch = gridAttachmentStart < 0 ? -1 : androidHost.IndexOf("else if (gridParentId.Length > 0 && componentGrids.TryGetValue(gridParentId, out var parentComponentGrid))", gridAttachmentStart, StringComparison.Ordinal);
    if (gridRegistrationStart < 0 || gridAttachmentStart <= gridRegistrationStart || gridFieldStart <= gridAttachmentStart ||
        gridColumnCountDeclaration < gridRegistrationStart || gridColumnCountUse <= gridColumnCountDeclaration ||
        nestedGridPositionStart <= gridAttachmentStart || nestedGridAttach <= nestedGridPositionStart || panelGridAttach <= gridAttachmentStart || parentGridBranch <= panelGridAttach ||
        !androidHost.Contains("var grid = gridId.Length > 0 && componentGrids.TryGetValue(gridId, out var registeredGrid) ? registeredGrid : null;", StringComparison.Ordinal) ||
        !androidHost.Contains("if (gridParentId.Length > 0 && componentGrids.TryGetValue(gridParentId, out var parentComponentGrid))", StringComparison.Ordinal) ||
        !androidHost.Contains("while (parentComponentGrid.RowDefinitions.Count < row + rowSpan) parentComponentGrid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));", StringComparison.Ordinal) ||
        !androidHost.Contains("Grid.SetRow(grid, row);", StringComparison.Ordinal) ||
        !androidHost.Contains("Grid.SetColumn(grid, column);", StringComparison.Ordinal) ||
        !androidHost.Contains("Grid.SetColumnSpan(grid, columnSpan);", StringComparison.Ordinal) ||
        !androidHost.Contains("Grid.SetRowSpan(grid, rowSpan);", StringComparison.Ordinal) ||
        !androidHost.Contains("Grid.SetRow(grid, gridRows);", StringComparison.Ordinal) ||
        !androidHost.Contains("Grid.SetColumn(grid, gridColumn);", StringComparison.Ordinal) ||
        !androidHost.Contains("Grid.SetColumnSpan(grid, gridColumnSpan);", StringComparison.Ordinal) ||
        !androidHost.Contains("Grid.SetRowSpan(grid, gridRowSpan);", StringComparison.Ordinal))
        throw new InvalidOperationException("Android nested-grid attachment must occur after all component grids have been registered.");
    Console.WriteLine("AST_ANDROID_NESTED_GRID_ORDER_INDEPENDENT_OK");
    foreach (var androidSpecialFieldContract in new[]
    {
        "\"PasswordField\" => new TextBox { PlaceholderText = placeholder, PasswordChar = '•', CornerRadius = new CornerRadius(fieldCornerRadius) },",
        "\"EmailField\" => CreateSpecialTextField(placeholder, fieldCornerRadius, Avalonia.Input.TextInput.TextInputContentType.Email),",
        "\"UrlField\" => CreateSpecialTextField(placeholder, fieldCornerRadius, Avalonia.Input.TextInput.TextInputContentType.Url),",
        "\"TelField\" => CreateSpecialTextField(placeholder, fieldCornerRadius, Avalonia.Input.TextInput.TextInputContentType.Digits),",
        "Avalonia.Input.TextInput.TextInputOptions.SetContentType(editor, contentType);",
        ".Where(x => !x.GetProperty(\"type\").GetString()!.Equals(\"HiddenField\", StringComparison.OrdinalIgnoreCase))",
        ".Where(x => x.GetProperty(\"type\").GetString()!.Equals(\"HiddenField\", StringComparison.OrdinalIgnoreCase))",
        "foreach (var hidden in hiddenValues) submitted[hidden.Key] = hidden.Value;"
    })
        if (!androidHost.Contains(androidSpecialFieldContract, StringComparison.Ordinal))
            throw new InvalidOperationException("Generated Android special field contract is missing: " + androidSpecialFieldContract);
    Console.WriteLine("AST_ANDROID_SPECIAL_FIELDS_OK");
    foreach (var androidWebViewPolicyContract in new[]
    {
        "if (Uri.TryCreate(source, UriKind.Absolute, out var absolute))",
        "absolute.Scheme is \"http\" or \"https\"",
        "absolute.IsFile && absolute.AbsolutePath.StartsWith(\"/android_asset/\", StringComparison.OrdinalIgnoreCase)",
        "absolute.Scheme.Equals(\"about\", StringComparison.OrdinalIgnoreCase) && absolute.AbsoluteUri.Equals(\"about:blank\", StringComparison.OrdinalIgnoreCase)",
        "if (Path.IsPathRooted(source) || source.Contains(\"..\", StringComparison.Ordinal))",
        "if (!source.StartsWith(\"assets/\", StringComparison.OrdinalIgnoreCase) && !source.StartsWith(\"assets\\\\\", StringComparison.OrdinalIgnoreCase))",
        "return new Uri(ResolveAndroidImagePath(source));",
        "UIForm WebView source must use HTTP, HTTPS, an app-local file, or about:blank."
    })
        if (!androidHost.Contains(androidWebViewPolicyContract, StringComparison.Ordinal))
            throw new InvalidOperationException("Generated Android WebView source policy is missing: " + androidWebViewPolicyContract);
    foreach (var androidWebViewLifecycleContract in new[]
    {
        "RemoveWebViews(instanceId);",
        "private static void RemoveWebViews(string instanceId)",
        "if (instanceId.Length == 0) return;",
        "var prefix = instanceId + \"\\u001f\";",
        "pair.Key.StartsWith(prefix, StringComparison.Ordinal)",
        "WebViews.TryRemove(pair.Key, out _);"
    })
        if (!androidHost.Contains(androidWebViewLifecycleContract, StringComparison.Ordinal))
            throw new InvalidOperationException("Generated Android WebView lifecycle cleanup is missing: " + androidWebViewLifecycleContract);
    Console.WriteLine("AST_ANDROID_WEBVIEW_SOURCE_POLICY_OK");
    foreach (var androidFieldAccessibilityContract in new[]
    {
        "if (!string.IsNullOrWhiteSpace(label)) AutomationProperties.SetName(editor, label);",
        "if (editors.TryGetValue(name, out var labeledEditor)) AutomationProperties.SetName(labeledEditor, labelBlock.Text);"
    })
        if (!androidHost.Contains(androidFieldAccessibilityContract, StringComparison.Ordinal))
            throw new InvalidOperationException("Generated Android field accessibility label contract is missing: " + androidFieldAccessibilityContract);
    Console.WriteLine("AST_ANDROID_FIELD_ACCESSIBLE_LABELS_OK");
    foreach (var androidFieldFocusAccessibilityContract in new[]
    {
        "editor.Focusable = !accessibilityHidden && (!field.TryGetProperty(\"focusable\", out var focusableValue) || focusableValue.ValueKind != JsonValueKind.False);",
        "editor.IsTabStop = !accessibilityHidden && (!field.TryGetProperty(\"isTabStop\", out var tabStopValue) || tabStopValue.ValueKind != JsonValueKind.False);",
        "if (accessibilityHidden) AutomationProperties.SetAccessibilityView(editor, AccessibilityView.Raw);",
        "AutomationProperties.SetAccessKey(editor, accessKeyValue.GetString() ?? string.Empty);",
        "AutomationProperties.SetAcceleratorKey(editor, hotKeyValue.GetString() ?? string.Empty);",
        "if (field.TryGetProperty(\"tabIndex\", out var tabIndexValue) && tabIndexValue.TryGetInt32(out var tabIndex)) editor.TabIndex = tabIndex;",
        "AutomationProperties.SetName(editor, accessibleNameValue.GetString()!);",
        "field.TryGetProperty(\"accessibleDescription\", out var accessibleDescriptionValue) ? accessibleDescriptionValue.GetString() : string.Empty,",
        "field.TryGetProperty(\"accessibleHelpText\", out var accessibleHelpTextValue) ? accessibleHelpTextValue.GetString() : string.Empty",
        "AutomationProperties.SetHelpText(editor, accessibleHelp);",
        "AutomationProperties.SetIsRequiredForForm(editor, field.TryGetProperty(\"required\", out var requiredValue) && requiredValue.ValueKind == JsonValueKind.True);",
        "AutomationProperties.SetLiveSetting(editor, ParseLiveSetting(accessibleLiveValue.GetString()));",
        "private static AutomationLiveSetting ParseLiveSetting(string? value)",
        "\"assertive\" => AutomationLiveSetting.Assertive,",
        "if (field.TryGetProperty(\"accessibilityHidden\", out var accessibilityHiddenValue))"
    })
        if (!androidHost.Contains(androidFieldFocusAccessibilityContract, StringComparison.Ordinal))
            throw new InvalidOperationException("Generated Android field focus/accessibility contract is missing: " + androidFieldFocusAccessibilityContract);
    Console.WriteLine("AST_ANDROID_FIELD_FOCUS_ACCESSIBILITY_OK");
    foreach (var androidDecimalFieldContract in new[]
    {
        "var minimum = ReadDecimal(field, \"minimum\", decimal.MinValue);",
        "var maximum = ReadDecimal(field, \"maximum\", decimal.MaxValue);",
        "Minimum = minimum,",
        "Maximum = maximum,",
        "Increment = 1m,",
        "currentValue.TryGetDecimal(out var current)",
        "private static decimal ReadDecimal(JsonElement element, string propertyName, decimal fallback)"
    })
        if (!androidHost.Contains(androidDecimalFieldContract, StringComparison.Ordinal))
            throw new InvalidOperationException("Generated Android decimal field contract is missing: " + androidDecimalFieldContract);
    Console.WriteLine("AST_ANDROID_DECIMAL_FIELD_BOUNDS_OK");
    foreach (var androidListViewEmptyContract in new[]
    {
        "Text = \"No items.\"",
        "Tag = \"xps-listview-empty\"",
        "IsVisible = listViewRows.Length == 0",
        "if (editor is ListBox && field.TryGetProperty(\"listViewRows\", out var updatedRows) && updatedRows.ValueKind == JsonValueKind.Array",
        "if (emptyState is not null) emptyState.IsVisible = updatedRows.GetArrayLength() == 0;"
    })
        if (!androidHost.Contains(androidListViewEmptyContract, StringComparison.Ordinal))
            throw new InvalidOperationException("Generated Android UIListView empty-state contract is missing: " + androidListViewEmptyContract);
    Console.WriteLine("AST_ANDROID_LISTVIEW_EMPTY_STATE_OK");
    foreach (var androidProgressAccessibilityContract in new[]
    {
        "if (editor is Avalonia.Controls.ProgressBar && !string.IsNullOrWhiteSpace(label))",
        "AutomationProperties.SetName(editor, label);",
        "else if (progressControls.TryGetValue(name, out var labeledProgress)) AutomationProperties.SetName(labeledProgress, labelBlock.Text);"
    })
        if (!androidHost.Contains(androidProgressAccessibilityContract, StringComparison.Ordinal))
            throw new InvalidOperationException("Generated Android progress accessibility label contract is missing: " + androidProgressAccessibilityContract);
    Console.WriteLine("AST_ANDROID_PROGRESS_ACCESSIBLE_LABELS_OK");
    foreach (var androidProgressUpdateContract in new[]
    {
        "if (type == \"ProgressBar\")",
        "if (field.TryGetProperty(\"progressValue\", out var progressValue) && progressValue.TryGetDouble(out var progress))",
        "if (field.TryGetProperty(\"progressIndeterminate\", out var indeterminate))",
        "else if (type == \"ActivityIndicator\" && field.TryGetProperty(\"activityRunning\", out var running))",
        "progressControl.IsVisible = running.ValueKind != JsonValueKind.False;"
    })
        if (!androidHost.Contains(androidProgressUpdateContract, StringComparison.Ordinal))
            throw new InvalidOperationException("Generated Android progress callback update contract is missing: " + androidProgressUpdateContract);
    Console.WriteLine("AST_ANDROID_PROGRESS_CALLBACK_STATE_OK");
    foreach (var androidValidationAccessibilityContract in new[]
    {
        "AutomationProperties.SetLiveSetting(validationBlock, AutomationLiveSetting.Polite);",
        "AutomationProperties.SetName(validationBlock, validationError.Length == 0 ? string.Empty : \"Validation error: \" + validationError);",
        "AutomationProperties.SetHelpText(validationEditor, validationError);"
    })
        if (!androidHost.Contains(androidValidationAccessibilityContract, StringComparison.Ordinal))
            throw new InvalidOperationException("Generated Android validation accessibility contract is missing: " + androidValidationAccessibilityContract);
    Console.WriteLine("AST_ANDROID_VALIDATION_ACCESSIBILITY_OK");
    foreach (var androidFocusFirstErrorContract in new[]
    {
        "var focusFirstError = !request.TryGetProperty(\"focusFirstError\", out var focusFirstErrorValue) || focusFirstErrorValue.ValueKind != JsonValueKind.False;",
        "if (hasValidationErrors && focusFirstError)",
        "if (fieldName.Length == 0 || !validationErrors.TryGetValue(fieldName, out var errorBlock) || !errorBlock.IsVisible) continue;",
        "invalidEditor.Focus();"
    })
        if (!androidHost.Contains(androidFocusFirstErrorContract, StringComparison.Ordinal))
            throw new InvalidOperationException("Generated Android first-validation-error focus contract is missing: " + androidFocusFirstErrorContract);
    Console.WriteLine("AST_ANDROID_FOCUS_FIRST_VALIDATION_ERROR_OK");
    foreach (var desktopAccessibilityRequestContract in new[]
    {
        "public static void FocusField(string instanceId, string fieldName)",
        "public static string TryGetFocusedField(string instanceId, string fallback)",
        "public static void Announce(string instanceId, string message, string priority)",
        "initialFocus = form.InitialFocus,",
        "validationSummary = form.ValidationSummary,",
        "focusFirstError = form.FocusFirstError,",
        "announceValidationErrors = form.AnnounceValidationErrors,",
        "accessibilityHidden = field.AccessibilityHidden,",
        "focusable = field.Focusable,",
        "isTabStop = field.IsTabStop,",
        "tabIndex = field.TabIndex,",
        "accessKey = field.AccessKey,",
        "hotKey = field.HotKey,",
        "accessibleName = field.AccessibleName,",
        "accessibleDescription = field.AccessibleDescription,",
        "accessibleHelpText = field.AccessibleHelpText,",
        "accessibleLive = field.AccessibleLive,",
        "required = field.Required,"
    })
        if (!UIExtensionDesktopRuntimeSource.Code.Contains(desktopAccessibilityRequestContract, StringComparison.Ordinal))
            throw new InvalidOperationException("Desktop UIForm request accessibility contract is missing: " + desktopAccessibilityRequestContract);
    Console.WriteLine("AST_UIFORM_ACCESSIBILITY_REQUEST_OPTIONS_OK");
    foreach (var temporalRangeRequestContract in new[]
    {
        "dateMinimum = field.DateMinimum?.ToString(\"yyyy-MM-dd\", System.Globalization.CultureInfo.InvariantCulture),",
        "dateMaximum = field.DateMaximum?.ToString(\"yyyy-MM-dd\", System.Globalization.CultureInfo.InvariantCulture),",
        "timeMinimum = field.TimeMinimum?.ToString(\"HH:mm:ss\", System.Globalization.CultureInfo.InvariantCulture),",
        "timeMaximum = field.TimeMaximum?.ToString(\"HH:mm:ss\", System.Globalization.CultureInfo.InvariantCulture),",
        "dateTimeMinimum = field.DateTimeMinimum?.ToString(\"yyyy-MM-dd'T'HH:mm:ss\", System.Globalization.CultureInfo.InvariantCulture),",
        "dateTimeMaximum = field.DateTimeMaximum?.ToString(\"yyyy-MM-dd'T'HH:mm:ss\", System.Globalization.CultureInfo.InvariantCulture),",
        "monthMinimum = field.MonthMinimum?.ToString(\"yyyy-MM\", System.Globalization.CultureInfo.InvariantCulture),",
        "monthMaximum = field.MonthMaximum?.ToString(\"yyyy-MM\", System.Globalization.CultureInfo.InvariantCulture),"
    })
        if (!UIExtensionDesktopRuntimeSource.Code.Contains(temporalRangeRequestContract, StringComparison.Ordinal))
            throw new InvalidOperationException("Desktop UIForm request temporal range contract is missing: " + temporalRangeRequestContract);
    Console.WriteLine("AST_UIFORM_TEMPORAL_RANGE_REQUEST_OK");
    foreach (var actionAccessibilityContract in new[]
    {
        "focusable = field.Focusable,",
        "isTabStop = field.IsTabStop,",
        "accessibilityHidden = field.AccessibilityHidden,",
        "accessKey = field.AccessKey,",
        "hotKey = field.HotKey,",
        "accessibleName = field.AccessibleName,",
        "accessibleDescription = field.AccessibleDescription,",
        "accessibleHelpText = field.AccessibleHelpText,",
        "accessibleLive = field.AccessibleLive,",
        "required = field.Required,"
    })
        if (!File.ReadAllText(Path.Combine(root, "src", "XPScript.Compiler", "UIFormEventDispatcherPostProcessor.cs")).Contains(actionAccessibilityContract, StringComparison.Ordinal))
            throw new InvalidOperationException("UIForm action accessibility state is missing: " + actionAccessibilityContract);
    Console.WriteLine("AST_UIFORM_ACTION_ACCESSIBILITY_STATE_OK");
    foreach (var mauiReactiveAccessibilityContract in new[]
    {
        "if (field.TryGetProperty(\"placeholder\", out var placeholder) && placeholder.ValueKind == JsonValueKind.String)",
        "if (editor is Entry placeholderEntry) placeholderEntry.Placeholder = placeholderText;",
        "else if (editor is Editor placeholderEditor) placeholderEditor.Placeholder = placeholderText;",
        "if (editor is SearchChoiceView searchChoice) searchChoice.SetPlaceholder(placeholderText);",
        "if (field.TryGetProperty(\"tooltip\", out var tooltip) && tooltip.ValueKind == JsonValueKind.String)",
        "ToolTipProperties.SetText(editor, tooltip.GetString());",
        "if (field.TryGetProperty(\"accessibleHelpText\", out var accessibleHelpText) && accessibleHelpText.ValueKind == JsonValueKind.String) AutomationProperties.SetHelpText(editor, accessibleHelpText.GetString());",
        "if (button.TryGetProperty(\"accessibleName\", out var accessibleName) && accessibleName.ValueKind == JsonValueKind.String) AutomationProperties.SetName(view, accessibleName.GetString());",
        "if (button.TryGetProperty(\"accessibleDescription\", out var accessibleDescription) && accessibleDescription.ValueKind == JsonValueKind.String) SemanticProperties.SetHint(view, accessibleDescription.GetString());",
        "if (button.TryGetProperty(\"accessibleHelpText\", out var accessibleHelpText) && accessibleHelpText.ValueKind == JsonValueKind.String) AutomationProperties.SetHelpText(view, accessibleHelpText.GetString());",
        "ApplyButtonFocusProperties(view, focusProperties);"
    })
        if (!File.ReadAllText(Path.Combine(root, "src", "XPScript.Compiler", "MauiWindowsProgramSource.cs")).Contains(mauiReactiveAccessibilityContract, StringComparison.Ordinal))
            throw new InvalidOperationException("MAUI reactive accessibility property update is missing: " + mauiReactiveAccessibilityContract);
    Console.WriteLine("AST_MAUI_REACTIVE_ACCESSIBILITY_PROPERTY_UPDATE_OK");
    foreach (var actionTemporalRangeContract in new[]
    {
        "dateMinimum = field.DateMinimum?.ToString(\"yyyy-MM-dd\", System.Globalization.CultureInfo.InvariantCulture),",
        "dateMaximum = field.DateMaximum?.ToString(\"yyyy-MM-dd\", System.Globalization.CultureInfo.InvariantCulture),",
        "timeMinimum = field.TimeMinimum?.ToString(\"HH:mm:ss\", System.Globalization.CultureInfo.InvariantCulture),",
        "timeMaximum = field.TimeMaximum?.ToString(\"HH:mm:ss\", System.Globalization.CultureInfo.InvariantCulture),",
        "dateTimeMinimum = field.DateTimeMinimum?.ToString(\"yyyy-MM-dd'T'HH:mm:ss\", System.Globalization.CultureInfo.InvariantCulture),",
        "dateTimeMaximum = field.DateTimeMaximum?.ToString(\"yyyy-MM-dd'T'HH:mm:ss\", System.Globalization.CultureInfo.InvariantCulture),",
        "monthMinimum = field.MonthMinimum?.ToString(\"yyyy-MM\", System.Globalization.CultureInfo.InvariantCulture),",
        "monthMaximum = field.MonthMaximum?.ToString(\"yyyy-MM\", System.Globalization.CultureInfo.InvariantCulture),"
    })
        if (!File.ReadAllText(Path.Combine(root, "src", "XPScript.Compiler", "UIFormEventDispatcherPostProcessor.cs")).Contains(actionTemporalRangeContract, StringComparison.Ordinal))
            throw new InvalidOperationException("UIForm action temporal range state is missing: " + actionTemporalRangeContract);
    Console.WriteLine("AST_UIFORM_ACTION_TEMPORAL_RANGE_STATE_OK");
    foreach (var temporalSubmitValidationContract in new[]
    {
        "catch (XPScriptRuntimeException) { return SerializeActionState(false); }",
        "return SerializeActionState(IsDataValid);",
        "validationError = string.IsNullOrEmpty(field.ValidationError) ? GetValidationError(field.Name) : field.ValidationError"
    })
        if (!File.ReadAllText(Path.Combine(root, "src", "XPScript.Compiler", "UIFormEventDispatcherPostProcessor.cs")).Contains(temporalSubmitValidationContract, StringComparison.Ordinal))
            throw new InvalidOperationException("UIForm shared submit validation contract is missing: " + temporalSubmitValidationContract);
    Console.WriteLine("AST_UIFORM_SHARED_SUBMIT_VALIDATION_OK");
    foreach (var androidReactiveAccessibilityContract in new[]
    {
        "if (field.TryGetProperty(\"accessibilityHidden\", out var accessibilityHiddenValue))",
        "if (field.TryGetProperty(\"tabIndex\", out var updatedTabIndex) && updatedTabIndex.TryGetInt32(out var tabIndex)) editor.TabIndex = tabIndex;",
        "AutomationProperties.SetName(editor, updatedAccessibleName.GetString() ?? string.Empty);",
        "field.TryGetProperty(\"accessibleDescription\", out var updatedAccessibleDescription) || field.TryGetProperty(\"accessibleHelpText\", out _)",
        "AutomationProperties.SetIsRequiredForForm(editor, updatedRequired.ValueKind == JsonValueKind.True);",
        "AutomationProperties.SetLiveSetting(editor, ParseLiveSetting(updatedAccessibleLive.GetString()));"
    })
        if (!androidHost.Contains(androidReactiveAccessibilityContract, StringComparison.Ordinal))
            throw new InvalidOperationException("Generated Android reactive accessibility contract is missing: " + androidReactiveAccessibilityContract);
    Console.WriteLine("AST_ANDROID_REACTIVE_ACCESSIBILITY_OK");
    foreach (var androidUnsupportedComponentContract in new[]
    {
        "\"Map\" => CreateUnsupportedComponent(\"Map is not available in the Android UIForm host.\")",
        "\"DocumentViewer\" => CreateUnsupportedComponent(\"Document viewing is not available in the Android UIForm host.\")",
        "private static Control CreateUnsupportedComponent(string message)",
        "AutomationProperties.SetHelpText(text, \"Unsupported UIForm component\");"
    })
        if (!androidHost.Contains(androidUnsupportedComponentContract, StringComparison.Ordinal))
            throw new InvalidOperationException("Generated Android unsupported component fallback is missing: " + androidUnsupportedComponentContract);
    Console.WriteLine("AST_ANDROID_UNSUPPORTED_COMPONENTS_EXPLICIT_OK");
    foreach (var componentTypeContract in new[]
    {
        "var field = AddField(name, label, \"Map\");",
        "var field = AddField(name, label, \"DocumentViewer\");"
    })
        if (!File.ReadAllText(Path.Combine(root, "src", "XPScript.Compiler", "UIExtensionRuntimeSource.cs")).Contains(componentTypeContract, StringComparison.Ordinal))
            throw new InvalidOperationException("UIForm component type mapping is missing: " + componentTypeContract);
    foreach (var desktopCapabilityContract in new[]
    {
        "\"Map\" => CreateCapabilityMessage(\"Map is not available in the desktop UIForm host.\"),",
        "\"DocumentViewer\" or \"WebView\" => DesktopWebViewHost.Create(instanceId, field.Name, field.WebViewSource, field.WebViewHtml, field.WebViewUserAgent, field.WebViewBackground),",
        "AutomationProperties.SetHelpText(text, \"UIForm component capability unavailable\");"
    })
        if (!File.ReadAllText(Path.Combine(root, "src", "XPScript.UI.Desktop", "DesktopFormHost.cs")).Contains(desktopCapabilityContract, StringComparison.Ordinal))
            throw new InvalidOperationException("Desktop UIForm capability fallback is missing: " + desktopCapabilityContract);
    foreach (var webCapabilityContract in new[]
    {
        "case \"Map\":",
        "Map is not available in the server-web UIForm host.",
        "case \"DocumentViewer\":",
        "Document viewing is not available in the server-web UIForm host.",
        "role=\\\"status\\\""
    })
        if (!File.ReadAllText(Path.Combine(root, "src", "XPScript.Compiler", "UIExtensionRuntimeSource.cs")).Contains(webCapabilityContract, StringComparison.Ordinal))
            throw new InvalidOperationException("Server-web UIForm capability fallback is missing: " + webCapabilityContract);
    Console.WriteLine("AST_UIFORM_MAP_DOCUMENT_CAPABILITY_FALLBACKS_OK");
    foreach (var androidImageFailureContract in new[]
    {
        "var failureText = string.IsNullOrWhiteSpace(altText) ? \"Image unavailable.\" : altText + \" (image unavailable)\";",
        "AutomationProperties.SetName(container, failureText);",
        "Text = failureText, TextWrapping = TextWrapping.Wrap",
        "container.MinHeight = 96;",
        "private static async Task LoadAndroidImageAsync(",
        "CancellationTokenSource? activeLoad = null;",
        "async Task LoadAsync(CancellationTokenSource cancellation)",
        "container.AttachedToVisualTree += (_, _) => StartLoad();",
        "if (image.Source is IDisposable disposableImage)",
        "image.Source = null;",
        "disposableImage.Dispose();",
        "var cancellation = Interlocked.Exchange(ref activeLoad, null);",
        "cancellation?.Cancel();",
        "finally",
        "Interlocked.CompareExchange(ref activeLoad, null, cancellation);",
        "cancellation.Dispose();",
        "ReadAndroidImageBytesAsync(source, certificateValidation, cancellationToken)",
        "var padding = encoded.EndsWith(\"==\", StringComparison.Ordinal) ? 2 : encoded.EndsWith(\"=\", StringComparison.Ordinal) ? 1 : 0;",
        "encoded.Length / 4L * 3L - padding > MaximumAndroidImageBytes",
        "var bytes = Convert.FromBase64String(encoded);",
        "ReadAndroidImageStreamAsync(remoteStream, cancellationToken)",
        "source.ReadAsync(chunk, cancellationToken)",
        "_ = LoadAndroidImageAsync(container, image, bootImage, \"Strict\", string.Empty);",
        "_ = LoadAndroidImageAsync(container, image, imageSource, \"Strict\", label);",
        "var bytes = await ReadAndroidImageBytesAsync(source, certificateValidation, cancellationToken).ConfigureAwait(false);",
        "await Dispatcher.UIThread.InvokeAsync(() =>",
        "using var response = await http.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);",
        "return await ReadAndroidImageStreamAsync(remoteStream, cancellationToken).ConfigureAwait(false);",
        "if (buffer.Length + count > MaximumAndroidImageBytes)",
        "private static async Task<byte[]> ReadAndroidImageStreamAsync(Stream source, CancellationToken cancellationToken = default)"
    })
        if (!androidHost.Contains(androidImageFailureContract, StringComparison.Ordinal))
            throw new InvalidOperationException("Generated Android image failure fallback is missing: " + androidImageFailureContract);
    Console.WriteLine("AST_ANDROID_IMAGE_FAILURE_FALLBACK_OK");
    foreach (var androidPackagedImagePathContract in new[]
    {
        "if (normalized.StartsWith(assetsPrefix, StringComparison.OrdinalIgnoreCase))",
        "if (!assetCandidate.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))",
        "EnsureAndroidPackagedAssetPath(assetCandidate, root);",
        "private static void EnsureAndroidPackagedAssetPath(string candidate, string root)",
        "var candidates = new[]\n        {\n            Path.GetFullPath(Path.Combine(baseDirectory, normalized)),",
        "UIForm packaged image path must remain inside an application assets directory.",
        "UIForm packaged image assets may not resolve through symbolic links or reparse points.",
        "EnsureAndroidImagePathHasNoReparsePoints(rootedPath);",
        "EnsureAndroidImagePathHasNoReparsePoints(candidate);",
        "private static void EnsureAndroidImagePathHasNoReparsePoints(string candidate)",
        "UIForm image paths may not resolve through symbolic links or reparse points."
    })
        if (!androidHost.Contains(androidPackagedImagePathContract, StringComparison.Ordinal))
            throw new InvalidOperationException("Generated Android packaged image path safety is missing: " + androidPackagedImagePathContract);
    Console.WriteLine("AST_ANDROID_PACKAGED_IMAGE_PATH_SAFETY_OK");
    foreach (var androidCameraLifecycleContract in new[]
    {
        "\"CameraPreview\" => CreateCameraPreview(),",
        "private static Control CreateCameraPreview()",
        "activity?.RequestCameraPermission();",
        "Camera permission is required. Grant permission and reopen the form.",
        "internal sealed class GeneratedAndroidCameraPreviewControl : NativeControlHost",
        "public Task<string> CapturePhotoAsync(string outputPath)",
        "Camera photo output path must remain inside the application sandbox.",
        "if (MainActivity.Current is not ILifecycleOwner lifecycleOwner)",
        "_cameraProvider.BindToLifecycle(lifecycleOwner, CameraSelector.DefaultBackCamera, preview, _imageCapture);",
        "_cameraProvider?.UnbindAll();",
        "_previewView?.Dispose();"
    })
        if (!androidHost.Contains(androidCameraLifecycleContract, StringComparison.Ordinal))
            throw new InvalidOperationException("Generated Android CameraPreview lifecycle contract is missing: " + androidCameraLifecycleContract);
    Console.WriteLine("AST_ANDROID_CAMERA_LIFECYCLE_OK");
    foreach (var standaloneStateContract in new[]
    {
        "void ApplyCallbackState(string? stateJson)",
        "void RefreshDescendantState()",
        "RefreshDescendantState();",
        "ApplyCallbackState(eventCallback(eventType + \":\" + name",
        "CreateListView(JsonElement field, out Action<JsonElement> updateRows)",
        "var listViewRowUpdates = new Dictionary<string, Action<JsonElement>>",
        "currentRows = updatedRows.EnumerateArray().Select(value => value.Clone()).ToArray()",
        "updateRows(listRows)",
        "changed.TryGetProperty(\"listViewRows\", out var listRows)",
        "changed.TryGetProperty(\"selectedIndexes\", out var selectedIndexes)",
        "changed.TryGetProperty(\"options\", out var changedOptions)",
        "changed.TryGetProperty(\"values\", out var values)",
        "state.TryGetProperty(\"grids\", out var changedGrids)",
        "field.TryGetProperty(\"ownEnabled\", out var ownEnabledValue)",
        "field.TryGetProperty(\"ownVisible\", out var ownVisibleValue)",
        "buttonValue.TryGetProperty(\"ownEnabled\", out var ownButtonEnabledValue)",
        "buttonValue.TryGetProperty(\"ownVisible\", out var ownButtonVisibleValue)",
        "AncestorsEnabled(fieldParents.GetValueOrDefault(name, string.Empty))",
        "AncestorsVisible(buttonParents.GetValueOrDefault(name, string.Empty))",
        "ApplyCallbackState(callbackResult)"
    })
        if (!androidRuntimeHost.Contains(standaloneStateContract, StringComparison.Ordinal))
            throw new InvalidOperationException("Standalone Android callback state patch is missing: " + standaloneStateContract);
    foreach (var standaloneListEventContract in new[]
    {
        "if (Handler(\"onFocus\")) listView.GotFocus += (_, _) => Trigger(\"focus\", name, listView)",
        "if (Handler(\"onBlur\")) listView.LostFocus += (_, _) => Trigger(\"blur\", name, listView)",
        "if (Handler(\"onKeyDown\")) listView.AddHandler(InputElement.KeyDownEvent, (_, args) => Trigger(\"keydown\", name, listView, args))",
        "if (Handler(\"onKeyUp\")) listView.AddHandler(InputElement.KeyUpEvent, (_, args) => Trigger(\"keyup\", name, listView, args))",
        "key = string.IsNullOrEmpty(key.KeySymbol) ? key.Key.ToString() : key.KeySymbol",
        "metaKey = key.KeyModifiers.HasFlag(Avalonia.Input.KeyModifiers.Meta)"
    })
        if (!androidRuntimeHost.Contains(standaloneListEventContract, StringComparison.Ordinal))
            throw new InvalidOperationException("Standalone Android UIListView event contract is missing: " + standaloneListEventContract);
    Console.WriteLine("AST_ANDROID_STANDALONE_LISTVIEW_KEY_EVENTS_OK");
    Console.WriteLine("AST_ANDROID_STANDALONE_CALLBACK_STATE_OK");
    var standaloneAndroidHost = androidRuntimeHost;
    if (!sharedRuntime.Contains("clickedIndex:Number(row.dataset.rowIndex),selectedIndexes:indexes", StringComparison.Ordinal))
        throw new InvalidOperationException("Browser UIListView row events must preserve clickedIndex separately from the resulting selectedIndexes.");
    Console.WriteLine("AST_BROWSER_LISTVIEW_CLICKED_ROW_PAYLOAD_OK");
    var listViewStart = androidHost.IndexOf("if (type == \"ListView\")", StringComparison.Ordinal);
    var listViewEnd = listViewStart < 0 ? -1 : androidHost.IndexOf("else\n                        listBox.SelectionChanged", listViewStart, StringComparison.Ordinal);
    var listViewDispatcher = listViewStart >= 0 && listViewEnd > listViewStart ? androidHost[listViewStart..listViewEnd] : string.Empty;
    var dispatcherStart = androidHost.IndexOf("void DispatchComponentEvent(", StringComparison.Ordinal);
    var dispatcherEnd = dispatcherStart < 0 ? -1 : androidHost.IndexOf("void DisposeMediaControls()", dispatcherStart, StringComparison.Ordinal);
    var dispatcher = dispatcherStart >= 0 && dispatcherEnd > dispatcherStart ? androidHost[dispatcherStart..dispatcherEnd] : string.Empty;
    var buttonStart = androidHost.IndexOf("void WireButtonEvent(", StringComparison.Ordinal);
    var buttonEnd = buttonStart < 0 ? -1 : androidHost.IndexOf("actionButton.Click +=", buttonStart, StringComparison.Ordinal);
    var buttonDispatcher = buttonStart >= 0 && buttonEnd > buttonStart ? androidHost[buttonStart..buttonEnd] : string.Empty;
    var editorStart = androidHost.LastIndexOf("if (type != \"ListView\")", androidHost.IndexOf("void WireEditorEvent(", StringComparison.Ordinal), StringComparison.Ordinal);
    var editorEnd = editorStart < 0 ? -1 : androidHost.IndexOf("if (type is \"Video\" or \"Audio\")", editorStart, StringComparison.Ordinal);
    var editorDispatcher = editorStart >= 0 && editorEnd > editorStart ? androidHost[editorStart..editorEnd] : string.Empty;
    var androidEventChecks = new Dictionary<string, bool>
    {
        ["dispatcher_apply"] = dispatcher.Contains("ApplyActionState(actionState, editors, mediaControls, progressControls, validationErrors, fieldContainers, fieldLabels, actionButtons, componentGrids, gridDefinitions, gridParentIds, fieldParentIds, fieldOwnEnabled, fieldOwnVisible, buttonParentIds, buttonOwnEnabled, buttonOwnVisible, tabControl)", StringComparison.Ordinal),
        ["wire_component_click"] = androidHost.Contains("WireComponentEvent(\"onClick\", \"click\"", StringComparison.Ordinal),
        ["wire_component_keyup"] = androidHost.Contains("WireComponentEvent(\"onKeyUp\", \"keyup\"", StringComparison.Ordinal),
         ["carousel uses swipeable generated host"] = androidHost.Contains("internal sealed class GeneratedAndroidCarouselControl : UserControl", StringComparison.Ordinal) && androidHost.Contains("_viewport.AddHandler(InputElement.PointerPressedEvent", StringComparison.Ordinal) && androidHost.Contains("_viewport.AddHandler(InputElement.PointerReleasedEvent", StringComparison.Ordinal),
         ["carousel supports navigation and current item change"] = androidHost.Contains("CurrentItemChanged?.Invoke(this, _currentIndex)", StringComparison.Ordinal) && androidHost.Contains("private void OnKeyDown(object? sender, KeyEventArgs args)", StringComparison.Ordinal) && androidHost.Contains("private void Navigate(int delta)", StringComparison.Ordinal),
         ["carousel host restores platform settings"] = androidHost.Contains("Loop = loop", StringComparison.Ordinal) && androidHost.Contains("AutoAdvanceMilliseconds = autoAdvance", StringComparison.Ordinal) && androidHost.Contains("CurrentIndex = index", StringComparison.Ordinal),
         ["carousel callback response restores selected item"] = androidHost.Contains("editor is GeneratedAndroidCarouselControl carousel", StringComparison.Ordinal) && androidHost.Contains("carousel.CurrentIndex = carouselIndex", StringComparison.Ordinal),
         ["carousel change routes selected index"] = androidHost.Contains("if (type == \"Carousel\" && editor is GeneratedAndroidCarouselControl carouselControl", StringComparison.Ordinal) && androidHost.Contains("DispatchFieldChange(name, selectedIndex.ToString(System.Globalization.CultureInfo.InvariantCulture))", StringComparison.Ordinal),
        ["list_focus"] = androidHost.Contains("if (field.TryGetProperty(\"onFocus\", out var listFocus)", StringComparison.Ordinal) && androidHost.Contains("listBox.GotFocus += (_, _) => DispatchComponentEvent(name, \"focus\", listBox)", StringComparison.Ordinal),
        ["button_routes"] = buttonDispatcher.Contains("DispatchComponentEvent(buttonName, \"keyup\", actionButton, args)", StringComparison.Ordinal),
        ["editor_routes"] = editorDispatcher.Contains("DispatchComponentEvent(name, \"keyup\", editor, args)", StringComparison.Ordinal)
    };
    if (androidEventChecks.Values.Any(value => !value))
        throw new InvalidOperationException("Android event source checks failed: " + string.Join(", ", androidEventChecks.Where(item => !item.Value).Select(item => item.Key)));
    Console.WriteLine("AST_ANDROID_CAROUSEL_CHANGE_EVENT_OK");
    var androidEventSourceChecks = new Dictionary<string, bool>
    {
        ["dispatcher applies callback state"] = dispatcher.Contains("ApplyActionState(actionState, editors, mediaControls, progressControls, validationErrors, fieldContainers, fieldLabels, actionButtons, componentGrids, gridDefinitions, gridParentIds, fieldParentIds, fieldOwnEnabled, fieldOwnVisible, buttonParentIds, buttonOwnEnabled, buttonOwnVisible, tabControl)", StringComparison.Ordinal),
        ["dispatcher includes component ID"] = dispatcher.Contains("eventCallback(eventKind + \":\" + fieldName, value)", StringComparison.Ordinal),
        ["dispatcher derives non-key value"] = dispatcher.Contains("var componentValue = key is null ? GetEditorValue(editor) : null", StringComparison.Ordinal) && dispatcher.Contains("JsonSerializer.Serialize(componentValue)", StringComparison.Ordinal),
        ["dispatcher serializes modifiers"] = dispatcher.Contains("altKey = key.KeyModifiers.HasFlag(Avalonia.Input.KeyModifiers.Alt), ctrlKey = key.KeyModifiers.HasFlag(Avalonia.Input.KeyModifiers.Control), shiftKey = key.KeyModifiers.HasFlag(Avalonia.Input.KeyModifiers.Shift), metaKey = key.KeyModifiers.HasFlag(Avalonia.Input.KeyModifiers.Meta)", StringComparison.Ordinal),
        ["Android component serializer emits modifier JSON using the shared payload property names"] = androidHost.Contains("JsonSerializer.Serialize(new { key = string.IsNullOrEmpty(key.KeySymbol) ? key.Key.ToString() : key.KeySymbol, code = key.PhysicalKey switch", StringComparison.Ordinal) && androidHost.Contains("altKey = key.KeyModifiers.HasFlag(Avalonia.Input.KeyModifiers.Alt), ctrlKey = key.KeyModifiers.HasFlag(Avalonia.Input.KeyModifiers.Control), shiftKey = key.KeyModifiers.HasFlag(Avalonia.Input.KeyModifiers.Shift), metaKey = key.KeyModifiers.HasFlag(Avalonia.Input.KeyModifiers.Meta)", StringComparison.Ordinal),
        ["dispatcher prevents reentrancy"] = dispatcher.Contains("eventCallback is null || dispatchingFieldChange", StringComparison.Ordinal),
        ["dispatcher clears reentrancy guard"] = dispatcher.Contains("dispatchingFieldChange = false;", StringComparison.Ordinal),
        ["Android autocomplete uses search token and preserves OnChange"] = androidHost.Contains("DispatchFieldChange(name, comboBox.Text ?? string.Empty, autocompleteText: true)", StringComparison.Ordinal) && androidHost.Contains("eventCallback((hasSearchHandler ? \"search:\" : \"change:\") + fieldName, value)", StringComparison.Ordinal) && androidHost.Contains("eventCallback(\"change:\" + fieldName, value)", StringComparison.Ordinal),
        ["standalone Android autocomplete uses search and change tokens"] = standaloneAndroidHost.Contains("void SendAutocompleteTextChange(string value)", StringComparison.Ordinal) && standaloneAndroidHost.Contains("Trigger(\"search\", name, eventValueOverride: value)", StringComparison.Ordinal) && standaloneAndroidHost.Contains("Trigger(\"change\", name, eventValueOverride: value)", StringComparison.Ordinal),
        ["dispatcher serializes key and code"] = dispatcher.Contains("key = string.IsNullOrEmpty(key.KeySymbol) ? key.Key.ToString() : key.KeySymbol, code = key.PhysicalKey switch", StringComparison.Ordinal),
        ["dispatcher maps letter physical keys"] = dispatcher.Contains("PhysicalKey.A and <= Avalonia.Input.PhysicalKey.Z => \"Key\" + key.PhysicalKey", StringComparison.Ordinal),
        ["hosted Android uses shared key and physical code"] = androidRuntimeHost.Contains("key = string.IsNullOrEmpty(key.KeySymbol) ? key.Key.ToString() : key.KeySymbol, code = key.PhysicalKey switch", StringComparison.Ordinal) && androidRuntimeHost.Contains("PhysicalKey.A and <= Avalonia.Input.PhysicalKey.Z => \"Key\" + key.PhysicalKey", StringComparison.Ordinal) && !androidRuntimeHost.Contains("key = key.Key.ToString(), code = key.Key.ToString()", StringComparison.Ordinal),
        ["hosted Android list click is pointer-specific"] = androidRuntimeHost.Contains("listView.AddHandler(InputElement.TappedEvent, (_, args) => SendListEvent(\"click\", TappedRowIndex(args)))", StringComparison.Ordinal) && !androidRuntimeHost.Contains("listView.SelectionChanged += (_, _) => SendListEvent(\"click\")", StringComparison.Ordinal) && androidRuntimeHost.Contains("JsonSerializer.Serialize(new { clickedIndex, selectedIndexes = indexes })", StringComparison.Ordinal) && androidRuntimeHost.Contains("listView.IndexFromContainer(item)", StringComparison.Ordinal),
        ["hosted Android list right-click reports row"] = androidRuntimeHost.Contains("SendListEvent(\"rightclick\", clickedIndex)", StringComparison.Ordinal) && androidRuntimeHost.Contains("if (item.Bounds.Contains(e.Position)) { clickedIndex = listView.IndexFromContainer(item); break; }", StringComparison.Ordinal),
        ["hosted Android choice changes dispatch selected values"] = androidRuntimeHost.Contains("choiceList.SelectionChanged += (_, _) => Trigger(\"change\", name, choiceList)", StringComparison.Ordinal) && androidRuntimeHost.Contains("choiceCheck.IsCheckedChanged += (_, _) => Trigger(\"change\", name, choicePanel)", StringComparison.Ordinal) && androidRuntimeHost.Contains("radio.Click += (_, _) => Trigger(\"change\", name, choicePanel)", StringComparison.Ordinal) && androidRuntimeHost.Contains("value is Array ? JsonSerializer.Serialize(value) : Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture)", StringComparison.Ordinal) && androidRuntimeHost.Contains("SerializeEventValue(GetEditorValue(editor))", StringComparison.Ordinal),
        ["hosted Android choice pointer routes"] = androidRuntimeHost.Contains("if (editor is ListBox choiceListBox && type != \"ListView\")", StringComparison.Ordinal) && androidRuntimeHost.Contains("choiceListBox.AddHandler(InputElement.TappedEvent, (_, _) => Trigger(\"click\", name, choiceListBox))", StringComparison.Ordinal) && androidRuntimeHost.Contains("choiceListBox.AddHandler(InputElement.DoubleTappedEvent, (_, _) => Trigger(\"doubleclick\", name, choiceListBox))", StringComparison.Ordinal) && androidRuntimeHost.Contains("if (editor is StackPanel interactiveChoicePanel)", StringComparison.Ordinal) && androidRuntimeHost.Contains("item.AddHandler(InputElement.TappedEvent, (_, _) => Trigger(\"click\", name, interactiveChoicePanel))", StringComparison.Ordinal) && androidRuntimeHost.Contains("item.AddHandler(InputElement.DoubleTappedEvent, (_, _) => Trigger(\"doubleclick\", name, interactiveChoicePanel))", StringComparison.Ordinal),
        ["button double click"] = buttonDispatcher.Contains("WireButtonEvent(\"onDoubleClick\"", StringComparison.Ordinal) && buttonDispatcher.Contains("DispatchComponentEvent(buttonName, \"doubleclick\", actionButton)", StringComparison.Ordinal),
        ["button right click"] = buttonDispatcher.Contains("WireButtonEvent(\"onRightClick\"", StringComparison.Ordinal) && buttonDispatcher.Contains("InputElement.SetIsHoldingEnabled(actionButton, true)", StringComparison.Ordinal) && buttonDispatcher.Contains("actionButton.AddHandler(InputElement.HoldingEvent", StringComparison.Ordinal) && buttonDispatcher.Contains("HoldingState.Completed", StringComparison.Ordinal) && buttonDispatcher.Contains("DispatchComponentEvent(buttonName, \"rightclick\", actionButton)", StringComparison.Ordinal),
        ["button focus and blur"] = buttonDispatcher.Contains("WireButtonEvent(\"onFocus\"", StringComparison.Ordinal) && buttonDispatcher.Contains("WireButtonEvent(\"onBlur\"", StringComparison.Ordinal),
        ["button keyboard"] = buttonDispatcher.Contains("WireButtonEvent(\"onKeyDown\"", StringComparison.Ordinal) && buttonDispatcher.Contains("DispatchComponentEvent(buttonName, \"keydown\", actionButton, args)", StringComparison.Ordinal) && buttonDispatcher.Contains("WireButtonEvent(\"onKeyUp\"", StringComparison.Ordinal) && buttonDispatcher.Contains("DispatchComponentEvent(buttonName, \"keyup\", actionButton, args)", StringComparison.Ordinal),
        ["editor excludes ListView"] = editorDispatcher.Contains("if (type != \"ListView\")", StringComparison.Ordinal),
        ["editor pointer events"] = editorDispatcher.Contains("WireEditorEvent(\"onClick\"", StringComparison.Ordinal) && editorDispatcher.Contains("DispatchComponentEvent(name, \"click\", editor)", StringComparison.Ordinal) && editorDispatcher.Contains("WireEditorEvent(\"onDoubleClick\"", StringComparison.Ordinal) && editorDispatcher.Contains("DispatchComponentEvent(name, \"doubleclick\", editor)", StringComparison.Ordinal) && editorDispatcher.Contains("WireEditorEvent(\"onRightClick\"", StringComparison.Ordinal) && editorDispatcher.Contains("InputElement.SetIsHoldingEnabled(editor, true)", StringComparison.Ordinal) && editorDispatcher.Contains("editor.AddHandler(InputElement.HoldingEvent", StringComparison.Ordinal) && editorDispatcher.Contains("HoldingState.Completed", StringComparison.Ordinal) && editorDispatcher.Contains("DispatchComponentEvent(name, \"rightclick\", editor)", StringComparison.Ordinal),
        ["editor focus events"] = editorDispatcher.Contains("WireEditorEvent(\"onFocus\"", StringComparison.Ordinal) && editorDispatcher.Contains("WireEditorEvent(\"onBlur\"", StringComparison.Ordinal),
        ["editor keyboard events"] = editorDispatcher.Contains("WireEditorEvent(\"onKeyDown\"", StringComparison.Ordinal) && editorDispatcher.Contains("DispatchComponentEvent(name, \"keydown\", editor, args)", StringComparison.Ordinal) && editorDispatcher.Contains("WireEditorEvent(\"onKeyUp\"", StringComparison.Ordinal) && editorDispatcher.Contains("DispatchComponentEvent(name, \"keyup\", editor, args)", StringComparison.Ordinal),
        ["radio child events"] = androidHost.Contains("if (editor is StackPanel radioPanel)", StringComparison.Ordinal) && androidHost.Contains("WireRadioEvent(\"onClick\"", StringComparison.Ordinal) && androidHost.Contains("DispatchComponentEvent(name, \"click\", radioPanel)", StringComparison.Ordinal) && androidHost.Contains("WireRadioEvent(\"onDoubleClick\"", StringComparison.Ordinal) && androidHost.Contains("WireRadioEvent(\"onRightClick\"", StringComparison.Ordinal) && androidHost.Contains("WireRadioEvent(\"onFocus\"", StringComparison.Ordinal) && androidHost.Contains("WireRadioEvent(\"onBlur\"", StringComparison.Ordinal) && androidHost.Contains("WireRadioEvent(\"onKeyDown\"", StringComparison.Ordinal) && androidHost.Contains("WireRadioEvent(\"onKeyUp\"", StringComparison.Ordinal),
        ["multi-choice change handlers bypass scalar suppression"] = androidHost.Contains("(!field.TryGetProperty(\"changeCallback\", out var callback) || callback.ValueKind != JsonValueKind.True) &&", StringComparison.Ordinal) && androidHost.Contains("(!field.TryGetProperty(\"onChange\", out var changeHandler) || changeHandler.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(changeHandler.GetString()))", StringComparison.Ordinal) && desktopBridge.Contains("changeCallback = field.OnChangeHandler.Length > 0 && field.Type is (\"MultiListBox\" or \"MultiSelect\" or \"CheckBoxGroup\")", StringComparison.Ordinal),
        ["grid inherited state updates"] = androidHost.Contains("Dictionary<string, string> gridParentIds", StringComparison.Ordinal) && androidHost.Contains("Dictionary<string, string> fieldParentIds", StringComparison.Ordinal) && androidHost.Contains("IsEnabledThroughAncestors(fieldParentIds.GetValueOrDefault(name, string.Empty))", StringComparison.Ordinal) && androidHost.Contains("IsVisibleThroughAncestors(fieldParentIds.GetValueOrDefault(name, string.Empty))", StringComparison.Ordinal) && androidHost.Contains("IsEnabledThroughAncestors(buttonParentIds.GetValueOrDefault(buttonName, string.Empty))", StringComparison.Ordinal) && androidHost.Contains("IsVisibleThroughAncestors(buttonParentIds.GetValueOrDefault(buttonName, string.Empty))", StringComparison.Ordinal) && androidHost.Contains("fieldOwnEnabled[name] && IsEnabledThroughAncestors", StringComparison.Ordinal),
        ["passive component events"] = new[] { "onClick", "onDoubleClick", "onRightClick", "onFocus", "onBlur", "onKeyDown", "onKeyUp" }.All(name => androidHost.Contains("WireComponentEvent(\"" + name + "\"", StringComparison.Ordinal)),
        ["field change handler contract"] = androidHost.Contains("field.TryGetProperty(\"hasChangeHandler\"", StringComparison.Ordinal) && androidHost.Contains("DispatchFieldChange(name, textEditor.Text ?? string.Empty)", StringComparison.Ordinal),
        ["desktop bridge change handler"] = desktopBridge.Contains("hasChangeHandler = field.OnChangeHandler.Length > 0 || field.RefreshHandler.Length > 0,", StringComparison.Ordinal),
        ["shared web keyboard payload"] = sharedRuntime.Contains("JSON.stringify({key:e.key,code:e.code,altKey:e.altKey,ctrlKey:e.ctrlKey,shiftKey:e.shiftKey,metaKey:e.metaKey})", StringComparison.Ordinal),
        ["shared web list-view row event tokens"] = sharedRuntime.Contains("ev[n+'|'+(table?'row':'')+type]||ev[n+'|'+type]", StringComparison.Ordinal),
        ["shared web list-view keyboard focus"] = sharedRuntime.Contains("if (field.OnFocusHandler.Length > 0 || field.OnBlurHandler.Length > 0 || field.OnKeyDownHandler.Length > 0 || field.OnKeyUpHandler.Length > 0)", StringComparison.Ordinal) && sharedRuntime.Contains("html.Append(\" tabindex=\\\"0\\\"\")", StringComparison.Ordinal),
        ["desktop button style bridge"] = desktopBridge.Contains("width = button.Width, height = button.Height, font = button.Font, fontSize = button.FontSize", StringComparison.Ordinal),
        ["list view changed-row payload"] = androidHost.Contains("JsonSerializer.Serialize(new { clickedIndex, selectedIndexes = indexes })", StringComparison.Ordinal) && androidHost.Contains("int TappedRowIndex(TappedEventArgs args)", StringComparison.Ordinal) && androidHost.Contains("listBox.IndexFromContainer(item)", StringComparison.Ordinal),
        ["list view pointer routes"] = androidHost.Contains("DispatchListViewEvent(\"doubleclick\", TappedRowIndex(args))", StringComparison.Ordinal) && androidHost.Contains("DispatchListViewEvent(\"click\", TappedRowIndex(args))", StringComparison.Ordinal) && androidHost.Contains("DispatchListViewEvent(\"rightclick\", clickedIndex)", StringComparison.Ordinal) && androidHost.Contains("listBox.AddHandler(InputElement.HoldingEvent", StringComparison.Ordinal) && androidHost.Contains("if (field.TryGetProperty(\"onClick\", out var listClick)", StringComparison.Ordinal) && androidHost.Contains("if (field.TryGetProperty(\"onDoubleClick\", out var listDoubleClick)", StringComparison.Ordinal),
        ["list view focus and keyboard"] = androidHost.Contains("if (field.TryGetProperty(\"onFocus\", out var listFocus)", StringComparison.Ordinal) && androidHost.Contains("listBox.GotFocus += (_, _) => DispatchComponentEvent(name, \"focus\", listBox)", StringComparison.Ordinal) && androidHost.Contains("if (field.TryGetProperty(\"onKeyDown\", out var listKeyDown)", StringComparison.Ordinal) && androidHost.Contains("listBox.AddHandler(InputElement.KeyUpEvent", StringComparison.Ordinal)
    };
    if (androidEventSourceChecks.Values.Any(value => !value))
        throw new InvalidOperationException("Generated Android UI event source checks failed: " + string.Join("; ", androidEventSourceChecks.Where(item => !item.Value).Select(item => item.Key)));
    foreach (var filePickerContract in new[]
    {
        "OpenFileField(string fieldName, long maxBytes, bool multiple, string accept)",
        "Intent.ExtraAllowMultiple, multiple",
        "OpenInputStream(uri)",
        "output.Length > _pendingFileMaxBytes",
        "Convert.ToBase64String(output.ToArray())",
        "AcceptsAndroidFile(fileName, contentType)",
        "GetAndroidMimeFilter(accept)",
        "fileButton.Tag is JsonElement fileValue",
        "DispatchFileSelection(name, fileJson)",
        "eventCallback(\"file:\" + fieldName, fileJson)"
    })
        if (!androidHost.Contains(filePickerContract, StringComparison.Ordinal))
            throw new InvalidOperationException("Generated Android UIFile picker contract is missing: " + filePickerContract);
    Console.WriteLine("AST_ANDROID_UIFILE_BASE64_PICKER_OK");
    Console.WriteLine("AST_ANDROID_MULTI_CHOICE_CHANGE_CALLBACK_OK");
    Console.WriteLine("AST_ANDROID_COMPONENT_EVENTS_SOURCE_OK");
    Console.WriteLine("AST_ANDROID_COMPONENT_EVENT_PAYLOAD_CONTRACT_OK");
    Console.WriteLine("AST_ANDROID_KEYBOARD_MODIFIER_SERIALIZER_OK");
    Console.WriteLine("AST_ANDROID_BUTTON_EVENT_ROUTES_OK");
    Console.WriteLine("AST_ANDROID_EDITOR_EVENT_ROUTES_OK");
    Console.WriteLine("AST_ANDROID_AUTOCOMPLETE_SEARCH_ROUTE_OK");
    Console.WriteLine("AST_ANDROID_CHOICE_TEXT_VALUE_OK");
    foreach (var androidChoiceOptionUpdateContract in new[]
    {
        "ApplyEditorOptions(editor, optionValues.EnumerateArray()",
        "SetEditorValues(editor, values);",
        "comboBox.SelectedItem = options.FirstOrDefault(option => option.Value.Equals(selected.Value, StringComparison.Ordinal));",
        "listBox.SelectedItems?.Add(option);",
        "selected.Contains(option.Value, StringComparer.Ordinal)"
    })
        if (!androidHost.Contains(androidChoiceOptionUpdateContract, StringComparison.Ordinal))
            throw new InvalidOperationException("Android choice option/selection reactive update contract is missing: " + androidChoiceOptionUpdateContract);
    Console.WriteLine("AST_ANDROID_CHOICE_OPTION_REACTIVE_SELECTION_OK");
    foreach (var generatedGridRefreshContract in new[]
    {
        "foreach (var (name, fieldContainer) in fieldContainers)",
        "fieldContainer.IsVisible = fieldOwnVisible.GetValueOrDefault(name, true) && IsVisibleThroughAncestors(fieldParentIds.GetValueOrDefault(name, string.Empty));",
        "editor.IsEnabled = fieldOwnEnabled.GetValueOrDefault(name, true) && IsEnabledThroughAncestors(fieldParentIds.GetValueOrDefault(name, string.Empty));",
        "foreach (var (name, actionButton) in actionButtons)",
        "actionButton.IsVisible = buttonOwnVisible.GetValueOrDefault(name, true) && IsVisibleThroughAncestors(buttonParentIds.GetValueOrDefault(name, string.Empty));",
        "actionButton.IsEnabled = buttonOwnEnabled.GetValueOrDefault(name, true) && IsEnabledThroughAncestors(buttonParentIds.GetValueOrDefault(name, string.Empty));"
    })
        if (!androidHost.Contains(generatedGridRefreshContract, StringComparison.Ordinal))
            throw new InvalidOperationException("Generated Android callback must refresh descendant state for field-only and grid patches: " + generatedGridRefreshContract);
    Console.WriteLine("AST_ANDROID_GRID_ANCESTOR_STATE_REFRESH_OK");
    foreach (var generatedGridButtonContract in new[]
    {
        "if (buttonParentIds[buttonName].Length > 0 && componentPanels.TryGetValue(buttonParentIds[buttonName], out var buttonParentPanel))",
        "buttonParentPanel.Children.Add(actionButton);",
        "if (buttonParentIds[buttonName].Length > 0 && componentGrids.TryGetValue(buttonParentIds[buttonName], out var buttonParentGrid))",
        "Grid.SetRow(actionButton, row);",
        "Grid.SetColumn(actionButton, column);",
        "Grid.SetColumnSpan(actionButton, columnSpan);",
        "Grid.SetRowSpan(actionButton, rowSpan);",
        "buttonParentGrid.Children.Add(actionButton);",
        "actions.Children.Add(actionButton);"
    })
        if (!androidHost.Contains(generatedGridButtonContract, StringComparison.Ordinal))
            throw new InvalidOperationException("Generated Android buttons must honor parent grid position while preserving footer fallback: " + generatedGridButtonContract);
    var buttonPanelParentRoute = androidHost.IndexOf("buttonParentPanel.Children.Add(actionButton);", StringComparison.Ordinal);
    var buttonGridParentRoute = androidHost.IndexOf("out var buttonParentGrid", buttonPanelParentRoute, StringComparison.Ordinal);
    if (buttonPanelParentRoute < 0 || buttonGridParentRoute <= buttonPanelParentRoute)
        throw new InvalidOperationException("Generated Android button parent routing must check panel containers before grid containers.");
    Console.WriteLine("AST_ANDROID_GRID_BUTTON_POSITION_OK");
    Console.WriteLine("AST_ANDROID_GRID_ANCESTOR_STATE_OK");
    return;
}
if (args.Contains("--ui-grid-columns-component-only"))
{
    var probeRoot = new DirectoryInfo(AppContext.BaseDirectory);
    while (probeRoot is not null && !File.Exists(Path.Combine(probeRoot.FullName, "AstCompileProbe.csproj"))) probeRoot = probeRoot.Parent;
    var repo = probeRoot!.Parent!.Parent!;
    var valid = Path.Combine(repo.FullName, "tests", "ast-compile-probe", "ui-grid-columns-component.xps");
    var invalid = Path.Combine(repo.FullName, "tests", "ast-compile-probe", "ui-form-legacy-grid-columns-negative.xps");
    var output = Path.Combine(Path.GetTempPath(), "xps-ui-grid-columns-" + Guid.NewGuid().ToString("N"));
    var generatedGridSource = await AstCompiler.GenerateSourceAsync(valid, output, RuntimeInformation.RuntimeIdentifier, allowDynamicMembers: false);
    await RunRoslynCompiler.CompileAsync(generatedGridSource, output, true);
    try
    {
        await AstCompiler.GenerateSourceAsync(invalid, Path.Combine(Path.GetTempPath(), "xps-ui-grid-columns-legacy-" + Guid.NewGuid().ToString("N")), RuntimeInformation.RuntimeIdentifier, allowDynamicMembers: false);
        throw new InvalidOperationException("UIForm.SetGridColumns was accepted by strict AST binding.");
    }
    catch (CompilerException ex) when (ex.DiagnosticCode == CompilerDiagnosticCodes.UnknownMember)
    {
        Console.WriteLine("AST_UIFORM_LEGACY_GRID_COLUMNS_REJECTED");
    }
    Console.WriteLine("AST_UI_GRID_COLUMNS_COMPONENT_OK");
    return;
}
if (args.Contains("--ui-event-setter-retired-only"))
{
    var probeRoot = new DirectoryInfo(AppContext.BaseDirectory);
    while (probeRoot is not null && !File.Exists(Path.Combine(probeRoot.FullName, "AstCompileProbe.csproj"))) probeRoot = probeRoot.Parent;
    var repo = probeRoot!.Parent!.Parent!;
    var invalid = Path.Combine(repo.FullName, "tests", "ast-compile-probe", "ui-event-legacy-set-field-value-negative.xps");
    try
    {
        await AstCompiler.GenerateSourceAsync(invalid, Path.Combine(Path.GetTempPath(), "xps-ui-event-setter-" + Guid.NewGuid().ToString("N")), RuntimeInformation.RuntimeIdentifier, allowDynamicMembers: false);
        throw new InvalidOperationException("UIEventObject.SetFieldValue was accepted by strict AST binding.");
    }
    catch (CompilerException ex) when (ex.DiagnosticCode == CompilerDiagnosticCodes.UnknownMember)
    {
        Console.WriteLine("AST_UI_EVENT_SET_FIELD_VALUE_REJECTED");
    }
    var legacyListKeyField = Path.Combine(repo.FullName, "tests", "ast-compile-probe", "ui-list-view-legacy-set-key-field-negative.xps");
    try
    {
        await AstCompiler.GenerateSourceAsync(legacyListKeyField, Path.Combine(Path.GetTempPath(), "xps-ui-list-key-field-legacy-" + Guid.NewGuid().ToString("N")), RuntimeInformation.RuntimeIdentifier, allowDynamicMembers: false);
        throw new InvalidOperationException("UIListView.SetKeyField was accepted by strict AST binding.");
    }
    catch (CompilerException ex) when (ex.DiagnosticCode == CompilerDiagnosticCodes.UnknownMember)
    {
        Console.WriteLine("AST_UI_LISTVIEW_SET_KEY_FIELD_REJECTED");
    }
    var legacyOption = Path.Combine(repo.FullName, "tests", "ast-compile-probe", "ui-form-legacy-add-option-negative.xps");
    try
    {
        await AstCompiler.GenerateSourceAsync(legacyOption, Path.Combine(Path.GetTempPath(), "xps-ui-form-option-setter-" + Guid.NewGuid().ToString("N")), RuntimeInformation.RuntimeIdentifier, allowDynamicMembers: false);
        throw new InvalidOperationException("UIForm.AddOption was accepted by strict AST binding.");
    }
    catch (CompilerException ex) when (ex.DiagnosticCode == CompilerDiagnosticCodes.UnknownMember)
    {
        Console.WriteLine("AST_UIFORM_ADD_OPTION_REJECTED");
    }
    var legacyComponentAddChild = Path.Combine(repo.FullName, "tests", "ast-compile-probe", "ui-component-legacy-add-child-negative.xps");
    try
    {
        await AstCompiler.GenerateSourceAsync(legacyComponentAddChild, Path.Combine(Path.GetTempPath(), "xps-ui-component-add-child-legacy-" + Guid.NewGuid().ToString("N")), RuntimeInformation.RuntimeIdentifier, allowDynamicMembers: false);
        throw new InvalidOperationException("UIComponent.AddChild was accepted by strict AST binding.");
    }
    catch (CompilerException ex) when (ex.DiagnosticCode == CompilerDiagnosticCodes.UnknownMember)
    {
        Console.WriteLine("AST_UI_COMPONENT_ADD_CHILD_REJECTED");
    }
    var legacyComponentAddUiElement = Path.Combine(repo.FullName, "tests", "ast-compile-probe", "ui-component-legacy-add-ui-element-negative.xps");
    try
    {
        await AstCompiler.GenerateSourceAsync(legacyComponentAddUiElement, Path.Combine(Path.GetTempPath(), "xps-ui-component-add-ui-element-legacy-" + Guid.NewGuid().ToString("N")), RuntimeInformation.RuntimeIdentifier, allowDynamicMembers: false);
        throw new InvalidOperationException("UIComponent.AddUIElement was accepted by strict AST binding.");
    }
    catch (CompilerException ex) when (ex.DiagnosticCode == CompilerDiagnosticCodes.UnknownMember)
    {
        Console.WriteLine("AST_UI_COMPONENT_ADD_UI_ELEMENT_REJECTED");
    }
    var uiRuntime = File.ReadAllText(Path.Combine(repo.FullName, "src", "XPScript.Compiler", "UIExtensionRuntimeSource.cs"));
    var uiCatalog = File.ReadAllText(Path.Combine(repo.FullName, "src", "XPScript.Compiler", "AstUiFormSupport.cs"));
    var compilerCatalog = File.ReadAllText(Path.Combine(repo.FullName, "src", "XPScript.Compiler", "CompilerSymbolCatalog.cs"));
    foreach (var retiredChildApi in new[] { "AddChild", "AddUIElement" })
        if (uiCatalog.Contains("\"" + retiredChildApi + "\"", StringComparison.Ordinal))
            throw new InvalidOperationException("The strict AST UI component catalog reintroduced retired child API " + retiredChildApi + ".");
    foreach (var retired in new[] { "SetCarouselIndex", "SetCarouselLoop", "SetCarouselAutoAdvance", "SetSliderStep", "AddOption(object? name, object? value)", "SetFieldValue(object? name, object? value)" })
        if (uiRuntime.Contains("public void " + retired, StringComparison.Ordinal))
            throw new InvalidOperationException("Retired UIForm named setter remains in the shared runtime: " + retired);
    Console.WriteLine("AST_UIFORM_NAMED_SETTERS_REMOVED");
    var optionFixture = Path.Combine(repo.FullName, "tests", "ast-compile-probe", "ui-component-options.xps");
    var optionOutput = Path.Combine(Path.GetTempPath(), "xps-ui-component-options-" + Guid.NewGuid().ToString("N"));
    var optionSource = await AstCompiler.GenerateSourceAsync(optionFixture, optionOutput, RuntimeInformation.RuntimeIdentifier, allowDynamicMembers: false);
    await RunRoslynCompiler.CompileAsync(optionSource, optionOutput, true);
    var optionAssembly = Assembly.LoadFile(Path.Combine(optionOutput, "Generated.dll"));
    var optionProgram = optionAssembly.GetType("Program")!;
    optionProgram.GetMethod("Main")!.Invoke(null, null);
    var currentChoice = optionProgram.GetField("CurrentChoice", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)?.GetValue(null)
        ?? throw new InvalidOperationException("UI component options fixture did not retain its component.");
    var optionsList = (Array)currentChoice.GetType().GetMethod("GetOptionsList")!.Invoke(currentChoice, null)!;
    var optionsJson = currentChoice.GetType().GetMethod("GetOptionsJson")!.Invoke(currentChoice, null)!;
    if (optionsList.Length != 0 || (int)optionsJson.GetType().GetProperty("Count")!.GetValue(optionsJson)! != 0)
        throw new InvalidOperationException("UI component ClearOptions did not clear the list and JSON getter results.");
    var fixtureError = optionProgram.GetField("OptionFixtureError", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)?.GetValue(null);
    if (Convert.ToInt32(fixtureError, System.Globalization.CultureInfo.InvariantCulture) != 5)
        throw new InvalidOperationException("Duplicate UI component options were not rejected.");
    var optionFixtureValues = (Array)optionProgram.GetField("OptionFixtureValues", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)!.GetValue(null)!;
    if (optionFixtureValues.Length != 2 || optionFixtureValues.GetValue(0)?.ToString() != "Iceland" || optionFixtureValues.GetValue(1)?.ToString() != "Norway")
        throw new InvalidOperationException("UI component GetOptionsList did not return the configured values.");
    var optionFixtureJson = optionProgram.GetField("OptionFixtureJson", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)?.GetValue(null)
        ?? throw new InvalidOperationException("UI component fixture did not retain GetOptionsJson output.");
    if ((int)optionFixtureJson.GetType().GetProperty("Count")!.GetValue(optionFixtureJson)! != 2)
        throw new InvalidOperationException("UI component GetOptionsJson returned the wrong option count.");
    var firstOption = optionFixtureJson.GetType().GetMethod("GetNthElement")!.Invoke(optionFixtureJson, [1, true])!;
    var getOptionText = firstOption.GetType().GetMethod("Get")!;
    if (getOptionText.Invoke(firstOption, ["text"])?.ToString() != "Iceland" || getOptionText.Invoke(firstOption, ["value"])?.ToString() != "Iceland")
        throw new InvalidOperationException("UI component GetOptionsJson did not return text/value pairs for string options.");
    var taggedOptions = optionProgram.GetField("OptionFixtureTaggedJson", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)?.GetValue(null)
        ?? throw new InvalidOperationException("UI component fixture did not retain tagged option JSON output.");
    var taggedOption = taggedOptions.GetType().GetMethod("GetNthElement")!.Invoke(taggedOptions, [1, true])!;
    var getTaggedOptionValue = taggedOption.GetType().GetMethod("Get")!;
    if (getTaggedOptionValue.Invoke(taggedOption, ["text"])?.ToString() != "Finland label" || getTaggedOptionValue.Invoke(taggedOption, ["value"])?.ToString() != "FI")
        throw new InvalidOperationException("UI component SetOptions did not preserve tag/value objects in a plain XPscript array.");
    var selectedValues = optionProgram.GetField("OptionFixtureSelectedValues", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)?.GetValue(null)
        ?? throw new InvalidOperationException("UI component fixture did not retain SelectedValues output.");
    if ((int)selectedValues.GetType().GetProperty("Count")!.GetValue(selectedValues)! != 2 ||
        selectedValues.GetType().GetMethod("Get")!.Invoke(selectedValues, [0])?.ToString() != "SE" ||
        selectedValues.GetType().GetMethod("Get")!.Invoke(selectedValues, [1])?.ToString() != "NO")
        throw new InvalidOperationException("UI component SelectedValues did not normalize display text and preserve selected values.");
    var jsonSelectedValues = optionProgram.GetField("OptionFixtureJsonSelectedValues", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)?.GetValue(null)
        ?? throw new InvalidOperationException("UI component fixture did not retain XPJsonArray SelectedValues output.");
    if ((int)jsonSelectedValues.GetType().GetProperty("Count")!.GetValue(jsonSelectedValues)! != 2 ||
        jsonSelectedValues.GetType().GetMethod("Get")!.Invoke(jsonSelectedValues, [0])?.ToString() != "NO" ||
        jsonSelectedValues.GetType().GetMethod("Get")!.Invoke(jsonSelectedValues, [1])?.ToString() != "SE")
        throw new InvalidOperationException("UI component SelectedValues did not round-trip an XPJsonArray input.");
    foreach (var fixtureName in new[] { "OptionFixtureValuesAlias", "OptionFixtureSetSelectedValues" })
    {
        var fixtureValues = optionProgram.GetField(fixtureName, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)?.GetValue(null)
            ?? throw new InvalidOperationException($"UI component fixture did not retain {fixtureName} output.");
        if ((int)fixtureValues.GetType().GetProperty("Count")!.GetValue(fixtureValues)! != 2 ||
            fixtureValues.GetType().GetMethod("Get")!.Invoke(fixtureValues, [0])?.ToString() != (fixtureName == "OptionFixtureValuesAlias" ? "SE" : "NO") ||
            fixtureValues.GetType().GetMethod("Get")!.Invoke(fixtureValues, [1])?.ToString() != (fixtureName == "OptionFixtureValuesAlias" ? "NO" : "SE"))
            throw new InvalidOperationException($"UI component {fixtureName} did not round-trip selected values.");
    }
    Console.WriteLine("AST_UI_COMPONENT_VALUES_ALIAS_OK");
    Console.WriteLine("AST_UI_COMPONENT_JSON_SELECTED_VALUES_OK");
    Console.WriteLine("AST_UI_COMPONENT_OPTIONS_OK");
    var autoCompleteFixture = Path.Combine(repo.FullName, "tests", "ast-compile-probe", "ui-autocomplete-on-search.xps");
    var autoCompleteOutput = Path.Combine(Path.GetTempPath(), "xps-ui-autocomplete-search-" + Guid.NewGuid().ToString("N"));
    var autoCompleteSource = await AstCompiler.GenerateSourceAsync(autoCompleteFixture, autoCompleteOutput, RuntimeInformation.RuntimeIdentifier, allowDynamicMembers: false);
    await RunRoslynCompiler.CompileAsync(autoCompleteSource, autoCompleteOutput, true);
    var autoCompleteAssembly = Assembly.LoadFile(Path.Combine(autoCompleteOutput, "Generated.dll"));
    var autoCompleteProgram = autoCompleteAssembly.GetType("Program") ?? throw new InvalidOperationException("UIAutoComplete AST Program type missing.");
    autoCompleteProgram.GetMethod("Main")!.Invoke(null, null);
    var autoCompleteForm = autoCompleteProgram.GetField("SearchFixtureForm", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)?.GetValue(null)
        ?? throw new InvalidOperationException("UIAutoComplete OnSearch fixture did not expose its form.");
    var autoCompleteDispatch = autoCompleteForm.GetType().GetMethod("DispatchRegisteredEvent", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
        ?? throw new InvalidOperationException("UIAutoComplete OnSearch fixture event dispatcher was not installed.");
    var autoCompleteRender = autoCompleteForm.GetType().GetMethod("RenderWebForm", BindingFlags.Instance | BindingFlags.NonPublic, null, Type.EmptyTypes, null)
        ?? throw new InvalidOperationException("UIAutoComplete web renderer was not found.");
    var autoCompleteHtml = autoCompleteRender.Invoke(autoCompleteForm, null)?.ToString() ?? string.Empty;
    if (!autoCompleteHtml.Contains("product|search", StringComparison.Ordinal) ||
        !autoCompleteHtml.Contains("ev[n+'|search']", StringComparison.Ordinal) ||
        !autoCompleteHtml.Contains("if(e.list&&Array.isArray(x.options))", StringComparison.Ordinal))
        throw new InvalidOperationException("Server-rendered UIAutoComplete did not emit the search event route and datalist state updater.");
    var browserCompilerSource = File.ReadAllText(Path.Combine(repo.FullName, "src", "XPScript.Web.Compiler", "XpsBrowserWasmCompiler.cs"));
    if (!browserCompilerSource.Contains("if(!f.dataSourceUrl&&!f.onSearchHandler)continue", StringComparison.Ordinal) ||
        !browserCompilerSource.Contains("if(f.onSearchHandler)e.addEventListener('input',async()=>", StringComparison.Ordinal) ||
        !browserCompilerSource.Contains("eventDispatcher('search:'+String(f.name||''),String(e.value||''))", StringComparison.Ordinal) ||
        !browserCompilerSource.Contains("root.dataset.xpscriptError=String(error?.message||error||'UI event callback failed').slice(0,2048)", StringComparison.Ordinal) ||
        !browserCompilerSource.Contains("root.dataset.xpscriptError=String(error?.message||error||'UI lookup callback failed').slice(0,2048)", StringComparison.Ordinal) ||
        !browserCompilerSource.Contains("if((field.onChangeHandler||field.onChange)&&type!=='separator'&&type!=='spacer')", StringComparison.Ordinal) ||
        !browserCompilerSource.Contains("function enableRemoteLookups(request,root)", StringComparison.Ordinal) ||
        !browserCompilerSource.Contains("enableRemoteLookups(request,root)", StringComparison.Ordinal) ||
        !browserCompilerSource.Contains("let d=e._xpsOptionList||root?.querySelector('#'+CSS.escape(id))||document.getElementById(id)", StringComparison.Ordinal) ||
        !browserCompilerSource.Contains("applyLookupOptions(request,root);", StringComparison.Ordinal) ||
        !browserCompilerSource.Contains("if(f.dataSourceUrl){const refresh=async()=>", StringComparison.Ordinal) ||
        !browserCompilerSource.Contains("eventDispatcher('change:'+String(f.name||''),String(e.value||''))", StringComparison.Ordinal) ||
        !browserCompilerSource.Contains("if(index!==previous&&(field.onChangeHandler||field.onChange)&&typeof eventDispatcher==='function')", StringComparison.Ordinal))
        throw new InvalidOperationException("Browser-WASM UIAutoComplete does not route OnSearch and independent OnChange through their dedicated callbacks.");
    var moduleBuilder = typeof(XPScript.Web.Compiler.XpsBrowserWasmCompiler).GetMethod("BrowserModuleSource", BindingFlags.NonPublic | BindingFlags.Static)
        ?? throw new InvalidOperationException("Browser-WASM module source builder was not found.");
    var browserModule = (string)moduleBuilder.Invoke(null, null)!;
    var nodePath = new[] { "node", "node.exe" }.FirstOrDefault(candidate =>
    {
        try { using var check = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(candidate, "--version") { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true }); return check is not null && check.WaitForExit(3000) && check.ExitCode == 0; }
        catch { return false; }
    });
    if (nodePath is not null)
    {
        var browserModulePath = Path.Combine(autoCompleteOutput, "xpscript-browser-module.js");
        var browserModuleTestPath = Path.Combine(repo.FullName, "tests", "ast-compile-probe", "browser-wasm-autocomplete-search.cjs");
        await File.WriteAllTextAsync(browserModulePath, browserModule);
        var browserNodeStart = new System.Diagnostics.ProcessStartInfo(nodePath) { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true };
        browserNodeStart.ArgumentList.Add(browserModuleTestPath);
        browserNodeStart.ArgumentList.Add(browserModulePath);
        using var browserNodeProcess = System.Diagnostics.Process.Start(browserNodeStart) ?? throw new InvalidOperationException("Could not start Browser-WASM autocomplete Node probe.");
        var browserNodeOut = browserNodeProcess.StandardOutput.ReadToEndAsync();
        var browserNodeErr = browserNodeProcess.StandardError.ReadToEndAsync();
        using var browserNodeTimeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        try { await browserNodeProcess.WaitForExitAsync(browserNodeTimeout.Token); }
        catch (OperationCanceledException) { try { browserNodeProcess.Kill(true); } catch { } throw new InvalidOperationException("Browser-WASM autocomplete Node probe timed out: " + await browserNodeErr); }
        var browserNodeOutput = await browserNodeOut + await browserNodeErr;
        if (browserNodeProcess.ExitCode != 0 || !browserNodeOutput.Contains("BROWSER_WASM_ON_SEARCH_TOKEN_OK", StringComparison.Ordinal) || !browserNodeOutput.Contains("BROWSER_WASM_ON_SEARCH_OPTIONS_OK", StringComparison.Ordinal) || !browserNodeOutput.Contains("BROWSER_WASM_ON_SEARCH_ERROR_MESSAGE_OK", StringComparison.Ordinal) || !browserNodeOutput.Contains("BROWSER_WASM_REMOTE_CHANGE_TOKEN_OK", StringComparison.Ordinal) || !browserNodeOutput.Contains("BROWSER_WASM_CAROUSEL_CHANGE_INDEX_OK", StringComparison.Ordinal))
            throw new InvalidOperationException("Browser-WASM autocomplete generated-module probe failed: " + browserNodeOutput);
        Console.WriteLine("AST_BROWSER_WASM_AUTOCOMPLETE_RUNTIME_OK");
        Console.WriteLine("AST_BROWSER_WASM_CAROUSEL_CHANGE_RUNTIME_OK");
    }
    Console.WriteLine("AST_BROWSER_WASM_AUTOCOMPLETE_SEARCH_ROUTE_OK");
    var autoCompleteResponse = autoCompleteDispatch.Invoke(autoCompleteForm, ["search:product", "needle"])?.ToString()
        ?? throw new InvalidOperationException("UIAutoComplete OnSearch callback did not return action state.");
    using (var autoCompleteState = System.Text.Json.JsonDocument.Parse(autoCompleteResponse))
    {
        var product = autoCompleteState.RootElement.GetProperty("fields").EnumerateArray().Single(field => field.GetProperty("name").GetString() == "product");
        if (product.GetProperty("options").GetArrayLength() != 1 ||
            product.GetProperty("options")[0].GetProperty("tag").GetString() != "needle display" ||
            product.GetProperty("options")[0].GetProperty("value").GetString() != "needle-value")
            throw new InvalidOperationException("UIAutoComplete.OnSearch did not invoke the provider and replace options.");
    }
    var changeEventValue = autoCompleteProgram.GetField("ChangeEventValue", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
    if (!string.IsNullOrEmpty(changeEventValue?.GetValue(null)?.ToString()))
        throw new InvalidOperationException("UIAutoComplete OnSearch incorrectly invoked OnChange.");
    var autoCompleteChangeResponse = autoCompleteDispatch.Invoke(autoCompleteForm, ["change:product", "typed-value"])?.ToString()
        ?? throw new InvalidOperationException("UIAutoComplete OnChange callback did not return action state.");
    if (changeEventValue?.GetValue(null)?.ToString() != "typed-value")
        throw new InvalidOperationException("UIAutoComplete OnChange did not run independently after OnSearch.");
    Console.WriteLine("AST_UI_AUTOCOMPLETE_CHANGE_INDEPENDENT_OK");
    Console.WriteLine("AST_UI_AUTOCOMPLETE_ON_SEARCH_RUNTIME_OK");
    var missingAutoCompleteHandler = Path.Combine(repo.FullName, "tests", "ast-compile-probe", "ui-autocomplete-on-search-missing-handler-negative.xps");
    try
    {
        await AstCompiler.GenerateSourceAsync(missingAutoCompleteHandler, Path.Combine(Path.GetTempPath(), "xps-ui-autocomplete-search-negative-" + Guid.NewGuid().ToString("N")), RuntimeInformation.RuntimeIdentifier, allowDynamicMembers: false);
        throw new InvalidOperationException("UIAutoComplete.OnSearch accepted a missing handler.");
    }
    catch (CompilerException ex) when (ex.DiagnosticCode == CompilerDiagnosticCodes.UnknownSymbol)
    {
        Console.WriteLine("AST_UI_AUTOCOMPLETE_MISSING_HANDLER_REJECTED");
    }
    var legacyAutoCompleteProvider = Path.Combine(repo.FullName, "tests", "ast-compile-probe", "ui-autocomplete-legacy-provider-negative.xps");
    try
    {
        await AstCompiler.GenerateSourceAsync(legacyAutoCompleteProvider, Path.Combine(Path.GetTempPath(), "xps-ui-autocomplete-legacy-" + Guid.NewGuid().ToString("N")), RuntimeInformation.RuntimeIdentifier, allowDynamicMembers: false);
        throw new InvalidOperationException("UIAutoComplete.SetAutoCompleteProvider was accepted by strict AST binding.");
    }
    catch (CompilerException ex) when (ex.DiagnosticCode == CompilerDiagnosticCodes.UnknownMember)
    {
        Console.WriteLine("AST_UI_AUTOCOMPLETE_LEGACY_PROVIDER_REJECTED");
    }
    Console.WriteLine("AST_UI_AUTOCOMPLETE_ON_SEARCH_OK");
    var unrelatedRange = Path.Combine(repo.FullName, "tests", "ast-compile-probe", "ui-form-range-wrong-component-negative.xps");
    try
    {
        await AstCompiler.GenerateSourceAsync(unrelatedRange, Path.Combine(Path.GetTempPath(), "xps-ui-range-wrong-component-" + Guid.NewGuid().ToString("N")), RuntimeInformation.RuntimeIdentifier, allowDynamicMembers: false);
        throw new InvalidOperationException("UIText.SetDateRange was accepted by strict AST binding.");
    }
    catch (CompilerException ex) when (ex.DiagnosticCode == CompilerDiagnosticCodes.UnknownMember)
    {
        Console.WriteLine("AST_UI_DATE_RANGE_WRONG_COMPONENT_REJECTED");
    }
    var stringRange = Path.Combine(repo.FullName, "tests", "ast-compile-probe", "ui-form-date-range-string-negative.xps");
    try
    {
        await AstCompiler.GenerateSourceAsync(stringRange, Path.Combine(Path.GetTempPath(), "xps-ui-range-string-" + Guid.NewGuid().ToString("N")), RuntimeInformation.RuntimeIdentifier, allowDynamicMembers: false);
        throw new InvalidOperationException("UIDate.SetDateRange accepted strings instead of Date values.");
    }
    catch (CompilerException ex) when (ex.DiagnosticCode is CompilerDiagnosticCodes.TypeMismatch or CompilerDiagnosticCodes.ArgumentTypeMismatch or CompilerDiagnosticCodes.NoMatchingOverload)
    {
        Console.WriteLine("AST_UI_DATE_RANGE_STRING_REJECTED");
    }
    foreach (var (fixtureName, marker, description) in new[]
    {
        ("ui-form-unsupported-property-owner-negative.xps", "AST_UI_PASSWORD_OWNER_REJECTED", "UIEmail.Password"),
        ("ui-form-selection-mode-owner-negative.xps", "AST_UI_SELECTION_MODE_OWNER_REJECTED", "UIText.SelectionMode"),
        ("ui-form-length-wrong-component-negative.xps", "AST_UI_LENGTH_OWNER_REJECTED", "UINumber.MinLength"),
        ("ui-form-regex-wrong-component-negative.xps", "AST_UI_REGEX_OWNER_REJECTED", "UINumber.RegexPattern"),
        ("ui-form-required-hidden-negative.xps", "AST_UI_REQUIRED_HIDDEN_REJECTED", "UIHidden.Required"),
        ("ui-hidden-event-negative.xps", "AST_UI_HIDDEN_EVENT_REJECTED", "UIHidden.OnChange"),
        ("ui-hidden-click-event-negative.xps", "AST_UI_HIDDEN_CLICK_EVENT_REJECTED", "UIHidden.OnClick"),
        ("ui-grid-event-negative.xps", "AST_UI_GRID_EVENT_REJECTED", "UIGrid.OnClick"),
        ("ui-webview-event-negative.xps", "AST_UI_WEBVIEW_EVENT_REJECTED", "UIWebView.OnFocus"),
        ("ui-progress-event-negative.xps", "AST_UI_PROGRESS_EVENT_REJECTED", "UIProgressBar.OnClick"),
        ("ui-card-event-negative.xps", "AST_UI_CARD_EVENT_REJECTED", "UICard.OnKeyDown"),
        ("ui-event-handler-wrong-signature-negative.xps", "AST_UI_EVENT_HANDLER_SIGNATURE_REJECTED", "UIButton.OnClick"),
        ("ui-form-choice-options-text-negative.xps", "AST_UI_OPTIONS_OWNER_REJECTED", "UIText.Options"),
        ("ui-form-add-option-text-negative.xps", "AST_UI_ADD_OPTION_OWNER_REJECTED", "UIText.AddOption"),
        ("ui-list-view-options-negative.xps", "AST_UI_LISTVIEW_OPTIONS_REJECTED", "UIListView.Options"),
        ("ui-list-view-add-option-negative.xps", "AST_UI_LISTVIEW_ADD_OPTION_REJECTED", "UIListView.AddOption"),
        ("ui-image-media-event-negative.xps", "AST_UI_IMAGE_MEDIA_EVENT_REJECTED", "UIImage.OnPlay"),
        ("ui-image-change-event-negative.xps", "AST_UI_IMAGE_CHANGE_EVENT_REJECTED", "UIImage.OnChange"),
        ("ui-separator-event-negative.xps", "AST_UI_SEPARATOR_EVENT_REJECTED", "UISeparator.OnClick"),
        ("ui-image-readonly-negative.xps", "AST_UI_IMAGE_READONLY_REJECTED", "UIImage.ReadOnly")
    })
    {
        var fixture = Path.Combine(repo.FullName, "tests", "ast-compile-probe", fixtureName);
        try
        {
            await AstCompiler.GenerateSourceAsync(fixture, Path.Combine(Path.GetTempPath(), "xps-ui-property-owner-" + Guid.NewGuid().ToString("N")), RuntimeInformation.RuntimeIdentifier, allowDynamicMembers: false);
            throw new InvalidOperationException(description + " was accepted by strict AST binding.");
        }
        catch (CompilerException ex) when (
            fixtureName == "ui-event-handler-wrong-signature-negative.xps"
                ? ex.DiagnosticCode == CompilerDiagnosticCodes.UnknownSymbol
                : ex.DiagnosticCode == CompilerDiagnosticCodes.UnknownMember)
        {
            Console.WriteLine(marker);
        }
    }
    return;
}
if (args.Contains("--ui-event-applicability-only"))
{
    var probeRoot = new DirectoryInfo(AppContext.BaseDirectory);
    while (probeRoot is not null && !File.Exists(Path.Combine(probeRoot.FullName, "AstCompileProbe.csproj"))) probeRoot = probeRoot.Parent;
    var repo = probeRoot!.Parent!.Parent!;
    var fixture = Path.Combine(repo.FullName, "tests", "ast-compile-probe", "ui-event-applicability-positive.xps");
    var uiCatalog = File.ReadAllText(Path.Combine(repo.FullName, "src", "XPScript.Compiler", "AstUiFormSupport.cs"));
    var compilerCatalog = File.ReadAllText(Path.Combine(repo.FullName, "src", "XPScript.Compiler", "CompilerSymbolCatalog.cs"));
    var sharedRuntime = File.ReadAllText(Path.Combine(repo.FullName, "src", "XPScript.Compiler", "UIExtensionRuntimeSource.cs"));
    var dispatcher = File.ReadAllText(Path.Combine(repo.FullName, "src", "XPScript.Compiler", "UIFormEventDispatcherPostProcessor.cs"));
    var desktopBridge = File.ReadAllText(Path.Combine(repo.FullName, "src", "XPScript.Compiler", "UIExtensionDesktopRuntimeSource.cs"));
    var mauiAdapter = File.ReadAllText(Path.Combine(repo.FullName, "src", "XPScript.Compiler", "MauiWindowsIntegration.cs"));
    var mauiHost = File.ReadAllText(Path.Combine(repo.FullName, "src", "XPScript.Compiler", "MauiWindowsProgramSource.cs"));
    var eventSource = File.ReadAllText(fixture);
    if (!uiCatalog.Contains("new AstNativeObjectSurface.Member(\"UIForm\", \"OnRightClick\", \"string\"", StringComparison.Ordinal) ||
        !uiCatalog.Contains("new AstNativeObjectSurface.Member(\"UIForm\", \"SetOnRightClick\", \"void\"", StringComparison.Ordinal) ||
        !compilerCatalog.Contains("Define(\"UIForm.OnRightClick\", \"property\", \"UIForm.OnRightClick As String\"", StringComparison.Ordinal) ||
        !compilerCatalog.Contains("Define(\"UIForm.SetOnRightClick\", \"method\", \"UIForm.SetOnRightClick(handlerName As Variant)\"", StringComparison.Ordinal) ||
        !sharedRuntime.Contains("public string OnRightClick { get => OnRightClickHandler; set => OnRightClickHandler = value ?? string.Empty; }", StringComparison.Ordinal) ||
        !sharedRuntime.Contains("field.OnRightClick.Length > 0 || OnRightClickHandler.Length > 0", StringComparison.Ordinal) ||
        !dispatcher.Contains("InvokeEventHandler(OnRightClickHandler, \"UIForm right-click event\", eventValue, [])", StringComparison.Ordinal) ||
        !desktopBridge.Contains("onRightClick = form.OnRightClickHandler", StringComparison.Ordinal) ||
        !mauiAdapter.Contains("form.OnRightClickHandler", StringComparison.Ordinal) ||
        !mauiHost.Contains("DispatchFormRightClick(name, request, editors, validationLabels, gridViews, buttons)", StringComparison.Ordinal) ||
        !eventSource.Contains("Dim form As New UIForm", StringComparison.Ordinal) ||
        !eventSource.Contains("Dim web As New UIWebView(\"web\")", StringComparison.Ordinal) ||
        !eventSource.Contains("Dim document As New UIDocumentViewer(\"document\")", StringComparison.Ordinal) ||
        !eventSource.Contains("Dim rich As New UIRichText(\"rich\")", StringComparison.Ordinal))
        throw new InvalidOperationException("UIForm.OnRightClick did not become a form-wide callback for all components and WebView/DocumentViewer/RichText.");
    Console.WriteLine("AST_UIFORM_GLOBAL_RIGHTCLICK_SOURCE_OK");
    var output = Path.Combine(Path.GetTempPath(), "xps-ui-event-applicability-" + Guid.NewGuid().ToString("N"));
    await AstCompiler.GenerateSourceAsync(fixture, output, RuntimeInformation.RuntimeIdentifier, allowDynamicMembers: false);
    Console.WriteLine("AST_UI_EVENT_APPLICABILITY_POSITIVE_OK");
    return;
}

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
if (args.Contains("--ui-grid-enabled-source-only"))
{
    var repoRoot = new DirectoryInfo(AppContext.BaseDirectory);
    while (repoRoot is not null && !Directory.Exists(Path.Combine(repoRoot.FullName, "src", "XPScript.Compiler"))) repoRoot = repoRoot.Parent;
    var root = repoRoot?.FullName ?? throw new InvalidOperationException("Repository root not found for UI grid enabled-state check.");
    var sharedRuntime = File.ReadAllText(Path.Combine(root, "src", "XPScript.Compiler", "UIExtensionRuntimeSource.cs"));
    var uiCatalog = File.ReadAllText(Path.Combine(root, "src", "XPScript.Compiler", "AstUiFormSupport.cs"));
    var desktopBridge = File.ReadAllText(Path.Combine(root, "src", "XPScript.Compiler", "UIExtensionDesktopRuntimeSource.cs"));
    var desktopHost = File.ReadAllText(Path.Combine(root, "src", "XPScript.UI.Desktop", "DesktopFormHost.cs"));
    var desktopDialogHost = File.ReadAllText(Path.Combine(root, "src", "XPScript.UI.Desktop", "DesktopDialogHost.cs"));
    var androidHost = File.ReadAllText(Path.Combine(root, "src", "XPScript.UI.Android", "AndroidFormHost.cs"));
    var androidCompilerHost = File.ReadAllText(Path.Combine(root, "src", "XPScript.Compiler", "AndroidUIHostSource.cs"));
    var gridEnabledFixture = File.ReadAllText(Path.Combine(root, "tests", "ast-compile-probe", "ui-grid-enabled-state.xps"));
    if (!androidCompilerHost.Contains("var choice = choices.FirstOrDefault(option => option.Value.Equals(text, StringComparison.Ordinal));", StringComparison.Ordinal) ||
        !androidCompilerHost.Contains("comboBox.Text = choice?.Text ?? text;", StringComparison.Ordinal))
        throw new InvalidOperationException("Android UIAutoComplete must map provider option values to display text.");
    if (!sharedRuntime.Contains("data-xps-own-enabled", StringComparison.Ordinal) ||
        !sharedRuntime.Contains("data-xps-own-visible", StringComparison.Ordinal) ||
        !sharedRuntime.Contains("if (!ancestor.Enabled) return true;", StringComparison.Ordinal))
        throw new InvalidOperationException("Web UIForm rendering no longer preserves component-owned enabled/visible state and disabled ancestor handling.");
    if (!desktopBridge.Contains("enabled = field.Enabled && IsEnabledByAncestors(field)", StringComparison.Ordinal) ||
        !desktopBridge.Contains("enabled = button.Enabled && IsEnabledByAncestors(button)", StringComparison.Ordinal) ||
        !desktopHost.Contains("IsEnabled = definition.Enabled", StringComparison.Ordinal))
        throw new InvalidOperationException("Desktop UIForm no longer serializes and applies inherited grid enabled state.");
    if (!desktopDialogHost.Contains("ShowOpenFilesDialog", StringComparison.Ordinal) ||
        !desktopDialogHost.Contains("AllowMultiple = multiple", StringComparison.Ordinal) ||
        !desktopHost.Contains("sourceField.Multiple", StringComparison.Ordinal) ||
        !desktopHost.Contains("base64 = Convert.ToBase64String(bytes)", StringComparison.Ordinal) ||
        !desktopHost.Contains("AcceptsDesktopFileSelection(sourceField, selectedPaths)", StringComparison.Ordinal) ||
        !desktopHost.Contains("Tag: JsonElement fileEventValue", StringComparison.Ordinal))
        throw new InvalidOperationException("Desktop UIFile picker must honor Multiple and Accept, enforce size, and retain Base64 JSON field values.");
    if (!androidHost.Contains("&& ancestorState.Enabled", StringComparison.Ordinal) ||
        !androidHost.Contains("&& ancestorState.Visible", StringComparison.Ordinal) ||
        !androidHost.Contains("visible &= !grid.TryGetProperty(\"visible\", out var visibleValue) || visibleValue.ValueKind != JsonValueKind.False", StringComparison.Ordinal) ||
        !androidCompilerHost.Contains("ancestorEnabled &= ancestorGrid.IsEnabled", StringComparison.Ordinal) ||
        !androidCompilerHost.Contains("ancestorVisible &= ancestorGrid.IsVisible", StringComparison.Ordinal) ||
        !androidCompilerHost.Contains("&& ancestorEnabled", StringComparison.Ordinal) ||
        !androidCompilerHost.Contains("&& ancestorVisible", StringComparison.Ordinal) ||
        !androidCompilerHost.Contains("&& ancestorVisible;", StringComparison.Ordinal))
        throw new InvalidOperationException("Android UIForm no longer combines child enabled settings with ancestor grid state.");
    if (!androidHost.Contains("field.TryGetProperty(\"selectedIndexes\"", StringComparison.Ordinal) ||
        !androidHost.Contains("value >= 0 && value < rows.Length", StringComparison.Ordinal) ||
        !androidHost.Contains("list.SelectedItems?.Add(index)", StringComparison.Ordinal) ||
        !androidHost.Contains("else if (validIndexes.Length > 0) list.SelectedIndex = validIndexes[0]", StringComparison.Ordinal))
        throw new InvalidOperationException("Android UIListView no longer restores bounded initial selected row indexes.");
    if (!sharedRuntime.Contains("data-xps-own-enabled", StringComparison.Ordinal) ||
        !sharedRuntime.Contains("function updateComponentState()", StringComparison.Ordinal) ||
        !sharedRuntime.Contains("data-xps-own-visible", StringComparison.Ordinal) ||
        !sharedRuntime.Contains("parent.dataset.xpsEnabled==='false'", StringComparison.Ordinal) ||
        !sharedRuntime.Contains("MutationObserver(updateComponentState)", StringComparison.Ordinal) ||
        !sharedRuntime.Contains("if(x.visible!==undefined)w.dataset.xpsOwnVisible=String(x.visible!==false)", StringComparison.Ordinal) ||
        !sharedRuntime.Contains("if(b.enabled!==undefined)e.dataset.xpsOwnEnabled=String(b.enabled!==false)", StringComparison.Ordinal))
        throw new InvalidOperationException("Web UIForm no longer recomputes child enabled/visible state from own state and ancestor grids after callback patches.");
    if (!gridEnabledFixture.Contains("amount.Enabled <> True Or amount.Visible <> True", StringComparison.Ordinal) ||
        !gridEnabledFixture.Contains("password.Enabled <> False Or password.Visible <> True", StringComparison.Ordinal) ||
        !gridEnabledFixture.Contains("save.Enabled <> False Or save.Visible <> True", StringComparison.Ordinal) ||
        !gridEnabledFixture.Contains("nested.Enabled <> True Or nested.Visible <> True", StringComparison.Ordinal) ||
        !gridEnabledFixture.Contains("UI_GRID_ENABLED_OWN_STATE_OK", StringComparison.Ordinal))
        throw new InvalidOperationException("UI grid enabled-state runtime fixture no longer asserts independent descendant Enabled/Visible properties.");
    foreach (var removedApi in new[] { "SetFieldGrid", "SetFieldRegion", "GridName", "SetImageSource", "SetImageAltText", "SetImageCertificateValidation", "SetFieldVisible", "SetOnChange", "SetOnChangeCallback", "SetOnPlay", "SetOnPause", "SetOnEnded", "SetOnError" })
        if (uiCatalog.Contains("\"" + removedApi + "\"", StringComparison.Ordinal))
            throw new InvalidOperationException($"The AST UI catalog reintroduced retired name-based member '{removedApi}'.");
    if (sharedRuntime.Contains("public void SetFieldPosition(", StringComparison.Ordinal))
        throw new InvalidOperationException("The shared UIForm runtime reintroduced retired name-based field positioning.");
    if (!sharedRuntime.Contains("grid.SetPosition(row, column, columnSpan, rowSpan)", StringComparison.Ordinal) ||
        !sharedRuntime.Contains("_component.Parent is XPScriptUIGrid grid && column + columnSpan - 1 > grid.Columns", StringComparison.Ordinal))
        throw new InvalidOperationException("UIGrid Position or parent ownership is no longer the shared layout source of truth.");
    var nestedGridRenderer = sharedRuntime.IndexOf("foreach (var grid in _grids.Values.Where(grid => grid.Parent is XPScriptUIGrid))", StringComparison.Ordinal);
    var nestedGridEnd = nestedGridRenderer < 0 ? -1 : sharedRuntime.IndexOf("foreach (var field in _fields)", nestedGridRenderer, StringComparison.Ordinal);
    var buttonRenderer = sharedRuntime.IndexOf("foreach (var button in _buttons)", StringComparison.Ordinal);
    var buttonRendererEnd = buttonRenderer < 0 ? -1 : sharedRuntime.IndexOf("if (_buttons.Count == 0)", buttonRenderer, StringComparison.Ordinal);
    var nestedGridBlock = nestedGridRenderer >= 0 && nestedGridEnd > nestedGridRenderer ? sharedRuntime[nestedGridRenderer..nestedGridEnd] : string.Empty;
    var buttonBlock = buttonRenderer >= 0 && buttonRendererEnd > buttonRenderer ? sharedRuntime[buttonRenderer..buttonRendererEnd] : string.Empty;
    var fieldRenderer = sharedRuntime.IndexOf("foreach (var field in _fields)", StringComparison.Ordinal);
    var buttonOwnVisibility = sharedRuntime.IndexOf("data-xps-own-visible", buttonRenderer, StringComparison.Ordinal);
    foreach (var positionAttribute in new[] { "data-layout-row", "data-layout-column", "data-column-span", "data-row-span" })
        if (!nestedGridBlock.Contains(positionAttribute, StringComparison.Ordinal) || !buttonBlock.Contains(positionAttribute, StringComparison.Ordinal))
            throw new InvalidOperationException($"Browser UIForm renderer does not serialize {positionAttribute} for nested grids and buttons.");
    if (!buttonBlock.Contains("data-xps-own-visible", StringComparison.Ordinal) || !buttonBlock.Contains("if (!button.Visible) html.Append(\" hidden\")", StringComparison.Ordinal) ||
        fieldRenderer < 0 || buttonOwnVisibility < buttonRenderer ||
        sharedRuntime.IndexOf("data-xps-own-visible", fieldRenderer, StringComparison.Ordinal) < fieldRenderer ||
        !sharedRuntime.Contains("node.hidden=!visible", StringComparison.Ordinal) ||
        !sharedRuntime.Contains("if(parent.hidden||parent.dataset.xpsVisible==='false')visible=false", StringComparison.Ordinal) ||
        !sharedRuntime.Contains("if(b.visible!==undefined)e.dataset.xpsOwnVisible=String(b.visible!==false)", StringComparison.Ordinal))
        throw new InvalidOperationException("Browser UIForm must retain hidden buttons in the DOM so callback state can reveal them later.");
    Console.WriteLine("AST_UI_GRID_ENABLED_INHERITANCE_SOURCE_OK");
    return;
}
if (args.Contains("--uiform-component-construction-only"))
{
    var probeRoot = new DirectoryInfo(AppContext.BaseDirectory);
    while (probeRoot is not null && !File.Exists(Path.Combine(probeRoot.FullName, "AstCompileProbe.csproj"))) probeRoot = probeRoot.Parent;
    var repo = probeRoot!.Parent!.Parent!;
    var optionFixture = Path.Combine(repo.FullName, "tests", "ast-compile-probe", "ui-component-options.xps");
    var optionOutput = Path.Combine(Path.GetTempPath(), "xps-ui-component-options-focused-" + Guid.NewGuid().ToString("N"));
    var optionSource = await AstCompiler.GenerateSourceAsync(optionFixture, optionOutput, RuntimeInformation.RuntimeIdentifier, allowDynamicMembers: false);
    await RunRoslynCompiler.CompileAsync(optionSource, optionOutput, true);
    var optionAssembly = Assembly.LoadFile(Path.Combine(optionOutput, "Generated.dll"));
    var optionProgram = optionAssembly.GetType("Program") ?? throw new InvalidOperationException("UI component options Program type missing.");
    optionProgram.GetMethod("Main")!.Invoke(null, null);
    if (optionProgram.GetField("OptionFixtureInsertedFocus", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)?.GetValue(null)?.ToString() != "focusInserted")
        throw new InvalidOperationException("UIForm.Insert did not place an equal-TabIndex field immediately after its anchor in focus traversal.");
    Console.WriteLine("AST_UIFORM_INSERT_EQUAL_TABINDEX_RUNTIME_OK");
    if (optionProgram.GetField("OptionFixtureButtonDefaultResult", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)?.GetValue(null)?.ToString() != "resultButton")
        throw new InvalidOperationException("UIButton.Result should default to its component ID.");
    if (optionProgram.GetField("OptionFixtureButtonResult", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)?.GetValue(null)?.ToString() != "appointment-saved")
        throw new InvalidOperationException("UIButton.Result did not retain its custom completion value.");
    Console.WriteLine("AST_UI_BUTTON_CUSTOM_RESULT_OK");
    if (Convert.ToInt32(optionProgram.GetField("OptionFixtureButtonTabIndex", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)?.GetValue(null), System.Globalization.CultureInfo.InvariantCulture) != 7 ||
        optionProgram.GetField("OptionFixtureButtonHotKey", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)?.GetValue(null)?.ToString() != "Ctrl+S")
        throw new InvalidOperationException("UIButton TabIndex and HotKey did not round-trip through the shared UIComponent properties.");
    Console.WriteLine("AST_UI_BUTTON_TABINDEX_HOTKEY_PROPERTIES_OK");
    var documentSource = optionProgram.GetField("OptionFixtureDocumentSource", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)?.GetValue(null)?.ToString();
    if (documentSource != "data:application/pdf;base64,JVBERi0x")
        throw new InvalidOperationException("UIDocumentViewer.Source did not preserve a PDF Byte() as a PDF data URL.");
    var documentHtml = optionProgram.GetField("OptionFixtureDocumentHtml", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)?.GetValue(null)?.ToString();
    if (documentHtml != "<html><meta charset='utf-8'><body>Résumé</body></html>")
        throw new InvalidOperationException("UIDocumentViewer.Html did not preserve the UTF-8 HTML string.");
    Console.WriteLine("AST_UIFORM_DOCUMENT_VIEWER_SOURCE_HTML_RUNTIME_OK");
    if (optionProgram.GetField("OptionFixturePreboundValue", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)?.GetValue(null)?.ToString() != "NO")
        throw new InvalidOperationException("UI component added after BindData did not hydrate its selected value.");
    Console.WriteLine("AST_UI_COMPONENT_PREBOUND_VALUE_OK");
    if (optionProgram.GetField("OptionFixtureReboundSingle", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)?.GetValue(null)?.ToString() != "Iceland")
        throw new InvalidOperationException("Existing single-choice component did not read the rebound JSON value.");
    var reboundMulti = optionProgram.GetField("OptionFixtureReboundMulti", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)?.GetValue(null)
        ?? throw new InvalidOperationException("Rebound multi-choice output is missing.");
    if ((int)reboundMulti.GetType().GetProperty("Count")!.GetValue(reboundMulti)! != 2 ||
        reboundMulti.GetType().GetMethod("Get")!.Invoke(reboundMulti, [0])?.ToString() != "NO" ||
        reboundMulti.GetType().GetMethod("Get")!.Invoke(reboundMulti, [1])?.ToString() != "SE")
        throw new InvalidOperationException("Existing multi-choice component did not read rebound JSON values.");
    Console.WriteLine("AST_UI_COMPONENT_REBOUND_VALUES_OK");
    if (optionProgram.GetField("OptionFixtureTextRebound", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)?.GetValue(null)?.ToString() != "rebound text")
        throw new InvalidOperationException("Existing text component did not read or persist rebound JSON data.");
    Console.WriteLine("AST_UI_COMPONENT_TEXT_JSON_PERSISTENCE_OK");
    if (optionProgram.GetField("OptionFixtureScalarJsonPersistence", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)?.GetValue(null) is not true)
        throw new InvalidOperationException("Checkbox and decimal components did not persist values to bound JSON data.");
    Console.WriteLine("AST_UI_COMPONENT_SCALAR_JSON_PERSISTENCE_OK");
    if (optionProgram.GetField("OptionFixtureDateTimeJsonPersistence", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)?.GetValue(null) is not true)
        throw new InvalidOperationException("DateTime component did not preserve typed values through bound JSON and rebinding.");
    Console.WriteLine("AST_UI_COMPONENT_DATETIME_JSON_PERSISTENCE_OK");
    if (optionProgram.GetField("OptionFixtureOptionsAttachReconciliation", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)?.GetValue(null) is not true ||
        optionProgram.GetField("OptionFixtureOptionsBindReconciliation", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)?.GetValue(null) is not true ||
        optionProgram.GetField("OptionFixtureMultiOptionsAttachReconciliation", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)?.GetValue(null) is not true ||
        optionProgram.GetField("OptionFixtureMultiOptionsBindReconciliation", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)?.GetValue(null) is not true ||
        optionProgram.GetField("OptionFixtureAddedOptionReconciliation", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)?.GetValue(null) is not true)
        throw new InvalidOperationException("Single- or multi-choice options were not reconciled for both component attachment and later form binding.");
    Console.WriteLine("AST_UI_COMPONENT_OPTIONS_LIFECYCLE_RECONCILIATION_OK");
    Console.WriteLine("AST_UI_COMPONENT_ADD_OPTION_RECONCILIATION_OK");
    Console.WriteLine("AST_UI_COMPONENT_ADD_OPTION_DUPLICATE_STABLE_OK");
    if (optionProgram.GetField("OptionFixtureAutoCompleteOptions", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)?.GetValue(null) is not true)
        throw new InvalidOperationException("UIAutoComplete AddOption overloads did not retain and return their expected option values.");
    Console.WriteLine("AST_UI_AUTOCOMPLETE_ADD_OPTION_OVERLOADS_OK");
    Console.WriteLine("AST_UI_COMPONENT_OPTIONS_REPLACEMENT_OK");
    var jsonSelectedValues = optionProgram.GetField("OptionFixtureJsonSelectedValues", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)?.GetValue(null)
        ?? throw new InvalidOperationException("UI component fixture did not retain XPJsonArray SelectedValues output.");
    if ((int)jsonSelectedValues.GetType().GetProperty("Count")!.GetValue(jsonSelectedValues)! != 2 ||
        jsonSelectedValues.GetType().GetMethod("Get")!.Invoke(jsonSelectedValues, [0])?.ToString() != "NO" ||
        jsonSelectedValues.GetType().GetMethod("Get")!.Invoke(jsonSelectedValues, [1])?.ToString() != "SE")
        throw new InvalidOperationException("UI component SelectedValues did not round-trip an XPJsonArray input.");
    foreach (var (fixtureName, expectedFirst, expectedSecond) in new[]
    {
        ("OptionFixtureValuesAlias", "SE", "NO"),
        ("OptionFixtureSetSelectedValues", "NO", "SE")
    })
    {
        var fixtureValues = optionProgram.GetField(fixtureName, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)?.GetValue(null)
            ?? throw new InvalidOperationException($"UI component fixture did not retain {fixtureName} output.");
        if ((int)fixtureValues.GetType().GetProperty("Count")!.GetValue(fixtureValues)! != 2 ||
            fixtureValues.GetType().GetMethod("Get")!.Invoke(fixtureValues, [0])?.ToString() != expectedFirst ||
            fixtureValues.GetType().GetMethod("Get")!.Invoke(fixtureValues, [1])?.ToString() != expectedSecond)
            throw new InvalidOperationException($"UI component {fixtureName} did not round-trip selected values.");
    }
    var singleValues = optionProgram.GetField("OptionFixtureSingleValues", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)?.GetValue(null)
        ?? throw new InvalidOperationException("Single-select Values fixture output is missing.");
    if ((int)singleValues.GetType().GetProperty("Count")!.GetValue(singleValues)! != 1 ||
        singleValues.GetType().GetMethod("Get")!.Invoke(singleValues, [0])?.ToString() != "SE" ||
        Convert.ToInt32(optionProgram.GetField("OptionFixtureSingleValuesError", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)?.GetValue(null), System.Globalization.CultureInfo.InvariantCulture) != 5)
        throw new InvalidOperationException("Single-select Values must accept one value and reject multiple values.");
    Console.WriteLine("AST_UI_COMPONENT_VALUES_ALIAS_OK");
    Console.WriteLine("AST_UI_COMPONENT_JSON_SELECTED_VALUES_OK");
    var valid = Path.Combine(repo.FullName, "tests", "ast-compile-probe", "ui-form-controls-next.xps");
    var validSource = File.ReadAllText(valid);
    if (!validSource.Contains("carousel.Source = Array(imageSource, carouselImage)", StringComparison.Ordinal) ||
        !validSource.Contains("carousel.SourceCount <> 2", StringComparison.Ordinal))
        throw new InvalidOperationException("The strict UI component fixture no longer exercises UICarousel XPImage source assignment and count.");
    Console.WriteLine("AST_UI_CAROUSEL_XPIMAGE_SOURCE_FIXTURE_OK");
    if (!validSource.Contains("Call scroll.Add(scrollChild)", StringComparison.Ordinal))
        throw new InvalidOperationException("The strict UI component fixture must attach a child to UIScrollView.");
    var desktopUiBridgeSource = File.ReadAllText(Path.Combine(repo.FullName, "src", "XPScript.Compiler", "UIExtensionDesktopRuntimeSource.cs"));
    var sharedUiRuntimeSource = File.ReadAllText(Path.Combine(repo.FullName, "src", "XPScript.Compiler", "UIExtensionRuntimeSource.cs"));
    var eventDispatcherSource = File.ReadAllText(Path.Combine(repo.FullName, "src", "XPScript.Compiler", "UIFormEventDispatcherPostProcessor.cs"));
    var desktopFormHostSource = File.ReadAllText(Path.Combine(repo.FullName, "src", "XPScript.UI.Desktop", "DesktopFormHost.cs"));
    var browserUiSource = File.ReadAllText(Path.Combine(repo.FullName, "src", "XPScript.Web.Compiler", "XpsBrowserWasmCompiler.cs"));
    var sharedWebUiSource = File.ReadAllText(Path.Combine(repo.FullName, "src", "XPScript.Compiler", "UIExtensionRuntimeSource.cs"));
    var uiCatalog = File.ReadAllText(Path.Combine(repo.FullName, "src", "XPScript.Compiler", "AstUiFormSupport.cs"));
    var browserActionStart = browserUiSource.IndexOf("actionResult=String(definition.result||definition.name||'Action')", StringComparison.Ordinal);
    var browserResultPublish = browserUiSource.IndexOf("publishResult(actionResult)", browserActionStart, StringComparison.Ordinal);
    if (!uiCatalog.Contains("new AstNativeObjectSurface.Member(\"UIButton\", \"Result\", \"string\"", StringComparison.Ordinal) ||
        !desktopUiBridgeSource.Contains("result = button.Result.Length > 0 ? button.Result : button.Name", StringComparison.Ordinal) ||
        !eventDispatcherSource.Contains("result = button.Result.Length > 0 ? button.Result : button.Name", StringComparison.Ordinal) ||
        !sharedUiRuntimeSource.Contains("var result = System.Net.WebUtility.HtmlEncode(button.Result.Length > 0 ? button.Result : button.Name)", StringComparison.Ordinal) ||
        browserActionStart < 0 || browserResultPublish <= browserActionStart ||
        !browserUiSource.Contains("const payload={result,values:collectValues()}", StringComparison.Ordinal))
        throw new InvalidOperationException("UIButton.Result must be exposed and preserved by desktop, Android, server web and Browser-WASM result paths.");
    Console.WriteLine("AST_UI_BUTTON_RESULT_CROSS_HOST_SERIALIZATION_OK");
    Console.WriteLine("AST_UI_BUTTON_RESULT_PUBLISH_ORDER_OK");
    if (!validSource.Contains("progress.Value = 0.65", StringComparison.Ordinal) ||
        !validSource.Contains("indeterminate.IsIndeterminate = True", StringComparison.Ordinal) ||
        !validSource.Contains("activity.IsRunning = False", StringComparison.Ordinal) ||
        !validSource.Contains("runningActivity.IsRunning = True", StringComparison.Ordinal) ||
        !desktopUiBridgeSource.Contains("progressValue = field.Type == \"ProgressBar\" ? (double?)field.Value : null", StringComparison.Ordinal) ||
        !desktopUiBridgeSource.Contains("progressIndeterminate = field.Type == \"ProgressBar\" ? (bool?)field.IsIndeterminate : null", StringComparison.Ordinal) ||
        !desktopUiBridgeSource.Contains("activityRunning = field.Type == \"ActivityIndicator\" ? (bool?)field.IsRunning : null", StringComparison.Ordinal) ||
        !browserUiSource.Contains("if(type==='progressbar'){const e=document.createElement('progress')", StringComparison.Ordinal) ||
        !browserUiSource.Contains("if(type==='activityindicator'){const e=document.createElement('span')", StringComparison.Ordinal) ||
        !browserUiSource.Contains("prefers-reduced-motion:reduce", StringComparison.Ordinal))
        throw new InvalidOperationException("ProgressBar and ActivityIndicator initial state is not represented in desktop and Browser-WASM hosts.");
    Console.WriteLine("AST_UI_PROGRESS_ACTIVITY_HOST_STATE_OK");
    if (!desktopUiBridgeSource.Contains("parentId = field.Parent?.Id ?? string.Empty", StringComparison.Ordinal) ||
        !desktopFormHostSource.Contains("if (field.ParentId.Length > 0 && containerContents.TryGetValue(field.ParentId, out var parentContent))", StringComparison.Ordinal) ||
        !desktopFormHostSource.Contains("private static ScrollViewer CreateScrollContainer()", StringComparison.Ordinal) ||
        !desktopFormHostSource.Contains("ScrollViewer { Content: StackPanel panel } => panel", StringComparison.Ordinal) ||
        !browserUiSource.Contains("type==='scrollview'", StringComparison.Ordinal) ||
        !browserUiSource.Contains("componentContainers.get(String(field.parentId||''))", StringComparison.Ordinal))
        throw new InvalidOperationException("UIScrollView child parent identity is not serialized and attached by desktop and Browser-WASM hosts.");
    Console.WriteLine("AST_UI_SCROLLVIEW_CHILD_HOST_WIRING_OK");
    if (!browserUiSource.Contains("if(dom==='contextmenu'&&handler)event.preventDefault();", StringComparison.Ordinal) ||
        !sharedWebUiSource.Contains("if(type==='contextmenu'&&target.closest('tr[data-row-index]'))", StringComparison.Ordinal) ||
        !sharedWebUiSource.Contains("if(name&&ev[name+'|rowrightclick'])e.preventDefault();", StringComparison.Ordinal))
        throw new InvalidOperationException("Browser and server-rendered UIListView right-click handlers must cancel the context menu synchronously before async dispatch or disabled-state checks.");
    Console.WriteLine("AST_UI_LISTVIEW_CONTEXT_MENU_SYNCHRONOUS_CANCEL_OK");
    var androidContainerHost = File.ReadAllText(Path.Combine(repo.FullName, "src", "XPScript.Compiler", "AndroidUIHostSource.cs"));
    var browserCompilerHost = File.ReadAllText(Path.Combine(repo.FullName, "src", "XPScript.Web.Compiler", "XpsBrowserWasmCompiler.cs"));
    if (!uiCatalog.Contains("new AstNativeObjectSurface.Member(\"UIComponent\", \"Padding\", \"double\"", StringComparison.Ordinal) ||
        !uiCatalog.Contains("new AstNativeObjectSurface.Member(\"UIComponent\", \"Background\", \"string\"", StringComparison.Ordinal) ||
        !desktopUiBridgeSource.Contains("padding = field.Padding, background = field.Background", StringComparison.Ordinal) ||
        !desktopFormHostSource.Contains("Padding = new Thickness(field.Padding > 0 ? field.Padding : 8)", StringComparison.Ordinal) ||
        !desktopFormHostSource.Contains("Background = TryParseBrush(field.Background)", StringComparison.Ordinal) ||
        !androidContainerHost.Contains("var padding = ReadNumber(field, \"padding\", 12)", StringComparison.Ordinal) ||
        !androidContainerHost.Contains("Background = TryParseBrush(field.TryGetProperty(\"background\"", StringComparison.Ordinal) ||
        !sharedUiRuntimeSource.Contains("BuildWebContainerStyle(field)", StringComparison.Ordinal) ||
        !browserCompilerHost.Contains("e.style.padding=field.padding!=null?String(field.padding)+'px'", StringComparison.Ordinal) ||
        !browserCompilerHost.Contains("if(field.background)e.style.backgroundColor=String(field.background)", StringComparison.Ordinal))
        throw new InvalidOperationException("UIComponent Padding/Background must be exposed and rendered by desktop, Android, server-web and Browser-WASM UIForm containers.");
    Console.WriteLine("AST_UI_COMPONENT_CONTAINER_APPEARANCE_HOSTS_OK");
    if (!androidContainerHost.Contains("MaxHeight = 320", StringComparison.Ordinal) ||
        !sharedUiRuntimeSource.Contains("max-height:320px;overflow:auto;", StringComparison.Ordinal) ||
        !browserCompilerHost.Contains("e.style.maxHeight='20rem';e.style.overflow='auto';", StringComparison.Ordinal))
        throw new InvalidOperationException("Explicit ScrollView bounds must be 320px (20rem) on Android, server web and Browser-WASM.");
    Console.WriteLine("AST_UI_SCROLLVIEW_CROSS_HOST_BOUNDS_OK");
    if (!uiCatalog.Contains("\"XPScriptUIComponent[]\" => \"UIComponent()\"", StringComparison.Ordinal))
        throw new InvalidOperationException("UIComponent.Children is not mapped to an indexable public XPscript component array.");
    Console.WriteLine("AST_UI_COMPONENT_CHILDREN_ARRAY_TYPE_OK");
    var sharedUiRuntime = File.ReadAllText(Path.Combine(repo.FullName, "src", "XPScript.Compiler", "UIExtensionRuntimeSource.cs"));
    if (!sharedUiRuntime.Contains("parent.classList.contains('xpscript-uiform-grid')||parent.classList.contains('xpscript-uiform-container')", StringComparison.Ordinal) ||
        !sharedUiRuntime.Contains("parent.dataset.xpsOwnEnabled==='false'", StringComparison.Ordinal) ||
        !sharedUiRuntime.Contains("parent.dataset.xpsOwnVisible==='false'", StringComparison.Ordinal) ||
        !sharedUiRuntime.Contains("querySelectorAll('.xpscript-uiform-grid,.xpscript-uiform-container')", StringComparison.Ordinal))
        throw new InvalidOperationException("Server-web UIForm state propagation must include nested Card, Panel and ScrollView ancestors and observe their state changes.");
    Console.WriteLine("AST_UI_SERVER_CONTAINER_STATE_INHERITANCE_OK");
    var desktopButtonBridgeSource = File.ReadAllText(Path.Combine(repo.FullName, "src", "XPScript.Compiler", "UIExtensionDesktopRuntimeSource.cs"));
    var browserUiHost = File.ReadAllText(Path.Combine(repo.FullName, "src", "XPScript.UI.Browser", "BrowserRichMediaHost.cs"));
    var astCompilerSource = File.ReadAllText(Path.Combine(repo.FullName, "src", "XPScript.Compiler", "AstCompiler.cs"));
    if (!sharedUiRuntime.Contains("static partial void EncodeImageSource(object? value, ref string? source)", StringComparison.Ordinal) ||
        !sharedUiRuntime.Contains("if (source is null) EncodeImageSource(value, ref source)", StringComparison.Ordinal) ||
        !astCompilerSource.Contains("if (value is XPImage image)", StringComparison.Ordinal) ||
        !astCompilerSource.Contains("source = \"data:image/png;base64,\" + Convert.ToBase64String(image.ToBytes(\"png\"))", StringComparison.Ordinal) ||
        !uiCatalog.Contains("new AstNativeObjectSurface.Member(\"UIImage\", \"Source\", \"object\"", StringComparison.Ordinal) ||
        !desktopButtonBridgeSource.Contains("imageSource = field.ImageSource", StringComparison.Ordinal) ||
        !browserUiHost.Contains("Read(field, \"imageSource\")", StringComparison.Ordinal))
        throw new InvalidOperationException("UIImage XPImage source is not encoded and transported to each UI renderer.");
    Console.WriteLine("AST_UI_IMAGE_XPIMAGE_SOURCE_SURFACE_OK");
    var invalid = Path.Combine(repo.FullName, "tests", "ast-compile-probe", "ui-form-legacy-factory-negative.xps");
    var legacyType = Path.Combine(repo.FullName, "tests", "ast-compile-probe", "ui-form-legacy-type-negative.xps");
    var legacyPosition = Path.Combine(repo.FullName, "tests", "ast-compile-probe", "ui-form-legacy-field-position-negative.xps");
    var legacyRefresh = Path.Combine(repo.FullName, "tests", "ast-compile-probe", "ui-form-legacy-refresh-negative.xps");
    var legacyActiveTab = Path.Combine(repo.FullName, "tests", "ast-compile-probe", "ui-form-legacy-active-tab-negative.xps");
    var legacyAddTab = Path.Combine(repo.FullName, "tests", "ast-compile-probe", "ui-form-legacy-add-tab-negative.xps");
    var legacySetFieldValue = Path.Combine(repo.FullName, "tests", "ast-compile-probe", "ui-form-legacy-set-field-value-negative.xps");
    var legacyGridColumns = Path.Combine(repo.FullName, "tests", "ast-compile-probe", "ui-form-legacy-grid-columns-negative.xps");
    var legacyRegexValidation = Path.Combine(repo.FullName, "tests", "ast-compile-probe", "ui-form-legacy-regex-validation-negative.xps");
    var legacySetLength = Path.Combine(repo.FullName, "tests", "ast-compile-probe", "ui-form-legacy-set-length-negative.xps");
    var legacySetRequired = Path.Combine(repo.FullName, "tests", "ast-compile-probe", "ui-form-legacy-set-required-negative.xps");
    var standaloneListDialog = Path.Combine(repo.FullName, "tests", "ast-compile-probe", "ui-list-view-standalone-dialog-negative.xps");
    foreach (var sample in new[] { "ui-list-view-core.xps", "ui-list-view-events.xps", "ui-list-view-web.xps", "ui-list-view-desktop.xps" })
    {
        var samplePath = Path.Combine(repo.FullName, "samples", sample);
        await AstCompiler.GenerateSourceAsync(samplePath, Path.Combine(Path.GetTempPath(), "xps-ui-list-sample-" + Guid.NewGuid().ToString("N")), allowDynamicMembers: false);
    }
    try
    {
        await AstCompiler.GenerateSourceAsync(standaloneListDialog, Path.Combine(Path.GetTempPath(), "xps-ui-list-standalone-" + Guid.NewGuid().ToString("N")), allowDynamicMembers: false);
        throw new InvalidOperationException("UIListView.ShowDialog was accepted by strict AST binding.");
    }
    catch (CompilerException ex) when (ex.DiagnosticCode == CompilerDiagnosticCodes.UnknownMember)
    {
        Console.WriteLine("AST_UI_LISTVIEW_STANDALONE_DIALOG_REJECTED");
    }
    var listViewSupportSource = File.ReadAllText(Path.Combine(repo.FullName, "src", "XPScript.Compiler", "AstUiListViewSupport.cs"));
    foreach (var removedMember in new[] { "SetOnSelectCallback", "SetOnDoubleClickCallback", "AddRowButton", "AddRowNavigationButton", "ClearRowActions", "RemoveSelectedRow" })
        if (listViewSupportSource.Contains("\"" + removedMember + "\"", StringComparison.Ordinal))
            throw new InvalidOperationException($"Unsupported standalone UIListView member '{removedMember}' remains in the strict AST declarations.");
    Console.WriteLine("AST_UI_LISTVIEW_RUNTIME_SURFACE_MATCH_OK");
    var uiSizingCatalog = File.ReadAllText(Path.Combine(repo.FullName, "src", "XPScript.Compiler", "AstUiFormSupport.cs"));
    if (!uiSizingCatalog.Contains("new AstNativeObjectSurface.Member(componentType, \"Width\", \"double?\", [], [], false, true, true)", StringComparison.Ordinal) ||
        !uiSizingCatalog.Contains("new AstNativeObjectSurface.Member(componentType, \"Height\", \"double?\", [], [], false, true, true)", StringComparison.Ordinal))
        throw new InvalidOperationException("Width and Height must be exposed as shared sizing properties for every constructible UI component.");
    Console.WriteLine("AST_UI_COMPONENT_SIZING_SURFACE_OK");
    var uiFocusCatalog = File.ReadAllText(Path.Combine(repo.FullName, "src", "XPScript.Compiler", "AstUiFormSupport.cs"));
    var uiFocusDesktopBridge = File.ReadAllText(Path.Combine(repo.FullName, "src", "XPScript.Compiler", "UIExtensionDesktopRuntimeSource.cs"));
    var desktopHost = File.ReadAllText(Path.Combine(repo.FullName, "src", "XPScript.UI.Desktop", "DesktopFormHost.cs"));
    if (!uiFocusCatalog.Contains("new AstNativeObjectSurface.Member(\"UIComponent\", \"TabIndex\", \"int\"", StringComparison.Ordinal) ||
        !uiFocusCatalog.Contains("new AstNativeObjectSurface.Member(\"UIComponent\", \"HotKey\", \"string\"", StringComparison.Ordinal) ||
        !uiFocusDesktopBridge.Contains("tabIndex = button.TabIndex, hotKey = button.HotKey", StringComparison.Ordinal) ||
        !desktopHost.Contains("if (definition.TabIndex is int tabIndex) button.TabIndex = tabIndex;", StringComparison.Ordinal) ||
        !desktopHost.Contains("window.AddHandler(InputElement.KeyDownEvent", StringComparison.Ordinal) ||
        !desktopHost.Contains("args.KeyModifiers == expected", StringComparison.Ordinal))
        throw new InvalidOperationException("Shared UIComponent TabIndex or desktop UIButton HotKey is missing from compiler surface, serialized request, or desktop host.");
    Console.WriteLine("AST_UI_COMPONENT_TABINDEX_DESKTOP_BUTTON_HOTKEY_OK");
    var typedTabs = Path.Combine(repo.FullName, "tests", "ast-compile-probe", "ui-tab-container-typed.xps");
    var tabContainer = Path.Combine(repo.FullName, "samples", "ui-container-layout-properties.xps");
    await AstCompiler.GenerateSourceAsync(valid, Path.Combine(Path.GetTempPath(), "xps-ui-components-" + Guid.NewGuid().ToString("N")), allowDynamicMembers: false);
    var typedTabsOutput = Path.Combine(Path.GetTempPath(), "xps-ui-typed-tabs-" + Guid.NewGuid().ToString("N"));
    var typedTabsSource = await AstCompiler.GenerateSourceAsync(typedTabs, typedTabsOutput, RuntimeInformation.RuntimeIdentifier, allowDynamicMembers: false);
    var uiCatalogSource = File.ReadAllText(Path.Combine(repo.FullName, "src", "XPScript.Compiler", "AstUiFormSupport.cs"));
    if (!uiCatalogSource.Contains("new AstNativeObjectSurface.Member(\"UITabContainer\", \"VisibleTab\", \"string\", [], [], false, true, false)", StringComparison.Ordinal))
        throw new InvalidOperationException("UITabContainer.VisibleTab should be read-only; use SetVisibleTab(name) to change it.");
    if (!typedTabsSource.Contains("public XPScriptUITabContainer AddTabContainer(object? name)", StringComparison.Ordinal) ||
        !typedTabsSource.Contains("public void SetVisibleTab(object? name)", StringComparison.Ordinal))
        throw new InvalidOperationException("Generated UIForm runtime is missing the component-owned tab container API.");
    await RunRoslynCompiler.CompileAsync(typedTabsSource, typedTabsOutput, true);
    await AstCompiler.GenerateSourceAsync(tabContainer, Path.Combine(Path.GetTempPath(), "xps-ui-tabs-" + Guid.NewGuid().ToString("N")));
    try
    {
        await AstCompiler.GenerateSourceAsync(invalid, Path.Combine(Path.GetTempPath(), "xps-ui-legacy-factory-" + Guid.NewGuid().ToString("N")), allowDynamicMembers: false);
        throw new InvalidOperationException("UIForm.AddTextField was accepted by strict AST binding.");
    }
    catch (CompilerException ex) when (ex.DiagnosticCode == CompilerDiagnosticCodes.UnknownMember)
    {
        Console.WriteLine("AST_UIFORM_LEGACY_FACTORY_REJECTED");
    }
    try
    {
        await AstCompiler.GenerateSourceAsync(legacyType, Path.Combine(Path.GetTempPath(), "xps-ui-legacy-type-" + Guid.NewGuid().ToString("N")), allowDynamicMembers: false);
        throw new InvalidOperationException("UIFormField was accepted by strict AST binding.");
    }
    catch (CompilerException ex) when (ex.DiagnosticCode == CompilerDiagnosticCodes.UnknownSymbol)
    {
        Console.WriteLine("AST_UIFORMFIELD_LEGACY_TYPE_REJECTED");
    }
    foreach (var (fixture, label) in new[] { (legacyPosition, "position"), (legacyRefresh, "refresh"), (legacyActiveTab, "active-tab"), (legacyAddTab, "add-tab"), (legacySetFieldValue, "set-field-value"), (legacyGridColumns, "grid-columns"), (legacyRegexValidation, "regex_validation"), (legacySetLength, "set_length"), (legacySetRequired, "set_required") })
    {
        try
        {
            await AstCompiler.GenerateSourceAsync(fixture,
                Path.Combine(Path.GetTempPath(), "xps-ui-legacy-name-setter-" + Guid.NewGuid().ToString("N")),
                allowDynamicMembers: false);
            throw new InvalidOperationException($"UIForm name-targeted {label} setter was accepted by strict AST binding.");
        }
        catch (CompilerException ex) when (ex.DiagnosticCode == CompilerDiagnosticCodes.UnknownMember)
        {
            Console.WriteLine("AST_UIFORM_LEGACY_" + label.ToUpperInvariant() + "_REJECTED");
        }
    }
    Console.WriteLine("AST_UIFORM_COMPONENT_CONSTRUCTION_OK");
    return;
}
if (args.Contains("--ui-direct-button-samples-only"))
{
    var probeRoot = new DirectoryInfo(AppContext.BaseDirectory);
    while (probeRoot is not null && !File.Exists(Path.Combine(probeRoot.FullName, "AstCompileProbe.csproj"))) probeRoot = probeRoot.Parent;
    var repo = probeRoot!.Parent!.Parent!;
    foreach (var sample in new[] { Path.Combine("tests", "ast-compile-probe", "ui-direct-button-events.xps") })
    {
        var samplePath = Path.Combine(repo.FullName, sample);
        await AstCompiler.GenerateSourceAsync(samplePath,
            Path.Combine(Path.GetTempPath(), "xps-ui-direct-button-" + Guid.NewGuid().ToString("N")),
            runtimeIdentifier: RuntimeInformation.RuntimeIdentifier,
            allowDynamicMembers: false);
        await AstCompiler.GenerateSourceAsync(samplePath,
            Path.Combine(Path.GetTempPath(), "xps-ui-direct-button-wasm-" + Guid.NewGuid().ToString("N")),
            runtimeIdentifier: "browser-wasm",
            allowDynamicMembers: false);
        await AstCompiler.GenerateSourceAsync(samplePath,
            Path.Combine(Path.GetTempPath(), "xps-ui-direct-button-web-" + Guid.NewGuid().ToString("N")),
            runtimeIdentifier: "webiis",
            allowDynamicMembers: false);
        Console.WriteLine("AST_UI_DIRECT_BUTTON_SAMPLE_OK=" + Path.GetFileName(sample));
    }
    return;
}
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
if (args.Contains("--browser-wasm-carousel-event-source-only"))
{
    var repoRoot = new DirectoryInfo(AppContext.BaseDirectory);
    while (repoRoot is not null && !Directory.Exists(Path.Combine(repoRoot.FullName, "src", "XPScript.Web.Compiler"))) repoRoot = repoRoot.Parent;
    var root = repoRoot?.FullName ?? throw new InvalidOperationException("Repository root not found for Browser-WASM carousel event check.");
    var browserSource = File.ReadAllText(Path.Combine(root, "src", "XPScript.Web.Compiler", "XpsBrowserWasmCompiler.cs"));
    foreach (var contract in new[]
    {
        "const previous=index;",
        "if(index!==previous&&(field.onChangeHandler||field.onChange)&&typeof eventDispatcher==='function')",
        "void eventDispatcher('change:'+String(field.name||''),String(index));"
    })
        if (!browserSource.Contains(contract, StringComparison.Ordinal))
            throw new InvalidOperationException("Browser-WASM UICarousel change event contract is missing: " + contract);
    Console.WriteLine("BROWSER_WASM_CAROUSEL_CHANGE_EVENT_SOURCE_OK");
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
    if (args.Contains("--ui-list-view-events-only")) { await RunListEventsAsync(); return; }
    if (args.Contains("--ui-checkbox-switch-web-only")) { await RunCheckBoxSwitchWebAsync(); return; }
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
    if (args.Contains("--ui-component-events-only")) { await RunListEventsAsync(); return; }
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

static async Task RunCheckBoxSwitchWebAsync()
{
    var probeRoot = new DirectoryInfo(AppContext.BaseDirectory);
    while (probeRoot is not null && !File.Exists(Path.Combine(probeRoot.FullName, "AstCompileProbe.csproj"))) probeRoot = probeRoot.Parent;
    var fixturePath = Path.Combine(probeRoot!.FullName, "ui-list-view-event-dispatch.xps");
    var outputPath = Path.Combine(Path.GetTempPath(), "xps-ui-check-switch-web-" + Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(outputPath);
    try
    {
        var source = await AstCompiler.GenerateSourceAsync(fixturePath, outputPath, RuntimeInformation.RuntimeIdentifier);
        await RunRoslynCompiler.CompileAsync(source, outputPath, true);
        var assembly = Assembly.LoadFile(Path.Combine(outputPath, "Generated.dll"));
        var program = assembly.GetType("Program") ?? throw new InvalidOperationException("UI checkbox/switch probe Program type missing.");
        program.GetMethod("Main")!.Invoke(null, null);
        object CurrentForm() => program.GetField("CurrentForm", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)?.GetValue(null)
            ?? throw new InvalidOperationException("UI checkbox/switch probe form was not created.");
        string ModuleString(string name) => program.GetField(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)?.GetValue(null)?.ToString() ?? string.Empty;
        var form = CurrentForm();
        var render = form.GetType().GetMethod("RenderWebForm", BindingFlags.Instance | BindingFlags.NonPublic, null, Type.EmptyTypes, null)
            ?? throw new InvalidOperationException("UIForm web renderer was not found.");
        var html = render.Invoke(form, null)?.ToString() ?? string.Empty;
        if (!html.Contains("id=\"xps_enabledCheck\" name=\"enabledCheck\" value=\"1\"", StringComparison.Ordinal) ||
            !html.Contains("id=\"xps_alertsSwitch\" name=\"alertsSwitch\" value=\"1\"", StringComparison.Ordinal) ||
            !html.Contains("enabledCheck|change", StringComparison.Ordinal) || !html.Contains("alertsSwitch|change", StringComparison.Ordinal))
            throw new InvalidOperationException("Server-rendered UIForm checkbox/switch markup or event route is missing.");
        var dispatch = form.GetType().GetMethod("DispatchRegisteredEvent", BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw new InvalidOperationException("UIForm event dispatcher was not installed.");
        var checkResponse = dispatch.Invoke(form, ["change:enabledCheck", "1"])?.ToString() ?? "{}";
        var switchResponse = dispatch.Invoke(form, ["change:alertsSwitch", "true"])?.ToString() ?? "{}";
        static string? StateValue(string response, string name)
        {
            using var state = System.Text.Json.JsonDocument.Parse(response);
            return state.RootElement.GetProperty("fields").EnumerateArray()
                .Single(field => field.GetProperty("name").GetString() == name).GetProperty("value").GetString();
        }
        if (StateValue(checkResponse, "enabledCheck") != "True" || StateValue(switchResponse, "alertsSwitch") != "True" ||
            ModuleString("CheckBoxEventType") != "onchange" || ModuleString("SwitchEventType") != "onchange" ||
            ModuleString("CheckBoxEventValue") != "True" || ModuleString("SwitchEventValue") != "True")
            throw new InvalidOperationException("UIForm checkbox/switch submission or callback did not preserve boolean values.");
        _ = dispatch.Invoke(form, ["change:enabledCheck", ""]);
        if (!Equals(form.GetType().GetMethod("GetFieldValue")!.Invoke(form, ["enabledCheck"]), false))
            throw new InvalidOperationException("Unchecked checkbox submission did not persist false.");
        Console.WriteLine("AST_UI_WEB_CHECKBOX_SWITCH_BOOL_STATE_OK");
    }
    finally
    {
        try { Directory.Delete(outputPath, recursive: true); } catch { }
    }
}
static async Task RunListEventsAsync()
{
var listEventFixtureRoot = new DirectoryInfo(AppContext.BaseDirectory);
while (listEventFixtureRoot is not null && !File.Exists(Path.Combine(listEventFixtureRoot.FullName, "AstCompileProbe.csproj"))) listEventFixtureRoot = listEventFixtureRoot.Parent;
var listEventFixture = Path.Combine((listEventFixtureRoot ?? throw new InvalidOperationException("AST probe fixture directory not found.")).FullName, "ui-list-view-event-dispatch.xps");
listEventFixture = Path.GetFullPath(listEventFixture);
var listEventOutput = Path.Combine(Path.GetTempPath(), "xpscript-ui-list-event-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(listEventOutput);
try
{
    var captured = await XPScript.Compiler.AstCompiler.GenerateSourceAsync(listEventFixture, listEventOutput, RuntimeInformation.RuntimeIdentifier);
    await XPScript.Compiler.RunRoslynCompiler.CompileAsync(captured, listEventOutput, true);
    var listAssembly = Assembly.LoadFile(Path.Combine(listEventOutput, "Generated.dll"));
    var listProgram = listAssembly.GetType("Program") ?? throw new InvalidOperationException("UIListView AST Program type missing.");
    listProgram.GetMethod("Main")!.Invoke(null, null);
    string ModuleString(string name) => listProgram.GetField(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)?.GetValue(null)?.ToString() ?? string.Empty;
    if (ModuleString("RefreshTarget") != "cityRegion" || ModuleString("RefreshHandlerName") != "RefreshCities" || ModuleString("CityRegion") != "cityRegion")
        throw new InvalidOperationException("UI component region or refresh metadata was not preserved by the AST runtime.");
    var reactiveForm = (object)(listProgram.GetField("CurrentForm", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)?.GetValue(null)
        ?? throw new InvalidOperationException("UIForm component was not populated."));
    var dispatchReactive = reactiveForm.GetType().GetMethod("DispatchRegisteredEvent", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
        ?? throw new InvalidOperationException("UIForm event dispatcher was not installed.");
    var reactiveResponse = dispatchReactive.Invoke(reactiveForm, ["change:countryForRefresh", ""])?.ToString()
        ?? throw new InvalidOperationException("UIForm reactive event did not return action state.");
    using (var reactiveState = System.Text.Json.JsonDocument.Parse(reactiveResponse))
    {
        var refreshRegions = reactiveState.RootElement.GetProperty("refreshRegions");
        if (refreshRegions.GetArrayLength() != 1 || refreshRegions[0].GetString() != "cityRegion")
            throw new InvalidOperationException("UIForm reactive change event did not request its configured target region.");
    }
    var currentList = listProgram.GetField("CurrentList", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)?.GetValue(null)
        ?? throw new InvalidOperationException("UIListView AST module field was not populated.");
    var currentForm = listProgram.GetField("CurrentForm", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)?.GetValue(null)
        ?? throw new InvalidOperationException("UIForm component was not populated.");
    var renderWebForm = currentForm.GetType().GetMethod("RenderWebForm", BindingFlags.Instance | BindingFlags.NonPublic, null, Type.EmptyTypes, null)
        ?? throw new InvalidOperationException("UIForm web renderer was not found.");
    var listHtml = renderWebForm.Invoke(currentForm, null)?.ToString() ?? string.Empty;
    if (!listHtml.Contains("data-xps-read-only=\"true\"", StringComparison.Ordinal) ||
        !listHtml.Contains("name=\"eventChoices\" value=\"SCI\" disabled", StringComparison.Ordinal) ||
        !listHtml.Contains("readOnly&&!textEditable", StringComparison.Ordinal) ||
        !listHtml.Contains("w.dataset.xpsReadOnly=String(x.readOnly===true)", StringComparison.Ordinal))
        throw new InvalidOperationException("Server-rendered read-only choice controls were not disabled or callback read-only state was not emitted.");
    Console.WriteLine("AST_UI_WEB_READONLY_STATE_OK");
    if (!listHtml.Contains("data-sortable=\"true\"", StringComparison.Ordinal) ||
        !listHtml.Contains("data-filter-enabled=\"true\"", StringComparison.Ordinal) ||
        !listHtml.Contains("data-listview-filter=\"customers\"", StringComparison.Ordinal) ||
        !listHtml.Contains("data-listview-sort=\"id\"", StringComparison.Ordinal) ||
        !listHtml.Contains("data-listview-sort=\"name\"", StringComparison.Ordinal))
        throw new InvalidOperationException("UIListView sortable/filter settings were not rendered as interactive web controls.");
    if (!listHtml.Contains("customers|rowclick", StringComparison.Ordinal) ||
        !listHtml.Contains("customers|rowdoubleclick", StringComparison.Ordinal) ||
        !listHtml.Contains("customers|rowrightclick", StringComparison.Ordinal) ||
        !listHtml.Contains("clickedIndex:Number(row.dataset.rowIndex),selectedIndexes:indexes", StringComparison.Ordinal))
        throw new InvalidOperationException("Server-rendered UIListView pointer event map or clicked/selected row payload was not emitted.");
    Console.WriteLine("AST_UI_SERVER_LISTVIEW_POINTER_ROUTE_OK");
    var clickButtonResponse = dispatchReactive.Invoke(currentForm, ["click:save", "{}"])?.ToString()
        ?? throw new InvalidOperationException("Component UIButton click event did not return action state.");
    var buttonEventType = listProgram.GetField("ButtonEventType", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)?.GetValue(null)?.ToString();
    var buttonEventId = listProgram.GetField("ButtonEventId", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)?.GetValue(null)?.ToString();
    if (buttonEventType != "onclick" || buttonEventId != "save")
        throw new InvalidOperationException($"Component UIButton click event returned '{buttonEventType}|{buttonEventId}'.");
    _ = dispatchReactive.Invoke(currentForm,
        ["keydown:save", "{\"key\":\"k\",\"code\":\"KeyK\",\"altKey\":false,\"ctrlKey\":true,\"shiftKey\":false,\"metaKey\":false}"]);
    string ModuleValue(string name) => listProgram.GetField(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)?.GetValue(null)?.ToString() ?? string.Empty;
    if (ModuleValue("ButtonKeyEventType") != "onkeydown" || ModuleValue("ButtonKeyEventId") != "save" ||
        ModuleValue("ButtonKey") != "k" || ModuleValue("ButtonKeyCode") != "KeyK" ||
        ModuleValue("ButtonKeyCtrl") != "True" || ModuleValue("ButtonKeyAlt") != "False" ||
        ModuleValue("ButtonKeyShift") != "False" || ModuleValue("ButtonKeyMeta") != "False")
        throw new InvalidOperationException("UIEventObject browser key payload mismatch: " + string.Join("|", new[] { "ButtonKeyEventType", "ButtonKeyEventId", "ButtonKey", "ButtonKeyCode", "ButtonKeyCtrl", "ButtonKeyAlt", "ButtonKeyShift", "ButtonKeyMeta" }.Select(ModuleValue)));
    using (var buttonActionState = System.Text.Json.JsonDocument.Parse(clickButtonResponse))
    {
        var savedButton = buttonActionState.RootElement.GetProperty("buttons").EnumerateArray().Single(button => button.GetProperty("name").GetString() == "save");
        if (savedButton.GetProperty("onClick").GetString() != "OnSaveClick")
            throw new InvalidOperationException("Component UIButton click handler was not retained in the action state.");
    }
        var constructFixture = Path.Combine(listEventFixtureRoot!.FullName, "ui-grid-enabled-state.xps");
    constructFixture = Path.GetFullPath(constructFixture);
    var constructOutput = Path.Combine(Path.GetTempPath(), "xpscript-ui-grid-enabled-" + Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(constructOutput);
    try
    {
        var constructSource = await XPScript.Compiler.AstCompiler.GenerateSourceAsync(constructFixture, constructOutput, RuntimeInformation.RuntimeIdentifier);
        await XPScript.Compiler.RunRoslynCompiler.CompileAsync(constructSource, constructOutput, true);
        var constructAssembly = Assembly.LoadFile(Path.Combine(constructOutput, "Generated.dll"));
        var constructProgram = constructAssembly.GetType("Program") ?? throw new InvalidOperationException("UI component construction Program type missing.");
        constructProgram.GetMethod("Main")!.Invoke(null, null);
        _ = constructProgram.GetField("CurrentForm", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)?.GetValue(null)
            ?? throw new InvalidOperationException("UI component construction form was not populated.");
        object Current(string name) => constructProgram.GetField(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)?.GetValue(null)
            ?? throw new InvalidOperationException($"UI component construction value {name} was not populated.");
        var grid = Current("CurrentGrid");
        var amount = Current("CurrentAmount");
        var password = Current("CurrentPassword");
        var email = Current("CurrentEmail");
        var saveButton = Current("CurrentSave");
        var nestedGrid = Current("CurrentNestedGrid");
    var openGrid = Current("CurrentOpenGrid");
        var webForm = Current("CurrentForm");
        var render = webForm.GetType().GetMethod("RenderWebForm", BindingFlags.Instance | BindingFlags.NonPublic, null, Type.EmptyTypes, null)!;
        var html = (string)render.Invoke(webForm, null)!;
    if (!html.Contains("parent.classList.contains('xpscript-uiform-grid')||parent.classList.contains('xpscript-uiform-container')", StringComparison.Ordinal) ||
        !html.Contains("parent.dataset.xpsOwnEnabled==='false'", StringComparison.Ordinal) ||
        !html.Contains("parent.dataset.xpsOwnVisible==='false'", StringComparison.Ordinal) ||
        !html.Contains("querySelectorAll('.xpscript-uiform-grid,.xpscript-uiform-container')", StringComparison.Ordinal))
        throw new InvalidOperationException("Emitted server-web UIForm state propagation must include nested Card, Panel and ScrollView ancestors and observe their state changes.");
    Console.WriteLine("AST_UI_SERVER_CONTAINER_STATE_INHERITANCE_OK");
        var progressFixture = Path.Combine(listEventFixtureRoot!.FullName, "ui-progress-activity-server-render.xps");
        var progressOutput = Path.Combine(Path.GetTempPath(), "xpscript-ui-progress-server-" + Guid.NewGuid().ToString("N"));
        var progressSource = await XPScript.Compiler.AstCompiler.GenerateSourceAsync(progressFixture, progressOutput, RuntimeInformation.RuntimeIdentifier);
        await XPScript.Compiler.RunRoslynCompiler.CompileAsync(progressSource, progressOutput, true);
        var progressAssembly = Assembly.LoadFile(Path.Combine(progressOutput, "Generated.dll"));
        var progressProgram = progressAssembly.GetType("Program") ?? throw new InvalidOperationException("UI progress/activity AST Program type missing.");
        progressProgram.GetMethod("Main")!.Invoke(null, null);
        var progressForm = progressProgram.GetField("CurrentProgressForm", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)?.GetValue(null)
            ?? throw new InvalidOperationException("UI progress/activity form fixture was not populated.");
        var progressRender = progressForm.GetType().GetMethod("RenderWebForm", BindingFlags.Instance | BindingFlags.NonPublic, null, Type.EmptyTypes, null)
            ?? throw new InvalidOperationException("UI progress/activity web renderer was not found.");
        var progressHtml = progressRender.Invoke(progressForm, null)?.ToString() ?? string.Empty;
        if (!progressHtml.Contains("<progress id=\"xps_progress\"", StringComparison.Ordinal) ||
            !progressHtml.Contains("aria-label=\"Progress\"", StringComparison.Ordinal) ||
            !progressHtml.Contains("value=\"0.65\"", StringComparison.Ordinal) ||
            !progressHtml.Contains("<progress id=\"xps_indeterminate\"", StringComparison.Ordinal) ||
            progressHtml.Contains("<progress id=\"xps_indeterminate\" class=\"xpscript-uiform-progress\" max=\"1\" aria-label=\"Loading\" aria-valuetext=\"0%\" value=", StringComparison.Ordinal) ||
            !progressHtml.Contains("role=\"progressbar\" aria-label=\"Activity\" aria-valuetext=\"Not running\" aria-busy=\"false\"", StringComparison.Ordinal) ||
            !progressHtml.Contains("role=\"progressbar\" aria-label=\"Saving\" aria-valuetext=\"In progress\" aria-busy=\"true\"", StringComparison.Ordinal) ||
            !progressHtml.Contains("prefers-reduced-motion:reduce", StringComparison.Ordinal))
            throw new InvalidOperationException("Server-web ProgressBar or ActivityIndicator did not render initial value, accessible state, or reduced-motion styling.");
        Console.WriteLine("AST_UI_SERVER_PROGRESS_ACTIVITY_RENDER_OK");
        var registeredGrid = webForm.GetType().GetMethod("GetComponentById")!.Invoke(webForm, ["nested"]);
        if (!ReferenceEquals(registeredGrid, nestedGrid)) throw new InvalidOperationException("A nested grid moved into a parent grid disappeared from the component registry.");
        if (!html.Contains("data-component-id=\"nested\" data-parent-id=\"details\"", StringComparison.Ordinal) ||
            !html.Contains("if(target)target.appendChild(child)", StringComparison.Ordinal) ||
            !html.Contains("data-layout-row=\"3\" data-layout-column=\"1\"", StringComparison.Ordinal) ||
            !html.Contains("data-layout-row=\"3\"", StringComparison.Ordinal) || !html.Contains("data-layout-column=\"1\"", StringComparison.Ordinal) ||
            !html.Contains("data-xps-button=\"save\"", StringComparison.Ordinal) || !html.Contains("data-layout-row=\"2\"", StringComparison.Ordinal))
            throw new InvalidOperationException("Server web grid lost nested grid or button settings.");
        Console.WriteLine("AST_UI_WEB_GRID_STATE_OK");
        var amountPosition = amount.GetType().GetProperty("Position")!.GetValue(amount)!;
        if ((int)amountPosition.GetType().GetProperty("Row")!.GetValue(amountPosition)! != 1 ||
            (int)amountPosition.GetType().GetProperty("Column")!.GetValue(amountPosition)! != 1 ||
            (int)amountPosition.GetType().GetProperty("ColumnSpan")!.GetValue(amountPosition)! != 1 ||
            (int)amountPosition.GetType().GetProperty("RowSpan")!.GetValue(amountPosition)! != 2)
            throw new InvalidOperationException("UI component Position properties did not retain the configured row, column and spans.");
        bool IsEffectivelyEnabled(object component)
        {
            if (!(bool)component.GetType().GetProperty("Enabled")!.GetValue(component)!) return false;
            var parentProperty = component.GetType().GetProperty("Parent", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
                ?? throw new InvalidOperationException("UI component parent property was not found.");
            for (var parent = parentProperty.GetValue(component); parent is not null; parent = parentProperty.GetValue(parent))
                if (!(bool)parent.GetType().GetProperty("Enabled")!.GetValue(parent)!) return false;
            return true;
        }
        if (IsEffectivelyEnabled(amount) || IsEffectivelyEnabled(email) || IsEffectivelyEnabled(saveButton) || IsEffectivelyEnabled(password))
            throw new InvalidOperationException("A disabled grid did not disable all child controls through its hierarchy.");
        foreach (var component in new[] { amount, password, email, saveButton })
        {
            var ownEnabled = component.GetType().GetProperty("Enabled")!;
            var original = (bool)ownEnabled.GetValue(component)!;
            grid.GetType().GetProperty("Enabled")!.SetValue(grid, true);
            if (IsEffectivelyEnabled(component) != original)
                throw new InvalidOperationException("Enabling a parent grid did not restore the component's own Enabled setting.");
            grid.GetType().GetProperty("Enabled")!.SetValue(grid, false);
            if (IsEffectivelyEnabled(component) || (bool)ownEnabled.GetValue(component)! != original)
                throw new InvalidOperationException("Disabling a parent grid changed the component's own Enabled setting.");
        }
        grid.GetType().GetProperty("Enabled")!.SetValue(grid, true);
        var nestedParentProperty = nestedGrid.GetType().GetProperty("Parent")!;
        if (!ReferenceEquals(nestedParentProperty.GetValue(nestedGrid), grid) || !IsEffectivelyEnabled(email) || IsEffectivelyEnabled(saveButton))
            throw new InvalidOperationException("Moving the nested grid under an enabled parent did not restore effective child state.");
        openGrid.GetType().GetMethod("Add")!.Invoke(openGrid, [nestedGrid]);
        if (!ReferenceEquals(nestedParentProperty.GetValue(nestedGrid), openGrid) || !IsEffectivelyEnabled(email) || IsEffectivelyEnabled(saveButton))
            throw new InvalidOperationException("Moving the nested grid under another enabled parent changed child effective state.");
        grid.GetType().GetProperty("Enabled")!.SetValue(grid, false);
        grid.GetType().GetMethod("Add")!.Invoke(grid, [nestedGrid]);
        if (!ReferenceEquals(nestedParentProperty.GetValue(nestedGrid), grid) || IsEffectivelyEnabled(email) || IsEffectivelyEnabled(saveButton))
            throw new InvalidOperationException("Moving the nested grid back under a disabled parent did not disable descendants.");
        nestedParentProperty.SetValue(nestedGrid, null);
        if (grid.GetType().GetMethod("Add")!.Invoke(grid, [nestedGrid]) is not true || !ReferenceEquals(nestedParentProperty.GetValue(nestedGrid), grid))
            throw new InvalidOperationException("Add did not attach a detached nested grid and return true.");
        nestedParentProperty.SetValue(nestedGrid, null);
        if (grid.GetType().GetMethod("Insert")!.Invoke(grid, ["missing-component-id", nestedGrid]) is not false || nestedParentProperty.GetValue(nestedGrid) is not null)
            throw new InvalidOperationException("Insert after a missing component should return false and leave the component detached.");
        grid.GetType().GetProperty("Enabled")!.SetValue(grid, true);
        if (!IsEffectivelyEnabled(amount) || !IsEffectivelyEnabled(email) || IsEffectivelyEnabled(saveButton) ||
            !(bool)amount.GetType().GetProperty("Enabled")!.GetValue(amount)! ||
            (bool)password.GetType().GetProperty("Enabled")!.GetValue(password)! ||
            (bool)saveButton.GetType().GetProperty("Enabled")!.GetValue(saveButton)! ||
            !(bool)email.GetType().GetProperty("Enabled")!.GetValue(email)!)
            throw new InvalidOperationException("Re-enabling a grid did not restore individually enabled children and preserve disabled children.");
        Console.WriteLine("AST_UI_GRID_PARENT_STATE_RUNTIME_OK");
        Console.WriteLine("AST_UI_COMPONENT_ADD_INSERT_OWNERSHIP_RUNTIME_OK");
    }
    finally
    {
        try { Directory.Delete(constructOutput, true); } catch { }
    }
    foreach (var (fieldName, expected) in new[] { ("OptionValue", "SE"), ("OptionText", "Sweden label,NO,DK"), ("OptionJsonValue", "SE"), ("OptionsCleared", "True"), ("OptionsBeforeAddCleared", "True"), ("OptionsAfterAddCleared", "True"), ("SelectedValuesResult", "SE,NO") })
    {
        var actual = listProgram.GetField(fieldName, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)?.GetValue(null)?.ToString();
        if (actual != expected) throw new InvalidOperationException($"Choice option fixture {fieldName} expected '{expected}', got '{actual}'.");
    }
    var componentAssembly = currentForm.GetType().Assembly;
    var uiFieldType = componentAssembly.GetType("XPScriptUIField") ?? throw new InvalidOperationException("UI field runtime type missing.");
    var lookup = Activator.CreateInstance(uiFieldType, BindingFlags.Instance | BindingFlags.NonPublic, null,
        ["lookup", "Lookup", "LookupField"], null)
        ?? throw new InvalidOperationException("Lookup field could not be created for the ClearOptions regression.");
    var remoteOptions = (System.Collections.IList)lookup.GetType().GetProperty("RemoteOptions")!.GetValue(lookup)!;
    remoteOptions.Add(Activator.CreateInstance(remoteOptions.GetType().GetGenericArguments()[0], "one", "One"));
    lookup.GetType().GetMethod("ClearOptions")!.Invoke(lookup, null);
    var lookupOptions = lookup.GetType().GetMethod("GetOptionsList")!.Invoke(lookup, null) as Array;
    var lookupJson = lookup.GetType().GetMethod("GetOptionsJson")!.Invoke(lookup, null)!;
    if (remoteOptions.Count != 0 || lookupOptions?.Length != 0 || (int)lookupJson.GetType().GetProperty("Count")!.GetValue(lookupJson)! != 0)
        throw new InvalidOperationException("ClearOptions did not remove lookup options from the renderer-facing collection.");
    var optionData = currentForm.GetType().GetProperty("Data")!.GetValue(currentForm)!;
    var getDataValue = optionData.GetType().GetMethod("Get")!;
    var getFieldValue = currentForm.GetType().GetMethod("GetFieldValue")!;
    if (getFieldValue.Invoke(currentForm, ["country"])?.ToString() != "SE" || getFieldValue.Invoke(currentForm, ["area"])?.ToString() != string.Empty ||
        getDataValue.Invoke(optionData, ["country"])?.ToString() != "SE" || getDataValue.Invoke(optionData, ["area"])?.ToString() != string.Empty)
        throw new InvalidOperationException("Choice controls did not store their selected option value.");
    var selectedRegions = getDataValue.Invoke(optionData, ["regions"]);
    var selectedFieldValues = getFieldValue.Invoke(currentForm, ["regions"]);
    var selectedValueCount = (int)(selectedRegions?.GetType().GetProperty("Count")?.GetValue(selectedRegions) ?? -1);
    var selectedValueFirst = selectedRegions?.GetType().GetMethod("Get")?.Invoke(selectedRegions, [0])?.ToString();
    var selectedValueSecond = selectedRegions?.GetType().GetMethod("Get")?.Invoke(selectedRegions, [1])?.ToString();
    var fieldValueCount = (int)(selectedFieldValues?.GetType().GetProperty("Count")?.GetValue(selectedFieldValues) ?? -1);
    var fieldValueFirst = selectedFieldValues?.GetType().GetMethod("Get")?.Invoke(selectedFieldValues, [0])?.ToString();
    var fieldValueSecond = selectedFieldValues?.GetType().GetMethod("Get")?.Invoke(selectedFieldValues, [1])?.ToString();
    if (selectedValueCount != 2 || selectedValueFirst != "SE" || selectedValueSecond != "NO" ||
        fieldValueCount != 2 || fieldValueFirst != "SE" || fieldValueSecond != "NO")
        throw new InvalidOperationException($"UI component SelectedValues assignment did not normalize and persist multiple option values; form data={selectedValueCount}:{selectedValueFirst},{selectedValueSecond}; field={fieldValueCount}:{fieldValueFirst},{fieldValueSecond}.");
    var dispatch = currentForm.GetType().GetMethod("DispatchRegisteredEvent", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
        ?? throw new InvalidOperationException("UIForm event dispatcher was not installed.");
    _ = dispatch.Invoke(currentForm, ["change:country", "SE"]);
    if (listProgram.GetField("ChoiceChangeEventType", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)?.GetValue(null)?.ToString() != "onchange" ||
        listProgram.GetField("ChoiceChangeEventId", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)?.GetValue(null)?.ToString() != "country" ||
        listProgram.GetField("ChoiceChangeEventValue", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)?.GetValue(null)?.ToString() != "SE")
        throw new InvalidOperationException("Choice component OnChange did not dispatch the normalized UIEventObject value and component ID.");
    Console.WriteLine("AST_UI_CHOICE_ONCHANGE_EVENT_OK");
    _ = dispatch.Invoke(currentForm, ["change:eventChoices", "SCI\u001fART"]);
    var choiceGroupValue = listProgram.GetField("ChoiceGroupEventObject", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)?.GetValue(null);
    var choiceGroupValues = choiceGroupValue as Array;
    var choiceGroupEventValueType = listProgram.GetField("ChoiceGroupEventValue", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)?.GetValue(null)?.ToString();
    var choiceGroupValueCount = Convert.ToInt32(listProgram.GetField("ChoiceGroupValueCount", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)?.GetValue(null));
    var choiceGroupFirstRead = listProgram.GetField("ChoiceGroupFirstValue", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)?.GetValue(null)?.ToString();
    var choiceGroupSecondRead = listProgram.GetField("ChoiceGroupSecondValue", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)?.GetValue(null)?.ToString();
    var choiceGroupFirst = choiceGroupValues?.Length > 0 ? choiceGroupValues.GetValue(0)?.ToString() : "<missing>";
    var choiceGroupSecond = choiceGroupValues?.Length > 1 ? choiceGroupValues.GetValue(1)?.ToString() : "<missing>";
    if (choiceGroupEventValueType != "ARRAY" || choiceGroupValues?.Length != 2 || choiceGroupFirst != "SCI" || choiceGroupSecond != "ART" || choiceGroupValueCount != 2 || choiceGroupFirstRead != "SCI" || choiceGroupSecondRead != "ART")
        throw new InvalidOperationException($"Multi-value UIEventObject.EventValue mismatch: type={choiceGroupEventValueType}, clrType={choiceGroupValue?.GetType().FullName}, values={choiceGroupFirst},{choiceGroupSecond}.");
    Console.WriteLine("AST_UI_CHOICE_GROUP_EVENT_VALUES_OK");
    _ = dispatch.Invoke(currentForm, ["change:eventArea", "South"]);
    if (listProgram.GetField("ListBoxEventType", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)?.GetValue(null)?.ToString() != "onchange" ||
        listProgram.GetField("ListBoxEventId", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)?.GetValue(null)?.ToString() != "eventArea" ||
        listProgram.GetField("ListBoxEventValue", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)?.GetValue(null)?.ToString() != "South")
        throw new InvalidOperationException("UIListBox.OnChange did not dispatch the selected value and component ID.");
    _ = dispatch.Invoke(currentForm, ["change:eventRadio", "Large"]);
    if (listProgram.GetField("RadioEventType", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)?.GetValue(null)?.ToString() != "onchange" ||
        listProgram.GetField("RadioEventId", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)?.GetValue(null)?.ToString() != "eventRadio" ||
        listProgram.GetField("RadioEventValue", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)?.GetValue(null)?.ToString() != "Large")
        throw new InvalidOperationException("UIRadioButton.OnChange did not dispatch the selected value and component ID.");
    Console.WriteLine("AST_UI_LISTBOX_RADIO_ONCHANGE_OK");
    var mediaField = currentForm.GetType().GetField("_fields", BindingFlags.NonPublic | BindingFlags.Instance)?.GetValue(currentForm) as System.Collections.IEnumerable;
    var audioField = mediaField?.Cast<object>().Single(field => field.GetType().GetProperty("Name")?.GetValue(field)?.ToString() == "audio");
    if (audioField is null) throw new InvalidOperationException("UIAudio field was not available for playback-state verification.");
    foreach (var eventName in new[] { "play", "pause", "ended", "error" })
    {
        _ = dispatch.Invoke(currentForm, [eventName + ":audio", "{\"position\":1234,\"duration\":8765,\"isPlaying\":true}"]);
        var mediaEventValue = listProgram.GetField("MediaEventValue", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)?.GetValue(null)?.ToString();
        using var mediaPayload = System.Text.Json.JsonDocument.Parse(mediaEventValue ?? "{}");
        if (listProgram.GetField("MediaEventType", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)?.GetValue(null)?.ToString() != "on" + eventName ||
            listProgram.GetField("MediaEventId", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)?.GetValue(null)?.ToString() != "audio" ||
            mediaPayload.RootElement.GetProperty("position").GetInt64() != 1234 ||
            mediaPayload.RootElement.GetProperty("duration").GetInt64() != 8765 ||
            Convert.ToInt64(audioField.GetType().GetProperty("PlaybackPosition")?.GetValue(audioField)) != 1234 ||
            Convert.ToInt64(audioField.GetType().GetProperty("Duration")?.GetValue(audioField)) != 8765)
            throw new InvalidOperationException($"UIAudio {eventName} event did not preserve the event type and component ID.");
    }
    Console.WriteLine("AST_UI_MEDIA_EVENT_OBJECT_OK");
    foreach (var eventName in new[] { "click", "doubleclick", "rightclick" })
    {
        dispatch.Invoke(currentForm, [eventName + ":customers", "{\"clickedIndex\":1,\"selectedIndexes\":[0,1]}"]);
        var type = listProgram.GetField("CallbackType", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)?.GetValue(null)?.ToString();
        var id = listProgram.GetField("CallbackId", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)?.GetValue(null)?.ToString();
        var value = listProgram.GetField("CallbackValue", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)?.GetValue(null)?.ToString();
        var selectedNames = listProgram.GetField("SelectedNames", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)?.GetValue(null)?.ToString();
        var storedRows = getDataValue.Invoke(optionData, ["customers"]);
        var storedRowCount = (int)(storedRows?.GetType().GetProperty("Count")?.GetValue(storedRows) ?? 0);
        var storedRow = storedRows?.GetType().GetMethod("Get")?.Invoke(storedRows, [0]);
        var storedSecondRow = storedRows?.GetType().GetMethod("Get")?.Invoke(storedRows, [1]);
        var storedFirstName = storedRow?.GetType().GetMethod("Get")?.Invoke(storedRow, ["name"])?.ToString();
        var storedSecondName = storedSecondRow?.GetType().GetMethod("Get")?.Invoke(storedSecondRow, ["name"])?.ToString();
        var selectedCount = (int)(currentList.GetType().GetProperty("SelectedCount")?.GetValue(currentList) ?? 0);
        if (type != "on" + eventName || id != "customers" || value != "Grace" || selectedNames != "Ada,Grace")
            throw new InvalidOperationException($"UIListView {eventName} callback returned '{type}|{id}|{value}'.");
        if (storedRowCount != 2 || storedFirstName != "Ada" || storedSecondName != "Grace" || selectedCount != 2)
            throw new InvalidOperationException($"UIListView {eventName} selection was not persisted; form data rows={storedRowCount} ({storedFirstName},{storedSecondName}), selected rows={selectedCount}.");
    }
    dispatch.Invoke(currentForm, ["rightclick:customers", "{\"clickedIndex\":-1,\"selectedIndexes\":[0,1]}"]);
    var noRowEventWasEmpty = listProgram.GetField("LastListEventWasEmpty", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)?.GetValue(null) is true;
    var noRowSelectedNames = listProgram.GetField("SelectedNames", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)?.GetValue(null)?.ToString();
    if (!noRowEventWasEmpty || noRowSelectedNames != "Ada,Grace")
        throw new InvalidOperationException("UIListView pointer event without a hit row must keep EventValue empty and preserve SelectedItems.");
    Console.WriteLine("AST_UI_LISTVIEW_NO_ROW_CLICK_PRESERVED_OK");
    dispatch.Invoke(currentForm, ["click:customers", "{\"clickedIndex\":0,\"selectedIndexes\":[1]}"]);
    var clickedRow = listProgram.GetField("CallbackValue", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)?.GetValue(null)?.ToString();
    var selectedAfterToggle = (int)(currentList.GetType().GetProperty("SelectedCount")?.GetValue(currentList) ?? 0);
    if (clickedRow != "Ada" || selectedAfterToggle != 1)
        throw new InvalidOperationException($"UIListView deselected-row click lost its clicked item or selection state: clicked={clickedRow}, selected={selectedAfterToggle}.");
    Console.WriteLine("AST_UI_LISTVIEW_CLICKED_ROW_PRESERVED_OK");
    var previousClickType = listProgram.GetField("CallbackType", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)?.GetValue(null)?.ToString();
    var previousClickValue = listProgram.GetField("CallbackValue", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)?.GetValue(null)?.ToString();
    dispatch.Invoke(currentForm, ["selection:customers", "{\"clickedIndex\":-1,\"selectedIndexes\":[1]}"]);
    var selectionOnlyNames = listProgram.GetField("SelectedNames", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)?.GetValue(null)?.ToString();
    if (selectionOnlyNames != "Grace" ||
        listProgram.GetField("CallbackType", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)?.GetValue(null)?.ToString() != previousClickType ||
        listProgram.GetField("CallbackValue", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)?.GetValue(null)?.ToString() != previousClickValue)
        throw new InvalidOperationException("UIListView selection-only event must update selected rows without invoking a pointer handler.");
    Console.WriteLine("AST_UI_LISTVIEW_SELECTION_ONLY_NO_POINTER_CALLBACK_OK");
    Console.WriteLine("AST_UI_OPTIONS_CLEAR_OK");
    _ = dispatch.Invoke(currentForm, ["focus:customers", ""]);
    _ = dispatch.Invoke(currentForm, ["keydown:customers", "{\"key\":\"k\",\"code\":\"KeyK\",\"ctrlKey\":true}"]);
    string ListModuleValue(string name) => listProgram.GetField(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)?.GetValue(null)?.ToString() ?? string.Empty;
    if (ListModuleValue("ListFocusEventType") != "onfocus" || ListModuleValue("ListFocusEventId") != "customers" ||
        ListModuleValue("ListKeyEventType") != "onkeydown" || ListModuleValue("ListKeyEventId") != "customers" ||
        ListModuleValue("ListKeyEventValue") != "k|KeyK|True")
        throw new InvalidOperationException("UIListView focus/key events did not preserve the normalized UIEventObject payload.");
    Console.WriteLine("AST_UI_LISTVIEW_FOCUS_KEY_EVENTS_OK");
    if (listProgram.GetField("ListSelectionSyncOk", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)?.GetValue(null) is not true)
        throw new InvalidOperationException("UIListView selection reset fixture did not complete.");
    var syncRows = getDataValue.Invoke(optionData, ["selectionSync"]);
    var syncRowCount = (int)(syncRows?.GetType().GetProperty("Count")?.GetValue(syncRows) ?? -1);
    if (syncRowCount != 0)
        throw new InvalidOperationException($"UIListView ClearSelection, single-select reduction, or data replacement left {syncRowCount} stale rows in UIForm.Data.");
    Console.WriteLine("AST_UI_LISTVIEW_SELECTION_DATA_SYNC_OK");
    Console.WriteLine("AST_UI_LIST_VIEW_EVENT_DISPATCH_OK");
    var fileChangeFixture = Path.Combine(listEventFixtureRoot!.FullName, "ui-file-change-event.xps");
    var fileChangeOutput = Path.Combine(Path.GetTempPath(), "xps-ui-file-change-event-" + Guid.NewGuid().ToString("N"));
    var fileChangeGenerated = await XPScript.Compiler.AstCompiler.GenerateSourceAsync(fileChangeFixture,
        fileChangeOutput, RuntimeInformation.RuntimeIdentifier, allowDynamicMembers: false);
    await RunRoslynCompiler.CompileAsync(fileChangeGenerated, fileChangeOutput, true);
    Console.WriteLine("AST_UI_FILE_CHANGE_EVENT_COMPILES_OK");
}
finally
{
    try { Directory.Delete(listEventOutput, recursive: true); } catch { }
}


}

await RunListEventsAsync();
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
