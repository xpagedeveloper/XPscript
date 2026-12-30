using System.Diagnostics;
using System.Reflection;
using System.Security;
using System.Security.Cryptography;
using System.Text;
using XPScript.Compiler;
using XPScript.Compiler.Syntax;
using XPScript.UI.Browser;

namespace XPScript.Web.Compiler;

internal sealed class XpsBrowserWasmServerBridgeBundle
{
    public XpsBrowserWasmServerBridgeBundle(
        XpsBrowserWasmBundle browserBundle,
        BrowserWasmServerBridgePlan bridgePlan,
        string? serverAssemblyPath)
    {
        BrowserBundle = browserBundle;
        BridgePlan = bridgePlan;
        ServerAssemblyPath = serverAssemblyPath;
    }

    public XpsBrowserWasmBundle BrowserBundle { get; }
    public BrowserWasmServerBridgePlan BridgePlan { get; }
    public string? ServerAssemblyPath { get; }
    public string SourcePath => BrowserBundle.SourcePath;
    public string SourceHash => BrowserBundle.SourceHash;
    public IReadOnlyDictionary<string, BrowserWasmServerBridgeProcedure> ServerBridgeProcedures => BridgePlan.Procedures;
    public string ResolveAsset(string relativePath) => BrowserBundle.ResolveAsset(relativePath);

    public Task<bool> TryHandleBridgeAsync(string relativePath, XPScript.Web.Runtime.XpsWebContext context) =>
        XpsBrowserWasmServerBridgeHost.TryHandleAsync(this, relativePath, context);
}

internal static class XpsBrowserWasmServerBridgeCompiler
{
    private const string Platform = "browser-wasm";
    private const string BridgeCompilerVersion = "4";
    // The server companion references the desktop host assembly. Keep its
    // Avalonia packages aligned with XPScript.UI.Desktop; the Android host
    // intentionally retains its separate 12.0.3 compatibility set.
    private const string AvaloniaVersion = ApplicationDependencyCatalog.AvaloniaVersion;
    private const string MicrosoftDataSqliteVersion = ApplicationDependencyCatalog.MicrosoftDataSqliteVersion;
    private const string MicrosoftDataSqlClientVersion = ApplicationDependencyCatalog.MicrosoftDataSqlClientVersion;
    private const string MagickNetVersion = ApplicationDependencyCatalog.MagickNetVersion;

    private sealed class BuildGate
    {
        public SemaphoreSlim Semaphore { get; } = new(1, 1);
        public int Users { get; set; }
    }

    private static readonly object BuildGateSync = new();
    private static readonly Dictionary<string, BuildGate> BuildGates = new(StringComparer.OrdinalIgnoreCase);

