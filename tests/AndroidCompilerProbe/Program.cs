using System.Reflection;
using XPScript.Compiler;

foreach (var runtime in new[] { "android-arm64", "android-x64" })
    if (!CompilerDriver.SupportedRuntimes.Contains(runtime, StringComparer.OrdinalIgnoreCase))
        throw new Exception(runtime + " is not a supported compiler target.");

var type = typeof(CompilerDriver);
var method = type.GetMethod("BuildGeneratedProject", BindingFlags.NonPublic | BindingFlags.Static)
    ?? throw new Exception("BuildGeneratedProject was not found.");
var stagedType = type.GetNestedType("StagedManagedReference", BindingFlags.NonPublic)
    ?? throw new Exception("StagedManagedReference was not found.");
var emptyReferences = Array.CreateInstance(stagedType, 0);
var project = (string)(method.Invoke(null, new object?[] { "android-arm64", false, emptyReferences, false, false, "AndroidSmoke" })
    ?? throw new Exception("Android project generation returned null."));

if (!project.Contains("CA1416", StringComparison.Ordinal) || !project.Contains("NU1608", StringComparison.Ordinal))
    throw new Exception("Generated Android projects must suppress CA1416 and the documented Media3 NU1608 dependency conflict.");

foreach (var expected in new[] { "<TargetFramework>net10.0-android</TargetFramework>", "<SupportedOSPlatformVersion>30.0</SupportedOSPlatformVersion>", "<RuntimeIdentifier>android-arm64</RuntimeIdentifier>", "<AndroidPackageFormat>apk</AndroidPackageFormat>", "<ApplicationId>eu.xpscript.app</ApplicationId>" })
    if (!project.Contains(expected, StringComparison.Ordinal))
        throw new Exception("Android generated project is missing: " + expected);


var addAndroidUiDependencies = type.GetMethod("AddAndroidUIFormDependencies", BindingFlags.NonPublic | BindingFlags.Static)
    ?? throw new Exception("AddAndroidUIFormDependencies was not found.");
var uiProject = (string)(addAndroidUiDependencies.Invoke(null, new object?[] { project })
    ?? throw new Exception("Android UIForm project dependency generation returned null."));
if (!uiProject.Contains("<CopyLocalLockFileAssemblies>false</CopyLocalLockFileAssemblies>", StringComparison.Ordinal))
    throw new Exception("Android UIForm generated project must disable CopyLocalLockFileAssemblies to avoid duplicate AndroidX bindings.");
if (uiProject.Contains("<CopyLocalLockFileAssemblies>true</CopyLocalLockFileAssemblies>", StringComparison.Ordinal))
    throw new Exception("Android UIForm generated project still enables CopyLocalLockFileAssemblies.");
if (!uiProject.Contains("<PackageReference Include=\"Avalonia\" Version=\"12.1.4\" />", StringComparison.Ordinal))
    throw new Exception("Android UIForm generated project must match the working Avalonia Android dependency graph.");

if (uiProject.Contains("<SelfContained>", StringComparison.Ordinal))
    throw new Exception("Android UIForm generated project must not override Avalonia Android SelfContained behavior.");
if (uiProject.Contains("<UseAppHost>", StringComparison.Ordinal))
    throw new Exception("Android UIForm generated project must not enable desktop app-host generation.");

foreach (var expected in new[]
{
    "<PackageReference Include=\"Avalonia.Android\" Version=\"12.1.4\" />",
    "<PackageReference Include=\"Avalonia.Themes.Fluent\" Version=\"12.1.4\" />",
    "<PackageReference Include=\"Xamarin.AndroidX.Camera.Core\" Version=\"1.4.2.1\" />",
    "<PackageReference Include=\"Xamarin.AndroidX.Camera.Camera2\" Version=\"1.4.2.1\" />",
    "<PackageReference Include=\"Xamarin.AndroidX.Camera.View\" Version=\"1.4.2.1\" />",
    "<PackageReference Include=\"Xamarin.AndroidX.Lifecycle.LiveData.Core\" Version=\"2.10.0.2\" />"
})
{
    if (!uiProject.Contains(expected, StringComparison.Ordinal))
        throw new Exception("Android UIForm generated project is missing: " + expected);
}

var androidHostType = type.Assembly.GetType("XPScript.Compiler.AndroidHostSource", throwOnError: true)!;
var androidHostCode = (string)(androidHostType.GetField("Code", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)?.GetRawConstantValue()
    ?? throw new Exception("AndroidHostSource.Code was not found."));
foreach (var expected in new[] { "Intent?.GetBooleanExtra(\"xpscript.appdebug\", false)", "System.Environment.SetEnvironmentVariable(\"XPSCRIPT_APPDEBUG\", \"1\")" })
    if (!androidHostCode.Contains(expected, StringComparison.Ordinal))
        throw new Exception("Android headless Application.Debug launch routing is missing: " + expected);

var uiHostType = type.Assembly.GetType("XPScript.Compiler.AndroidUIHostSource", throwOnError: true)!;
var uiHostCode = (string)(uiHostType.GetField("Code", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)?.GetRawConstantValue()
    ?? throw new Exception("AndroidUIHostSource.Code was not found."));
