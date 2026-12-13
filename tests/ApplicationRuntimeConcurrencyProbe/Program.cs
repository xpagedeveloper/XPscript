using System.Collections.Concurrent;
using System.Diagnostics;
using System.Reflection;

var compiler = Assembly.LoadFile(Path.GetFullPath("src/XPScript.Compiler/bin/Release/net10.0/XPScript.Compiler.Core.dll"));
var runtimeSourceType = compiler.GetType("XPScript.Compiler.ApplicationRuntimeSource", throwOnError: true)!;
var codeField = runtimeSourceType.GetField("CoreCode", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)
    ?? throw new InvalidOperationException("ApplicationRuntimeSource.CoreCode was not found.");
var runtimeSource = codeField.GetRawConstantValue() as string
    ?? throw new InvalidOperationException("ApplicationRuntimeSource.Code was not a constant string.");
var repositoryRoot = Path.GetFullPath(".");

var tempRoot = Path.Combine(Path.GetTempPath(), "XPScriptApplicationConcurrency", Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(tempRoot);
try
{
    await File.WriteAllTextAsync(Path.Combine(tempRoot, "Probe.csproj"), """
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <OutputType>Exe</OutputType>
    <TargetFramework>net10.0</TargetFramework>
    <ImplicitUsings>enable</ImplicitUsings>
    <Nullable>enable</Nullable>
  </PropertyGroup>
</Project>
""");

    var probeSource = """
using System.Collections.Concurrent;

internal sealed class LSArray
{
    private readonly ConcurrentDictionary<int, object?> _values = new();
    private readonly int _lower;
    private readonly int _upper;
    public LSArray(string typeName, bool dynamic) { ElementType = typeName; IsAllocated = false; }
    public LSArray(string typeName, bool dynamic, int[] lower, int[] upper)
    {
        ElementType = typeName;
        IsAllocated = true;
        _lower = lower.Length == 0 ? 0 : lower[0];
        _upper = upper.Length == 0 ? -1 : upper[0];
    }
    public string ElementType { get; }
    public bool IsAllocated { get; }
    public int Rank => IsAllocated ? 1 : 0;
    public int LBound(int dimension = 1) => _lower;
    public int UBound(int dimension = 1) => _upper;
    public void Set(object? value, int index) => _values[index] = value;
    public object? Get(int index) => _values.TryGetValue(index, out var value) ? value : null;
}

internal static class XPScriptRuntime
{
    public static byte CByte(object? value) => Convert.ToByte(value);
    public static int CInt(object? value) => Convert.ToInt32(value);
    public static long CLng(object? value) => Convert.ToInt64(value);
    public static string CStr(object? value) => Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture) ?? string.Empty;
}

internal sealed class XPScriptRuntimeException : Exception
{
    public XPScriptRuntimeException(int number, string message) : base(message) => Number = number;
    public int Number { get; }
}

""" + runtimeSource + """

internal static class Program
{
    public static void Main()
    {
        var expected = new[] { "alpha", "two words", "ÅÄÖ-漢字", "" };
        XPScriptApplicationRuntime.SetArgs(expected);

        var expectedPath = XPScriptApplicationRuntime.ExecutablePath;
        var expectedFile = XPScriptApplicationRuntime.ExecutableFileName;
        var expectedDirectory = XPScriptApplicationRuntime.ExecutableDirectory;
        var expectedTemp = XPScriptApplicationRuntime.TempPath;
        var expectedCommandLine = XPScriptApplicationRuntime.CommandLine;
        var errors = new ConcurrentQueue<string>();

        Parallel.For(0, 20000, new ParallelOptions { MaxDegreeOfParallelism = Math.Max(4, Environment.ProcessorCount) }, iteration =>
        {
            try
            {
                if (XPScriptApplicationRuntime.ArgCount != expected.Length) errors.Enqueue("ArgCount changed");
                for (var i = 0; i < expected.Length; i++)
                    if (XPScriptApplicationRuntime.Arg(i) != expected[i]) errors.Enqueue($"Arg({i}) changed");

                var copy = XPScriptApplicationRuntime.Args();
                if (!Equals(copy.Get(0), "alpha")) errors.Enqueue("Args copy did not contain expected value");
                copy.Set("mutated-" + iteration, 0);
                if (XPScriptApplicationRuntime.Arg(0) != "alpha") errors.Enqueue("Mutating Args copy changed runtime state");

                if (XPScriptApplicationRuntime.CommandLine != expectedCommandLine) errors.Enqueue("CommandLine changed");
                if (XPScriptApplicationRuntime.ExecutablePath != expectedPath) errors.Enqueue("ExecutablePath changed");
                if (XPScriptApplicationRuntime.ExecutableFileName != expectedFile) errors.Enqueue("ExecutableFileName changed");
                if (XPScriptApplicationRuntime.ExecutableDirectory != expectedDirectory) errors.Enqueue("ExecutableDirectory changed");
                if (XPScriptApplicationRuntime.TempPath != expectedTemp) errors.Enqueue("TempPath changed");
                if (XPScriptApplicationRuntime.Path != expectedPath) errors.Enqueue("Path alias changed");
                if (XPScriptApplicationRuntime.FileName != expectedFile) errors.Enqueue("FileName alias changed");
            }
            catch (Exception ex)
            {
                errors.Enqueue(ex.GetType().Name + ": " + ex.Message);
            }
        });

        if (!errors.IsEmpty)
            throw new Exception("Concurrent Application reads were not stable: " + string.Join(" | ", errors.Take(10)));

        if (XPScriptApplicationRuntime.ArgCount != expected.Length || XPScriptApplicationRuntime.Arg(0) != "alpha")
            throw new Exception("Application state changed after concurrent reads.");

        Console.WriteLine("APPLICATION-CONCURRENT-READS=OK");
    }
}
""";

    await File.WriteAllTextAsync(Path.Combine(tempRoot, "Program.cs"), probeSource);

    var start = new ProcessStartInfo
    {
        FileName = "dotnet",
        WorkingDirectory = repositoryRoot,
        UseShellExecute = false,
        RedirectStandardOutput = true,
        RedirectStandardError = true
    };
    start.ArgumentList.Add("run");
    start.ArgumentList.Add("--project");
    start.ArgumentList.Add(Path.Combine(tempRoot, "Probe.csproj"));
    start.ArgumentList.Add("-c");
    start.ArgumentList.Add("Release");

    using var process = Process.Start(start) ?? throw new InvalidOperationException("Unable to start concurrency probe.");
    var stdoutTask = process.StandardOutput.ReadToEndAsync();
    var stderrTask = process.StandardError.ReadToEndAsync();
    using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(3));
    try
    {
        await process.WaitForExitAsync(timeout.Token);
    }
    catch (OperationCanceledException)
    {
        try { process.Kill(entireProcessTree: true); } catch { }
        await process.WaitForExitAsync();
        var partialOutput = await stdoutTask;
        var partialError = await stderrTask;
        throw new TimeoutException($"Application runtime concurrency probe exceeded 3 minutes.\n{partialOutput}\n{partialError}");
    }
    var stdout = await stdoutTask;
    var stderr = await stderrTask;
    if (process.ExitCode != 0)
        throw new Exception($"Application runtime concurrency probe failed with exit code {process.ExitCode}.\n{stdout}\n{stderr}");
    if (!stdout.Contains("APPLICATION-CONCURRENT-READS=OK", StringComparison.Ordinal))
        throw new Exception("Application runtime concurrency probe did not report success.\n" + stdout + "\n" + stderr);

    Console.WriteLine("APPLICATION-RUNTIME-SOURCE-CONCURRENCY=OK");
}
finally
{
    try { Directory.Delete(tempRoot, recursive: true); } catch { }
}
