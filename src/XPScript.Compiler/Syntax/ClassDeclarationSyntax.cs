namespace XPScript.Compiler.Syntax;

public sealed class ClassDeclarationSyntax(SyntaxToken? visibility, SyntaxToken classKeyword, SyntaxToken identifier, SyntaxToken? extendKeyword, TypeSyntax? baseType, IReadOnlyList<SyntaxNode> members, SyntaxToken endKeyword, SyntaxToken endClassKeyword, IReadOnlyList<AttributeDeclarationSyntax>? attributes = null) : DeclarationSyntax
{
    public IReadOnlyList<AttributeDeclarationSyntax> Attributes { get; } = attributes ?? [];
    public SyntaxToken? Visibility { get; } = visibility;
    public SyntaxToken ClassKeyword { get; } = classKeyword;
    public SyntaxToken Identifier { get; } = identifier;
    public SyntaxToken? ExtendKeyword { get; } = extendKeyword;
    public TypeSyntax? BaseType { get; } = baseType;
    public IReadOnlyList<SyntaxNode> Members { get; } = members;
    public SyntaxToken EndKeyword { get; } = endKeyword;
    public SyntaxToken EndClassKeyword { get; } = endClassKeyword;
    public override SyntaxKind Kind => SyntaxKind.ClassDeclaration;
    public override TextSpan Span => TextSpan.FromBounds(Attributes.Count > 0 ? Attributes[0].Span.Start : Visibility?.Span.Start ?? ClassKeyword.Span.Start, EndClassKeyword.Span.End);
}
