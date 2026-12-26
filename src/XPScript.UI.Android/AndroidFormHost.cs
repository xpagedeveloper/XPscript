using System.Text.Json;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace XPScript.UI.Android;

public static class AndroidFormHost
{
    public static void ShowToast(string requestJson)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(requestJson);
        if (!Dispatcher.UIThread.CheckAccess())
        {
            Dispatcher.UIThread.Post(() => ShowToast(requestJson));
            return;
        }
        using var document = JsonDocument.Parse(requestJson);
        var root = document.RootElement;
        var message = root.TryGetProperty("message", out var messageValue) ? messageValue.GetString() ?? string.Empty : string.Empty;
        var title = root.TryGetProperty("title", out var titleValue) ? titleValue.GetString() ?? string.Empty : string.Empty;
        var kind = root.TryGetProperty("kind", out var kindValue) ? kindValue.GetString() ?? "normal" : "normal";
        var position = NormalizeToastPosition(root.TryGetProperty("position", out var positionValue) ? positionValue.GetString() : null);
        var duration = root.TryGetProperty("durationSeconds", out var durationValue) && durationValue.TryGetInt32(out var seconds) ? seconds : 3;
        var background = root.TryGetProperty("background", out var backgroundValue) ? backgroundValue.GetString() ?? string.Empty : string.Empty;
        if (MainView.Current is null) throw new InvalidOperationException("XPScript Android UIForm host is not initialized.");