foreach (var expected in new[]
{
    "Intent?.GetBooleanExtra(\"xpscript.appdebug\", false)",
    "System.Environment.SetEnvironmentVariable(\"XPSCRIPT_APPDEBUG\", \"1\")",
    "public sealed class App : Avalonia.Application",
    "public const bool Enabled = __XPSCRIPT_ANDROID_DEBUG__;",
    "XPSCRIPT-DEBUG-DUMP=",
    "if (AndroidDebugMode.Enabled)",
    "public class AndroidApp : AvaloniaAndroidApplication<App>",
    "global::Android.Runtime.JniHandleOwnership",
    "new Avalonia.Controls.CheckBox()",
    "new Avalonia.Controls.ToggleSwitch()",
    "Avalonia.Layout.Orientation.Horizontal",
    "new Avalonia.Controls.Button",
    "var labelBlock = new TextBlock { Text = label };",
    "fieldContainer.Children.Add(labelBlock);",
    "Control editor = type switch",
    "\"TextArea\" => new TextBox { AcceptsReturn = true, MinHeight = 120, CornerRadius = new CornerRadius(fieldCornerRadius) },",
    "\"PasswordField\" => new TextBox { PasswordChar = '•', CornerRadius = new CornerRadius(fieldCornerRadius) },",
    "\"EmailField\" or \"UrlField\" or \"TelField\" => new TextBox { CornerRadius = new CornerRadius(fieldCornerRadius) },",
    "_ => new TextBox { CornerRadius = new CornerRadius(fieldCornerRadius) }",
    "textEditor.TextChanged += (_, _) => DispatchFieldChange(name, textEditor.Text ?? string.Empty)",
    "ApplyEditorReadOnly(editor, field.TryGetProperty(\"readOnly\", out var readOnly) && readOnly.ValueKind == JsonValueKind.True);",
    "actions.Children.Add(ok);",
    "request.TryGetProperty(\"buttons\"",
    "var hasClickHandler = buttonValue.TryGetProperty(\"onClick\", out var onClickValue)",
    "var submitted = editors.ToDictionary(pair => pair.Key, pair => GetEditorValue(pair.Value), StringComparer.OrdinalIgnoreCase)",
    "foreach (var hidden in hiddenValues) submitted[hidden.Key] = hidden.Value;",
    "var submittedValues = JsonSerializer.Serialize(submitted);",
    "eventCallback((hasClickHandler ? \"click:\" : \"button:\") + buttonName, submittedValues)",
    "WireButtonEvent(\"onDoubleClick\"",
    "DispatchComponentEvent(buttonName, \"doubleclick\", actionButton)",
    "WireButtonEvent(\"onRightClick\"",
    "DispatchComponentEvent(buttonName, \"rightclick\", actionButton)",
    "WireButtonEvent(\"onFocus\"",
    "DispatchComponentEvent(buttonName, \"focus\", actionButton)",
    "WireButtonEvent(\"onBlur\"",
    "DispatchComponentEvent(buttonName, \"blur\", actionButton)",
    "WireButtonEvent(\"onKeyDown\"",
    "DispatchComponentEvent(buttonName, \"keydown\", actionButton, args)",
    "WireButtonEvent(\"onKeyUp\"",
    "DispatchComponentEvent(buttonName, \"keyup\", actionButton, args)",
    "if (type != \"ListView\")",
    "WireEditorEvent(\"onClick\"",
    "DispatchComponentEvent(name, \"click\", editor)",
    "WireEditorEvent(\"onDoubleClick\"",
    "DispatchComponentEvent(name, \"doubleclick\", editor)",
    "WireEditorEvent(\"onRightClick\"",
    "DispatchComponentEvent(name, \"rightclick\", editor)",
    "WireEditorEvent(\"onFocus\"",
    "DispatchComponentEvent(name, \"focus\", editor)",
    "WireEditorEvent(\"onBlur\"",
    "DispatchComponentEvent(name, \"blur\", editor)",
    "WireEditorEvent(\"onKeyDown\"",
    "DispatchComponentEvent(name, \"keydown\", editor, args)",
    "WireEditorEvent(\"onKeyUp\"",
    "DispatchComponentEvent(name, \"keyup\", editor, args)",
    "ApplyActionState(actionState, editors, mediaControls, progressControls, validationErrors, fieldContainers, fieldLabels, actionButtons, componentGrids, gridParentIds, fieldParentIds, fieldOwnEnabled, fieldOwnVisible, buttonParentIds, buttonOwnEnabled, buttonOwnVisible, tabControl);",
    "grid.IsEnabled = !gridDefinition.TryGetProperty(\"enabled\", out var enabledValue) || enabledValue.ValueKind != JsonValueKind.False;",
    "grid.IsVisible = !gridDefinition.TryGetProperty(\"visible\", out var visibleValue) || visibleValue.ValueKind != JsonValueKind.False;",
    "new ChoiceItem(option.TryGetProperty(\"text\", out var text)",
    "private static ChoiceItem[] ReadChoiceItems(JsonElement field)",
    "CreateChoiceEditor(field, multiple: false, radio: true)",
    "CreateChoiceEditor(field, multiple: true, radio: false, checkBoxes: true)",
    "Tag = choice.Value",
    "internal sealed record ChoiceItem(string Text, string Value)",
    "private static void ApplyEditorOptions(Control editor, IReadOnlyList<ChoiceItem> options)",
    "ComboBox comboBox => comboBox.IsEditable && comboBox.SelectedItem is not ChoiceItem",
    "comboBox.SelectedItem is ChoiceItem selectedChoice ? selectedChoice.Value",
    "item is ChoiceItem choice ? choice.Value",
    "listBox.SelectedItem is ChoiceItem selectedChoice ? selectedChoice.Value",
    "private static bool ApplyActionState",
    "var validationErrors = new Dictionary<string, TextBlock>",
    "validationErrors[name] = validationBlock;",
    "Text = string.Empty,",
    "IsVisible = false,",
    "Foreground = Brushes.Red",
    "var bootText = request.TryGetProperty(\"bootText\"",
    "var bootImage = request.TryGetProperty(\"bootImage\"",
    "private static Control HomeContent() => new Grid();",
    "CameraPreview",
    "GeneratedAndroidCameraPreviewControl",
    "public Task<string> CapturePhotoAsync(string outputPath)",
    "ImageCapture.IOnImageSavedCallback",
    "Camera permission is required. Grant permission and reopen the form.",
    "CornerRadius = new CornerRadius(cornerRadius)",
    "CornerRadius = new CornerRadius(fieldCornerRadius)",
    "\"Select\" => CreateChoiceComboBox(field, editable: false)",
    "\"MultiListBox\" or \"MultiSelect\" => CreateChoiceEditor(field, multiple: true, radio: false)",
    "\"CheckBoxGroup\" => CreateChoiceEditor(field, multiple: true, radio: false, checkBoxes: true)",
    "\"RadioGroup\" => CreateChoiceEditor(field, multiple: false, radio: true)",
    "\"RangeField\" => CreateRangeField(field)",
    "\"Separator\" => new Separator()",
    "\"Image\" => CreateImage(field)",
    "imageAltText",
    "imageCertificateValidation",
    "AutomationProperties.SetName(image, altText)",
    "CreateAndroidImageHttpClient(certificateValidation)",
    "ReadAndroidImageBytes(bootImage, \"Strict\")",
    "ResolveAndroidWebViewUri(source)",
    "System.Environment.SpecialFolder.LocalApplicationData",
    "\"defaultButtonCornerRadius\"",
    "defaultButtonCornerRadiusValue.ValueKind == JsonValueKind.Number",
    "buttonIcon = buttonValue.TryGetProperty(\"icon\"",
    "buttonImage = buttonValue.TryGetProperty(\"image\"",
    "CreateButtonContent(buttonIcon, buttonImage, buttonLabel)",
    "Tag = new[] { buttonIcon, buttonImage }",
    "CreateButtonContent(content.ElementAtOrDefault(0)",
    "UIForm button image failed",

    "ResolveAndroidImagePath(value)",
    "uri.Scheme is \"http\" or \"https\"",

    "\"WebView\" => CreateWebView(field, instanceId, name)",
    "private static Avalonia.Controls.NativeWebView CreateWebView",
    "public static string WebViewCommand(string instanceId, string fieldName, string command, string? argument)",
    "webViewSource",
    "webViewHtml",
    "webViewUserAgent",
    "webViewBackground",
    "\"DateField\" => new Avalonia.Controls.DatePicker()",
    "\"TimeField\" => new Avalonia.Controls.TimePicker()",
    "\"DateTimeField\" => new AndroidDateTimeFieldEditor()",
    "\"MonthField\" => new AndroidMonthFieldEditor()",
    "\"WeekField\" => new AndroidWeekFieldEditor()",
    "\"ColorField\" => new AndroidColorFieldEditor()",
    "private sealed class AndroidDateTimeFieldEditor",
    "private sealed class AndroidMonthFieldEditor",
    "private sealed class AndroidWeekFieldEditor",
    "private sealed class AndroidColorFieldEditor",
    "var chroma = saturation;",
    "ValueEditor.TextChanged",
    "Color.TryParse(ValueEditor.Text",
    "colorField.ValueEditor.TextChanged",
    "SetTemporalEditorValue(editor, text)",
    "GetTemporalEditorValue(editor)",
    "CreateNumberField(field)",
    "NumericUpDown numericEditor",
    "dispatchingFieldChange",
    "hiddenValues",
    "var tabPanels = new Dictionary<string, StackPanel>",
    "tabControl = new TabControl",
    "root.TryGetProperty(\"activeTab\"",
    "var namedGrids = new Dictionary<string, Grid>",
    "AddFieldContainer(field, fieldContainer, targetPanel, targetGrid)",
    "validationBlock.IsVisible = validationError.Length > 0;",
    "if (validationError.Length == 0)",
    "field.TryGetProperty(\"values\"",
    "field.TryGetProperty(\"value\"",
    "UIForm button '\" + buttonName + \"' callback failed:",
    "catch (Exception exception)",
    "actions.Children.Add(actionButton);",
    "field.TryGetProperty(\"validationError\"",
    "validationErrors.TryGetValue(name, out var validationBlock)",
    "fieldContainer.Children.Add(validationBlock);",
    "request.TryGetProperty(\"initialFocus\"",
    "initialEditor.Focus();",
    "editor.IsVisible && editor.IsEnabled && editor.Focusable && editor.IsTabStop)?.Focus();",
    "panel.Children.Add(actions);",
    "Theme = \"@style/Theme.AppCompat.DayNight.NoActionBar\"",
    "Label = \"XPScript\"",
    "MainActivity.Current.Title = formTitle;",
    "request.TryGetProperty(\"title\"",
    "ConfigurationChanges = ConfigChanges.Orientation | ConfigChanges.ScreenSize | ConfigChanges.UiMode",
    "new StackPanel { Spacing = 12, Margin = new Thickness(16), MaxWidth = 720, HorizontalAlignment = HorizontalAlignment.Stretch }",
    "var actions = new WrapPanel",
    "protected override void OnStart()",
    "protected override void OnResume()",
    "protected override void OnPause()",
    "protected override void OnStop()",
    "XPSCRIPT-LIFECYCLE=start",
    "XPSCRIPT-LIFECYCLE=resume",
    "XPSCRIPT-LIFECYCLE=pause",
    "XPSCRIPT-LIFECYCLE=stop",
    "Interlocked.Exchange(ref _runtimeStarted, 1)",
    "AvaloniaMainActivity",
    "AvaloniaAndroidApplication<App>",
    "AndroidFormHost",
    "\"ProgressBar\" => CreateProgressBar(field)",
    "\"ActivityIndicator\" => CreateActivityIndicator(field)",
    "progressValue",
    "activityRunning",
    "void DispatchMediaEvent(string fieldName, string eventKind, string submittedValue = \"\")",
    "video.IsPlayingChanged +=",
    "audio.PlaybackError +=",
    "void DispatchFieldChange(string fieldName, string value)",
    "slider.ValueChanged +=",
    "listBox.SelectionChanged +=",
    "comboBox.SelectionChanged +=",
    "radio.Click +=",
    "position = video.Position",
    "void DisposeMediaControls()",
    "DisposeMediaControls();",
    "ApplyActionState(actionState, editors, mediaControls, progressControls, validationErrors, fieldContainers, fieldLabels, actionButtons, componentGrids, gridParentIds, fieldParentIds, fieldOwnEnabled, fieldOwnVisible, buttonParentIds, buttonOwnEnabled, buttonOwnVisible, tabControl);",
    "MainView.Current",
    "Program.Main(Array.Empty<string>())",
    "Console.AndroidLog",
    "XPSCRIPT-EXIT=0",
    "XPSCRIPT-EXIT=1"
})
{
    if (!uiHostCode.Contains(expected, StringComparison.Ordinal))
        throw new Exception("Android generated UIForm host is missing: " + expected);
}
if (!uiHostCode.Contains("comboBox.SelectionChanged += (_, _) => DispatchFieldChange(name, Convert.ToString(GetEditorValue(comboBox)", StringComparison.Ordinal))
    throw new Exception("Android ComboBox OnChange must dispatch the option value returned by GetEditorValue.");
foreach (var choiceChangeContract in new[]
{
    "string SerializeEditorChangeValue(Control editor)",
    "value is Array ? JsonSerializer.Serialize(value)",
    "new TextBlock { Text = item?.Text ?? string.Empty, Margin = new Thickness(6) }",
    "new ChoiceItem(option.TryGetProperty(\"text\", out var text) ? text.GetString() ?? string.Empty : option.TryGetProperty(\"tag\", out var tag) ? tag.GetString() ?? string.Empty : string.Empty,",
    "option.TryGetProperty(\"value\", out var value) ? value.ToString() : string.Empty)",
    "listBox.SelectionChanged += (_, _) => DispatchFieldChange(name, SerializeEditorChangeValue(listBox))",
    "optionCheckBox.IsCheckedChanged += (_, _) => DispatchFieldChange(name, SerializeEditorChangeValue(radioPanel))",
    "if (type is \"CheckBoxGroup\" or \"MultiSelect\") editors[name] = radioPanel;",
    "field.TryGetProperty(\"onChange\", out var changeHandler)"
})
    if (!uiHostCode.Contains(choiceChangeContract, StringComparison.Ordinal))
        throw new Exception("Android multi-choice OnChange must serialize selected option values as an array and retain change-handler state: " + choiceChangeContract);

var choicePatchOptions = uiHostCode.IndexOf("ApplyEditorOptions(editor, optionValues.EnumerateArray()", StringComparison.Ordinal);
var choicePatchEnd = uiHostCode.IndexOf("if (validationErrors.TryGetValue(name, out var validationBlock))", choicePatchOptions, StringComparison.Ordinal);
var choicePatchBlock = choicePatchOptions >= 0 && choicePatchEnd > choicePatchOptions ? uiHostCode[choicePatchOptions..choicePatchEnd] : string.Empty;
var choicePatchSelections = choicePatchBlock.IndexOf("SetEditorValues(editor, values)", StringComparison.Ordinal);
var choicePatchRadioValue = choicePatchBlock.IndexOf("SetEditorValue(editor, value)", StringComparison.Ordinal);
if (choicePatchOptions < 0 || choicePatchEnd <= choicePatchOptions) throw new Exception("Android choice callback patch options block was not found.");
if (choicePatchSelections < 0 || choicePatchRadioValue < 0) throw new Exception("Android choice callback patch does not restore returned values after options.");
if (!uiHostCode.Contains("else if (editor is StackPanel radioPanel && radioPanel.Tag?.ToString() != \"checkboxes\")", StringComparison.Ordinal) ||
    !uiHostCode.Contains("radio.IsChecked = string.Equals(Convert.ToString(radio.Tag, System.Globalization.CultureInfo.InvariantCulture), text, StringComparison.Ordinal)", StringComparison.Ordinal))
    throw new Exception("Android choice callback patch does not apply scalar radio values.");

foreach (var expected in new[]
{
    "private readonly Media3Listener _listener",
    "_player.AddListener(_listener)",
    "_player.RemoveListener(_listener)",
    "public event EventHandler<bool>? IsPlayingChanged",
    "public event EventHandler<int>? PlaybackStateChanged",
    "public event EventHandler<string>? PlaybackError",
    "public void OnPlayerError(PlaybackException? error)"
})
{
    if (!uiHostCode.Contains(expected, StringComparison.Ordinal))
        throw new Exception("Generated Android Media3 host is missing playback listener forwarding: " + expected);
}

