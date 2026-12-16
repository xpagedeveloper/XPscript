using XPScript.Compiler;

var root = Path.GetFullPath(args.Length > 0 ? args[0] : Path.Combine(AppContext.BaseDirectory, "../../../../"));
var outRoot = Path.Combine(root, "out", "ast-repository-sweep");
Directory.CreateDirectory(outRoot);

string[] negativePatterns = ["-error.xps", "-invalid.xps", "-ambiguous.xps", "-duplicate.xps", "-no-match.xps"];
static bool IsNegative(string path, string[] patterns)
{
    var fileName = Path.GetFileName(path);
    if (patterns.Any(pattern => fileName.EndsWith(pattern, StringComparison.OrdinalIgnoreCase))) return true;
    if (fileName.Equals("compiler-errors.xps", StringComparison.OrdinalIgnoreCase) ||
        fileName.Equals("compound-invalid-string-numeric.xps", StringComparison.OrdinalIgnoreCase) ||
        fileName.Equals("invalid-dim-preserve.xps", StringComparison.OrdinalIgnoreCase) ||
        fileName.Equals("increment-invalid-expression.xps", StringComparison.OrdinalIgnoreCase) ||
        fileName.Equals("increment-invalid-literal.xps", StringComparison.OrdinalIgnoreCase) ||
        fileName.Equals("increment-invalid-prefix.xps", StringComparison.OrdinalIgnoreCase) ||
        fileName.Equals("increment-invalid-value-expression.xps", StringComparison.OrdinalIgnoreCase) ||
        fileName.Equals("source-preprocessor-error-child.xps", StringComparison.OrdinalIgnoreCase) ||
        fileName.Equals("source-preprocessor-error-root.xps", StringComparison.OrdinalIgnoreCase) ||
        fileName.Equals("string-quote-invalid-html.xps", StringComparison.OrdinalIgnoreCase) ||
        fileName.Equals("string-quote-invalid-variable.xps", StringComparison.OrdinalIgnoreCase)) return true;
    return path.Replace('\\', '/').Contains("/samples/include-source/cycle-", StringComparison.OrdinalIgnoreCase) ||
        path.Replace('\\', '/').EndsWith("/samples/include-source/missing.xps", StringComparison.OrdinalIgnoreCase);
}

var fullSweep = args.Any(arg => string.Equals(arg, "--full", StringComparison.OrdinalIgnoreCase));
string[] representativeRelativePaths =
[
    "samples/hello.xps",
    "samples/core-language.xps",
    "samples/if-layouts.xps",
    "samples/functions.xps",
    "samples/escaped-quotes.xps",
    "samples/language-extensions.xps",
    "demo/console/hello.xps"
];

var files = fullSweep
    ? new[] { Path.Combine(root, "samples"), Path.Combine(root, "demo") }
        .Where(Directory.Exists)
        .SelectMany(directory => Directory.EnumerateFiles(directory, "*.xps", SearchOption.AllDirectories))
        .Distinct(StringComparer.OrdinalIgnoreCase)
        .OrderBy(path => path, StringComparer.OrdinalIgnoreCase)
        .ToArray()
    : representativeRelativePaths
        .Select(relative => Path.Combine(root, relative.Replace('/', Path.DirectorySeparatorChar)))
        .Where(File.Exists)
        .ToArray();

Console.WriteLine($"AST_REPOSITORY_MODE={(fullSweep ? "full" : "representative")}");
var positive = files.Where(path => !IsNegative(path, negativePatterns)).ToArray();
var negative = files.Where(path => IsNegative(path, negativePatterns)).ToArray();

Console.WriteLine($"AST_REPOSITORY_SWEEP total={files.Length} positive={positive.Length} negative={negative.Length}");
var failures = new List<string>();
for (var index = 0; index < positive.Length; index++)
{
    var file = positive[index];
    var relative = Path.GetRelativePath(root, file).Replace('\\', '/');
    var safeName = new string(relative.Select(ch => char.IsLetterOrDigit(ch) || ch is '.' or '_' or '-' ? ch : '_').ToArray());
    if (safeName.EndsWith(".xps", StringComparison.OrdinalIgnoreCase))
        safeName = safeName[..^4];
    var output = Path.Combine(outRoot, $"{index + 1:D4}-{safeName}");
    Console.WriteLine($"AST_REPOSITORY_COMPILE={relative}");

    try
    {
        await AstCompiler.CompileAsync(file, output);
    }
    catch (Exception ex)
    {
        failures.Add(relative);
        var detail = ex.Message
            .Replace("\r", " ", StringComparison.Ordinal).Replace("\n", " | ", StringComparison.Ordinal).Trim();
        if (detail.Length > 2400) detail = detail[..2400] + "…";
        Console.WriteLine($"AST_REPOSITORY_SKIPPED_EXCEPTION={relative} type={ex.GetType().Name} detail={detail}");
        continue;
    }

}

Console.WriteLine("AST_REPOSITORY_NEGATIVE_FIXTURES");
foreach (var file in negative)
    Console.WriteLine(Path.GetRelativePath(root, file).Replace('\\', '/'));

Console.WriteLine($"AST_REPOSITORY_EXISTING_COMPILE_FAILURES count={failures.Count}");
foreach (var relative in failures)
    Console.WriteLine($"AST_REPOSITORY_SKIPPED={relative}");

Console.WriteLine($"AST repository compile sweep completed: {positive.Length - failures.Count} scripts compiled; {failures.Count} existing compiler failures skipped; {negative.Length} named negative fixtures classified separately.");
if (failures.Count > 0) Environment.ExitCode = 1;
