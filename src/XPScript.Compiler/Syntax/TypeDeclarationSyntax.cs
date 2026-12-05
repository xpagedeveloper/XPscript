namespace XPScript.Compiler.Syntax;

public sealed class TypeDeclarationSyntax(
    SyntaxToken? visibility,
    SyntaxToken typeKeyword,
    SyntaxToken identifier,
    IReadOnlyList<TypeFieldDeclarationSyntax> fields,
    SyntaxToken endKeyword,
    SyntaxToken endTypeKeyword) : DeclarationSyntax
{
    public SyntaxToken? Visibility { get; } = visibility;
    public SyntaxToken TypeKeyword { get; } = typeKeyword;
    public SyntaxToken Identifier { get; } = identifier;
    public IReadOnlyList<TypeFieldDeclarationSyntax> Fields { get; } = fields;
    public SyntaxToken EndKeyword { get; } = endKeyword;
    public SyntaxToken EndTypeKeyword { get; } = endTypeKeyword;
    public override SyntaxKind Kind => SyntaxKind.TypeDeclaration;
    public override TextSpan Span => TextSpan.FromBounds(Visibility?.Span.Start ?? TypeKeyword.Span.Start, EndTypeKeyword.Span.End);
}

public sealed class TypeFieldDeclarationSyntax(
    SyntaxToken? visibility,
    SyntaxToken identifier,
    SyntaxToken? arrayOpenParen,
    IReadOnlyList<IReadOnlyList<SyntaxToken>> bounds,
    SyntaxToken asKeyword,
    SyntaxToken typeIdentifier) : DeclarationSyntax
{
    public SyntaxToken? Visibility { get; } = visibility;
    public SyntaxToken Identifier { get; } = identifier;
    public SyntaxToken? ArrayOpenParen { get; } = arrayOpenParen;
    public bool IsArray => ArrayOpenParen is not null;
    public IReadOnlyList<IReadOnlyList<SyntaxToken>> Bounds { get; } = bounds;
    public int ArrayRank => Bounds.Count;
    public SyntaxToken AsKeyword { get; } = asKeyword;
    public SyntaxToken TypeIdentifier { get; } = typeIdentifier;
    public override SyntaxKind Kind => SyntaxKind.FieldDeclaration;
    public override TextSpan Span => TextSpan.FromBounds(Visibility?.Span.Start ?? Identifier.Span.Start, TypeIdentifier.Span.End);
}
