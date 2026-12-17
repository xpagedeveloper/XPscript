namespace XPScript.Compiler.Syntax;

public sealed class OptionCompareDeclarationSyntax(bool isNoCase, TextSpan span) : DeclarationSyntax
{
    public bool IsNoCase { get; } = isNoCase;
    public override SyntaxKind Kind => SyntaxKind.OptionCompareDeclaration;
    public override TextSpan Span { get; } = span;

    internal static bool TryParseLine(string line, int baseOffset, out OptionCompareDeclarationSyntax? declaration)
    {
        var lexer = new Lexer(line + "\n", baseOffset);
        var tokens = lexer.Lex().Where(token => token.Kind is not SyntaxKind.NewLineToken and not SyntaxKind.EndOfFileToken).ToArray();
        declaration = null;
        if (tokens.Length != 3 || tokens[0].Kind != SyntaxKind.IdentifierToken ||
            !tokens[0].Text.Equals("Option", StringComparison.OrdinalIgnoreCase) ||
            tokens[1].Kind != SyntaxKind.IdentifierToken || !tokens[1].Text.Equals("Compare", StringComparison.OrdinalIgnoreCase) ||
            tokens[2].Kind != SyntaxKind.IdentifierToken || !tokens[2].Text.Equals("NoCase", StringComparison.OrdinalIgnoreCase))
            return false;
        declaration = new OptionCompareDeclarationSyntax(true, TextSpan.FromBounds(tokens[0].Span.Start, tokens[2].Span.End));
        return true;
    }
}
