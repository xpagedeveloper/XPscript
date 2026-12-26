using System.Text.RegularExpressions;

namespace XPScript.Compiler;

internal sealed class UIFormActionModelPostProcessor
{

    public string Transform(string generated)
    {
        ArgumentNullException.ThrowIfNull(generated);

        if (!generated.Contains("public string OnChangeHandler { get; set; } = string.Empty;", StringComparison.Ordinal))
        {
            generated = ReplaceRequiredRegex(generated,
                @"public\s+string\s+RefreshTargetRegion\s*\{\s*get;\s*set;\s*\}\s*=\s*string\.Empty\s*;\s*(?:public\s+string\s+RefreshHandler\s*\{\s*get;\s*set;\s*\}\s*=\s*string\.Empty\s*;)?",
                """
    public string RefreshTargetRegion { get; set; } = string.Empty;
    public string RefreshHandler { get; set; } = string.Empty;
    public string OnChangeHandler { get; set; } = string.Empty;
    public string OnChange { get => OnChangeHandler; set => OnChangeHandler = value ?? string.Empty; }
    public bool Visible { get; set; } = true;
    public bool Enabled { get; set; } = true;
    public bool ReadOnly { get; set; }
    private double _cornerRadius;
    private double? _width;
    private double? _height;
    private string _font = string.Empty;
    private double? _fontSize;
    public double CornerRadius
    {
        get => _cornerRadius;
        set
        {
            if (double.IsNaN(value) || double.IsInfinity(value) || value < 0 || value > 1000)
                throw new XPScriptRuntimeException(5, "UIForm control CornerRadius must be between 0 and 1000.");
            _cornerRadius = value;
        }
    }
    public double? Width { get => _width; set => _width = value; }
    public double? Height { get => _height; set => _height = value; }
    public string Font { get => _font; set => _font = value ?? string.Empty; }
    public double? FontSize { get => _fontSize; set => _fontSize = value; }
    public string Placeholder { get; set; } = string.Empty;
    public string Tooltip { get; set; } = string.Empty;
    public string TabName { get; set; } = string.Empty;
""", "field-state");
        }

        if (!generated.Contains("internal sealed class XPScriptUITab", StringComparison.Ordinal))
        {
            generated = ReplaceRequiredRegexPreservingFormDeclaration(generated,
                @"(?<declaration>internal\s+sealed\s+(?:partial\s+)?class\s+XPScriptUIForm(?:\s*:\s*[^\{]+)?\s*\{)",
                """
internal sealed class XPScriptUITab
{
    public required string Name { get; init; }
    public required string Label { get; set; }
    public string Background { get; set; } = string.Empty;
    public string FontColor { get; set; } = string.Empty;
    public string Font { get; set; } = string.Empty;
    public double FontSize { get; set; } = 16;
    public bool Bold { get; set; }
    public string SelectedBackground { get; set; } = string.Empty;
    public string SelectedFontColor { get; set; } = string.Empty;
    public string SelectedFont { get; set; } = string.Empty;
    public double SelectedFontSize { get; set; } = 16;
    public bool SelectedBold { get; set; }
}

internal sealed class XPScriptUIButton
{
    public required string Name { get; init; }
    public required string Label { get; set; }
    public required string Handler { get; set; }
    public bool Visible { get; set; } = true;
    public bool Enabled { get; set; } = true;
    public string Style { get; set; } = "Default";
    public string Icon { get; set; } = string.Empty;
    public string Image { get; set; } = string.Empty;
    public int LayoutRow { get; set; }
    public int LayoutColumn { get; set; }
    public int ColumnSpan { get; set; } = 1;
    public int RowSpan { get; set; } = 1;
    private double _cornerRadius;
    public double? Width { get; set; }
    public double? Height { get; set; }
    public string Font { get; set; } = string.Empty;
    public double? FontSize { get; set; }
    public double CornerRadius
    {
        get => _cornerRadius;
        set
        {
            if (double.IsNaN(value) || double.IsInfinity(value) || value < 0 || value > 1000)
                throw new XPScriptRuntimeException(5, "UIForm control CornerRadius must be between 0 and 1000.");
            _cornerRadius = value;
        }
    }
}

${declaration}
""", "button-type");
        }

        if (!generated.Contains("private readonly List<XPScriptUIButton> _buttons = [];", StringComparison.Ordinal))
        {
            generated = ReplaceRequiredRegex(generated,
                @"private\s+int\s+_gridColumns\s*=\s*1\s*;",
                """
    private int _gridColumns = 1;
    private string _theme = "System";
    private readonly List<XPScriptUIButton> _buttons = [];
    private readonly List<XPScriptUITab> _tabs = [];
    private string _activeTab = string.Empty;
    private readonly HashSet<string> _requestedRefreshRegions = new(StringComparer.Ordinal);
    private bool _refreshAllRequested;
    private string _navigationTarget = string.Empty;
    private string _navigationParameterName = string.Empty;
    private string _navigationParameterValue = string.Empty;
""", "form-state");
        }

        if (!generated.Contains("public int ButtonCount => _buttons.Count;", StringComparison.Ordinal))
        {
            generated = ReplaceRequiredRegex(generated,
                @"public\s+int\s+GridColumns\s*=>\s*_gridColumns\s*;",
                """
    public int GridColumns => _gridColumns;
    public string Theme => _theme;
    public bool ShowValidationErrors { get; set; } = true;
    public int ButtonCount => _buttons.Count;
    internal IReadOnlyList<XPScriptUIButton> Buttons => _buttons;
    internal IReadOnlyList<XPScriptUITab> Tabs => _tabs;
    public object GetData() => _data;
    public void SetData(object? value) => BindData(value);
""", "form-api");
        }


        if (!generated.Contains("public XPScriptUITabContainer AddTabContainer(object? name)", StringComparison.Ordinal))
        {
            generated = ReplaceRequiredRegex(generated,
                @"public\s+object\?\s+GetFieldValue\s*\(\s*object\?\s+name\s*\)",
                """
    public void SetTheme(object? theme)
    {
        var value = XPScriptRuntime.CStr(theme).Trim();
        if (value.Equals("System", StringComparison.OrdinalIgnoreCase)) _theme = "System";
        else if (value.Equals("Light", StringComparison.OrdinalIgnoreCase)) _theme = "Light";
        else if (value.Equals("Dark", StringComparison.OrdinalIgnoreCase)) _theme = "Dark";
        else throw new XPScriptRuntimeException(5, "UIForm theme must be System, Light, or Dark.");
    }

    public XPScriptUITab AddTab(object? name, object? label)
    {
        var tabName = NormalizeControlName(name, "tab");
        if (_tabs.Any(tab => tab.Name.Equals(tabName, StringComparison.OrdinalIgnoreCase)))
            throw new XPScriptRuntimeException(5, $"UIForm tab '{tabName}' already exists.");
        var tab = new XPScriptUITab { Name = tabName, Label = XPScriptRuntime.CStr(label) };
        _tabs.Add(tab);
        if (_activeTab.Length == 0) _activeTab = tabName;
        return tab;
    }

    public XPScriptUITabContainer AddTabContainer(object? name)
    {
        var containerName = NormalizeControlName(name, "tabs");
        var container = new XPScriptUITabContainer(this, containerName);
        AddChild(container);
        return container;
    }

    private static string NormalizeControlName(object? value, string fallback)
    {
        var name = XPScriptRuntime.CStr(value).Trim();
        if (name.Length == 0) name = fallback;
        if (name.Length > 128 || name.Any(char.IsControl))
            throw new XPScriptRuntimeException(5, "UI tab and tab-container names must be 1 through 128 characters and contain no control characters.");
        return name;
    }

    public void SetOnChange(object? name, object? handlerName)
    {
        FindField(name).OnChangeHandler = XPScriptRuntime.CStr(handlerName).Trim();
    }
    public object? GetFieldValue(object? name)
""", "field-actions");
        }
        if (!generated.Contains("if (!ShowValidationErrors) { SetFieldValue(field.Name, submitted); return; }", StringComparison.Ordinal))
        {
            generated = ReplaceRequiredRegex(generated,
                @"private\s+void\s+ApplySubmittedValue\s*\(\s*XPScriptUIField\s+field\s*,\s*string\s+submitted\s*\)\s*\{",
                """
    private void ApplySubmittedValue(XPScriptUIField field, string submitted)
    {
        if (!ShowValidationErrors) { SetFieldValue(field.Name, submitted); return; }
""", "validation-bypass-scalar");
        }

        if (!generated.Contains("if (!ShowValidationErrors) {", StringComparison.Ordinal) ||
            !generated.Contains("var rawValues = XPScriptNativeJson.CreateArray();", StringComparison.Ordinal))
        {
            generated = ReplaceRequiredRegex(generated,
                @"private\s+void\s+ApplySubmittedValues\s*\(\s*XPScriptUIField\s+field\s*,\s*IReadOnlyList<string>\s+submitted\s*\)\s*\{",
                """
    private void ApplySubmittedValues(XPScriptUIField field, IReadOnlyList<string> submitted)
    {
        if (!ShowValidationErrors)
        {
            var rawValues = XPScriptNativeJson.CreateArray();
            foreach (var value in submitted) rawValues.Add(value);
            _data.Set(field.Name, rawValues);
            return;
        }
""", "validation-bypass-multi");
        }

        return new UIFormDirtyTrackingPostProcessor().Transform(generated);
    }

    private static string ReplaceRequiredRegex(string source, string pattern, string replacement, string stage)
    {
        var regex = new Regex(pattern, RegexOptions.CultureInvariant);
        if (!regex.IsMatch(source))
            throw new CompilerException($"Unable to install UIForm action model runtime extension ({stage}).");
        return regex.Replace(source, replacement, 1);
    }

    private static string ReplaceRequiredRegexPreservingFormDeclaration(string source, string pattern, string replacement, string stage)
    {
        var regex = new Regex(pattern, RegexOptions.CultureInvariant);
        if (!regex.IsMatch(source))
            throw new CompilerException($"Unable to install UIForm action model runtime extension ({stage}).");
        return regex.Replace(source, match => replacement.Replace("${declaration}", match.Groups["declaration"].Value, StringComparison.Ordinal), 1);
    }
}
