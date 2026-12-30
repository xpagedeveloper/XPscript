using System.Diagnostics;
using System.Text.Json;
using System.Xml.Serialization;

namespace XPScript.Compiler;

public static class XPScriptCompilerCommandLine
{
    internal static CompileDiagnostic[] AddDebugDetails(CompilerException exception)
    {
        var diagnostics = exception.GeneratedDiagnostics.Count > 0
            ? exception.GeneratedDiagnostics.ToArray()
            : [new CompileDiagnostic { Description = exception.Message }];
        var debugDetails = exception.ToString();
        if (debugDetails.Length > 256 * 1024)
            debugDetails = debugDetails[..(256 * 1024)] + Environment.NewLine + "[debug details truncated]";

        foreach (var diagnostic in diagnostics)
        {
            diagnostic.Properties ??= [];
            diagnostic.Properties.RemoveAll(property => property.Name.Equals("debugDetails", StringComparison.OrdinalIgnoreCase));
            diagnostic.Properties.Add(new CompileDiagnosticProperty { Name = "debugDetails", Value = debugDetails });
        }
        return diagnostics;
    }

    private static CompilerException RemovedSourcePreprocessorFailure(string option) =>
        new($"The source preprocessor option has been removed. Edit the XPScript source directly.",
            CompilerDiagnosticCodes.SourceTransformRemoved,
            "configuration",
            [new CompileDiagnostic
            {
                DiagnosticCode = CompilerDiagnosticCodes.SourceTransformRemoved,
                Category = "configuration",
                Description = "The source preprocessor option has been removed. Edit the XPScript source directly.",
                Properties = [new CompileDiagnosticProperty { Name = "option", Value = option }]
            }]);

    private static int progressLineWidth;

    public static async Task<int> RunAsync(string[] args)
    {
        if (args.Length == 0 || args[0] is "--help" or "-h")
        {
            WriteHelp("xpscript compile", "xpscript run");
            return 0;
        }

        if (args.Length > 1 && args[1] is "--help" or "-h" &&
            args[0] is "compile" or "ast-compile" or "run" or "ast-run" or "validate")
        {
            WriteHelp("xpscript compile", "xpscript run");
            return 0;
        }

        try
        {
            if (args[0].Equals("run", StringComparison.OrdinalIgnoreCase))
                return await AstRunAsync(args[1..]).ConfigureAwait(false);

            if (args[0].Equals("compile", StringComparison.OrdinalIgnoreCase))
                return await CompileAsync(args[1..]).ConfigureAwait(false);

            if (args[0].Equals("ast-compile", StringComparison.OrdinalIgnoreCase))
                return await AstCompileAsync(args[1..]).ConfigureAwait(false);
            if (args[0].Equals("ast-run", StringComparison.OrdinalIgnoreCase))
                return await AstRunAsync(args[1..]).ConfigureAwait(false);

            if (args[0].Equals("validate", StringComparison.OrdinalIgnoreCase))
                return await ValidateAsync(args[1..]).ConfigureAwait(false);
        }
        catch (CompilerException exception)
        {
            var resultFormat = args.LastOrDefault(argument => argument.Equals("json", StringComparison.OrdinalIgnoreCase) ||
                argument.Equals("xml", StringComparison.OrdinalIgnoreCase))?.ToLowerInvariant() ?? "text";
            if (resultFormat is "json" or "xml")
            {
                var diagnostics = args.Any(argument => argument.Equals("--debug", StringComparison.OrdinalIgnoreCase))
                    ? AddDebugDetails(exception)
                    : exception.GeneratedDiagnostics.Count > 0
                        ? exception.GeneratedDiagnostics.ToArray()
                        : [new CompileDiagnostic { Description = exception.Message, DiagnosticCode = exception.DiagnosticCode, Category = exception.Category }];
                WriteResult(CompileResult.Error(diagnostics).WithOperation(args[0]), resultFormat);
            }
            else if (exception.GeneratedDiagnostics.Count > 0)
            {
                foreach (var diagnostic in exception.GeneratedDiagnostics)
                    Console.Error.WriteLine($"{diagnostic.File}:{diagnostic.Line}:{diagnostic.Position}: {diagnostic.DiagnosticCode}: {diagnostic.Description}");
            }
            else
            {
                Console.Error.WriteLine(exception.DiagnosticCode is { Length: > 0 } code ? $"{code}: {exception.Message}" : exception.Message);
            }
            return 2;
        }

        if (args[0].Equals("explain", StringComparison.OrdinalIgnoreCase))
            return Explain(args[1..]);

        if (args[0].Equals("describe", StringComparison.OrdinalIgnoreCase))
            return Describe(args[1..]);

        if (args[0].Equals("symbols", StringComparison.OrdinalIgnoreCase))
            return Symbols(args[1..]);

        if (args[0].Equals("mcp", StringComparison.OrdinalIgnoreCase))
            return args.Length > 1 && args[1].Equals("install", StringComparison.OrdinalIgnoreCase)
                ? await CompilerMcpInstaller.RunAsync(args[2..]).ConfigureAwait(false)
                : await CompilerMcpServer.RunAsync(args[1..]).ConfigureAwait(false);

        if (args[0].Equals("daemon", StringComparison.OrdinalIgnoreCase))
        {
            if (args.Length > 1 && args[1].Equals("status", StringComparison.OrdinalIgnoreCase))
                return await CompilerDaemonClient.StatusAsync().ConfigureAwait(false);
            if (args.Length > 1 && args[1].Equals("quit", StringComparison.OrdinalIgnoreCase))
                return await CompilerDaemonClient.QuitAsync().ConfigureAwait(false);
            if (args.Length > 1 && args[1].Equals("restart", StringComparison.OrdinalIgnoreCase))
                return await CompilerDaemonClient.RestartAsync().ConfigureAwait(false);
            return await CompilerDaemonServer.RunAsync(args[1..]).ConfigureAwait(false);
        }

        if (args[0].EndsWith(".xps", StringComparison.OrdinalIgnoreCase))
        {
            try { return await CompileAsync(args).ConfigureAwait(false); }
            catch (CompilerException exception)
            {
                Console.Error.WriteLine(exception.DiagnosticCode is { Length: > 0 } code ? $"{code}: {exception.Message}" : exception.Message);
                return 2;
            }
        }

        Console.Error.WriteLine($"Unknown command: {args[0]}");
        return 2;
    }

    public static int Describe(string[] args)
    {
        var resultFormat = "text";
        try
        {
            if (args.Length == 0) throw new ArgumentException("describe requires an XPScript symbol.");
            var name = args[0];
            for (var i = 1; i < args.Length; i++)
            {
                if (args[i].Equals("--result-format", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length) resultFormat = args[++i].ToLowerInvariant();
                else throw new ArgumentException($"Unknown argument: {args[i]}");
            }
            if (resultFormat is not ("text" or "json")) throw new ArgumentException("describe --result-format must be text or json.");
            var definition = CompilerSymbolCatalog.Find(name);
            if (definition is null) { Console.Error.WriteLine($"Unknown XPScript symbol: {name}"); return 2; }
            if (resultFormat == "json") Console.WriteLine(JsonSerializer.Serialize(definition, new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, WriteIndented = true }));
            else
            {
                Console.WriteLine(definition.Signature);
                Console.WriteLine($"kind: {definition.Kind}");
                Console.WriteLine($"documentationId: {definition.DocumentationId}");
                if (definition.AllowedTargets.Count > 0) Console.WriteLine("allowedTargets: " + string.Join(", ", definition.AllowedTargets));
                if (definition.Deprecated) Console.WriteLine("deprecated: true");
            }
            return 0;
        }
        catch (Exception ex) { Console.Error.WriteLine(ex.Message); return 1; }
    }

