using System.Collections.ObjectModel;
using System.Globalization;
using System.Net.Mail;
using System.Text.Json;
using System.Text.RegularExpressions;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Themes.Fluent;
using Avalonia.Threading;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;

namespace XPScript.UI.Desktop;

public static class DesktopFormHost
{
    private static readonly object SyncRoot = new();
    private static bool _initialized;
    private static Window? _testWindow;

    internal static IReadOnlyList<T> OrderTabTargets<T>(IEnumerable<(T Target, int TabIndex, int Order, bool Eligible)> targets)
        => targets.Where(target => target.Eligible)
            .OrderBy(target => target.TabIndex)
            .ThenBy(target => target.Order)
            .Select(target => target.Target)
            .ToArray();

    internal static Window? GetWindowForTests() => _testWindow;

    internal static int ListViewRowIndexAt(ListBox list, Point position)
    {
        foreach (var item in list.GetVisualDescendants().OfType<ListBoxItem>())
            if (item.Bounds.Contains(position)) return list.IndexFromContainer(item);
        return -1;
    }

    public static string ShowDialog(string requestJson) => ShowDialog(requestJson, null);

    public static string ShowDialog(string requestJson, Func<string, string, string>? eventCallback)
    {
        var request = XpsUIDesktopRuntimeBridge.ParseRequest(requestJson);
        XpsUIDesktopRuntimeBridge.ApplyTheme(request.Theme);
        if (!XpsUIDesktopRuntimeBridge.IsSupportedPlatform())
            throw new PlatformNotSupportedException("XPScript desktop UIForm is supported on Windows, Linux and macOS.");

        DesktopApplicationHost.EnsureStarted();
        DesktopFormResult? result = null;
        Dispatcher.UIThread.Invoke(() => result = ShowDialogCore(request, eventCallback));
        return XpsUIDesktopRuntimeBridge.SerializeResult(result ?? EmptyResult("Cancel"));
    }

    private static void EnsureApplication()
    {
        lock (SyncRoot)
        {
            if (_initialized) return;
            if (Application.Current is null)
            {
                AppBuilder.Configure<XpsDesktopApplication>()
                    .UsePlatformDetect()
                    .SetupWithoutStarting();
            }
            _initialized = true;
        }
    }

    private static DesktopFormResult ShowDialogCore(DesktopFormRequest request, Func<string, string, string>? eventCallback)
    {
        var eventInProgress = false;
        DesktopFormResult? result = null;
        Window? window = null;
        var editors = new Dictionary<string, Control>(StringComparer.OrdinalIgnoreCase);
        var fieldPanels = new Dictionary<string, StackPanel>(StringComparer.OrdinalIgnoreCase);
        var fieldLabels = new Dictionary<string, TextBlock>(StringComparer.OrdinalIgnoreCase);
        var fieldValidationTexts = new Dictionary<string, TextBlock>(StringComparer.OrdinalIgnoreCase);
        var containerContents = new Dictionary<string, StackPanel>(StringComparer.OrdinalIgnoreCase);
        var gridContents = new Dictionary<string, Grid>(StringComparer.OrdinalIgnoreCase);
        var currentValidationErrors = request.Fields.ToDictionary(field => field.Name, field => field.ValidationError.Length > 0 ? field.ValidationError : field.SchemaValidationError, StringComparer.OrdinalIgnoreCase);
        var optionOverrides = new Dictionary<string, IReadOnlyList<string>>(StringComparer.OrdinalIgnoreCase);
        var customButtons = new Dictionary<string, Button>(StringComparer.OrdinalIgnoreCase);
        var buttonActions = new Dictionary<string, Action>(StringComparer.OrdinalIgnoreCase);
        var fieldEnabled = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        var buttonEnabled = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        var footerButtons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Spacing = 8 };
        KeyboardNavigation.SetTabNavigation(footerButtons, KeyboardNavigationMode.Continue);
        var panel = new StackPanel { Spacing = 8, Margin = new Thickness(16) };
        KeyboardNavigation.SetTabNavigation(panel, KeyboardNavigationMode.Continue);
        if (!string.IsNullOrWhiteSpace(request.BootImage)) panel.Children.Add(DesktopImageHost.Create(request.BootImage, string.Empty));
        if (!string.IsNullOrWhiteSpace(request.BootText)) panel.Children.Add(new TextBlock { Text = request.BootText, FontSize = 20, HorizontalAlignment = HorizontalAlignment.Center });
        var fieldsGrid = CreateFieldsGrid(request.GridColumns);
        KeyboardNavigation.SetTabNavigation(fieldsGrid, KeyboardNavigationMode.Continue);
        var validationText = new TextBlock { IsVisible = false, TextWrapping = TextWrapping.Wrap, Foreground = Brushes.Red };

        var gridPanels = new Dictionary<string, StackPanel>(StringComparer.OrdinalIgnoreCase);
        var gridDefinitions = request.Grids.ToDictionary(definition => definition.Id.Length > 0 ? definition.Id : definition.Name, StringComparer.OrdinalIgnoreCase);
        var gridChildControls = new Dictionary<string, List<(int Order, Control Control, int Row, int Column, int ColumnSpan, int RowSpan)>>(StringComparer.OrdinalIgnoreCase);
        foreach (var definition in request.Grids)
        {
            var explicitGrid = CreateFieldsGrid(definition.Columns);
            KeyboardNavigation.SetTabNavigation(explicitGrid, KeyboardNavigationMode.Continue);
            var gridId = definition.Id.Length > 0 ? definition.Id : definition.Name;
            if (definition.Width is > 0) explicitGrid.Width = definition.Width.Value;
            if (definition.Height is > 0) explicitGrid.Height = definition.Height.Value;
            gridContents[gridId] = explicitGrid;
            gridChildControls[gridId] = [];
            var gridPanel = new StackPanel { Spacing = 4, Margin = new Thickness(4), IsEnabled = definition.Enabled, IsVisible = definition.Visible };
            KeyboardNavigation.SetTabNavigation(gridPanel, KeyboardNavigationMode.Continue);
            gridPanels[gridId] = gridPanel;
            gridPanel.Children.Add(explicitGrid);
        }
        foreach (var definition in request.Grids.Where(_ => request.OnRightClick.Length > 0))
        {
            var gridId = definition.Id.Length > 0 ? definition.Id : definition.Name;
            if (!gridContents.TryGetValue(gridId, out var grid)) continue;
            WireEvents(grid, gridId, name => name == "rightclick");
        }

        bool AncestorsEnabled(string parentId)
        {
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            while (parentId.Length > 0 && seen.Add(parentId))
            {
                var definition = request.Grids.FirstOrDefault(candidate =>
                    (candidate.Id.Length > 0 ? candidate.Id : candidate.Name).Equals(parentId, StringComparison.OrdinalIgnoreCase));
                if (definition is null) break;
                if (!gridPanels.TryGetValue(parentId, out var gridPanel) || !gridPanel.IsEnabled) return false;
                parentId = definition.ParentId;
            }
            return true;
        }

        void ApplyInheritedEnabledState()
        {
            foreach (var field in request.Fields)
                if (editors.TryGetValue(field.Name, out var editor))
                    editor.IsEnabled = fieldEnabled.GetValueOrDefault(field.Name, field.Enabled) && AncestorsEnabled(field.ParentId);
            foreach (var button in request.Buttons)
                if (customButtons.TryGetValue(button.Name, out var control))
                    control.IsEnabled = buttonEnabled.GetValueOrDefault(button.Name, button.Enabled) && AncestorsEnabled(button.ParentId);
        }

        var rootComponents = new List<(int Order, Control Control, int Row, int Column, int ColumnSpan, int RowSpan)>();
        foreach (var field in request.Fields)
        {
            if (field.Type.Equals("HiddenField", StringComparison.OrdinalIgnoreCase)) continue;
            var fieldPanel = new StackPanel { Spacing = 4, Margin = new Thickness(4), IsVisible = field.Visible };
            KeyboardNavigation.SetTabNavigation(fieldPanel, KeyboardNavigationMode.Continue);
            fieldPanels[field.Name] = fieldPanel;
            if (!string.IsNullOrWhiteSpace(field.Label))
            {
                var label = new TextBlock { Text = field.Label };
                ApplyTypography(field, label);
                fieldLabels[field.Name] = label;
                fieldPanel.Children.Add(label);
            }
            var editor = field.Type == "Carousel"
                ? DesktopWebViewHost.Create(request.InstanceId, field.Name, field.WebViewSource, field.WebViewHtml, field.WebViewUserAgent, field.WebViewBackground)
                : CreateEditor(request.InstanceId, field);
            if (GetContainerContent(editor) is { } containerContent)
                containerContents[field.Name] = containerContent;
            ApplyEditorState(field, editor);
            ApplyFieldHints(field, editor);
            ApplyControlStyle(field, editor);
            DesktopAccessibilityHost.ApplyField(field, editor);
            if (field.IsDisplayOnly)
            {
                editor.Focusable = false;
                editor.IsTabStop = false;
            }
            editors[field.Name] = editor;
            fieldEnabled[field.Name] = field.Enabled;
            fieldPanel.Children.Add(editor);

            var fieldValidation = new TextBlock
            {
                IsVisible = false,
                TextWrapping = TextWrapping.Wrap,
                Foreground = Brushes.Red,
                FontSize = 12
            };
            fieldValidationTexts[field.Name] = fieldValidation;
            var initialValidationError = field.ValidationError.Length > 0 ? field.ValidationError : field.SchemaValidationError;
            if (initialValidationError.Length > 0)
            {
                fieldValidation.Text = initialValidationError;
                fieldValidation.IsVisible = true;
                DesktopAccessibilityHost.SetValidationError(editor, initialValidationError);
            }
            fieldPanel.Children.Add(fieldValidation);

            if (field.ParentId.Length > 0 && containerContents.TryGetValue(field.ParentId, out var parentContent))
            {
                parentContent.Children.Add(fieldPanel);
                continue;
            }

            if (field.ParentId.Length > 0 && gridContents.TryGetValue(field.ParentId, out var parentGrid))
            {
                var rowInGrid = field.LayoutRow > 0 ? field.LayoutRow - 1 : -1;
                var columnInGrid = field.LayoutColumn > 0 ? field.LayoutColumn - 1 : 0;
                var columnSpanInGrid = field.LayoutColumn > 0 ? Math.Max(1, field.ColumnSpan) : Math.Max(1, parentGrid.ColumnDefinitions.Count);
                gridChildControls[field.ParentId].Add((field.SiblingIndex, fieldPanel, rowInGrid, columnInGrid, columnSpanInGrid, Math.Max(1, field.RowSpan)));
                continue;
            }

            var row = field.LayoutRow > 0 ? field.LayoutRow - 1 : -1;
            var column = field.LayoutColumn > 0 ? field.LayoutColumn - 1 : 0;
            var columnSpan = field.LayoutColumn > 0 ? Math.Max(1, field.ColumnSpan) : Math.Max(1, request.GridColumns);
            rootComponents.Add((field.SiblingIndex, fieldPanel, row, column, columnSpan, Math.Max(1, field.RowSpan)));
        }

        foreach (var definition in request.Grids)
        {
            var gridId = definition.Id.Length > 0 ? definition.Id : definition.Name;
            var gridPanel = gridPanels[gridId];
            if (definition.ParentId.Length > 0 && containerContents.TryGetValue(definition.ParentId, out var parentContainer))
                parentContainer.Children.Add(gridPanel);
            else if (definition.ParentId.Length > 0 && gridContents.TryGetValue(definition.ParentId, out var parentExplicitGrid))
            {
                var span = definition.LayoutColumn > 0 ? Math.Max(1, definition.ColumnSpan) : Math.Max(1, parentExplicitGrid.ColumnDefinitions.Count);
                gridChildControls[definition.ParentId].Add((definition.SiblingIndex, gridPanel, definition.LayoutRow - 1,
                    Math.Max(0, definition.LayoutColumn - 1), span, Math.Max(1, definition.RowSpan)));
            }
            else
            {
                var row = definition.LayoutRow > 0 ? definition.LayoutRow - 1 : -1;
                var column = definition.LayoutColumn > 0 ? definition.LayoutColumn - 1 : 0;
                var columnSpan = definition.LayoutColumn > 0 ? Math.Max(1, definition.ColumnSpan) : Math.Max(1, request.GridColumns);
                rootComponents.Add((definition.SiblingIndex, gridPanel, row, column, columnSpan, Math.Max(1, definition.RowSpan)));
            }
        }

