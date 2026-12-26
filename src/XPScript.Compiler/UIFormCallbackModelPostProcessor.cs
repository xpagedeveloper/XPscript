using System.Text.RegularExpressions;

namespace XPScript.Compiler;

internal sealed class UIFormCallbackModelPostProcessor
{
    private const string InstalledSentinel = "internal sealed class XPScriptUIFormEvent";

    public string Transform(string generated)
    {
        ArgumentNullException.ThrowIfNull(generated);
        if (generated.Contains(InstalledSentinel, StringComparison.Ordinal)) return generated;

        var formDeclaration = "internal sealed partial class XPScriptUIForm : XPScriptUIComponent\r\n{";
        if (!generated.Contains(formDeclaration, StringComparison.Ordinal))
            formDeclaration = "internal sealed partial class XPScriptUIForm : XPScriptUIComponent\n{";
        generated = ReplaceRequired(
            generated,
            formDeclaration,
            """
public sealed class XPScriptUIFormEvent
{
    internal XPScriptUIFormEvent(
        XPScriptUIForm form,
        string eventType,
        string? eventId,
        object? value,
        IReadOnlyList<string>? values,
        object?[]? selectedItems = null)
    {
        Form = form;
        EventType = eventType;
        EventId = eventId ?? string.Empty;
        EventValue = value;
        Values = values is null ? [] : [.. values];
        SelectedItems = selectedItems is null ? value is null ? [] : [value] : [.. selectedItems];
    }

    public object Form { get; }
    public string EventType { get; }
    public string EventId { get; }
    public object? EventValue { get; }
    public IReadOnlyList<string> Values { get; }
    public int ValueCount => Values.Count;
    public string GetValue(object? indexValue)
    {
        int index;
        try { index = Convert.ToInt32(indexValue, System.Globalization.CultureInfo.InvariantCulture); }
        catch (Exception ex) when (ex is InvalidCastException or FormatException or OverflowException)
        {
            throw new XPScriptRuntimeException(13, "UI event value index must be an Integer.");
        }
        if (index < 0 || index >= Values.Count)
            throw new XPScriptRuntimeException(9, "UI event value index is out of range.");
        return Values[index];
    }
    public object? Item => EventValue;
    public object? SelectedItem => EventValue;
    public object?[] SelectedItems { get; }
    public string ControlName => EventId;
    public object? Value => EventValue;

    internal XPScriptJsonObject ToJsonObject()
    {
        var node = new System.Text.Json.Nodes.JsonObject
        {
            ["eventType"] = EventType,
            ["eventId"] = EventId,
            ["eventValue"] = XPScriptNativeJson.ToNode(EventValue),
            ["values"] = new System.Text.Json.Nodes.JsonArray(Values.Select(value => (System.Text.Json.Nodes.JsonNode?)System.Text.Json.Nodes.JsonValue.Create(value)).ToArray())
        };
        return new XPScriptJsonObject(node);
    }

    public string ToJson() => ToJsonObject().Stringify();
}

internal sealed partial class XPScriptUIForm
{
""",
            "event-type");

        generated = ReplaceRequired(
            generated,
            "    private readonly List<XPScriptUIButton> _buttons = [];",
            """
    private readonly List<XPScriptUIButton> _buttons = [];

    public XPScriptUIButton AddButtonCallback(object? name, object? label, object? handlerName, params object?[] callbackArguments)
    {
        var button = AddButton(name, label, handlerName);
        button.UseEventCallback = true;
        button.EventCallbackArguments = CopyEventCallbackArguments(callbackArguments);
        return button;
    }

    private static object?[] CopyEventCallbackArguments(object?[]? callbackArguments)
    {
        callbackArguments ??= [];
        if (callbackArguments.Length > 63)
            throw new XPScriptRuntimeException(5, "UIForm event callback supports at most 63 caller-supplied parameters.");
        return [.. callbackArguments];
    }

""",
            "button-callback-api");

        return generated;
    }

    private static string ReplaceRequired(string source, string oldValue, string newValue, string stage)
    {
        if (!source.Contains(oldValue, StringComparison.Ordinal))
            throw new CompilerException($"Unable to install UIForm callback model runtime extension ({stage}).");
        if (oldValue.Contains("XPScriptUIForm", StringComparison.Ordinal))
        {
            var index = source.IndexOf(oldValue, StringComparison.Ordinal);
            return source[..index] + newValue + source[(index + oldValue.Length)..];
        }
        return source.Replace(oldValue, newValue, StringComparison.Ordinal);
    }
}
