using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using XPScript.Compiler.Binding;

namespace XPScript.Compiler;

internal static class AstNotesRuntimeSurfaceSupport
{
    private static readonly IReadOnlyDictionary<string, string[]> NothingReturningMethods =
        new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase)
        {
            ["NotesDatabase"] = ["OpenView", "GetDocumentByNoteId", "OpenDocumentByNoteId", "GetDocumentByUNID", "OpenDocumentByUNID", "Search", "FTSearch", "RunAgent", "GetAgent"],
            ["NotesView"] = ["GetDocumentByKey", "GetFirstDocument", "GetNextDocument"],
            ["NotesDocumentCollection"] = ["GetFirstDocument", "GetNextDocument", "GetDocument"],
            ["NotesDocument"] = ["GetFirstItem"]
        };

    private static readonly IReadOnlyDictionary<string, string[]> NothingReturningProperties =
        new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase)
        {
            ["NotesItem"] = ["DateTimeValue"]
        };

    private static readonly string[] TypedRuntimeTypeNames =
    [
        "XPScriptNotesSession", "XPScriptNotesDatabase", "XPScriptNotesDbDirectory", "XPScriptNotesDocument",
        "XPScriptNotesView", "XPScriptNotesViewColumn", "XPScriptNotesViewNavigator", "XPScriptNotesViewEntry",
        "XPScriptNotesViewEntryCollection", "XPScriptNotesNoteCollection",
        "XPScriptNotesName", "XPScriptNotesDatabaseAccess",
        "XPScriptNotesDocumentCollection", "XPScriptNotesItem", "XPScriptNotesRichTextItem", "XPScriptNotesDateTime",
        "XPScriptNotesAgent", "XPScriptNotesDXLImporter", "XPScriptNotesDXLExporter",
        "XPScriptNotesStream", "XPScriptNotesMail",
        "XPScriptNotesRichTextTab", "XPScriptNotesRichTextDocLink",
        "XPScriptNotesEmbeddedObject", "XPScriptNotesRichTextSection",
        "XPScriptNotesRichTextStyle", "XPScriptNotesColorObject",
        "XPScriptNotesRichTextTable", "XPScriptNotesRichTextNavigator",
        "XPScriptNotesRichTextRange", "XPScriptNotesRichTextParagraphStyle"
    ];

    private static readonly ClassDeclarationSyntax[] RuntimeClasses = CSharpSyntaxTree
        .ParseText(NotesRuntimeSourceBuilder.Build(NotesRuntimeFeatures.Full))
        .GetRoot()
        .DescendantNodes()
        .OfType<ClassDeclarationSyntax>()
        .ToArray();

    internal static void Import(SymbolTable symbols, params string[] runtimeTypeNames)
    {
        foreach (var runtimeTypeName in runtimeTypeNames)
        {
            var members = AstNativeObjectSurface.ReadMembers(RuntimeClasses, [runtimeTypeName], LanguageType)
                .GroupBy(member => member.Owner + "." + member.Name + ":" + member.IsProperty + ":" +
                    string.Join(",", member.Parameters.Select((parameter, index) =>
                        (member.ParameterModifiers is { Length: > 0 } ? member.ParameterModifiers[index] : "") + parameter)),
                    StringComparer.OrdinalIgnoreCase)
                .Select(group => group.First());
            AstNativeObjectSurface.Import(symbols, members, LanguageType);
        }
    }

    internal static void ImportTypedRuntimeSurfaces(SymbolTable symbols) => Import(symbols, TypedRuntimeTypeNames);

    internal static bool IsTypedLocalType(string languageTypeName) =>
        TypedRuntimeTypeNames.Contains(
            AstObjectSupportRegistry.NotesRuntimeType(languageTypeName) ?? "XPScript" + languageTypeName,
            StringComparer.OrdinalIgnoreCase);

    internal static bool IsNothingReturningMethod(string typeName, string memberName) =>
        NothingReturningMethods.TryGetValue(typeName, out var names) && names.Contains(memberName, StringComparer.OrdinalIgnoreCase);

    internal static bool IsNothingReturningProperty(string typeName, string memberName) =>
        NothingReturningProperties.TryGetValue(typeName, out var names) && names.Contains(memberName, StringComparer.OrdinalIgnoreCase);

    private static string LanguageType(string runtimeType) =>
        runtimeType.StartsWith("XPScriptNotes", StringComparison.OrdinalIgnoreCase)
            ? runtimeType["XPScript".Length..]
            : runtimeType;
}
