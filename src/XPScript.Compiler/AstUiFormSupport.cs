using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using XPScript.Compiler.Binding;

namespace XPScript.Compiler;

/// <summary>AST type names reserved for the staged UIForm migration.</summary>
internal static class AstUiFormSupport
{
    internal const string ConstructorMessage = "Only UIForm can be created with New.";
    internal static readonly IReadOnlyDictionary<string, string> ComponentKinds = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        ["UIText"] = "TextField", ["UITextArea"] = "TextArea", ["UINumber"] = "NumberField",
        ["UICheckBox"] = "CheckBox", ["UIRadioButton"] = "RadioGroup", ["UISwitch"] = "Switch",
        ["UIDate"] = "DateField", ["UIDateTime"] = "DateTimeField", ["UITime"] = "TimeField",
        ["UIMonth"] = "MonthField", ["UIColor"] = "ColorField", ["UIEmail"] = "EmailField",
        ["UIUrl"] = "UrlField", ["UIPassword"] = "PasswordField", ["UIComboBox"] = "Select",
        ["UIListBox"] = "ListBox", ["UIListView"] = "ListView", ["UIImage"] = "Image", ["UIWebView"] = "WebView",
        ["UIFile"] = "FileField", ["UIMultiSelect"] = "MultiSelect", ["UICheckBoxGroup"] = "CheckBoxGroup",
        ["UITel"] = "TelField", ["UIRichText"] = "RichTextField", ["UISeparator"] = "Separator",
        ["UISpacer"] = "Spacer", ["UIRange"] = "RangeField", ["UIProgressBar"] = "ProgressBar", ["UIActivityIndicator"] = "ActivityIndicator",
        ["UIAudio"] = "Audio", ["UIVideo"] = "Video", ["UIMap"] = "Map", ["UIDocumentViewer"] = "DocumentViewer",
        ["UICameraPreview"] = "CameraPreview", ["UIPanel"] = "Panel", ["UIScrollView"] = "ScrollView",
        ["UIMultiListBox"] = "MultiListBox", ["UIHidden"] = "HiddenField", ["UIAutoComplete"] = "AutoCompleteField",
        ["UILookup"] = "LookupField", ["UIIcon"] = "Icon", ["UICard"] = "Card", ["UICarousel"] = "Carousel",
        ["UIWeek"] = "WeekField", ["UIDecimal"] = "DecimalField", ["UICurrency"] = "CurrencyField"
    };
    internal static readonly string[] ConstructorNames = [.. ComponentKinds.Keys, "UIGrid", "UIButton"];
    private static readonly string[] EventNames = ["OnClick", "OnDoubleClick", "OnRightClick", "OnFocus", "OnBlur", "OnChange", "OnKeyDown", "OnKeyUp", "OnPlay", "OnPause", "OnEnded", "OnError"];
    private static readonly HashSet<string> GenericEventComponentKinds = new(StringComparer.Ordinal)
    {
        "TextField", "TextArea", "NumberField", "CheckBox", "RadioGroup", "Switch", "DateField", "DateTimeField",
        "TimeField", "MonthField", "ColorField", "EmailField", "UrlField", "PasswordField", "Select", "ListBox",
        "ListView", "FileField", "MultiSelect", "CheckBoxGroup", "TelField", "RichTextField", "MultiListBox",
        "AutoCompleteField", "LookupField", "WeekField", "DecimalField", "CurrencyField", "RangeField", "Button"
    };
    private static bool SupportsOnChange(string componentType) =>
        componentType is not "UIListView" &&
        (GenericEventComponentKinds.Contains(ComponentKinds.GetValueOrDefault(componentType, string.Empty)) ||
         componentType.Equals("UICarousel", StringComparison.OrdinalIgnoreCase) ||
         componentType.Equals("UICameraPreview", StringComparison.OrdinalIgnoreCase));
    private static readonly HashSet<string> LegacyFormFactoryNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "AddTextField", "AddTextArea", "AddNumberField", "AddRangeField", "AddSlider", "AddCheckBox", "AddSwitch",
        "AddIcon", "AddCard", "AddPanel", "AddScrollView", "AddDateField", "AddTimeField", "AddDateTimeField",
        "AddMonthField", "AddColorField", "AddEmailField", "AddUrlField", "AddPasswordField", "AddSelect", "NewSelect",
        "NewField", "AddListBox", "AddListView", "AddMultiListBox", "AddRadioGroup", "AddHiddenField", "AddWebView",
        "AddVideo", "AddYouTube", "AddCarousel", "AddAudio", "AddProgressBar", "AddActivityIndicator", "AddMap",
        "AddDocumentViewer", "AddCameraPreview", "AddImage", "AddFileField", "AddMultiSelect", "AddCheckBoxGroup",
        "AddTelField", "AddWeekField", "AddDecimalField", "AddCurrencyField", "AddRichTextField", "AddLookupField",
        "AddAutoCompleteField", "AddButton", "AddButtonCallback"
    };
    private static readonly HashSet<string> LegacyNameTargetedFormMembers = new(StringComparer.OrdinalIgnoreCase)
    {
        "SetFieldPosition", "SetRefreshOnChange", "SetActiveTab", "AddTab", "SetFieldValue",
        "SetCarouselIndex", "SetCarouselLoop", "SetCarouselAutoAdvance", "SetSliderStep", "AddOption"
    };
    private static readonly HashSet<string> RetiredComponentHandlerMethods = new(StringComparer.OrdinalIgnoreCase)
    {
        "SetAutoCompleteProvider"
    };
    internal static bool IsEventProperty(string owner, string property) =>
        (owner.Equals("UIButton", StringComparison.OrdinalIgnoreCase) || owner.Equals("UIComponent", StringComparison.OrdinalIgnoreCase) ||
         owner.Equals("UIAudio", StringComparison.OrdinalIgnoreCase) || owner.Equals("UIVideo", StringComparison.OrdinalIgnoreCase) ||
         owner.Equals("UIAutoComplete", StringComparison.OrdinalIgnoreCase) || owner.Equals("UILookup", StringComparison.OrdinalIgnoreCase) ||
         ComponentKinds.ContainsKey(owner)) &&
         (EventNames.Take(8).Contains(property, StringComparer.OrdinalIgnoreCase) &&
         (owner.Equals("UIButton", StringComparison.OrdinalIgnoreCase) || owner.Equals("UIComponent", StringComparison.OrdinalIgnoreCase) ||
          ComponentKinds.TryGetValue(owner, out var eventKind) && GenericEventComponentKinds.Contains(eventKind) ||
          property.Equals("OnChange", StringComparison.OrdinalIgnoreCase) && SupportsOnChange(owner)) ||
         EventNames.Skip(8).Contains(property, StringComparer.OrdinalIgnoreCase) &&
         (owner.Equals("UIAudio", StringComparison.OrdinalIgnoreCase) || owner.Equals("UIVideo", StringComparison.OrdinalIgnoreCase)) ||
         property.Equals("OnSearch", StringComparison.OrdinalIgnoreCase) &&
         (owner.Equals("UIAutoComplete", StringComparison.OrdinalIgnoreCase) || owner.Equals("UILookup", StringComparison.OrdinalIgnoreCase)));
    internal static bool IsDirectHandlerProperty(string owner, string property) =>
        (IsEventProperty(owner, property) && (EventNames.Contains(property, StringComparer.OrdinalIgnoreCase) || property.Equals("OnSearch", StringComparison.OrdinalIgnoreCase))) ||
        string.Equals(owner, "UIForm", StringComparison.OrdinalIgnoreCase) && string.Equals(property, "OnRightClick", StringComparison.OrdinalIgnoreCase);
    private static readonly IReadOnlyDictionary<string, string> RuntimeTypes =
        new Dictionary<string, string>(ComponentKinds.Keys.ToDictionary(name => name, _ => "XPScriptUIField", StringComparer.OrdinalIgnoreCase), StringComparer.OrdinalIgnoreCase)
        {
            ["UIForm"] = "XPScriptUIForm",
            ["UIGrid"] = "XPScriptUIGrid",
            ["FieldRegion"] = "XPScriptUIFieldRegion",
            ["UIFormGrid"] = "XPScriptUIGrid",
            ["UIFormTab"] = "XPScriptUITab",
            ["UITabContainer"] = "XPScriptUITabContainer",
            ["UIButton"] = "XPScriptUIButton",
            ["UIEventObject"] = "XPScriptUIFormEvent",
            ["UIPosition"] = "XPScriptUIPosition"
        };

    private static readonly ClassDeclarationSyntax[] Classes = CSharpSyntaxTree.ParseText(
        UIExtensionRuntimeSource.Code + Environment.NewLine + UIFormValidationRuntimeSource.Code)
        .GetRoot().DescendantNodes().OfType<ClassDeclarationSyntax>().ToArray();

    private static string LanguageType(string type) => type.TrimEnd('?') switch
    {
        "object" => "Variant", "int" => "Integer", "double" => "Double", "string" => "String", "bool" => "Boolean", "string[]" => "Variant",
        "XPDateTime" => "Date", "XPImage" => "XPImage", "XPImage[]" => "XPImage()",
        "XPScriptUIComponent[]" => "UIComponent()",
        "XPScriptUIForm" => "UIForm", "XPScriptUIComponent" => "UIComponent", "XPScriptUIField" => "UIComponent", "XPScriptUIFieldRegion" => "FieldRegion", "XPScriptUIGrid" => "UIFormGrid", "XPScriptUITab" => "UIFormTab", "XPScriptUITabContainer" => "UITabContainer", "XPScriptUIButton" => "UIButton", "XPScriptUIFormEvent" => "UIEventObject", "XPScriptUIPosition" => "UIPosition", "XPScriptJsonArray" => "XPJsonArray", "XPScriptJsonElement" => "XPJsonElement", "XPScriptJsonValidationResult" => "XPJsonValidationResult", _ => type
    };

    internal static readonly AstNativeObjectSurface.Member[] Members = AstNativeObjectSurface
        .ReadMembers(Classes, ["XPScriptUI", "XPScriptUIComponent", "XPScriptUIForm", "XPScriptUIField", "XPScriptUIFieldRegion", "XPScriptUIGrid", "XPScriptUITab", "XPScriptUITabContainer", "XPScriptUIButton", "XPScriptUIPosition"], LanguageType)
        .Where(member => !(
            (member.Owner.Equals("UIForm", StringComparison.OrdinalIgnoreCase) ||
             member.Owner.Equals("XPScriptUIForm", StringComparison.OrdinalIgnoreCase)) &&
            (LegacyFormFactoryNames.Contains(member.Name) || LegacyNameTargetedFormMembers.Contains(member.Name)))
            && !((member.Owner is "UIAutoComplete" or "UILookup") && RetiredComponentHandlerMethods.Contains(member.Name))
            && !(member.Name is "SetRegexValidation" or "SetRequired" or "SetLength" &&
                 (ComponentKinds.ContainsKey(member.Owner) || member.Owner.Equals("UIComponent", StringComparison.OrdinalIgnoreCase)))
        )
        .Append(new AstNativeObjectSurface.Member("UIComponent", "Id", "string", [], [], false, true, true))
        .Append(new AstNativeObjectSurface.Member("UIComponent", "Type", "string", [], [], false, true, false))
        .Append(new AstNativeObjectSurface.Member("UIComponent", "Parent", "UIComponent?", [], [], false, true, false))
        .Append(new AstNativeObjectSurface.Member("UIComponent", "Children", "XPScriptUIComponent[]", [], [], false, true, false))
        .Append(new AstNativeObjectSurface.Member("UIComponent", "Position", "XPScriptUIPosition", [], [], false, true, false))
        .Append(new AstNativeObjectSurface.Member("UIComponent", "Enabled", "bool", [], [], false, true, true))
        .Append(new AstNativeObjectSurface.Member("UIComponent", "Visible", "bool", [], [], false, true, true))
        .Append(new AstNativeObjectSurface.Member("UIComponent", "Padding", "double", [], [], false, true, true))
        .Append(new AstNativeObjectSurface.Member("UIComponent", "Background", "string", [], [], false, true, true))
        .Append(new AstNativeObjectSurface.Member("UIComponent", "AccessibleName", "string", [], [], false, true, true))
        .Append(new AstNativeObjectSurface.Member("UIComponent", "AccessibleDescription", "string", [], [], false, true, true))
        .Append(new AstNativeObjectSurface.Member("UIComponent", "AccessibleHelpText", "string", [], [], false, true, true))
        .Append(new AstNativeObjectSurface.Member("UIComponent", "AccessibleLive", "string", [], [], false, true, true))
        .Append(new AstNativeObjectSurface.Member("UIComponent", "AccessibilityHidden", "bool", [], [], false, true, true))
        .Append(new AstNativeObjectSurface.Member("UIComponent", "Focusable", "bool", [], [], false, true, true))
        .Append(new AstNativeObjectSurface.Member("UIComponent", "IsTabStop", "bool", [], [], false, true, true))
        .Append(new AstNativeObjectSurface.Member("UIComponent", "TabIndex", "int", [], [], false, true, true))
        .Append(new AstNativeObjectSurface.Member("UIComponent", "AccessKey", "string", [], [], false, true, true))
        .Append(new AstNativeObjectSurface.Member("UIComponent", "HotKey", "string", [], [], false, true, true))
        .Append(new AstNativeObjectSurface.Member("UIComponent", "HasFocus", "bool", [], [], false, true, false))
        .Append(new AstNativeObjectSurface.Member("UIComponent", "Focus", "void", [], [], false, false, false))
        .Concat(ConstructorNames.SelectMany(componentType => new[]
        {
            new AstNativeObjectSurface.Member(componentType, "Width", "double?", [], [], false, true, true),
            new AstNativeObjectSurface.Member(componentType, "Height", "double?", [], [], false, true, true),
            new AstNativeObjectSurface.Member(componentType, "AccessibleName", "string", [], [], false, true, true),
            new AstNativeObjectSurface.Member(componentType, "AccessibleDescription", "string", [], [], false, true, true),
            new AstNativeObjectSurface.Member(componentType, "AccessibleHelpText", "string", [], [], false, true, true),
            new AstNativeObjectSurface.Member(componentType, "AccessibleLive", "string", [], [], false, true, true),
            new AstNativeObjectSurface.Member(componentType, "AccessibilityHidden", "bool", [], [], false, true, true),
            new AstNativeObjectSurface.Member(componentType, "Focusable", "bool", [], [], false, true, true),
            new AstNativeObjectSurface.Member(componentType, "IsTabStop", "bool", [], [], false, true, true),
            new AstNativeObjectSurface.Member(componentType, "TabIndex", "int", [], [], false, true, true),
            new AstNativeObjectSurface.Member(componentType, "AccessKey", "string", [], [], false, true, true),
            new AstNativeObjectSurface.Member(componentType, "HotKey", "string", [], [], false, true, true),
            new AstNativeObjectSurface.Member(componentType, "HasFocus", "bool", [], [], false, true, false),
            new AstNativeObjectSurface.Member(componentType, "Focus", "void", [], [], false, false, false)
        }))
        .Append(new AstNativeObjectSurface.Member("UIComponent", "CornerRadius", "double", [], [], false, true, true))
        .Append(new AstNativeObjectSurface.Member("UIFile", "Accept", "string", [], [], false, true, true))
        .Append(new AstNativeObjectSurface.Member("UIFile", "MaxFileBytes", "long", [], [], false, true, true))
        .Append(new AstNativeObjectSurface.Member("UIFile", "Multiple", "bool", [], [], false, true, true))
        .Append(new AstNativeObjectSurface.Member("UIFile", "SetFiles", "void", ["object?"], ["files"], false, false, false))
        .Append(new AstNativeObjectSurface.Member("UILookup", "Source", "string", [], [], false, true, true))
        .Append(new AstNativeObjectSurface.Member("UIAutoComplete", "Source", "string", [], [], false, true, true))
        .Append(new AstNativeObjectSurface.Member("UILookup", "ValueMember", "string", [], [], false, true, true))
        .Append(new AstNativeObjectSurface.Member("UIAutoComplete", "ValueMember", "string", [], [], false, true, true))
        .Append(new AstNativeObjectSurface.Member("UILookup", "LabelMember", "string", [], [], false, true, true))
        .Append(new AstNativeObjectSurface.Member("UIAutoComplete", "LabelMember", "string", [], [], false, true, true))
        .Append(new AstNativeObjectSurface.Member("UIAutoComplete", "OnSearch", "string", [], [], false, true, true))
        .Append(new AstNativeObjectSurface.Member("UILookup", "OnSearch", "string", [], [], false, true, true))
        .Append(new AstNativeObjectSurface.Member("UIFile", "SetFileOptions", "void", ["object?", "object?", "object?"], ["accept", "maxBytes", "multiple"], false, false, false))
        .Append(new AstNativeObjectSurface.Member("UILookup", "RemoteSearch", "bool", [], [], false, true, true))
        .Append(new AstNativeObjectSurface.Member("UIAutoComplete", "RemoteSearch", "bool", [], [], false, true, true))
        .Append(new AstNativeObjectSurface.Member("UILookup", "SearchParameter", "string", [], [], false, true, true))
        .Append(new AstNativeObjectSurface.Member("UIAutoComplete", "SearchParameter", "string", [], [], false, true, true))
        .Append(new AstNativeObjectSurface.Member("UILookup", "ValueParameter", "string", [], [], false, true, true))
        .Append(new AstNativeObjectSurface.Member("UIAutoComplete", "ValueParameter", "string", [], [], false, true, true))
        .Append(new AstNativeObjectSurface.Member("UILookup", "RemoteSearchMinChars", "int", [], [], false, true, true))
        .Append(new AstNativeObjectSurface.Member("UIAutoComplete", "RemoteSearchMinChars", "int", [], [], false, true, true))
        .Append(new AstNativeObjectSurface.Member("UILookup", "RemoteSearchMaxResults", "int", [], [], false, true, true))
        .Append(new AstNativeObjectSurface.Member("UIAutoComplete", "RemoteSearchMaxResults", "int", [], [], false, true, true))
        .Append(new AstNativeObjectSurface.Member("UIForm", "Components", "XPScriptUIComponent[]", [], [], false, true, false))
        .Append(new AstNativeObjectSurface.Member("UIForm", "Data", "object", [], [], false, true, false))
        .Append(new AstNativeObjectSurface.Member("UIForm", "FieldCount", "int", [], [], false, true, false))
        .Append(new AstNativeObjectSurface.Member("UIForm", "OnRightClick", "string", [], [], false, true, true))
        .Append(new AstNativeObjectSurface.Member("UIForm", "SetOnRightClick", "void", ["object?"], ["handlerName"], false, false, false))
        .Append(new AstNativeObjectSurface.Member("UIForm", "BindData", "void", ["object?"], ["value"], false, false, false))
        .Append(new AstNativeObjectSurface.Member("UIForm", "GetFieldValue", "object?", ["object?"], ["name"], false, false, false))
        .Append(new AstNativeObjectSurface.Member("UIForm", "GetFieldValueString", "string", ["object?"], ["name"], false, false, false))
        .Append(new AstNativeObjectSurface.Member("UIForm", "GetFieldValues", "object", ["object?"], ["name"], false, false, false))
        .Append(new AstNativeObjectSurface.Member("UIForm", "GetComponentById", "XPScriptUIComponent", ["object?"], ["id"], false, false, false))
        .Append(new AstNativeObjectSurface.Member("UIForm", "GetComponentsByType", "XPScriptUIComponent[]", ["object?"], ["type"], false, false, false))
        .Append(new AstNativeObjectSurface.Member("XPScriptUIField", "PlaybackPosition", "long", [], [], false, true, true))
        .Append(new AstNativeObjectSurface.Member("UIForm", "Add", "bool", ["object?"], ["component"], false, false, false))
        .Append(new AstNativeObjectSurface.Member("UIForm", "AddGrid", "XPScriptUIGrid", ["object?", "object?"], ["name", "columns"], false, false, false))
        .Append(new AstNativeObjectSurface.Member("UIForm", "Insert", "bool", ["object?", "object?"], ["existingId", "component"], false, false, false))
        .Append(new AstNativeObjectSurface.Member("UIForm", "GetField", "XPScriptUIComponent?", ["object?"], ["name"], false, false, false))
        .Append(new AstNativeObjectSurface.Member("UIButton", "Label", "string", [], [], false, true, true))
        .Append(new AstNativeObjectSurface.Member("UIButton", "Result", "string", [], [], false, true, true))
        .Append(new AstNativeObjectSurface.Member("UIButton", "Handler", "string", [], [], false, true, true))
        .Append(new AstNativeObjectSurface.Member("UIButton", "CornerRadius", "double", [], [], false, true, true))
        .Append(new AstNativeObjectSurface.Member("UIButton", "Font", "string", [], [], false, true, true))
        .Append(new AstNativeObjectSurface.Member("UIButton", "FontSize", "double?", [], [], false, true, true))
        .Append(new AstNativeObjectSurface.Member("UIButton", "OnClick", "string", [], [], false, true, true))
        .Append(new AstNativeObjectSurface.Member("UIButton", "HotKey", "string", [], [], false, true, true))
        .Append(new AstNativeObjectSurface.Member("UIComponent", "Label", "string", [], [], false, true, true))
        .Append(new AstNativeObjectSurface.Member("UICheckBox", "Checked", "bool", [], [], false, true, true))
        .Append(new AstNativeObjectSurface.Member("UIGrid", "Add", "bool", ["object?"], ["component"], false, false, false))
        .Append(new AstNativeObjectSurface.Member("UIGrid", "Insert", "bool", ["object?", "object?"], ["existingId", "component"], false, false, false))
        .Concat(ConstructorNames.SelectMany(componentType => new[]
        {
            new AstNativeObjectSurface.Member(componentType, "Name", "string", [], [], false, true, true),
            new AstNativeObjectSurface.Member(componentType, "Id", "string", [], [], false, true, true),
            new AstNativeObjectSurface.Member(componentType, "Type", "string", [], [], false, true, false),
            new AstNativeObjectSurface.Member(componentType, "Parent", "UIComponent?", [], [], false, true, false),
            new AstNativeObjectSurface.Member(componentType, "Children", "XPScriptUIComponent[]", [], [], false, true, false),
            new AstNativeObjectSurface.Member(componentType, "Position", "XPScriptUIPosition", [], [], false, true, false),
            new AstNativeObjectSurface.Member(componentType, "Enabled", "bool", [], [], false, true, true),
            new AstNativeObjectSurface.Member(componentType, "Visible", "bool", [], [], false, true, true),
            new AstNativeObjectSurface.Member(componentType, "TabName", "string", [], [], false, true, true)
        }))
        .Concat(ComponentKinds.Keys.Select(componentType => new AstNativeObjectSurface.Member(componentType, "CornerRadius", "double", [], [], false, true, true)))
        .Concat(ComponentKinds.Keys.SelectMany(componentType => new[]
        {
            new AstNativeObjectSurface.Member(componentType, "Padding", "double", [], [], false, true, true),
            new AstNativeObjectSurface.Member(componentType, "Background", "string", [], [], false, true, true)
        }))
        .Concat(ComponentKinds.Keys.Where(componentType => ComponentKinds[componentType] is not ("Image" or "Separator" or "Spacer" or "ProgressBar" or "ActivityIndicator" or "Audio" or "Video" or "Map" or "DocumentViewer" or "WebView" or "CameraPreview" or "Icon" or "Carousel")).SelectMany(componentType => new[]
        {
            new AstNativeObjectSurface.Member(componentType, "Label", "string", [], [], false, true, true),
            new AstNativeObjectSurface.Member(componentType, "Placeholder", "string", [], [], false, true, true),
            new AstNativeObjectSurface.Member(componentType, "Tooltip", "string", [], [], false, true, true),
            new AstNativeObjectSurface.Member(componentType, "SelectedValue", "object?", [], [], false, true, true)
        }))
        .Concat(new[] { "UIText", "UITextArea", "UINumber", "UICheckBox", "UIRadioButton", "UISwitch", "UIDate", "UIDateTime", "UITime", "UIMonth", "UIColor", "UIEmail", "UIUrl", "UIPassword", "UIComboBox", "UIListBox", "UIFile", "UIMultiSelect", "UICheckBoxGroup", "UITel", "UIRichText", "UIMultiListBox", "UIHidden", "UIAutoComplete", "UILookup", "UIWeek", "UIDecimal", "UICurrency" }.Select(componentType =>
            new AstNativeObjectSurface.Member(componentType, "ReadOnly", "bool", [], [], false, true, true)))
        .Concat(new[] { "UIText", "UITextArea", "UIPassword", "UIEmail", "UIUrl", "UITel", "UIRichText" }.SelectMany(componentType => new[]
        {
            new AstNativeObjectSurface.Member(componentType, "RegexPattern", "string", [], [], false, true, true),
            new AstNativeObjectSurface.Member(componentType, "MinLength", "long?", [], [], false, true, true),
            new AstNativeObjectSurface.Member(componentType, "MaxLength", "long?", [], [], false, true, true)
        }))
        .Concat(new[] { "UIText", "UITextArea", "UINumber", "UICheckBox", "UIRadioButton", "UISwitch", "UIDate", "UIDateTime", "UITime", "UIMonth", "UIColor", "UIEmail", "UIUrl", "UIPassword", "UIComboBox", "UIListBox", "UIListView", "UIFile", "UIMultiSelect", "UICheckBoxGroup", "UITel", "UIRichText", "UIMultiListBox", "UIAutoComplete", "UILookup", "UIWeek", "UIDecimal", "UICurrency" }.Select(componentType =>
            new AstNativeObjectSurface.Member(componentType, "Required", "bool", [], [], false, true, true)))
        .Concat(new[] { "UINumber", "UIRange", "UIDecimal", "UICurrency" }.SelectMany(componentType => new[]
        {
            new AstNativeObjectSurface.Member(componentType, "Minimum", "decimal?", [], [], false, true, true),
            new AstNativeObjectSurface.Member(componentType, "Maximum", "decimal?", [], [], false, true, true)
        }))
        .Append(new AstNativeObjectSurface.Member("UIText", "Password", "bool", [], [], false, true, true))
        .Append(new AstNativeObjectSurface.Member("UIPassword", "Password", "bool", [], [], false, true, true))
        .Concat(new[] { "UIListBox", "UIMultiListBox", "UIRadioButton", "UICheckBoxGroup", "UIComboBox" }.Select(componentType =>
            new AstNativeObjectSurface.Member(componentType, "SelectionMode", "string", [], [], false, true, true)))
        .Concat(new[] { "UIComboBox", "UIListBox", "UIMultiListBox", "UIRadioButton", "UICheckBoxGroup", "UIMultiSelect" }.SelectMany(componentType => new[]
        {
            new AstNativeObjectSurface.Member(componentType, "Values", "object?", [], [], false, true, true),
            new AstNativeObjectSurface.Member(componentType, "SelectedValues", "object?", [], [], false, true, true),
            new AstNativeObjectSurface.Member(componentType, "Options", "object", [], [], false, true, true)
        }))
        .Append(new AstNativeObjectSurface.Member("UIIcon", "Label", "string", [], [], false, true, true))
        .Append(new AstNativeObjectSurface.Member("UIImage", "Label", "string", [], [], false, true, true))
        .Append(new AstNativeObjectSurface.Member("UICurrency", "CurrencyCode", "string", [], [], false, true, true))
        .Concat(new[]
        {
            new AstNativeObjectSurface.Member("UIListView", "Label", "string", [], [], false, true, true),
            new AstNativeObjectSurface.Member("UIListView", "OnFocus", "string", [], [], false, true, true),
            new AstNativeObjectSurface.Member("UIListView", "OnBlur", "string", [], [], false, true, true),
            new AstNativeObjectSurface.Member("UIListView", "OnKeyDown", "string", [], [], false, true, true),
            new AstNativeObjectSurface.Member("UIListView", "OnKeyUp", "string", [], [], false, true, true),
            new AstNativeObjectSurface.Member("UIListView", "Data", "object", [], [], false, true, true),
            new AstNativeObjectSurface.Member("UIListView", "BindData", "void", ["object?"], ["rows"], false, false, false),
            new AstNativeObjectSurface.Member("UIListView", "MultiSelect", "bool", [], [], false, true, true),
            new AstNativeObjectSurface.Member("UIListView", "SelectedCount", "int", [], [], false, true, false),
            new AstNativeObjectSurface.Member("UIListView", "RowCount", "int", [], [], false, true, false),
            new AstNativeObjectSurface.Member("UIListView", "ColumnCount", "int", [], [], false, true, false),
            new AstNativeObjectSurface.Member("UIListView", "SelectedIndex", "int", [], [], false, true, false),
            new AstNativeObjectSurface.Member("UIListView", "KeyField", "string", [], [], false, true, true),
            new AstNativeObjectSurface.Member("UIListView", "Sortable", "bool", [], [], false, true, true),
            new AstNativeObjectSurface.Member("UIListView", "FilterEnabled", "bool", [], [], false, true, true),
            new AstNativeObjectSurface.Member("UIListView", "AddColumn", "void", ["object?"], ["name"], false, false, false),
            new AstNativeObjectSurface.Member("UIListView", "AddColumn", "void", ["object?", "object?"], ["name", "label"], false, false, false),
            new AstNativeObjectSurface.Member("UIListView", "GetSelectedRow", "object?", [], [], false, false, false),
            new AstNativeObjectSurface.Member("UIListView", "GetSelectedRows", "object?[]", [], [], false, false, false),
            new AstNativeObjectSurface.Member("UIListView", "GetSelectedValues", "object?[]", ["object?"], ["fieldName"], false, false, false),
            new AstNativeObjectSurface.Member("UIListView", "ClearSelection", "void", [], [], false, false, false),
            new AstNativeObjectSurface.Member("UIListView", "GetRow", "object?", ["object?"], ["index"], false, false, false),
            new AstNativeObjectSurface.Member("UIListView", "GetRowValue", "object?", ["object?", "object?"], ["index", "fieldName"], false, false, false),
            new AstNativeObjectSurface.Member("UIListView", "GetRowValueString", "string", ["object?", "object?"], ["index", "fieldName"], false, false, false),
            new AstNativeObjectSurface.Member("UIListView", "SelectRow", "void", ["object?"], ["index"], false, false, false),
            new AstNativeObjectSurface.Member("UIListView", "GetSelectedKey", "string", [], [], false, false, false),
            new AstNativeObjectSurface.Member("UIListView", "GetSelectedValueString", "string", ["object?"], ["fieldName"], false, false, false),
            new AstNativeObjectSurface.Member("UIListView", "SetSortable", "void", ["object?"], ["value"], false, false, false),
            new AstNativeObjectSurface.Member("UIListView", "SetFilterEnabled", "void", ["object?"], ["value"], false, false, false),
            new AstNativeObjectSurface.Member("UIListView", "SetColumnLabel", "void", ["object?", "object?"], ["name", "label"], false, false, false),
            new AstNativeObjectSurface.Member("UIListView", "SetColumnWidth", "void", ["object?", "object?"], ["name", "width"], false, false, false),
            new AstNativeObjectSurface.Member("UIListView", "RemoveSelectedRow", "void", [], [], false, false, false)
        })
        .Concat(new[]
        {
            new AstNativeObjectSurface.Member("UINumber", "SetNumberRange", "void", ["double", "double"], ["minimum", "maximum"], false, false, false),
            new AstNativeObjectSurface.Member("UIRange", "SetNumberRange", "void", ["double", "double"], ["minimum", "maximum"], false, false, false),
            new AstNativeObjectSurface.Member("UIDecimal", "SetNumberRange", "void", ["double", "double"], ["minimum", "maximum"], false, false, false),
            new AstNativeObjectSurface.Member("UICurrency", "SetNumberRange", "void", ["double", "double"], ["minimum", "maximum"], false, false, false),
            new AstNativeObjectSurface.Member("UIDate", "SetDateRange", "void", ["XPDateTime", "XPDateTime"], ["minimum", "maximum"], false, false, false),
            new AstNativeObjectSurface.Member("UITime", "SetTimeRange", "void", ["XPDateTime", "XPDateTime"], ["minimum", "maximum"], false, false, false),
            new AstNativeObjectSurface.Member("UIDateTime", "SetDateTimeRange", "void", ["XPDateTime", "XPDateTime"], ["minimum", "maximum"], false, false, false),
            new AstNativeObjectSurface.Member("UIMonth", "SetMonthRange", "void", ["XPDateTime", "XPDateTime"], ["minimum", "maximum"], false, false, false)
        })
        .Concat(ComponentKinds.Keys.SelectMany(componentType => new[]
        {
            new AstNativeObjectSurface.Member(componentType, "SetValidationError", "void", ["object?"], ["message"], false, false, false),
            new AstNativeObjectSurface.Member(componentType, "ClearValidationError", "void", [], [], false, false, false)
        }))
        .Concat(new[] { "UIComboBox", "UIListBox", "UIMultiListBox", "UIRadioButton", "UICheckBoxGroup", "UIMultiSelect", "UIAutoComplete", "UILookup" }.SelectMany(componentType => new[]
        {
            new AstNativeObjectSurface.Member(componentType, "SetSelectedValues", "void", ["object?"], ["values"], false, false, false),
            new AstNativeObjectSurface.Member(componentType, "AddOption", "void", ["object?"], ["value"], false, false, false),
            new AstNativeObjectSurface.Member(componentType, "AddOption", "void", ["object?", "object?"], ["text", "value"], false, false, false),
            new AstNativeObjectSurface.Member(componentType, "SetOptions", "void", ["object?"], ["values"], false, false, false),
            new AstNativeObjectSurface.Member(componentType, "GetOptionsList", "string[]", [], [], false, false, false),
            new AstNativeObjectSurface.Member(componentType, "GetOptionsJson", "XPJsonArray", [], [], false, false, false),
            new AstNativeObjectSurface.Member(componentType, "ClearOptions", "void", [], [], false, false, false)
        }))
        .Concat(ComponentKinds.Keys.SelectMany(componentType => new[]
        {
            new AstNativeObjectSurface.Member(componentType, "RegionId", "string", [], [], false, true, true),
            new AstNativeObjectSurface.Member(componentType, "RefreshTargetRegion", "string", [], [], false, true, true),
            new AstNativeObjectSurface.Member(componentType, "RefreshHandler", "string", [], [], false, true, true),
            new AstNativeObjectSurface.Member(componentType, "SetRefreshOnChange", "void", ["object?"], ["targetRegion"], false, false, false),
            new AstNativeObjectSurface.Member(componentType, "SetRefreshOnChange", "void", ["object?", "object?"], ["targetRegion", "handlerName"], false, false, false)
        }))
        .Concat(new[] { "UIAudio", "UIVideo" }.SelectMany(componentType => new[]
        {
            new AstNativeObjectSurface.Member(componentType, "Source", "string", [], [], false, true, true),
            new AstNativeObjectSurface.Member(componentType, "Volume", "double", [], [], false, true, true),
            new AstNativeObjectSurface.Member(componentType, "AutoPlay", "bool", [], [], false, true, true),
            new AstNativeObjectSurface.Member(componentType, "Loop", "bool", [], [], false, true, true),
            new AstNativeObjectSurface.Member(componentType, "Muted", "bool", [], [], false, true, true),
            new AstNativeObjectSurface.Member(componentType, "PlaybackPosition", "long", [], [], false, true, true),
            new AstNativeObjectSurface.Member(componentType, "Duration", "long", [], [], false, true, false),
            new AstNativeObjectSurface.Member(componentType, "PlaybackRate", "double", [], [], false, true, true),
            new AstNativeObjectSurface.Member(componentType, "Play", "void", [], [], false, false, false),
            new AstNativeObjectSurface.Member(componentType, "Pause", "void", [], [], false, false, false),
            new AstNativeObjectSurface.Member(componentType, "Stop", "bool", [], [], false, false, false)
        }))
        .Concat(new[]
        {
            new AstNativeObjectSurface.Member("UIWebView", "Label", "string", [], [], false, true, true),
            new AstNativeObjectSurface.Member("UIWebView", "Source", "string", [], [], false, true, true),
            new AstNativeObjectSurface.Member("UIWebView", "Html", "string", [], [], false, true, true),
            new AstNativeObjectSurface.Member("UIWebView", "UserAgent", "string", [], [], false, true, true),
            new AstNativeObjectSurface.Member("UIWebView", "Background", "string", [], [], false, true, true),
            new AstNativeObjectSurface.Member("UIWebView", "CanGoBack", "bool", [], [], false, true, false),
            new AstNativeObjectSurface.Member("UIWebView", "CanGoForward", "bool", [], [], false, true, false),
            new AstNativeObjectSurface.Member("UIWebView", "AdapterInfo", "string", [], [], false, true, false),
            new AstNativeObjectSurface.Member("UIWebView", "PlatformHandle", "string", [], [], false, true, false),
            new AstNativeObjectSurface.Member("UIWebView", "Navigate", "void", ["object?"], ["url"], false, false, false),
            new AstNativeObjectSurface.Member("UIWebView", "NavigateToString", "void", ["object?"], ["html"], false, false, false),
            new AstNativeObjectSurface.Member("UIWebView", "InvokeScript", "string", ["object?"], ["script"], false, false, false),
            new AstNativeObjectSurface.Member("UIWebView", "GoBack", "bool", [], [], false, false, false),
            new AstNativeObjectSurface.Member("UIWebView", "GoForward", "bool", [], [], false, false, false),
            new AstNativeObjectSurface.Member("UIWebView", "Refresh", "bool", [], [], false, false, false),
            new AstNativeObjectSurface.Member("UIWebView", "Stop", "bool", [], [], false, false, false),
            new AstNativeObjectSurface.Member("UIWebView", "ShowPrintUI", "void", [], [], false, false, false),
            new AstNativeObjectSurface.Member("UIWebView", "PrintToPdf", "void", ["object?"], ["path"], false, false, false),
            new AstNativeObjectSurface.Member("UIWebView", "Copy", "void", [], [], false, false, false),
            new AstNativeObjectSurface.Member("UIWebView", "Cut", "void", [], [], false, false, false),
            new AstNativeObjectSurface.Member("UIWebView", "Paste", "void", [], [], false, false, false),
            new AstNativeObjectSurface.Member("UIWebView", "SelectAll", "void", [], [], false, false, false),
            new AstNativeObjectSurface.Member("UIWebView", "Undo", "void", [], [], false, false, false),
            new AstNativeObjectSurface.Member("UIWebView", "Redo", "void", [], [], false, false, false),
            new AstNativeObjectSurface.Member("UIWebView", "GetCookies", "string", [], [], false, false, false),
            new AstNativeObjectSurface.Member("UIWebView", "SetCookie", "void", ["object?", "object?", "object?", "object?"], ["name", "value", "domain", "path"], false, false, false),
            new AstNativeObjectSurface.Member("UIWebView", "DeleteCookie", "void", ["object?", "object?", "object?"], ["name", "domain", "path"], false, false, false),
            new AstNativeObjectSurface.Member("UIWebView", "ClearCookies", "void", [], [], false, false, false),
            new AstNativeObjectSurface.Member("UIAudio", "Label", "string", [], [], false, true, true),
            new AstNativeObjectSurface.Member("UIVideo", "Label", "string", [], [], false, true, true),
            new AstNativeObjectSurface.Member("UIIcon", "IconName", "string", [], [], false, true, true),
            new AstNativeObjectSurface.Member("UICarousel", "Label", "string", [], [], false, true, true),
            new AstNativeObjectSurface.Member("UICarousel", "Source", "XPImage[]", [], [], false, true, true),
            new AstNativeObjectSurface.Member("UICarousel", "CarouselIndex", "int", [], [], false, true, true),
            new AstNativeObjectSurface.Member("UICarousel", "CarouselLoop", "bool", [], [], false, true, true),
            new AstNativeObjectSurface.Member("UICarousel", "CarouselAutoAdvance", "int", [], [], false, true, true),
            new AstNativeObjectSurface.Member("UICarousel", "SourceCount", "int", [], [], false, true, false),
            new AstNativeObjectSurface.Member("UICarousel", "AddSource", "void", ["object?"], ["source"], false, false, false),
            new AstNativeObjectSurface.Member("UIRange", "Value", "double", [], [], false, true, true),
            new AstNativeObjectSurface.Member("UIRange", "Label", "string", [], [], false, true, true),
            new AstNativeObjectSurface.Member("UIRange", "Minimum", "decimal", [], [], false, true, true),
            new AstNativeObjectSurface.Member("UIRange", "Maximum", "decimal", [], [], false, true, true),
            new AstNativeObjectSurface.Member("UIRange", "Step", "double", [], [], false, true, true),
            new AstNativeObjectSurface.Member("UIProgressBar", "Value", "double", [], [], false, true, true),
            new AstNativeObjectSurface.Member("UIProgressBar", "IsIndeterminate", "bool", [], [], false, true, true),
            new AstNativeObjectSurface.Member("UIActivityIndicator", "IsRunning", "bool", [], [], false, true, true),
            new AstNativeObjectSurface.Member("UIVideo", "RunOnLoad", "bool", [], [], false, true, true),
            new AstNativeObjectSurface.Member("UIProgressBar", "Label", "string", [], [], false, true, true),
            new AstNativeObjectSurface.Member("UIActivityIndicator", "Label", "string", [], [], false, true, true),
            new AstNativeObjectSurface.Member("UIMap", "Source", "string", [], [], false, true, true),
            new AstNativeObjectSurface.Member("UIMap", "Label", "string", [], [], false, true, true),
            new AstNativeObjectSurface.Member("UIDocumentViewer", "Source", "object", [], [], false, true, true, "DocumentSource"),
            new AstNativeObjectSurface.Member("UIDocumentViewer", "Html", "string", [], [], false, true, true),
            new AstNativeObjectSurface.Member("UIDocumentViewer", "Label", "string", [], [], false, true, true),
            new AstNativeObjectSurface.Member("UIDocumentViewer", "ShowPrintUI", "void", [], [], false, false, false),
            new AstNativeObjectSurface.Member("UIDocumentViewer", "PrintToPdf", "void", ["object?"], ["path"], false, false, false),
            new AstNativeObjectSurface.Member("UICameraPreview", "Label", "string", [], [], false, true, true),
            new AstNativeObjectSurface.Member("UIImage", "Source", "object", [], [], false, true, true),
            new AstNativeObjectSurface.Member("UIImage", "ImageSource", "string", [], [], false, true, true),
            new AstNativeObjectSurface.Member("UIImage", "ImageAltText", "string", [], [], false, true, true),
            new AstNativeObjectSurface.Member("UIImage", "ImageCertificateValidation", "string", [], [], false, true, true),
            new AstNativeObjectSurface.Member("UIImage", "SetSource", "void", ["object?"], ["source"], false, false, false),
            new AstNativeObjectSurface.Member("UIGrid", "Columns", "int", [], [], false, true, false),
            new AstNativeObjectSurface.Member("UIGrid", "Padding", "double", [], [], false, true, true),
            new AstNativeObjectSurface.Member("UIGrid", "Background", "string", [], [], false, true, true),
            new AstNativeObjectSurface.Member("UIGrid", "Font", "string", [], [], false, true, true),
            new AstNativeObjectSurface.Member("UIGrid", "FontSize", "double", [], [], false, true, true),
            new AstNativeObjectSurface.Member("UIGrid", "TabName", "string", [], [], false, true, true)
        })
        .Concat(ComponentKinds.Keys.Where(componentType => GenericEventComponentKinds.Contains(ComponentKinds[componentType]) || componentType.Equals("UICarousel", StringComparison.OrdinalIgnoreCase) || componentType.Equals("UICameraPreview", StringComparison.OrdinalIgnoreCase)).SelectMany(componentType => EventNames.Take(8).Where(name => name != "OnChange" || SupportsOnChange(componentType)).Select(name => new AstNativeObjectSurface.Member(componentType, name, "string", [], [], false, true, true))))
        .Concat(new[] { "UIAudio", "UIVideo" }.SelectMany(componentType => EventNames.Skip(8).Select(name => new AstNativeObjectSurface.Member(componentType, name, "string", [], [], false, true, true))))
        .Append(new AstNativeObjectSurface.Member("UIForm", "Show", "void",
            ["object?"], ["modalValue"], false, false, false))
        .Append(new AstNativeObjectSurface.Member("UIForm", "Hide", "void",
            [], [], false, false, false))
        .Append(new AstNativeObjectSurface.Member("UIForm", "IsDirty", "bool", [], [], false, true, false))
        .Append(new AstNativeObjectSurface.Member("UIForm", "DirtyFields", "object", [], [], false, true, false))
        .Append(new AstNativeObjectSurface.Member("UIForm", "MarkClean", "void", [], [], false, false, false))
        .Append(new AstNativeObjectSurface.Member("UIForm", "Navigate", "void",
            ["object?"], ["target"], false, false, false))
        .Append(new AstNativeObjectSurface.Member("UIForm", "Navigate", "void",
            ["object?", "object?", "object?"], ["target", "parameterName", "parameterValue"], false, false, false))
        .Append(new AstNativeObjectSurface.Member("UIForm", "RefreshForm", "void",
            [], [], false, false, false))
        .Append(new AstNativeObjectSurface.Member("UIForm", "GetField", "XPScriptUIComponent?", ["object?"], ["name"], false, false, false))
        .Append(new AstNativeObjectSurface.Member("UIForm", "GetButton", "XPScriptUIButton", ["object?"], ["name"], false, false, false))
        .Append(new AstNativeObjectSurface.Member("UIButton", "OnClick", "string", [], [], false, true, true))
        .Append(new AstNativeObjectSurface.Member("UIComponent", "ValidationError", "string", [], [], false, true, false))
        .Append(new AstNativeObjectSurface.Member("UIComponent", "SetValidationError", "void", ["object?"], ["message"], false, false, false))
        .Append(new AstNativeObjectSurface.Member("UIComponent", "ClearValidationError", "void", [], [], false, false, false))
        .Append(new AstNativeObjectSurface.Member("UIButton", "Style", "string", [], [], false, true, true))
        .Append(new AstNativeObjectSurface.Member("UIButton", "Icon", "string", [], [], false, true, true))
        .Append(new AstNativeObjectSurface.Member("UIButton", "Image", "string", [], [], false, true, true))
        .Append(new AstNativeObjectSurface.Member("UIEventObject", "EventId", "string", [], [], false, true, false))
        .Append(new AstNativeObjectSurface.Member("UIEventObject", "EventType", "string", [], [], false, true, false))
        .Append(new AstNativeObjectSurface.Member("UIEventObject", "EventValue", "object", [], [], false, true, false))
        .Append(new AstNativeObjectSurface.Member("UIEventObject", "Values", "object", [], [], false, true, false))
        .Append(new AstNativeObjectSurface.Member("UIEventObject", "ValueCount", "int", [], [], false, true, false))
        .Append(new AstNativeObjectSurface.Member("UIEventObject", "GetValue", "string", ["object?"], ["index"], false, false, false))
        .Append(new AstNativeObjectSurface.Member("UIEventObject", "Item", "object", [], [], false, true, false))
        .Append(new AstNativeObjectSurface.Member("UIEventObject", "SelectedItem", "object", [], [], false, true, false))
        .Append(new AstNativeObjectSurface.Member("UIEventObject", "SelectedItems", "object[]", [], [], false, true, false))
        .Append(new AstNativeObjectSurface.Member("UIEventObject", "Form", "object", [], [], false, true, false))
        .Append(new AstNativeObjectSurface.Member("UIPosition", "Row", "int", [], [], false, true, true))
        .Append(new AstNativeObjectSurface.Member("UIPosition", "Column", "int", [], [], false, true, true))
        .Append(new AstNativeObjectSurface.Member("UIPosition", "ColumnSpan", "int", [], [], false, true, true))
        .Append(new AstNativeObjectSurface.Member("UIPosition", "RowSpan", "int", [], [], false, true, true))
        .Append(new AstNativeObjectSurface.Member("UIPanel", "Insert", "bool",
            ["object?", "object?"], ["existingId", "component"], false, false, false))
        .Append(new AstNativeObjectSurface.Member("UIPanel", "Add", "bool",
            ["object?"], ["component"], false, false, false))
        .Append(new AstNativeObjectSurface.Member("UICard", "Insert", "bool",
            ["object?", "object?"], ["existingId", "component"], false, false, false))
        .Append(new AstNativeObjectSurface.Member("UICard", "Add", "bool",
            ["object?"], ["component"], false, false, false))
        .Append(new AstNativeObjectSurface.Member("UIScrollView", "Insert", "bool",
            ["object?", "object?"], ["existingId", "component"], false, false, false))
        .Append(new AstNativeObjectSurface.Member("UIScrollView", "Add", "bool",
            ["object?"], ["component"], false, false, false))
        .Concat(new[]
        {
            new AstNativeObjectSurface.Member("UIForm", "NewFieldRegion", "XPScriptUIFieldRegion", ["object?", "object?"], ["name", "regionId"], false, false, false),
            new AstNativeObjectSurface.Member("FieldRegion", "Add", "bool", ["object?"], ["component"], false, false, false),
            new AstNativeObjectSurface.Member("UIForm", "SetTheme", "void", ["object?"], ["theme"], false, false, false),
            new AstNativeObjectSurface.Member("UIForm", "AddTabContainer", "XPScriptUITabContainer", ["object?"], ["name"], false, false, false),
            new AstNativeObjectSurface.Member("UITabContainer", "TabPlacement", "string", [], [], false, true, true),
            new AstNativeObjectSurface.Member("UITabContainer", "VisibleTab", "string", [], [], false, true, false),
            new AstNativeObjectSurface.Member("UITabContainer", "SetVisibleTab", "void", ["object?"], ["name"], false, false, false),
            new AstNativeObjectSurface.Member("UITabContainer", "AddTab", "XPScriptUITab", ["object?", "object?"], ["name", "label"], false, false, false),
            new AstNativeObjectSurface.Member("UIFormTab", "Background", "string", [], [], false, true, true),
            new AstNativeObjectSurface.Member("UIFormTab", "FontColor", "string", [], [], false, true, true),
            new AstNativeObjectSurface.Member("UIFormTab", "Font", "string", [], [], false, true, true),
            new AstNativeObjectSurface.Member("UIFormTab", "FontSize", "double", [], [], false, true, true),
            new AstNativeObjectSurface.Member("UIFormTab", "Bold", "bool", [], [], false, true, true),
            new AstNativeObjectSurface.Member("UIFormTab", "SelectedBackground", "string", [], [], false, true, true),
            new AstNativeObjectSurface.Member("UIFormTab", "SelectedFontColor", "string", [], [], false, true, true),
            new AstNativeObjectSurface.Member("UIFormTab", "SelectedFont", "string", [], [], false, true, true),
            new AstNativeObjectSurface.Member("UIFormTab", "SelectedFontSize", "double", [], [], false, true, true),
            new AstNativeObjectSurface.Member("UIFormTab", "SelectedBold", "bool", [], [], false, true, true),
            new AstNativeObjectSurface.Member("UIForm", "AddGridColumns", "XPScriptUIGrid", ["object?"], ["columns"], false, false, false),
            new AstNativeObjectSurface.Member("UIForm", "AddGrid", "XPScriptUIGrid", ["object?", "object?"], ["name", "columns"], false, false, false),
            new AstNativeObjectSurface.Member("UIForm", "InitialFocus", "string", [], [], false, true, true),
            new AstNativeObjectSurface.Member("UIForm", "FocusedField", "string", [], [], false, true, false),
            new AstNativeObjectSurface.Member("UIForm", "Focus", "void", ["object?"], ["name"], false, false, false),
            new AstNativeObjectSurface.Member("UIForm", "FocusFirst", "void", [], [], false, false, false),
            new AstNativeObjectSurface.Member("UIForm", "FocusFirstInvalid", "void", [], [], false, false, false),
            new AstNativeObjectSurface.Member("UIForm", "FocusNext", "void", [], [], false, false, false),
            new AstNativeObjectSurface.Member("UIForm", "FocusPrevious", "void", [], [], false, false, false),
            new AstNativeObjectSurface.Member("UIForm", "ValidationSummary", "bool", [], [], false, true, true),
            new AstNativeObjectSurface.Member("UIForm", "FocusFirstError", "bool", [], [], false, true, true),
            new AstNativeObjectSurface.Member("UIForm", "AnnounceValidationErrors", "bool", [], [], false, true, true),
            new AstNativeObjectSurface.Member("UIForm", "Announce", "void", ["object?"], ["message"], false, false, false),
            new AstNativeObjectSurface.Member("UIForm", "Announce", "void", ["object?", "object?"], ["message", "priority"], false, false, false),
            new AstNativeObjectSurface.Member("UIForm", "GetValidationErrors", "XPJsonArray", ["object?"], ["name"], false, false, false),
            new AstNativeObjectSurface.Member("UIForm", "HasValidationErrors", "bool", [], [], false, true, false),
            new AstNativeObjectSurface.Member("UIForm", "ValidationErrors", "XPJsonArray", [], [], false, true, false),
            new AstNativeObjectSurface.Member("UIForm", "GetValidationError", "string", ["object?"], ["name"], false, false, false),
            new AstNativeObjectSurface.Member("XPScriptUIGrid", "AddNewRow", "void", [], [], false, false, false),
        })
        .ToArray();

    internal static IEnumerable<CompilerSymbolDefinition> Catalog => AstNativeObjectSurface.Catalog(
        RuntimeTypes.Keys.ToArray(),
        Members.Where(member => !member.Owner.Equals("XPScriptUI", StringComparison.OrdinalIgnoreCase)),
        LanguageType);
    internal static string? RuntimeType(string name) => RuntimeTypes.GetValueOrDefault(name);
    internal static void Import(SymbolTable symbols)
    {
        AstNativeObjectSurface.Import(symbols, Members, LanguageType);
        foreach (var componentType in ConstructorNames)
            symbols.Declare(new TypeSymbol(componentType, typeof(object), XpTypeSymbol.User(componentType)));
    }
    internal static string ConvertPropertyValue(string owner, string name, string value)
    {
        return owner.Equals("UIForm", StringComparison.OrdinalIgnoreCase) && name is "Width" or "Height" or "Top" or "Left" or "Right" or "Bottom"
            ? $"checked((int)XPScriptRuntime.CLng({value}))" : value;
    }

}
