using Xslt.XPath.Xdm;

namespace Xslt.XPath.Ast;

/// <summary>
/// Immutable XPath 2.0 AST. Recursive nodes are sealed records (a struct cannot contain itself);
/// small non-recursive parts (ForBinding, NodeTest, Step, PathStep) are record structs.
/// </summary>
public abstract record Expr;

public sealed record Literal(IAtomicValue Value) : Expr;
public sealed record VarRef(QName Name) : Expr;
public sealed record ContextItem : Expr;
/// <summary>Comma operator; empty array = ().</summary>
public sealed record Sequence(Expr[] Items) : Expr;
public sealed record Range(Expr From, Expr To) : Expr;
public sealed record FunctionCall(QName Name, Expr[] Args) : Expr;

public enum BinaryOp
{
    Or, And,
    GenEq, GenNe, GenLt, GenLe, GenGt, GenGe,
    ValEq, ValNe, ValLt, ValLe, ValGt, ValGe,
    Is, NodeBefore, NodeAfter,
    Add, Sub, Mul, Div, IDiv, Mod,
    Union, Intersect, Except,
}
public sealed record Binary(BinaryOp Op, Expr Left, Expr Right) : Expr;
/// <summary>Unary plus/minus.</summary>
public sealed record Unary(bool Negate, Expr Operand) : Expr;

public sealed record If(Expr Cond, Expr Then, Expr Else) : Expr;
public readonly record struct ForBinding(QName Var, Expr In);
public sealed record For(ForBinding[] Bindings, Expr Return) : Expr;
public sealed record Quantified(bool Every, ForBinding[] Bindings, Expr Satisfies) : Expr;

public enum Axis { Child, Descendant, Attribute, Self, DescendantOrSelf, FollowingSibling, Following, Parent, Ancestor, PrecedingSibling, Preceding, AncestorOrSelf, Namespace }

public enum NodeTestKind
{
    Name, Wildcard, NsWildcard /* *:local */, PrefixWildcard /* ns:* */,
    AnyNode, Text, Comment, PI, Document, Element, Attribute
}

/// <summary>Name tests carry resolved expanded names (parser resolves prefixes via the static context).
/// Name: exact QName. NsWildcard: Local set. PrefixWildcard: Namespace set.</summary>
public readonly record struct NodeTest(NodeTestKind Kind, QName Name = default, string? Namespace = null, string? Local = null);

public readonly record struct Step(Axis Axis, NodeTest Test, Expr[] Predicates);

/// <summary>Exactly one non-null: an axis step, or an arbitrary expression step (E1/E2 where E2 is not an axis step).
/// "//" is expanded by the parser to a descendant-or-self::node() step.</summary>
public readonly record struct PathStep(Step? AxisStep, Expr? Expression);

/// <summary>Start = null means relative to the context item. Rooted = leading "/" or "//" (start at root of context node).</summary>
public sealed record Path(Expr? Start, bool Rooted, PathStep[] Steps) : Expr;
public sealed record Filter(Expr Primary, Expr[] Predicates) : Expr;

/// <summary>ItemType (atomic type name) or KindTest; Occurrence is ' ', '?', '*' or '+'.</summary>
public sealed record SequenceType(QName? AtomicType, NodeTestKind? KindTest, char Occurrence, bool IsEmptySequence = false, bool IsAnyItem = false, NodeTest? KindNodeTest = null);
public sealed record InstanceOf(Expr Operand, SequenceType Type) : Expr;
public sealed record Cast(Expr Operand, QName Target, bool AllowEmpty) : Expr;
public sealed record Castable(Expr Operand, QName Target, bool AllowEmpty) : Expr;
public sealed record Treat(Expr Operand, SequenceType Type) : Expr;
