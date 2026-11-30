using XPScript.Compiler.Syntax;

namespace XPScript.Compiler;

internal sealed class AiToolCallbackValidator
{
    public void Validate(string source, string sourceName, CompilationUnitSyntax syntax)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(syntax);
        sourceName ??= "input.xps";

        var procedures = CollectModuleProcedures(syntax);
        foreach (var registration in FindRegistrations(source))
        {
            if (!TryReadStringLiteral(registration.Arguments[2], out var callbackName))
                continue;

            var callbackArgument = registration.Arguments[2][0];
            if (!IsIdentifier(callbackName))
                throw CallbackDiagnostic(source, sourceName, callbackArgument.Span,
                    CompilerDiagnosticCodes.InvalidCallbackName,
                    $"XPAITool callback name '{callbackName}' is invalid.",
                    ("symbol", callbackName), ("symbolKind", "callback"));

            var expectedArity = 1 + registration.Arguments.Count - 3;
            if (!procedures.TryGetValue(callbackName, out var arities))
                throw CallbackDiagnostic(source, sourceName, callbackArgument.Span,
                    CompilerDiagnosticCodes.CallbackNotFound,
                    $"XPAITool callback '{callbackName}' was not found as a module Sub or Function.",
                    ("symbol", callbackName), ("symbolKind", "callback"), ("containingScope", "module"));

            if (!arities.Contains(expectedArity))
            {
                var available = string.Join(", ", arities.OrderBy(value => value));
                throw CallbackDiagnostic(source, sourceName, callbackArgument.Span,
                    CompilerDiagnosticCodes.CallbackArityMismatch,
                    $"XPAITool callback '{callbackName}' must accept {expectedArity} parameter(s) " +
                    $"(XPAIToolCall plus {expectedArity - 1} callback context parameter(s)); declared arity: {available}.",
                    ("symbol", callbackName), ("symbolKind", "callback"),
                    ("expectedArgumentCount", expectedArity.ToString(System.Globalization.CultureInfo.InvariantCulture)),
                    ("availableArgumentCounts", available));
            }
        }
    }

    private static CompilerException CallbackDiagnostic(
        string source,
        string sourceName,
        TextSpan span,
        string diagnosticCode,
        string message,
        params (string Name, string Value)[] properties)
    {
        var diagnosticProperties = properties.Select(property => new CompileDiagnosticProperty
        {
            Name = property.Name,
            Value = property.Value
        }).ToList();
        return AstCompiler.MappedDiagnostic(span, sourceName, source, message, diagnosticCode,
            "symbol-resolution", diagnosticProperties);
    }

    private static Dictionary<string, HashSet<int>> CollectModuleProcedures(CompilationUnitSyntax syntax)
    {
        var result = new Dictionary<string, HashSet<int>>(StringComparer.OrdinalIgnoreCase);
        foreach (var declaration in syntax.Declarations)
        {
            var (name, arity) = declaration switch
            {
                SubDeclarationSyntax procedure => (procedure.Identifier.Text, procedure.Parameters.Count),
                FunctionDeclarationSyntax function => (function.Identifier.Text, function.Parameters.Count),
                _ => (null, 0)
            };
            if (name is null) continue;

            if (!result.TryGetValue(name, out var arities))
            {
                arities = [];
                result[name] = arities;
            }
            arities.Add(arity);
        }
        return result;
    }

    private static IEnumerable<Registration> FindRegistrations(string source)
    {
        var tokens = new Lexer(source).Lex();
        for (var index = 1; index + 2 < tokens.Count; index++)
        {
            if (tokens[index].Kind != SyntaxKind.IdentifierToken ||
                !tokens[index].Text.Equals("AddFunction", StringComparison.OrdinalIgnoreCase) ||
                tokens[index - 1].Kind != SyntaxKind.DotToken ||
                tokens[index + 1].Kind != SyntaxKind.OpenParenToken)
                continue;

            var closeIndex = FindClosingParenthesis(tokens, index + 1);
            if (closeIndex < 0) yield break;

            var arguments = SplitArguments(tokens, index + 2, closeIndex);
            if (arguments.Count >= 3)
                yield return new Registration(arguments);
            index = closeIndex;
        }
    }

    private static int FindClosingParenthesis(IReadOnlyList<SyntaxToken> tokens, int openIndex)
    {
        var depth = 0;
        for (var index = openIndex; index < tokens.Count; index++)
        {
            if (tokens[index].Kind == SyntaxKind.OpenParenToken) depth++;
            else if (tokens[index].Kind == SyntaxKind.CloseParenToken && --depth == 0) return index;
        }
        return -1;
    }

    private static List<IReadOnlyList<SyntaxToken>> SplitArguments(IReadOnlyList<SyntaxToken> tokens, int start, int end)
    {
        var result = new List<IReadOnlyList<SyntaxToken>>();
        var current = new List<SyntaxToken>();
        var depth = 0;
        for (var index = start; index < end; index++)
        {
            var token = tokens[index];
            if (token.Kind == SyntaxKind.CommaToken && depth == 0)
            {
                result.Add(current);
                current = [];
                continue;
            }

            if (token.Kind is SyntaxKind.OpenParenToken or SyntaxKind.OpenBracketToken) depth++;
            else if (token.Kind is SyntaxKind.CloseParenToken or SyntaxKind.CloseBracketToken) depth--;
            current.Add(token);
        }
        result.Add(current);
        return result;
    }

    private static bool TryReadStringLiteral(IReadOnlyList<SyntaxToken> argument, out string value)
    {
        if (argument.Count == 1 && argument[0].Kind == SyntaxKind.StringToken && argument[0].Value is string literal)
        {
            value = literal;
            return true;
        }
        value = string.Empty;
        return false;
    }

    private static bool IsIdentifier(string value)
    {
        if (value.Length == 0 || !(char.IsLetter(value[0]) || value[0] == '_')) return false;
        for (var index = 1; index < value.Length; index++)
            if (!(char.IsLetterOrDigit(value[index]) || value[index] == '_')) return false;
        return true;
    }

    private sealed record Registration(List<IReadOnlyList<SyntaxToken>> Arguments);
}
