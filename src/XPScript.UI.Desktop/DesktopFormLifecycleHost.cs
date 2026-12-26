using System.Collections.Concurrent;
using System.Text.Json;
using System.Windows.Input;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Controls.Primitives;
using Avalonia.Media;
using Avalonia.Threading;

namespace XPScript.UI.Desktop;

public static class DesktopFormLifecycleHost
{
    private sealed class CallbackCommand(Action execute) : ICommand
    {
        public event EventHandler? CanExecuteChanged { add { } remove { } }
        public bool CanExecute(object? parameter) => true;
        public void Execute(object? parameter) => execute();
    }
    public static void RunMacOS(Action script) => DesktopApplicationHost.RunMacOS(script);
    private static readonly ConcurrentDictionary<string, Window> Windows = new(StringComparer.Ordinal);
    private static Window? _activeWindow;

    internal static Window? GetActiveWindow()
        => _activeWindow is { IsVisible: true } active ? active : Windows.Values.LastOrDefault(window => window.IsVisible);

    public static string Show(string requestJson) => Show(requestJson, null);

    public static string Show(string requestJson, Func<string, string, string>? eventCallback)
    {
        ArgumentNullException.ThrowIfNull(requestJson);
        var root = ParseDetachedRequest(requestJson, out var instanceId);

        DesktopApplicationHost.EnsureStarted();
        Dispatcher.UIThread.Invoke(() => ShowCore(instanceId, root, eventCallback));
        return "{\"result\":\"Pending\",\"values\":{}}";
    }

    private static JsonElement ParseDetachedRequest(string requestJson, out string instanceId)
    {
        using var document = JsonDocument.Parse(requestJson);
        var root = document.RootElement.Clone();
        instanceId = root.TryGetProperty("instanceId", out var id) ? id.GetString() ?? string.Empty : string.Empty;
        if (instanceId.Length == 0) throw new ArgumentException("UIForm instance id is required.", nameof(requestJson));
        return root;
    }

    public static void Close(string instanceId)
    {
        if (string.IsNullOrWhiteSpace(instanceId)) return;
        DesktopApplicationHost.EnsureStarted();
        Dispatcher.UIThread.Invoke(() =>
        {
            if (Windows.TryGetValue(instanceId, out var window)) window.Close();
        });
    }

    public static bool IsVisible(string instanceId)
    {
        if (!Windows.TryGetValue(instanceId, out var window)) return false;
        if (Dispatcher.UIThread.CheckAccess()) return window.IsVisible;
        var visible = false;
        Dispatcher.UIThread.Invoke(() => visible = window.IsVisible);
        return visible;
    }

    public static void BringToFront(string instanceId)
    {
        if (Windows.TryGetValue(instanceId, out var window))
            Dispatcher.UIThread.Invoke(() => { window.Activate(); window.Topmost = true; window.Topmost = false; });
    }

    public static void Center(string instanceId)
    {
        if (Windows.TryGetValue(instanceId, out var window))
            Dispatcher.UIThread.Invoke(() =>
            {
                var area = window.Screens.Primary?.WorkingArea;
                if (area is null) { window.WindowStartupLocation = WindowStartupLocation.CenterScreen; return; }
                var bounds = area.Value;
                window.WindowStartupLocation = WindowStartupLocation.Manual;
                window.Position = new PixelPoint(bounds.X + (bounds.Width - (int)window.Width) / 2, bounds.Y + (bounds.Height - (int)window.Height) / 2);
            });
    }

    // Test-only seam for in-process Avalonia.Headless interaction. The public
    // UIForm bridge remains unchanged; the friend test assembly can inspect
    // the real generated window after Show has created it.
    internal static Window? GetWindowForTests(string instanceId)
    {
        if (string.IsNullOrWhiteSpace(instanceId)) return null;
        Window? result = null;
        if (Dispatcher.UIThread.CheckAccess())
            return Windows.TryGetValue(instanceId, out result) ? result : null;
        Dispatcher.UIThread.Invoke(() => Windows.TryGetValue(instanceId, out result));
        return result;
    }

    internal static Window? GetAnyWindowForTests()
        => Windows.Values.FirstOrDefault();

