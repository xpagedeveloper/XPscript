namespace XPScript.Compiler;

public sealed record CompilerSymbolParameter(string Name, string Type);

public sealed record CompilerSymbolDefinition(
    string Name,
    string Kind,
    string Signature,
    IReadOnlyList<CompilerSymbolParameter> Parameters,
    string? ReturnType,
    IReadOnlyList<string> AllowedTargets,
    string DocumentationId,
    bool Deprecated = false)
{
    public bool IsParamArray { get; init; }
}

public static class CompilerSymbolCatalog
{
    // This is the compiler-owned public symbol table used by resolution-facing machine APIs.
    // Diagnostics/candidate lookup must reuse this table rather than maintain an AI-only catalog.
    private static readonly IReadOnlyDictionary<string, CompilerSymbolDefinition> Definitions =
        new[]
        {
            Define("UIEventObject", "class", "UIEventObject", [], null, "api.UIEventObject"),
            Define("UIEventObject.EventId", "property", "UIEventObject.EventId As String", [], "String", "api.UIEventObject.EventId"),
            Define("UIEventObject.EventType", "property", "UIEventObject.EventType As String", [], "String", "api.UIEventObject.EventType"),
            Define("UIEventObject.EventValue", "property", "UIEventObject.EventValue As Variant", [], "Variant", "api.UIEventObject.EventValue"),
            Define("UIEventObject.Values", "property", "UIEventObject.Values As Variant", [], "Variant", "api.UIEventObject.Values"),
            Define("UIEventObject.ValueCount", "property", "UIEventObject.ValueCount As Integer", [], "Integer", "api.UIEventObject.ValueCount"),
            Define("UIEventObject.GetValue", "function", "UIEventObject.GetValue(index As Integer) As String", [new("index", "Integer")], "String", "api.UIEventObject.GetValue"),
            Define("UIComponent", "class", "UIComponent", [], null, "api.UIComponent"),
            Define("UIComponent.Id", "property", "UIComponent.Id As String", [], "String", "api.UIComponent.Id"),
            Define("UIComponent.Type", "property", "UIComponent.Type As String", [], "String", "api.UIComponent.Type"),
            Define("UIComponent.Parent", "property", "UIComponent.Parent As UIComponent", [], "UIComponent", "api.UIComponent.Parent"),
            Define("UIComponent.Position", "property", "UIComponent.Position As UIPosition", [], "UIPosition", "api.UIComponent.Position"),
            Define("UIComponent.Label", "property", "UIComponent.Label As String", [], "String", "api.UIComponent.Label"),
            Define("UIComponent.Enabled", "property", "UIComponent.Enabled As Boolean", [], "Boolean", "api.UIComponent.Enabled"),
            Define("UIComponent.Visible", "property", "UIComponent.Visible As Boolean", [], "Boolean", "api.UIComponent.Visible"),
            Define("UIComponent.Required", "property", "UIComponent.Required As Boolean", [], "Boolean", "api.UIComponent.Required"),
            Define("UIComponent.RegexPattern", "property", "UIComponent.RegexPattern As String", [], "String", "api.UIComponent.RegexPattern"),
            Define("UIComponent.MinLength", "property", "UIComponent.MinLength As Variant", [], "Variant", "api.UIComponent.MinLength"),
            Define("UIComponent.MaxLength", "property", "UIComponent.MaxLength As Variant", [], "Variant", "api.UIComponent.MaxLength"),
            Define("UIComponent.Minimum", "property", "UIComponent.Minimum As Decimal?", [], "Decimal?", "api.UIComponent.Minimum"),
            Define("UIComponent.Maximum", "property", "UIComponent.Maximum As Decimal?", [], "Decimal?", "api.UIComponent.Maximum"),
            Define("UIComponent.OnChange", "property", "UIComponent.OnChange As String", [], "String", "api.UIComponent.OnChange"),
            Define("UIComponent.OnClick", "property", "UIComponent.OnClick As String", [], "String", "api.UIComponent.OnClick"),
            Define("UIComponent.OnDoubleClick", "property", "UIComponent.OnDoubleClick As String", [], "String", "api.UIComponent.OnDoubleClick"),
            Define("UIComponent.OnRightClick", "property", "UIComponent.OnRightClick As String", [], "String", "api.UIComponent.OnRightClick"),
            Define("UIComponent.OnFocus", "property", "UIComponent.OnFocus As String", [], "String", "api.UIComponent.OnFocus"),
            Define("UIComponent.OnBlur", "property", "UIComponent.OnBlur As String", [], "String", "api.UIComponent.OnBlur"),
            Define("UIComponent.OnKeyDown", "property", "UIComponent.OnKeyDown As String", [], "String", "api.UIComponent.OnKeyDown"),
            Define("UIComponent.OnKeyUp", "property", "UIComponent.OnKeyUp As String", [], "String", "api.UIComponent.OnKeyUp"),
            Define("UIFile", "class", "UIFile(name As String)", [new("name", "String")], null, "api.UIFile"),
            Define("UIFile.Accept", "property", "UIFile.Accept As String", [], "String", "api.UIFile.Accept"),
            Define("UIFile.MaxFileBytes", "property", "UIFile.MaxFileBytes As Long", [], "Long", "api.UIFile.MaxFileBytes"),
            Define("UIFile.Multiple", "property", "UIFile.Multiple As Boolean", [], "Boolean", "api.UIFile.Multiple"),
            Define("UIFile.SetFileOptions", "method", "UIFile.SetFileOptions(accept As Variant, maxBytes As Variant, multiple As Variant)", [new("accept", "Variant"), new("maxBytes", "Variant"), new("multiple", "Variant")], null, "api.UIFile.SetFileOptions"),
            Define("UIFile.SetFiles", "method", "UIFile.SetFiles(files As Variant)", [new("files", "Variant")], null, "api.UIFile.SetFiles"),
            Define("UILookup.Source", "property", "UILookup.Source As String", [], "String", "api.UILookup.Source"),
            Define("UILookup.ValueMember", "property", "UILookup.ValueMember As String", [], "String", "api.UILookup.ValueMember"),
            Define("UILookup.LabelMember", "property", "UILookup.LabelMember As String", [], "String", "api.UILookup.LabelMember"),
            Define("UIAutoComplete.Source", "property", "UIAutoComplete.Source As String", [], "String", "api.UIAutoComplete.Source"),
            Define("UIAutoComplete.ValueMember", "property", "UIAutoComplete.ValueMember As String", [], "String", "api.UIAutoComplete.ValueMember"),
            Define("UIAutoComplete.LabelMember", "property", "UIAutoComplete.LabelMember As String", [], "String", "api.UIAutoComplete.LabelMember"),
            Define("UILookup.OnSearch", "property", "UILookup.OnSearch As String", [], "String", "api.UILookup.OnSearch"),
            Define("UIAutoComplete.OnSearch", "property", "UIAutoComplete.OnSearch As String", [], "String", "api.UIAutoComplete.OnSearch"),
            Define("UIForm", "class", "UIForm(title As String)", [new("title", "String")], null, "api.UIForm"),
            Define("UIForm.OnRightClick", "property", "UIForm.OnRightClick As String", [], "String", "api.UIForm.OnRightClick"),
            Define("UIForm.SetOnRightClick", "method", "UIForm.SetOnRightClick(handlerName As Variant)", [new("handlerName", "Variant")], "Void", "api.UIForm.OnRightClick"),
            Define("UIForm.GetField", "method", "UIForm.GetField(name As Variant) As UIComponent", [new("name", "Variant")], "UIComponent", "api.UIForm.GetField"),
            Define("UIForm.GetComponentById", "method", "UIForm.GetComponentById(id As Variant) As UIComponent", [new("id", "Variant")], "UIComponent", "api.UIForm.GetComponentById"),
            Define("UIForm.GetComponentsByType", "method", "UIForm.GetComponentsByType(type As Variant) As Variant", [new("type", "Variant")], "Variant", "api.UIForm.GetComponentsByType"),
            Define("UIForm.AddTabContainer", "method", "UIForm.AddTabContainer(name As Variant) As UITabContainer", [new("name", "Variant")], "UITabContainer", "api.UIForm.AddTabContainer"),
            Define("UITabContainer", "class", "UITabContainer", [], null, "api.UITabContainer"),
            Define("UITabContainer.TabPlacement", "property", "UITabContainer.TabPlacement As String", [], "String", "api.UITabContainer.TabPlacement"),
            Define("UITabContainer.VisibleTab", "property", "UITabContainer.VisibleTab As String", [], "String", "api.UITabContainer.VisibleTab"),
            Define("UITabContainer.SetVisibleTab", "method", "UITabContainer.SetVisibleTab(name As Variant)", [new("name", "Variant")], null, "api.UITabContainer.SetVisibleTab"),
            Define("UITabContainer.AddTab", "method", "UITabContainer.AddTab(name As Variant, label As Variant) As UIFormTab", [new("name", "Variant"), new("label", "Variant")], "UIFormTab", "api.UITabContainer.AddTab"),
            Define("UIFormTab", "class", "UIFormTab", [], null, "api.UIFormTab"),
            Define("UIFormTab.Background", "property", "UIFormTab.Background As String", [], "String", "api.UIFormTab.Background"),
            Define("UIFormTab.FontColor", "property", "UIFormTab.FontColor As String", [], "String", "api.UIFormTab.FontColor"),
            Define("UIFormTab.Font", "property", "UIFormTab.Font As String", [], "String", "api.UIFormTab.Font"),
            Define("UIFormTab.FontSize", "property", "UIFormTab.FontSize As Double", [], "Double", "api.UIFormTab.FontSize"),
            Define("UIFormTab.Bold", "property", "UIFormTab.Bold As Boolean", [], "Boolean", "api.UIFormTab.Bold"),
            Define("UIFormTab.SelectedBackground", "property", "UIFormTab.SelectedBackground As String", [], "String", "api.UIFormTab.SelectedBackground"),
            Define("UIFormTab.SelectedFontColor", "property", "UIFormTab.SelectedFontColor As String", [], "String", "api.UIFormTab.SelectedFontColor"),
            Define("UIFormTab.SelectedFont", "property", "UIFormTab.SelectedFont As String", [], "String", "api.UIFormTab.SelectedFont"),
            Define("UIFormTab.SelectedFontSize", "property", "UIFormTab.SelectedFontSize As Double", [], "Double", "api.UIFormTab.SelectedFontSize"),
            Define("UIFormTab.SelectedBold", "property", "UIFormTab.SelectedBold As Boolean", [], "Boolean", "api.UIFormTab.SelectedBold"),
            Define("UIText", "class", "UIText(name As String)", [new("name", "String")], null, "api.UIText"),
            Define("UITextArea", "class", "UITextArea(name As String)", [new("name", "String")], null, "api.UITextArea"),
            Define("UINumber", "class", "UINumber(name As String)", [new("name", "String")], null, "api.UINumber"),
            Define("UICheckBox", "class", "UICheckBox(name As String)", [new("name", "String")], null, "api.UICheckBox"),
            Define("UIRadioButton", "class", "UIRadioButton(name As String)", [new("name", "String")], null, "api.UIRadioButton"),
            Define("UISwitch", "class", "UISwitch(name As String)", [new("name", "String")], null, "api.UISwitch"),
            Define("UIDate", "class", "UIDate(name As String)", [new("name", "String")], null, "api.UIDate"),
            Define("UIDateTime", "class", "UIDateTime(name As String)", [new("name", "String")], null, "api.UIDateTime"),
            Define("UITime", "class", "UITime(name As String)", [new("name", "String")], null, "api.UITime"),
            Define("UIMonth", "class", "UIMonth(name As String)", [new("name", "String")], null, "api.UIMonth"),
            Define("UIColor", "class", "UIColor(name As String)", [new("name", "String")], null, "api.UIColor"),
            Define("UIEmail", "class", "UIEmail(name As String)", [new("name", "String")], null, "api.UIEmail"),
            Define("UIUrl", "class", "UIUrl(name As String)", [new("name", "String")], null, "api.UIUrl"),
            Define("UIPassword", "class", "UIPassword(name As String)", [new("name", "String")], null, "api.UIPassword"),
            Define("UIComboBox", "class", "UIComboBox(name As String)", [new("name", "String")], null, "api.UIComboBox"),
            Define("UIListBox", "class", "UIListBox(name As String)", [new("name", "String")], null, "api.UIListBox"),
            Define("UIListView", "class", "UIListView(name As String)", [new("name", "String")], null, "api.UIListView"),
            Define("UIListView.SetColumnLabel", "method", "UIListView.SetColumnLabel(name As Variant, label As Variant)", [new("name", "Variant"), new("label", "Variant")], null, "api.UIListView.SetColumnLabel"),
            Define("UIListView.SetColumnWidth", "method", "UIListView.SetColumnWidth(name As Variant, width As Variant)", [new("name", "Variant"), new("width", "Variant")], null, "api.UIListView.SetColumnWidth"),
            Define("UIListView.SetSortable", "method", "UIListView.SetSortable(value As Variant)", [new("value", "Variant")], null, "api.UIListView.SetSortable"),
            Define("UIListView.SetFilterEnabled", "method", "UIListView.SetFilterEnabled(value As Variant)", [new("value", "Variant")], null, "api.UIListView.SetFilterEnabled"),
            Define("UIListView.GetRowValueString", "method", "UIListView.GetRowValueString(index As Variant, fieldName As Variant) As String", [new("index", "Variant"), new("fieldName", "Variant")], "String", "api.UIListView.GetRowValueString"),
            Define("UIListView.GetSelectedValueString", "method", "UIListView.GetSelectedValueString(fieldName As Variant) As String", [new("fieldName", "Variant")], "String", "api.UIListView.GetSelectedValueString"),
            Define("UIListView.ClearSelection", "method", "UIListView.ClearSelection()", [], null, "api.UIListView.ClearSelection"),
            Define("UIListView.RemoveSelectedRow", "method", "UIListView.RemoveSelectedRow()", [], null, "api.UIListView.RemoveSelectedRow"),
            Define("UIListView.Data", "property", "UIListView.Data As Variant", [], "Variant", "api.UIListView.Data"),
            Define("UIListView.MultiSelect", "property", "UIListView.MultiSelect As Boolean", [], "Boolean", "api.UIListView.MultiSelect"),
            Define("UIListView.RowCount", "property", "UIListView.RowCount As Integer", [], "Integer", "api.UIListView.RowCount"),
            Define("UIListView.ColumnCount", "property", "UIListView.ColumnCount As Integer", [], "Integer", "api.UIListView.ColumnCount"),
            Define("UIListView.SelectedCount", "property", "UIListView.SelectedCount As Integer", [], "Integer", "api.UIListView.SelectedCount"),
            Define("UIListView.OnClick", "property", "UIListView.OnClick As String", [], "String", "api.UIListView.OnClick"),
            Define("UIListView.OnDoubleClick", "property", "UIListView.OnDoubleClick As String", [], "String", "api.UIListView.OnDoubleClick"),
            Define("UIListView.OnRightClick", "property", "UIListView.OnRightClick As String", [], "String", "api.UIListView.OnRightClick"),
            Define("UIListView.AddColumn", "method", "UIListView.AddColumn(name As Variant, label As Variant)", [new("name", "Variant"), new("label", "Variant")], null, "api.UIListView.AddColumn"),
            Define("UIListView.AddColumn", "method", "UIListView.AddColumn(name As Variant, label As Variant, width As Variant)", [new("name", "Variant"), new("label", "Variant"), new("width", "Variant")], null, "api.UIListView.AddColumn"),
            Define("UIListView.SelectRow", "method", "UIListView.SelectRow(index As Variant)", [new("index", "Variant")], null, "api.UIListView.SelectRow"),
            Define("UIListView.GetSelectedKey", "method", "UIListView.GetSelectedKey() As String", [], "String", "api.UIListView.GetSelectedKey"),
            Define("UIListView.Data", "property", "UIListView.Data As Variant", [], "Variant", "api.UIListView.Data"),
            Define("UIListView.MultiSelect", "property", "UIListView.MultiSelect As Boolean", [], "Boolean", "api.UIListView.MultiSelect"),
            Define("UIListView.RowCount", "property", "UIListView.RowCount As Integer", [], "Integer", "api.UIListView.RowCount"),
            Define("UIListView.ColumnCount", "property", "UIListView.ColumnCount As Integer", [], "Integer", "api.UIListView.ColumnCount"),
            Define("UIListView.SelectedCount", "property", "UIListView.SelectedCount As Integer", [], "Integer", "api.UIListView.SelectedCount"),
            Define("UIListView.OnClick", "property", "UIListView.OnClick As String", [], "String", "api.UIListView.OnClick"),
            Define("UIListView.OnDoubleClick", "property", "UIListView.OnDoubleClick As String", [], "String", "api.UIListView.OnDoubleClick"),
            Define("UIListView.OnRightClick", "property", "UIListView.OnRightClick As String", [], "String", "api.UIListView.OnRightClick"),
            Define("UIListView.AddColumn", "method", "UIListView.AddColumn(name As Variant, label As Variant)", [new("name", "Variant"), new("label", "Variant")], null, "api.UIListView.AddColumn"),
            Define("UIListView.AddColumn", "method", "UIListView.AddColumn(name As Variant, label As Variant, width As Variant)", [new("name", "Variant"), new("label", "Variant"), new("width", "Variant")], null, "api.UIListView.AddColumn"),
            Define("UIListView.SelectRow", "method", "UIListView.SelectRow(index As Variant)", [new("index", "Variant")], null, "api.UIListView.SelectRow"),
            Define("UIListView.GetSelectedKey", "method", "UIListView.GetSelectedKey() As String", [], "String", "api.UIListView.GetSelectedKey"),
            Define("UIImage", "class", "UIImage(name As String)", [new("name", "String")], null, "api.UIImage"),
            Define("UIWebView", "class", "UIWebView(name As String)", [new("name", "String")], null, "api.UIWebView"),
            Define("UIGrid", "class", "UIGrid(name As String)", [new("name", "String")], null, "api.UIGrid"),
            Define("UIButton", "class", "UIButton(name As String)", [new("name", "String")], null, "api.UIButton"),
            Define("UIComponent.Name", "property", "UIComponent.Name As String", [], "String", "api.UIComponent.Name"),
            Define("UIText.Password", "property", "UIText.Password As Boolean", [], "Boolean", "api.UIText.Password"),
            Define("UICheckBox.Checked", "property", "UICheckBox.Checked As Boolean", [], "Boolean", "api.UICheckBox.Checked"),
            Define("UIComponent.OnChange", "property", "UIComponent.OnChange As String", [], "String", "api.UIComponent.OnChange"),
            Define("UIComponent.OnClick", "property", "UIComponent.OnClick As String", [], "String", "api.UIComponent.OnClick"),
            Define("UIComponent.OnDoubleClick", "property", "UIComponent.OnDoubleClick As String", [], "String", "api.UIComponent.OnDoubleClick"),
            Define("UIComponent.OnRightClick", "property", "UIComponent.OnRightClick As String", [], "String", "api.UIComponent.OnRightClick"),
            Define("UIComponent.OnFocus", "property", "UIComponent.OnFocus As String", [], "String", "api.UIComponent.OnFocus"),
            Define("UIComponent.OnBlur", "property", "UIComponent.OnBlur As String", [], "String", "api.UIComponent.OnBlur"),
            Define("UIComponent.OnKeyDown", "property", "UIComponent.OnKeyDown As String", [], "String", "api.UIComponent.OnKeyDown"),
            Define("UIComponent.OnKeyUp", "property", "UIComponent.OnKeyUp As String", [], "String", "api.UIComponent.OnKeyUp"),
            Define("UICheckBox.Checked", "property", "UICheckBox.Checked As Boolean", [], "Boolean", "api.UICheckBox.Checked"),
            Define("UIButton.Label", "property", "UIButton.Label As String", [], "String", "api.UIButton.Label"),
            Define("UIButton.Handler", "property", "UIButton.Handler As String", [], "String", "api.UIButton.Handler"),
            Define("UIForm.Add", "method", "UIForm.Add(component As Variant) As Boolean", [new("component", "Variant")], "Boolean", "api.UIForm.Add"),
            Define("UIForm.AddGrid", "method", "UIForm.AddGrid(name As Variant, columns As Variant) As UIGrid", [new("name", "Variant"), new("columns", "Variant")], "UIGrid", "api.UIForm.AddGrid"),
            Define("UIForm.Insert", "method", "UIForm.Insert(existingId As Variant, component As Variant) As Boolean", [new("existingId", "Variant"), new("component", "Variant")], "Boolean", "api.UIForm.Insert"),
            Define("UIGrid.Add", "method", "UIGrid.Add(component As Variant) As Boolean", [new("component", "Variant")], "Boolean", "api.UIGrid.Add"),
            Define("UIScrollView.Add", "method", "UIScrollView.Add(component As Variant) As Boolean", [new("component", "Variant")], "Boolean", "api.UIScrollView.Add"),
            Define("UIScrollView.Insert", "method", "UIScrollView.Insert(existingId As Variant, component As Variant) As Boolean", [new("existingId", "Variant"), new("component", "Variant")], "Boolean", "api.UIScrollView.Insert"),
            Define("UIForm.GetButton", "method", "UIForm.GetButton(name As Variant) As UIButton", [new("name", "Variant")], "UIButton", "api.UIForm.GetButton"),
            Define("UIButton.OnClick", "property", "UIButton.OnClick As String", [], "String", "api.UIButton.OnClick"),
            Define("UIButton.OnDoubleClick", "property", "UIButton.OnDoubleClick As String", [], "String", "api.UIButton.OnDoubleClick"),
            Define("UIButton.OnRightClick", "property", "UIButton.OnRightClick As String", [], "String", "api.UIButton.OnRightClick"),
            Define("UIButton.OnFocus", "property", "UIButton.OnFocus As String", [], "String", "api.UIButton.OnFocus"),
            Define("UIButton.OnBlur", "property", "UIButton.OnBlur As String", [], "String", "api.UIButton.OnBlur"),
            Define("UIButton.OnKeyDown", "property", "UIButton.OnKeyDown As String", [], "String", "api.UIButton.OnKeyDown"),
            Define("UIButton.OnKeyUp", "property", "UIButton.OnKeyUp As String", [], "String", "api.UIButton.OnKeyUp"),
            Define("UIText.OnClick", "property", "UIText.OnClick As String", [], "String", "api.UIText.OnClick"),
            Define("UIText.OnDoubleClick", "property", "UIText.OnDoubleClick As String", [], "String", "api.UIText.OnDoubleClick"),
            Define("UIText.OnRightClick", "property", "UIText.OnRightClick As String", [], "String", "api.UIText.OnRightClick"),
            Define("UIText.OnFocus", "property", "UIText.OnFocus As String", [], "String", "api.UIText.OnFocus"),
            Define("UIText.OnBlur", "property", "UIText.OnBlur As String", [], "String", "api.UIText.OnBlur"),
            Define("UIText.OnChange", "property", "UIText.OnChange As String", [], "String", "api.UIText.OnChange"),
            Define("UIText.OnKeyDown", "property", "UIText.OnKeyDown As String", [], "String", "api.UIText.OnKeyDown"),
            Define("UIText.OnKeyUp", "property", "UIText.OnKeyUp As String", [], "String", "api.UIText.OnKeyUp"),
            Define("UIPosition", "class", "UIPosition", [], null, "api.UIPosition"),
            Define("UIPosition.Row", "property", "UIPosition.Row As Integer", [], "Integer", "api.UIPosition.Row"),
            Define("UIPosition.Column", "property", "UIPosition.Column As Integer", [], "Integer", "api.UIPosition.Column"),
            Define("UIPosition.ColumnSpan", "property", "UIPosition.ColumnSpan As Integer", [], "Integer", "api.UIPosition.ColumnSpan"),
            Define("UIPosition.RowSpan", "property", "UIPosition.RowSpan As Integer", [], "Integer", "api.UIPosition.RowSpan"),
            Define("UIButton.Position", "property", "UIButton.Position As UIPosition", [], "UIPosition", "api.UIButton.Position"),
            Define("UIButton.Style", "property", "UIButton.Style As String", [], "String", "api.UIButton.Style"),
            Define("UIButton.Icon", "property", "UIButton.Icon As String", [], "String", "api.UIButton.Icon"),
            Define("UIButton.Image", "property", "UIButton.Image As String", [], "String", "api.UIButton.Image"),
            Define("UIEventObject.Form", "property", "UIEventObject.Form As Variant", [], "Variant", "api.UIEventObject.Form"),
            Define("JsonParse", "function", "JsonParse(value As Variant) As Variant", [new("value", "Variant")], "Variant", "api.JsonParse"),
            Define("JsonStringify", "function", "JsonStringify(value As Variant) As String", [new("value", "Variant")], "String", "api.JsonStringify"),
            Define("JsonEncode", "function", "JsonEncode(value As Variant) As String", [new("value", "Variant")], "String", "api.JsonEncode"),
            Define("JsonDecode", "function", "JsonDecode(value As Variant) As Variant", [new("value", "Variant")], "Variant", "api.JsonDecode"),
            Define("XPJsonSchema", "class", "XPJsonSchema", [], null, "api.XPJsonSchema"),
            Define("XPJsonSchema.Parse", "method", "XPJsonSchema.Parse(text As String) As XPJsonSchema",
                [new("text", "String")], "XPJsonSchema", "api.XPJsonSchema.Parse"),
            Define("XPJsonSchema.FromJson", "method", "XPJsonSchema.FromJson(value As Variant) As XPJsonSchema",
                [new("value", "Variant")], "XPJsonSchema", "api.XPJsonSchema.FromJson"),
            Define("XPJsonSchema.Type", "property", "XPJsonSchema.Type As String", [], "String", "api.XPJsonSchema.Type"),
            Define("XPJsonSchema.Title", "property", "XPJsonSchema.Title As String", [], "String", "api.XPJsonSchema.Title"),
            Define("XPJsonSchema.Description", "property", "XPJsonSchema.Description As String", [], "String", "api.XPJsonSchema.Description"),
            Define("XPJsonSchema.AdditionalProperties", "property", "XPJsonSchema.AdditionalProperties As Boolean", [], "Boolean", "api.XPJsonSchema.AdditionalProperties"),
            Define("XPJsonSchema.Set", "method", "XPJsonSchema.Set(name As String, value As Variant) As XPJsonSchema", [new("name", "String"), new("value", "Variant")], "XPJsonSchema", "api.XPJsonSchema.Set"),
            Define("XPJsonSchema.AddInteger", "method", "XPJsonSchema.AddInteger(name As String, required As Boolean) As XPJsonSchema", [new("name", "String"), new("required", "Boolean")], "XPJsonSchema", "api.XPJsonSchema.AddInteger"),
            Define("XPJsonSchema.AddBoolean", "method", "XPJsonSchema.AddBoolean(name As String, required As Boolean) As XPJsonSchema", [new("name", "String"), new("required", "Boolean")], "XPJsonSchema", "api.XPJsonSchema.AddBoolean"),
            Define("XPJsonSchema.AddString", "method", "XPJsonSchema.AddString(name As String, required As Boolean)", [new("name", "String"), new("required", "Boolean")], "XPJsonSchema", "api.XPJsonSchema.AddString"),
            Define("XPJsonSchema.AddProperty", "method", "XPJsonSchema.AddProperty(name As String, schema As Variant, required As Boolean) As XPJsonSchema", [new("name", "String"), new("schema", "Variant"), new("required", "Boolean")], "XPJsonSchema", "api.XPJsonSchema.AddProperty"),
            Define("XPJsonSchema.AddJson", "method", "XPJsonSchema.AddJson(name As String, value As Variant, required As Boolean) As XPJsonSchema", [new("name", "String"), new("value", "Variant"), new("required", "Boolean")], "XPJsonSchema", "api.XPJsonSchema.AddJson"),
            Define("XPJsonSchema.AddNumber", "method", "XPJsonSchema.AddNumber(name As String, required As Boolean) As XPJsonSchema", [new("name", "String"), new("required", "Boolean")], "XPJsonSchema", "api.XPJsonSchema.AddNumber"),
            Define("XPJsonSchema.AddObject", "method", "XPJsonSchema.AddObject(name As String, required As Boolean) As XPJsonSchema", [new("name", "String"), new("required", "Boolean")], "XPJsonSchema", "api.XPJsonSchema.AddObject"),
            Define("XPJsonSchema.AddArray", "method", "XPJsonSchema.AddArray(name As String, itemSchema As Variant, required As Boolean) As XPJsonSchema", [new("name", "String"), new("itemSchema", "Variant"), new("required", "Boolean")], "XPJsonSchema", "api.XPJsonSchema.AddArray"),
            Define("XPJsonSchema.Require", "method", "XPJsonSchema.Require(name As String) As XPJsonSchema", [new("name", "String")], "XPJsonSchema", "api.XPJsonSchema.Require"),
            Define("XPJsonSchema.ToString", "method", "XPJsonSchema.ToString() As String", [], "String", "api.XPJsonSchema.ToString"),
            Define("XPJsonSchema.Validate", "method", "XPJsonSchema.Validate(json As Variant) As XPJsonValidationResult",
                [new("json", "Variant")], "XPJsonValidationResult", "api.XPJsonSchema.Validate"),
            Define("XPJsonSchema.IsValid", "method", "XPJsonSchema.IsValid(json As Variant) As Boolean",
                [new("json", "Variant")], "Boolean", "api.XPJsonSchema.IsValid"),
            Define("UIForm.SetValidationSchema", "method", "UIForm.SetValidationSchema(schema As XPJsonSchema)",
                [new("schema", "XPJsonSchema")], null, "api.UIForm.SetValidationSchema"),
            Define("UIForm.ValidateData", "method", "UIForm.ValidateData() As XPJsonValidationResult",
                [], "XPJsonValidationResult", "api.UIForm.ValidateData"),
            Define("XPHttpClient", "class", "XPHttpClient", [], null, "api.XPHttpClient"),
            Define("XPHttpClient.Get", "method", "XPHttpClient.Get(url As String) As XPHttpResponse",
                [new("url", "String")], "XPHttpResponse", "api.XPHttpClient.Get"),
            Define("XPHttpClient.Post", "method", "XPHttpClient.Post(url As String, body As Variant, contentType As String)",
                [new("url", "String"), new("body", "Variant"), new("contentType", "String")], "XPHttpResponse", "api.XPHttpClient.Post"),
            Define("XPHttpClient.Put", "method", "XPHttpClient.Put(url As String, body As Variant, contentType As String)",
                [new("url", "String"), new("body", "Variant"), new("contentType", "String")], "XPHttpResponse", "api.XPHttpClient.Put"),
            Define("XPHttpClient.Patch", "method", "XPHttpClient.Patch(url As String, body As Variant, contentType As String)",
                [new("url", "String"), new("body", "Variant"), new("contentType", "String")], "XPHttpResponse", "api.XPHttpClient.Patch"),
            Define("XPHttpClient.Delete", "method", "XPHttpClient.Delete(url As String) As XPHttpResponse",
                [new("url", "String")], "XPHttpResponse", "api.XPHttpClient.Delete"),
            Define("XPHttpClient.SetHeader", "method", "XPHttpClient.SetHeader(name As String, value As String)",
                [new("name", "String"), new("value", "String")], null, "api.XPHttpClient.SetHeader"),
            Define("XPHttpClient.RemoveHeader", "method", "XPHttpClient.RemoveHeader(name As String)",
                [new("name", "String")], null, "api.XPHttpClient.RemoveHeader"),
            Define("XPHttpClient.ClearHeaders", "method", "XPHttpClient.ClearHeaders()", [], null, "api.XPHttpClient.ClearHeaders"),
            Define("XPHttpClient.Dispose", "method", "XPHttpClient.Dispose()", [], null, "api.XPHttpClient.Dispose"),
            Define("XPHttpClient.BasicAuthorization", "method", "XPHttpClient.BasicAuthorization(username As String, password As String) As String",
                [new("username", "String"), new("password", "String")], "String", "api.XPHttpClient.BasicAuthorization"),
            Define("XPHttpClient.EncodePath", "method", "XPHttpClient.EncodePath(value As String) As String",
                [new("value", "String")], "String", "api.XPHttpClient.EncodePath"),
            Define("XPHttpClient.Timeout", "method", "XPHttpClient.Timeout As Double", [], "Double", "api.XPHttpClient.Timeout"),
            Define("XPHttpRequest", "class", "XPHttpRequest", [], null, "api.XPHttpRequest"),
            Define("XPHttpRequest.Method", "method", "XPHttpRequest.Method As String", [], "String", "api.XPHttpRequest.Method"),
            Define("XPHttpRequest.Url", "method", "XPHttpRequest.Url As String", [], "String", "api.XPHttpRequest.Url"),
            Define("XPHttpRequest.Body", "method", "XPHttpRequest.Body As Variant", [], "Variant", "api.XPHttpRequest.Body"),
            Define("XPHttpResponse", "class", "XPHttpResponse", [], null, "api.XPHttpResponse"),
            Define("XPHttpResponse.StatusCode", "method", "XPHttpResponse.StatusCode As Integer", [], "Integer", "api.XPHttpResponse.StatusCode"),
            Define("XPHttpResponse.StatusText", "method", "XPHttpResponse.StatusText As String", [], "String", "api.XPHttpResponse.StatusText"),
            Define("XPHttpResponse.Body", "method", "XPHttpResponse.Body As String", [], "String", "api.XPHttpResponse.Body"),
            Define("XPHttpResponse.BodyLength", "method", "XPHttpResponse.BodyLength As Long", [], "Long", "api.XPHttpResponse.BodyLength"),
            Define("XPHttpResponse.ContentType", "method", "XPHttpResponse.ContentType As String", [], "String", "api.XPHttpResponse.ContentType"),
            Define("XPHttpResponse.IsSuccess", "method", "XPHttpResponse.IsSuccess As Boolean", [], "Boolean", "api.XPHttpResponse.IsSuccess"),
            Define("XPHttpResponse.Json", "method", "XPHttpResponse.Json() As XPJsonDocument", [], "XPJsonDocument", "api.XPHttpResponse.Json"),
            Define("XPHttpResponse.SaveBodyToFile", "method", "XPHttpResponse.SaveBodyToFile(path As String)",
                [new("path", "String")], null, "api.XPHttpResponse.SaveBodyToFile"),
            Define("XPJsonDocument", "class", "XPJsonDocument", [], null, "api.XPJsonDocument"),
            Define("XPJsonDocument.Parse", "method", "XPJsonDocument.Parse(text As String) As XPJsonDocument", [new("text", "String")], "XPJsonDocument", "api.XPJsonDocument.Parse"),
            Define("XPJsonDocument.Stringify", "method", "XPJsonDocument.Stringify() As String", [], "String", "api.XPJsonDocument.Stringify"),
            Define("XPJsonDocument.Size", "property", "XPJsonDocument.Size As Integer", [], "Integer", "api.XPJsonDocument.Size"),
            Define("XPJsonDocument.SizeBytes", "method", "XPJsonDocument.SizeBytes() As Long", [], "Long", "api.XPJsonDocument.SizeBytes"),
            Define("XPJsonDocument.Root", "method", "XPJsonDocument.Root As XPJsonElement", [], "XPJsonElement", "api.XPJsonDocument.Root"),
            Define("XPJsonElement.AsObject", "method", "XPJsonElement.AsObject() As XPJsonObject", [], "XPJsonObject", "api.XPJsonElement.AsObject"),
            Define("XPJsonElement.AsArray", "method", "XPJsonElement.AsArray() As XPJsonArray", [], "XPJsonArray", "api.XPJsonElement.AsArray"),
            Define("XPJsonElement.Get", "method", "XPJsonElement.Get(name As String) As Variant", [new("name", "String")], "Variant", "api.XPJsonElement.Get"),
            Define("XPJsonObject.Stringify", "method", "XPJsonObject.Stringify() As String", [], "String", "api.XPJsonObject.Stringify"),
            Define("XPJsonArray.Stringify", "method", "XPJsonArray.Stringify() As String", [], "String", "api.XPJsonArray.Stringify"),
            Define("XPJsonDocument.ToObject", "method", "XPJsonDocument.ToObject(contract As Variant) As Variant", [new("contract", "Variant")], "Variant", "api.XPJsonDocument.ToObject"),
            Define("XPJsonObject.ToObject", "method", "XPJsonObject.ToObject(contract As Variant) As Variant", [new("contract", "Variant")], "Variant", "api.XPJsonObject.ToObject"),
            Define("XPJsonArray.ToObject", "method", "XPJsonArray.ToObject(contract As Variant) As Variant", [new("contract", "Variant")], "Variant", "api.XPJsonArray.ToObject"),
            Define("XPJsonElement.ToObject", "method", "XPJsonElement.ToObject(contract As Variant) As Variant", [new("contract", "Variant")], "Variant", "api.XPJsonElement.ToObject"),
            Define("XPJsonObject", "class", "XPJsonObject", [], null, "api.XPJsonObject"),
            Define("XPJsonObject.Get", "method", "XPJsonObject.Get(name As String) As Variant", [new("name", "String")], "Variant", "api.XPJsonObject.Get"),
            Define("XPJsonObject.Set", "method", "XPJsonObject.Set(name As String, value As Variant)", [new("name", "String"), new("value", "Variant")], null, "api.XPJsonObject.Set"),
            Define("XPJsonObject.SetArray", "method", "XPJsonObject.SetArray(name As String, value As XPJsonArray)", [new("name", "String"), new("value", "XPJsonArray")], null, "api.XPJsonObject.SetArray"),
            Define("XPJsonObject.Remove", "method", "XPJsonObject.Remove(name As String)", [new("name", "String")], null, "api.XPJsonObject.Remove"),
            Define("XPJsonObject.Contains", "method", "XPJsonObject.Contains(name As String) As Boolean", [new("name", "String")], "Boolean", "api.XPJsonObject.Contains"),
            Define("XPJsonObject.Count", "method", "XPJsonObject.Count As Integer", [], "Integer", "api.XPJsonObject.Count"),
            Define("XPJsonObject.Size", "property", "XPJsonObject.Size As Integer", [], "Integer", "api.XPJsonObject.Size"),
            Define("XPJsonObject.SizeBytes", "method", "XPJsonObject.SizeBytes() As Long", [], "Long", "api.XPJsonObject.SizeBytes"),
            Define("XPJsonObject.GetElementByName", "method", "XPJsonObject.GetElementByName(name As String) As XPJsonElement", [new("name", "String")], "XPJsonElement", "api.XPJsonObject.GetElementByName"),
            Define("XPJsonObject.GetFirstElement", "method", "XPJsonObject.GetFirstElement() As XPJsonElement", [], "XPJsonElement", "api.XPJsonObject.GetFirstElement"),
            Define("XPJsonObject.GetNextElement", "method", "XPJsonObject.GetNextElement() As XPJsonElement", [], "XPJsonElement", "api.XPJsonObject.GetNextElement"),
            Define("XPJsonObject.GetNthElement", "method", "XPJsonObject.GetNthElement(index As Integer, Optional suppressErrors As Variant = True) As XPJsonElement", [new("index", "Integer"), new("suppressErrors", "Variant")], "XPJsonElement", "api.XPJsonObject.GetNthElement"),
            Define("XPJsonObject.AppendElement", "method", "XPJsonObject.AppendElement(value As Variant, name As String) As XPJsonElement", [new("value", "Variant"), new("name", "String")], "XPJsonElement", "api.XPJsonObject.AppendElement"),
            Define("XPJsonObject.AppendArray", "method", "XPJsonObject.AppendArray(name As String) As XPJsonArray", [new("name", "String")], "XPJsonArray", "api.XPJsonObject.AppendArray"),
            Define("XPJsonObject.AppendObject", "method", "XPJsonObject.AppendObject(name As String) As XPJsonObject", [new("name", "String")], "XPJsonObject", "api.XPJsonObject.AppendObject"),
            Define("XPJsonObject.Copy", "method", "XPJsonObject.Copy(source As XPJsonObject)", [new("source", "XPJsonObject")], null, "api.XPJsonObject.Copy"),
            Define("XPJsonArray", "class", "XPJsonArray", [], null, "api.XPJsonArray"),
            Define("XPJsonArray.Add", "method", "XPJsonArray.Add(value As Variant)", [new("value", "Variant")], null, "api.XPJsonArray.Add"),
            Define("XPJsonArray.Get", "method", "XPJsonArray.Get(index As Integer) As Variant", [new("index", "Integer")], "Variant", "api.XPJsonArray.Get"),
            Define("XPJsonArray.Set", "method", "XPJsonArray.Set(index As Integer, value As Variant)", [new("index", "Integer"), new("value", "Variant")], null, "api.XPJsonArray.Set"),
            Define("XPJsonArray.RemoveAt", "method", "XPJsonArray.RemoveAt(index As Integer)", [new("index", "Integer")], null, "api.XPJsonArray.RemoveAt"),
            Define("XPJsonArray.Count", "method", "XPJsonArray.Count As Integer", [], "Integer", "api.XPJsonArray.Count"),
            Define("XPJsonArray.Size", "property", "XPJsonArray.Size As Integer", [], "Integer", "api.XPJsonArray.Size"),
            Define("XPJsonArray.SizeBytes", "method", "XPJsonArray.SizeBytes() As Long", [], "Long", "api.XPJsonArray.SizeBytes"),
            Define("XPJsonArray.GetFirstElement", "method", "XPJsonArray.GetFirstElement() As XPJsonElement", [], "XPJsonElement", "api.XPJsonArray.GetFirstElement"),
            Define("XPJsonArray.GetNextElement", "method", "XPJsonArray.GetNextElement() As XPJsonElement", [], "XPJsonElement", "api.XPJsonArray.GetNextElement"),
            Define("XPJsonArray.GetNthElement", "method", "XPJsonArray.GetNthElement(index As Integer, Optional suppressErrors As Variant = True) As XPJsonElement", [new("index", "Integer"), new("suppressErrors", "Variant")], "XPJsonElement", "api.XPJsonArray.GetNthElement"),
            Define("XPJsonArray.AppendElement", "method", "XPJsonArray.AppendElement(value As Variant) As XPJsonElement", [new("value", "Variant")], "XPJsonElement", "api.XPJsonArray.AppendElement"),
            Define("XPJsonArray.AppendArray", "method", "XPJsonArray.AppendArray() As XPJsonArray", [], "XPJsonArray", "api.XPJsonArray.AppendArray"),
            Define("XPJsonArray.AppendObject", "method", "XPJsonArray.AppendObject() As XPJsonObject", [], "XPJsonObject", "api.XPJsonArray.AppendObject"),
            Define("XPJsonArray.Copy", "method", "XPJsonArray.Copy(source As XPJsonArray)", [new("source", "XPJsonArray")], null, "api.XPJsonArray.Copy"),
            Define("XPJsonElement", "class", "XPJsonElement", [], null, "api.XPJsonElement"),
            Define("XPJsonElement.Type", "method", "XPJsonElement.Type As String", [], "String", "api.XPJsonElement.Type"),
            Define("XPJsonElement.Name", "method", "XPJsonElement.Name As String", [], "String", "api.XPJsonElement.Name"),
            Define("XPJsonElement.Value", "method", "XPJsonElement.Value As Variant", [], "Variant", "api.XPJsonElement.Value"),
            Define("XPJsonElement.Size", "property", "XPJsonElement.Size As Integer", [], "Integer", "api.XPJsonElement.Size"),
            Define("XPJsonElement.SizeBytes", "method", "XPJsonElement.SizeBytes() As Long", [], "Long", "api.XPJsonElement.SizeBytes"),
            Define("XPJsonElement.Copy", "method", "XPJsonElement.Copy(source As XPJsonElement)", [new("source", "XPJsonElement")], null, "api.XPJsonElement.Copy"),
            Define("XPJsonNavigator", "class", "XPJsonNavigator", [], null, "api.XPJsonNavigator"),
            Define("XPJsonNavigator.GetElementByName", "method", "XPJsonNavigator.GetElementByName(name As String) As XPJsonElement", [new("name", "String")], "XPJsonElement", "api.XPJsonNavigator.GetElementByName"),
            Define("XPJsonNavigator.GetElementByPointer", "method", "XPJsonNavigator.GetElementByPointer(pointer As String) As XPJsonElement", [new("pointer", "String")], "XPJsonElement", "api.XPJsonNavigator.GetElementByPointer"),
            Define("XPJsonNavigator.GetFirstElement", "method", "XPJsonNavigator.GetFirstElement() As XPJsonElement", [], "XPJsonElement", "api.XPJsonNavigator.GetFirstElement"),
            Define("XPJsonNavigator.GetNextElement", "method", "XPJsonNavigator.GetNextElement() As XPJsonElement", [], "XPJsonElement", "api.XPJsonNavigator.GetNextElement"),
            Define("XPJsonNavigator.AppendElement", "method", "XPJsonNavigator.AppendElement(value As Variant, Optional name As Variant = Nothing) As XPJsonElement", [new("value", "Variant"), new("name", "Variant")], "XPJsonElement", "api.XPJsonNavigator.AppendElement"),
            Define("XPJsonNavigator.AppendArray", "method", "XPJsonNavigator.AppendArray(Optional name As Variant = Nothing) As XPJsonArray", [new("name", "Variant")], "XPJsonArray", "api.XPJsonNavigator.AppendArray"),
            Define("XPJsonNavigator.Stringify", "method", "XPJsonNavigator.Stringify() As String", [], "String", "api.XPJsonNavigator.Stringify"),
            Define("XPJsonNavigator.Size", "property", "XPJsonNavigator.Size As Integer", [], "Integer", "api.XPJsonNavigator.Size"),
            Define("XPJsonNavigator.SizeBytes", "method", "XPJsonNavigator.SizeBytes() As Long", [], "Long", "api.XPJsonNavigator.SizeBytes"),
            Define("XPJsonNavigator.AppendObject", "method", "XPJsonNavigator.AppendObject(name As String) As XPJsonObject", [new("name", "String")], "XPJsonObject", "api.XPJsonNavigator.AppendObject"),
            Define("XPImage", "class", "XPImage", [], null, "api.XPImage"),
            Define("UIImage.Source", "property", "UIImage.Source As Variant", [], "Variant", "api.UIImage.Source"),
            // Web-host globals are injected by XpsWebCompiler after AST binding.
            // Keep their documented members in the shared catalog so route
            // sources bind against the AST path instead of falling back to the
            // legacy web transpiler.
            Define("Request.Method", "property", "Request.Method As String", [], "String", "api.web.Request.Method"),
            Define("Request.Path", "property", "Request.Path As String", [], "String", "api.web.Request.Path"),
            Define("Request.PathInfo", "property", "Request.PathInfo As String", [], "String", "api.web.Request.PathInfo"),
            Define("Request.QueryString", "property", "Request.QueryString As String", [], "String", "api.web.Request.QueryString"),
            Define("Request.Query_String", "property", "Request.Query_String As String", [], "String", "api.web.Request.Query_String"),
            Define("Request.Query_String_Decoded", "property", "Request.Query_String_Decoded As String", [], "String", "api.web.Request.Query_String_Decoded"),
            Define("Request.ContentType", "property", "Request.ContentType As String", [], "String", "api.web.Request.ContentType"),
            Define("Request.ContentLength", "property", "Request.ContentLength As Long", [], "Long", "api.web.Request.ContentLength"),
            Define("Request.Host", "property", "Request.Host As String", [], "String", "api.web.Request.Host"),
            Define("Request.Scheme", "property", "Request.Scheme As String", [], "String", "api.web.Request.Scheme"),
            Define("Request.RemoteAddress", "property", "Request.RemoteAddress As String", [], "String", "api.web.Request.RemoteAddress"),
            Define("Request.Protocol", "property", "Request.Protocol As String", [], "String", "api.web.Request.Protocol"),
            Define("Request.Authorization", "property", "Request.Authorization As String", [], "String", "api.web.Request.Authorization"),
            Define("Request.BearerToken", "property", "Request.BearerToken As String", [], "String", "api.web.Request.BearerToken"),
            Define("Request.Headers", "property", "Request.Headers As Variant", [], "Variant", "api.web.Request.Headers"),
            Define("Request.Cookies", "property", "Request.Cookies As Variant", [], "Variant", "api.web.Request.Cookies"),
            Define("Request.CgiVariables", "property", "Request.CgiVariables As Variant", [], "Variant", "api.web.Request.CgiVariables"),
            Define("Request.Body", "property", "Request.Body As Variant", [], "Variant", "api.web.Request.Body"),
            Define("Request.Query", "method", "Request.Query(name As String) As String", [new("name", "String")], "String", "api.web.Request.Query"),
            Define("Request.QueryFirst", "method", "Request.QueryFirst(name As String) As String", [new("name", "String")], "String", "api.web.Request.QueryFirst"),
            Define("Request.QueryAll", "method", "Request.QueryAll(name As String) As Variant", [new("name", "String")], "Variant", "api.web.Request.QueryAll"),
            Define("Request.Header", "method", "Request.Header(name As String) As String", [new("name", "String")], "String", "api.web.Request.Header"),
            Define("Request.HeaderFirst", "method", "Request.HeaderFirst(name As String) As String", [new("name", "String")], "String", "api.web.Request.HeaderFirst"),
            Define("Request.HeaderAll", "method", "Request.HeaderAll(name As String) As Variant", [new("name", "String")], "Variant", "api.web.Request.HeaderAll"),
            Define("Request.Cookie", "method", "Request.Cookie(name As String) As String", [new("name", "String")], "String", "api.web.Request.Cookie"),
            Define("Request.Cgi", "method", "Request.Cgi(name As String) As String", [new("name", "String")], "String", "api.web.Request.Cgi"),
            Define("Request.BodyText", "method", "Request.BodyText() As String", [], "String", "api.web.Request.BodyText"),
            Define("Request.BodyBytes", "method", "Request.BodyBytes() As Variant", [], "Variant", "api.web.Request.BodyBytes"),
            Define("Request.Form", "method", "Request.Form(name As String) As String", [new("name", "String")], "String", "api.web.Request.Form"),
            Define("Request.FormFirst", "method", "Request.FormFirst(name As String) As String", [new("name", "String")], "String", "api.web.Request.FormFirst"),
            Define("Request.FormAll", "method", "Request.FormAll(name As String) As Variant", [new("name", "String")], "Variant", "api.web.Request.FormAll"),
            Define("Request.FileFirst", "method", "Request.FileFirst(name As String) As Variant", [new("name", "String")], "Variant", "api.web.Request.FileFirst"),
            Define("Request.Files", "method", "Request.Files(Optional name As String) As Variant", [new("name", "String")], "Variant", "api.web.Request.Files"),
            Define("Response.ContentType", "property", "Response.ContentType As String", [], "String", "api.web.Response.ContentType"),
            Define("Response.SetHeader", "method", "Response.SetHeader(name As String, value As String)", [new("name", "String"), new("value", "String")], null, "api.web.Response.SetHeader"),
            Define("Response.AppendHeader", "method", "Response.AppendHeader(name As String, value As String)", [new("name", "String"), new("value", "String")], null, "api.web.Response.AppendHeader"),
            Define("Response.RemoveHeader", "method", "Response.RemoveHeader(name As String)", [new("name", "String")], null, "api.web.Response.RemoveHeader"),
            Define("Response.SetCookie", "method", "Response.SetCookie(name As String, value As String)", [new("name", "String"), new("value", "String")], null, "api.web.Response.SetCookie"),
            Define("Response.DeleteCookie", "method", "Response.DeleteCookie(name As String)", [new("name", "String")], null, "api.web.Response.DeleteCookie"),
            Define("Response.Clear", "method", "Response.Clear()", [], null, "api.web.Response.Clear"),
            Define("Response.Write", "method", "Response.Write(value As Variant)", [new("value", "Variant")], null, "api.web.Response.Write"),
            Define("Response.WriteBinary", "method", "Response.WriteBinary(value As Variant)", [new("value", "Variant")], null, "api.web.Response.WriteBinary"),
            Define("Response.Json", "method", "Response.Json(data As Variant)", [new("data", "Variant")], null, "api.web.Response.Json"),
            Define("Response.OK", "method", "Response.OK(data As Variant)", [new("data", "Variant")], null, "api.web.Response.OK"),
            Define("Response.Created", "method", "Response.Created(location As String, data As Variant)", [new("location", "String"), new("data", "Variant")], null, "api.web.Response.Created"),
            Define("Response.NoContent", "method", "Response.NoContent()", [], null, "api.web.Response.NoContent"),
            Define("Response.BadRequest", "method", "Response.BadRequest(detail As String)", [new("detail", "String")], null, "api.web.Response.BadRequest"),
            Define("Response.NotFound", "method", "Response.NotFound(detail As String)", [new("detail", "String")], null, "api.web.Response.NotFound"),
            Define("Response.Unauthorized", "method", "Response.Unauthorized()", [], null, "api.web.Response.Unauthorized"),
            Define("Response.Forbidden", "method", "Response.Forbidden()", [], null, "api.web.Response.Forbidden"),
            Define("Response.Conflict", "method", "Response.Conflict(detail As String)", [new("detail", "String")], null, "api.web.Response.Conflict"),
            Define("Response.Problem", "method", "Response.Problem(status As Integer, title As String, detail As String)", [new("status", "Integer"), new("title", "String"), new("detail", "String")], null, "api.web.Response.Problem"),
            Define("Server.HostingMode", "property", "Server.HostingMode As String", [], "String", "api.web.Server.HostingMode"),
            Define("XPDBSQLite", "class", "XPDBSQLite", [], null, "api.XPDBSQLite"),
            Define("XPDBSQLite.Open", "method", "XPDBSQLite.Open()", [], null, "api.XPDBSQLite.Open"),
            Define("XPDBSQLite.Close", "method", "XPDBSQLite.Close()", [], null, "api.XPDBSQLite.Close"),
            Define("XPDBSQLite.Execute", "method", "XPDBSQLite.Execute(sql As String, parameters As XPJsonObject)", [new("sql", "String"), new("parameters", "XPJsonObject")], null, "api.XPDBSQLite.Execute"),
            Define("XPDBSQLite.Query", "method", "XPDBSQLite.Query(sql As String, parameters As XPJsonObject) As XPJsonArray", [new("sql", "String"), new("parameters", "XPJsonObject")], "XPJsonArray", "api.XPDBSQLite.Query"),
            Define("XPDBSQLite.Scalar", "method", "XPDBSQLite.Scalar(sql As String, parameters As XPJsonObject) As Variant", [new("sql", "String"), new("parameters", "XPJsonObject")], "Variant", "api.XPDBSQLite.Scalar"),
            Define("XPDBSQLite.BeginTransaction", "method", "XPDBSQLite.BeginTransaction()", [], null, "api.XPDBSQLite.BeginTransaction"),
            Define("XPDBSQLite.Commit", "method", "XPDBSQLite.Commit()", [], null, "api.XPDBSQLite.Commit"),
            Define("XPDBSQLite.Rollback", "method", "XPDBSQLite.Rollback()", [], null, "api.XPDBSQLite.Rollback"),
            Define("XPDBSQLite.LastInsertRowId", "method", "XPDBSQLite.LastInsertRowId As Long", [], "Long", "api.XPDBSQLite.LastInsertRowId"),
            Define("XPDBSQLite.DatabasePath", "method", "XPDBSQLite.DatabasePath As String", [], "String", "api.XPDBSQLite.DatabasePath"),
            Define("XPDBSQLite.ReadOnly", "method", "XPDBSQLite.ReadOnly As Boolean", [], "Boolean", "api.XPDBSQLite.ReadOnly"),
            Define("XPDBSQLite.IsOpen", "method", "XPDBSQLite.IsOpen As Boolean", [], "Boolean", "api.XPDBSQLite.IsOpen"),
            Define("XPDBSQLite.InTransaction", "method", "XPDBSQLite.InTransaction As Boolean", [], "Boolean", "api.XPDBSQLite.InTransaction"),
            Define("XPAi", "class", "XPAi", [], null, "api.XPAi"),
            Define("XPAi.Model", "property", "XPAi.Model As String", [], "String", "api.XPAi.Model"),
            Define("XPAi.Endpoint", "property", "XPAi.Endpoint As String", [], "String", "api.XPAi.Endpoint"),
            Define("XPAi.Provider", "property", "XPAi.Provider As String", [], "String", "api.XPAi.Provider"),
            Define("XPAi.CertificateValidation", "property", "XPAi.CertificateValidation As String", [], "String", "api.XPAi.CertificateValidation"),
            Define("XPAi.EndpointPath", "property", "XPAi.EndpointPath As String", [], "String", "api.XPAi.EndpointPath"),
            Define("XPAi.Timeout", "property", "XPAi.Timeout As Double", [], "Double", "api.XPAi.Timeout"),
            Define("XPAi.Temperature", "property", "XPAi.Temperature As Double", [], "Double", "api.XPAi.Temperature"),
            Define("XPAi.MaxOutputTokens", "property", "XPAi.MaxOutputTokens As Integer", [], "Integer", "api.XPAi.MaxOutputTokens"),
            Define("XPAi.CollectStreamedResponse", "property", "XPAi.CollectStreamedResponse As Boolean", [], "Boolean", "api.XPAi.CollectStreamedResponse"),
            Define("XPAi.ThrowOnHttpError", "property", "XPAi.ThrowOnHttpError As Boolean", [], "Boolean", "api.XPAi.ThrowOnHttpError"),
            Define("XPAi.SystemPrompt", "property", "XPAi.SystemPrompt As String", [], "String", "api.XPAi.SystemPrompt"),
            Define("XPAi.UserPrompt", "property", "XPAi.UserPrompt As String", [], "String", "api.XPAi.UserPrompt"),
            Define("XPAi.JsonSchemaName", "property", "XPAi.JsonSchemaName As String", [], "String", "api.XPAi.JsonSchemaName"),
            Define("XPAi.JsonSchemaStrict", "property", "XPAi.JsonSchemaStrict As Boolean", [], "Boolean", "api.XPAi.JsonSchemaStrict"),
            Define("XPAi.HasJsonSchema", "property", "XPAi.HasJsonSchema As Boolean", [], "Boolean", "api.XPAi.HasJsonSchema"),
            Define("XPAi.ResponseJsonSchema", "property", "XPAi.ResponseJsonSchema As Variant", [], "Variant", "api.XPAi.ResponseJsonSchema"),
            Define("XPAi.AddMessage", "method", "XPAi.AddMessage(role As String, content As String)", [new("role", "String"), new("content", "String")], null, "api.XPAi.AddMessage"),
            Define("XPAi.ClearMessages", "method", "XPAi.ClearMessages()", [], null, "api.XPAi.ClearMessages"),
            Define("XPAi.GetMessages", "method", "XPAi.GetMessages() As XPJsonDocument", [], "XPJsonDocument", "api.XPAi.GetMessages"),
            Define("XPAi.SetOption", "method", "XPAi.SetOption(name As String, value As Variant)", [new("name", "String"), new("value", "Variant")], null, "api.XPAi.SetOption"),
            Define("XPAi.RemoveOption", "method", "XPAi.RemoveOption(name As String)", [new("name", "String")], null, "api.XPAi.RemoveOption"),
            Define("XPAi.ClearOptions", "method", "XPAi.ClearOptions()", [], null, "api.XPAi.ClearOptions"),
            Define("XPAi.SetHeader", "method", "XPAi.SetHeader(name As String, value As String)", [new("name", "String"), new("value", "String")], null, "api.XPAi.SetHeader"),
            Define("XPAi.RemoveHeader", "method", "XPAi.RemoveHeader(name As String)", [new("name", "String")], null, "api.XPAi.RemoveHeader"),
            Define("XPAi.ClearHeaders", "method", "XPAi.ClearHeaders()", [], null, "api.XPAi.ClearHeaders"),
            Define("XPAi.SetPrompt", "method", "XPAi.SetPrompt(systemPrompt As String, userPrompt As String)", [new("systemPrompt", "String"), new("userPrompt", "String")], null, "api.XPAi.SetPrompt"),
            Define("XPAi.ClearPrompt", "method", "XPAi.ClearPrompt()", [], null, "api.XPAi.ClearPrompt"),
            Define("XPAi.SetResultClass", "method", "XPAi.SetResultClass(contract As Object, Optional name As String = Nothing, Optional strict As Boolean = Nothing)", [new("contract", "Object"), new("name", "String"), new("strict", "Boolean")], null, "api.XPAi.SetResultClass"),
            Define("XPAi.SetJsonSchema", "method", "XPAi.SetJsonSchema(schema As Object, Optional name As String = Nothing, Optional strict As Boolean = Nothing)", [new("schema", "Object"), new("name", "String"), new("strict", "Boolean")], null, "api.XPAi.SetJsonSchema"),
            Define("XPAi.ClearJsonSchema", "method", "XPAi.ClearJsonSchema()", [], null, "api.XPAi.ClearJsonSchema"),
            Define("XPAi.Cancel", "method", "XPAi.Cancel()", [], null, "api.XPAi.Cancel"),
            Define("XPAi.Complete", "method", "XPAi.Complete() As XPAiResponse", [], "XPAiResponse", "api.XPAi.Complete"),
            Define("XPAi.Stream", "method", "XPAi.Stream(callback As String) As XPAiResponse", [new("callback", "String")], "XPAiResponse", "api.XPAi.Stream"),
            Define("XPAi.StreamCallback", "method", "XPAi.StreamCallback(callback As String, context As Variant...) As XPAiResponse", [new("callback", "String"), new("context", "Variant")], "XPAiResponse", "api.XPAi.StreamCallback") with { IsParamArray = true },
            Define("XPAi.NewRequest", "method", "XPAi.NewRequest()", [], null, "api.XPAi.NewRequest"),
            Define("XPAi.Dispose", "method", "XPAi.Dispose()", [], null, "api.XPAi.Dispose"),
            Define("XPAi.AddTool", "method", "XPAi.AddTool(tool As XPAITool)", [new("tool", "XPAITool")], null, "api.XPAi.AddTool"),
            Define("XPAi.HasTool", "method", "XPAi.HasTool(name As String) As Boolean", [new("name", "String")], "Boolean", "api.XPAi.HasTool"),
            Define("XPAi.GetTool", "method", "XPAi.GetTool(name As String) As XPAITool", [new("name", "String")], "XPAITool", "api.XPAi.GetTool"),
            Define("XPAi.GetToolNames", "method", "XPAi.GetToolNames() As XPJsonArray", [], "XPJsonArray", "api.XPAi.GetToolNames"),
            Define("XPAi.ToolCount", "method", "XPAi.ToolCount() As Integer", [], "Integer", "api.XPAi.ToolCount"),
            Define("XPAi.RemoveTool", "method", "XPAi.RemoveTool(name As String) As Boolean", [new("name", "String")], "Boolean", "api.XPAi.RemoveTool"),
            Define("XPAi.ClearTools", "method", "XPAi.ClearTools()", [], null, "api.XPAi.ClearTools"),
            Define("XPAi.AutoExecuteTools", "property", "XPAi.AutoExecuteTools As Boolean", [], "Boolean", "api.XPAi.AutoExecuteTools"),
            Define("XPAi.MaxToolIterations", "property", "XPAi.MaxToolIterations As Integer", [], "Integer", "api.XPAi.MaxToolIterations"),
            Define("XPAi.SessionId", "property", "XPAi.SessionId As String", [], "String", "api.XPAi.SessionId"),
            Define("XPAi.HasSession", "property", "XPAi.HasSession As Boolean", [], "Boolean", "api.XPAi.HasSession"),
            Define("XPAi.SessionRequestProperty", "property", "XPAi.SessionRequestProperty As String", [], "String", "api.XPAi.SessionRequestProperty"),
            Define("XPAi.ResetSession", "method", "XPAi.ResetSession()", [], null, "api.XPAi.ResetSession"),
            Define("XPAiResponse", "class", "XPAiResponse", [], null, "api.XPAiResponse"),
            Define("XPAiResponse.StatusCode", "property", "XPAiResponse.StatusCode As Integer", [], "Integer", "api.XPAiResponse.StatusCode"),
            Define("XPAiResponse.IsSuccess", "property", "XPAiResponse.IsSuccess As Boolean", [], "Boolean", "api.XPAiResponse.IsSuccess"),
            Define("XPAiResponse.Model", "property", "XPAiResponse.Model As String", [], "String", "api.XPAiResponse.Model"),
            Define("XPAiResponse.Text", "property", "XPAiResponse.Text As String", [], "String", "api.XPAiResponse.Text"),
            Define("XPAiResponse.Content", "property", "XPAiResponse.Content As String", [], "String", "api.XPAiResponse.Content"),
            Define("XPAiResponse.RawJson", "property", "XPAiResponse.RawJson As XPJsonDocument", [], "XPJsonDocument", "api.XPAiResponse.RawJson"),
            Define("XPAiResponse.Usage", "property", "XPAiResponse.Usage As XPJsonDocument", [], "XPJsonDocument", "api.XPAiResponse.Usage"),
            Define("XPAiResponse.HasJsonResult", "property", "XPAiResponse.HasJsonResult As Boolean", [], "Boolean", "api.XPAiResponse.HasJsonResult"),
            Define("XPAiResponse.ResultJson", "property", "XPAiResponse.ResultJson As XPJsonDocument", [], "XPJsonDocument", "api.XPAiResponse.ResultJson"),
            Define("XPAITool", "class", "XPAITool", [], null, "api.XPAITool"),
            Define("XPAITool.Name", "property", "XPAITool.Name As String", [], "String", "api.XPAITool.Name"),
            Define("XPAITool.Description", "property", "XPAITool.Description As String", [], "String", "api.XPAITool.Description"),
            Define("XPAITool.Timeout", "property", "XPAITool.Timeout As Double", [], "Double", "api.XPAITool.Timeout")
            ,Define("XPAITool.AddFunction", "method", "XPAITool.AddFunction(name As String, description As String, callback As String, context As Variant) As XPAIToolFunction", [new("name", "String"), new("description", "String"), new("callback", "String"), new("context", "Variant")], "XPAIToolFunction", "api.XPAITool.AddFunction")
            ,Define("XPAITool.AddParameter", "method", "XPAITool.AddParameter(functionName As String, name As String, type As String, description As String, required As Boolean)", [new("functionName", "String"), new("name", "String"), new("type", "String"), new("description", "String"), new("required", "Boolean")], null, "api.XPAITool.AddParameter")
            ,Define("XPAITool.HasFunction", "method", "XPAITool.HasFunction(name As String) As Boolean", [new("name", "String")], "Boolean", "api.XPAITool.HasFunction")
            ,Define("XPAITool.FunctionCount", "method", "XPAITool.FunctionCount() As Integer", [], "Integer", "api.XPAITool.FunctionCount")
            ,Define("XPAITool.RemoveFunction", "method", "XPAITool.RemoveFunction(name As String) As Boolean", [new("name", "String")], "Boolean", "api.XPAITool.RemoveFunction")
            ,Define("XPAITool.GetFunction", "method", "XPAITool.GetFunction(name As String) As XPAIToolFunction", [new("name", "String")], "XPAIToolFunction", "api.XPAITool.GetFunction")
            ,Define("XPAITool.GetFunctionNames", "method", "XPAITool.GetFunctionNames() As XPJsonArray", [], "XPJsonArray", "api.XPAITool.GetFunctionNames")
            ,Define("XPAITool.SetRequestProperty", "method", "XPAITool.SetRequestProperty(name As String, value As Variant)", [new("name", "String"), new("value", "Variant")], null, "api.XPAITool.SetRequestProperty")
            ,Define("XPAITool.RemoveRequestProperty", "method", "XPAITool.RemoveRequestProperty(name As String)", [new("name", "String")], null, "api.XPAITool.RemoveRequestProperty")
            ,Define("XPAITool.ClearRequestProperties", "method", "XPAITool.ClearRequestProperties()", [], null, "api.XPAITool.ClearRequestProperties")
            ,Define("XPAITool.GetRequestContext", "method", "XPAITool.GetRequestContext() As XPJsonObject", [], "XPJsonObject", "api.XPAITool.GetRequestContext")
            ,Define("XPAITool.ToJsonObject", "method", "XPAITool.ToJsonObject() As XPJsonObject", [], "XPJsonObject", "api.XPAITool.ToJsonObject")
            ,Define("XPAITool.ToJson", "method", "XPAITool.ToJson() As String", [], "String", "api.XPAITool.ToJson")
            ,Define("XPAIToolFunction", "class", "XPAIToolFunction", [], null, "api.XPAIToolFunction")
            ,Define("XPAIToolFunction.ToolName", "property", "XPAIToolFunction.ToolName As String", [], "String", "api.XPAIToolFunction.ToolName")
            ,Define("XPAIToolFunction.Name", "property", "XPAIToolFunction.Name As String", [], "String", "api.XPAIToolFunction.Name")
            ,Define("XPAIToolFunction.Description", "property", "XPAIToolFunction.Description As String", [], "String", "api.XPAIToolFunction.Description")
            ,Define("XPAIToolFunction.CallbackName", "property", "XPAIToolFunction.CallbackName As String", [], "String", "api.XPAIToolFunction.CallbackName")
            ,Define("XPAIToolFunction.AddParameter", "method", "XPAIToolFunction.AddParameter(name As String, type As String, description As String, required As Boolean)", [new("name", "String"), new("type", "String"), new("description", "String"), new("required", "Boolean")], null, "api.XPAIToolFunction.AddParameter")
            ,Define("XPAIToolFunction.RemoveParameter", "method", "XPAIToolFunction.RemoveParameter(name As String) As Boolean", [new("name", "String")], "Boolean", "api.XPAIToolFunction.RemoveParameter")
            ,Define("XPAIToolFunction.HasParameter", "method", "XPAIToolFunction.HasParameter(name As String) As Boolean", [new("name", "String")], "Boolean", "api.XPAIToolFunction.HasParameter")
            ,Define("XPAIToolFunction.ParameterCount", "method", "XPAIToolFunction.ParameterCount() As Integer", [], "Integer", "api.XPAIToolFunction.ParameterCount")
            ,Define("XPAIToolCall", "class", "XPAIToolCall", [], null, "api.XPAIToolCall")
            ,Define("XPAIToolCall.ToolName", "property", "XPAIToolCall.ToolName As String", [], "String", "api.XPAIToolCall.ToolName")
            ,Define("XPAIToolCall.FunctionName", "property", "XPAIToolCall.FunctionName As String", [], "String", "api.XPAIToolCall.FunctionName")
            ,Define("XPAIToolCall.CallId", "property", "XPAIToolCall.CallId As String", [], "String", "api.XPAIToolCall.CallId")
            ,Define("XPAIToolCall.Arguments", "property", "XPAIToolCall.Arguments As XPJsonObject", [], "XPJsonObject", "api.XPAIToolCall.Arguments")
            ,Define("XPAIToolCall.SessionId", "property", "XPAIToolCall.SessionId As String", [], "String", "api.XPAIToolCall.SessionId")
        }.Where(x => !AstHttpSupport.OwnsSymbol(x.Name) && !AstHttpDatabaseSupport.OwnsSymbol(x.Name) && !AstJsonValidationSupport.OwnsSymbol(x.Name) && !XpsShellResultAstSupport.OwnsSymbol(x.Name) && !AstPathValueSupport.OwnsSymbol(x.Name) && !AstApplicationSupport.OwnsSymbol(x.Name) && !AstSqliteSupport.OwnsSymbol(x.Name) && !AstMySqlSupport.OwnsSymbol(x.Name) && !AstMsSqlSupport.OwnsSymbol(x.Name) && !AstSupabaseSupport.OwnsSymbol(x.Name)).Concat(AstApplicationSupport.Catalog).Concat(AstSpreadsheetSupport.Catalog).Concat(AstHttpSupport.Catalog).Concat(AstHttpDatabaseSupport.Catalog).Concat(AstJsonValidationSupport.Catalog).Concat(AstUiFormSupport.Catalog).Concat(ChoiceComponentSymbols()).Concat(XpsShellResultAstSupport.Catalog).Concat(AstPathValueSupport.Catalog).Concat(AstImageSupport.Catalog).Concat(AstCsvSupport.Catalog).Concat(AstXmlSupport.Catalog).Concat(AstSystemInventorySupport.Catalog).Concat(AstSqliteSupport.Catalog).Concat(AstMySqlSupport.Catalog).Concat(AstMsSqlSupport.Catalog).Concat(AstSupabaseSupport.Catalog).GroupBy(x => x.Name, StringComparer.OrdinalIgnoreCase).Select(group => group.Last()).ToDictionary(x => x.Name, StringComparer.OrdinalIgnoreCase);

