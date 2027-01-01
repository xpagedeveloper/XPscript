namespace XPScript.Compiler;

internal static class UIExtensionDesktopRuntimeSource
{
    public const string Code = """
internal static class XPScriptUIDesktopAdapter
{
    private const string HostTypeName = "XPScript.UI.Desktop.DesktopFormHost, XPScript.UI.Desktop";
    private const string AndroidHostTypeName = "XPScript.UI.Android.AndroidFormHost, XPScript.UI.Android";
    private static bool IsBrowserHost => HostTypeName.Contains("XPScript.UI.Browser", StringComparison.Ordinal);
    private static string LifecycleHostTypeName => IsBrowserHost
        ? "XPScript.UI.Browser.BrowserFormLifecycleHost, XPScript.UI.Browser"
        : "XPScript.UI.Desktop.DesktopFormLifecycleHost, XPScript.UI.Desktop";
    private static Type? HostType => ResolveHostType();

    private static Type? ResolveHostType()
    {
        var names = global::System.OperatingSystem.IsAndroid()
            ? new[] { AndroidHostTypeName, HostTypeName }
            : new[] { HostTypeName };

        foreach (var name in names)
        {
            var direct = Type.GetType(name, throwOnError: false, ignoreCase: false);
            if (direct is not null) return direct;
        }

        foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
        {
            foreach (var name in names)
            {
                var typeName = name.Split(',', 2)[0].Trim();
                var candidate = assembly.GetType(typeName, throwOnError: false, ignoreCase: false);
                if (candidate is not null) return candidate;
            }
        }

        return null;
    }
    private static Type? LifecycleHostType => Type.GetType(LifecycleHostTypeName, throwOnError: false, ignoreCase: false);

    private static System.Reflection.MethodInfo? ResolveShowDialog(Type type) =>
        type.GetMethod("ShowDialog", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static, null, [typeof(string), typeof(Func<string, string, string>)], null)
        ?? type.GetMethod("ShowDialog", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static, null, [typeof(string)], null);

    private static System.Reflection.MethodInfo? ResolveShow(Type type) =>
        type.GetMethod("Show", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static, null, [typeof(string), typeof(Func<string, string, string>)], null)
        ?? type.GetMethod("Show", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static, null, [typeof(string)], null);

    public static bool IsAvailable => HostType is Type type && ResolveShowDialog(type) is not null;
    public static string WebViewCommand(string instanceId, string fieldName, string command, string? argument)
    {
        foreach (var type in new[] { HostType, LifecycleHostType }.Where(value => value is not null).Distinct())
        {
            var method = type!.GetMethod("WebViewCommand", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static, null, [typeof(string), typeof(string), typeof(string), typeof(string)], null);
            if (method is null) continue;
            try { var result = method.Invoke(null, [instanceId, fieldName, command, argument]); if (result is not null) return Convert.ToString(result, System.Globalization.CultureInfo.InvariantCulture) ?? string.Empty; }
            catch (System.Reflection.TargetInvocationException ex) when (ex.InnerException is not null) { throw new XPScriptRuntimeException(5, "UIForm WebView command failed: " + ex.InnerException.Message); }
        }
        throw new XPScriptRuntimeException(5, "UIForm WebView is not active.");
    }

    public static string ShowDialog(XPScriptUIForm form, IReadOnlyList<XPScriptUIField> fields, XPScriptJsonObject data, Action<XPScriptUIField, string> apply, Action<XPScriptUIField, IReadOnlyList<string>> applyMany)
        => ShowCore(form, fields, data, apply, applyMany, true);

    public static void Show(XPScriptUIForm form, IReadOnlyList<XPScriptUIField> fields, XPScriptJsonObject data, Action<XPScriptUIField, string> apply, Action<XPScriptUIField, IReadOnlyList<string>> applyMany)
        => _ = ShowCore(form, fields, data, apply, applyMany, false);

    public static void Close(string instanceId)
    {
        var type = LifecycleHostType;
        var method = type?.GetMethod("Close", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static, null, [typeof(string)], null);
        if (method is null) return;
        try { method.Invoke(null, [instanceId]); }
        catch (System.Reflection.TargetInvocationException ex) when (ex.InnerException is not null) { throw new XPScriptRuntimeException(5, "UIForm.Close failed: " + ex.InnerException.Message); }
    }

    public static void BringToFront(string instanceId) => InvokeLifecycle("BringToFront", instanceId);
    public static void Center(string instanceId) => InvokeLifecycle("Center", instanceId);

    public static void FocusField(string instanceId, string fieldName)
    {
        var type = Type.GetType("XPScript.UI.Desktop.DesktopAccessibilityHost, XPScript.UI.Desktop", throwOnError: false, ignoreCase: false);
        var method = type?.GetMethod("FocusField", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static, null, [typeof(string), typeof(string)], null);
        try { method?.Invoke(null, [instanceId, fieldName]); }
        catch (System.Reflection.TargetInvocationException ex) when (ex.InnerException is not null) { throw new XPScriptRuntimeException(5, "UIForm focus failed: " + ex.InnerException.Message); }
    }

    public static string TryGetFocusedField(string instanceId, string fallback)
    {
        var type = Type.GetType("XPScript.UI.Desktop.DesktopAccessibilityHost, XPScript.UI.Desktop", throwOnError: false, ignoreCase: false);
        var method = type?.GetMethod("GetFocusedField", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static, null, [typeof(string)], null);
        try { return method?.Invoke(null, [instanceId]) as string ?? fallback; }
        catch { return fallback; }
    }

    public static void Announce(string instanceId, string message, string priority)
    {
        var type = Type.GetType("XPScript.UI.Desktop.DesktopAccessibilityHost, XPScript.UI.Desktop", throwOnError: false, ignoreCase: false);
        var method = type?.GetMethod("Announce", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static, null, [typeof(string), typeof(string), typeof(string)], null);
        try { method?.Invoke(null, [instanceId, message, priority]); }
        catch (System.Reflection.TargetInvocationException ex) when (ex.InnerException is not null) { throw new XPScriptRuntimeException(5, "UIForm announcement failed: " + ex.InnerException.Message); }
    }

    private static void InvokeLifecycle(string methodName, string instanceId)
    {
        var method = LifecycleHostType?.GetMethod(methodName, System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static, null, [typeof(string)], null);
        if (method is null) return;
        try { method.Invoke(null, [instanceId]); }
        catch (System.Reflection.TargetInvocationException ex) when (ex.InnerException is not null) { throw new XPScriptRuntimeException(5, "UIForm " + methodName + " failed: " + ex.InnerException.Message); }
    }

    public static bool TryIsVisible(string instanceId, bool fallback)
    {
        var type = LifecycleHostType;
        var method = type?.GetMethod("IsVisible", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static, null, [typeof(string)], null);
        if (method is null) return fallback;
        try { return method.Invoke(null, [instanceId]) is true; }
        catch { return fallback; }
    }

    private static bool ReadHasValidationSchema(XPScriptUIForm form)
        => form.GetType().GetProperty("HasValidationSchema")?.GetValue(form) as bool? == true;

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

    private static string ReadValidationError(XPScriptUIForm form, string fieldName)
        => form.GetType().GetMethod("GetValidationError", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic)?.Invoke(form, [fieldName]) as string ?? string.Empty;

    private static string ShowCore(XPScriptUIForm form, IReadOnlyList<XPScriptUIField> fields, XPScriptJsonObject data, Action<XPScriptUIField, string> apply, Action<XPScriptUIField, IReadOnlyList<string>> applyMany, bool modal)
    {
        var type = modal && !IsBrowserHost ? HostType : LifecycleHostType;
        if (type is null) throw new XPScriptRuntimeException(5, "XPScript UI bridge is unavailable.");
        var method = modal ? ResolveShowDialog(type) : ResolveShow(type);
        if (method is null) throw new XPScriptRuntimeException(5, modal ? "XPScript modal UI bridge is incomplete." : "XPScript modeless UI bridge is incomplete.");
        RegisterEventDispatcher(type, form);
        var componentOrder = form.Components
            .Select((component, index) => (component, index))
            .ToDictionary(item => item.component, item => item.index, ReferenceEqualityComparer.Instance);

        var request = new
        {
            instanceId = form.InstanceId,
            modal,
            title = form.Title,
            width = form.Width > 0 ? form.Width : (int?)null,
            height = form.Height > 0 ? form.Height : (int?)null,
            top = form.Top,
            left = form.Left,
            right = form.Right,
            bottom = form.Bottom,
            center = form.Centered,
            resizable = form.Resizable,
            initialFocus = form.InitialFocus,
            theme = form.Theme,
            background = form.Background,
            showValidationErrors = form.ShowValidationErrors,
            validationSummary = form.ValidationSummary,
            focusFirstError = form.FocusFirstError,
            announceValidationErrors = form.AnnounceValidationErrors,
            announcement = form.AccessibilityAnnouncement,
            announcementPriority = form.AccessibilityAnnouncementPriority,
            showDefaultButtons = form.ShowDefaultButtons,
            defaultButtonCornerRadius = form.DefaultButtonCornerRadius,
            gridColumns = form.GridColumns,
            hasValidationSchema = ReadHasValidationSchema(form),
            bootText = form.BootText,
            bootImage = form.BootImage,
            onRightClick = form.OnRightClickHandler,
            fields = fields.Select(field => new
            {
                name = field.Name, id = field.Id, parentId = field.Parent?.Id ?? string.Empty, siblingIndex = field.SiblingIndex, componentOrder = componentOrder.GetValueOrDefault(field, int.MaxValue), label = field.Label, type = field.Type, required = field.Required, enabled = field.Enabled && IsEnabledByAncestors(field), ownEnabled = field.Enabled, ownVisible = field.Visible, layoutRow = field.LayoutRow, layoutColumn = field.LayoutColumn, columnSpan = field.ColumnSpan, rowSpan = field.RowSpan,
                placeholder = field.Placeholder, tooltip = field.Tooltip, imageSource = field.ImageSource, imageAltText = field.ImageAltText, imageCertificateValidation = field.ImageCertificateValidation,
                accept = field.Type == "FileField" ? field.Accept : string.Empty, maxFileBytes = field.Type == "FileField" ? field.MaxFileBytes : 0L, multiple = field.Type == "FileField" && field.Multiple,
                visible = field.Visible && IsVisibleByAncestors(field),
                accessibleName = field.AccessibleName,
                accessibleDescription = field.AccessibleDescription,
                accessibleHelpText = field.AccessibleHelpText,
                accessibleLive = field.AccessibleLive,
                accessibilityHidden = field.AccessibilityHidden,
                focusable = field.Focusable,
                isTabStop = field.IsTabStop,
                tabIndex = field.TabIndex,
                accessKey = field.AccessKey,
                hotKey = field.HotKey,
                password = field.Password,
                listViewColumns = field.Type == "ListView" ? field.ListColumns.Select(column => column.Name + "|" + column.Label).ToArray() : Array.Empty<string>(),
                listViewRows = field.Type == "ListView" ? field.ListRows.Node : null,
                selectedIndexes = field.ListSelection,
                multiSelect = field.Type == "ListView" && field.MultiSelect,
                onSearchHandler = field.OnSearchHandler,
                onChangeHandler = field.OnChangeHandler,
                hasChangeHandler = field.OnChangeHandler.Length > 0 || field.RefreshHandler.Length > 0,
                onChange = field.OnChangeHandler,
                changeCallback = field.OnChangeHandler.Length > 0 && field.Type is ("MultiListBox" or "MultiSelect" or "CheckBoxGroup"),
                values = field.Type is "MultiListBox" or "MultiSelect" or "CheckBoxGroup" ? ReadValues(data, field.Name) : Array.Empty<string>(),
                onClick = field.OnClick, onDoubleClick = field.OnDoubleClick, onRightClick = field.OnRightClick,
                isDisplayOnly = field.Type == "Icon",
                onFocus = field.OnFocusHandler, onBlur = field.OnBlurHandler, onKeyDown = field.OnKeyDownHandler, onKeyUp = field.OnKeyUpHandler,
                onPlay = field.OnPlay, onPause = field.OnPause, onEnded = field.OnEnded, onError = field.OnError,
                regexPattern = field.RegexPattern,
                dateMinimum = field.DateMinimum?.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
                dateMaximum = field.DateMaximum?.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
                timeMinimum = field.TimeMinimum?.ToString("HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture),
                timeMaximum = field.TimeMaximum?.ToString("HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture),
                dateTimeMinimum = field.DateTimeMinimum?.ToString("yyyy-MM-dd'T'HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture),
                dateTimeMaximum = field.DateTimeMaximum?.ToString("yyyy-MM-dd'T'HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture),
                monthMinimum = field.MonthMinimum?.ToString("yyyy-MM", System.Globalization.CultureInfo.InvariantCulture),
                monthMaximum = field.MonthMaximum?.ToString("yyyy-MM", System.Globalization.CultureInfo.InvariantCulture),
                schemaValidationError = ReadValidationError(form, field.Name),
                value = field.Type == "FileField" ? (data.Contains(field.Name) ? data.Get(field.Name) : null) : (field.Password || field.Type is "MultiListBox" or "MultiSelect" or "CheckBoxGroup") ? null : (data.Contains(field.Name) ? form.GetFieldValueString(field.Name) : null),
                minLength = field.MinLength, maxLength = field.MaxLength, minimum = field.Minimum, maximum = field.Maximum, step = field.Type == "RangeField" ? field.Step : (double?)null, options = field.ChoiceOptions.Select(option => new { tag = option.Text, value = option.Value }).ToArray(), dataSourceUrl = field.DataSourceUrl, valueMember = field.ValueMember, labelMember = field.LabelMember, cornerRadius = field.CornerRadius, width = field.Width, height = field.Height, font = field.Font, fontSize = field.FontSize, tabName = field.TabName, padding = field.Padding, background = field.Background,
                webViewSource = field.Type is "WebView" or "DocumentViewer" ? field.WebViewSource : "about:blank", webViewHtml = field.Type is "WebView" or "DocumentViewer" ? field.WebViewHtml : string.Empty, webViewUserAgent = field.WebViewUserAgent, webViewBackground = field.WebViewBackground, icon = field.IconName,
                source = field.Type is "Video" or "Audio" ? field.Source : null,
                carouselSources = field.Type == "Carousel" ? (IReadOnlyList<string>)field.CarouselSources : Array.Empty<string>(),
                carouselIndex = field.Type == "Carousel" ? field.CarouselIndex : 0,
                carouselLoop = field.Type == "Carousel" && field.CarouselLoop,
                carouselAutoAdvance = field.Type == "Carousel" ? field.CarouselAutoAdvanceMilliseconds : null,
                progressValue = field.Type == "ProgressBar" ? (double?)field.Value : null,
                progressIndeterminate = field.Type == "ProgressBar" ? (bool?)field.IsIndeterminate : null,
                activityRunning = field.Type == "ActivityIndicator" ? (bool?)field.IsRunning : null
            }).ToArray(),
            tabs = form.Tabs.Select(tab => new { name = tab.Name, label = tab.Label, background = tab.Background, fontColor = tab.FontColor, font = tab.Font, fontSize = tab.FontSize, bold = tab.Bold, selectedBackground = tab.SelectedBackground, selectedFontColor = tab.SelectedFontColor, selectedFont = tab.SelectedFont, selectedFontSize = tab.SelectedFontSize, selectedBold = tab.SelectedBold }).ToArray(),
            grids = form.Grids.Select(grid => new
            {
                name = grid.Name, columns = grid.Columns, tabName = grid.TabName,
                id = grid.Id, parentId = grid.Parent?.Id ?? string.Empty,
                enabled = grid.Enabled,
                visible = grid.Visible && IsVisibleByAncestors(grid),
                width = grid.Width, height = grid.Height, font = grid.Font, fontSize = grid.FontSize,
                siblingIndex = grid.SiblingIndex,
                layoutRow = grid.Position.Row, layoutColumn = grid.Position.Column,
                columnSpan = grid.Position.ColumnSpan, rowSpan = grid.Position.RowSpan
            }).ToArray(),
            activeTab = form.ActiveTab,
            tabPlacement = form.TabPlacement,
            buttons = form.Buttons.Select(button => new
            {
                name = button.Name, label = button.Label, result = button.Result.Length > 0 ? button.Result : button.Name, visible = button.Visible && IsVisibleByAncestors(button), enabled = button.Enabled && IsEnabledByAncestors(button), ownEnabled = button.Enabled, ownVisible = button.Visible, style = button.Style, icon = button.Icon, image = button.Image, cornerRadius = button.CornerRadius, width = button.Width, height = button.Height, font = button.Font, fontSize = button.FontSize,
                layoutRow = button.LayoutRow, layoutColumn = button.LayoutColumn, columnSpan = button.ColumnSpan, rowSpan = button.RowSpan,
                id = button.Id, parentId = button.Parent?.Id ?? string.Empty, siblingIndex = button.SiblingIndex, componentOrder = componentOrder.GetValueOrDefault(button, int.MaxValue),
                tabIndex = button.TabIndex, hotKey = button.HotKey,
                onClick = button.OnClick, onDoubleClick = button.OnDoubleClickHandler, onRightClick = button.OnRightClickHandler,
                onFocus = button.OnFocusHandler, onBlur = button.OnBlurHandler, onKeyDown = button.OnKeyDownHandler, onKeyUp = button.OnKeyUpHandler
            }).ToArray()
        };

        string resultJson;
        try
        {
            var args = method.GetParameters().Length == 2
                ? new object?[] { System.Text.Json.JsonSerializer.Serialize(request), new Func<string, string, string>(form.DispatchRegisteredEvent) }
                : new object?[] { System.Text.Json.JsonSerializer.Serialize(request) };
            resultJson = Convert.ToString(method.Invoke(null, args), System.Globalization.CultureInfo.InvariantCulture) ?? string.Empty;
        }
        catch (System.Reflection.TargetInvocationException ex) when (ex.InnerException is not null)
        {
            var failedComponent = form.Tabs.Count > 0
                ? "tabs=" + string.Join(",", form.Tabs.Select(tab => tab.Name))
                : "fields=" + string.Join(",", fields.Select(field => field.Name));
            var androidDebug = global::System.OperatingSystem.IsAndroid() && Type.GetType("XPScript.UI.Android.AndroidDebugMode, XPScript.UI.Android", throwOnError: false)?.GetProperty("Enabled", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic)?.GetValue(null) is true;
            var diagnostic = Environment.GetEnvironmentVariable("XPSCRIPT_RUNTIME_DEBUG") == "1" || Environment.GetEnvironmentVariable("XPSCRIPT_WEB_DEBUG") == "1" || androidDebug
                ? "\n" + ex.InnerException
                : string.Empty;
            throw new XPScriptRuntimeException(5, $"UIForm failed (title='{form.Title}', {failedComponent}): {ex.InnerException.Message}{diagnostic}");
        }

        if (!modal || string.IsNullOrWhiteSpace(resultJson)) return "Pending";
        using var document = System.Text.Json.JsonDocument.Parse(resultJson);
        var root = document.RootElement;
        var result = root.TryGetProperty("result", out var resultElement) ? resultElement.GetString() ?? "Cancel" : "Cancel";
        if (result.Equals("Pending", StringComparison.OrdinalIgnoreCase)) return "Pending";
        if (result.Equals("Navigate", StringComparison.OrdinalIgnoreCase))
        {
            if (!root.TryGetProperty("values", out var navigationValues) || navigationValues.ValueKind != System.Text.Json.JsonValueKind.Object)
                throw new XPScriptRuntimeException(5, "UIForm navigation result is missing its target.");
            DispatchCompiledNavigation(ReadNavigationValue(navigationValues, "__xps_navigation_target"));
            return "Navigate";
        }
        if (root.TryGetProperty("values", out var values) && values.ValueKind == System.Text.Json.JsonValueKind.Object)
        {
            foreach (var property in values.EnumerateObject())
            {
                var field = fields.FirstOrDefault(candidate => candidate.Name.Equals(property.Name, StringComparison.OrdinalIgnoreCase));
                if (field is null) continue;
                if (field.Type == "MultiListBox")
                {
                    if (property.Value.ValueKind != System.Text.Json.JsonValueKind.Array) throw new XPScriptRuntimeException(13, $"UIForm field '{field.Name}' returned an unsupported multi-value type.");
                    applyMany(field, property.Value.EnumerateArray().Select(item => item.GetString() ?? string.Empty).ToArray());
                    continue;
                }
                var submitted = property.Value.ValueKind switch
                {
                    System.Text.Json.JsonValueKind.String => property.Value.GetString() ?? string.Empty,
                    System.Text.Json.JsonValueKind.Number => property.Value.GetRawText(),
                    System.Text.Json.JsonValueKind.True => "true",
                    System.Text.Json.JsonValueKind.False => "false",
                    System.Text.Json.JsonValueKind.Null => string.Empty,
                    _ => throw new XPScriptRuntimeException(13, $"UIForm field '{field.Name}' returned an unsupported value type.")
                };
                apply(field, submitted);
            }
        }
        if (result.Equals("Cancel", StringComparison.OrdinalIgnoreCase)) return "Cancel";
        return result.Equals("OK", StringComparison.OrdinalIgnoreCase) ? "OK" : result;
    }

    private static void RegisterEventDispatcher(Type type, XPScriptUIForm form)
    {
        var register = type.GetMethod("SetEventDispatcher", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static, null, [typeof(Func<string, string, string>)], null);
        if (register is null) return;
        try { register.Invoke(null, [new Func<string, string, string>(form.DispatchRegisteredEvent)]); }
        catch (System.Reflection.TargetInvocationException ex) when (ex.InnerException is not null) { throw new XPScriptRuntimeException(5, "UIForm event dispatcher registration failed: " + ex.InnerException.Message); }
    }

    private static string ReadNavigationValue(System.Text.Json.JsonElement values, string name)
        => values.TryGetProperty(name, out var value) && value.ValueKind == System.Text.Json.JsonValueKind.String ? value.GetString() ?? string.Empty : string.Empty;

    private static void DispatchCompiledNavigation(string target)
    {
        if (string.IsNullOrWhiteSpace(target)) throw new XPScriptRuntimeException(5, "UIForm navigation target is empty.");
        var scriptType = Type.GetType("Script", throwOnError: false);
        var method = scriptType?.GetMethod("XpsCompilerGeneratedNavigationDispatch", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.IgnoreCase)
            ?? throw new XPScriptRuntimeException(5, "UIForm navigation target is not available in this compiled application.");
        try { method.Invoke(null, [target]); }
        catch (System.Reflection.TargetInvocationException ex) when (ex.InnerException is not null) { throw new XPScriptRuntimeException(5, "Navigation failed: " + ex.InnerException.Message); }
    }

    private static string[] ReadValues(XPScriptJsonObject data, string fieldName)
    {
        if (!data.Contains(fieldName) || data.Get(fieldName) is not XPScriptJsonArray array) return Array.Empty<string>();
        var values = new List<string>(array.Count);
        for (var i = 0; i < array.Count; i++) { var value = XPScriptRuntime.CStr(array.Get(i)); if (value.Length > 0 && !values.Contains(value, StringComparer.Ordinal)) values.Add(value); }
        return values.ToArray();
    }
}
""";
}