var sharedUiExtensionSource = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "src", "XPScript.Compiler", "UIExtensionRuntimeSource.cs"));
foreach (var expected in new[] { "public double Step", "UIForm Slider Step must be greater than zero.", "public bool IsIndeterminate", "public bool IsRunning", "input type=\\\"color\\\"" })
    if (!sharedUiExtensionSource.Contains(expected, StringComparison.Ordinal))
        throw new Exception("Shared UIForm progress/indicator API is missing: " + expected);

if (!uiHostCode.Contains("var cancel = new Avalonia.Controls.Button { Content = \"Cancel\", MinWidth = 100 };", StringComparison.Ordinal) ||
    !uiHostCode.Contains("var ok = new Avalonia.Controls.Button { Content = \"OK\", MinWidth = 100 };", StringComparison.Ordinal) ||
    !uiHostCode.Contains("defaultButtonCornerRadiusValue.TryGetDouble(out var defaultButtonRadius)", StringComparison.Ordinal))
    throw new Exception("Android default OK/Cancel buttons must retain Avalonia theme radius unless an explicit defaultButtonCornerRadius is supplied.");

var androidFormHostSource = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "src", "XPScript.UI.Android", "AndroidFormHost.cs"));
if (!androidFormHostSource.Contains("var buttonResult = buttonValue.TryGetProperty(\"result\", out var resultValue) ? resultValue.GetString() ?? buttonName : buttonName;", StringComparison.Ordinal) ||
    !androidFormHostSource.Contains("new { result = buttonResult, values = JsonSerializer.Deserialize<Dictionary<string, object?>>(submittedValues) }", StringComparison.Ordinal))
    throw new Exception("Android UIForm result buttons must return their configured result with submitted field values.");
if (!androidFormHostSource.Contains("if (!hasClickHandler)\r\n                        {\r\n                            MainView.Current?.RestoreHome();\r\n                            completion.TrySetResult(result);", StringComparison.Ordinal) &&
    !androidFormHostSource.Contains("if (!hasClickHandler)\n                        {\n                            MainView.Current?.RestoreHome();\n                            completion.TrySetResult(result);", StringComparison.Ordinal))
    throw new Exception("Android component click handlers must leave the modal active instead of completing it as a result button.");
if (!androidFormHostSource.Contains("defaultButtonCornerRadiusValue.TryGetDouble(out var defaultButtonRadius)", StringComparison.Ordinal))
    throw new Exception("Direct Android UIForm host must preserve theme default button radius and only override it when explicitly configured.");
foreach (var listLongPressContract in new[]
{
    "InputElement.SetIsHoldingEnabled(listView, true)",
    "listView.AddHandler(InputElement.HoldingEvent",
    "e.HoldingState == HoldingState.Completed"
})
    if (!androidFormHostSource.Contains(listLongPressContract, StringComparison.Ordinal))
        throw new Exception("Android UIListView touch right-click dispatch is missing: " + listLongPressContract);
foreach (var listPointerContract in new[]
{
    "int TappedRowIndex(TappedEventArgs args)",
    "listView.AddHandler(InputElement.TappedEvent, (_, args) => SendListEvent(\"click\", TappedRowIndex(args)))",
    "listView.AddHandler(InputElement.DoubleTappedEvent, (_, args) => SendListEvent(\"doubleclick\", TappedRowIndex(args)))",
    "JsonSerializer.Serialize(new { clickedIndex, selectedIndexes = indexes })",
    "SendListEvent(\"rightclick\", clickedIndex)"
})
    if (!androidFormHostSource.Contains(listPointerContract, StringComparison.Ordinal))
        throw new Exception("Android UIListView pointer event row payload is missing: " + listPointerContract);
if (androidFormHostSource.Contains("if (clickedIndex < 0 && indexes.Length > 0) clickedIndex = indexes[^1];", StringComparison.Ordinal) ||
    !androidFormHostSource.Contains("void SendListEvent(string eventType, int clickedIndex = -1)", StringComparison.Ordinal))
    throw new Exception("Android UIListView must preserve no-row clicks as clickedIndex -1 instead of reporting the last selected row.");
if (androidFormHostSource.Contains("listView.SelectionChanged += (_, _) => SendListEvent(\"click\")", StringComparison.Ordinal))
    throw new Exception("Android UIListView selection changes must not be reported as pointer clicks.");
foreach (var changeContract in new[]
{
    "if (editor is ToggleSwitch toggle) toggle.IsCheckedChanged += (_, _) => Trigger(\"change\", name, toggle)",
    "combo.SelectionChanged += (_, _) => Trigger(\"change\", name, combo)",
    "if (editor is ListBox choiceList && type != \"ListView\") choiceList.SelectionChanged += (_, _) => Trigger(\"change\", name, choiceList)",
    "if (choice is Avalonia.Controls.RadioButton radio) radio.Click += (_, _) => Trigger(\"change\", name, choicePanel)",
    "else if (choice is Avalonia.Controls.CheckBox choiceCheck) choiceCheck.IsCheckedChanged += (_, _) => Trigger(\"change\", name, choicePanel)"
})
    if (!androidFormHostSource.Contains(changeContract, StringComparison.Ordinal))
        throw new Exception("Standalone Android UIForm OnChange wiring is missing: " + changeContract);
foreach (var choicePointerContract in new[]
{
    "choiceListBox.AddHandler(InputElement.TappedEvent, (_, _) => Trigger(\"click\", name, choiceListBox))",
    "choiceListBox.AddHandler(InputElement.DoubleTappedEvent, (_, _) => Trigger(\"doubleclick\", name, choiceListBox))",
    "item.AddHandler(InputElement.TappedEvent, (_, _) => Trigger(\"click\", name, interactiveChoicePanel))",
    "item.AddHandler(InputElement.DoubleTappedEvent, (_, _) => Trigger(\"doubleclick\", name, interactiveChoicePanel))"
})
    if (!androidFormHostSource.Contains(choicePointerContract, StringComparison.Ordinal))
        throw new Exception("Standalone Android choice component pointer route is missing: " + choicePointerContract);
foreach (var generatedListRowContract in new[]
{
    "listBox.SelectionChanged += (_, _) => DispatchListViewEvent(\"selection\")",
    "int PointerRowIndex(PointerEventArgs args)",
    "int TappedRowIndex(TappedEventArgs args)",
    "listBox.GetVisualDescendants().OfType<ListBoxItem>()",
    "listBox.IndexFromContainer(item)",
    "DispatchListViewEvent(\"doubleclick\", TappedRowIndex(args))",
    "if (args.HoldingState != HoldingState.Completed) return;",
    "if (item.Bounds.Contains(position)) { clickedIndex = listBox.IndexFromContainer(item); break; }",
    "DispatchListViewEvent(\"rightclick\", clickedIndex)",
    "JsonSerializer.Serialize(new { clickedIndex, selectedIndexes = indexes })",
    "var componentPanels = new Dictionary<string, StackPanel>(StringComparer.OrdinalIgnoreCase)",
    "if (editor is Border { Child: StackPanel cardPanel }) componentPanels[componentId] = cardPanel;",
    "else if (editor is ScrollViewer { Content: StackPanel scrollPanel }) componentPanels[componentId] = scrollPanel;",
    "if (parentId.Length > 0 && componentPanels.TryGetValue(parentId, out var parentPanel))",
    "targetPanel = parentPanel;",
    "\"Card\" or \"Panel\" => CreateCard(field)",
    "\"ScrollView\" => CreateScrollView(field)"
})
    if (!uiHostCode.Contains(generatedListRowContract, StringComparison.Ordinal))
        throw new Exception("Generated Android UIListView or container composition contract is missing: " + generatedListRowContract);
var androidMainViewSource = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "src", "XPScript.UI.Android", "MainView.cs"));
foreach (var screenStackContract in new[] { "Stack<Control?> _screenStack", "_screenStack.Push(_contentHost.Content as Control)", "_contentHost.Content = _screenStack.Pop()" })
    if (!androidMainViewSource.Contains(screenStackContract, StringComparison.Ordinal))
        throw new Exception("Android dialog navigation must restore the exact screen that was visible before the dialog: " + screenStackContract);
foreach (var generatedScreenStackContract in new[] { "Stack<Control?> _screenStack", "_screenStack.Push(_contentHost.Content as Control)", "_contentHost.Content = _screenStack.Pop()" })
    if (!uiHostCode.Contains(generatedScreenStackContract, StringComparison.Ordinal))
        throw new Exception("Generated Android dialog navigation must restore the exact previous screen: " + generatedScreenStackContract);
foreach (var androidToastContract in new[] { "public static void ShowToast(string requestJson)", "Close notification", "MainView.Current.ShowToast(toast, position, duration)", "_toastRegions" })
    if (!androidFormHostSource.Contains(androidToastContract, StringComparison.Ordinal) && !uiHostCode.Contains(androidToastContract, StringComparison.Ordinal))
        throw new Exception("Android toast overlay is missing a cross-platform toast contract: " + androidToastContract);
foreach (var androidBackgroundContract in new[] { "formBackground.GetString()", "Background = ParseToastBrush(background)" })
    if (!androidFormHostSource.Contains(androidBackgroundContract, StringComparison.Ordinal))
        throw new Exception("Android UIForm/toast background color propagation is incomplete: " + androidBackgroundContract);

if (System.Text.RegularExpressions.Regex.IsMatch(uiHostCode, @"(?<!Avalonia\.Controls\.)\bRadioButton\b"))
    throw new Exception("Android UIForm host must fully qualify Avalonia RadioButton references to avoid Android.Widget ambiguity.");

var structuralBranchIndex = uiHostCode.IndexOf("if (type is \"Separator\" or \"Spacer\" or \"Image\" or \"Icon\" or \"Card\" or \"Panel\" or \"ScrollView\" or \"WebView\" or \"CameraPreview\" or \"FileField\" or \"Carousel\" or \"ProgressBar\" or \"ActivityIndicator\")", StringComparison.Ordinal);
var editorRegistrationIndex = uiHostCode.IndexOf("editors[name] = editor;", StringComparison.Ordinal);
if (structuralBranchIndex < 0 || editorRegistrationIndex < 0 || editorRegistrationIndex < structuralBranchIndex)
    throw new Exception("Android structural/media controls must bypass editor-state registration so they cannot overwrite bound data during submission.");

foreach (var expected in new[] { "\"FileField\" => new Avalonia.Controls.Button", "\"Carousel\" => CreateCarousel(field)", "private static Control CreateCarousel(JsonElement field)" })
    if (!uiHostCode.Contains(expected, StringComparison.Ordinal))
        throw new Exception("Android FileField picker integration is incomplete: " + expected);
