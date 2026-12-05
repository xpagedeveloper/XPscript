namespace XPScript.Compiler.Syntax;

internal static class DanglingLineContinuationValidator
{
    internal static SyntaxDiagnostic? Find(string source)
    {
        var lines = source.Split('\n');
        var offset = 0;
        var lastNonEmptyLine = -1;
        for (var i = 0; i < lines.Length; i++)
            if (lines[i].Trim().Length > 0) lastNonEmptyLine = i;

        for (var i = 0; i <= lastNonEmptyLine; i++)
        {
            var line = lines[i];
            var end = line.Length;
            while (end > 0 && char.IsWhiteSpace(line[end - 1])) end--;
            if (i == lastNonEmptyLine && end > 0 && line[end - 1] == '_' && IsOutsideStringAndComment(line, end - 1))
            {
                return new SyntaxDiagnostic(
                    CompilerDiagnosticCodes.InvalidSyntax,
                    "A line continuation must be followed by a source line.",
                    new TextSpan(offset + end - 1, 1),
                    [
                        new CompileDiagnosticProperty { Name = "foundToken", Value = "_" },
                        new CompileDiagnosticProperty { Name = "expectedConstruct", Value = "following source line" }
                    ]);
            }
            offset += line.Length + 1;
        }

        return null;
    }

    private static bool IsOutsideStringAndComment(string line, int index)
    {
        var inString = false;
        for (var i = 0; i < index; i++)
        {
            if (line[i] == '\'' && !inString) break;
            if (line[i] != '"') continue;
            if (inString && i + 1 < index && line[i + 1] == '"') { i++; continue; }
            inString = !inString;
        }
        return !inString;
    }
}
