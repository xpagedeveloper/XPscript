namespace XPScript.Compiler.Syntax;

internal sealed class NativeDeclareParser
{
    private readonly IReadOnlyList<SyntaxToken> _tokens;
    private readonly List<SyntaxDiagnostic> _diagnostics = [];
    private int _position;

    private NativeDeclareParser(string source, int baseOffset)
    {
        var lexer = new Lexer(source, baseOffset);
        _tokens = lexer.Lex().Where(token => token.Kind != SyntaxKind.NewLineToken).ToArray();
        _diagnostics.AddRange(lexer.Diagnostics.Select(diagnostic => new SyntaxDiagnostic(diagnostic.Code, diagnostic.Message, diagnostic.Span)));
    }

    public IReadOnlyList<SyntaxDiagnostic> Diagnostics => _diagnostics;

    public static (NativeDeclareDeclarationSyntax Declaration, IReadOnlyList<SyntaxDiagnostic> Diagnostics) Parse(string source, int baseOffset)
    {
        var parser = new NativeDeclareParser(source, baseOffset);
        return (parser.ParseDeclaration(), parser.Diagnostics);
    }

    private NativeDeclareDeclarationSyntax ParseDeclaration()
    {
        SyntaxToken? visibility = null;
        if (Peek().Kind is SyntaxKind.PublicKeyword or SyntaxKind.PrivateKeyword)
            visibility = Take();

        var declare = TakeWord("Declare");
        var procedureKind = Peek().Kind is SyntaxKind.FunctionKeyword or SyntaxKind.SubKeyword
            ? Take()
            : Missing("Expected Function or Sub in native declaration.");
        var identifier = TakeIdentifier("Expected native declaration name.");
        var libraryKeyword = TakeWord("Lib");
        var library = TakeString("Expected library name after Lib.");
        SyntaxToken? aliasKeyword = null;
        SyntaxToken? alias = null;
        if (IsWord(Peek(), "Alias"))
        {
            aliasKeyword = Take();
            alias = TakeString("Expected entry point name after Alias.");
        }

        var options = new List<NativeDeclareOptionSyntax>();
        var isUnicode = false;
        while (Peek().Kind is not SyntaxKind.OpenParenToken and not SyntaxKind.EndOfFileToken)
        {
            if (IsWord(Peek(), "Unicode"))
            {
                isUnicode = true;
                Take();
                continue;
            }

            if (IsWord(Peek(), "Alias"))
            {
                aliasKeyword = Take();
                alias = TakeString("Expected entry point name after Alias.");
                continue;
            }

            var platformOption = TakeIdentifier("Expected a platform-specific Lib or Alias option, Unicode, or parameter list.");
            if (platformOption.Text.Length == 0) break;
            var optionKindText = platformOption.Text.EndsWith("Lib", StringComparison.OrdinalIgnoreCase) ? "Lib"
                : platformOption.Text.EndsWith("Alias", StringComparison.OrdinalIgnoreCase) ? "Alias" : string.Empty;
            if (optionKindText.Length == 0)
            {
                _diagnostics.Add(new SyntaxDiagnostic("XPS1012", "Expected a platform-specific Lib or Alias option.", platformOption.Span));
                continue;
            }
            var platformText = platformOption.Text[..^optionKindText.Length];
            if (platformText is not ("Windows" or "Linux" or "MacOS" or
                "WindowsX64" or "WindowsArm64" or "LinuxX64" or "LinuxArm64" or "MacOSX64" or "MacOSArm64"))
            {
                _diagnostics.Add(new SyntaxDiagnostic("XPS1012", "Unsupported platform-specific native option.", platformOption.Span));
                TakeString("Expected a quoted value for platform-specific native option.");
                continue;
            }
            var platform = new SyntaxToken(SyntaxKind.IdentifierToken, platformText, platformText,
                new TextSpan(platformOption.Span.Start, platformText.Length));
            var optionKind = new SyntaxToken(SyntaxKind.IdentifierToken, optionKindText, optionKindText,
                new TextSpan(platformOption.Span.Start + platformText.Length, optionKindText.Length));
            var value = TakeString("Expected a quoted value for platform-specific native option.");
            options.Add(new NativeDeclareOptionSyntax(platform, optionKind, value));
        }

        var openParen = TakeExpected(SyntaxKind.OpenParenToken, "Expected '(' before native parameters.");
        var parameters = new List<NativeDeclareParameterSyntax>();
        var commas = new List<SyntaxToken>();
        while (Peek().Kind is not SyntaxKind.CloseParenToken and not SyntaxKind.EndOfFileToken)
        {
            SyntaxToken? passingMode = null;
            if (Peek().Kind is SyntaxKind.ByValKeyword or SyntaxKind.ByRefKeyword)
                passingMode = Take();
            var parameterName = TakeIdentifier("Expected native parameter name.");
            SyntaxToken? asKeyword = null;
            SyntaxToken? typeIdentifier = null;
            if (Peek().Kind == SyntaxKind.AsKeyword)
            {
                asKeyword = Take();
                typeIdentifier = TakeIdentifier("Expected native parameter type.");
            }
            parameters.Add(new NativeDeclareParameterSyntax(passingMode, parameterName, asKeyword, typeIdentifier));
            if (Peek().Kind != SyntaxKind.CommaToken) break;
            commas.Add(Take());
        }

        var closeParen = TakeExpected(SyntaxKind.CloseParenToken, "Expected ')' after native parameters.");
        SyntaxToken? asReturnKeyword = null;
        SyntaxToken? returnType = null;
        if (Peek().Kind == SyntaxKind.AsKeyword)
        {
            asReturnKeyword = Take();
            returnType = TakeIdentifier("Expected native return type after As.");
        }
        if (Peek().Kind != SyntaxKind.EndOfFileToken)
            _diagnostics.Add(new SyntaxDiagnostic("XPS1012", "Unexpected tokens after native declaration.", Peek().Span));

        var start = visibility?.Span.Start ?? declare.Span.Start;
        var end = returnType?.Span.End ?? closeParen.Span.End;
        return new NativeDeclareDeclarationSyntax(visibility, declare, procedureKind, identifier,
            libraryKeyword, library, aliasKeyword, alias, options, openParen, parameters, commas,
            closeParen, asReturnKeyword, returnType, isUnicode, TextSpan.FromBounds(start, end));
    }