        var warning = kind.Equals("warning", StringComparison.OrdinalIgnoreCase);
        var close = new Avalonia.Controls.Button
        {
            Content = "×",
            Width = 36,
            Height = 36,
            Padding = new Thickness(0),
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            FontSize = 24,
            VerticalAlignment = VerticalAlignment.Top,
            HorizontalAlignment = HorizontalAlignment.Right
        };
        AutomationProperties.SetName(close, "Close notification");
        var header = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        header.Children.Add(new TextBlock
        {
            Text = string.IsNullOrWhiteSpace(title) ? warning ? "Warning" : "Message" : title,
            FontWeight = FontWeight.Bold,
            Foreground = warning ? Brushes.Red : Brushes.Black,
            VerticalAlignment = VerticalAlignment.Center
        });
        Grid.SetColumn(close, 1);
        header.Children.Add(close);
        var body = new TextBlock
        {
            Text = message,
            TextWrapping = TextWrapping.Wrap,
            Foreground = warning ? Brushes.Red : Brushes.Black
        };
        var content = new StackPanel { Spacing = 6, Children = { header, body } };
        var toast = new Border
        {
            Background = ParseToastBrush(background),
            BorderBrush = Brushes.LightGray,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(12),
            Child = content
        };
        close.Click += (_, _) => MainView.CloseToast(toast);
        MainView.Current.ShowToast(toast, position, duration);
    }

    private static string NormalizeToastPosition(string? value)
        => (value ?? string.Empty).Trim().ToLowerInvariant() switch
        {
            "top-left" or "topleft" => "top-left",
            "bottom-left" or "bottomleft" => "bottom-left",
            "bottom-right" or "bottomright" => "bottom-right",
            _ => "top-right"
        };

    private static IBrush? ParseToastBrush(string value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        try { return Brush.Parse(value); }
        catch (FormatException) { return null; }
    }

    public static string ShowDialog(string requestJson) => ShowDialog(requestJson, null);

    public static string ShowDialog(string requestJson, Func<string, string, string>? eventCallback)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(requestJson);
        if (MainView.Current is null)
            throw new InvalidOperationException("XPScript Android UIForm host is not initialized.");

        var completion = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);

        void Show()
        {
            var request = JsonDocument.Parse(requestJson).RootElement;
            var fields = request.TryGetProperty("fields", out var fieldArray) && fieldArray.ValueKind == JsonValueKind.Array
                ? fieldArray.EnumerateArray().Where(x => !x.GetProperty("type").GetString()!.Equals("HiddenField", StringComparison.OrdinalIgnoreCase)).ToArray()
                : Array.Empty<JsonElement>();
            var grids = request.TryGetProperty("grids", out var gridArray) && gridArray.ValueKind == JsonValueKind.Array
                ? gridArray.EnumerateArray().ToDictionary(x => x.GetProperty("id").GetString() ?? string.Empty, StringComparer.OrdinalIgnoreCase)
                : new Dictionary<string, JsonElement>(StringComparer.OrdinalIgnoreCase);
            var gridEnabled = grids.ToDictionary(pair => pair.Key, pair => !pair.Value.TryGetProperty("enabled", out var enabledValue) || enabledValue.ValueKind != JsonValueKind.False, StringComparer.OrdinalIgnoreCase);
            var gridVisible = grids.ToDictionary(pair => pair.Key, pair => !pair.Value.TryGetProperty("visible", out var visibleValue) || visibleValue.ValueKind != JsonValueKind.False, StringComparer.OrdinalIgnoreCase);
            (bool Enabled, bool Visible) AncestorState(JsonElement component)
            {
                var enabled = true;
                var visible = true;
                var parentId = component.TryGetProperty("parentId", out var parent) ? parent.GetString() ?? string.Empty : string.Empty;
                var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                while (parentId.Length > 0 && seen.Add(parentId) && grids.TryGetValue(parentId, out var grid))
                {
                    enabled &= !grid.TryGetProperty("enabled", out var enabledValue) || enabledValue.ValueKind != JsonValueKind.False;
                    visible &= !grid.TryGetProperty("visible", out var visibleValue) || visibleValue.ValueKind != JsonValueKind.False;
                    parentId = grid.TryGetProperty("parentId", out var ancestor) ? ancestor.GetString() ?? string.Empty : string.Empty;
                }
                return (enabled, visible);
            }

            var editors = new Dictionary<string, Control>(StringComparer.OrdinalIgnoreCase);
            var actionButtons = new Dictionary<string, Avalonia.Controls.Button>(StringComparer.OrdinalIgnoreCase);
            var listViewRowUpdates = new Dictionary<string, Action<JsonElement>>(StringComparer.OrdinalIgnoreCase);
            var fieldParents = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var fieldEnabled = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            var fieldVisible = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            var buttonParents = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var buttonEnabled = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            var buttonVisible = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            bool AncestorsEnabled(string parentId)
            {
                var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                while (parentId.Length > 0 && seen.Add(parentId) && grids.TryGetValue(parentId, out var grid))
                {
                    if (!gridEnabled.GetValueOrDefault(parentId, true)) return false;
                    parentId = grid.TryGetProperty("parentId", out var ancestor) ? ancestor.GetString() ?? string.Empty : string.Empty;
                }
                return true;
            }
            bool AncestorsVisible(string parentId)
            {
                var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                while (parentId.Length > 0 && seen.Add(parentId) && grids.TryGetValue(parentId, out var grid))
                {
                    if (!gridVisible.GetValueOrDefault(parentId, true)) return false;
                    parentId = grid.TryGetProperty("parentId", out var ancestor) ? ancestor.GetString() ?? string.Empty : string.Empty;
                }
                return true;
            }
            void RefreshDescendantState()
            {
                foreach (var (name, editor) in editors)
                {
                    editor.IsEnabled = fieldEnabled.GetValueOrDefault(name, true) && AncestorsEnabled(fieldParents.GetValueOrDefault(name, string.Empty));
                    editor.IsVisible = fieldVisible.GetValueOrDefault(name, true) && AncestorsVisible(fieldParents.GetValueOrDefault(name, string.Empty));
                }
                foreach (var (name, button) in actionButtons)
                {
                    button.IsEnabled = buttonEnabled.GetValueOrDefault(name, true) && AncestorsEnabled(buttonParents.GetValueOrDefault(name, string.Empty));
                    button.IsVisible = buttonVisible.GetValueOrDefault(name, true) && AncestorsVisible(buttonParents.GetValueOrDefault(name, string.Empty));
                }
            }
            var eventBusy = false;
            void ApplyCallbackState(string? stateJson)
            {
                if (string.IsNullOrWhiteSpace(stateJson)) return;
                using var stateDocument = JsonDocument.Parse(stateJson);
                var state = stateDocument.RootElement;
                if (state.TryGetProperty("grids", out var changedGrids) && changedGrids.ValueKind == JsonValueKind.Array)
                {
                    foreach (var changed in changedGrids.EnumerateArray())
                    {
                        var id = changed.TryGetProperty("id", out var gridId) ? gridId.GetString() ?? string.Empty : string.Empty;
                        if (id.Length == 0) continue;
                        if (changed.TryGetProperty("enabled", out var enabled)) gridEnabled[id] = enabled.ValueKind != JsonValueKind.False;
                        if (changed.TryGetProperty("visible", out var visible)) gridVisible[id] = visible.ValueKind != JsonValueKind.False;
                    }
                }
                if (state.TryGetProperty("fields", out var changedFields) && changedFields.ValueKind == JsonValueKind.Array)
                {
                    foreach (var changed in changedFields.EnumerateArray())
                    {
                        var changedName = changed.TryGetProperty("name", out var fieldName) ? fieldName.GetString() ?? string.Empty : string.Empty;
                        if (!editors.TryGetValue(changedName, out var changedEditor)) continue;
                        if (changed.TryGetProperty("enabled", out var changedEnabled)) fieldEnabled[changedName] = changedEnabled.ValueKind != JsonValueKind.False;
                        if (changed.TryGetProperty("visible", out var changedVisible)) fieldVisible[changedName] = changedVisible.ValueKind != JsonValueKind.False;
                        changedEditor.IsEnabled = fieldEnabled.GetValueOrDefault(changedName, true) && AncestorsEnabled(fieldParents.GetValueOrDefault(changedName, string.Empty));
                        changedEditor.IsVisible = fieldVisible.GetValueOrDefault(changedName, true) && AncestorsVisible(fieldParents.GetValueOrDefault(changedName, string.Empty));
                        if (changed.TryGetProperty("options", out var changedOptions) && changedOptions.ValueKind == JsonValueKind.Array && changedEditor is ComboBox or ListBox)
                        {
                            var options = changedOptions.EnumerateArray().Select(option => option.ValueKind == JsonValueKind.Object
                                ? new ChoiceItem(option.TryGetProperty("text", out var text) ? text.GetString() ?? string.Empty : option.TryGetProperty("tag", out var tag) ? tag.GetString() ?? string.Empty : string.Empty,
                                    option.TryGetProperty("value", out var optionValue) ? optionValue.ToString() : string.Empty)
                                : new ChoiceItem(option.GetString() ?? string.Empty, option.GetString() ?? string.Empty)).ToArray();
                            var selectedValues = GetEditorValue(changedEditor) is string[] selectedMany ? selectedMany : [Convert.ToString(GetEditorValue(changedEditor), System.Globalization.CultureInfo.InvariantCulture) ?? string.Empty];
                            if (changedEditor is ComboBox combo)
                            {
                                combo.ItemsSource = options;
                                combo.SelectedItem = options.FirstOrDefault(option => selectedValues.Contains(option.Value, StringComparer.Ordinal));
                            }
                            else if (changedEditor is ListBox choices)
                            {
                                choices.ItemsSource = options;
                                choices.SelectedItems?.Clear();
                                foreach (var option in options.Where(option => selectedValues.Contains(option.Value, StringComparer.Ordinal)))
                                    if (choices.SelectionMode.HasFlag(SelectionMode.Multiple)) choices.SelectedItems?.Add(option); else choices.SelectedItem = option;
                            }
                        }
                        if (changed.TryGetProperty("selectedIndexes", out var selectedIndexes) && selectedIndexes.ValueKind == JsonValueKind.Array && changedEditor is StackPanel listPanel && listPanel.Children.OfType<ListBox>().FirstOrDefault() is { } listView)
                        {
                            listView.SelectedItems?.Clear();
                            foreach (var selectedIndex in selectedIndexes.EnumerateArray())
                                if (selectedIndex.TryGetInt32(out var index) && index >= 0 && listView.ItemsSource is IEnumerable<int> rows && index < rows.Count()) listView.SelectedItems?.Add(index);
                        }
                        if (changed.TryGetProperty("listViewRows", out var listRows) && listRows.ValueKind == JsonValueKind.Array && listViewRowUpdates.TryGetValue(changedName, out var updateRows))
                        {
                            updateRows(listRows);
                            if (changed.TryGetProperty("selectedIndexes", out var rowSelections) && rowSelections.ValueKind == JsonValueKind.Array && changedEditor is StackPanel rowsPanel && rowsPanel.Children.OfType<ListBox>().FirstOrDefault() is { } rowsList)
                            {
                                rowsList.SelectedItems?.Clear();
                                foreach (var selectedIndex in rowSelections.EnumerateArray())
                                    if (selectedIndex.TryGetInt32(out var index) && rowsList.ItemsSource is IEnumerable<int> rows && index >= 0 && index < rows.Count()) rowsList.SelectedItems?.Add(index);
                            }
                        }
                        else if (changed.TryGetProperty("values", out var values) && values.ValueKind == JsonValueKind.Array)
                        {
                            SetEditorValues(changedEditor, values);
                        }
                        else if (changed.TryGetProperty("value", out var changedValue) && changedValue.ValueKind != JsonValueKind.Null)
                        {
                            SetEditorValue(changedEditor, changedValue);
                        }
                    }
                }
                if (state.TryGetProperty("buttons", out var changedButtons) && changedButtons.ValueKind == JsonValueKind.Array)
                {
                    foreach (var changed in changedButtons.EnumerateArray())
                    {
                        var name = changed.TryGetProperty("name", out var buttonName) ? buttonName.GetString() ?? string.Empty : string.Empty;
                        if (!actionButtons.TryGetValue(name, out var button)) continue;
                        if (changed.TryGetProperty("label", out var label)) button.Content = label.GetString() ?? name;
                        if (changed.TryGetProperty("enabled", out var enabledState)) buttonEnabled[name] = enabledState.ValueKind != JsonValueKind.False;
                        if (changed.TryGetProperty("visible", out var visibleState)) buttonVisible[name] = visibleState.ValueKind != JsonValueKind.False;
                        button.IsEnabled = buttonEnabled.GetValueOrDefault(name, true) && AncestorsEnabled(buttonParents.GetValueOrDefault(name, string.Empty));
                        button.IsVisible = buttonVisible.GetValueOrDefault(name, true) && AncestorsVisible(buttonParents.GetValueOrDefault(name, string.Empty));
                    }
                }
                RefreshDescendantState();
            }
            void Trigger(string eventType, string componentName, Control? editor = null, Avalonia.Input.KeyEventArgs? key = null, string? eventValueOverride = null)
            {
                if (eventCallback is null || eventBusy) return;
                eventBusy = true;
                try
                {
                    var value = eventValueOverride ?? (key is null
                        ? editor is null ? string.Empty : SerializeEventValue(GetEditorValue(editor))
                        : JsonSerializer.Serialize(new { key = string.IsNullOrEmpty(key.KeySymbol) ? key.Key.ToString() : key.KeySymbol, code = key.PhysicalKey switch { >= Avalonia.Input.PhysicalKey.A and <= Avalonia.Input.PhysicalKey.Z => "Key" + key.PhysicalKey, >= Avalonia.Input.PhysicalKey.Digit0 and <= Avalonia.Input.PhysicalKey.Digit9 => key.PhysicalKey.ToString(), _ => key.PhysicalKey.ToString() }, altKey = key.KeyModifiers.HasFlag(Avalonia.Input.KeyModifiers.Alt), ctrlKey = key.KeyModifiers.HasFlag(Avalonia.Input.KeyModifiers.Control), shiftKey = key.KeyModifiers.HasFlag(Avalonia.Input.KeyModifiers.Shift), metaKey = key.KeyModifiers.HasFlag(Avalonia.Input.KeyModifiers.Meta) }));
                    ApplyCallbackState(eventCallback(eventType + ":" + componentName, value));
                }
                finally { eventBusy = false; }
            }
            static string SerializeEventValue(object? value)
                => value is Array ? JsonSerializer.Serialize(value) : Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture) ?? string.Empty;
            var panel = new StackPanel
            {
                Spacing = 12,
                Margin = new Thickness(16),
                MaxWidth = 720,
                HorizontalAlignment = HorizontalAlignment.Stretch
            };
            if (request.TryGetProperty("background", out var formBackground) && formBackground.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(formBackground.GetString()))
            {
                try { panel.Background = Brush.Parse(formBackground.GetString()!); }
                catch (FormatException) { }
            }

            if (request.TryGetProperty("title", out var title))
                panel.Children.Add(new TextBlock { Text = title.GetString() ?? "XPScript", FontSize = 24 });

            foreach (var field in fields)
            {
                var name = field.GetProperty("name").GetString() ?? string.Empty;
                var label = field.TryGetProperty("label", out var labelValue) ? labelValue.GetString() ?? name : name;
                var type = field.GetProperty("type").GetString() ?? "TextField";

                if (label.Length > 0)
                    panel.Children.Add(new TextBlock { Text = label });

                Action<JsonElement>? updateRows = null;
                Control editor = type switch
                {
                    "ListView" => CreateListView(field, out updateRows),
                    "Select" => CreateChoiceEditor(field, multiple: false, radio: false),
                    "ListBox" or "MultiListBox" or "MultiSelect" => CreateChoiceEditor(field, multiple: type is "MultiListBox" or "MultiSelect", radio: false),
                    "RadioGroup" => CreateChoiceEditor(field, multiple: false, radio: true),
                    "CheckBoxGroup" => CreateChoiceEditor(field, multiple: true, radio: false),
                    "CheckBox" => new Avalonia.Controls.CheckBox(),
                    "TextArea" => new TextBox { AcceptsReturn = true, MinHeight = 120 },
                    "Video" => new AndroidVideoControl { MinHeight = 180 },
                    "CameraPreview" => CreateCameraPreview(),
                    "Audio" => new AndroidAudioControl(),
                    "ColorField" => new AndroidColorFieldEditor(),
                    "Image" => CreateImage(field),
                    _ => new TextBox()
                };

                if (updateRows is not null) listViewRowUpdates[name] = updateRows;

                if (field.TryGetProperty("value", out var value) && value.ValueKind != JsonValueKind.Null)
                    SetEditorValue(editor, value);
                if (editor is AndroidVideoControl video && field.TryGetProperty("source", out var source) && source.ValueKind == JsonValueKind.String)
                    video.Source = source.GetString() ?? string.Empty;
                if (editor is AndroidAudioControl audio && field.TryGetProperty("source", out var audioSource) && audioSource.ValueKind == JsonValueKind.String)
                    audio.Source = audioSource.GetString() ?? string.Empty;

                var ancestorState = AncestorState(field);
                var ownEnabled = field.TryGetProperty("ownEnabled", out var ownEnabledValue) ? ownEnabledValue.ValueKind != JsonValueKind.False : !field.TryGetProperty("enabled", out var enabled) || enabled.ValueKind != JsonValueKind.False;
                var ownVisible = field.TryGetProperty("ownVisible", out var ownVisibleValue) ? ownVisibleValue.ValueKind != JsonValueKind.False : !field.TryGetProperty("visible", out var visibleField) || visibleField.ValueKind != JsonValueKind.False;
                editor.IsEnabled = ownEnabled && ancestorState.Enabled;
                editor.IsVisible = ownVisible && ancestorState.Visible;
                if (type is not "Video" and not "Audio" and not "CameraPreview" and not "Separator" and not "Spacer" and not "Image")
                {
                    editors[name] = editor;
                    fieldParents[name] = field.TryGetProperty("parentId", out var fieldParent) ? fieldParent.GetString() ?? string.Empty : string.Empty;
                    fieldEnabled[name] = ownEnabled;
                    fieldVisible[name] = ownVisible;
                }
                panel.Children.Add(editor);

                if (eventCallback is not null)
                {
                    bool Handler(string property) => field.TryGetProperty(property, out var handler) && handler.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(handler.GetString());
                    void SendAutocompleteTextChange(string value)
                    {
                        if (Handler("onSearchHandler")) Trigger("search", name, eventValueOverride: value);
                        if (Handler("onChange")) Trigger("change", name, eventValueOverride: value);
                    }
                    if (type == "ListView" && editor is StackPanel listViewPanel && listViewPanel.Children.OfType<ListBox>().FirstOrDefault() is { } listView)
                    {
                        void SendListEvent(string eventType, int clickedIndex = -1)
                        {
                            var indexes = listView.SelectedItems?.Cast<int>().ToArray() ?? Array.Empty<int>();
                            ApplyCallbackState(eventCallback(eventType + ":" + name, JsonSerializer.Serialize(new { clickedIndex, selectedIndexes = indexes })));
                        }
                        int TappedRowIndex(TappedEventArgs args)
                        {
                            var position = args.GetPosition(listView);
                            foreach (var item in listView.GetVisualDescendants().OfType<ListBoxItem>())
                                if (item.Bounds.Contains(position)) return listView.IndexFromContainer(item);
                            return -1;
                        }
                        if (Handler("onClick")) listView.AddHandler(InputElement.TappedEvent, (_, args) => SendListEvent("click", TappedRowIndex(args)));
                        if (Handler("onDoubleClick")) listView.AddHandler(InputElement.DoubleTappedEvent, (_, args) => SendListEvent("doubleclick", TappedRowIndex(args)));
                        if (Handler("onRightClick"))
                        {
                            InputElement.SetIsHoldingEnabled(listView, true);
                            listView.AddHandler(InputElement.HoldingEvent, (_, e) =>
                            {
                                if (e.HoldingState == HoldingState.Completed)
                                {
                                    var clickedIndex = -1;
                                    foreach (var item in listView.GetVisualDescendants().OfType<ListBoxItem>())
                                        if (item.Bounds.Contains(e.Position)) { clickedIndex = listView.IndexFromContainer(item); break; }
                                    SendListEvent("rightclick", clickedIndex);
                                }
                            });
                        }
                        if (Handler("onFocus")) listView.GotFocus += (_, _) => Trigger("focus", name, listView);
                        if (Handler("onBlur")) listView.LostFocus += (_, _) => Trigger("blur", name, listView);
                        if (Handler("onKeyDown")) listView.AddHandler(InputElement.KeyDownEvent, (_, args) => Trigger("keydown", name, listView, args));
                        if (Handler("onKeyUp")) listView.AddHandler(InputElement.KeyUpEvent, (_, args) => Trigger("keyup", name, listView, args));
                    }
                    if (type != "ListView" && Handler("onClick")) editor.AddHandler(Avalonia.Input.InputElement.PointerPressedEvent, (_, _) => Trigger("click", name, editor));
                    if (type != "ListView" && Handler("onDoubleClick")) editor.AddHandler(Avalonia.Input.InputElement.DoubleTappedEvent, (_, _) => Trigger("doubleclick", name, editor));
                    if (type != "ListView" && Handler("onRightClick"))
                    {
                        InputElement.SetIsHoldingEnabled(editor, true);
                        editor.AddHandler(InputElement.HoldingEvent, (_, e) => { if (e.HoldingState == HoldingState.Completed) Trigger("rightclick", name, editor); });
                    }
                    if (Handler("onFocus")) editor.GotFocus += (_, _) => Trigger("focus", name, editor);
                    if (Handler("onBlur")) editor.LostFocus += (_, _) => Trigger("blur", name, editor);
                    if (Handler("onKeyDown")) editor.AddHandler(Avalonia.Input.InputElement.KeyDownEvent, (_, e) => Trigger("keydown", name, editor, e));
                    if (Handler("onKeyUp")) editor.AddHandler(Avalonia.Input.InputElement.KeyUpEvent, (_, e) => Trigger("keyup", name, editor, e));
                    if (field.TryGetProperty("hasChangeHandler", out var hasChange) && hasChange.ValueKind == JsonValueKind.True)
                    {
                    if (editor is TextBox text) text.TextChanged += (_, _) =>
                    {
                        if (type is "LookupField" or "AutoCompleteField") SendAutocompleteTextChange(text.Text ?? string.Empty);
                        else Trigger("change", name, editor);
                    };
                        if (editor is Avalonia.Controls.CheckBox check) check.IsCheckedChanged += (_, _) => Trigger("change", name, editor);
                        if (editor is ToggleSwitch toggle) toggle.IsCheckedChanged += (_, _) => Trigger("change", name, toggle);
                        if (editor is ComboBox combo)
                        {
                            combo.SelectionChanged += (_, _) => Trigger("change", name, combo);
                            if (type is "LookupField" or "AutoCompleteField")
                                combo.PropertyChanged += (_, args) => { if (args.Property == ComboBox.TextProperty) SendAutocompleteTextChange(combo.Text ?? string.Empty); };
                        }
                        if (editor is ListBox choiceList && type != "ListView") choiceList.SelectionChanged += (_, _) => Trigger("change", name, choiceList);
                        if (editor is StackPanel choicePanel)
                        {
                            foreach (var choice in choicePanel.Children.OfType<Control>())
                            {
                                if (choice is Avalonia.Controls.RadioButton radio) radio.Click += (_, _) => Trigger("change", name, choicePanel);
                                else if (choice is Avalonia.Controls.CheckBox choiceCheck) choiceCheck.IsCheckedChanged += (_, _) => Trigger("change", name, choicePanel);
                            }
                        }
                    }
                    if (editor is ListBox choiceListBox && type != "ListView")
                    {
                        if (Handler("onClick")) choiceListBox.AddHandler(InputElement.TappedEvent, (_, _) => Trigger("click", name, choiceListBox));
                        if (Handler("onDoubleClick")) choiceListBox.AddHandler(InputElement.DoubleTappedEvent, (_, _) => Trigger("doubleclick", name, choiceListBox));
                        if (Handler("onRightClick"))
                        {
                            InputElement.SetIsHoldingEnabled(choiceListBox, true);
                            choiceListBox.AddHandler(InputElement.HoldingEvent, (_, e) => { if (e.HoldingState == HoldingState.Completed) Trigger("rightclick", name, choiceListBox); });
                        }
                    }
                    if (editor is StackPanel interactiveChoicePanel)
                    {
                        foreach (var item in interactiveChoicePanel.Children.OfType<Control>())
                        {
                            if (Handler("onClick")) item.AddHandler(InputElement.TappedEvent, (_, _) => Trigger("click", name, interactiveChoicePanel));
                            if (Handler("onDoubleClick")) item.AddHandler(InputElement.DoubleTappedEvent, (_, _) => Trigger("doubleclick", name, interactiveChoicePanel));
                            if (Handler("onRightClick"))
                            {
                                InputElement.SetIsHoldingEnabled(item, true);
                                item.AddHandler(InputElement.HoldingEvent, (_, e) => { if (e.HoldingState == HoldingState.Completed) Trigger("rightclick", name, interactiveChoicePanel); });
                            }
                        }
                    }
                }

                var validationError = field.TryGetProperty("validationError", out var validationValue) ? validationValue.GetString() ?? string.Empty : string.Empty;
                if (validationError.Length == 0 && field.TryGetProperty("schemaValidationError", out var schemaValidationValue))
                    validationError = schemaValidationValue.GetString() ?? string.Empty;
                if (validationError.Length > 0)
                    panel.Children.Add(new TextBlock { Text = validationError });
            }

            var actions = new WrapPanel
            {
                Orientation = Avalonia.Layout.Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right
            };

            if (request.TryGetProperty("buttons", out var buttonArray) && buttonArray.ValueKind == JsonValueKind.Array)
            {
                foreach (var buttonValue in buttonArray.EnumerateArray())
                {
                    if (buttonValue.TryGetProperty("visible", out var visible) && visible.ValueKind == JsonValueKind.False)
                        continue;
                    var buttonName = buttonValue.GetProperty("name").GetString() ?? string.Empty;
                    var buttonLabel = buttonValue.TryGetProperty("label", out var buttonLabelValue) ? buttonLabelValue.GetString() ?? buttonName : buttonName;
                    var buttonResult = buttonValue.TryGetProperty("result", out var resultValue) ? resultValue.GetString() ?? buttonName : buttonName;
                    var actionButton = new Avalonia.Controls.Button { Content = buttonLabel, MinWidth = 100 };
                    actionButtons[buttonName] = actionButton;
                    var ancestorState = AncestorState(buttonValue);
                    var ownButtonEnabled = buttonValue.TryGetProperty("ownEnabled", out var ownButtonEnabledValue) ? ownButtonEnabledValue.ValueKind != JsonValueKind.False : !buttonValue.TryGetProperty("enabled", out var enabledProperty) || enabledProperty.ValueKind != JsonValueKind.False;
                    var ownButtonVisible = buttonValue.TryGetProperty("ownVisible", out var ownButtonVisibleValue) ? ownButtonVisibleValue.ValueKind != JsonValueKind.False : !buttonValue.TryGetProperty("visible", out var visibleProperty) || visibleProperty.ValueKind != JsonValueKind.False;
                    buttonParents[buttonName] = buttonValue.TryGetProperty("parentId", out var buttonParent) ? buttonParent.GetString() ?? string.Empty : string.Empty;
                    buttonEnabled[buttonName] = ownButtonEnabled;
                    buttonVisible[buttonName] = ownButtonVisible;
                    actionButton.IsEnabled = ownButtonEnabled && ancestorState.Enabled;
                    actionButton.IsVisible = ownButtonVisible && ancestorState.Visible;
                    actionButton.Click += (_, _) =>
                    {
                        var submittedValues = JsonSerializer.Serialize(editors.ToDictionary(pair => pair.Key, pair => GetEditorValue(pair.Value), StringComparer.OrdinalIgnoreCase));
                        var result = JsonSerializer.Serialize(new { result = buttonResult, values = JsonSerializer.Deserialize<Dictionary<string, object?>>(submittedValues) });
                        var hasClickHandler = buttonValue.TryGetProperty("onClick", out var onClickValue) && !string.IsNullOrWhiteSpace(onClickValue.GetString());
                        if (eventCallback is not null)
                        {
                            try
                            {
                                var callbackResult = eventCallback((hasClickHandler ? "click:" : "button:") + buttonName, submittedValues);
                                ApplyCallbackState(callbackResult);
                                if (!string.IsNullOrWhiteSpace(callbackResult)) result = callbackResult;
                            }
                            catch
                            {
                            }
                        }
                        if (!hasClickHandler)
                        {
                            MainView.Current?.RestoreHome();
                            completion.TrySetResult(result);
                        }
                    };
                    if (buttonValue.TryGetProperty("onDoubleClick", out var buttonDoubleClick) && buttonDoubleClick.GetString()?.Length > 0) actionButton.AddHandler(InputElement.DoubleTappedEvent, (_, _) => Trigger("doubleclick", buttonName));
                    if (buttonValue.TryGetProperty("onRightClick", out var buttonRightClick) && buttonRightClick.GetString()?.Length > 0)
                    {
                        InputElement.SetIsHoldingEnabled(actionButton, true);
                        actionButton.AddHandler(InputElement.HoldingEvent, (_, e) => { if (e.HoldingState == HoldingState.Completed) Trigger("rightclick", buttonName); });
                    }
                    if (buttonValue.TryGetProperty("onFocus", out var buttonFocus) && buttonFocus.GetString()?.Length > 0) actionButton.GotFocus += (_, _) => Trigger("focus", buttonName);
                    if (buttonValue.TryGetProperty("onBlur", out var buttonBlur) && buttonBlur.GetString()?.Length > 0) actionButton.LostFocus += (_, _) => Trigger("blur", buttonName);
                    if (buttonValue.TryGetProperty("onKeyDown", out var buttonKeyDown) && buttonKeyDown.GetString()?.Length > 0) actionButton.AddHandler(InputElement.KeyDownEvent, (_, e) => Trigger("keydown", buttonName, key: e));
                    if (buttonValue.TryGetProperty("onKeyUp", out var buttonKeyUp) && buttonKeyUp.GetString()?.Length > 0) actionButton.AddHandler(InputElement.KeyUpEvent, (_, e) => Trigger("keyup", buttonName, key: e));
                    actions.Children.Add(actionButton);
                }
            }

            var cancel = new Avalonia.Controls.Button { Content = "Cancel", MinWidth = 100 };
            var ok = new Avalonia.Controls.Button { Content = "OK", MinWidth = 100 };
            if (request.TryGetProperty("defaultButtonCornerRadius", out var defaultButtonCornerRadiusValue) &&
                defaultButtonCornerRadiusValue.ValueKind == JsonValueKind.Number &&
                defaultButtonCornerRadiusValue.TryGetDouble(out var defaultButtonRadius))
            {
                cancel.CornerRadius = new CornerRadius(defaultButtonRadius);
                ok.CornerRadius = new CornerRadius(defaultButtonRadius);
            }
            actions.Children.Add(cancel);
            actions.Children.Add(ok);
            panel.Children.Add(actions);

            var form = new ScrollViewer { Content = panel };
            MainView.Current!.ShowForm(form);

            var initialFocus = request.TryGetProperty("initialFocus", out var initialFocusValue) ? initialFocusValue.GetString() ?? string.Empty : string.Empty;
            if (initialFocus.Length > 0 && editors.TryGetValue(initialFocus, out var initialEditor) && initialEditor.IsEnabled && initialEditor.Focusable)
                initialEditor.Focus();
            else
                editors.Values.FirstOrDefault(editor => editor.IsVisible && editor.IsEnabled && editor.Focusable && editor.IsTabStop)?.Focus();

            cancel.Click += (_, _) =>
            {
                MainView.Current?.RestoreHome();
                completion.TrySetResult(JsonSerializer.Serialize(new { result = "Cancel", values = new { } }));
            };

            ok.Click += (_, _) =>
            {
                var values = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
                foreach (var pair in editors)
                    values[pair.Key] = GetEditorValue(pair.Value);

                var submittedValues = JsonSerializer.Serialize(values);
                var result = JsonSerializer.Serialize(new { result = "OK", values });
                MainView.Current?.RestoreHome();

                if (eventCallback is not null)
                {
                    try
                    {
                        var callbackResult = eventCallback("button:OK", submittedValues);
                        if (!string.IsNullOrWhiteSpace(callbackResult))
                            result = callbackResult;
                    }
                    catch
                    {
                    }
                }

                completion.TrySetResult(result);
            };
        }

        if (Dispatcher.UIThread.CheckAccess())
        {
            // The entry point can run on Android's UI thread. Waiting on the
            // completion task there would prevent Avalonia from presenting the
            // form. Attach it synchronously and let the caller observe the
            // eventual button result through the normal callback/lifecycle path.
            Show();
            return JsonSerializer.Serialize(new { result = "Pending", values = new { } });
        }

        Dispatcher.UIThread.Post(Show);

        return completion.Task.GetAwaiter().GetResult();
    }

    private static Control CreateCameraPreview()
    {
        var activity = MainActivity.Current;
        if (activity is null || global::AndroidX.Core.Content.ContextCompat.CheckSelfPermission(activity, global::Android.Manifest.Permission.Camera) != global::Android.Content.PM.Permission.Granted)
        {
            activity?.RequestCameraPermission();
            return new TextBlock { Text = "Camera permission is required. Grant permission and reopen the form.", TextWrapping = TextWrapping.Wrap };
        }
        return new AndroidCameraPreviewControl { MinHeight = 180 };
    }

    private static Control CreateImage(JsonElement field)
    {
        var source = field.TryGetProperty("imageSource", out var sourceValue) ? sourceValue.GetString() ?? string.Empty : string.Empty;
        try
        {
            if (source.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
            {
                var comma = source.IndexOf(',');
                if (comma > 0 && source[..comma].Contains(";base64", StringComparison.OrdinalIgnoreCase))
                    return new Avalonia.Controls.Image { Source = new Bitmap(new MemoryStream(Convert.FromBase64String(source[(comma + 1)..]))), Stretch = Stretch.Uniform, MaxHeight = 320 };
            }
            if (Uri.TryCreate(source, UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps))
            {
                using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
                using var stream = new MemoryStream(client.GetByteArrayAsync(uri).GetAwaiter().GetResult());
                return new Avalonia.Controls.Image { Source = new Bitmap(stream), Stretch = Stretch.Uniform, MaxHeight = 320 };
            }
            var path = File.Exists(source) ? source : Path.Combine(AppContext.BaseDirectory, source.Replace('/', Path.DirectorySeparatorChar));
            if (File.Exists(path)) return new Avalonia.Controls.Image { Source = new Bitmap(path), Stretch = Stretch.Uniform, MaxHeight = 320 };
        }
        catch
        {
        }
        return new TextBlock { Text = "Image could not be loaded.", TextWrapping = TextWrapping.Wrap };
    }

    private static Control CreateListView(JsonElement field, out Action<JsonElement> updateRows)
    {
        var columns = field.TryGetProperty("listViewColumns", out var columnArray) && columnArray.ValueKind == JsonValueKind.Array
            ? columnArray.EnumerateArray().Select(value => value.GetString() ?? string.Empty).ToArray()
            : Array.Empty<string>();
        var rows = field.TryGetProperty("listViewRows", out var rowArray) && rowArray.ValueKind == JsonValueKind.Array
            ? rowArray.EnumerateArray().Select(value => value.Clone()).ToArray()
            : Array.Empty<JsonElement>();
        JsonElement[] currentRows = rows;
        var multiple = field.TryGetProperty("multiSelect", out var multiSelect) && multiSelect.ValueKind == JsonValueKind.True;
        var panel = new StackPanel { Spacing = 2 };
        var header = new Grid { ColumnSpacing = 8 };
        for (var index = 0; index < columns.Length; index++)
        {
            header.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
            var label = columns[index].Split('|', 2)[^1];
            header.Children.Add(new TextBlock { Text = label, FontWeight = FontWeight.Bold, Margin = new Thickness(6) });
            Grid.SetColumn(header.Children[^1], index);
        }
        panel.Children.Add(header);
        var list = new ListBox
        {
            ItemsSource = Enumerable.Range(0, rows.Length).ToArray(),
            SelectionMode = multiple ? SelectionMode.Multiple | SelectionMode.Toggle : SelectionMode.Single,
            MinHeight = 120
        };
        list.ItemTemplate = new Avalonia.Controls.Templates.FuncDataTemplate<int>((rowIndex, _) =>
        {
            var cells = new Grid { ColumnSpacing = 8 };
            for (var columnIndex = 0; columnIndex < columns.Length; columnIndex++)
            {
                cells.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
                var name = columns[columnIndex].Split('|', 2)[0];
                var text = rowIndex >= 0 && rowIndex < currentRows.Length && currentRows[rowIndex].ValueKind == JsonValueKind.Object && currentRows[rowIndex].TryGetProperty(name, out var value)
                    ? value.ValueKind == JsonValueKind.String ? value.GetString() ?? string.Empty : value.ToString()
                    : string.Empty;
                cells.Children.Add(new TextBlock { Text = text, Margin = new Thickness(6) });
                Grid.SetColumn(cells.Children[^1], columnIndex);
            }
            return cells;
        }, true);
        if (field.TryGetProperty("selectedIndexes", out var selectedIndexes) && selectedIndexes.ValueKind == JsonValueKind.Array)
        {
            var validIndexes = selectedIndexes.EnumerateArray()
                .Where(index => index.TryGetInt32(out var value) && value >= 0 && value < rows.Length)
                .Select(index => index.GetInt32())
                .Distinct()
                .ToArray();
            if (multiple)
            {
                foreach (var index in validIndexes) list.SelectedItems?.Add(index);
            }
            else if (validIndexes.Length > 0) list.SelectedIndex = validIndexes[0];
        }
        panel.Children.Add(list);
        updateRows = updatedRows =>
        {
            if (updatedRows.ValueKind != JsonValueKind.Array) return;
            currentRows = updatedRows.EnumerateArray().Select(value => value.Clone()).ToArray();
            var selected = list.SelectedItems?.Cast<int>().ToArray() ?? Array.Empty<int>();
            list.ItemsSource = Enumerable.Range(0, currentRows.Length).ToArray();
            list.SelectedItems?.Clear();
            foreach (var index in selected.Where(index => index >= 0 && index < currentRows.Length)) list.SelectedItems?.Add(index);
        };
        return panel;
    }

    private static Control CreateChoiceEditor(JsonElement field, bool multiple, bool radio)
    {
        var choices = field.TryGetProperty("options", out var options) && options.ValueKind == JsonValueKind.Array
            ? options.EnumerateArray().Select(option => new ChoiceItem(
                option.TryGetProperty("text", out var text) ? text.GetString() ?? string.Empty : option.TryGetProperty("tag", out var tag) ? tag.GetString() ?? string.Empty : string.Empty,
                option.TryGetProperty("value", out var value) ? value.ToString() : string.Empty)).ToArray()
            : Array.Empty<ChoiceItem>();
        var selected = field.TryGetProperty("value", out var initialValue) && initialValue.ValueKind == JsonValueKind.String
            ? new[] { initialValue.GetString() ?? string.Empty }
            : ReadValues(field);
        if (radio || typeIsCheckBoxGroup(field))
        {
            var panel = new StackPanel { Spacing = 4 };
            foreach (var choice in choices)
            {
                if (radio)
                {
                    var item = new Avalonia.Controls.RadioButton { Content = choice.Text, GroupName = field.GetProperty("name").GetString() ?? string.Empty, Tag = choice.Value, IsChecked = selected.Contains(choice.Value, StringComparer.Ordinal) };
                    panel.Children.Add(item);
                }
                else
                {
                    var item = new Avalonia.Controls.CheckBox { Content = choice.Text, Tag = choice.Value, IsChecked = selected.Contains(choice.Value, StringComparer.Ordinal) };
                    panel.Children.Add(item);
                }
            }
            return panel;
        }

        var list = new ListBox
        {
            ItemsSource = choices,
            SelectionMode = multiple ? SelectionMode.Multiple | SelectionMode.Toggle : SelectionMode.Single,
            MinHeight = field.GetProperty("type").GetString() == "ListBox" ? 120 : 36
        };
        list.ItemTemplate = new Avalonia.Controls.Templates.FuncDataTemplate<ChoiceItem>((item, _) => new TextBlock { Text = item?.Text ?? string.Empty, Margin = new Thickness(6) }, true);
        if (multiple)
        {
            foreach (var choice in choices.Where(choice => selected.Contains(choice.Value, StringComparer.Ordinal)))
                list.SelectedItems?.Add(choice);
        }
        else
            list.SelectedItem = choices.FirstOrDefault(choice => selected.Contains(choice.Value, StringComparer.Ordinal));
        return list;
    }

    private static bool typeIsCheckBoxGroup(JsonElement field) => field.TryGetProperty("type", out var type) && type.GetString() == "CheckBoxGroup";

    private static string[] ReadValues(JsonElement field)
    {
        if (!field.TryGetProperty("values", out var values) || values.ValueKind != JsonValueKind.Array) return Array.Empty<string>();
        return values.EnumerateArray().Select(value => value.ToString()).ToArray();
    }

    private sealed record ChoiceItem(string Text, string Value);

    private static void SetEditorValue(Control editor, JsonElement value)
    {
        var text = value.ValueKind == JsonValueKind.String ? value.GetString() ?? string.Empty : value.ToString();
        if (editor is TextBox textBox) textBox.Text = text;
        else if (editor is AndroidColorFieldEditor colorEditor) colorEditor.ValueEditor.Text = text;
        else if (editor is Avalonia.Controls.CheckBox checkBox) checkBox.IsChecked = value.ValueKind == JsonValueKind.True || text.Equals("true", StringComparison.OrdinalIgnoreCase);
    }

    private static void SetEditorValues(Control editor, JsonElement values)
    {
        var selected = values.EnumerateArray().Select(value => value.ToString()).ToArray();
        if (editor is ListBox listBox)
        {
            listBox.SelectedItems?.Clear();
            if (listBox.ItemsSource is IEnumerable<ChoiceItem> choices)
            {
                foreach (var choice in choices.Where(choice => selected.Contains(choice.Value, StringComparer.Ordinal)))
                    if (listBox.SelectionMode.HasFlag(SelectionMode.Multiple)) listBox.SelectedItems?.Add(choice); else listBox.SelectedItem = choice;
            }
            return;
        }
        if (editor is not StackPanel panel) return;
        foreach (var checkBox in panel.Children.OfType<Avalonia.Controls.CheckBox>())
            checkBox.IsChecked = selected.Contains(checkBox.Tag?.ToString() ?? string.Empty, StringComparer.Ordinal);
        foreach (var radio in panel.Children.OfType<Avalonia.Controls.RadioButton>())
            radio.IsChecked = selected.Contains(radio.Tag?.ToString() ?? string.Empty, StringComparer.Ordinal);
    }

    private static object? GetEditorValue(Control editor)
        => editor switch
        {
            TextBox textBox => textBox.Text ?? string.Empty,
            AndroidColorFieldEditor colorEditor => colorEditor.ValueEditor.Text ?? string.Empty,
            Avalonia.Controls.CheckBox checkBox => checkBox.IsChecked == true,
            ListBox listBox when listBox.ItemsSource is IEnumerable<ChoiceItem> => listBox.SelectionMode == SelectionMode.Single
                ? (listBox.SelectedItem as ChoiceItem)?.Value ?? string.Empty
                : listBox.SelectedItems?.Cast<ChoiceItem>().Select(item => item.Value).ToArray() ?? Array.Empty<string>(),
            StackPanel panel when panel.Children.OfType<Avalonia.Controls.RadioButton>().Any() => panel.Children.OfType<Avalonia.Controls.RadioButton>().FirstOrDefault(item => item.IsChecked == true)?.Tag?.ToString() ?? string.Empty,
            StackPanel panel when panel.Children.OfType<Avalonia.Controls.CheckBox>().Any() => panel.Children.OfType<Avalonia.Controls.CheckBox>().Where(item => item.IsChecked == true).Select(item => item.Tag?.ToString() ?? string.Empty).ToArray(),
            _ => null
        };

    private sealed class AndroidColorFieldEditor : StackPanel
    {
        public TextBox ValueEditor { get; } = new TextBox { PlaceholderText = "#RRGGBB", MinWidth = 180 };
        private readonly Border _preview = new() { Width = 36, Height = 36, BorderThickness = new Thickness(1), BorderBrush = Brushes.Gray };

        public AndroidColorFieldEditor()
        {
            Orientation = Avalonia.Layout.Orientation.Horizontal;
            Spacing = 8;
            ValueEditor.TextChanged += (_, _) =>
            {
                if (Color.TryParse(ValueEditor.Text, out var color))
                    _preview.Background = new SolidColorBrush(color);
            };
            _preview.Tapped += (_, _) => ShowColorMap();
            Children.Add(ValueEditor);
            Children.Add(_preview);
        }

        private void ShowColorMap()
        {
            var grid = new WrapPanel { Width = 18 * 24 + 12, Margin = new Thickness(6) };
            for (var y = 0; y < 8; y++)
            for (var x = 0; x < 18; x++)
            {
                var color = ColorMapColorAt(18, 8, x, y);
                var button = new Avalonia.Controls.Button { Width = 24, Height = 24, Padding = new Thickness(0), Background = new SolidColorBrush(Color.Parse(color)) };
                button.Click += (_, _) => ValueEditor.Text = color;
                grid.Children.Add(button);
            }
            new Flyout { Content = grid, Placement = PlacementMode.Bottom }.ShowAt(_preview);
        }

        private static string ColorMapColorAt(int width, int height, int x, int y)
        {
            var hue = width <= 1 ? 0d : (double)x / (width - 1) * 360d;
            var saturation = height <= 1 ? 1d : (double)y / (height - 1);
            var segment = hue / 60d;
            var intermediate = saturation * (1d - Math.Abs(segment % 2d - 1d));
            var (red, green, blue) = segment switch { < 1d => (saturation, intermediate, 0d), < 2d => (intermediate, saturation, 0d), < 3d => (0d, saturation, intermediate), < 4d => (0d, intermediate, saturation), < 5d => (intermediate, 0d, saturation), _ => (saturation, 0d, intermediate) };
            return $"#{(int)Math.Round(red * 255d):X2}{(int)Math.Round(green * 255d):X2}{(int)Math.Round(blue * 255d):X2}";
        }
    }
}
