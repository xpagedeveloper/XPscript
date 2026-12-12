namespace XPScript.Compiler;

internal static class NativeJsonRuntimeSource
{
    public const string Code = """
internal interface IXPScriptJsonNodeConvertible
{
    System.Text.Json.Nodes.JsonNode? ToJsonNode();
}

internal static class XPScriptJsonSchemaTypeGenerator
{
    public static System.Text.Json.Nodes.JsonObject FromValue(object? contract)
    {
        if (contract is null || XPScriptNullRuntime.IsNull(contract)) throw new XPScriptRuntimeException(91, "JSON schema type contract cannot be Nothing.");
        return FromType(contract.GetType());
    }
    public static System.Text.Json.Nodes.JsonObject FromType(Type type) => Build(type, new HashSet<Type>(), 0);
    private static System.Text.Json.Nodes.JsonObject Build(Type type, HashSet<Type> visiting, int depth)
    {
        if (depth > 24) throw new XPScriptRuntimeException(5, "JSON schema type contract nesting exceeds 24 levels.");
        var nullable = Nullable.GetUnderlyingType(type); if (nullable is not null) return Build(nullable, visiting, depth + 1);
        if (type == typeof(string) || type == typeof(char)) return SchemaType("string"); if (type == typeof(bool)) return SchemaType("boolean");
        if (type == typeof(byte) || type == typeof(sbyte) || type == typeof(short) || type == typeof(ushort) || type == typeof(int) || type == typeof(uint) || type == typeof(long) || type == typeof(ulong)) return SchemaType("integer");
        if (type == typeof(float) || type == typeof(double) || type == typeof(decimal)) return SchemaType("number");
        if (type == typeof(DateTime) || type == typeof(DateTimeOffset)) return new System.Text.Json.Nodes.JsonObject { ["type"] = "string", ["format"] = "date-time" };
        if (type.IsEnum) { var values = new System.Text.Json.Nodes.JsonArray(); foreach (var name in Enum.GetNames(type)) values.Add(name); return new System.Text.Json.Nodes.JsonObject { ["type"] = "string", ["enum"] = values }; }
        if (type.IsArray) return new System.Text.Json.Nodes.JsonObject { ["type"] = "array", ["items"] = Build(type.GetElementType() ?? typeof(object), visiting, depth + 1) };
        if (type == typeof(LSArray)) return new System.Text.Json.Nodes.JsonObject { ["type"] = "array", ["items"] = new System.Text.Json.Nodes.JsonObject() };
        if (type == typeof(object) || type == typeof(XPScriptJsonDocument) || type == typeof(System.Text.Json.Nodes.JsonObject) || type == typeof(System.Text.Json.Nodes.JsonNode)) return SchemaType("object");
        if (type == typeof(System.Text.Json.Nodes.JsonArray)) return new System.Text.Json.Nodes.JsonObject { ["type"] = "array", ["items"] = new System.Text.Json.Nodes.JsonObject() };
        if (!visiting.Add(type)) throw new XPScriptRuntimeException(5, "JSON schema type contract contains a recursive class reference.");
        try
        {
            var properties = new System.Text.Json.Nodes.JsonObject(); var required = new System.Text.Json.Nodes.JsonArray(); var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var field in type.GetFields(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance).OrderBy(field => field.MetadataToken)) { if (field.IsStatic) continue; var name = JsonName(field); if (!names.Add(name)) continue; properties[name] = Build(field.FieldType, visiting, depth + 1); required.Add(name); }
            foreach (var property in type.GetProperties(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance).OrderBy(property => property.MetadataToken)) { if (!property.CanRead || property.GetMethod is null || !property.GetMethod.IsPublic || property.GetIndexParameters().Length != 0) continue; var name = JsonName(property); if (!names.Add(name)) continue; properties[name] = Build(property.PropertyType, visiting, depth + 1); required.Add(name); }
            if (properties.Count == 0) throw new XPScriptRuntimeException(5, "JSON schema type contract class must expose at least one public field or readable property.");
            return new System.Text.Json.Nodes.JsonObject { ["type"] = "object", ["properties"] = properties, ["required"] = required, ["additionalProperties"] = false };
        }
        finally { visiting.Remove(type); }
    }
    private static System.Text.Json.Nodes.JsonObject SchemaType(string type) => new() { ["type"] = type };
    private static string JsonName(System.Reflection.MemberInfo member)
    {
        var alias = member.GetCustomAttributes(typeof(System.Text.Json.Serialization.JsonPropertyNameAttribute), inherit: true).OfType<System.Text.Json.Serialization.JsonPropertyNameAttribute>().FirstOrDefault()?.Name;
        if (!string.IsNullOrEmpty(alias)) return alias;
        var name = member.Name;
        return name.Length == 0 || char.IsLower(name[0]) ? name : name.Length == 1 ? name.ToLowerInvariant() : char.ToLowerInvariant(name[0]) + name[1..];
    }
}

internal static class XPScriptNativeJson
{
    private const int MaxParseBytes = 8 * 1024 * 1024;
    private const int MaxDepth = 64;
    private const int MaxNodes = 100_000;
    private static readonly System.Text.Json.JsonSerializerOptions SerializerOptions = new(System.Text.Json.JsonSerializerDefaults.Web) { MaxDepth = MaxDepth, IncludeFields = true, PropertyNameCaseInsensitive = true, Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter(), new LSRefJsonConverterFactory(), new LSObjectJsonConverterFactory() } };

    internal static long Size(System.Text.Json.Nodes.JsonNode? node)
        => Encoding.UTF8.GetByteCount(node?.ToJsonString() ?? "null");

    internal static int ItemCount(System.Text.Json.Nodes.JsonNode? node)
        => node switch { null => 0, System.Text.Json.Nodes.JsonObject obj => obj.Count, System.Text.Json.Nodes.JsonArray array => array.Count, _ => 1 };

    public static XPScriptJsonDocument CreateDocument() => new(new System.Text.Json.Nodes.JsonObject());
    public static XPScriptJsonObject CreateObject() => new(new System.Text.Json.Nodes.JsonObject());
    public static XPScriptJsonArray CreateArray() => new(new System.Text.Json.Nodes.JsonArray());
    public static XPScriptJsonElement CreateElement() => new(null);
    public static XPScriptJsonElement CreateElement(object? value, object? name) => new(ToNode(value), XPScriptRuntime.CStr(name));
    public static XPScriptJsonDocument Parse(object? value) { var text = XPScriptRuntime.CStr(value); if (Encoding.UTF8.GetByteCount(text) > MaxParseBytes) throw new XPScriptRuntimeException(5, "JSON input exceeds the 8 MiB parse limit."); try { var node = System.Text.Json.Nodes.JsonNode.Parse(text, nodeOptions: null, documentOptions: new System.Text.Json.JsonDocumentOptions { MaxDepth = MaxDepth }); ValidateBudget(node); return new XPScriptJsonDocument(node); } catch (System.Text.Json.JsonException) { throw new XPScriptRuntimeException(5, "Invalid JSON input."); } }
    public static string Stringify(object? value) { var node = ToNode(value); ValidateBudget(node); return node?.ToJsonString() ?? "null"; }

    public static object? ToObject(object? jsonValue, object? contract)
    {
        if (contract is null || XPScriptNullRuntime.IsNull(contract)) throw new XPScriptRuntimeException(91, "JSON ToObject requires a target class instance.");
        var target = contract is ILSObjectReference reference ? reference.ObjectValue : contract;
        if (target is null) throw new XPScriptRuntimeException(91, "JSON ToObject target cannot be Nothing.");
        var node = JsonNodeFromValue(jsonValue); ValidateBudget(node);
        try
        {
            var value = System.Text.Json.JsonSerializer.Deserialize(node?.ToJsonString() ?? "null", target.GetType(), SerializerOptions);
            if (value is null) throw new XPScriptRuntimeException(5, "JSON value cannot be converted to the requested class.");
            return value;
        }
        catch (System.Text.Json.JsonException) { throw new XPScriptRuntimeException(13, "JSON value does not match the requested class."); }
        catch (NotSupportedException) { throw new XPScriptRuntimeException(13, "Requested class is not supported for JSON deserialization."); }
    }

    private static System.Text.Json.Nodes.JsonNode? JsonNodeFromValue(object? value) => value switch
    {
        XPScriptJsonDocument document => document.Node,
        XPScriptJsonObject obj => obj.Node,
        XPScriptJsonArray array => array.Node,
        XPScriptJsonElement element => element.Node,
        _ => ToNode(value)
    };

    internal static System.Text.Json.Nodes.JsonNode? ToNode(object? value)
    {
        System.Text.Json.Nodes.JsonNode? node;
        try
        {
            node = value switch
            {
                null => null, _ when XPScriptNullRuntime.IsNull(value) => null, ILSObjectReference reference when reference.IsNothing => null,
                ILSObjectReference reference => ToNode(reference.ObjectValue), LSArray array => ArrayToNode(array), XPScriptJsonDocument document => document.Node?.DeepClone(),
                XPScriptJsonObject obj => obj.Node.DeepClone(), XPScriptJsonArray array => array.Node.DeepClone(), XPScriptJsonElement element => element.Node?.DeepClone(),
                IXPScriptJsonNodeConvertible convertible => convertible.ToJsonNode()?.DeepClone(), System.Text.Json.Nodes.JsonNode jsonNode => jsonNode.DeepClone(),
                string s => System.Text.Json.Nodes.JsonValue.Create(s), bool b => System.Text.Json.Nodes.JsonValue.Create(b), byte n => System.Text.Json.Nodes.JsonValue.Create(n), short n => System.Text.Json.Nodes.JsonValue.Create(n), int n => System.Text.Json.Nodes.JsonValue.Create(n), long n => System.Text.Json.Nodes.JsonValue.Create(n),
                float n => CreateFiniteNumber(n), double n => CreateFiniteNumber(n), decimal n => System.Text.Json.Nodes.JsonValue.Create(n), DateTime dt => System.Text.Json.Nodes.JsonValue.Create(dt),
                _ => System.Text.Json.JsonSerializer.SerializeToNode(value, value.GetType(), SerializerOptions)
            };
        }
        catch (System.Text.Json.JsonException) { throw new XPScriptRuntimeException(5, "Value cannot be converted to JSON within the supported depth limit."); }
        catch (NotSupportedException) { throw new XPScriptRuntimeException(5, "Value type is not supported for JSON conversion."); }
        ValidateBudget(node); return node;
    }
    private static System.Text.Json.Nodes.JsonNode ArrayToNode(LSArray array) { if (!array.IsAllocated || array.Rank < 1) return new System.Text.Json.Nodes.JsonArray(); var indices = new int[array.Rank]; return BuildDimension(0); System.Text.Json.Nodes.JsonArray BuildDimension(int dimension) { var result = new System.Text.Json.Nodes.JsonArray(); for (var index = array.LBound(dimension + 1); index <= array.UBound(dimension + 1); index++) { indices[dimension] = index; if (dimension + 1 < array.Rank) { result.Add(BuildDimension(dimension + 1)); continue; } result.Add(ToNode(array.Get(indices.Select(value => (object?)value).ToArray()))); } return result; } }
    internal static XPScriptJsonDocument DocumentFromNode(System.Text.Json.Nodes.JsonNode? node) => new(node);
    internal static object? FromNode(System.Text.Json.Nodes.JsonNode? node) { if (node is null) return null; if (node is System.Text.Json.Nodes.JsonObject obj) return new XPScriptJsonObject(obj); if (node is System.Text.Json.Nodes.JsonArray array) return new XPScriptJsonArray(array); if (node is System.Text.Json.Nodes.JsonValue value) { if (value.TryGetValue<bool>(out var b)) return b; if (value.TryGetValue<byte>(out var b8)) return b8; if (value.TryGetValue<short>(out var i16)) return i16; if (value.TryGetValue<int>(out var i32)) return i32; if (value.TryGetValue<long>(out var i64)) return i64; if (value.TryGetValue<decimal>(out var dec)) return dec; if (value.TryGetValue<float>(out var f)) { if (!float.IsFinite(f)) throw new XPScriptRuntimeException(5, "JSON numeric value is outside the supported finite range."); return f; } if (value.TryGetValue<double>(out var d)) { if (!double.IsFinite(d)) throw new XPScriptRuntimeException(5, "JSON numeric value is outside the supported finite range."); return d; } if (value.TryGetValue<string>(out var s)) return s; } return new XPScriptJsonElement(node); }
    internal static void ValidateBudget(System.Text.Json.Nodes.JsonNode? node) { try { while (node?.Parent is { } parent) node = parent; var nodes = 0; long payload = 0; Visit(node, 0, ref nodes, ref payload); } catch (OverflowException) { throw new XPScriptRuntimeException(5, "JSON value exceeds the supported resource budget."); } }
    private static System.Text.Json.Nodes.JsonNode CreateFiniteNumber(float value) { if (!float.IsFinite(value)) throw new XPScriptRuntimeException(5, "JSON numeric values must be finite."); return System.Text.Json.Nodes.JsonValue.Create(value)!; }
    private static System.Text.Json.Nodes.JsonNode CreateFiniteNumber(double value) { if (!double.IsFinite(value)) throw new XPScriptRuntimeException(5, "JSON numeric values must be finite."); return System.Text.Json.Nodes.JsonValue.Create(value)!; }
    private static void Visit(System.Text.Json.Nodes.JsonNode? node, int depth, ref int nodes, ref long payload) { if (node is null) return; if (depth > MaxDepth) throw new XPScriptRuntimeException(5, "JSON nesting exceeds the maximum depth of 64."); nodes = checked(nodes + 1); if (nodes > MaxNodes) throw new XPScriptRuntimeException(5, "JSON value exceeds the maximum node count of 100000."); switch (node) { case System.Text.Json.Nodes.JsonObject obj: foreach (var item in obj) { payload = checked(payload + Encoding.UTF8.GetByteCount(item.Key)); Visit(item.Value, depth + 1, ref nodes, ref payload); } break; case System.Text.Json.Nodes.JsonArray array: foreach (var item in array) Visit(item, depth + 1, ref nodes, ref payload); break; case System.Text.Json.Nodes.JsonValue value: if (value.TryGetValue<string>(out var text)) payload = checked(payload + Encoding.UTF8.GetByteCount(text)); else if (value.TryGetValue<bool>(out _)) payload = checked(payload + 5); else payload = checked(payload + 32); break; } }
}

internal sealed class XPScriptJsonDocument
{
    public XPScriptJsonDocument() : this(new System.Text.Json.Nodes.JsonObject()) { }
    internal XPScriptJsonDocument(System.Text.Json.Nodes.JsonNode? node) { XPScriptNativeJson.ValidateBudget(node); Node = node; }
    internal System.Text.Json.Nodes.JsonNode? Node { get; }
    public XPScriptJsonElement Root => new(Node);
    public string Stringify() => XPScriptNativeJson.Stringify(this);
    public int Size => XPScriptNativeJson.ItemCount(Node);
    public long SizeBytes() => XPScriptNativeJson.Size(Node);
    public object? ToObject(object? contract) => XPScriptNativeJson.ToObject(this, contract);
}
internal sealed class XPScriptJsonObject
{
    private int _cursor = -1;
    public XPScriptJsonObject() : this(new System.Text.Json.Nodes.JsonObject()) { }
    internal XPScriptJsonObject(System.Text.Json.Nodes.JsonObject node) { XPScriptNativeJson.ValidateBudget(node); Node = node; }
    internal System.Text.Json.Nodes.JsonObject Node { get; }
    public int Count => Node.Count;
    public object? Get(object? name) => XPScriptNativeJson.FromNode(Node[XPScriptRuntime.CStr(name)]);
    public int Size => Node.Count;
    public long SizeBytes() => XPScriptNativeJson.Size(Node);
    public XPScriptJsonElement? GetElementByName(object? name)
    {
        var key = XPScriptRuntime.CStr(name);
        return Node.ContainsKey(key) ? new XPScriptJsonElement(Node[key], key, value => Node[key] = value) : null;
    }
    public XPScriptJsonElement? GetFirstElement() { _cursor = 0; return ElementAt(_cursor, true); }
    public XPScriptJsonElement? GetNextElement() { _cursor++; return ElementAt(_cursor, true); }
    public XPScriptJsonElement? GetNthElement(object? indexValue, object? suppressErrors = null)
    {
        var oneBased = XPScriptRuntime.CInt(indexValue);
        var suppress = suppressErrors is null || XPScriptRuntime.CBool(suppressErrors);
        if (oneBased < 1 || oneBased > Size) { if (suppress) return null; throw new XPScriptRuntimeException(9, "Index is out of range."); }
        _cursor = oneBased - 1; return ElementAt(_cursor, false);
    }
    public XPScriptJsonElement AppendElement(object? value, object? name)
    {
        var key = XPScriptRuntime.CStr(name); if (key.Length == 0) throw new XPScriptRuntimeException(5, "JSON object elements require a name.");
        var previous = Node[key]?.DeepClone(); var hadPrevious = Node.ContainsKey(key); Node[key] = XPScriptNativeJson.ToNode(value);
        try { XPScriptNativeJson.ValidateBudget(Node); } catch { if (hadPrevious) Node[key] = previous; else Node.Remove(key); throw; }
        return GetElementByName(key)!;
    }
    public XPScriptJsonArray AppendArray(object? name)
    {
        var key = XPScriptRuntime.CStr(name); if (key.Length == 0) throw new XPScriptRuntimeException(5, "JSON object arrays require a name.");
        var previous = Node[key]?.DeepClone(); var hadPrevious = Node.ContainsKey(key); var array = new System.Text.Json.Nodes.JsonArray(); Node[key] = array;
        try { XPScriptNativeJson.ValidateBudget(Node); } catch { if (hadPrevious) Node[key] = previous; else Node.Remove(key); throw; }
        return new XPScriptJsonArray(array);
    }
    public XPScriptJsonObject AppendObject(object? name)
    {
        var key = XPScriptRuntime.CStr(name); if (key.Length == 0) throw new XPScriptRuntimeException(5, "JSON objects require a name.");
        var previous = Node[key]?.DeepClone(); var hadPrevious = Node.ContainsKey(key); var obj = new System.Text.Json.Nodes.JsonObject(); Node[key] = obj;
        try { XPScriptNativeJson.ValidateBudget(Node); } catch { if (hadPrevious) Node[key] = previous; else Node.Remove(key); throw; }
        return new XPScriptJsonObject(obj);
    }
    public void Copy(object? source)
    {
        if (source is not XPScriptJsonObject other) throw new XPScriptRuntimeException(13, "Copy requires XPJsonObject.");
        var candidate = (System.Text.Json.Nodes.JsonObject)other.Node.DeepClone(); XPScriptNativeJson.ValidateBudget(candidate);
        var previous = (System.Text.Json.Nodes.JsonObject)Node.DeepClone();
        Node.Clear(); foreach (var pair in candidate) Node[pair.Key] = pair.Value?.DeepClone();
        try { XPScriptNativeJson.ValidateBudget(Node); } catch { Node.Clear(); foreach (var pair in previous) Node[pair.Key] = pair.Value?.DeepClone(); throw; }
        _cursor = -1;
    }
    public void Set(object? name, object? value) { var key = XPScriptRuntime.CStr(name); var hadPrevious = Node.TryGetPropertyValue(key, out var previous); var previousCopy = previous?.DeepClone(); Node[key] = XPScriptNativeJson.ToNode(value); try { XPScriptNativeJson.ValidateBudget(Node); } catch { if (hadPrevious) Node[key] = previousCopy; else Node.Remove(key); throw; } }
    public void SetArray(object? name, XPScriptJsonArray value) => Set(name, value);
    public void Remove(object? name) => Node.Remove(XPScriptRuntime.CStr(name));
    public bool Contains(object? name) => Node.ContainsKey(XPScriptRuntime.CStr(name));
    public string Stringify() => XPScriptNativeJson.Stringify(this);
    public object? ToObject(object? contract) => XPScriptNativeJson.ToObject(this, contract);
    private XPScriptJsonElement? ElementAt(int index, bool suppress)
    {
        if (index < 0 || index >= Size) { if (suppress) return null; throw new XPScriptRuntimeException(9, "Index is out of range."); }
        var key = Node.ElementAt(index).Key; return GetElementByName(key);
    }
}
internal sealed class XPScriptJsonArray : System.Collections.IEnumerable
{
    private int _cursor = -1;
    public XPScriptJsonArray() : this(new System.Text.Json.Nodes.JsonArray()) { }
    internal XPScriptJsonArray(System.Text.Json.Nodes.JsonArray node) { XPScriptNativeJson.ValidateBudget(node); Node = node; }
    internal System.Text.Json.Nodes.JsonArray Node { get; }
    public int Count => Node.Count;
    public int Size => Node.Count;
    public long SizeBytes() => XPScriptNativeJson.Size(Node);
    public string Value => Stringify();
    public XPScriptJsonElement? GetFirstElement() { _cursor = 0; return ElementAt(_cursor, true); }
    public XPScriptJsonElement? GetNextElement() { _cursor++; return ElementAt(_cursor, true); }
    public XPScriptJsonElement? GetNthElement(object? indexValue, object? suppressErrors = null)
    {
        var oneBased = XPScriptRuntime.CInt(indexValue);
        var suppress = suppressErrors is null || XPScriptRuntime.CBool(suppressErrors);
        if (oneBased < 1 || oneBased > Size) { if (suppress) return null; throw new XPScriptRuntimeException(9, "Index is out of range."); }
        _cursor = oneBased - 1; return ElementAt(_cursor, false);
    }
    public void Add(object? value) { Node.Add(XPScriptNativeJson.ToNode(value)); try { XPScriptNativeJson.ValidateBudget(Node); } catch { Node.RemoveAt(Node.Count - 1); throw; } }
    public XPScriptJsonElement AppendElement(object? value) { Add(value); return ElementAt(Node.Count - 1, false)!; }
    public XPScriptJsonArray AppendArray() { var array = new System.Text.Json.Nodes.JsonArray(); Node.Add(array); try { XPScriptNativeJson.ValidateBudget(Node); } catch { Node.RemoveAt(Node.Count - 1); throw; } return new XPScriptJsonArray(array); }
    public XPScriptJsonObject AppendObject() { var obj = new System.Text.Json.Nodes.JsonObject(); Node.Add(obj); try { XPScriptNativeJson.ValidateBudget(Node); } catch { Node.RemoveAt(Node.Count - 1); throw; } return new XPScriptJsonObject(obj); }
    public System.Collections.IEnumerator GetEnumerator() => Node.Select(XPScriptNativeJson.FromNode).ToArray().GetEnumerator();
    public object? Get(object? indexValue) { var index = XPScriptRuntime.CInt(indexValue); if (index < 0 || index >= Node.Count) throw new XPScriptRuntimeException(9, "JSON array index out of range."); return XPScriptNativeJson.FromNode(Node[index]); }
    public void Set(object? indexValue, object? value) { var index = XPScriptRuntime.CInt(indexValue); if (index < 0 || index >= Node.Count) throw new XPScriptRuntimeException(9, "JSON array index out of range."); var previous = Node[index]?.DeepClone(); Node[index] = XPScriptNativeJson.ToNode(value); try { XPScriptNativeJson.ValidateBudget(Node); } catch { Node[index] = previous; throw; } }
    public void RemoveAt(object? indexValue) { var index = XPScriptRuntime.CInt(indexValue); if (index < 0 || index >= Node.Count) throw new XPScriptRuntimeException(9, "JSON array index out of range."); Node.RemoveAt(index); }
    public void Copy(object? source)
    {
        if (source is not XPScriptJsonArray other) throw new XPScriptRuntimeException(13, "Copy requires XPJsonArray.");
        var candidate = (System.Text.Json.Nodes.JsonArray)other.Node.DeepClone(); XPScriptNativeJson.ValidateBudget(candidate);
        var previous = (System.Text.Json.Nodes.JsonArray)Node.DeepClone();
        Node.Clear(); foreach (var item in candidate) Node.Add(item?.DeepClone());
        try { XPScriptNativeJson.ValidateBudget(Node); } catch { Node.Clear(); foreach (var item in previous) Node.Add(item?.DeepClone()); throw; }
        _cursor = -1;
    }
    public string Stringify() => XPScriptNativeJson.Stringify(this);
    public object? ToObject(object? contract) => XPScriptNativeJson.ToObject(this, contract);
    private XPScriptJsonElement? ElementAt(int index, bool suppress)
    {
        if (index < 0 || index >= Size) { if (suppress) return null; throw new XPScriptRuntimeException(9, "Index is out of range."); }
        return new XPScriptJsonElement(Node[index], "", value => Node[index] = value);
    }
}
internal sealed class XPScriptJsonElement
{
    public XPScriptJsonElement() : this(null) { }
    internal XPScriptJsonElement(System.Text.Json.Nodes.JsonNode? node, string name = "", Action<System.Text.Json.Nodes.JsonNode?>? setter = null) { XPScriptNativeJson.ValidateBudget(node); Node = node; Name = name; _setter = setter; }
    internal System.Text.Json.Nodes.JsonNode? Node { get; set; }
    private readonly Action<System.Text.Json.Nodes.JsonNode?>? _setter;
    public string Name { get; }
    public int Size => XPScriptNativeJson.ItemCount(Node);
    public long SizeBytes() => XPScriptNativeJson.Size(Node);
    public string Type => Node switch { null => "Null", System.Text.Json.Nodes.JsonObject => "Object", System.Text.Json.Nodes.JsonArray => "Array", System.Text.Json.Nodes.JsonValue value when value.TryGetValue<bool>(out _) => "Boolean", System.Text.Json.Nodes.JsonValue value when value.TryGetValue<string>(out _) => "String", System.Text.Json.Nodes.JsonValue => "Number", _ => "Null" };
    public object? Value
    {
        get => XPScriptNativeJson.FromNode(Node);
        set
        {
            var replacement = XPScriptNativeJson.ToNode(value);
            XPScriptNativeJson.ValidateBudget(replacement);
            Node = replacement;
            _setter?.Invoke(replacement);
        }
    }
    public void Copy(object? source)
    {
        if (source is not XPScriptJsonElement element) throw new XPScriptRuntimeException(13, "Copy requires XPJsonElement.");
        Value = element.Node?.DeepClone();
    }
    public XPScriptJsonObject? AsObject() => Node is System.Text.Json.Nodes.JsonObject obj ? new(obj) : null;
    public XPScriptJsonArray? AsArray() => Node is System.Text.Json.Nodes.JsonArray array ? new(array) : null;
    public object? ToObject(object? contract) => XPScriptNativeJson.ToObject(this, contract);
}

internal sealed class XPScriptJsonNavigator
{
    private int _cursor = -1;
    internal System.Text.Json.Nodes.JsonNode Root { get; private set; }
    public bool PreferJSONNavigator { get; set; } = true;
    public bool PreferUTF8 { get; set; } = true;
    public XPScriptJsonNavigator(object? input = null)
    {
        if (input is null || XPScriptNullRuntime.IsNull(input)) Root = new System.Text.Json.Nodes.JsonObject();
        else if (input is XPScriptJsonNavigator navigator) Root = navigator.Root.DeepClone();
        else if (input is XPScriptJsonDocument document) Root = document.Node?.DeepClone() ?? new System.Text.Json.Nodes.JsonObject();
        else Root = XPScriptNativeJson.Parse(input).Node ?? new System.Text.Json.Nodes.JsonObject();
    }
    public XPScriptJsonElement? GetElementByName(object? name) => Root is System.Text.Json.Nodes.JsonObject obj && obj.ContainsKey(XPScriptRuntime.CStr(name)) ? ElementFromObject(obj, XPScriptRuntime.CStr(name)) : null;
    public XPScriptJsonElement? GetElementByPointer(object? pointer)
    {
        var text = XPScriptRuntime.CStr(pointer); if (text.Length == 0) return new XPScriptJsonElement(Root, "", value => Root = value ?? new System.Text.Json.Nodes.JsonObject());
        if (!text.StartsWith("/", StringComparison.Ordinal)) throw new XPScriptRuntimeException(5, "JSON Pointer must start with '/'.");
        System.Text.Json.Nodes.JsonNode? current = Root, parent = null; string? property = null; int? index = null;
        foreach (var raw in text.Split('/').Skip(1))
        {
            var token = raw.Replace("~1", "/", StringComparison.Ordinal).Replace("~0", "~", StringComparison.Ordinal); parent = current; property = null; index = null;
            if (current is System.Text.Json.Nodes.JsonObject obj) { if (!obj.TryGetPropertyValue(token, out current)) return null; property = token; }
            else if (current is System.Text.Json.Nodes.JsonArray arr && int.TryParse(token, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var i) && i >= 0 && i < arr.Count) { current = arr[i]; index = i; }
            else return null;
        }
        if (parent is System.Text.Json.Nodes.JsonObject parentObject && property is not null) return ElementFromObject(parentObject, property);
        if (parent is System.Text.Json.Nodes.JsonArray parentArray && index.HasValue) return ElementFromArray(parentArray, index.Value);
        return new XPScriptJsonElement(current);
    }
    public XPScriptJsonElement? GetFirstElement() { _cursor = 0; return ElementAt(_cursor, true); }
    public XPScriptJsonElement? GetNextElement() { _cursor++; return ElementAt(_cursor, true); }
    public XPScriptJsonElement? GetNthElement(object? indexValue, object? suppressErrors = null)
    {
        var oneBased = XPScriptRuntime.CInt(indexValue); var suppress = suppressErrors is null || XPScriptRuntime.CBool(suppressErrors); var size = Root is System.Text.Json.Nodes.JsonObject o ? o.Count : Root is System.Text.Json.Nodes.JsonArray a ? a.Count : 1;
        if (oneBased < 1 || oneBased > size) { if (suppress) return null; throw new XPScriptRuntimeException(9, "Index is out of range."); }
        _cursor = oneBased - 1; return ElementAt(_cursor, false);
    }
    public string Stringify() => XPScriptNativeJson.Stringify(Root);
    public int Size => XPScriptNativeJson.ItemCount(Root);
    public long SizeBytes() => XPScriptNativeJson.Size(Root);
    public XPScriptJsonElement AppendElement(object? value, object? name = null)
    {
        if (Root is System.Text.Json.Nodes.JsonObject obj)
        {
            var key = XPScriptRuntime.CStr(name); if (key.Length == 0) throw new XPScriptRuntimeException(5, "JSON object elements require a name.");
            var previous = obj[key]?.DeepClone(); var hadPrevious = obj.ContainsKey(key); obj[key] = XPScriptNativeJson.ToNode(value);
            try { XPScriptNativeJson.ValidateBudget(Root); } catch { if (hadPrevious) obj[key] = previous; else obj.Remove(key); throw; }
            return ElementFromObject(obj, key);
        }
        if (Root is System.Text.Json.Nodes.JsonArray arr)
        {
            arr.Add(XPScriptNativeJson.ToNode(value));
            try { XPScriptNativeJson.ValidateBudget(Root); } catch { arr.RemoveAt(arr.Count - 1); throw; }
            return ElementFromArray(arr, arr.Count - 1);
        }
        throw new XPScriptRuntimeException(5, "Cannot append to a scalar JSON root.");
    }
    public XPScriptJsonArray AppendArray(object? name = null) { var child = new System.Text.Json.Nodes.JsonArray(); AddChild(child, name); return new XPScriptJsonArray(child); }
    public XPScriptJsonObject AppendObject(object? name = null) { var child = new System.Text.Json.Nodes.JsonObject(); AddChild(child, name); return new XPScriptJsonObject(child); }
    private void AddChild(System.Text.Json.Nodes.JsonNode child, object? name)
    {
        if (Root is System.Text.Json.Nodes.JsonObject obj)
        {
            var key = XPScriptRuntime.CStr(name); if (key.Length == 0) throw new XPScriptRuntimeException(5, "JSON object children require a name.");
            var previous = obj[key]?.DeepClone(); var hadPrevious = obj.ContainsKey(key); obj[key] = child;
            try { XPScriptNativeJson.ValidateBudget(Root); } catch { if (hadPrevious) obj[key] = previous; else obj.Remove(key); throw; }
        }
        else if (Root is System.Text.Json.Nodes.JsonArray arr)
        {
            arr.Add(child); try { XPScriptNativeJson.ValidateBudget(Root); } catch { arr.RemoveAt(arr.Count - 1); throw; }
        }
        else throw new XPScriptRuntimeException(5, "Cannot append to a scalar JSON root.");
    }
    private XPScriptJsonElement? ElementAt(int index, bool suppress)
    {
        if (Root is System.Text.Json.Nodes.JsonObject obj) { if (index < 0 || index >= obj.Count) { if (suppress) return null; throw new XPScriptRuntimeException(9, "Index is out of range."); } return ElementFromObject(obj, obj.ElementAt(index).Key); }
        if (Root is System.Text.Json.Nodes.JsonArray arr) { if (index < 0 || index >= arr.Count) { if (suppress) return null; throw new XPScriptRuntimeException(9, "Index is out of range."); } return ElementFromArray(arr, index); }
        return index == 0 ? new XPScriptJsonElement(Root, "", value => Root = value ?? new System.Text.Json.Nodes.JsonObject()) : null;
    }
    private static XPScriptJsonElement ElementFromObject(System.Text.Json.Nodes.JsonObject obj, string key) => new(obj[key], key, value => obj[key] = value);
    private static XPScriptJsonElement ElementFromArray(System.Text.Json.Nodes.JsonArray arr, int index) => new(arr[index], "", value => arr[index] = value);
}
""";
}
