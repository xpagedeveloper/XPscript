namespace XPScript.Compiler.Syntax;

public sealed class AttributeDeclarationSyntax(IReadOnlyList<SyntaxToken> tokens, TextSpan span, string? sourceText = null) : DeclarationSyntax
{
    public IReadOnlyList<SyntaxToken> Tokens { get; } = tokens;
    public SyntaxToken? Name => Tokens.Count > 1 ? Tokens[1] : null;
    public string Text => string.Concat(Tokens.Select(token => token.Text));
    public string NameText => Name?.Text ?? string.Empty;
    public string ValueText
    {
        get
        {
            var name = Name;
            if (sourceText is null || name is null) return string.Concat(Tokens.Skip(2).SkipLast(1).Select(token => token.Text));
            var valueStart = name.Span.End - Tokens[0].Span.Start;
            var valueEnd = sourceText.LastIndexOf(']');
            if (valueEnd < valueStart) return string.Empty;
            var value = sourceText[valueStart..valueEnd].Trim();
            if (value.StartsWith(':')) value = value[1..].TrimStart();
            if (value.StartsWith('(') && value.EndsWith(')')) value = value[1..^1];
            return value;
        }
    }
    public string SourceText { get; } = sourceText ?? string.Concat(tokens.Select(token => token.Text));
    public override SyntaxKind Kind => SyntaxKind.AttributeDeclaration;
    public override TextSpan Span { get; } = span;
}