        if (request.Tabs.Count == 0)
        {
            panel.Children.Add(fieldsGrid);
        }
        else
        {
            var tabPanels = request.Tabs.ToDictionary(tab => tab.Name, tab => new StackPanel { Spacing = 8 }, StringComparer.OrdinalIgnoreCase);
            foreach (var field in request.Fields)
            {
                if (!fieldPanels.TryGetValue(field.Name, out var fieldPanel)) continue;
                if (field.TabName.Length > 0 && tabPanels.TryGetValue(field.TabName, out var tabPanel))
                {
                    fieldsGrid.Children.Remove(fieldPanel);
                    tabPanel.Children.Add(fieldPanel);
                }
            }
            var tabItems = request.Tabs.Select(tab => new TabItem
            {
                Header = CreateTabHeader(tab),
                Tag = tab.Name,
                Content = tabPanels[tab.Name]
            }).ToArray();
            var tabControl = new TabControl
            {
                ItemsSource = tabItems,
                SelectedIndex = Math.Max(0, request.Tabs.Select(tab => tab.Name).ToList().FindIndex(name => name.Equals(request.ActiveTab, StringComparison.OrdinalIgnoreCase))),
                TabStripPlacement = request.TabPlacement.Equals("Bottom", StringComparison.OrdinalIgnoreCase) ? Dock.Bottom : Dock.Top,
                HorizontalContentAlignment = HorizontalAlignment.Stretch
            };
            void ApplyTabVisibility()
            {
                var active = tabControl.SelectedItem is TabItem item ? item.Tag?.ToString() ?? string.Empty : request.ActiveTab;
                foreach (var tab in request.Tabs)
                    if (tabItems.FirstOrDefault(item => string.Equals(item.Tag?.ToString(), tab.Name, StringComparison.OrdinalIgnoreCase))?.Header is Control header)
                        ApplyTabHeaderStyle(header, tab, string.Equals(tab.Name, active, StringComparison.OrdinalIgnoreCase));
                foreach (var field in request.Fields)
                    if (fieldPanels.TryGetValue(field.Name, out var fieldPanel) && field.TabName.Length > 0)
                        fieldPanel.IsVisible = field.TabName.Equals(active, StringComparison.OrdinalIgnoreCase) && field.Visible;
            }
            tabControl.SelectionChanged += (_, _) => ApplyTabVisibility();
            panel.Children.Add(tabControl);
            ApplyTabVisibility();
        }

        static Control CreateTabHeader(DesktopFormTab tab)
        {
            var text = new TextBlock { Text = tab.Label, FontWeight = tab.Bold ? FontWeight.Bold : FontWeight.SemiBold };
            if (!string.IsNullOrWhiteSpace(tab.Font)) text.FontFamily = new Avalonia.Media.FontFamily(tab.Font);
            if (tab.FontSize > 0) text.FontSize = tab.FontSize;
            return new Border { Background = string.IsNullOrWhiteSpace(tab.Background) ? null : Avalonia.Media.Brush.Parse(tab.Background), Padding = new Thickness(6, 2), Child = text };
        }

        static void ApplyTabHeaderStyle(Control header, DesktopFormTab tab, bool selected)
        {
            var background = selected ? tab.SelectedBackground : tab.Background;
            var color = selected ? tab.SelectedFontColor : tab.FontColor;
            var font = selected ? tab.SelectedFont : tab.Font;
            var size = selected ? tab.SelectedFontSize : tab.FontSize;
            var bold = selected ? tab.SelectedBold : tab.Bold;
            if (header is Border border)
            {
                border.Background = string.IsNullOrWhiteSpace(background) ? null : Avalonia.Media.Brush.Parse(background);
                if (border.Child is TextBlock child) ApplyTabTextStyle(child, color, font, size, bold);
            }
            else if (header is TextBlock text) ApplyTabTextStyle(text, color, font, size, bold);
        }

        static void ApplyTabTextStyle(TextBlock text, string color, string font, double size, bool bold)
        {
            if (!string.IsNullOrWhiteSpace(color)) text.Foreground = Avalonia.Media.Brush.Parse(color);
            if (!string.IsNullOrWhiteSpace(font)) text.FontFamily = new Avalonia.Media.FontFamily(font);
            if (size > 0) text.FontSize = size;
            text.FontWeight = bold ? FontWeight.Bold : FontWeight.SemiBold;
        }

        string SerializeCurrentEditorState()
        {
            var values = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
            foreach (var field in request.Fields)
            {
                if (field.Type.Equals("HiddenField", StringComparison.OrdinalIgnoreCase))
                {
                    if (field.Value is not null) values[field.Name] = field.Value;
                    continue;
                }
                if (!editors.TryGetValue(field.Name, out var editor)) continue;
                var raw = ReadEditorValue(field, editor);
                if (raw is null) continue;
                values[field.Name] = raw.Value.ValueKind switch
                {
                    JsonValueKind.String => raw.Value.GetString(),
                    JsonValueKind.Number => raw.Value.TryGetDecimal(out var number) ? number : raw.Value.GetRawText(),
                    JsonValueKind.True => true,
                    JsonValueKind.False => false,
                    JsonValueKind.Array => raw.Value.Clone(),
                    _ => null
                };
            }
            return JsonSerializer.Serialize(values);
        }

