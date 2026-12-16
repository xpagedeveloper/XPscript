using XPScript.Compiler.Syntax;

namespace XPScript.Compiler;

internal sealed class NothingComparisonValidator
{
    public void Validate(IncludeSourcePreprocessor.SourcePackage package, string sourceName)
    {
        ArgumentNullException.ThrowIfNull(package);
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceName);

        foreach (var file in package.Files)
        {
            if (file.Syntax is null) continue;
            Validate(file.Syntax, file.Source, file.Path);
        }
    }

    public void Validate(string source, string sourceName)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceName);

        var unit = new DeclarationParser(source).ParseCompilationUnit();
        Validate(unit, source, sourceName);
    }

    private static void Validate(CompilationUnitSyntax unit, string source, string sourceName)
    {
        var comparison = SyntaxNodeTraversal.Descendants(unit)
            .OfType<BinaryExpressionSyntax>()
            .Where(expression => expression.OperatorToken.Kind is SyntaxKind.EqualsToken or SyntaxKind.LessGreaterToken)
            .Where(expression => IsNothingLiteral(expression.Left) || IsNothingLiteral(expression.Right))
            .OrderBy(expression => expression.Span.Start)
            .FirstOrDefault();
        if (comparison is null)
            return;

        var nothingOnLeft = IsNothingLiteral(comparison.Left);
        var start = nothingOnLeft ? comparison.Left.Span.Start : comparison.OperatorToken.Span.Start;
        var end = nothingOnLeft ? comparison.OperatorToken.Span.End : comparison.Right.Span.End;
        ThrowDiagnostic(source, sourceName, comparison.OperatorToken.Text, start, end);
    }

    private static void ThrowDiagnostic(string source, string sourceName, string op, int start, int end)
    {
        var (line, column) = GetLineAndColumn(source, start);
        var (endLine, endColumn) = GetLineAndColumn(source, end);
        var lines = source.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n').Split('\n');
        var sourceLine = lines[Math.Clamp(line - 1, 0, lines.Length - 1)];
        var safeSource = CompilerDiagnosticRedaction.MaskStringLiterals(sourceLine).TrimEnd();
        var message = $"Nothing cannot be compared with '{op}'. Use 'Is Nothing' or 'Is Not Nothing' for object references.";
        var diagnostic = new CompileDiagnostic
        {
            File = sourceName,
            Line = line,
            Position = column,
            EndLine = endLine,
            EndColumn = endColumn,
            Description = message,
            DiagnosticCode = CompilerDiagnosticCodes.InvalidNothingComparison,
            Category = "syntax",
            Properties =
            [
                new() { Name = "foundOperator", Value = op },
                new() { Name = "expectedConstruct", Value = "Is Nothing or Is Not Nothing" }
            ],
            SourceCode = safeSource,
            MarkedCode = safeSource + Environment.NewLine + new string(' ', Math.Max(0, column - 1)) + "^"
        };
        throw new CompilerException(message, CompilerDiagnosticCodes.InvalidNothingComparison, "syntax", [diagnostic]);
    }

    private static bool IsNothingLiteral(ExpressionSyntax expression) => expression switch
    {
        LiteralExpressionSyntax { LiteralToken.Kind: SyntaxKind.NothingKeyword } => true,
        ParenthesizedExpressionSyntax parenthesized => IsNothingLiteral(parenthesized.Expression),
        _ => false
    };

    private static (int Line, int Column) GetLineAndColumn(string source, int offset)
    {
        offset = Math.Clamp(offset, 0, source.Length);
        var line = 1;
        var lineStart = 0;
        for (var index = 0; index < offset; index++)
        {
            if (source[index] == '\n')
            {
                line++;
                lineStart = index + 1;
            }
        }
        return (line, offset - lineStart + 1);
    }
}
