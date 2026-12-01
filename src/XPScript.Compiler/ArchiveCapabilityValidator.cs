using System.Text;
using System.Text.RegularExpressions;
using XPScript.Compiler.Syntax;

namespace XPScript.Compiler;

internal sealed class ArchiveCapabilityValidator
{
    private sealed record ProcedureScope(int StartLine, int EndLine, IReadOnlyList<string> Parameters);

    private enum ArchiveMode
    {
        Unknown,
        ZipOnly,
        Extended
    }

    private static readonly HashSet<string> ExtendedFormats = new(StringComparer.OrdinalIgnoreCase)
    {
        "7Z", "7ZIP", "SEVENZIP",
        "RAR",
        "TAR",
        "GZ", "GZIP",
        "TAR.GZ", "TGZ", "TARGZIP",
        "TAR.BZ2", "TBZ", "TBZ2", "TARBZIP2",
        "TAR.LZ", "TLZ", "TARLZIP",
        "BZ2", "BZIP2",
        "LZ", "LZIP",
        "XZ",
        "ZST", "ZSTD", "ZSTANDARD"
    };

    private static readonly HashSet<string> ExtendedWritableFormats = new(StringComparer.OrdinalIgnoreCase)
    {
        "7Z", "7ZIP", "SEVENZIP",
        "TAR",
        "GZ", "GZIP",
        "TAR.GZ", "TGZ", "TARGZIP",
        "TAR.BZ2", "TBZ", "TBZ2", "TARBZIP2",
        "TAR.LZ", "TLZ", "TARLZIP"
    };

    private static readonly HashSet<string> ReadOnlyCreateFormats = new(StringComparer.OrdinalIgnoreCase)
    {
        "RAR",
        "BZ2", "BZIP2",
        "LZ", "LZIP",
        "XZ",
        "ZST", "ZSTD", "ZSTANDARD"
    };

