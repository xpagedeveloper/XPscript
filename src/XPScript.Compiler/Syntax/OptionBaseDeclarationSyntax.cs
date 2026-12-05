namespace XPScript.Compiler.Syntax;

public sealed class OptionBaseDeclarationSyntax(int value, TextSpan span) : DeclarationSyntax
{
    public int Value { get; } = value;
    public override SyntaxKind Kind => SyntaxKind.OptionBaseDeclaration;
    public override TextSpan Span => span;

    public static int ParseFirst(string source, int baseOffset = 0)
    {
        var lexer = new Lexer(source, baseOffset);
        var lineTokens = new List<SyntaxToken>();
        foreach (var token in lexer.Lex())
        {
            if (token.Kind is SyntaxKind.NewLineToken or SyntaxKind.EndOfFileToken)
            {
                if (TryParseTokens(lineTokens, out var declaration))
                    return declaration!.Value;
                lineTokens.Clear();
                continue;
            }
            lineTokens.Add(token);
        }
        return 0;
    }

    internal static bool TryParseLine(string line, int baseOffset, out OptionBaseDeclarationSyntax? declaration)
    {
        var lexer = new Lexer(line + "\n", baseOffset);
        var tokens = lexer.Lex().Where(token => token.Kind is not SyntaxKind.NewLineToken and not SyntaxKind.EndOfFileToken).ToArray();
        return TryParseTokens(tokens, out declaration);
    }

    private static bool TryParseTokens(IReadOnlyList<SyntaxToken> tokens, out OptionBaseDeclarationSyntax? declaration)
    {
        declaration = null;
        if (tokens.Count != 3 || tokens[0].Kind != SyntaxKind.IdentifierToken ||
            !tokens[0].Text.Equals("Option", StringComparison.OrdinalIgnoreCase) ||
            tokens[1].Kind != SyntaxKind.IdentifierToken || !tokens[1].Text.Equals("Base", StringComparison.OrdinalIgnoreCase) ||
            tokens[2].Kind != SyntaxKind.NumberToken || tokens[2].Value is not long value || value is not (0 or 1))
            return false;
        declaration = new OptionBaseDeclarationSyntax((int)value, TextSpan.FromBounds(tokens[0].Span.Start, tokens[2].Span.End));
        return true;
    }
}
