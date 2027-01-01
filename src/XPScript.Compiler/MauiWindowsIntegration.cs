namespace XPScript.Compiler;

internal static class MauiWindowsIntegration
{
    public static string TransformGeneratedSource(string generated)
    {
        ArgumentNullException.ThrowIfNull(generated);
        if (!generated.Contains("internal sealed partial class XPScriptUIForm", StringComparison.Ordinal))
            return generated;

        var source = generated;
        if (!source.Contains("internal static class XPScriptUIMauiAdapter", StringComparison.Ordinal))
            source += Environment.NewLine + AdapterSource;
        return source;
    }

    private const string AdapterSource = """
internal static class XPScriptUIMauiAdapter
{
    private const string HostTypeName = "XPScript.MauiWindows.XpsMauiFormHost, Generated";
    private static System.Type? HostType => System.Type.GetType(HostTypeName, throwOnError: false, ignoreCase: false);
    public static bool IsAvailable => HostType is not null;
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, bool> VisibleForms = new(StringComparer.Ordinal);
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, Action<string, string>> ButtonDispatchers = new(StringComparer.Ordinal);
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, Func<string, string, string>> EventDispatchers = new(StringComparer.Ordinal);

    public static void Show(XPScriptUIForm form, Action<XPScriptUIField, string> apply)
    {
        RegisterDispatcher(form);
        var type = HostType ?? throw new XPScriptRuntimeException(5, "The MAUI Windows UIForm host is unavailable.");
        var request = BuildRequest(form);
        var method = type.GetMethod("Show", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static, null, [typeof(string)], null)
            ?? throw new XPScriptRuntimeException(5, "The MAUI Windows UIForm host is incomplete.");
        try
        {
            method.Invoke(null, [System.Text.Json.JsonSerializer.Serialize(request)]);
            VisibleForms[form.InstanceId] = true;
        }
        catch
        {
            ButtonDispatchers.TryRemove(form.InstanceId, out _);
            EventDispatchers.TryRemove(form.InstanceId, out _);
            throw;
        }
    }

    public static void Close(string instanceId)
    {
        var method = HostType?.GetMethod("Close", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static, null, [typeof(string)], null);
        method?.Invoke(null, [instanceId]);
        VisibleForms[instanceId] = false;
        ButtonDispatchers.TryRemove(instanceId, out _);
        EventDispatchers.TryRemove(instanceId, out _);
    }

    public static string DispatchButton(string instanceId, string name, string submittedState)
    {
        if (EventDispatchers.TryGetValue(instanceId, out var dispatch)) return dispatch("button:" + name, submittedState);
        return "{}";
    }

    public static string DispatchSubmit(string instanceId, string eventToken, string submittedState)
    {
        return EventDispatchers.TryGetValue(instanceId, out var dispatch) ? dispatch(eventToken, submittedState) : "{}";
    }

    public static void SetActiveTab(string instanceId, string name)
    {
        if (EventDispatchers.TryGetValue(instanceId, out var dispatch)) _ = dispatch("tab:" + name, "{}");
    }

    public static string TryDispatchSubmit(string instanceId, string eventToken, string submittedState)
    {
        try { return DispatchSubmit(instanceId, eventToken, submittedState); }
        catch (Exception exception)
        {
            var actual = exception is System.Reflection.TargetInvocationException { InnerException: not null } invocation ? invocation.InnerException : exception;
            return System.Text.Json.JsonSerializer.Serialize(new { error = actual.Message });
        }
    }

    public static void DispatchComponentEvent(string instanceId, string kind, string name, string submittedValue)
    {
        if (!EventDispatchers.TryGetValue(instanceId, out var dispatch)) return;
        dispatch(kind + ":" + name, submittedValue);
    }

    public static string ShowDialog(XPScriptUIForm form, Action<XPScriptUIField, string> apply)
    {
        RegisterDispatcher(form);
        var type = HostType ?? throw new XPScriptRuntimeException(5, "The MAUI Windows UIForm host is unavailable.");
        var request = BuildRequest(form);
        var method = type.GetMethod("ShowDialog", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static,
            null, [typeof(string)], null) ?? throw new XPScriptRuntimeException(5, "The MAUI Windows UIForm host is incomplete.");
        try
        {
            var resultJson = System.Convert.ToString(method.Invoke(null, [System.Text.Json.JsonSerializer.Serialize(request)]), System.Globalization.CultureInfo.InvariantCulture) ?? "{}";
            using var result = System.Text.Json.JsonDocument.Parse(resultJson);
            if (result.RootElement.TryGetProperty("values", out var values) && values.ValueKind == System.Text.Json.JsonValueKind.Object)
            {
                var applyState = form.GetType().GetMethod("ApplySubmittedStateJson", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                    ?? throw new XPScriptRuntimeException(5, "MAUI UIForm submitted-state handler is unavailable.");
                applyState.Invoke(form, [values.GetRawText()]);
            }
            return result.RootElement.TryGetProperty("result", out var resultValue) ? resultValue.GetString() ?? "Cancel" : "Cancel";
        }
        catch (System.Reflection.TargetInvocationException ex) when (ex.InnerException is not null)
        {
            throw new XPScriptRuntimeException(5, "MAUI UIForm failed: " + ex.InnerException.Message);
        }
        finally
        {
            VisibleForms[form.InstanceId] = false;
            ButtonDispatchers.TryRemove(form.InstanceId, out _);
            EventDispatchers.TryRemove(form.InstanceId, out _);
        }
    }

    private static void RegisterDispatcher(XPScriptUIForm form)
    {
        string Dispatch(string token, string state)
        {
            var separator = token.IndexOf(':');
            var kind = separator <= 0 ? "button" : token[..separator];
            var name = separator <= 0 ? token : token[(separator + 1)..];
            return DispatchRegistered(form, kind, name, state);
        }
        Action<string, string> dispatch = (token, state) => _ = Dispatch(token, state);
        ButtonDispatchers[form.InstanceId] = dispatch;
        EventDispatchers[form.InstanceId] = Dispatch;
    }

    public static string DispatchButton(XPScriptUIForm form, string name, string submittedState)
    {
        var state = DispatchRegistered(form, "button", name, submittedState);
        var valid = form.GetType().GetProperty("IsDataValid", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic)?.GetValue(form) as bool? ?? true;
        return System.Text.Json.JsonSerializer.Serialize(new { accepted = valid, state });
    }

    private static string DispatchRegistered(XPScriptUIForm form, string kind, string name, string submittedState)
    {
        if (kind.Equals("submit", StringComparison.OrdinalIgnoreCase) && name.Equals("OK", StringComparison.OrdinalIgnoreCase))
        {
            var applyState = form.GetType().GetMethod("ApplySubmittedStateJson", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                ?? throw new XPScriptRuntimeException(5, "MAUI UIForm submit handler is unavailable.");
            try { applyState.Invoke(form, [submittedState]); }
            catch (System.Reflection.TargetInvocationException ex) when (ex.InnerException is XPScriptRuntimeException)
            {
                var invalidState = form.GetType().GetMethod("SerializeActionState", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)?.Invoke(form, [false]) as string ?? "{}";
                return System.Text.Json.JsonSerializer.Serialize(new { accepted = false, state = invalidState });
            }
            var state = form.GetType().GetMethod("SerializeActionState", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)?.Invoke(form, [IsDataValid(form)]) as string ?? "{}";
            return System.Text.Json.JsonSerializer.Serialize(new { accepted = IsDataValid(form), state });
        }
        if (kind is "click" or "doubleclick" or "rightclick" or "selection")
        {
            if (kind == "rightclick")
            {
                try
                {
                    using var document = System.Text.Json.JsonDocument.Parse(submittedState);
                    var componentId = document.RootElement.TryGetProperty("componentId", out var componentIdElement) ? componentIdElement.GetString() ?? string.Empty : name;
                    var callback = form.GetType().GetMethod("DispatchRegisteredEvent", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                        ?? throw new XPScriptRuntimeException(5, "MAUI UIForm event dispatcher is unavailable.");
                    return callback.Invoke(form, ["rightclick:" + componentId, submittedState]) as string ?? "{}";
                }
                catch (System.Text.Json.JsonException) { }
                catch (System.Reflection.TargetInvocationException ex) when (ex.InnerException is not null)
                { throw new XPScriptRuntimeException(5, "MAUI UIForm right-click callback failed: " + ex.InnerException.Message); }
                return "{}";
            }
            try
            {
                using var document = System.Text.Json.JsonDocument.Parse(submittedState);
                if (document.RootElement.TryGetProperty("selectedIndexes", out var indexes) && indexes.ValueKind == System.Text.Json.JsonValueKind.Array)
                {
                    var field = Flatten(form.Components).OfType<XPScriptUIField>().FirstOrDefault(candidate => candidate.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
                    if (field is not null)
                    {
                        var selectedIndexes = indexes.EnumerateArray().Where(index => index.TryGetInt32(out _)).Select(index => index.GetInt32()).ToArray();
                        field.SetListSelection(selectedIndexes);
                        if (kind == "selection") return "{}";
                    }
                }
            }
            catch (System.Text.Json.JsonException) { }
        }
        var method = form.GetType().GetMethod("DispatchRegisteredEvent", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic, null, [typeof(string), typeof(string)], null)
            ?? throw new XPScriptRuntimeException(5, "MAUI UIForm event dispatcher is unavailable.");
        try { return method.Invoke(form, [kind + ":" + name, submittedState]) as string ?? "{}"; }
        catch (System.Reflection.TargetInvocationException ex) when (ex.InnerException is not null)
        { throw new XPScriptRuntimeException(5, "MAUI UIForm button callback failed: " + ex.InnerException.Message); }
    }

    private static bool IsDataValid(XPScriptUIForm form)
        => form.GetType().GetProperty("IsDataValid", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic)?.GetValue(form) as bool? ?? true;

    public static bool TryIsVisible(string instanceId, bool fallback) => VisibleForms.TryGetValue(instanceId, out var visible) ? visible : fallback;
    public static string TryGetFocusedField(string instanceId, string fallback)
    {
        var method = HostType?.GetMethod("GetFocusedField", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static, null, [typeof(string)], null);
        try { return method?.Invoke(null, [instanceId]) as string ?? fallback; }
        catch { return fallback; }
    }
    public static void FocusField(string instanceId, string name) => InvokeHost("FocusField", instanceId, name);
    public static string FocusNext(string instanceId, string currentField, int direction) => InvokeHostResult("FocusNext", instanceId, currentField, direction) as string ?? string.Empty;
    public static string GetFocusedField(string instanceId) => InvokeHostResult("GetFocusedField", instanceId) as string ?? string.Empty;
    public static void Announce(string instanceId, string message, string priority) => InvokeHost("Announce", instanceId, message, priority);
    public static void Center(string instanceId) => InvokeHost("Center", instanceId);
    public static void BringToFront(string instanceId) => InvokeHost("BringToFront", instanceId);
    public static string WebViewCommand(string instanceId, string fieldName, string command, string? argument)
    {
        var method = HostType?.GetMethod("WebViewCommand", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static, null,
            [typeof(string), typeof(string), typeof(string), typeof(string)], null)
            ?? throw new XPScriptRuntimeException(5, "MAUI UIForm WebView support is unavailable.");
        try { return System.Convert.ToString(method.Invoke(null, [instanceId, fieldName, command, argument]), System.Globalization.CultureInfo.InvariantCulture) ?? string.Empty; }
        catch (System.Reflection.TargetInvocationException ex) when (ex.InnerException is not null)
        { throw new XPScriptRuntimeException(5, "MAUI UIForm WebView command failed: " + ex.InnerException.Message); }
    }
    public static string MediaCommand(string instanceId, string fieldName, string command, string? argument)
    {
        var method = HostType?.GetMethod("MediaCommand", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static, null,
            [typeof(string), typeof(string), typeof(string), typeof(string)], null)
            ?? throw new XPScriptRuntimeException(5, "MAUI UIForm media support is unavailable.");
        try { return System.Convert.ToString(method.Invoke(null, [instanceId, fieldName, command, argument]), System.Globalization.CultureInfo.InvariantCulture) ?? string.Empty; }
        catch (System.Reflection.TargetInvocationException ex) when (ex.InnerException is not null)
        { throw new XPScriptRuntimeException(5, "MAUI UIForm media command failed: " + ex.InnerException.Message); }
    }

    private static void InvokeHost(string methodName, params object[] arguments)
    {
        var parameterTypes = arguments.Select(argument => argument.GetType()).ToArray();
        var method = HostType?.GetMethod(methodName, System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static, null, parameterTypes, null);
        try { method?.Invoke(null, arguments); }
        catch (System.Reflection.TargetInvocationException ex) when (ex.InnerException is not null)
        { throw new XPScriptRuntimeException(5, "MAUI UIForm " + methodName + " failed: " + ex.InnerException.Message); }
    }

    private static object? InvokeHostResult(string methodName, params object[] arguments)
    {
        var parameterTypes = arguments.Select(argument => argument.GetType()).ToArray();
        var method = HostType?.GetMethod(methodName, System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static, null, parameterTypes, null);
        try { return method?.Invoke(null, arguments); }
        catch (System.Reflection.TargetInvocationException ex) when (ex.InnerException is not null)
        { throw new XPScriptRuntimeException(5, "MAUI UIForm " + methodName + " failed: " + ex.InnerException.Message); }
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

    private static IEnumerable<XPScriptUIComponent> Flatten(IEnumerable<XPScriptUIComponent> components)
    {
        var seen = new HashSet<XPScriptUIComponent>(ReferenceEqualityComparer.Instance);
        foreach (var component in FlattenCore(components, seen)) yield return component;
    }

    private static IEnumerable<XPScriptUIComponent> FlattenCore(IEnumerable<XPScriptUIComponent> components, HashSet<XPScriptUIComponent> seen)
    {
        foreach (var component in components)
        {
            if (!seen.Add(component)) continue;
            yield return component;
            foreach (var child in FlattenCore(component.Children, seen)) yield return child;
        }
    }

    private static FormRequest BuildRequest(XPScriptUIForm form)
    {
        var components = Flatten(form.Components).ToArray();
        foreach (var lookup in components.OfType<XPScriptUIField>())
            PreloadStaticLookup(lookup);
        var fields = components.Select((component, renderIndex) => (component, renderIndex)).Where(item => item.component is XPScriptUIField field && IsSupportedField(field)).Select(item =>
        {
            var field = (XPScriptUIField)item.component;
            var options = field.Type is "LookupField" or "AutoCompleteField"
                ? (field.RemoteSearch
                    ? Array.Empty<FormOption>()
                    : field.ChoiceOptions.Select(option => new FormOption(option.Text, option.Value)).ToArray())
                : field.ChoiceOptions.Select(option => new FormOption(option.Text, option.Value)).ToArray();
            return new FormField(
            item.renderIndex, field.Name, field.Id, field.Parent?.Id ?? string.Empty, field.Label, field.Type,
            GetInitialValue(form, field), GetSelectedValues(form, field), field.Visible && IsVisibleByAncestors(field), field.Visible, IsEnabledByAncestors(field) && field.Enabled, field.Enabled,
            options, field.Placeholder,
            field.Password, field.ReadOnly, field.Required,
            field.RegexPattern,
            field.MinLength, field.MaxLength,
            field.MultiSelect || field.Type is "MultiSelect" or "MultiListBox" or "CheckBoxGroup",
            field.Position.Row, field.Position.Column, field.Position.ColumnSpan, field.Position.RowSpan, field.SiblingIndex,
            field.Type == "ListView" ? field.ListColumns.Select(column => new FormOption(column.Label, column.Name)).ToArray() : [],
            field.Type == "ListView" ? Enumerable.Range(0, field.ListRows.Count).Select(index => field.ListRows.Get(index) is XPScriptJsonObject row ? row.Stringify() : "{}").ToArray() : [],
            field.Type == "ListView" ? field.ListSelection : [],
            field.Type == "ListView" && field.Sortable,
            field.Type == "ListView" && field.FilterEnabled,
            field.Type == "Icon" ? field.IconName : string.Empty,
            field.Type == "Icon" ? field.AccessibleName : string.Empty,
            field.Type == "Icon" && field.AccessibilityHidden,
            field.Type == "Image" ? XPScriptRuntime.CStr(field.ImageSource) : string.Empty,
            field.Type == "Image" ? field.ImageAltText : string.Empty,
            field.Type == "Image" ? field.ImageCertificateValidation : "Strict",
            field.Type == "Carousel" ? field.CarouselSources.ToArray() : [],
            field.Type == "Carousel" ? field.CarouselIndex : 0,
            field.Type == "Carousel" && field.CarouselLoop,
            field.Type == "Carousel" ? field.CarouselAutoAdvanceMilliseconds ?? 0 : 0,
            field.Type is "WebView" or "DocumentViewer" ? field.WebViewSource : string.Empty,
            field.Type is "WebView" or "DocumentViewer" ? field.WebViewHtml : string.Empty,
            field.Type == "WebView" ? field.WebViewUserAgent : string.Empty,
            field.Type == "WebView" ? field.WebViewBackground : string.Empty,
            field.Type is "Audio" or "Video" ? field.Source : string.Empty,
            field.Type is "Audio" or "Video" && field.AutoPlay,
            field.Type is "Audio" or "Video" && field.Loop,
            field.Type is "Audio" or "Video" && field.Muted,
            field.OnPlay.Length > 0 ? field.OnPlay : field.OnPlayHandler,
            field.OnPause.Length > 0 ? field.OnPause : field.OnPauseHandler,
            field.OnEnded.Length > 0 ? field.OnEnded : field.OnEndedHandler,
            field.OnError.Length > 0 ? field.OnError : field.OnErrorHandler,
            field.Type == "MonthField" ? field.MonthMinimum?.ToString("yyyy-MM", System.Globalization.CultureInfo.InvariantCulture) ?? string.Empty : string.Empty,
            field.Type == "MonthField" ? field.MonthMaximum?.ToString("yyyy-MM", System.Globalization.CultureInfo.InvariantCulture) ?? string.Empty : string.Empty,
            field.Type == "ProgressBar" ? field.Value : 0,
            field.Type == "ProgressBar" ? field.IsIndeterminate : false,
            field.Type == "ActivityIndicator" ? field.IsRunning : false,
            field.Type == "RangeField" ? field.Value : 0,
            field.Type is "Slider" or "RangeField" ? (double)field.Minimum.GetValueOrDefault(0) : 0,
            field.Type is "Slider" or "RangeField" ? (double)field.Maximum.GetValueOrDefault(100) : 100,
            field.Type is "Slider" or "RangeField" ? field.Step : 0.1,
            field.DateMinimum.HasValue ? field.DateMinimum.Value.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture) : string.Empty,
            field.DateMaximum.HasValue ? field.DateMaximum.Value.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture) : string.Empty,
            field.TimeMinimum?.ToString("HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture) ?? string.Empty,
            field.TimeMaximum?.ToString("HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture) ?? string.Empty,
            field.DateTimeMinimum.HasValue ? field.DateTimeMinimum.Value.ToString("yyyy-MM-dd'T'HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture) : string.Empty,
            field.DateTimeMaximum.HasValue ? field.DateTimeMaximum.Value.ToString("yyyy-MM-dd'T'HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture) : string.Empty,
            field.Type == "FileField" ? field.Accept : field.Type == "CameraPreview" ? ".png,.jpg,.jpeg,.webp" : string.Empty,
            field.Type == "FileField" ? field.MaxFileBytes : 0L,
            field.Type == "FileField" && field.Multiple,
            field.OnChangeHandler.Length > 0 || field.RefreshHandler.Length > 0,
            field.OnClick.Length > 0, field.OnDoubleClick.Length > 0, field.OnRightClick.Length > 0,
            field.OnFocusHandler.Length > 0, field.OnBlurHandler.Length > 0, field.OnKeyDownHandler.Length > 0, field.OnKeyUpHandler.Length > 0,
            field.Font, field.FontSize ?? 0, field.Width ?? 0, field.Height ?? 0, field.CornerRadius, field.Padding, field.ComponentBackground, field.Tooltip, field.AccessibleName, field.AccessibleLive,
            field.AccessibleDescription, field.AccessibleHelpText, field.AccessibilityHidden, field.Focusable, field.IsTabStop, field.TabIndex, field.AccessKey,
            field.AutoCompleteProviderHandler.Length > 0, field.RemoteSearchMinChars, field.DataSourceUrl, field.RemoteSearch,
            field.SearchParameter, field.ValueParameter, field.ValueMember, field.LabelMember, field.RemoteSearchMaxResults, field.TabName);
        }).ToArray();
        var buttons = components.Select((component, renderIndex) => (component, renderIndex)).Where(item => item.component is XPScriptUIButton).Select(item =>
        {
            var button = (XPScriptUIButton)item.component;
            return new FormButton(
            item.renderIndex, button.Name, button.Id, button.Parent?.Id ?? string.Empty, button.Label, button.Result,
            button.Visible && IsVisibleByAncestors(button), button.Visible, IsEnabledByAncestors(button) && button.Enabled, button.Enabled, button.Position.Row, button.Position.Column, button.Position.ColumnSpan, button.Position.RowSpan, button.SiblingIndex,
            button.OnClick.Length > 0, button.OnDoubleClickHandler.Length > 0, button.OnRightClickHandler.Length > 0, button.OnFocusHandler.Length > 0, button.OnBlurHandler.Length > 0, button.OnKeyDownHandler.Length > 0, button.OnKeyUpHandler.Length > 0,
            button.Font, button.FontSize ?? 0, button.Width ?? 0, button.Height ?? 0, button.CornerRadius, button.Focusable, button.IsTabStop, button.AccessibilityHidden, button.TabIndex, button.HotKey,
            button.AccessibleName, button.AccessibleDescription, button.AccessibleHelpText, button.AccessKey, button.TabName);
        }).ToArray();
        var grids = components.OfType<XPScriptUIGrid>().Where(grid => grid.Name.Length > 0).Select(grid => new FormGrid(
            grid.Name, grid.Id, grid.Parent?.Id ?? string.Empty, grid.Columns, IsEnabledByAncestors(grid), grid.Enabled, grid.Visible && IsVisibleByAncestors(grid), grid.Visible,
            grid.Position.Row, grid.Position.Column, grid.Position.ColumnSpan, grid.Position.RowSpan, grid.SiblingIndex, grid.Font, grid.FontSize ?? 0, grid.Width ?? 0, grid.Height ?? 0, grid.Background, grid.Padding, grid.TabName)).ToArray();
        var tabs = form.Tabs.Select(tab => new FormTab(tab.Name, tab.Label, tab.Background, tab.FontColor, tab.Font, tab.FontSize, tab.Bold,
            tab.SelectedBackground, tab.SelectedFontColor, tab.SelectedFont, tab.SelectedFontSize, tab.SelectedBold)).ToArray();
        return new FormRequest(form.InstanceId, form.Title, fields, buttons, grids, Math.Max(1, form.GridColumns), form.Width, form.Height, form.Resizable,
            form.Centered, form.Top, form.Left, form.Right, form.Bottom, form.ShowDefaultButtons, form.Background, tabs, form.ActiveTab, form.TabPlacement,
            form.ShowValidationErrors, form.ValidationSummary, form.FocusFirstError, form.AnnounceValidationErrors, form.InitialFocus, form.OnRightClickHandler);
    }

    private static void PreloadStaticLookup(XPScriptUIField field)
    {
        if (field.Type is not ("LookupField" or "AutoCompleteField") || field.RemoteSearch ||
            string.IsNullOrWhiteSpace(field.DataSourceUrl) || field.OptionsConfiguredExplicitly ||
            field.ChoiceOptions.Count > 0 && !field.OptionsLoadedFromSource)
            return;

        var selectedValue = XPScriptRuntime.CStr(field.SelectedValue);
        var options = XPScriptUIAdditionalFieldRuntime.LoadOptions(field.DataSourceUrl, field.ValueMember, field.LabelMember);
        field.ClearOptions();
        foreach (var option in options)
            field.AddOption(option.Label, option.Value);
        field.OptionsConfiguredExplicitly = false;
        field.OptionsLoadedFromSource = true;
        if (selectedValue.Length > 0 && options.Any(option => option.Value.Equals(selectedValue, StringComparison.Ordinal)))
            field.SelectedValue = selectedValue;
    }

    private sealed record FormRequest(string InstanceId, string Title, FormField[] Fields, FormButton[] Buttons, FormGrid[] Grids,
        int GridColumns, double Width, double Height, bool Resizable, bool Centered, int Top, int Left, int Right, int Bottom, bool ShowDefaultButtons, string Background,
        FormTab[] Tabs, string ActiveTab, string TabPlacement, bool ShowValidationErrors, bool ValidationSummary, bool FocusFirstError, bool AnnounceValidationErrors, string InitialFocus, string OnRightClickHandler);
    private sealed record FormTab(string Name, string Label, string Background, string FontColor, string Font, double FontSize, bool Bold,
        string SelectedBackground, string SelectedFontColor, string SelectedFont, double SelectedFontSize, bool SelectedBold);
    private sealed record FormOption(string Text, string Value);
    private sealed record FormGrid(string Name, string Id, string ParentId, int Columns, bool Enabled, bool OwnEnabled, bool Visible, bool OwnVisible, int Row, int Column, int ColumnSpan, int RowSpan, int SiblingIndex, string Font, double FontSize, double Width, double Height, string Background, double Padding, string TabName);
    private sealed record FormField(int RenderIndex, string Name, string Id, string ParentId, string Label, string Type, System.Text.Json.JsonElement Value, string[] Values, bool Visible, bool OwnVisible, bool Enabled, bool OwnEnabled, FormOption[] Options, string Placeholder, bool Password, bool ReadOnly, bool Required, string RegexPattern, long? MinLength, long? MaxLength, bool MultiSelect, int Row, int Column, int ColumnSpan, int RowSpan, int SiblingIndex, FormOption[] ListColumns, string[] ListRows, int[] SelectedIndexes, bool Sortable, bool FilterEnabled, string IconName, string IconAccessibleName, bool IconAccessibilityHidden, string ImageSource, string ImageAltText, string ImageCertificateValidation, string[] CarouselSources, int CarouselIndex, bool CarouselLoop, int CarouselAutoAdvance, string WebViewSource, string WebViewHtml, string WebViewUserAgent, string WebViewBackground, string MediaSource, bool MediaAutoPlay, bool MediaLoop, bool MediaMuted, string OnPlayHandler, string OnPauseHandler, string OnEndedHandler, string OnErrorHandler, string MonthMinimum, string MonthMaximum, double ProgressValue, bool ProgressIndeterminate, bool ActivityRunning, double RangeValue, double RangeMinimum, double RangeMaximum, double RangeStep, string DateMinimum, string DateMaximum, string TimeMinimum, string TimeMaximum, string DateTimeMinimum, string DateTimeMaximum, string Accept, long MaxFileBytes, bool Multiple, bool HasChangeHandler, bool HasClickHandler, bool HasDoubleClickHandler, bool HasRightClickHandler, bool HasFocusHandler, bool HasBlurHandler, bool HasKeyDownHandler, bool HasKeyUpHandler, string Font, double FontSize, double Width, double Height, double CornerRadius, double Padding, string Background, string Tooltip, string AccessibleName, string AccessibleLive, string AccessibleDescription, string AccessibleHelpText, bool AccessibilityHidden, bool Focusable, bool IsTabStop, int TabIndex, string AccessKey, bool HasSearchHandler, int SearchMinimumCharacters, string DataSourceUrl, bool RemoteSearch, string SearchParameter, string ValueParameter, string ValueMember, string LabelMember, int RemoteSearchMaxResults, string TabName);
    private sealed record FormButton(int RenderIndex, string Name, string Id, string ParentId, string Label, string Result, bool Visible, bool OwnVisible, bool Enabled, bool OwnEnabled, int Row, int Column, int ColumnSpan, int RowSpan, int SiblingIndex, bool HasClickHandler, bool HasDoubleClickHandler, bool HasRightClickHandler, bool HasFocusHandler, bool HasBlurHandler, bool HasKeyDownHandler, bool HasKeyUpHandler, string Font, double FontSize, double Width, double Height, double CornerRadius, bool Focusable, bool IsTabStop, bool AccessibilityHidden, int TabIndex, string HotKey, string AccessibleName, string AccessibleDescription, string AccessibleHelpText, string AccessKey, string TabName);
    private static bool IsSupportedField(XPScriptUIField field) => field.Type is "TextField" or "PasswordField" or "TextArea" or "EmailField" or "UrlField" or "TelField" or "RichTextField" or "CheckBox" or "Switch" or "NumberField" or "DecimalField" or "CurrencyField" or "DateField" or "TimeField" or "DateTimeField" or "MonthField" or "WeekField" or "ColorField" or "CameraPreview" or "FileField" or "Select" or "LookupField" or "AutoCompleteField" or "ListBox" or "MultiListBox" or "MultiSelect" or "RadioGroup" or "CheckBoxGroup" or "ListView" or "Image" or "Carousel" or "WebView" or "ProgressBar" or "ActivityIndicator" or "Slider" or "RangeField" or "Separator" or "Spacer" or "Card" or "Panel" or "ScrollView" or "Icon" or "Map" or "DocumentViewer";

    private static System.Text.Json.JsonElement GetInitialValue(XPScriptUIForm form, XPScriptUIField field)
    {
        if (field.Password) return System.Text.Json.JsonSerializer.SerializeToElement(string.Empty);
        var value = form.GetFieldValue(field.Name);
        if (value is XPScriptJsonArray array) return System.Text.Json.JsonDocument.Parse(array.Stringify()).RootElement.Clone();
        if (value is XPScriptJsonObject jsonObject) return System.Text.Json.JsonDocument.Parse(jsonObject.Stringify()).RootElement.Clone();
        if (value is bool boolean) return System.Text.Json.JsonSerializer.SerializeToElement(boolean);
        return System.Text.Json.JsonSerializer.SerializeToElement(form.GetFieldValueString(field.Name));
    }

    private static string[] GetSelectedValues(XPScriptUIForm form, XPScriptUIField field)
    {
        if (field.Type is not ("MultiListBox" or "MultiSelect" or "CheckBoxGroup")) return [];
        return form.GetFieldValues(field.Name) is XPScriptJsonArray values
            ? Enumerable.Range(0, values.Count).Select(index => XPScriptRuntime.CStr(values.Get(index))).ToArray()
            : [];
    }
}
""";
}
