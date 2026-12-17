using XPScript.Compiler.Syntax;

namespace XPScript.Compiler;

internal static class AstRuntimeFeatureSupport
{
    internal static CompilationUnitSyntax ParseForRuntimeFeatureDetection(string source, int? optionBase = null)
    {
        return new DeclarationParser(source, optionBase: optionBase).ParseCompilationUnit();
    }

    internal static bool HasIdentifier(CompilationUnitSyntax syntax, params string[] names)
    {
        var candidates = names.ToHashSet(StringComparer.OrdinalIgnoreCase);
        return IdentifierTokensIncludingTopLevel(syntax).Any(token => candidates.Contains(token.Text));
    }

    internal static IEnumerable<SyntaxToken> IdentifierTokensIncludingTopLevel(CompilationUnitSyntax syntax) =>
        (syntax.SourceFragments.Count > 0
            ? syntax.SourceFragments.SelectMany(fragment => IdentifierTokensIncludingTopLevel(fragment.Syntax))
            : syntax.Fragments.Count > 0
            ? syntax.Declarations.SelectMany(SyntaxNodeTraversal.IdentifierTokens)
                .Concat(syntax.Fragments.SelectMany(IdentifierTokensIncludingTopLevel))
            : SyntaxNodeTraversal.IdentifierTokens(syntax))
            .Concat(syntax.TopLevelStatements.SelectMany(SyntaxNodeTraversal.IdentifierTokens));

    private static IEnumerable<CompilationUnitSyntax> Units(CompilationUnitSyntax syntax) =>
        syntax.SourceFragments.Count > 0
            ? syntax.SourceFragments.SelectMany(fragment => Units(fragment.Syntax))
            : syntax.Fragments.Count == 0 ? [syntax] : syntax.Fragments.SelectMany(Units);

    internal static SyntaxToken? FindIdentifierIncludingTopLevel(CompilationUnitSyntax syntax, params string[] names)
    {
        var candidates = names.ToHashSet(StringComparer.OrdinalIgnoreCase);
        return IdentifierTokensIncludingTopLevel(syntax)
            .Where(token => candidates.Contains(token.Text))
            .OrderBy(token => token.Span.Start)
            .Select(token => (SyntaxToken?)token)
            .FirstOrDefault();
    }

    internal static bool HasIdentifierIncludingTopLevel(CompilationUnitSyntax syntax, params string[] names) =>
        FindIdentifierIncludingTopLevel(syntax, names) is not null;

    internal static bool HasQualifiedReferenceIncludingTopLevel(CompilationUnitSyntax syntax, params string[] names)
    {
        var candidates = names.ToHashSet(StringComparer.OrdinalIgnoreCase);
        return MemberAccessesIncludingTopLevel(syntax).Any(member => candidates.Contains(QualifiedName(member)));
    }

    private static string QualifiedName(ExpressionSyntax expression) => expression switch
    {
        NameExpressionSyntax name => name.IdentifierToken.Text,
        MemberAccessExpressionSyntax member => QualifiedName(member.Expression) + "." + member.NameToken.Text,
        ParenthesizedExpressionSyntax parenthesized => QualifiedName(parenthesized.Expression),
        _ => string.Empty
    };

    internal static bool HasTypeReference(CompilationUnitSyntax syntax, params string[] names)
    {
        var candidates = names.ToHashSet(StringComparer.OrdinalIgnoreCase);
        return TypeReferencesIncludingTopLevel(syntax).Any(candidates.Contains);
    }

    internal static bool HasTypeReferenceIncludingTopLevel(CompilationUnitSyntax syntax, params string[] names) =>
        HasTypeReference(syntax, names);

    internal static bool HasTypePrefixReference(CompilationUnitSyntax syntax, string prefix) =>
        TypeReferencesIncludingTopLevel(syntax).Any(type => type.StartsWith(prefix, StringComparison.OrdinalIgnoreCase));

    internal static bool HasCall(CompilationUnitSyntax syntax, params string[] names) =>
        CallsIncludingTopLevel(syntax).Select(call => CallTargetName(call.Target))
            .Any(name => names.Contains(name, StringComparer.OrdinalIgnoreCase));

    internal static bool HasMemberCall(CompilationUnitSyntax syntax, params string[] names) =>
        CallsIncludingTopLevel(syntax).Any(call => call.Target switch
            {
                MemberAccessExpressionSyntax member => names.Contains(member.NameToken.Text, StringComparer.OrdinalIgnoreCase),
                ImplicitMemberAccessExpressionSyntax member => names.Contains(member.NameToken.Text, StringComparer.OrdinalIgnoreCase),
                _ => false
            });

