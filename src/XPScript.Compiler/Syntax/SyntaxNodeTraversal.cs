using System.Collections;
using System.Reflection;

namespace XPScript.Compiler.Syntax;

internal static class SyntaxNodeTraversal
{
    public static IEnumerable<SyntaxToken> IdentifierTokens(SyntaxNode root)
    {
        foreach (var node in Descendants(root))
        foreach (var property in node.GetType().GetProperties(BindingFlags.Instance | BindingFlags.Public))
        {
            if (property.GetIndexParameters().Length != 0)
                continue;

            var value = GetValue(node, property);
            if (value is SyntaxToken token && token.Kind == SyntaxKind.IdentifierToken)
                yield return token;
            else if (value is IEnumerable children)
                foreach (var item in children)
                    if (item is SyntaxToken childToken && childToken.Kind == SyntaxKind.IdentifierToken)
                        yield return childToken;
        }
    }

    public static IEnumerable<SyntaxNode> Descendants(SyntaxNode root)
    {
        ArgumentNullException.ThrowIfNull(root);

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
                if (property.GetIndexParameters().Length != 0 || property.Name is nameof(SyntaxNode.Kind) or nameof(SyntaxNode.Span))
                    continue;

                var value = GetValue(node, property);
                if (value is SyntaxNode child)
                    pending.Push(child);
                else if (value is IEnumerable children)
                    foreach (var item in children)
                        if (item is SyntaxNode syntaxChild)
                            pending.Push(syntaxChild);
            }
        }
    }

    private static object? GetValue(SyntaxNode node, PropertyInfo property)
    {
        try
        {
            return property.GetValue(node);
        }
        catch (TargetInvocationException)
        {
            // Some convenience properties are not valid for every legal syntax
            // shape (for example, an If with an empty Then branch).
            return null;
        }
    }
}
