namespace XPScript.Compiler.Syntax;

public sealed class FileNumberExpressionSyntax(SyntaxToken hashToken, ExpressionSyntax expression) : ExpressionSyntax
{
    public SyntaxToken HashToken { get; } = hashToken;
    public ExpressionSyntax Expression { get; } = expression;
    public override SyntaxKind Kind => SyntaxKind.FileNumberExpression;
    public override TextSpan Span => TextSpan.FromBounds(HashToken.Span.Start, Expression.Span.End);
}
