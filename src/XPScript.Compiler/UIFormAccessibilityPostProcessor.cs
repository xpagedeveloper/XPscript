using System.Text.RegularExpressions;

namespace XPScript.Compiler;

internal sealed class UIFormAccessibilityPostProcessor
{
    private const string Sentinel = "public string AccessibleName { get; set; } = string.Empty;";
    private const string BaseUiRuntimeSentinel = "internal static class XPScriptUI";

    private static readonly string[] FeatureTokens =
    [
        ".AccessibleName", ".AccessibleDescription", ".AccessibleHelpText", ".AccessibleLive",
        ".AccessibilityHidden", ".Focusable", ".IsTabStop", ".TabIndex", ".HasFocus",
        ".AccessKey", ".HotKey", ".InitialFocus", ".FocusedField", ".Focus(",
        ".FocusFirst(", ".FocusFirstInvalid(", ".FocusNext(", ".FocusPrevious(",
        ".ValidationErrors", ".HasValidationErrors", ".SetValidationError(",
        ".ClearValidationError(", ".GetValidationErrors(", ".ValidationSummary",
        ".FocusFirstError", ".AnnounceValidationErrors", ".Announce("
    ];

    public string Transform(string generated, string? applicationSource = null)
    {
        ArgumentNullException.ThrowIfNull(generated);
        if (!NeedsAccessibilityRuntime(applicationSource ?? generated)) return generated;
        const string fieldPropertiesMarker = "    public bool IsTabStop { get; set; }";
        if (!generated.Contains(Sentinel, StringComparison.Ordinal) || !generated.Contains(fieldPropertiesMarker, StringComparison.Ordinal))
            throw new CompilerException("UIForm accessibility state is missing from the shared component runtime.");

        const string requiredMarker = "            var required = field.Required ? \" required\" : string.Empty;";
        generated = ReplaceOnceRequired(
            generated,
            requiredMarker,
            Block(
                requiredMarker,
                "            var validationError = field.ValidationError.Length > 0 ? field.ValidationError : GetValidationError(field.Name);",
                "            var accessibility = BuildAccessibilityAttributes(field, name, validationError);"));

        generated = AddAccessibilityAttributesToRenderer(generated);
        generated = AddFieldMessagesAndAnnouncement(generated);

        const string getFieldValueStringMarker = "    public string GetFieldValueString(object? name)";
        generated = ReplaceOnceRequired(
            generated,
            getFieldValueStringMarker,
            Block(
                "    private string BuildAccessibilityAttributes(XPScriptUIField field, string encodedName, string validationError)",
                "    {",
                "        var html = new System.Text.StringBuilder();",
                "        if (field.AccessibleName.Length > 0) html.Append(\" aria-label=\\\"\").Append(System.Net.WebUtility.HtmlEncode(field.AccessibleName)).Append(\"\\\"\");",
                "        var describedBy = new List<string>();",
                "        if (field.AccessibleDescription.Length > 0 || field.AccessibleHelpText.Length > 0) describedBy.Add(\"xps_\" + encodedName + \"_help\");",
                "        if (validationError.Length > 0) describedBy.Add(\"xps_\" + encodedName + \"_error\");",
                "        if (describedBy.Count > 0) html.Append(\" aria-describedby=\\\"\").Append(string.Join(\" \", describedBy)).Append(\"\\\"\");",
                "        if (validationError.Length > 0) html.Append(\" aria-invalid=\\\"true\\\"\");",
                "        if (field.AccessibilityHidden) html.Append(\" aria-hidden=\\\"true\\\" tabindex=\\\"-1\\\"\");",
                "        else if (!field.IsTabStop || !field.Focusable) html.Append(\" tabindex=\\\"-1\\\"\");",
                "        else html.Append(\" tabindex=\\\"\").Append(field.TabIndex).Append(\"\\\"\");",
                "        if (field.Name.Equals(_initialFocus, StringComparison.OrdinalIgnoreCase)) html.Append(\" autofocus\");",
                "        if (field.AccessibleLive.Equals(\"Polite\", StringComparison.OrdinalIgnoreCase)) html.Append(\" aria-live=\\\"polite\\\"\");",
                "        else if (field.AccessibleLive.Equals(\"Assertive\", StringComparison.OrdinalIgnoreCase)) html.Append(\" aria-live=\\\"assertive\\\"\");",
                "        if (field.AccessKey.Length > 0) html.Append(\" accesskey=\\\"\").Append(System.Net.WebUtility.HtmlEncode(field.AccessKey)).Append(\"\\\"\");",
                "        return html.ToString();",
                "    }",
                string.Empty,
                getFieldValueStringMarker));

        return generated;
    }