var defaultOkStart = uiHostCode.IndexOf("ok.Click += (_, _) =>", StringComparison.Ordinal);
var defaultOkEnd = defaultOkStart >= 0 ? uiHostCode.IndexOf("};", defaultOkStart, StringComparison.Ordinal) : -1;
var defaultOkBlock = defaultOkStart >= 0 && defaultOkEnd > defaultOkStart ? uiHostCode[defaultOkStart..defaultOkEnd] : string.Empty;
if (!defaultOkBlock.Contains("ApplyActionState(", StringComparison.Ordinal) ||
    !defaultOkBlock.Contains("return;", StringComparison.Ordinal))
    throw new Exception("Android default OK must apply callback action-state and keep the form open when validation fails.");

foreach (var expected in new[]
{
    "var fieldContainers = new Dictionary<string, Control>",
    "var fieldLabels = new Dictionary<string, TextBlock>",
    "var actionButtons = new Dictionary<string, Avalonia.Controls.Button>",
    "fieldContainer.IsVisible =",
    "ApplyEditorReadOnly(editor,",
    "ApplyEditorOptions(editor,",
    "fieldLabels.TryGetValue(name, out var labelBlock)",
    "fieldContainers.TryGetValue(name, out var fieldContainer)",
    "actionButtons.TryGetValue(buttonName, out var actionButton)",
    "button.TryGetProperty(\"label\"",
    "button.TryGetProperty(\"visible\"",
    "button.TryGetProperty(\"enabled\"",
    "actionButton.IsVisible = buttonOwnVisible.GetValueOrDefault(buttonName, true) && IsVisibleThroughAncestors(buttonParentIds.GetValueOrDefault(buttonName, string.Empty));",
    "actionButton.IsEnabled = buttonOwnEnabled.GetValueOrDefault(buttonName, true) && IsEnabledThroughAncestors(buttonParentIds.GetValueOrDefault(buttonName, string.Empty));",
    "CreateListViewControl(listViewRows, listViewColumns",
    "listBox.AddHandler(InputElement.DoubleTappedEvent",
    "var listViewRows = field.TryGetProperty(\"listViewRows\"",
    "selectedIndexes = indexes"
})
{
    if (!uiHostCode.Contains(expected, StringComparison.Ordinal))
        throw new Exception("Android dynamic UIForm action-state parity is missing: " + expected);
}

var androidUiHostSource = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "src", "XPScript.Compiler", "AndroidUIHostSource.cs"));
foreach (var expected in new[]
{
    "componentValue is Array ? JsonSerializer.Serialize(componentValue) : Convert.ToString(componentValue, System.Globalization.CultureInfo.InvariantCulture) ?? string.Empty",
    "PlaybackStateChanged += (_, state) => { if (state == 4) DispatchMediaEvent(fieldName, \"ended\", JsonSerializer.Serialize(new { position = video.Position, duration = video.Duration, isPlaying = false }))",
    "PlaybackError += (_, error) => DispatchMediaEvent(fieldName, \"error\", JsonSerializer.Serialize(new { message = error, position = audio.Position, duration = audio.Duration, isPlaying = false }))"
})
    if (!androidUiHostSource.Contains(expected, StringComparison.Ordinal))
        throw new Exception("Generated Android media callback payload contract is missing: " + expected);
if (!androidUiHostSource.Contains("actionButton.IsVisible = buttonOwnVisible.GetValueOrDefault(buttonName, true) && IsVisibleThroughAncestors(buttonParentIds.GetValueOrDefault(buttonName, string.Empty));", StringComparison.Ordinal) ||
    androidUiHostSource.Contains("actionButton.IsVisible = buttonVisibleValue.ValueKind != JsonValueKind.False", StringComparison.Ordinal))
    throw new Exception("Android button state patches must preserve inherited grid visibility after applying the button's own visibility.");

foreach (var forbidden in new[] { "PointerPressed", "PointerReleased", "MouseButton", "MouseDevice" })
{
    if (uiHostCode.Contains(forbidden, StringComparison.Ordinal))
        throw new Exception("Android UIForm host must leave touch/pointer translation to Avalonia Android instead of desktop-specific input handling: " + forbidden);
}

var crossPlatformRuntimePath = Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "src", "XPScript.Compiler", "CrossPlatformRuntimeSource.cs");
var crossPlatformRuntime = File.ReadAllText(crossPlatformRuntimePath);
foreach (var expected in new[]
{
    "File.Exists(XPScriptFileSystemRuntime.ResolvePath(path))",
    "NormalizeDirectoryProbe(XPScriptFileSystemRuntime.ResolvePath(path))",
    "return Directory.Exists(value);",
    "var file = XPScriptFileSystemRuntime.ResolvePath(path);",
    "var left = XPScriptFileSystemRuntime.ResolvePath(leftValue);",
    "new StreamReader(XPScriptFileSystemRuntime.ResolvePath(path)",
    "File.ReadAllBytes(XPScriptFileSystemRuntime.ResolvePath(path))",
    "root = XPScriptFileSystemRuntime.ResolvePath(raw);",
    "XPScriptFileSystemRuntime.ResolvePath(string.IsNullOrEmpty(directoryPart) ? \".\" : directoryPart)"
})
{
    if (!crossPlatformRuntime.Contains(expected, StringComparison.Ordinal))
        throw new Exception("Cross-platform read-only asset routing is missing: " + expected);
}

var fileSystemRuntimePath = Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "src", "XPScript.Compiler", "FileSystemPortabilityRuntimeSource.cs");
var fileSystemRuntime = File.ReadAllText(fileSystemRuntimePath);
foreach (var expected in new[]
{
    "private static string _assetDirectory",
    "Environment.SpecialFolder.LocalApplicationData), \"assets\"",
    "Path.Combine(AppContext.BaseDirectory, \"assets\")",
    "normalized.StartsWith(\"assets/\"",
    "Application assets are read-only.",
    "Application asset path escapes the assets directory.",
    "if (!IsAssetPath(resolvedAsset))",
    "if (IsAssetPath(path))",
    "Access = FileAccess.Read"
})
{
    if (!fileSystemRuntime.Contains(expected, StringComparison.Ordinal))
        throw new Exception("Cross-platform read-only asset filesystem routing is missing: " + expected);
}

var xpImageRuntimePath = Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "src", "XPScript.Compiler", "XPImageRuntimeSource.cs");
var xpImageRuntime = File.ReadAllText(xpImageRuntimePath);
foreach (var expected in new[] { "public XPImage() { EnsureResourceLimits(); }", "public bool IsLoaded => _image is not null;", "public string LoadError => _loadError;", "public string Src", "private static XPImage LoadSource(string source)", "public static XPImage CreateColorMap(int width = 360, int height = 256)", "public static string ColorMapColorAt(int width, int height, int x, int y)", "private static string HsvToRgb", "source.StartsWith(\"data:\"", "uri.Scheme is \"http\" or \"https\"", "public static implicit operator string(XPImage image)", "\"data:image/png;base64,\"", "EnsureWritablePath(resolved)" })
{
    if (!xpImageRuntime.Contains(expected, StringComparison.Ordinal))
        throw new Exception("XPImage UIForm/asset integration is missing: " + expected);
}

var appDebugSourcePath = Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "src", "XPScript.Compiler", "ApplicationDebugRuntimeSource.cs");
var cameraAdapterSource = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "src", "XPScript.UI.Android", "AndroidCameraPreviewControl.cs"));
foreach (var expected in new[] { "CapturePhotoAsync", "NormalizeCapturePath", "Camera photo output path must remain inside the application sandbox.", "ImageCapture.OutputFileOptions", "IOnImageSavedCallback", "Camera photo capture failed" })
    if (!cameraAdapterSource.Contains(expected, StringComparison.Ordinal))
        throw new Exception("Android CameraX photo capture adapter is missing: " + expected);
var locationCapabilitySource = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "src", "XPScript.UI.Android", "AndroidLocationCapability.cs"));
foreach (var expected in new[] { "AndroidLocationCapability", "HasFinePermission", "HasCoarsePermission", "HasBackgroundPermission", "IsLocationEnabled", "EnabledProviders", "SelectProvider", "LocationManager.GpsProvider" })
    if (!locationCapabilitySource.Contains(expected, StringComparison.Ordinal))
        throw new Exception("Android location capability probe is missing: " + expected);
var filePickerSource = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "src", "XPScript.UI.Android", "AndroidFilePickerCapability.cs"));
foreach (var expected in new[] { "AndroidFilePickerCapability", "ActionOpenDocument", "CategoryOpenable", "CreateOpenDocumentIntent", "IsAvailable", "ExtraAllowMultiple" })
    if (!filePickerSource.Contains(expected, StringComparison.Ordinal))
        throw new Exception("Android file picker capability probe is missing: " + expected);
var photoPickerSource = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "src", "XPScript.UI.Android", "AndroidPhotoMediaPickerCapability.cs"));
foreach (var expected in new[] { "AndroidPhotoMediaPickerCapability", "PICK_IMAGES", "ActionGetContent", "CreatePickIntent", "BuildVersionCodes.Tiramisu", "ExtraAllowMultiple" })
    if (!photoPickerSource.Contains(expected, StringComparison.Ordinal))
        throw new Exception("Android photo/media picker capability probe is missing: " + expected);
var shareSource = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "src", "XPScript.UI.Android", "AndroidShareCapability.cs"));
foreach (var expected in new[] { "AndroidShareCapability", "ActionSend", "CreateShareIntent", "ExtraText", "ResolveActivity" })
    if (!shareSource.Contains(expected, StringComparison.Ordinal))
        throw new Exception("Android share capability probe is missing: " + expected);
var clipboardSource = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "src", "XPScript.UI.Android", "AndroidClipboardCapability.cs"));
foreach (var expected in new[] { "AndroidClipboardCapability", "ClipboardService", "SetText", "GetText", "ClipData.NewPlainText", "PrimaryClip" })
    if (!clipboardSource.Contains(expected, StringComparison.Ordinal))
        throw new Exception("Android clipboard capability probe is missing: " + expected);
var hapticsSource = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "src", "XPScript.UI.Android", "AndroidHapticsCapability.cs"));
foreach (var expected in new[] { "AndroidHapticsCapability", "VibratorService", "HasVibrator", "Vibrate", "VibrationEffect.CreateOneShot", "BuildVersionCodes.O" })
    if (!hapticsSource.Contains(expected, StringComparison.Ordinal))
        throw new Exception("Android haptics capability probe is missing: " + expected);
var connectivitySource = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "src", "XPScript.UI.Android", "AndroidConnectivityCapability.cs"));
foreach (var expected in new[] { "AndroidConnectivityCapability", "ConnectivityService", "ActiveNetwork", "HasInternet", "IsValidated", "IsMetered", "NetCapability.Internet", "NetCapability.Validated" })
    if (!connectivitySource.Contains(expected, StringComparison.Ordinal))
        throw new Exception("Android connectivity capability probe is missing: " + expected);
