using System.Text.RegularExpressions;

namespace XPScript.Compiler;

internal static class UIFormModalBridgeInstaller
{
    private static readonly Regex ShowDialogPattern = new(
        @"(?ms)^    public string ShowDialog\(\)\r?\n    \{\r?\n        if \(!XPScriptUIWebAdapter\.IsAvailable\).*?^    \}\r?\n\r?\n(?=    private XPScriptUIField AddField)",
        RegexOptions.CultureInvariant);

    private const string Replacement = """
    public string ShowDialog()
    {
        XPScriptUI.Activate(this);
        _modal = true;
        _visible = true;
        if (XPScriptUIWebAdapter.IsAvailable)
        {
            if (XPScriptUIWebAdapter.Method.Equals("POST", StringComparison.OrdinalIgnoreCase))
            {
                foreach (var field in _fields)
                {
                    if (field.Type == "MultiListBox") ApplySubmittedValues(field, XPScriptUIWebAdapter.FormValues(field.Name));
                    else ApplySubmittedValue(field, XPScriptUIWebAdapter.FormFirst(field.Name));
                }
                _visible = false;
                return "OK";
            }
            XPScriptUIWebAdapter.WriteHtml(RenderWebForm());
            return "Pending";
        }

        try
        {
            if (!XPScriptUIDesktopAdapter.IsAvailable)
                throw new XPScriptRuntimeException(5, "UIForm.ShowDialog requires a configured UI backend or an active XPScript web request.");
            return XPScriptUIDesktopAdapter.ShowDialog(this, _fields, _data, ApplyDesktopValue, ApplyDesktopValues);
        }
        finally { _visible = false; }
    }

    private void ApplyDesktopValue(XPScriptUIField field, string submitted)
    {
        if (field.Type == "CheckBox" && !_data.Contains(field.Name) && submitted.Equals("false", StringComparison.OrdinalIgnoreCase))
            return;
        ApplySubmittedValue(field, submitted);
    }

    private void ApplyDesktopValues(XPScriptUIField field, IReadOnlyList<string> submitted)
        => ApplySubmittedValues(field, submitted);

""";

    internal static string InstallModalBridge(string generated)
    {
        ArgumentNullException.ThrowIfNull(generated);
        const string installedMarker = "private void ApplyDesktopValues(XPScriptUIField field, IReadOnlyList<string> submitted)";
        if (generated.Contains(installedMarker, StringComparison.Ordinal))
            return generated;

        var replaced = ShowDialogPattern.Replace(generated, Replacement, 1);
        if (string.Equals(replaced, generated, StringComparison.Ordinal))
            throw new CompilerException("Unable to install the UIForm modal runtime bridge into generated code.");
        return replaced;
    }
}