    private static void ShowCore(string instanceId, JsonElement root, Func<string, string, string>? eventCallback)
    {
        if (Windows.TryGetValue(instanceId, out var existing))
        {
            _activeWindow = existing;
            existing.Activate();
            return;
        }

        var panel = new StackPanel { Spacing = 8, Margin = new Avalonia.Thickness(16), MinHeight = 400, VerticalAlignment = VerticalAlignment.Top };
        var editors = new Dictionary<string, Control>(StringComparer.OrdinalIgnoreCase);
        var fields = root.TryGetProperty("fields", out var fieldArray) && fieldArray.ValueKind == JsonValueKind.Array
            ? fieldArray.EnumerateArray().Select(x => x.Clone()).ToArray()
            : Array.Empty<JsonElement>();
        var hiddenValues = fields.Where(field => Read(field, "type", string.Empty).Equals("HiddenField", StringComparison.OrdinalIgnoreCase))
            .ToDictionary(field => Read(field, "name", string.Empty), field => Read(field, "value", string.Empty), StringComparer.OrdinalIgnoreCase);
        var containers = new Dictionary<string, Control>(StringComparer.OrdinalIgnoreCase);
        var containerContents = new Dictionary<string, StackPanel>(StringComparer.OrdinalIgnoreCase);
        var grids = root.TryGetProperty("grids", out var gridArray) && gridArray.ValueKind == JsonValueKind.Array
            ? gridArray.EnumerateArray().Select(grid => grid.Clone()).ToArray()
            : Array.Empty<JsonElement>();
        var gridControls = new Dictionary<string, Grid>(StringComparer.OrdinalIgnoreCase);
        bool IsEnabledByAncestors(JsonElement field)
        {
            var parentId = Read(field, "parentId", string.Empty);
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            while (parentId.Length > 0 && seen.Add(parentId))
            {
                if (containers.TryGetValue(parentId, out var parent) && !parent.IsEnabled) return false;
                if (gridControls.TryGetValue(parentId, out var gridParent) && !gridParent.IsEnabled) return false;
                var parentField = fields.FirstOrDefault(candidate => Read(candidate, "id", Read(candidate, "name", string.Empty)).Equals(parentId, StringComparison.OrdinalIgnoreCase));
                if (parentField.ValueKind == JsonValueKind.Object) parentId = Read(parentField, "parentId", string.Empty);
                else if (gridControls.TryGetValue(parentId, out var ancestorGrid)) parentId = Read(grids.FirstOrDefault(grid => Read(grid, "id", Read(grid, "name", string.Empty)).Equals(parentId, StringComparison.OrdinalIgnoreCase)), "parentId", string.Empty);
                else break;
            }
            return true;
        }
        bool IsVisibleByAncestors(JsonElement field)
        {
            var parentId = Read(field, "parentId", string.Empty);
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            while (parentId.Length > 0 && seen.Add(parentId))
            {
                if (containers.TryGetValue(parentId, out var parent) && !parent.IsVisible) return false;
                if (gridControls.TryGetValue(parentId, out var gridParent) && !gridParent.IsVisible) return false;
                var parentField = fields.FirstOrDefault(candidate => Read(candidate, "id", Read(candidate, "name", string.Empty)).Equals(parentId, StringComparison.OrdinalIgnoreCase));
                if (parentField.ValueKind == JsonValueKind.Object) parentId = Read(parentField, "parentId", string.Empty);
                else if (gridControls.TryGetValue(parentId, out var ancestorGrid)) parentId = Read(grids.FirstOrDefault(grid => Read(grid, "id", Read(grid, "name", string.Empty)).Equals(parentId, StringComparison.OrdinalIgnoreCase)), "parentId", string.Empty);
                else break;
            }
            return true;
        }
        foreach (var field in fields.Where(field => Read(field, "type", string.Empty) is "Card" or "Panel" or "ScrollView"))
        {
            var type = Read(field, "type", "TextField");
            var name = Read(field, "name", string.Empty);
            var label = Read(field, "label", name);
            var content = new StackPanel { Spacing = 4 };
            var padding = ReadDouble(field, "padding", 0);
            var background = TryParseBrush(Read(field, "background", string.Empty));
            Control container = type == "ScrollView"
                ? new Border
                {
                    Padding = new Avalonia.Thickness(padding),
                    Background = background,
                    Child = new ScrollViewer { Content = content, MaxHeight = 320 }
                }
                : new Border { BorderBrush = Brushes.Gray, BorderThickness = new Avalonia.Thickness(1), Padding = new Avalonia.Thickness(padding > 0 ? padding : 8), Background = background, Child = content, CornerRadius = new CornerRadius(ReadDouble(field, "cornerRadius", 0)) };
            if (label.Length > 0 && type is "Card" or "Panel") content.Children.Add(new TextBlock { Text = label });
            ApplyLifecycleFieldProperties(field, container);
            containers[name] = container;
            containerContents[name] = content;
            var componentId = Read(field, "id", string.Empty);
            if (componentId.Length > 0)
            {
                containers[componentId] = container;
                containerContents[componentId] = content;
            }
            editors[name] = container;
        }

        foreach (var gridDefinition in grids)
        {
            var name = Read(gridDefinition, "id", Read(gridDefinition, "name", string.Empty));
            var columns = gridDefinition.TryGetProperty("columns", out var columnsValue) && columnsValue.TryGetInt32(out var count) ? Math.Clamp(count, 1, 24) : 1;
            var grid = new Grid { IsEnabled = ReadBool(gridDefinition, "enabled", true), IsVisible = ReadBool(gridDefinition, "visible", true) };
            for (var index = 0; index < columns; index++) grid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
            gridControls[name] = grid;
            var gridId = Read(gridDefinition, "id", string.Empty);
            var gridName = Read(gridDefinition, "name", string.Empty);
            if (gridName.Length > 0) gridControls[gridName] = grid;
            if (gridId.Length > 0) gridControls[gridId] = grid;
            editors[name] = grid;
        }

        foreach (var field in fields.Where(field => Read(field, "type", string.Empty) is "Card" or "Panel" or "ScrollView"))
        {
            var name = Read(field, "name", string.Empty);
            if (!containers.TryGetValue(name, out var container) || !containerContents.TryGetValue(name, out var content)) continue;
            var parentId = Read(field, "parentId", string.Empty);
            if (parentId.Length > 0 && containerContents.TryGetValue(parentId, out var parent)) parent.Children.Add(container);
            else if (parentId.Length > 0 && gridControls.TryGetValue(parentId, out var parentGrid)) AddGridChild(parentGrid, container, field);
            else panel.Children.Add(container);
        }
        foreach (var gridDefinition in grids)
        {
            var id = Read(gridDefinition, "id", Read(gridDefinition, "name", string.Empty));
            var parentId = Read(gridDefinition, "parentId", string.Empty);
            var grid = gridControls[id];
            if (parentId.Length > 0 && containerContents.TryGetValue(parentId, out var parent)) parent.Children.Add(grid);
            else if (parentId.Length > 0 && gridControls.TryGetValue(parentId, out var parentGrid)) AddGridChild(parentGrid, grid, gridDefinition);
            else panel.Children.Add(grid);
        }

        foreach (var field in fields)
        {
            var type = Read(field, "type", "TextField");
            var name = Read(field, "name", string.Empty);
            if (type.Equals("HiddenField", StringComparison.OrdinalIgnoreCase) || type is "Card" or "Panel" or "ScrollView") continue;
            var label = Read(field, "label", name);
            var wrap = new StackPanel { Spacing = 4 };
            if (label.Length > 0 && !type.Equals("CheckBox", StringComparison.OrdinalIgnoreCase) && !type.Equals("Icon", StringComparison.OrdinalIgnoreCase)) wrap.Children.Add(new TextBlock { Text = label });
            var editor = CreateEditor(instanceId, field, type, name, label);
            ApplyLifecycleFieldProperties(field, editor);
            editor.IsEnabled = editor.IsEnabled && IsEnabledByAncestors(field);
            editor.IsVisible = editor.IsVisible && IsVisibleByAncestors(field);
            if (type.Equals("ActivityIndicator", StringComparison.OrdinalIgnoreCase))
                editor.IsVisible = ReadBool(field, "activityRunning", true);
            editors[name] = editor;
            wrap.Children.Add(editor);
            var parentId = Read(field, "parentId", string.Empty);
            if (parentId.Length > 0 && containerContents.TryGetValue(parentId, out var parent)) parent.Children.Add(wrap);
            else if (parentId.Length > 0 && gridControls.TryGetValue(parentId, out var parentGrid)) AddGridChild(parentGrid, wrap, field);
            else panel.Children.Add(wrap);
        }

        static void AddGridChild(Grid grid, Control child, JsonElement position)
        {
            var row = Math.Max(0, ReadInt(position, "layoutRow", 1) - 1);
            var column = Math.Max(0, ReadInt(position, "layoutColumn", 1) - 1);
            var columnSpan = Math.Max(1, ReadInt(position, "columnSpan", 1));
            var rowSpan = Math.Max(1, ReadInt(position, "rowSpan", 1));
            while (grid.RowDefinitions.Count < row + rowSpan) grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            while (grid.ColumnDefinitions.Count < column + columnSpan) grid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
            Grid.SetRow(child, row);
            Grid.SetColumn(child, column);
            Grid.SetRowSpan(child, rowSpan);
            Grid.SetColumnSpan(child, columnSpan);
            grid.Children.Add(child);
        }

        void ApplyCallbackState(string stateJson)
        {
            if (string.IsNullOrWhiteSpace(stateJson)) return;
            using var state = JsonDocument.Parse(stateJson);
            if (!state.RootElement.TryGetProperty("fields", out var returnedFields) || returnedFields.ValueKind != JsonValueKind.Array) return;
            foreach (var returned in returnedFields.EnumerateArray())
            {
                var name = Read(returned, "name", string.Empty);
                if (!editors.TryGetValue(name, out var editor)) continue;
                var fieldType = Read(fields.FirstOrDefault(field => Read(field, "name", string.Empty).Equals(name, StringComparison.OrdinalIgnoreCase)), "type", string.Empty);
                if (returned.TryGetProperty("value", out var value) && value.ValueKind == JsonValueKind.String)
                {
                    switch (editor)
                    {
                        case TextBox text: text.Text = value.GetString() ?? string.Empty; break;
                        case ComboBox combo: combo.Text = value.GetString() ?? string.Empty; break;
                        case CheckBox check: check.IsChecked = value.GetString()?.Equals("true", StringComparison.OrdinalIgnoreCase) == true; break;
                        case DesktopColorFieldEditor colorEditor: colorEditor.ValueEditor.Text = value.GetString() ?? string.Empty; break;
                        case CalendarDatePicker datePicker:
                            datePicker.SelectedDate = DateTime.TryParseExact(value.GetString(), "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var selectedDate) ? selectedDate.Date : null;
                            break;
                        case TimePicker timePicker:
                            timePicker.SelectedTime = TimeSpan.TryParseExact(value.GetString(), new[] { "hh\\:mm", "hh\\:mm\\:ss" }, System.Globalization.CultureInfo.InvariantCulture, out var selectedTime) ? selectedTime : null;
                            break;
                        case StackPanel { Children.Count: 2 } dateTime when dateTime.Children[0] is CalendarDatePicker date && dateTime.Children[1] is TimePicker time:
                            if (DateTime.TryParse(value.GetString(), System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var selectedDateTime))
                            {
                                date.SelectedDate = selectedDateTime.Date;
                                time.SelectedTime = selectedDateTime.TimeOfDay;
                            }
                            break;
                        case StackPanel { Children.Count: 2 } month when month.Children[0] is NumericUpDown year && month.Children[1] is ComboBox monthValue:
                            if (DateTime.TryParseExact(value.GetString(), "yyyy-MM", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var selectedMonth))
                            {
                                year.Value = selectedMonth.Year;
                                monthValue.SelectedIndex = selectedMonth.Month - 1;
                            }
                            break;
                        case ListBox list when list.SelectionMode == SelectionMode.Single:
                            list.SelectedItem = value.GetString() ?? string.Empty;
                            break;
                        case Button fileButton when fieldType is "FileField" or "CameraPreview":
                            fileButton.Tag = value.GetString() ?? string.Empty;
                            fileButton.Content = fileButton.Tag;
                            break;
                    }
                }
                if (returned.TryGetProperty("values", out var values) && values.ValueKind == JsonValueKind.Array && editor is ListBox multiList)
                {
                    var selected = values.EnumerateArray().Where(item => item.ValueKind == JsonValueKind.String)
                        .Select(item => item.GetString() ?? string.Empty).ToHashSet(StringComparer.Ordinal);
                    var selectedItems = multiList.SelectedItems;
                    if (selectedItems is null) continue;
                    selectedItems.Clear();
                    foreach (var item in multiList.ItemsView.OfType<object>().Where(item => selected.Contains(item?.ToString() ?? string.Empty)))
                        selectedItems.Add(item);
                }
                if (returned.TryGetProperty("enabled", out var enabled) && enabled.ValueKind is JsonValueKind.True or JsonValueKind.False)
                    editor.IsEnabled = enabled.GetBoolean();
            }
        }

        string SerializeEditorState()
        {
            var values = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
            foreach (var field in fields)
            {
                var name = Read(field, "name", string.Empty);
                if (hiddenValues.TryGetValue(name, out var hiddenValue))
                {
                    values[name] = hiddenValue;
                    continue;
                }
                if (!editors.TryGetValue(name, out var editor)) continue;
                var type = Read(field, "type", "TextField");
                if (type.Equals("MultiListBox", StringComparison.OrdinalIgnoreCase) && editor is ListBox list)
                {
                    values[name] = list.SelectedItems?.Cast<object?>().Select(item => item?.ToString() ?? string.Empty).ToArray()
                        ?? Array.Empty<string>();
                }
                else
                {
                    values[name] = editor is Button { Tag: JsonElement fileValue } ? fileValue : editor is Button button ? button.Tag?.ToString() ?? string.Empty : ReadEditor(editor);
                }
            }
            return JsonSerializer.Serialize(values);
        }

        var footerButtons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Spacing = 8 };
        if (root.TryGetProperty("buttons", out var buttonArray) && buttonArray.ValueKind == JsonValueKind.Array)
        {
            var buttonIndex = 0;
            var automationNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var buttonDefinition in buttonArray.EnumerateArray())
            {
                var callbackName = Read(buttonDefinition, "name", string.Empty);
                var buttonName = Read(buttonDefinition, "id", string.Empty);
                if (buttonName.Length == 0) buttonName = callbackName;
                if (buttonName.Length == 0) buttonName = $"button-{++buttonIndex}";
                var baseName = buttonName;
                var suffix = 2;
                while (!automationNames.Add(buttonName)) buttonName = baseName + "-" + suffix++;
                var button = new Button
                {
                    Content = Read(buttonDefinition, "label", buttonName),
                    IsVisible = ReadBool(buttonDefinition, "visible", true),
                    IsEnabled = ReadBool(buttonDefinition, "enabled", true),
                    MinWidth = 80,
                    MinHeight = 32,
                    Height = 32
                };
                AutomationProperties.SetName(button, buttonName);
                AutomationProperties.SetAutomationId(button, buttonName);
                // The generated callback dispatcher first applies the submitted
                // editor state so callbacks can read the current form values.
                void InvokeCallback()
                {
                    if (Environment.GetEnvironmentVariable("XAML_MCP") == "1")
                        button.Content = Read(buttonDefinition, "label", buttonName) + " (clicked)";
                    var callbackState = eventCallback?.Invoke("button:" + callbackName, SerializeEditorState());
                    if (callbackState is not null) ApplyCallbackState(callbackState);
                }
                button.Command = new CallbackCommand(InvokeCallback);
                footerButtons.Children.Add(button);
            }
        }

