using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using XPScript.Compiler.Binding;

namespace XPScript.Compiler;

internal static class AstNetworkToolsSupport
{
    private static readonly IReadOnlyDictionary<string, string> RuntimeTypes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        ["NetworkTools"] = "XPScriptNetworkTools",
        ["NetworkPingResult"] = "XPScriptNetworkPingResult",
        ["NetworkTraceHop"] = "XPScriptNetworkTraceHop",
        ["NetworkDnsResult"] = "XPScriptNetworkDnsResult",
        ["NetworkPortResult"] = "XPScriptNetworkPortResult",
        ["NetworkUdpResult"] = "XPScriptNetworkUdpResult",
        ["NetworkHttpResult"] = "XPScriptNetworkHttpResult",
        ["NetworkTlsResult"] = "XPScriptNetworkTlsResult",
        ["NetworkInterfaceInfo"] = "XPScriptNetworkInterfaceInfo",
        ["NetworkEndpointInfo"] = "XPScriptNetworkEndpointInfo",
        ["NetworkHostResult"] = "XPScriptNetworkHostResult",
        ["NetworkSubnetInfo"] = "XPScriptNetworkSubnetInfo",
        ["NetworkTlsVersionResult"] = "XPScriptNetworkTlsVersionResult",
        ["NetworkCertificateResult"] = "XPScriptNetworkCertificateResult",
        ["NetworkHttpHeadersResult"] = "XPScriptNetworkHttpHeadersResult",
        ["NetworkHttpSecurityHeadersResult"] = "XPScriptNetworkHttpSecurityHeadersResult",
        ["NetworkRedirectResult"] = "XPScriptNetworkRedirectResult",
        ["NetworkBannerResult"] = "XPScriptNetworkBannerResult",
        ["NetworkPortExposureInfo"] = "XPScriptNetworkPortExposureInfo"
    };

    internal static string? RuntimeType(string name) => RuntimeTypes.TryGetValue(name.Trim(), out var runtime) ? runtime : null;

    internal static bool UsesNetworkTools(XPScript.Compiler.Syntax.CompilationUnitSyntax syntax) =>
        XPScript.Compiler.Syntax.SyntaxNodeTraversal.IdentifierTokens(syntax)
            .Any(token => RuntimeTypes.ContainsKey(token.Text));

    internal static void Import(SymbolTable symbols)
    {
        var root = CSharpSyntaxTree.ParseText(NetworkToolsPhase2RuntimePostProcessor.AstApiSurfaceSource).GetRoot();
        var names = RuntimeTypes.Values.ToArray();
        var members = AstNativeObjectSurface.ReadMembers(root.DescendantNodes().OfType<ClassDeclarationSyntax>().ToArray(), names, LanguageType)
            .Concat(root.DescendantNodes().OfType<RecordDeclarationSyntax>()
                .Where(record => names.Contains(record.Identifier.ValueText, StringComparer.OrdinalIgnoreCase))
                .SelectMany(record => record.ParameterList?.Parameters.Select(parameter => new AstNativeObjectSurface.Member(
                    LanguageType(record.Identifier.ValueText), parameter.Identifier.ValueText, parameter.Type!.ToString(), [], [], false, true, false))
                    ?? []));
        AstNativeObjectSurface.Import(symbols, members, LanguageType);
    }

    private static string LanguageType(string type) => type.Replace("XPScriptNetwork", "Network", StringComparison.Ordinal);
}
