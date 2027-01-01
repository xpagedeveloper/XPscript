namespace XPScript.Compiler;

internal static class UIExtensionRuntimeSource
{
    public const string Code = """
internal static class XPScriptUI
{
    private static readonly List<XPScriptUIForm> Forms = [];
    private static XPScriptUIForm? ActiveForm;
    internal static bool SingleVisibleFormMode { get; set; }
    internal static string CurrentBackground => ActiveForm?.FormBackground ?? string.Empty;

    private static XPScriptUIForm Register(XPScriptUIForm form)
    {
        Forms.Add(form);
        ActiveForm = form;
        return form;
    }

    internal static void Activate(XPScriptUIForm form)
    {
        if (SingleVisibleFormMode)
            foreach (var candidate in Forms) candidate.Visible = false;
        Forms.Remove(form);
        Forms.Add(form);
        ActiveForm = form;
        form.Visible = true;
    }

    internal static void Deactivate(XPScriptUIForm form)
    {
        form.Visible = false;
        Forms.Remove(form);
        if (ReferenceEquals(ActiveForm, form)) ActiveForm = Forms.Count > 0 ? Forms[^1] : null;
        if (SingleVisibleFormMode && Forms.Count > 0) Forms[^1].Visible = true;
    }

    public static XPScriptUIForm CreateForm()
        => Register(new(string.Empty, null, null, true));

    public static XPScriptUIForm CreateForm(object? title)
        => Register(new(XPScriptRuntime.CStr(title), null, null, true));

    public static XPScriptUIForm CreateForm(object? title, object? width, object? height)
        => Register(new(XPScriptRuntime.CStr(title), ToOptionalPositiveInt(width, "width"), ToOptionalPositiveInt(height, "height"), true));

    public static XPScriptUIForm CreateForm(object? title, object? width, object? height, object? resizable)
        => Register(new(XPScriptRuntime.CStr(title), ToOptionalPositiveInt(width, "width"), ToOptionalPositiveInt(height, "height"), Convert.ToBoolean(resizable, System.Globalization.CultureInfo.CurrentCulture)));

    private static int? ToOptionalPositiveInt(object? value, string name)
    {
        if (value is null) return null;
        int converted;
        try
        {
            converted = Convert.ToInt32(value, System.Globalization.CultureInfo.CurrentCulture);
        }
        catch (Exception ex) when (ex is InvalidCastException or FormatException or OverflowException)
        {
            throw new XPScriptRuntimeException(13, $"UIForm {name} must be an Integer value.");
        }

        if (converted <= 0)
            throw new XPScriptRuntimeException(5, $"UIForm {name} must be greater than zero.");
        return converted;
    }
}

internal abstract class XPScriptUIComponent
{
    private string _id = string.Empty;
    private XPScriptUIForm? _owner;
    private readonly List<XPScriptUIComponent> _children = [];
    private bool _added;
    private bool _enabled = true;
    private bool _visible = true;
    private string _tabName = string.Empty;
    private bool _hasFocus;
    private Action<XPScriptUIComponent>? _focusHandler;
    public string OnSearchHandler { get; set; } = string.Empty;
    private readonly XPScriptUIPosition _position;

    protected XPScriptUIComponent(XPScriptUIForm? owner = null, string type = "UIComponent")
    {
        _owner = owner;
        Type = type;
        _position = new XPScriptUIPosition(this, (row, column, columnSpan, rowSpan) =>
        {
            if (this is XPScriptUIGrid grid)
            {
                grid.SetPosition(row, column, columnSpan, rowSpan);
            }
            else if (this is XPScriptUIField field)
            {
                field.LayoutRow = row; field.LayoutColumn = column; field.ColumnSpan = columnSpan; field.RowSpan = rowSpan;
            }
            else if (this is XPScriptUIButton button)
            {
                button.LayoutRow = row; button.LayoutColumn = column; button.ColumnSpan = columnSpan; button.RowSpan = rowSpan;
            }
        });
    }

    public string Id
    {
        get => _id;
        set
        {
            var normalized = (value ?? string.Empty).Trim();
            if (normalized.Length > 128)
                throw new XPScriptRuntimeException(5, "UIForm component Id must contain at most 128 characters.");
            if (normalized.Any(ch => !(char.IsLetterOrDigit(ch) || ch is '_' or '-' or '.')))
                throw new XPScriptRuntimeException(5, "UIForm component Id contains unsupported characters.");
            _owner?.SetComponentId(this, normalized);
            _id = normalized;
        }
    }

    public virtual string Type { get; }
    public bool Enabled { get => _enabled; set => _enabled = value; }
    public bool Visible { get => _visible; set => _visible = value; }
    public string TabName
    {
        get => _tabName;
        set
        {
            var tab = XPScriptRuntime.CStr(value).Trim();
            if (tab.Length > 0 && _owner is not null) tab = _owner.NormalizeTabName(tab);
            _tabName = tab;
        }
    }
    public XPScriptUIPosition Position => _position;
    public XPScriptUIComponent? Parent { get; internal set; }
    public XPScriptUIComponent[] Children => _children.ToArray();
    public double? Width { get; set; }
    public double? Height { get; set; }
    public double Margin { get; set; }
    public double Padding { get; set; }
    public string HorizontalAlignment { get; set; } = "Stretch";
    public string VerticalAlignment { get; set; } = "Top";
    public string Background { get; set; } = string.Empty;
    public string Border { get; set; } = string.Empty;
    public string TabPlacement { get; set; } = "Top";
    public string AccessibleName { get; set; } = string.Empty;
    public string AccessibleDescription { get; set; } = string.Empty;
    public string AccessibleHelpText { get; set; } = string.Empty;
    public string AccessibleLive { get; set; } = "Off";
    public bool AccessibilityHidden { get; set; }
    public bool Focusable { get; set; } = true;
    public bool IsTabStop { get; set; } = true;
    public int TabIndex { get; set; }
    public string AccessKey { get; set; } = string.Empty;
    public string HotKey { get; set; } = string.Empty;
    public bool HasFocus => _hasFocus;
    public void Focus() => _focusHandler?.Invoke(this);
    internal void SetFocused(bool focused) => _hasFocus = focused;
    internal void SetFocusHandler(Action<XPScriptUIComponent>? handler) => _focusHandler = handler;

    internal void AddChild(object? component)
    {
        if (component is not XPScriptUIComponent child)
            throw new XPScriptRuntimeException(13, "UIForm AddChild requires a UI component.");
        if (ReferenceEquals(child, this))
            throw new XPScriptRuntimeException(5, "A UIForm component cannot be its own child.");
        if (child is XPScriptUIForm || _owner is null || child._owner is null || !ReferenceEquals(_owner, child._owner))
            throw new XPScriptRuntimeException(5, "UIForm child components must belong to the same UIForm.");
        for (var ancestor = this; ancestor is not null; ancestor = ancestor.Parent)
            if (ReferenceEquals(ancestor, child))
                throw new XPScriptRuntimeException(5, "UIForm component hierarchy cannot contain cycles.");
        if (child.Parent is XPScriptUIComponent oldParent)
            oldParent._children.Remove(child);
        child.Parent = this;
        if (!_children.Contains(child)) _children.Add(child);
    }

    public bool Add(object? component)
    {
        if (component is not XPScriptUIComponent child || child is XPScriptUIForm || ReferenceEquals(child, this))
            return false;
        if (this is XPScriptUIForm form) return form.MoveComponent(child, this, null);
        if (_owner is not null) return _owner.MoveComponent(child, this, null);
        return AddDetachedChild(child, null);
    }

    public bool Insert(object? existingId, object? component)
    {
        if (component is not XPScriptUIComponent child || child is XPScriptUIForm || ReferenceEquals(child, this))
            return false;
        var anchorId = XPScriptRuntime.CStr(existingId).Trim();
        var anchor = _children.FirstOrDefault(item => item.Id.Equals(anchorId, StringComparison.OrdinalIgnoreCase));
        if (anchor is null) return false;
        if (this is XPScriptUIForm form) return form.MoveComponent(child, this, anchor);
        if (_owner is not null) return _owner.MoveComponent(child, this, anchor);
        return AddDetachedChild(child, anchor);
    }

    private bool AddDetachedChild(XPScriptUIComponent child, XPScriptUIComponent? anchor)
    {
        if (_owner is not null || child.Owner is not null || child.IsAdded || anchor is not null && !ReferenceEquals(anchor.Parent, this)) return false;
        for (var ancestor = this; ancestor is not null; ancestor = ancestor.Parent)
            if (ReferenceEquals(ancestor, child)) return false;
        child.Parent?.RemoveChild(child);
        var index = anchor is null ? _children.Count : _children.IndexOf(anchor) + 1;
        if (index < 0) return false;
        _children.Insert(index, child);
        child.Parent = this;
        return true;
    }

    internal IReadOnlyList<XPScriptUIComponent> ChildComponents => _children;
    internal int SiblingIndex => Parent?.IndexOfChild(this) ?? 0;
    internal bool RemoveChild(XPScriptUIComponent component) => _children.Remove(component);
    internal int IndexOfChild(XPScriptUIComponent component) => _children.IndexOf(component);
    internal void InsertChildAt(XPScriptUIComponent component, int index) => _children.Insert(index, component);

    internal void AttachOwner(XPScriptUIForm owner) => _owner = owner;
    internal XPScriptUIForm? Owner => _owner;
    internal bool IsAdded => _added;
    internal void MarkAdded() => _added = true;
}

internal static class XPScriptUIComponentFactory
{
    public static XPScriptUIField CreateField(object? name, string type)
    {
        var value = XPScriptRuntime.CStr(name).Trim();
        var field = new XPScriptUIField(value, value, type);
        field.Id = value;
        return field;
    }

    public static XPScriptUIField CreateListView(object? name)
    {
        var field = CreateField(name, "ListView");
        field.EnableListView();
        return field;
    }

    public static XPScriptUIButton CreateButton(object? name)
    {
        var value = XPScriptRuntime.CStr(name).Trim();
        return new XPScriptUIButton { Id = value, Name = value, Label = value, Handler = string.Empty, Result = value };
    }

    public static XPScriptUIGrid CreateGrid(object? name)
    {
        var value = XPScriptRuntime.CStr(name).Trim();
        return new XPScriptUIGrid(value);
    }

    public static XPScriptUIField Create(object? name, string type)
    {
        var value = XPScriptRuntime.CStr(name).Trim();
        return new XPScriptUIField(value, value, type);
    }
}

internal sealed class XPScriptUIPosition
{
    private readonly XPScriptUIComponent _component;
    private readonly Action<int, int, int, int> _apply;
    private int _row;
    private int _column;
    private int _columnSpan = 1;
    private int _rowSpan = 1;

    internal XPScriptUIPosition(XPScriptUIComponent component, Action<int, int, int, int> apply)
    {
        _component = component;
        _apply = apply;
    }

    public int Row { get => _row; set => Update(value, _column, _columnSpan, _rowSpan); }
    public int Column { get => _column; set => Update(_row, value, _columnSpan, _rowSpan); }
    public int ColumnSpan { get => _columnSpan; set => Update(_row, _column, value, _rowSpan); }
    public int RowSpan { get => _rowSpan; set => Update(_row, _column, _columnSpan, value); }

    internal void Update(int row, int column, int columnSpan, int rowSpan)
    {
        if (row < 0 || column < 0 || columnSpan < 1 || rowSpan < 1)
            throw new XPScriptRuntimeException(5, "UIForm layout row and column cannot be negative, and spans must be greater than zero.");
        if (column > 0 && _component.Parent is XPScriptUIGrid grid && column + columnSpan - 1 > grid.Columns)
            throw new XPScriptRuntimeException(5, $"UIForm component position exceeds the parent grid's {grid.Columns} columns.");
        if (column > 0 && _component.Parent is XPScriptUIForm form && column + columnSpan - 1 > form.GridColumns)
            throw new XPScriptRuntimeException(5, $"UIForm component position exceeds the form grid's {form.GridColumns} columns.");
        if (row > 0 && column > 0) _apply(row, column, columnSpan, rowSpan);
        _row = row;
        _column = column;
        _columnSpan = columnSpan;
        _rowSpan = rowSpan;
    }
}

internal sealed class XPScriptUIFieldRegion : XPScriptUIComponent
{
    public XPScriptUIFieldRegion(XPScriptUIForm owner, string name, string regionId)
        : base(owner, "FieldRegion")
    {
        Name = name;
        RegionId = regionId;
    }

    public string Name { get; }
    public string RegionId { get; }

    public bool Add(object? component)
    {
        if (component is not XPScriptUIComponent child || !base.Add(child)) return false;
        if (child is XPScriptUIField field) field.RegionId = RegionId;
        return true;
    }
}

internal sealed class XPScriptUIGrid : XPScriptUIComponent
{
    private XPScriptUIForm? _form;
    private readonly int _columns;
    private readonly string _name;
    private int _row = 1;
    private int _usedColumns;

    internal XPScriptUIGrid(string name) : base(null, "Grid")
    {
        _columns = 1;
        _name = name;
        Id = name;
    }
    internal XPScriptUIGrid(XPScriptUIForm form, int columns, string name = "") : this(name)
    {
        _form = form;
        _columns = columns;
        AttachOwner(form);
    }

    public int Columns => _columns;
    public string Name => _name;
    public int Row { get; private set; }
    public int Column { get; private set; }
    public int ColumnSpan { get; private set; } = 1;
    public int RowSpan { get; private set; } = 1;
    public string Font { get; set; } = string.Empty;
    public double? FontSize { get; set; }
    internal void SetPosition(int row, int column, int columnSpan, int rowSpan)
    {
        Row = row;
        Column = column;
        ColumnSpan = columnSpan;
        RowSpan = rowSpan;
    }
    public new bool Visible { get => base.Visible; set => base.Visible = value; }
    public new bool Enabled { get => base.Enabled; set => base.Enabled = value; }
    internal void AttachTo(XPScriptUIForm form)
    {
        if (_form is not null && !ReferenceEquals(_form, form)) throw new XPScriptRuntimeException(5, "UIGrid already belongs to another form.");
        _form = form;
        AttachOwner(form);
        if (TabName.Length > 0) TabName = form.NormalizeTabName(TabName);
        if (_name.Length > 0) form.RegisterGrid(_name, this);
    }
    public new XPScriptUIPosition Position => base.Position;
    public bool Add(object? component) => component is XPScriptUIComponent item && _form?.MoveComponent(item, this, null) == true;
    public bool Insert(object? existingId, object? component)
    {
        if (component is not XPScriptUIComponent item) return false;
        var id = XPScriptRuntime.CStr(existingId).Trim();
        var anchor = ChildComponents.FirstOrDefault(child => child.Id.Equals(id, StringComparison.OrdinalIgnoreCase));
        return anchor is not null && _form?.MoveComponent(item, this, anchor) == true;
    }
    public void AddNewRow() { if (_usedColumns == 0) return; _row++; _usedColumns = 0; }
}

internal sealed partial class XPScriptUIField : XPScriptUIComponent
{
    internal sealed record ChoiceOption(string Text, string Value);
    private XPScriptUIForm? _owner;
    private string _controlType;
    private string _fieldName;
    private readonly List<ChoiceOption> _options = [];
    public List<XPScriptUIRemoteOption> RemoteOptions { get; } = [];
    private string _accept = string.Empty;
    private long _maxFileBytes = 8L * 1024 * 1024;
    private bool _multiple;
    public string Accept
    {
        get => _accept;
        set
        {
            EnsureFileField();
            _accept = (value ?? string.Empty).Trim();
        }
    }
    public long MaxFileBytes
    {
        get => _maxFileBytes;
        set
        {
            EnsureFileField();
            if (value < 1 || value > 64L * 1024 * 1024) throw new XPScriptRuntimeException(5, "UIForm file size limit must be between 1 byte and 64 MiB.");
            _maxFileBytes = value;
        }
    }
    public bool Multiple
    {
        get => _multiple;
        set { EnsureFileField(); _multiple = value; }
    }
    public void SetFileOptions(object? accept, object? maxBytes, object? multiple)
    {
        EnsureFileField();
        Accept = XPScriptRuntime.CStr(accept);
        MaxFileBytes = XPScriptRuntime.CLng(maxBytes);
        Multiple = Convert.ToBoolean(multiple, System.Globalization.CultureInfo.CurrentCulture);
    }
    public void SetFiles(object? files)
    {
        EnsureFileField();
        OwnerOrThrow().SetFieldValue(Name, BuildValidatedFileValue(files));
    }
    internal object BuildValidatedFileValue(object? files)
    {
        EnsureFileField();
        var source = files switch
        {
            XPScriptJsonArray array => Enumerable.Range(0, array.Count).Select(index => array.Get(index)).ToArray(),
            System.Collections.IEnumerable sequence when files is not string => sequence.Cast<object?>().ToArray(),
            _ => [files]
        };
        if (source.Length == 1 && (source[0] is null || source[0] is string text && text.Length == 0)) source = [];
        if (source.Length > (Multiple ? 64 : 1))
            throw new XPScriptRuntimeException(5, "UIFile accepts at most 64 files when Multiple is enabled and one file otherwise.");
        var result = XPScriptNativeJson.CreateArray();
        foreach (var item in source)
        {
            if (item is not XPScriptJsonObject file)
                throw new XPScriptRuntimeException(13, "UIFile.SetFiles requires objects with fileName, contentType and base64 properties.");
            var fileName = XPScriptRuntime.CStr(file.Get("fileName")).Trim();
            var contentType = XPScriptRuntime.CStr(file.Get("contentType")).Trim();
            var base64 = XPScriptRuntime.CStr(file.Get("base64"));
            if (fileName.Length == 0 || fileName.Length > 255 || fileName.Any(char.IsControl) || fileName.Contains('/') || fileName.Contains('\\'))
                throw new XPScriptRuntimeException(5, "UIFile fileName must be a plain file name up to 255 characters.");
            byte[] bytes;
            try { bytes = Convert.FromBase64String(base64); }
            catch (FormatException) { throw new XPScriptRuntimeException(5, "UIFile base64 content is invalid."); }
            if (bytes.LongLength > MaxFileBytes)
                throw new XPScriptRuntimeException(5, $"UIFile '{fileName}' exceeds the configured {MaxFileBytes} byte limit.");
            if (!AcceptsFile(fileName, contentType))
                throw new XPScriptRuntimeException(5, $"UIFile '{fileName}' does not match the configured Accept types.");
            var target = result.AppendObject();
            target.Set("fileName", fileName);
            target.Set("contentType", contentType);
            target.Set("length", bytes.LongLength);
            target.Set("base64", base64);
        }
        if (result.Count == 0) return string.Empty;
        if (!Multiple && result.Count == 1) return result.Get(0);
        return result;
    }
    private bool AcceptsFile(string fileName, string contentType)
    {
        if (_accept.Length == 0) return true;
        foreach (var raw in _accept.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (raw.Length > 0 && raw[0] == '.' && fileName.EndsWith(raw, StringComparison.OrdinalIgnoreCase)) return true;
            if (raw.EndsWith("/*", StringComparison.Ordinal) && contentType.StartsWith(raw[..^1], StringComparison.OrdinalIgnoreCase)) return true;
            if (contentType.Equals(raw, StringComparison.OrdinalIgnoreCase)) return true;
        }
        return false;
    }
    private void EnsureFileField()
    {
        if (_controlType != "FileField") throw new XPScriptRuntimeException(5, "File options are only supported for UIFile components.");
    }
    public string CurrencyCode { get; set; } = string.Empty;
    public string DataSourceUrl { get; set; } = string.Empty;
    private string _valueMember = "value";
    private string _labelMember = "label";
    internal bool OptionsLoadedFromSource { get; set; }
    internal bool OptionsConfiguredExplicitly { get; set; }
    private string _searchParameter = "q";
    private string _valueParameter = "value";
    private int _remoteSearchMinChars = 2;
    private int _remoteSearchMaxResults = 25;
    public bool RemoteSearch
    {
        get => _remoteSearch;
        set { EnsureLookupControl("RemoteSearch"); _remoteSearch = value; }
    }
    private bool _remoteSearch;
    public string SearchParameter
    {
        get => _searchParameter;
        set { EnsureLookupControl("SearchParameter"); _searchParameter = ValidateParameterName(value, "search parameter"); }
    }
    public string ValueParameter
    {
        get => _valueParameter;
        set { EnsureLookupControl("ValueParameter"); _valueParameter = ValidateParameterName(value, "value parameter"); }
    }
    public int RemoteSearchMinChars
    {
        get => _remoteSearchMinChars;
        set { EnsureLookupControl("RemoteSearchMinChars"); _remoteSearchMinChars = ValidateBoundedInt(value, 0, 20, "minimum search length"); }
    }
    public int RemoteSearchMaxResults
    {
        get => _remoteSearchMaxResults;
        set { EnsureLookupControl("RemoteSearchMaxResults"); _remoteSearchMaxResults = ValidateBoundedInt(value, 1, 200, "maximum search results"); }
    }
    public string ValueMember
    {
        get => _valueMember;
        set { EnsureLookupControl("ValueMember"); _valueMember = ValidateMemberName(value, "value member"); }
    }
    public string LabelMember
    {
        get => _labelMember;
        set { EnsureLookupControl("LabelMember"); _labelMember = ValidateMemberName(value, "label member"); }
    }
    private void EnsureLookupControl(string property)
    {
        if (_controlType is not ("LookupField" or "AutoCompleteField"))
            throw new XPScriptRuntimeException(5, $"{property} is only supported for UILookup and UIAutoComplete components.");
    }
    private static string ValidateParameterName(string? value, string label)
    {
        var result = (value ?? string.Empty).Trim();
        if (result.Length == 0 || result.Length > 128 || !result.All(ch => char.IsLetterOrDigit(ch) || ch == '_' || ch == '-'))
            throw new XPScriptRuntimeException(5, $"UI remote-search {label} is invalid.");
        return result;
    }
    private static string ValidateMemberName(string? value, string label)
    {
        var result = (value ?? string.Empty).Trim();
        if (result.Length == 0 || result.Length > 128 || !char.IsLetter(result[0]) && result[0] != '_' || !result.All(ch => char.IsLetterOrDigit(ch) || ch == '_'))
            throw new XPScriptRuntimeException(5, $"UI lookup {label} is invalid.");
        return result;
    }
    private static int ValidateBoundedInt(int value, int minimum, int maximum, string label)
    {
        if (value < minimum || value > maximum)
            throw new XPScriptRuntimeException(5, $"UI remote-search {label} must be between {minimum} and {maximum}.");
        return value;
    }
    private XPScriptJsonArray _listRows = XPScriptNativeJson.CreateArray();
    private readonly List<int> _selectedListRows = [];
    private bool _listMultiSelect;
    private readonly List<(string Name, string Label)> _listColumns = [];
    private string _listKeyField = string.Empty;
    private bool _listSortable = true;
    private bool _listFilterEnabled = true;
    private bool _listViewEnabled;
    private string _onClickHandler;
    private string _onDoubleClickHandler;
    private string _onRightClickHandler;
    private string _webViewSource = "about:blank";
    private string _webViewHtml = string.Empty;
    private string _documentViewerHtml = string.Empty;
    private string _webViewUserAgent = string.Empty;
    private string _webViewBackground = string.Empty;
    private bool _password;
    private string _mediaSource = string.Empty;
    private long _mediaPosition;
    private long _mediaDuration;
    private double _mediaVolume = 1.0;
    private bool _mediaAutoPlay;
    private bool _mediaLoop;
    private bool _mediaMuted;
    private double _mediaPlaybackRate = 1.0;
    private bool _mediaIsPlaying;
    private double _progressValue;
    private double _rangeValue;
    private bool _progressIndeterminate;
    private bool _activityRunning;
    private double _step = 1;
    private string _youTubeVideoId = string.Empty;
    private bool _runOnLoad;

    internal XPScriptUIField(string name, string label, string type)
        : base(null, type)
    {
        _fieldName = name;
        Name = NormalizeFieldName(name);
        Label = label;
        _controlType = type;
        Focusable = type is not ("HiddenField" or "Separator" or "Spacer" or "Heading");
        IsTabStop = Focusable;
    }

    private static string NormalizeFieldName(string value)
    {
        var normalized = (value ?? string.Empty).Trim();
        if (normalized.Length is < 1 or > 128 || normalized.Any(ch => !(char.IsLetterOrDigit(ch) || ch is '_' or '-')))
            throw new XPScriptRuntimeException(5, "UIForm field name is invalid.");
        return normalized;
    }

    private static string NormalizeRegionId(object? value)
    {
        var region = XPScriptRuntime.CStr(value).Trim();
        if (region.Length is < 1 or > 128 || region.Any(ch => !(char.IsLetterOrDigit(ch) || ch is '_' or '-')))
            throw new XPScriptRuntimeException(5, "UIForm region ID must contain between 1 and 128 valid characters.");
        return region;
    }

    internal void AttachTo(XPScriptUIForm owner)
    {
        if (_owner is not null && !ReferenceEquals(_owner, owner))
            throw new XPScriptRuntimeException(5, "UIForm field already belongs to another form.");
        _owner = owner;
        AttachOwner(owner);
        if (_tabName.Length > 0) _tabName = owner.NormalizeTabName(_tabName);
        owner.ReconcileFieldChoiceValue(this);
    }

    public string Name
    {
        get => _fieldName;
        set
        {
            var normalized = NormalizeFieldName(XPScriptRuntime.CStr(value));
            if (IsAdded && !normalized.Equals(_fieldName, StringComparison.OrdinalIgnoreCase))
                throw new XPScriptRuntimeException(5, "UIForm field name cannot be changed after it is added.");
            if (_owner is not null && _owner.HasFieldName(normalized, this))
                throw new XPScriptRuntimeException(5, $"UIForm field '{normalized}' already exists.");
            _fieldName = normalized;
        }
    }
    internal XPScriptJsonArray ListRows => _listRows;
    internal int[] ListSelection => _selectedListRows.ToArray();
    internal IReadOnlyList<(string Name, string Label)> ListColumns => _listColumns;
    public void BindData(object? rows) => Data = rows!;
    public object Data
    {
        get => _listRows;
        set
        {
            if (Type != "ListView" && !_listViewEnabled) throw new XPScriptRuntimeException(5, "Data is only supported for UIListView.");
            _listRows = value switch
            {
                XPScriptJsonArray rows => rows,
                XPScriptJsonDocument document when document.Root.AsArray() is XPScriptJsonArray rows => rows,
                _ => throw new XPScriptRuntimeException(13, "UIListView.Data requires a JsonArray or a JsonDocument with an array root.")
            };
            _selectedListRows.Clear();
            PersistListSelection();
        }
    }
    public bool MultiSelect
    {
        get => _listMultiSelect;
        set
        {
            if (Type != "ListView" && !_listViewEnabled) throw new XPScriptRuntimeException(5, "MultiSelect is only supported for UIListView.");
            _listMultiSelect = value;
            if (!value && _selectedListRows.Count > 1) _selectedListRows.RemoveRange(1, _selectedListRows.Count - 1);
            PersistListSelection();
        }
    }
    public int SelectedCount => _selectedListRows.Count;
    public int RowCount => _listRows.Count;
    public int ColumnCount => _listColumns.Count;
    public int SelectedIndex => _selectedListRows.Count == 0 ? -1 : _selectedListRows[0];
    public string KeyField { get => _listKeyField; set => _listKeyField = (value ?? string.Empty).Trim(); }
    public bool Sortable { get => _listSortable; set => _listSortable = value; }
    public bool FilterEnabled { get => _listFilterEnabled; set => _listFilterEnabled = value; }
    public string OnClick { get => _onClickHandler ?? OnClickHandler; set { _onClickHandler = value ?? string.Empty; OnClickHandler = _onClickHandler; } }
    public string OnDoubleClick { get => _onDoubleClickHandler ?? OnDoubleClickHandler; set { _onDoubleClickHandler = value ?? string.Empty; OnDoubleClickHandler = _onDoubleClickHandler; } }
    public string OnRightClick { get => _onRightClickHandler ?? OnRightClickHandler; set { _onRightClickHandler = value ?? string.Empty; OnRightClickHandler = _onRightClickHandler; } }
    public string OnFocus { get => OnFocusHandler; set => OnFocusHandler = value ?? string.Empty; }
    public string OnBlur { get => OnBlurHandler; set => OnBlurHandler = value ?? string.Empty; }
    public string OnKeyDown { get => OnKeyDownHandler; set => OnKeyDownHandler = value ?? string.Empty; }
    public string OnKeyUp { get => OnKeyUpHandler; set => OnKeyUpHandler = value ?? string.Empty; }
    public void SetOnClick(object? handlerName) => OnClick = XPScriptRuntime.CStr(handlerName).Trim();
    public void SetOnDoubleClick(object? handlerName) => OnDoubleClick = XPScriptRuntime.CStr(handlerName).Trim();
    public void SetOnRightClick(object? handlerName) => OnRightClick = XPScriptRuntime.CStr(handlerName).Trim();
    internal void EnableListView() { _listViewEnabled = true; _controlType = "ListView"; }
    public void AddColumn(object? name) => AddColumn(name, name);
    public void AddColumn(object? name, object? label)
    {
        if (Type != "ListView" && !_listViewEnabled) throw new XPScriptRuntimeException(5, "AddColumn is only supported for UIListView.");
        var columnName = XPScriptRuntime.CStr(name).Trim();
        if (columnName.Length == 0) throw new XPScriptRuntimeException(5, "UIListView column name cannot be empty.");
        if (_listColumns.Any(column => column.Name.Equals(columnName, StringComparison.OrdinalIgnoreCase)))
            throw new XPScriptRuntimeException(5, $"UIListView column '{columnName}' already exists.");
        _listColumns.Add((columnName, XPScriptRuntime.CStr(label)));
    }
    public void SetColumnLabel(object? name, object? label)
    {
        var index = FindListColumn(name);
        _listColumns[index] = (_listColumns[index].Name, XPScriptRuntime.CStr(label));
    }
    public void SetColumnWidth(object? name, object? width)
    {
        _ = FindListColumn(name);
        _ = Convert.ToInt32(width, System.Globalization.CultureInfo.InvariantCulture);
    }
    public void SetKeyField(object? name) => KeyField = XPScriptRuntime.CStr(name);
    public void SetSortable(object? value) => Sortable = Convert.ToBoolean(value, System.Globalization.CultureInfo.CurrentCulture);
    public void SetFilterEnabled(object? value) => FilterEnabled = Convert.ToBoolean(value, System.Globalization.CultureInfo.CurrentCulture);
    public object? GetRow(object? index) => _listRows.Get(ValidateListRowIndex(index));
    public object? GetRowValue(object? index, object? fieldName)
    {
        var row = GetRow(index);
        var name = XPScriptRuntime.CStr(fieldName).Trim();
        return row is XPScriptJsonObject obj && obj.Contains(name) ? obj.Get(name) ?? string.Empty : string.Empty;
    }
    public string GetRowValueString(object? index, object? fieldName) => XPScriptRuntime.CStr(GetRowValue(index, fieldName));
    public void SelectRow(object? index) => SetListSelection([ValidateListRowIndex(index)]);
    public string GetSelectedKey() => _listKeyField.Length == 0 || SelectedIndex < 0 ? string.Empty : GetRowValueString(SelectedIndex, _listKeyField);
    public void RemoveSelectedRow()
    {
        if (SelectedIndex < 0) return;
        _listRows.RemoveAt(SelectedIndex);
        _selectedListRows.Clear();
    }
    private int FindListColumn(object? name)
    {
        var normalized = XPScriptRuntime.CStr(name).Trim();
        var index = _listColumns.FindIndex(column => column.Name.Equals(normalized, StringComparison.OrdinalIgnoreCase));
        if (index < 0) throw new XPScriptRuntimeException(5, $"UIListView column '{normalized}' was not found.");
        return index;
    }
    private int ValidateListRowIndex(object? index)
    {
        int value;
        try { value = Convert.ToInt32(index, System.Globalization.CultureInfo.InvariantCulture); }
        catch (Exception ex) when (ex is InvalidCastException or FormatException or OverflowException) { throw new XPScriptRuntimeException(13, "UIListView row index must be an Integer."); }
        if (value < 0 || value >= _listRows.Count) throw new XPScriptRuntimeException(9, $"UIListView row index {value} is outside the available rows.");
        return value;
    }
    public object? GetSelectedRow() => _selectedListRows.Count == 0 ? null : _listRows.Get(_selectedListRows[0]);
    public object?[] GetSelectedRows() => _selectedListRows.Select(index => (object?)_listRows.Get(index)).ToArray();
    public object? GetSelectedValue(object? fieldName)
    {
        var row = GetSelectedRow();
        var name = XPScriptRuntime.CStr(fieldName).Trim();
        return row is XPScriptJsonObject obj && obj.Contains(name) ? obj.Get(name) : null;
    }
    public string GetSelectedValueString(object? fieldName) => XPScriptRuntime.CStr(GetSelectedValue(fieldName));
    public object?[] GetSelectedValues(object? fieldName) => _selectedListRows.Select(index =>
    {
        var row = _listRows.Get(index);
        var name = XPScriptRuntime.CStr(fieldName).Trim();
        return row is XPScriptJsonObject obj && obj.Contains(name) ? obj.Get(name) : null;
    }).ToArray();
    public void ClearSelection()
    {
        _selectedListRows.Clear();
        PersistListSelection();
    }
    internal void SetListSelection(IEnumerable<int> indexes)
    {
        _selectedListRows.Clear();
        foreach (var index in indexes.Where(index => index >= 0 && index < _listRows.Count).Distinct())
        {
            _selectedListRows.Add(index);
            if (!_listMultiSelect) break;
        }
        PersistListSelection();
    }
    internal void PersistListSelection()
    {
        var owner = _owner;
        if (owner is not null)
        {
            var selectedRows = XPScriptNativeJson.CreateArray();
            foreach (var row in GetSelectedRows()) selectedRows.Add(row);
            owner.SetComponentData(Name, selectedRows);
        }
    }
    public bool IsEmbeddedListView => Type == "ListView";
    public XPScriptUIPosition LayoutPosition => Position;
    public string Label { get; set; }
    public string SelectionMode
    {
        get => _controlType is "MultiListBox" or "MultiSelect" or "CheckBoxGroup" ? "Multiple" : "Single";
        set
        {
            if (_controlType is not ("ListBox" or "MultiListBox" or "RadioGroup" or "CheckBoxGroup" or "Select"))
                throw new XPScriptRuntimeException(5, "SelectionMode is only supported for list and selection controls.");
            var mode = XPScriptRuntime.CStr(value).Trim();
            if (!mode.Equals("Single", StringComparison.OrdinalIgnoreCase) && !mode.Equals("Multiple", StringComparison.OrdinalIgnoreCase))
                throw new XPScriptRuntimeException(5, "SelectionMode must be Single or Multiple.");
            if (mode.Equals("Multiple", StringComparison.OrdinalIgnoreCase) && _controlType == "ListBox") _controlType = "MultiListBox";
            if (mode.Equals("Single", StringComparison.OrdinalIgnoreCase) && _controlType == "MultiListBox") _controlType = "ListBox";
        }
    }
    public bool Password
    {
        get => _password || _controlType == "PasswordField";
        set
        {
            if (_controlType is not ("TextField" or "PasswordField"))
                throw new XPScriptRuntimeException(5, "Password is only supported for text fields.");
            _password = value;
        }
    }
    public override string Type => _controlType;
    internal void SetType(string type)
    {
        if (IsAdded) throw new XPScriptRuntimeException(5, "A UI component type cannot change after it is added to a form.");
        _controlType = type;
    }
    public List<string> CarouselSources { get; } = [];
    private Array _carouselImages = Array.Empty<object>();
    internal object CarouselImages
    {
        get => _carouselImages.Clone();
        set
        {
            if (value is not Array { Rank: 1 } images)
                throw new XPScriptRuntimeException(13, "UICarousel.Source requires a one-dimensional array of XPImage objects.");
            var sources = new List<string>(images.Length);
            foreach (var item in images)
            {
                string? encoded = null;
                EncodeCarouselImage(item, ref encoded);
                sources.Add(encoded ?? throw new XPScriptRuntimeException(13, "UICarousel.Source items must be XPImage objects."));
            }
            _carouselImages = (Array)images.Clone();
            CarouselSources.Clear();
            CarouselSources.AddRange(sources);
            CarouselIndex = 0;
        }
    }
    static partial void EncodeCarouselImage(object? item, ref string? encoded);
    public int SourceCount => CarouselSources.Count;
    public int CarouselIndex { get; set; }
    public bool CarouselLoop { get; set; }
    public int? CarouselAutoAdvanceMilliseconds { get; set; }
    public int CarouselAutoAdvance
    {
        get => CarouselAutoAdvanceMilliseconds ?? 0;
        set
        {
            if (Type != "Carousel") throw new XPScriptRuntimeException(5, "CarouselAutoAdvance is only supported for UICarousel.");
            if (value < 0) throw new XPScriptRuntimeException(5, "Carousel auto-advance interval cannot be negative.");
            CarouselAutoAdvanceMilliseconds = value == 0 ? null : value;
        }
    }
    public void AddSource(object? source)
    {
        if (Type != "Carousel") throw new XPScriptRuntimeException(5, "AddSource is only supported for UICarousel.");
        var normalized = NormalizeMediaSource(source, "carousel");
        if (normalized.Length == 0) throw new XPScriptRuntimeException(5, "Carousel source cannot be empty.");
        CarouselSources.Add(normalized);
        if (CarouselSources.Count == 1) CarouselIndex = 0;
    }
    public bool Required { get; set; }
    private long? _minLength;
    private long? _maxLength;
    public long? MinLength
    {
        get => _minLength;
        set
        {
            EnsureTextLengthField();
            if (value is < 0 || value is { } minimum && _maxLength is { } maximum && minimum > maximum)
                throw new XPScriptRuntimeException(5, "UIForm text length range is invalid.");
            _minLength = value;
        }
    }
    public long? MaxLength
    {
        get => _maxLength;
        set
        {
            EnsureTextLengthField();
            if (value is < 0 || value is { } maximum && _minLength is { } minimum && maximum < minimum)
                throw new XPScriptRuntimeException(5, "UIForm text length range is invalid.");
            _maxLength = value;
        }
    }
    private decimal? _minimum;
    private decimal? _maximum;
    public decimal? Minimum
    {
        get => _minimum;
        set
        {
            EnsureNumberRangeField();
            if (value is { } minimum && _maximum is { } maximum && minimum > maximum)
                throw new XPScriptRuntimeException(5, "UIForm numeric range is invalid.");
            _minimum = value;
        }
    }
    public decimal? Maximum
    {
        get => _maximum;
        set
        {
            EnsureNumberRangeField();
            if (value is { } maximum && _minimum is { } minimum && maximum < minimum)
                throw new XPScriptRuntimeException(5, "UIForm numeric range is invalid.");
            _maximum = value;
        }
    }
    public double Step { get { EnsureSlider(); return _step; } set { EnsureSlider(); if (double.IsNaN(value) || double.IsInfinity(value) || value <= 0) throw new XPScriptRuntimeException(5, "UIForm Slider Step must be greater than zero."); _step = value; } }
    internal IReadOnlyList<ChoiceOption> ChoiceOptions => _options;
    internal bool HasChoiceValue(string value) => _options.Any(option => option.Value.Equals(value, StringComparison.Ordinal));
    public object? SelectedValue
    {
        get => OwnerOrThrow().GetFieldValue(Name);
        set => OwnerOrThrow().SetFieldValue(Name, value);
    }
    public object? SelectedValues
    {
        get => OwnerOrThrow().GetFieldValues(Name);
        set => OwnerOrThrow().SetFieldValue(Name, value);
    }
    public object? Values
    {
        get => SelectedValues;
        set => SelectedValues = value;
    }
    public object Options
    {
        get
        {
            var result = XPScriptNativeJson.CreateArray();
            foreach (var option in ChoiceOptions)
            {
                var item = result.AppendObject();
                item.Set("tag", option.Text);
                item.Set("value", option.Value);
            }
            return result;
        }
        set => SetOptions(value);
    }
    public void SetOptions(object? values) => SetChoiceOptions(values);
    public void SetSelectedValues(object? values) => SelectedValues = values;
    public bool Checked
    {
        get => Convert.ToBoolean(SelectedValue ?? false, System.Globalization.CultureInfo.InvariantCulture);
        set => SelectedValue = value;
    }

    public void Clear() => OwnerOrThrow().SetFieldValue(Name, string.Empty);
    private XPScriptUIForm OwnerOrThrow() => _owner ?? throw new XPScriptRuntimeException(5, $"UIForm field '{Name}' must be added to a form before accessing its value.");

    public void AddOption(object? value)
        => AddOption(value, value);

    public void AddOption(object? text, object? value)
    {
        if (_controlType is not ("Select" or "RadioGroup" or "ListBox" or "ListView" or "MultiListBox" or "MultiSelect" or "CheckBoxGroup" or "LookupField" or "AutoCompleteField"))
            throw new XPScriptRuntimeException(5, "Options are not supported for this UIForm control.");
        var optionText = XPScriptRuntime.CStr(text);
        var optionValue = XPScriptRuntime.CStr(value);
        if (optionText.Length is < 1 or > 256 || optionValue.Length is < 1 or > 256)
            throw new XPScriptRuntimeException(5, "UIForm option text and value must each contain between 1 and 256 characters.");
        OptionsConfiguredExplicitly = true;
        OptionsLoadedFromSource = false;
        if (ChoiceOptions.Any(option => option.Value.Equals(optionValue, StringComparison.Ordinal))) return;
        _options.Add(new ChoiceOption(optionText, optionValue));
        _owner?.ReconcileFieldChoiceValue(this);
    }

    private void SetChoiceOptions(object? values)
    {
        if (_controlType is not ("Select" or "RadioGroup" or "ListBox" or "ListView" or "MultiListBox" or "MultiSelect" or "CheckBoxGroup" or "LookupField" or "AutoCompleteField"))
            throw new XPScriptRuntimeException(5, "Options are not supported for this UIForm control.");
        OptionsLoadedFromSource = false;
        var source = values switch
        {
            XPScriptJsonArray jsonArray => Enumerable.Range(0, jsonArray.Count).Select(index => jsonArray.Get(index)).ToArray(),
            System.Collections.IEnumerable sequence when values is not string => sequence.Cast<object?>().ToArray(),
            _ => throw new XPScriptRuntimeException(13, "Options requires an XPJsonArray or an XPscript array/list.")
        };
        var parsed = new List<ChoiceOption>(source.Length);
        for (var index = 0; index < source.Length; index++)
        {
            var item = source[index];
            var optionObject = item switch
            {
                XPScriptJsonObject jsonObject => jsonObject,
                XPScriptJsonElement element => element.AsObject(),
                System.Collections.IDictionary dictionary => DictionaryToJsonObject(dictionary),
                _ => null
            };
            if (optionObject is not null)
            {
                var textProperty = optionObject.Contains("tag") ? "tag" : optionObject.Contains("text") ? "text" : string.Empty;
                if (textProperty.Length == 0 || !optionObject.Contains("value"))
                    throw new XPScriptRuntimeException(13, $"Options item {index} must have a tag (or text) property and a value property.");
                var text = XPScriptRuntime.CStr(optionObject.Get(textProperty));
                var value = XPScriptRuntime.CStr(optionObject.Get("value"));
                if (text.Length is < 1 or > 256 || value.Length is < 1 or > 256)
                    throw new XPScriptRuntimeException(5, $"Options item {index} text and value must each contain between 1 and 256 characters.");
                if (parsed.Any(option => option.Value.Equals(value, StringComparison.Ordinal)))
                    throw new XPScriptRuntimeException(5, $"Options contains duplicate value '{value}'.");
                parsed.Add(new ChoiceOption(text, value));
            }
            else
            {
                var text = XPScriptRuntime.CStr(item);
                if (text.Length is < 1 or > 256) throw new XPScriptRuntimeException(5, $"Options item {index} must contain between 1 and 256 characters.");
                if (parsed.Any(option => option.Value.Equals(text, StringComparison.Ordinal)))
                    throw new XPScriptRuntimeException(5, $"Options contains duplicate value '{text}'.");
                parsed.Add(new ChoiceOption(text, text));
            }
        }
        OptionsConfiguredExplicitly = true;
        _options.Clear();
        _options.AddRange(parsed);
        if (_owner is null) return;
        if (_controlType is "MultiListBox" or "MultiSelect" or "CheckBoxGroup")
        {
            var selected = (XPScriptJsonArray)_owner.GetFieldValues(Name);
            var retained = XPScriptNativeJson.CreateArray();
            for (var index = 0; index < selected.Count; index++)
            {
                var value = XPScriptRuntime.CStr(selected.Get(index));
                if (HasChoiceValue(value)) retained.Add(value);
            }
            _owner.SetFieldValue(Name, retained);
        }
        else
        {
            var selected = XPScriptRuntime.CStr(_owner.GetFieldValue(Name));
            if (selected.Length > 0 && !HasChoiceValue(selected)) _owner.SetFieldValue(Name, string.Empty);
        }
    }

    private static XPScriptJsonObject DictionaryToJsonObject(System.Collections.IDictionary dictionary)
    {
        var result = XPScriptNativeJson.CreateObject();
        foreach (System.Collections.DictionaryEntry entry in dictionary)
            result.Set(XPScriptRuntime.CStr(entry.Key), entry.Value);
        return result;
    }

    public IReadOnlyList<string> OptionValues => ChoiceOptions.Select(option => option.Value).ToArray();
    public string[] GetOptionsList() => OptionValues.ToArray();
    public XPScriptJsonArray GetOptionsJson()
    {
        var result = XPScriptNativeJson.CreateArray();
        foreach (var option in ChoiceOptions)
        {
            var item = result.AppendObject();
            item.Set("text", option.Text);
            item.Set("value", option.Value);
        }
        return result;
    }

    public void ClearOptions()
    {
        if (_controlType is not ("Select" or "RadioGroup" or "ListBox" or "ListView" or "MultiListBox" or "MultiSelect" or "CheckBoxGroup" or "LookupField" or "AutoCompleteField"))
            throw new XPScriptRuntimeException(5, "Options are not supported for this UIForm control.");
        OptionsConfiguredExplicitly = true;
        OptionsLoadedFromSource = false;
        _options.Clear();
        RemoteOptions.Clear();
        _owner?.ClearFieldChoiceValue(Name, _controlType is "MultiListBox" or "MultiSelect" or "CheckBoxGroup");
    }
    public bool Focusable { get; set; }
    public bool IsTabStop { get; set; }
    private string _regexPattern = string.Empty;
    public string RegexPattern
    {
        get => _regexPattern;
        set
        {
            if (Type is not ("TextField" or "TextArea" or "PasswordField" or "EmailField" or "UrlField" or "TelField" or "RichTextField"))
                throw new XPScriptRuntimeException(5, "UIForm regex validation is only supported for text-entry fields.");
            var pattern = XPScriptRuntime.CStr(value);
            if (pattern.Length > 1024 || pattern.Any(char.IsControl))
                throw new XPScriptRuntimeException(5, "UIForm regex pattern is invalid.");
            if (pattern.Length > 0)
            {
                try { _ = new System.Text.RegularExpressions.Regex(pattern, System.Text.RegularExpressions.RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(250)); }
                catch (ArgumentException ex) { throw new XPScriptRuntimeException(5, "UIForm regex pattern is invalid: " + ex.Message); }
            }
            _regexPattern = pattern;
        }
    }
    public DateTime? DateMinimum { get; set; }
    public DateTime? DateMaximum { get; set; }
    public TimeOnly? TimeMinimum { get; set; }
    public TimeOnly? TimeMaximum { get; set; }
    public DateTime? DateTimeMinimum { get; set; }
    public DateTime? DateTimeMaximum { get; set; }
    public DateTime? MonthMinimum { get; set; }
    public DateTime? MonthMaximum { get; set; }
    public string ValidationError { get; internal set; } = string.Empty;
    public void SetValidationError(object? message) => ValidationError = XPScriptRuntime.CStr(message).Trim();
    public void ClearValidationError() => ValidationError = string.Empty;
    public void SetDateRange(object? minimum, object? maximum)
    {
        if (Type != "DateField") throw new XPScriptRuntimeException(5, "UIForm date range validation is only supported for DateField.");
        if (minimum?.GetType().Name != "XpDate" || maximum?.GetType().Name != "XpDate" ||
            !XPScriptUIDateRuntime.TryGetDate(minimum, out var minValue) || !XPScriptUIDateRuntime.TryGetDate(maximum, out var maxValue))
            throw new XPScriptRuntimeException(13, "UIForm date range limits must be XPscript Date values.");
        var min = minValue.Date;
        var max = maxValue.Date;
        if (max < min) throw new XPScriptRuntimeException(5, "UIForm date range is invalid.");
        DateMinimum = min;
        DateMaximum = max;
    }
    public void SetTimeRange(object? minimum, object? maximum)
    {
        if (Type != "TimeField") throw new XPScriptRuntimeException(5, "UIForm time range validation is only supported for TimeField.");
        var minDate = RequireDateValue(minimum, "time");
        var maxDate = RequireDateValue(maximum, "time");
        var min = TimeOnly.FromDateTime(minDate);
        var max = TimeOnly.FromDateTime(maxDate);
        if (max < min) throw new XPScriptRuntimeException(5, "UIForm time range is invalid.");
        TimeMinimum = min;
        TimeMaximum = max;
    }
    public void SetDateTimeRange(object? minimum, object? maximum)
    {
        if (Type != "DateTimeField") throw new XPScriptRuntimeException(5, "UIForm date/time range validation is only supported for DateTimeField.");
        var min = RequireDateValue(minimum, "date/time");
        var max = RequireDateValue(maximum, "date/time");
        if (max < min) throw new XPScriptRuntimeException(5, "UIForm date/time range is invalid.");
        DateTimeMinimum = min;
        DateTimeMaximum = max;
    }
    public void SetMonthRange(object? minimum, object? maximum)
    {
        if (Type != "MonthField") throw new XPScriptRuntimeException(5, "UIForm month range validation is only supported for MonthField.");
        var min = RequireDateValue(minimum, "month");
        var max = RequireDateValue(maximum, "month");
        if (max < min) throw new XPScriptRuntimeException(5, "UIForm month range is invalid.");
        MonthMinimum = min;
        MonthMaximum = max;
    }
    private static DateTime RequireDateValue(object? value, string rangeKind)
    {
        if (XPScriptUIDateRuntime.TryGetDate(value, out var date) is false)
            throw new XPScriptRuntimeException(13, $"UIForm {rangeKind} range limits must be XPscript Date/DateTime values.");
        return date;
    }
    public void SetRequired(object? required)
    {
        if (Type == "HiddenField" && Convert.ToBoolean(required, System.Globalization.CultureInfo.CurrentCulture))
            throw new XPScriptRuntimeException(5, "UIForm HiddenField cannot be marked required.");
        Required = Convert.ToBoolean(required, System.Globalization.CultureInfo.CurrentCulture);
    }
    public void SetRegexValidation(object? pattern)
    {
        RegexPattern = XPScriptRuntime.CStr(pattern);
    }
    public void SetLength(object? minLength, object? maxLength)
    {
        int min;
        int max;
        try
        {
            min = Convert.ToInt32(minLength, System.Globalization.CultureInfo.CurrentCulture);
            max = Convert.ToInt32(maxLength, System.Globalization.CultureInfo.CurrentCulture);
        }
        catch (Exception ex) when (ex is InvalidCastException or FormatException or OverflowException)
        {
            throw new XPScriptRuntimeException(13, "UIForm text length limits must be Integer values.");
        }
        if (min < 0 || max < min)
            throw new XPScriptRuntimeException(5, "UIForm text length range is invalid.");
        EnsureTextLengthField();
        if (max < min) throw new XPScriptRuntimeException(5, "UIForm text length range is invalid.");
        _minLength = min;
        _maxLength = max;
    }

    private void EnsureTextLengthField()
    {
        if (Type is not ("TextField" or "TextArea" or "PasswordField" or "EmailField" or "UrlField" or "TelField" or "RichTextField"))
            throw new XPScriptRuntimeException(5, "UIForm length validation is only supported for text fields.");
    }

    public void SetNumberRange(object? minimum, object? maximum)
    {
        decimal min;
        decimal max;
        try
        {
            min = Convert.ToDecimal(minimum, System.Globalization.CultureInfo.InvariantCulture);
            max = Convert.ToDecimal(maximum, System.Globalization.CultureInfo.InvariantCulture);
        }
        catch (Exception ex) when (ex is InvalidCastException or FormatException or OverflowException)
        {
            throw new XPScriptRuntimeException(13, "UIForm numeric range limits must be numeric values.");
        }
        EnsureNumberRangeField();
        if (max < min) throw new XPScriptRuntimeException(5, "UIForm numeric range is invalid.");
        _minimum = min;
        _maximum = max;
    }

    private void EnsureNumberRangeField()
    {
        if (Type is not ("NumberField" or "RangeField" or "DecimalField" or "CurrencyField"))
            throw new XPScriptRuntimeException(5, "UIForm numeric range is only supported for number, range, decimal and currency fields.");
    }

    private string _imageSource = string.Empty;
    private string _imageAltText = string.Empty;
    private string _imageCertificateValidation = "Strict";
    public object ImageSource
    {
        get => _imageSource;
        set
        {
            EnsureControlType("Image", "UIImage.ImageSource");
            string? source = value as string;
            if (source is null) EncodeImageSource(value, ref source);
            if (source is null) throw new XPScriptRuntimeException(13, "UIImage.Source requires a string or XPImage object.");
            _imageSource = NormalizeMediaSource(source, "image");
        }
    }
    static partial void EncodeImageSource(object? value, ref string? source);
    public string ImageAltText
    {
        get => _imageAltText;
        set
        {
            EnsureControlType("Image", "UIImage.ImageAltText");
            var text = XPScriptRuntime.CStr(value);
            if (text.Length > 1024 || text.Any(char.IsControl))
                throw new XPScriptRuntimeException(5, "UIForm image alt text must contain at most 1024 characters and no control characters.");
            _imageAltText = text;
        }
    }
    public string ImageCertificateValidation
    {
        get => _imageCertificateValidation;
        set
        {
            EnsureControlType("Image", "UIImage.ImageCertificateValidation");
            var mode = (value ?? string.Empty).Trim();
            if (!(mode.Equals("Strict", StringComparison.OrdinalIgnoreCase) || mode.Equals("AllowSelfSigned", StringComparison.OrdinalIgnoreCase) || mode.Equals("Insecure", StringComparison.OrdinalIgnoreCase)))
                throw new XPScriptRuntimeException(5, "Image certificate validation must be Strict, AllowSelfSigned, or Insecure.");
            _imageCertificateValidation = mode;
        }
    }
    private void EnsureControlType(string expectedType, string api)
    {
        if (!_controlType.Equals(expectedType, StringComparison.OrdinalIgnoreCase))
            throw new XPScriptRuntimeException(5, $"{api} is only supported for UIImage components.");
    }
    public void SetSource(object? source) => ImageSource = source ?? string.Empty;
    public int LayoutRow { get; set; }
    public int LayoutColumn { get; set; }
    public int ColumnSpan { get; set; } = 1;
    public int RowSpan { get; set; } = 1;
    private string _regionId = string.Empty;
    private string _refreshTargetRegion = string.Empty;
    public string RegionId { get => _regionId; set => _regionId = value.Length == 0 ? string.Empty : NormalizeRegionId(value); }
    public string RefreshTargetRegion { get => _refreshTargetRegion; set => _refreshTargetRegion = value.Length == 0 ? string.Empty : NormalizeRegionId(value); }
    public string RefreshHandler { get; set; } = string.Empty;
    public string OnChangeHandler { get; set; } = string.Empty;
    public string OnPlay { get; set; } = string.Empty;
    public string OnPause { get; set; } = string.Empty;
    public string OnEnded { get; set; } = string.Empty;
    public string OnError { get; set; } = string.Empty;
    public string OnPlayHandler { get; set; } = string.Empty;
    public string OnPauseHandler { get; set; } = string.Empty;
    public string OnEndedHandler { get; set; } = string.Empty;
    public string OnErrorHandler { get; set; } = string.Empty;
    public void SetRefreshOnChange(object? targetRegion) => SetRefreshOnChange(targetRegion, string.Empty);
    public void SetRefreshOnChange(object? targetRegion, object? handlerName)
    {
        RefreshTargetRegion = XPScriptRuntime.CStr(targetRegion).Trim();
        var handler = XPScriptRuntime.CStr(handlerName).Trim();
        if (handler.Length > 0 && (handler.Length > 128 || !handler.All(ch => char.IsLetterOrDigit(ch) || ch == '_') || !char.IsLetter(handler[0]) && handler[0] != '_'))
            throw new XPScriptRuntimeException(5, "UIForm refresh handler name is invalid.");
        RefreshHandler = handler;
    }
    public string AutoCompleteProviderHandler { get => OnSearchHandler; set => OnSearchHandler = value ?? string.Empty; }
    public string OnSearch { get => AutoCompleteProviderHandler; set => AutoCompleteProviderHandler = value ?? string.Empty; }
    public void SetAutoCompleteProvider(object? handlerName)
    {
        if (_controlType is not ("LookupField" or "AutoCompleteField"))
            throw new XPScriptRuntimeException(5, "SetAutoCompleteProvider is only supported for UILookup and UIAutoComplete components.");
        var handler = XPScriptRuntime.CStr(handlerName).Trim();
        if (handler.Length == 0 || handler.Length > 128 ||
            !handler.All(ch => char.IsLetterOrDigit(ch) || ch == '_') ||
            !char.IsLetter(handler[0]) && handler[0] != '_')
            throw new XPScriptRuntimeException(5, "UI auto-complete provider handler name is invalid.");
        AutoCompleteProviderHandler = handler;
    }
    public bool UseEventCallback { get; set; }
    public object?[] EventCallbackArguments { get; set; } = [];
    public string OnClickHandler { get; set; } = string.Empty;
    public string OnDoubleClickHandler { get; set; } = string.Empty;
    public string OnRightClickHandler { get; set; } = string.Empty;
    public string OnFocusHandler { get; set; } = string.Empty;
    public string OnBlurHandler { get; set; } = string.Empty;
    public string OnKeyDownHandler { get; set; } = string.Empty;
    public string OnKeyUpHandler { get; set; } = string.Empty;
    public new bool Visible { get => base.Visible; set => base.Visible = value; }
    public bool Enabled { get => base.Enabled; set => base.Enabled = value; }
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
    public double? Width { get => _width; set => _width = NormalizeOptionalDimension(value, "Width"); }
    public double? Height { get => _height; set => _height = NormalizeOptionalDimension(value, "Height"); }
    public string Font { get => _font; set => _font = value ?? string.Empty; }
    public double? FontSize { get => _fontSize; set => _fontSize = NormalizeOptionalDimension(value, "FontSize"); }
    public string Placeholder { get; set; } = string.Empty;
    public string Tooltip { get; set; } = string.Empty;
    private string _tabName = string.Empty;
    public string TabName
    {
        get => _tabName;
        set
        {
            var tab = XPScriptRuntime.CStr(value).Trim();
            _tabName = tab.Length == 0 ? string.Empty : _owner?.NormalizeTabName(tab) ?? tab;
        }
    }

    private static double? NormalizeOptionalDimension(double? value, string name)
    {
        if (!value.HasValue) return null;
        if (double.IsNaN(value.Value) || double.IsInfinity(value.Value) || value.Value <= 0 || value.Value > 10000)
            throw new XPScriptRuntimeException(5, $"UIForm control {name} must be greater than 0 and no more than 10000.");
        return value;
    }
    public string IconName { get; set; } = string.Empty;
    public string YouTubeVideoId
    {
        get => _youTubeVideoId;
        internal set => _youTubeVideoId = value ?? string.Empty;
    }
    public bool RunOnLoad
    {
        get => _runOnLoad;
        set
        {
            EnsureWebView();
            _runOnLoad = value;
            if (_youTubeVideoId.Length > 0)
            {
                _webViewSource = YouTubeSource(_youTubeVideoId, value);
                if (_owner?.Visible == true) _ = WebViewCommand("navigate", _webViewSource);
            }
        }
    }

    public string Source
    {
        get
        {
            if (Type == "DocumentViewer") return _webViewSource;
            if (Type is "LookupField" or "AutoCompleteField") return DataSourceUrl;
            if (Type == "WebView") return _owner?.Visible == true ? WebViewCommand("source", null) : _webViewSource;
            if (Type is "Video" or "Audio") return _mediaSource;
            throw new XPScriptRuntimeException(5, "Source is only supported for WebView, Video and Audio fields.");
        }
        set
        {
            if (Type is "LookupField" or "AutoCompleteField")
            {
                DataSourceUrl = XPScriptUIAdditionalFieldRuntime.AbsoluteHttpUrl(value);
                if (!OptionsConfiguredExplicitly)
                {
                    _options.Clear();
                    RemoteOptions.Clear();
                    OptionsLoadedFromSource = false;
                }
                return;
            }
            if (Type is "Video" or "Audio")
            {
                _mediaSource = NormalizeMediaSource(value);
                _mediaPosition = 0;
                _mediaDuration = 0;
                _mediaIsPlaying = false;
                if (_owner?.Visible == true) TryDesktopMediaCommand("source", _mediaSource);
                return;
            }
            EnsureWebView();
            _webViewSource = NormalizeWebViewUrl(value);
            _webViewHtml = string.Empty;
            if (_owner?.Visible == true) _ = WebViewCommand("navigate", _webViewSource);
        }
    }

    public object? DocumentSource
    {
        get => Type == "DocumentViewer" ? _webViewSource : throw new XPScriptRuntimeException(5, "DocumentSource is only supported for UIDocumentViewer.");
        set
        {
            if (Type != "DocumentViewer") throw new XPScriptRuntimeException(5, "DocumentSource is only supported for UIDocumentViewer.");
            if (value is byte[] bytes) _webViewSource = DocumentViewerDataUrl(bytes);
            else if (value is System.Array) _webViewSource = DocumentViewerDataUrl(LSArrayRuntime.ByteVector(value) ?? []);
            else if (value is string documentSource) _webViewSource = NormalizeWebViewUrl(documentSource);
            else throw new XPScriptRuntimeException(13, "UIDocumentViewer.Source requires a URL/path string or PDF byte array.");
            _webViewHtml = string.Empty;
            _documentViewerHtml = string.Empty;
            if (_owner?.Visible == true) _ = WebViewCommand("navigate", _webViewSource);
        }
    }

    internal static string DocumentViewerDataUrl(byte[] bytes)
    {
        ArgumentNullException.ThrowIfNull(bytes);
        if (bytes.Length > 2L * 1024 * 1024) throw new XPScriptRuntimeException(5, "UIDocumentViewer PDF byte source exceeds the 2 MiB inline limit; use a file or URL for larger documents.");
        if (bytes.Length < 5 || bytes[0] != (byte)'%' || bytes[1] != (byte)'P' || bytes[2] != (byte)'D' || bytes[3] != (byte)'F' || bytes[4] != (byte)'-')
            throw new XPScriptRuntimeException(5, "UIDocumentViewer byte source must contain a PDF document.");
        return "data:application/pdf;base64," + Convert.ToBase64String(bytes);
    }

    private static string YouTubeSource(string id, bool runOnLoad)
        => "https://www.youtube.com/embed/" + id + (runOnLoad ? "?autoplay=1" : string.Empty);
    public long PlaybackPosition
    {
        get { EnsureMedia(); return ReadDesktopMediaLong("position", _mediaPosition); }
        set { EnsureMedia(); _mediaPosition = Math.Max(0, value); TryDesktopMediaCommand("position", _mediaPosition.ToString(System.Globalization.CultureInfo.InvariantCulture)); }
    }
    public long PositionMilliseconds { get => PlaybackPosition; set => PlaybackPosition = value; }
    public long Duration { get { EnsureMedia(); return ReadDesktopMediaLong("duration", _mediaDuration); } internal set { EnsureMedia(); _mediaDuration = Math.Max(0, value); } }
    public double Volume
    {
        get { EnsureMedia(); return _mediaVolume; }
        set { EnsureMedia(); if (value < 0 || value > 1) throw new XPScriptRuntimeException(5, "UIForm media Volume must be between 0 and 1."); _mediaVolume = value; TryDesktopMediaCommand("volume", value.ToString(System.Globalization.CultureInfo.InvariantCulture)); }
    }
    public bool AutoPlay { get { EnsureMedia(); return _mediaAutoPlay; } set { EnsureMedia(); _mediaAutoPlay = value; TryDesktopMediaCommand("autoplay", value ? "true" : "false"); } }
    public bool Loop { get { EnsureMedia(); return _mediaLoop; } set { EnsureMedia(); _mediaLoop = value; TryDesktopMediaCommand("loop", value ? "true" : "false"); } }
    public bool Muted { get { EnsureMedia(); return _mediaMuted; } set { EnsureMedia(); _mediaMuted = value; TryDesktopMediaCommand("muted", value ? "true" : "false"); } }
    public double PlaybackRate
    {
        get { EnsureMedia(); return _mediaPlaybackRate; }
        set { EnsureMedia(); if (value <= 0) throw new XPScriptRuntimeException(5, "UIForm media PlaybackRate must be greater than zero."); _mediaPlaybackRate = value; TryDesktopMediaCommand("rate", value.ToString(System.Globalization.CultureInfo.InvariantCulture)); }
    }
    public bool IsPlaying { get { EnsureMedia(); return ReadDesktopMediaBool("playing", _mediaIsPlaying); } }
    public void Play() { EnsureMedia(); _mediaIsPlaying = true; TryDesktopMediaCommand("play", null); }
    public void Pause() { EnsureMedia(); _mediaIsPlaying = false; TryDesktopMediaCommand("pause", null); }
    public double Value
    {
        get
        {
            if (string.Equals(_controlType, "RangeField", StringComparison.Ordinal)) return _rangeValue;
            EnsureProgress();
            return _progressValue;
        }
        set
        {
            if (string.Equals(_controlType, "RangeField", StringComparison.Ordinal))
            {
                EnsureSlider();
                if (double.IsNaN(value) || double.IsInfinity(value)) throw new XPScriptRuntimeException(5, "UIForm Slider Value must be finite.");
                if (Minimum.HasValue && value < (double)Minimum.Value || Maximum.HasValue && value > (double)Maximum.Value)
                    throw new XPScriptRuntimeException(5, "UIForm Slider Value is outside its configured range.");
                _rangeValue = value;
                return;
            }
            EnsureProgress();
            if (double.IsNaN(value) || double.IsInfinity(value) || value < 0 || value > 1)
                throw new XPScriptRuntimeException(5, "UIForm ProgressBar Value must be between 0 and 1.");
            _progressValue = value;
        }
    }
    public bool IsIndeterminate
    {
        get => Type == "ProgressBar" ? _progressIndeterminate : EnsureActivityIndicatorValue();
        set { EnsureProgress(); _progressIndeterminate = value; }
    }
    public bool IsRunning
    {
        get { EnsureActivityIndicator(); return _activityRunning; }
        set { EnsureActivityIndicator(); _activityRunning = value; }
    }
    public string Html
    {
        get { EnsureWebViewBackedComponent(); return _webViewHtml; }
        set
        {
            EnsureWebViewBackedComponent();
            _webViewHtml = value ?? string.Empty;
            if (Type == "DocumentViewer") { _documentViewerHtml = _webViewHtml; _webViewSource = "about:blank"; }
            if (_owner?.Visible == true) _ = WebViewCommand("html", _webViewHtml);
        }
    }
    public string UserAgent
    {
        get => Type == "WebView" && _owner?.Visible == true ? WebViewCommand("useragent:get", null) : _webViewUserAgent;
        set { EnsureWebView(); _webViewUserAgent = value ?? string.Empty; if (_owner?.Visible == true) _ = WebViewCommand("useragent:set", _webViewUserAgent); }
    }
    public new string Background
    {
        get => Type == "WebView" ? _owner?.Visible == true ? WebViewCommand("background:get", null) : _webViewBackground : base.Background;
        set
        {
            if (Type != "WebView") { base.Background = value ?? string.Empty; return; }
            _webViewBackground = value ?? string.Empty;
            if (_owner?.Visible == true) _ = WebViewCommand("background:set", _webViewBackground);
        }
    }
    internal string ComponentBackground => base.Background;
    public bool CanGoBack => Type == "WebView" && _owner?.Visible == true && WebViewCommand("cangoback", null).Equals("true", StringComparison.OrdinalIgnoreCase);
    public bool CanGoForward => Type == "WebView" && _owner?.Visible == true && WebViewCommand("cangoforward", null).Equals("true", StringComparison.OrdinalIgnoreCase);
    public string AdapterInfo => Type == "WebView" && _owner?.Visible == true ? WebViewCommand("adapterinfo", null) : string.Empty;
    public string PlatformHandle => Type == "WebView" && _owner?.Visible == true ? WebViewCommand("platformhandle", null) : string.Empty;

    public void Navigate(object? url) { EnsureWebViewBackedComponent(); _webViewSource = NormalizeWebViewUrl(XPScriptRuntime.CStr(url)); _webViewHtml = string.Empty; if (Type == "DocumentViewer") _documentViewerHtml = string.Empty; if (_owner?.Visible == true) _ = WebViewCommand("navigate", _webViewSource); }
    public void NavigateToString(object? html) { EnsureWebViewBackedComponent(); _webViewHtml = XPScriptRuntime.CStr(html); if (Type == "DocumentViewer") _documentViewerHtml = _webViewHtml; if (_owner?.Visible == true) _ = WebViewCommand("html", _webViewHtml); }
    public string InvokeScript(object? script) { EnsureWebView(); return WebViewCommand("script", XPScriptRuntime.CStr(script)); }
    public bool GoBack() { EnsureWebView(); return WebViewCommand("back", null).Equals("true", StringComparison.OrdinalIgnoreCase); }
    public bool GoForward() { EnsureWebView(); return WebViewCommand("forward", null).Equals("true", StringComparison.OrdinalIgnoreCase); }
    public bool Refresh() { EnsureWebView(); return WebViewCommand("refresh", null).Equals("true", StringComparison.OrdinalIgnoreCase); }
    public bool Stop()
    {
        if (Type is "Video" or "Audio")
        {
            _mediaIsPlaying = false;
            _mediaPosition = 0;
            TryDesktopMediaCommand("stop", null);
            return true;
        }
        EnsureWebView();
        return WebViewCommand("stop", null).Equals("true", StringComparison.OrdinalIgnoreCase);
    }
    public void ShowPrintUI() { EnsureWebViewBackedComponent(); _ = WebViewCommand("print", null); }
    public void PrintToPdf(object? path) { EnsureWebViewBackedComponent(); _ = WebViewCommand("pdf", XPScriptRuntime.CStr(path)); }
    public void Copy() { EnsureWebView(); _ = WebViewCommand("copy", null); }
    public void Cut() { EnsureWebView(); _ = WebViewCommand("cut", null); }
    public void Paste() { EnsureWebView(); _ = WebViewCommand("paste", null); }
    public void SelectAll() { EnsureWebView(); _ = WebViewCommand("selectall", null); }
    public void Undo() { EnsureWebView(); _ = WebViewCommand("undo", null); }
    public void Redo() { EnsureWebView(); _ = WebViewCommand("redo", null); }
    public string GetCookies() { EnsureWebView(); return WebViewCommand("cookies:get", null); }
    public void SetCookie(object? name, object? value, object? domain, object? path) { EnsureWebView(); _ = WebViewCommand("cookies:set", System.Text.Json.JsonSerializer.Serialize(new { name = XPScriptRuntime.CStr(name), value = XPScriptRuntime.CStr(value), domain = XPScriptRuntime.CStr(domain), path = XPScriptRuntime.CStr(path) })); }
    public void DeleteCookie(object? name, object? domain, object? path) { EnsureWebView(); _ = WebViewCommand("cookies:delete", System.Text.Json.JsonSerializer.Serialize(new { name = XPScriptRuntime.CStr(name), domain = XPScriptRuntime.CStr(domain), path = XPScriptRuntime.CStr(path) })); }
    public void ClearCookies() { EnsureWebView(); _ = WebViewCommand("cookies:clear", null); }

    internal string WebViewSource => _webViewSource;
    internal string WebViewHtml => _webViewHtml;
    internal string WebViewUserAgent => _webViewUserAgent;
    internal string WebViewBackground => _webViewBackground;

    private string WebViewCommand(string command, string? argument)
    {
        if (_owner?.Visible != true) throw new XPScriptRuntimeException(5, "UIForm WebView live functions require the field to be attached to a visible form.");
        return XPScriptUIDesktopAdapter.WebViewCommand(_owner.InstanceId, Name, command, argument);
    }
    private void EnsureWebView() { if (Type != "WebView") throw new XPScriptRuntimeException(5, "This UIForm field is not a WebView."); }
    private void EnsureWebViewBackedComponent() { if (Type is not ("WebView" or "DocumentViewer")) throw new XPScriptRuntimeException(5, "This UIForm field is not a WebView-backed component."); }
    private void EnsureMedia() { if (Type is not ("Video" or "Audio")) throw new XPScriptRuntimeException(5, "This UIForm field is not a media field."); }
    private void TryDesktopMediaCommand(string command, string? argument)
    {
        if (Type is not ("Video" or "Audio") || _owner?.Visible != true) return;
        try
        {
            var mauiHost = System.Type.GetType("XPScriptUIMauiAdapter", false);
            var mauiCommand = mauiHost?.GetMethod("MediaCommand", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
            if (mauiCommand is not null)
            {
                mauiCommand.Invoke(null, [_owner.InstanceId, Name, command, argument]);
                return;
            }
            var host = System.Type.GetType("XPScript.UI.Desktop.DesktopFormHost, XPScript.UI.Desktop", false);
            var method = host?.GetMethod("MediaCommand", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
            method?.Invoke(null, [_owner.InstanceId, Name, command, argument]);
        }
        catch (System.Reflection.TargetInvocationException ex) when (ex.InnerException is not null)
        {
            throw new XPScriptRuntimeException(5, "UIForm desktop media command failed: " + ex.InnerException.Message);
        }
    }
    private long ReadDesktopMediaLong(string command, long fallback)
    {
        var value = TryDesktopMediaQuery(command);
        return long.TryParse(value, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var parsed) ? Math.Max(0, parsed) : fallback;
    }
    private bool ReadDesktopMediaBool(string command, bool fallback)
        => bool.TryParse(TryDesktopMediaQuery(command), out var parsed) ? parsed : fallback;
    private string TryDesktopMediaQuery(string command)
    {
        if (Type is not ("Video" or "Audio") || _owner?.Visible != true) return string.Empty;
        try
        {
            var mauiHost = System.Type.GetType("XPScriptUIMauiAdapter", false);
            var mauiCommand = mauiHost?.GetMethod("MediaCommand", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
            if (mauiCommand is not null)
                return Convert.ToString(mauiCommand.Invoke(null, [_owner.InstanceId, Name, command, null]), System.Globalization.CultureInfo.InvariantCulture) ?? string.Empty;
            var host = System.Type.GetType("XPScript.UI.Desktop.DesktopFormHost, XPScript.UI.Desktop", false);
            var method = host?.GetMethod("MediaCommand", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
            return Convert.ToString(method?.Invoke(null, [_owner.InstanceId, Name, command, null]), System.Globalization.CultureInfo.InvariantCulture) ?? string.Empty;
        }
        catch (System.Reflection.TargetInvocationException ex) when (ex.InnerException is not null)
        {
            throw new XPScriptRuntimeException(5, "UIForm desktop media query failed: " + ex.InnerException.Message);
        }
    }
    private void EnsureProgress() { if (!string.Equals(_controlType, "ProgressBar", StringComparison.Ordinal)) throw new XPScriptRuntimeException(5, "This UIForm field is not a ProgressBar."); }
    private bool EnsureActivityIndicatorValue() { EnsureActivityIndicator(); return true; }
    private void EnsureActivityIndicator() { if (!string.Equals(_controlType, "ActivityIndicator", StringComparison.Ordinal)) throw new XPScriptRuntimeException(5, "This UIForm field is not an ActivityIndicator."); }
    private void EnsureSlider() { if (!string.Equals(_controlType, "RangeField", StringComparison.Ordinal)) throw new XPScriptRuntimeException(5, "This UIForm field is not a Slider."); }
    private static string NormalizeMediaSource(string? value)
    {
        var text = (value ?? string.Empty).Trim();
        if (text.Length == 0) return string.Empty;
        if (!Uri.TryCreate(text, UriKind.RelativeOrAbsolute, out var uri))
            throw new XPScriptRuntimeException(5, "UIForm media Source is invalid.");
        if (uri.IsAbsoluteUri)
        {
            if (uri.Scheme.Equals("data", StringComparison.OrdinalIgnoreCase) &&
                (uri.OriginalString.StartsWith("data:image/", StringComparison.OrdinalIgnoreCase) ||
                 uri.OriginalString.StartsWith("data:audio/", StringComparison.OrdinalIgnoreCase) ||
                 uri.OriginalString.StartsWith("data:video/", StringComparison.OrdinalIgnoreCase)))
                return uri.OriginalString;
            if (uri.Scheme is not ("http" or "https" or "file" or "content" or "android.resource"))
                throw new XPScriptRuntimeException(5, "UIForm media Source uses an unsupported URI scheme.");
            return uri.AbsoluteUri;
        }
        var normalized = text.Replace('\\', '/');
        if (normalized.StartsWith("/", StringComparison.Ordinal) || normalized.Split('/', StringSplitOptions.RemoveEmptyEntries).Any(segment => segment == ".."))
            throw new XPScriptRuntimeException(5, "UIForm media relative Source must stay within the application asset root.");
        return normalized.StartsWith("assets/", StringComparison.OrdinalIgnoreCase) ? normalized : "assets/" + normalized;
    }

    private static string NormalizeWebViewUrl(string? value)
    {
        var text = (value ?? string.Empty).Trim();
        if (text.Length == 0) return "about:blank";
        if (!Uri.TryCreate(text, UriKind.RelativeOrAbsolute, out var uri)) throw new XPScriptRuntimeException(5, "UIForm WebView Source is invalid.");
        if (uri.IsAbsoluteUri)
        {
            if (uri.Scheme is not ("http" or "https" or "file" or "about" or "data")) throw new XPScriptRuntimeException(5, "UIForm WebView Source uses an unsupported URI scheme.");
            return uri.AbsoluteUri;
        }
        var normalized = text.Replace('\\', '/');
        if (normalized.StartsWith("/", StringComparison.Ordinal) || normalized.Split('/', StringSplitOptions.RemoveEmptyEntries).Any(segment => segment == ".."))
            throw new XPScriptRuntimeException(5, "UIForm WebView relative Source must stay within the application asset root.");
        return normalized.StartsWith("assets/", StringComparison.OrdinalIgnoreCase) ? normalized : "assets/" + normalized;
    }

    private static string NormalizeMediaSource(object? value, string kind)
        => NormalizeMediaSource(XPScriptRuntime.CStr(value));
}

internal static class XPScriptUIDateRuntime
{
    public static bool TryGetDate(object? value, out DateTime date)
    {
        if (value is DateTime dateTime) { date = dateTime; return true; }
        if (value is not null && value.GetType().Name == "XpDate" && value.GetType().GetProperty("Value")?.GetValue(value) is DateTime wrapped)
        { date = wrapped; return true; }
        date = default;
        return false;
    }

    public static object Create(DateTime value)
    {
        var type = AppDomain.CurrentDomain.GetAssemblies()
            .SelectMany(assembly =>
            {
                try { return assembly.GetTypes(); }
                catch (System.Reflection.ReflectionTypeLoadException exception) { return exception.Types.OfType<Type>(); }
            })
            .FirstOrDefault(candidate => candidate.Name == "XpDate");
        if (type is null) throw new XPScriptRuntimeException(5, "XPscript Date runtime type is unavailable.");
        return Activator.CreateInstance(type, value) ?? throw new XPScriptRuntimeException(5, "Unable to create an XPscript Date value.");
    }
}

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

internal sealed class XPScriptUITabContainer : XPScriptUIComponent
{
    private readonly XPScriptUIForm _form;
    private readonly string _name;
    private string _tabPlacement = "Top";

    internal XPScriptUITabContainer(XPScriptUIForm form, string name) : base(form, "TabContainer")
    {
        _form = form;
        _name = name;
        Id = name;
    }

    public string Name => _name;
    public string TabPlacement
    {
        get => _tabPlacement;
        set
        {
            var placement = XPScriptRuntime.CStr(value).Trim();
            if (!placement.Equals("Top", StringComparison.OrdinalIgnoreCase) && !placement.Equals("Bottom", StringComparison.OrdinalIgnoreCase))
                throw new XPScriptRuntimeException(5, "UITabContainer TabPlacement must be Top or Bottom.");
            _tabPlacement = placement.Equals("Bottom", StringComparison.OrdinalIgnoreCase) ? "Bottom" : "Top";
            _form.TabPlacement = _tabPlacement;
        }
    }

    public string VisibleTab => _form.GetType().GetProperty("ActiveTab")?.GetValue(_form)?.ToString() ?? string.Empty;
    public XPScriptUITab AddTab(object? name, object? label)
        => (XPScriptUITab)(_form.GetType().GetMethod("AddTab")?.Invoke(_form, [name, label]) ?? throw new XPScriptRuntimeException(5, "UIListView tab support is unavailable."));
    public void SetVisibleTab(object? name)
        => _form.GetType().GetMethod("SetActiveTab")?.Invoke(_form, [name]);
}

internal sealed class XPScriptUIButton : XPScriptUIComponent
{
    public XPScriptUIButton()
        : base(null, "Button")
    {
    }
    public required string Name { get; init; }
    public required string Label { get; set; }
    public required string Handler { get; set; }
    public string OnClick { get => Handler; set => Handler = value ?? string.Empty; }
    public bool UseEventCallback { get; set; }
    public object?[] EventCallbackArguments { get; set; } = [];
    public string OnDoubleClickHandler { get; set; } = string.Empty;
    public string OnRightClickHandler { get; set; } = string.Empty;
    public string OnFocusHandler { get; set; } = string.Empty;
    public string OnBlurHandler { get; set; } = string.Empty;
    public string OnKeyDownHandler { get; set; } = string.Empty;
    public string OnKeyUpHandler { get; set; } = string.Empty;
    public string Result { get; set; } = string.Empty;
    public string Style { get; set; } = "Default";
    public string Icon { get; set; } = string.Empty;
    public string Image { get; set; } = string.Empty;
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
    public int LayoutRow { get; set; }
    public int LayoutColumn { get; set; }
    public int ColumnSpan { get; set; } = 1;
    public int RowSpan { get; set; } = 1;
    public bool Visible { get => base.Visible; set => base.Visible = value; }
    public bool Enabled { get => base.Enabled; set => base.Enabled = value; }
}

internal sealed partial class XPScriptUIForm : XPScriptUIComponent
{
    private string _title;
    private readonly string _instanceId = Guid.NewGuid().ToString("N");
    private bool _visible;
    private bool _modal;
    public string DialogResult { get; set; } = string.Empty;
    private int? _width;
    private int? _height;
    private bool _resizable;
    private int _top = -1;
    private int _left = -1;
    private int _right = -1;
    private int _bottom = -1;
    private bool _center;
    private string _bootText = string.Empty;
    private string _bootImage = string.Empty;
    private XPScriptJsonObject _data = XPScriptNativeJson.CreateObject();
    private readonly Dictionary<string, object?> _typedFieldValues = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<XPScriptUIField> _fields = [];
    private readonly Dictionary<string, XPScriptUIGrid> _grids = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<XPScriptUIComponent> _components = [];
    private readonly List<(string Name, string Command)> _mediaCommands = [];
    private readonly List<XPScriptUIButton> _buttons = [];
    private int _gridColumns = 1;
    private string _theme = "System";
    private readonly List<XPScriptUITab> _tabs = [];
    private string _activeTab = string.Empty;
    private string _initialFocus = string.Empty;
    private string _announcement = string.Empty;
    private string _announcementPriority = "Polite";
    private readonly HashSet<string> _requestedRefreshRegions = new(StringComparer.Ordinal);
    private bool _refreshAllRequested;
    private string _navigationTarget = string.Empty;
    private string _navigationParameterName = string.Empty;
    private string _navigationParameterValue = string.Empty;
    private double _cornerRadius;
    private double? _defaultControlWidth;
    private double? _defaultControlHeight;
    private string _defaultFont = string.Empty;
    private double? _defaultFontSize;
    public string OnRightClickHandler { get; set; } = string.Empty;
    public string OnRightClick { get => OnRightClickHandler; set => OnRightClickHandler = value ?? string.Empty; }
    public void SetOnRightClick(object? handlerName) => OnRightClick = XPScriptRuntime.CStr(handlerName).Trim();

    internal XPScriptUIForm(string title, int? width, int? height, bool resizable)
        : base(null, "UIForm")
    {
        AttachOwner(this);
        _title = title;
        _width = width;
        _height = height;
        _resizable = resizable;
    }

    public string Title { get => _title; set => _title = value ?? string.Empty; }
    public string InitialFocus { get => _initialFocus; set => _initialFocus = XPScriptRuntime.CStr(value).Trim(); }
    public string FocusedField => XPScriptUIDesktopAdapter.TryGetFocusedField(InstanceId, _initialFocus);
    public bool ValidationSummary { get; set; } = true;
    public bool FocusFirstError { get; set; } = true;
    public bool AnnounceValidationErrors { get; set; } = true;
    public bool HasValidationErrors => _fields.Any(candidate => candidate.ValidationError.Length > 0);
    internal string AccessibilityAnnouncement => _announcement;
    internal string AccessibilityAnnouncementPriority => _announcementPriority;
    public XPScriptJsonArray ValidationErrors
    {
        get
        {
            var result = XPScriptNativeJson.CreateArray();
            foreach (var candidate in _fields.Where(item => item.ValidationError.Length > 0))
            {
                var error = XPScriptNativeJson.CreateObject();
                error.Set("fieldName", candidate.Name);
                error.Set("message", candidate.ValidationError);
                error.Set("code", "validation");
                error.Set("severity", "Error");
                result.Add(error);
            }
            return result;
        }
    }
    public XPScriptJsonArray GetValidationErrors(object? name)
    {
        var result = XPScriptNativeJson.CreateArray();
        var message = FindField(name).ValidationError;
        if (message.Length > 0) result.Add(message);
        return result;
    }
    public void Focus(object? name)
    {
        var target = FindField(name);
        if (!target.Focusable || target.AccessibilityHidden) throw new XPScriptRuntimeException(5, $"UIForm field '{target.Name}' is not focusable.");
        foreach (var candidate in _fields) candidate.SetFocused(ReferenceEquals(candidate, target));
        _initialFocus = target.Name;
        XPScriptUIDesktopAdapter.FocusField(InstanceId, target.Name);
    }
    private void FocusHostTarget(string name)
    {
        var target = _fields.FirstOrDefault(candidate => candidate.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
        foreach (var candidate in _fields) candidate.SetFocused(target is not null && ReferenceEquals(candidate, target));
        if (target is not null) _initialFocus = target.Name;
        XPScriptUIDesktopAdapter.FocusField(InstanceId, name);
    }
    public void FocusFirst()
    {
        var field = OrderedFocusableFields().FirstOrDefault();
        if (field is not null) Focus(field.Name);
    }
    public void FocusFirstInvalid()
    {
        var field = OrderedFocusableFields().FirstOrDefault(candidate => candidate.ValidationError.Length > 0);
        if (field is not null) Focus(field.Name);
    }
    public void FocusNext() => MoveFocus(1);
    public void FocusPrevious() => MoveFocus(-1);
    public void Announce(object? message) => Announce(message, "Polite");
    public void Announce(object? message, object? priority)
    {
        _announcement = XPScriptRuntime.CStr(message);
        var value = XPScriptRuntime.CStr(priority).Trim();
        if (value.Length == 0 || value.Equals("Polite", StringComparison.OrdinalIgnoreCase)) _announcementPriority = "Polite";
        else if (value.Equals("Assertive", StringComparison.OrdinalIgnoreCase)) _announcementPriority = "Assertive";
        else throw new XPScriptRuntimeException(5, "UIForm announcement priority must be Polite or Assertive.");
        XPScriptUIDesktopAdapter.Announce(InstanceId, _announcement, _announcementPriority);
    }
    private IReadOnlyList<XPScriptUIField> OrderedFocusableFields() => _fields
        .Where(candidate => candidate.Enabled && candidate.Focusable && candidate.IsTabStop && !candidate.AccessibilityHidden)
        .OrderBy(candidate => candidate.TabIndex).ThenBy(candidate => _fields.IndexOf(candidate)).ToArray();
    private void MoveFocus(int direction)
    {
        var fields = OrderedFocusableFields();
        if (fields.Count == 0) return;
        var index = -1;
        for (var i = 0; i < fields.Count; i++)
            if (fields[i].Name.Equals(_initialFocus, StringComparison.OrdinalIgnoreCase)) { index = i; break; }
        index = direction > 0 ? (index + 1 + fields.Count) % fields.Count : (index - 1 + fields.Count) % fields.Count;
        Focus(fields[index].Name);
    }
    public string FormBackground { get; set; } = string.Empty;
    public new string Background { get => FormBackground; set => FormBackground = value ?? string.Empty; }
    public string TabPlacement { get; set; } = "Top";
    private static string NormalizeRegionId(object? value)
    {
        var region = XPScriptRuntime.CStr(value).Trim();
        if (region.Length is < 1 or > 128 || region.Any(ch => !(char.IsLetterOrDigit(ch) || ch is '_' or '-')))
            throw new XPScriptRuntimeException(5, "UIForm region ID must contain between 1 and 128 valid characters.");
        return region;
    }
    public int Width { get => _width ?? 0; set { if (value <= 0) throw new XPScriptRuntimeException(5, "UIForm width must be greater than zero."); _width = value; } }
    public int Height { get => _height ?? 0; set { if (value <= 0) throw new XPScriptRuntimeException(5, "UIForm height must be greater than zero."); _height = value; } }
    public bool Resizable { get => _resizable; set => _resizable = value; }
    public int Top { get => _top; set => _top = SetWindowEdge(value, _bottom, "Top", "Bottom"); }
    public int Left { get => _left; set => _left = SetWindowEdge(value, _right, "Left", "Right"); }
    public int Right { get => _right; set => _right = SetWindowEdge(value, _left, "Right", "Left"); }
    public int Bottom { get => _bottom; set => _bottom = SetWindowEdge(value, _top, "Bottom", "Top"); }
    public void Center()
    {
        _top = _left = _right = _bottom = -1;
        _center = true;
        if (_visible) XPScriptUIDesktopAdapter.Center(_instanceId);
    }
    public void BringToFront()
    {
        XPScriptUI.Activate(this);
        if (_visible) XPScriptUIDesktopAdapter.BringToFront(_instanceId);
    }
    public double CornerRadius
    {
        get => _cornerRadius;
        set
        {
            if (double.IsNaN(value) || double.IsInfinity(value) || value < 0 || value > 1000)
                throw new XPScriptRuntimeException(5, "UIForm CornerRadius must be between 0 and 1000.");
            _cornerRadius = value;
            foreach (var item in _fields) item.CornerRadius = value;
        }
    }
    public double? DefaultControlWidth { get => _defaultControlWidth; set { _defaultControlWidth = NormalizeOptionalDimension(value, "DefaultControlWidth"); ApplyDefaults(); } }
    public double? DefaultControlHeight { get => _defaultControlHeight; set { _defaultControlHeight = NormalizeOptionalDimension(value, "DefaultControlHeight"); ApplyDefaults(); } }
    public string DefaultFont { get => _defaultFont; set { _defaultFont = value ?? string.Empty; ApplyDefaults(); } }
    public double? DefaultFontSize { get => _defaultFontSize; set { _defaultFontSize = NormalizeOptionalDimension(value, "DefaultFontSize"); ApplyDefaults(); } }
    public bool ShowDefaultButtons { get; set; } = true;
    public double? DefaultButtonCornerRadius { get; private set; }
    public bool Visible { get => _visible; set => _visible = value; }
    public bool Modal => _modal;
    internal string InstanceId => _instanceId;
    public string BootText { get => _bootText; set => _bootText = value ?? string.Empty; }
    public string BootImage
    {
        get => _bootImage;
        set
        {
            var text = (value ?? string.Empty).Trim();
            if (text.Length == 0) { _bootImage = string.Empty; return; }
            if (!Uri.TryCreate(text, UriKind.RelativeOrAbsolute, out var uri)) throw new XPScriptRuntimeException(5, "UIForm BootImage source is invalid.");
            if (uri.IsAbsoluteUri) { _bootImage = uri.AbsoluteUri; return; }
            var normalized = text.Replace('\\', '/');
            if (normalized.StartsWith("/", StringComparison.Ordinal) || normalized.Split('/', StringSplitOptions.RemoveEmptyEntries).Any(segment => segment == ".."))
                throw new XPScriptRuntimeException(5, "UIForm BootImage relative source must stay within the application asset root.");
            _bootImage = normalized.StartsWith("assets/", StringComparison.OrdinalIgnoreCase) ? normalized : "assets/" + normalized;
        }
    }
    public bool HasExplicitSize => _width.HasValue || _height.HasValue;
    internal bool Centered => _center;
    public object Data => _data;
    public int FieldCount => _fields.Count;
    public string ActiveTab
    {
        get => _activeTab;
        set => SetActiveTab(value);
    }
    public void SetActiveTab(object? name)
    {
        var value = XPScriptRuntime.CStr(name).Trim();
        var tab = _tabs.FirstOrDefault(item => item.Name.Equals(value, StringComparison.OrdinalIgnoreCase))
            ?? throw new XPScriptRuntimeException(5, $"UIForm tab '{value}' does not exist.");
        _activeTab = tab.Name;
    }
    public XPScriptUIButton AddButton(object? name, object? label, object? handlerName)
    {
        var buttonName = XPScriptRuntime.CStr(name).Trim();
        if (buttonName.Length is < 1 or > 128 || buttonName.Any(ch => !(char.IsLetterOrDigit(ch) || ch is '_' or '-')))
            throw new XPScriptRuntimeException(5, "UIForm button name is invalid.");
        if (_buttons.Any(button => button.Name.Equals(buttonName, StringComparison.OrdinalIgnoreCase)))
            throw new XPScriptRuntimeException(5, $"UIForm button '{buttonName}' already exists.");
        var button = new XPScriptUIButton
        {
            Id = buttonName,
            Name = buttonName,
            Label = XPScriptRuntime.CStr(label),
            Handler = XPScriptRuntime.CStr(handlerName).Trim(),
            Result = buttonName,
            CornerRadius = _cornerRadius
        };
        if (_defaultControlWidth.HasValue) button.Width = _defaultControlWidth;
        if (_defaultControlHeight.HasValue) button.Height = _defaultControlHeight;
        if (_defaultFont.Length > 0) button.Font = _defaultFont;
        if (_defaultFontSize.HasValue) button.FontSize = _defaultFontSize;
        if (!Add(button)) throw new XPScriptRuntimeException(5, $"UIForm button '{buttonName}' could not be added.");
        return button;
    }
    public XPScriptUIGrid AddGridColumns(object? columns)
    {
        int value;
        try { value = Convert.ToInt32(columns, System.Globalization.CultureInfo.InvariantCulture); }
        catch (Exception ex) when (ex is InvalidCastException or FormatException or OverflowException)
        { throw new XPScriptRuntimeException(13, "UIForm grid column count must be an Integer value."); }
        if (value is < 1 or > 64) throw new XPScriptRuntimeException(5, "UIForm grid column count must be between 1 and 64.");
        _gridColumns = value;
        var grid = new XPScriptUIGrid(this, value);
        if (!Add(grid)) throw new XPScriptRuntimeException(5, "UIForm default grid could not be added.");
        return grid;
    }
    public XPScriptUIGrid AddGrid(object? name, object? columns)
    {
        var gridName = XPScriptRuntime.CStr(name).Trim();
        if (gridName.Length is < 1 or > 128 || gridName.Any(ch => !(char.IsLetterOrDigit(ch) || ch is '_' or '-')))
            throw new XPScriptRuntimeException(5, "UIForm grid name is invalid.");
        if (_grids.ContainsKey(gridName)) throw new XPScriptRuntimeException(5, $"UIForm grid '{gridName}' already exists.");
        int value;
        try { value = Convert.ToInt32(columns, System.Globalization.CultureInfo.InvariantCulture); }
        catch (Exception ex) when (ex is InvalidCastException or FormatException or OverflowException)
        { throw new XPScriptRuntimeException(13, "UIForm grid column count must be an Integer value."); }
        if (value is < 1 or > 64) throw new XPScriptRuntimeException(5, "UIForm grid column count must be between 1 and 64.");
        var grid = new XPScriptUIGrid(this, value, gridName);
        if (!Add(grid)) throw new XPScriptRuntimeException(5, $"UIForm grid '{gridName}' could not be added.");
        return grid;
    }
    internal string NormalizeTabName(string tabName)
    {
        var tab = tabName.Trim();
        return _tabs.FirstOrDefault(item => item.Name.Equals(tab, StringComparison.OrdinalIgnoreCase))?.Name
            ?? throw new XPScriptRuntimeException(5, $"UIForm tab '{tab}' does not exist.");
    }
    internal IReadOnlyCollection<XPScriptUIGrid> Grids => _grids.Values;
    internal bool TryGetGridColumns(string name, out int columns)
    {
        if (_grids.TryGetValue(name, out var grid)) { columns = grid.Columns; return true; }
        columns = _gridColumns;
        return false;
    }
    internal bool HasFieldName(string name, XPScriptUIField? except = null) =>
        _fields.Any(field => !ReferenceEquals(field, except) && field.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
    public XPScriptUIComponent[] Components => _components.ToArray();
    public XPScriptUIComponent? GetComponentById(object? id)
    {
        var value = XPScriptRuntime.CStr(id).Trim();
        if (value.Length == 0) return null;
        return this.Id.Equals(value, StringComparison.OrdinalIgnoreCase)
            ? this
            : _components.FirstOrDefault(component => component.Id.Equals(value, StringComparison.OrdinalIgnoreCase));
    }
    public XPScriptUIComponent[] GetComponentsByType(object? type)
    {
        var value = XPScriptRuntime.CStr(type).Trim();
        return _components.Where(component => component.Type.Equals(value, StringComparison.OrdinalIgnoreCase)).ToArray();
    }

    public bool Add(object? component) => component is XPScriptUIComponent item && MoveComponent(item, this, null);

    public bool Insert(object? existingId, object? component)
    {
        if (component is not XPScriptUIComponent item || item is XPScriptUIForm) return false;
        var anchorId = XPScriptRuntime.CStr(existingId).Trim();
        var anchor = ChildComponents.FirstOrDefault(candidate => candidate.Id.Equals(anchorId, StringComparison.OrdinalIgnoreCase));
        return anchor is not null && MoveComponent(item, this, anchor);
    }

    internal bool MoveComponent(XPScriptUIComponent component, XPScriptUIComponent parent, XPScriptUIComponent? anchor)
    {
        if (component is XPScriptUIForm || ReferenceEquals(component, parent)) return false;
        if (component.Owner is not null && !ReferenceEquals(component.Owner, this)) return false;
        if (component.IsAdded && ReferenceEquals(component.Parent, parent) && anchor is null) return false;
        if (anchor is not null && !ReferenceEquals(anchor.Parent, parent)) return false;
        for (var ancestor = parent; ancestor is not null; ancestor = ancestor.Parent)
            if (ReferenceEquals(ancestor, component)) return false;
        if (component is XPScriptUIField field && _fields.Any(existing => !ReferenceEquals(existing, field) && existing.Name.Equals(field.Name, StringComparison.OrdinalIgnoreCase))) return false;
        if (component is XPScriptUIButton button && _buttons.Any(existing => !ReferenceEquals(existing, button) && existing.Name.Equals(button.Name, StringComparison.OrdinalIgnoreCase))) return false;
        if (component.Id.Length > 0 && _components.Any(existing => !ReferenceEquals(existing, component) && existing.Id.Equals(component.Id, StringComparison.OrdinalIgnoreCase))) return false;
        if (!_components.Contains(component) && !CanRegisterComponentTree(component)) return false;
        var oldParent = component.Parent;
        var oldIndex = oldParent?.IndexOfChild(component) ?? -1;
        if (ReferenceEquals(oldParent, parent) && (ReferenceEquals(anchor, component) || anchor is null && oldIndex == parent.ChildComponents.Count - 1)) return true;
        oldParent?.RemoveChild(component);
        component.AttachOwner(this);
        if (component is XPScriptUIField uiField)
        {
            if (uiField.Type == "Image") uiField.SetType("Image");
            uiField.AttachTo(this);
            uiField.CornerRadius = _cornerRadius;
            ApplyDefaults(uiField);
        }
        if (component is XPScriptUIButton uiButton)
        {
            if (uiButton.TabName.Length > 0) uiButton.TabName = NormalizeTabName(uiButton.TabName);
            uiButton.CornerRadius = _cornerRadius;
            if (_defaultControlWidth.HasValue) uiButton.Width = _defaultControlWidth;
            if (_defaultControlHeight.HasValue) uiButton.Height = _defaultControlHeight;
            if (_defaultFont.Length > 0) uiButton.Font = _defaultFont;
            if (_defaultFontSize.HasValue) uiButton.FontSize = _defaultFontSize;
        }
        if (component is XPScriptUIGrid uiGrid) uiGrid.AttachTo(this);
        if (component is XPScriptUIField movedField) _fields.Remove(movedField);
        if (component is XPScriptUIButton movedButton) _buttons.Remove(movedButton);
        var insertionIndex = anchor is null ? parent.ChildComponents.Count : parent.IndexOfChild(anchor) + 1;
        parent.InsertChildAt(component, insertionIndex);
        if (!_components.Contains(component)) RegisterComponentTree(component, parent);
        else component.Parent = parent;
        component.SetFocusHandler(FocusComponent);
        component.Parent = parent;
        component.MarkAdded();
        RebuildRenderOrder();
        return true;
    }

    private void FocusComponent(XPScriptUIComponent component)
    {
        if (component is not XPScriptUIField field || !field.Focusable || field.AccessibilityHidden || !IsVisibleThroughAncestors(field)) return;
        foreach (var candidate in _fields) candidate.SetFocused(ReferenceEquals(candidate, field));
        _initialFocus = field.Name;
    }

    private bool CanRegisterComponentTree(XPScriptUIComponent root)
    {
        var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var fieldNames = new HashSet<string>(_fields.Select(field => field.Name), StringComparer.OrdinalIgnoreCase);
        var buttonNames = new HashSet<string>(_buttons.Select(button => button.Name), StringComparer.OrdinalIgnoreCase);
        var pending = new Stack<XPScriptUIComponent>();
        pending.Push(root);
        while (pending.TryPop(out var component))
        {
            if (component.Owner is not null && !ReferenceEquals(component.Owner, this)) return false;
            if (component.Id.Length > 0 && (!ids.Add(component.Id) || _components.Any(existing => !ReferenceEquals(existing, component) && existing.Id.Equals(component.Id, StringComparison.OrdinalIgnoreCase)))) return false;
            if (component is XPScriptUIField field && !fieldNames.Add(field.Name)) return false;
            if (component is XPScriptUIButton button && !buttonNames.Add(button.Name)) return false;
            foreach (var child in component.ChildComponents) pending.Push(child);
        }
        return true;
    }

    private void RebuildRenderOrder()
    {
        _fields.Clear();
        _buttons.Clear();
        _grids.Clear();
        void Visit(XPScriptUIComponent parent)
        {
            foreach (var child in parent.ChildComponents)
            {
                if (child is XPScriptUIField field) _fields.Add(field);
                else if (child is XPScriptUIButton button) _buttons.Add(button);
                else if (child is XPScriptUIGrid grid && grid.Name.Length > 0) _grids[grid.Name] = grid;
                Visit(child);
            }
        }
        Visit(this);
    }
    public int GridColumns => _gridColumns;
    public XPScriptUIField GetField(object? name) => FindField(name);
    public void SetRefreshOnChange(object? sourceField, object? targetRegion)
        => SetRefreshOnChange(sourceField, targetRegion, string.Empty);
    public void SetRefreshOnChange(object? sourceField, object? targetRegion, object? handlerName)
    {
        var field = FindField(sourceField);
        var region = NormalizeRegionId(targetRegion);
        var handler = XPScriptRuntime.CStr(handlerName).Trim();
        if (handler.Length > 0 && (handler.Length > 128 || !handler.All(ch => char.IsLetterOrDigit(ch) || ch == '_') || !char.IsLetter(handler[0]) && handler[0] != '_'))
            throw new XPScriptRuntimeException(5, "UIForm refresh handler name is invalid.");
        field.RefreshTargetRegion = region;
        field.RefreshHandler = handler;
    }
    public void BindData(object? value)
    {
        _data = value switch
        {
            XPScriptJsonObject obj => obj,
            XPScriptJsonDocument document when document.Root.AsObject() is XPScriptJsonObject obj => obj,
            null => XPScriptNativeJson.CreateObject(),
            _ => throw new XPScriptRuntimeException(13, "UIForm.BindData requires a JsonObject or a JsonDocument with an object root.")
        };
        _typedFieldValues.Clear();
        foreach (var field in _fields)
        {
            if (_data.Contains(field.Name))
            {
                var boundValue = _data.Get(field.Name);
                if (field.Type is "DateField" or "TimeField" or "DateTimeField" or "MonthField" && XPScriptUIDateRuntime.TryGetDate(boundValue, out var boundDate))
                    _typedFieldValues[field.Name] = XPScriptUIDateRuntime.Create(boundDate);
            }
            ReconcileFieldChoiceValue(field);
        }
    }

    public XPScriptUIField AddTextField(object? name) => AddField(name, name, "TextField");
    public XPScriptUIField AddTextField(object? name, object? label) => AddField(name, label, "TextField");
    public XPScriptUIField AddTextArea(object? name) => AddField(name, name, "TextArea");
    public XPScriptUIField AddTextArea(object? name, object? label) => AddField(name, label, "TextArea");
    public XPScriptUIField AddNumberField(object? name) => AddField(name, name, "NumberField");
    public XPScriptUIField AddNumberField(object? name, object? label) => AddField(name, label, "NumberField");
    public XPScriptUIField AddRangeField(object? name) => AddField(name, name, "RangeField");
    public XPScriptUIField AddRangeField(object? name, object? label) => AddField(name, label, "RangeField");
    public XPScriptUIField AddSlider(object? name) => AddField(name, name, "RangeField");
    public XPScriptUIField AddSlider(object? name, object? label) => AddField(name, label, "RangeField");
    public XPScriptUIField AddCheckBox(object? name) => AddField(name, name, "CheckBox");
    public XPScriptUIField AddCheckBox(object? name, object? label) => AddField(name, label, "CheckBox");
    public XPScriptUIField AddSwitch(object? name) => AddField(name, name, "Switch");
    public XPScriptUIField AddSwitch(object? name, object? label) => AddField(name, label, "Switch");
    public XPScriptUIField AddIcon(object? name, object? icon)
    {
        var field = AddField(name, string.Empty, "Icon");
        field.IconName = XPScriptRuntime.CStr(icon).Trim();
        return field;
    }
    public XPScriptUIField AddIcon(object? name, object? icon, object? label)
    {
        var field = AddField(name, label, "Icon");
        field.IconName = XPScriptRuntime.CStr(icon).Trim();
        return field;
    }
    public XPScriptUIField AddCard(object? name) => AddField(name, name, "Card");
    public XPScriptUIField AddCard(object? name, object? label) => AddField(name, label, "Card");
    public XPScriptUIField AddPanel(object? name) => AddField(name, name, "Panel");
    public XPScriptUIField AddPanel(object? name, object? label) => AddField(name, label, "Panel");
    public XPScriptUIField AddScrollView(object? name) => AddField(name, name, "ScrollView");
    public XPScriptUIField AddScrollView(object? name, object? label) => AddField(name, label, "ScrollView");
    public XPScriptUIField AddDateField(object? name) => AddField(name, name, "DateField");
    public XPScriptUIField AddDateField(object? name, object? label) => AddField(name, label, "DateField");
    public XPScriptUIField AddTimeField(object? name) => AddField(name, name, "TimeField");
    public XPScriptUIField AddTimeField(object? name, object? label) => AddField(name, label, "TimeField");
    public XPScriptUIField AddDateTimeField(object? name) => AddField(name, name, "DateTimeField");
    public XPScriptUIField AddDateTimeField(object? name, object? label) => AddField(name, label, "DateTimeField");
    public XPScriptUIField AddMonthField(object? name) => AddField(name, name, "MonthField");
    public XPScriptUIField AddMonthField(object? name, object? label) => AddField(name, label, "MonthField");
    public XPScriptUIField AddColorField(object? name) => AddField(name, name, "ColorField");
    public XPScriptUIField AddColorField(object? name, object? label) => AddField(name, label, "ColorField");
    public XPScriptUIField AddEmailField(object? name) => AddField(name, name, "EmailField");
    public XPScriptUIField AddEmailField(object? name, object? label) => AddField(name, label, "EmailField");
    public XPScriptUIField AddUrlField(object? name) => AddField(name, name, "UrlField");
    public XPScriptUIField AddUrlField(object? name, object? label) => AddField(name, label, "UrlField");
    public XPScriptUIField AddPasswordField(object? name) => AddField(name, name, "PasswordField");
    public XPScriptUIField AddPasswordField(object? name, object? label) => AddField(name, label, "PasswordField");
    public XPScriptUIField AddSelect(object? name) => AddField(name, name, "Select");
    public XPScriptUIField AddSelect(object? name, object? label) => AddField(name, label, "Select");
    public XPScriptUIField NewField(object? name, object? label, object? type)
        => AddField(name, label, NormalizeControlType(type));
    public XPScriptUIField NewSelect(object? name) => AddSelect(name);
    public XPScriptUIField NewSelect(object? name, object? label) => AddSelect(name, label);
    public XPScriptUIFieldRegion NewFieldRegion(object? name, object? regionId)
    {
        var regionName = XPScriptRuntime.CStr(name).Trim();
        var region = XPScriptRuntime.CStr(regionId).Trim();
        if (region.Length is < 1 or > 128 || region.Any(ch => !(char.IsLetterOrDigit(ch) || ch is '_' or '-')))
            throw new XPScriptRuntimeException(5, "UIForm field region ID is invalid.");
        var result = new XPScriptUIFieldRegion(this, regionName, region);
        RegisterComponent(result);
        return result;
    }
    public XPScriptUIField AddListBox(object? name) => AddField(name, name, "ListBox");
    public XPScriptUIField AddListBox(object? name, object? label) => AddField(name, label, "ListBox");
    public XPScriptUIField AddListView(object? name) => AddField(name, name, "ListView");
    public XPScriptUIField AddListView(object? name, object? label) => AddField(name, label, "ListView");
    public XPScriptUIField AddMultiListBox(object? name) => AddField(name, name, "MultiListBox");
    public XPScriptUIField AddMultiListBox(object? name, object? label) => AddField(name, label, "MultiListBox");
    public XPScriptUIField AddRadioGroup(object? name) => AddField(name, name, "RadioGroup");
    public XPScriptUIField AddRadioGroup(object? name, object? label) => AddField(name, label, "RadioGroup");
    public XPScriptUIField AddHiddenField(object? name) => AddField(name, string.Empty, "HiddenField");
    public XPScriptUIField AddWebView(object? name) => AddField(name, string.Empty, "WebView");
    public XPScriptUIField AddVideo(object? name) => AddField(name, name, "Video");
    public XPScriptUIField AddVideo(object? name, object? label) => AddField(name, label, "Video");
    public XPScriptUIField AddYouTube(object? name, object? videoId) => AddYouTube(name, name, videoId);
    public XPScriptUIField AddYouTube(object? name, object? label, object? videoId)
    {
        var id = XPScriptRuntime.CStr(videoId).Trim();
        if (id.Length == 0 || id.Any(char.IsWhiteSpace) || id.Contains('/', StringComparison.Ordinal) || id.Contains('?', StringComparison.Ordinal))
            throw new XPScriptRuntimeException(5, "UIForm YouTube video id is invalid.");
        var field = AddField(name, label, "WebView");
        field.YouTubeVideoId = id;
        field.Source = "https://www.youtube.com/embed/" + id;
        return field;
    }
    public XPScriptUIField AddCarousel(object? name, params object?[] sources)
    {
        var field = AddField(name, name, "Carousel");
        foreach (var source in sources ?? []) field.CarouselSources.Add(NormalizeMediaSource(source, "carousel"));
        return field;
    }
    private static string NormalizeMediaSource(object? value, string kind)
        => XPScriptRuntime.CStr(value).Trim();
    public XPScriptUIField AddAudio(object? name) => AddField(name, name, "Audio");
    public XPScriptUIField AddAudio(object? name, object? label) => AddField(name, label, "Audio");
    public XPScriptUIField AddProgressBar(object? name) => AddField(name, string.Empty, "ProgressBar");
    public XPScriptUIField AddProgressBar(object? name, object? label) => AddField(name, label, "ProgressBar");
    public XPScriptUIField AddActivityIndicator(object? name) => AddField(name, string.Empty, "ActivityIndicator");
    public XPScriptUIField AddActivityIndicator(object? name, object? label) => AddField(name, label, "ActivityIndicator");

    public void PlayMedia(object? name) => QueueMediaCommand(name, "play");
    public void PauseMedia(object? name) => QueueMediaCommand(name, "pause");
    public void StopMedia(object? name) => QueueMediaCommand(name, "stop");

    private void QueueMediaCommand(object? nameValue, string command)
    {
        var field = FindField(nameValue);
        if (field.Type is not ("Video" or "Audio"))
            throw new XPScriptRuntimeException(5, "UIForm media commands require an Audio or Video field.");
        _mediaCommands.Add((field.Name, command));
    }
    public XPScriptUIField AddWebView(object? name, object? label) => AddField(name, label, "WebView");
    public XPScriptUIField AddMap(object? name) => AddMap(name, name);
    public XPScriptUIField AddMap(object? name, object? label)
    {
        var field = AddField(name, label, "Map");
        return field;
    }
    public XPScriptUIField AddDocumentViewer(object? name, object? source) => AddDocumentViewer(name, name, source);
    public XPScriptUIField AddDocumentViewer(object? name, object? label, object? source)
    {
        var field = AddField(name, label, "DocumentViewer");
        field.DocumentSource = XPScriptRuntime.CStr(source);
        return field;
    }
    public XPScriptUIField AddCameraPreview(object? name) => AddField(name, name, "CameraPreview");
    public XPScriptUIField AddCameraPreview(object? name, object? label) => AddField(name, label, "CameraPreview");

    public object? GetFieldValue(object? name)
    {
        var fieldName = NormalizeFieldName(name);
        if (_typedFieldValues.TryGetValue(fieldName, out var typedValue)) return typedValue;
        if (!_data.Contains(fieldName)) return string.Empty;
        var value = _data.Get(fieldName);
        if (value is null) return string.Empty;
        if (FindField(fieldName).Type is "DateField" or "TimeField" or "DateTimeField" or "MonthField")
        {
            if (XPScriptUIDateRuntime.TryGetDate(value, out _)) return value;
            if (DateTime.TryParse(XPScriptRuntime.CStr(value), System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var dateValue))
            {
                var parsedDateValue = XPScriptUIDateRuntime.Create(dateValue);
                return parsedDateValue;
            }
        }
        return value;
    }

    public string GetFieldValueString(object? name)
    {
        var value = GetFieldValue(name);
        var field = FindField(name);
        if (XPScriptUIDateRuntime.TryGetDate(value, out var date))
            return field.Type switch
            {
                "DateField" => date.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
                "TimeField" => date.ToString("HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture),
                "DateTimeField" => date.ToString("yyyy-MM-dd'T'HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture),
                "MonthField" => date.ToString("yyyy-MM", System.Globalization.CultureInfo.InvariantCulture),
                _ => date.ToString(System.Globalization.CultureInfo.CurrentCulture)
            };
        return XPScriptRuntime.CStr(value);
    }

    public object GetFieldValues(object? name)
    {
        var values = ReadSelectedValues(NormalizeFieldName(name));
        var result = XPScriptNativeJson.CreateArray();
        foreach (var value in values) result.Add(value);
        return result;
    }

    internal void SetFieldValue(object? name, object? value)
    {
        var fieldName = NormalizeFieldName(name);
        var exists = _data.Contains(fieldName);
        var isEmptyText = value is null || XPScriptRuntime.CStr(value).Length == 0;
        if (!exists && isEmptyText) return;
        var field = FindField(fieldName);
        if (field.Type is "Select" or "ListBox" or "RadioGroup" or "LookupField" or "AutoCompleteField")
        {
            var submitted = value switch
            {
                XPScriptJsonArray array => Enumerable.Range(0, array.Count).Select(index => XPScriptRuntime.CStr(array.Get(index))).ToArray(),
                System.Collections.IEnumerable sequence when value is not string => sequence.Cast<object?>().Select(XPScriptRuntime.CStr).ToArray(),
                _ => isEmptyText ? Array.Empty<string>() : [XPScriptRuntime.CStr(value)]
            };
            if (submitted.Length > 1)
                throw new XPScriptRuntimeException(5, $"UIForm choice field '{fieldName}' accepts only one selected value.");
            _data.Set(fieldName, submitted.Length == 0 ? string.Empty : NormalizeSubmittedOptionValues(field, submitted)[0]);
            return;
        }
        if (field.Type is "MultiListBox" or "MultiSelect" or "CheckBoxGroup")
        {
            var submitted = value switch
            {
                XPScriptJsonArray array => Enumerable.Range(0, array.Count).Select(index => XPScriptRuntime.CStr(array.Get(index))).ToArray(),
                System.Collections.IEnumerable sequence when value is not string => sequence.Cast<object?>().Select(XPScriptRuntime.CStr).ToArray(),
                _ => new[] { XPScriptRuntime.CStr(value) }
            };
            var selected = NormalizeSubmittedOptionValues(field, submitted);
            var jsonValues = XPScriptNativeJson.CreateArray();
            foreach (var item in selected) jsonValues.Add(item);
            _data.Set(fieldName, jsonValues);
            return;
        }
        if (field.Type == "FileField")
        {
            if (value is XPScriptJsonObject or XPScriptJsonArray)
            {
                _data.Set(fieldName, value);
                return;
            }
            if (isEmptyText)
            {
                _data.Set(fieldName, string.Empty);
                return;
            }
            throw new XPScriptRuntimeException(13, "UIFile value must be a file object or an array of file objects.");
        }
        _data.Set(fieldName, value ?? string.Empty);
        if (field.Type is "DateField" or "TimeField" or "DateTimeField" or "MonthField")
        {
            if (XPScriptUIDateRuntime.TryGetDate(value, out var dateValue)) _typedFieldValues[fieldName] = XPScriptUIDateRuntime.Create(dateValue);
            else if (DateTime.TryParse(XPScriptRuntime.CStr(value), System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out dateValue))
                _typedFieldValues[fieldName] = XPScriptUIDateRuntime.Create(dateValue);
            else _typedFieldValues.Remove(fieldName);
        }
    }

    private string DispatchDialogEvent(string eventToken, string eventValue)
    {
        var method = GetType().GetMethod("DispatchRegisteredEvent", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
        return method?.Invoke(this, [eventToken, eventValue]) as string ?? "{}";
    }

    private string SerializeDialogActionState()
    {
        var method = GetType().GetMethod("SerializeActionState", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
        return method?.Invoke(this, [null]) as string ?? "{}";
    }

    public string ShowDialog()
    {
        if (!XPScriptUIWebAdapter.IsAvailable)
            throw new XPScriptRuntimeException(5, "UIForm.ShowDialog requires a configured desktop UI backend or an active XPScript web request.");
        if (XPScriptUIWebAdapter.Method.Equals("POST", StringComparison.OrdinalIgnoreCase))
        {
            var eventToken = XPScriptUIWebAdapter.FormFirst("__xps_uiform_event").Trim();
            var separator = eventToken.IndexOf(':');
            var eventKind = separator > 0 ? eventToken[..separator] : string.Empty;
            var eventFieldName = separator > 0 && !eventKind.Equals("button", StringComparison.OrdinalIgnoreCase)
                ? eventToken[(separator + 1)..]
                : string.Empty;
            foreach (var field in _fields)
            {
                if (eventFieldName.Length > 0 && !field.Name.Equals(eventFieldName, StringComparison.OrdinalIgnoreCase))
                    continue;
                if (IsMultiValueType(field.Type)) ApplySubmittedValues(field, XPScriptUIWebAdapter.FormValues(field.Name));
                else ApplySubmittedValue(field, XPScriptUIWebAdapter.FormFirst(field.Name));
            }
            if (eventToken.Length > 0)
            {
                var eventValue = XPScriptUIWebAdapter.FormFirst("__xps_uiform_event_value");
                XPScriptUIWebAdapter.WriteJson(DispatchDialogEvent(eventToken, eventValue));
                return "Pending";
            }
            var submittedResult = XPScriptUIWebAdapter.FormFirst("__xps_uiform_result").Trim();
            DialogResult = submittedResult.Length > 0 ? submittedResult : "OK";
            return DialogResult;
        }
        XPScriptUIWebAdapter.WriteHtml(RenderWebForm());
        return "Pending";
    }

    private XPScriptUIField AddField(object? name, object? label, string type)
    {
        var fieldName = NormalizeFieldName(name);
        if (_fields.Any(field => field.Name.Equals(fieldName, StringComparison.OrdinalIgnoreCase)))
            throw new XPScriptRuntimeException(5, $"UIForm field '{fieldName}' already exists.");
        var field = new XPScriptUIField(fieldName, XPScriptRuntime.CStr(label), type);
        field.CornerRadius = _cornerRadius;
        ApplyDefaults(field);
        Add(field);
        return field;
    }

    private void RevalidateFieldOptions(object? name, object? values)
    {
        var field = FindField(name);
        field.SetOptions(values);
        ReconcileFieldChoiceValue(field);
    }

    internal void ReconcileFieldChoiceValue(XPScriptUIField field)
    {
        if (!_data.Contains(field.Name) || field.ChoiceOptions.Count == 0) return;
        if (field.Type is "Select" or "ListBox" or "RadioGroup")
        {
            var existing = XPScriptRuntime.CStr(_data.Get(field.Name));
            if (existing.Length == 0) return;
            var option = field.ChoiceOptions.FirstOrDefault(candidate =>
                candidate.Value.Equals(existing, StringComparison.Ordinal) || candidate.Text.Equals(existing, StringComparison.Ordinal));
            _data.Set(field.Name, option?.Value ?? string.Empty);
        }
        else if (IsMultiValueType(field.Type))
        {
            var retained = XPScriptNativeJson.CreateArray();
            var stored = _data.Get(field.Name);
            var existingValues = stored switch
            {
                XPScriptJsonArray array => Enumerable.Range(0, array.Count).Select(index => XPScriptRuntime.CStr(array.Get(index))).ToArray(),
                System.Collections.IEnumerable sequence when stored is not string => sequence.Cast<object?>().Select(XPScriptRuntime.CStr).ToArray(),
                null => Array.Empty<string>(),
                _ => new[] { XPScriptRuntime.CStr(stored) }
            };
            foreach (var existing in existingValues)
            {
                var option = field.ChoiceOptions.FirstOrDefault(candidate =>
                    candidate.Value.Equals(existing, StringComparison.Ordinal) || candidate.Text.Equals(existing, StringComparison.Ordinal));
                if (option is not null && !Enumerable.Range(0, retained.Count)
                        .Select(existingIndex => XPScriptRuntime.CStr(retained.Get(existingIndex)))
                        .Contains(option.Value, StringComparer.Ordinal))
                    retained.Add(option.Value);
            }
            _data.Set(field.Name, retained);
        }
    }

    internal void ClearFieldChoiceValue(object? name, bool multiple)
    {
        var fieldName = NormalizeFieldName(name);
        _data.Set(fieldName, multiple ? XPScriptNativeJson.CreateArray() : string.Empty);
    }

    private static string NormalizeControlType(object? value)
    {
        var type = XPScriptRuntime.CStr(value).Trim();
        if (type.Length is < 1 or > 64 || type.Any(ch => !char.IsLetterOrDigit(ch)))
            throw new XPScriptRuntimeException(5, "UIForm control type is invalid.");
        return type switch
        {
            "TextField" or "TextArea" or "NumberField" or "DateField" or "TimeField" or "DateTimeField" or
            "MonthField" or "ColorField" or "EmailField" or "UrlField" or "PasswordField" or "Select" or
            "ListBox" or "ListView" or "MultiListBox" or "MultiSelect" or "RadioGroup" or "CheckBox" or
            "Switch" or "RangeField" or "HiddenField" or "LookupField" or "AutoCompleteField" or "FileField" => type,
            _ => throw new XPScriptRuntimeException(5, $"UIForm control type '{type}' is not supported.")
        };
    }

    internal void RegisterComponent(XPScriptUIComponent component, XPScriptUIComponent? parent = null)
    {
        component.AttachOwner(this);
        var actualParent = parent ?? this;
        component.Parent = actualParent;
        if (!ReferenceEquals(actualParent, component) && !actualParent.ChildComponents.Contains(component))
            actualParent.InsertChildAt(component, actualParent.ChildComponents.Count);
        _components.Add(component);
        if (component.Id.Length > 0) SetComponentId(component, component.Id);
        if (component is XPScriptUIField { Type: "ListView" } listView) listView.PersistListSelection();
    }

    private void RegisterComponentTree(XPScriptUIComponent component, XPScriptUIComponent? parent = null)
    {
        RegisterComponent(component, parent);
        foreach (var child in component.ChildComponents)
            RegisterComponentTree(child, component);
    }

    internal void RegisterGrid(string name, XPScriptUIGrid grid)
    {
        if (name.Length == 0) return;
        if (_grids.TryGetValue(name, out var existing) && !ReferenceEquals(existing, grid))
            throw new XPScriptRuntimeException(5, $"UIForm grid '{name}' already exists.");
        _grids[name] = grid;
    }
    internal bool HasGrid(string name) => _grids.ContainsKey(name);

    internal void SetComponentId(XPScriptUIComponent component, string id)
    {
        if (id.Length > 0 && _components.Any(other => !ReferenceEquals(other, component) && other.Id.Equals(id, StringComparison.OrdinalIgnoreCase)) ||
            id.Length > 0 && !ReferenceEquals(component, this) && Id.Equals(id, StringComparison.OrdinalIgnoreCase))
            throw new XPScriptRuntimeException(5, $"UIForm component Id '{id}' is already in use.");
    }

    internal void SetComponentData(string name, object? value)
        => _data.Set(NormalizeFieldName(name), value);

    private void ApplyDefaults()
    {
        foreach (var item in _fields) ApplyDefaults(item);
        foreach (var button in _buttons)
        {
            if (_defaultControlWidth.HasValue) button.Width = _defaultControlWidth;
            if (_defaultControlHeight.HasValue) button.Height = _defaultControlHeight;
            if (_defaultFont.Length > 0) button.Font = _defaultFont;
            if (_defaultFontSize.HasValue) button.FontSize = _defaultFontSize;
            button.CornerRadius = _cornerRadius;
        }
    }

    private void ApplyDefaults(XPScriptUIField field)
    {
        field.CornerRadius = _cornerRadius;
        if (_defaultControlWidth.HasValue) field.Width = _defaultControlWidth;
        if (_defaultControlHeight.HasValue) field.Height = _defaultControlHeight;
        if (_defaultFont.Length > 0) field.Font = _defaultFont;
        if (_defaultFontSize.HasValue) field.FontSize = _defaultFontSize;
    }

    private static double? NormalizeOptionalDimension(double? value, string name)
    {
        if (!value.HasValue) return null;
        if (double.IsNaN(value.Value) || double.IsInfinity(value.Value) || value.Value <= 0 || value.Value > 10000)
            throw new XPScriptRuntimeException(5, $"UIForm control {name} must be greater than zero and at most 10000.");
        return value;
    }

    private static int SetWindowEdge(int value, int opposite, string name, string oppositeName)
    {
        if (value < -1) throw new XPScriptRuntimeException(5, $"UIForm {name} must be -1 or greater.");
        if (value >= 0 && opposite >= 0) throw new XPScriptRuntimeException(5, $"UIForm {name} and {oppositeName} cannot both be set.");
        return value;
    }

    internal XPScriptUIField FindField(object? name)
    {
        var fieldName = NormalizeFieldName(name);
        return _fields.FirstOrDefault(field => field.Name.Equals(fieldName, StringComparison.OrdinalIgnoreCase))
            ?? throw new XPScriptRuntimeException(5, $"UIForm field '{fieldName}' does not exist.");
    }

    private XPScriptUIButton FindButton(object? name)
    {
        var buttonName = XPScriptRuntime.CStr(name).Trim();
        return _buttons.FirstOrDefault(button => button.Name.Equals(buttonName, StringComparison.OrdinalIgnoreCase))
            ?? throw new XPScriptRuntimeException(5, $"UIForm button '{buttonName}' does not exist.");
    }

    private IReadOnlyList<string> ReadSelectedValues(string fieldName)
    {
        if (!_data.Contains(fieldName)) return Array.Empty<string>();
        var value = _data.Get(fieldName);
        if (value is XPScriptJsonArray array)
        {
            var values = new List<string>(array.Count);
            for (var i = 0; i < array.Count; i++)
            {
                var item = XPScriptRuntime.CStr(array.Get(i));
                var option = FindField(fieldName).ChoiceOptions.FirstOrDefault(candidate => candidate.Value.Equals(item, StringComparison.Ordinal) || candidate.Text.Equals(item, StringComparison.Ordinal));
                var stored = option?.Value ?? item;
                if (stored.Length > 0 && !values.Contains(stored, StringComparer.Ordinal)) values.Add(stored);
            }
            return values;
        }
        var scalar = XPScriptRuntime.CStr(value);
        if (scalar.Length == 0) return Array.Empty<string>();
        var selectedOption = FindField(fieldName).ChoiceOptions.FirstOrDefault(candidate => candidate.Value.Equals(scalar, StringComparison.Ordinal) || candidate.Text.Equals(scalar, StringComparison.Ordinal));
        return new[] { selectedOption?.Value ?? scalar };
    }

    private static IReadOnlyList<string> NormalizeSubmittedOptionValues(XPScriptUIField field, IReadOnlyList<string> submitted)
    {
        var result = new List<string>(submitted.Count);
        foreach (var item in submitted.Where(value => !string.IsNullOrEmpty(value)))
        {
            var option = field.ChoiceOptions.FirstOrDefault(candidate => candidate.Value.Equals(item, StringComparison.Ordinal) || candidate.Text.Equals(item, StringComparison.Ordinal));
            if (option is null) throw new XPScriptRuntimeException(5, $"UIForm field '{field.Name}' contains an unsupported option.");
            if (!result.Contains(option.Value, StringComparer.Ordinal)) result.Add(option.Value);
        }
        return result;
    }

    private void ApplySubmittedValues(XPScriptUIField field, IReadOnlyList<string> submitted)
    {
        if (!IsMultiValueType(field.Type))
            throw new XPScriptRuntimeException(5, "UIForm multi-value submission is not supported for this field.");

        var selected = NormalizeSubmittedOptionValues(field, submitted);
        if (field.Required && selected.Count == 0)
            throw new XPScriptRuntimeException(5, $"UIForm field '{field.Name}' is required.");
        if (selected.Count == 0 && !_data.Contains(field.Name)) return;
        var array = XPScriptNativeJson.CreateArray();
        foreach (var value in selected) array.Add(value);
        _data.Set(field.Name, array);
    }

    private void ApplySubmittedValue(XPScriptUIField field, string submitted)
    {
        var exists = _data.Contains(field.Name);
        if (field.Type == "PasswordField" && submitted.Length == 0 && exists)
            return;
        if (field.Required && submitted.Length == 0)
            throw new XPScriptRuntimeException(5, $"UIForm field '{field.Name}' is required.");
                if (field.Type is "TextField" or "TextArea" or "PasswordField" or "EmailField" or "UrlField" or "TelField")
        {
            if (field.MinLength.HasValue && submitted.Length < field.MinLength.Value)
                throw new XPScriptRuntimeException(5, $"UIForm field '{field.Name}' must contain at least {field.MinLength.Value} characters.");
            if (field.MaxLength.HasValue && submitted.Length > field.MaxLength.Value)
                throw new XPScriptRuntimeException(5, $"UIForm field '{field.Name}' must contain at most {field.MaxLength.Value} characters.");
        }
        if (submitted.Length > 0 && field.RegexPattern.Length > 0)
        {
            try
            {
                if (!System.Text.RegularExpressions.Regex.IsMatch(submitted, field.RegexPattern, System.Text.RegularExpressions.RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(250)))
                    throw new XPScriptRuntimeException(5, $"UIForm field '{field.Name}' does not match the required format.");
            }
            catch (System.Text.RegularExpressions.RegexMatchTimeoutException)
            {
                throw new XPScriptRuntimeException(5, $"UIForm field '{field.Name}' could not be validated in time.");
            }
        }

        switch (field.Type)
        {
            case "NumberField":
            case "RangeField":
                if (submitted.Length == 0) { if (exists) _data.Set(field.Name, string.Empty); return; }
                if (!decimal.TryParse(submitted, System.Globalization.NumberStyles.Number, System.Globalization.CultureInfo.InvariantCulture, out var number))
                    throw new XPScriptRuntimeException(13, $"UIForm field '{field.Name}' must contain a valid number.");
                if (field.Minimum.HasValue && number < field.Minimum.Value)
                    throw new XPScriptRuntimeException(5, $"UIForm field '{field.Name}' must be at least {field.Minimum.Value.ToString(System.Globalization.CultureInfo.InvariantCulture)}.");
                if (field.Maximum.HasValue && number > field.Maximum.Value)
                    throw new XPScriptRuntimeException(5, $"UIForm field '{field.Name}' must be at most {field.Maximum.Value.ToString(System.Globalization.CultureInfo.InvariantCulture)}.");
                _data.Set(field.Name, number);
                return;
            case "CheckBox":
            case "Switch":
                if (submitted.Length == 0) { if (exists) _data.Set(field.Name, false); return; }
                _data.Set(field.Name, submitted.Equals("1", StringComparison.OrdinalIgnoreCase) || submitted.Equals("true", StringComparison.OrdinalIgnoreCase) || submitted.Equals("on", StringComparison.OrdinalIgnoreCase));
                return;
            case "DateField":
                if (submitted.Length == 0) { if (exists) _data.Set(field.Name, string.Empty); _typedFieldValues.Remove(field.Name); return; }
                if (!DateTime.TryParseExact(submitted, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var dateValue))
                    throw new XPScriptRuntimeException(13, $"UIForm field '{field.Name}' must contain a valid date in yyyy-MM-dd format.");
                if (field.DateMinimum is { } dateMinimum && dateValue.Date < dateMinimum.Date)
                    throw new XPScriptRuntimeException(5, $"UIForm field '{field.Name}' must be on or after {dateMinimum.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture)}.");
                if (field.DateMaximum is { } dateMaximum && dateValue.Date > dateMaximum.Date)
                    throw new XPScriptRuntimeException(5, $"UIForm field '{field.Name}' must be on or before {dateMaximum.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture)}.");
                _data.Set(field.Name, dateValue.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture));
                _typedFieldValues[field.Name] = XPScriptUIDateRuntime.Create(dateValue);
                return;
            case "TimeField":
                if (submitted.Length == 0) { if (exists) _data.Set(field.Name, string.Empty); _typedFieldValues.Remove(field.Name); return; }
                if (!TimeOnly.TryParseExact(submitted, new[] { "HH:mm", "HH:mm:ss" }, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var timeValue))
                    throw new XPScriptRuntimeException(13, $"UIForm field '{field.Name}' must contain a valid time in HH:mm or HH:mm:ss format.");
                var timeDateValue = DateTime.Today.Add(timeValue.ToTimeSpan());
                if (field.TimeMinimum is { } timeMinimum && TimeOnly.FromDateTime(timeDateValue) < timeMinimum)
                    throw new XPScriptRuntimeException(5, $"UIForm field '{field.Name}' must be at or after {timeMinimum.ToString("HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture)}.");
                if (field.TimeMaximum is { } timeMaximum && TimeOnly.FromDateTime(timeDateValue) > timeMaximum)
                    throw new XPScriptRuntimeException(5, $"UIForm field '{field.Name}' must be at or before {timeMaximum.ToString("HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture)}.");
                _data.Set(field.Name, timeDateValue.ToString("HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture));
                _typedFieldValues[field.Name] = XPScriptUIDateRuntime.Create(timeDateValue);
                return;
            case "DateTimeField":
                if (submitted.Length == 0) { if (exists) _data.Set(field.Name, string.Empty); _typedFieldValues.Remove(field.Name); return; }
                if (!DateTime.TryParseExact(submitted, new[] { "yyyy-MM-dd'T'HH:mm", "yyyy-MM-dd'T'HH:mm:ss" }, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var dateTimeValue))
                    throw new XPScriptRuntimeException(13, $"UIForm field '{field.Name}' must contain a valid local date/time in yyyy-MM-ddTHH:mm or yyyy-MM-ddTHH:mm:ss format.");
                if (field.DateTimeMinimum is { } dateTimeMinimum && dateTimeValue < dateTimeMinimum)
                    throw new XPScriptRuntimeException(5, $"UIForm field '{field.Name}' must be on or after {dateTimeMinimum.ToString("yyyy-MM-dd'T'HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture)}.");
                if (field.DateTimeMaximum is { } dateTimeMaximum && dateTimeValue > dateTimeMaximum)
                    throw new XPScriptRuntimeException(5, $"UIForm field '{field.Name}' must be on or before {dateTimeMaximum.ToString("yyyy-MM-dd'T'HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture)}.");
                _data.Set(field.Name, dateTimeValue.ToString("yyyy-MM-dd'T'HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture));
                _typedFieldValues[field.Name] = XPScriptUIDateRuntime.Create(dateTimeValue);
                return;
            case "MonthField":
                if (submitted.Length == 0) { if (exists) _data.Set(field.Name, string.Empty); _typedFieldValues.Remove(field.Name); return; }
                if (!DateTime.TryParseExact(submitted, "yyyy-MM", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var monthValue))
                    throw new XPScriptRuntimeException(13, $"UIForm field '{field.Name}' must contain a valid month in yyyy-MM format.");
                if (field.MonthMinimum is { } monthMinimum && (monthValue.Year < monthMinimum.Year || monthValue.Year == monthMinimum.Year && monthValue.Month < monthMinimum.Month))
                    throw new XPScriptRuntimeException(5, $"UIForm field '{field.Name}' must be on or after {monthMinimum.ToString("yyyy-MM", System.Globalization.CultureInfo.InvariantCulture)}.");
                if (field.MonthMaximum is { } monthMaximum && (monthValue.Year > monthMaximum.Year || monthValue.Year == monthMaximum.Year && monthValue.Month > monthMaximum.Month))
                    throw new XPScriptRuntimeException(5, $"UIForm field '{field.Name}' must be on or before {monthMaximum.ToString("yyyy-MM", System.Globalization.CultureInfo.InvariantCulture)}.");
                _data.Set(field.Name, monthValue.ToString("yyyy-MM", System.Globalization.CultureInfo.InvariantCulture));
                _typedFieldValues[field.Name] = XPScriptUIDateRuntime.Create(monthValue);
                return;
            case "ColorField":
                if (submitted.Length == 0) { if (exists) _data.Set(field.Name, string.Empty); return; }
                if (!System.Text.RegularExpressions.Regex.IsMatch(submitted, "^#[0-9A-Fa-f]{6}$", System.Text.RegularExpressions.RegexOptions.CultureInvariant))
                    throw new XPScriptRuntimeException(13, $"UIForm field '{field.Name}' must contain a color in #RRGGBB format.");
                _data.Set(field.Name, submitted.ToLowerInvariant());
                return;
            case "EmailField":
                if (submitted.Length == 0) { if (exists) _data.Set(field.Name, string.Empty); return; }
                try
                {
                    var address = new System.Net.Mail.MailAddress(submitted);
                    if (!address.Address.Equals(submitted, StringComparison.OrdinalIgnoreCase)) throw new FormatException();
                }
                catch (FormatException)
                {
                    throw new XPScriptRuntimeException(13, $"UIForm field '{field.Name}' must contain a valid email address.");
                }
                _data.Set(field.Name, submitted);
                return;
            case "UrlField":
                if (submitted.Length == 0) { if (exists) _data.Set(field.Name, string.Empty); return; }
                if (!Uri.TryCreate(submitted, UriKind.Absolute, out var uri) || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
                    throw new XPScriptRuntimeException(13, $"UIForm field '{field.Name}' must contain an absolute HTTP or HTTPS URL.");
                _data.Set(field.Name, submitted);
                return;
            case "TelField":
                if (!exists && submitted.Length == 0) return;
                _data.Set(field.Name, submitted);
                return;
            case "Select":
            case "ListBox":
            case "RadioGroup":
                if (submitted.Length == 0) { if (exists) _data.Set(field.Name, string.Empty); return; }
                var selectedOption = NormalizeSubmittedOptionValues(field, [submitted])[0];
                _data.Set(field.Name, selectedOption);
                return;
            default:
                if (!exists && submitted.Length == 0) return;
                _data.Set(field.Name, submitted);
                return;
        }
    }

    private string RenderWebForm()
    {
        var html = new System.Text.StringBuilder();
        html.Append("<style>.xpscript-uiform-activity{display:inline-block;width:1rem;height:1rem;border:2px solid currentColor;border-right-color:transparent;border-radius:50%;vertical-align:middle}.xpscript-uiform-activity.is-running{animation:xpscript-uiform-spin .8s linear infinite}@keyframes xpscript-uiform-spin{to{transform:rotate(360deg)}}@media(prefers-reduced-motion:reduce){.xpscript-uiform-activity.is-running{animation:none;border-right-color:currentColor}}</style>");
        html.Append("<form method=\"post\" class=\"xpscript-uiform\"");
        if (!string.IsNullOrWhiteSpace(Background))
            html.Append(" style=\"background-color:").Append(System.Net.WebUtility.HtmlEncode(Background)).Append("\"");
        html.Append(">");
        if (_bootImage.Length > 0)
            html.Append("<img class=\"xpscript-uiform-boot-image\" src=\"").Append(System.Net.WebUtility.HtmlEncode(_bootImage)).Append("\" alt=\"\" aria-hidden=\"true\">");
        if (_bootText.Length > 0)
            html.Append("<div class=\"xpscript-uiform-boot-text\">").Append(System.Net.WebUtility.HtmlEncode(_bootText)).Append("</div>");
        if (_title.Length > 0) html.Append("<h1>").Append(System.Net.WebUtility.HtmlEncode(_title)).Append("</h1>");
        if (_tabs.Count > 0)
        {
            html.Append("<div class=\"xpscript-uiform-tabs nav nav-tabs mb-3\" role=\"tablist\">");
            foreach (var tab in _tabs)
            {
                var active = tab.Name.Equals(_activeTab, StringComparison.OrdinalIgnoreCase);
                html.Append("<button type=\"button\" class=\"nav-link").Append(active ? " active" : "").Append("\" style=\"")
                    .Append(string.IsNullOrWhiteSpace(active ? tab.SelectedBackground : tab.Background) ? "" : "background:")
                    .Append(System.Net.WebUtility.HtmlEncode(active ? tab.SelectedBackground : tab.Background)).Append(";")
                    .Append(string.IsNullOrWhiteSpace(active ? tab.SelectedFontColor : tab.FontColor) ? "" : "color:")
                    .Append(System.Net.WebUtility.HtmlEncode(active ? tab.SelectedFontColor : tab.FontColor)).Append(";")
                    .Append(string.IsNullOrWhiteSpace(active ? tab.SelectedFont : tab.Font) ? "" : "font-family:")
                    .Append(System.Net.WebUtility.HtmlEncode(active ? tab.SelectedFont : tab.Font)).Append(";")
                    .Append("font-size:").Append((active ? tab.SelectedFontSize : tab.FontSize).ToString(System.Globalization.CultureInfo.InvariantCulture)).Append("px;")
                    .Append((active ? tab.SelectedBold : tab.Bold) ? "font-weight:700;" : "")
                    .Append("\" data-xps-tab=\"").Append(System.Net.WebUtility.HtmlEncode(tab.Name))
                    .Append("\" data-tab-bg=\"").Append(System.Net.WebUtility.HtmlEncode(tab.Background))
                    .Append("\" data-tab-color=\"").Append(System.Net.WebUtility.HtmlEncode(tab.FontColor))
                    .Append("\" data-tab-selected-bg=\"").Append(System.Net.WebUtility.HtmlEncode(tab.SelectedBackground))
                    .Append("\" data-tab-selected-color=\"").Append(System.Net.WebUtility.HtmlEncode(tab.SelectedFontColor)).Append("\">")
                    .Append(System.Net.WebUtility.HtmlEncode(tab.Label)).Append("</button>");
            }
            html.Append("</div>");
        }
        foreach (var grid in _grids.Values.Where(grid => grid.Parent is XPScriptUIForm))
        {
            var gridId = System.Net.WebUtility.HtmlEncode(grid.Id);
            var columns = Math.Clamp(grid.Columns, 1, 64);
            var ancestorDisabled = IsDisabledByAncestors(grid);
            var ancestorVisible = IsVisibleThroughAncestors(grid);
            html.Append("<div class=\"xpscript-uiform-grid\" data-component-id=\"").Append(gridId)
                .Append("\" data-parent-id=\"").Append(System.Net.WebUtility.HtmlEncode(grid.Parent?.Id ?? string.Empty))
                .Append("\" data-xps-enabled=\"").Append(grid.Enabled ? "true" : "false")
                .Append("\" data-xps-own-enabled=\"").Append(grid.Enabled ? "true" : "false")
                .Append("\" data-xps-visible=\"").Append(grid.Visible ? "true" : "false")
                .Append(grid.Visible && ancestorVisible ? "\"" : "\" hidden")
                .Append(" data-sibling-index=\"").Append(grid.SiblingIndex.ToString(System.Globalization.CultureInfo.InvariantCulture))
                .Append("\" data-layout-row=\"").Append(grid.Position.Row.ToString(System.Globalization.CultureInfo.InvariantCulture))
                .Append("\" data-layout-column=\"").Append(grid.Position.Column.ToString(System.Globalization.CultureInfo.InvariantCulture))
                .Append("\" data-column-span=\"").Append(grid.Position.ColumnSpan.ToString(System.Globalization.CultureInfo.InvariantCulture))
                .Append("\" data-row-span=\"").Append(grid.Position.RowSpan.ToString(System.Globalization.CultureInfo.InvariantCulture))
                .Append("\" style=\"");
            AppendGridStyle(html, grid, columns);
            html.Append("\"></div>");
        }
        foreach (var grid in _grids.Values.Where(grid => grid.Parent is XPScriptUIGrid))
        {
            var gridId = System.Net.WebUtility.HtmlEncode(grid.Id);
            var ancestorDisabled = IsDisabledByAncestors(grid);
            var ancestorVisible = IsVisibleThroughAncestors(grid);
            html.Append("<div class=\"xpscript-uiform-grid\" data-component-id=\"").Append(gridId)
                .Append("\" data-parent-id=\"").Append(System.Net.WebUtility.HtmlEncode(grid.Parent?.Id ?? string.Empty))
                .Append("\" data-xps-enabled=\"").Append(grid.Enabled ? "true" : "false")
                .Append("\" data-xps-own-enabled=\"").Append(grid.Enabled ? "true" : "false")
                .Append("\" data-xps-visible=\"").Append(grid.Visible ? "true" : "false")
                .Append(grid.Visible && ancestorVisible ? "\"" : "\" hidden")
                .Append(" data-sibling-index=\"").Append(grid.SiblingIndex.ToString(System.Globalization.CultureInfo.InvariantCulture))
                .Append("\" data-layout-row=\"").Append(grid.Position.Row.ToString(System.Globalization.CultureInfo.InvariantCulture))
                .Append("\" data-layout-column=\"").Append(grid.Position.Column.ToString(System.Globalization.CultureInfo.InvariantCulture))
                .Append("\" data-column-span=\"").Append(grid.Position.ColumnSpan.ToString(System.Globalization.CultureInfo.InvariantCulture))
                .Append("\" data-row-span=\"").Append(grid.Position.RowSpan.ToString(System.Globalization.CultureInfo.InvariantCulture))
                .Append("\" style=\"");
            AppendGridStyle(html, grid, Math.Clamp(grid.Columns, 1, 64));
            html.Append("\"></div>");
        }
        foreach (var field in _fields)
        {
            var name = System.Net.WebUtility.HtmlEncode(field.Name);
            var parentId = System.Net.WebUtility.HtmlEncode(field.Parent?.Id ?? string.Empty);
            var value = IsMultiValueType(field.Type) ? string.Empty : System.Net.WebUtility.HtmlEncode(GetFieldValueString(field.Name));
            if (field.Type == "HiddenField")
            {
                html.Append("<input type=\"hidden\" name=\"").Append(name).Append("\" value=\"").Append(value).Append("\">");
                continue;
            }

            var label = System.Net.WebUtility.HtmlEncode(field.Label);
            var required = field.Required ? " required" : string.Empty;
            var controlStyle = BuildWebControlStyle(field);
            var length = (field.MinLength.HasValue ? $" minlength=\"{field.MinLength.Value}\"" : string.Empty)
                + (field.MaxLength.HasValue ? $" maxlength=\"{field.MaxLength.Value}\"" : string.Empty);
            var range = (field.Minimum.HasValue ? $" min=\"{field.Minimum.Value.ToString(System.Globalization.CultureInfo.InvariantCulture)}\"" : string.Empty)
                + (field.Maximum.HasValue ? $" max=\"{field.Maximum.Value.ToString(System.Globalization.CultureInfo.InvariantCulture)}\"" : string.Empty);
            html.Append("<div id=\"xps_field_").Append(name).Append("\" class=\"xpscript-uiform-field\"");
            if (field.RegionId.Length > 0)
                html.Append(" data-xps-region=\"").Append(System.Net.WebUtility.HtmlEncode(field.RegionId)).Append("\"");
            if (field.TabName.Length > 0)
            {
                html.Append(" data-xps-tab-panel=\"").Append(System.Net.WebUtility.HtmlEncode(field.TabName)).Append("\"");
                if (!field.TabName.Equals(_activeTab, StringComparison.OrdinalIgnoreCase)) html.Append(" style=\"display:none\"");
            }
            if (parentId.Length > 0) html.Append(" data-parent-id=\"").Append(parentId).Append("\"");
            html.Append(" data-sibling-index=\"").Append(field.SiblingIndex.ToString(System.Globalization.CultureInfo.InvariantCulture)).Append("\"");
            html.Append(" data-layout-row=\"").Append(field.LayoutRow.ToString(System.Globalization.CultureInfo.InvariantCulture))
                .Append("\" data-layout-column=\"").Append(field.LayoutColumn.ToString(System.Globalization.CultureInfo.InvariantCulture))
                .Append("\" data-column-span=\"").Append(field.ColumnSpan.ToString(System.Globalization.CultureInfo.InvariantCulture))
                .Append("\" data-row-span=\"").Append(field.RowSpan.ToString(System.Globalization.CultureInfo.InvariantCulture)).Append("\"");
            if (field.Id.Length > 0) html.Append(" data-component-id=\"").Append(System.Net.WebUtility.HtmlEncode(field.Id)).Append("\"");
            var ancestorDisabled = IsDisabledByAncestors(field);
            var ancestorVisible = IsVisibleThroughAncestors(field);
            var disabled = !field.Enabled || field.ReadOnly && field.Type is not ("TextField" or "TextArea" or "EmailField" or "UrlField" or "PasswordField" or "LookupField" or "AutoCompleteField") || ancestorDisabled ? " disabled" : string.Empty;
            html.Append(" data-xps-own-enabled=\"").Append(field.Enabled ? "true" : "false").Append("\"")
                .Append(" data-xps-own-visible=\"").Append(field.Visible ? "true" : "false").Append("\"")
                .Append(" data-xps-read-only=\"").Append(field.ReadOnly ? "true" : "false").Append("\"");
            if (!field.Visible || !ancestorVisible) html.Append(" hidden");
            if (field.Type == "Icon")
            {
                var iconLabel = field.AccessibilityHidden ? string.Empty : field.AccessibleName.Length > 0 ? field.AccessibleName : field.Label;
                html.Append(controlStyle).Append(" data-xps-icon=\"").Append(System.Net.WebUtility.HtmlEncode(field.IconName)).Append("\" role=\"").Append(iconLabel.Length > 0 ? "img" : "presentation").Append("\"");
                if (iconLabel.Length > 0) html.Append(" aria-label=\"").Append(System.Net.WebUtility.HtmlEncode(iconLabel)).Append("\"");
                if (field.AccessibilityHidden) html.Append(" aria-hidden=\"true\"");
                html.Append("><span aria-hidden=\"true\">").Append(System.Net.WebUtility.HtmlEncode(field.IconName)).Append("</span></div>");
                continue;
            }
            html.Append(controlStyle).Append(">").Append("<label for=\"xps_").Append(name).Append("\">").Append(label).Append("</label>");
            switch (field.Type)
            {
                case "TextArea": html.Append("<textarea id=\"xps_").Append(name).Append("\" name=\"").Append(name).Append("\"").Append(disabled).Append(controlStyle).Append(required).Append(length).Append(">").Append(value).Append("</textarea>"); break;
                case "NumberField":
                case "DecimalField":
                case "CurrencyField": html.Append("<input type=\"number\" inputmode=\"decimal\" step=\"any\" id=\"xps_").Append(name).Append("\" name=\"").Append(name).Append("\" value=\"").Append(value).Append("\"").Append(disabled).Append(required).Append(range).Append(">"); break;
                case "RangeField": html.Append("<input type=\"range\" step=\"").Append(field.Step.ToString(System.Globalization.CultureInfo.InvariantCulture)).Append("\" id=\"xps_").Append(name).Append("\" name=\"").Append(name).Append("\" value=\"").Append(value).Append("\"").Append(disabled).Append(required).Append(range).Append(">"); break;
                case "ProgressBar":
                    html.Append("<progress id=\"xps_").Append(name).Append("\" class=\"xpscript-uiform-progress\" max=\"1\" aria-label=\"").Append(label).Append("\" aria-valuetext=\"").Append((field.Value * 100).ToString("0.##", System.Globalization.CultureInfo.InvariantCulture)).Append("%\"");
                    if (!field.IsIndeterminate) html.Append(" value=\"").Append(field.Value.ToString(System.Globalization.CultureInfo.InvariantCulture)).Append("\"");
                    html.Append(disabled).Append("></progress>");
                    break;
                case "ActivityIndicator":
                    html.Append("<span id=\"xps_").Append(name).Append("\" class=\"xpscript-uiform-activity").Append(field.IsRunning ? " is-running" : "").Append("\" role=\"progressbar\" aria-label=\"").Append(label).Append("\" aria-valuetext=\"").Append(field.IsRunning ? "In progress" : "Not running").Append("\" aria-busy=\"").Append(field.IsRunning ? "true" : "false").Append("\"").Append(disabled).Append("></span>");
                    break;
                case "CheckBox":
                case "Switch":
                    var checkedValue = GetFieldValue(field.Name) is bool b && b;
                    html.Append("<input type=\"checkbox\" id=\"xps_").Append(name).Append("\" name=\"").Append(name).Append("\" value=\"1\"");
                    if (checkedValue) html.Append(" checked");
                    html.Append(disabled).Append(required).Append(">");
                    break;
                case "DateField": html.Append("<input type=\"date\" id=\"xps_").Append(name).Append("\" name=\"").Append(name).Append("\" value=\"").Append(value).Append("\"").Append(disabled); if (field.DateMinimum is { } dateMinimum) html.Append(" min=\"").Append(dateMinimum.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture)).Append("\""); if (field.DateMaximum is { } dateMaximum) html.Append(" max=\"").Append(dateMaximum.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture)).Append("\""); html.Append(required).Append(">"); break;
                case "TimeField": html.Append("<input type=\"time\" id=\"xps_").Append(name).Append("\" name=\"").Append(name).Append("\" value=\"").Append(value).Append("\"").Append(disabled); if (field.TimeMinimum is { } timeMinimum) html.Append(" min=\"").Append(timeMinimum.ToString("HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture)).Append("\""); if (field.TimeMaximum is { } timeMaximum) html.Append(" max=\"").Append(timeMaximum.ToString("HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture)).Append("\""); html.Append(required).Append(">"); break;
                case "DateTimeField": html.Append("<input type=\"datetime-local\" id=\"xps_").Append(name).Append("\" name=\"").Append(name).Append("\" value=\"").Append(value).Append("\"").Append(disabled); if (field.DateTimeMinimum is { } dateTimeMinimum) html.Append(" min=\"").Append(dateTimeMinimum.ToString("yyyy-MM-dd'T'HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture)).Append("\""); if (field.DateTimeMaximum is { } dateTimeMaximum) html.Append(" max=\"").Append(dateTimeMaximum.ToString("yyyy-MM-dd'T'HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture)).Append("\""); html.Append(required).Append(">"); break;
                case "MonthField": html.Append("<input type=\"month\" id=\"xps_").Append(name).Append("\" name=\"").Append(name).Append("\" value=\"").Append(value).Append("\"").Append(disabled); if (field.MonthMinimum is { } monthMinimum) html.Append(" min=\"").Append(monthMinimum.ToString("yyyy-MM", System.Globalization.CultureInfo.InvariantCulture)).Append("\""); if (field.MonthMaximum is { } monthMaximum) html.Append(" max=\"").Append(monthMaximum.ToString("yyyy-MM", System.Globalization.CultureInfo.InvariantCulture)).Append("\""); html.Append(required).Append(">"); break;
                case "ColorField": html.Append("<input type=\"color\" id=\"xps_").Append(name).Append("\" name=\"").Append(name).Append("\" value=\"").Append(value).Append("\"").Append(disabled).Append(required).Append(">"); break;
                case "CameraPreview": html.Append("<input type=\"file\" accept=\"image/*\" capture=\"environment\" id=\"xps_").Append(name).Append("\" name=\"").Append(name).Append("\"").Append(disabled).Append(required).Append(">"); break;
                case "Card":
                case "Panel": html.Append("<div class=\"xpscript-uiform-container xpscript-uiform-").Append(field.Type.ToLowerInvariant()).Append("\" ").Append(BuildWebContainerStyle(field)).Append("><div class=\"xpscript-uiform-container-children\"></div></div>"); break;
                case "ScrollView": html.Append("<div class=\"xpscript-uiform-container xpscript-uiform-scrollview\" ").Append(BuildWebContainerStyle(field, "max-height:320px;overflow:auto;")).Append("><div class=\"xpscript-uiform-container-children\"></div></div>"); break;
                case "Carousel":
                    var carouselId = "xps_carousel_" + name;
                    var carouselLoop = field.CarouselLoop ? "true" : "false";
                    var renderedCarouselIndex = Math.Clamp(field.CarouselIndex, 0, Math.Max(0, field.CarouselSources.Count - 1));
                    var carouselAutoAdvance = field.CarouselAutoAdvanceMilliseconds.GetValueOrDefault();
                    html.Append("<div class=\"xpscript-uiform-carousel\" id=\"").Append(carouselId).Append("\" data-carousel=\"").Append(name)
                        .Append("\" data-carousel-loop=\"").Append(carouselLoop).Append("\" data-carousel-auto-advance=\"")
                        .Append(carouselAutoAdvance.ToString(System.Globalization.CultureInfo.InvariantCulture)).Append("\" data-carousel-index=\"")
                        .Append(renderedCarouselIndex.ToString(System.Globalization.CultureInfo.InvariantCulture)).Append("\">");
                    for (var slideIndex = 0; slideIndex < field.CarouselSources.Count; slideIndex++)
                    {
                        html.Append("<img class=\"xpscript-uiform-carousel-slide\" data-carousel-index=\"")
                            .Append(slideIndex.ToString(System.Globalization.CultureInfo.InvariantCulture)).Append("\" src=\"")
                            .Append(System.Net.WebUtility.HtmlEncode(field.CarouselSources[slideIndex]))
                            .Append("\" alt=\"").Append(label).Append("\" style=\"max-width:100%;max-height:320px;object-fit:contain;")
                            .Append(slideIndex == renderedCarouselIndex ? "display:block" : "display:none").Append("\">");
                    }
                    html.Append("<button type=\"button\" class=\"xpscript-uiform-carousel-prev\" data-carousel-action=\"previous\" aria-label=\"Previous slide\"").Append(disabled).Append(">Previous</button>")
                        .Append("<button type=\"button\" class=\"xpscript-uiform-carousel-next\" data-carousel-action=\"next\" aria-label=\"Next slide\"").Append(disabled).Append(">Next</button>")
                        .Append("</div><input type=\"hidden\" name=\"").Append(name).Append("\" value=\"").Append(renderedCarouselIndex.ToString(System.Globalization.CultureInfo.InvariantCulture)).Append("\">");
                    break;
                case "EmailField": html.Append("<input type=\"email\" id=\"xps_").Append(name).Append("\" name=\"").Append(name).Append("\" value=\"").Append(value).Append("\"").Append(disabled).Append(required).Append(length).Append(">"); break;
                case "UrlField": html.Append("<input type=\"url\" id=\"xps_").Append(name).Append("\" name=\"").Append(name).Append("\" value=\"").Append(value).Append("\"").Append(disabled).Append(required).Append(length).Append(">"); break;
                case "PasswordField": html.Append("<input type=\"password\" autocomplete=\"new-password\" id=\"xps_").Append(name).Append("\" name=\"").Append(name).Append("\"").Append(disabled).Append(required).Append(length).Append(">"); break;
                case "Select":
                case "ListBox":
                    html.Append("<select id=\"xps_").Append(name).Append("\" name=\"").Append(name).Append("\"");
                    if (field.Type == "ListBox") html.Append(" size=\"6\"");
                    html.Append(disabled).Append(required).Append(">");
                    if (field.Type == "Select" && !field.Required) html.Append("<option value=\"\"></option>");
                    foreach (var option in field.ChoiceOptions)
                    {
                        var encodedText = System.Net.WebUtility.HtmlEncode(option.Text);
                        html.Append("<option value=\"").Append(System.Net.WebUtility.HtmlEncode(option.Value)).Append("\"");
                        if (option.Value == GetFieldValueString(field.Name)) html.Append(" selected");
                        html.Append(">").Append(encodedText).Append("</option>");
                    }
                    html.Append("</select>");
                    break;
                case "ListView":
                    if (field.FilterEnabled)
                        html.Append("<input type=\"search\" class=\"xpscript-uiform-listview-filter\" data-listview-filter=\"").Append(name).Append("\" aria-label=\"Filter ").Append(System.Net.WebUtility.HtmlEncode(field.Label)).Append("\" placeholder=\"Filter\"").Append(disabled).Append(">");
                    html.Append("<table class=\"xpscript-uiform-listview\" id=\"xps_").Append(name).Append("\" name=\"").Append(name).Append("\" data-listview=\"").Append(name)
                        .Append("\" data-multiselect=\"").Append(field.MultiSelect ? "true" : "false")
                        .Append("\" data-sortable=\"").Append(field.Sortable ? "true" : "false")
                        .Append("\" data-filter-enabled=\"").Append(field.FilterEnabled ? "true" : "false").Append("\"").Append(disabled).Append("><thead><tr>");
                    foreach (var column in field.ListColumns)
                    {
                        html.Append("<th>");
                        if (field.Sortable)
                            html.Append("<button type=\"button\" class=\"xpscript-uiform-listview-sort\" data-listview-sort=\"").Append(System.Net.WebUtility.HtmlEncode(column.Name)).Append("\">").Append(System.Net.WebUtility.HtmlEncode(column.Label)).Append("</button>");
                        else
                            html.Append(System.Net.WebUtility.HtmlEncode(column.Label));
                        html.Append("</th>");
                    }
                    html.Append("</tr></thead><tbody>");
                    for (var rowIndex = 0; rowIndex < field.ListRows.Count; rowIndex++)
                    {
                        html.Append("<tr data-row-index=\"").Append(rowIndex.ToString(System.Globalization.CultureInfo.InvariantCulture)).Append("\"");
                        if (field.OnFocusHandler.Length > 0 || field.OnBlurHandler.Length > 0 || field.OnKeyDownHandler.Length > 0 || field.OnKeyUpHandler.Length > 0)
                            html.Append(" tabindex=\"0\"");
                        html.Append(">");
                        foreach (var column in field.ListColumns)
                        {
                            var row = field.ListRows.Get(rowIndex);
                            var cell = row is XPScriptJsonObject obj && obj.Contains(column.Name) ? XPScriptRuntime.CStr(obj.Get(column.Name)) : string.Empty;
                            html.Append("<td>").Append(System.Net.WebUtility.HtmlEncode(cell)).Append("</td>");
                        }
                        html.Append("</tr>");
                    }
                    html.Append("</tbody></table>");
                    break;
                case "Map":
                    html.Append("<div class=\"xpscript-uiform-capability-error\" role=\"status\">Map is not available in the server-web UIForm host.</div>");
                    break;
                case "DocumentViewer":
                    html.Append("<div class=\"xpscript-uiform-capability-error\" role=\"status\">Document viewing is not available in the server-web UIForm host.</div>");
                    break;
                case "MultiListBox":
                case "MultiSelect":
                    var selectedValues = ReadSelectedValues(field.Name);
                    html.Append("<select multiple size=\"6\" id=\"xps_").Append(name).Append("\" name=\"").Append(name).Append("\"").Append(disabled).Append(required).Append(">");
                    foreach (var option in field.ChoiceOptions)
                    {
                        var encodedText = System.Net.WebUtility.HtmlEncode(option.Text);
                        html.Append("<option value=\"").Append(System.Net.WebUtility.HtmlEncode(option.Value)).Append("\"");
                        if (selectedValues.Contains(option.Value, StringComparer.Ordinal)) html.Append(" selected");
                        html.Append(">").Append(encodedText).Append("</option>");
                    }
                    html.Append("</select>");
                    break;
                case "LookupField":
                case "AutoCompleteField":
                    var listId = "xps_options_" + name;
                    html.Append("<input type=\"text\" list=\"").Append(listId).Append("\" id=\"xps_").Append(name).Append("\" name=\"").Append(name).Append("\" value=\"").Append(value).Append("\"").Append(disabled).Append(required).Append(length).Append(">");
                    html.Append("<datalist id=\"").Append(listId).Append("\">");
                    foreach (var option in field.ChoiceOptions) html.Append("<option value=\"").Append(System.Net.WebUtility.HtmlEncode(option.Value)).Append("\">").Append(System.Net.WebUtility.HtmlEncode(option.Text)).Append("</option>");
                    html.Append("</datalist>");
                    break;
                case "RadioGroup":
                    foreach (var option in field.ChoiceOptions)
                    {
                        var encodedText = System.Net.WebUtility.HtmlEncode(option.Text);
                        html.Append("<label><input type=\"radio\" name=\"").Append(name).Append("\" value=\"").Append(System.Net.WebUtility.HtmlEncode(option.Value)).Append("\"").Append(disabled);
                        if (option.Value == GetFieldValueString(field.Name)) html.Append(" checked");
                        html.Append(required).Append(">").Append(encodedText).Append("</label>");
                    }
                    break;
                case "CheckBoxGroup":
                    html.Append("<div class=\"xpscript-uiform-checkbox-group\" data-xps-checkbox-group=\"").Append(name).Append("\">");
                    foreach (var option in field.ChoiceOptions)
                    {
                        var encodedText = System.Net.WebUtility.HtmlEncode(option.Text);
                        html.Append("<label><input type=\"checkbox\" name=\"").Append(name).Append("\" value=\"").Append(System.Net.WebUtility.HtmlEncode(option.Value)).Append("\"").Append(disabled);
                        if (ReadSelectedValues(field.Name).Contains(option.Value, StringComparer.Ordinal)) html.Append(" checked");
                        html.Append(required).Append(">").Append(encodedText).Append("</label>");
                    }
                    html.Append("</div>");
                    break;
                default:
                    html.Append("<input type=\"").Append(field.Password ? "password" : "text").Append("\" id=\"xps_").Append(name).Append("\" name=\"").Append(name).Append("\" value=\"").Append(field.Password ? string.Empty : value).Append("\"").Append(disabled).Append(controlStyle).Append(required).Append(length).Append(">");
                    break;
            }
            html.Append("</div>");
        }
        foreach (var button in _buttons)
        {
            var ancestorDisabled = false;
            for (var ancestor = button.Parent; ancestor is not null; ancestor = ancestor.Parent)
                ancestorDisabled |= !ancestor.Enabled;
            var result = System.Net.WebUtility.HtmlEncode(button.Result.Length > 0 ? button.Result : button.Name);
            var label = System.Net.WebUtility.HtmlEncode(button.Label);
            var parentId = System.Net.WebUtility.HtmlEncode(button.Parent?.Id ?? string.Empty);
            html.Append("<button type=\"submit\" id=\"xps_button_").Append(System.Net.WebUtility.HtmlEncode(button.Name)).Append("\" data-component-id=\"").Append(System.Net.WebUtility.HtmlEncode(button.Id)).Append("\" data-parent-id=\"").Append(parentId).Append("\" data-sibling-index=\"").Append(button.SiblingIndex.ToString(System.Globalization.CultureInfo.InvariantCulture)).Append("\" data-xps-button=\"").Append(System.Net.WebUtility.HtmlEncode(button.Name)).Append("\" name=\"__xps_uiform_result\" value=\"").Append(result).Append("\"");
            html.Append(" data-layout-row=\"").Append(button.Position.Row.ToString(System.Globalization.CultureInfo.InvariantCulture))
                .Append("\" data-layout-column=\"").Append(button.Position.Column.ToString(System.Globalization.CultureInfo.InvariantCulture))
                .Append("\" data-column-span=\"").Append(button.Position.ColumnSpan.ToString(System.Globalization.CultureInfo.InvariantCulture))
                .Append("\" data-row-span=\"").Append(button.Position.RowSpan.ToString(System.Globalization.CultureInfo.InvariantCulture)).Append("\"");
            html.Append(" data-xps-own-enabled=\"").Append(button.Enabled ? "true" : "false").Append("\"")
                .Append(" data-xps-own-visible=\"").Append(button.Visible ? "true" : "false").Append("\"");
            if (!button.Visible) html.Append(" hidden");
            if (!button.Enabled || ancestorDisabled) html.Append(" disabled");
            html.Append(">").Append(label).Append("</button>");
        }
        if (_buttons.Count == 0) html.Append("<button type=\"submit\" name=\"__xps_uiform_result\" value=\"OK\">OK</button>");
        html.Append("<script>(function(){const f=document.querySelector('form.xpscript-uiform');const nodes=[...(f?.querySelectorAll('[data-sibling-index]')||[])];for(const child of nodes){const id=child.dataset.parentId;if(!id)continue;const parent=f.querySelector('[data-component-id=\"'+CSS.escape(id)+'\"]')||f.querySelector('#xps_field_'+CSS.escape(id));if(!parent)continue;if(parent.classList.contains('xpscript-uiform-grid'))parent.appendChild(child);else{const target=parent.querySelector('.xpscript-uiform-container-children');if(target)target.appendChild(child);}}for(const parent of [f,...(f?.querySelectorAll('[data-component-id]')||[])]){const children=[...(parent?.children||[])].filter(x=>x.hasAttribute('data-sibling-index')).sort((a,b)=>(+a.dataset.siblingIndex)-(+b.dataset.siblingIndex));for(const child of children)parent.appendChild(child);if(parent.classList?.contains('xpscript-uiform-grid'))for(const child of children){const row=+child.dataset.layoutRow,column=+child.dataset.layoutColumn;child.style.gridRow=row>0?row+' / span '+Math.max(1,+child.dataset.rowSpan||1):'';child.style.gridColumn=column>0?column+' / span '+Math.max(1,+child.dataset.columnSpan||1):'';}}function updateComponentState(){for(const node of [...(f?.querySelectorAll('[data-xps-own-enabled]')||[])]){let enabled=node.dataset.xpsOwnEnabled!=='false',visible=node.dataset.xpsOwnVisible!=='false';for(let parent=node.parentElement;parent&&parent!==f;parent=parent.parentElement)if(parent.classList.contains('xpscript-uiform-grid')||parent.classList.contains('xpscript-uiform-container')){if(parent.dataset.xpsEnabled==='false'||parent.dataset.xpsOwnEnabled==='false')enabled=false;if(parent.hidden||parent.dataset.xpsVisible==='false'||parent.dataset.xpsOwnVisible==='false')visible=false;}node.hidden=!visible;const readOnly=node.dataset.xpsReadOnly==='true';for(const control of node.matches('input,select,textarea,button,table')?[node]:node.querySelectorAll('input,select,textarea,button,table')){const textEditable=control.matches('input[type=text],input[type=email],input[type=url],input[type=password],input[type=search],input[type=number],textarea');if(textEditable)control.readOnly=readOnly;control.toggleAttribute('disabled',!enabled||control.dataset.xpsOwnEnabled==='false'||readOnly&&!textEditable);}}}updateComponentState();f?.querySelectorAll('.xpscript-uiform-grid,.xpscript-uiform-container').forEach(container=>new MutationObserver(updateComponentState).observe(container,{attributes:true,attributeFilter:['data-xps-own-enabled','data-xps-enabled','data-xps-visible','hidden']}));function xpsUIFormTab(b){var n=b.getAttribute('data-xps-tab');document.querySelectorAll('[data-xps-tab]').forEach(function(x){var s=x===b;x.classList.toggle('active',s);x.style.background=s?(x.dataset.tabSelectedBg||x.dataset.tabBg||''):(x.dataset.tabBg||'');x.style.color=s?(x.dataset.tabSelectedColor||x.dataset.tabColor||''):(x.dataset.tabColor||'');});document.querySelectorAll('[data-xps-tab-panel]').forEach(function(x){x.style.display=x.getAttribute('data-xps-tab-panel')===n?'':'none'});}document.querySelectorAll('[data-xps-tab]').forEach(function(x){x.addEventListener('click',function(){xpsUIFormTab(x);});});})();</script>");
        html.Append(RenderWebEventScript());
        html.Append("</form>");
        return html.ToString();
    }

    private static void AppendGridStyle(System.Text.StringBuilder html, XPScriptUIGrid grid, int columns)
    {
        html.Append("display:grid;grid-template-columns:repeat(").Append(columns).Append(",minmax(0,1fr));gap:0.75rem;");
        if (grid.Width is > 0) html.Append("width:").Append(grid.Width.Value.ToString(System.Globalization.CultureInfo.InvariantCulture)).Append("px;");
        if (grid.Height is > 0) html.Append("height:").Append(grid.Height.Value.ToString(System.Globalization.CultureInfo.InvariantCulture)).Append("px;");
        if (!string.IsNullOrWhiteSpace(grid.Font)) html.Append("font-family:").Append(System.Net.WebUtility.HtmlEncode(grid.Font)).Append(';');
        if (grid.FontSize is > 0) html.Append("font-size:").Append(grid.FontSize.Value.ToString(System.Globalization.CultureInfo.InvariantCulture)).Append("px;");
    }

    private static bool IsDisabledByAncestors(XPScriptUIComponent component)
    {
        for (var ancestor = component.Parent; ancestor is not null; ancestor = ancestor.Parent)
            if (!ancestor.Enabled) return true;
        return false;
    }

    private static bool IsVisibleThroughAncestors(XPScriptUIComponent component)
    {
        for (var ancestor = component.Parent; ancestor is not null; ancestor = ancestor.Parent)
            if (!ancestor.Visible) return false;
        return true;
    }

    private string RenderWebEventScript()
    {
        var eventMap = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var field in _fields)
        {
            foreach (var (eventName, handler) in new[]
            {
                ("click", field.OnClick), ("dblclick", field.OnDoubleClick),
                ("focusin", field.OnFocusHandler), ("focusout", field.OnBlurHandler), ("keydown", field.OnKeyDownHandler),
                ("keyup", field.OnKeyUpHandler), ("change", field.OnChangeHandler),
                ("play", field.OnPlay), ("pause", field.OnPause), ("ended", field.OnEnded), ("error", field.OnError)
            })
                if (handler.Length > 0 && eventName != "contextmenu") eventMap[field.Name + "|" + eventName] = EventKind(eventName) + ":" + field.Name;
            if (field.OnRightClick.Length > 0 || OnRightClickHandler.Length > 0)
                eventMap[field.Name + "|contextmenu"] = "rightclick:" + field.Name;
            if (field.OnSearchHandler.Length > 0 && field.Type is ("LookupField" or "AutoCompleteField"))
                eventMap[field.Name + "|search"] = "search:" + field.Name;
            if (field.Type == "ListView")
            {
                if (field.OnClick.Length > 0) eventMap[field.Name + "|rowclick"] = "click:" + field.Name;
                if (field.OnDoubleClick.Length > 0) eventMap[field.Name + "|rowdoubleclick"] = "doubleclick:" + field.Name;
                if (field.OnRightClick.Length > 0 || OnRightClickHandler.Length > 0) eventMap[field.Name + "|rowrightclick"] = "rightclick:" + field.Name;
                if (field.OnFocusHandler.Length > 0) eventMap[field.Name + "|rowfocusin"] = "focus:" + field.Name;
                if (field.OnBlurHandler.Length > 0) eventMap[field.Name + "|rowfocusout"] = "blur:" + field.Name;
                if (field.OnKeyDownHandler.Length > 0) eventMap[field.Name + "|rowkeydown"] = "keydown:" + field.Name;
                if (field.OnKeyUpHandler.Length > 0) eventMap[field.Name + "|rowkeyup"] = "keyup:" + field.Name;
            }
        }
        foreach (var button in _buttons)
        {
            foreach (var (eventName, handler) in new[]
            {
                ("click", button.OnClick), ("dblclick", button.OnDoubleClickHandler),
                ("focusin", button.OnFocusHandler), ("focusout", button.OnBlurHandler), ("keydown", button.OnKeyDownHandler), ("keyup", button.OnKeyUpHandler)
            })
                if (handler.Length > 0 && eventName != "contextmenu") eventMap[button.Name + "|" + eventName] = EventKind(eventName) + ":" + button.Name;
            if (button.OnRightClickHandler.Length > 0 || OnRightClickHandler.Length > 0)
                eventMap[button.Name + "|contextmenu"] = "rightclick:" + button.Name;
        }
        foreach (var component in _components.Where(component => component is not XPScriptUIField and not XPScriptUIButton))
            if (OnRightClickHandler.Length > 0) eventMap[component.Id + "|contextmenu"] = "rightclick:" + component.Id;
        if (OnRightClickHandler.Length > 0)
            eventMap["__xps_uiform|contextmenu"] = "rightclick:__xps_uiform";
        static string EventKind(string name) => name switch
        {
            "focusin" => "focus", "focusout" => "blur", "dblclick" => "doubleclick",
            "contextmenu" => "rightclick", _ => name
        };
        foreach (var field in _fields.Where(field => field.RefreshTargetRegion.Length > 0 && field.OnChangeHandler.Length == 0))
            eventMap[field.Name + "|change"] = "change:" + field.Name;
        if (eventMap.Count == 0) return string.Empty;
        var map = System.Text.Json.JsonSerializer.Serialize(eventMap);
        return RenderWebEventScript(map);
    }

    private static string RenderWebEventScript(string eventMapJson) =>
        "<script>(function(){const f=document.querySelector('form.xpscript-uiform');if(!f)return;const ev=" + eventMapJson + ";" +
        "function updateComponentState(){for(const node of [...f.querySelectorAll('[data-xps-own-enabled]')]){let enabled=node.dataset.xpsOwnEnabled!=='false',visible=node.dataset.xpsOwnVisible!=='false';for(let parent=node.parentElement;parent&&parent!==f;parent=parent.parentElement)if(parent.classList.contains('xpscript-uiform-grid')){if(parent.dataset.xpsEnabled==='false')enabled=false;if(parent.hidden||parent.dataset.xpsVisible==='false')visible=false;}node.hidden=!visible;const readOnly=node.dataset.xpsReadOnly==='true';for(const control of node.matches('input,select,textarea,button,table')?[node]:node.querySelectorAll('input,select,textarea,button,table')){const textEditable=control.matches('input[type=text],input[type=email],input[type=url],input[type=password],input[type=search],input[type=number],textarea');if(textEditable)control.readOnly=readOnly;control.toggleAttribute('disabled',!enabled||control.dataset.xpsOwnEnabled==='false'||readOnly&&!textEditable);}}}async function apply(s){for(const x of s.fields||[]){const controls=[...f.querySelectorAll('[name=\"'+CSS.escape(String(x.name||''))+'\"]')];const e=controls.find(control=>control.matches('input,select,textarea,button'))||null;if(!e)continue;const w=e.closest('.xpscript-uiform-field');if(w){if(x.visible!==undefined)w.dataset.xpsOwnVisible=String(x.visible!==false);if(x.enabled!==undefined)w.dataset.xpsOwnEnabled=String(x.enabled!==false);if(x.readOnly!==undefined)w.dataset.xpsReadOnly=String(x.readOnly===true);}if('readOnly'in e)e.readOnly=x.readOnly===true;if('required'in e)for(const control of controls)control.required=x.required===true;if(e.tagName==='SELECT'&&Array.isArray(x.options)){e.replaceChildren(...x.options.map(v=>{const o=document.createElement('option');o.value=v;o.textContent=v;return o;}));if(e.multiple&&Array.isArray(x.values))for(const o of e.options)o.selected=x.values.includes(o.value);else e.value=x.value||'';}else if(e.list&&Array.isArray(x.options)){const list=e.list;list.replaceChildren(...x.options.map(option=>{const o=document.createElement('option');o.value=String(typeof option==='object'&&option!==null?option.value:option);o.textContent=String(typeof option==='object'&&option!==null?(option.tag??option.text??o.value):option);return o;}));}else if(controls.length>1&&controls.every(control=>control.type==='radio'||control.type==='checkbox')){const group=e.closest('[data-xps-checkbox-group]')||w;if(Array.isArray(x.options)&&group){group.replaceChildren(...x.options.map(option=>{const value=String(typeof option==='object'&&option!==null?option.value:option),label=String(typeof option==='object'&&option!==null?(option.tag??option.text??value):option),control=document.createElement('input');control.type=e.type;control.name=x.name;control.value=value;control.required=x.required===true;control.checked=control.type==='radio'?value===String(x.value??''):Array.isArray(x.values)&&x.values.includes(value);const wrapper=document.createElement('label');wrapper.append(control,document.createTextNode(label));return wrapper;}));}else for(const control of controls)control.checked=control.type==='radio'?control.value===String(x.value??''):Array.isArray(x.values)&&x.values.includes(control.value);}else if(e.type==='checkbox'&&controls.length===1)e.checked=String(x.value).toLowerCase()==='true';else if(x.value!=null&&e.type!=='password'&&controls.length===1)e.value=x.value;}for(const x of s.grids||[]){const g=f.querySelector('[data-component-id=\"'+CSS.escape(x.id)+'\"]');if(g){g.hidden=x.visible===false;g.dataset.xpsOwnEnabled=String(x.enabled!==false);g.dataset.xpsEnabled=String(x.enabled!==false);g.dataset.xpsVisible=String(x.visible!==false);}}for(const b of s.buttons||[]){const e=f.querySelector('[data-xps-button=\"'+CSS.escape(b.name)+'\"]');if(e){if(b.visible!==undefined)e.dataset.xpsOwnVisible=String(b.visible!==false);if(b.enabled!==undefined)e.dataset.xpsOwnEnabled=String(b.enabled!==false);e.textContent=b.label||'';}}updateComponentState();for(const id of s.refreshRegions||[]){const d=new FormData(f);d.set('__xps_uiform_partial',id);const r=await fetch(location.href,{method:'POST',body:d,credentials:'same-origin',headers:{'X-XPScript-Partial':'1'}});if(r.ok){const old=document.getElementById('xps_region_'+CSS.escape(id));if(old)old.outerHTML=await r.text();updateComponentState();}}}" +
        "async function send(e,type){const target=e.target;if(type==='contextmenu'){if(target.closest(':disabled,[disabled],[data-xps-enabled=false]')||target.closest('.xpscript-uiform-field')?.dataset.xpsReadOnly==='true')return;const row=target.closest('tr[data-row-index]'),table=row?.closest('table[data-listview]'),field=target.closest('.xpscript-uiform-field'),button=target.closest('[data-xps-button]'),component=target.closest('[data-component-id]');const n=table?.dataset.listview||button?.dataset.xpsButton||field?.querySelector('[name]')?.name||component?.dataset.componentId||'__xps_uiform';const token=ev[n+'|rowrightclick']||ev[n+'|contextmenu']||ev['__xps_uiform|contextmenu'];if(!token)return;e.preventDefault();let value={componentId:n};if(table&&row){const selected=[...table.querySelectorAll('tr[aria-selected=true]')];row.setAttribute('aria-selected','true');value={componentId:n,clickedIndex:Number(row.dataset.rowIndex),selectedIndexes:[...new Set([...selected,row].filter(item=>item.getAttribute('aria-selected')==='true').map(item=>Number(item.dataset.rowIndex)))]};}const d=new FormData(f);d.set('__xps_uiform_event',token);d.set('__xps_uiform_event_value',JSON.stringify(value));const r=await fetch(location.href,{method:'POST',body:d,credentials:'same-origin',headers:{'X-XPScript-Event':'1'}});if(r.ok)await apply(await r.json());return;}if(target.closest(':disabled,[disabled],[data-xps-enabled=false]')||target.closest('.xpscript-uiform-field')?.dataset.xpsReadOnly==='true')return;" +
        "const row=target.closest('tr[data-row-index]'),table=row?.closest('table[data-listview]');" +
        "const filter=target.closest('[data-listview-filter]');if(filter){const table=f.querySelector('table[data-listview=\"'+CSS.escape(filter.dataset.listviewFilter)+'\"]');if(table){const q=filter.value.toLocaleLowerCase();for(const r of table.tBodies[0]?.rows||[])r.hidden=q.length>0&&!r.textContent.toLocaleLowerCase().includes(q);}return;}" +
        "const sort=target.closest('[data-listview-sort]');if(sort){const table=sort.closest('table[data-listview]'),body=table?.tBodies[0],index=[...sort.closest('tr').cells].indexOf(sort.parentElement),direction=sort.dataset.direction==='asc'?'desc':'asc';if(body&&index>=0){sort.dataset.direction=direction;[...body.rows].sort((a,b)=>{const x=a.cells[index]?.textContent.trim()||'',y=b.cells[index]?.textContent.trim()||'',n=Number(x)-Number(y),cmp=Number.isFinite(n)&&x!==''&&y!==''?n:x.localeCompare(y,undefined,{numeric:true,sensitivity:'base'});return (direction==='asc'?cmp:-cmp);}).forEach(r=>body.appendChild(r));}return;}" +
        "const n=table?.dataset.listview||target.dataset.xpsButton||target.name;if(!n)return;" +
        "let value=type==='keydown'||type==='keyup'?JSON.stringify({key:e.key,code:e.code,altKey:e.altKey,ctrlKey:e.ctrlKey,shiftKey:e.shiftKey,metaKey:e.metaKey}):target.value||'';" +
        "if(table&&['click','dblclick','contextmenu'].includes(type)){" +
        "const multi=table.dataset.multiselect==='true'&&(e.ctrlKey||e.metaKey);" +
        "const selected=[...table.querySelectorAll('tr[aria-selected=true]')];" +
        "if(!multi)for(const item of selected)item.setAttribute('aria-selected','false');" +
        "row.setAttribute('aria-selected',String(!(multi&&type==='click'&&e.detail===1&&selected.includes(row))));" +
        "const indexes=[...selected.filter(x=>x!==row),row].filter(x=>x.getAttribute('aria-selected')==='true').map(x=>Number(x.dataset.rowIndex));" +
        "value=JSON.stringify({clickedIndex:Number(row.dataset.rowIndex),selectedIndexes:indexes});}" +
        "if(target.type==='checkbox'&&target.name){const group=target.closest('[data-xps-checkbox-group]');value=group?JSON.stringify(new FormData(f).getAll(target.name)):String(target.checked);}const token=ev[n+'|'+(table?'row':'')+type]||ev[n+'|'+type];if(!token)return;if(type==='contextmenu')e.preventDefault();if(type==='click'&&target.tagName==='BUTTON')e.preventDefault();const d=new FormData(f);d.set('__xps_uiform_event',token);d.set('__xps_uiform_event_value',value);const r=await fetch(location.href,{method:'POST',body:d,credentials:'same-origin',headers:{'X-XPScript-Event':'1'}});if(r.ok)await apply(await r.json());}" +
        "const searchTimers=new WeakMap();f.addEventListener('input',e=>{const target=e.target,n=target.name;if(!n||!ev[n+'|search']||target.matches(':disabled,[disabled]'))return;clearTimeout(searchTimers.get(target));searchTimers.set(target,setTimeout(()=>send({target,preventDefault(){}},'search'),180));},true);" +
        "function moveCarousel(button){const root=button.closest('[data-carousel]');if(!root)return false;const slides=[...root.querySelectorAll('.xpscript-uiform-carousel-slide')];let index=Number(root.dataset.carouselIndex)||0;const next=index+(button.dataset.carouselAction==='next'?1:-1),loop=root.dataset.carouselLoop==='true';if(next<0)index=loop?slides.length-1:0;else if(next>=slides.length)index=loop?0:slides.length-1;else index=next;if(index===Number(root.dataset.carouselIndex))return true;root.dataset.carouselIndex=String(index);slides.forEach((slide,i)=>slide.style.display=i===index?'block':'none');const input=f.querySelector('input[name=\"'+CSS.escape(root.dataset.carousel)+'\"]');if(input)input.value=String(index);if(ev[root.dataset.carousel+'|change'])send({target:input||button,preventDefault(){}},'change');return true;}f.addEventListener('click',e=>{const button=e.target.closest('[data-carousel-action]');if(button){e.preventDefault();e.stopPropagation();moveCarousel(button);}},true);for(const [dom,name] of [['click','click'],['dblclick','dblclick'],['contextmenu','contextmenu'],['focusin','focusin'],['focusout','focusout'],['keydown','keydown'],['keyup','keyup'],['change','change']])f.addEventListener(dom,e=>send(e,name));})();</script>";

    private static string BuildWebControlStyle(XPScriptUIField field)
    {
        var css = new System.Text.StringBuilder();
        if (field.CornerRadius > 0) css.Append("border-radius:").Append(field.CornerRadius.ToString(System.Globalization.CultureInfo.InvariantCulture)).Append("px;");
        if (field.Width is > 0) css.Append("width:").Append(field.Width.Value.ToString(System.Globalization.CultureInfo.InvariantCulture)).Append("px;");
        if (field.Height is > 0) css.Append("height:").Append(field.Height.Value.ToString(System.Globalization.CultureInfo.InvariantCulture)).Append("px;");
        if (field.FontSize is > 0) css.Append("font-size:").Append(field.FontSize.Value.ToString(System.Globalization.CultureInfo.InvariantCulture)).Append("px;");
        if (field.Font.Length > 0) css.Append("font-family:").Append(field.Font.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("\"", "\\\"", StringComparison.Ordinal)).Append(";");
        return css.Length == 0 ? string.Empty : " style=\"" + css + "\"";
    }

    private static string BuildWebContainerStyle(XPScriptUIField field, string prefix = "")
    {
        var css = new System.Text.StringBuilder(prefix);
        if (field.Padding > 0) css.Append("padding:").Append(field.Padding.ToString(System.Globalization.CultureInfo.InvariantCulture)).Append("px;");
        if (field.CornerRadius > 0) css.Append("border-radius:").Append(field.CornerRadius.ToString(System.Globalization.CultureInfo.InvariantCulture)).Append("px;");
        if (!string.IsNullOrWhiteSpace(field.Background)) css.Append("background-color:").Append(System.Net.WebUtility.HtmlEncode(field.Background)).Append(';');
        return css.Length == 0 ? string.Empty : "style=\"" + css + "\"";
    }

    private static string NormalizeFieldName(object? value)
    {
        var name = XPScriptRuntime.CStr(value).Trim();
        if (name.Length is < 1 or > 128) throw new XPScriptRuntimeException(5, "UIForm field name must contain between 1 and 128 characters.");
        if (name.Any(c => !(char.IsLetterOrDigit(c) || c is '_' or '-' or '.'))) throw new XPScriptRuntimeException(5, "UIForm field name contains unsupported characters.");
        return name;
    }

    private static bool IsMultiValueType(string type)
        => type is "MultiListBox" or "MultiSelect" or "CheckBoxGroup";
}

internal static class XPScriptUIWebAdapter
{
    private const string BridgeTypeName = "XPScript.Web.Runtime.XpsUIWebRuntimeBridge, XPScript.Web.Runtime";
    private static Type? BridgeType => Type.GetType(BridgeTypeName, throwOnError: false, ignoreCase: false);
    public static bool IsAvailable
    {
        get
        {
            var type = BridgeType;
            if (type is null) return false;
            var method = type.GetMethod("IsAvailable", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
            return method is not null && method.Invoke(null, null) is true;
        }
    }
    public static string Method => InvokeString("Method");
    public static string FormFirst(string name) => InvokeString("FormFirst", name);
    public static string[] FormValues(string name)
    {
        var type = BridgeType ?? throw new XPScriptRuntimeException(5, "XPScript web UI bridge is unavailable.");
        var method = type.GetMethod("FormValues", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static)
            ?? throw new XPScriptRuntimeException(5, "XPScript web UI bridge is incomplete.");
        return method.Invoke(null, [name]) as string[] ?? Array.Empty<string>();
    }
    public static void WriteHtml(string html)
    {
        var type = BridgeType ?? throw new XPScriptRuntimeException(5, "XPScript web UI bridge is unavailable.");
        var method = type.GetMethod("WriteHtml", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static)
            ?? throw new XPScriptRuntimeException(5, "XPScript web UI bridge is incomplete.");
        method.Invoke(null, [html]);
    }
    public static void WriteJson(string json)
    {
        var type = BridgeType ?? throw new XPScriptRuntimeException(5, "XPScript web UI bridge is unavailable.");
        var method = type.GetMethod("WriteJson", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static)
            ?? throw new XPScriptRuntimeException(5, "XPScript web UI bridge is incomplete.");
        method.Invoke(null, [json]);
    }
    private static string InvokeString(string methodName, params object?[] args)
    {
        var type = BridgeType ?? throw new XPScriptRuntimeException(5, "XPScript web UI bridge is unavailable.");
        var method = type.GetMethod(methodName, System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static)
            ?? throw new XPScriptRuntimeException(5, "XPScript web UI bridge is incomplete.");
        return Convert.ToString(method.Invoke(null, args), System.Globalization.CultureInfo.InvariantCulture) ?? string.Empty;
    }
}
""";
}
