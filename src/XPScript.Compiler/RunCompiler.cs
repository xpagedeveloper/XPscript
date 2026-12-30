using System.Diagnostics;
using System.Security;
using System.Text;
using System.Text.RegularExpressions;

namespace XPScript.Compiler;

internal static class RunCompiler
{
    public static async Task<CompileResult> CompileWithResultAsync(
        string sourcePath,
        string outputDirectory,
        string runtimeIdentifier,
        bool debug = false,
        CancellationToken cancellationToken = default)
    {
        debug = debug || CompilerDiagnosticMode.Debug;
        string source = "";
        try
        {
            if (!Path.GetExtension(sourcePath).Equals(".xps", StringComparison.OrdinalIgnoreCase))
                return CompileResult.Error([new CompileDiagnostic { File = Path.GetFileName(sourcePath), Description = "XPScript source files must use the .xps extension.", DiagnosticCode = CompilerDiagnosticCodes.SourceExtensionInvalid, Category = "configuration" }]);
            if (!File.Exists(sourcePath))
                return CompileResult.Error([new CompileDiagnostic { File = Path.GetFileName(sourcePath), Description = "Source file not found.", DiagnosticCode = CompilerDiagnosticCodes.SourceFileNotFound, Category = "configuration" }]);

            source = XPScriptSourceText.ReadFile(sourcePath);
            var runnable = await CompileAsync(sourcePath, outputDirectory, runtimeIdentifier, debug, cancellationToken).ConfigureAwait(false);
            return CompileResult.Ok(runnable);
        }
        catch (CompilerException ex)
        {
            // Language validators can already provide source-mapped structured
            // diagnostics. Preserve those in normal machine output. Generated
            // C# diagnostics remain debug-only unless they are the only detail.
            if (ex.GeneratedDiagnostics.Count > 0 &&
                ex.GeneratedDiagnostics.Any(d => !string.IsNullOrWhiteSpace(d.DiagnosticCode)))
            {
                return CompileResult.Error(ex.GeneratedDiagnostics);
            }

            var diagnostics = CompilerDiagnosticParser.Parse(
                ex.Message, sourcePath, source, debug: false, ex.DiagnosticCode, ex.Category);
            if (debug && ex.GeneratedDiagnostics.Count > 0)
                diagnostics.AddRange(ex.GeneratedDiagnostics);
            return CompileResult.Error(diagnostics);
        }
        catch (Exception ex)
        {
            return CompileResult.Error([new CompileDiagnostic
            {
                File = Path.GetFileName(sourcePath),
                Description = debug ? "Run compilation failed: " + ex : "Run compilation failed: " + ex.Message,
                DiagnosticCode = CompilerDiagnosticCodes.InternalCompilationFailed,
                Category = "compiler"
            }]);
        }
    }

