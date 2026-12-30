using System.Diagnostics;
using System.Security;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using XPScript.Compiler;
using XPScript.Compiler.Syntax;
using XPScript.UI.Browser;
using XPScript.Web.Runtime;

namespace XPScript.Web.Compiler;

public sealed class XpsBrowserWasmCompiler
{
    private const string Platform = "browser-wasm";
    private readonly string _webRoot;
    private readonly string _cacheRoot;
    private readonly SemaphoreSlim _buildGate = new(1, 1);

    public XpsBrowserWasmCompiler(string webRoot)
    {
        _webRoot = Path.GetFullPath(webRoot);
        _cacheRoot = Path.Combine(_webRoot, ".xpscript-cache", "wasm");
    }

    public static async Task<bool> IsBrowserWasmAsync(string sourcePath, CancellationToken cancellationToken = default)
    {
        var source = await File.ReadAllTextAsync(sourcePath, cancellationToken).ConfigureAwait(false);
        var syntax = new DeclarationParser(source).ParseCompilationUnit();
        return string.Equals(XpsWebSourceTransforms.ParseRouteMetadata(source, syntax).Platform, Platform, StringComparison.OrdinalIgnoreCase);
    }

    public async Task<XpsBrowserWasmBundle> GetOrBuildAsync(string sourcePath, CancellationToken cancellationToken = default)
    {
        sourcePath = Path.GetFullPath(sourcePath);
        EnsureInsideWebRoot(sourcePath);
        var source = await File.ReadAllTextAsync(sourcePath, cancellationToken).ConfigureAwait(false);
        var syntax = new DeclarationParser(source).ParseCompilationUnit();
        var parsed = XpsWebSourceTransforms.ParseRouteMetadata(source, syntax);
        if (!string.Equals(parsed.Platform, Platform, StringComparison.OrdinalIgnoreCase))
            throw new XpsWebCompilationException("Source is not marked [Platform:browser-wasm].");

        var compilerIdentity = typeof(XpsBrowserWasmCompiler).Assembly.ManifestModule.ModuleVersionId.ToString("N");
        var assetFingerprint = UIFormAppAssets.ComputeFingerprint(sourcePath);
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(source + "\0" + compilerIdentity + "\0" + assetFingerprint + "\0" + SelectedTargetFramework())));
        var sourceKey = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Path.GetRelativePath(_webRoot, sourcePath).Replace('\\', '/').ToLowerInvariant())))[..24];
        var bundleRoot = Path.Combine(_cacheRoot, sourceKey, hash);
        var appRoot = Path.Combine(bundleRoot, "app");
        var marker = Path.Combine(bundleRoot, "source.sha256");
        if (File.Exists(marker) && IsValidAppRoot(appRoot)) return new XpsBrowserWasmBundle(sourcePath, hash, appRoot);

        await _buildGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        string? workspace = null;
        try
        {
            if (File.Exists(marker) && IsValidAppRoot(appRoot)) return new XpsBrowserWasmBundle(sourcePath, hash, appRoot);
            workspace = CreateBuildWorkspace();
            var publishRoot = Path.Combine(workspace, "pub");
            TryDelete(appRoot);
            Directory.CreateDirectory(publishRoot);
            var browserSource = XpsWebSourceTransforms.EnsureEntryPoint(parsed.Source, parsed.Routes);
            var generated = await AstCompiler.GenerateRestrictedSourceAsync(browserSource, sourcePath,
                Path.Combine(workspace, "ast-emission"), Platform, [_webRoot], cancellationToken).ConfigureAwait(false);
            generated = generated.Replace("XPScript.UI.Desktop.DesktopFormHost, XPScript.UI.Desktop", "XPScript.UI.Browser.BrowserFormHost, XPScript.UI.Browser", StringComparison.Ordinal);
            generated = AstCompiler.EnsureUiComponentHierarchy(generated);
            // The restricted browser transpiler can emit attachment API calls
            // without the companion API class when the V3 collection runtime is
            // already present. Ensure the generated browser module is complete.
            generated = AstCompiler.EnsureAttachmentRuntime(generated, includeNativeDatabaseProviders: false);
            await File.WriteAllTextAsync(Path.Combine(workspace, "Generated.cs"), generated, cancellationToken).ConfigureAwait(false);
            // Generated #line directives retain the original XPScript filename.
            // Stage that source beside the generated file so Roslyn can resolve
            // diagnostics during the isolated browser build.
            File.Copy(sourcePath, Path.Combine(workspace, Path.GetFileName(sourcePath)), overwrite: true);
            var usesExtendedArchive = generated.Contains("XPScriptExtendedArchive", StringComparison.Ordinal);
            await File.WriteAllTextAsync(Path.Combine(workspace, "BrowserApp.csproj"), BuildProjectForWebAssemblySdk(typeof(BrowserFormHost).Assembly.Location, usesExtendedArchive), cancellationToken).ConfigureAwait(false);
            await File.WriteAllTextAsync(Path.Combine(workspace, "main.js"), MainJs, cancellationToken).ConfigureAwait(false);
            await File.WriteAllTextAsync(Path.Combine(workspace, "xpscript-browser.js"), BrowserModuleSource(), cancellationToken).ConfigureAwait(false);
            await File.WriteAllTextAsync(Path.Combine(workspace, "index.html"), BuildIndexHtml(sourcePath), cancellationToken).ConfigureAwait(false);
            var targetFramework = SelectedTargetFramework();
            await RunDotNetAsync(workspace, ["restore", "BrowserApp.csproj", "--nologo", $"-p:TargetFramework={targetFramework}", "-p:UseMonoRuntime=true", "-p:GenerateRuntimeConfigurationFiles=true", "-p:WasmGenerateAppBundle=true", "-p:NuGetAudit=false", "-p:RestoreIgnoreFailedSources=true"], cancellationToken).ConfigureAwait(false);
            await RunDotNetAsync(workspace, ["publish", "BrowserApp.csproj", "-c", "Release", "--no-restore", "--nologo", $"-p:TargetFramework={targetFramework}", "-p:UseMonoRuntime=true", "-p:GenerateRuntimeConfigurationFiles=true", "-p:WasmGenerateAppBundle=true", "-p:NuGetAudit=false", "-o", publishRoot], cancellationToken).ConfigureAwait(false);
            NormalizePublishedLayout(publishRoot);
            var builtAppRoot = ResolveBuiltAppRoot(publishRoot, workspace);
            EnsureBrowserRuntimeBundle(builtAppRoot, targetFramework);
            CopyDirectory(builtAppRoot, appRoot);
            // Some SDK versions emit the complete AppBundle beside a partial
            // publish layout. Copy the framework directory explicitly from
            // the resolved complete root so the browser never receives a
            // mixed bundle (for example dotnet.js from pub and only one wasm).
            var frameworkSource = Path.Combine(builtAppRoot, "_framework");
            var frameworkTarget = Path.Combine(appRoot, "_framework");
            if (!Directory.Exists(frameworkSource))
                throw new XpsWebCompilationException("browser-wasm AppBundle is missing its _framework directory.");
            CopyDirectory(frameworkSource, frameworkTarget);
            await File.WriteAllTextAsync(Path.Combine(appRoot, "index.html"), BuildIndexHtml(sourcePath), cancellationToken).ConfigureAwait(false);
            await File.WriteAllTextAsync(Path.Combine(appRoot, "main.js"), MainJs, cancellationToken).ConfigureAwait(false);
            await File.WriteAllTextAsync(Path.Combine(appRoot, "xpscript-browser.js"), BrowserModuleSource(), cancellationToken).ConfigureAwait(false);
            if (UIFormAppAssets.UsesUIForm(sourcePath)) UIFormAppAssets.CopyAssetsToDirectory(sourcePath, appRoot);
            if (!IsValidAppRoot(appRoot)) throw new XpsWebCompilationException("browser-wasm persisted app bundle is incomplete.");
            await File.WriteAllTextAsync(marker, hash, cancellationToken).ConfigureAwait(false);
            return new XpsBrowserWasmBundle(sourcePath, hash, appRoot);
        }
        finally { if (workspace is not null) TryDelete(workspace); _buildGate.Release(); }
    }

    private static string CreateBuildWorkspace()
    {
        var configuredRoot = Environment.GetEnvironmentVariable("XPSCRIPT_TEMP_ROOT");
        var baseRoot = string.IsNullOrWhiteSpace(configuredRoot)
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "XPScript")
            : Path.GetFullPath(configuredRoot);
        var path = Path.Combine(baseRoot, "wasm-build", "browser", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(path);
        return path;
    }
    private static bool IsValidAppRoot(string appRoot) =>
        Directory.Exists(appRoot) &&
        File.Exists(Path.Combine(appRoot, "main.js")) &&
        HasBrowserFramework(Path.Combine(appRoot, "_framework"));
    private static void NormalizePublishedLayout(string root)
    {
        var framework = Path.Combine(root, "_framework");
        if (File.Exists(Path.Combine(root, "dotnet.js")) && !Directory.Exists(framework))
        {
            Directory.CreateDirectory(framework);
            foreach (var file in Directory.EnumerateFiles(root))
            {
                var name = Path.GetFileName(file);
                if (name is "index.html" or "main.js" or "xpscript-browser.js") continue;
                File.Move(file, Path.Combine(framework, name));
            }
        }
    }
    private static string ResolveBuiltAppRoot(params string[] searchRoots)
    {
        foreach (var searchRoot in searchRoots)
        {
            if (!Directory.Exists(searchRoot)) continue;
            // The SDK can emit a partial publish directory beside its runnable AppBundle.
            var framework = Directory.EnumerateDirectories(Path.GetFullPath(searchRoot), "_framework", SearchOption.AllDirectories)
                .Where(HasBrowserFramework)
                .OrderByDescending(path => File.Exists(Path.Combine(path, "dotnet.boot.js")) ||
                    File.ReadAllText(Path.Combine(path, "dotnet.js")).Contains("/*json-start*/", StringComparison.Ordinal))
                .FirstOrDefault();
            if (framework is not null)
                return Path.GetDirectoryName(framework)!;
        }
        throw new XpsWebCompilationException("browser-wasm build output did not contain a framework bundle with System.Private.CoreLib.");
    }
    private static bool HasBrowserFramework(string frameworkDirectory) =>
        Directory.Exists(frameworkDirectory) &&
        File.Exists(Path.Combine(frameworkDirectory, "dotnet.js")) &&
        (File.Exists(Path.Combine(frameworkDirectory, "dotnet.native.wasm")) ||
         Directory.EnumerateFiles(frameworkDirectory, "dotnet.native.*.wasm", SearchOption.TopDirectoryOnly).Any()) &&
        Directory.EnumerateFiles(frameworkDirectory, "System.Private.CoreLib.*", SearchOption.TopDirectoryOnly)
            .Any(path => Path.GetExtension(path) is ".dll" or ".wasm");

    internal static void EnsureBrowserRuntimeBundle(string appRoot, string targetFramework)
    {
        var framework = Path.Combine(appRoot, "_framework");
        if (!Directory.Exists(framework) || File.Exists(Path.Combine(framework, "dotnet.boot.js"))) return;
        var dotnetModule = Path.Combine(framework, "dotnet.js");
        if (File.Exists(dotnetModule) && File.ReadAllText(dotnetModule).Contains("/*json-start*/", StringComparison.Ordinal)) return;

        var major = Regex.Match(targetFramework, @"^net(?<major>\d+)", RegexOptions.CultureInvariant).Groups["major"].Value;
        var dotnetRoots = new[]
        {
            Environment.GetEnvironmentVariable("DOTNET_ROOT"),
            Environment.GetEnvironmentVariable("DOTNET_ROOT(x86)"),
            Path.GetDirectoryName(Environment.ProcessPath),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "dotnet")
        }.Where(path => !string.IsNullOrWhiteSpace(path)).Select(path => Path.GetFullPath(path!)).Distinct(StringComparer.OrdinalIgnoreCase);
        var runtimePack = dotnetRoots
            .Select(root => Path.Combine(root, "packs", "Microsoft.NETCore.App.Runtime.Mono.browser-wasm"))
            .FirstOrDefault(Directory.Exists);
        var runtimeRoot = Directory.Exists(runtimePack)
            ? Directory.EnumerateDirectories(runtimePack).Where(path => Path.GetFileName(path).StartsWith(major + ".", StringComparison.Ordinal)).OrderByDescending(path => path, StringComparer.OrdinalIgnoreCase).FirstOrDefault()
            : null;
        var native = runtimeRoot is null ? null : Path.Combine(runtimeRoot, "runtimes", "browser-wasm", "native");
        if (native is null || !File.Exists(Path.Combine(native, "dotnet.native.js")) || !File.Exists(Path.Combine(native, "dotnet.runtime.js")))
            throw new XpsWebCompilationException($"The .NET {major} browser runtime is installed, but its WASM runtime modules could not be located.");

        foreach (var name in new[] { "dotnet.js", "dotnet.native.js", "dotnet.runtime.js", "dotnet.diagnostics.js", "dotnet.native.wasm" })
        {
            var source = Path.Combine(native, name);
            if (File.Exists(source)) File.Copy(source, Path.Combine(framework, name), true);
        }

        var assemblyFiles = Directory.EnumerateFiles(framework, "*.dll", SearchOption.TopDirectoryOnly)
            .Select(path => new Dictionary<string, object?> { ["name"] = Path.GetFileName(path) })
            .ToArray();
        var applicationAssemblyNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "XPScript.BrowserApp.dll",
            "XPScript.UI.Browser.dll"
        };
        var coreAssemblies = assemblyFiles.Where(asset => !applicationAssemblyNames.Contains((string)asset["name"]!)).ToArray();
        var managedAssemblies = assemblyFiles.Where(asset => applicationAssemblyNames.Contains((string)asset["name"]!)).ToArray();
        var isModernBoot = int.TryParse(major, out var majorVersion) && majorVersion >= 11;
        var assets = new List<Dictionary<string, object?>>
        {
            new() { ["name"] = "dotnet.native.wasm", ["behavior"] = "dotnetwasm", ["isCore"] = true },
            new() { ["name"] = "dotnet.native.js", ["behavior"] = "js-module-native", ["isCore"] = true },
            new() { ["name"] = "dotnet.runtime.js", ["behavior"] = "js-module-runtime", ["isCore"] = true },
            new() { ["name"] = "dotnet.diagnostics.js", ["behavior"] = "js-module-diagnostics", ["isCore"] = true }
        };
        assets.AddRange(coreAssemblies.Select(asset => new Dictionary<string, object?>
        {
            ["name"] = asset["name"], ["behavior"] = "assembly", ["isCore"] = true
        }));
        assets.AddRange(managedAssemblies.Select(asset => new Dictionary<string, object?>
        {
            ["name"] = asset["name"], ["behavior"] = "assembly", ["isCore"] = false
        }));
        var resources = new Dictionary<string, object?>
        {
            ["jsModuleNative"] = new[] { new Dictionary<string, object?> { ["name"] = "dotnet.native.js" } },
            ["jsModuleRuntime"] = new[] { new Dictionary<string, object?> { ["name"] = "dotnet.runtime.js" } },
            ["jsModuleDiagnostics"] = new[] { new Dictionary<string, object?> { ["name"] = "dotnet.diagnostics.js" } },
            ["wasmNative"] = new[] { new Dictionary<string, object?> { ["name"] = "dotnet.native.wasm" } },
            ["coreAssembly"] = coreAssemblies,
            ["assembly"] = managedAssemblies
        };
        var config = new Dictionary<string, object?>
        {
            ["mainAssemblyName"] = "XPScript.BrowserApp.dll",
            ["assets"] = isModernBoot ? assets : null,
            ["resources"] = resources,
            ["debugLevel"] = 0,
            ["globalizationMode"] = "invariant"
        };
        var boot = "export const config = " + JsonSerializer.Serialize(config) + ";" + Environment.NewLine;
        File.WriteAllText(Path.Combine(framework, "dotnet.boot.js"), boot);
    }
    private static void CopyDirectory(string sourceDirectory, string destinationDirectory)
    {
        var sourceRoot = Path.GetFullPath(sourceDirectory); var destinationRoot = Path.GetFullPath(destinationDirectory);
        if (Directory.Exists(destinationRoot)) Directory.Delete(destinationRoot, true); Directory.CreateDirectory(destinationRoot);
        foreach (var directory in Directory.EnumerateDirectories(sourceRoot, "*", SearchOption.AllDirectories)) Directory.CreateDirectory(Path.Combine(destinationRoot, Path.GetRelativePath(sourceRoot, directory)));
        foreach (var file in Directory.EnumerateFiles(sourceRoot, "*", SearchOption.AllDirectories)) { var destination = Path.Combine(destinationRoot, Path.GetRelativePath(sourceRoot, file)); Directory.CreateDirectory(Path.GetDirectoryName(destination)!); File.Copy(file, destination, true); }
    }
    private string BuildIndexHtml(string sourcePath) => IndexHtml
        .Replace("__XPSCRIPT_BASE_HREF__", "/" + Uri.EscapeDataString(Path.GetFileName(sourcePath)) + "/", StringComparison.Ordinal)
        .Replace("__XPSCRIPT_BOOTSTRAP__", UIFormAppAssets.UsesUIForm(sourcePath) ? "<link href=\"https://cdn.jsdelivr.net/npm/bootstrap@5.3.8/dist/css/bootstrap.min.css\" rel=\"stylesheet\">" : string.Empty, StringComparison.Ordinal);
    private void EnsureInsideWebRoot(string path) { var relative = Path.GetRelativePath(_webRoot, path); if (relative == ".." || relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal)) throw new XpsWebCompilationException("browser-wasm source resolves outside the web root."); }
    private static string BuildProject(string browserRuntimeAssemblyPath, bool usesExtendedArchive)
    {
        var escaped = SecurityElement.Escape(browserRuntimeAssemblyPath) ?? throw new XpsWebCompilationException("Unable to encode browser runtime path.");
        var archiveItems = usesExtendedArchive
            ? "<PackageReference Include=\"SharpCompress\" Version=\"" + ApplicationDependencyCatalog.ResolveVersion("SharpCompress", ApplicationDependencyCatalog.SharpCompressVersion) + "\" /><TrimmerRootAssembly Include=\"SharpCompress\" />"
            : string.Empty;
        return "<Project Sdk=\"Microsoft.NET.Sdk\"><PropertyGroup><TargetFramework>net10.0</TargetFramework><RuntimeIdentifier>browser-wasm</RuntimeIdentifier><SelfContained>true</SelfContained><PublishTrimmed>false</PublishTrimmed><GenerateRuntimeConfigurationFiles>false</GenerateRuntimeConfigurationFiles><OutputType>Exe</OutputType><StartupObject>Program</StartupObject><AllowUnsafeBlocks>true</AllowUnsafeBlocks><WasmMainJSPath>main.js</WasmMainJSPath><Nullable>enable</Nullable><ImplicitUsings>enable</ImplicitUsings><NoWarn>CA1416;CS8600;CS8601;CS8603;CS8618;$(NoWarn)</NoWarn><AssemblyName>XPScript.BrowserApp</AssemblyName></PropertyGroup><ItemGroup><Reference Include=\"XPScript.UI.Browser\"><HintPath>" + escaped + "</HintPath><Private>true</Private></Reference><TrimmerRootAssembly Include=\"XPScript.UI.Browser\" />" + archiveItems + "<Content Include=\"index.html\" CopyToOutputDirectory=\"PreserveNewest\" CopyToPublishDirectory=\"PreserveNewest\" /><Content Include=\"main.js\" CopyToOutputDirectory=\"PreserveNewest\" CopyToPublishDirectory=\"PreserveNewest\" /><Content Include=\"xpscript-browser.js\" CopyToOutputDirectory=\"PreserveNewest\" CopyToPublishDirectory=\"PreserveNewest\" /></ItemGroup></Project>";
    }
    private static string BuildProjectForWebAssemblySdk(string browserRuntimeAssemblyPath, bool usesExtendedArchive) =>
        BuildProject(browserRuntimeAssemblyPath, usesExtendedArchive)
            .Replace("Microsoft.NET.Sdk\"", "Microsoft.NET.Sdk.WebAssembly\"", StringComparison.Ordinal)
            .Replace("<WasmMainJSPath>main.js</WasmMainJSPath>", "<WasmMainJSPath>main.js</WasmMainJSPath><WasmBuildNative>false</WasmBuildNative>", StringComparison.Ordinal)
            .Replace("<TargetFramework>net10.0</TargetFramework>", "<TargetFramework>" + SelectedTargetFramework() + "</TargetFramework>", StringComparison.Ordinal);

    private static string SelectedTargetFramework() =>
        Environment.GetEnvironmentVariable("XPSCRIPT_TARGET_FRAMEWORK") is { Length: > 0 } value ? value : "net10.0";

    private static async Task RunDotNetAsync(string workingDirectory, IReadOnlyList<string> arguments, CancellationToken cancellationToken)
    {
        CopySdkSelectionFile(workingDirectory);
        var psi = new ProcessStartInfo { FileName = "dotnet", WorkingDirectory = workingDirectory, UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true }; foreach (var argument in arguments) psi.ArgumentList.Add(argument);
        // Keep generated SDK invocations isolated from the host profile. In
        // restricted Windows environments the default CLI telemetry lookup
        // touches HKCU and aborts before the WASM build even starts.
        var cliHome = Path.Combine(workingDirectory, "dotnet-home");
        Directory.CreateDirectory(cliHome);
        psi.Environment["DOTNET_CLI_HOME"] = cliHome;
        psi.Environment["DOTNET_SKIP_FIRST_TIME_EXPERIENCE"] = "1";
        psi.Environment["DOTNET_CLI_TELEMETRY_OPTOUT"] = "1";
        psi.Environment["DOTNET_NOLOGO"] = "1";
        using var process = Process.Start(psi) ?? throw new XpsWebCompilationException("Unable to start dotnet for browser-wasm compilation."); var stdout = process.StandardOutput.ReadToEndAsync(cancellationToken); var stderr = process.StandardError.ReadToEndAsync(cancellationToken); await process.WaitForExitAsync(cancellationToken).ConfigureAwait(false); var output = await stdout.ConfigureAwait(false) + Environment.NewLine + await stderr.ConfigureAwait(false); if (process.ExitCode != 0) { var details = Redact(output, workingDirectory); if (details.Contains("browser-wasm", StringComparison.OrdinalIgnoreCase) || details.Contains("wasm-tools", StringComparison.OrdinalIgnoreCase) || details.Contains("Microsoft.NETCore.App.Runtime.Mono.browser-wasm", StringComparison.OrdinalIgnoreCase)) throw new XpsWebCompilationException("Browser WASM requires the matching .NET WASM workload, but it is not available. XPScript does not install workloads; install it separately and retry." + Environment.NewLine + details); throw new XpsWebCompilationException("browser-wasm build failed." + Environment.NewLine + details); }
    }
    private static void CopySdkSelectionFile(string workingDirectory)
    {
        var source = Path.Combine(Directory.GetCurrentDirectory(), "global.json");
        if (File.Exists(source)) File.Copy(source, Path.Combine(workingDirectory, "global.json"), overwrite: true);
    }
    private static string Redact(string value, string workspace) { var result = value.Replace(workspace, "<wasm-build>", StringComparison.OrdinalIgnoreCase); return result.Length <= 16_384 ? result : result[..16_384] + Environment.NewLine + "<diagnostics truncated>"; }
    private static void TryDelete(string path) { try { if (Directory.Exists(path)) Directory.Delete(path, true); } catch { } }
    private static string BrowserModuleSource()
    {
        var source = BrowserModuleJs.Replace(
            "editor.addEventListener('change',async()=>{",
            "editor.addEventListener((type==='lookupfield'||type==='autocompletefield')?'input':'change',async()=>{",
            StringComparison.Ordinal);
        source = source.Replace(
            "export function renderForm(requestJson){",
            "function applyLookupOptions(request,root){for(const f of request.fields||[]){const t=fieldType(f);if(t!=='lookupfield'&&t!=='autocompletefield')continue;const e=(root||document).querySelector('[name=\\\"'+CSS.escape(String(f.name||''))+'\\\"]');if(!e)continue;const id='xps_'+String(f.name||'')+'_options';let d=e._xpsOptionList||root?.querySelector('#'+CSS.escape(id))||document.getElementById(id);if(!d){d=document.createElement('datalist');}d.id=id;if(!d.isConnected)document.body.appendChild(d);e.setAttribute('list',id);d.replaceChildren();for(const v of f.options||[]){const o=document.createElement('option');o.value=String(v?.value??v);o.label=String(v?.text??v?.tag??o.value);o.textContent=o.label;d.appendChild(o);}}}\nfunction enableRemoteLookups(request,root){for(const f of request.fields||[]){if(!f.dataSourceUrl&&!f.onSearchHandler)continue;const e=(root||document).querySelector('[name=\\\"'+CSS.escape(String(f.name||''))+'\\\"]');if(!e)continue;if(f.onSearchHandler)e.addEventListener('input',async()=>{if(typeof eventDispatcher!=='function')return;try{const result=await eventDispatcher('search:'+String(f.name||''),String(e.value||''));if(!result)return;const state=JSON.parse(result);request.fields=mergeByName(request.fields||[],state.fields||[]);request.buttons=mergeByName(request.buttons||[],state.buttons||[]);applyLookupOptions(request,root);}catch(error){if(root){root.dataset.xpscriptError=String(error?.message||error||'UI lookup callback failed').slice(0,2048);root.dispatchEvent(new CustomEvent('xpscript:form-error'));}}});if(f.dataSourceUrl){const refresh=async()=>{if(typeof eventDispatcher!=='function')return;try{const result=await eventDispatcher('change:'+String(f.name||''),String(e.value||''));if(!result)return;const state=JSON.parse(result);request.fields=mergeByName(request.fields||[],state.fields||[]);request.buttons=mergeByName(request.buttons||[],state.buttons||[]);renderForm(JSON.stringify(request),root);}catch{}};e.addEventListener('input',refresh);e.addEventListener('change',refresh);}}}\nexport function renderForm(requestJson){",
            StringComparison.Ordinal);
        source = source.Replace(
            "if(type==='spacer'){const e=document.createElement('div');e.className='xpscript-uiform-spacer';e.style.height='1rem';return e;}",
            "if(type==='spacer'){const e=document.createElement('div');e.className='xpscript-uiform-spacer';e.style.height='1rem';return e;}if(type==='progressbar'){const e=document.createElement('progress');e.className='form-progress';e.max=1;e.setAttribute('aria-label',String(field.label||field.name||'Progress'));const value=Math.max(0,Math.min(1,Number(field.progressValue)||0));e.setAttribute('aria-valuetext',String(value*100)+'%');if(field.progressIndeterminate===true)e.removeAttribute('value');else e.value=value;applyFieldState(field,e);return e;}if(type==='activityindicator'){const e=document.createElement('span');e.className='xpscript-uiform-activity'+(field.activityRunning===false?'':' is-running');e.setAttribute('role','progressbar');e.setAttribute('aria-label',String(field.label||field.name||'Activity'));e.setAttribute('aria-valuetext',field.activityRunning===false?'Not running':'In progress');e.setAttribute('aria-busy',String(field.activityRunning!==false));applyFieldState(field,e);return e;}if(type==='card'||type==='panel'||type==='scrollview'){const e=document.createElement('div');e.className='xpscript-uiform-container xpscript-uiform-'+type;e.style.padding='0.75rem';e.style.border='1px solid currentColor';e.style.borderRadius='0.5rem';if(type==='scrollview'){e.style.maxHeight='15rem';e.style.overflow='auto';}if(field.label){const h=document.createElement('div');h.textContent=String(field.label);h.style.fontWeight='600';e.appendChild(h);}if(Number(field.width)>0)e.style.width=String(field.width)+'px';if(Number(field.height)>0)e.style.height=String(field.height)+'px';return e;}",
            StringComparison.Ordinal);
        source = source.Replace(
            "const editors=new Map();",
            "const editors=new Map();const componentContainers=new Map();const componentNodes=new Map();const buttonNodes=new Map();for(const grid of request.grids||[]){const node=document.createElement('div');node.className='xpscript-uiform-grid';node.dataset.componentId=String(grid.id||grid.name||'');node.dataset.parentId=String(grid.parentId||'');node.dataset.siblingIndex=String(grid.siblingIndex||0);node.style.display='grid';node.style.gridTemplateColumns=`repeat(${Math.max(1,Number(grid.columns)||1)},minmax(0,1fr))`;node.style.gap='0.5rem';if(Number(grid.width)>0)node.style.width=String(grid.width)+'px';if(Number(grid.height)>0)node.style.height=String(grid.height)+'px';if(grid.visible===false)node.hidden=true;if(grid.enabled===false)node.setAttribute('aria-disabled','true');componentNodes.set(node.dataset.componentId,node);}for(const grid of request.grids||[]){const node=componentNodes.get(String(grid.id||grid.name||''));const parent=componentNodes.get(String(grid.parentId||''))||form;parent.appendChild(node);if(grid.layoutRow>0)node.style.gridRow=`${grid.layoutRow} / span ${Math.max(1,Number(grid.rowSpan)||1)}`;if(grid.layoutColumn>0)node.style.gridColumn=`${grid.layoutColumn} / span ${Math.max(1,Number(grid.columnSpan)||1)}`;}",
            StringComparison.Ordinal);
        source = source.Replace("if(Number(field.height)>0)e.style.height=String(field.height)+'px';return e;}", "if(Number(field.height)>0)e.style.height=String(field.height)+'px';if(field.font)e.style.fontFamily=String(field.font);if(Number(field.fontSize)>0)e.style.fontSize=String(field.fontSize)+'px';return e;}", StringComparison.Ordinal);
        source = source.Replace("if(Number(grid.height)>0)node.style.height=String(grid.height)+'px';if(grid.visible===false)", "if(Number(grid.height)>0)node.style.height=String(grid.height)+'px';if(grid.font)node.style.fontFamily=String(grid.font);if(Number(grid.fontSize)>0)node.style.fontSize=String(grid.fontSize)+'px';if(grid.visible===false)", StringComparison.Ordinal);
        source = source.Replace("if(Number(field.height)>0)wrap.style.height=String(field.height)+'px';if(field.visible===false)", "if(Number(field.height)>0)wrap.style.height=String(field.height)+'px';if(field.font)wrap.style.fontFamily=String(field.font);if(Number(field.fontSize)>0)wrap.style.fontSize=String(field.fontSize)+'px';if(field.visible===false)", StringComparison.Ordinal);
        source = source.Replace("actions.appendChild(button);buttonNodes.set(String(definition.name||''),button);", "if(definition.font)button.style.fontFamily=String(definition.font);if(Number(definition.fontSize)>0)button.style.fontSize=String(definition.fontSize)+'px';actions.appendChild(button);buttonNodes.set(String(definition.name||''),button);", StringComparison.Ordinal);
        source = source.Replace(
            "(componentNodes.get(String(field.parentId||''))||componentContainers.get(String(field.parentId||''))||form).appendChild(wrap);if(field.layoutRow>0)wrap.style.gridRow=`${field.layoutRow} / span ${Math.max(1,Number(field.rowSpan)||1)}`;if(field.layoutColumn>0)wrap.style.gridColumn=`${field.layoutColumn} / span ${Math.max(1,Number(field.columnSpan)||1)}`;if(field.schemaValidationError)",
            "wrap.dataset.componentId=String(field.id||field.name||'');wrap.dataset.parentId=String(field.parentId||'');wrap.dataset.siblingIndex=String(field.siblingIndex||0);wrap.dataset.xpsOwnVisible=String(field.visible!==false);wrap.dataset.xpsOwnEnabled=String(field.enabled!==false);if(Number(field.width)>0)wrap.style.width=String(field.width)+'px';if(Number(field.height)>0)wrap.style.height=String(field.height)+'px';if(field.visible===false)wrap.hidden=true;if(field.id&&(type==='card'||type==='panel'||type==='scrollview'))componentContainers.set(String(field.id),editor);(componentNodes.get(String(field.parentId||''))||componentContainers.get(String(field.parentId||''))||form).appendChild(wrap);if(field.layoutRow>0)wrap.style.gridRow=`${field.layoutRow} / span ${Math.max(1,Number(field.rowSpan)||1)}`;if(field.layoutColumn>0)wrap.style.gridColumn=`${field.layoutColumn} / span ${Math.max(1,Number(field.columnSpan)||1)}`;if(field.schemaValidationError)",
            StringComparison.Ordinal);
        source = source.Replace(
            "const wrap=document.createElement('div');if(field.columnSpan)",
            "const wrap=document.createElement('div');if(field.label){const label=document.createElement('label');label.textContent=String(field.label);label.htmlFor='xps_'+String(field.id||field.name||'');label.style.display='block';label.style.fontWeight='600';wrap.appendChild(label);}if(field.tabName){wrap.setAttribute('data-xps-tab-panel',String(field.tabName));const activeTab=String(request.activeTab||request.tabs?.[0]?.name||'');if(String(field.tabName)!==activeTab)wrap.style.display='none';}if(field.columnSpan)",
            StringComparison.Ordinal);
        source = source.Replace(
            "root.appendChild(actions);}return JSON.stringify({result:'Pending',values:{}});}",
            "root.appendChild(actions);}for(const definition of request.buttons||[]){const button=buttonNodes.get(String(definition.name||''));if(!button)continue;button.dataset.componentId=String(definition.id||definition.name||'');button.dataset.parentId=String(definition.parentId||'');button.dataset.siblingIndex=String(definition.siblingIndex||0);if(definition.layoutRow>0)button.style.gridRow=`${definition.layoutRow} / span ${Math.max(1,Number(definition.rowSpan)||1)}`;if(definition.layoutColumn>0)button.style.gridColumn=`${definition.layoutColumn} / span ${Math.max(1,Number(definition.columnSpan)||1)}`;const parent=componentNodes.get(String(definition.parentId||''));if(parent)parent.appendChild(button);}applyLookupOptions(request,root);enableRemoteLookups(request,root);return JSON.stringify({result:'Pending',values:{}});}",
            StringComparison.Ordinal);
        source = source.Replace(
            "actions.appendChild(button);",
            "actions.appendChild(button);buttonNodes.set(String(definition.name||''),button);",
            StringComparison.Ordinal);
        source = source.Replace("renderForm(requestJson){", "renderForm(requestJson, targetRoot = null){", StringComparison.Ordinal)
            .Replace("const root=document.getElementById('xpscript-app');", "const root=targetRoot||document.getElementById('xpscript-app');", StringComparison.Ordinal)
            .Replace("renderForm(JSON.stringify(request));", "renderForm(JSON.stringify(request),root);", StringComparison.Ordinal);
        source = source.Replace("const collectValues=()=>{", "renderTabs(request,form);const collectValues=()=>{", StringComparison.Ordinal)
            .Replace("request.fields=mergeByName(request.fields||[],state.fields||[]);request.buttons=mergeByName(request.buttons||[],state.buttons||[]);if(Array.isArray(state.containers)){const byId=new Map(state.containers.map(item=>[String(item.id||'').toLowerCase(),item]));request.fields=(request.fields||[]).map(item=>{const update=byId.get(String(item.id||'').toLowerCase());return update?{...item,...update}:item;});}", "request.fields=mergeByName(request.fields||[],state.fields||[]);request.buttons=mergeByName(request.buttons||[],state.buttons||[]);if(Array.isArray(state.containers)){const byId=new Map(state.containers.map(item=>[String(item.id||'').toLowerCase(),item]));request.fields=(request.fields||[]).map(item=>{const update=byId.get(String(item.id||'').toLowerCase());return update?{...item,...update}:item;});}if(Array.isArray(state.grids)){const byId=new Map(state.grids.map(item=>[String(item?.id||'').toLowerCase(),item]));request.grids=(request.grids||[]).map(item=>{const update=byId.get(String(item?.id||'').toLowerCase());return update?{...item,...update}:item;});}if(Array.isArray(state.tabs))request.tabs=state.tabs;if(state.tabPlacement)request.tabPlacement=state.tabPlacement;if(state.activeTab)request.activeTab=state.activeTab;", StringComparison.Ordinal);
        source = source.Replace("if(tab.background)button.style.background=String(tab.background);if(tab.font)button.style.fontFamily=String(tab.font);if(tab.fontSize)button.style.fontSize=String(tab.fontSize)+'px';if(tab.bold)button.style.fontWeight='700';", "applyTabStyle(button,tab,String(tab.name)===active);", StringComparison.Ordinal)
            .Replace("for(const item of strip.querySelectorAll('[data-xps-tab]'))item.classList.toggle('active',item===button);", "for(const item of strip.querySelectorAll('[data-xps-tab]')){item.classList.toggle('active',item===button);const itemTab=request.tabs.find(candidate=>String(candidate.name)===String(item.getAttribute('data-xps-tab')));if(itemTab)applyTabStyle(item,itemTab,item===button);}", StringComparison.Ordinal);
        source = source.Replace("if(!e.multiple&&type!=='select')throw new Error('select.multiple could not be enabled');", "if((type==='multilistbox'||type==='multiselect'||type==='checkboxgroup')&&!e.multiple)throw new Error('select.multiple could not be enabled');", StringComparison.Ordinal);
        source = source.Replace("if(!e.multiple&&type!=='select')throw new Error('select.multiple could not be enabled');", string.Empty, StringComparison.Ordinal);
        source = source.Replace("if((type==='multilistbox'||type==='multiselect'||type==='checkboxgroup')&&!e.multiple)throw new Error('select.multiple could not be enabled');", string.Empty, StringComparison.Ordinal);
        source = source.Replace("if(type==='select'||type==='listbox'||type==='multilistbox'", "if(type==='select'||type==='listbox'||type==='listview'||type==='multilistbox'", StringComparison.Ordinal);
        source = source.Replace("if(type==='hiddenfield'||field.visible===false)continue;", "if(type==='hiddenfield')continue;", StringComparison.Ordinal)
            .Replace("if(definition.visible===false)continue;const button=document.createElement('button');", "const button=document.createElement('button');button.hidden=definition.visible===false;", StringComparison.Ordinal);
        source = source.Replace("function buttonClass(style){", "function updateComponentState(root){for(const node of root.querySelectorAll('[data-xps-own-enabled]')){let enabled=node.dataset.xpsOwnEnabled!=='false',visible=node.dataset.xpsOwnVisible!=='false';for(let parent=node.parentElement;parent&&parent!==root;parent=parent.parentElement)if(parent.classList.contains('xpscript-uiform-grid')||parent.classList.contains('xpscript-uiform-container')){if(parent.dataset.xpsEnabled==='false')enabled=false;if(parent.hidden||parent.dataset.xpsOwnVisible==='false')visible=false;}node.hidden=!visible;for(const control of node.matches('input,select,textarea,button,table')?[node]:node.querySelectorAll('input,select,textarea,button,table'))control.disabled=!enabled||control.dataset.xpsOwnEnabled==='false';}}function buttonClass(style){", StringComparison.Ordinal);
        source = source.Replace("e.style.maxHeight='15rem';e.style.overflow='auto';", "e.style.maxHeight='20rem';e.style.overflow='auto';", StringComparison.Ordinal);
        source = source.Replace("e.style.padding='0.75rem';e.style.border='1px solid currentColor';e.style.borderRadius='0.5rem';", "e.style.padding=field.padding!=null?String(field.padding)+'px':'0.75rem';e.style.border='1px solid currentColor';e.style.borderRadius=field.cornerRadius!=null?String(field.cornerRadius)+'px':'0.5rem';if(field.background)e.style.backgroundColor=String(field.background);", StringComparison.Ordinal);
        source = source.Replace("if(grid.visible===false)node.hidden=true;if(grid.enabled===false)node.setAttribute('aria-disabled','true');", "node.dataset.xpsEnabled=String(grid.enabled!==false);node.dataset.xpsOwnEnabled=String(grid.ownEnabled!==false);node.dataset.xpsOwnVisible=String(grid.ownVisible!==false);if(grid.visible===false)node.hidden=true;if(grid.enabled===false)node.setAttribute('aria-disabled','true');", StringComparison.Ordinal);
        source = source.Replace("renderTabs(request,form);const collectValues=()=>{", "renderTabs(request,form);updateComponentState(form);const collectValues=()=>{", StringComparison.Ordinal);
        source = source.Replace("const form=document.createElement('form');", "const motionStyle=document.createElement('style');motionStyle.textContent='.xpscript-uiform-activity{display:inline-block;width:1rem;height:1rem;border:2px solid currentColor;border-right-color:transparent;border-radius:50%;vertical-align:middle}.xpscript-uiform-activity.is-running{animation:xpscript-uiform-spin .8s linear infinite}@keyframes xpscript-uiform-spin{to{transform:rotate(360deg)}}@media(prefers-reduced-motion:reduce){.xpscript-uiform-activity.is-running{animation:none;border-right-color:currentColor}}';root.appendChild(motionStyle);const form=document.createElement('form');", StringComparison.Ordinal);
        source = source.Replace("button.disabled=definition.enabled===false;wireEvents", "button.disabled=definition.enabled===false;button.dataset.xpsOwnEnabled=String(definition.enabled!==false);button.dataset.xpsOwnVisible=String(definition.visible!==false);wireEvents", StringComparison.Ordinal);
        source = source.Replace("wrap.dataset.xpsOwnEnabled=String(field.enabled!==false);", "wrap.dataset.xpsOwnEnabled=String(field.enabled!==false);", StringComparison.Ordinal);
        source = source.Replace("request.buttons=mergeByName(request.buttons||[],state.buttons||[]);if(Array.isArray(state.grids))", "request.buttons=mergeByName(request.buttons||[],state.buttons||[]);if(Array.isArray(state.grids))", StringComparison.Ordinal);
        source = source.Replace("else e.type='text';if(type==='checkbox')", "else if(type!=='textarea')e.type='text';if(type==='checkbox')", StringComparison.Ordinal);
        return source;
    }

    private const string IndexHtml = """
<!doctype html><html lang="en"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1"><base href="__XPSCRIPT_BASE_HREF__"><title>XPScript</title>__XPSCRIPT_BOOTSTRAP__</head><body><main id="xpscript-app"></main><script type="module" src="./main.js"></script></body></html>
""";
    private const string MainJs = """
import { dotnet } from './_framework/dotnet.js';
import { applyApplicationMetadata, consumeRequestState, navigate, renderForm, setEventDispatcher, stageRequestState } from './xpscript-browser.js';
const dotnetModuleText = await fetch('./_framework/dotnet.js').then(response => response.text());
if (!dotnetModuleText.includes('/*json-start*/')) {
    const bootConfig = (await import('./_framework/dotnet.boot.js')).config;
    if (typeof dotnet.withConfig === 'function') dotnet.withConfig(bootConfig); else dotnet.withModuleConfig({ config: bootConfig });
}
const { setModuleImports, getAssemblyExports, runMain } = await dotnet.create();
setModuleImports('xpscript-browser', { applyApplicationMetadata, consumeRequestState, navigate, renderForm, stageRequestState });
const browserExports = await getAssemblyExports('XPScript.UI.Browser.dll');
setEventDispatcher((eventToken, submittedValue) => browserExports.XPScript.UI.Browser.BrowserFormHost.DispatchEventAsync(eventToken, submittedValue));
await runMain('XPScript.BrowserApp');
""";
    private const string BrowserModuleJs = """
let eventDispatcher = null;
export function setEventDispatcher(callback) { if (typeof callback !== 'function') throw new Error('XPScript browser event dispatcher must be a function.'); eventDispatcher = callback; }
function clampInteger(value, minimum, maximum, fallback) { const parsed = Number.parseInt(value, 10); if (!Number.isFinite(parsed)) return fallback; return Math.max(minimum, Math.min(maximum, parsed)); }
function clearRequestState(key) { sessionStorage.removeItem(key); sessionStorage.removeItem(key + '.target'); sessionStorage.removeItem(key + '.created'); }
export function stageRequestState(key, stateJson) { if (stateJson === '{}') { clearRequestState(key); return; } sessionStorage.setItem(key, stateJson); }
export function consumeRequestState(key, lifetimeMilliseconds) { const value=sessionStorage.getItem(key)||''; const target=sessionStorage.getItem(key+'.target')||''; const created=Number(sessionStorage.getItem(key+'.created')||'0'); if(!value||!target||!created)return ''; const lifetime=Number(lifetimeMilliseconds); if(!Number.isFinite(lifetime)||lifetime<0||(Date.now()-created)>lifetime){clearRequestState(key);return '';} if(window.location.pathname!==target)return ''; clearRequestState(key);return value; }
export function navigate(target,key){const current=window.location.pathname;const slash=current.lastIndexOf('/');const basePath=slash>=0?current.substring(0,slash+1):'/';const next=basePath+target;if(sessionStorage.getItem(key)){sessionStorage.setItem(key+'.target',next);sessionStorage.setItem(key+'.created',String(Date.now()));}window.location.href=next;}
export function applyApplicationMetadata(title,icon){if(title)document.title=title;if(!icon)return;let link=document.querySelector('link[rel~="icon"]');if(!link){link=document.createElement('link');link.rel='icon';document.head.appendChild(link);}link.href=icon;}
function fieldType(field){return String(field.type||'TextField').toLowerCase();}
function applyTabStyle(button,tab,selected){const background=selected?(tab.selectedBackground||tab.background):tab.background;const color=selected?(tab.selectedFontColor||tab.fontColor):tab.fontColor;const font=selected?(tab.selectedFont||tab.font):tab.font;const size=selected?((tab.selectedFontSize&&tab.selectedFontSize!==16)?tab.selectedFontSize:tab.fontSize):tab.fontSize;const bold=selected?(tab.selectedBold||tab.bold):tab.bold;if(background)button.style.background=String(background);else button.style.removeProperty('background');if(color)button.style.color=String(color);else button.style.removeProperty('color');if(font)button.style.fontFamily=String(font);if(size)button.style.fontSize=String(size)+'px';if(bold)button.style.fontWeight='700';else button.style.removeProperty('font-weight');}
function renderTabs(request,form){if(!Array.isArray(request.tabs)||request.tabs.length===0)return;const active=String(request.activeTab||request.tabs[0].name||'');const strip=document.createElement('div');strip.className='xpscript-uiform-tabs nav nav-tabs';strip.setAttribute('role','tablist');for(const tab of request.tabs){const button=document.createElement('button');button.type='button';button.className='nav-link'+(String(tab.name)===active?' active':'');button.textContent=tab.label||tab.name;button.setAttribute('data-xps-tab',String(tab.name));applyTabStyle(button,tab,String(tab.name)===active);button.addEventListener('click',()=>{for(const item of strip.querySelectorAll('[data-xps-tab]')){item.classList.toggle('active',item===button);const itemTab=request.tabs.find(candidate=>String(candidate.name)===String(item.getAttribute('data-xps-tab')));if(itemTab)applyTabStyle(item,itemTab,item===button);}for(const panel of form.querySelectorAll('[data-xps-tab-panel]'))panel.style.display=panel.getAttribute('data-xps-tab-panel')===String(tab.name)?'':'none';});strip.appendChild(button);}if(String(request.tabPlacement||'Top').toLowerCase()==='bottom')form.appendChild(strip);else form.insertBefore(strip,form.firstChild);}
function applyFieldState(field,editor){if(field.regexPattern&&'pattern'in editor)editor.pattern=String(field.regexPattern);if(field.dateMinimum&&fieldType(field)==='datefield')editor.min=String(field.dateMinimum);if(field.dateMaximum&&fieldType(field)==='datefield')editor.max=String(field.dateMaximum);if(field.timeMinimum&&fieldType(field)==='timefield')editor.min=String(field.timeMinimum);if(field.timeMaximum&&fieldType(field)==='timefield')editor.max=String(field.timeMaximum);if(field.dateTimeMinimum&&fieldType(field)==='datetimefield')editor.min=String(field.dateTimeMinimum);if(field.dateTimeMaximum&&fieldType(field)==='datetimefield')editor.max=String(field.dateTimeMaximum);if(field.monthMinimum&&fieldType(field)==='monthfield')editor.min=String(field.monthMinimum);if(field.monthMaximum&&fieldType(field)==='monthfield')editor.max=String(field.monthMaximum);if(field.enabled===false)editor.disabled=true;if(field.readOnly===true){if('readOnly'in editor)editor.readOnly=true;else editor.disabled=true;}if(field.required===true)editor.required=true;if(field.minLength!=null&&'minLength'in editor)editor.minLength=Number(field.minLength);if(field.maxLength!=null&&'maxLength'in editor)editor.maxLength=Number(field.maxLength);if(field.minimum!=null&&'min'in editor)editor.min=String(field.minimum);if(field.maximum!=null&&'max'in editor)editor.max=String(field.maximum);if(field.placeholder&&'placeholder'in editor)editor.placeholder=String(field.placeholder);if(field.tooltip)editor.title=String(field.tooltip);if(field.schemaValidationError){editor.setAttribute('aria-invalid','true');editor.setAttribute('aria-describedby',`xps_${field.name||''}_schema_error`);}}
function createListView(field,dispatchUiEvent){
    const table=document.createElement('table');
    table.className='table xpscript-uiform-listview';
    table.dataset.listview=field.name;
    table.setAttribute('aria-multiselectable',String(!!field.multiSelect));
    table.tabIndex=0;
    for(const [dom,kind,handler] of [['focusin','focus',field.onFocus],['focusout','blur',field.onBlur],['keydown','keydown',field.onKeyDown],['keyup','keyup',field.onKeyUp]])if(handler)table.addEventListener(dom,event=>{
        if(field.enabled===false||table.closest('[data-xps-enabled=false]'))return;
        const value=kind==='keydown'||kind==='keyup'?JSON.stringify({key:event.key,code:event.code,altKey:event.altKey,ctrlKey:event.ctrlKey,shiftKey:event.shiftKey,metaKey:event.metaKey}):'';
        dispatchUiEvent(`${kind}:${field.name}`,value);
    });
    const header=table.createTHead().insertRow();
    const columns=(field.listViewColumns||[]).map(column=>{
        const [key,...label]=column.split('|');
        const th=document.createElement('th');
        th.textContent=label.join('|')||key;
        header.appendChild(th);
        return key;
    });
    const body=table.createTBody();
    let selected=field.selectedIndexes||[];
    function paint(){
        for(const row of body.rows){
            const active=selected.includes(row.sectionRowIndex);
            row.setAttribute('aria-selected',String(active));
            row.classList.toggle('table-active',active);
        }
    }
    for(const [index,item] of (field.listViewRows||[]).entries()){
        const row=body.insertRow();
        for(const key of columns)row.insertCell().textContent=String(item?.[key]??'');
        for(const [dom,kind,handler] of [['click','click',field.onClick],['dblclick','doubleclick',field.onDoubleClick],['contextmenu','rightclick',field.onRightClick]]){
            row.addEventListener(dom,event=>{
                if(dom==='contextmenu'&&handler)event.preventDefault();
                if(field.enabled===false||table.closest('[data-xps-enabled=false]'))return;
                if(dom==='contextmenu'&&!handler)return;
                if(dom!=='contextmenu')event.preventDefault();
                const multi=field.multiSelect&&(event.ctrlKey||event.metaKey);
                const rest=multi?selected.filter(i=>i!==index):[];
                selected=multi&&selected.includes(index)&&dom==='click'?rest:[...rest,index];
                field.selectedIndexes=selected;
                paint();
                dispatchUiEvent((handler?kind:'selection')+':'+field.name,JSON.stringify({selectedIndexes:selected,clickedIndex:index}));
            });
        }
    }
    paint();
    return table;
}
function createCarousel(field){
    const root=document.createElement('div');
    root.className='xpscript-uiform-carousel';
    const slides=(field.carouselSources||[]).map(source=>{
        const image=document.createElement('img');
        image.className='xps-carousel-slide';
        image.alt=field.label||field.name||'';
        image.style.cssText='max-width:100%;max-height:320px;object-fit:contain';
        image.src=source;
        root.appendChild(image);
        return image;
    });
    let index=Math.max(0,Math.min(field.carouselIndex||0,slides.length-1));
    const controls=[];
    function show(delta){
        if(delta && (field.enabled===false || root.closest('[data-xps-enabled=false],:disabled')))return;
        const previous=index;
        if(slides.length)index=field.carouselLoop?(index+delta+slides.length)%slides.length:Math.max(0,Math.min(index+delta,slides.length-1));
        slides.forEach((image,i)=>image.hidden=i!==index);
        for(const [button,step] of controls)
            button.disabled=field.enabled===false||slides.length<2||(!field.carouselLoop&&(index+step<0||index+step>=slides.length));
        if(index!==previous&&(field.onChangeHandler||field.onChange)&&typeof eventDispatcher==='function')
            void eventDispatcher('change:'+String(field.name||''),String(index));
    }
    for(const [step,label,glyph] of [[-1,'Previous','‹'],[1,'Next','›']]){
        const button=document.createElement('button');
        button.type='button';
        button.className=step<0?'xps-carousel-prev':'xps-carousel-next';
        button.setAttribute('aria-label',label);
        button.textContent=glyph;
        button.addEventListener('click',()=>show(step));
        controls.push([button,step]);
        root.appendChild(button);
    }
    show(0);
    if(field.carouselAutoAdvance>0 && slides.length>1 && field.enabled!==false){
        const timer=setInterval(()=>{
            if(!root.isConnected||(!field.carouselLoop&&index===slides.length-1)){clearInterval(timer);return;}
            show(1);
        },field.carouselAutoAdvance);
    }
    return root;
}
function createEditor(field){const type=fieldType(field);if(type==='documentviewer'||type==='map'){const e=document.createElement('div');e.className='xpscript-uiform-capability-error';e.setAttribute('role','status');e.textContent=type==='map'?'Map is not available in the Browser-WASM UIForm host.':'Document viewing is not available in the Browser-WASM UIForm host.';return e;}if(type==='autocompletefield'){const e=document.createElement('input');e.type='search';e.className='form-control';e.value=field.value==null?'':String(field.value);const list=document.createElement('datalist');list.id='xps_options_'+String(field.name||'');for(const v of field.options||[]){const o=document.createElement('option');o.value=String(v?.value??v);o.label=String(v?.text??v?.tag??o.value);list.appendChild(o);}e._xpsOptionList=list;applyFieldState(field,e);return e;}if(type==='carousel')return createCarousel(field);if(type==='separator'){const e=document.createElement('hr');e.className='xpscript-uiform-separator my-2';return e;}if(type==='spacer'){const e=document.createElement('div');e.className='xpscript-uiform-spacer';e.style.height='1rem';return e;}if(type==='select'||type==='listbox'||type==='multilistbox'||type==='multiselect'||type==='checkboxgroup'){const e=document.createElement('select');e.className='form-select';if(type!=='select')e.size=6;if(type==='multilistbox'||type==='multiselect'||type==='checkboxgroup')e.multiple=true;if(!e.multiple&&type!=='select')throw new Error('select.multiple could not be enabled');const selected=new Set((field.values||[]).map(String));for(const v of field.options||[]){const o=document.createElement('option');o.value=String(v?.value??v);o.textContent=String(v?.text??v?.tag??o.value);o.selected=e.multiple?selected.has(o.value):field.value!=null&&String(field.value)===o.value;e.appendChild(o);}applyFieldState(field,e);return e;}if(type==='radiogroup'){const g=document.createElement('div');for(const v of field.options||[]){const i=document.createElement('input');i.type='radio';i.name=field.name;i.value=String(v?.value??v);i.checked=field.value!=null&&String(field.value)===i.value;const label=document.createElement('label');label.append(i,String(v?.text??v?.tag??i.value));g.appendChild(label);}return g;}if(type==='filefield'){const e=document.createElement('input');e.type='file';e.className='form-control';applyFieldState(field,e);return e;}const e=document.createElement(type==='textarea'?'textarea':'input');e.className=type==='checkbox'?'form-check-input':'form-control';if(type==='checkbox')e.type='checkbox';else if(type==='passwordfield')e.type='password';else if(type==='numberfield'||type==='rangefield')e.type=type==='rangefield'?'range':'number';else if(type==='datefield')e.type='date';else if(type==='timefield')e.type='time';else if(type==='datetimefield')e.type='datetime-local';else if(type==='monthfield')e.type='month';else if(type==='emailfield')e.type='email';else if(type==='urlfield')e.type='url';else e.type='text';if(type==='checkbox'){const v=String(field.value||'').toLowerCase();e.checked=v==='true'||v==='1';}else if(type!=='passwordfield'&&field.value!=null)e.value=String(field.value);applyFieldState(field,e);return e;}
function readFieldValue(field,editor){const type=fieldType(field);if(type==='checkbox')return Boolean(editor.checked);if(type==='filefield')return editor.files&&editor.files.length>0?editor.files[0].name:'';if(type==='radiogroup'){const s=editor.querySelector('input[type="radio"]:checked');return s?s.value:'';}if(type==='multilistbox'||type==='multiselect'||type==='checkboxgroup')return Array.from(editor.selectedOptions).map(o=>o.value);if(type==='numberfield'||type==='rangefield'){if(editor.value==='')return '';const n=Number(editor.value);return Number.isFinite(n)?n:editor.value;}return editor.value??'';}
function toSubmittedValue(field,editor){const value=readFieldValue(field,editor);if(Array.isArray(value))return value.map(String).join('\u001f');if(typeof value==='boolean')return value?'true':'false';return value==null?'':String(value);}
function mergeByName(existing,updates){if(!Array.isArray(existing)||!Array.isArray(updates))return existing||[];const byName=new Map(updates.map(item=>[String(item?.name||'').toLowerCase(),item]));return existing.map(item=>{const update=byName.get(String(item?.name||'').toLowerCase());return update?{...item,...update}:item;});}
function buttonClass(style){switch(String(style||'').toLowerCase()){case'primary':return'btn btn-primary';case'success':return'btn btn-success';case'danger':return'btn btn-danger';default:return'btn btn-secondary';}}
export function renderForm(requestJson){const request=JSON.parse(requestJson);const root=document.getElementById('xpscript-app');if(!root)throw new Error('XPScript browser root element was not found.');root.replaceChildren();if(request.title){const h=document.createElement('h1');h.textContent=request.title;root.appendChild(h);}const form=document.createElement('form');form.className='xpscript-uiform';form.style.display='grid';form.style.gridTemplateColumns=`repeat(${Math.max(1,Number(request.gridColumns)||1)},minmax(0,1fr))`;form.style.gap='0.5rem';if(request.background)form.style.backgroundColor=String(request.background);const editors=new Map();let actionResult='' ;const dispatchUiEvent=async(eventToken,submittedValue)=>{if(typeof eventDispatcher!=='function')return false;try{const eventElement=document.activeElement;const eventName=eventElement?.name||'';const resultJson=await eventDispatcher(eventToken,submittedValue);if(!resultJson)return true;const state=JSON.parse(resultJson);request.fields=mergeByName(request.fields||[],state.fields||[]);request.buttons=mergeByName(request.buttons||[],state.buttons||[]);if(Array.isArray(state.containers)){const byId=new Map(state.containers.map(item=>[String(item.id||'').toLowerCase(),item]));request.fields=(request.fields||[]).map(item=>{const update=byId.get(String(item.id||'').toLowerCase());return update?{...item,...update}:item;});}if(state.navigation?.target){navigate(String(state.navigation.target),'');return true;}if(actionResult){publishResult(actionResult);return true;}if(eventToken.startsWith("focus:")||eventToken.startsWith("blur:"))return true;const values=collectValues();renderForm(JSON.stringify(request));for(const field of request.fields||[]){const editor=document.querySelector(`[name="${CSS.escape(String(field.name||''))}"]`);if(editor&&Object.prototype.hasOwnProperty.call(values,field.name)){const value=values[field.name];if(Array.isArray(value)){for(const option of editor.options||[])option.selected=value.map(String).includes(option.value);}else if(editor.type==='checkbox')editor.checked=Boolean(value);else editor.value=value==null?'':String(value);}}if(eventName)document.querySelector(`[name="${CSS.escape(eventName)}"]`)?.focus();return true;}catch(error){root.dataset.xpscriptError=String(error?.message||error||'UI event callback failed').slice(0,2048);root.dispatchEvent(new CustomEvent('xpscript:form-error'));return true;}};const wireEvents=(element,name,definition)=>{for(const [dom,kind,handler] of [['click','click',definition.onClick],['dblclick','doubleclick',definition.onDoubleClick],['contextmenu','rightclick',definition.onRightClick],['focusin','focus',definition.onFocus],['focusout','blur',definition.onBlur],['keydown','keydown',definition.onKeyDown],['keyup','keyup',definition.onKeyUp]])if(handler){element.addEventListener(dom,async e=>{if(kind==='rightclick')e.preventDefault();const value=kind==='keydown'||kind==='keyup'?JSON.stringify({key:e.key,code:e.code,altKey:e.altKey,ctrlKey:e.ctrlKey,shiftKey:e.shiftKey,metaKey:e.metaKey}):kind==='click'||kind==='doubleclick'||kind==='rightclick'||kind==='focus'||kind==='blur'?toSubmittedValue(definition,element):'';await dispatchUiEvent(`${kind}:${name}`,value);});}};for(const field of request.fields||[]){const type=fieldType(field);if(type==='hiddenfield'||field.visible===false)continue;const wrap=document.createElement('div');if(field.columnSpan)wrap.style.gridColumn=`span ${Math.max(1,Number(field.columnSpan)||1)}`;if(field.rowSpan)wrap.style.gridRow=`span ${Math.max(1,Number(field.rowSpan)||1)}`;const editor=type==='listview'?createListView(field,dispatchUiEvent):createEditor(field);if(type!=='radiogroup'&&type!=='separator'&&type!=='spacer')editor.name=field.name||'';if(type!=='listview'&&type!=='carousel'&&type!=='separator'&&type!=='spacer')editors.set(field.name||'',editor);if(editor._xpsOptionList)wrap.appendChild(editor._xpsOptionList);if(type!=='listview')wireEvents(editor,field.name||'',field);if((field.onChangeHandler||field.onChange)&&type!=='separator'&&type!=='spacer')editor.addEventListener('change',async()=>{await dispatchUiEvent(`change:${field.name||''}`,toSubmittedValue(field,editor));});wrap.appendChild(editor);if(field.id&&(type==='card'||type==='panel'||type==='scrollview'))componentContainers.set(String(field.id),editor);if(field.schemaValidationError){const error=document.createElement('div');error.className='xpscript-uiform-error';error.id=`xps_${field.name||''}_schema_error`;error.setAttribute('role','alert');error.textContent=String(field.schemaValidationError);wrap.appendChild(error);}(componentNodes.get(String(field.parentId||''))||componentContainers.get(String(field.parentId||''))||form).appendChild(wrap);}root.appendChild(form);const collectValues=()=>{const values={};for(const field of request.fields||[]){const type=fieldType(field);if(type === 'separator'||type === 'spacer')continue;if(type==='hiddenfield'){if(field.value!=null)values[field.name]=field.value;continue;}const editor=editors.get(field.name||'');if(editor)values[field.name]=readFieldValue(field,editor);}return values;};const publishResult=(result,actionName='')=>{const payload={result,values:collectValues()};if(actionName)payload.action=actionName;root.dataset.xpscriptResult=JSON.stringify(payload);root.dispatchEvent(new CustomEvent('xpscript:form-result',{detail:payload}));};if((request.buttons||[]).length>0){const actions=document.createElement('div');for(const definition of request.buttons){if(definition.visible===false)continue;const button=document.createElement('button');button.type='button';button.className=buttonClass(definition.style);button.textContent=definition.label||definition.name||'Action';button.disabled=definition.enabled===false;wireEvents(button,definition.name||'',definition);button.addEventListener('click',async()=>{if(definition.onClick)return;const actionResult=String(definition.result||definition.name||'Action');publishResult(actionResult);});actions.appendChild(button);}root.appendChild(actions);}return JSON.stringify({result:'Pending',values:{}});}
""";
}

