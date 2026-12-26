namespace XPScript.Compiler;

internal sealed class UIFormTemporalRangeValidationPostProcessor
{
    public string Transform(string generated)
    {
        ArgumentNullException.ThrowIfNull(generated);
        generated = ReplaceRequired(generated,
            """
                case "TimeField": html.Append("<input type=\"time\" id=\"xps_").Append(name).Append("\" name=\"").Append(name).Append("\" value=\"").Append(value).Append("\"").Append(required).Append(">"); break;
""",
            """
                case "TimeField":
                    html.Append("<input type=\"time\" id=\"xps_").Append(name).Append("\" name=\"").Append(name).Append("\" value=\"").Append(value).Append("\"");
                    if (field.TimeMinimum is { } minTime) html.Append(" min=\"").Append(minTime.ToString("HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture)).Append("\"");
                    if (field.TimeMaximum is { } maxTime) html.Append(" max=\"").Append(maxTime.ToString("HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture)).Append("\"");
                    html.Append(required).Append(">");
                    break;
""",
            "web-time-render");

        generated = ReplaceRequired(generated,
            """
                case "DateTimeField": html.Append("<input type=\"datetime-local\" id=\"xps_").Append(name).Append("\" name=\"").Append(name).Append("\" value=\"").Append(value).Append("\"").Append(required).Append(">"); break;
""",
            """
                case "DateTimeField":
                    html.Append("<input type=\"datetime-local\" id=\"xps_").Append(name).Append("\" name=\"").Append(name).Append("\" value=\"").Append(value).Append("\"");
                    if (field.DateTimeMinimum is { } minDateTime) html.Append(" min=\"").Append(minDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture)).Append("\"");
                    if (field.DateTimeMaximum is { } maxDateTime) html.Append(" max=\"").Append(maxDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture)).Append("\"");
                    html.Append(required).Append(">");
                    break;
""",
            "web-datetime-render");

        generated = ReplaceRequired(generated,
            """
                case "MonthField": html.Append("<input type=\"month\" id=\"xps_").Append(name).Append("\" name=\"").Append(name).Append("\" value=\"").Append(value).Append("\"").Append(required).Append(">"); break;
""",
            """
                case "MonthField":
                    html.Append("<input type=\"month\" id=\"xps_").Append(name).Append("\" name=\"").Append(name).Append("\" value=\"").Append(value).Append("\"");
                    if (field.MonthMinimum is { } minMonth) html.Append(" min=\"").Append(minMonth.ToString("yyyy-MM", System.Globalization.CultureInfo.InvariantCulture)).Append("\"");
                    if (field.MonthMaximum is { } maxMonth) html.Append(" max=\"").Append(maxMonth.ToString("yyyy-MM", System.Globalization.CultureInfo.InvariantCulture)).Append("\"");
                    html.Append(required).Append(">");
                    break;
""",
            "web-month-render");

        return generated;
    }

    private static string ReplaceRequired(string source, string oldValue, string newValue, string stage)
    {
        if (!source.Contains(oldValue, StringComparison.Ordinal))
            throw new CompilerException($"Unable to install UIForm temporal range validation runtime ({stage}).");
        return source.Replace(oldValue, newValue, StringComparison.Ordinal);
    }
}
