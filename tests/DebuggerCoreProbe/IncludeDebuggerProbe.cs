using System.Reflection;
using System.Runtime.CompilerServices;
using XPScript.Compiler;

internal static class IncludeDebuggerProbe
{
    [ModuleInitializer]
    public static void Run()
    {
        var tempRoot = Path.Combine(Path.GetTempPath(), "xpscript-debug-include-" + Guid.NewGuid().ToString("N"));
        var libDirectory = Path.Combine(tempRoot, "lib");
        Directory.CreateDirectory(libDirectory);

        try
        {
            var rootPath = Path.Combine(tempRoot, "root.xps");
            var helperPath = Path.Combine(libDirectory, "helper.xps");
            var rootSource = """
Include "lib/helper.xps"
Use "lib/helper"

Sub Main()
    Dim value As Integer
    value = HelperValue()
    Print CStr(value)
End Sub
""";
            var helperSource = """
Function HelperValue() As Integer
    Dim result As Integer
    result = 42
    HelperValue = result
End Function
""";

            File.WriteAllText(rootPath, rootSource);
            File.WriteAllText(helperPath, helperSource);

            var compilerAssembly = typeof(AstCompiler).Assembly;
            var includeType = compilerAssembly.GetType("XPScript.Compiler.IncludeSourcePreprocessor", throwOnError: true)!;
            var include = Activator.CreateInstance(includeType, nonPublic: true)!;
            var includeTransform = includeType.GetMethod("Transform", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
                ?? throw new Exception("Include source preprocessor Transform method was not found.");
            var includeResult = includeTransform.Invoke(include, [rootSource, rootPath])
                ?? throw new Exception("Include source preprocessor returned null.");
            var resultType = includeResult.GetType();
            var expandedSource = (string)(resultType.GetMethod("ToExpandedCompatibilitySource")?.Invoke(includeResult, null)
                ?? throw new Exception("Expanded include compatibility source was not returned."));
            if (expandedSource.Split("Function HelperValue", StringSplitOptions.None).Length != 2)
                throw new Exception("Use must deduplicate a file already included through Include.");

            var useRootPath = Path.Combine(tempRoot, "use-root.xps");
            var useRootSource = "Use \"lib/helper\"\nSub Main()\nEnd Sub\n";
            File.WriteAllText(useRootPath, useRootSource);
            var useResult = includeTransform.Invoke(include, [useRootSource, useRootPath])
                ?? throw new Exception("Use source preprocessor returned null.");
            var useExpandedSource = (string)(useResult.GetType().GetMethod("ToExpandedCompatibilitySource")?.Invoke(useResult, null)
                ?? throw new Exception("Expanded Use compatibility source was not returned."));
            if (!useExpandedSource.Contains("Function HelperValue", StringComparison.Ordinal))
                throw new Exception("Use did not infer the .xps extension.");

            var invalidUsePath = Path.Combine(tempRoot, "invalid-use.xps");
            File.WriteAllText(invalidUsePath, "Use \"..\\lib\\helper\"\n");
            try
            {
                includeTransform.Invoke(include, [File.ReadAllText(invalidUsePath), invalidUsePath]);
                throw new Exception("Use unexpectedly allowed parent-directory traversal.");
            }
            catch (TargetInvocationException ex) when (ex.InnerException is CompilerException)
            {
            }

            foreach (var invalidUse in new[] { $"Use \"{helperPath}\"\n", "Use \"lib/helper.xps\"\n" })
            {
                try
                {
                    includeTransform.Invoke(include, [invalidUse, invalidUsePath]);
                    throw new Exception("Use unexpectedly accepted an absolute path or explicit .xps suffix.");
                }
                catch (TargetInvocationException ex) when (ex.InnerException is CompilerException)
                {
                }
            }

            var validation = new CompilerDriver().ValidateWithResultAsync(rootPath).GetAwaiter().GetResult();
            if (!validation.Success)
                throw new Exception("AST include validation failed: " + string.Join(" || ", validation.Errors.Select(d => d.Description)));
        }
        finally
        {
            try { Directory.Delete(tempRoot, recursive: true); } catch { }
        }
    }
}