public sealed record XpsBrowserWasmBundle(string SourcePath, string SourceHash, string PublishRoot)
{
    public string ResolveAsset(string relativePath)
    {
        var root = Path.GetFullPath(PublishRoot); var normalized = relativePath.Replace('/', Path.DirectorySeparatorChar); var candidate = Path.GetFullPath(normalized, root); var relative = Path.GetRelativePath(root, candidate);
        if (relative == ".." || relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal)) throw new XpsWebCompilationException("browser-wasm asset path resolves outside the bundle.");
        if (File.Exists(candidate)) return candidate;
        var webRelative = relativePath.Replace('\\', '/'); if (!webRelative.StartsWith("assets/", StringComparison.OrdinalIgnoreCase)) return candidate;
        var sourceDirectory = Path.GetFullPath(Path.GetDirectoryName(SourcePath) ?? Environment.CurrentDirectory); var assetRoot = Path.Combine(sourceDirectory, UIFormAppAssets.DirectoryName); var sourceCandidate = Path.GetFullPath(Path.Combine(sourceDirectory, normalized)); var assetPrefix = Path.GetFullPath(assetRoot).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
        if (!sourceCandidate.StartsWith(assetPrefix, OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal)) throw new XpsWebCompilationException("browser-wasm application asset path escapes the assets directory."); return sourceCandidate;
    }
}