    public void Validate(string source, string sourceName)
    {
        var normalizedSource = source.Replace("\r\n", "\n").Replace('\r', '\n');
        var stringSpans = new Lexer(normalizedSource).Lex()
            .Where(token => token.Kind == SyntaxKind.StringToken)
            .Select(token => token.Span)
            .ToArray();
        var lines = normalizedSource.Split('\n');
        var procedureScopes = GetProcedureScopes(normalizedSource);
        var moduleModes = new Dictionary<string, ArchiveMode>(StringComparer.OrdinalIgnoreCase);
        var modulePasswordConfigured = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var modes = moduleModes;
        var passwordConfigured = modulePasswordConfigured;
        HashSet<string>? procedureLocals = null;
        var lineStart = 0;

        for (var index = 0; index < lines.Length; index++)
        {
            var original = lines[index];
            var currentLineStart = lineStart;
            lineStart += original.Length + 1;

            var procedureScope = procedureScopes.FirstOrDefault(scope => scope.StartLine == index + 1);
            if (procedureScope is not null)
            {
                modes = new Dictionary<string, ArchiveMode>(moduleModes, StringComparer.OrdinalIgnoreCase);
                passwordConfigured = new HashSet<string>(modulePasswordConfigured, StringComparer.OrdinalIgnoreCase);
                procedureLocals = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var name in procedureScope.Parameters)
                {
                    procedureLocals.Add(name);
                    modes.Remove(name);
                    passwordConfigured.Remove(name);
                }
                continue;
            }

            if (procedureLocals is not null && procedureScopes.Any(scope => scope.EndLine == index + 1))
            {
                foreach (var name in moduleModes.Keys.ToArray())
                {
                    if (procedureLocals.Contains(name)) continue;
                    if (modes.TryGetValue(name, out var mode)) moduleModes[name] = mode;
                    else moduleModes.Remove(name);
                    modulePasswordConfigured.Remove(name);
                    if (passwordConfigured.Contains(name)) modulePasswordConfigured.Add(name);
                }

                modes = moduleModes;
                passwordConfigured = modulePasswordConfigured;
                procedureLocals = null;
                continue;
            }

            var logicalLine = JoinContinuedLines(lines, index);
            var line = StripComment(logicalLine).Trim();
            if (line.Length == 0) continue;

            var leadingWhitespace = original.Length - original.TrimStart().Length;
            var statementStart = currentLineStart + leadingWhitespace;
            foreach (var statement in SplitColonStatements(line))
            {
                var dimNew = Regex.Match(statement,
                    @"^Dim\s+(?<name>[A-Za-z_]\w*)\s+As\s+New\s+Archive\s*(?:\((?<args>.*)\))?\s*$",
                    RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
                if (dimNew.Success)
                {
                    var name = dimNew.Groups["name"].Value;
                    procedureLocals?.Add(name);
                    modes[name] = DetermineMode(dimNew.Groups["args"].Value, sourceName, index + 1, original);
                    passwordConfigured.Remove(name);
                    continue;
                }

                var dim = Regex.Match(statement,
                    @"^Dim\s+(?<name>[A-Za-z_]\w*)\s+As\s+Archive\s*$",
                    RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
                if (dim.Success)
                {
                    var name = dim.Groups["name"].Value;
                    procedureLocals?.Add(name);
                    modes[name] = ArchiveMode.Unknown;
                    continue;
                }

                var otherDim = Regex.Match(statement,
                    @"^(?:Dim|Static)\s+(?<name>[A-Za-z_]\w*)\b",
                    RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
                if (otherDim.Success)
                {
                    var name = otherDim.Groups["name"].Value;
                    procedureLocals?.Add(name);
                    modes.Remove(name);
                    passwordConfigured.Remove(name);
                    continue;
                }

                var assignment = Regex.Match(statement,
                    @"^(?:Set\s+)?(?<name>[A-Za-z_]\w*)\s*=\s*New\s+Archive\s*(?:\((?<args>.*)\))?\s*$",
                    RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
                if (assignment.Success && modes.ContainsKey(assignment.Groups["name"].Value))
                {
                    var name = assignment.Groups["name"].Value;
                    modes[name] = DetermineMode(assignment.Groups["args"].Value, sourceName, index + 1, original);
                    passwordConfigured.Remove(name);
                }
            }

            foreach (var item in modes)
            {
                if (item.Value == ArchiveMode.ZipOnly)
                {
                    ValidateZipOnlyUse(item.Key, line, statementStart, stringSpans, sourceName, index + 1, original);
                    continue;
                }

                if (item.Value != ArchiveMode.Extended) continue;
                ValidateExtendedUse(item.Key, line, statementStart, stringSpans, sourceName, index + 1, original);

                var prefix = Regex.Escape(item.Key);
                if (CodeIsMatch(line, $@"\b{prefix}\s*\.\s*Password\s*=", statementStart, stringSpans))
                    passwordConfigured.Add(item.Key);

                if (passwordConfigured.Contains(item.Key) && IsZipMutation(prefix, line, statementStart, stringSpans))
                    throw Diagnostic(sourceName, index + 1, original,
                        $"Password-protected ZIP writing is not supported. '{item.Key}' can use Password for reading encrypted ZIP archives, but creating or modifying an encrypted ZIP is not supported.");
            }
        }
    }

    private static IReadOnlyList<ProcedureScope> GetProcedureScopes(string source)
    {
        var declarations = new DeclarationParser(source).ParseCompilationUnit().Declarations;
        var procedures = declarations.SelectMany(ProcedureDeclarations).ToArray();
        return procedures.Select(procedure => new ProcedureScope(
            LineNumberAt(source, procedure.Span.Start),
            LineNumberAt(source, Math.Max(procedure.Span.Start, procedure.Span.End - 1)),
            ProcedureParameters(procedure).Select(parameter => parameter.Identifier.Text).ToArray())).ToArray();
    }

    private static IEnumerable<SyntaxNode> ProcedureDeclarations(SyntaxNode declaration)
    {
        if (declaration is ClassDeclarationSyntax @class)
        {
            return @class.Members.SelectMany(ProcedureDeclarations);
        }

        return declaration is SubDeclarationSyntax or FunctionDeclarationSyntax or PropertyDeclarationSyntax
            or ConstructorDeclarationSyntax or DestructorDeclarationSyntax ? [declaration] : [];
    }

    private static IReadOnlyList<ParameterSyntax> ProcedureParameters(SyntaxNode declaration) => declaration switch
    {
        SubDeclarationSyntax sub => sub.Parameters,
        FunctionDeclarationSyntax function => function.Parameters,
        PropertyDeclarationSyntax property => property.Parameters,
        ConstructorDeclarationSyntax constructor => constructor.Parameters,
        _ => []
    };

    private static int LineNumberAt(string source, int position) =>
        source.AsSpan(0, Math.Clamp(position, 0, source.Length)).Count('\n') + 1;

    private static ArchiveMode DetermineMode(string rawArguments, string sourceName, int lineNumber, string original)
    {
        var args = SplitArguments(rawArguments);
        if (args.Count <= 1) return ArchiveMode.ZipOnly;
        if (args.Count != 2) return ArchiveMode.Unknown;

        var extended = args[1].Trim();
        if (extended.Equals("True", StringComparison.OrdinalIgnoreCase)) return ArchiveMode.Extended;
        if (extended.Equals("False", StringComparison.OrdinalIgnoreCase)) return ArchiveMode.ZipOnly;

        throw Diagnostic(sourceName, lineNumber, original,
            "Archive extendedSupport must be the literal True or False so dependencies can be resolved at compile time.");
    }

    private static void ValidateZipOnlyUse(string variableName, string line, int lineStart,
        IReadOnlyList<TextSpan> stringSpans, string sourceName, int lineNumber, string original)
    {
        var prefix = Regex.Escape(variableName);

        if (CodeIsMatch(line, $@"\b{prefix}\s*\.\s*Password\s*=", lineStart, stringSpans))
            throw RequiresExtended(sourceName, lineNumber, original, variableName,
                "Archive.Password for ZIP encryption/decryption");

        if (CodeIsMatch(line, $@"\b{prefix}\s*\.\s*IsEncrypted\b", lineStart, stringSpans))
            throw RequiresExtended(sourceName, lineNumber, original, variableName,
                "Archive.IsEncrypted for ZIP encryption detection");

        var create = MatchCreate(prefix, line, lineStart, stringSpans);
        if (!create.Success) return;

        var format = NormalizeFormat(create.Groups["format"].Value);
        if (ReadOnlyCreateFormats.Contains(format))
            throw UnsupportedCreate(sourceName, lineNumber, original, format);
        if (!format.Equals("ZIP", StringComparison.OrdinalIgnoreCase) && ExtendedFormats.Contains(format))
            throw RequiresExtended(sourceName, lineNumber, original, variableName,
                $"Archive.Create(\"{format}\")");
    }

    private static void ValidateExtendedUse(string variableName, string line, int lineStart,
        IReadOnlyList<TextSpan> stringSpans, string sourceName, int lineNumber, string original)
    {
        var prefix = Regex.Escape(variableName);
        var create = MatchCreate(prefix, line, lineStart, stringSpans);
        if (!create.Success) return;

        var format = NormalizeFormat(create.Groups["format"].Value);
        if (ReadOnlyCreateFormats.Contains(format))
            throw UnsupportedCreate(sourceName, lineNumber, original, format);

        if (!format.Equals("ZIP", StringComparison.OrdinalIgnoreCase)
            && ExtendedFormats.Contains(format)
            && !ExtendedWritableFormats.Contains(format))
            throw UnsupportedCreate(sourceName, lineNumber, original, format);
    }

    private static Match MatchCreate(string prefix, string line, int lineStart, IReadOnlyList<TextSpan> stringSpans)
    {
        var createPattern = $"\\b{prefix}\\s*\\.\\s*Create\\s*(?:\\(\\s*)?\"(?<format>[^\"]+)\"";
        return CodeMatch(line, createPattern, lineStart, stringSpans);
    }

    private static string NormalizeFormat(string value) => value.Trim().TrimStart('.').ToUpperInvariant();

    private static string JoinContinuedLines(IReadOnlyList<string> lines, int start)
    {
        var result = new StringBuilder(lines[start]);
        while (start + 1 < lines.Count)
        {
            var code = StripComment(result.ToString());
            if (Regex.IsMatch(code, @"^\s*Rem\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)) break;
            var trimmed = code.TrimEnd();
            if (trimmed.Length == 0 || trimmed[^1] != '_') break;
            result.Clear().Append(trimmed.AsSpan(0, trimmed.Length - 1)).Append(' ').Append(lines[++start].TrimStart());
        }
        return result.ToString();
    }

    private static IEnumerable<string> SplitColonStatements(string line)
    {
        var start = 0;
        var inString = false;
        for (var index = 0; index < line.Length; index++)
        {
            if (line[index] == '"')
            {
                if (index > 0 && line[index - 1] == '\\') continue;
                if (inString && index + 1 < line.Length && line[index + 1] == '"') { index++; continue; }
                inString = !inString;
            }
            else if (line[index] == ':' && !inString)
            {
                var statement = line[start..index].Trim();
                if (Regex.IsMatch(statement, @"^Rem\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)) yield break;
                yield return statement;
                start = index + 1;
            }
        }
        var finalStatement = line[start..].Trim();
        if (!Regex.IsMatch(finalStatement, @"^Rem\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
            yield return finalStatement;
    }

    private static bool IsZipMutation(string prefix, string line, int lineStart, IReadOnlyList<TextSpan> stringSpans)
    {
        if (CodeIsMatch(line,
            $@"\b{prefix}\s*\.\s*(?:AddFile|AddFolder|AddText|AddBytes|Remove|Rename|Save)\b", lineStart, stringSpans))
            return true;

        var createPattern = $"\\b{prefix}\\s*\\.\\s*Create\\s*(?:\\(\\s*)?(?:\"ZIP\")?";
        return CodeIsMatch(line, createPattern, lineStart, stringSpans);
    }

    private static bool CodeIsMatch(string source, string pattern, int sourceOffset, IReadOnlyList<TextSpan> stringSpans) =>
        CodeMatch(source, pattern, sourceOffset, stringSpans).Success;

    private static Match CodeMatch(string source, string pattern, int sourceOffset, IReadOnlyList<TextSpan> stringSpans)
    {
        foreach (Match match in Regex.Matches(source, pattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
            if (!stringSpans.Any(span => sourceOffset + match.Index >= span.Start && sourceOffset + match.Index < span.End))
                return match;
        return Match.Empty;
    }

    private static CompilerException RequiresExtended(string sourceName, int lineNumber, string original, string variableName, string feature) =>
        Diagnostic(sourceName, lineNumber, original,
            $"{feature} requires extended archive support. Change '{variableName}' to New Archive(..., True).");

    private static CompilerException UnsupportedCreate(string sourceName, int lineNumber, string original, string format) =>
        Diagnostic(sourceName, lineNumber, original,
            $"Archive.Create(\"{format}\") is not supported for writing. This format can only be opened/read when supported.");

    private static CompilerException Diagnostic(string sourceName, int lineNumber, string original, string description)
    {
        var masked = CompilerDiagnosticRedaction.MaskStringLiterals(original).TrimEnd();
        var diagnostic = new CompileDiagnostic
        {
            File = Path.GetFileName(sourceName),
            Line = lineNumber,
            Position = 1,
            EndLine = lineNumber,
            EndColumn = Math.Max(2, original.Length + 1),
            Description = description,
            Severity = "error",
            Category = "semantic",
            SourceCode = masked,
            MarkedCode = masked + Environment.NewLine + "^"
        };
        return new CompilerException(
            $"{sourceName}({lineNumber},1): {description}{Environment.NewLine}  {masked}",
            diagnosticCode: null, category: "semantic", generatedDiagnostics: [diagnostic]);
    }

    private static List<string> SplitArguments(string value)
    {
        var result = new List<string>();
        if (string.IsNullOrWhiteSpace(value)) return result;
        var start = 0;
        var depth = 0;
        var inString = false;
        for (var i = 0; i < value.Length; i++)
        {
            var c = value[i];
            if (c == '"')
            {
                if (inString && i + 1 < value.Length && value[i + 1] == '"') { i++; continue; }
                inString = !inString;
                continue;
            }
            if (inString) continue;
            if (c == '(') depth++;
            else if (c == ')') depth--;
            else if (c == ',' && depth == 0)
            {
                result.Add(value[start..i].Trim());
                start = i + 1;
            }
        }
        result.Add(value[start..].Trim());
        return result;
    }

    private static string StripComment(string line)
    {
        var inString = false;
        for (var i = 0; i < line.Length; i++)
        {
            if (line[i] == '"')
            {
                if (inString && i + 1 < line.Length && line[i + 1] == '"') { i++; continue; }
                inString = !inString;
            }
            else if (!inString && line[i] == '\'') return line[..i];
            else if (!inString && line.AsSpan(i).StartsWith("Rem", StringComparison.OrdinalIgnoreCase)
                && (i + 3 == line.Length || char.IsWhiteSpace(line[i + 3])))
            {
                var before = i - 1;
                while (before >= 0 && line[before] is ' ' or '\t') before--;
                if (before < 0 || line[before] == ':') return line[..i];
            }
        }
        return line;
    }
}
