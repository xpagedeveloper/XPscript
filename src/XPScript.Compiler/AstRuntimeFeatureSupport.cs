using XPScript.Compiler.Syntax;
using System.Text.RegularExpressions;

namespace XPScript.Compiler;

internal static class AstRuntimeFeatureSupport
{
    internal static CompilationUnitSyntax ParseForRuntimeFeatureDetection(string source, int? optionBase = null)
    {
        var sourceTree = new DeclarationParser(source, optionBase: optionBase).ParseCompilationUnit();
        var moduleSource = AstModuleFieldSupport.DeclarationSource(PreprocessorFeatureGate.CodeOnly(source));
        var moduleFields = Regex.Matches(moduleSource,
                @"(?im)^[ \t]*(?:Public|Private)[ \t]+(?!(?:Sub|Function|Property|Class|Type|Enum|Declare|Const)\b)(?<declaration>[A-Za-z_]\w*(?:[ \t]*\([^\r\n)]*\))?[ \t]+As[ \t]+[A-Za-z_]\w*)")
            .Cast<Match>()
            .Select(match => "Dim " + match.Groups["declaration"].Value)
            .ToArray();
        if (moduleFields.Length == 0)
            return sourceTree;

        var moduleTree = new DeclarationParser(
            "Sub __XpsRuntimeFeatureModuleFields()" + Environment.NewLine +
            string.Join(Environment.NewLine, moduleFields) + Environment.NewLine +
            "End Sub", optionBase: optionBase).ParseCompilationUnit();
        return new CompilationUnitSyntax(sourceTree.Declarations.Concat(moduleTree.Declarations).ToArray());
    }

    internal static bool HasIdentifier(CompilationUnitSyntax syntax, params string[] names) =>
        SyntaxNodeTraversal.IdentifierTokens(syntax)
            .Any(token => names.Contains(token.Text, StringComparer.OrdinalIgnoreCase));

    internal static bool HasTypeReference(CompilationUnitSyntax syntax, params string[] names) =>
        TypeReferences(syntax).Any(type => names.Contains(type, StringComparer.OrdinalIgnoreCase));

    internal static bool HasTypePrefixReference(CompilationUnitSyntax syntax, string prefix) =>
        TypeReferences(syntax).Any(type => type.StartsWith(prefix, StringComparison.OrdinalIgnoreCase));

    internal static bool HasCall(CompilationUnitSyntax syntax, params string[] names) =>
        SyntaxNodeTraversal.Descendants(syntax).OfType<CallExpressionSyntax>()
            .Select(call => CallTargetName(call.Target))
            .Any(name => names.Contains(name, StringComparer.OrdinalIgnoreCase));

    internal static bool HasMemberCall(CompilationUnitSyntax syntax, params string[] names) =>
        SyntaxNodeTraversal.Descendants(syntax).OfType<CallExpressionSyntax>()
            .Any(call => call.Target switch
            {
                MemberAccessExpressionSyntax member => names.Contains(member.NameToken.Text, StringComparer.OrdinalIgnoreCase),
                ImplicitMemberAccessExpressionSyntax member => names.Contains(member.NameToken.Text, StringComparer.OrdinalIgnoreCase),
                _ => false
            });

    internal static bool UsesApplicationCrypto(CompilationUnitSyntax syntax) =>
        SyntaxNodeTraversal.Descendants(syntax).OfType<MemberAccessExpressionSyntax>().Any(member =>
            member.NameToken.Text.Equals("Crypto", StringComparison.OrdinalIgnoreCase) &&
            member.Expression is NameExpressionSyntax name &&
            name.IdentifierToken.Text.Equals("Application", StringComparison.OrdinalIgnoreCase));

    private static IEnumerable<string> TypeReferences(CompilationUnitSyntax syntax)
    {
        foreach (var node in SyntaxNodeTraversal.Descendants(syntax))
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
