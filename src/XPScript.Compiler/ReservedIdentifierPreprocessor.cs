using XPScript.Compiler.Syntax;

namespace XPScript.Compiler;

internal sealed class ReservedIdentifierPreprocessor
{
    private static readonly HashSet<string> ReservedTypeNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "Program", "Script",
        "XPScriptRuntime", "XPScriptErrorRuntime", "XPScriptReferenceRuntime", "XPScriptTextIO", "XPScriptFileIO", "XPScriptFileSystemRuntime", "XPScriptApplicationRuntime",
        "XPCrossPlatformRuntime", "XPDateRuntime", "XPModuleArrayRuntime", "XPTypeArrayRuntime",
        "XPModuleObjectRuntime", "XPSourceLineRuntime", "LSOperatorArrayRuntime", "LSArrayRuntime", "LSControlRuntime", "LSCoreMarker", "LSObjectIdentityRuntime",
        "LSExtendedRuntime", "LSExtendedErrorRuntime", "LSByRefRuntime",
        "XPHttpClient", "XPHttpResponse",
        "XPJsonDocument", "XPJsonObject", "XPJsonArray", "XPJsonElement",
        "XPCsvDocument", "XPCsvHeaderCollection", "XPCsvRowCollection", "XPCsvRow", "XPCsvColumnCollection", "XPCsvColumn",
        "XPXmlDocument", "XPXmlElement", "XPXmlNode", "XPXmlNodeCollection", "XPXmlAttribute", "XPXmlAttributeCollection",
        "XPXmlValidationResult", "XPXmlValidationError", "XPXmlValidationErrorCollection",
        "XPHttpDbSupabase", "XPHttpDbDominoRest",
        "XPAi", "XPAiResponse",
        "UIForm", "UIData", "UIItem", "UIFieldValue"
    };

    private static readonly HashSet<string> ReservedValueNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "Application",
        "Body"
    };

    public void Validate(CompilationUnitSyntax syntax, string source, string sourceName = "input.xps")
    {
        if (syntax.SourceFragments.Count > 0)
        {
            foreach (var fragment in syntax.SourceFragments)
                Validate(fragment.Syntax, fragment.Source, fragment.SourcePath);
            return;
        }

        foreach (var node in SyntaxNodeTraversal.Descendants(syntax))
        {
            switch (node)
            {
                case FieldDeclarationSyntax field:
                    EnsureAllowed(field.Identifier, typeDeclaration: false, source, sourceName, allowReservedValueName: true);
                    break;
                case TypeFieldDeclarationSyntax typeField:
                    EnsureAllowed(typeField.Identifier, typeDeclaration: false, source, sourceName, allowReservedValueName: true);
                    break;
                case ClassDeclarationSyntax @class:
                    EnsureAllowed(@class.Identifier, typeDeclaration: true, source, sourceName);
                    break;
                case TypeDeclarationSyntax type:
                    EnsureAllowed(type.Identifier, typeDeclaration: true, source, sourceName);
                    break;
                case ModuleFieldDeclarationSyntax moduleField:
                    foreach (var field in moduleField.Fields)
                        EnsureAllowed(field.Identifier, typeDeclaration: false, source, sourceName);
                    break;
                case EnumDeclarationSyntax enumeration:
                    EnsureAllowed(enumeration.Identifier, typeDeclaration: true, source, sourceName);
                    break;
                case SubDeclarationSyntax sub:
                    EnsureAllowed(sub.Identifier, typeDeclaration: false, source, sourceName);
                    ValidateParameters(sub.Parameters, source, sourceName);
                    break;
                case ConstructorDeclarationSyntax constructor:
                    ValidateParameters(constructor.Parameters, source, sourceName);
                    break;
                case DestructorDeclarationSyntax destructor:
                    EnsureAllowed(destructor.Identifier, typeDeclaration: false, source, sourceName);
                    break;
                case FunctionDeclarationSyntax function:
                    EnsureAllowed(function.Identifier, typeDeclaration: false, source, sourceName);
                    ValidateParameters(function.Parameters, source, sourceName);
                    break;
                case PropertyDeclarationSyntax property:
                    EnsureAllowed(property.Identifier, typeDeclaration: false, source, sourceName);
                    ValidateParameters(property.Parameters, source, sourceName);
                    break;
                case DimStatementSyntax dim:
                    EnsureAllowed(dim.IdentifierToken, typeDeclaration: false, source, sourceName);
                    break;
            }
        }
    }

    private static void ValidateParameters(IEnumerable<ParameterSyntax> parameters, string source, string sourceName)
    {
        foreach (var parameter in parameters)
            EnsureAllowed(parameter.Identifier, typeDeclaration: false, source, sourceName);
    }

    private static void EnsureAllowed(SyntaxToken token, bool typeDeclaration, string source, string sourceName, bool allowReservedValueName = false)
    {
        var name = token.Text;
        if (name.StartsWith("__", StringComparison.OrdinalIgnoreCase))
            throw ReservedIdentifierFailure("Identifier is reserved for XPScript compiler-generated state.", name, token.Span, source, sourceName);

        if (!allowReservedValueName && ReservedValueNames.Contains(name))
            throw ReservedIdentifierFailure("Identifier is reserved by the XPScript runtime.", name, token.Span, source, sourceName);

        if (typeDeclaration && ReservedTypeNames.Contains(name))
            throw ReservedIdentifierFailure("Type name is reserved by the XPScript runtime.", name, token.Span, source, sourceName);
    }

    private static CompilerException ReservedIdentifierFailure(string message, string name, TextSpan span, string source, string sourceName)
    {
        var position = SourceTextMap.GetPosition(source, span.Start);
        var end = SourceTextMap.GetPosition(source, span.End);
        var lineStart = source.LastIndexOf('\n', Math.Max(0, span.Start - 1));
        var lineEnd = source.IndexOfAny(['\r', '\n'], span.Start);
        if (lineEnd < 0) lineEnd = source.Length;
        var sourceLine = source[(lineStart + 1)..lineEnd];
        var safeSource = CompilerDiagnosticRedaction.MaskStringLiterals(sourceLine).TrimEnd();
        var column = position.Column;
        var diagnostic = new CompileDiagnostic
        {
            File = Path.GetFileName(sourceName), Line = position.Line, Position = column, EndLine = end.Line,
            EndColumn = end.Column, Description = message,
            DiagnosticCode = CompilerDiagnosticCodes.InvalidSyntax, Category = "syntax",
            Properties = [new() { Name = "foundToken", Value = name }, new() { Name = "expectedConstruct", Value = "non-reserved identifier" }],
            SourceCode = safeSource, MarkedCode = safeSource + Environment.NewLine + new string(' ', column - 1) + new string('^', Math.Max(1, name.Length))
        };
        return new CompilerException(message, CompilerDiagnosticCodes.InvalidSyntax, "syntax", [diagnostic]);
    }
}