        var close = new Button { Content = "Close", HorizontalAlignment = HorizontalAlignment.Right, MinWidth = 80 };
        footerButtons.Children.Add(close);
        var formLayout = new Grid();
        formLayout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Star });
        formLayout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var scroll = new ScrollViewer { Content = panel };
        Grid.SetRow(scroll, 0);
        formLayout.Children.Add(scroll);
        var footer = new Border { Padding = new Avalonia.Thickness(16, 8, 16, 12), Child = footerButtons };
        Grid.SetRow(footer, 1);
        formLayout.Children.Add(footer);
        var window = new Window
        {
            Title = Read(root, "title", string.Empty),
            CanResize = ReadBool(root, "resizable", true),
            Width = ReadInt(root, "width", 640),
            Height = ReadInt(root, "height", 480),
            Icon = DesktopWindowIcon.Load(Read(root, "applicationIcon", string.Empty)),
            Topmost = OperatingSystem.IsWindows() && Environment.GetEnvironmentVariable("XAML_MCP") == "1",
            Content = formLayout
        };
        _activeWindow = window;
        window.Activated += (_, _) => _activeWindow = window;
        ApplyPosition(window, root);
        Windows[instanceId] = window;
        close.Click += (_, _) => window.Close();
        if (eventCallback is not null)
        {
            foreach (var field in fields.Where(field => Read(field, "type", string.Empty) is "Audio" or "Video"))
            {
                var name = Read(field, "name", string.Empty);
                if (!editors.TryGetValue(name, out var editor) || editor is not NativeWebView mediaView) continue;
                mediaView.WebMessageReceived += (_, args) =>
                {
                    if (DesktopMediaHost.TryReadEvent(args.Body, name, out var eventName, out var eventValue))
                    {
                        try { _ = eventCallback(eventName + ":" + name, eventValue); } catch { }
                    }
                };
            }
        }
        window.Closed += (_, _) =>
        {
            Windows.TryRemove(instanceId, out _);
            if (ReferenceEquals(_activeWindow, window))
                _activeWindow = Windows.Values.LastOrDefault(candidate => candidate.IsVisible);
            DesktopWebViewHost.RemoveInstance(instanceId);
            DesktopAccessibilityHost.Unregister(instanceId);
            if (Windows.IsEmpty) DesktopApplicationHost.SetProcessKeepAlive(false);
        };

        if (eventCallback is not null)
        {
            foreach (var field in fields)
            {
                var name = Read(field, "name", string.Empty);
                if (!editors.TryGetValue(name, out var editor)) continue;
                void Fire() { try { _ = eventCallback("change:" + name, ReadEditor(editor)); } catch { } }
                switch (editor)
                {
                    case ComboBox combo: combo.SelectionChanged += (_, _) => Fire(); break;
                    case ListBox list: list.SelectionChanged += (_, _) => Fire(); break;
                    case CheckBox check: check.Click += (_, _) => Fire(); break;
                    case DesktopColorFieldEditor colorEditor: colorEditor.ValueChanged += (_, _) => Fire(); break;
                    case CalendarDatePicker date: date.PropertyChanged += (_, args) => { if (args.Property == CalendarDatePicker.SelectedDateProperty) Fire(); }; break;
                    case TimePicker time: time.SelectedTimeChanged += (_, _) => Fire(); break;
                    case StackPanel { Children.Count: 2 } dateTime when dateTime.Children[0] is CalendarDatePicker date && dateTime.Children[1] is TimePicker time:
                        date.SelectedDateChanged += (_, _) => Fire();
                        time.SelectedTimeChanged += (_, _) => Fire();
                        break;
                    case StackPanel { Children.Count: 2 } month when month.Children[0] is NumericUpDown year && month.Children[1] is ComboBox monthValue:
                        year.ValueChanged += (_, _) => Fire();
                        monthValue.SelectionChanged += (_, _) => Fire();
                        break;
                    case Button fileButton when Read(fields.FirstOrDefault(field => Read(field, "name", string.Empty).Equals(name, StringComparison.OrdinalIgnoreCase)), "type", string.Empty) is "FileField" or "CameraPreview":
                        fileButton.Click += (_, _) =>
                        {
                            var sourceDefinition = fields.FirstOrDefault(field => Read(field, "name", string.Empty).Equals(name, StringComparison.OrdinalIgnoreCase));
                            var isImage = Read(sourceDefinition, "type", string.Empty) == "CameraPreview";
                            var accept = Read(sourceDefinition, "accept", string.Empty);
                            var multiple = !isImage && ReadBool(sourceDefinition, "multiple", false);
                            var requestJson = JsonSerializer.Serialize(new
                            {
                                title = Read(sourceDefinition, "label", name),
                                filter = isImage ? "Images|*.png;*.jpg;*.jpeg;*.webp" : string.IsNullOrWhiteSpace(accept) ? "All files|*.*" : "Accepted files|" + string.Join(';', accept.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Where(value => value.StartsWith('.')).Select(value => "*" + value).DefaultIfEmpty("*.*")),
                                multiple
                            });
                            var pathsJson = multiple ? DesktopDialogHost.ShowOpenFilesDialog(requestJson) : string.Empty;
                            var path = pathsJson.Length > 0 ? string.Empty : DesktopDialogHost.ShowOpenFileDialog(requestJson);
                            var selectedPaths = pathsJson.Length > 0 ? JsonSerializer.Deserialize<string[]>(pathsJson) ?? Array.Empty<string>() : path.Length > 0 ? [path] : Array.Empty<string>();
                            if (selectedPaths.Length == 0) return;
                            if (isImage)
                            {
                                fileButton.Tag = selectedPaths[0];
                                fileButton.Content = selectedPaths[0];
                            }
                            else
                            {
                                var maximum = ReadLong(sourceDefinition, "maxFileBytes", 8L * 1024 * 1024);
                                var files = new List<object>();
                                foreach (var selectedPath in selectedPaths)
                                {
                                    var info = new FileInfo(selectedPath);
                                    if (!info.Exists || info.Length > maximum) return;
                                    var bytes = File.ReadAllBytes(selectedPath);
                                    files.Add(new { fileName = info.Name, contentType = "application/octet-stream", length = bytes.LongLength, base64 = Convert.ToBase64String(bytes) });
                                }
                                fileButton.Tag = multiple ? JsonSerializer.SerializeToElement(files) : JsonSerializer.SerializeToElement(files[0]);
                                fileButton.Content = string.Join(", ", selectedPaths.Select(Path.GetFileName));
                            }
                            Fire();
                        };
                        break;
                    case TextBox text: text.LostFocus += (_, _) => Fire(); break;
                }
            }
        }

        window.Opened += (_, _) =>
        {
            if (Environment.GetEnvironmentVariable("XAML_MCP") == "1")
            {
                window.Activate();
                window.Focus();
            }
            DesktopAccessibilityHost.Register(instanceId, window, editors);
            var initialFocus = Read(root, "initialFocus", string.Empty);
            if (initialFocus.Length > 0 && editors.TryGetValue(initialFocus, out var initial)) initial.Focus();
            else editors.Values.FirstOrDefault(editor => editor.IsVisible && editor.IsEnabled && editor.Focusable && editor.IsTabStop)?.Focus();
            var announcement = Read(root, "announcement", string.Empty);
            if (announcement.Length > 0) DesktopAccessibilityHost.Announce(window, announcement, Read(root, "announcementPriority", "Polite"));
        };

        window.Show();
        window.UpdateLayout();
        DesktopApplicationHost.SetProcessKeepAlive(true);
    }

    private static void ApplyPosition(Window window, JsonElement root)
    {
        var center = ReadBool(root, "center", false);
        var top = ReadInt(root, "top", -1);
        var left = ReadInt(root, "left", -1);
        var right = ReadInt(root, "right", -1);
        var bottom = ReadInt(root, "bottom", -1);
        if (center || (top < 0 && left < 0 && right < 0 && bottom < 0))
        {
            window.WindowStartupLocation = WindowStartupLocation.CenterScreen;
            return;
        }
        window.WindowStartupLocation = WindowStartupLocation.Manual;
        var area = window.Screens.Primary?.WorkingArea;
        if (area is null) return;
        var bounds = area.Value;
        var x = left >= 0 ? bounds.X + left : right >= 0 ? bounds.Right - (int)window.Width - right : bounds.X;
        var y = top >= 0 ? bounds.Y + top : bottom >= 0 ? bounds.Bottom - (int)window.Height - bottom : bounds.Y;
        window.Position = new PixelPoint(x, y);
    }

    private static Control CreateEditor(string instanceId, JsonElement field, string type, string name, string label)
    {
        var value = Read(field, "value", string.Empty);
        var enabled = ReadBool(field, "enabled", true);
        if (type.Equals("Icon", StringComparison.OrdinalIgnoreCase))
        {
            var icon = new TextBlock
            {
                Text = Read(field, "icon", string.Empty),
                FontSize = ReadInt(field, "fontSize", 20),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                IsHitTestVisible = false,
                Focusable = false,
                IsTabStop = false
            };
            AutomationProperties.SetName(icon, Read(field, "accessibleName", string.Empty) is { Length: > 0 } accessibleName ? accessibleName : label);
            if (ReadBool(field, "accessibilityHidden", false)) AutomationProperties.SetAccessibilityView(icon, AccessibilityView.Raw);
            return icon;
        }
        if (type.Equals("WebView", StringComparison.OrdinalIgnoreCase)) return DesktopWebViewHost.Create(instanceId, name, Read(field, "webViewSource", "about:blank"), Read(field, "webViewHtml", string.Empty), Read(field, "webViewUserAgent", string.Empty), Read(field, "webViewBackground", string.Empty));
        if (type.Equals("Image", StringComparison.OrdinalIgnoreCase)) return DesktopImageHost.Create(Read(field, "imageSource", value), Read(field, "imageAltText", label));
        if (type.Equals("Audio", StringComparison.OrdinalIgnoreCase) || type.Equals("Video", StringComparison.OrdinalIgnoreCase))
        {
            var source = Read(field, "source", value);
            var media = new DesktopFormField(name, label, type, false, value, null, null, null, null, Array.Empty<DesktopFormOption>()) { Source = source };
            return DesktopMediaHost.Create(instanceId, media);
        }
        if (type.Equals("CheckBox", StringComparison.OrdinalIgnoreCase))
            return new CheckBox { Content = label, IsChecked = value.Equals("true", StringComparison.OrdinalIgnoreCase) || value == "1", IsEnabled = enabled };
        if (type.Equals("ColorField", StringComparison.OrdinalIgnoreCase))
            return DesktopColorFieldEditor.Create(value);
        if (type.Equals("EmailField", StringComparison.OrdinalIgnoreCase) || type.Equals("UrlField", StringComparison.OrdinalIgnoreCase))
            return new TextBox
            {
                Text = value,
                IsEnabled = enabled,
                IsReadOnly = ReadBool(field, "readOnly", false),
                PlaceholderText = Read(field, "placeholder", string.Empty),
                MaxLength = ReadInt(field, "maxLength", 0)
            };
        if (type.Equals("PasswordField", StringComparison.OrdinalIgnoreCase))
            return new TextBox
            {
                Text = value,
                IsEnabled = enabled,
                IsReadOnly = ReadBool(field, "readOnly", false),
                PlaceholderText = Read(field, "placeholder", string.Empty),
                MaxLength = ReadInt(field, "maxLength", 0),
                PasswordChar = '•'
            };
        if (type.Equals("ProgressBar", StringComparison.OrdinalIgnoreCase))
        {
            var progress = new ProgressBar { IsEnabled = enabled, Minimum = 0, Maximum = 100, IsIndeterminate = ReadBool(field, "progressIndeterminate", false) };
            if (field.TryGetProperty("progressValue", out var progressValue) && progressValue.TryGetDouble(out var number)) progress.Value = Math.Clamp(number, 0, 100);
            return progress;
        }
        if (type.Equals("ActivityIndicator", StringComparison.OrdinalIgnoreCase))
        {
            var running = ReadBool(field, "activityRunning", true);
            return new ProgressBar { IsIndeterminate = running, IsVisible = running, IsEnabled = enabled };
        }
        if (type.Equals("FileField", StringComparison.OrdinalIgnoreCase) || type.Equals("CameraPreview", StringComparison.OrdinalIgnoreCase))
            return new Button { Content = label.Length > 0 ? label : type == "FileField" ? "Choose file" : "Choose image", HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left, IsEnabled = enabled };
        if (type.Equals("DateField", StringComparison.OrdinalIgnoreCase))
        {
            var picker = new CalendarDatePicker { IsEnabled = enabled };
            if (DateTime.TryParseExact(Read(field, "dateMinimum", string.Empty), "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var minimum)) picker.DisplayDateStart = minimum.Date;
            if (DateTime.TryParseExact(Read(field, "dateMaximum", string.Empty), "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var maximum)) picker.DisplayDateEnd = maximum.Date;
            if (DateTime.TryParseExact(value, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var date)) picker.SelectedDate = date.Date;
            return picker;
        }
        if (type.Equals("TimeField", StringComparison.OrdinalIgnoreCase))
        {
            var picker = new TimePicker { IsEnabled = enabled, UseSeconds = value.Contains(':', StringComparison.Ordinal) && value.Count(character => character == ':') > 1 };
            if (TimeSpan.TryParseExact(value, new[] { "hh\\:mm", "hh\\:mm\\:ss" }, System.Globalization.CultureInfo.InvariantCulture, out var time)) picker.SelectedTime = time;
            return picker;
        }
        if (type.Equals("DateTimeField", StringComparison.OrdinalIgnoreCase))
        {
            var editor = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, IsEnabled = enabled };
            var datePicker = new CalendarDatePicker();
            var timePicker = new TimePicker { UseSeconds = value.Count(character => character == ':') > 1 };
            if (DateTime.TryParseExact(Read(field, "dateTimeMinimum", string.Empty), "yyyy-MM-dd'T'HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var minimum)) datePicker.DisplayDateStart = minimum.Date;
            if (DateTime.TryParseExact(Read(field, "dateTimeMaximum", string.Empty), "yyyy-MM-dd'T'HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var maximum)) datePicker.DisplayDateEnd = maximum.Date;
            if (DateTime.TryParse(value, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var dateTime))
            {
                datePicker.SelectedDate = dateTime.Date;
                timePicker.SelectedTime = dateTime.TimeOfDay;
            }
            editor.Children.Add(datePicker);
            editor.Children.Add(timePicker);
            return editor;
        }
        if (type.Equals("MonthField", StringComparison.OrdinalIgnoreCase))
        {
            var editor = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, IsEnabled = enabled };
            var minimumMonth = DateTime.TryParseExact(Read(field, "monthMinimum", string.Empty), "yyyy-MM", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var parsedMinimum) ? parsedMinimum : new DateTime(1, 1, 1);
            var maximumMonth = DateTime.TryParseExact(Read(field, "monthMaximum", string.Empty), "yyyy-MM", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var parsedMaximum) ? parsedMaximum : new DateTime(9999, 12, 1);
            var year = new NumericUpDown { Minimum = minimumMonth.Year, Maximum = maximumMonth.Year, Width = 120 };
            var month = new ComboBox { ItemsSource = Enumerable.Range(1, 12).Select(number => number.ToString("00", System.Globalization.CultureInfo.InvariantCulture)).ToArray(), Width = 100 };
            if (DateTime.TryParseExact(value, "yyyy-MM", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var date)) { year.Value = date.Year; month.SelectedIndex = date.Month - 1; }
            if (minimumMonth.Year == maximumMonth.Year)
            {
                month.ItemsSource = Enumerable.Range(minimumMonth.Month, maximumMonth.Month - minimumMonth.Month + 1).Select(number => number.ToString("00", System.Globalization.CultureInfo.InvariantCulture)).ToArray();
                if (DateTime.TryParseExact(value, "yyyy-MM", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out date)) month.SelectedIndex = date.Month - minimumMonth.Month;
            }
            editor.Children.Add(year);
            editor.Children.Add(month);
            return editor;
        }
        if (type is "Select" or "ListBox" or "MultiListBox")
        {
            var options = field.TryGetProperty("options", out var values) && values.ValueKind == JsonValueKind.Array
                ? values.EnumerateArray().Select(x => x.GetString() ?? string.Empty).ToArray()
                : Array.Empty<string>();
            if (type == "Select") return new ComboBox { ItemsSource = options, SelectedItem = value, IsEnabled = enabled };
            var list = new ListBox { ItemsSource = options, IsEnabled = enabled, SelectionMode = type == "MultiListBox" ? SelectionMode.Multiple | SelectionMode.Toggle : SelectionMode.Single };
            if (type == "ListBox") list.SelectedItem = value;
            return list;
        }
        if (type is "RadioGroup" or "CheckBoxGroup")
        {
            var options = field.TryGetProperty("options", out var values) && values.ValueKind == JsonValueKind.Array
                ? values.EnumerateArray().Select(x => x.GetString() ?? string.Empty).ToArray()
                : Array.Empty<string>();
            var panel = new StackPanel { Spacing = 4 };
            foreach (var option in options)
            {
                if (type == "RadioGroup")
                    panel.Children.Add(new RadioButton { Content = option, GroupName = name, IsChecked = option.Equals(value, StringComparison.Ordinal) });
                else
                    panel.Children.Add(new CheckBox { Content = option, IsChecked = value.Split('\u001f', StringSplitOptions.RemoveEmptyEntries).Contains(option, StringComparer.Ordinal) });
            }
            return panel;
        }
        var isTextArea = type.Equals("TextArea", StringComparison.OrdinalIgnoreCase);
        return new TextBox
        {
            Text = value,
            IsEnabled = enabled,
            IsReadOnly = ReadBool(field, "readOnly", false),
            AcceptsReturn = isTextArea,
            TextWrapping = isTextArea ? TextWrapping.Wrap : TextWrapping.NoWrap,
            MinHeight = isTextArea ? 96 : double.NaN
        };
    }

    private static void ApplyLifecycleFieldProperties(JsonElement field, Control control)
    {
        control.IsEnabled = ReadBool(field, "enabled", true);
        control.IsVisible = ReadBool(field, "visible", true);
        if (field.TryGetProperty("width", out var width) && width.TryGetDouble(out var widthValue) && widthValue > 0) control.Width = widthValue;
        if (field.TryGetProperty("height", out var height) && height.TryGetDouble(out var heightValue) && heightValue > 0) control.Height = heightValue;
        if (field.TryGetProperty("fontSize", out var fontSize) && fontSize.TryGetDouble(out var fontSizeValue) && fontSizeValue > 0 && control is TemplatedControl templatedControl)
            templatedControl.FontSize = fontSizeValue;
        if (field.TryGetProperty("tooltip", out var tooltip) && tooltip.ValueKind == JsonValueKind.String)
        {
            var text = tooltip.GetString();
            ToolTip.SetTip(control, string.IsNullOrEmpty(text) ? null : text);
        }
        DesktopAccessibilityHost.ApplyField(field, control, Read(field, "label", Read(field, "name", string.Empty)));
    }

    public static string? WebViewCommand(string instanceId, string fieldName, string command, string? argument) => DesktopWebViewHost.TryCommand(instanceId, fieldName, command, argument);

    private static string ReadEditor(Control editor) => editor switch
    {
        TextBox text => text.Text ?? string.Empty,
        DesktopColorFieldEditor color => color.ValueEditor.Text ?? string.Empty,
        CalendarDatePicker date => date.SelectedDate?.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture) ?? string.Empty,
        TimePicker time => time.SelectedTime?.ToString("hh\\:mm\\:ss", System.Globalization.CultureInfo.InvariantCulture) ?? string.Empty,
        StackPanel { Children.Count: 2 } dateTime when dateTime.Children[0] is CalendarDatePicker date && dateTime.Children[1] is TimePicker time
            => date.SelectedDate is { } selectedDate && time.SelectedTime is { } selectedTime
                ? selectedDate.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture) + "T" + selectedTime.ToString("hh\\:mm\\:ss", System.Globalization.CultureInfo.InvariantCulture)
                : string.Empty,
        StackPanel { Children.Count: 2 } month when month.Children[0] is NumericUpDown year && month.Children[1] is ComboBox monthValue && year.Value is { } selectedYear && monthValue.SelectedIndex >= 0
            => ((int)selectedYear).ToString("0000", System.Globalization.CultureInfo.InvariantCulture) + "-" + (monthValue.SelectedIndex + 1).ToString("00", System.Globalization.CultureInfo.InvariantCulture),
        CheckBox check => check.IsChecked == true ? "true" : "false",
        ComboBox combo => combo.SelectedItem?.ToString() ?? string.Empty,
        ListBox list => list.SelectedItem?.ToString() ?? string.Empty,
        _ => string.Empty
    };

    private static string Read(JsonElement root, string name, string fallback)
        => root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() ?? fallback : fallback;

    private static bool ReadBool(JsonElement root, string name, bool fallback)
        => root.TryGetProperty(name, out var value) && value.ValueKind is JsonValueKind.True or JsonValueKind.False ? value.GetBoolean() : fallback;

    private static int ReadInt(JsonElement root, string name, int fallback)
        => root.TryGetProperty(name, out var value)
            && value.ValueKind == JsonValueKind.Number
            && value.TryGetInt32(out var number)
            && number > 0
            ? number
            : fallback;

    private static double ReadDouble(JsonElement root, string name, double fallback)
        => root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetDouble(out var number) && double.IsFinite(number) && number >= 0
            ? number
            : fallback;

    private static IBrush? TryParseBrush(string value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        try { return Brush.Parse(value); }
        catch (FormatException) { return null; }
        catch (ArgumentException) { return null; }
    }

    private static long ReadLong(JsonElement root, string name, long fallback)
        => root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out var number) && number > 0 ? number : fallback;
}
