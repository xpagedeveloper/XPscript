using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using XPScript.Compiler.Binding;
using Member = XPScript.Compiler.AstNativeObjectSurface.Member;

namespace XPScript.Compiler;

/// <summary>Typed signatures derived from the existing archive runtime.</summary>
internal static class AstArchiveSupport
{
    private static string LanguageType(string type) => type.Replace("XPScriptArchive", "Archive", StringComparison.Ordinal);

    internal static bool IsEntryCollection(BoundExpression expression) => expression switch
    {
        BoundMemberAccessExpression access => IsArchiveType(access.Receiver.SemanticType.Name) &&
            access.Name.Equals("Entries", StringComparison.OrdinalIgnoreCase),
        BoundCallExpression { Target: BoundMemberAccessExpression access } => IsArchiveType(access.Receiver.SemanticType.Name) &&
            (access.Name.Equals("Files", StringComparison.OrdinalIgnoreCase) || access.Name.Equals("Folders", StringComparison.OrdinalIgnoreCase)),
        _ => false
    };

    private static bool IsArchiveType(string name) =>
        name.Equals("Archive", StringComparison.OrdinalIgnoreCase) ||
        name.Equals("XPScriptArchive", StringComparison.OrdinalIgnoreCase);

    internal static void Import(SymbolTable symbols)
    {
        var classes = CSharpSyntaxTree.ParseText(ArchiveRuntimeSource.Code)
            .GetRoot().DescendantNodes().OfType<ClassDeclarationSyntax>().ToArray();
        var members = AstNativeObjectSurface.ReadMembers(classes, ["Archive", "ArchiveEntry"], LanguageType)
            .Where(member => !(member.Owner.Equals("ArchiveEntry", StringComparison.OrdinalIgnoreCase) &&
                member.Name.Equals("IsDirectory", StringComparison.OrdinalIgnoreCase)))
            .Append(new Member("Archive", "SendToBrowser", "bool", ["object"], ["downloadName"], false, false, false,
                "XPScriptArchiveFactory.SendToBrowser", true));
        AstNativeObjectSurface.Import(symbols, members, LanguageType);
    }
}
