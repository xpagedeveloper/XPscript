using System.Diagnostics;
using System.Security;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace XPScript.Compiler;

internal static class CompilerBuildEnvironment
{
    private static readonly SemaphoreSlim DesktopPublishGate = new(1, 1);

    internal static IDisposable EnterDesktopPublishGate(ProcessStartInfo startInfo)
    {
        ArgumentNullException.ThrowIfNull(startInfo);
        if (!IsDesktopPublish(startInfo)) return NoopGate.Instance;
        DesktopPublishGate.Wait();
        return new GateLease(DesktopPublishGate);
    }

    public static void Configure(ProcessStartInfo startInfo, string workspace)
    {
        ArgumentNullException.ThrowIfNull(startInfo);
        var root = Path.GetFullPath(workspace);
        // Generated desktop projects are published repeatedly during normal
        // compilation. Reusing the compiler-version-specific profile avoids
        // reinitializing the .NET workload resolver (and its Windows Installer
        // registration) for every generated project, while Android keeps its
        // caller-selected workload/package cache below.
        // Desktop publish outputs are caller-specific and are copied into a
        // user-selected destination. Reusing their intermediate tree can
        // retain incomplete deps/runtimeconfig metadata after an interrupted
        // publish. Keep persistent intermediates for transient build/run
        // paths, but let each desktop publish create a fresh one.
        var usePersistentRunCache = IsTransientRunBuild(startInfo);
        var cacheRoot = usePersistentRunCache ? PersistentRunCacheRoot() : root;
        var environmentRoot = usePersistentRunCache ? CreatePrivateDirectory(cacheRoot, "environment") : root;
        var processTemp = CreatePrivateDirectory(root, "process-temp", harden: false);
        var cliHome = CreatePrivateDirectory(environmentRoot, "dotnet-home", harden: false);
        var profile = Path.Combine(environmentRoot, "profile");
        var appData = Path.Combine(profile, "AppData", "Roaming");
        var localAppData = Path.Combine(profile, "AppData", "Local");
        Directory.CreateDirectory(appData);
        Directory.CreateDirectory(localAppData);
        var isolateNuGetPackages = !IsAndroidPublish(startInfo);
        ConfigureGeneratedDependencies(startInfo, root);
        var patchSource = ApplicationPackagePatchStore.ActivePackageSource;
        if (patchSource is not null && startInfo.ArgumentList.Count > 0 &&
            (startInfo.ArgumentList[0].Equals("build", StringComparison.OrdinalIgnoreCase) ||
             startInfo.ArgumentList[0].Equals("restore", StringComparison.OrdinalIgnoreCase) ||
             startInfo.ArgumentList[0].Equals("publish", StringComparison.OrdinalIgnoreCase)))
            startInfo.ArgumentList.Add("-p:RestoreAdditionalProjectSources=" + patchSource);
        if (usePersistentRunCache) ConfigurePersistentRunBuild(startInfo, root, cacheRoot);
        startInfo.FileName = CompilerToolResolver.ResolveDotnetHost();
        var dotnetRoot = Path.GetDirectoryName(Path.GetFullPath(startInfo.FileName));
        if (!string.IsNullOrWhiteSpace(dotnetRoot))
        {
            startInfo.Environment["DOTNET_ROOT"] = dotnetRoot;
            startInfo.Environment["DOTNET_ROOT_X64"] = dotnetRoot;
            startInfo.Environment["DOTNET_HOST_PATH"] = Path.GetFullPath(startInfo.FileName);
            var msbuildPath = Directory.Exists(Path.Combine(dotnetRoot, "sdk"))
                ? Directory.EnumerateDirectories(Path.Combine(dotnetRoot, "sdk"))
                    .Select(path => Path.Combine(path, OperatingSystem.IsWindows() ? "MSBuild.exe" : "MSBuild"))
                    .Where(File.Exists).OrderByDescending(path => path, StringComparer.Ordinal).FirstOrDefault()
                : null;
            if (!string.IsNullOrWhiteSpace(msbuildPath)) startInfo.Environment["MSBUILD_EXE_PATH"] = msbuildPath;
        }
        startInfo.Environment["TEMP"] = processTemp;
        startInfo.Environment["TMP"] = processTemp;
        startInfo.Environment["TMPDIR"] = processTemp;
        startInfo.Environment["DOTNET_CLI_HOME"] = cliHome;
        if (isolateNuGetPackages)
            startInfo.Environment["NUGET_PACKAGES"] = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".nuget", "packages");
        else
        {
            var callerPackages = Environment.GetEnvironmentVariable("NUGET_PACKAGES");
            if (string.IsNullOrWhiteSpace(callerPackages))
            {
                var callerHome = Environment.GetEnvironmentVariable("DOTNET_CLI_HOME");
                if (string.IsNullOrWhiteSpace(callerHome)) callerHome = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
                callerPackages = Path.Combine(callerHome, ".nuget", "packages");
            }
            startInfo.Environment["NUGET_PACKAGES"] = Path.GetFullPath(callerPackages);
        }
        startInfo.Environment["USERPROFILE"] = profile;
        startInfo.Environment["HOME"] = profile;
        startInfo.Environment["APPDATA"] = appData;
        startInfo.Environment["LOCALAPPDATA"] = localAppData;
        startInfo.Environment["DOTNET_SKIP_FIRST_TIME_EXPERIENCE"] = "1";
        startInfo.Environment["DOTNET_CLI_TELEMETRY_OPTOUT"] = "1";
        startInfo.Environment["DOTNET_NOLOGO"] = "1";
        if (usePersistentRunCache && string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("XPSCRIPT_TEMP_ROOT")))
            startInfo.Environment["DOTNET_CLI_USE_MSBUILD_SERVER"] = "1";
        startInfo.Environment.Remove("MSBuildProjectExtensionsPath");
        startInfo.Environment.Remove("MSBUILDPROJECTEXTENSIONSPATH");
        startInfo.Environment.Remove("MSBuildSDKsPath");
        startInfo.Environment.Remove("MSBUILDSDKSPATH");
        startInfo.Environment.Remove("MSBUILD_EXE_PATH");
    }

    private static bool IsTransientRunBuild(ProcessStartInfo startInfo) =>
        startInfo.ArgumentList.Count > 0 && string.Equals(startInfo.ArgumentList[0], "build", StringComparison.OrdinalIgnoreCase);

    private static bool IsDesktopPublish(ProcessStartInfo startInfo) =>
        startInfo.ArgumentList.Count > 0 &&
        string.Equals(startInfo.ArgumentList[0], "publish", StringComparison.OrdinalIgnoreCase) &&
        !ReadRuntimeIdentifier(startInfo).StartsWith("android-", StringComparison.OrdinalIgnoreCase);

    private static bool IsAndroidPublish(ProcessStartInfo startInfo) =>
        startInfo.ArgumentList.Count > 0 &&
        (string.Equals(startInfo.ArgumentList[0], "publish", StringComparison.OrdinalIgnoreCase) || string.Equals(startInfo.ArgumentList[0], "build", StringComparison.OrdinalIgnoreCase)) &&
        ReadRuntimeIdentifier(startInfo).StartsWith("android-", StringComparison.OrdinalIgnoreCase);

    private sealed class GateLease(SemaphoreSlim gate) : IDisposable
    {
        private SemaphoreSlim? _gate = gate;
        public void Dispose() => Interlocked.Exchange(ref _gate, null)?.Release();
    }

    private sealed class NoopGate : IDisposable
    {
        internal static readonly NoopGate Instance = new();
        public void Dispose() { }
    }

    private static string PersistentRunCacheRoot()
    {
        var configuredRoot = Environment.GetEnvironmentVariable("XPSCRIPT_TEMP_ROOT");
        var baseDirectory = string.IsNullOrWhiteSpace(configuredRoot)
            ? Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)
            : Path.GetFullPath(configuredRoot);
        if (string.IsNullOrWhiteSpace(baseDirectory)) baseDirectory = Path.Combine(Path.GetTempPath(), "XPScript-user-cache");
        var compilerIdentity = typeof(CompilerBuildEnvironment).Assembly.ManifestModule.ModuleVersionId.ToString("N");
        var root = Path.Combine(baseDirectory, "XPScript", "run-build-cache", compilerIdentity);
        try
        {
            Directory.CreateDirectory(root);
            CompilerPathSecurity.HardenTemporaryDirectory(root);
            return root;
        }
        catch (UnauthorizedAccessException)
        {
            root = Path.Combine(Path.GetTempPath(), "XPScript-user-cache", compilerIdentity);
            Directory.CreateDirectory(root);
        }
        catch (IOException)
        {
            root = Path.Combine(Path.GetTempPath(), "XPScript-user-cache", compilerIdentity);
            Directory.CreateDirectory(root);
        }
        CompilerPathSecurity.HardenTemporaryDirectory(root);
        return root;
    }

    private static void ConfigurePersistentRunBuild(ProcessStartInfo startInfo, string workspace, string cacheRoot)
    {
        if (startInfo.ArgumentList.Count < 2) return;
        var projectPath = startInfo.ArgumentList[1];
        if (string.IsNullOrWhiteSpace(projectPath)) return;
        projectPath = Path.GetFullPath(projectPath);
        if (!File.Exists(projectPath)) return;
        var projectText = File.ReadAllText(projectPath);
        if (projectText.Contains("<HintPath>", StringComparison.OrdinalIgnoreCase)) return;
        var propsPath = Path.Combine(workspace, "Directory.Build.props");
        var propsText = File.Exists(propsPath) ? File.ReadAllText(propsPath) : string.Empty;
        var generatedPath = Path.Combine(workspace, "Program.cs");
        var generatedSource = File.Exists(generatedPath) ? File.ReadAllText(generatedPath) : string.Empty;
        var sourceIdentity = ExtractSourceIdentity(generatedSource);
        var rid = ReadRuntimeIdentifier(startInfo);
        var identity = sourceIdentity + "\0" + projectText + "\0" + propsText + "\0" + rid;
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(identity))).ToLowerInvariant();
        var restoreBase = CreatePrivateDirectory(cacheRoot, "restore");
        var restoreRoot = CreatePrivateDirectory(restoreBase, hash[..32]);
        var assetsPath = Path.Combine(restoreRoot, "project.assets.json");
        var propsGeneratedPath = Path.Combine(restoreRoot, "Generated.csproj.nuget.g.props");
        var targetsGeneratedPath = Path.Combine(restoreRoot, "Generated.csproj.nuget.g.targets");
        startInfo.ArgumentList.Add("-p:MSBuildProjectExtensionsPath=" + EnsureTrailingSeparator(restoreRoot));
        if (File.Exists(assetsPath) && File.Exists(propsGeneratedPath) && File.Exists(targetsGeneratedPath)) startInfo.ArgumentList.Add("--no-restore");
        var intermediateBase = CreatePrivateDirectory(cacheRoot, "intermediate");
        var intermediateRoot = CreatePrivateDirectory(intermediateBase, hash[..32]);
        if (IsReusableIntermediateCache(intermediateRoot, rid) && TryClaimIntermediateCache(intermediateRoot))
            startInfo.ArgumentList.Add("-p:BaseIntermediateOutputPath=" + EnsureTrailingSeparator(Path.Combine(intermediateRoot, "obj")));
    }

    private static bool IsReusableIntermediateCache(string intermediateRoot, string runtimeIdentifier)
    {
        // A previous build can leave the MSBuild project metadata behind after
        // its apphost was removed by cleanup or an interrupted build. Reusing
        // that partial cache makes MSBuild fail while copying a non-existent
        // apphost.exe. In that case use the generated project's private obj
        // directory so the build recreates all artifacts from scratch.
        var targetRoot = Path.Combine(intermediateRoot, "obj", "Release", "net10.0", runtimeIdentifier);
        if (!Directory.Exists(targetRoot)) return false;
        if (!OperatingSystem.IsWindows()) return true;

        // A partial desktop publish can leave apphost.exe while omitting the
        // deps/runtimeconfig files that Microsoft.NET.Publish.targets copies.
        // Reusing that cache produces misleading MSB3030 errors. Require the
        // complete generated runtime metadata before claiming the cache.
        return File.Exists(Path.Combine(targetRoot, "apphost.exe"))
            && Directory.EnumerateFiles(targetRoot, "*.deps.json", SearchOption.TopDirectoryOnly).Any()
            && Directory.EnumerateFiles(targetRoot, "*.runtimeconfig.json", SearchOption.TopDirectoryOnly).Any();
    }

    private static string ExtractSourceIdentity(string generatedSource)
    {
        if (generatedSource.Length == 0) return "generated-empty";
        var lineDirective = Regex.Match(generatedSource, "#line\\s+\\d+\\s+\"([^\"]+\\.xps)\"", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        if (lineDirective.Success) return lineDirective.Groups[1].Value;
        var quotedSource = Regex.Match(generatedSource, "\"([^\"\\r\\n]+\\.xps)\"", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        if (quotedSource.Success) return quotedSource.Groups[1].Value;
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(generatedSource))).ToLowerInvariant();
    }

    private static bool TryClaimIntermediateCache(string intermediateRoot)
    {
        var lockPath = Path.Combine(intermediateRoot, "active.lock");
        for (var attempt = 0; attempt < 2; attempt++)
        {
            try
            {
                using (var stream = new FileStream(lockPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                using (var writer = new StreamWriter(stream, Encoding.UTF8, bufferSize: 1024, leaveOpen: false)) writer.Write(Environment.ProcessId);
                CompilerPathSecurity.HardenTemporaryFile(lockPath);
                AppDomain.CurrentDomain.ProcessExit += (_, _) => { try { File.Delete(lockPath); } catch { } };
                return true;
            }
            catch (IOException) { if (!TryRemoveStaleIntermediateLock(lockPath)) return false; }
            catch (UnauthorizedAccessException) { return false; }
        }
        return false;
    }

    private static bool TryRemoveStaleIntermediateLock(string lockPath)
    {
        try
        {
            var text = File.ReadAllText(lockPath).Trim();
            if (!int.TryParse(text, out var processId) || processId <= 0) return false;
            try { using var process = Process.GetProcessById(processId); if (!process.HasExited) return false; }
            catch (ArgumentException) { }
            File.Delete(lockPath);
            return true;
        }
        catch { return false; }
    }

    private static string EnsureTrailingSeparator(string path) =>
        path.EndsWith(Path.DirectorySeparatorChar) || path.EndsWith(Path.AltDirectorySeparatorChar) ? path : path + Path.DirectorySeparatorChar;

    private static bool IsUsablePackageCache(string packagePath)
    {
        if (!Directory.Exists(packagePath)) return false;
        if (!Directory.EnumerateFiles(packagePath, "*.nuspec", SearchOption.TopDirectoryOnly).Any()) return false;
        return Directory.EnumerateFiles(packagePath, "*.*", SearchOption.AllDirectories)
            .Any(path => path.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) ||
                        path.EndsWith(".props", StringComparison.OrdinalIgnoreCase) ||
                        path.EndsWith(".targets", StringComparison.OrdinalIgnoreCase));
    }

    private static void ConfigureGeneratedDependencies(ProcessStartInfo startInfo, string root)
    {
        var generatedSource = Path.Combine(root, "Program.cs");
        if (!File.Exists(generatedSource)) return;
        var source = File.ReadAllText(generatedSource);
        var code = AstObjectSupportRegistry.RemoveStringsAndComments(source);
        var usesUiForm = code.Contains("XPScriptUI.CreateForm(", StringComparison.Ordinal);
        var usesUiListView = code.Contains("XPScriptUIList.CreateListView(", StringComparison.Ordinal) ||
                             code.Contains("XPScriptUIComponentFactory.CreateListView(", StringComparison.Ordinal);
        var usesDesktopDialog = code.Contains("XPScriptUIDialogRuntime.", StringComparison.Ordinal);
        var isMauiWindows = File.Exists(Path.Combine(root, "Platforms", "Windows", "App.xaml"));
        var runtimeIdentifier = ReadRuntimeIdentifier(startInfo);
        var usesAndroidUi = runtimeIdentifier.StartsWith("android-", StringComparison.OrdinalIgnoreCase) && usesUiForm;
        var packages = ApplicationDependencyCatalog.Detect(source);
        if (isMauiWindows)
            packages = packages.Where(package => !package.Name.StartsWith("Avalonia", StringComparison.OrdinalIgnoreCase) &&
                !package.Name.Equals("XPScript.UI.Desktop", StringComparison.OrdinalIgnoreCase)).ToArray();
        if ((CompilerDiagnosticMode.Debug || CompilerDiagnosticMode.Info) && packages.Count > 0)
        {
            var packageRoot = Environment.GetEnvironmentVariable("NUGET_PACKAGES");
            if (string.IsNullOrWhiteSpace(packageRoot))
                packageRoot = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".nuget", "packages");
            Console.Error.WriteLine("Dependencies required by this source:");
            foreach (var package in packages)
            {
                var packagePath = Path.Combine(packageRoot, package.Name.ToLowerInvariant(), package.Version);
                var status = IsUsablePackageCache(packagePath) ? "already available locally" : "will be restored/downloaded";
                Console.Error.WriteLine($"  {package.Name} {package.Version} ({package.Reason}) - {status}");
            }
        }
        var usesMySql = code.Contains("XPScriptDbMySql", StringComparison.Ordinal);
        var usesMsSql = code.Contains("XPScriptDbMsSql", StringComparison.Ordinal);
        var usesSupabaseDb = code.Contains("XPScriptDbSupabase", StringComparison.Ordinal);
        var stagedIconName = StageApplicationIcon(source, root, runtimeIdentifier);
        var product = ReadBuildMarker(source, ApplicationBuildMetadataMarkers.BuildProductMarker);
        var company = ReadBuildMarker(source, ApplicationBuildMetadataMarkers.BuildCompanyMarker);
        var version = ReadBuildMarker(source, ApplicationBuildMetadataMarkers.BuildVersionMarker);
        var copyright = ReadBuildMarker(source, ApplicationBuildMetadataMarkers.BuildCopyrightMarker);
        var fileDescription = ReadBuildMarker(source, ApplicationBuildMetadataMarkers.BuildFileDescriptionMarker);
        var comments = ReadBuildMarker(source, ApplicationBuildMetadataMarkers.BuildCommentsMarker);
        if (usesMySql) { File.AppendAllText(generatedSource, Environment.NewLine + Environment.NewLine + MySqlDbRuntimeSource.Code + Environment.NewLine); CompilerPathSecurity.HardenTemporaryFile(generatedSource); }
        if (usesMsSql && !source.Contains("internal sealed class XPScriptDbMsSql", StringComparison.Ordinal)) { File.AppendAllText(generatedSource, Environment.NewLine + Environment.NewLine + MsSqlDbRuntimeSource.Code + Environment.NewLine); CompilerPathSecurity.HardenTemporaryFile(generatedSource); }
        if (usesSupabaseDb && !source.Contains("internal sealed class XPScriptDbSupabase", StringComparison.Ordinal)) { File.AppendAllText(generatedSource, Environment.NewLine + Environment.NewLine + SupabaseDbRuntimeSource.Code + Environment.NewLine); CompilerPathSecurity.HardenTemporaryFile(generatedSource); }
        string? escapedAssembly = null;
        if ((usesUiForm || usesUiListView || usesDesktopDialog) && !usesAndroidUi && !isMauiWindows)
        {
            var desktopAssembly = typeof(XPScript.UI.Desktop.DesktopFormHost).Assembly.Location;
            if (string.IsNullOrWhiteSpace(desktopAssembly) || !File.Exists(desktopAssembly)) throw new CompilerException("Desktop UI runtime assembly is unavailable for UI compilation.");
            escapedAssembly = SecurityElement.Escape(Path.GetFullPath(desktopAssembly)) ?? throw new CompilerException("Desktop UI runtime assembly path could not be encoded.");
        }
        var fileDescriptionValue = fileDescription ?? "Application compiled with XPScript";
        var commentsValue = comments ?? "XPScript by XPageDeveloper.com";
        var propertyEntries = $"    <Description>{EscapeMsBuild(commentsValue)}</Description>\n    <Trademark>{EscapeMsBuild(commentsValue)}</Trademark>\n    <AssemblyTitle>{EscapeMsBuild(fileDescriptionValue)}</AssemblyTitle>\n";
        if (stagedIconName is not null) propertyEntries += $"    <ApplicationIcon>{EscapeMsBuild(stagedIconName)}</ApplicationIcon>\n";
        if (product is not null) propertyEntries += $"    <Product>{EscapeMsBuild(product)}</Product>\n";
        if (company is not null) propertyEntries += $"    <Company>{EscapeMsBuild(company)}</Company>\n";
        if (version is not null) propertyEntries += $"    <Version>{EscapeMsBuild(version)}</Version>\n    <FileVersion>{EscapeMsBuild(version)}</FileVersion>\n    <AssemblyVersion>{EscapeMsBuild(version)}</AssemblyVersion>\n";
        if (copyright is not null) propertyEntries += $"    <Copyright>{EscapeMsBuild(copyright)}</Copyright>\n";
        if (packages.Count > 0 && !isMauiWindows) propertyEntries += "    <IncludeNativeLibrariesForSelfExtract>true</IncludeNativeLibrariesForSelfExtract>\n";
        var propertyGroup = $"  <PropertyGroup>\n{propertyEntries}  </PropertyGroup>\n";
        var itemEntries = "    <AssemblyMetadata Include=\"XPScriptCompiler\" Value=\"XPScript\" />\n    <AssemblyMetadata Include=\"XPScriptWebsite\" Value=\"https://xpagedeveloper.com\" />\n";
        if (escapedAssembly is not null) itemEntries += $"    <Reference Include=\"XPScript.UI.Desktop\">\n      <HintPath>{escapedAssembly}</HintPath>\n      <Private>true</Private>\n    </Reference>\n";
        var itemGroup = $"  <ItemGroup>\n{itemEntries}  </ItemGroup>\n";
        var writeDirectoryProps = !usesAndroidUi && !isMauiWindows;

        var projectPath = Path.Combine(root, "Generated.csproj");
        if (File.Exists(projectPath))
        {
            var projectText = File.ReadAllText(projectPath);
            var project = System.Xml.Linq.XDocument.Parse(projectText);
            var packageItems = new System.Xml.Linq.XElement("ItemGroup");
            foreach (var package in packages)
            {
                var existing = project.Descendants("PackageReference").FirstOrDefault(reference =>
                    string.Equals((string?)reference.Attribute("Include"), package.Name, StringComparison.OrdinalIgnoreCase));
                if (existing is not null)
                {
                    existing.Elements("Version").Remove();
                    existing.SetAttributeValue("Version", package.Version);
                }
                else packageItems.Add(new System.Xml.Linq.XElement("PackageReference",
                    new System.Xml.Linq.XAttribute("Include", package.Name), new System.Xml.Linq.XAttribute("Version", package.Version)));
            }
            if (packageItems.HasElements) project.Root!.Add(packageItems);
            projectText = project.ToString();
            var projectMetadata = propertyGroup + itemGroup;
            var closingProject = projectText.LastIndexOf("</Project>", StringComparison.OrdinalIgnoreCase);
            if (closingProject < 0) throw new CompilerException("Generated project is invalid: closing Project element was not found.");
            projectText = projectText.Insert(closingProject, projectMetadata);
            File.WriteAllText(projectPath, projectText);
            CompilerPathSecurity.HardenTemporaryFile(projectPath);
        }

        if (writeDirectoryProps)
        {
            var propsPath = Path.Combine(root, "Directory.Build.props");
            File.WriteAllText(propsPath, $"<Project>\n{propertyGroup}{itemGroup}</Project>\n");
            CompilerPathSecurity.HardenTemporaryFile(propsPath);
        }
    }

    private static string? ReadBuildMarker(string generatedSource, string marker)
    {
        var markerIndex = generatedSource.IndexOf(marker, StringComparison.Ordinal);
        if (markerIndex < 0) return null;
        var valueStart = markerIndex + marker.Length;
        var valueEnd = generatedSource.IndexOfAny(['\r', '\n'], valueStart);
        return (valueEnd < 0 ? generatedSource[valueStart..] : generatedSource[valueStart..valueEnd]).Trim().TrimEnd('"', '\'', '/', '*', ' ', ';', ')');
    }

    private static string EscapeMsBuild(string value) => SecurityElement.Escape(value) ?? string.Empty;

    private static string? StageApplicationIcon(string generatedSource, string root, string runtimeIdentifier)
    {
        if (!runtimeIdentifier.StartsWith("win-", StringComparison.OrdinalIgnoreCase)) return null;
        var markerIndex = generatedSource.IndexOf(ApplicationBuildMetadataMarkers.BuildIconMarker, StringComparison.Ordinal);
        if (markerIndex < 0) return null;
        var valueStart = markerIndex + ApplicationBuildMetadataMarkers.BuildIconMarker.Length;
        var valueEnd = generatedSource.IndexOfAny(['\r', '\n'], valueStart);
        var path = (valueEnd < 0 ? generatedSource[valueStart..] : generatedSource[valueStart..valueEnd]).Trim().TrimEnd('"', '\'', '/', '*', ' ', ';', ')');
        if (path.Length == 0) return null;
        if (!Path.GetExtension(path).Equals(".ico", StringComparison.OrdinalIgnoreCase)) throw new CompilerException("Application.Executable.Icon must reference an .ico file when building a Windows executable.");
        if (!File.Exists(path)) throw new CompilerException("Application.Executable.Icon file was not found: " + Path.GetFileName(path));
        var staged = Path.Combine(root, "application.ico");
        CompilerSecureFileCopy.CopyValidatedRegularFile(path, staged, "Application.Executable.Icon");
        CompilerPathSecurity.HardenTemporaryFile(staged);
        return Path.GetFileName(staged);
    }

    private static string ReadRuntimeIdentifier(ProcessStartInfo startInfo)
    {
        for (var i = 0; i + 1 < startInfo.ArgumentList.Count; i++) if (startInfo.ArgumentList[i] is "-r" or "--runtime") return startInfo.ArgumentList[i + 1] ?? string.Empty;
        return string.Empty;
    }

    private static string CreatePrivateDirectory(string root, string relative, bool harden = true)
    {
        var path = Path.Combine(root, relative);
        Directory.CreateDirectory(path);
        if (harden) CompilerPathSecurity.HardenTemporaryDirectory(path);
        return path;
    }
}
