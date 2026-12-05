using XPScript.Compiler.Syntax;

namespace XPScript.Compiler;

internal static class DefTypeMap
{
    internal static string Resolve(IReadOnlyDictionary<char, string> types, string name) =>
        name.Length > 0 && types.TryGetValue(char.ToUpperInvariant(name[0]), out var type) ? type : "Variant";

    internal static IReadOnlyDictionary<char, string> Build(IEnumerable<DefTypeDeclarationSyntax> declarations)
    {
        var types = new Dictionary<char, string>();
        foreach (var declaration in declarations)
        {
            var type = declaration.Keyword[3..].ToUpperInvariant() switch
            {
                "BOOL" => "Boolean",
                "BYTE" => "Byte",
                "CUR" => "Currency",
                "DBL" => "Double",
                "INT" => "Integer",
                "LNG" => "Long",
                "SNG" => "Single",
                "STR" => "String",
                _ => "Variant"
            };
            foreach (var range in declaration.Ranges)
            {
                var endpoints = range.Split('-').Select(letter => char.ToUpperInvariant(letter.Trim()[0])).ToArray();
                var first = (char)Math.Min(endpoints[0], endpoints[^1]);
                var last = (char)Math.Max(endpoints[0], endpoints[^1]);
                for (var letter = first; letter <= last; letter++) types[letter] = type;
            }
        }
        return types;
    }
}