var batterySource = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "src", "XPScript.UI.Android", "AndroidBatteryCapability.cs"));
foreach (var expected in new[] { "AndroidBatteryCapability", "LevelPercent", "IsCharging", "IsLow", "ActionBatteryChanged", "BatteryManager.ExtraLevel", "BatteryManager.ExtraStatus" })
    if (!batterySource.Contains(expected, StringComparison.Ordinal))
        throw new Exception("Android battery capability probe is missing: " + expected);
var deviceInfoSource = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "src", "XPScript.UI.Android", "AndroidDeviceInfoCapability.cs"));
foreach (var expected in new[] { "AndroidDeviceInfoCapability", "Manufacturer", "Model", "AndroidVersion", "ApiLevel", "PackageName", "Build.VERSION.SdkInt" })
    if (!deviceInfoSource.Contains(expected, StringComparison.Ordinal))
        throw new Exception("Android device info capability probe is missing: " + expected);
var uriSource = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "src", "XPScript.UI.Android", "AndroidUriCapability.cs"));
foreach (var expected in new[] { "AndroidUriCapability", "CreateViewIntent", "ActionView", "System.Uri.TryCreate", "ResolveActivity" })
    if (!uriSource.Contains(expected, StringComparison.Ordinal))
        throw new Exception("Android URI capability probe is missing: " + expected);
var notificationSource = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "src", "XPScript.UI.Android", "AndroidNotificationCapability.cs"));
foreach (var expected in new[] { "AndroidNotificationCapability", "AreNotificationsEnabled", "EnsureChannel", "NotificationChannel", "NotificationImportance" })
    if (!notificationSource.Contains(expected, StringComparison.Ordinal))
        throw new Exception("Android notification capability probe is missing: " + expected);
var carouselControlSource = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "src", "XPScript.UI.Android", "AndroidCarouselControl.cs"));
foreach (var expected in new[] { "AndroidCarouselControl", "ViewPager2", "CurrentItemChanged", "OnPageSelected", "RecyclerView.Adapter", "AndroidCarouselSourceLoader", "RefreshIndicators", "ContentDescription", "SetCurrentItem", "assets/", "data:image/", "HttpClient", "ContentResolver" })
    if (!carouselControlSource.Contains(expected, StringComparison.Ordinal))
        throw new Exception("Android Carousel control probe is missing: " + expected);
var noticesSource = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "THIRD-PARTY-NOTICES.md"));
if (!noticesSource.Contains("AndroidX ViewPager2", StringComparison.Ordinal) || !noticesSource.Contains("Xamarin.AndroidX.ViewPager2", StringComparison.Ordinal))
    throw new Exception("Android ViewPager2 third-party notice is missing.");
var carouselExtensionSource = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "src", "XPScript.Compiler", "UIExtensionRuntimeSource.cs"));
foreach (var expected in new[] { "CarouselSources", "public int CarouselIndex", "public bool CarouselLoop", "public int CarouselAutoAdvance" })
    if (!carouselExtensionSource.Contains(expected, StringComparison.Ordinal))
        throw new Exception("Shared Carousel API probe is missing: " + expected);
if (!carouselExtensionSource.Contains("NormalizeMediaSource(source, \"carousel\")", StringComparison.Ordinal))
    throw new Exception("Carousel image source policy reuse is missing.");
var appDebugSource = File.ReadAllText(appDebugSourcePath);
foreach (var expected in new[] { "Android.Util.Log, Mono.Android", "\"XPScript\"", "\"ERROR\" => \"Error\"", "\"WARN\" => \"Warn\"", "_ => \"Info\"" })
{
    if (!appDebugSource.Contains(expected, StringComparison.Ordinal))
        throw new Exception("Application.Debug Android logcat routing is missing: " + expected);
}

var desktopRuntimeSourcePath = Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "src", "XPScript.Compiler", "UIExtensionDesktopRuntimeSource.cs");
var desktopRuntimeSource = File.ReadAllText(desktopRuntimeSourcePath);
foreach (var expected in new[]
{
    "theme = form.Theme",
    "showValidationErrors = form.ShowValidationErrors",
    "defaultButtonCornerRadius = form.DefaultButtonCornerRadius",
    "gridColumns = form.GridColumns",
    "placeholder = field.Placeholder",
    "schemaValidationError = ReadValidationError(form, field.Name)",
    "layoutRow = button.LayoutRow",
    "bootText = form.BootText",
    "tabs = form.Tabs.Select",
    "grids = form.Grids.Select",
    "activeTab = form.ActiveTab"
})
{
    if (!desktopRuntimeSource.Contains(expected, StringComparison.Ordinal))
        throw new Exception("Base UIForm desktop request metadata is missing: " + expected);
}

if (!desktopRuntimeSource.Contains("buttons = form.Buttons.Select", StringComparison.Ordinal))
    throw new Exception("Android UIForm requests must include the shared UIForm button model.");
foreach (var expected in new[] { "icon = button.Icon", "image = button.Image" })
    if (!desktopRuntimeSource.Contains(expected, StringComparison.Ordinal))
        throw new Exception("UIForm button content metadata is missing: " + expected);

var eventDispatcherSourcePath = Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "src", "XPScript.Compiler", "UIFormEventDispatcherPostProcessor.cs");
var eventDispatcherSource = File.ReadAllText(eventDispatcherSourcePath);
foreach (var expected in new[]
{
    "ApplySubmittedStateJson(submittedValue);",
    "catch (XPScriptRuntimeException)",
    "return SerializeActionState();",
    "if (!IsDataValid)",
    "field.ValidationError = exception.Message;",
    "ApplySubmittedValue(field, submitted);",
    "ApplySubmittedValues(field, submittedValues);"
})
{
    if (!eventDispatcherSource.Contains(expected, StringComparison.Ordinal))
        throw new Exception("Android UIForm submitted data is not routed through the shared bound-data update path: " + expected);
}

var emulatorProject = (string)(method.Invoke(null, new object?[] { "android-x64", false, emptyReferences, false, false, "AndroidEmulatorSmoke" })
    ?? throw new Exception("Android emulator project generation returned null."));
if (!emulatorProject.Contains("<TargetFramework>net10.0-android</TargetFramework>", StringComparison.Ordinal) ||
    !emulatorProject.Contains("<RuntimeIdentifier>android-x64</RuntimeIdentifier>", StringComparison.Ordinal))
    throw new Exception("Android x64 emulator project generation is incorrect.");

if (project.Contains("<AndroidSupportedAbis>", StringComparison.Ordinal))
    throw new Exception("Android generated project still uses obsolete AndroidSupportedAbis.");
if (project.Contains("<StartupObject>", StringComparison.Ordinal))
    throw new Exception("Android generated project must not specify StartupObject.");
if (!uiProject.Contains("<AndroidLinkMode>None</AndroidLinkMode>", StringComparison.Ordinal))
    throw new Exception("Generated Android UIForm project must disable ILLink for reliable APK generation.");

var hostType = type.Assembly.GetType("XPScript.Compiler.AndroidHostSource", throwOnError: true)!;
var code = (string)(hostType.GetField("Code", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)?.GetRawConstantValue()
    ?? throw new Exception("AndroidHostSource.Code was not found."));
var findPublishedExecutable = type.GetMethod("FindPublishedExecutable", BindingFlags.NonPublic | BindingFlags.Static)
    ?? throw new Exception("FindPublishedExecutable was not found.");
var apkRoot = Path.Combine(Path.GetTempPath(), "XPScript-AndroidCompilerProbe-" + Guid.NewGuid().ToString("N"));
var publishDir = Path.Combine(apkRoot, "publish");
var androidOutputDir = Path.Combine(apkRoot, "bin", "Release", "net10.0-android", "android-arm64");
Directory.CreateDirectory(publishDir);
Directory.CreateDirectory(androidOutputDir);
var expectedApk = Path.Combine(androidOutputDir, "AndroidSmoke-Signed.apk");
File.WriteAllText(expectedApk, "probe");
try
{
    var foundApk = (string?)findPublishedExecutable.Invoke(null, new object?[] { apkRoot, publishDir, "android-arm64", "AndroidSmoke" });
    if (!string.Equals(foundApk, expectedApk, StringComparison.OrdinalIgnoreCase))
        throw new Exception("Android APK discovery did not search the complete build tree.");
}
finally
{
    Directory.Delete(apkRoot, recursive: true);
}

foreach (var expected in new[] { "public sealed class AndroidEntryActivity : Activity", "MainLauncher = true", "Console.AndroidLog", "\"XPScript\"", "Log.Error", "Program.Main(Array.Empty<string>())", "XPSCRIPT-EXIT=0", "XPSCRIPT-EXIT=1" })
    if (!code.Contains(expected, StringComparison.Ordinal))
        throw new Exception("Android host is missing: " + expected);

var findPublished = type.GetMethod("FindPublishedExecutable", BindingFlags.NonPublic | BindingFlags.Static)
    ?? throw new Exception("FindPublishedExecutable was not found.");
var artifactRoot = Path.Combine(Path.GetTempPath(), "xpscript-android-probe-" + Guid.NewGuid().ToString("N"));
var artifactBin = Path.Combine(artifactRoot, "bin");
var artifactPublish = Path.Combine(artifactRoot, "publish");
Directory.CreateDirectory(artifactBin);
Directory.CreateDirectory(artifactPublish);
try
{
    var signedPackage = Path.Combine(artifactPublish, "com.xpscript.debugapp-Signed.apk");
    File.WriteAllText(signedPackage, "probe");
    File.WriteAllText(Path.Combine(artifactPublish, "com.xpscript.debugapp.apk"), "probe");
    File.WriteAllText(Path.Combine(artifactBin, "com.xpscript.debugapp-Signed.apk"), "probe");
    File.WriteAllText(Path.Combine(artifactBin, "other-Signed.apk"), "probe");
    var discovered = (string?)findPublished.Invoke(null, new object?[] { artifactRoot, artifactPublish, "android-arm64", "android-debug-print" });
    if (!string.Equals(discovered, signedPackage, StringComparison.OrdinalIgnoreCase))
        throw new Exception("Android APK discovery did not prefer the signed package from the publish directory.");
}
finally
{
    Directory.Delete(artifactRoot, recursive: true);
}

var compilerProjectSource = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "src", "XPScript.Compiler", "XPScript.Compiler.csproj"));
if (compilerProjectSource.Contains("PackageReference Include=\"Avalonia", StringComparison.Ordinal) ||
    compilerProjectSource.Contains("ProjectReference Include=\"../XPScript.UI.Android", StringComparison.Ordinal))
    throw new Exception("Non-UI XPScript compiler/runtime must remain independent from Avalonia Android.");

