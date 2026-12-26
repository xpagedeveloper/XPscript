using XPScript.Compiler.Syntax;

namespace XPScript.Compiler;

/// <summary>
/// AST-specific knowledge about XP objects that are not yet represented by the
/// shared symbol/runtime catalog. Keep this registry separate so adding an XP
/// object does not require editing the compilation pipeline itself.
/// </summary>
internal static class AstObjectSupportRegistry
{
    public enum CompilationRoute
    {
        Ast,
        Unsupported
    }

    public sealed record ObjectDefinition(string Name, CompilationRoute Route, string? Message);

    private static readonly IReadOnlySet<string> AstObjectNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "Archive", "ArchiveEntry",
        "Application",
        "XPImage",
        "XPSpreadsheet", "XPWorksheet", "XPCell", "XPRange",
        "XPHttpClient", "XPHttpRequest", "XPHttpResponse", "XPHttpPart", "XPHttpFile", "XPHttpPartCollection", "XPHttpFileCollection",
        "XPXmlDocument", "XPXmlElement", "XPXmlNode", "XPXmlNodeCollection", "XPXmlAttribute", "XPXmlAttributeCollection",
        "XPXmlValidationResult", "XPXmlValidationError", "XPXmlValidationErrorCollection",
        "XPCsvDocument", "XPCsvHeaderCollection", "XPCsvRowCollection", "XPCsvRow", "XPCsvColumnCollection", "XPCsvColumn",
        "List",
        "Array",
        "Variant",
        "XPJson",
        "XPJsonDocument",
        "XPJsonSchema",
        "XPJsonArray",
        "XPJsonObject",
        "XPJsonElement", "XPJsonNavigator", "XPJsonValidationResult", "XPAi", "XPAiResponse", "XPAITool", "XPAIToolFunction", "XPAIToolCall", "XPAttachmentCollection", "Path",
        "UIForm", "UIComponent", "FieldRegion", "UIFormGrid", "UIFormTab", "UITabContainer", "UIButton", "UIEventObject", "UIPosition", "UIListColumn", "UIPanel",
        "UIText", "UITextArea", "UINumber", "UICheckBox", "UIRadioButton", "UISwitch", "UIDate", "UIDateTime", "UITime", "UIMonth", "UIColor", "UIEmail", "UIUrl", "UIPassword", "UIComboBox", "UIListBox", "UIListView", "UIImage", "UIWebView", "UIGrid",
        "UIFile", "UIMultiSelect", "UICheckBoxGroup", "UITel", "UIWeek", "UIDecimal", "UICurrency", "UIRichText", "UISeparator", "UISpacer", "UIProgressBar", "UIActivityIndicator", "UIAudio", "UIVideo", "UIMap", "UIDocumentViewer", "UICameraPreview", "UIRange", "UIScrollView", "UIMultiListBox", "UIHidden", "UIAutoComplete", "UILookup", "UIIcon", "UICard", "UICarousel",
        "NotesHTTPRequest", "XPNotesHTTPRequest", "NotesSession", "NotesMail", "NotesStream", "NotesAgent", "NotesDXLImporter", "NotesDXLExporter", "NotesDatabase", "NotesDatabaseAccess", "NotesView", "NotesNoteCollection", "NotesDateTime", "NotesName", "NotesDocument", "NotesDocumentCollection", "NotesItem",
        "NotesRichTextItem", "NotesRichTextNavigator", "NotesRichTextParagraphStyle", "NotesRichTextRange", "NotesRichTextSection", "NotesRichTextStyle", "NotesRichTextTab", "NotesRichTextTable", "NotesRichTextDocLink",
        "NotesMIMEEntity", "NotesMIMEHeader",
        "NotesEmbeddedObject", "NotesColorObject",
        "NotesViewEntry",
        "SystemInventory", "SystemInventorySnapshot", "SystemInventorySystemInfo", "SystemInventoryCpuInfo",
        "SystemInventoryMemoryInfo", "SystemInventoryPhysicalDiskInfo", "SystemInventoryVolumeInfo",
        "SystemInventoryGraphicsAdapterInfo", "SystemInventoryNetworkAdapterInfo", "InstalledSoftwareInfo"
        ,"NetworkTools", "NetworkPingResult", "NetworkTraceHop", "NetworkDnsResult", "NetworkPortResult", "NetworkUdpResult", "NetworkHttpResult", "NetworkTlsResult", "NetworkInterfaceInfo", "NetworkEndpointInfo", "NetworkHostResult", "NetworkSubnetInfo", "NetworkTlsVersionResult", "NetworkCertificateResult", "NetworkHttpHeadersResult", "NetworkHttpSecurityHeadersResult", "NetworkRedirectResult", "NetworkBannerResult", "NetworkPortExposureInfo"
        ,"XPDBSQLite", "XPDbMySql", "XPDbMsSql", "XPDBMsSQL", "XPDbSupabase", "XPSupabaseDB", "XPHttpDbSupabase", "XPHttpDbDominoRest", "XPShellResult", "XPPathValue", "XPFileInfoValue"
    };

    // Generated Notes runtime names deliberately retain the public type's spelling.
    // One definition supplies class-method capability and native emission together.
    private static readonly IReadOnlyDictionary<string, string> NotesRuntimeTypes = new[]
    {
        "NotesMIMEEntity",
        "NotesMIMEHeader",
        "NotesEmbeddedObject",
        "NotesSession",
        "NotesDatabase",
        "NotesDocument",
        "NotesDocumentCollection",
        "NotesName",
        "NotesItem",
        "NotesDateTime",
        "NotesView",
        "NotesAgent",
        "NotesStream",
        "NotesMail",
        "NotesRichTextItem",
        "NotesRichTextNavigator",
        "NotesRichTextParagraphStyle",
        "NotesRichTextRange",
        "NotesRichTextSection",
        "NotesRichTextStyle",
        "NotesColorObject",
        "NotesRichTextTab",
        "NotesRichTextTable",
        "NotesRichTextDocLink",
        "NotesDatabaseAccess",
        "NotesNoteCollection",
        "NotesDXLImporter",
        "NotesDXLExporter",
        "NotesViewEntry",
        "NotesViewEntryCollection",
        "NotesViewNavigator",
        "NotesViewColumn",
        "NotesDBDirectory",
    }.ToDictionary(name => name,
        name => name.Equals("NotesDBDirectory", StringComparison.OrdinalIgnoreCase)
            ? "XPScriptNotesDbDirectory"
            : "XPScript" + name,
        StringComparer.OrdinalIgnoreCase);

    internal static string? NotesRuntimeType(string name) =>
        NotesRuntimeTypes.TryGetValue(name.Trim(), out var runtimeType) ? runtimeType : null;

    public static readonly IReadOnlyList<ObjectDefinition> Objects = BuildObjectDefinitions();

    /// <summary>
    /// Native object types whose values may cross an AST class-method
    /// parameter/result boundary. Keep this capability beside the object
    /// registry so adding a supported object does not require editing the
    /// compiler's class-method binder.
    /// </summary>
    public static readonly IReadOnlySet<string> ClassMethodNativeTypeNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "Archive", "ArchiveEntry",
        "SystemInventory", "SystemInventorySnapshot", "SystemInventorySystemInfo", "SystemInventoryCpuInfo",
        "SystemInventoryMemoryInfo", "SystemInventoryPhysicalDiskInfo", "SystemInventoryVolumeInfo",
        "SystemInventoryGraphicsAdapterInfo", "SystemInventoryNetworkAdapterInfo", "InstalledSoftwareInfo",
        "NetworkTools", "NetworkPingResult", "NetworkTraceHop", "NetworkDnsResult", "NetworkPortResult",
        "NetworkUdpResult", "NetworkHttpResult", "NetworkTlsResult", "NetworkInterfaceInfo", "NetworkEndpointInfo",
        "NetworkHostResult", "NetworkSubnetInfo", "NetworkTlsVersionResult", "NetworkCertificateResult",
        "NetworkHttpHeadersResult", "NetworkHttpSecurityHeadersResult", "NetworkRedirectResult", "NetworkBannerResult",
        "NetworkPortExposureInfo", "XPAttachmentCollection", "XPShellResult", "XPPathValue", "XPFileInfoValue",
        "XPHttpDbSupabase", "XPHttpDbDominoRest", "XPJsonSchema", "XPJsonValidationResult",
        "XPAi", "XPAiResponse", "XPAITool", "XPAIToolFunction", "XPAIToolCall",
        "XPJsonDocument", "XPJsonObject", "XPJsonArray", "XPJsonElement", "XPJsonNavigator", "NotesHTTPRequest",
        "XPWorksheet", "XPCell", "XPRange",
    }.Concat(NotesRuntimeTypes.Keys).ToHashSet(StringComparer.OrdinalIgnoreCase);

    internal static bool SupportsClassMethodNativeType(string? name) =>
        name is not null && ClassMethodNativeTypeNames.Contains(name);

    public static readonly IReadOnlySet<string> VariantTypeNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "XPJson", "XPJsonDocument", "XPJsonSchema", "XPJsonArray", "XPJsonObject"
    };

    public static readonly IReadOnlySet<string> CompatibilityNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "With", "GoSub", "Worker", "AfterWorker", "SkipLine", "ErrorHandler", "ErrorDone",
        "RetryHandler", "RetryDone", "ResumeTarget", "LabelHandler", "LabelDone",
        "ProviderError", "InvalidConnection", "System"
    };

    private static IReadOnlyList<ObjectDefinition> BuildObjectDefinitions()
    {
        var names = CompilerSymbolCatalog.All
            .Where(symbol => symbol.Kind.Equals("class", StringComparison.OrdinalIgnoreCase))
            .Select(symbol => symbol.Name)
            .Concat(NotesRuntimeTypes.Keys)
            .Concat(["XPImage"])
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(name => name, StringComparer.OrdinalIgnoreCase);

        return names
            .Select(name => AstObjectNames.Contains(name) || NotesRuntimeTypes.ContainsKey(name)
                ? new ObjectDefinition(name, CompilationRoute.Ast, null)
                : new ObjectDefinition(name, CompilationRoute.Unsupported, null))
            .ToArray();
    }

    public static bool UsesUnsupportedObject(string source, out ObjectDefinition? definition)
    {
        var syntax = new DeclarationParser(source).ParseCompilationUnit();
        return UsesUnsupportedObjectSyntax(syntax, out definition, out _);
    }

    public static bool UsesUnsupportedObjectSyntax(
        CompilationUnitSyntax syntax,
        out ObjectDefinition? definition,
        out TextSpan occurrence)
    {
        var firstIdentifierByName = new Dictionary<string, SyntaxToken>(StringComparer.OrdinalIgnoreCase);
        foreach (var token in AstRuntimeFeatureSupport.IdentifierTokensIncludingTopLevel(syntax)
                     .OrderBy(token => token.Span.Start))
            firstIdentifierByName.TryAdd(token.Text, token);

        foreach (var candidate in Objects.Where(item => item.Route != CompilationRoute.Ast))
        {
            if (firstIdentifierByName.TryGetValue(candidate.Name, out var token))
            {
                definition = candidate;
                occurrence = token.Span;
                return true;
            }
        }

        definition = null;
        occurrence = default;
        return false;
    }

    internal static string RemoveStringsAndComments(string source)
    {
        var result = new System.Text.StringBuilder(source.Length);
        var inString = false;
        var inComment = false;
        for (var i = 0; i < source.Length; i++)
        {
            var c = source[i];
            if (inComment)
            {
                if (c is '\r' or '\n')
                {
                    inComment = false;
                    result.Append(c);
                }
                else result.Append(' ');
                continue;
            }

            if (inString)
            {
                if (c == '"')
                {
                    if (i + 1 < source.Length && source[i + 1] == '"')
                    {
                        result.Append("  ");
                        i++;
                    }
                    else
                    {
                        inString = false;
                        result.Append(' ');
                    }
                }
                else if (c is '\r' or '\n')
                {
                    inString = false;
                    result.Append(c);
                }
                else result.Append(' ');
                continue;
            }

            if (c == '"')
            {
                inString = true;
                result.Append(' ');
            }
            else if (c == '\'')
            {
                inComment = true;
                result.Append(' ');
            }
            else result.Append(c);
        }
        return result.ToString();
    }
}
