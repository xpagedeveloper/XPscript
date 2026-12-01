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
        var lines = normalizedSource.Split('\n');
        var compilation = new DeclarationParser(normalizedSource).ParseCompilationUnit();
        var procedureScopes = GetProcedureScopes(compilation, normalizedSource);
        var statementsByLine = GetProcedureStatements(compilation, normalizedSource);
        var moduleModes = new Dictionary<string, ArchiveMode>(StringComparer.OrdinalIgnoreCase);
        var modulePasswordConfigured = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var modes = moduleModes;
        var passwordConfigured = modulePasswordConfigured;
        HashSet<string>? procedureLocals = null;

        for (var index = 0; index < lines.Length; index++)
        {
            var original = lines[index];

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

            IEnumerable<StatementSyntax> statements;
            if (procedureLocals is not null)
            {
                statements = statementsByLine.GetValueOrDefault(index + 1) ?? [];
            }
            else
            {
                var logicalLine = JoinContinuedLines(lines, index);
                var line = StripComment(logicalLine).Trim();
                if (line.Length == 0) continue;
                statements = SplitColonStatements(line)
                    .Select(statement => new StatementParser(statement).ParseStatements().FirstOrDefault())
                    .OfType<StatementSyntax>()
                    .SelectMany(FlattenStatements)
                    .ToArray();
            }

            foreach (var parsedStatement in statements)
            {
                if (parsedStatement is DimStatementSyntax dim)
                {
                    var name = dim.IdentifierToken.Text;
                    procedureLocals?.Add(name);
                    if (dim.TypeNameToken?.Text.Equals("Archive", StringComparison.OrdinalIgnoreCase) == true)
                    {
                        modes[name] = dim.Initializer is NewExpressionSyntax dimConstruction &&
                            dimConstruction.TypeName.Text.Equals("Archive", StringComparison.OrdinalIgnoreCase)
                            ? DetermineMode(dimConstruction.Arguments, sourceName, index + 1, original)
                            : ArchiveMode.Unknown;
                        passwordConfigured.Remove(name);
                    }
                    else
                    {
                        modes.Remove(name);
                        passwordConfigured.Remove(name);
                    }
                    continue;
                }

                var assignment = parsedStatement switch
                {
                    AssignmentStatementSyntax plain => (plain.Target, plain.Expression),
                    SetStatementSyntax set => (set.Target, set.Expression),
                    _ => (null, null)
                };
                if (assignment.Item1 is NameExpressionSyntax target &&
                    assignment.Item2 is NewExpressionSyntax assignmentConstruction &&
                    assignmentConstruction.TypeName.Text.Equals("Archive", StringComparison.OrdinalIgnoreCase) &&
                    modes.ContainsKey(target.IdentifierToken.Text))
                {
                    var name = target.IdentifierToken.Text;
                    modes[name] = DetermineMode(assignmentConstruction.Arguments, sourceName, index + 1, original);
                    passwordConfigured.Remove(name);
                }

                foreach (var item in modes)
                {
                    var accesses = MemberAccesses(parsedStatement).Where(access => IsDirectMemberOf(access, item.Key)).ToArray();
                    var passwordSet = accesses.Any(access => IsMember(access, "Password") && IsAssignmentTarget(parsedStatement, access));
                    if (item.Value == ArchiveMode.ZipOnly)
                    {
                        if (passwordSet)
                            throw RequiresExtended(sourceName, index + 1, original, item.Key,
                                "Archive.Password for ZIP encryption/decryption");
                        if (accesses.Any(access => IsMember(access, "IsEncrypted")))
                            throw RequiresExtended(sourceName, index + 1, original, item.Key,
                                "Archive.IsEncrypted for ZIP encryption detection");
                        if (TryCreateFormat(parsedStatement, item.Key, out var zipOnlyFormat))
                        {
                            if (ReadOnlyCreateFormats.Contains(zipOnlyFormat))
                                throw UnsupportedCreate(sourceName, index + 1, original, zipOnlyFormat);
                            if (!zipOnlyFormat.Equals("ZIP", StringComparison.OrdinalIgnoreCase) && ExtendedFormats.Contains(zipOnlyFormat))
                                throw RequiresExtended(sourceName, index + 1, original, item.Key,
                                    $"Archive.Create(\"{zipOnlyFormat}\")");
                        }
                        continue;
                    }

                    if (item.Value != ArchiveMode.Extended) continue;
                    if (TryCreateFormat(parsedStatement, item.Key, out var extendedFormat))
                    {
                        if (ReadOnlyCreateFormats.Contains(extendedFormat) ||
                            (!extendedFormat.Equals("ZIP", StringComparison.OrdinalIgnoreCase) &&
                             ExtendedFormats.Contains(extendedFormat) && !ExtendedWritableFormats.Contains(extendedFormat)))
                            throw UnsupportedCreate(sourceName, index + 1, original, extendedFormat);
                    }

                    if (passwordSet) passwordConfigured.Add(item.Key);
                    if (passwordConfigured.Contains(item.Key) && IsZipMutation(parsedStatement, item.Key))
                        throw Diagnostic(sourceName, index + 1, original,
                            $"Password-protected ZIP writing is not supported. '{item.Key}' can use Password for reading encrypted ZIP archives, but creating or modifying an encrypted ZIP is not supported.");
                }
            }
        }
    }

    private static IReadOnlyList<ProcedureScope> GetProcedureScopes(CompilationUnitSyntax compilation, string source)
    {
        var procedures = compilation.Declarations.SelectMany(ProcedureDeclarations).ToArray();
        return procedures.Select(procedure => new ProcedureScope(
            LineNumberAt(source, procedure.Span.Start),
            LineNumberAt(source, Math.Max(procedure.Span.Start, procedure.Span.End - 1)),
            ProcedureParameters(procedure).Select(parameter => parameter.Identifier.Text).ToArray())).ToArray();
    }

    private static IReadOnlyDictionary<int, IReadOnlyList<StatementSyntax>> GetProcedureStatements(
        CompilationUnitSyntax compilation, string source) => compilation.Declarations
        .SelectMany(ProcedureStatements)
        .SelectMany(FlattenStatements)
        .GroupBy(statement => LineNumberAt(source, statement.Span.Start))
        .ToDictionary(group => group.Key,
            group => (IReadOnlyList<StatementSyntax>)group.OrderBy(statement => statement.Span.Start).ToArray());

    private static IEnumerable<StatementSyntax> ProcedureStatements(SyntaxNode declaration)
    {
        if (declaration is ClassDeclarationSyntax @class)
            return @class.Members.SelectMany(ProcedureStatements);

        return declaration switch
        {
            SubDeclarationSyntax sub => sub.Statements.SelectMany(FlattenStatements),
            FunctionDeclarationSyntax function => function.Statements.SelectMany(FlattenStatements),
            PropertyDeclarationSyntax property => property.Statements.SelectMany(FlattenStatements),
            ConstructorDeclarationSyntax constructor => constructor.Statements.SelectMany(FlattenStatements),
            DestructorDeclarationSyntax destructor => destructor.Statements.SelectMany(FlattenStatements),
            _ => []
        };
    }

    private static IEnumerable<StatementSyntax> FlattenStatements(StatementSyntax statement)
    {
        yield return statement;
        var children = statement switch
        {
            IfStatementSyntax conditional => conditional.ThenStatements
                .Concat(conditional.ElseIfClauses.SelectMany(clause =>
                    new StatementSyntax[] { new ExpressionStatementSyntax(clause.Condition) }.Concat(clause.Statements)))
                .Concat(conditional.ElseStatements),
            ForStatementSyntax loop => loop.Statements,
            ForAllStatementSyntax loop => loop.Statements,
            DoStatementSyntax loop => loop.Statements,
            WhileStatementSyntax loop => loop.Statements,
            WithStatementSyntax with => with.Statements,
            SelectStatementSyntax select => select.Cases.SelectMany(clause => clause.Statements),
            _ => []
        };
        foreach (var child in children)
            foreach (var nested in FlattenStatements(child))
                yield return nested;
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

    private static ArchiveMode DetermineMode(IReadOnlyList<ExpressionSyntax> arguments, string sourceName, int lineNumber, string original)
    {
        if (arguments.Count <= 1) return ArchiveMode.ZipOnly;
        if (arguments.Count != 2) return ArchiveMode.Unknown;

        if (arguments[1] is LiteralExpressionSyntax { LiteralToken.Kind: SyntaxKind.TrueKeyword }) return ArchiveMode.Extended;
        if (arguments[1] is LiteralExpressionSyntax { LiteralToken.Kind: SyntaxKind.FalseKeyword }) return ArchiveMode.ZipOnly;

        throw Diagnostic(sourceName, lineNumber, original,
            "Archive extendedSupport must be the literal True or False so dependencies can be resolved at compile time.");
    }

    private static bool IsAssignmentTarget(StatementSyntax statement, MemberAccessExpressionSyntax member) => statement switch
    {
        AssignmentStatementSyntax assignment => ReferenceEquals(assignment.Target, member),
        SetStatementSyntax set => ReferenceEquals(set.Target, member),
        _ => false
    };

    private static bool IsDirectMemberOf(MemberAccessExpressionSyntax member, string variableName) =>
        member.Expression is NameExpressionSyntax name &&
        name.IdentifierToken.Text.Equals(variableName, StringComparison.OrdinalIgnoreCase);

    private static bool IsMember(MemberAccessExpressionSyntax member, string name) =>
        member.NameToken.Text.Equals(name, StringComparison.OrdinalIgnoreCase);

    private static IEnumerable<MemberAccessExpressionSyntax> MemberAccesses(StatementSyntax statement) =>
        StatementExpressions(statement).SelectMany(DescendantExpressions).OfType<MemberAccessExpressionSyntax>();

    private static bool TryCreateFormat(StatementSyntax statement, string variableName, out string format)
    {
        foreach (var call in StatementExpressions(statement).SelectMany(DescendantExpressions).OfType<CallExpressionSyntax>())
        {
            if (call.Target is not MemberAccessExpressionSyntax member || !IsDirectMemberOf(member, variableName) ||
                !IsMember(member, "Create") || call.Arguments.Count == 0 ||
                call.Arguments[0] is not LiteralExpressionSyntax { LiteralToken.Kind: SyntaxKind.StringToken, LiteralToken.Value: string value })
                continue;
            format = NormalizeFormat(value);
            return true;
        }

        format = string.Empty;
        return false;
    }

    private static bool IsZipMutation(StatementSyntax statement, string variableName)
    {
        foreach (var call in StatementExpressions(statement).SelectMany(DescendantExpressions).OfType<CallExpressionSyntax>())
        {
            if (call.Target is not MemberAccessExpressionSyntax member || !IsDirectMemberOf(member, variableName)) continue;
            if (member.NameToken.Text.Equals("AddFile", StringComparison.OrdinalIgnoreCase) ||
                member.NameToken.Text.Equals("AddFolder", StringComparison.OrdinalIgnoreCase) ||
                member.NameToken.Text.Equals("AddText", StringComparison.OrdinalIgnoreCase) ||
                member.NameToken.Text.Equals("AddBytes", StringComparison.OrdinalIgnoreCase) ||
                member.NameToken.Text.Equals("Remove", StringComparison.OrdinalIgnoreCase) ||
                member.NameToken.Text.Equals("Rename", StringComparison.OrdinalIgnoreCase) ||
                member.NameToken.Text.Equals("Save", StringComparison.OrdinalIgnoreCase)) return true;
            if (member.NameToken.Text.Equals("Create", StringComparison.OrdinalIgnoreCase) &&
                (call.Arguments.Count == 0 || call.Arguments[0] is LiteralExpressionSyntax
                    { LiteralToken.Kind: SyntaxKind.StringToken, LiteralToken.Value: string format } &&
                 format.Equals("ZIP", StringComparison.OrdinalIgnoreCase))) return true;
        }
        return false;
    }

    private static IEnumerable<ExpressionSyntax> StatementExpressions(StatementSyntax statement)
    {
        switch (statement)
        {
            case AssignmentStatementSyntax assignment:
                yield return assignment.Target;
                yield return assignment.Expression;
                break;
            case SetStatementSyntax set:
                yield return set.Target;
                yield return set.Expression;
                break;
            case CallStatementSyntax call:
                yield return call.Expression;
                break;
            case ExpressionStatementSyntax expression:
                yield return expression.Expression;
                break;
            case RuntimeFileStatementSyntax runtime:
                foreach (var argument in runtime.Arguments) yield return argument;
                break;
            case FileOutputStatementSyntax fileOutput:
                foreach (var value in fileOutput.Values) yield return value;
                break;
            case IfStatementSyntax conditional:
                yield return conditional.Condition;
                break;
        }
    }

    private static IEnumerable<ExpressionSyntax> DescendantExpressions(ExpressionSyntax expression)
    {
        yield return expression;
        switch (expression)
        {
            case MemberAccessExpressionSyntax member:
                foreach (var child in DescendantExpressions(member.Expression)) yield return child;
                break;
            case CallExpressionSyntax call:
                foreach (var child in DescendantExpressions(call.Target)) yield return child;
                foreach (var argument in call.Arguments)
                    foreach (var child in DescendantExpressions(argument)) yield return child;
                break;
            case BinaryExpressionSyntax binary:
                foreach (var child in DescendantExpressions(binary.Left)) yield return child;
                foreach (var child in DescendantExpressions(binary.Right)) yield return child;
                break;
            case UnaryExpressionSyntax unary:
                foreach (var child in DescendantExpressions(unary.Operand)) yield return child;
                break;
            case ParenthesizedExpressionSyntax parenthesized:
                foreach (var child in DescendantExpressions(parenthesized.Expression)) yield return child;
                break;
            case IndexExpressionSyntax index:
                foreach (var child in DescendantExpressions(index.Expression)) yield return child;
                foreach (var child in DescendantExpressions(index.Index)) yield return child;
                break;
            case ArrayExpressionSyntax array:
                foreach (var item in array.Elements)
                    foreach (var child in DescendantExpressions(item)) yield return child;
                break;
        }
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
