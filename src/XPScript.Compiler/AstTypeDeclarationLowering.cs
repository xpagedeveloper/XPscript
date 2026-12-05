using System.Globalization;
using XPScript.Compiler.Binding;
using XPScript.Compiler.Syntax;

namespace XPScript.Compiler;

internal static class AstTypeDeclarationLowering
{
    internal sealed record Result(
        CompilationUnitSyntax Unit,
        IReadOnlySet<string> TypeNames,
        IReadOnlyDictionary<string, IReadOnlyDictionary<string, TypeArrayFieldMetadata>> ArrayFields);

    internal static Result Lower(CompilationUnitSyntax unit, int optionBase, string sourcePath, string source)
    {
        var types = unit.Declarations.OfType<TypeDeclarationSyntax>().ToArray();
        if (types.Length == 0)
            return new Result(unit, new HashSet<string>(StringComparer.OrdinalIgnoreCase),
                new Dictionary<string, IReadOnlyDictionary<string, TypeArrayFieldMetadata>>(StringComparer.OrdinalIgnoreCase));

        var typeNames = types.Select(type => type.Identifier.Text).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var arrayFields = new Dictionary<string, IReadOnlyDictionary<string, TypeArrayFieldMetadata>>(StringComparer.OrdinalIgnoreCase);
        var declarations = new List<SyntaxNode>(unit.Declarations.Count);
        foreach (var declaration in unit.Declarations)
        {
            if (declaration is not TypeDeclarationSyntax type)
            {
                declarations.Add(declaration);
                continue;
            }

            declarations.Add(LowerType(type, typeNames, arrayFields, optionBase, sourcePath, source));
        }

        return new Result(new CompilationUnitSyntax(declarations, unit.TopLevelStatements), typeNames, arrayFields);
    }

    private static ClassDeclarationSyntax LowerType(TypeDeclarationSyntax type, IReadOnlySet<string> typeNames,
        IDictionary<string, IReadOnlyDictionary<string, TypeArrayFieldMetadata>> arrayFields, int optionBase, string sourcePath, string source)
    {
        var members = new List<SyntaxNode>();
        var initializers = new List<StatementSyntax>();
        var arrays = new Dictionary<string, TypeArrayFieldMetadata>(StringComparer.OrdinalIgnoreCase);
        var publicToken = new SyntaxToken(SyntaxKind.PublicKeyword, "Public", null, type.Identifier.Span);

        foreach (var field in type.Fields)
        {
            if (field.IsArray)
            {
                arrays[field.Identifier.Text] = new TypeArrayFieldMetadata(field.TypeIdentifier.Text, field.ArrayRank, field.Bounds.Count == 0);
                members.Add(new FieldDeclarationSyntax(publicToken, field.Identifier, null, 0,
                    field.AsKeyword, new TypeSyntax(new SyntaxToken(SyntaxKind.IdentifierToken, "Variant", null, field.TypeIdentifier.Span))));
                initializers.Add(CreateArrayInitializer(field, optionBase, sourcePath, source));
            }
            else
            {
                members.Add(new FieldDeclarationSyntax(publicToken, field.Identifier, null, 0,
                    field.AsKeyword, new TypeSyntax(field.TypeIdentifier)));
                if (typeNames.Contains(field.TypeIdentifier.Text))
                    initializers.Add(CreateNestedInitializer(field));
            }
        }

        if (arrays.Count > 0)
            arrayFields[type.Identifier.Text] = arrays;

        if (initializers.Count > 0)
            members.Add(CreateConstructor(type, initializers));

        var classToken = new SyntaxToken(SyntaxKind.ClassKeyword, "Class", null, type.TypeKeyword.Span);
        var endClassToken = new SyntaxToken(SyntaxKind.ClassKeyword, "Class", null, type.EndTypeKeyword.Span);
        return new ClassDeclarationSyntax(type.Visibility, classToken, type.Identifier, null, null, members,
            type.EndKeyword, endClassToken);
    }

    private static StatementSyntax CreateNestedInitializer(TypeFieldDeclarationSyntax field)
    {
        var newKeyword = new SyntaxToken(SyntaxKind.NewKeyword, "New", null, field.TypeIdentifier.Span);
        var expression = new NewExpressionSyntax(newKeyword, field.TypeIdentifier, null, [], [], null);
        return new SetStatementSyntax(new SyntaxToken(SyntaxKind.SetKeyword, "Set", null, field.Identifier.Span),
            new NameExpressionSyntax(field.Identifier), new SyntaxToken(SyntaxKind.EqualsToken, "=", null, field.AsKeyword.Span), expression);
    }

