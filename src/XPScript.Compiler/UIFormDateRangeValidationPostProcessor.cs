namespace XPScript.Compiler;

internal sealed class UIFormDateRangeValidationPostProcessor
{
    public string Transform(string generated)
    {
        ArgumentNullException.ThrowIfNull(generated);
        generated = ReplaceRequired(
            generated,
            """
                regexPattern = field.RegexPattern
""",
            """
                regexPattern = field.RegexPattern
""",
            "bridge-metadata");

        generated = ReplaceRequired(
            generated,
            """
                case "DateField": html.Append("<input type=\"date\" id=\"xps_").Append(name).Append("\" name=\"").Append(name).Append("\" value=\"").Append(value).Append("\"").Append(required).Append(">"); break;
""",
            """
                case "DateField":
                    html.Append("<input type=\"date\" id=\"xps_").Append(name).Append("\" name=\"").Append(name).Append("\" value=\"").Append(value).Append("\"");
                    if (field.DateMinimum is { } minimum) html.Append(" min=\"").Append(minimum.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture)).Append("\"");
                    if (field.DateMaximum is { } maximum) html.Append(" max=\"").Append(maximum.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture)).Append("\"");
                    html.Append(required).Append(">");
                    break;
""",
            "web-render");

        return generated;
    }

    private static string ReplaceRequired(string source, string oldValue, string newValue, string stage)
    {
        if (!source.Contains(oldValue, StringComparison.Ordinal))
            throw new CompilerException($"Unable to install UIForm date range validation runtime ({stage}).");
        return source.Replace(oldValue, newValue, StringComparison.Ordinal);
    }
}
