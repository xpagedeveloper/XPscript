namespace XPScript.Compiler.Binding;

public sealed class BoundMemberAccessExpression(
    BoundExpression receiver,
    string name,
    Type type,
    XpTypeSymbol? semanticType = null,
    bool isFieldStorage = false,
    PropertyAssignmentKind assignmentKind = PropertyAssignmentKind.Unspecified,
    bool isWritableAccessor = false,
    Type? assignmentType = null) : BoundExpression
{
    public BoundExpression Receiver { get; } = receiver;
    public string Name { get; } = name;
    public bool IsFieldStorage { get; } = isFieldStorage;
    public bool IsWritableAccessor { get; } = isWritableAccessor;
    public PropertyAssignmentKind AssignmentKind { get; } = assignmentKind;
    public Type? AssignmentType { get; } = assignmentType;
    public override BoundNodeKind Kind => BoundNodeKind.MemberAccessExpression;
    public override Type Type => type;
    public override XpTypeSymbol SemanticType => semanticType ?? XpTypeSymbol.FromClr(type);
}
