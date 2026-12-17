using System.Collections;
using System.Reflection;
using XPScript.Compiler.Syntax;

namespace XPScript.Web.Compiler;

internal static class XpsWebRecursionValidator
{
    public static void Validate(CompilationUnitSyntax syntax, string sourceName)
    {
        ArgumentNullException.ThrowIfNull(syntax);
        var procedures = EnumerateProcedures(syntax).ToArray();
        var names = procedures.Select(item => item.Name)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (names.Count == 0) return;

        var graph = procedures.GroupBy(item => item.Name, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(group => group.Key,
                group => group.SelectMany(item => FindCalls(item.Node, names))
                    .ToHashSet(StringComparer.OrdinalIgnoreCase),
                StringComparer.OrdinalIgnoreCase);
        var visiting = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var stack = new List<string>();
        foreach (var name in graph.Keys)
            Visit(name, graph, visiting, visited, stack, sourceName);
    }

    private static IEnumerable<(string Name, SyntaxNode Node)> EnumerateProcedures(CompilationUnitSyntax unit)
    {
        if (unit.SourceFragments.Count > 0)
        {
            foreach (var fragment in unit.SourceFragments)
                foreach (var procedure in EnumerateProcedures(fragment.Syntax))
                    yield return procedure;
            yield break;
        }
        if (unit.Fragments.Count > 0)
        {
            foreach (var fragment in unit.Fragments)
                foreach (var procedure in EnumerateProcedures(fragment))
                    yield return procedure;
            yield break;
        }

        foreach (var declaration in unit.Declarations)
        {
            switch (declaration)
            {
                case SubDeclarationSyntax sub: yield return (sub.Identifier.Text, sub); break;
                case FunctionDeclarationSyntax function: yield return (function.Identifier.Text, function); break;
                case ClassDeclarationSyntax @class:
                    foreach (var member in @class.Members.OfType<DeclarationSyntax>())
                        if (member is SubDeclarationSyntax or FunctionDeclarationSyntax or PropertyDeclarationSyntax)
                            yield return (DeclarationName(member), member);
                    break;
                case PropertyDeclarationSyntax property: yield return (property.Identifier.Text, property); break;
            }
        }
    }

    private static string DeclarationName(SyntaxNode declaration) => declaration switch
    {
        SubDeclarationSyntax sub => sub.Identifier.Text,
        FunctionDeclarationSyntax function => function.Identifier.Text,
        PropertyDeclarationSyntax property => property.Identifier.Text,
        _ => string.Empty
    };

    private static IEnumerable<string> FindCalls(SyntaxNode procedure, IReadOnlySet<string> procedureNames)
    {
        foreach (var call in Descendants(procedure).OfType<CallExpressionSyntax>())
        {
            if (call.Target is NameExpressionSyntax name && procedureNames.Contains(name.IdentifierToken.Text))
                yield return name.IdentifierToken.Text;
            else if (call.Target is MemberAccessExpressionSyntax { Expression: NameExpressionSyntax receiver } member &&
                     receiver.IdentifierToken.Text.Equals("Me", StringComparison.OrdinalIgnoreCase) &&
                     procedureNames.Contains(member.NameToken.Text))
                yield return member.NameToken.Text;
        }
    }

    private static IEnumerable<SyntaxNode> Descendants(SyntaxNode root)
    {
        var seen = new HashSet<SyntaxNode>(ReferenceEqualityComparer.Instance);
        var pending = new Stack<SyntaxNode>();
        pending.Push(root);
        while (pending.TryPop(out var node))
        {
            if (!seen.Add(node)) continue;
            yield return node;
            foreach (var property in node.GetType().GetProperties(BindingFlags.Instance | BindingFlags.Public))
            {
                if (property.GetIndexParameters().Length != 0 || property.Name is nameof(SyntaxNode.Kind) or nameof(SyntaxNode.Span)) continue;
                object? value;
                try { value = property.GetValue(node); }
                catch (TargetInvocationException) { continue; }
                if (value is SyntaxNode child) pending.Push(child);
                else if (value is IEnumerable children)
                    foreach (var item in children)
                        if (item is SyntaxNode syntaxChild) pending.Push(syntaxChild);
            }
        }
    }

    private static void Visit(
        string name,
        IReadOnlyDictionary<string, HashSet<string>> graph,
        HashSet<string> visiting,
        HashSet<string> visited,
        List<string> stack,
        string sourceName)
    {
        if (visited.Contains(name)) return;
        if (!visiting.Add(name))
        {
            var start = stack.FindIndex(item => item.Equals(name, StringComparison.OrdinalIgnoreCase));
            var cycle = (start >= 0 ? stack[start..] : stack).Append(name);
            throw new XpsWebCompilationException(
                $"{sourceName}: recursive procedure cycles are not allowed in web scripts: {string.Join(" -> ", cycle)}.");
        }

        stack.Add(name);
        if (graph.TryGetValue(name, out var calls))
            foreach (var target in calls)
                if (graph.ContainsKey(target)) Visit(target, graph, visiting, visited, stack, sourceName);
        stack.RemoveAt(stack.Count - 1);
        visiting.Remove(name);
        visited.Add(name);
    }
}