    private static bool NeedsAccessibilityRuntime(string generated)
    {
        var runtimeIndex = generated.IndexOf(BaseUiRuntimeSentinel, StringComparison.Ordinal);
        var scriptPart = runtimeIndex >= 0 ? generated[..runtimeIndex] : generated;
        foreach (var token in FeatureTokens)
        {
            if (scriptPart.Contains(token, StringComparison.OrdinalIgnoreCase)) return true;
        }
        return false;
    }

    private static string AddAccessibilityAttributesToRenderer(string generated)
    {
        var start = FindRendererStart(generated);
        var end = generated.IndexOf("        return html.ToString();", start, StringComparison.Ordinal);
        if (end < 0) throw new CompilerException("Unable to install UIForm accessibility runtime support (renderer return).");
        var segment = generated[start..end];
        var replaced = segment.Replace(".Append(required)", ".Append(required).Append(accessibility)", StringComparison.Ordinal);
        if (string.Equals(segment, replaced, StringComparison.Ordinal))
            throw new CompilerException("Unable to install UIForm accessibility runtime support (renderer attributes).");
        return generated[..start] + replaced + generated[end..];
    }

    private static string AddFieldMessagesAndAnnouncement(string generated)
    {
        var start = FindRendererStart(generated);
        const string fieldsLoop = "        foreach (var field in _fields)";
        var fieldsIndex = generated.IndexOf(fieldsLoop, start, StringComparison.Ordinal);
        if (fieldsIndex < 0) throw new CompilerException("Unable to install UIForm accessibility runtime support (field loop).");
        const string firstErrorFocus = "        if (FocusFirstError && HasValidationErrors && _initialFocus.Length == 0) FocusFirstInvalid();\n";
        generated = generated.Insert(fieldsIndex, firstErrorFocus);

        start = FindRendererStart(generated);
        var submitIndex = FindSubmitIndex(generated, start);
        if (submitIndex < 0) throw new CompilerException("Unable to install UIForm accessibility runtime support (submit button).");

        const string closeMarker = "            html.Append(\"</div>\");";
        var fieldClose = generated.LastIndexOf(closeMarker, submitIndex, StringComparison.Ordinal);
        if (fieldClose < start) throw new CompilerException("Unable to install UIForm accessibility runtime support (field wrapper).");

        var fieldMessages = Block(
            "            if (field.AccessibleDescription.Length > 0 || field.AccessibleHelpText.Length > 0)",
            "                html.Append(\"<div class=\\\"xpscript-uiform-help\\\" id=\\\"xps_\").Append(name).Append(\"_help\\\">\").Append(System.Net.WebUtility.HtmlEncode(string.Join(\" \", new[] { field.AccessibleDescription, field.AccessibleHelpText }.Where(text => text.Length > 0)))).Append(\"</div>\");",
            "            if (validationError.Length > 0)",
            "                html.Append(\"<div class=\\\"xpscript-uiform-error\\\" id=\\\"xps_\").Append(name).Append(\"_error\\\" role=\\\"alert\\\">\").Append(System.Net.WebUtility.HtmlEncode(validationError)).Append(\"</div>\");",
            string.Empty);
        generated = generated.Insert(fieldClose, fieldMessages);

        start = FindRendererStart(generated);
        submitIndex = FindSubmitIndex(generated, start);
        if (submitIndex < 0) throw new CompilerException("Unable to install UIForm accessibility runtime support (submit button after field messages).");
        var submitLineStart = generated.LastIndexOf('\n', Math.Max(start, submitIndex - 1));
        submitLineStart = submitLineStart < 0 ? submitIndex : submitLineStart + 1;
        var announcement = Block(
            "        if (ValidationSummary && HasValidationErrors)",
            "            html.Append(\"<div class=\\\"xpscript-uiform-validation-summary\\\" role=\\\"alert\\\">\");",
            "            foreach (var item in _fields.Where(candidate => candidate.ValidationError.Length > 0))",
            "                html.Append(\"<div><a href=\\\"#xps_\").Append(System.Net.WebUtility.HtmlEncode(item.Name)).Append(\"\\\">\").Append(System.Net.WebUtility.HtmlEncode(item.Label.Length > 0 ? item.Label : item.Name)).Append(\": \").Append(System.Net.WebUtility.HtmlEncode(item.ValidationError)).Append(\"</a></div>\");",
            "            html.Append(\"</div>\");",
            "        if (AnnounceValidationErrors && HasValidationErrors)",
            "            html.Append(\"<div class=\\\"xpscript-uiform-live\\\" aria-live=\\\"assertive\\\">Validation errors need attention.</div>\");",
            "        if (_announcement.Length > 0)",
            "            html.Append(\"<div class=\\\"xpscript-uiform-live\\\" aria-live=\\\"\").Append(_announcementPriority.Equals(\"Assertive\", StringComparison.OrdinalIgnoreCase) ? \"assertive\" : \"polite\").Append(\"\\\">\").Append(System.Net.WebUtility.HtmlEncode(_announcement)).Append(\"</div>\");",
            string.Empty);
        return generated.Insert(submitLineStart, announcement);
    }

