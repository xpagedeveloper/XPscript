using XPScript.Compiler.Syntax;

namespace XPScript.Compiler;

internal static class AstDialogSupport
{
    private static readonly HashSet<string> RuntimeIndicators = new(StringComparer.OrdinalIgnoreCase)
    {
        "ShowDialog", "LoadFileDialog", "OpenFileDialog", "SaveFileDialog", "ShowToast"
    };

    internal static bool UsesRuntime(CompilationUnitSyntax syntax) =>
        SyntaxNodeTraversal.IdentifierTokens(syntax).Any(token => RuntimeIndicators.Contains(token.Text));
}
