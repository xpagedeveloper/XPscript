namespace XPScript.Compiler.Syntax;

public sealed class OptionCharsetDeclarationSyntax(string name, TextSpan span) : DeclarationSyntax
{
    public string Name { get; } = name;
    public override SyntaxKind Kind => SyntaxKind.OptionCharsetDeclaration;
    public override TextSpan Span { get; } = span;

    internal static bool TryParseLine(string line, int baseOffset, out OptionCharsetDeclarationSyntax? declaration)
    {
        var lexer = new Lexer(line + "\n", baseOffset);
        var tokens = lexer.Lex().Where(token => token.Kind is not SyntaxKind.NewLineToken and not SyntaxKind.EndOfFileToken).ToArray();
        declaration = null;
        if (tokens.Length != 3 || tokens[0].Kind != SyntaxKind.IdentifierToken ||
            !tokens[0].Text.Equals("Option", StringComparison.OrdinalIgnoreCase) ||
            tokens[1].Kind != SyntaxKind.IdentifierToken || !tokens[1].Text.Equals("Charset", StringComparison.OrdinalIgnoreCase) ||
            tokens[2].Kind != SyntaxKind.StringToken || tokens[2].Value is not string name)
            return false;
        declaration = new OptionCharsetDeclarationSyntax(name, TextSpan.FromBounds(tokens[0].Span.Start, tokens[2].Span.End));
        return true;
    }
}