    private static int FindSubmitIndex(string generated, int rendererStart)
    {
        var rendererEnd = generated.IndexOf("        return html.ToString();", rendererStart, StringComparison.Ordinal);
        if (rendererEnd < 0) rendererEnd = generated.Length;
        // The original renderer used __xps_uiform_submit. The current renderer
        // emits the selected action as __xps_uiform_result; accessibility
        // messages still need to be inserted before that submit control.
        var markerIndex = generated.IndexOf("__xps_uiform_submit", rendererStart, StringComparison.Ordinal);
        if (markerIndex < 0)
            markerIndex = generated.IndexOf("__xps_uiform_result", rendererStart, StringComparison.Ordinal);
        if (markerIndex < 0 || markerIndex >= rendererEnd) return -1;
        var lineStart = generated.LastIndexOf('\n', Math.Max(rendererStart, markerIndex - 1));
        lineStart = lineStart < rendererStart ? rendererStart : lineStart + 1;
        var appendIndex = generated.IndexOf("html.Append(", lineStart, StringComparison.Ordinal);
        return appendIndex >= lineStart && appendIndex < markerIndex ? appendIndex : markerIndex;
    }

    private static int FindRendererStart(string generated)
    {
        var start = generated.IndexOf("    private string RenderWebForm(bool modal)\n    {", StringComparison.Ordinal);
        if (start >= 0) return start;
        start = generated.IndexOf("    private string RenderWebForm()\n    {", StringComparison.Ordinal);
        if (start >= 0) return start;
        throw new CompilerException("Unable to install UIForm accessibility runtime support (renderer signature).");
    }

    private static string Block(params string[] lines) => string.Join('\n', lines);

    private static string ReplaceOnceRequired(string source, string oldValue, string newValue)
    {
        var index = source.IndexOf(oldValue, StringComparison.Ordinal);
        if (index < 0)
        {
            if (oldValue.Contains("new XPScriptUIField", StringComparison.Ordinal))
            {
                var match = Regex.Match(
                    source,
                    @"var\s+field\s*=\s*new\s+XPScriptUIField\(this,\s*fieldName,\s*XPScriptRuntime\.CStr\(label\),\s*type\);\s*_fields\.Add\(field\);",
                    RegexOptions.CultureInvariant);
                if (match.Success)
                    return source[..match.Index] + newValue + source[(match.Index + match.Length)..];
                Console.Error.WriteLine("[XPScript UIForm] accessibility field anchor was already transformed; continuing with the existing field creation path.");
                return source;
            }
            throw new CompilerException("Unable to install UIForm accessibility runtime support (marker: " + oldValue.Trim() + ").");
        }
        return source[..index] + newValue + source[(index + oldValue.Length)..];
    }
}