    public static int Symbols(string[] args)
    {
        var resultFormat = "text";
        var query = "";
        try
        {
            for (var i = 0; i < args.Length; i++)
            {
                if (args[i].Equals("--search", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length) query = args[++i];
                else if (args[i].Equals("--result-format", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length) resultFormat = args[++i].ToLowerInvariant();
                else throw new ArgumentException($"Unknown argument: {args[i]}");
            }
            if (resultFormat is not ("text" or "json")) throw new ArgumentException("symbols --result-format must be text or json.");
            var definitions = CompilerSymbolCatalog.Search(query);
            if (resultFormat == "json") Console.WriteLine(JsonSerializer.Serialize(definitions, new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, WriteIndented = true }));
            else foreach (var definition in definitions) Console.WriteLine(definition.Signature);
            return 0;
        }
        catch (Exception ex) { Console.Error.WriteLine(ex.Message); return 1; }
    }

    public static int Explain(string[] args)
    {
        var resultFormat = "text";
        try
        {
            if (args.Length == 0)
            {
                Console.Error.WriteLine("explain requires an XPS diagnostic code.");
                return 1;
            }

            var code = args[0];
            for (var i = 1; i < args.Length; i++)
            {
                if (args[i].Equals("--result-format", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                    resultFormat = args[++i].ToLowerInvariant();
                else
                    throw new ArgumentException($"Unknown argument: {args[i]}");
            }

            if (resultFormat is not ("text" or "json"))
                throw new ArgumentException("explain --result-format must be text or json.");

            var definition = CompilerDiagnosticCatalog.Find(code);
            if (definition is null)
            {
                Console.Error.WriteLine($"Unknown XPScript diagnostic code: {code}");
                return 2;
            }

            if (resultFormat == "json")
            {
                Console.WriteLine(JsonSerializer.Serialize(definition, new JsonSerializerOptions
                {
                    PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
                    WriteIndented = true
                }));
            }
            else
            {
                Console.WriteLine($"{definition.DiagnosticCode}: {definition.Explanation}");
                Console.WriteLine($"category: {definition.Category}");
                Console.WriteLine($"severity: {definition.Severity}");
                Console.WriteLine($"documentationId: {definition.DocumentationId}");
                if (definition.Properties.Count > 0)
                    Console.WriteLine("properties: " + string.Join(", ", definition.Properties));
            }

            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex.Message);
            return 1;
        }
    }

    public static async Task<int> CompileAsync(string[] args)
    {
        if (args.Length == 0)
        {
            WriteResult(CompileResult.Error([new CompileDiagnostic { Description = "compile requires an .xps source file." }]), "text");
            return 1;
        }

        var sourcePath = Path.GetFullPath(args[0]);
        string? outputPath = null;
        var selfContained = false;
        var singleFile = true;
        var resultFormat = "text";
        var runtimeIdentifier = CompilerDriver.CurrentRuntimeIdentifier();
        string? destination = null;
        string? target = null;
        string? targetFramework = null;
        var restricted = false;
        var debug = false;
        var info = false;
        ApplicationSecurityMode? securityMode = null;
        var embedAssets = false;
        var xamlMcp = false;
        var sourceRoots = new List<string>();
        static bool Is(string value, string expected) => value.Equals(expected, StringComparison.OrdinalIgnoreCase);

        try
        {
            for (var i = 1; i < args.Length; i++)
            {
                if ((Is(args[i], "-o") || Is(args[i], "--output")) && i + 1 < args.Length)
                    outputPath = Path.GetFullPath(args[++i]);
                else if ((Is(args[i], "--rid") || Is(args[i], "--platform")) && i + 1 < args.Length)
                {
                    var option = args[i];
                    var platform = args[++i].ToLowerInvariant();
                    if (option.Equals("--platform", StringComparison.OrdinalIgnoreCase) && platform.Equals("maui-windows", StringComparison.OrdinalIgnoreCase)) destination = platform;
                    else runtimeIdentifier = platform;
                }
                else if (args[i].StartsWith("--runtime=", StringComparison.OrdinalIgnoreCase))
                    selfContained = ParseBooleanCompileOption("--runtime", args[i]["--runtime=".Length..]);
                else if (Is(args[i], "--runtime") && i + 1 < args.Length)
                    selfContained = ParseBooleanCompileOption("--runtime", args[++i]);
                else if (args[i].StartsWith("--single-file=", StringComparison.OrdinalIgnoreCase))
                {
                    singleFile = ParseBooleanCompileOption("--single-file", args[i]["--single-file=".Length..]);
                }
                else if (Is(args[i], "--single-file") && i + 1 < args.Length)
                {
                    singleFile = ParseBooleanCompileOption("--single-file", args[++i]);
                }
                else if (args[i].StartsWith("--singlefile=", StringComparison.OrdinalIgnoreCase))
                {
                    singleFile = ParseBooleanCompileOption("--singlefile", args[i]["--singlefile=".Length..]);
                }
                else if (Is(args[i], "--singlefile") && i + 1 < args.Length)
                {
                    singleFile = ParseBooleanCompileOption("--singlefile", args[++i]);
                }
                else if (Is(args[i], "--target") && i + 1 < args.Length)
                    target = args[++i].ToLowerInvariant();
                else if (Is(args[i], "--target-framework") && i + 1 < args.Length)
                    targetFramework = args[++i];
                else if (Is(args[i], "--result-format") && i + 1 < args.Length)
                    resultFormat = args[++i].ToLowerInvariant();
                else if (Is(args[i], "--restricted"))
                    restricted = true;
                else if (Is(args[i], "--debug"))
                    debug = true;
                else if (Is(args[i], "--info"))
                    info = true;
                else if (args[i].StartsWith("--security=", StringComparison.OrdinalIgnoreCase))
                    securityMode = ApplicationSecurityModeContext.Parse(args[i]["--security=".Length..]);
                else if (Is(args[i], "--security") && i + 1 < args.Length)
                    securityMode = ApplicationSecurityModeContext.Parse(args[++i]);
                else if (Is(args[i], "--embed-assets"))
                    embedAssets = true;
                else if (Is(args[i], "--XAML_MCP"))
                    xamlMcp = true;
                else if (Is(args[i], "--source-root") && i + 1 < args.Length)
                {
                    restricted = true;
                    sourceRoots.Add(Path.GetFullPath(args[++i]));
                }
                else if (Is(args[i], "--preprocessor"))
                    throw RemovedSourcePreprocessorFailure("--preprocessor");
                else
                    throw new ArgumentException($"Unknown argument: {args[i]}");
            }

            if (resultFormat is not ("text" or "json" or "xml"))
                throw new ArgumentException("--result-format must be text, json, or xml.");
            targetFramework = DotNetVersionSelection.NormalizeTargetFramework(targetFramework);
            _ = DotNetVersionSelection.SelectSdk(targetFramework);
            Environment.SetEnvironmentVariable("XPSCRIPT_TARGET_FRAMEWORK", targetFramework);
            Environment.SetEnvironmentVariable("XPSCRIPT_XAML_MCP", xamlMcp ? "1" : "0");
            if (target is not null && target is not ("desktop" or "console" or "webiis"))
                throw new ArgumentException("--target must be desktop, console, or webiis.");
            if (destination is not null && !destination.Equals("maui-windows", StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException($"Unsupported compile destination '{destination}'. Supported destinations are maui-windows.");
            if (destination is not null && target is not null && !target.Equals("desktop", StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("--platform maui-windows cannot be combined with a non-desktop --target.");
            if (target == "webiis" && embedAssets)
                throw new ArgumentException("--embed-assets is supported for desktop executable compilation. Web and browser-WASM assets are packaged as application assets.");

            var effectiveSecurityMode = securityMode ?? ((info || debug) ? ApplicationSecurityMode.Warn : ApplicationSecurityMode.Off);
            using var securityScope = ApplicationSecurityModeContext.Push(effectiveSecurityMode);
            using var diagnosticMode = CompilerDiagnosticMode.Push(debug, info);
            using var publishLayoutScope = CompilePublishLayoutContext.Push(singleFile, selfContained);
            var timer = Stopwatch.StartNew();
            var sourceName = Path.GetFileName(sourcePath);
            WriteProgress($"Started to compile {sourceName}");

            if (target == "webiis")
            {
                var targetResult = await WaitWithProgressAsync(
                    WebIisPackageTarget.BuildAsync(sourcePath, outputPath, selfContained, resultFormat),
                    timer,
                    $"Compiling {sourceName} as WebIIS package").ConfigureAwait(false);
                CompleteProgress(targetResult.Success
                    ? $"Compiled {sourceName} in {timer.Elapsed.TotalSeconds:F1}s"
                    : $"Compilation failed for {sourceName} after {timer.Elapsed.TotalSeconds:F1}s");
                WriteResult(targetResult, resultFormat);
                return targetResult.Success ? 0 : 2;
            }

            if (restricted && sourceRoots.Count == 0)
                sourceRoots.Add(Path.GetDirectoryName(sourcePath) ?? Environment.CurrentDirectory);

            var fileName = Path.GetFileNameWithoutExtension(sourcePath);
            var defaultExtension = runtimeIdentifier.StartsWith("win-", StringComparison.OrdinalIgnoreCase) ? ".exe" : "";
            outputPath ??= Path.Combine(Path.GetDirectoryName(sourcePath)!, fileName + defaultExtension);

            var usesUiFormAssets = UIFormAppAssets.UsesUIForm(sourcePath);
            if (usesUiFormAssets)
                UIFormAppAssets.EnsureAssetsDirectory(sourcePath);

            // UIForm applications use external assets by default. Only the
            // explicit --embed-assets option switches to embedded materialization.
            var effectiveEmbedAssets = embedAssets;
            using var assetScope = UIFormAssetCompileContext.Push(effectiveEmbedAssets);
            using var includeScope = restricted ? IncludeSecurityContext.Push(sourceRoots) : null;
            var compiler = new CompilerDriver();
            var mode = $"single-file={singleFile.ToString().ToLowerInvariant()}, runtime={selfContained.ToString().ToLowerInvariant()}";
            var result = destination is null
                ? await WaitWithProgressAsync(
                    compiler.CompileWithResultAsync(sourcePath, outputPath, selfContained, runtimeIdentifier, embedAssets, debug),
                    timer,
                    $"Compiling {sourceName} [{runtimeIdentifier}, {mode}]").ConfigureAwait(false)
                : await WaitWithProgressAsync(
                    CompileMauiDestinationResultAsync(sourcePath, outputPath, runtimeIdentifier, securityMode ?? ApplicationSecurityMode.Off, restricted, sourceRoots, embedAssets, destination),
                    timer,
                    $"Compiling {sourceName} [{destination}, {mode}]").ConfigureAwait(false);
            if (result.Success && !effectiveEmbedAssets && usesUiFormAssets)
                UIFormAppAssets.PublishExternalAssets(sourcePath, outputPath);
            CompleteProgress(result.Success
                ? $"Compiled {sourceName} in {timer.Elapsed.TotalSeconds:F1}s"
                : $"Compilation failed for {sourceName} after {timer.Elapsed.TotalSeconds:F1}s");
            if (result.Success && (info || debug))
                WriteArtifactSize(result.Output ?? outputPath);
            WriteResult(result, resultFormat);
            return result.Success ? 0 : 2;
        }
        catch (Exception ex)
        {
            CompleteProgress("Compilation failed");
            var result = CompileResult.Error([CompilerDriver.CreateFailureDiagnosticForCommand(ex, sourcePath, "compile")]);
            WriteResult(result, resultFormat is "json" or "xml" ? resultFormat : "text");
            return 1;
        }
    }

    public static async Task<int> AstCompileAsync(string[] args)
    {
        if (args.Length == 0)
        {
            Console.Error.WriteLine("ast-compile requires an .xps source file.");
            return 1;
        }

        var sourcePath = Path.GetFullPath(args[0]);
        var outputDirectory = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(sourcePath)!, "ast-output"));
        string? target = null;
        string? destination = null;
        string? targetFramework = null;
        var debug = false;
        var info = false;
        var resultFormat = "text";
        string? runtimeIdentifier = null;
        var selfContained = false;
        var singleFile = true;
        var singleFileSpecified = false;
        var restricted = false;
        ApplicationSecurityMode? securityMode = null;
        var sourceRoots = new List<string>();
        var embedAssets = false;
        var xamlMcp = false;
        // Match the legacy CLI contract: option names are case-insensitive while
        // their values and paths retain their original spelling.
        static bool Is(string value, string expected) => value.Equals(expected, StringComparison.OrdinalIgnoreCase);
        for (var i = 1; i < args.Length; i++)
        {
            if ((Is(args[i], "-o") || Is(args[i], "--output")) && i + 1 < args.Length)
                outputDirectory = Path.GetFullPath(args[++i]);
            else if (Is(args[i], "--debug"))
                debug = true;
            else if (Is(args[i], "--info"))
                info = true;
            else if (Is(args[i], "--target") && i + 1 < args.Length)
                target = args[++i].ToLowerInvariant();
            else if (Is(args[i], "--target-framework") && i + 1 < args.Length)
                targetFramework = args[++i];
            else if ((Is(args[i], "--rid") || Is(args[i], "--platform")) && i + 1 < args.Length)
            {
                var option = args[i];
                var platformValue = args[++i].ToLowerInvariant();
                if (option.Equals("--platform", StringComparison.OrdinalIgnoreCase) && platformValue.Equals("maui-windows", StringComparison.OrdinalIgnoreCase))
                    destination = platformValue;
                else
                    runtimeIdentifier = platformValue;
            }
            else if (args[i].StartsWith("--runtime=", StringComparison.OrdinalIgnoreCase))
                selfContained = ParseBooleanCompileOption("--runtime", args[i]["--runtime=".Length..]);
            else if (Is(args[i], "--runtime") && i + 1 < args.Length)
                selfContained = ParseBooleanCompileOption("--runtime", args[++i]);
            else if (args[i].StartsWith("--single-file=", StringComparison.OrdinalIgnoreCase))
            {
                singleFileSpecified = true;
                singleFile = ParseBooleanCompileOption("--single-file", args[i]["--single-file=".Length..]);
            }
            else if (Is(args[i], "--single-file") && i + 1 < args.Length)
            {
                singleFileSpecified = true;
                singleFile = ParseBooleanCompileOption("--single-file", args[++i]);
            }
            else if (args[i].StartsWith("--singlefile=", StringComparison.OrdinalIgnoreCase))
            {
                singleFileSpecified = true;
                singleFile = ParseBooleanCompileOption("--singlefile", args[i]["--singlefile=".Length..]);
            }
            else if (Is(args[i], "--singlefile") && i + 1 < args.Length)
            {
                singleFileSpecified = true;
                singleFile = ParseBooleanCompileOption("--singlefile", args[++i]);
            }
            else if (Is(args[i], "--restricted"))
                restricted = true;
            else if (args[i].StartsWith("--security=", StringComparison.OrdinalIgnoreCase))
                securityMode = ApplicationSecurityModeContext.Parse(args[i]["--security=".Length..]);
            else if (Is(args[i], "--security") && i + 1 < args.Length)
                securityMode = ApplicationSecurityModeContext.Parse(args[++i]);
            else if (Is(args[i], "--source-root") && i + 1 < args.Length)
            {
                restricted = true;
                sourceRoots.Add(Path.GetFullPath(args[++i]));
            }
            else if (Is(args[i], "--preprocessor"))
                throw RemovedSourcePreprocessorFailure("--preprocessor");
            else if (Is(args[i], "--embed-assets"))
                embedAssets = true;
            else if (Is(args[i], "--XAML_MCP"))
                xamlMcp = true;
            else if (Is(args[i], "--result-format") && i + 1 < args.Length)
                resultFormat = args[++i].ToLowerInvariant();
            else
                throw new ArgumentException($"Unknown argument: {args[i]}");
        }

        try
        {
            targetFramework = DotNetVersionSelection.NormalizeTargetFramework(targetFramework);
            _ = DotNetVersionSelection.SelectSdk(targetFramework);
            Environment.SetEnvironmentVariable("XPSCRIPT_TARGET_FRAMEWORK", targetFramework);
            Environment.SetEnvironmentVariable("XPSCRIPT_XAML_MCP", xamlMcp ? "1" : "0");
            // Keep the established framework-dependent AST layout by default. When
            // either publish switch explicitly requests a non-default layout, pass
            // that choice into the generated-project backend.
            if (resultFormat is not ("text" or "json" or "xml"))
                throw new ArgumentException("--result-format must be text, json, or xml.");
            if (target is not null && !target.Equals("desktop", StringComparison.OrdinalIgnoreCase) &&
                !target.Equals("console", StringComparison.OrdinalIgnoreCase) &&
                !target.Equals("webiis", StringComparison.OrdinalIgnoreCase))
            {
                throw new ArgumentException($"Unsupported AST target '{target}'. Supported AST targets are desktop, console, and webiis.");
            }
            if (destination is not null && !destination.Equals("maui-windows", StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException($"Unsupported compile destination '{destination}'. Supported destinations are maui-windows.");
            if (destination is null && runtimeIdentifier is not null && !CompilerDriver.IsSupportedRuntime(runtimeIdentifier))
                throw new ArgumentException("Unsupported runtime identifier '" + runtimeIdentifier + "'.");
            using var securityScope = ApplicationSecurityModeContext.Push(
                securityMode ?? ((info || debug) ? ApplicationSecurityMode.Warn : ApplicationSecurityMode.Off));
            using var diagnosticMode = CompilerDiagnosticMode.Push(debug, info);
            using var publishLayoutScope = selfContained || !singleFile || (singleFileSpecified && singleFile)
                ? CompilePublishLayoutContext.Push(singleFile, selfContained)
                : null;
            if (string.Equals(target, "webiis", StringComparison.OrdinalIgnoreCase))
            {
                var package = await WebIisPackageTarget.BuildAsync(sourcePath, outputDirectory, selfContained, resultFormat).ConfigureAwait(false);
                var webResult = package.WithOperation("ast-compile").WithContext(sourcePath, runtimeIdentifier);
                if (resultFormat == "text")
                    Console.WriteLine($"AST webiis package succeeded: {package.Output}");
                else
                    WriteResult(webResult, resultFormat);
                return package.Success ? 0 : 2;
            }
            var assemblyPath = await AstCompiler.CompileAsync(sourcePath, outputDirectory, runtimeIdentifier,
                securityMode ?? ApplicationSecurityMode.Off, restricted, sourceRoots, embedAssets,
                destination: destination).ConfigureAwait(false);
            var result = CompileResult.Ok(assemblyPath)
                .WithOperation("ast-compile")
                .WithContext(sourcePath, runtimeIdentifier);
            if (resultFormat == "text")
                Console.WriteLine($"AST compilation succeeded: {assemblyPath}");
            else
                WriteResult(result, resultFormat);
            return 0;
        }
        catch (CompilerException ex)
        {
            if (resultFormat is "json" or "xml")
            {
                var diagnostics = debug
                    ? AddDebugDetails(ex)
                    : ex.GeneratedDiagnostics.Count > 0
                        ? ex.GeneratedDiagnostics.ToArray()
                        : [new CompileDiagnostic { Description = ex.Message }];
                var result = CompileResult.Error(diagnostics)
                    .WithOperation("ast-compile")
                    .WithContext(sourcePath, runtimeIdentifier);
                WriteResult(result, resultFormat);
                return 2;
            }
            if (ex.GeneratedDiagnostics.Count == 0)
            {
                var message = ex.Message;
                var containsBackendDetail = message.Contains(".NET", StringComparison.OrdinalIgnoreCase) ||
                    message.Contains("dotnet", StringComparison.OrdinalIgnoreCase) ||
                    message.Contains("Roslyn", StringComparison.OrdinalIgnoreCase);
                Console.Error.WriteLine(!debug && containsBackendDetail
                    ? "Compilation failed. Run with --debug for technical diagnostics."
                    : message);
            }
            else
                foreach (var diagnostic in ex.GeneratedDiagnostics)
                    Console.Error.WriteLine($"{diagnostic.File}:{diagnostic.Line}:{diagnostic.Position}: {diagnostic.DiagnosticCode}: {diagnostic.Description}");
            return 2;
        }
        catch (Exception ex)
        {
            var failure = CompilerDriver.CreateFailureDiagnosticForCommand(ex, sourcePath, "compile", debug);
            if (resultFormat is "json" or "xml")
            {
                var result = CompileResult.Error([failure])
                    .WithOperation("ast-compile")
                    .WithContext(sourcePath, runtimeIdentifier);
                WriteResult(result, resultFormat);
                return 1;
            }
            Console.Error.WriteLine(failure.Description);
            return 1;
        }
    }

    private static async Task<int> AstRunAsync(string[] args)
    {
        if (args.Length == 0)
        {
            Console.Error.WriteLine("ast-run requires an .xps source file.");
            return 1;
        }

        string? sourceArgument = null;
        var runtimeIdentifier = CompilerDriver.CurrentRuntimeIdentifier();
        string? destination = null;
        var debug = false;
        var info = false;
        var resultFormat = "text";
        string? targetFramework = null;
        var restricted = false;
        var scriptArgs = new List<string>();
        var sourceRoots = new List<string>();
        ApplicationSecurityMode? securityMode = null;

        try
        {
            for (var i = 0; i < args.Length; i++)
            {
                var value = args[i];
                if (value.Equals("--args", StringComparison.OrdinalIgnoreCase))
                {
                    if (++i >= args.Length) throw new ArgumentException("--Args requires one quoted argument string.");
                    scriptArgs.AddRange(SplitRunArguments(args[i]));
                }
                else if (value.Equals("--debug", StringComparison.OrdinalIgnoreCase)) debug = true;
                else if (value.Equals("--info", StringComparison.OrdinalIgnoreCase)) info = true;
                else if (value.Equals("--target-framework", StringComparison.OrdinalIgnoreCase))
                {
                    if (++i >= args.Length) throw new ArgumentException("--target-framework requires a .NET major version, for example 10 or 11.");
                    targetFramework = args[i];
                }
                else if (value.Equals("--no-daemon", StringComparison.OrdinalIgnoreCase)) { }
                else if (value.Equals("--result-format", StringComparison.OrdinalIgnoreCase))
                {
                    if (++i >= args.Length) throw new ArgumentException("--result-format requires text, json, or xml.");
                    resultFormat = args[i].ToLowerInvariant();
                    if (resultFormat is not ("text" or "json" or "xml"))
                        throw new ArgumentException("--result-format must be text, json, or xml.");
                }
                else if (value.Equals("--restricted", StringComparison.OrdinalIgnoreCase)) restricted = true;
                else if (value.Equals("--rid", StringComparison.OrdinalIgnoreCase) || value.Equals("--platform", StringComparison.OrdinalIgnoreCase))
                {
                    if (++i >= args.Length) throw new ArgumentException(value + " requires a runtime identifier.");
                    var platformValue = args[i].ToLowerInvariant();
                    if (value.Equals("--platform", StringComparison.OrdinalIgnoreCase) && platformValue.Equals("maui-windows", StringComparison.OrdinalIgnoreCase))
                        destination = platformValue;
                    else
                        runtimeIdentifier = platformValue;
                }
                else if (value.StartsWith("--security=", StringComparison.OrdinalIgnoreCase))
                    securityMode = ApplicationSecurityModeContext.Parse(value["--security=".Length..]);
                else if (value.Equals("--security", StringComparison.OrdinalIgnoreCase))
                {
                    if (++i >= args.Length) throw new ArgumentException("--security requires off, warn, or strict.");
                    securityMode = ApplicationSecurityModeContext.Parse(args[i]);
                }
                else if (value.Equals("--source-root", StringComparison.OrdinalIgnoreCase))
                {
                    if (++i >= args.Length) throw new ArgumentException("--source-root requires a directory path.");
                    restricted = true;
                    sourceRoots.Add(Path.GetFullPath(args[i]));
                }
                else if (value.Equals("--preprocessor", StringComparison.OrdinalIgnoreCase))
                    throw RemovedSourcePreprocessorFailure("--preprocessor");
                else if (!value.StartsWith("--", StringComparison.Ordinal) && sourceArgument is null)
                    sourceArgument = value;
                else
                    throw new ArgumentException("Unexpected ast-run argument: " + value);
            }

            if (sourceArgument is null) throw new ArgumentException("ast-run requires an .xps source file.");
            var sourcePath = Path.GetFullPath(sourceArgument);
            if (!File.Exists(sourcePath))
            {
                WriteResult(CompileResult.Error([new CompileDiagnostic { File = Path.GetFileName(sourcePath), Description = "Source file not found." }]).WithOperation("ast-run"), resultFormat);
                return 2;
            }
            if (!Path.GetExtension(sourcePath).Equals(".xps", StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("XPScript source files must use the .xps extension.");

            targetFramework = DotNetVersionSelection.NormalizeTargetFramework(targetFramework);
            _ = DotNetVersionSelection.SelectSdk(targetFramework);
            DotNetVersionSelection.RequireRuntime(targetFramework);
            Environment.SetEnvironmentVariable("XPSCRIPT_TARGET_FRAMEWORK", targetFramework);

            var sourceDirectory = Path.GetDirectoryName(sourcePath) ?? Environment.CurrentDirectory;
            if (UIFormAppAssets.UsesUIForm(sourcePath))
                UIFormAppAssets.EnsureAssetsDirectory(sourcePath);
            if (restricted && sourceRoots.Count == 0) sourceRoots.Add(sourceDirectory);
            using var securityScope = ApplicationSecurityModeContext.Push(securityMode ?? ((info || debug) ? ApplicationSecurityMode.Warn : ApplicationSecurityMode.Off));
            using var diagnosticMode = CompilerDiagnosticMode.Push(debug, info);
            if (destination is null && !runtimeIdentifier.Equals(CompilerDriver.CurrentRuntimeIdentifier(), StringComparison.OrdinalIgnoreCase))
                throw new PlatformNotSupportedException("Direct AST execution can run only the current runtime target '" + CompilerDriver.CurrentRuntimeIdentifier() + "'.");

            var outputDirectory = CompilerPathSecurity.CreateOwnedTemporaryDirectory("ast-run-");
            var navigationPath = Path.Combine(outputDirectory, "navigation.json");
            try
            {
                using var includeScope = restricted ? IncludeSecurityContext.Push(sourceRoots) : null;
                if (info) WriteProgress($"Started to compile {Path.GetFileName(sourcePath)}");
                var assemblyPath = await AstCompiler.CompileAsync(sourcePath, outputDirectory, runtimeIdentifier,
                    securityMode ?? ApplicationSecurityMode.Off, restricted, sourceRoots,
                    destination: destination).ConfigureAwait(false);
                if (info) WriteProgressLine($"Compiled {Path.GetFileName(sourcePath)}");
                var startInfo = new ProcessStartInfo
                {
                    FileName = Path.GetExtension(assemblyPath).Equals(".dll", StringComparison.OrdinalIgnoreCase) ? CompilerToolResolver.ResolveDotnetHost() : assemblyPath,
                    UseShellExecute = false,
                    WorkingDirectory = sourceDirectory
                };
                startInfo.Environment["XPSCRIPT_NAVIGATION_FILE"] = navigationPath;
                if (Path.GetExtension(assemblyPath).Equals(".dll", StringComparison.OrdinalIgnoreCase)) startInfo.ArgumentList.Add(assemblyPath);
                foreach (var argument in scriptArgs) startInfo.ArgumentList.Add(argument);
                using var process = Process.Start(startInfo) ?? throw new InvalidOperationException("Unable to start the AST-compiled XPScript program.");
                await process.WaitForExitAsync().ConfigureAwait(false);
                return process.ExitCode;
            }
            finally
            {
                try { Directory.Delete(outputDirectory, true); } catch { }
            }
        }
        catch (Exception ex)
        {
            var failure = CompilerDriver.CreateFailureDiagnosticForCommand(ex, sourceArgument ?? "", "run");
            if (resultFormat is "json" or "xml")
            {
                WriteResult(CompileResult.Error([failure]).WithOperation("ast-run"), resultFormat);
            }
            else
                Console.Error.WriteLine(failure.Description);
            return 1;
        }
    }

    public static async Task<int> ValidateAsync(string[] args)
    {
        const int MaxStdinSourceChars = 16 * 1024 * 1024;
        var resultFormat = "text";
        var debug = false;
        string? stdinRoot = null;
        string? failurePath = null;
        try
        {
            var useStdin = args.Any(x => x.Equals("--stdin", StringComparison.OrdinalIgnoreCase));
            string? virtualFileName = null;
            string? sourceArgument = null;
            var runtimeIdentifier = CompilerDriver.CurrentRuntimeIdentifier();

            for (var i = 0; i < args.Length; i++)
            {
                if (args[i].Equals("--stdin", StringComparison.OrdinalIgnoreCase))
                    continue;
                if (args[i].Equals("--filename", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                    virtualFileName = args[++i];
                else if ((args[i].Equals("--rid", StringComparison.OrdinalIgnoreCase) || args[i].Equals("--platform", StringComparison.OrdinalIgnoreCase)) && i + 1 < args.Length)
                {
                    var option = args[i];
                    var platform = args[++i].ToLowerInvariant();
                    if (option.Equals("--platform", StringComparison.OrdinalIgnoreCase) && platform.Equals("maui-windows", StringComparison.OrdinalIgnoreCase))
                        throw new ArgumentException("validate does not build MAUI destinations. Use compile or ast-compile with --platform maui-windows.");
                    runtimeIdentifier = platform;
                }
                else if (args[i].Equals("--result-format", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                    resultFormat = args[++i].ToLowerInvariant();
                else if (args[i].Equals("--debug", StringComparison.OrdinalIgnoreCase))
                    debug = true;
                else if (!args[i].StartsWith("--", StringComparison.Ordinal) && sourceArgument is null)
                    sourceArgument = args[i];
                else
                    throw new ArgumentException($"Unknown argument: {args[i]}");
            }

            if (resultFormat is not ("text" or "json" or "xml"))
                throw new ArgumentException("--result-format must be text, json, or xml.");

            string sourcePath;
            if (useStdin)
            {
                if (sourceArgument is not null)
                    throw new ArgumentException("validate --stdin cannot also specify a source file.");
                virtualFileName ??= "stdin.xps";
                if (!Path.GetFileName(virtualFileName).Equals(virtualFileName, StringComparison.Ordinal) ||
                    !Path.GetExtension(virtualFileName).Equals(".xps", StringComparison.OrdinalIgnoreCase))
                    throw new ArgumentException("--filename must be a simple .xps filename without a directory path.");

                var source = await Console.In.ReadToEndAsync().ConfigureAwait(false);
                if (source.Length > MaxStdinSourceChars)
                    throw new ArgumentException($"stdin source exceeds the {MaxStdinSourceChars} character validation limit.");

                stdinRoot = Path.Combine(Path.GetTempPath(), "XPScript", "stdin", Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(stdinRoot);
                sourcePath = Path.Combine(stdinRoot, virtualFileName);
                failurePath = sourcePath;
                await File.WriteAllTextAsync(sourcePath, source).ConfigureAwait(false);
            }
            else
            {
                if (sourceArgument is null)
                {
                    WriteResult(CompileResult.Error([new CompileDiagnostic { Description = "validate requires an .xps source file or --stdin." }]).WithOperation("validate"), resultFormat);
                    return 1;
                }
                if (virtualFileName is not null)
                    throw new ArgumentException("--filename is only valid with --stdin.");
                sourcePath = Path.GetFullPath(sourceArgument);
                failurePath = sourcePath;
            }

            using var diagnosticMode = CompilerDiagnosticMode.Push(debug);
            var compiler = new CompilerDriver();
            var result = await compiler.ValidateWithResultAsync(sourcePath, runtimeIdentifier).ConfigureAwait(false);
            if (useStdin && virtualFileName is not null)
            {
                result.Source = new CompileSource { EntryPoint = virtualFileName };
                foreach (var diagnostic in result.Errors)
                {
                    if (!string.IsNullOrWhiteSpace(diagnostic.File))
                        diagnostic.File = virtualFileName;
                }
            }
            WriteResult(result, resultFormat);
            return result.Success ? 0 : 2;
        }
        catch (Exception ex)
        {
            var result = CompileResult.Error([CompilerDriver.CreateFailureDiagnosticForCommand(ex, failurePath ?? "", "validate")]).WithOperation("validate");
            WriteResult(result, resultFormat is "json" or "xml" ? resultFormat : "text");
            return 1;
        }
        finally
        {
            if (stdinRoot is not null)
            {
                try { Directory.Delete(stdinRoot, recursive: true); } catch { }
            }
        }
    }

    public static async Task<int> RunScriptAsync(string[] commandLineArgs)
    {
        var argumentStart = commandLineArgs.Length > 0 && commandLineArgs[0].Equals("run", StringComparison.OrdinalIgnoreCase) ? 1 : 0;
        if (commandLineArgs.Length <= argumentStart)
        {
            WriteResult(CompileResult.Error([new CompileDiagnostic { Description = "run requires an .xps source file." }]), "text");
            return 1;
        }

        var resultFormat = "text";
        string? tempRoot = null;
        var debug = false;
        var noDaemon = false;

        try
        {
            string? sourceArgument = null;
            var runtimeIdentifier = CompilerDriver.CurrentRuntimeIdentifier();
            var scriptArgs = new List<string>();
            var restricted = false;
            var info = false;
            ApplicationSecurityMode? securityMode = null;
            var sourceRoots = new List<string>();

            for (var i = argumentStart; i < commandLineArgs.Length; i++)
            {
                var value = commandLineArgs[i];

                if (value.Equals("--args", StringComparison.OrdinalIgnoreCase))
                {
                    if (i + 1 >= commandLineArgs.Length)
                        throw new ArgumentException("--Args requires one quoted argument string.");
                    foreach (var argument in SplitRunArguments(commandLineArgs[++i]))
                        scriptArgs.Add(argument);
                    continue;
                }

                if (value.Equals("--no-daemon", StringComparison.OrdinalIgnoreCase))
                {
                    noDaemon = true;
                    continue;
                }

                if (value.Equals("--info", StringComparison.OrdinalIgnoreCase))
                {
                    info = true;
                    continue;
                }

                if (value.Equals("--debug", StringComparison.OrdinalIgnoreCase))
                {
                    debug = true;
                    continue;
                }

                if (value.StartsWith("--security=", StringComparison.OrdinalIgnoreCase))
                {
                    securityMode = ApplicationSecurityModeContext.Parse(value["--security=".Length..]);
                    continue;
                }

                if (value.Equals("--security", StringComparison.OrdinalIgnoreCase))
                {
                    if (i + 1 >= commandLineArgs.Length)
                        throw new ArgumentException("--security requires off, warn, or strict.");
                    securityMode = ApplicationSecurityModeContext.Parse(commandLineArgs[++i]);
                    continue;
                }

                if (value.Equals("--rid", StringComparison.OrdinalIgnoreCase) || value.Equals("--platform", StringComparison.OrdinalIgnoreCase))
                {
                    if (i + 1 >= commandLineArgs.Length)
                        throw new ArgumentException(value + " requires a runtime identifier.");
                    runtimeIdentifier = commandLineArgs[++i].ToLowerInvariant();
                    continue;
                }

                if (value.Equals("--result-format", StringComparison.OrdinalIgnoreCase))
                {
                    if (i + 1 >= commandLineArgs.Length)
                        throw new ArgumentException("--result-format requires text, json, or xml.");
                    resultFormat = commandLineArgs[++i].ToLowerInvariant();
                    if (resultFormat is not ("text" or "json" or "xml"))
                        throw new ArgumentException("--result-format must be text, json, or xml.");
                    continue;
                }

                if (value.Equals("--restricted", StringComparison.OrdinalIgnoreCase))
                {
                    restricted = true;
                    continue;
                }

                if (value.Equals("--source-root", StringComparison.OrdinalIgnoreCase))
                {
                    if (i + 1 >= commandLineArgs.Length)
                        throw new ArgumentException("--source-root requires a directory path.");
                    restricted = true;
                    sourceRoots.Add(Path.GetFullPath(commandLineArgs[++i]));
                    continue;
                }

                if (value.Equals("--preprocessor", StringComparison.OrdinalIgnoreCase))
                    throw RemovedSourcePreprocessorFailure("--preprocessor");

                if (!value.StartsWith("--", StringComparison.Ordinal) && sourceArgument is null)
                {
                    sourceArgument = value;
                    continue;
                }

                if (sourceArgument is null)
                    throw new ArgumentException("run requires an .xps source file.");

                throw new ArgumentException(
                    "Unexpected run argument: " + value + ". Use --Args \"first second\" to pass arguments to the XPScript program.");
            }

            if (sourceArgument is null)
                throw new ArgumentException("run requires an .xps source file.");

            var sourcePath = Path.GetFullPath(sourceArgument);

            // Debug compilation stays local so generated C#/Roslyn/MSBuild diagnostics
            // remain directly available to developers and CI. Normal runs use the warm daemon.
            var useDaemon = !noDaemon && !debug;
            if (useDaemon && !await CompilerDaemonClient.EnsureRunningAsync().ConfigureAwait(false))
                throw new InvalidOperationException("Unable to start or connect to the XPScript compiler daemon.");

            var effectiveSecurityMode = securityMode ?? ((info || debug) ? ApplicationSecurityMode.Warn : ApplicationSecurityMode.Off);
            using var securityScope = ApplicationSecurityModeContext.Push(effectiveSecurityMode);
            using var diagnosticMode = CompilerDiagnosticMode.Push(debug);
            var currentRuntimeIdentifier = CompilerDriver.CurrentRuntimeIdentifier();
            if (!runtimeIdentifier.Equals(currentRuntimeIdentifier, StringComparison.OrdinalIgnoreCase))
                throw new PlatformNotSupportedException(
                    "Direct execution can run only the current runtime target '" + currentRuntimeIdentifier +
                    "'. Compile separately when targeting '" + runtimeIdentifier + "'.");

            if (!File.Exists(sourcePath))
            {
                WriteResult(CompileResult.Error([new CompileDiagnostic { File = Path.GetFileName(sourcePath), Description = "Source file not found." }]), resultFormat);
                return 2;
            }

            if (!Path.GetExtension(sourcePath).Equals(".xps", StringComparison.OrdinalIgnoreCase))
            {
                WriteResult(CompileResult.Error([new CompileDiagnostic { File = Path.GetFileName(sourcePath), Description = "XPScript source files must use the .xps extension." }]), resultFormat);
                return 2;
            }

            var sourceDirectory = Path.GetDirectoryName(sourcePath)
                ?? throw new InvalidOperationException("Unable to determine the XPScript source directory.");

            if (UIFormAppAssets.UsesUIForm(sourcePath))
                UIFormAppAssets.EnsureAssetsDirectory(sourcePath);

            if (restricted && sourceRoots.Count == 0)
                sourceRoots.Add(sourceDirectory);

            tempRoot = CompilerPathSecurity.CreateOwnedTemporaryDirectory("run-");
            var navigationPath = Path.Combine(tempRoot, "navigation.json");

            using var includeScope = restricted ? IncludeSecurityContext.Push(sourceRoots) : null;
            var runCache = await RunArtifactCache.CreateAsync(sourcePath, currentRuntimeIdentifier).ConfigureAwait(false);
            var timer = Stopwatch.StartNew();
            var sourceName = Path.GetFileName(sourcePath);
            var executablePath = string.Empty;

            var cacheHit = effectiveSecurityMode == ApplicationSecurityMode.Off && !debug && runCache.TryGetRunnable(out executablePath);
            if (!cacheHit)
            {
                var runOutputDirectory = runCache.Enabled ? runCache.OutputDirectory : tempRoot;
                if (runCache.Enabled) runCache.PrepareOutputDirectory();

                if (debug)
                {
                    var validationResult = await new CompilerDriver()
                        .ValidateWithResultAsync(sourcePath, currentRuntimeIdentifier)
                        .ConfigureAwait(false);
                    if (!validationResult.Success)
                    {
                        runCache.Invalidate();
                        WriteResult(validationResult.WithOperation("run"), resultFormat);
                        return 1;
                    }
                }

                if (info)
                    WriteProgress($"Started to compile {sourceName}");

                var compileTask = !useDaemon
                    ? RunCompiler.CompileWithResultAsync(
                        sourcePath,
                        runOutputDirectory,
                        currentRuntimeIdentifier,
                        debug)
                    : CompileRunWithDaemonAsync(
                        sourcePath,
                        runOutputDirectory,
                        currentRuntimeIdentifier,
                        debug,
                        info,
                        effectiveSecurityMode,
                        restricted,
                        sourceRoots);
                var compileResult = info
                    ? await WaitWithProgressAsync(
                        compileTask,
                        timer,
                        $"Compiling {sourceName} [{currentRuntimeIdentifier}, run]").ConfigureAwait(false)
                    : await compileTask.ConfigureAwait(false);

                if (!compileResult.Success)
                {
                    runCache.Invalidate();
                    if (info)
                        CompleteProgress($"Compilation failed for {sourceName} after {timer.Elapsed.TotalSeconds:F1}s");
                    WriteResult(compileResult, resultFormat);
                    return 2;
                }

                executablePath = compileResult.Output ?? string.Empty;
                if (string.IsNullOrWhiteSpace(executablePath) || !File.Exists(executablePath))
                    throw new InvalidOperationException("Run compilation succeeded without a runnable executable.");

                if (runCache.Enabled) runCache.MarkReady(executablePath);
                if (info)
                    CompleteProgress($"Compiled {sourceName} in {timer.Elapsed.TotalSeconds:F1}s");
            }
            else if (info)
            {
                WriteProgressLine($"Run cache hit for {sourceName}");
            }

            if (string.IsNullOrWhiteSpace(executablePath) || !File.Exists(executablePath))
                throw new InvalidOperationException("Run cache did not contain a runnable executable.");

            if (info)
                WriteProgressLine("Starting program");
            if (info || debug)
                WriteArtifactSize(executablePath);

            // Framework-dependent run builds may return the managed assembly directly.
            // Launch DLL output through the resolved dotnet host; native apphost output remains
            // directly executable.
            var managedAssembly = Path.GetExtension(executablePath).Equals(".dll", StringComparison.OrdinalIgnoreCase);
            var startInfo = new ProcessStartInfo
            {
                FileName = managedAssembly ? CompilerToolResolver.ResolveDotnetHost() : executablePath,
                UseShellExecute = false,
                WorkingDirectory = sourceDirectory
            };
            if (managedAssembly)
                startInfo.ArgumentList.Add(executablePath);
            startInfo.Environment["XPSCRIPT_NAVIGATION_FILE"] = navigationPath;
            if (debug) startInfo.Environment["XPSCRIPT_RUNTIME_DEBUG"] = "1";
            foreach (var argument in scriptArgs)
                startInfo.ArgumentList.Add(argument);

            using var process = Process.Start(startInfo)
                ?? throw new InvalidOperationException("Unable to start the compiled XPScript program.");
            await process.WaitForExitAsync().ConfigureAwait(false);
            if (info) WriteProgressLine($"Program exited with code {process.ExitCode}");
            if (process.ExitCode != 0 || !File.Exists(navigationPath))
                return process.ExitCode;

            // Only desktop UI navigation writes JSON to this file. Some non-UI runtimes may
            // create or reuse the path for diagnostic output, so do not treat mere existence as
            // a navigation request.
            var navigationText = await File.ReadAllTextAsync(navigationPath).ConfigureAwait(false);
            if (string.IsNullOrWhiteSpace(navigationText) || navigationText.AsSpan().TrimStart()[0] != '{')
                return process.ExitCode;

            using var navigationDocument = JsonDocument.Parse(navigationText);
            var navigation = navigationDocument.RootElement;
            var version = navigation.TryGetProperty("version", out var versionElement) && versionElement.TryGetInt32(out var parsedVersion)
                ? parsedVersion
                : 0;
            if (version != 1)
                throw new InvalidOperationException("Unsupported desktop navigation request version.");

            var target = navigation.TryGetProperty("target", out var targetElement)
                ? targetElement.GetString()?.Trim() ?? string.Empty
                : string.Empty;
            var parameterName = navigation.TryGetProperty("parameterName", out var parameterNameElement)
                ? parameterNameElement.GetString()?.Trim() ?? string.Empty
                : string.Empty;
            var parameterValue = navigation.TryGetProperty("parameterValue", out var parameterValueElement)
                ? parameterValueElement.GetString() ?? string.Empty
                : string.Empty;

            if (target.Length is < 5 or > 512 || Path.IsPathRooted(target) || target.Contains("..", StringComparison.Ordinal) ||
                !target.EndsWith(".xps", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Desktop navigation target must be a relative local .xps path.");
            if (parameterName.Length > 0 && (parameterName.Length > 128 || !parameterName.All(ch => char.IsLetterOrDigit(ch) || ch is '_' or '-')))
                throw new InvalidOperationException("Desktop navigation parameter name is invalid.");

            var nextSourcePath = Path.GetFullPath(Path.Combine(sourceDirectory, target.Replace('/', Path.DirectorySeparatorChar)));
            var relativeTarget = Path.GetRelativePath(sourceDirectory, nextSourcePath);
            if (Path.IsPathRooted(relativeTarget) || relativeTarget.Equals("..", StringComparison.Ordinal) ||
                relativeTarget.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal))
                throw new InvalidOperationException("Desktop navigation target escapes the current script directory.");
            if (!File.Exists(nextSourcePath))
                throw new FileNotFoundException("Desktop navigation target was not found.", nextSourcePath);

            var nextArgs = new List<string> { "run", nextSourcePath };
            if (info) nextArgs.Add("--info");
            if (debug) nextArgs.Add("--debug");
            if (restricted)
            {
                nextArgs.Add("--restricted");
                foreach (var root in sourceRoots)
                {
                    nextArgs.Add("--source-root");
                    nextArgs.Add(root);
                }
            }
            if (parameterName.Length > 0)
            {
                nextArgs.Add(parameterName + "=" + parameterValue);
            }

            return await RunScriptAsync(nextArgs.ToArray()).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            if (progressLineWidth > 0) CompleteProgress("Run failed");
            WriteResult(CompileResult.Error([CompilerDriver.CreateFailureDiagnosticForCommand(ex, "", "run")]), resultFormat);
            return 1;
        }
        finally
        {
            if (!string.IsNullOrWhiteSpace(tempRoot))
            {
                try { CompilerPathSecurity.DeleteOwnedTemporaryDirectory(tempRoot); } catch { }
            }
        }
    }

    private static IEnumerable<string> SplitRunArguments(string value)
    {
        var current = new System.Text.StringBuilder();
        var inQuotes = false;
        for (var i = 0; i < value.Length; i++)
        {
            var ch = value[i];
            if (ch == '"')
            {
                inQuotes = !inQuotes;
                continue;
            }

            if (char.IsWhiteSpace(ch) && !inQuotes)
            {
                if (current.Length > 0)
                {
                    yield return current.ToString();
                    current.Clear();
                }
                continue;
            }

            current.Append(ch);
        }

        if (inQuotes)
            throw new ArgumentException("--Args contains an unmatched quote.");
        if (current.Length > 0)
            yield return current.ToString();
    }

    private static bool ParseBooleanCompileOption(string optionName, string value)
    {
        if (bool.TryParse(value, out var result)) return result;
        throw new ArgumentException(optionName + " must be true or false.");
    }

    private static async Task<CompileResult> CompileMauiDestinationResultAsync(string sourcePath, string outputPath, string runtimeIdentifier,
        ApplicationSecurityMode securityMode, bool restricted, IReadOnlyList<string> sourceRoots, bool embedAssets, string destination)
    {
        try
        {
            var assemblyPath = await AstCompiler.CompileAsync(sourcePath, outputPath, runtimeIdentifier, securityMode, restricted,
                sourceRoots, embedAssets, destination: destination).ConfigureAwait(false);
            if (!embedAssets && UIFormAppAssets.UsesUIForm(sourcePath))
                UIFormAppAssets.PublishExternalAssets(sourcePath, assemblyPath);
            return CompileResult.Ok(assemblyPath).WithOperation("compile").WithContext(sourcePath, destination);
        }
        catch (CompilerException ex)
        {
            return CompileResult.Error(ex.GeneratedDiagnostics.Count > 0 ? ex.GeneratedDiagnostics :
                [new CompileDiagnostic { File = Path.GetFileName(sourcePath), Description = ex.Message }]).WithOperation("compile").WithContext(sourcePath, destination);
        }
    }

    private static async Task<T> WaitWithProgressAsync<T>(Task<T> task, Stopwatch timer, string status)
    {
        var nextReportAt = TimeSpan.Zero;
        while (!task.IsCompleted)
        {
            if (timer.Elapsed >= nextReportAt)
            {
                WriteProgress($"{status}... {timer.Elapsed.TotalSeconds:F0}s");
                nextReportAt += TimeSpan.FromSeconds(1);
            }

            var completed = await Task.WhenAny(task, Task.Delay(TimeSpan.FromMilliseconds(100))).ConfigureAwait(false);
            if (completed == task) break;
        }
        return await task.ConfigureAwait(false);
    }

    private static void WriteProgress(string message)
    {
        if (Console.IsErrorRedirected)
        {
            Console.Error.WriteLine(message);
            return;
        }

        var width = Math.Max(progressLineWidth, message.Length);
        Console.Error.Write('\r');
        Console.Error.Write(message.PadRight(width));
        Console.Error.Flush();
        progressLineWidth = width;
    }

    private static void CompleteProgress(string message)
    {
        if (Console.IsErrorRedirected)
        {
            Console.Error.WriteLine(message);
            progressLineWidth = 0;
            return;
        }

        var width = Math.Max(progressLineWidth, message.Length);
        Console.Error.Write('\r');
        Console.Error.WriteLine(message.PadRight(width));
        Console.Error.Flush();
        progressLineWidth = 0;
    }

    private static void WriteProgressLine(string message)
    {
        if (progressLineWidth > 0)
            CompleteProgress(message);
        else
            Console.Error.WriteLine(message);
    }

    private static void WriteArtifactSize(string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) return;
        var bytes = new FileInfo(path).Length;
        var mib = bytes / (1024d * 1024d);
        WriteProgressLine($"Output: {path} ({mib:F2} MiB, {bytes:N0} bytes)");
    }

    public static void WriteHelp(string compileCommand = "xpscript compile", string runCommand = "xpscript run")
    {
        Console.WriteLine($"""
XPScript Compiler and Runtime
(c) xpagedeveloper.com 2026

Usage:
  {compileCommand} <source.xps> [-o output] [--target desktop|console|webiis] [--target-framework 10|11|...] [--platform RID|maui-windows] [--single-file true|false] [--runtime true|false] [--info] [--debug] [--embed-assets] [--result-format text|json|xml] [--security=off|warn|strict] [--restricted] [--source-root DIR ...]
  xpscript validate <source.xps> [--platform RID] [--result-format text|json|xml]
  xpscript ast-run <source.xps> [--target-framework 10|11|...] [--platform RID] [--security=off|warn|strict] [--restricted] [--source-root DIR ...] [--Args "arg1 arg2 ..."]
  xpscript mcp
  xpscript mcp install codex|claude [--scope user|project] [--force]
  {runCommand} <source.xps> [--info] [--security=off|warn|strict] [--platform RID] [--restricted] [--source-root DIR ...] [--Args "arg1 arg2 ..."]

Supported runtime identifiers:
  win-x64, win-arm64, linux-x64, linux-arm64, osx-x64, osx-arm64

Compiler targets:
  desktop   Create a desktop executable (the default AST target).
  --platform maui-windows  Create a .NET MAUI Windows application; standard Windows builds keep using win-x64 or win-arm64.
  console   Create a console executable.
  webiis    Create an IIS deployable ASP.NET Core application folder and ZIP package.

The default compile and run commands use the AST compiler.

If --platform/--rid is omitted, XPScript targets the current operating system and process architecture.
If --target-framework is omitted, the highest installed .NET SDK major version (10 or higher) is selected, including its highest installed patch. For example, --target-framework 10 selects the highest installed 10.x SDK and emits net10.0.
Desktop compile defaults to --single-file=true and --runtime=false: application libraries are bundled into the executable, while the selected .NET runtime must be installed on the target computer.
--single-file=false publishes the executable and application libraries as separate files in the output directory.
--runtime=true includes the selected .NET runtime; --runtime=false requires a compatible installed runtime for the selected target framework.
When running a framework-dependent program, XPscript checks that the selected runtime major is installed and reports the required version before managed application code starts.
For --target webiis, --runtime=true creates a self-contained package and --runtime=false creates a Hosting Bundle dependent package for the selected target framework.
--embed-assets embeds a UIForm application's assets/ tree into a desktop executable. Embedded assets are materialized beside the executable at startup so existing assets/... paths continue to work.
Without --embed-assets, UIForm assets are copied next to the compiled desktop executable.
UIForm compile and run operations automatically create a sibling assets/ directory when it does not exist.
--restricted limits Include reads to the root script directory unless one or more --source-root directories are supplied.
--source-root may be repeated and automatically enables restricted Include processing.
The compile command reports live progress on one console line while preserving structured result output on stdout.
The run command stays quiet by default. Use --info to show live compilation status and runtime lifecycle information.
--info and --debug automatically enable application dependency security auditing in warn mode. Use --security=off to disable it, or --security=strict to fail on high/critical findings.
Compiler diagnostics are source-mapped to the original .xps file by default. Generated Program.cs locations are hidden.
Use --debug as a strict superset of --info: it forces a fresh run compilation, shows the compile timer, includes generated C# diagnostics and physical Program.cs locations, and enables detailed runtime exception tracing for errors that may be handled by On Error.
The run command uses an in-process Roslyn fast path for eligible scripts, a framework-dependent no-apphost MSBuild fallback for dependency-heavy scripts, and a dependency-snapshot artifact cache. Debug runs bypass an existing run-cache artifact so diagnostics always reflect the current compiler.
""");
    }

    public static void WriteResult(CompileResult result, string format)
    {
        switch (format)
        {
            case "json":
                Console.WriteLine(JsonSerializer.Serialize(result, new JsonSerializerOptions { WriteIndented = true }));
                break;
            case "xml":
                var serializer = new XmlSerializer(typeof(CompileResult));
                var namespaces = new XmlSerializerNamespaces();
                namespaces.Add("", "");
                serializer.Serialize(Console.Out, result, namespaces);
                Console.WriteLine();
                break;
            default:
                Console.WriteLine($"result: {result.Result}");
                if (!string.IsNullOrWhiteSpace(result.Output)) Console.WriteLine($"output: {result.Output}");
                if (result.Errors.Count > 0)
                {
                    Console.WriteLine("errors:");
                    foreach (var error in result.Errors)
                    {
                        if (!string.IsNullOrEmpty(error.File)) Console.WriteLine($"  file: {error.File}");
                        Console.WriteLine($"  line: {error.Line}");
                        Console.WriteLine($"  position: {error.Position}");
                        Console.WriteLine($"  description: {error.Description}");
                        if (!string.IsNullOrEmpty(error.SourceCode)) Console.WriteLine($"  code: {error.SourceCode}");
                        if (!string.IsNullOrEmpty(error.DiagnosticCode)) Console.WriteLine($"  diagnosticCode: {error.DiagnosticCode}");
                        if (!string.IsNullOrEmpty(error.MarkedCode))
                        {
                            Console.WriteLine("  markedCode:");
                            foreach (var line in error.MarkedCode.Replace("\r\n", "\n").Split('\n')) Console.WriteLine("    " + line);
                        }
                    }
                }
                break;
        }
    }

    private static async Task<CompileResult> CompileRunWithDaemonAsync(
        string sourcePath,
        string outputDirectory,
        string runtimeIdentifier,
        bool debug,
        bool info,
        ApplicationSecurityMode securityMode,
        bool restricted,
        IReadOnlyList<string> sourceRoots)
    {
        var result = await CompilerDaemonClient.CompileForRunAsync(
            sourcePath,
            outputDirectory,
            runtimeIdentifier,
            debug,
            info,
            securityMode,
            restricted,
            sourceRoots).ConfigureAwait(false);
        return result ?? throw new InvalidOperationException("Compiler daemon disconnected during run compilation.");
    }
}