    internal static bool HasMemberCallIncludingTopLevel(CompilationUnitSyntax syntax, params string[] names) =>
        CallsIncludingTopLevel(syntax).Any(call => call.Target switch
            {
                MemberAccessExpressionSyntax member => names.Contains(member.NameToken.Text, StringComparer.OrdinalIgnoreCase),
                ImplicitMemberAccessExpressionSyntax member => names.Contains(member.NameToken.Text, StringComparer.OrdinalIgnoreCase),
                _ => false
            });

    internal static bool UsesApplicationCrypto(CompilationUnitSyntax syntax) =>
        MemberAccessesIncludingTopLevel(syntax).Any(member =>
            member.NameToken.Text.Equals("Crypto", StringComparison.OrdinalIgnoreCase) &&
            member.Expression is NameExpressionSyntax name &&
            name.IdentifierToken.Text.Equals("Application", StringComparison.OrdinalIgnoreCase));

    private static IEnumerable<CallExpressionSyntax> CallsIncludingTopLevel(CompilationUnitSyntax syntax) =>
        Units(syntax).SelectMany(unit => SyntaxNodeTraversal.Descendants(unit).OfType<CallExpressionSyntax>()
            .Concat(unit.TopLevelStatements.SelectMany(SyntaxNodeTraversal.Descendants).OfType<CallExpressionSyntax>()));

    private static IEnumerable<MemberAccessExpressionSyntax> MemberAccessesIncludingTopLevel(CompilationUnitSyntax syntax) =>
        Units(syntax).SelectMany(unit => SyntaxNodeTraversal.Descendants(unit).OfType<MemberAccessExpressionSyntax>()
            .Concat(unit.TopLevelStatements.SelectMany(SyntaxNodeTraversal.Descendants).OfType<MemberAccessExpressionSyntax>()));

    private static IEnumerable<string> TypeReferencesIncludingTopLevel(CompilationUnitSyntax syntax) =>
        Units(syntax).SelectMany(unit => TypeReferences(SyntaxNodeTraversal.Descendants(unit))
            .Concat(unit.TopLevelStatements.SelectMany(statement => TypeReferences(SyntaxNodeTraversal.Descendants(statement)))));

    private static IEnumerable<string> TypeReferences(IEnumerable<SyntaxNode> nodes)
    {
        foreach (var node in nodes)
        {
            switch (node)
            {
                case NewExpressionSyntax creation:
                    yield return creation.TypeName.Text;
                    break;
                case FieldDeclarationSyntax field:
                    yield return field.Type.Identifier.Text;
                    break;
                case TypeFieldDeclarationSyntax field:
                    yield return field.TypeIdentifier.Text;
                    break;
                case ModuleFieldDeclaratorSyntax field when field.TypeIdentifier is not null:
                    yield return field.TypeIdentifier.Text;
                    break;
                case ParameterSyntax parameter when parameter.Type is not null:
                    yield return parameter.Type.Identifier.Text;
                    break;
                case FunctionDeclarationSyntax function when function.ReturnType is not null:
                    yield return function.ReturnType.Identifier.Text;
                    break;
                case PropertyDeclarationSyntax property when property.Type is not null:
                    yield return property.Type.Identifier.Text;
                    break;
                case DimStatementSyntax variable when variable.TypeNameToken is not null:
                    yield return variable.TypeNameToken.Text;
                    break;
                case ConstStatementSyntax constant when constant.TypeName is not null:
                    yield return constant.TypeName;
                    break;
                case NativeDeclareParameterSyntax parameter when parameter.TypeIdentifier is not null:
                    yield return parameter.TypeIdentifier.Text;
                    break;
                case NativeDeclareDeclarationSyntax declaration when declaration.ReturnType is not null:
                    yield return declaration.ReturnType.Text;
                    break;
            }
        }
    }

    private static string CallTargetName(ExpressionSyntax target) => target switch
    {
        NameExpressionSyntax name => name.IdentifierToken.Text,
        MemberAccessExpressionSyntax member => CallTargetName(member.Expression) + "." + member.NameToken.Text,
        ImplicitMemberAccessExpressionSyntax member => "." + member.NameToken.Text,
        ParenthesizedExpressionSyntax parenthesized => CallTargetName(parenthesized.Expression),
        _ => string.Empty
    };
}
