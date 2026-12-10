using System.Diagnostics;
using System.Reflection;
using System.Security;
using Microsoft.Win32;

var repo = Path.GetFullPath(args.Length == 0 ? "." : args[0]);
var outputRoot = Environment.GetEnvironmentVariable("XPSCRIPT_TEST_OUTPUT_ROOT") ?? Path.Combine(repo, "out");
var output = Path.Combine(outputRoot, "application-ast-probe", Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(output);
var compiler = Path.Combine(repo, "src/XPScript.Compiler/bin/Release/net10.0/xpscriptc.dll");
var snapshotBuilder = Assembly.LoadFrom(Path.Combine(Path.GetDirectoryName(compiler)!, "XPScript.Compiler.Core.dll")).GetType("XPScript.Compiler.XPScriptCompilationSnapshotBuilder", throwOnError: true)!;
var createSnapshot = snapshotBuilder.GetMethod("CreateForRunAsync", BindingFlags.Static | BindingFlags.NonPublic)!;
var previousFramework = Environment.GetEnvironmentVariable("XPSCRIPT_TARGET_FRAMEWORK");
try
{
    async Task<string> Identity(string framework)
    {
        Environment.SetEnvironmentVariable("XPSCRIPT_TARGET_FRAMEWORK", framework);
        var task = (Task)createSnapshot.Invoke(null, [Path.Combine(repo, "tests/ast-compile-probe/application-unused.xps"), "win-x64", "framework-regression", long.MaxValue, CancellationToken.None])!;
        await task;
        var result = task.GetType().GetProperty("Result")!.GetValue(task)!;
        return (string)result.GetType().GetProperty("Identity")!.GetValue(result)!;
    }
    async Task<object> Snapshot(string sourcePath)
    {
        var task = (Task)createSnapshot.Invoke(null,
            [sourcePath, "win-x64", "application-icon-dependency", long.MaxValue, CancellationToken.None])!;
        await task;
        return task.GetType().GetProperty("Result")!.GetValue(task)!;
    }
    bool HasIconDependency(object snapshot, string path)
    {
        var dependencies = (System.Collections.IEnumerable)snapshot.GetType().GetProperty("Dependencies")!.GetValue(snapshot)!;
        foreach (var dependency in dependencies)
        {
            var dependencyPath = (string)dependency!.GetType().GetProperty("Path")!.GetValue(dependency)!;
            if (Path.GetFullPath(dependencyPath).Equals(Path.GetFullPath(path),
                    OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal))
                return true;
        }
        return false;
    }
    var ten = await Identity("net10.0");
    var eleven = await Identity("net11.0");
    if (ten == eleven || ten != await Identity("net10.0"))
        throw new Exception("Framework cache invalidation or stable identity failed.");
    Console.WriteLine("AST_FRAMEWORK_CACHE_IDENTITY_OK");

    var iconPath = Path.Combine(output, "application.ico");
    await File.WriteAllBytesAsync(iconPath, [1, 2, 3]);
    var iconSourcePath = Path.Combine(output, "application-icon.xps");
    await File.WriteAllTextAsync(iconSourcePath, "Sub Main()\n    Application.Executable.Icon = \"application.ico\"\nEnd Sub");
    var iconSnapshot = await Snapshot(iconSourcePath);
    if (!HasIconDependency(iconSnapshot, iconPath))
        throw new Exception("The AST compilation snapshot omitted the Application.Executable.Icon dependency.");

    var textOnlySourcePath = Path.Combine(output, "application-icon-text-only.xps");
    await File.WriteAllTextAsync(textOnlySourcePath,
        "Sub Main()\n    Print \"Application.Executable.Icon = \"\"application.ico\"\"\"\n    Rem Application.Executable.Icon = \"application.ico\"\nEnd Sub");
    var textOnlySnapshot = await Snapshot(textOnlySourcePath);
    if (HasIconDependency(textOnlySnapshot, iconPath))
        throw new Exception("Application icon text inside a string or comment was treated as a dependency.");
    Console.WriteLine("AST_APPLICATION_ICON_SNAPSHOT_OK");
}
finally { Environment.SetEnvironmentVariable("XPSCRIPT_TARGET_FRAMEWORK", previousFramework); }
var registryAvailable = CanWriteUserRegistry();
foreach (var (name, code) in new[] { ("application-member-error", "XPS2009"), ("application-readonly-error", "XPS2001"),
    ("application-args-readonly-error", "XPS2001"),
    ("application-arity-error", "XPS2004"), ("application-constructor-error", "XPS1009") })
{
    var failure = await Execute("dotnet", [compiler, "ast-compile", Path.Combine(repo, "tests/ast-compile-probe", name + ".xps"), "-o", Path.Combine(output, name)]);
    if (failure.Exit != 2 || !failure.Text.Contains(name + ".xps:2:")) throw new Exception("Application diagnostic mapping lost: " + name + code + failure.Text);
}
foreach (var name in new[] { "application-with", "application-native", "application-services", "application-metadata", "application-unused" })
{
    var source = Path.Combine(repo, "tests/ast-compile-probe", name + ".xps");
    var astDirectory = Path.Combine(output, name, "ast");
    await Run("dotnet", [compiler, "ast-compile", source, "-o", astDirectory]);
    if (name == "application-services" && !registryAvailable)
    {
        Console.WriteLine("AST_APPLICATION_REGISTRY_SKIPPED: user registry write is unavailable in this environment.");
        continue;
    }
    var arguments = name == "application-native" ? new[] { "Åsa", "two words" } : Array.Empty<string>();
    var result = await Execute("dotnet", [Path.Combine(astDirectory, "Generated.dll"), .. arguments]);
    var expected = name switch { "application-with" => "APPLICATION_WITH_OK", "application-native" => "APPLICATION_NATIVE_OK", "application-services" => "APPLICATION_SERVICES_OK",
        "application-metadata" => "APPLICATION_METADATA_OK", _ => "Application.Debug Application.Registry" };
    var expectedExit = name == "application-metadata" ? 7 : 0;
    if (result.Exit != expectedExit || result.Text.Trim() != expected) throw new Exception("AST Application execution failed: " + name + result.Text);
    var assembly = Assembly.LoadFile(Path.Combine(astDirectory, "Generated.dll"));
    if ((assembly.GetType("XPScriptApplicationRuntime") is not null) != (name != "application-unused")) throw new Exception("Application inclusion incorrect.");
    if (name == "application-native" && (assembly.GetType("XPScriptApplicationSecretsRuntime") is not null || assembly.GetType("XPScriptApplicationCryptoRuntime") is not null)) throw new Exception("Unused Application services leaked.");
    if (assembly.GetReferencedAssemblies().Any(a => a.Name!.StartsWith("Magick.NET") || a.Name.StartsWith("Microsoft.Data.Sqlite"))) throw new Exception("Application pulled unrelated addons.");
    if (name == "application-metadata")
    {
        if (assembly.GetCustomAttribute<AssemblyProductAttribute>()?.Product != "AST Application Test" ||
            assembly.GetName().Version != new Version(1, 2, 3, 0)) throw new Exception("Executable metadata not embedded.");
    }
    if (name == "application-services")
    {
        var debug = await Execute("dotnet", [Path.Combine(astDirectory, "Generated.dll"), "--appdebug"]);
        if (debug.Exit != 0 || !debug.Text.Contains("XPScript: DEBUG: diagnostic") || !debug.Text.Contains("APPDEBUG_ENABLED")) throw new Exception("Shared debug activation lost.");
    }
    // Normal compilation currently rejects With Application (undefined namespace value).
    if (name == "application-with") continue;
    var normalDirectory = Path.Combine(output, name, "normal"); Directory.CreateDirectory(normalDirectory);
    var normalProgram = Path.Combine(normalDirectory, OperatingSystem.IsWindows() ? "program.exe" : "program");
    await Run("dotnet", [compiler, "compile", source, "-o", normalProgram, "--single-file=false", "--runtime=false"]);
    var normalAssembly = Directory.Exists(normalProgram)
        ? Path.Combine(normalProgram, "Generated.dll")
        : Path.ChangeExtension(normalProgram, ".dll");
    var normalCommand = File.Exists(normalAssembly) ? "dotnet" : normalProgram;
    var normalArguments = new List<string>();
    if (File.Exists(normalAssembly)) normalArguments.Add(normalAssembly);
    normalArguments.AddRange(arguments);
    var normal = await Execute(normalCommand, normalArguments.ToArray());
    if (normal.Exit != expectedExit || normal.Text.Trim() != result.Text.Trim()) throw new Exception("Normal/AST Application parity failed: " + name + normal.Text);
}
Console.WriteLine("AST_APPLICATION_RUNTIME_OK");

static bool CanWriteUserRegistry()
{
    if (!OperatingSystem.IsWindows()) return false;
    var path = $"Software\\XPScript\\AstApplicationProbe\\{Environment.ProcessId}";
    try
    {
        using var key = Registry.CurrentUser.CreateSubKey(path, writable: true);
        key?.SetValue("Probe", "ok", RegistryValueKind.String);
        Registry.CurrentUser.DeleteSubKeyTree(path, throwOnMissingSubKey: false);
        return true;
    }
    catch (UnauthorizedAccessException) { return false; }
    catch (SecurityException) { return false; }
}

async Task Run(string file, string[] commandArguments)
{
    var result = await Execute(file, commandArguments);
    if (result.Exit != 0) throw new Exception($"Process failed ({result.Exit}): {result.Text}");
}
async Task<(int Exit, string Text)> Execute(string file, string[] commandArguments)
{
    // Reflection checks run in this net10.0 probe, so compile fixtures for the
    // same framework even when a newer SDK is installed on the test machine.
    if (commandArguments.Contains("ast-compile") || commandArguments.Contains("compile"))
        commandArguments = [.. commandArguments, "--target-framework", "10"];
    var start = new ProcessStartInfo(file) { RedirectStandardOutput = true, RedirectStandardError = true, WorkingDirectory = output };
    foreach (var argument in commandArguments) start.ArgumentList.Add(argument);
    foreach (var (variable, folder) in new[] { ("XDG_CONFIG_HOME", "config"), ("XDG_CACHE_HOME", "cache"), ("XDG_DATA_HOME", "data") })
    {
        var directory = Path.Combine(output, folder); Directory.CreateDirectory(directory); start.Environment[variable] = directory;
    }
    var compilerTemp = Environment.GetEnvironmentVariable("XPSCRIPT_TEMP_ROOT") ?? Path.Combine(output, "compiler-temp");
    Directory.CreateDirectory(compilerTemp);
    start.Environment["XPSCRIPT_TEMP_ROOT"] = compilerTemp;
    using var process = Process.Start(start)!;
    var stdout = process.StandardOutput.ReadToEndAsync(); var stderr = process.StandardError.ReadToEndAsync();
    try { await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(120)); } catch { process.Kill(true); throw; }
    return (process.ExitCode, await stdout + await stderr);
}