    public static async Task<XpsBrowserWasmServerBridgeBundle> GetOrBuildAsync(
        string sourcePath,
        string webRoot,
        XpsWebRouteParseResult parsed,
        CancellationToken cancellationToken)
    {
        sourcePath = Path.GetFullPath(sourcePath);
        webRoot = Path.GetFullPath(webRoot);
        var targetFramework = SelectedTargetFramework();
        var source = await File.ReadAllTextAsync(sourcePath, cancellationToken).ConfigureAwait(false);
        var compilerIdentity = typeof(XpsBrowserWasmServerBridgeCompiler).Assembly.ManifestModule.ModuleVersionId.ToString("N");
        var assetFingerprint = UIFormAppAssets.ComputeFingerprint(sourcePath);
        var sourceHashInput = source + "\0" + compilerIdentity + "\0" + BridgeCompilerVersion + "\0" + targetFramework;
        if (assetFingerprint.Length > 0) sourceHashInput += "\0" + assetFingerprint;
        var sourceHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(sourceHashInput)));
        var syntax = new DeclarationParser(source).ParseCompilationUnit();
        var serverSideOptions = BrowserWasmServerSideMetadata.ReadAnnotatedProcedureOptions(source, syntax);
        var annotatedProcedures = BrowserWasmServerSideMetadata.ReadAnnotatedProcedures(source, syntax);
        var normalizedSource = parsed.Source;
        var planningSyntax = string.Equals(normalizedSource, source, StringComparison.Ordinal)
            ? syntax
            : new DeclarationParser(normalizedSource).ParseCompilationUnit();
        var plan = BrowserWasmServerBridgePlan.Create(normalizedSource, sourceHash, serverSideOptions, planningSyntax);
        BrowserWasmServerSideMetadata.ValidateExplicitBoundary(plan, annotatedProcedures);

        if (plan.Procedures.Count == 0)
        {
            var plain = await new XpsBrowserWasmCompiler(webRoot).GetOrBuildAsync(sourcePath, cancellationToken).ConfigureAwait(false);
            return new XpsBrowserWasmServerBridgeBundle(plain, plan, null);
        }

        var sourceKey = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Path.GetRelativePath(webRoot, sourcePath).Replace('\\', '/').ToLowerInvariant())))[..24];
        var cacheRoot = Path.Combine(webRoot, ".xpscript-cache", "wasm-bridge", sourceKey, sourceHash);
        var appRoot = Path.Combine(cacheRoot, "app");
        var serverRoot = Path.Combine(cacheRoot, "server");
        var serverAssembly = Path.Combine(serverRoot, "XPScript.BrowserServer.dll");
        var marker = Path.Combine(cacheRoot, "source.sha256");
        var bundle = new XpsBrowserWasmBundle(sourcePath, sourceHash, appRoot);
        if (File.Exists(marker) && IsValidAppRoot(appRoot) && File.Exists(serverAssembly))
            return new XpsBrowserWasmServerBridgeBundle(bundle, plan, serverAssembly);

        var gate = RentBuildGate(cacheRoot);
        try
        {
            await gate.Semaphore.WaitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch
        {
            ReturnBuildGate(cacheRoot, gate);
            throw;
        }

        string? workspace = null;
        try
        {
            if (File.Exists(marker) && IsValidAppRoot(appRoot) && File.Exists(serverAssembly))
                return new XpsBrowserWasmServerBridgeBundle(bundle, plan, serverAssembly);

            workspace = CreateBuildWorkspace();
            var browserPublishRoot = Path.Combine(workspace, "browser-pub");
            var serverOutputRoot = Path.Combine(workspace, "server-out");
            Directory.CreateDirectory(browserPublishRoot);
            Directory.CreateDirectory(serverOutputRoot);
            TryDelete(appRoot);
            TryDelete(serverRoot);

            var browserSource = XpsWebSourceTransforms.EnsureEntryPoint(plan.BrowserSource, parsed.Routes);
            var browserGenerated = await AstCompiler.GenerateRestrictedSourceAsync(browserSource, sourcePath,
                Path.Combine(workspace, "ast-browser-emission"), Platform, [webRoot], cancellationToken).ConfigureAwait(false);
            browserGenerated = browserGenerated.Replace(
                "XPScript.UI.Desktop.DesktopFormHost, XPScript.UI.Desktop",
                "XPScript.UI.Browser.BrowserFormHost, XPScript.UI.Browser",
                StringComparison.Ordinal);
            browserGenerated = AstCompiler.EnsureUiComponentHierarchy(browserGenerated);
            browserGenerated = BrowserWasmServerBridgeTransportInstaller.TransformGenerated(browserGenerated);
            // Browser-WASM uses the restricted transpiler directly, so it does
            // not pass through the normal web compiler's AST runtime injection.
            // Keep database attachment calls self-contained in this generated
            // module as well; otherwise the preprocessor emits calls to
            // XPScriptDatabaseAttachmentApi without its implementation.
            browserGenerated = AstCompiler.EnsureAttachmentRuntime(browserGenerated, includeNativeDatabaseProviders: false);
            var browserModule = BrowserWasmServerBridgeTransportInstaller.TransformBrowserModule(BrowserRuntimeConstant("BrowserModuleJs"));
            browserModule = browserModule
                .Replace("renderForm(requestJson){", "renderForm(requestJson, targetRoot = null){", StringComparison.Ordinal)
                .Replace("const root=document.getElementById('xpscript-app');", "const root=targetRoot||document.getElementById('xpscript-app');", StringComparison.Ordinal)
                .Replace("const editors=new Map();", "const editors=new Map();const componentContainers=new Map();const componentNodes=new Map();for(const grid of request.grids||[]){const node=document.createElement('div');node.className='xpscript-uiform-grid';node.dataset.componentId=String(grid.id||grid.name||'');node.dataset.parentId=String(grid.parentId||'');node.dataset.siblingIndex=String(grid.siblingIndex||0);node.style.display='grid';node.style.gridTemplateColumns=`repeat(${Math.max(1,Number(grid.columns)||1)},minmax(0,1fr))`;node.style.gap='0.5rem';if(grid.visible===false)node.hidden=true;if(grid.enabled===false)node.setAttribute('aria-disabled','true');componentNodes.set(node.dataset.componentId,node);}for(const grid of request.grids||[]){const node=componentNodes.get(String(grid.id||grid.name||''));const parent=componentNodes.get(String(grid.parentId||''))||form;parent.appendChild(node);if(grid.layoutRow>0)node.style.gridRow=`${grid.layoutRow} / span ${Math.max(1,Number(grid.rowSpan)||1)}`;if(grid.layoutColumn>0)node.style.gridColumn=`${grid.layoutColumn} / span ${Math.max(1,Number(grid.columnSpan)||1)}`;}", StringComparison.Ordinal)
                .Replace("(componentNodes.get(String(field.parentId||''))||form).appendChild(wrap)", "(componentNodes.get(String(field.parentId||''))||componentContainers.get(String(field.parentId||''))||form).appendChild(wrap)", StringComparison.Ordinal)
                .Replace("wrap.dataset.componentId=String(field.id||field.name||'');", "if(field.id&&(type==='card'||type==='panel'||type==='scrollview'))componentContainers.set(String(field.id),editor);wrap.dataset.componentId=String(field.id||field.name||'');", StringComparison.Ordinal)
                .Replace("wrap.appendChild(editor);if(field.id&&(type==='card'||type==='panel'||type==='scrollview'))componentContainers.set(String(field.id),editor);", "wrap.appendChild(editor);", StringComparison.Ordinal)
                .Replace("form.appendChild(wrap);if(field.schemaValidationError)", "(componentNodes.get(String(field.parentId||''))||form).appendChild(wrap);wrap.dataset.componentId=String(field.id||field.name||'');wrap.dataset.parentId=String(field.parentId||'');wrap.dataset.siblingIndex=String(field.siblingIndex||0);if(field.layoutRow>0)wrap.style.gridRow=`${field.layoutRow} / span ${Math.max(1,Number(field.rowSpan)||1)}`;if(field.layoutColumn>0)wrap.style.gridColumn=`${field.layoutColumn} / span ${Math.max(1,Number(field.columnSpan)||1)}`;if(field.schemaValidationError)", StringComparison.Ordinal)
                .Replace("form.appendChild(wrap);}root.appendChild(form);", "(componentNodes.get(String(field.parentId||''))||form).appendChild(wrap);wrap.dataset.componentId=String(field.id||field.name||'');wrap.dataset.parentId=String(field.parentId||'');wrap.dataset.siblingIndex=String(field.siblingIndex||0);if(field.layoutRow>0)wrap.style.gridRow=`${field.layoutRow} / span ${Math.max(1,Number(field.rowSpan)||1)}`;if(field.layoutColumn>0)wrap.style.gridColumn=`${field.layoutColumn} / span ${Math.max(1,Number(field.columnSpan)||1)}`;}root.appendChild(form);", StringComparison.Ordinal)
                .Replace("renderForm(JSON.stringify(request));", "renderForm(JSON.stringify(request),root);", StringComparison.Ordinal)
                .Replace("const wrap=document.createElement('div');if(field.columnSpan)", "const wrap=document.createElement('div');if(field.tabName){wrap.setAttribute('data-xps-tab-panel',String(field.tabName));const activeTab=String(request.activeTab||request.tabs?.[0]?.name||'');if(String(field.tabName)!==activeTab)wrap.style.display='none';}if(field.columnSpan)", StringComparison.Ordinal)
                .Replace("const collectValues=()=>{", "renderTabs(request,form);const collectValues=()=>{", StringComparison.Ordinal)
                .Replace("request.fields=mergeByName(request.fields||[],state.fields||[]);request.buttons=mergeByName(request.buttons||[],state.buttons||[]);", "request.fields=mergeByName(request.fields||[],state.fields||[]);request.buttons=mergeByName(request.buttons||[],state.buttons||[]);if(Array.isArray(state.grids)){const byId=new Map(state.grids.map(item=>[String(item?.id||'').toLowerCase(),item]));request.grids=(request.grids||[]).map(item=>{const update=byId.get(String(item?.id||'').toLowerCase());return update?{...item,...update}:item;});}if(Array.isArray(state.tabs))request.tabs=state.tabs;if(state.tabPlacement)request.tabPlacement=state.tabPlacement;if(state.activeTab)request.activeTab=state.activeTab;", StringComparison.Ordinal)
                .Replace("actions.appendChild(button);", "actions.appendChild(button);button.dataset.componentId=String(definition.id||definition.name||'');button.dataset.parentId=String(definition.parentId||'');button.dataset.siblingIndex=String(definition.siblingIndex||0);if(definition.layoutRow>0)button.style.gridRow=`${definition.layoutRow} / span ${Math.max(1,Number(definition.rowSpan)||1)}`;if(definition.layoutColumn>0)button.style.gridColumn=`${definition.layoutColumn} / span ${Math.max(1,Number(definition.columnSpan)||1)}`;const parent=componentNodes.get(String(definition.parentId||''));if(parent)parent.appendChild(button);", StringComparison.Ordinal)
                .Replace("if(tab.background)button.style.background=String(tab.background);if(tab.font)button.style.fontFamily=String(tab.font);if(tab.fontSize)button.style.fontSize=String(tab.fontSize)+'px';if(tab.bold)button.style.fontWeight='700';", "applyTabStyle(button,tab,String(tab.name)===active);", StringComparison.Ordinal)
                .Replace("for(const item of strip.querySelectorAll('[data-xps-tab]'))item.classList.toggle('active',item===button);", "for(const item of strip.querySelectorAll('[data-xps-tab]')){item.classList.toggle('active',item===button);const itemTab=request.tabs.find(candidate=>String(candidate.name)===String(item.getAttribute('data-xps-tab')));if(itemTab)applyTabStyle(item,itemTab,item===button);}", StringComparison.Ordinal)
                .Replace("if((field.onChangeHandler||field.onChange)&&type!=='separator'&&type!=='spacer')", "if((field.hasChangeHandler||field.onChangeHandler||field.onChange)&&type!=='separator'&&type!=='spacer')", StringComparison.Ordinal);

            await File.WriteAllTextAsync(Path.Combine(workspace, "Generated.cs"), browserGenerated, cancellationToken).ConfigureAwait(false);
            // Generated #line directives retain the original XPScript filename.
            // Stage that source beside the generated file for the browser and
            // server companion builds.
            File.Copy(sourcePath, Path.Combine(workspace, Path.GetFileName(sourcePath)), overwrite: true);
            await File.WriteAllTextAsync(Path.Combine(workspace, "BrowserApp.csproj"), BuildBrowserProject(typeof(BrowserFormHost).Assembly.Location).Replace("Microsoft.NET.Sdk\"", "Microsoft.NET.Sdk.WebAssembly\"", StringComparison.Ordinal), cancellationToken).ConfigureAwait(false);
            await File.WriteAllTextAsync(Path.Combine(workspace, "main.js"), BrowserRuntimeConstant("MainJs"), cancellationToken).ConfigureAwait(false);
            await File.WriteAllTextAsync(Path.Combine(workspace, "xpscript-browser.js"), browserModule, cancellationToken).ConfigureAwait(false);
            await File.WriteAllTextAsync(Path.Combine(workspace, "index.html"), BuildIndexHtml(sourcePath), cancellationToken).ConfigureAwait(false);

            var buildIsolation = new[] { "-p:UseSharedCompilation=false", "-p:BuildInParallel=false", "-m:1" };
            await RunDotNetAsync(workspace, ["restore", "BrowserApp.csproj", "--disable-build-servers", "--nologo", $"-p:TargetFramework={targetFramework}", "-p:UseMonoRuntime=true", "-p:GenerateRuntimeConfigurationFiles=true", "-p:WasmGenerateAppBundle=true", "-p:NuGetAudit=false", "-p:RestoreIgnoreFailedSources=true", .. buildIsolation], "browser-wasm restore", cancellationToken).ConfigureAwait(false);
            await RunDotNetAsync(workspace, ["publish", "BrowserApp.csproj", "-c", "Release", "--no-restore", "--disable-build-servers", "--nologo", $"-p:TargetFramework={targetFramework}", "-p:UseMonoRuntime=true", "-p:GenerateRuntimeConfigurationFiles=true", "-p:WasmGenerateAppBundle=true", "-p:NuGetAudit=false", "-o", browserPublishRoot, .. buildIsolation], "browser-wasm publish", cancellationToken).ConfigureAwait(false);
            NormalizePublishedLayout(browserPublishRoot);

            var builtAppRoot = ResolveBuiltAppRoot(browserPublishRoot, workspace);
            XpsBrowserWasmCompiler.EnsureBrowserRuntimeBundle(builtAppRoot, targetFramework);
            CopyDirectory(builtAppRoot, appRoot);
            var frameworkSource = Path.Combine(builtAppRoot, "_framework");
            var frameworkTarget = Path.Combine(appRoot, "_framework");
            if (!Directory.Exists(frameworkSource))
                throw new XpsWebCompilationException("browser-wasm build output did not contain a complete _framework directory.");
            CopyDirectory(frameworkSource, frameworkTarget);
            await File.WriteAllTextAsync(Path.Combine(appRoot, "index.html"), BuildIndexHtml(sourcePath), cancellationToken).ConfigureAwait(false);
            await File.WriteAllTextAsync(Path.Combine(appRoot, "main.js"), BrowserRuntimeConstant("MainJs"), cancellationToken).ConfigureAwait(false);
            await File.WriteAllTextAsync(Path.Combine(appRoot, "xpscript-browser.js"), browserModule, cancellationToken).ConfigureAwait(false);
            if (UIFormAppAssets.UsesUIForm(sourcePath)) UIFormAppAssets.CopyAssetsToDirectory(sourcePath, appRoot);

            var serverSource = XpsWebSourceTransforms.EnsureEntryPoint(normalizedSource, parsed.Routes);
            serverSource = XpsWebSourceTransforms.AddByValToProcedures(serverSource, plan.Procedures.Values.Select(procedure => procedure.Name));
            LogBuildStep("server transpile: start");
            var serverGenerated = await AstCompiler.GenerateRestrictedSourceAsync(serverSource, sourcePath,
                Path.Combine(workspace, "ast-server-emission"), "browser-wasm-server", [webRoot], cancellationToken).ConfigureAwait(false);
            LogBuildStep("server transpile: done");
            // The restricted server pipeline intentionally skips the browser
            // renderer wrapper, but still needs the shared UIForm model API
            // (Theme, Tabs, Buttons, grids and callbacks). The server-specific
            // transpiler guard keeps this pass from duplicating the renderer.
            // AST emission already installs the UIForm model and callbacks.
            LogBuildStep("server model extensions: done");
            await File.WriteAllTextAsync(Path.Combine(workspace, "ServerGenerated.cs"), serverGenerated, cancellationToken).ConfigureAwait(false);
            await File.WriteAllTextAsync(Path.Combine(workspace, "ServerCompanion.csproj"), BuildServerProject(serverGenerated), cancellationToken).ConfigureAwait(false);
            await RunDotNetAsync(workspace, ["restore", "ServerCompanion.csproj", "--disable-build-servers", "--nologo", "-p:NuGetAudit=false", "-p:RestoreIgnoreFailedSources=true", .. buildIsolation], "server companion restore", cancellationToken).ConfigureAwait(false);
            await RunDotNetAsync(workspace, ["build", "ServerCompanion.csproj", "-c", "Release", "--no-restore", "--disable-build-servers", "--nologo", "-o", serverOutputRoot, .. buildIsolation], "server companion build", cancellationToken).ConfigureAwait(false);

            var builtServerAssembly = Path.Combine(serverOutputRoot, "XPScript.BrowserServer.dll");
            if (!File.Exists(builtServerAssembly))
                throw new XpsWebCompilationException("browser-wasm server companion build completed without producing an assembly.");
            Directory.CreateDirectory(serverRoot);
            File.Copy(builtServerAssembly, serverAssembly, true);
            var builtPdb = Path.Combine(serverOutputRoot, "XPScript.BrowserServer.pdb");
            if (File.Exists(builtPdb)) File.Copy(builtPdb, Path.Combine(serverRoot, "XPScript.BrowserServer.pdb"), true);

            if (!IsValidAppRoot(appRoot))
                throw new XpsWebCompilationException("browser-wasm bridge persisted app bundle is incomplete.");
            await File.WriteAllTextAsync(marker, sourceHash, cancellationToken).ConfigureAwait(false);
            return new XpsBrowserWasmServerBridgeBundle(bundle, plan, serverAssembly);
        }
        finally
        {
            if (workspace is not null) TryDelete(workspace);
            gate.Semaphore.Release();
            ReturnBuildGate(cacheRoot, gate);
        }
    }

    private static BuildGate RentBuildGate(string key)
    {
        lock (BuildGateSync)
        {
            if (!BuildGates.TryGetValue(key, out var gate))
            {
                gate = new BuildGate();
                BuildGates.Add(key, gate);
            }
            gate.Users++;
            return gate;
        }
    }

    private static void ReturnBuildGate(string key, BuildGate gate)
    {
        lock (BuildGateSync)
        {
            if (gate.Users <= 0) return;
            gate.Users--;
            if (gate.Users != 0) return;
            if (!BuildGates.TryGetValue(key, out var current) || !ReferenceEquals(current, gate)) return;
            BuildGates.Remove(key);
            gate.Semaphore.Dispose();
        }
    }

    private static string BuildBrowserProject(string browserRuntimeAssemblyPath)
    {
        var escaped = SecurityElement.Escape(browserRuntimeAssemblyPath) ?? throw new XpsWebCompilationException("Unable to encode browser runtime path.");
        var targetFramework = SelectedTargetFramework();
        return $$"""
<Project Sdk="Microsoft.NET.Sdk.WebAssembly">
  <PropertyGroup>
    <TargetFramework>{targetFramework}</TargetFramework>
    <RuntimeIdentifier>browser-wasm</RuntimeIdentifier>
    <SelfContained>true</SelfContained>
    <PublishTrimmed>false</PublishTrimmed>
    <GenerateRuntimeConfigurationFiles>false</GenerateRuntimeConfigurationFiles>
    <OutputType>Exe</OutputType>
    <StartupObject>Program</StartupObject>
    <AllowUnsafeBlocks>true</AllowUnsafeBlocks>
    <WasmMainJSPath>main.js</WasmMainJSPath>
    <WasmBuildNative>false</WasmBuildNative>
    <Nullable>enable</Nullable>
    <ImplicitUsings>enable</ImplicitUsings>
    <NoWarn>CA1416;CS8600;CS8601;CS8603;CS8618;$(NoWarn)</NoWarn>
    <AssemblyName>XPScript.BrowserApp</AssemblyName>
  </PropertyGroup>
  <ItemGroup>
    <Reference Include="XPScript.UI.Browser">
      <HintPath>{{escaped}}</HintPath>
      <Private>true</Private>
    </Reference>
    <TrimmerRootAssembly Include="XPScript.UI.Browser" />
    <Content Include="index.html" CopyToOutputDirectory="PreserveNewest" CopyToPublishDirectory="PreserveNewest" />
    <Content Include="main.js" CopyToOutputDirectory="PreserveNewest" CopyToPublishDirectory="PreserveNewest" />
    <Content Include="xpscript-browser.js" CopyToOutputDirectory="PreserveNewest" CopyToPublishDirectory="PreserveNewest" />
  </ItemGroup>
</Project>
""";
    }

    private static string SelectedTargetFramework() =>
        Environment.GetEnvironmentVariable("XPSCRIPT_TARGET_FRAMEWORK") is { Length: > 0 } value
            ? value
            : "net10.0";

    private static string BuildServerProject(string generated)
    {
        var targetFramework = SelectedTargetFramework();
        var usesUi = generated.Contains("XPScriptUI.CreateForm(", StringComparison.Ordinal) ||
                     generated.Contains("XPScriptUIList.CreateListView(", StringComparison.Ordinal) ||
                     generated.Contains("XPScriptUIDialogRuntime.", StringComparison.Ordinal);
        var usesSqlite = generated.Contains("internal sealed class XPScriptDbSqlite", StringComparison.Ordinal);
        var usesMsSql = generated.Contains("internal sealed class XPScriptDbMsSql", StringComparison.Ordinal);
        var usesImage = generated.Contains("internal sealed class XPImage", StringComparison.Ordinal);
        var items = new StringBuilder();
        if (usesUi)
        {
            var desktopAssembly = typeof(XPScript.UI.Desktop.DesktopFormHost).Assembly.Location;
            var escaped = SecurityElement.Escape(desktopAssembly) ?? throw new XpsWebCompilationException("Unable to encode desktop runtime path.");
            items.AppendLine($"    <Reference Include=\"XPScript.UI.Desktop\"><HintPath>{escaped}</HintPath><Private>true</Private></Reference>");
            items.AppendLine($"    <PackageReference Include=\"Avalonia\" Version=\"{AvaloniaVersion}\" />");
            items.AppendLine($"    <PackageReference Include=\"Avalonia.Desktop\" Version=\"{AvaloniaVersion}\" />");
            items.AppendLine($"    <PackageReference Include=\"Avalonia.Themes.Fluent\" Version=\"{AvaloniaVersion}\" />");
        }
        if (usesSqlite) items.AppendLine($"    <PackageReference Include=\"Microsoft.Data.Sqlite\" Version=\"{MicrosoftDataSqliteVersion}\" />");
        if (usesMsSql) items.AppendLine($"    <PackageReference Include=\"Microsoft.Data.SqlClient\" Version=\"{MicrosoftDataSqlClientVersion}\" />");
        if (usesImage) items.AppendLine($"    <PackageReference Include=\"Magick.NET-Q16-AnyCPU\" Version=\"{MagickNetVersion}\" />");
        var itemGroup = items.Length == 0 ? string.Empty : $"  <ItemGroup>\n{items}  </ItemGroup>\n";
        return $"""
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>{targetFramework}</TargetFramework>
    <OutputType>Library</OutputType>
    <Nullable>enable</Nullable>
    <ImplicitUsings>enable</ImplicitUsings>
    <AllowUnsafeBlocks>true</AllowUnsafeBlocks>
    <EnableDefaultCompileItems>false</EnableDefaultCompileItems>
    <AssemblyName>XPScript.BrowserServer</AssemblyName>
  </PropertyGroup>
{itemGroup}  <ItemGroup>
    <Compile Include="ServerGenerated.cs" />
  </ItemGroup>
</Project>
""";
    }

    private static string BrowserRuntimeConstant(string name)
    {
        var field = typeof(XpsBrowserWasmCompiler).GetField(name, BindingFlags.Static | BindingFlags.NonPublic)
            ?? throw new XpsWebCompilationException("browser-wasm runtime template was not found: " + name);
        return field.GetRawConstantValue() as string
            ?? throw new XpsWebCompilationException("browser-wasm runtime template has an invalid value: " + name);
    }

    private static string BuildIndexHtml(string sourcePath)
    {
        var template = BrowserRuntimeConstant("IndexHtml");
        return template
            .Replace("__XPSCRIPT_BASE_HREF__", "/" + Uri.EscapeDataString(Path.GetFileName(sourcePath)) + "/", StringComparison.Ordinal)
            .Replace("__XPSCRIPT_BOOTSTRAP__", UIFormAppAssets.UsesUIForm(sourcePath) ? "<link href=\"https://cdn.jsdelivr.net/npm/bootstrap@5.3.8/dist/css/bootstrap.min.css\" rel=\"stylesheet\">" : string.Empty, StringComparison.Ordinal);
    }

    private static async Task RunDotNetAsync(string workingDirectory, IReadOnlyList<string> arguments, string operation, CancellationToken cancellationToken)
    {
        CopySdkSelectionFile(workingDirectory);
        var psi = new ProcessStartInfo { FileName = "dotnet", WorkingDirectory = workingDirectory, UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true };
        foreach (var argument in arguments) psi.ArgumentList.Add(argument);
        var cliHome = Path.Combine(workingDirectory, "dotnet-home");
        Directory.CreateDirectory(cliHome);
        psi.Environment["DOTNET_CLI_HOME"] = cliHome;
        psi.Environment["DOTNET_SKIP_FIRST_TIME_EXPERIENCE"] = "1";
        psi.Environment["DOTNET_CLI_TELEMETRY_OPTOUT"] = "1";
        psi.Environment["DOTNET_NOLOGO"] = "1";
        LogBuildStep($"{operation}: start {string.Join(' ', arguments)}");
        using var process = Process.Start(psi) ?? throw new XpsWebCompilationException("Unable to start dotnet for " + operation + ".");
        // Drain both pipes independently of the request token. The browser
        // publish can outlive the initiating request during server startup;
        // cancelling a pipe read here can terminate an otherwise successful
        // SDK publish without a diagnostic.
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();
        var output = string.Empty;
        // A browser bundle is an atomic compiler artifact. Do not let the
        // request-aborted token terminate the SDK publish halfway through;
        // the caller can discard the resulting bundle after completion.
        await process.WaitForExitAsync(CancellationToken.None).ConfigureAwait(false);
        output = await stdout.ConfigureAwait(false) + Environment.NewLine + await stderr.ConfigureAwait(false);
        if (output.Length > 16_384) output = output[..16_384] + Environment.NewLine + "<diagnostics truncated>";
        if (output.Length > 0) LogBuildStep($"{operation}: output\n{output}");
        LogBuildStep($"{operation}: exit {process.ExitCode}");
        if (process.ExitCode != 0)
        {
            if (operation.Contains("browser-wasm", StringComparison.OrdinalIgnoreCase))
            {
                throw new XpsWebCompilationException(
                    "Browser WASM build failed. Verify that the matching .NET WASM workload is installed; " +
                    "XPScript does not install workloads." + Environment.NewLine + Redact(output, workingDirectory));
            }
            throw new XpsWebCompilationException(operation + " failed with exit code " + process.ExitCode + "." + Environment.NewLine + Redact(output, workingDirectory));
        }
    }
    private static void CopySdkSelectionFile(string workingDirectory)
    {
        var source = Path.Combine(Directory.GetCurrentDirectory(), "global.json");
        if (File.Exists(source)) File.Copy(source, Path.Combine(workingDirectory, "global.json"), overwrite: true);
    }

    private static void LogBuildStep(string message)
    {
        if (string.Equals(Environment.GetEnvironmentVariable("XPSCRIPT_WEB_CONSOLE_ERRORS"), "1", StringComparison.Ordinal))
            Console.Error.WriteLine($"[XPScript.WASM {DateTimeOffset.UtcNow:O}] {message}");
    }

    private static void TryKillProcessTree(Process process)
    {
        try
        {
            if (!process.HasExited) process.Kill(entireProcessTree: true);
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception or NotSupportedException)
        {
        }
    }

    private static string CreateBuildWorkspace()
    {
        var configuredRoot = Environment.GetEnvironmentVariable("XPSCRIPT_TEMP_ROOT");
        var baseRoot = string.IsNullOrWhiteSpace(configuredRoot)
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "XPScript")
            : Path.GetFullPath(configuredRoot);
        var path = Path.Combine(baseRoot, "wasm-build", "server-bridge", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(path);
        return path;
    }

    private static bool IsValidAppRoot(string appRoot)
    {
        var framework = Path.Combine(appRoot, "_framework");
        var hasRuntime = File.Exists(Path.Combine(framework, "dotnet.native.wasm")) ||
                         Directory.Exists(framework) && Directory.EnumerateFiles(framework, "dotnet.native.*.wasm", SearchOption.TopDirectoryOnly).Any();
        var dotnet = Path.Combine(framework, "dotnet.js");
        var hasInlineBoot = File.Exists(dotnet) && File.ReadAllText(dotnet).Contains("/*json-start*/", StringComparison.Ordinal);
        return Directory.Exists(appRoot) && File.Exists(Path.Combine(appRoot, "main.js")) &&
               File.Exists(dotnet) && hasRuntime &&
               (File.Exists(Path.Combine(framework, "dotnet.boot.js")) || hasInlineBoot);
    }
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
            var fullSearchRoot = Path.GetFullPath(searchRoot);
            var bootEntry = Directory.EnumerateFiles(fullSearchRoot, "dotnet.boot.js", SearchOption.AllDirectories)
                .FirstOrDefault(path =>
                {
                    var framework = Path.GetDirectoryName(path);
                    return framework is not null &&
                        string.Equals(Path.GetFileName(framework), "_framework", StringComparison.OrdinalIgnoreCase) &&
                        File.Exists(Path.Combine(framework, "dotnet.js"));
                });
            if (bootEntry is not null)
            {
                var bootFrameworkDirectory = Path.GetDirectoryName(bootEntry) ?? throw new XpsWebCompilationException("Unable to determine browser-wasm framework directory.");
                return Directory.GetParent(bootFrameworkDirectory)?.FullName ?? throw new XpsWebCompilationException("Unable to determine browser-wasm application root.");
            }
            if (File.Exists(Path.Combine(fullSearchRoot, "_framework", "dotnet.js")) &&
                (File.Exists(Path.Combine(fullSearchRoot, "_framework", "dotnet.native.wasm")) ||
                 Directory.EnumerateFiles(Path.Combine(fullSearchRoot, "_framework"), "dotnet.native.*.wasm", SearchOption.TopDirectoryOnly).Any())) return fullSearchRoot;
            var frameworkEntry = Directory.EnumerateFiles(fullSearchRoot, "dotnet.js", SearchOption.AllDirectories)
                .FirstOrDefault(path =>
                {
                    var framework = Path.GetDirectoryName(path);
                    return framework is not null &&
                        string.Equals(Path.GetFileName(framework), "_framework", StringComparison.OrdinalIgnoreCase) &&
                        (File.Exists(Path.Combine(framework, "dotnet.native.wasm")) ||
                         Directory.EnumerateFiles(framework, "dotnet.native.*.wasm", SearchOption.TopDirectoryOnly).Any());
                });
            if (frameworkEntry is null) continue;
            var frameworkDirectory = Path.GetDirectoryName(frameworkEntry) ?? throw new XpsWebCompilationException("Unable to determine browser-wasm framework directory.");
            return Directory.GetParent(frameworkDirectory)?.FullName ?? throw new XpsWebCompilationException("Unable to determine browser-wasm application root.");
        }
        foreach (var searchRoot in searchRoots)
        {
            var framework = Directory.Exists(searchRoot)
                ? Directory.EnumerateDirectories(Path.GetFullPath(searchRoot), "_framework", SearchOption.AllDirectories).FirstOrDefault()
                : null;
            if (framework is not null)
                return Directory.GetParent(framework)?.FullName ?? throw new XpsWebCompilationException("Unable to determine browser-wasm application root.");
        }
        throw new XpsWebCompilationException("browser-wasm build output did not contain a complete _framework (dotnet.js and dotnet.boot.js).");
    }

    private static void CopyDirectory(string sourceDirectory, string destinationDirectory)
    {
        var sourceRoot = Path.GetFullPath(sourceDirectory);
        var destinationRoot = Path.GetFullPath(destinationDirectory);
        if (Directory.Exists(destinationRoot)) Directory.Delete(destinationRoot, true);
        Directory.CreateDirectory(destinationRoot);
        foreach (var directory in Directory.EnumerateDirectories(sourceRoot, "*", SearchOption.AllDirectories))
            Directory.CreateDirectory(Path.Combine(destinationRoot, Path.GetRelativePath(sourceRoot, directory)));
        foreach (var file in Directory.EnumerateFiles(sourceRoot, "*", SearchOption.AllDirectories))
        {
            var destination = Path.Combine(destinationRoot, Path.GetRelativePath(sourceRoot, file));
            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            File.Copy(file, destination, true);
        }
    }

    private static string Redact(string value, string workspace)
    {
        var result = value.Replace(workspace, "<wasm-bridge-build>", StringComparison.OrdinalIgnoreCase);
        return result.Length <= 16_384 ? result : result[..16_384] + Environment.NewLine + "<diagnostics truncated>";
    }

    private static void TryDelete(string path) { try { if (Directory.Exists(path)) Directory.Delete(path, true); } catch { } }
}
