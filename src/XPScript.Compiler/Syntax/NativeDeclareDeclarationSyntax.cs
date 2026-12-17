namespace XPScript.Compiler.Syntax;

public sealed class NativeDeclareOptionSyntax(SyntaxToken platform, SyntaxToken optionKind, SyntaxToken value) : SyntaxNode
{
    public SyntaxToken Platform { get; } = platform;
    public SyntaxToken OptionKind { get; } = optionKind;
    public SyntaxToken Value { get; } = value;
    public override SyntaxKind Kind => SyntaxKind.NativeDeclareOption;
    public override TextSpan Span => TextSpan.FromBounds(Platform.Span.Start, Value.Span.End);
}

public sealed class NativeDeclareParameterSyntax(SyntaxToken? passingMode, SyntaxToken identifier,
    SyntaxToken? asKeyword, SyntaxToken? typeIdentifier) : SyntaxNode
{
    public SyntaxToken? PassingMode { get; } = passingMode;
    public SyntaxToken Identifier { get; } = identifier;
    public SyntaxToken? AsKeyword { get; } = asKeyword;
    public SyntaxToken? TypeIdentifier { get; } = typeIdentifier;
    public override SyntaxKind Kind => SyntaxKind.NativeDeclareParameter;
    public override TextSpan Span => TextSpan.FromBounds((PassingMode ?? Identifier).Span.Start,
        (TypeIdentifier ?? Identifier).Span.End);
}

public sealed class NativeDeclareDeclarationSyntax : DeclarationSyntax
{
    public NativeDeclareDeclarationSyntax(SyntaxToken? visibility, SyntaxToken declareKeyword,
        SyntaxToken procedureKind, SyntaxToken identifier, SyntaxToken libraryKeyword, SyntaxToken library,
        SyntaxToken? aliasKeyword, SyntaxToken? alias, IReadOnlyList<NativeDeclareOptionSyntax> options,
        SyntaxToken openParen, IReadOnlyList<NativeDeclareParameterSyntax> parameters,
        IReadOnlyList<SyntaxToken> commas, SyntaxToken closeParen, SyntaxToken? asKeyword,
        SyntaxToken? returnType, bool isUnicode, TextSpan span)
    {
        Visibility = visibility;
        DeclareKeyword = declareKeyword;
        ProcedureKind = procedureKind;
        Identifier = identifier;
        LibraryKeyword = libraryKeyword;
        Library = library;
        AliasKeyword = aliasKeyword;
        Alias = alias;
        Options = options;
        OpenParen = openParen;
        Parameters = parameters;
        Commas = commas;
        CloseParen = closeParen;
        AsKeyword = asKeyword;
        ReturnType = returnType;
        IsUnicode = isUnicode;
        Span = span;
    }

    public SyntaxToken? Visibility { get; }
    public SyntaxToken DeclareKeyword { get; }
    public SyntaxToken ProcedureKind { get; }
    public SyntaxToken Identifier { get; }
    public SyntaxToken LibraryKeyword { get; }
    public SyntaxToken Library { get; }
    public SyntaxToken? AliasKeyword { get; }
    public SyntaxToken? Alias { get; }
    public IReadOnlyList<NativeDeclareOptionSyntax> Options { get; }
    public SyntaxToken OpenParen { get; }
    public IReadOnlyList<NativeDeclareParameterSyntax> Parameters { get; }
    public IReadOnlyList<SyntaxToken> Commas { get; }
    public SyntaxToken CloseParen { get; }
    public SyntaxToken? AsKeyword { get; }
    public SyntaxToken? ReturnType { get; }
    public bool IsUnicode { get; }
    public string? SelectedLibrary { get; init; }
    public string? SelectedAlias { get; init; }
    public override SyntaxKind Kind => SyntaxKind.NativeDeclareDeclaration;
    public override TextSpan Span { get; }
}

internal static class NativeDeclareTargetSelection
{
    internal static string Library(NativeDeclareDeclarationSyntax declaration, string runtimeIdentifier) =>
        Select(declaration, "Lib", declaration.Library.Value?.ToString() ?? string.Empty, runtimeIdentifier);

    internal static string Alias(NativeDeclareDeclarationSyntax declaration, string runtimeIdentifier) =>
        Select(declaration, "Alias", declaration.Alias?.Value?.ToString() ?? declaration.Identifier.Text, runtimeIdentifier);

    private static string Select(NativeDeclareDeclarationSyntax declaration, string kind, string fallback, string runtimeIdentifier)
    {
        var (os, architecture) = runtimeIdentifier.Trim().ToLowerInvariant() switch
        {
            "win-x64" => ("Windows", "X64"),
            "win-arm64" => ("Windows", "Arm64"),
            "linux-x64" => ("Linux", "X64"),
            "linux-arm64" => ("Linux", "Arm64"),
            "osx-x64" => ("MacOS", "X64"),
            "osx-arm64" => ("MacOS", "Arm64"),
            _ => ("", "")
        };
        if (os.Length == 0) return fallback;
        var architectureOption = declaration.Options.FirstOrDefault(option =>
            option.OptionKind.Text.Equals(kind, StringComparison.OrdinalIgnoreCase) &&
            option.Platform.Text.Equals(os + architecture, StringComparison.OrdinalIgnoreCase));
        if (architectureOption is not null) return architectureOption.Value.Value?.ToString() ?? fallback;
        var platformOption = declaration.Options.FirstOrDefault(option =>
            option.OptionKind.Text.Equals(kind, StringComparison.OrdinalIgnoreCase) &&
            option.Platform.Text.Equals(os, StringComparison.OrdinalIgnoreCase));
        return platformOption?.Value.Value?.ToString() ?? fallback;
    }
}
