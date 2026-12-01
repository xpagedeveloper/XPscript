namespace XPScript.Compiler;

internal static class AstNotesConstSupport
{
    private static readonly IReadOnlyDictionary<string, long> Values = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase)
    {
        ["REPLICA_CANDIDATE"] = 1245, ["TEMPLATE_CANDIDATE"] = 1246, ["DATABASE"] = 1247, ["TEMPLATE"] = 1248,
        ["DBMOD_DOC_DATA"] = 1, ["FORM"] = 4, ["VIEW"] = 8, ["ICON"] = 16, ["ACL"] = 64,
        ["HELP"] = 256, ["AGENT"] = 512, ["SHAREDFIELD"] = 1024, ["REPLFORMULA"] = 2048, ["DBMOD_DOC_ALL"] = 32767,
        ["DATA"] = 1, ["ALL"] = 32767, ["SEARCH_BREADTH"] = 1723, ["SEARCH_DEPTH"] = 1724
    };

    public static bool TryGetValue(string name, out long value) => Values.TryGetValue(name, out value);

    public static bool TryGetBareValue(string name, out long value)
    {
        if (name.Equals("SEARCH_DEPTH", StringComparison.OrdinalIgnoreCase))
        {
            value = Values[name];
            return true;
        }

        if (name.Equals("SEARCH_BREADTH", StringComparison.OrdinalIgnoreCase))
        {
            value = Values[name];
            return true;
        }

        value = default;
        return false;
    }
}
