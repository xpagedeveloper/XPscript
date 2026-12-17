namespace XPScript.Compiler.Syntax;

public sealed class DefTypeDeclarationSyntax(string keyword, IReadOnlyList<string> ranges, TextSpan span) : DeclarationSyntax
{
    public string Keyword { get; } = keyword;
    public IReadOnlyList<string> Ranges { get; } = ranges;
    public override SyntaxKind Kind => SyntaxKind.DefTypeDeclaration;
    public override TextSpan Span { get; } = span;
}