var compilerCliSource = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "src", "XPScript.Compiler", "XPScriptCompilerCommandLine.cs"));
if (!compilerCliSource.Contains("var effectiveEmbedAssets = embedAssets;", StringComparison.Ordinal) ||
    !compilerCliSource.Contains("UIFormAppAssets.PublishExternalAssets(sourcePath, outputPath)", StringComparison.Ordinal))
    throw new Exception("UIForm applications must publish external assets by default and embed only when requested.");

var uiFormAssetsSource = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "src", "XPScript.Compiler", "UIFormAppAssets.cs"));
if (!uiFormAssetsSource.Contains("System.Environment.SpecialFolder.LocalApplicationData", StringComparison.Ordinal) ||
    !uiFormAssetsSource.Contains("System.OperatingSystem.IsAndroid()", StringComparison.Ordinal))
    throw new Exception("Embedded Android UIForm assets must materialize into the writable application sandbox.");

var uiExtensionSource = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "src", "XPScript.Compiler", "UIExtensionRuntimeSource.cs"));
var mobileServiceSource = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "src", "XPScript.Compiler", "MobileServiceRuntimeSource.cs"));
foreach (var expected in new[] { "IXPScriptMobileService", "IXPScriptCameraService", "IXPScriptLocationService", "IXPScriptContinuousLocationService", "XPScriptLocationUnavailableException", "TimeoutException", "timed out while waiting for a position fix", "StartUpdates", "StopUpdates", "XPScriptLocationData", "XPScriptLocationData(double Latitude", "GetCurrent", "XPScriptCamera", "CapturePhoto", "Capability", "IsAvailable", "UnavailableReason", "Permission", "XPScriptMobilePermissionState", "Granted", "Denied", "XPScriptMobileServices", "Register", "RequireAvailable", "XPScriptRuntimeException" })
    if (!mobileServiceSource.Contains(expected, StringComparison.Ordinal))
        throw new Exception("Platform-neutral mobile service contract is missing: " + expected);
foreach (var expected in new[] { "\"assets/\" + normalized", "UIForm WebView relative Source must stay within the application asset root.", "UIForm BootImage relative source must stay within the application asset root." })
    if (!uiExtensionSource.Contains(expected, StringComparison.Ordinal))
        throw new Exception("Shared UIForm asset-reference normalization is missing: " + expected);
foreach (var expected in new[] { "public string Style", "public string Icon", "public string Image" })
    if (!uiExtensionSource.Contains(expected, StringComparison.Ordinal))
        throw new Exception("Shared UIButton component content API regression is missing: " + expected);
foreach (var expected in new[] { "Type is \"Video\" or \"Audio\"", "AddAudio(object? name)", "AddAudio(object? name, object? label)", "UIForm media Source uses an unsupported URI scheme" })
    if (!uiExtensionSource.Contains(expected, StringComparison.Ordinal))
        throw new Exception("Shared UIForm Audio API regression is missing: " + expected);
foreach (var expected in new[] { "Position", "Duration", "Volume", "AutoPlay", "PlaybackRate", "IsPlaying", "void Play()", "void Pause()", "public bool Stop()" })
    if (!uiExtensionSource.Contains(expected, StringComparison.Ordinal))
        throw new Exception("Shared UIForm media playback API regression is missing: " + expected);
foreach (var expected in new[] { "public string OnPlay", "public string OnPause", "public string OnEnded", "public string OnError" })
    if (!uiExtensionSource.Contains(expected, StringComparison.Ordinal))
        throw new Exception("Shared media component event properties are missing: " + expected);
var dispatcherSource = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "src", "XPScript.Compiler", "UIFormEventDispatcherPostProcessor.cs"));
foreach (var expected in new[] { "PlayMedia", "PauseMedia", "StopMedia", "mediaCommands" })
    if (!uiExtensionSource.Contains(expected, StringComparison.Ordinal) && !dispatcherSource.Contains(expected, StringComparison.Ordinal))
        throw new Exception("Shared UIForm media command transport regression is missing: " + expected);
foreach (var expected in new[] { "kind.Equals(\"play\"", "kind.Equals(\"pause\"", "kind.Equals(\"ended\"", "kind.Equals(\"error\"" })
    if (!dispatcherSource.Contains(expected, StringComparison.Ordinal))
        throw new Exception("Shared UIForm media event dispatcher regression is missing: " + expected);

var androidHostSource = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "src", "XPScript.Compiler", "AndroidUIHostSource.cs"));
foreach (var expected in new[] { "GeneratedAndroidAudioControl", "\"Audio\" => CreateAudio(field)", "UIForm Video source must be an absolute supported media URI" })
    if (!androidHostSource.Contains(expected, StringComparison.Ordinal))
        throw new Exception("Generated Android Audio host regression is missing: " + expected);
foreach (var expected in new[] { "var componentPanels = new Dictionary<string, StackPanel>", "parentId", "componentId", "Border { Child: StackPanel cardPanel }", "ScrollViewer { Content: StackPanel scrollPanel }" })
    if (!androidHostSource.Contains(expected, StringComparison.Ordinal))
        throw new Exception("Generated Android nested component rendering regression is missing: " + expected);
foreach (var expected in new[] { "public bool IsPlaying", "public long Position", "public long Duration", "public float Volume", "public void Play()", "public void Pause()", "public void Stop()", "public void SeekTo(long position)" })
    if (!androidHostSource.Contains(expected, StringComparison.Ordinal))
        throw new Exception("Generated Android media playback control regression is missing: " + expected);
var androidMediaPlayerSource = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "src", "XPScript.UI.Android", "AndroidMedia3Player.cs"));
foreach (var expected in new[] { "IPlayerListener", "IsPlayingChanged", "PlaybackStateChanged", "PlaybackError", "_player.AddListener", "_player.RemoveListener" })
    if (!androidMediaPlayerSource.Contains(expected, StringComparison.Ordinal))
        throw new Exception("Android Media3 listener regression is missing: " + expected);
var mediaDesktopRuntimeSource = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "src", "XPScript.Compiler", "UIExtensionDesktopRuntimeSource.cs"));
if (!mediaDesktopRuntimeSource.Contains("source = field.Type is \"Video\" or \"Audio\" ? field.Source : null", StringComparison.Ordinal))
    throw new Exception("Android UIForm media sources must be transported in the shared form request.");
var mediaManualSample = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "samples", "android-uiform-media-manual-test.xps"));
foreach (var expected in new[] { "Public gVideo As UIVideo", "Public gAudio As UIAudio", "Call gVideo.Play()", "Call gVideo.Pause()", "Call gAudio.Play()", "Call gAudio.Pause()", "videoPlayButton.OnClick = VideoPlay", "audioPlayButton.OnClick = AudioPlay" })
    if (!mediaManualSample.Contains(expected, StringComparison.Ordinal))
        throw new Exception("Android media manual sample is missing command coverage: " + expected);

var mediaSource = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "src", "XPScript.Compiler", "UIFormMediaButtonsPostProcessor.cs"));
if (!mediaSource.Contains("normalized = \"assets/\" + normalized;", StringComparison.Ordinal))
    throw new Exception("UIForm image/media references must normalize relative paths into the assets root.");

var desktopWebViewSource = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "src", "XPScript.UI.Desktop", "DesktopWebViewHost.cs"));
if (!desktopWebViewSource.Contains("ResolveSourceUri(source)", StringComparison.Ordinal) ||
    !desktopWebViewSource.Contains("Path.Combine(AppContext.BaseDirectory, normalized)", StringComparison.Ordinal))
    throw new Exception("Desktop WebView must resolve local UIForm assets.");

var desktopFormSource = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "src", "XPScript.UI.Desktop", "DesktopFormHost.cs"));
foreach (var expected in new[] { "MediaCommand", "document.querySelector('audio,video').play()", "currentTime*1000", "playbackRate" })
    if (!desktopFormSource.Contains(expected, StringComparison.Ordinal))
        throw new Exception("Desktop media command regression is missing: " + expected);
if (!desktopFormSource.Contains("DesktopImageHost.Create(request.BootImage", StringComparison.Ordinal))
    throw new Exception("Desktop UIForm must render BootImage through the shared asset-aware image host.");

if (!desktopFormSource.Contains("request.BootText", StringComparison.Ordinal))
    throw new Exception("Desktop UIForm must render BootText persistently with BootImage.");

foreach (var expected in new[] { "ParentId", "GetContainerContent(editor)", "field.ParentId", "CreatePanelContainer", "CreateScrollContainer" })
    if (!desktopFormSource.Contains(expected, StringComparison.Ordinal) && expected != "ParentId")
        throw new Exception("Desktop nested UIForm container regression is missing: " + expected);
var desktopBridgeSource = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "src", "XPScript.UI.Desktop", "DesktopBridgeContracts.cs"));
if (!desktopBridgeSource.Contains("ParentId", StringComparison.Ordinal))
    throw new Exception("Desktop UIForm bridge must carry component parent identity.");

if (!desktopFormSource.Contains("request.DefaultButtonCornerRadius is double defaultButtonRadius", StringComparison.Ordinal))
    throw new Exception("Desktop default OK/Cancel radius must only override the platform theme when explicitly configured.");

if (!uiExtensionSource.Contains("SetDefaultButtonCornerRadius", StringComparison.Ordinal) ||
    !uiExtensionSource.Contains("ClearDefaultButtonCornerRadius", StringComparison.Ordinal))
{
    var mediaButtonsSourceForRadius = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "src", "XPScript.Compiler", "UIFormMediaButtonsPostProcessor.cs"));
    if (!mediaButtonsSourceForRadius.Contains("SetDefaultButtonCornerRadius", StringComparison.Ordinal) ||
        !mediaButtonsSourceForRadius.Contains("ClearDefaultButtonCornerRadius", StringComparison.Ordinal) ||
        !mediaButtonsSourceForRadius.Contains("DefaultButtonCornerRadius.HasValue", StringComparison.Ordinal))
        throw new Exception("Shared UIForm default button radius API/theme-preserving web rendering is missing.");
}



if (!uiExtensionSource.Contains("xpscript-uiform-boot-image", StringComparison.Ordinal) ||
    !uiExtensionSource.Contains("xpscript-uiform-boot-text", StringComparison.Ordinal))
    throw new Exception("Server-rendered UIForm must render persistent boot image/text content.");
if (!uiExtensionSource.Contains("private readonly List<XPScriptUIButton> _buttons = [];", StringComparison.Ordinal))
    throw new Exception("UIForm base runtime must declare its button collection before ApplyDefaults.");
foreach (var expected in new[] { "data-component-id", "data-parent-id", "xpscript-uiform-container-children" })
    if (!uiExtensionSource.Contains(expected, StringComparison.Ordinal))
        throw new Exception("Server-rendered nested UIForm container support is missing: " + expected);
