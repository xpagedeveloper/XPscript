using XPScript.Compiler;

if (args.Length != 2)
    throw new ArgumentException("Expected source and output paths.");

var sourcePath = Path.GetFullPath(args[0]);
var outputDirectory = Path.GetFullPath(args[1]);
var runtimeIdentifier = CompilerDriver.CurrentRuntimeIdentifier();
if (Path.GetFileName(sourcePath).Equals("notes-richtext-linked-objects-surface.xps", StringComparison.OrdinalIgnoreCase))
{
    var generatedSource = await AstCompiler.GenerateSourceAsync(
        sourcePath,
        outputDirectory + "-source",
        runtimeIdentifier);
    if (!generatedSource.Contains("XPScriptNotesRichTextItem initializedRichText", StringComparison.Ordinal))
        throw new InvalidOperationException("Initialized NotesRichTextItem locals must retain typed AST storage.");
}

await AstCompiler.CompileAsync(sourcePath, outputDirectory, runtimeIdentifier);
