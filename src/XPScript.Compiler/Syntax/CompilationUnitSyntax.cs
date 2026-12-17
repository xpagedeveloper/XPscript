namespace XPScript.Compiler.Syntax;

public sealed class CompilationUnitSyntax(
    IReadOnlyList<SyntaxNode> declarations,
    IReadOnlyList<StatementSyntax>? topLevelStatements = null,
    IReadOnlyList<CompilationUnitSyntax>? fragments = null,
    IReadOnlyList<CompilationUnitSourceFragment>? sourceFragments = null,
    IReadOnlyList<CompilationUnitTopLevelStatement>? orderedTopLevelStatements = null) : SyntaxNode
{
    public IReadOnlyList<SyntaxNode> Declarations { get; } = declarations;
    public IReadOnlyList<StatementSyntax> TopLevelStatements { get; } = topLevelStatements ?? [];
    public IReadOnlyList<CompilationUnitSyntax> Fragments { get; } = fragments ?? [];
    /// <summary>Physical source ownership for aggregate compilation units.</summary>
    public IReadOnlyList<CompilationUnitSourceFragment> SourceFragments { get; } = sourceFragments ?? [];
    /// <summary>Top-level statements in expanded execution order, with physical source owners.</summary>
    public IReadOnlyList<CompilationUnitTopLevelStatement> OrderedTopLevelStatements { get; } = orderedTopLevelStatements ?? [];
    public OptionCharsetDeclarationSyntax? CharsetDeclaration => Declarations.OfType<OptionCharsetDeclarationSyntax>().FirstOrDefault();
    public bool IsAggregate => Fragments.Count > 0;
    public override SyntaxKind Kind => SyntaxKind.CompilationUnit;
    public override TextSpan Span
    {
        get
        {
            var spans = Declarations.Select(declaration => declaration.Span)
                .Concat(TopLevelStatements.Select(statement => statement.Span))
                .ToArray();
            return spans.Length == 0
                ? new TextSpan(0, 0)
                : TextSpan.FromBounds(spans.Min(span => span.Start), spans.Max(span => span.End));
        }
    }
}