var uiFormWebPartialSource = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "src", "XPScript.Compiler", "UIFormWebPartialRefreshPostProcessor.cs"));
if (!uiExtensionSource.Contains("\"ListView\" or \"MultiListBox\" or \"MultiSelect\" or \"CheckBoxGroup\" or \"LookupField\" or \"AutoCompleteField\"", StringComparison.Ordinal) ||
    !uiExtensionSource.Contains("public void ClearOptions()", StringComparison.Ordinal) ||
    !uiExtensionSource.Contains("public void SetOptions(object? values)", StringComparison.Ordinal) ||
    !uiFormWebPartialSource.Contains("partialFields", StringComparison.Ordinal))
    throw new Exception("UIForm.ClearOptions compatibility surface is incomplete.");



var browserWasmSource = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "src", "XPScript.Web.Compiler", "XpsBrowserWasmCompiler.cs"));
if (!browserWasmSource.Contains("UIFormAppAssets.CopyAssetsToDirectory(sourcePath, appRoot)", StringComparison.Ordinal))
    throw new Exception("Browser-WASM UIForm bundles must publish the shared assets directory.");
foreach (var expected in new[] { "if(type==='filefield')", "e.type='file'", "editor.files[0].name", "applyLookupOptions", "autocompletefield", "componentContainers", "xpscript-uiform-container", "field.parentId" })
    if (!browserWasmSource.Contains(expected, StringComparison.Ordinal))
        throw new Exception("Browser-WASM FileField upload rendering is incomplete: " + expected);
var browserRichMediaSource = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "src", "XPScript.UI.Browser", "BrowserRichMediaHost.cs"));
foreach (var expected in new[] { "type is \"LookupField\" or \"AutoCompleteField\"", "datalist", "existing.SetProperty(\"list\", listId)" })
    if (!browserRichMediaSource.Contains(expected, StringComparison.Ordinal))
        throw new Exception("Browser-WASM extended field rendering is incomplete: " + expected);

var compilerSource = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "src", "XPScript.Compiler", "CompilerDriver.cs"));
if (!uiProject.Contains($"<PackageReference Include=\"Avalonia.Controls.WebView\" Version=\"{ApplicationDependencyCatalog.AvaloniaWebViewVersion}\" />", StringComparison.Ordinal))
    throw new Exception("Android UIForm generated project must include Avalonia.Controls.WebView for shared WebView support.");
if (!compilerSource.Contains("<PackageReference Include=\"Xamarin.AndroidX.Media3.ExoPlayer\" Version=\"1.11.1\" />", StringComparison.Ordinal) ||
    !compilerSource.Contains("<PackageReference Include=\"Xamarin.AndroidX.Media3.Ui\" Version=\"1.11.1\" />", StringComparison.Ordinal))
    throw new Exception("Android UIForm generated project must include the synchronized Media3 dependencies.");

var androidMedia3Source = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "src", "XPScript.UI.Android", "AndroidMedia3Player.cs"));
foreach (var expected in new[] { "AndroidX.Media3.ExoPlayer", "AndroidX.Media3.UI", "IExoPlayer", "ExoPlayerBuilder", "global::Android.Net.Uri", "Media3 source must be an absolute" })
    if (!androidMedia3Source.Contains(expected, StringComparison.Ordinal))
        throw new Exception("Android Media3 player regression is missing: " + expected);

var generatedVideoHost = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "src", "XPScript.Compiler", "AndroidUIHostSource.cs"));
foreach (var expected in new[] { "AndroidX.Media3.ExoPlayer", "AndroidX.Media3.UI", "GeneratedAndroidMedia3Player", "GeneratedAndroidVideoControl", "global::Android.Net.Uri" })
    if (!generatedVideoHost.Contains(expected, StringComparison.Ordinal))
        throw new Exception("Generated Android Video host regression is missing: " + expected);
if (!generatedVideoHost.Contains("if (type is \"LookupField\" or \"AutoCompleteField\")", StringComparison.Ordinal) ||
    !generatedVideoHost.Contains("if (args.Property == ComboBox.TextProperty) DispatchFieldChange(name, comboBox.Text ?? string.Empty, autocompleteText: true)", StringComparison.Ordinal) ||
    !generatedVideoHost.Contains("eventCallback((hasSearchHandler ? \"search:\" : \"change:\") + fieldName, value)", StringComparison.Ordinal) ||
    !generatedVideoHost.Contains("eventCallback(\"change:\" + fieldName, value)", StringComparison.Ordinal))
    throw new Exception("Android UIAutoComplete and UILookup must dispatch typed text changes to OnSearch.");

var mediaSample = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "samples", "android-uiform-media-manual-test.xps"));
foreach (var expected in new[] { "video.Source = \"https://", "audio.Source = \"https://", "videoPlayButton.OnClick = VideoPlay", "audioPlayButton.OnClick = AudioPlay", "Call gVideo.Play()", "Call gAudio.Play()", "MEDIA TEST VIDEO PLAY REQUEST: PASS", "MEDIA TEST AUDIO PLAY REQUEST: PASS" })
    if (!mediaSample.Contains(expected, StringComparison.Ordinal))
        throw new Exception("Android media playback sample regression is missing: " + expected);

if (!compilerSource.Contains("outputPath += \".apk\";", StringComparison.Ordinal))
    throw new Exception("Android compiler output is not normalized to an .apk path.");

if (!compilerSource.Contains("phase + \" (step \" + _phaseActivity + \")\"", StringComparison.Ordinal) ||
    !compilerSource.Contains("Math.Min(nextMilestone - 1, Math.Max(_percent, mapped) + 1)", StringComparison.Ordinal))
    throw new Exception("Android publish progress must expose repeated long-running publish phases as visible substeps.");

var compilerCommandLineSource = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "src", "XPScript.Compiler", "XPScriptCompilerCommandLine.cs"));
if ((!compilerCommandLineSource.Contains("else if (args[i] == \"--info\")", StringComparison.Ordinal) &&
     !compilerCommandLineSource.Contains("else if (Is(args[i], \"--info\"))", StringComparison.Ordinal)) ||
    !compilerCommandLineSource.Contains("if (result.Success && (info || debug))", StringComparison.Ordinal) ||
    !compilerCommandLineSource.Contains("WriteArtifactSize(executablePath);", StringComparison.Ordinal) ||
    !compilerCommandLineSource.Contains("Output: {path} ({mib:F2} MiB, {bytes:N0} bytes)", StringComparison.Ordinal))
    throw new Exception("Compile/run --info and --debug must report the produced artifact size.");

var toolResolverSource = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "src", "XPScript.Compiler", "CompilerToolResolver.cs"));
if (!toolResolverSource.Contains("info.ResolveLinkTarget(returnFinalTarget: true)", StringComparison.Ordinal) ||
    !toolResolverSource.Contains("resolvedPath = Path.GetFullPath(target.FullName);", StringComparison.Ordinal))
    throw new Exception("Resolved dotnet host paths must point to the final executable target before deriving the SDK root.");

var buildEnvironmentSource = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "src", "XPScript.Compiler", "CompilerBuildEnvironment.cs"));
if (!buildEnvironmentSource.Contains("&& !usesAndroidUi", StringComparison.Ordinal))
    throw new Exception("Android UIForm builds must not inherit desktop Avalonia package references.");
if (!buildEnvironmentSource.Contains("var writeDirectoryProps = !usesAndroidUi;", StringComparison.Ordinal))
    throw new Exception("Android UIForm builds must not duplicate generated project metadata through Directory.Build.props.");
if (!buildEnvironmentSource.Contains("var isolateNuGetPackages = !IsAndroidPublish(startInfo);", StringComparison.Ordinal) ||
    !buildEnvironmentSource.Contains("DOTNET_HOST_PATH", StringComparison.Ordinal) ||
    !buildEnvironmentSource.Contains("MSBUILD_EXE_PATH", StringComparison.Ordinal))
    throw new Exception("Android publish must use the standard NuGet cache and propagate the selected .NET/MSBuild host paths.");


foreach (var expected in new[]
{
    "System.Environment.ExitCode = 0;",
    "if (System.Environment.ExitCode == 0)",
    "\"XPSCRIPT-EXIT=\" + System.Environment.ExitCode"
})
{
    if (!code.Contains(expected, StringComparison.Ordinal))
        throw new Exception("Android host exit-code regression is missing: " + expected);
}

var uiFormRegressionSample = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "samples", "android-uiform-regression.xps"));
foreach (var expected in new[] { "UIForm(\"Android UIForm Regression\")", "New UIText(\"name\")", "New UITextArea(\"notes\")", "New UICheckBox(\"enabled\")", "AddTab(\"details\", \"Details\")", "AddGrid(\"detailsGrid\", 2)", "detailsGrid.TabName = \"details\"", "email.Position.ColumnSpan = 2", "Application.Debug.Info" })
{
    if (!uiFormRegressionSample.Contains(expected, StringComparison.Ordinal))
        throw new Exception("Android UIForm regression sample is incomplete: " + expected);
}
var carouselSample = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "samples", "android-carousel-api.xps"));
foreach (var expected in new[] { "New UICarousel(\"slides\")", "carousel.Source = Array(first, second, third)", "carousel.CarouselIndex = 1", "carousel.CarouselLoop = True", "carousel.CarouselAutoAdvance = 3000", "imageComponent.Source = first" })
    if (!carouselSample.Contains(expected, StringComparison.Ordinal))
        throw new Exception("Android Carousel regression sample is incomplete: " + expected);
var scrollViewSample = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "samples", "android-scrollview-api.xps"));
foreach (var expected in new[] { "New UIScrollView(\"content\")", "form.Add(scroll)", "ANDROID-SCROLLVIEW-STATE=ready" })
    if (!scrollViewSample.Contains(expected, StringComparison.Ordinal))
        throw new Exception("Android ScrollView regression sample is incomplete: " + expected);
var listViewSample = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "samples", "android-listview-api.xps"));
foreach (var expected in new[] { "New UIListView(\"items\")", "list.AddColumn(\"name\", \"Name\")", "list.Data = rows", "ANDROID-LISTVIEW-STATE=ready" })
    if (!listViewSample.Contains(expected, StringComparison.Ordinal))
        throw new Exception("Android ListView regression sample is incomplete: " + expected);
var cameraSample = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "samples", "android-uiform-camera-preview.xps"));
foreach (var expected in new[] { "New UICameraPreview(\"camera\")", "form.Add(preview)", "ANDROID-CAMERA-STATE=ready" })
    if (!cameraSample.Contains(expected, StringComparison.Ordinal))
        throw new Exception("Android CameraPreview regression sample is incomplete: " + expected);