    private static async Task<string> CompileAsync(
        string sourcePath,
        string outputDirectory,
        string runtimeIdentifier,
        bool debug,
        CancellationToken cancellationToken)
    {
        var rid = runtimeIdentifier.Trim().ToLowerInvariant();
        if (!CompilerDriver.SupportedRuntimes.Contains(rid, StringComparer.OrdinalIgnoreCase))
            throw new CompilerException("Unsupported runtime identifier '" + runtimeIdentifier + "'.", CompilerDiagnosticCodes.RuntimeIdentifierUnsupported, "configuration");
        TargetPrerequisiteValidator.Validate(rid);

        var originalSource = XPScriptSourceText.ReadFile(sourcePath);
        var includeResult = new IncludeSourcePreprocessor().Transform(originalSource, sourcePath);
        var managedReferences = new AstDependencyDirectiveCollector(rid).Collect(includeResult.Package, sourcePath);
        var source = includeResult.ToExpandedCompatibilitySource();
        var nativeDependencies = await AstCompiler.GetNativeDependenciesAsync(sourcePath, rid, cancellationToken).ConfigureAwait(false);

        string generatedSource;
        var astWorkspace = Path.Combine(Path.GetTempPath(), "XPScript", "ast-run-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(astWorkspace);
        try
        {
            generatedSource = await AstCompiler.GenerateSourceAsync(sourcePath, astWorkspace, rid, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            if (Directory.Exists(astWorkspace)) Directory.Delete(astWorkspace, recursive: true);
        }

        var outputRoot = Path.GetFullPath(outputDirectory);
        Directory.CreateDirectory(outputRoot);
        CompilerPathSecurity.HardenTemporaryDirectory(outputRoot);

        if (RunRoslynCompiler.CanCompile(generatedSource, managedReferences.Managed.Count > 0))
        {
            var assembly = await RunRoslynCompiler.CompileAsync(generatedSource, outputRoot, debug, cancellationToken).ConfigureAwait(false);
            StageNativeDependencies(sourcePath, outputRoot, nativeDependencies, managedReferences.Native);
            if (RunRoslynCompiler.UsesDesktopUi(generatedSource))
                StageDesktopDependencies(outputRoot);
            return assembly;
        }

        return await CompileWithMsBuildAsync(
            sourcePath,
            outputRoot,
            generatedSource,
            managedReferences,
            nativeDependencies,
            debug,
            cancellationToken).ConfigureAwait(false);
    }

    internal static Task<string> CompileGeneratedWithDependenciesAsync(
        string generatedSource,
        string outputDirectory,
        bool debug,
        CancellationToken cancellationToken,
        string? runtimeIdentifier = null,
        IReadOnlyList<AstDependencyDirectiveCollector.ManagedReference>? managedReferences = null,
        string? referenceSourcePath = null,
        string? startupObject = null,
        string? destination = null)
    {
        var outputRoot = Path.GetFullPath(outputDirectory);
        Directory.CreateDirectory(outputRoot);
        CompilerPathSecurity.HardenTemporaryDirectory(outputRoot);
        return CompileWithMsBuildAsync(referenceSourcePath ?? Path.Combine(outputRoot, "Program.cs"), outputRoot, generatedSource,
            new AstDependencyDirectiveCollector.Result(managedReferences ?? [], []), [], debug, cancellationToken, runtimeIdentifier, startupObject, destination);
    }

    private static async Task<string> CompileWithMsBuildAsync(
        string sourcePath,
        string outputRoot,
        string generatedSource,
        AstDependencyDirectiveCollector.Result managedReferences,
        IReadOnlyList<NativeDependencyPackager.Dependency> nativeDependencies,
        bool debug,
        CancellationToken cancellationToken,
        string? runtimeIdentifier = null,
        string? startupObject = null,
        string? destination = null)
    {
        var tempRoot = CompilerPathSecurity.CreateOwnedTemporaryDirectory("run-build-");
        try
        {
            var projectPath = Path.Combine(tempRoot, "Generated.csproj");
            var programPath = Path.Combine(tempRoot, "Program.cs");
            var references = StageManagedReferences(sourcePath, tempRoot, managedReferences.Managed);
            var dependencies = ApplicationDependencyCatalog.Detect(generatedSource).ToList();
            if ((generatedSource.Contains("XPScriptExtendedMemoryArchive", StringComparison.Ordinal) ||
                 generatedSource.Contains("XPScriptExtendedArchiveWriterFactory", StringComparison.Ordinal) ||
                 generatedSource.Contains("SharpCompress", StringComparison.Ordinal)) &&
                !dependencies.Any(package => package.Name.Equals("SharpCompress", StringComparison.OrdinalIgnoreCase)))
            {
                dependencies.Add(new ApplicationPackageReference(
                    "SharpCompress",
                    ApplicationDependencyCatalog.ResolveVersion("SharpCompress", ApplicationDependencyCatalog.SharpCompressVersion),
                    "Extended Archive runtime"));
            }
            var isAndroid = IsAndroidRuntime(runtimeIdentifier);
            var isMauiWindows = string.Equals(destination, "maui-windows", StringComparison.OrdinalIgnoreCase);
            var androidUi = isAndroid && UIFormAppAssets.UsesUIForm(sourcePath);
            if (isMauiWindows)
                dependencies.RemoveAll(package => package.Name.StartsWith("Avalonia", StringComparison.OrdinalIgnoreCase) ||
                    package.Name.Equals("XPScript.UI.Desktop", StringComparison.OrdinalIgnoreCase));
            if (isMauiWindows)
            {
                if (UIFormAppAssets.UsesUIForm(sourcePath))
                    UIFormAppAssets.CopyAssetsToDirectory(sourcePath, tempRoot);
                dependencies.Add(new ApplicationPackageReference("Microsoft.Maui.Controls", "10.0.110", ".NET MAUI Windows UIForm host"));
                var windowsPlatformDirectory = Path.Combine(tempRoot, "Platforms", "Windows");
                Directory.CreateDirectory(windowsPlatformDirectory);
                await File.WriteAllTextAsync(Path.Combine(windowsPlatformDirectory, "App.xaml"), MauiWindowsProgramSource.WindowsAppXaml, cancellationToken).ConfigureAwait(false);
                await File.WriteAllTextAsync(Path.Combine(windowsPlatformDirectory, "App.xaml.cs"), MauiWindowsProgramSource.WindowsAppCode, cancellationToken).ConfigureAwait(false);
                await File.WriteAllTextAsync(Path.Combine(windowsPlatformDirectory, "Package.appxmanifest"), MauiWindowsProgramSource.PackageManifest, cancellationToken).ConfigureAwait(false);
                await File.WriteAllTextAsync(Path.Combine(windowsPlatformDirectory, "app.manifest"), MauiWindowsProgramSource.WindowsManifest, cancellationToken).ConfigureAwait(false);
                await File.WriteAllTextAsync(Path.Combine(tempRoot, "App.xaml"), MauiWindowsProgramSource.RootApplicationXaml, cancellationToken).ConfigureAwait(false);
                await File.WriteAllTextAsync(Path.Combine(tempRoot, "MainPage.xaml"), MauiWindowsProgramSource.RootPageXaml, cancellationToken).ConfigureAwait(false);
                await File.WriteAllTextAsync(Path.Combine(tempRoot, "AppShell.xaml"), MauiWindowsProgramSource.RootShellXaml, cancellationToken).ConfigureAwait(false);
                var rawAssetsDirectory = Path.Combine(tempRoot, "Resources", "Raw");
                Directory.CreateDirectory(rawAssetsDirectory);
                CompilerPathSecurity.HardenTemporaryDirectory(rawAssetsDirectory);
                foreach (var resourceDirectory in new[] { "AppIcon", "Fonts", "Images", "Splash", "Styles" })
                {
                    var path = Path.Combine(tempRoot, "Resources", resourceDirectory);
                    Directory.CreateDirectory(path);
                    CompilerPathSecurity.HardenTemporaryDirectory(path);
                }
            }
            if (androidUi)
            {
                foreach (var package in new[] { "Avalonia", "Avalonia.Android", "Avalonia.Themes.Fluent" })
                    dependencies.Add(new ApplicationPackageReference(package, "12.1.4", "Android UIForm host"));
                foreach (var package in new[] { "Xamarin.AndroidX.Media3.ExoPlayer", "Xamarin.AndroidX.Media3.Ui" })
                    dependencies.Add(new ApplicationPackageReference(package, "1.11.1", "Android UIForm media"));
                foreach (var package in new[] { "Xamarin.AndroidX.Camera.Core", "Xamarin.AndroidX.Camera.Camera2", "Xamarin.AndroidX.Camera.View" })
                    dependencies.Add(new ApplicationPackageReference(package, "1.4.2.1", "Android UIForm camera"));
                dependencies.Add(new ApplicationPackageReference("Xamarin.AndroidX.Lifecycle.LiveData.Core", "2.10.0.2", "Android UIForm lifecycle"));
                var host = AndroidUIHostSource.Build(debug)
                    .Replace("Console.AndroidLog =", "Program.Console.AndroidLog =", StringComparison.Ordinal)
                    .Replace("Program.Main(Array.Empty<string>())", "Program.__xps_android_entry(Array.Empty<string>())", StringComparison.Ordinal);
                await File.WriteAllTextAsync(Path.Combine(tempRoot, "AndroidUIHost.cs"), host, cancellationToken).ConfigureAwait(false);
                var values = Path.Combine(tempRoot, "Resources", "values");
                Directory.CreateDirectory(values);
                await File.WriteAllTextAsync(Path.Combine(values, "styles.xml"), "<resources><style name=\"Theme.AppCompat.DayNight.NoActionBar\" parent=\"Theme.AppCompat.Light.NoActionBar\" /></resources>", cancellationToken).ConfigureAwait(false);
            }
            dependencies = dependencies
                .GroupBy(package => package.Name, StringComparer.OrdinalIgnoreCase)
                .Select(group => group.First())
                .ToList();
            await File.WriteAllTextAsync(projectPath, BuildProject(references, dependencies, runtimeIdentifier, startupObject, destination), cancellationToken).ConfigureAwait(false);
            // Pin every generated project to the compiler-selected SDK. Without
            // this, browser-WASM builds can be picked up by a newer machine-wide
            // SDK (for example .NET 11), which may invoke a different workload
            // resolver and fail while copying transient workload metadata such as
            // msi.json. Android already required this pin; browser and desktop
            // generated projects need the same deterministic boundary.
            var generatedFramework = Environment.GetEnvironmentVariable("XPSCRIPT_TARGET_FRAMEWORK") is { Length: > 0 } selectedFramework
                ? selectedFramework
                : "net10.0";
            var generatedSdk = DotNetVersionSelection.SelectSdk(generatedFramework);
            var generatedProjectRid = isMauiWindows ? null : runtimeIdentifier;
            await File.WriteAllTextAsync(
                Path.Combine(tempRoot, "global.json"),
                DotNetVersionSelection.CreateGlobalJson(generatedFramework),
                cancellationToken).ConfigureAwait(false);
            var combinedSource = isAndroid && !androidUi ? CombineGeneratedSources(generatedSource, AndroidHostSource.Code) : generatedSource;
            if (isMauiWindows)
                combinedSource = CombineGeneratedSources(combinedSource, MauiWindowsProgramSource.Code);
            await File.WriteAllTextAsync(programPath,
                combinedSource,
                cancellationToken).ConfigureAwait(false);
            CompilerPathSecurity.HardenTemporaryFile(projectPath);
            CompilerPathSecurity.HardenTemporaryFile(programPath);

            var build = await ExecuteBuildAsync(tempRoot, projectPath, outputRoot, cancellationToken, generatedProjectRid, generatedSdk, isMauiWindows).ConfigureAwait(false);
            ApplicationSecurityAudit.Report(build.Stdout + Environment.NewLine + build.Stderr);
            if (build.ExitCode != 0)
            {
                var debugDiagnostics = debug || CompilerDiagnosticMode.Debug;
                var diagnosticText = (build.Stdout + Environment.NewLine + build.Stderr).Trim();
                if (debugDiagnostics && diagnosticText.Length == 0)
                    diagnosticText = $".NET SDK build exited with code {build.ExitCode} without reporting a diagnostic.";
                IReadOnlyList<CompileDiagnostic> generatedDiagnostics = [];
                if (debugDiagnostics)
                {
                    var retrySource = isMauiWindows
                        ? CombineGeneratedSources(DisableSourceMappings(generatedSource), MauiWindowsProgramSource.Code)
                        : DisableSourceMappings(generatedSource);
                    await File.WriteAllTextAsync(programPath, retrySource, cancellationToken).ConfigureAwait(false);
                    CompilerPathSecurity.HardenTemporaryFile(programPath);
                    var generatedBuild = await ExecuteBuildAsync(tempRoot, projectPath, outputRoot, cancellationToken, generatedProjectRid, generatedSdk, isMauiWindows).ConfigureAwait(false);
                    var generatedBuildText = (generatedBuild.Stdout + Environment.NewLine + generatedBuild.Stderr).Trim();
                    if (generatedBuildText.Length > 0)
                    {
                        diagnosticText = string.IsNullOrWhiteSpace(diagnosticText)
                            ? generatedBuildText
                            : diagnosticText + Environment.NewLine + Environment.NewLine +
                              "Generated-source retry build output:" + Environment.NewLine + generatedBuildText;
                    }
                    generatedDiagnostics = ParseGeneratedBuildDiagnostics(build.Stdout + Environment.NewLine + build.Stderr)
                        .Concat(ParseGeneratedBuildDiagnostics(generatedBuild.Stdout + Environment.NewLine + generatedBuild.Stderr))
                        .DistinctBy(diagnostic => (diagnostic.File, diagnostic.Line, diagnostic.Position, diagnostic.UpstreamCode, diagnostic.Description))
                        .ToArray();
                }

                throw new CompilerException(
                    "Generated code failed to compile." + Environment.NewLine + diagnosticText,
                    generatedDiagnostics);
            }

            if (IsAndroidRuntime(runtimeIdentifier))
            {
                var apkPath = Directory.EnumerateFiles(outputRoot, "*.apk", SearchOption.AllDirectories)
                    .OrderBy(path => path.EndsWith("-Signed.apk", StringComparison.OrdinalIgnoreCase) ? 0 : 1)
                    .FirstOrDefault();
                if (apkPath is null)
                    throw new CompilerException("Android compilation succeeded, but no APK artifact was produced.");
                return apkPath;
            }

            var browserWasm = string.Equals(runtimeIdentifier, "browser-wasm", StringComparison.OrdinalIgnoreCase);
            var assemblyPath = (isMauiWindows || CompilePublishLayoutContext.IsConfigured && CompilePublishLayoutContext.SingleFile) && !browserWasm
                ? Path.Combine(outputRoot, IsWindowsRuntime(runtimeIdentifier) ? "Generated.exe" : "Generated")
                : Path.Combine(outputRoot, "Generated.dll");
            if (!File.Exists(assemblyPath))
                throw new CompilerException("Run compilation succeeded, but the requested generated artifact was not produced.");

            StageNativeDependencies(sourcePath, outputRoot, nativeDependencies, managedReferences.Native);
            if (ApplicationDependencyCatalog.Detect(generatedSource).Count > 0)
            {
                if (!File.Exists(build.AssetsPath))
                    throw new CompilerException("Dependency license metadata was not produced by the build.");
                var noticePath = Path.Combine(tempRoot, ThirdPartyLicenseNoticeGenerator.OutputFileName);
                await File.WriteAllTextAsync(noticePath,
                    ThirdPartyLicenseNoticeGenerator.Generate(tempRoot, false, build.AssetsPath), cancellationToken).ConfigureAwait(false);
                ThirdPartyLicenseNoticeGenerator.PublishSidecar(noticePath, assemblyPath);
            }
            return assemblyPath;
        }
        finally
        {
            if (!string.IsNullOrEmpty(tempRoot))
                try { CompilerPathSecurity.DeleteOwnedTemporaryDirectory(tempRoot); } catch { }
        }
    }

    private static string CombineGeneratedSources(string generatedSource, string hostSource)
    {
        var usings = new List<string>();
        var body = new StringBuilder();

        foreach (var source in new[] { generatedSource, hostSource })
        {
            foreach (var line in source.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n'))
            {
                var trimmed = line.TrimStart();
                if (line.Length == trimmed.Length &&
                    (trimmed.StartsWith("using ", StringComparison.Ordinal) ||
                     trimmed.StartsWith("global using ", StringComparison.Ordinal)) &&
                    trimmed.EndsWith(';'))
                {
                    if (!usings.Contains(trimmed, StringComparer.Ordinal))
                        usings.Add(trimmed);
                    continue;
                }

                body.AppendLine(line);
            }
        }

        return string.Join(Environment.NewLine, usings) + Environment.NewLine + body;
    }

    private static async Task<(int ExitCode, string Stdout, string Stderr, string AssetsPath)> ExecuteBuildAsync(
        string tempRoot,
        string projectPath,
        string outputRoot,
        CancellationToken cancellationToken,
        string? runtimeIdentifier = null,
        Version? selectedSdk = null,
        bool isMauiWindowsProject = false)
    {
        var psi = new ProcessStartInfo
        {
            FileName = "dotnet",
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
            WorkingDirectory = tempRoot
        };
        var browserWasm = string.Equals(runtimeIdentifier, "browser-wasm", StringComparison.OrdinalIgnoreCase);
        psi.ArgumentList.Add(CompilePublishLayoutContext.IsConfigured && CompilePublishLayoutContext.SingleFile && !browserWasm
            ? "publish"
            : "build");
        psi.ArgumentList.Add(projectPath);
        psi.ArgumentList.Add("-c");
        psi.ArgumentList.Add("Release");
        psi.ArgumentList.Add("-o");
        psi.ArgumentList.Add(outputRoot);
        psi.ArgumentList.Add("--nologo");
        psi.ArgumentList.Add("--disable-build-servers");
        // Keep generated-project builds isolated from runner-wide MSBuild/VBCS
        // servers. This is required for reliable concurrent AST compiles on
        // macOS, where a silent SDK exit otherwise leaves no diagnostic to map.
        psi.ArgumentList.Add("-p:UseSharedCompilation=false");
        psi.ArgumentList.Add("-p:BuildInParallel=false");
        psi.ArgumentList.Add("-m:1");
        if (!(CompilePublishLayoutContext.IsConfigured && CompilePublishLayoutContext.SingleFile))
            psi.ArgumentList.Add("--no-incremental");
        if (!CompilePublishLayoutContext.IncludeRuntime && !isMauiWindowsProject &&
            !(CompilePublishLayoutContext.IsConfigured && CompilePublishLayoutContext.SingleFile))
            psi.ArgumentList.Add("-p:UseAppHost=false");
        isMauiWindowsProject |= File.Exists(Path.Combine(tempRoot, "Platforms", "Windows", "App.xaml"));
        if (!isMauiWindowsProject && (runtimeIdentifier is not null || ApplicationDependencyCatalog.Detect(File.ReadAllText(Path.Combine(tempRoot, "Program.cs"))).Count > 0))
        {
            psi.ArgumentList.Add("-r");
            psi.ArgumentList.Add(runtimeIdentifier ?? CompilerDriver.CurrentRuntimeIdentifier());
        }
        if (IsAndroidRuntime(runtimeIdentifier))
        {
            var sdkRoot = TargetPrerequisiteValidator.ResolveAndroidSdkRoot(
                Environment.GetEnvironmentVariable("ANDROID_SDK_ROOT"),
                Environment.GetEnvironmentVariable("ANDROID_HOME"),
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                OperatingSystem.IsWindows());
            var javaHome = Environment.GetEnvironmentVariable("JAVA_HOME");
            if (!string.IsNullOrWhiteSpace(sdkRoot))
                psi.ArgumentList.Add("-p:AndroidSdkDirectory=" + sdkRoot);
            if (!string.IsNullOrWhiteSpace(javaHome))
                psi.ArgumentList.Add("-p:JavaSdkDirectory=" + javaHome);
        }
        CompilerBuildEnvironment.Configure(psi, tempRoot);
        if (selectedSdk is not null)
        {
            // Keep MSBuild's imported targets and workload resolvers aligned
            // with the SDK recorded in this generated project's global.json.
            var dotnetRoot = Path.GetDirectoryName(CompilerToolResolver.ResolveDotnetHost())
                ?? throw new CompilerException("Unable to resolve the .NET SDK directory for the generated build.");
            var sdkDirectory = Path.Combine(dotnetRoot, "sdk", selectedSdk.ToString());
            psi.Environment["MSBuildSDKsPath"] = Path.Combine(sdkDirectory, "Sdks");
            psi.Environment["MSBUILD_EXE_PATH"] = Path.Combine(sdkDirectory, OperatingSystem.IsWindows() ? "MSBuild.exe" : "MSBuild");
            psi.Environment["DOTNET_MSBUILD_SDK_RESOLVER_SDKS_DIR"] = sdkDirectory;
            psi.Environment["DOTNET_MSBUILD_SDK_RESOLVER_SDKS_VER"] = selectedSdk.ToString();
            psi.Environment["DOTNET_MSBUILD_SDK_RESOLVER_CLI_DIR"] = dotnetRoot;
        }
        const string extensionsPrefix = "-p:MSBuildProjectExtensionsPath=";
        var extensions = psi.ArgumentList.FirstOrDefault(argument => argument.StartsWith(extensionsPrefix, StringComparison.Ordinal));
        var assetsPath = Path.Combine(extensions is null ? Path.Combine(tempRoot, "obj") : extensions[extensionsPrefix.Length..], "project.assets.json");

        using var process = Process.Start(psi) ?? throw new CompilerException("Unable to start dotnet build.");
        var stdoutTask = process.StandardOutput.ReadToEndAsync(cancellationToken);
        var stderrTask = process.StandardError.ReadToEndAsync(cancellationToken);
        await process.WaitForExitAsync(cancellationToken).ConfigureAwait(false);
        return (process.ExitCode, await stdoutTask.ConfigureAwait(false), await stderrTask.ConfigureAwait(false), assetsPath);
    }

    private static IReadOnlyList<CompileDiagnostic> ParseGeneratedBuildDiagnostics(string text)
    {
        var result = new List<CompileDiagnostic>();
        var pattern = new Regex(
            @"(?:^|[\\/])Program\.cs\((?<line>\d+),(?<pos>\d+)\):\s*error\s+(?<id>CS\d+):\s*(?<desc>.*?)(?:\s*\[|$)",
            RegexOptions.IgnoreCase | RegexOptions.Multiline);
        foreach (Match match in pattern.Matches(text))
        {
            result.Add(new CompileDiagnostic
            {
                File = "Program.cs",
                Line = int.Parse(match.Groups["line"].Value),
                Position = int.Parse(match.Groups["pos"].Value),
                Description = match.Groups["desc"].Value.Trim(),
                UpstreamCode = match.Groups["id"].Value,
                Category = "code-generation"
            });
        }
        return result;
    }

    private static string DisableSourceMappings(string generatedSource)
    {
        var lines = generatedSource.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
        for (var i = 0; i < lines.Length; i++)
        {
            var trimmed = lines[i].TrimStart();
            if (!trimmed.StartsWith("#line ", StringComparison.Ordinal)) continue;
            var indentLength = lines[i].Length - trimmed.Length;
            lines[i] = new string(' ', indentLength) + "#line default";
        }
        return string.Join(Environment.NewLine, lines);
    }

    private static IReadOnlyList<(string Name, string Path)> StageManagedReferences(
        string sourcePath,
        string tempRoot,
        IReadOnlyList<AstDependencyDirectiveCollector.ManagedReference> references)
    {
        if (references.Count == 0) return [];
        var sourceDirectory = Path.GetFullPath(Path.GetDirectoryName(Path.GetFullPath(sourcePath)) ?? Environment.CurrentDirectory);
        var referenceRoot = Path.Combine(tempRoot, "references");
        Directory.CreateDirectory(referenceRoot);
        CompilerPathSecurity.HardenTemporaryDirectory(referenceRoot);
        var result = new List<(string Name, string Path)>();
        foreach (var reference in references)
        {
            var source = CompilerPathSecurity.ResolveProjectLocalFile(sourceDirectory, reference.DeclaredPath, "Managed Reference");
            if (!File.Exists(source)) throw new CompilerException("Managed .NET assembly was not found: " + Path.GetFileName(reference.DeclaredPath));
            var target = Path.Combine(referenceRoot, Path.GetFileName(source));
            CompilerSecureFileCopy.CopyValidatedRegularFile(source, target, "Managed Reference");
            CompilerPathSecurity.HardenTemporaryFile(target);
            result.Add((Path.GetFileNameWithoutExtension(target), target));
        }
        return result;
    }

    private static bool IsAndroidRuntime(string? runtimeIdentifier) =>
        runtimeIdentifier is "android-arm64" or "android-x64";

    private static bool IsWindowsRuntime(string? runtimeIdentifier) =>
        string.IsNullOrWhiteSpace(runtimeIdentifier)
            ? OperatingSystem.IsWindows()
            : runtimeIdentifier.StartsWith("win-", StringComparison.OrdinalIgnoreCase);

    private static string BuildProject(
        IReadOnlyList<(string Name, string Path)> references,
        IReadOnlyList<ApplicationPackageReference> dependencies,
        string? runtimeIdentifier,
        string? startupObject = null,
        string? destination = null)
    {
        var items = new StringBuilder();
        if (references.Count > 0)
        {
            items.AppendLine("  <ItemGroup>");
            foreach (var reference in references)
            {
                items.Append("    <Reference Include=\"").Append(EscapeXml(reference.Name)).AppendLine("\">");
                items.Append("      <HintPath>").Append(EscapeXml(reference.Path)).AppendLine("</HintPath>");
                items.AppendLine("      <Private>true</Private>");
                items.AppendLine("    </Reference>");
            }
            items.AppendLine("  </ItemGroup>");
        }

        var packageItems = dependencies.Count == 0
            ? string.Empty
            : "  <ItemGroup>\n" + string.Join(Environment.NewLine, dependencies.Select(package =>
                $"    <PackageReference Include=\"{EscapeXml(package.Name)}\" Version=\"{EscapeXml(package.Version)}\" />")) +
              "\n  </ItemGroup>\n";
        if (Environment.GetEnvironmentVariable("XPSCRIPT_XAML_MCP") == "1")
            packageItems += "  <ItemGroup>\n    <PackageReference Include=\"XamlMcp.Avalonia\" Version=\"1.0.0-preview.3\" PrivateAssets=\"all\" />\n  </ItemGroup>\n";
        if (IsAndroidRuntime(runtimeIdentifier) && dependencies.Any(package => package.Name == "Avalonia.Android"))
            packageItems += "  <ItemGroup>\n" +
                "    <PackageReference Include=\"Xamarin.AndroidX.Tracing.Tracing\" Version=\"1.3.0.4\" />\n" +
                "    <PackageReference Include=\"Xamarin.AndroidX.Tracing.Tracing.Ktx\" Version=\"1.2.0.10\" ExcludeAssets=\"all\" />\n" +
                "  </ItemGroup>\n";
        var isAndroid = IsAndroidRuntime(runtimeIdentifier);
        var isMauiWindows = string.Equals(destination, "maui-windows", StringComparison.OrdinalIgnoreCase);
        var targetFramework = isAndroid ? "net10.0-android36.1" :
            (Environment.GetEnvironmentVariable("XPSCRIPT_TARGET_FRAMEWORK") is { Length: > 0 } selected ? selected : "net10.0");
        var startup = isAndroid || isMauiWindows || string.IsNullOrWhiteSpace(startupObject) ? string.Empty : $"    <StartupObject>{EscapeXml(startupObject)}</StartupObject>\n";
        var androidProperties = isAndroid
            ? $"    <SupportedOSPlatformVersion>30.0</SupportedOSPlatformVersion>\n" +
              "    <AndroidUseLatestPlatformSdk>true</AndroidUseLatestPlatformSdk>\n" +
              "    <AndroidApplication>true</AndroidApplication>\n" +
              $"    <RuntimeIdentifiers>{runtimeIdentifier}</RuntimeIdentifiers>\n" +
              "    <AndroidPackageFormat>apk</AndroidPackageFormat>\n" +
              "    <AndroidUseAapt2FromPackage>false</AndroidUseAapt2FromPackage>\n" +
              "    <PublishTrimmed>false</PublishTrimmed>\n" +
              "    <AndroidLinkMode>None</AndroidLinkMode>\n" +
              "    <RunAOTCompilation>false</RunAOTCompilation>\n" +
              "    <ApplicationId>eu.xpscript.app</ApplicationId>\n"
            : string.Empty;
        var isBrowserWasm = string.Equals(runtimeIdentifier, "browser-wasm", StringComparison.OrdinalIgnoreCase);
        var useAppHost = isMauiWindows || (!isAndroid && !isBrowserWasm && (CompilePublishLayoutContext.IncludeRuntime || (CompilePublishLayoutContext.IsConfigured && CompilePublishLayoutContext.SingleFile)));
        var publishSingleFile = !isMauiWindows && !isAndroid && !isBrowserWasm && CompilePublishLayoutContext.SingleFile;
        var projectSdk = isMauiWindows ? "Microsoft.NET.Sdk" : string.Equals(runtimeIdentifier, "browser-wasm", StringComparison.OrdinalIgnoreCase)
            ? "Microsoft.NET.Sdk.WebAssembly"
            : "Microsoft.NET.Sdk";
        var mauiProperties = isMauiWindows
            ? "    <TargetFramework>net10.0-windows10.0.19041.0</TargetFramework>\n" +
              "    <UseMaui>true</UseMaui>\n    <EnableWindowsTargeting>true</EnableWindowsTargeting>\n" +
              "    <EnableDefaultMauiItems>true</EnableDefaultMauiItems>\n" +
              "    <SingleProject>true</SingleProject>\n    <WindowsPackageType>None</WindowsPackageType>\n" +
              "    <WindowsProjectFolder>Platforms\\Windows\\</WindowsProjectFolder>\n" +
              "    <SupportedOSPlatformVersion>10.0.17763.0</SupportedOSPlatformVersion>\n    <TargetPlatformMinVersion>10.0.17763.0</TargetPlatformMinVersion>\n" +
              "    <ApplicationId>com.xpagedeveloper.xpscript.generated</ApplicationId>\n    <ApplicationTitle>XPscript</ApplicationTitle>\n" +
              "    <RootNamespace>Generated</RootNamespace>\n"
            : string.Empty;
        var mauiWindowsFiles = string.Empty;
        var mauiItems = isMauiWindows
            ? "  <ItemGroup>\n" +
              "    <MauiXaml Include=\"App.xaml\" />\n" +
              "    <MauiXaml Include=\"MainPage.xaml\" />\n" +
              "    <MauiXaml Include=\"AppShell.xaml\" />\n" +
              "  </ItemGroup>\n"
            : string.Empty;
        var wasmProperties = string.Equals(runtimeIdentifier, "browser-wasm", StringComparison.OrdinalIgnoreCase)
            ? "    <UseMonoRuntime>true</UseMonoRuntime>\n    <WasmBuildNative>false</WasmBuildNative>\n"
            : string.Empty;

        return $"""
<Project Sdk="{projectSdk}">
  <PropertyGroup>
    <OutputType>Exe</OutputType>
{startup}
{(isMauiWindows ? mauiProperties : $"    <TargetFramework>{targetFramework}</TargetFramework>\n")}
    <ImplicitUsings>enable</ImplicitUsings>
    <Nullable>enable</Nullable>
    <AllowUnsafeBlocks>true</AllowUnsafeBlocks>
{(isMauiWindows ? string.Empty : "    <EnableDefaultEmbeddedResourceItems>false</EnableDefaultEmbeddedResourceItems>\n")}
    <CopyLocalLockFileAssemblies>true</CopyLocalLockFileAssemblies>
    <RestoreIgnoreFailedSources>true</RestoreIgnoreFailedSources>
    <UseAppHost>{useAppHost.ToString().ToLowerInvariant()}</UseAppHost>
    <SelfContained>{CompilePublishLayoutContext.IncludeRuntime.ToString().ToLowerInvariant()}</SelfContained>
    <PublishSingleFile>{publishSingleFile.ToString().ToLowerInvariant()}</PublishSingleFile>
{wasmProperties}
    <NuGetAudit>{(ApplicationSecurityModeContext.Current != ApplicationSecurityMode.Off).ToString().ToLowerInvariant()}</NuGetAudit>
    <NuGetAuditMode>all</NuGetAuditMode>
    <NuGetAuditLevel>low</NuGetAuditLevel>
    <WarningsNotAsErrors>NU1901;NU1902;NU1903;NU1904;$(WarningsNotAsErrors)</WarningsNotAsErrors>
{androidProperties}{(isMauiWindows ? string.Empty : $"    <RuntimeIdentifier>{runtimeIdentifier ?? string.Empty}</RuntimeIdentifier>\n")}
  </PropertyGroup>
{(isAndroid ? "  <ItemGroup>\n    <AndroidResource Include=\"Resources\\values\\styles.xml\" Condition=\"Exists('Resources\\values\\styles.xml')\" />\n  </ItemGroup>\n" : string.Empty)}
{packageItems}{items}{mauiItems}{mauiWindowsFiles}</Project>
""";
    }

    private static void StageDesktopDependencies(string outputRoot)
    {
        var desktopAssembly = typeof(XPScript.UI.Desktop.DesktopFormHost).Assembly.Location;
        var directory = Path.GetDirectoryName(desktopAssembly)
            ?? throw new CompilerException("Desktop UI runtime assembly directory is unavailable for the run fast path.");
        var required = new[]
        {
            "XPScript.UI.Desktop.dll",
            "Avalonia.Base.dll",
            "Avalonia.Controls.dll",
            "Avalonia.Desktop.dll",
            "Avalonia.Themes.Fluent.dll",
            "Avalonia.Controls.WebView.dll"
        };
        var xamlMcpEnabled = Environment.GetEnvironmentVariable("XPSCRIPT_XAML_MCP") == "1";
        if (xamlMcpEnabled)
            required = [.. required, "XamlMcp.Avalonia.dll"];
        foreach (var name in required)
        {
            var source = Path.Combine(directory, name);
            if (!File.Exists(source))
                throw new CompilerException("Desktop UI dependency is unavailable for the run fast path: " + name);
        }

        // Avalonia.Desktop selects the platform backend at runtime. The compile-time
        // references above are not the complete runtime closure: Win32/X11/Native,
        // Skia and HarfBuzz assemblies are loaded only when Avalonia starts.
        // Stage the desktop runtime closure from the already restored CLI/compiler
        // output instead of forcing the fast path through another MSBuild restore.
        var runtimeNames = Directory.EnumerateFiles(directory, "*.dll", SearchOption.TopDirectoryOnly)
            .Where(path =>
            {
                var name = Path.GetFileName(path);
                return name.Equals("XPScript.UI.Desktop.dll", StringComparison.OrdinalIgnoreCase) ||
                       (xamlMcpEnabled && name.Equals("XamlMcp.Avalonia.dll", StringComparison.OrdinalIgnoreCase)) ||
                       name.StartsWith("Avalonia.", StringComparison.OrdinalIgnoreCase) ||
                       name.StartsWith("SkiaSharp", StringComparison.OrdinalIgnoreCase) ||
                       name.StartsWith("HarfBuzzSharp", StringComparison.OrdinalIgnoreCase) ||
                       name.StartsWith("MicroCom.Runtime", StringComparison.OrdinalIgnoreCase) ||
                       name.StartsWith("Tmds.DBus.Protocol", StringComparison.OrdinalIgnoreCase);
            });

        foreach (var source in runtimeNames)
        {
            var target = Path.Combine(outputRoot, Path.GetFileName(source));
            CompilerSecureFileCopy.CopyValidatedRegularFile(source, target, "Desktop UI runtime dependency");
            CompilerPathSecurity.HardenTemporaryFile(target);
        }

        var runtimes = Path.Combine(directory, "runtimes");
        if (Directory.Exists(runtimes))
        {
            foreach (var source in Directory.EnumerateFiles(runtimes, "*", SearchOption.AllDirectories))
            {
                var relative = Path.GetRelativePath(runtimes, source);
                var target = Path.Combine(outputRoot, "runtimes", relative);
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                CompilerSecureFileCopy.CopyValidatedRegularFile(source, target, "Desktop UI native runtime dependency");
                CompilerPathSecurity.HardenTemporaryFile(target);

                // Native libraries are resolved from the application's base directory
                // by the run fast path. Also flatten the native asset for the current
                // process RID so DllImport("libSkiaSharp") can find it directly.
                if (relative.Contains(Path.DirectorySeparatorChar + "native" + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                {
                    var flatTarget = Path.Combine(outputRoot, Path.GetFileName(source));
                    CompilerSecureFileCopy.CopyValidatedRegularFile(source, flatTarget, "Desktop UI native runtime dependency");
                    CompilerPathSecurity.HardenTemporaryFile(flatTarget);
                }
            }
        }
    }

    private static void StageNativeDependencies(
        string sourcePath,
        string outputRoot,
        IReadOnlyList<NativeDependencyPackager.Dependency> dependencies,
        IReadOnlyList<AstDependencyDirectiveCollector.NativeReference> references)
    {
        var sourceDirectory = Path.GetFullPath(Path.GetDirectoryName(Path.GetFullPath(sourcePath)) ?? Environment.CurrentDirectory);
        var seen = new HashSet<string>(OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
        foreach (var dependency in dependencies)
        {
            var source = CompilerPathSecurity.ResolveApplicationLocalNativeFile(sourceDirectory, dependency.DeclaredPath);
            CopyNative(source, Path.Combine(outputRoot, dependency.LoadName), seen);
        }
        foreach (var reference in references)
        {
            var source = CompilerPathSecurity.ResolveProjectLocalFile(sourceDirectory, reference.DeclaredPath, "ReferenceNative");
            CopyNative(source, Path.Combine(outputRoot, Path.GetFileName(source)), seen);
        }
    }

    private static void CopyNative(string source, string target, HashSet<string> seen)
    {
        var fileName = Path.GetFileName(target);
        if (!File.Exists(source)) throw new CompilerException("Native dependency was not found: " + Path.GetFileName(source));
        if (!seen.Add(fileName)) throw new CompilerException("Multiple run dependencies would use the same file name: " + fileName);
        CompilerSecureFileCopy.CopyValidatedRegularFile(source, target, "Native dependency");
        CompilerPathSecurity.HardenTemporaryFile(target);
    }

    private static string EscapeXml(string value) => SecurityElement.Escape(value) ?? string.Empty;
}