    public static CompilerSymbolDefinition? Find(string name)
    {
        if (string.IsNullOrWhiteSpace(name)) return null;
        return Definitions.TryGetValue(name.Trim(), out var definition) ? definition : null;
    }

    public static IReadOnlyCollection<CompilerSymbolDefinition> Search(string query)
    {
        if (string.IsNullOrWhiteSpace(query)) return All;
        return Definitions.Values
            .Where(x => x.Name.Contains(query.Trim(), StringComparison.OrdinalIgnoreCase))
            .OrderBy(x => x.Name, StringComparer.Ordinal)
            .ToArray();
    }

    public static IReadOnlyCollection<CompilerSymbolDefinition> All =>
        Definitions.Values.OrderBy(x => x.Name, StringComparer.Ordinal).ToArray();

    public static IReadOnlyList<CompilerSymbolDefinition> Candidates(string requestedName, int limit = 5) =>
        Candidates(requestedName, receiverType: null, limit);

    public static IReadOnlyList<CompilerSymbolDefinition> Candidates(string requestedName, string? receiverType, int limit = 5)
    {
        if (string.IsNullOrWhiteSpace(requestedName) || limit <= 0) return [];
        var requested = requestedName.Trim();
        var receiver = receiverType?.Trim();
        var candidates = Definitions.Values.AsEnumerable();
        if (!string.IsNullOrWhiteSpace(receiver))
        {
            var prefix = receiver + ".";
            candidates = candidates.Where(definition => definition.Name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase));
        }