var sliderSample = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "samples", "android-slider-api.xps"));
foreach (var expected in new[] { "New UIRange(\"volume\")", "slider.Value = 0.75", "slider.Step = 0.25", "ANDROID-SLIDER-STATE=ready" })
    if (!sliderSample.Contains(expected, StringComparison.Ordinal))
        throw new Exception("Android Slider regression sample is incomplete: " + expected);
var progressActivitySample = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "samples", "android-progress-activity-api.xps"));
foreach (var expected in new[] { "New UIProgressBar(\"progress\")", "progress.Value = 0.5", "progress.IsIndeterminate = False", "New UIActivityIndicator(\"loading\")", "activity.IsRunning = True" })
    if (!progressActivitySample.Contains(expected, StringComparison.Ordinal))
        throw new Exception("Android ProgressBar/ActivityIndicator regression sample is incomplete: " + expected);
var switchSample = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "samples", "android-switch-api.xps"));
foreach (var expected in new[] { "New UISwitch(\"enabled\")", "enabled.SelectedValue = True" })
    if (!switchSample.Contains(expected, StringComparison.Ordinal))
        throw new Exception("Android Switch regression sample is incomplete: " + expected);
var iconSample = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "samples", "android-icon-api.xps"));
foreach (var expected in new[] { "New UIIcon(\"status\")", "icon.IconName = \"check\"" })
    if (!iconSample.Contains(expected, StringComparison.Ordinal))
        throw new Exception("Android Icon regression sample is incomplete: " + expected);
var cardPanelSample = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "samples", "android-card-panel-api.xps"));
foreach (var expected in new[] { "New UICard(\"summary\")", "New UIPanel(\"details\")", "form.Add(card)", "form.Add(panel)" })
    if (!cardPanelSample.Contains(expected, StringComparison.Ordinal))
        throw new Exception("Android Card/Panel regression sample is incomplete: " + expected);
var completeControlsSample = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "samples", "android-uiform-controls-api.xps"));
if (!completeControlsSample.Contains("GetComponentById", StringComparison.Ordinal)) throw new Exception("Android controls sample must exercise UIForm.GetComponentById.");
if (!completeControlsSample.Contains("GetComponentsByType", StringComparison.Ordinal)) throw new Exception("Android controls sample must exercise UIForm.GetComponentsByType.");
if (!completeControlsSample.Contains("Parent.Type", StringComparison.Ordinal)) throw new Exception("Android controls sample must exercise component Parent traversal.");
foreach (var expected in new[] { "New UIProgressBar(\"progress\")", "New UIActivityIndicator(\"activity\")", "New UIRange(\"volume\")", "slider.Step = 0.05", "New UISwitch(\"enabled\")", "New UIPanel(\"details\")", "panel.Add(panelTitle)", "New UIScrollView(\"content\")", "New UIListView(\"items\")", "modeField.AddOption(\"Standard\")", "modeField.ClearOptions()", "New UIDate(\"dateValue\")", "New UITime(\"timeValue\")", "New UIDateTime(\"dateTimeValue\")", "New UIMonth(\"monthValue\")", "New UIColor(\"colorValue\")", "New UITextArea(\"notes\")", "New UIPassword(\"secret\")", "New UINumber(\"quantity\")", "New UICameraPreview(\"camera\")", "New UICarousel(\"slides\")", "carousel.CarouselIndex = 0", "carousel.CarouselLoop = True", "carousel.CarouselAutoAdvance = 3000", "localProduct.AddOption(\"Keyboard\")", "localProduct.ClearOptions()", "New UIMap(\"map\")", "New UIDocumentViewer(\"document\")", "New UIVideo(\"youtube\")", "youtube.RunOnLoad = True", "https://www.openstreetmap.org/", "dQw4w9WgXcQ", "New UIAudio(\"audio\")", "audio.PlaybackPosition = 0", "audio.Duration = 120", "audio.Volume = 0.8", "audio.AutoPlay = False", "audio.Loop = False", "audio.Muted = False", "audio.PlaybackRate = 1", "audio.Play()", "audio.Pause()", "video.Source" })
    if (!completeControlsSample.Contains(expected, StringComparison.Ordinal))
        throw new Exception("Complete Android UIForm controls sample is missing: " + expected);
var hierarchySample = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "samples", "uiform-component-hierarchy.xps"));
foreach (var expected in new[] { "New UIPanel(\"details\")", "form.Add(panel)", "panel.Add(title)", "title.Parent.Id", "GetComponentById(\"title\")" })
    if (!hierarchySample.Contains(expected, StringComparison.Ordinal))
        throw new Exception("UIForm component hierarchy AST sample is incomplete: " + expected);

var layoutRuntimeSource = uiExtensionSource;
foreach (var expected in new[]
{
    "UIForm grid name is invalid.",
    "already exists.",
    "UIForm grid column count must be between 1 and 64.",
    "UIForm tab '{tab}' does not exist.",
    "UIForm grid '{gridName}' already exists."
})
{
    if (!layoutRuntimeSource.Contains(expected, StringComparison.Ordinal))
        throw new Exception("Named-grid validation regression is missing: " + expected);
}

var manualUiFormSample = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "samples", "android-uiform-manual-test.xps"));
foreach (var expected in new[]
{
    "Android UIForm Manual Test",
    "TEST STARTUP: PASS",
    "Verify Input",
    "TEST BUTTON HANDLER: PASS",
    "TEST TOUCH: PASS",
    "TEST LAYOUT/SCROLL: PASS",
    "TEST FOCUS/KEYBOARD: PASS",
    "TEST VALIDATION: PASS",
    "form.BootText = \"Loading Android UIForm manual test\"",
    "AddGrid(\"detailsGrid\", 2)",
    "numberField.Position.ColumnSpan = 2",
    "Dim dateField As New UIDate(\"dateValue\")",
    "Dim timeField As New UITime(\"timeValue\")",
    "Dim dateTimeField As New UIDateTime(\"dateTimeValue\")",
    "Dim monthField As New UIMonth(\"monthValue\")",
    "Dim colorField As New UIColor(\"colorValue\")",
    "Dim browser As New UIWebView(\"webPreview\")",
    "browser.Source = \"https://example.com\"",
    "Dim testImage As New UIImage(\"testImage\")",
    "testImage.Source = \"Android/test-image.png\"",
    "choiceField.OnChange = ChoiceChanged",
    "Dim lookupField As New UIAutoComplete(\"productLookup\")",
    "lookupField.OnSearch = FindProducts",
    "lookupField.OnChange = LookupChanged",
    "Function FindProducts(query As String) As XPJsonArray",
    "TEST AUTOCOMPLETE SEARCH QUERY: \" & query",
    "Sub LookupChanged(evt As UIEventObject)",
    "TEST AUTOCOMPLETE CHANGE EVENT TYPE: \" & evt.EventType",
    "TEST AUTOCOMPLETE CHANGE CONTRACT: PASS",
    "Sub ChoiceChanged(evt As UIEventObject)",
    "TEST CHOICE EVENT ID: \" & evt.EventId",
    "TEST CHOICE EVENT TYPE: \" & evt.EventType",
    "TEST CHOICE EVENT VALUE: \" & CStr(evt.EventValue)",
    "TEST CHOICE EVENT CONTRACT: PASS",
    "nameField.CornerRadius = 12",
    "verifyButton.CornerRadius = 12",
    "XPSCRIPT-LIFECYCLE"
})
{
    if (!manualUiFormSample.Contains(expected, StringComparison.Ordinal))
        throw new Exception("Android manual UIForm verification sample is incomplete: " + expected);
}

foreach (var callbackHeader in new[]
{
    "Sub VerifyInput(evt As UIEventObject)",
    "Sub TouchPass(evt As UIEventObject)",
    "Sub LayoutPass(evt As UIEventObject)",
    "Sub KeyboardPass(evt As UIEventObject)"
    ,"Sub ChoiceChanged(evt As UIEventObject)"
})
{
    if (!manualUiFormSample.Contains(callbackHeader, StringComparison.Ordinal))
        throw new Exception("Android UIForm callback regression is missing its UIEventObject handler: " + callbackHeader);
}

var outputRegressionSample = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "samples", "android-debug-output-regression.xps"));
foreach (var expected in new[]
{
    "Print \"ANDROID-LINE=first\"",
    "Print \"ANDROID-VALUE=\" & 42",
    "Print \"ANDROID-BOOL=\" & True",
    "Print \"ANDROID-LINE=last\""
})
{
    if (!outputRegressionSample.Contains(expected, StringComparison.Ordinal))
        throw new Exception("Android multi-line output regression sample is incomplete: " + expected);
}

// Exercise the cache handoff: isolated CLI profiles must not discard the
// caller's populated NuGet package directory during Android UIForm publish.
var cacheProbeRoot = Path.Combine(Path.GetTempPath(), "android-cache-probe-" + Guid.NewGuid().ToString("N"));
var originalPackages = Environment.GetEnvironmentVariable("NUGET_PACKAGES");
var originalCliHome = Environment.GetEnvironmentVariable("DOTNET_CLI_HOME");
try
{
    Directory.CreateDirectory(cacheProbeRoot);
    File.WriteAllText(Path.Combine(cacheProbeRoot, "Program.cs"), "XPScriptUI.CreateForm(\"test\");");
    var environmentType = type.Assembly.GetType("XPScript.Compiler.CompilerBuildEnvironment", throwOnError: true)!;
    var configure = environmentType.GetMethod("Configure", BindingFlags.Public | BindingFlags.Static)!;
    var expectedPackages = Path.Combine(cacheProbeRoot, "caller-cache");
    foreach (var explicitCache in new[] { true, false })
    {
        Environment.SetEnvironmentVariable("NUGET_PACKAGES", explicitCache ? expectedPackages : null);
        Environment.SetEnvironmentVariable("DOTNET_CLI_HOME", cacheProbeRoot);
        var startInfo = new System.Diagnostics.ProcessStartInfo("dotnet");
        startInfo.ArgumentList.Add("publish");
        startInfo.ArgumentList.Add(Path.Combine(cacheProbeRoot, "Generated.csproj"));
        startInfo.ArgumentList.Add("-r");
        startInfo.ArgumentList.Add("android-x64");
        configure.Invoke(null, new object[] { startInfo, cacheProbeRoot });
        var expected = explicitCache ? expectedPackages : Path.Combine(cacheProbeRoot, ".nuget", "packages");
        if (startInfo.Environment["NUGET_PACKAGES"] != expected)
            throw new Exception("Android UIForm publish lost the caller's NuGet cache after profile isolation.");
    }
}
finally
{
    Environment.SetEnvironmentVariable("NUGET_PACKAGES", originalPackages);
    Environment.SetEnvironmentVariable("DOTNET_CLI_HOME", originalCliHome);
    Directory.Delete(cacheProbeRoot, recursive: true);
}

Console.WriteLine("ANDROID-COMPILER-PROBE=OK");
