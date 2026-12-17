namespace XPScript.Compiler.Syntax;

public abstract class ApplicationDeclarationSyntax(string text, TextSpan span) : DeclarationSyntax
{
    public string Text { get; } = text;
    protected TextSpan DeclarationSpan { get; } = span;
}

public sealed class ApplicationOptionDeclarationSyntax(string text, TextSpan span) : ApplicationDeclarationSyntax(text, span)
{
    public override SyntaxKind Kind => SyntaxKind.ApplicationOptionDeclaration;
    public override TextSpan Span => DeclarationSpan;
}

public sealed class ApplicationConstDeclarationSyntax(string text, TextSpan span, SyntaxToken? identifier = null, SyntaxToken? typeIdentifier = null, string? value = null) : ApplicationDeclarationSyntax(text, span)
{
    public SyntaxToken? Identifier { get; } = identifier;
    public SyntaxToken? TypeIdentifier { get; } = typeIdentifier;
    public string? Value { get; } = value;
    public override SyntaxKind Kind => SyntaxKind.ApplicationConstDeclaration;
    public override TextSpan Span => DeclarationSpan;
}

public enum SourceDirectiveKind
{
    Include,
    Use,
    Reference,
    ReferenceNative,
    Platform,
    ServerSide,
    Compile
}

public sealed class SourceDirectiveDeclarationSyntax(
    SourceDirectiveKind directiveKind,
    SyntaxToken directiveToken,
    IReadOnlyList<SyntaxToken> arguments,
    TextSpan span,
    bool isValid = true) : DeclarationSyntax
{
    public SourceDirectiveKind DirectiveKind { get; } = directiveKind;
    public SyntaxToken DirectiveToken { get; } = directiveToken;
    public IReadOnlyList<SyntaxToken> Arguments { get; } = arguments;
    public bool IsValid { get; } = isValid;
    public string? PathOperand => Arguments.FirstOrDefault()?.Value as string;
    public override SyntaxKind Kind => SyntaxKind.SourceDirectiveDeclaration;
    public override TextSpan Span { get; } = span;
}

public sealed class ModuleFieldDeclarationSyntax(IReadOnlyList<ModuleFieldDeclaratorSyntax> fields, TextSpan span) : DeclarationSyntax
{
    public IReadOnlyList<ModuleFieldDeclaratorSyntax> Fields { get; } = fields;
    public override SyntaxKind Kind => SyntaxKind.ModuleFieldDeclaration;
    public override TextSpan Span { get; } = span;
}

public sealed class ModuleFieldDeclaratorSyntax(SyntaxToken identifier, SyntaxToken? typeIdentifier, bool isNewInitializer, bool isArray, IReadOnlyList<ArrayBound> arrayBounds, IReadOnlyList<SyntaxToken> initializerTokens, ExpressionSyntax? initializer, TextSpan span) : SyntaxNode
{
    public SyntaxToken Identifier { get; } = identifier;
    public SyntaxToken? TypeIdentifier { get; } = typeIdentifier;
    public bool IsNewInitializer { get; } = isNewInitializer;
    public bool IsArray { get; } = isArray;
    public IReadOnlyList<ArrayBound> ArrayBounds { get; } = arrayBounds;
    public IReadOnlyList<SyntaxToken> InitializerTokens { get; } = initializerTokens;
    public ExpressionSyntax? Initializer { get; } = initializer;
    public override SyntaxKind Kind => SyntaxKind.ModuleFieldDeclarator;
    public override TextSpan Span { get; } = span;
}

public sealed class EnumDeclarationSyntax(SyntaxToken identifier, IReadOnlyList<EnumMemberDeclarationSyntax> members, TextSpan span) : DeclarationSyntax
{
    public SyntaxToken Identifier { get; } = identifier;
    public IReadOnlyList<EnumMemberDeclarationSyntax> Members { get; } = members;
    public override SyntaxKind Kind => SyntaxKind.EnumDeclaration;
    public override TextSpan Span { get; } = span;
}

public sealed class EnumMemberDeclarationSyntax(SyntaxToken identifier, string? explicitValue, TextSpan span) : SyntaxNode
{
    public SyntaxToken Identifier { get; } = identifier;
    public string? ExplicitValue { get; } = explicitValue;
    public override SyntaxKind Kind => SyntaxKind.EnumMemberDeclaration;
    public override TextSpan Span { get; } = span;
}