        return candidates
            .Select(definition =>
            {
                var candidateName = MemberName(definition.Name);
                return (Definition: definition, Distance: EditDistance(requested, candidateName));
            })
            .OrderBy(item => item.Distance)
            .ThenBy(item => item.Definition.Name, StringComparer.Ordinal)
            .Take(Math.Min(limit, 10))
            .Select(item => item.Definition)
            .ToArray();
    }

    private static string MemberName(string name)
    {
        var separator = name.LastIndexOf('.');
        return separator >= 0 && separator + 1 < name.Length ? name[(separator + 1)..] : name;
    }

    private static int EditDistance(string left, string right)
    {
        left = left.ToUpperInvariant();
        right = right.ToUpperInvariant();
        var previous = Enumerable.Range(0, right.Length + 1).ToArray();
        var current = new int[right.Length + 1];
        for (var i = 1; i <= left.Length; i++)
        {
            current[0] = i;
            for (var j = 1; j <= right.Length; j++)
                current[j] = Math.Min(Math.Min(current[j - 1] + 1, previous[j] + 1),
                    previous[j - 1] + (left[i - 1] == right[j - 1] ? 0 : 1));
            (previous, current) = (current, previous);
        }
        return previous[right.Length];
    }

    private static IEnumerable<CompilerSymbolDefinition> ChoiceComponentSymbols()
    {
        foreach (var type in new[] { "UIComboBox", "UIListBox", "UIMultiListBox", "UIRadioButton", "UICheckBoxGroup", "UIMultiSelect" })
        {
            yield return Define(type + ".SelectedValues", "property", type + ".SelectedValues As Variant", [], "Variant", "api." + type + ".SelectedValues");
            yield return Define(type + ".Values", "property", type + ".Values As Variant", [], "Variant", "api." + type + ".Values");
            yield return Define(type + ".Options", "property", type + ".Options As Variant", [], "Variant", "api." + type + ".Options");
            yield return Define(type + ".AddOption", "method", type + ".AddOption(text As Variant)", [new("text", "Variant")], null, "api." + type + ".AddOption");
            yield return Define(type + ".AddOption", "method", type + ".AddOption(text As Variant, value As Variant)", [new("text", "Variant"), new("value", "Variant")], null, "api." + type + ".AddOption");
            yield return Define(type + ".SetSelectedValues", "method", type + ".SetSelectedValues(values As Variant)", [new("values", "Variant")], null, "api." + type + ".SetSelectedValues");
            yield return Define(type + ".SetOptions", "method", type + ".SetOptions(values As Variant)", [new("values", "Variant")], null, "api." + type + ".SetOptions");
            yield return Define(type + ".GetOptionsList", "method", type + ".GetOptionsList() As Variant", [], "Variant", "api." + type + ".GetOptionsList");
            yield return Define(type + ".GetOptionsJson", "method", type + ".GetOptionsJson() As XPJsonArray", [], "XPJsonArray", "api." + type + ".GetOptionsJson");
            yield return Define(type + ".ClearOptions", "method", type + ".ClearOptions()", [], null, "api." + type + ".ClearOptions");
            if (type is "UIComboBox" or "UIListBox" or "UIMultiListBox" or "UIRadioButton" or "UICheckBoxGroup")
                yield return Define(type + ".SelectedValue", "property", type + ".SelectedValue As Variant", [], "Variant", "api." + type + ".SelectedValue");
            if (type is "UIListBox" or "UIMultiListBox" or "UIRadioButton" or "UICheckBoxGroup" or "UIComboBox")
                yield return Define(type + ".SelectionMode", "property", type + ".SelectionMode As String", [], "String", "api." + type + ".SelectionMode");
        }
        foreach (var type in new[] { "UIAutoComplete", "UILookup" })
        {
            yield return Define(type + ".SelectedValue", "property", type + ".SelectedValue As Variant", [], "Variant", "api." + type + ".SelectedValue");
            yield return Define(type + ".Options", "property", type + ".Options As Variant", [], "Variant", "api." + type + ".Options");
            yield return Define(type + ".AddOption", "method", type + ".AddOption(text As Variant)", [new("text", "Variant")], null, "api." + type + ".AddOption");
            yield return Define(type + ".AddOption", "method", type + ".AddOption(text As Variant, value As Variant)", [new("text", "Variant"), new("value", "Variant")], null, "api." + type + ".AddOption");
            yield return Define(type + ".SetOptions", "method", type + ".SetOptions(values As Variant)", [new("values", "Variant")], null, "api." + type + ".SetOptions");
            yield return Define(type + ".GetOptionsList", "method", type + ".GetOptionsList() As Variant", [], "Variant", "api." + type + ".GetOptionsList");
            yield return Define(type + ".GetOptionsJson", "method", type + ".GetOptionsJson() As XPJsonArray", [], "XPJsonArray", "api." + type + ".GetOptionsJson");
            yield return Define(type + ".ClearOptions", "method", type + ".ClearOptions()", [], null, "api." + type + ".ClearOptions");
        }
    }
    private static CompilerSymbolDefinition Define(
        string name,
        string kind,
        string signature,
        IReadOnlyList<CompilerSymbolParameter> parameters,
        string? returnType,
        string documentationId,
        params string[] allowedTargets) =>
        new(name, kind, signature, parameters, returnType, allowedTargets, documentationId);
}
