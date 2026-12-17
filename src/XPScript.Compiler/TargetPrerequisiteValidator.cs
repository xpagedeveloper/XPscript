using System.Diagnostics;
using System.Text.RegularExpressions;

namespace XPScript.Compiler;

internal static class TargetPrerequisiteValidator
{
    private static readonly HashSet<string> VerifiedWorkloads = new(StringComparer.OrdinalIgnoreCase);

    public static void Validate(string runtimeIdentifier)
    {
        if (runtimeIdentifier.Equals("browser-wasm", StringComparison.OrdinalIgnoreCase))
        {
            RequireDotNetSdk("browser-wasm");
            RequireWorkload("wasm-tools");
            return;
        }

        if (runtimeIdentifier is "android-arm64" or "android-x64")
        {
            RequireDotNetSdk("Android");
            RequireWorkload("android");
            ValidateAndroidSdk();
        }
    }

    private static void RequireDotNetSdk(string target)
    {
        var result = Run("dotnet", "--list-sdks");
        if (!result.Success || !result.Output.Split('\n').Any(line => line.TrimStart().StartsWith("10.", StringComparison.Ordinal)))
            throw new CompilerException($"{target} compilation requires the .NET 10 SDK. Install it manually and retry: https://dotnet.microsoft.com/download/dotnet/10.0", "", "configuration");

        var version = Run("dotnet", "--version");
        var selectedVersion = version.Output.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).FirstOrDefault();
        if (!string.IsNullOrWhiteSpace(selectedVersion))
            Console.Error.WriteLine($"Using .NET SDK {selectedVersion} for {target} compilation.");
    }

    private static void RequireWorkload(string workload)
    {
        if (VerifiedWorkloads.Contains(workload)) return;
        Console.Error.WriteLine($"Checking .NET workload '{workload}'...");
        var result = Run("dotnet", "workload list");
        if (result.Success && result.Output.Split('\n').Any(line => line.Trim().StartsWith(workload + " ", StringComparison.OrdinalIgnoreCase) || line.Trim().Equals(workload, StringComparison.OrdinalIgnoreCase)))
        {
            VerifiedWorkloads.Add(workload);
            Console.Error.WriteLine($".NET workload '{workload}' is installed.");
            return;
        }

        // The WASM runtime packs may be present in the SDK layout even when the
        // workload is not registered. Trust `dotnet workload list` for WASM so
        // a stale pack cannot make compilation proceed and fail later.
        if (!workload.Equals("wasm-tools", StringComparison.OrdinalIgnoreCase) && IsWorkloadPresentInSdk(workload))
        {
            VerifiedWorkloads.Add(workload);
            Console.Error.WriteLine($".NET workload '{workload}' is installed (verified from the SDK layout).");
            return;
        }

        if (!result.Success)
            throw new CompilerException($"Unable to verify the '{workload}' .NET workload. Run 'dotnet workload list' manually and ensure the matching workload is installed.", "", "configuration");

        if (!result.Success || !IsWorkloadPresentInSdk(workload))
            throw new CompilerException($"The '{workload}' .NET workload is required for this target, but it is not installed.", "", "configuration");
    }

    private static bool IsWorkloadPresentInSdk(string workload)
    {
        var dotnetRoot = ResolveDotNetRoot();
        if (dotnetRoot is null || !Directory.Exists(dotnetRoot)) return false;

        var patterns = workload.Equals("android", StringComparison.OrdinalIgnoreCase)
            ? new[] { "Microsoft.Android*", "Microsoft.NET.Sdk.Android*" }
            : new[] { "Microsoft.NETCore.App.Runtime.Mono.browser-wasm*", "Microsoft.NET.Runtime.MonoTargets.Sdk*", "Microsoft.NET.Sdk.BlazorWebAssembly*" };

        foreach (var root in new[] { Path.Combine(dotnetRoot, "packs"), Path.Combine(dotnetRoot, "sdk-manifests") })
        {
            if (!Directory.Exists(root)) continue;
            foreach (var pattern in patterns)
                if (Directory.EnumerateDirectories(root, pattern, SearchOption.AllDirectories).Any())
                    return true;
        }

        return false;
    }

    private static string? ResolveDotNetRoot()
    {
        foreach (var variable in new[] { "DOTNET_ROOT", "DOTNET_ROOT(x86)" })
        {
            var value = Environment.GetEnvironmentVariable(variable);
            if (!string.IsNullOrWhiteSpace(value) && Directory.Exists(value)) return value;
        }

        var processPath = Environment.ProcessPath;
        if (!string.IsNullOrWhiteSpace(processPath))
        {
            var root = Path.GetDirectoryName(processPath);
            if (!string.IsNullOrWhiteSpace(root) && Directory.Exists(Path.Combine(root, "packs"))) return root;
        }

        var programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        var standardRoot = Path.Combine(programFiles, "dotnet");
        return Directory.Exists(standardRoot) ? standardRoot : null;
    }

    private static void ValidateAndroidSdk()
    {
        var sdkRoot = ResolveAndroidSdkRoot(
            Environment.GetEnvironmentVariable("ANDROID_SDK_ROOT"),
            Environment.GetEnvironmentVariable("ANDROID_HOME"),
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            OperatingSystem.IsWindows());
        if (string.IsNullOrWhiteSpace(sdkRoot) || !Directory.Exists(sdkRoot))
            throw new CompilerException("Android SDK was not found. Set ANDROID_SDK_ROOT or ANDROID_HOME and install Android SDK Platform 36 and Build Tools manually.", "", "configuration");

        var platformRoot = Path.Combine(sdkRoot, "platforms");
        var platform = Directory.Exists(platformRoot)
            ? Directory.EnumerateDirectories(platformRoot, "android-*", SearchOption.TopDirectoryOnly)
                .Select(path => (path, name: Path.GetFileName(path)))
                .Where(item => Version.TryParse(item.name[8..], out var version) && version.Major >= 36)
                .OrderByDescending(item => Version.Parse(item.name[8..]))
                .Select(item => item.path)
                .FirstOrDefault()
            : null;
        if (platform is null || !File.Exists(Path.Combine(platform, "android.jar")))
            throw new CompilerException($"Android SDK Platform 36 or newer is required. Install it manually with: sdkmanager \"platforms;android-36\" (SDK root: {sdkRoot})", "", "configuration");

        var buildToolsRoot = Path.Combine(sdkRoot, "build-tools");
        var aapt2Name = OperatingSystem.IsWindows() ? "aapt2.exe" : "aapt2";
        var hasAapt2 = Directory.Exists(buildToolsRoot) && Directory.EnumerateFiles(buildToolsRoot, aapt2Name, SearchOption.AllDirectories).Any();
        if (!hasAapt2)
            throw new CompilerException($"Android SDK Build Tools with aapt2 are required. Install them manually with: sdkmanager \"build-tools;35.0.0\" (SDK root: {sdkRoot})", "", "configuration");

        var javaExecutable = ResolveAndroidToolPath(
            "java",
            sdkRoot,
            Environment.GetEnvironmentVariable("JAVA_HOME"),
            OperatingSystem.IsWindows());
        var java = Run(javaExecutable, "-version");
        if (!java.Success)
            throw new CompilerException("Required Android tool 'java' was not found. Install JDK 21 and ensure java is on PATH.", "", "configuration");
        var versionError = JavaVersionError(java.Output);
        if (versionError is not null)
            throw new CompilerException(versionError, "", "configuration");
        var adbExecutable = ResolveAndroidToolPath("adb", sdkRoot, null, OperatingSystem.IsWindows());
        RequireTool(adbExecutable, "Install Android SDK Platform Tools");
    }

    internal static string? ResolveAndroidSdkRoot(string? sdkRoot, string? androidHome, string? localAppData, bool isWindows)
    {
        if (!string.IsNullOrWhiteSpace(sdkRoot)) return sdkRoot;
        if (!string.IsNullOrWhiteSpace(androidHome)) return androidHome;
        if (!isWindows || string.IsNullOrWhiteSpace(localAppData)) return null;
        var defaultRoot = Path.Combine(localAppData, "Android", "Sdk");
        return Directory.Exists(defaultRoot) ? defaultRoot : null;
    }

    internal static string ResolveAndroidToolPath(string executable, string? sdkRoot, string? javaHome, bool isWindows)
    {
        var executableName = isWindows ? executable + ".exe" : executable;
        var candidate = executable.Equals("adb", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(sdkRoot)
            ? Path.Combine(sdkRoot, "platform-tools", executableName)
            : executable.Equals("java", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(javaHome)
                ? Path.Combine(javaHome, "bin", executableName)
                : null;
        return candidate ?? executable;
    }

    internal static string? JavaVersionError(string output)
    {
        var match = Regex.Match(output, "version \\\"(?<version>[^\\\"]+)\\\"", RegexOptions.IgnoreCase);
        if (!match.Success)
            return "Unable to determine the Java version required for Android compilation. Install JDK 21 and ensure java is on PATH.";

        var version = match.Groups["version"].Value;
        var majorText = version.StartsWith("1.", StringComparison.Ordinal) ? version[2..].Split('.')[0] : version.Split(['.', '+', '-'])[0];
        if (int.TryParse(majorText, out var major) && major == 21) return null;
        return $"Android compilation requires JDK 21, but java reports version '{version}'. Select a JDK 21 installation and retry.";
    }

    private static void RequireTool(string executable, string instruction)
    {
        var result = Run(executable, "--version");
        if (!result.Success)
            throw new CompilerException($"Required Android tool '{executable}' was not found. {instruction}.", "", "configuration");
    }

    private static (bool Success, string Output) Run(string executable, string arguments)
    {
        try
        {
            using var process = Process.Start(new ProcessStartInfo
            {
                FileName = executable,
                Arguments = arguments,
                WorkingDirectory = Environment.CurrentDirectory,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            });
            if (process is null) return (false, "");
            var output = process.StandardOutput.ReadToEnd() + Environment.NewLine + process.StandardError.ReadToEnd();
            process.WaitForExit();
            return (process.ExitCode == 0, output);
        }
        catch
        {
            return (false, "");
        }
    }
}
