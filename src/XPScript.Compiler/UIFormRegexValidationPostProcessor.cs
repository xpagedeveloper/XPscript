namespace XPScript.Compiler;

internal sealed class UIFormRegexValidationPostProcessor
{
    public string Transform(string generated)
    {
        ArgumentNullException.ThrowIfNull(generated);
        if (!generated.Contains("public string RegexPattern { get; set; } = string.Empty;", StringComparison.Ordinal))
            throw new CompilerException("UIForm regex metadata is missing from the shared runtime model.");

        generated = ReplaceRequired(generated,
            """
            if (field.MaxLength.HasValue && submitted.Length > field.MaxLength.Value)
                throw new XPScriptRuntimeException(5, $"UIForm field '{field.Name}' must contain at most {field.MaxLength.Value} characters.");
        }

        switch (field.Type)
""",
            """
            if (field.MaxLength.HasValue && submitted.Length > field.MaxLength.Value)
                throw new XPScriptRuntimeException(5, $"UIForm field '{field.Name}' must contain at most {field.MaxLength.Value} characters.");
            if (submitted.Length > 0 && field.RegexPattern.Length > 0 &&
                !System.Text.RegularExpressions.Regex.IsMatch(
                    submitted,
                    field.RegexPattern,
                    System.Text.RegularExpressions.RegexOptions.CultureInvariant,
                    TimeSpan.FromMilliseconds(250)))
                throw new XPScriptRuntimeException(5, $"UIForm field '{field.Name}' does not match the required format.");
        }

        switch (field.Type)
""",
            "server-validation");

        return generated;
    }

    private static string ReplaceRequired(string source, string oldValue, string newValue, string stage)
    {
        if (!source.Contains(oldValue, StringComparison.Ordinal))
            throw new CompilerException($"Unable to install UIForm regex validation runtime ({stage}).");
        return source.Replace(oldValue, newValue, StringComparison.Ordinal);
    }
}
