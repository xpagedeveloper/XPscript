namespace XPScript.Compiler.Syntax;

public sealed record ReDimBoundSyntax(ExpressionSyntax? Lower, ExpressionSyntax Upper);

public sealed class ReDimStatementSyntax(
    SyntaxToken keyword,
    SyntaxToken? preserveKeyword,
    ExpressionSyntax target,
    IReadOnlyList<ReDimBoundSyntax> bounds,
    TextSpan span) : StatementSyntax
{
    public SyntaxToken Keyword { get; } = keyword;
    public SyntaxToken? PreserveKeyword { get; } = preserveKeyword;
    public ExpressionSyntax Target { get; } = target;
    public SyntaxToken? Identifier => Target is NameExpressionSyntax name ? name.IdentifierToken : null;
    public IReadOnlyList<ReDimBoundSyntax> Bounds { get; } = bounds;
    public override SyntaxKind Kind => SyntaxKind.ReDimStatement;
    public override TextSpan Span => span;
}
