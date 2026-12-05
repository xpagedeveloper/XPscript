namespace XPScript.Compiler.Syntax;

public sealed class CompilationUnitSyntax(
    IReadOnlyList<SyntaxNode> declarations,
    IReadOnlyList<StatementSyntax>? topLevelStatements = null) : SyntaxNode
{
    public IReadOnlyList<SyntaxNode> Declarations { get; } = declarations;
    internal IReadOnlyList<StatementSyntax> TopLevelStatements { get; } = topLevelStatements ?? [];
    public override SyntaxKind Kind => SyntaxKind.CompilationUnit;
    public override TextSpan Span
    {
        get
        {
            var spans = Declarations.Select(declaration => declaration.Span)
                .Concat(TopLevelStatements.Select(statement => statement.Span))
                .ToArray();
            return spans.Length == 0
                ? new TextSpan(0, 0)
                : TextSpan.FromBounds(spans.Min(span => span.Start), spans.Max(span => span.End));
        }
    }
}