    private static StatementSyntax CreateArrayInitializer(TypeFieldDeclarationSyntax field, int optionBase, string sourcePath, string source)
    {
        var arguments = new List<ExpressionSyntax>
        {
            Literal(SyntaxKind.StringToken, $"\"{field.TypeIdentifier.Text}\"", field.TypeIdentifier.Text, field.TypeIdentifier.Span)
        };
        if (field.Bounds.Count == 0)
        {
            arguments.Add(Literal(SyntaxKind.TrueKeyword, "True", true, field.ArrayOpenParen!.Span));
        }
        else
        {
            arguments.Add(Literal(SyntaxKind.FalseKeyword, "False", false, field.ArrayOpenParen!.Span));
            if (field.Bounds.Count > 8)
                throw AstCompiler.MappedDiagnostic(field.Span, sourcePath, source,
                    "Type array members must have between one and eight dimensions.", CompilerDiagnosticCodes.InvalidSyntax, "syntax");

            foreach (var dimension in field.Bounds)
            {
                var toIndex = -1;
                for (var i = 0; i < dimension.Count; i++)
                    if (dimension[i].Kind == SyntaxKind.ToKeyword) { toIndex = i; break; }

                var lower = toIndex < 0 ? optionBase : IntegerBound(dimension.Take(toIndex), field, sourcePath, source);
                var upper = toIndex < 0 ? IntegerBound(dimension, field, sourcePath, source)
                    : IntegerBound(dimension.Skip(toIndex + 1), field, sourcePath, source);
                arguments.Add(Literal(SyntaxKind.NumberToken, lower.ToString(CultureInfo.InvariantCulture), (long)lower, field.ArrayOpenParen.Span));
                arguments.Add(Literal(SyntaxKind.NumberToken, upper.ToString(CultureInfo.InvariantCulture), (long)upper, field.ArrayOpenParen.Span));
            }
        }

        var receiver = new NameExpressionSyntax(new SyntaxToken(SyntaxKind.IdentifierToken, "XPTypeArrayRuntime", null, field.Identifier.Span));
        var createName = field.Bounds.Count > 0 ? "CreateFixed" + field.Bounds.Count : "Create";
        var member = new MemberAccessExpressionSyntax(receiver,
            new SyntaxToken(SyntaxKind.DotToken, ".", null, field.Identifier.Span),
            new SyntaxToken(SyntaxKind.IdentifierToken, createName, null, field.Identifier.Span));
        var open = new SyntaxToken(SyntaxKind.OpenParenToken, "(", null, field.ArrayOpenParen!.Span);
        var close = new SyntaxToken(SyntaxKind.CloseParenToken, ")", null, field.TypeIdentifier.Span);
        var call = new CallExpressionSyntax(member, open, arguments,
            Enumerable.Range(0, Math.Max(0, arguments.Count - 1))
                .Select(index => new SyntaxToken(SyntaxKind.CommaToken, ",", null, field.ArrayOpenParen.Span)).ToArray(), close);
        return new AssignmentStatementSyntax(new NameExpressionSyntax(field.Identifier),
            new SyntaxToken(SyntaxKind.EqualsToken, "=", null, field.AsKeyword.Span), call);
    }

    private static int IntegerBound(IEnumerable<SyntaxToken> tokens, TypeFieldDeclarationSyntax field, string sourcePath, string source)
    {
        var values = tokens.ToArray();
        var sign = 1;
        var index = 0;
        if (values.Length > 0 && values[0].Kind is SyntaxKind.PlusToken or SyntaxKind.MinusToken)
        {
            sign = values[0].Kind == SyntaxKind.MinusToken ? -1 : 1;
            index++;
        }
        if (index + 1 != values.Length || values[index].Kind != SyntaxKind.NumberToken ||
            !long.TryParse(values[index].Text, NumberStyles.None, CultureInfo.InvariantCulture, out var number) ||
            number * sign is < int.MinValue or > int.MaxValue)
            throw AstCompiler.MappedDiagnostic(field.Span, sourcePath, source,
                "Fixed Type array bounds must be integer constants.", CompilerDiagnosticCodes.InvalidSyntax, "syntax",
                [new CompileDiagnosticProperty { Name = "expectedConstruct", Value = "integer constant array bound" }]);
        return (int)(number * sign);
    }

    private static LiteralExpressionSyntax Literal(SyntaxKind kind, string text, object value, TextSpan span) =>
        new(new SyntaxToken(kind, text, value, span));

    private static ConstructorDeclarationSyntax CreateConstructor(TypeDeclarationSyntax type, IReadOnlyList<StatementSyntax> statements)
    {
        var span = type.TypeKeyword.Span;
        return new ConstructorDeclarationSyntax(null,
            new SyntaxToken(SyntaxKind.SubKeyword, "Sub", null, span),
            new SyntaxToken(SyntaxKind.IdentifierToken, "New", null, span),
            new SyntaxToken(SyntaxKind.OpenParenToken, "(", null, span), [], [],
            new SyntaxToken(SyntaxKind.CloseParenToken, ")", null, span), statements,
            new SyntaxToken(SyntaxKind.EndKeyword, "End", null, type.EndKeyword.Span),
            new SyntaxToken(SyntaxKind.SubKeyword, "Sub", null, type.EndTypeKeyword.Span));
    }
}
