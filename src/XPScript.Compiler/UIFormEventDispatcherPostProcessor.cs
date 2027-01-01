using System.Text.RegularExpressions;

namespace XPScript.Compiler;

internal sealed class UIFormEventDispatcherPostProcessor
{
    private const string InstalledSentinel = "internal string DispatchRegisteredEvent(string eventToken, string submittedValue)";

    public string Transform(string generated)
    {
        ArgumentNullException.ThrowIfNull(generated);
        if (generated.Contains(InstalledSentinel, StringComparison.Ordinal))
            return generated;

        var regex = new Regex(
            @"public\s+object\?\s+GetFieldValue\s*\(\s*object\?\s+name\s*\)",
            RegexOptions.CultureInvariant);
        if (!regex.IsMatch(generated))
            throw new CompilerException("Unable to install UIForm event dispatcher runtime.");

        var result = regex.Replace(generated,
            """
    [System.Diagnostics.CodeAnalysis.DynamicDependency(
        System.Diagnostics.CodeAnalysis.DynamicallyAccessedMemberTypes.PublicProperties |
        System.Diagnostics.CodeAnalysis.DynamicallyAccessedMemberTypes.PublicMethods,
        typeof(XPScriptUIFormEvent))]
    [System.Diagnostics.CodeAnalysis.DynamicDependency(
        System.Diagnostics.CodeAnalysis.DynamicallyAccessedMemberTypes.PublicProperties |
        System.Diagnostics.CodeAnalysis.DynamicallyAccessedMemberTypes.PublicMethods |
        System.Diagnostics.CodeAnalysis.DynamicallyAccessedMemberTypes.NonPublicMethods,
        typeof(XPScriptUIForm))]
    internal string DispatchRegisteredEvent(string eventToken, string submittedValue)
    {
        var separator = eventToken.IndexOf(':');
        if (separator <= 0 || separator == eventToken.Length - 1)
            throw new XPScriptRuntimeException(5, "UIForm event token is invalid.");

        var kind = eventToken[..separator];
        var controlName = eventToken[(separator + 1)..];
        string handlerName = string.Empty;
        var useEventCallback = false;
        object?[] callbackArguments = [];
        XPScriptUIFormEvent? callbackEvent = null;
        if (kind.Equals("file", StringComparison.OrdinalIgnoreCase))
        {
            var fileField = FindField(controlName);
            if (fileField.Type != "FileField")
                throw new XPScriptRuntimeException(5, $"UIForm field '{fileField.Name}' is not a UIFile component.");
            try
            {
                using var submittedFileDocument = System.Text.Json.JsonDocument.Parse(submittedValue);
                if (submittedFileDocument.RootElement.ValueKind is not (System.Text.Json.JsonValueKind.Array or System.Text.Json.JsonValueKind.Object))
                    throw new XPScriptRuntimeException(13, $"UIFile field '{fileField.Name}' submitted an unsupported file value type.");
                var parsedFileDocument = XPScriptNativeJson.Parse(submittedFileDocument.RootElement.GetRawText());
                var parsedFileValue = parsedFileDocument.Root.AsObject() as object ?? parsedFileDocument.Root.AsArray();
                SetFieldValue(fileField.Name, fileField.BuildValidatedFileValue(parsedFileValue));
            }
            catch (System.Text.Json.JsonException)
            {
                throw new XPScriptRuntimeException(13, $"UIFile field '{fileField.Name}' submitted invalid file JSON.");
            }
            return SerializeActionState();
        }
        if (kind.Equals("rightclick", StringComparison.OrdinalIgnoreCase))
        {
            var fieldForEvent = _fields.FirstOrDefault(candidate => candidate.Name.Equals(controlName, StringComparison.OrdinalIgnoreCase));
            var buttonForEvent = _buttons.FirstOrDefault(candidate => candidate.Name.Equals(controlName, StringComparison.OrdinalIgnoreCase));
            var componentForEvent = _components.FirstOrDefault(candidate => candidate.Id.Equals(controlName, StringComparison.OrdinalIgnoreCase));
            if (controlName.Equals("__xps_uiform", StringComparison.Ordinal) || fieldForEvent is not null || buttonForEvent is not null || componentForEvent is not null)
            {
                var eventId = fieldForEvent?.Id ?? buttonForEvent?.Id ?? componentForEvent?.Id ?? string.Empty;
                var eventValue = new XPScriptUIFormEvent(this, "onrightclick", eventId, submittedValue, Array.Empty<string>(),
                    fieldForEvent?.Type == "ListView" ? fieldForEvent.GetSelectedRows() : null);
                if (OnRightClickHandler.Length > 0)
                    XPScriptCallbackRuntime.InvokeEventHandler(OnRightClickHandler, "UIForm right-click event", eventValue, []);
                var handler = fieldForEvent?.OnRightClick ?? buttonForEvent?.OnRightClickHandler ??
                    (componentForEvent is XPScriptUIField componentField ? componentField.OnRightClick : componentForEvent is XPScriptUIButton componentButton ? componentButton.OnRightClickHandler : string.Empty);
                if (handler.Length > 0)
                {
                    XPScriptCallbackRuntime.InvokeEventHandler(handler, "UIForm component right-click event", eventValue, []);
                }
                callbackEvent = eventValue;
                useEventCallback = handler.Length > 0;
                return SerializeActionState();
            }
            throw new XPScriptRuntimeException(5, $"UIForm component '{controlName}' was not found for rightclick event.");
        }

        if (kind.Equals("submit", StringComparison.OrdinalIgnoreCase) && controlName.Equals("OK", StringComparison.OrdinalIgnoreCase))
        {
            try { ApplySubmittedStateJson(submittedValue); }
            catch (XPScriptRuntimeException) { return SerializeActionState(false); }
            return SerializeActionState(IsDataValid);
        }

        if (kind.Equals("validate", StringComparison.OrdinalIgnoreCase))
        {
            var field = FindField(controlName);
            if (IsMultiValueType(field.Type))
            {
                var submittedValues = ReadSubmittedValues(submittedValue);
                ApplySubmittedValues(field, submittedValues);
            }
            else
            {
                ApplySubmittedValue(field, submittedValue);
            }
            return SerializeActionState();
        }

        if (kind.Equals("tab", StringComparison.OrdinalIgnoreCase))
        {
            SetActiveTab(controlName);
            return SerializeActionState();
        }

        if (kind.Equals("search", StringComparison.OrdinalIgnoreCase))
        {
            var field = FindField(controlName);
            if (field.Type is not ("LookupField" or "AutoCompleteField") || field.AutoCompleteProviderHandler.Length == 0)
                throw new XPScriptRuntimeException(5, $"UIForm field '{field.Name}' has no registered search handler.");
            ApplySubmittedValue(field, submittedValue);
            var providerResult = XPScriptCallbackRuntime.Invoke(field.AutoCompleteProviderHandler, "UIForm autocomplete provider", submittedValue);
            ApplyAutoCompleteProviderOptions(field, providerResult);
            return SerializeActionState();
        }

        if (kind.Equals("change", StringComparison.OrdinalIgnoreCase))
        {
            var field = FindField(controlName);
            if (field.Type == "Carousel")
            {
                if (!int.TryParse(submittedValue, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var selectedIndex) ||
                    selectedIndex < 0 || selectedIndex >= field.CarouselSources.Count)
                    throw new XPScriptRuntimeException(5, $"UIForm carousel '{field.Name}' submitted an invalid slide index.");
                field.CarouselIndex = selectedIndex;
                handlerName = field.OnChangeHandler;
                if (handlerName.Length == 0)
                    throw new XPScriptRuntimeException(5, $"UIForm carousel '{field.Name}' has no registered change handler.");
                callbackEvent = new XPScriptUIFormEvent(this, "onchange", field.Id, selectedIndex, Array.Empty<string>());
                useEventCallback = true;
                callbackArguments = field.EventCallbackArguments;
            }
            else
            {
            if (field.Type == "FileField")
            {
                try
                {
                    using var submittedFileDocument = System.Text.Json.JsonDocument.Parse(submittedValue);
                    if (submittedFileDocument.RootElement.ValueKind is not (System.Text.Json.JsonValueKind.Object or System.Text.Json.JsonValueKind.Array))
                        throw new XPScriptRuntimeException(13, $"UIFile field '{field.Name}' submitted an unsupported file value type.");
                    var parsedFileDocument = XPScriptNativeJson.Parse(submittedFileDocument.RootElement.GetRawText());
                    var parsedFileValue = parsedFileDocument.Root.AsObject() as object ?? parsedFileDocument.Root.AsArray();
                    SetFieldValue(field.Name, GetField(field.Name).BuildValidatedFileValue(parsedFileValue));
                }
                catch (System.Text.Json.JsonException)
                {
                    throw new XPScriptRuntimeException(13, $"UIFile field '{field.Name}' submitted invalid file JSON.");
                }
            }
            else
            if (field.Type == "RadioGroup")
            {
                var submittedValues = ReadSubmittedValues(submittedValue);
                if (submittedValues.Length > 1)
                    throw new XPScriptRuntimeException(13, $"UIForm radio group '{field.Name}' submitted more than one selected value.");
                ApplySubmittedValue(field, submittedValues.FirstOrDefault() ?? string.Empty);
            }
            else if (IsMultiValueType(field.Type))
            {
                var submittedValues = ReadSubmittedValues(submittedValue);
                ApplySubmittedValues(field, submittedValues);
            }
            else
            {
                ApplySubmittedValue(field, submittedValue);
            }
            handlerName = field.OnChangeHandler.Length > 0 ? field.OnChangeHandler : field.RefreshHandler;
            if (handlerName.Length == 0)
                throw new XPScriptRuntimeException(5, $"UIForm field '{field.Name}' has no registered change handler.");

            if (field.RefreshTargetRegion.Length > 0)
                _requestedRefreshRegions.Add(field.RefreshTargetRegion);

            useEventCallback = field.OnChangeHandler.Length > 0 || field.UseEventCallback;
            callbackArguments = field.EventCallbackArguments;
            var values = field.Type == "RadioGroup" || IsMultiValueType(field.Type) ? ReadSelectedValues(field.Name) : Array.Empty<string>();
            callbackEvent = new XPScriptUIFormEvent(
                this,
                "onchange",
                field.Id,
                IsMultiValueType(field.Type) ? values.ToArray() : GetFieldValue(field.Name),
                values);
            }
        }
        else if (kind.Equals("tab", StringComparison.OrdinalIgnoreCase))
        {
            SetActiveTab(controlName);
            return SerializeActionState();
        }
        else if (kind.Equals("selection", StringComparison.OrdinalIgnoreCase) ||
                 kind.Equals("click", StringComparison.OrdinalIgnoreCase) ||
                 kind.Equals("doubleclick", StringComparison.OrdinalIgnoreCase) ||
                 kind.Equals("focus", StringComparison.OrdinalIgnoreCase) ||
                 kind.Equals("blur", StringComparison.OrdinalIgnoreCase) ||
                 kind.Equals("keydown", StringComparison.OrdinalIgnoreCase) ||
                 kind.Equals("keyup", StringComparison.OrdinalIgnoreCase))
        {
            var field = _fields.FirstOrDefault(candidate => candidate.Name.Equals(controlName, StringComparison.OrdinalIgnoreCase));
            var button = _buttons.FirstOrDefault(candidate => candidate.Name.Equals(controlName, StringComparison.OrdinalIgnoreCase));
            if (field is null && button is null)
                throw new XPScriptRuntimeException(5, $"UIForm component '{controlName}' was not found for {kind} event.");
            var normalizedKind = kind.ToLowerInvariant();
            var listSelectionIndexes = Array.Empty<int>();
            var clickedIndex = -1;
            if (field is not null && field.Type == "ListView" && submittedValue.Length > 0)
            {
                try
                {
                    using var selection = System.Text.Json.JsonDocument.Parse(submittedValue);
                    if (selection.RootElement.TryGetProperty("clickedIndex", out var clicked) && clicked.ValueKind == System.Text.Json.JsonValueKind.Number && clicked.TryGetInt32(out var indexValue))
                        clickedIndex = indexValue;
                    if (selection.RootElement.TryGetProperty("selectedIndexes", out var indexes) && indexes.ValueKind == System.Text.Json.JsonValueKind.Array)
                        listSelectionIndexes = indexes.EnumerateArray().Where(index => index.TryGetInt32(out _)).Select(index => index.GetInt32()).ToArray();
                }
                catch (System.Text.Json.JsonException) { }
                field.SetListSelection(listSelectionIndexes);
                if (normalizedKind == "selection") return SerializeActionState();
            }
            handlerName = normalizedKind switch
            {
                "click" => field?.OnClick ?? button?.OnClick ?? string.Empty,
                "doubleclick" => field?.OnDoubleClick ?? button?.OnDoubleClickHandler ?? string.Empty,
                "focus" => field?.OnFocusHandler ?? button?.OnFocusHandler ?? string.Empty,
                "blur" => field?.OnBlurHandler ?? button?.OnBlurHandler ?? string.Empty,
                "keydown" => field?.OnKeyDownHandler ?? button?.OnKeyDownHandler ?? string.Empty,
                "keyup" => field?.OnKeyUpHandler ?? button?.OnKeyUpHandler ?? string.Empty,
                _ => string.Empty
            };
            if (handlerName.Length == 0)
                throw new XPScriptRuntimeException(5, $"UIForm component '{controlName}' has no registered {kind} handler.");
            object? eventValue = submittedValue;
            if (normalizedKind is "keydown" or "keyup" && submittedValue.StartsWith("{", StringComparison.Ordinal))
            {
                try
                {
                    using var key = System.Text.Json.JsonDocument.Parse(submittedValue);
                    eventValue = new XPScriptJsonObject(System.Text.Json.Nodes.JsonNode.Parse(submittedValue) as System.Text.Json.Nodes.JsonObject ?? new System.Text.Json.Nodes.JsonObject());
                }
                catch (System.Text.Json.JsonException) { eventValue = submittedValue; }
            }
            else if (normalizedKind is not ("click" or "doubleclick" or "rightclick" or "focus" or "blur" or "keydown" or "keyup"))
            {
                eventValue = field is null ? submittedValue : GetFieldValue(field.Name);
                if (field is not null && IsMultiValueType(field.Type))
                    eventValue = ReadSubmittedValues(submittedValue);
            }
            normalizedKind = normalizedKind switch
            {
                "click" => "onclick",
                "doubleclick" => "ondoubleclick",
                "focus" => "onfocus",
                "blur" => "onblur",
                "change" => "onchange",
                "keydown" => "onkeydown",
                "keyup" => "onkeyup",
                _ => normalizedKind
            };
            if (field?.Type == "ListView" && normalizedKind is ("onclick" or "ondoubleclick"))
            {
                eventValue = clickedIndex >= 0 && clickedIndex < field.ListRows.Count ? field.ListRows.Get(clickedIndex) : null;
            }
            callbackEvent = new XPScriptUIFormEvent(
                this,
                normalizedKind,
                field?.Id ?? button?.Id,
                eventValue,
                Array.Empty<string>(),
                field?.Type == "ListView" ? field.GetSelectedRows() : null);
            useEventCallback = true;
        }
        else if (kind.Equals("button", StringComparison.OrdinalIgnoreCase))
        {
            try
            {
                ApplySubmittedStateJson(submittedValue);
            }
            catch (XPScriptRuntimeException)
            {
                return SerializeActionState();
            }
            if (!IsDataValid)
                return SerializeActionState();
            var button = FindButton(controlName);
            handlerName = button.Handler;
            useEventCallback = button.UseEventCallback || button.OnClick.Length > 0;
            callbackArguments = button.EventCallbackArguments;
            callbackEvent = new XPScriptUIFormEvent(this, "onclick", button.Id, null, Array.Empty<string>());
        }
        else if (kind.Equals("click", StringComparison.OrdinalIgnoreCase) &&
                 _buttons.Any(candidate => candidate.Name.Equals(controlName, StringComparison.OrdinalIgnoreCase)))
        {
            var button = FindButton(controlName);
            try { ApplySubmittedStateJson(submittedValue); }
            catch (XPScriptRuntimeException) { return SerializeActionState(); }
            if (!IsDataValid) return SerializeActionState();
            handlerName = button.OnClick;
            useEventCallback = true;
            callbackEvent = new XPScriptUIFormEvent(this, "onclick", button.Id, null, Array.Empty<string>());
        }
        else if (kind.Equals("play", StringComparison.OrdinalIgnoreCase) ||
                 kind.Equals("pause", StringComparison.OrdinalIgnoreCase) ||
                 kind.Equals("ended", StringComparison.OrdinalIgnoreCase) ||
                 kind.Equals("error", StringComparison.OrdinalIgnoreCase))
        {
            var field = FindField(controlName);
            if (field.Type is not ("Audio" or "Video"))
                throw new XPScriptRuntimeException(5, $"UIForm field '{field.Name}' is not a media field.");
            if (submittedValue.Length > 0 && submittedValue[0] == '{')
            {
                try
                {
                    using var signal = System.Text.Json.JsonDocument.Parse(submittedValue);
                    var state = signal.RootElement;
                    if (state.TryGetProperty("position", out var position) && position.TryGetInt64(out var positionValue)) field.PlaybackPosition = positionValue;
                    if (state.TryGetProperty("duration", out var duration) && duration.TryGetInt64(out var durationValue)) field.Duration = durationValue;
                    if (state.TryGetProperty("isPlaying", out var playing) && playing.ValueKind == System.Text.Json.JsonValueKind.True) field.Play();
                    else if (state.TryGetProperty("isPlaying", out playing) && playing.ValueKind == System.Text.Json.JsonValueKind.False) field.Pause();
                }
                catch (System.Text.Json.JsonException) { }
            }
            handlerName = kind.ToLowerInvariant() switch
            {
                "play" => field.OnPlay.Length > 0 ? field.OnPlay : field.OnPlayHandler,
                "pause" => field.OnPause.Length > 0 ? field.OnPause : field.OnPauseHandler,
                "ended" => field.OnEnded.Length > 0 ? field.OnEnded : field.OnEndedHandler,
                "error" => field.OnError.Length > 0 ? field.OnError : field.OnErrorHandler,
                _ => string.Empty
            };
            useEventCallback = true;
            if (handlerName.Length == 0)
                throw new XPScriptRuntimeException(5, $"UIForm media field '{field.Name}' has no registered {kind} handler.");
            callbackEvent = new XPScriptUIFormEvent(this, "on" + kind.ToLowerInvariant(), field.Id, submittedValue, Array.Empty<string>());
        }
        else
        {
            throw new XPScriptRuntimeException(5, "UIForm event type is unsupported.");
        }

        if (useEventCallback)
        {
            if (callbackEvent is null)
                throw new XPScriptRuntimeException(5, "UIForm callback event could not be created.");
            XPScriptCallbackRuntime.InvokeEventHandler(handlerName, "UIForm event", callbackEvent, callbackArguments);
        }
        else
        {
            InvokeRegisteredHandler(handlerName);
        }
        return SerializeActionState();
    }

    private static string[] ReadSubmittedValues(string submittedValue)
    {
        if (submittedValue.Length == 0) return Array.Empty<string>();
        if (submittedValue.StartsWith("[", StringComparison.Ordinal))
        {
            try
            {
                using var selected = System.Text.Json.JsonDocument.Parse(submittedValue);
                if (selected.RootElement.ValueKind == System.Text.Json.JsonValueKind.Array)
                    return selected.RootElement.EnumerateArray().Select(item => item.ToString()).ToArray();
            }
            catch (System.Text.Json.JsonException) { }
        }
        return submittedValue.Split('\u001f', StringSplitOptions.RemoveEmptyEntries);
    }

    private void ApplySubmittedStateJson(string submittedJson)
    {
        if (string.IsNullOrWhiteSpace(submittedJson)) return;
        using var document = System.Text.Json.JsonDocument.Parse(submittedJson);
        if (document.RootElement.ValueKind != System.Text.Json.JsonValueKind.Object)
            throw new XPScriptRuntimeException(5, "UIForm submitted event state must be a JSON object.");

        foreach (var property in document.RootElement.EnumerateObject())
        {
            var field = _fields.FirstOrDefault(candidate => candidate.Name.Equals(property.Name, StringComparison.OrdinalIgnoreCase));
            if (field is null || field.Type is "Separator" or "Spacer") continue;
            if (field.Type == "FileField")
            {
                if (property.Value.ValueKind == System.Text.Json.JsonValueKind.Null)
                {
                    ApplySubmittedValue(field, string.Empty);
                    continue;
                }
                if (property.Value.ValueKind is not (System.Text.Json.JsonValueKind.Object or System.Text.Json.JsonValueKind.Array))
                    throw new XPScriptRuntimeException(13, $"UIFile field '{field.Name}' submitted an unsupported file value type.");
                var fileDocument = XPScriptNativeJson.Parse(property.Value.GetRawText());
                var fileValue = fileDocument.Root.AsObject() as object ?? fileDocument.Root.AsArray();
                SetFieldValue(field.Name, GetField(field.Name).BuildValidatedFileValue(fileValue));
                continue;
            }
            if (IsMultiValueType(field.Type))
            {
                if (property.Value.ValueKind == System.Text.Json.JsonValueKind.Null)
                {
                    ApplySubmittedValues(field, Array.Empty<string>());
                    continue;
                }
                if (property.Value.ValueKind != System.Text.Json.JsonValueKind.Array)
                    throw new XPScriptRuntimeException(13, $"UIForm field '{field.Name}' submitted an unsupported multi-value event type.");
                var submittedValues = property.Value.EnumerateArray()
                    .Select(item => item.ValueKind == System.Text.Json.JsonValueKind.String
                        ? item.GetString() ?? string.Empty
                        : throw new XPScriptRuntimeException(13, $"UIForm field '{field.Name}' submitted a non-string list value."))
                    .ToArray();
                ApplySubmittedValues(field, submittedValues);
                continue;
            }
            if (field.Type == "ListView")
            {
                if (property.Value.ValueKind != System.Text.Json.JsonValueKind.Array)
                    throw new XPScriptRuntimeException(13, $"UIListView field '{field.Name}' submitted an unsupported row selection type.");
                var selectedRows = property.Value.EnumerateArray().ToArray();
                var selectedIndexes = new List<int>();
                bool RowEquals(int index, System.Text.Json.JsonElement selectedRow)
                {
                    if (field.ListRows.Get(index) is not XPScriptJsonObject source || selectedRow.ValueKind != System.Text.Json.JsonValueKind.Object) return false;
                    using var sourceDocument = System.Text.Json.JsonDocument.Parse(source.Stringify());
                    if (sourceDocument.RootElement.EnumerateObject().Count() != selectedRow.EnumerateObject().Count()) return false;
                    foreach (var property in selectedRow.EnumerateObject())
                    {
                        if (!sourceDocument.RootElement.TryGetProperty(property.Name, out var sourceValue) || sourceValue.ValueKind != property.Value.ValueKind) return false;
                        if (sourceValue.ValueKind == System.Text.Json.JsonValueKind.String && sourceValue.GetString() != property.Value.GetString()) return false;
                        if (sourceValue.ValueKind == System.Text.Json.JsonValueKind.Number && sourceValue.GetRawText() != property.Value.GetRawText()) return false;
                        if (sourceValue.ValueKind is System.Text.Json.JsonValueKind.True or System.Text.Json.JsonValueKind.False && sourceValue.GetBoolean() != property.Value.GetBoolean()) return false;
                        if (sourceValue.ValueKind is System.Text.Json.JsonValueKind.Object or System.Text.Json.JsonValueKind.Array && sourceValue.GetRawText() != property.Value.GetRawText()) return false;
                    }
                    return true;
                }
                foreach (var row in selectedRows)
                {
                    var match = Enumerable.Range(0, field.ListRows.Count).FirstOrDefault(index => RowEquals(index, row), -1);
                    if (match >= 0 && !selectedIndexes.Contains(match)) selectedIndexes.Add(match);
                }
                if (selectedIndexes.Count != selectedRows.Length)
                    throw new XPScriptRuntimeException(13, $"UIListView field '{field.Name}' submitted a row that is not in its data source.");
                field.SetListSelection(selectedIndexes);
                continue;
            }

            var submitted = property.Value.ValueKind switch
            {
                System.Text.Json.JsonValueKind.String => property.Value.GetString() ?? string.Empty,
                System.Text.Json.JsonValueKind.Number => property.Value.GetRawText(),
                System.Text.Json.JsonValueKind.True => "true",
                System.Text.Json.JsonValueKind.False => "false",
                System.Text.Json.JsonValueKind.Null => string.Empty,
                _ => throw new XPScriptRuntimeException(13, $"UIForm field '{field.Name}' submitted an unsupported event value type.")
            };
            try
            {
                field.ValidationError = string.Empty;
                ApplySubmittedValue(field, submitted);
            }
            catch (XPScriptRuntimeException exception)
            {
                field.ValidationError = exception.Message;
                throw;
            }
        }
    }

    private void InvokeRegisteredHandler(string handlerName)
    {
        var methods = typeof(Script)
            .GetMethods(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)
            .Where(method => method.Name.Equals(handlerName, StringComparison.OrdinalIgnoreCase))
            .ToArray();

        if (methods.Any(method => method.GetParameters().Length == 0))
        {
            XPScriptCallbackRuntime.Invoke(handlerName, "UIForm event");
            return;
        }

        if (methods.Any(method => method.GetParameters().Length == 1))
        {
            XPScriptCallbackRuntime.Invoke(handlerName, "UIForm event", this);
            return;
        }

        throw new XPScriptRuntimeException(5, $"UIForm handler '{handlerName}' must accept zero parameters or the current UIForm as one parameter.");
    }

    private static void ApplyAutoCompleteProviderOptions(XPScriptUIField field, object? providerResult)
    {
        field.ClearOptions();
        if (providerResult is string || providerResult is not System.Collections.IEnumerable values) return;
        field.SetOptions(values);
    }

    private static bool IsEnabledByAncestors(XPScriptUIComponent component)
    {
        for (var ancestor = component.Parent; ancestor is not null; ancestor = ancestor.Parent)
            if (!ancestor.Enabled) return false;
        return true;
    }

    private static bool IsVisibleByAncestors(XPScriptUIComponent component)
    {
        for (var ancestor = component.Parent; ancestor is not null; ancestor = ancestor.Parent)
            if (!ancestor.Visible) return false;
        return true;
    }

    private string SerializeActionState(bool? accepted = null)
    {
        var result = System.Text.Json.JsonSerializer.Serialize(new
        {
            accepted,
            refreshAll = _refreshAllRequested,
            refreshRegions = _requestedRefreshRegions.ToArray(),
            activeTab = _activeTab,
            tabs = _tabs.Select(tab => new { name = tab.Name, label = tab.Label, background = tab.Background, fontColor = tab.FontColor, font = tab.Font, fontSize = tab.FontSize, bold = tab.Bold, selectedBackground = tab.SelectedBackground, selectedFontColor = tab.SelectedFontColor, selectedFont = tab.SelectedFont, selectedFontSize = tab.SelectedFontSize, selectedBold = tab.SelectedBold }).ToArray(),
            tabPlacement = TabPlacement,
            navigation = _navigationTarget.Length == 0 ? null : new
            {
                target = _navigationTarget
            },
            fields = _fields.Select(field => new
            {
                name = field.Name,
                label = field.Label,
                selectedIndexes = field.ListSelection,
                listViewRows = field.Type == "ListView" ? field.ListRows.Node : null,
                visible = field.Visible && IsVisibleByAncestors(field),
                enabled = field.Enabled && IsEnabledByAncestors(field),
                ownVisible = field.Visible,
                ownEnabled = field.Enabled,
                focusable = field.Focusable,
                isTabStop = field.IsTabStop,
                tabIndex = field.TabIndex,
                accessibilityHidden = field.AccessibilityHidden,
                accessKey = field.AccessKey,
                hotKey = field.HotKey,
                accessibleName = field.AccessibleName,
                accessibleDescription = field.AccessibleDescription,
                accessibleHelpText = field.AccessibleHelpText,
                accessibleLive = field.AccessibleLive,
                isDisplayOnly = field.Type == "Icon",
                readOnly = field.ReadOnly,
                required = field.Required,
                minLength = field.MinLength,
                maxLength = field.MaxLength,
                minimum = field.Minimum,
                maximum = field.Maximum,
                step = field.Type == "RangeField" ? (double?)field.Step : null,
                placeholder = field.Placeholder,
                tooltip = field.Tooltip,
                regexPattern = field.RegexPattern,
                dateMinimum = field.DateMinimum?.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
                dateMaximum = field.DateMaximum?.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
                timeMinimum = field.TimeMinimum?.ToString("HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture),
                timeMaximum = field.TimeMaximum?.ToString("HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture),
                dateTimeMinimum = field.DateTimeMinimum?.ToString("yyyy-MM-dd'T'HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture),
                dateTimeMaximum = field.DateTimeMaximum?.ToString("yyyy-MM-dd'T'HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture),
                monthMinimum = field.MonthMinimum?.ToString("yyyy-MM", System.Globalization.CultureInfo.InvariantCulture),
                monthMaximum = field.MonthMaximum?.ToString("yyyy-MM", System.Globalization.CultureInfo.InvariantCulture),
                value = field.Type == "FileField" ? GetFieldValue(field.Name) : field.Password || field.Type is "PasswordField" or "MultiListBox" or "MultiSelect" or "CheckBoxGroup" or "Separator" or "Spacer" ? null : GetFieldValueString(field.Name),
                values = IsMultiValueType(field.Type) ? ReadSelectedValues(field.Name) : Array.Empty<string>(),
                progressValue = field.Type == "ProgressBar" ? (double?)field.Value : null,
                carouselIndex = field.Type == "Carousel" ? field.CarouselIndex : (int?)null,
                progressIndeterminate = field.Type == "ProgressBar" ? (bool?)field.IsIndeterminate : null,
                activityRunning = field.Type == "ActivityIndicator" ? (bool?)field.IsRunning : null,
                options = field.ChoiceOptions.Select(option => new { tag = option.Text, value = option.Value }).ToArray(),
                regionId = field.RegionId,
                validationError = string.IsNullOrEmpty(field.ValidationError) ? GetValidationError(field.Name) : field.ValidationError
            }).ToArray(),
            grids = _grids.Values.Select(grid => new
            {
                id = grid.Id,
                enabled = grid.Enabled && IsEnabledByAncestors(grid),
                visible = grid.Visible && IsVisibleByAncestors(grid),
                ownEnabled = grid.Enabled,
                ownVisible = grid.Visible,
                width = grid.Width,
                height = grid.Height,
                font = grid.Font,
                fontSize = grid.FontSize,
                background = grid.Background,
                padding = grid.Padding
            }).ToArray(),
            mediaCommands = _mediaCommands.Select(command => new { name = command.Name, command = command.Command }).ToArray(),
            buttons = _buttons.Select(button => new
            {
                name = button.Name,
                label = button.Label,
                visible = button.Visible && IsVisibleByAncestors(button),
                enabled = button.Enabled && IsEnabledByAncestors(button),
                ownEnabled = button.Enabled,
                ownVisible = button.Visible,
                focusable = button.Focusable,
                isTabStop = button.IsTabStop,
                tabIndex = button.TabIndex,
                accessibilityHidden = button.AccessibilityHidden,
                accessibleName = button.AccessibleName,
                accessibleDescription = button.AccessibleDescription,
                accessibleHelpText = button.AccessibleHelpText,
                style = button.Style,
                result = button.Result.Length > 0 ? button.Result : button.Name,
                id = button.Id,
                onClick = button.OnClick,
                onDoubleClick = button.OnDoubleClickHandler,
                onRightClick = button.OnRightClickHandler,
                onFocus = button.OnFocusHandler,
                onBlur = button.OnBlurHandler,
                onKeyDown = button.OnKeyDownHandler,
                onKeyUp = button.OnKeyUpHandler
            }).ToArray()
        });

        _refreshAllRequested = false;
        _requestedRefreshRegions.Clear();
        _navigationTarget = string.Empty;
        _mediaCommands.Clear();
        return result;
    }

    public object? GetFieldValue(object? name)
""", 1);
        return !result.Contains("class Script", StringComparison.Ordinal) &&
            result.Contains("internal static class Program", StringComparison.Ordinal)
            ? result.Replace("typeof(Script)", "typeof(Program)", StringComparison.Ordinal)
            : result;
    }

}
