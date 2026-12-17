namespace XPScript.Compiler.Syntax;

public sealed class SubDeclarationSyntax(SyntaxToken? visibility, SyntaxToken subKeyword, SyntaxToken identifier, SyntaxToken openParenToken, IReadOnlyList<ParameterSyntax> parameters, IReadOnlyList<SyntaxToken> commaTokens, SyntaxToken closeParenToken, IReadOnlyList<StatementSyntax> statements, SyntaxToken endKeyword, SyntaxToken endSubKeyword, IReadOnlyList<AttributeDeclarationSyntax>? attributes = null) : DeclarationSyntax
{
    public IReadOnlyList<AttributeDeclarationSyntax> Attributes { get; } = attributes ?? [];
    public SyntaxToken? Visibility { get; } = visibility;
    public SyntaxToken SubKeyword { get; } = subKeyword;
    public SyntaxToken Identifier { get; } = identifier;
    public SyntaxToken OpenParenToken { get; } = openParenToken;
    public IReadOnlyList<ParameterSyntax> Parameters { get; } = parameters;
    public IReadOnlyList<SyntaxToken> CommaTokens { get; } = commaTokens;
    public SyntaxToken CloseParenToken { get; } = closeParenToken;
    public IReadOnlyList<StatementSyntax> Statements { get; } = statements;
    public SyntaxToken EndKeyword { get; } = endKeyword;
    public SyntaxToken EndSubKeyword { get; } = endSubKeyword;
    public override SyntaxKind Kind => SyntaxKind.SubDeclaration;
    public override TextSpan Span => TextSpan.FromBounds(Attributes.Count > 0 ? Attributes[0].Span.Start : Visibility?.Span.Start ?? SubKeyword.Span.Start, EndSubKeyword.Span.End);
}