        void ApplyStatePatch(string responseJson)
        {
            using var document = JsonDocument.Parse(responseJson);
            var root = document.RootElement;
            if (root.TryGetProperty("fields", out var fields) && fields.ValueKind == JsonValueKind.Array)
            {
                foreach (var state in fields.EnumerateArray())
                {
                    var name = state.TryGetProperty("name", out var n) ? n.GetString() ?? string.Empty : string.Empty;
                    if (name.Length == 0 || !editors.TryGetValue(name, out var editor)) continue;
                    var definition = request.Fields.FirstOrDefault(x => x.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
                    if (definition is null) continue;
                    if (fieldPanels.TryGetValue(name, out var fieldPanel) && state.TryGetProperty("visible", out var visible)) fieldPanel.IsVisible = visible.ValueKind != JsonValueKind.False;
                    if (state.TryGetProperty("enabled", out var enabled)) editor.IsEnabled = enabled.ValueKind != JsonValueKind.False;
                    if (state.TryGetProperty("enabled", out var changedEnabled)) fieldEnabled[name] = changedEnabled.ValueKind != JsonValueKind.False;
                    if (editor is TextBox textBox && state.TryGetProperty("readOnly", out var readOnly)) textBox.IsReadOnly = readOnly.ValueKind == JsonValueKind.True;
                    if (editor is TextBox hintBox && state.TryGetProperty("placeholder", out var placeholder)) hintBox.PlaceholderText = placeholder.GetString() ?? string.Empty;
                    if (state.TryGetProperty("tooltip", out var tooltip))
                    {
                        var text = tooltip.GetString() ?? string.Empty;
                        ToolTip.SetTip(editor, text.Length == 0 ? null : text);
                    }
                    if (fieldLabels.TryGetValue(name, out var label) && state.TryGetProperty("label", out var labelElement)) label.Text = labelElement.GetString() ?? string.Empty;
                    if (state.TryGetProperty("validationError", out var validationErrorElement))
                    {
                        var validationError = validationErrorElement.GetString() ?? string.Empty;
                        currentValidationErrors[name] = validationError;
                        if (fieldValidationTexts.TryGetValue(name, out var errorText))
                        {
                            errorText.Text = validationError;
                            errorText.IsVisible = validationError.Length > 0;
                        }
                        DesktopAccessibilityHost.SetValidationError(editor, validationError.Length == 0 ? null : validationError);
                    }

                    var options = state.TryGetProperty("options", out var optionsElement) && optionsElement.ValueKind == JsonValueKind.Array
                        ? optionsElement.EnumerateArray().Select(item => item.ValueKind == JsonValueKind.Object
                            ? new DesktopFormOption(item.TryGetProperty("tag", out var tag) ? tag.GetString() ?? string.Empty : string.Empty, item.TryGetProperty("value", out var optionValue) ? optionValue.GetString() ?? string.Empty : string.Empty)
                            : new DesktopFormOption(item.GetString() ?? string.Empty, item.GetString() ?? string.Empty)).ToArray()
                        : Array.Empty<DesktopFormOption>();
                    if (definition.Type is "Select" or "RadioGroup" or "ListBox" or "MultiListBox" or "MultiSelect" or "CheckBoxGroup" or "LookupField" or "AutoCompleteField") optionOverrides[name] = options.Select(option => option.Value).ToArray();
                    var value = state.TryGetProperty("value", out var valueElement) && valueElement.ValueKind != JsonValueKind.Null ? valueElement.ToString() : null;
                    var selectedValues = state.TryGetProperty("values", out var valuesElement) && valuesElement.ValueKind == JsonValueKind.Array
                        ? valuesElement.EnumerateArray().Where(item => item.ValueKind == JsonValueKind.String).Select(item => item.GetString() ?? string.Empty).ToArray()
                        : definition.Values;
                    ApplyReactiveUpdate(definition, editor, value, options, selectedValues);
                }
                ApplyInheritedEnabledState();
            }

            if (root.TryGetProperty("buttons", out var buttons) && buttons.ValueKind == JsonValueKind.Array)
            {
                foreach (var state in buttons.EnumerateArray())
                {
                    var name = state.TryGetProperty("name", out var n) ? n.GetString() ?? string.Empty : string.Empty;
                    if (!customButtons.TryGetValue(name, out var button)) continue;
                    if (state.TryGetProperty("label", out var label)) button.Content = label.GetString() ?? string.Empty;
                    if (state.TryGetProperty("visible", out var visible)) button.IsVisible = visible.ValueKind != JsonValueKind.False;
                    if (state.TryGetProperty("enabled", out var enabled)) button.IsEnabled = enabled.ValueKind != JsonValueKind.False;
                    if (state.TryGetProperty("enabled", out var changedEnabled)) buttonEnabled[name] = changedEnabled.ValueKind != JsonValueKind.False;
                }
                ApplyInheritedEnabledState();
            }

            if (root.TryGetProperty("grids", out var grids) && grids.ValueKind == JsonValueKind.Array)
            {
                foreach (var state in grids.EnumerateArray())
                {
                    if (!state.TryGetProperty("id", out var idElement)) continue;
                    var id = idElement.GetString() ?? string.Empty;
                    if (!gridPanels.TryGetValue(id, out var panel)) continue;
                    if (state.TryGetProperty("enabled", out var enabled)) panel.IsEnabled = enabled.ValueKind != JsonValueKind.False;
                    if (state.TryGetProperty("visible", out var visible)) panel.IsVisible = visible.ValueKind != JsonValueKind.False;
                }
                ApplyInheritedEnabledState();
            }

            if (root.TryGetProperty("navigation", out var navigation) && navigation.ValueKind == JsonValueKind.Object)
            {
                var target = navigation.TryGetProperty("target", out var targetElement) ? targetElement.GetString() ?? string.Empty : string.Empty;
                var parameterName = navigation.TryGetProperty("parameterName", out var pn) ? pn.GetString() ?? string.Empty : string.Empty;
                var parameterValue = navigation.TryGetProperty("parameterValue", out var pv) ? pv.GetString() ?? string.Empty : string.Empty;
                if (target.Length > 0)
                {
                    var values = new Dictionary<string, JsonElement>(StringComparer.OrdinalIgnoreCase)
                    {
                        ["__xps_navigation_target"] = JsonSerializer.SerializeToElement(target),
                        ["__xps_navigation_parameter_name"] = JsonSerializer.SerializeToElement(parameterName),
                        ["__xps_navigation_parameter_value"] = JsonSerializer.SerializeToElement(parameterValue)
                    };
                    result = new DesktopFormResult("Navigate", new ReadOnlyDictionary<string, JsonElement>(values));
                    window?.Close();
                }
            }
        }

        void TriggerEvent(string token, DesktopFormField? sourceField = null, Control? sourceEditor = null, string? eventValue = null)
        {
            if (eventCallback is null || eventInProgress) return;
            try
            {
                eventInProgress = true;
                var separator = token.IndexOf(':');
                var eventType = separator > 0 ? token[..separator] : string.Empty;
                var value = eventValue ?? (eventType.Equals("keydown", StringComparison.OrdinalIgnoreCase) || eventType.Equals("keyup", StringComparison.OrdinalIgnoreCase)
                    ? string.Empty
                    : token.StartsWith("button:", StringComparison.OrdinalIgnoreCase)
                        ? SerializeCurrentEditorState()
                        : sourceField is null || sourceEditor is null ? string.Empty : ReadEditorEventValue(sourceField, sourceEditor));
                ApplyStatePatch(eventCallback(token, value));
                validationText.IsVisible = false;
            }
            catch (Exception ex)
            {
                validationText.Text = "UI event failed: " + ex.Message;
                validationText.IsVisible = true;
            }
            finally
            {
                eventInProgress = false;
            }
        }

        void WireEvents(Control control, string name, Func<string, bool> configured, DesktopFormField? field = null)
        {
            if (configured("click")) control.AddHandler(InputElement.TappedEvent, (_, _) => TriggerEvent("click:" + name, field, control));
            if (configured("doubleclick")) control.AddHandler(InputElement.DoubleTappedEvent, (_, _) => TriggerEvent("doubleclick:" + name, field, control));
            if (configured("rightclick")) control.AddHandler(InputElement.PointerReleasedEvent, (_, args) => { if (args.InitialPressMouseButton != MouseButton.Right) return; args.Handled = true; TriggerEvent("rightclick:" + name, field, control); });
            if (configured("focus")) control.GotFocus += (_, _) => TriggerEvent("focus:" + name, field, control);
            if (configured("blur")) control.LostFocus += (_, _) => TriggerEvent("blur:" + name, field, control);
            if (configured("keydown")) control.AddHandler(InputElement.KeyDownEvent, (_, args) => TriggerEvent("keydown:" + name, field, control, JsonSerializer.Serialize(new { key = string.IsNullOrEmpty(args.KeySymbol) ? args.Key.ToString() : args.KeySymbol, code = args.PhysicalKey switch { >= PhysicalKey.A and <= PhysicalKey.Z => "Key" + args.PhysicalKey, >= PhysicalKey.Digit0 and <= PhysicalKey.Digit9 => args.PhysicalKey.ToString(), _ => args.PhysicalKey.ToString() }, altKey = args.KeyModifiers.HasFlag(KeyModifiers.Alt), ctrlKey = args.KeyModifiers.HasFlag(KeyModifiers.Control), shiftKey = args.KeyModifiers.HasFlag(KeyModifiers.Shift), metaKey = args.KeyModifiers.HasFlag(KeyModifiers.Meta) })));
            if (configured("keyup")) control.AddHandler(InputElement.KeyUpEvent, (_, args) => TriggerEvent("keyup:" + name, field, control, JsonSerializer.Serialize(new { key = string.IsNullOrEmpty(args.KeySymbol) ? args.Key.ToString() : args.KeySymbol, code = args.PhysicalKey switch { >= PhysicalKey.A and <= PhysicalKey.Z => "Key" + args.PhysicalKey, >= PhysicalKey.Digit0 and <= PhysicalKey.Digit9 => args.PhysicalKey.ToString(), _ => args.PhysicalKey.ToString() }, altKey = args.KeyModifiers.HasFlag(KeyModifiers.Alt), ctrlKey = args.KeyModifiers.HasFlag(KeyModifiers.Control), shiftKey = args.KeyModifiers.HasFlag(KeyModifiers.Shift), metaKey = args.KeyModifiers.HasFlag(KeyModifiers.Meta) })));
        }

        foreach (var mediaField in request.Fields.Where(field => field.Type is "Audio" or "Video" && field.OnPlay.Length + field.OnPause.Length + field.OnEnded.Length + field.OnError.Length > 0))
        {
            if (DesktopWebViewHost.GetForTests(request.InstanceId, mediaField.Name) is not { } mediaView) continue;
            mediaView.WebMessageReceived += (_, args) =>
            {
                if (DesktopMediaHost.TryReadEvent(args.Body, mediaField.Name, out var eventName, out var eventValue))
                {
                    var configured = eventName switch
                    {
                        "play" => mediaField.OnPlay,
                        "pause" => mediaField.OnPause,
                        "ended" => mediaField.OnEnded,
                        "error" => mediaField.OnError,
                        _ => string.Empty
                    };
                    if (configured.Length == 0) return;
                    TriggerEvent(eventName + ":" + mediaField.Name, mediaField, mediaView, eventValue);
                }
            };
        }

        foreach (var carouselField in request.Fields.Where(field => field.Type == "Carousel" && field.OnChangeHandler.Length > 0))
        {
            if (DesktopWebViewHost.GetForTests(request.InstanceId, carouselField.Name) is not { } carouselView) continue;
            carouselView.WebMessageReceived += (_, args) =>
            {
                if (!DesktopMediaHost.TryReadCarouselEvent(args.Body, carouselField.Name, carouselField.CarouselSources.Count, out var selectedIndex)) return;
                TriggerEvent("change:" + carouselField.Name, carouselField, carouselView, selectedIndex.ToString(CultureInfo.InvariantCulture));
            };
        }

        if (eventCallback is not null)
        {
            foreach (var sourceField in request.Fields.Where(field => field.Type != "Carousel" && (request.OnRightClick.Length > 0 || request.HasValidationSchema || field.ChangeCallback || field.OnChangeHandler.Length > 0 || field.RefreshHandler.Length > 0 || field.OnSearchHandler.Length > 0 || field.OnClick.Length + field.OnDoubleClick.Length + field.OnRightClick.Length + field.OnFocus.Length + field.OnBlur.Length + field.OnKeyDown.Length + field.OnKeyUp.Length > 0)))
            {
                if (!editors.TryGetValue(sourceField.Name, out var sourceEditor)) continue;
                var eventKind = sourceField.ChangeCallback
                    ? "change:"
                    : sourceField.OnChangeHandler.Length > 0 || sourceField.RefreshHandler.Length > 0 ? "change:"
                    : sourceField.OnSearchHandler.Length > 0 ? "search:"
                    : "validate:";
                WireEvents(sourceEditor, sourceField.Name, name => name switch { "click" => sourceField.OnClick.Length > 0, "doubleclick" => sourceField.OnDoubleClick.Length > 0, "rightclick" => sourceField.OnRightClick.Length > 0 || request.OnRightClick.Length > 0, "focus" => sourceField.OnFocus.Length > 0, "blur" => sourceField.OnBlur.Length > 0, "keydown" => sourceField.OnKeyDown.Length > 0, "keyup" => sourceField.OnKeyUp.Length > 0, _ => false }, sourceField);
                switch (sourceEditor)
                {
                    case Grid listViewGrid when sourceField.Type == "ListView":
                        if (listViewGrid.Children.OfType<ListBox>().FirstOrDefault() is { } listViewList)
                        {
                            int PointerRowIndex(PointerEventArgs args) => ListViewRowIndexAt(listViewList, args.GetPosition(listViewList));
                            int TappedRowIndex(TappedEventArgs args) => ListViewRowIndexAt(listViewList, args.GetPosition(listViewList));
                            listViewList.SelectionChanged += (_, args) =>
                            {
                                TriggerEvent("selection:" + sourceField.Name, sourceField, listViewGrid,
                                    JsonSerializer.Serialize(new
                                    {
                                        selectedIndexes = listViewList.SelectedItems?.Cast<object>().Select(item => Convert.ToInt32(item, CultureInfo.InvariantCulture)).ToArray() ?? Array.Empty<int>()
                                    }));
                            };
                            if (sourceField.OnClick.Length > 0)
                                listViewList.AddHandler(InputElement.TappedEvent, (_, args) =>
                                    TriggerEvent("click:" + sourceField.Name, sourceField, listViewGrid,
                                        JsonSerializer.Serialize(new
                                        {
                                            clickedIndex = TappedRowIndex(args),
                                            selectedIndexes = listViewList.SelectedItems?.Cast<object>().Select(item => Convert.ToInt32(item, CultureInfo.InvariantCulture)).ToArray() ?? Array.Empty<int>()
                                        })));
                            WireEvents(listViewList, sourceField.Name, name => name switch
                            {
                                "click" or "doubleclick" => false,
                                "rightclick" => false,
                                "focus" => sourceField.OnFocus.Length > 0,
                                "blur" => sourceField.OnBlur.Length > 0,
                                "keydown" => sourceField.OnKeyDown.Length > 0,
                                "keyup" => sourceField.OnKeyUp.Length > 0,
                                _ => false
                            }, sourceField);
                            if (sourceField.OnDoubleClick.Length > 0)
                                listViewList.AddHandler(InputElement.DoubleTappedEvent, (_, args) =>
                                    TriggerEvent("doubleclick:" + sourceField.Name, sourceField, listViewGrid,
                                        JsonSerializer.Serialize(new
                                        {
                                            clickedIndex = TappedRowIndex(args),
                                            selectedIndexes = listViewList.SelectedItems?.Cast<object>().Select(item => Convert.ToInt32(item, CultureInfo.InvariantCulture)).ToArray() ?? Array.Empty<int>()
                                        })));
                            if (sourceField.OnRightClick.Length > 0 || request.OnRightClick.Length > 0)
                                listViewList.AddHandler(InputElement.PointerReleasedEvent, (_, args) =>
                                {
                                    if (args.InitialPressMouseButton != MouseButton.Right) return;
                                    args.Handled = true;
                                    var eventValue = JsonSerializer.Serialize(new
                                        {
                                            clickedIndex = PointerRowIndex(args),
                                            selectedIndexes = listViewList.SelectedItems?.Cast<object>().Select(item => Convert.ToInt32(item, CultureInfo.InvariantCulture)).ToArray() ?? Array.Empty<int>()
                                        });
                                    TriggerEvent("rightclick:" + sourceField.Name, sourceField, listViewGrid, eventValue);
                                });
                        }
                        break;
                    case ComboBox comboBox:
                        comboBox.SelectionChanged += (_, _) => TriggerEvent(eventKind + sourceField.Name, sourceField, comboBox);
                        if (sourceField.Type is "LookupField" or "AutoCompleteField")
                            comboBox.PropertyChanged += (_, args) => { if (args.Property == ComboBox.TextProperty) TriggerEvent(eventKind + sourceField.Name, sourceField, comboBox); };
                        break;
                    case ListBox listBox: listBox.SelectionChanged += (_, _) => TriggerEvent(eventKind + sourceField.Name, sourceField, listBox); break;
                    case StackPanel choicePanel when sourceField.Type is "MultiSelect" or "CheckBoxGroup":
                        if (sourceField.ChangeCallback)
                            foreach (var choice in choicePanel.Children.OfType<CheckBox>())
                                choice.IsCheckedChanged += (_, _) => TriggerEvent("change:" + sourceField.Name, sourceField, choicePanel);
                        break;
                    case CheckBox checkBox: checkBox.Click += (_, _) => TriggerEvent(eventKind + sourceField.Name, sourceField, checkBox); break;
                    case ToggleSwitch toggleSwitch: toggleSwitch.IsCheckedChanged += (_, _) => TriggerEvent(eventKind + sourceField.Name, sourceField, toggleSwitch); break;
                    case CalendarDatePicker calendarDatePicker: calendarDatePicker.SelectedDateChanged += (_, _) => TriggerEvent(eventKind + sourceField.Name, sourceField, calendarDatePicker); break;
                    case DatePicker datePicker: datePicker.SelectedDateChanged += (_, _) => TriggerEvent(eventKind + sourceField.Name, sourceField, datePicker); break;
                    case TimePicker timePicker: timePicker.SelectedTimeChanged += (_, _) => TriggerEvent(eventKind + sourceField.Name, sourceField, timePicker); break;
                    case DesktopDateTimeFieldEditor dateTimeEditor:
                        dateTimeEditor.DateEditor.SelectedDateChanged += (_, _) => TriggerEvent(eventKind + sourceField.Name, sourceField, dateTimeEditor);
                        dateTimeEditor.TimeEditor.SelectedTimeChanged += (_, _) => TriggerEvent(eventKind + sourceField.Name, sourceField, dateTimeEditor);
                        break;
                    case DesktopMonthFieldEditor monthEditor:
                        monthEditor.YearEditor.ValueChanged += (_, _) => TriggerEvent(eventKind + sourceField.Name, sourceField, monthEditor);
                        monthEditor.MonthEditor.SelectionChanged += (_, _) => TriggerEvent(eventKind + sourceField.Name, sourceField, monthEditor);
                        break;
                    case Button fileButton when sourceField.Type is "CameraPreview" or "FileField":
                        fileButton.Click += (_, _) =>
                        {
                            var isImage = sourceField.Type == "CameraPreview";
                            var requestJson = JsonSerializer.Serialize(new
                            {
                                title = sourceField.Label.Length == 0 ? (isImage ? "Choose image" : "Choose file") : sourceField.Label,
                                filter = isImage ? "Images|*.png;*.jpg;*.jpeg;*.webp" : string.IsNullOrWhiteSpace(sourceField.Accept) ? "All files|*.*" : "Accepted files|" + string.Join(';', sourceField.Accept.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Where(value => value.StartsWith('.')).Select(value => "*" + value).DefaultIfEmpty("*.*")),
                                multiple = !isImage && sourceField.Multiple
                            });
                            var pathsJson = !isImage && sourceField.Multiple ? DesktopDialogHost.ShowOpenFilesDialog(requestJson) : string.Empty;
                            var path = pathsJson.Length > 0 ? string.Empty : DesktopDialogHost.ShowOpenFileDialog(requestJson);
                            var selectedPaths = pathsJson.Length > 0 ? JsonSerializer.Deserialize<string[]>(pathsJson) ?? Array.Empty<string>() : path.Length > 0 ? [path] : Array.Empty<string>();
                            if (selectedPaths.Length == 0) return;
                            if (sourceField.Type == "FileField")
                            {
                                var files = new List<object>();
                                foreach (var selectedPath in selectedPaths)
                                {
                                    var info = new FileInfo(selectedPath);
                                    if (info.Length > sourceField.MaxFileBytes)
                                    {
                                        fileButton.Content = $"{info.Name} exceeds {sourceField.MaxFileBytes} bytes";
                                        return;
                                    }
                                    var bytes = File.ReadAllBytes(selectedPath);
                                    var contentType = Path.GetExtension(selectedPath).ToLowerInvariant() switch
                                    {
                                        ".txt" => "text/plain", ".pdf" => "application/pdf", ".json" => "application/json",
                                        ".png" => "image/png", ".jpg" or ".jpeg" => "image/jpeg", ".gif" => "image/gif",
                                        ".webp" => "image/webp", ".csv" => "text/csv", ".xml" => "application/xml",
                                        _ => "application/octet-stream"
                                    };
                                    files.Add(new { fileName = Path.GetFileName(selectedPath), contentType, length = bytes.LongLength, base64 = Convert.ToBase64String(bytes) });
                                }
                                var fileValue = sourceField.Multiple ? JsonSerializer.SerializeToElement(files) : JsonSerializer.SerializeToElement(files[0]);
                                if (!AcceptsDesktopFileSelection(sourceField, selectedPaths))
                                {
                                    fileButton.Content = "Selected file does not match Accept types";
                                    return;
                                }
                                fileButton.Tag = fileValue;
                                fileButton.Content = string.Join(", ", selectedPaths.Select(Path.GetFileName));
                            }
                            else
                            {
                                fileButton.Tag = selectedPaths[0];
                                fileButton.Content = selectedPaths[0];
                            }
                            TriggerEvent(eventKind + sourceField.Name, sourceField, fileButton);
                        };
                        break;
                    case Slider slider: slider.PropertyChanged += (_, e) => { if (e.Property == RangeBase.ValueProperty) TriggerEvent(eventKind + sourceField.Name, sourceField, slider); }; break;
                    case StackPanel radioPanel:
                        if (sourceField.Type == "CheckBoxGroup")
                            foreach (var checkBox in radioPanel.Children.OfType<CheckBox>()) checkBox.Click += (_, _) => TriggerEvent(eventKind + sourceField.Name, sourceField, radioPanel);
                        else
                            foreach (var radio in radioPanel.Children.OfType<RadioButton>()) radio.Click += (_, _) => TriggerEvent(eventKind + sourceField.Name, sourceField, radioPanel);
                        break;
                    case TextBox textBox: textBox.LostFocus += (_, _) => TriggerEvent(eventKind + sourceField.Name, sourceField, textBox); break;
                }
            }
        }

        panel.Children.Add(validationText);
        if (request.Buttons.Count > 0)
        {
            foreach (var definition in request.Buttons)
            {
                var button = new Button { Content = definition.Label, MinWidth = 80, IsVisible = definition.Visible, IsEnabled = definition.Enabled };
                if (definition.TabIndex is int tabIndex) button.TabIndex = tabIndex;
                ApplyButtonStyle(definition, button);
                customButtons[definition.Name] = button;
                buttonEnabled[definition.Name] = definition.Enabled;
                WireEvents(button, definition.Name, name => name switch { "click" => definition.OnClick.Length > 0, "doubleclick" => definition.OnDoubleClick.Length > 0, "rightclick" => definition.OnRightClick.Length > 0 || request.OnRightClick.Length > 0, "focus" => definition.OnFocus.Length > 0, "blur" => definition.OnBlur.Length > 0, "keydown" => definition.OnKeyDown.Length > 0, "keyup" => definition.OnKeyUp.Length > 0, _ => false });
                Action activate = () =>
                {
                    if (definition.OnClick.Length > 0)
                    {
                        TriggerEvent("click:" + definition.Name);
                        return;
                    }
                    TriggerEvent("button:" + definition.Name);
                    if (result is not null) return;
                    result = new DesktopFormResult(definition.Result.Length > 0 ? definition.Result : definition.Name, ReadCurrentValues());
                    window?.Close();
                };
                buttonActions[definition.Name] = activate;
                button.Click += (_, _) => activate();
                if (containerContents.TryGetValue(definition.ParentId, out var container))
                    container.Children.Add(button);
                else
                {
                    var children = gridChildControls.GetValueOrDefault(definition.ParentId) ?? rootComponents;
                    children.Add((definition.SiblingIndex, button, definition.LayoutRow - 1,
                        Math.Max(0, definition.LayoutColumn - 1), Math.Max(1, definition.ColumnSpan), Math.Max(1, definition.RowSpan)));
                }
            }
        }

        foreach (var (id, children) in gridChildControls) PlaceChildren(gridContents[id], children);
        PlaceChildren(fieldsGrid, rootComponents);

        static void PlaceChildren(Grid grid, List<(int Order, Control Control, int Row, int Column, int ColumnSpan, int RowSpan)> children)
        {
            var nextRow = 0;
            foreach (var item in children.OrderBy(item => item.Order))
            {
                var row = item.Row >= 0 ? item.Row : nextRow;
                nextRow = Math.Max(nextRow, row + item.RowSpan);
                EnsureRows(grid, nextRow);
                Grid.SetRow(item.Control, row);
                Grid.SetColumn(item.Control, item.Column);
                Grid.SetColumnSpan(item.Control, item.ColumnSpan);
                Grid.SetRowSpan(item.Control, item.RowSpan);
                grid.Children.Add(item.Control);
            }
        }
        foreach (var (gridId, definition) in gridDefinitions)
        {
            if (!gridContents.TryGetValue(gridId, out var explicitGrid)) continue;
            var targets = (gridChildControls.GetValueOrDefault(gridId)?.Select(item => item.Control) ?? Enumerable.Empty<Control>())
                .SelectMany(control => control is TemplatedControl templated ? new[] { templated } : control.GetVisualDescendants().OfType<TemplatedControl>());
            foreach (var child in targets)
            {
                if (definition.FontSize is > 0) child.FontSize = definition.FontSize.Value;
                if (!string.IsNullOrWhiteSpace(definition.Font)) child.FontFamily = new FontFamily(definition.Font);
            }
        }
        var ok = new Button { Content = "OK", MinWidth = 80 };
        var cancel = new Button { Content = "Cancel", MinWidth = 80 };
        if (request.DefaultButtonCornerRadius is double defaultButtonRadius)
        {
            ok.CornerRadius = new CornerRadius(defaultButtonRadius);
            cancel.CornerRadius = new CornerRadius(defaultButtonRadius);
        }
        footerButtons.Children.Add(ok);
        footerButtons.Children.Add(cancel);
        var formLayout = new Grid();
        formLayout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Star });
        formLayout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var scroll = new ScrollViewer { Content = panel };
        if (request.OnRightClick.Length > 0)
            WireEvents(scroll, "__xps_uiform", name => name == "rightclick");
        Grid.SetRow(scroll, 0);
        formLayout.Children.Add(scroll);
        var footer = new Border { Padding = new Thickness(16, 8, 16, 12), Child = footerButtons };
        Grid.SetRow(footer, 1);
        formLayout.Children.Add(footer);

        window = new Window
        {
            Title = request.Title,
            CanResize = request.Resizable,
            Width = request.Width is > 0 ? request.Width.Value : 640,
            Height = request.Height is > 0 ? request.Height.Value : 480,
            Icon = DesktopWindowIcon.Load(request.ApplicationIcon),
            Content = formLayout
        };
        window.AddHandler(InputElement.KeyDownEvent, (_, args) =>
        {
            if (args.Key == Key.Tab && args.KeyModifiers is KeyModifiers.None or KeyModifiers.Shift)
            {
                var fieldTargets = new List<(Control Target, int TabIndex, int Order, bool Eligible)>();
                for (var index = 0; index < request.Fields.Count; index++)
                {
                    var field = request.Fields[index];
                    if (editors.TryGetValue(field.Name, out var editor))
                        fieldTargets.Add((editor, editor.TabIndex, field.ComponentOrder, editor.IsVisible && editor.IsEnabled && editor.Focusable && editor.IsTabStop));
                }
                var buttonTargets = new List<(Control Target, int TabIndex, int Order, bool Eligible)>();
                for (var index = 0; index < request.Buttons.Count; index++)
                {
                    var definition = request.Buttons[index];
                    if (customButtons.TryGetValue(definition.Name, out var button))
                        buttonTargets.Add((button, button.TabIndex, definition.ComponentOrder, button.IsVisible && button.IsEnabled && button.Focusable && button.IsTabStop));
                }
                var defaultTargets = new[]
                {
                    (Target: (Control)ok, TabIndex: ok.TabIndex, Order: int.MaxValue - 1, Eligible: ok.IsVisible && ok.IsEnabled && ok.Focusable && ok.IsTabStop),
                    (Target: (Control)cancel, TabIndex: cancel.TabIndex, Order: int.MaxValue, Eligible: cancel.IsVisible && cancel.IsEnabled && cancel.Focusable && cancel.IsTabStop)
                };
                var focusTargets = OrderTabTargets(fieldTargets.Concat(buttonTargets).Concat(defaultTargets));
                var currentIndex = Enumerable.Range(0, focusTargets.Count).FirstOrDefault(index => ReferenceEquals(focusTargets[index], window.FocusManager.GetFocusedElement()), -1);
                var direction = args.KeyModifiers.HasFlag(KeyModifiers.Shift) ? -1 : 1;
                var nextIndex = focusTargets.Count == 0 ? -1 : (currentIndex + direction + focusTargets.Count) % focusTargets.Count;
                if (nextIndex >= 0) focusTargets[nextIndex].Focus(NavigationMethod.Tab, args.KeyModifiers);
                args.Handled = true;
                return;
            }
            foreach (var definition in request.Buttons)
            {
                if (!definition.Enabled || !definition.Visible || definition.HotKey.Length == 0 || !buttonActions.TryGetValue(definition.Name, out var activate)) continue;
                if (!MatchesHotKey(definition.HotKey, args)) continue;
                args.Handled = true;
                activate();
                break;
            }
        }, RoutingStrategies.Tunnel, handledEventsToo: true);
        if (!string.IsNullOrWhiteSpace(request.Background))
            window.Background = Brush.Parse(request.Background);
        ApplyPosition(window, request);

        static bool MatchesHotKey(string hotKey, KeyEventArgs args)
        {
            var parts = hotKey.Split('+', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length < 2) return false;
            var expected = KeyModifiers.None;
            for (var index = 0; index < parts.Length - 1; index++)
            {
                switch (parts[index].ToLowerInvariant())
                {
                    case "ctrl":
                    case "control": expected |= KeyModifiers.Control; break;
                    case "shift": expected |= KeyModifiers.Shift; break;
                    case "alt": expected |= KeyModifiers.Alt; break;
                    case "meta":
                    case "cmd":
                    case "win": expected |= KeyModifiers.Meta; break;
                    default: return false;
                }
            }
            return Enum.TryParse<Key>(parts[^1], true, out var key) && key != Key.None && args.Key == key && args.KeyModifiers == expected;
        }

        var loop = new DispatcherFrame();
        IReadOnlyDictionary<string, JsonElement> ReadCurrentValues()
        {
            var values = new Dictionary<string, JsonElement>(StringComparer.OrdinalIgnoreCase);
            foreach (var field in request.Fields)
            {
                if (field.Type.Equals("HiddenField", StringComparison.OrdinalIgnoreCase))
                {
                    if (field.Value is not null) values[field.Name] = JsonSerializer.SerializeToElement(field.Value);
                    continue;
                }
                if (editors.TryGetValue(field.Name, out var editor) && ReadEditorValue(field, editor) is { } value)
                    values[field.Name] = value;
            }
            return new ReadOnlyDictionary<string, JsonElement>(values);
        }

        ok.Click += (_, _) =>
        {
            foreach (var editor in editors.Values) DesktopAccessibilityHost.SetValidationError(editor, null);
            foreach (var errorText in fieldValidationTexts.Values)
            {
                errorText.Text = string.Empty;
                errorText.IsVisible = false;
            }
            validationText.IsVisible = false;

            if (request.ShowValidationErrors)
            {
                Control? firstInvalidEditor = null;
                foreach (var field in request.Fields)
                {
                    if (field.Type.Equals("HiddenField", StringComparison.OrdinalIgnoreCase)) continue;
                    if (!editors.TryGetValue(field.Name, out var editor)) continue;
                    optionOverrides.TryGetValue(field.Name, out var allowedOptions);
                    currentValidationErrors.TryGetValue(field.Name, out var currentValidationError);
                    var validationError = !string.IsNullOrEmpty(currentValidationError) ? currentValidationError : ValidateEditorValue(field, editor, allowedOptions);
                    if (validationError is null) continue;

                    if (fieldValidationTexts.TryGetValue(field.Name, out var errorText))
                    {
                        errorText.Text = validationError;
                        errorText.IsVisible = true;
                    }
                    DesktopAccessibilityHost.SetValidationError(editor, validationError);
                    firstInvalidEditor ??= editor;
                }

                if (firstInvalidEditor is not null)
                {
                    if (request.ValidationSummary)
                    {
                        var count = editors.Count(pair => DataValidationErrors.GetHasErrors(pair.Value));
                        validationText.Text = count == 1 ? "There is 1 validation error." : $"There are {count} validation errors.";
                        validationText.IsVisible = true;
                        if (request.AnnounceValidationErrors)
                            AutomationProperties.SetLiveSetting(validationText, AutomationLiveSetting.Assertive);
                    }
                    if (request.FocusFirstError) firstInvalidEditor.Focus();
                    return;
                }
            }

            result = new DesktopFormResult("OK", ReadCurrentValues());
            window.Close();
        };
        cancel.Click += (_, _) => { result = EmptyResult("Cancel"); window.Close(); };
        window.Closed += (_, _) => { DesktopWebViewHost.RemoveInstance(request.InstanceId); DesktopAccessibilityHost.Unregister(request.InstanceId); loop.Continue = false; };
        window.Opened += (_, _) =>
        {
            DesktopAccessibilityHost.Register(request.InstanceId, window, editors);
            if (request.Announcement.Length > 0) DesktopAccessibilityHost.Announce(window, request.Announcement, request.AnnouncementPriority);
            if (request.InitialFocus.Length > 0 && editors.TryGetValue(request.InitialFocus, out var initial)) initial.Focus();
            else editors.Values.FirstOrDefault(editor => editor.IsVisible && editor.IsEnabled && editor.Focusable && editor.IsTabStop)?.Focus();
        };
        window.Show();
        _testWindow = window;
        Dispatcher.UIThread.PushFrame(loop);
        _testWindow = null;
        return result ?? EmptyResult("Cancel");
    }

    private static void ApplyPosition(Window window, DesktopFormRequest request)
    {
        if (request.Center || (request.Top < 0 && request.Left < 0 && request.Right < 0 && request.Bottom < 0))
        {
            window.WindowStartupLocation = WindowStartupLocation.CenterScreen;
            return;
        }
        window.WindowStartupLocation = WindowStartupLocation.Manual;
        var area = window.Screens.Primary?.WorkingArea;
        if (area is null) return;
        var bounds = area.Value;
        var x = request.Left >= 0 ? bounds.X + request.Left : request.Right >= 0 ? bounds.Right - (int)window.Width - request.Right : bounds.X;
        var y = request.Top >= 0 ? bounds.Y + request.Top : request.Bottom >= 0 ? bounds.Bottom - (int)window.Height - request.Bottom : bounds.Y;
        window.Position = new PixelPoint(x, y);
    }

    private static Grid CreateFieldsGrid(int requestedColumns)
    {
        var grid = new Grid();
        var columns = Math.Clamp(requestedColumns, 1, 64);
        for (var i = 0; i < columns; i++) grid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
        return grid;
    }

    private static void EnsureRows(Grid grid, int requiredRows)
    {
        while (grid.RowDefinitions.Count < requiredRows) grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
    }

    private static void ApplyEditorState(DesktopFormField field, Control editor)
    {
        editor.IsEnabled = field.Enabled;
        editor.Focusable = field.Focusable && !field.AccessibilityHidden;
        editor.IsTabStop = field.IsTabStop && !field.AccessibilityHidden;
        if (field.TabIndex.HasValue) editor.TabIndex = field.TabIndex.Value;
        if (editor is TextBox textBox) textBox.IsReadOnly = field.ReadOnly;
        else if (field.ReadOnly) editor.IsEnabled = false;
    }

    private static void ApplyControlStyle(DesktopFormField field, Control control)
    {
        if (field.Width is > 0) control.Width = field.Width.Value;
        if (field.Height is > 0) control.Height = field.Height.Value;
        ApplyTypography(field, control);
        if (field.CornerRadius > 0 && control is TemplatedControl templated)
            templated.CornerRadius = new CornerRadius(field.CornerRadius);
    }

    private static void ApplyButtonStyle(DesktopFormButton definition, Button button)
    {
        if (definition.Width is > 0) button.Width = definition.Width.Value;
        if (definition.Height is > 0) button.Height = definition.Height.Value;
        ApplyTypography(definition.Font, definition.FontSize, button);
        if (definition.CornerRadius > 0) button.CornerRadius = new CornerRadius(definition.CornerRadius);
    }

    private static void ApplyTypography(DesktopFormField field, Control control)
        => ApplyTypography(field.Font, field.FontSize, control);

    private static void ApplyTypography(string font, double? fontSize, Control control)
    {
        if (control is not TemplatedControl styled) return;
        if (fontSize is > 0) styled.FontSize = fontSize.Value;
        if (font.Length > 0) styled.FontFamily = new FontFamily(font);
    }

    private static void ApplyFieldHints(DesktopFormField field, Control editor)
    {
        if (editor is TextBox textBox && field.Placeholder.Length > 0)
            textBox.PlaceholderText = field.Placeholder;
        if (field.Tooltip.Length > 0)
            ToolTip.SetTip(editor, field.Tooltip);
    }

    private static void ApplyReactiveUpdate(DesktopFormField field, Control editor, string? value, IReadOnlyList<DesktopFormOption> options, IReadOnlyList<string> selectedValues)
    {
        switch (editor)
        {
            case ComboBox comboBox:
                comboBox.ItemsSource = options;
                if (value is not null)
                {
                    if (comboBox.IsEditable) comboBox.Text = value;
                    else comboBox.SelectedItem = options.FirstOrDefault(option => option.Value == value);
                }
                break;
            case ListBox listBox:
                listBox.ItemsSource = options;
                if (field.Type == "MultiListBox")
                    listBox.SelectedItems = options.Where(option => selectedValues.Contains(option.Value, StringComparer.Ordinal)).Cast<object>().ToList();
                else if (value is not null)
                    listBox.SelectedItem = options.FirstOrDefault(option => option.Value == value);
                break;
            case StackPanel radioPanel:
                if (field.Type == "CheckBoxGroup")
                {
                    radioPanel.Children.Clear();
                    foreach (var option in options)
                        radioPanel.Children.Add(new CheckBox { Content = option.Tag, Tag = option.Value, IsEnabled = editor.IsEnabled, IsChecked = selectedValues.Contains(option.Value, StringComparer.Ordinal) });
                }
                else if (options.Count > 0)
                {
                    radioPanel.Children.Clear();
                    foreach (var option in options)
                    {
                        radioPanel.Children.Add(new RadioButton { Content = option.Tag, Tag = option.Value, GroupName = field.Name, IsEnabled = editor.IsEnabled, IsChecked = string.Equals(option.Value, value, StringComparison.Ordinal) });
                    }
                }
                break;
            case CheckBox checkBox when value is not null:
                checkBox.IsChecked = value.Equals("true", StringComparison.OrdinalIgnoreCase) || value == "1";
                break;
            case ToggleSwitch toggleSwitch when value is not null:
                toggleSwitch.IsChecked = value.Equals("true", StringComparison.OrdinalIgnoreCase) || value == "1";
                break;
            case ProgressBar progressBar:
                if (field.Type == "ProgressBar" && field.ProgressValue is double progressValue)
                    progressBar.Value = Math.Clamp(progressValue, progressBar.Minimum, progressBar.Maximum);
                if (field.Type == "ProgressBar" && field.ProgressIndeterminate is bool indeterminate)
                    progressBar.IsIndeterminate = indeterminate;
                if (field.Type == "ActivityIndicator" && field.ActivityRunning is bool running)
                    progressBar.IsVisible = running;
                break;
            case TextBox textBox when value is not null && !field.Password && !field.Type.Equals("PasswordField", StringComparison.OrdinalIgnoreCase):
                textBox.Text = value;
                break;
        }
    }

    private static Control CreateEditor(string instanceId, DesktopFormField field)
    {
        var value = field.Value ?? string.Empty;
        return field.Type switch
        {
            "TextArea" => new TextBox { Text = value, AcceptsReturn = true, MinHeight = 96, TextWrapping = TextWrapping.Wrap },
            "DateField" => CreateDatePicker(field),
            "TimeField" => CreateTimePicker(field),
            "DateTimeField" => CreateDateTimePicker(field),
            "MonthField" => CreateMonthPicker(field),
            "ColorField" => CreateColorPicker(field),
            "PasswordField" => new TextBox { Text = string.Empty, PasswordChar = '•' },
            "CheckBox" => new CheckBox { IsChecked = bool.TryParse(value, out var b) && b },
            "Switch" => new ToggleSwitch { IsChecked = bool.TryParse(value, out var switchValue) && switchValue, Content = field.Label },
            "Select" => CreateSelect(field),
            "LookupField" or "AutoCompleteField" => CreateLookup(field),
            "ListBox" => CreateListBox(field, false),
            "MultiListBox" => CreateListBox(field, true),
            "MultiSelect" => CreateListBox(field, true),
            "ListView" => CreateListView(field),
            "CheckBoxGroup" => CreateCheckBoxGroup(field),
            "RadioGroup" => CreateRadioGroup(field),
            "ProgressBar" => CreateProgressBar(field),
            "ActivityIndicator" => CreateActivityIndicator(field),
            "RangeField" or "Slider" => CreateSlider(field),
            "Icon" => CreateIcon(field),
            "Separator" => new Separator { HorizontalAlignment = HorizontalAlignment.Stretch },
            "Spacer" => new Border { Height = 16 },
            "Card" or "Panel" => CreatePanelContainer(field),
            "ScrollView" => CreateScrollContainer(),
            "CameraPreview" => new Button { Content = field.Label.Length == 0 ? "Choose image" : field.Label, HorizontalAlignment = HorizontalAlignment.Left },
            "FileField" => new Button { Content = field.Label.Length == 0 ? "Choose file" : field.Label, HorizontalAlignment = HorizontalAlignment.Left },
            "Map" => CreateCapabilityMessage("Map is not available in the desktop UIForm host."),
            "DocumentViewer" or "WebView" => DesktopWebViewHost.Create(instanceId, field.Name, field.WebViewSource, field.WebViewHtml, field.WebViewUserAgent, field.WebViewBackground, field.Type == "DocumentViewer"),
            "Audio" or "Video" => DesktopMediaHost.Create(instanceId, field),
            _ => field.Password ? new TextBox { Text = string.Empty, PasswordChar = '•' } : new TextBox { Text = value }
        };
    }

    private static Control CreateIcon(DesktopFormField field)
    {
        var icon = new TextBlock
        {
            Text = string.IsNullOrWhiteSpace(field.Icon) ? field.Label : field.Icon,
            FontSize = field.FontSize ?? 20,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            IsHitTestVisible = false,
            Focusable = false,
            IsTabStop = false
        };
        if (field.AccessibilityHidden)
            AutomationProperties.SetAccessibilityView(icon, AccessibilityView.Raw);
        return icon;
    }

    private static Control CreateCapabilityMessage(string message)
    {
        var text = new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(8) };
        AutomationProperties.SetName(text, message);
        AutomationProperties.SetHelpText(text, "UIForm component capability unavailable");
        return text;
    }

    private static ProgressBar CreateProgressBar(DesktopFormField field)
        => new()
        {
            Minimum = 0,
            Maximum = 1,
            Value = Math.Clamp(field.ProgressValue ?? 0, 0, 1),
            IsIndeterminate = field.ProgressIndeterminate ?? false,
            HorizontalAlignment = HorizontalAlignment.Stretch
        };

    private static Control CreateColorPicker(DesktopFormField field)
        => DesktopColorFieldEditor.Create(field.Value ?? string.Empty);

    private static string ColorMapColorAt(int width, int height, int x, int y)
    {
        var hue = width <= 1 ? 0d : (double)x / (width - 1) * 360d;
        var saturation = height <= 1 ? 1d : (double)y / (height - 1);
        var chroma = saturation;
        var segment = hue / 60d;
        var intermediate = chroma * (1d - Math.Abs(segment % 2d - 1d));
        var (red, green, blue) = segment switch
        {
            < 1d => (chroma, intermediate, 0d), < 2d => (intermediate, chroma, 0d),
            < 3d => (0d, chroma, intermediate), < 4d => (0d, intermediate, chroma),
            < 5d => (intermediate, 0d, chroma), _ => (chroma, 0d, intermediate)
        };
        return $"#{(int)Math.Round(red * 255d):X2}{(int)Math.Round(green * 255d):X2}{(int)Math.Round(blue * 255d):X2}";
    }

    internal static string ColorMapSwatchAt(int width, int height, int x, int y) => ColorMapColorAt(width, height, x, y);

    private static Border CreatePanelContainer(DesktopFormField field)
        => new()
        {
            BorderBrush = Brushes.Gray,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(field.CornerRadius),
            Padding = new Thickness(field.Padding > 0 ? field.Padding : 8),
            Background = TryParseBrush(field.Background),
            Child = new StackPanel { Spacing = 4 }
        };

    private static IBrush? TryParseBrush(string value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        try { return Brush.Parse(value); }
        catch (FormatException) { return null; }
        catch (ArgumentException) { return null; }
    }

    private static ScrollViewer CreateScrollContainer()
        => new() { Content = new StackPanel { Spacing = 4 }, MaxHeight = 320 };

    private static StackPanel? GetContainerContent(Control editor)
        => editor switch
        {
            Border { Child: StackPanel panel } => panel,
            ScrollViewer { Content: StackPanel panel } => panel,
            _ => null
        };

    private static ProgressBar CreateActivityIndicator(DesktopFormField field)
        => new()
        {
            IsIndeterminate = true,
            IsVisible = field.ActivityRunning ?? true,
            HorizontalAlignment = HorizontalAlignment.Stretch
        };

    private static Slider CreateSlider(DesktopFormField field)
    {
        var minimum = Convert.ToDouble(field.Minimum ?? 0, CultureInfo.InvariantCulture);
        var maximum = Convert.ToDouble(field.Maximum ?? 1, CultureInfo.InvariantCulture);
        if (maximum <= minimum) maximum = minimum + 1;
        var value = double.TryParse(field.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed) ? parsed : minimum;
        return new Slider
        {
            Minimum = minimum,
            Maximum = maximum,
            Value = Math.Clamp(value, minimum, maximum),
            TickFrequency = field.Step ?? 1,
            IsSnapToTickEnabled = field.Step is > 0,
            HorizontalAlignment = HorizontalAlignment.Stretch
        };
    }

    private static CalendarDatePicker CreateDatePicker(DesktopFormField field)
    {
        var picker = new CalendarDatePicker { HorizontalAlignment = HorizontalAlignment.Stretch };
        if (DateTime.TryParseExact(field.DateMinimum, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var minimum))
            picker.DisplayDateStart = minimum.Date;
        if (DateTime.TryParseExact(field.DateMaximum, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var maximum))
            picker.DisplayDateEnd = maximum.Date;
        if (DateTime.TryParseExact(field.Value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
            picker.SelectedDate = date.Date;
        return picker;
    }

    private static TimePicker CreateTimePicker(DesktopFormField field)
    {
        var picker = new TimePicker { HorizontalAlignment = HorizontalAlignment.Stretch };
        if (TimeSpan.TryParseExact(field.Value, new[] { "hh\\:mm", "hh\\:mm\\:ss" }, CultureInfo.InvariantCulture, out var time))
            picker.SelectedTime = time;
        return picker;
    }

    private static DesktopDateTimeFieldEditor CreateDateTimePicker(DesktopFormField field)
    {
        var editor = new DesktopDateTimeFieldEditor();
        if (DateTime.TryParseExact(field.Value, "yyyy-MM-dd'T'HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var value) ||
            DateTime.TryParseExact(field.Value, "yyyy-MM-dd'T'HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out value))
        {
            editor.DateEditor.SelectedDate = new DateTimeOffset(value.Date);
            editor.TimeEditor.SelectedTime = value.TimeOfDay;
        }
        return editor;
    }

    private static DesktopMonthFieldEditor CreateMonthPicker(DesktopFormField field)
    {
        var editor = new DesktopMonthFieldEditor();
        if (DateTime.TryParseExact(field.Value, "yyyy-MM", CultureInfo.InvariantCulture, DateTimeStyles.None, out var value))
        {
            editor.YearEditor.Value = value.Year;
            editor.MonthEditor.SelectedIndex = value.Month - 1;
        }
        return editor;
    }

    private static Control CreateSelect(DesktopFormField field)
    {
        var box = new ComboBox { ItemsSource = field.Options };
        if (!string.IsNullOrEmpty(field.Value)) box.SelectedItem = field.Options.FirstOrDefault(option => option.Value == field.Value);
        return box;
    }

    private static ComboBox CreateLookup(DesktopFormField field)
    {
        var box = new ComboBox { ItemsSource = field.Options, IsEditable = true, Text = field.Value ?? string.Empty };
        if (!string.IsNullOrEmpty(field.Value)) box.SelectedItem = field.Options.FirstOrDefault(option => option.Value == field.Value);
        return box;
    }

    private static Control CreateListBox(DesktopFormField field, bool multiple)
    {
        var box = new ListBox
        {
            ItemsSource = field.Options,
            MinHeight = 112,
            SelectionMode = multiple ? SelectionMode.Multiple | SelectionMode.Toggle : SelectionMode.Single
        };
        if (multiple)
            box.SelectedItems = field.Options.Where(option => field.Values.Contains(option.Value, StringComparer.Ordinal)).Cast<object>().ToList();
        else if (!string.IsNullOrEmpty(field.Value))
            box.SelectedItem = field.Options.FirstOrDefault(option => option.Value == field.Value);
        return box;
    }

    private static Control CreateListView(DesktopFormField field)
    {
        var grid = new Grid { MinHeight = 120, MaxHeight = 480 };
        var row = new RowDefinition(GridLength.Auto);
        grid.RowDefinitions.Add(row);
        var header = new Grid { ColumnSpacing = 8, Background = Brushes.LightGray };
        for (var i = 0; i < field.ListViewColumns.Count; i++)
        {
            header.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
            header.Children.Add(new TextBlock { Text = field.ListViewColumns[i].Split('|', 2)[^1], FontWeight = FontWeight.Bold, Margin = new Thickness(6) });
            Grid.SetColumn(header.Children[^1], i);
        }
        grid.Children.Add(header);
        var list = new ListBox
        {
            ItemsSource = Enumerable.Range(0, field.ListViewRows.Count).ToArray(),
            SelectionMode = field.MultiSelect ? SelectionMode.Multiple | SelectionMode.Toggle : SelectionMode.Single,
            MinHeight = 96
        };
        Grid.SetRow(list, 1);
        grid.RowDefinitions.Add(new RowDefinition(GridLength.Star));
        list.ItemTemplate = new Avalonia.Controls.Templates.FuncDataTemplate<int>((index, _) =>
        {
            var cells = new Grid { ColumnSpacing = 8 };
            for (var columnIndex = 0; columnIndex < field.ListViewColumns.Count; columnIndex++)
            {
                cells.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
                var columnName = field.ListViewColumns[columnIndex].Split('|', 2)[0];
                var text = field.ListViewRows[index].ValueKind == JsonValueKind.Object && field.ListViewRows[index].TryGetProperty(columnName, out var value)
                    ? value.ValueKind == JsonValueKind.String ? value.GetString() ?? string.Empty : value.ToString()
                    : string.Empty;
                cells.Children.Add(new TextBlock { Text = text, Margin = new Thickness(6) });
                Grid.SetColumn(cells.Children[^1], columnIndex);
            }
            return cells;
        }, true);
        grid.Children.Add(list);
        return grid;
    }

    private static Control CreateRadioGroup(DesktopFormField field)
    {
        var panel = new StackPanel { Spacing = 4 };
        foreach (var option in field.Options) panel.Children.Add(new RadioButton { Content = option.Tag, Tag = option.Value, GroupName = field.Name, IsChecked = string.Equals(option.Value, field.Value, StringComparison.Ordinal) });
        return panel;
    }

    private static Control CreateCheckBoxGroup(DesktopFormField field)
    {
        var panel = new StackPanel { Spacing = 4 };
        foreach (var option in field.Options)
            panel.Children.Add(new CheckBox { Content = option.Tag, Tag = option.Value, IsChecked = field.Values.Contains(option.Value, StringComparer.Ordinal) });
        return panel;
    }

    private static string? ValidateEditorValue(DesktopFormField field, Control editor, IReadOnlyList<string>? allowedOptions = null)
    {
        var text = ReadEditorText(field, editor);
        if (field.Required && field.Type == "MultiListBox" && editor is ListBox requiredList && (requiredList.SelectedItems?.Count ?? 0) == 0)
            return $"{field.LabelOrName()} is required.";
        if (field.Required && string.IsNullOrEmpty(text)) return $"{field.LabelOrName()} is required.";
        if (field.Type is "TextField" or "TextArea" or "PasswordField" or "EmailField" or "UrlField")
        {
            if (field.MinLength.HasValue && text.Length < field.MinLength.Value) return $"{field.LabelOrName()} must contain at least {field.MinLength.Value} characters.";
            if (field.MaxLength.HasValue && text.Length > field.MaxLength.Value) return $"{field.LabelOrName()} must contain at most {field.MaxLength.Value} characters.";
        }
        if (field.Type == "MultiListBox" && editor is ListBox multiList)
        {
            var options = allowedOptions ?? field.Options.Select(option => option.Value).ToArray();
            var selectedItems = multiList.SelectedItems;
            if (selectedItems is not null)
            {
                foreach (var selected in selectedItems.Cast<DesktopFormOption>().Select(item => item.Value))
                    if (!options.Contains(selected, StringComparer.Ordinal)) return $"{field.LabelOrName()} contains an unsupported option.";
            }
            return null;
        }
        if (string.IsNullOrEmpty(text)) return null;

        if (field.RegexPattern.Length > 0)
        {
            try
            {
                if (!Regex.IsMatch(text, field.RegexPattern, RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(250)))
                    return $"{field.LabelOrName()} does not match the required format.";
            }
            catch (RegexMatchTimeoutException)
            {
                return $"{field.LabelOrName()} could not be validated in time.";
            }
        }

        switch (field.Type)
        {
            case "NumberField":
            case "RangeField":
            case "DecimalField":
            case "CurrencyField":
                if (!decimal.TryParse(text, NumberStyles.Number, CultureInfo.InvariantCulture, out var number)) return $"{field.LabelOrName()} must contain a valid number.";
                if (field.Minimum.HasValue && number < field.Minimum.Value) return $"{field.LabelOrName()} must be at least {field.Minimum.Value.ToString(CultureInfo.InvariantCulture)}.";
                if (field.Maximum.HasValue && number > field.Maximum.Value) return $"{field.LabelOrName()} must be at most {field.Maximum.Value.ToString(CultureInfo.InvariantCulture)}.";
                break;
            case "DateField":
                if (!DateTime.TryParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var dateValue))
                    return $"{field.LabelOrName()} must contain a valid date in yyyy-MM-dd format.";
                if (field.DateMinimum.Length > 0 && DateTime.TryParseExact(field.DateMinimum, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var dateMinimum) && dateValue < dateMinimum)
                    return $"{field.LabelOrName()} must be on or after {field.DateMinimum}.";
                if (field.DateMaximum.Length > 0 && DateTime.TryParseExact(field.DateMaximum, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var dateMaximum) && dateValue > dateMaximum)
                    return $"{field.LabelOrName()} must be on or before {field.DateMaximum}.";
                break;
            case "TimeField":
                if (!TimeOnly.TryParseExact(text, new[] { "HH:mm", "HH:mm:ss" }, CultureInfo.InvariantCulture, DateTimeStyles.None, out var timeValue))
                    return $"{field.LabelOrName()} must contain a valid time in HH:mm or HH:mm:ss format.";
                if (field.TimeMinimum.Length > 0 && TimeOnly.TryParseExact(field.TimeMinimum, "HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out var timeMinimum) && timeValue < timeMinimum)
                    return $"{field.LabelOrName()} must be at or after {field.TimeMinimum}.";
                if (field.TimeMaximum.Length > 0 && TimeOnly.TryParseExact(field.TimeMaximum, "HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out var timeMaximum) && timeValue > timeMaximum)
                    return $"{field.LabelOrName()} must be at or before {field.TimeMaximum}.";
                break;
            case "DateTimeField":
                if (!DateTime.TryParseExact(text, new[] { "yyyy-MM-dd'T'HH:mm", "yyyy-MM-dd'T'HH:mm:ss" }, CultureInfo.InvariantCulture, DateTimeStyles.None, out var dateTimeValue))
                    return $"{field.LabelOrName()} must contain a valid local date/time.";
                if (field.DateTimeMinimum.Length > 0 && DateTime.TryParseExact(field.DateTimeMinimum, "yyyy-MM-dd'T'HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out var dateTimeMinimum) && dateTimeValue < dateTimeMinimum)
                    return $"{field.LabelOrName()} must be on or after {field.DateTimeMinimum}.";
                if (field.DateTimeMaximum.Length > 0 && DateTime.TryParseExact(field.DateTimeMaximum, "yyyy-MM-dd'T'HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out var dateTimeMaximum) && dateTimeValue > dateTimeMaximum)
                    return $"{field.LabelOrName()} must be on or before {field.DateTimeMaximum}.";
                break;
            case "MonthField":
                if (!DateTime.TryParseExact(text, "yyyy-MM", CultureInfo.InvariantCulture, DateTimeStyles.None, out var monthValue))
                    return $"{field.LabelOrName()} must contain a valid month in yyyy-MM format.";
                if (field.MonthMinimum.Length > 0 && DateTime.TryParseExact(field.MonthMinimum, "yyyy-MM", CultureInfo.InvariantCulture, DateTimeStyles.None, out var monthMinimum) && monthValue < monthMinimum)
                    return $"{field.LabelOrName()} must be on or after {field.MonthMinimum}.";
                if (field.MonthMaximum.Length > 0 && DateTime.TryParseExact(field.MonthMaximum, "yyyy-MM", CultureInfo.InvariantCulture, DateTimeStyles.None, out var monthMaximum) && monthValue > monthMaximum)
                    return $"{field.LabelOrName()} must be on or before {field.MonthMaximum}.";
                break;
            case "ColorField": if (!Regex.IsMatch(text, "^#[0-9A-Fa-f]{6}$", RegexOptions.CultureInvariant)) return $"{field.LabelOrName()} must contain a color in #RRGGBB format."; break;
            case "EmailField":
                try { var address = new MailAddress(text); if (!address.Address.Equals(text, StringComparison.OrdinalIgnoreCase)) return $"{field.LabelOrName()} must contain a valid email address."; }
                catch (FormatException) { return $"{field.LabelOrName()} must contain a valid email address."; }
                break;
            case "UrlField": if (!Uri.TryCreate(text, UriKind.Absolute, out var uri) || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps)) return $"{field.LabelOrName()} must contain an absolute HTTP or HTTPS URL."; break;
            case "Select":
            case "ListBox":
            case "RadioGroup": var options = allowedOptions ?? field.Options.Select(option => option.Value).ToArray(); if (!options.Contains(text, StringComparer.Ordinal)) return $"{field.LabelOrName()} contains an unsupported option."; break;
        }
        return null;
    }

    private static string ReadEditorEventValue(DesktopFormField field, Control editor)
    {
        if (field.Type == "FileField" && editor is Button { Tag: JsonElement fileEventValue }) return fileEventValue.GetRawText();
        if (field.Type == "MultiListBox" && editor is ListBox multiList)
        {
            var selectedItems = multiList.SelectedItems;
            var selectedValues = selectedItems?.Cast<DesktopFormOption>().Select(item => item.Value).Where(item => item.Length > 0).ToArray() ?? Array.Empty<string>();
            return JsonSerializer.Serialize(selectedValues);
        }
        if (field.Type is "MultiSelect" or "CheckBoxGroup" && editor is StackPanel choicePanel)
            return JsonSerializer.Serialize(choicePanel.Children.OfType<CheckBox>().Where(item => item.IsChecked == true).Select(item => item.Tag?.ToString() ?? string.Empty).Where(item => item.Length > 0).ToArray());
        if (field.Type == "ListView" && editor is Grid { Children: var children })
        {
            var list = children.OfType<ListBox>().FirstOrDefault();
            var selected = list?.SelectedItems?.Cast<object>().Select(item => Convert.ToInt32(item, CultureInfo.InvariantCulture)).ToArray() ?? Array.Empty<int>();
            return JsonSerializer.Serialize(new { clickedIndex = -1, selectedIndexes = selected });
        }
        return ReadEditorText(field, editor);
    }

    private static string ReadEditorText(DesktopFormField field, Control editor)
    {
        if (field.Type == "ColorField" && editor.GetVisualDescendants().OfType<TextBox>().FirstOrDefault() is { } colorEditor)
            return colorEditor.Text ?? string.Empty;
        if (editor is TextBox textBox) return textBox.Text ?? string.Empty;
        if (editor is Slider slider) return slider.Value.ToString(CultureInfo.InvariantCulture);
        if (editor is CheckBox checkBox) return checkBox.IsChecked == true ? "true" : string.Empty;
        if (editor is ToggleSwitch toggleSwitch) return toggleSwitch.IsChecked == true ? "true" : string.Empty;
        if (editor is CalendarDatePicker calendarDatePicker) return calendarDatePicker.SelectedDate?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? string.Empty;
        if (editor is DatePicker datePicker) return datePicker.SelectedDate?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? string.Empty;
        if (editor is TimePicker timePicker) return timePicker.SelectedTime?.ToString("hh\\:mm\\:ss", CultureInfo.InvariantCulture) ?? string.Empty;
        if (editor is DesktopDateTimeFieldEditor dateTimeEditor)
        {
            if (dateTimeEditor.DateEditor.SelectedDate is not DateTimeOffset date) return string.Empty;
            return date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + "T" +
                   (dateTimeEditor.TimeEditor.SelectedTime ?? TimeSpan.Zero).ToString(@"hh\:mm", CultureInfo.InvariantCulture);
        }
        if (editor is DesktopMonthFieldEditor monthEditor)
        {
            var year = Convert.ToInt32(monthEditor.YearEditor.Value ?? DateTime.Now.Year, CultureInfo.InvariantCulture);
            var month = monthEditor.MonthEditor.SelectedIndex >= 0 ? monthEditor.MonthEditor.SelectedIndex + 1 : DateTime.Now.Month;
            return year.ToString("0000", CultureInfo.InvariantCulture) + "-" + month.ToString("00", CultureInfo.InvariantCulture);
        }
        if (editor is Button button && field.Type is "CameraPreview" or "FileField") return button.Tag?.ToString() ?? string.Empty;
        if (editor is ComboBox comboBox) return comboBox.IsEditable && comboBox.SelectedItem is not DesktopFormOption ? comboBox.Text ?? string.Empty : (comboBox.SelectedItem as DesktopFormOption)?.Value ?? string.Empty;
        if (editor is ListBox listBox) return (listBox.SelectedItem as DesktopFormOption)?.Value ?? string.Empty;
        if (editor is StackPanel radioPanel) return radioPanel.Children.OfType<RadioButton>().FirstOrDefault(x => x.IsChecked == true)?.Tag?.ToString() ?? string.Empty;
        if (editor is StackPanel checkBoxPanel) return string.Join('\u001f', checkBoxPanel.Children.OfType<CheckBox>().Where(x => x.IsChecked == true).Select(x => x.Tag?.ToString() ?? string.Empty));
        return string.Empty;
    }

    private static JsonElement? ReadEditorValue(DesktopFormField field, Control editor)
    {
        if (field.Type == "ColorField" && editor.GetVisualDescendants().OfType<TextBox>().FirstOrDefault() is { } colorEditor)
            return JsonSerializer.SerializeToElement((colorEditor.Text ?? string.Empty).ToLowerInvariant());
        if (editor is TextBox textBox)
        {
            var text = textBox.Text ?? string.Empty;
            if (field.Type is "NumberField" or "RangeField" or "DecimalField" or "CurrencyField" && decimal.TryParse(text, NumberStyles.Number, CultureInfo.InvariantCulture, out var number)) return JsonSerializer.SerializeToElement(number);
            if (field.Type == "ColorField" && text.Length > 0) return JsonSerializer.SerializeToElement(text.ToLowerInvariant());
            return JsonSerializer.SerializeToElement(text);
        }
        if (editor is Slider slider) return JsonSerializer.SerializeToElement(slider.Value);
        if (editor is CheckBox checkBox) return JsonSerializer.SerializeToElement(checkBox.IsChecked == true);
        if (editor is ToggleSwitch toggleSwitch) return JsonSerializer.SerializeToElement(toggleSwitch.IsChecked == true);
        if (editor is CalendarDatePicker calendarDatePicker) return JsonSerializer.SerializeToElement(calendarDatePicker.SelectedDate?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? string.Empty);
        if (editor is DatePicker datePicker) return JsonSerializer.SerializeToElement(datePicker.SelectedDate?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? string.Empty);
        if (editor is TimePicker timePicker) return JsonSerializer.SerializeToElement(timePicker.SelectedTime?.ToString("hh\\:mm\\:ss", CultureInfo.InvariantCulture) ?? string.Empty);
        if (editor is DesktopDateTimeFieldEditor dateTimeEditor) return JsonSerializer.SerializeToElement(ReadEditorText(field, dateTimeEditor));
        if (editor is DesktopMonthFieldEditor monthEditor) return JsonSerializer.SerializeToElement(ReadEditorText(field, monthEditor));
        if (editor is Button fileButton && field.Type == "FileField" && fileButton.Tag is JsonElement fileValue) return fileValue;
        if (editor is Button button && field.Type is "CameraPreview" or "FileField") return JsonSerializer.SerializeToElement(button.Tag?.ToString() ?? string.Empty);
        if (editor is ComboBox comboBox) return JsonSerializer.SerializeToElement(comboBox.IsEditable && comboBox.SelectedItem is not DesktopFormOption ? comboBox.Text ?? string.Empty : (comboBox.SelectedItem as DesktopFormOption)?.Value ?? string.Empty);
        if (editor is ListBox listBox)
        {
            if (field.Type is "MultiListBox" or "MultiSelect")
            {
                var selectedItems = listBox.SelectedItems;
                var selected = selectedItems is null
                    ? Array.Empty<string>()
                    : selectedItems.Cast<DesktopFormOption>().Select(item => item.Value).Where(item => item.Length > 0).ToArray();
                return JsonSerializer.SerializeToElement(selected);
            }
            return JsonSerializer.SerializeToElement((listBox.SelectedItem as DesktopFormOption)?.Value ?? string.Empty);
        }
        if (field.Type is "MultiSelect" or "CheckBoxGroup" && editor is StackPanel choicePanel)
            return JsonSerializer.SerializeToElement(choicePanel.Children.OfType<CheckBox>().Where(item => item.IsChecked == true)
                .Select(item => item.Tag?.ToString() ?? string.Empty).Where(item => item.Length > 0).ToArray());
        if (editor is StackPanel radioPanel)
        {
            var selected = radioPanel.Children.OfType<RadioButton>().FirstOrDefault(x => x.IsChecked == true)?.Tag?.ToString() ?? string.Empty;
            return JsonSerializer.SerializeToElement(selected);
        }
        if (editor is StackPanel checkBoxPanel)
            return JsonSerializer.SerializeToElement(checkBoxPanel.Children.OfType<CheckBox>().Where(x => x.IsChecked == true).Select(x => x.Tag?.ToString() ?? string.Empty).ToArray());
        return null;
    }

    private static bool AcceptsDesktopFileSelection(DesktopFormField field, IEnumerable<string> paths)
    {
        if (string.IsNullOrWhiteSpace(field.Accept)) return true;
        foreach (var path in paths)
        {
            var extension = Path.GetExtension(path);
            var contentType = extension.ToLowerInvariant() switch
            {
                ".txt" => "text/plain", ".pdf" => "application/pdf", ".json" => "application/json",
                ".png" => "image/png", ".jpg" or ".jpeg" => "image/jpeg", ".gif" => "image/gif",
                ".webp" => "image/webp", ".csv" => "text/csv", ".xml" => "application/xml",
                ".text" => "text/plain", ".htm" or ".html" => "text/html", ".zip" => "application/zip",
                ".bmp" => "image/bmp", ".svg" => "image/svg+xml", ".mp3" => "audio/mpeg", ".wav" => "audio/wav",
                ".mp4" => "video/mp4", ".webm" => "video/webm",
                _ => "application/octet-stream"
            };
            var accepted = field.Accept.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Any(value => value.Length > 0 && value[0] == '.' && extension.Equals(value, StringComparison.OrdinalIgnoreCase) ||
                              value.EndsWith("/*", StringComparison.Ordinal) && contentType.StartsWith(value[..^1], StringComparison.OrdinalIgnoreCase) ||
                              value.Equals(contentType, StringComparison.OrdinalIgnoreCase));
            if (!accepted) return false;
        }
        return true;
    }

    public static string? WebViewCommand(string instanceId, string fieldName, string command, string? argument) => DesktopWebViewHost.TryCommand(instanceId, fieldName, command, argument);

    public static string? MediaCommand(string instanceId, string fieldName, string command, string? argument) => DesktopWebViewHost.TryCommand(instanceId, fieldName, "script", command switch
    {
        "source" => "document.querySelector('audio,video').src=" + System.Text.Json.JsonSerializer.Serialize(argument ?? string.Empty) + ";document.querySelector('audio,video').load();",
        "position" => "String(Math.round(document.querySelector('audio,video').currentTime*1000))",
        "duration" => "String(Math.round((document.querySelector('audio,video').duration||0)*1000))",
        "playing" => "String(!document.querySelector('audio,video').paused)",
        "play" => "document.querySelector('audio,video').play();",
        "pause" => "document.querySelector('audio,video').pause();",
        "stop" => "document.querySelector('audio,video').pause();document.querySelector('audio,video').currentTime=0;",
        "volume" => "document.querySelector('audio,video').volume=" + (argument ?? "1") + ";",
        "muted" => "document.querySelector('audio,video').muted=" + (argument ?? "false") + ";",
        "loop" => "document.querySelector('audio,video').loop=" + (argument ?? "false") + ";",
        "autoplay" => "document.querySelector('audio,video').autoplay=" + (argument ?? "false") + ";",
        "rate" => "document.querySelector('audio,video').playbackRate=" + (argument ?? "1") + ";",
        _ => throw new InvalidOperationException("Unknown UIForm desktop media command: " + command)
    });

    private static DesktopFormResult EmptyResult(string result) => new(result, new ReadOnlyDictionary<string, JsonElement>(new Dictionary<string, JsonElement>()));
    private static string LabelOrName(this DesktopFormField field) => string.IsNullOrWhiteSpace(field.Label) ? field.Name : field.Label;
}

internal sealed class DesktopColorFieldEditor : Grid
{
    public event EventHandler? ValueChanged;
    public TextBox ValueEditor { get; }
    public Button PreviewButton { get; }
    public Popup PickerPopup { get; }
    public UniformGrid Swatches { get; }

    private DesktopColorFieldEditor(string value)
    {
        ValueEditor = new TextBox { Text = value, PlaceholderText = "#RRGGBB", MinWidth = 120 };
        PreviewButton = new Button { Width = 36, Height = 32, Padding = new Thickness(0), Content = string.Empty, Focusable = true };
        PickerPopup = new Popup { Placement = PlacementMode.Bottom };
        Swatches = new UniformGrid { Rows = 8, Columns = 18, Margin = new Thickness(6) };
        for (var y = 0; y < 8; y++)
        for (var x = 0; x < 18; x++)
        {
            var color = DesktopFormHost.ColorMapSwatchAt(18, 8, x, y);
            var button = new Button { Width = 24, Height = 24, Padding = new Thickness(0), Background = new SolidColorBrush(Avalonia.Media.Color.Parse(color)) };
            AutomationProperties.SetName(button, "Select " + color);
            button.Click += (_, _) => { ValueEditor.Text = color; PickerPopup.IsOpen = false; };
            Swatches.Children.Add(button);
        }
        PickerPopup.Child = new Border { Background = Brushes.White, BorderBrush = Brushes.Gray, BorderThickness = new Thickness(1), Child = Swatches };
        PreviewButton.Click += (_, _) => PickerPopup.IsOpen = !PickerPopup.IsOpen;
        PreviewButton.KeyDown += (_, args) =>
        {
            if (args.Key != Key.Down || !args.KeyModifiers.HasFlag(KeyModifiers.Alt)) return;
            PickerPopup.IsOpen = !PickerPopup.IsOpen;
            args.Handled = true;
        };
        void UpdatePreview()
        {
            PreviewButton.Background = Avalonia.Media.Color.TryParse(ValueEditor.Text, out var color) ? new SolidColorBrush(color) : Brushes.Transparent;
            AutomationProperties.SetName(PreviewButton, string.IsNullOrWhiteSpace(ValueEditor.Text) ? "Choose a color" : "Choose color " + ValueEditor.Text);
        }
        ValueEditor.TextChanged += (_, _) => { UpdatePreview(); ValueChanged?.Invoke(this, EventArgs.Empty); };
        UpdatePreview();
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        row.Children.Add(ValueEditor);
        row.Children.Add(PreviewButton);
        Children.Add(row);
        Children.Add(PickerPopup);
        ToolTip.SetTip(PreviewButton, "Choose color");
    }

    public static DesktopColorFieldEditor Create(string value) => new(value);
}

internal sealed class DesktopDateTimeFieldEditor : StackPanel
{
    public DatePicker DateEditor { get; } = new();
    public TimePicker TimeEditor { get; } = new();

    public DesktopDateTimeFieldEditor()
    {
        Orientation = Orientation.Horizontal;
        Spacing = 8;
        Children.Add(DateEditor);
        Children.Add(TimeEditor);
    }
}

internal sealed class DesktopMonthFieldEditor : StackPanel
{
    public NumericUpDown YearEditor { get; } = new() { Minimum = 1, Maximum = 9999, Width = 120 };
    public ComboBox MonthEditor { get; } = new()
    {
        ItemsSource = Enumerable.Range(1, 12).Select(month => month.ToString("00", CultureInfo.InvariantCulture)).ToArray(),
        Width = 100
    };

    public DesktopMonthFieldEditor()
    {
        Orientation = Orientation.Horizontal;
        Spacing = 8;
        Children.Add(YearEditor);
        Children.Add(MonthEditor);
    }
}

internal sealed class XpsDesktopApplication : Application
{
    public override void Initialize() => Styles.Add(new FluentTheme());
    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop) desktop.ShutdownMode = ShutdownMode.OnExplicitShutdown;
        base.OnFrameworkInitializationCompleted();
    }
}
