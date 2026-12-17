namespace XPScript.Compiler.Syntax;

/// <summary>One parsed syntax fragment together with the physical source that owns its spans.</summary>
public sealed record CompilationUnitSourceFragment(
    string SourcePath,
    string Source,
    CompilationUnitSyntax Syntax,
    IReadOnlyList<string> IncludeTrace);

/// <summary>Top-level statement occurrence in expanded source order.</summary>
public sealed record CompilationUnitTopLevelStatement(
    string SourcePath,
    string Source,
    StatementSyntax Statement,
    IReadOnlyList<string> IncludeTrace);
