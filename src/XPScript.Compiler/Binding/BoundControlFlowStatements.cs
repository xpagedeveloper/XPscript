using XPScript.Compiler.Syntax;

namespace XPScript.Compiler.Binding;

public sealed class BoundAssignmentStatement(BoundExpression target, BoundExpression expression, bool isSet) : BoundStatement
{
    public BoundExpression Target { get; } = target;
    public BoundExpression Expression { get; } = expression;
    public bool IsSet { get; } = isSet;
    public override BoundNodeKind Kind => BoundNodeKind.AssignmentStatement;
}

public sealed class BoundVariableDeclarationStatement(LocalSymbol local, BoundExpression? initializer, bool emptyArray = false, int? arrayLength = null) : BoundStatement
{
    public LocalSymbol Local { get; } = local;
    public BoundExpression? Initializer { get; } = initializer;
    public bool EmptyArray { get; } = emptyArray;
    public int? ArrayLength { get; } = arrayLength;
    public override BoundNodeKind Kind => BoundNodeKind.VariableDeclarationStatement;
}

public sealed class BoundErrorStatement(BoundExpression number, BoundExpression? description) : BoundStatement
{
    public BoundExpression Number { get; } = number;
    public BoundExpression? Description { get; } = description;
    public override BoundNodeKind Kind => BoundNodeKind.ErrorStatement;
}

public enum BoundErrorHandlerMode
{
    ResumeNext,
    Disable,
    GoToLabel
}

public sealed record BoundErrorHandlerState(BoundErrorHandlerMode Mode, string? HandlerLabel = null);

public sealed class BoundOnErrorStatement(BoundErrorHandlerMode mode, string? target, int? errorNumber = null) : BoundStatement
{
    public BoundErrorHandlerMode Mode { get; } = mode;
    public string? Target { get; } = target;
    public int? ErrorNumber { get; } = errorNumber;
    public BoundErrorHandlerState State => new(Mode, Target);
    public override BoundNodeKind Kind => BoundNodeKind.OnErrorStatement;
}

public enum BoundResumeMode
{
    Current,
    Next,
    Label
}

public sealed record BoundResumeTarget(BoundResumeMode Mode, string? Label = null);

public sealed class BoundResumeStatement(BoundResumeMode mode, string? target) : BoundStatement
{
    public BoundResumeMode Mode { get; } = mode;
    public string? Target { get; } = target;
    public BoundResumeTarget ResumeTarget => new(Mode, Target);
    public override BoundNodeKind Kind => BoundNodeKind.ResumeStatement;
}

public sealed class BoundExpressionStatement(BoundExpression expression) : BoundStatement
{
    public BoundExpression Expression { get; } = expression;
    public override BoundNodeKind Kind => BoundNodeKind.ExpressionStatement;
}

public sealed class BoundNoOpStatement : BoundStatement
{
    public override BoundNodeKind Kind => BoundNodeKind.NoOpStatement;
}

public sealed class BoundReturnStatement(BoundExpression? expression) : BoundStatement
{
    public BoundExpression? Expression { get; } = expression;
    public override BoundNodeKind Kind => BoundNodeKind.ReturnStatement;
}

public sealed record BoundElseIfClause(BoundExpression Condition, IReadOnlyList<BoundStatement> Statements)
{
    public TextSpan? Span { get; init; }
}

public sealed class BoundIfStatement(
    BoundExpression condition,
    IReadOnlyList<BoundStatement> thenStatements,
    IReadOnlyList<BoundElseIfClause> elseIfClauses,
    IReadOnlyList<BoundStatement> elseStatements) : BoundStatement
{
    public BoundExpression Condition { get; } = condition;
    public IReadOnlyList<BoundStatement> ThenStatements { get; } = thenStatements;
    public IReadOnlyList<BoundElseIfClause> ElseIfClauses { get; } = elseIfClauses;
    public IReadOnlyList<BoundStatement> ElseStatements { get; } = elseStatements;
    public override BoundNodeKind Kind => BoundNodeKind.IfStatement;
}

public sealed class BoundForStatement(
    int loopId,
    BoundNameExpression variable,
    BoundExpression fromExpression,
    BoundExpression toExpression,
    BoundExpression? stepExpression,
    IReadOnlyList<BoundStatement> statements) : BoundStatement
{
    public BoundForStatement(BoundNameExpression variable, BoundExpression fromExpression, BoundExpression toExpression,
        BoundExpression? stepExpression, IReadOnlyList<BoundStatement> statements)
        : this(0, variable, fromExpression, toExpression, stepExpression, statements) { }

    public int LoopId { get; } = loopId;
    public BoundNameExpression Variable { get; } = variable;
    public BoundExpression FromExpression { get; } = fromExpression;
    public BoundExpression ToExpression { get; } = toExpression;
    public BoundExpression? StepExpression { get; } = stepExpression;
    public IReadOnlyList<BoundStatement> Statements { get; } = statements;
    public override BoundNodeKind Kind => BoundNodeKind.ForStatement;
}

public sealed class BoundForAllStatement(
    int loopId,
    BoundNameExpression variable,
    BoundExpression collection,
    IReadOnlyList<BoundStatement> statements) : BoundStatement
{
    public BoundForAllStatement(BoundNameExpression variable, BoundExpression collection, IReadOnlyList<BoundStatement> statements)
        : this(0, variable, collection, statements) { }

    public int LoopId { get; } = loopId;
    public BoundNameExpression Variable { get; } = variable;
    public BoundExpression Collection { get; } = collection;
    public IReadOnlyList<BoundStatement> Statements { get; } = statements;
    public override BoundNodeKind Kind => BoundNodeKind.ForAllStatement;
}

public sealed class BoundWhileStatement(BoundExpression condition, IReadOnlyList<BoundStatement> statements) : BoundStatement
{
    public BoundExpression Condition { get; } = condition;
    public IReadOnlyList<BoundStatement> Statements { get; } = statements;
    public override BoundNodeKind Kind => BoundNodeKind.WhileStatement;
}

public sealed class BoundDoStatement(
    int loopId,
    BoundExpression? condition,
    SyntaxKind? conditionKind,
    bool isPostTest,
    IReadOnlyList<BoundStatement> statements) : BoundStatement
{
    public int LoopId { get; } = loopId;
    public BoundExpression? Condition { get; } = condition;
    public SyntaxKind? ConditionKind { get; } = conditionKind;
    public bool IsPostTest { get; } = isPostTest;
    public IReadOnlyList<BoundStatement> Statements { get; } = statements;
    public override BoundNodeKind Kind => BoundNodeKind.DoStatement;
}

public sealed record BoundCaseClause(
    SelectCaseKind CaseKind,
    SyntaxKind? OperatorKind,
    BoundExpression? LowerExpression,
    BoundExpression? UpperExpression,
    IReadOnlyList<BoundStatement> Statements)
{
    public TextSpan? Span { get; init; }
}

public sealed class BoundSelectStatement(BoundExpression expression, IReadOnlyList<BoundCaseClause> cases) : BoundStatement
{
    public BoundExpression Expression { get; } = expression;
    public IReadOnlyList<BoundCaseClause> Cases { get; } = cases;
    public override BoundNodeKind Kind => BoundNodeKind.SelectStatement;
}
