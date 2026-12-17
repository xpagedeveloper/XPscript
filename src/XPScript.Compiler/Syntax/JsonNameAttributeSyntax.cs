namespace XPScript.Compiler.Syntax;

public sealed class JsonNameAttributeSyntax(
    SyntaxToken openBracket,
    SyntaxToken identifier,
    SyntaxToken openParen,
    SyntaxToken name,
    SyntaxToken closeParen,
    SyntaxToken closeBracket) : SyntaxNode
{
    public SyntaxToken OpenBracket { get; } = openBracket;
    public SyntaxToken Identifier { get; } = identifier;
    public SyntaxToken OpenParen { get; } = openParen;
    public SyntaxToken Name { get; } = name;
    public SyntaxToken CloseParen { get; } = closeParen;
    public SyntaxToken CloseBracket { get; } = closeBracket;
    public override SyntaxKind Kind => SyntaxKind.JsonNameAttribute;
    public override TextSpan Span => TextSpan.FromBounds(OpenBracket.Span.Start, CloseBracket.Span.End);
}
