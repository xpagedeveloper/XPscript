namespace XPScript.Compiler.Syntax;

public sealed class IncrementStatementSyntax(ExpressionSyntax target, SyntaxToken operatorToken) : StatementSyntax
{
    public ExpressionSyntax Target { get; } = target;
    public SyntaxToken OperatorToken { get; } = operatorToken;
    public bool IsDecrement => OperatorToken.Kind == SyntaxKind.MinusToken;

    public override SyntaxKind Kind => SyntaxKind.IncrementStatement;
    public override TextSpan Span => new(Target.Span.Start, OperatorToken.Span.End - Target.Span.Start);
}
