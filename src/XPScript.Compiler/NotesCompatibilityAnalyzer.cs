using System.Collections;
using System.Reflection;
using XPScript.Compiler.Syntax;

namespace XPScript.Compiler;

internal static class NotesCompatibilityAnalyzer
{
    private const string Warning =
        "NotesDocument.Send attachForm=True is not supported. " +
        "The document will not be sent with an attached form; use Send(False) or omit attachForm.";

    public static void Report(CompilationUnitSyntax syntax)
    {
        var nodes = Descendants(syntax).ToArray();
        var documentNames = nodes.OfType<DimStatementSyntax>()
            .Where(declaration => declaration.TypeNameToken?.Text.Equals("NotesDocument", StringComparison.OrdinalIgnoreCase) == true)
            .Select(declaration => declaration.IdentifierToken.Text)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (documentNames.Count == 0)
            return;

        if (nodes.OfType<CallExpressionSyntax>().Any(call =>
                call.Target is MemberAccessExpressionSyntax
                {
                    Expression: NameExpressionSyntax receiver,
                    NameToken.Text: var memberName
                } &&
                documentNames.Contains(receiver.IdentifierToken.Text) &&
                memberName.Equals("Send", StringComparison.OrdinalIgnoreCase) &&
                call.Arguments.FirstOrDefault() is LiteralExpressionSyntax { LiteralToken.Kind: SyntaxKind.TrueKeyword }))
            CompilerDiagnosticMode.ReportWarning(Warning);
    }

    public static SyntaxDiagnostic? FindRemovedViewMethod(CompilationUnitSyntax syntax)
    {
        var nodes = Descendants(syntax).ToArray();
        foreach (var call in nodes.OfType<CallExpressionSyntax>())
        {
            if (call.Target is not MemberAccessExpressionSyntax
                {
                    NameToken.Text: var methodName
                } member ||
                !methodName.Equals("GetFirstDocumentByKey", StringComparison.OrdinalIgnoreCase))
                continue;

            return new SyntaxDiagnostic(
                CompilerDiagnosticCodes.UnknownMember,
                "NotesView.GetFirstDocumentByKey has been renamed to NotesView.GetDocumentByKey.",
                member.NameToken.Span);
        }

        return null;
    }

    private static IEnumerable<SyntaxNode> Descendants(SyntaxNode root)
    {
        var seen = new HashSet<SyntaxNode>(ReferenceEqualityComparer.Instance);
        var pending = new Stack<SyntaxNode>();
        pending.Push(root);
        while (pending.TryPop(out var node))
        {
            if (!seen.Add(node))
                continue;
            yield return node;
            foreach (var property in node.GetType().GetProperties(BindingFlags.Instance | BindingFlags.Public))
            {
                if (property.GetIndexParameters().Length != 0 || property.Name is "Kind" or "Span")
                    continue;
                var value = property.GetValue(node);
                if (value is SyntaxNode child)
                    pending.Push(child);
                else if (value is IEnumerable children)
                    foreach (var item in children)
                        if (item is SyntaxNode syntaxChild)
                            pending.Push(syntaxChild);
            }
        }
    }
}