    private SyntaxToken TakeWord(string word)
    {
        if (IsWord(Peek(), word)) return Take();
        return Missing($"Expected '{word}' in native declaration.");
    }

    private SyntaxToken TakeIdentifier(string message)
    {
        if (Peek().Kind == SyntaxKind.IdentifierToken) return Take();
        _diagnostics.Add(new SyntaxDiagnostic("XPS1012", message, Peek().Span));
        return MissingToken();
    }

    private SyntaxToken TakeString(string message)
    {
        if (Peek().Kind == SyntaxKind.StringToken) return Take();
        _diagnostics.Add(new SyntaxDiagnostic("XPS1012", message, Peek().Span));
        return MissingToken();
    }

    private SyntaxToken TakeExpected(SyntaxKind kind, string message)
    {
        if (Peek().Kind == kind) return Take();
        _diagnostics.Add(new SyntaxDiagnostic("XPS1012", message, Peek().Span));
        return MissingToken(kind);
    }

    private SyntaxToken Missing(string message)
    {
        _diagnostics.Add(new SyntaxDiagnostic("XPS1012", message, Peek().Span));
        return MissingToken();
    }

    private SyntaxToken MissingToken(SyntaxKind kind = SyntaxKind.IdentifierToken) =>
        new(kind, string.Empty, null, new TextSpan(Peek().Span.Start, 0));

    private SyntaxToken Take() => _tokens[Math.Min(_position++, _tokens.Count - 1)];
    private SyntaxToken Peek() => _tokens[Math.Min(_position, _tokens.Count - 1)];
    private static bool IsWord(SyntaxToken token, string word) => token.Text.Equals(word, StringComparison.OrdinalIgnoreCase);
}
