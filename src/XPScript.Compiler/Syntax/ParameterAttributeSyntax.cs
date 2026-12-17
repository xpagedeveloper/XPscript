namespace XPScript.Compiler.Syntax;

public sealed class ParameterAttributeSyntax(SyntaxToken openBracket, SyntaxToken name, SyntaxToken? colon,
    SyntaxToken? value, SyntaxToken closeBracket, string? rawValue = null) : SyntaxNode
{
    public SyntaxToken OpenBracket { get; } = openBracket;
    public SyntaxToken Name { get; } = name;
    public SyntaxToken? Colon { get; } = colon;
    public SyntaxToken? Value { get; } = value;
    public string? RawValue { get; } = rawValue ?? value?.Value as string;
    public SyntaxToken CloseBracket { get; } = closeBracket;
    public override SyntaxKind Kind => SyntaxKind.ParameterAttribute;
    public override TextSpan Span => TextSpan.FromBounds(OpenBracket.Span.Start, CloseBracket.Span.End);
}
