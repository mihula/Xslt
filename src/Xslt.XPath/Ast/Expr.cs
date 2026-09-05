using Xslt.XPath.Xdm;

namespace Xslt.XPath.Ast;

/// <summary>
/// Immutable XPath 2.0 AST. Recursive nodes are sealed records (a struct cannot contain itself);
/// small non-recursive parts (ForBinding, NodeTest, Step, PathStep) are record structs.
/// </summary>
internal abstract record Expr;

internal sealed record Literal(IAtomicValue Value) : Expr;
internal sealed record VarRef(QName Name) : Expr;
internal sealed record ContextItem : Expr;
/// <summary>Comma operator; empty array = ().</summary>
internal sealed record Sequence(Expr[] Items) : Expr;
internal sealed record Range(Expr From, Expr To) : Expr;
internal sealed record FunctionCall(QName Name, Expr[] Args) : Expr;

internal enum BinaryOp
{
    Or, And,
    GenEq, GenNe, GenLt, GenLe, GenGt, GenGe,
    ValEq, ValNe, ValLt, ValLe, ValGt, ValGe,
    Is, NodeBefore, NodeAfter,
    Add, Sub, Mul, Div, IDiv, Mod,
    Union, Intersect, Except,
}
internal sealed record Binary(BinaryOp Op, Expr Left, Expr Right) : Expr;
/// <summary>Unary plus/minus.</summary>
internal sealed record Unary(bool Negate, Expr Operand) : Expr;

/// <summary>XPath 3.0 simple map <c>Left ! Right</c>: <c>Right</c> is evaluated once per item of <c>Left</c> (that item as focus); results are concatenated in order, without de-duplication or sorting.</summary>
internal sealed record SimpleMap(Expr Left, Expr Right) : Expr;

internal sealed record If(Expr Cond, Expr Then, Expr Else) : Expr;
internal readonly record struct ForBinding(QName Var, Expr In);
internal sealed record For(ForBinding[] Bindings, Expr Return) : Expr;
internal sealed record Quantified(bool Every, ForBinding[] Bindings, Expr Satisfies) : Expr;

internal enum Axis { Child, Descendant, Attribute, Self, DescendantOrSelf, FollowingSibling, Following, Parent, Ancestor, PrecedingSibling, Preceding, AncestorOrSelf, Namespace }

internal enum NodeTestKind
{
    Name, Wildcard, NsWildcard /* *:local */, PrefixWildcard /* ns:* */,
    AnyNode, Text, Comment, PI, Document, Element, Attribute, NamespaceNode,
    /// <summary><c>schema-element(N)</c>: <c>NodeTest.Name</c> is N. Only produced by a parser that was given a schema-aware context (<c>ParserCore.Schema</c>).</summary>
    SchemaElement,
    /// <summary><c>schema-attribute(N)</c>: <c>NodeTest.Name</c> is N. Only produced by a parser that was given a schema-aware context.</summary>
    SchemaAttribute,
}

/// <summary>Name tests carry resolved expanded names (parser resolves prefixes via the static context).
/// Name: exact QName. NsWildcard: Local set. PrefixWildcard: Namespace set.</summary>
/// <summary>Kind-test details (kept in the AST so pattern code needs no source text): <c>TypeName</c>/<c>TypeNillable</c> are the type
/// annotation of <c>element(N, T)</c> / <c>attribute(N, T)</c> (<c>T?</c> sets TypeNillable); <c>Content</c> holds the inner
/// <c>element(...)</c> test of <c>document-node(element(...))</c> as a zero- or one-element array (a struct cannot contain itself).</summary>
internal readonly record struct NodeTest(NodeTestKind Kind, QName Name = default, string? Namespace = null, string? Local = null,
    QName? TypeName = null, bool TypeNillable = false, NodeTest[]? Content = null)
{
    /// <summary>The inner element test of <c>document-node(element(...))</c>, or null.</summary>
    public NodeTest? ContentTest => Content is { Length: 1 } ? Content[0] : null;
}

/// <summary><c>ExplicitAxis</c> is true when the axis was written out (<c>child::x</c>, <c>attribute::x</c>) rather than abbreviated (<c>x</c>, <c>@x</c>, <c>..</c>).</summary>
internal readonly record struct Step(Axis Axis, NodeTest Test, Expr[] Predicates, bool ExplicitAxis = false);

/// <summary>Exactly one non-null: an axis step, or an arbitrary expression step (E1/E2 where E2 is not an axis step).
/// "//" is expanded by the parser to a descendant-or-self::node() step.</summary>
internal readonly record struct PathStep(Step? AxisStep, Expr? Expression);

/// <summary>Start = null means relative to the context item. Rooted = leading "/" or "//" (start at root of context node).</summary>
internal sealed record Path(Expr? Start, bool Rooted, PathStep[] Steps) : Expr;
internal sealed record Filter(Expr Primary, Expr[] Predicates) : Expr;

/// <summary>ItemType (atomic type name) or KindTest; Occurrence is ' ', '?', '*' or '+'.</summary>
internal sealed record SequenceType(QName? AtomicType, NodeTestKind? KindTest, char Occurrence, bool IsEmptySequence = false, bool IsAnyItem = false, NodeTest? KindNodeTest = null,
    FunctionTypeSpec? Function = null, MapTypeSpec? Map = null, ArrayTypeSpec? Array = null);

/// <summary>
/// The item type <c>function(*)</c> (<see cref="Params"/> null) or <c>function(P1, ..., Pn) as R</c> (XPath 3.0). Maps and arrays (3.1) are
/// function items too, so <c>function(*)</c> matches them; their own item types belong to the type model of work package X2.
/// </summary>
internal sealed record FunctionTypeSpec(SequenceType[]? Params, SequenceType? Return);

/// <summary>The item type <c>map(*)</c> (<see cref="Key"/> and <see cref="Value"/> null) or <c>map(K, V)</c> (XPath 3.1); <c>K</c> is an atomic type.</summary>
internal sealed record MapTypeSpec(SequenceType? Key, SequenceType? Value);

/// <summary>The item type <c>array(*)</c> (<see cref="Member"/> null) or <c>array(T)</c> (XPath 3.1).</summary>
internal sealed record ArrayTypeSpec(SequenceType? Member);

/// <summary>One <c>key : value</c> entry of a <see cref="MapConstructor"/>.</summary>
internal readonly record struct MapEntryExpr(Expr Key, Expr Value);

/// <summary><c>map { k1 : v1, k2 : v2 }</c> (XPath 3.1).</summary>
internal sealed record MapConstructor(MapEntryExpr[] Entries) : Expr;

/// <summary><c>[ e1, e2 ]</c>: an array with one member per expression (XPath 3.1).</summary>
internal sealed record SquareArrayConstructor(Expr[] Members) : Expr;

/// <summary><c>array { e }</c>: an array with one member per item of the value of <c>e</c> (XPath 3.1); Body null for <c>array { }</c>.</summary>
internal sealed record CurlyArrayConstructor(Expr? Body) : Expr;

/// <summary>The key specifier of a lookup: <c>?name</c>, <c>?3</c> (a literal), <c>?(expr)</c>, or <c>?*</c> (Key null, wildcard).</summary>
internal sealed record LookupKey(Expr? Key);

/// <summary><c>input ? key</c> (XPath 3.1 postfix lookup).</summary>
internal sealed record Lookup(Expr Input, LookupKey Key) : Expr;

/// <summary>Unary lookup <c>? key</c>: the lookup is applied to the context item.</summary>
internal sealed record UnaryLookup(LookupKey Key) : Expr;

/// <summary>XPath 3.0 <c>let $a := e1, $b := e2 return r</c>: the bindings are sequential, each sees the ones before it.</summary>
internal sealed record Let(ForBinding[] Bindings, Expr Return) : Expr;

/// <summary>Named function reference <c>name#arity</c>.</summary>
internal sealed record NamedFunctionRef(QName Name, int Arity) : Expr;

/// <summary>One parameter of an inline function; <c>Type</c> is null when undeclared (item()*).</summary>
internal readonly record struct FunctionParam(QName Name, SequenceType? Type);

/// <summary><c>function($p as T, ...) as R { body }</c>; evaluates to a function item that closes over the variables in scope.</summary>
internal sealed record InlineFunction(FunctionParam[] Params, SequenceType? ReturnType, Expr Body) : Expr;

/// <summary>Dynamic function call <c>target(args)</c>.</summary>
internal sealed record DynamicCall(Expr Target, Expr[] Args) : Expr;

/// <summary>The <c>?</c> of a partial function application; only occurs in <see cref="PartialCall.Args"/>.</summary>
internal sealed record ArgumentPlaceholder : Expr;

/// <summary>Partial function application <c>f(?, 1)</c> / <c>$f(?, 1)</c> (a static call is desugared to a <see cref="NamedFunctionRef"/> target); at least one argument is an <see cref="ArgumentPlaceholder"/>.</summary>
internal sealed record PartialCall(Expr Target, Expr[] Args) : Expr;

/// <summary><c>case v1 case v2 return r</c> of a <see cref="Switch"/>.</summary>
internal readonly record struct SwitchCase(Expr[] Values, Expr Return);

/// <summary><c>switch (operand) case ... return ... default return ...</c> (behind <c>LanguageFeatures.SwitchExpression</c>).</summary>
internal sealed record Switch(Expr Operand, SwitchCase[] Cases, Expr Default) : Expr;
internal sealed record InstanceOf(Expr Operand, SequenceType Type) : Expr;
internal sealed record Cast(Expr Operand, QName Target, bool AllowEmpty) : Expr;
internal sealed record Castable(Expr Operand, QName Target, bool AllowEmpty) : Expr;
internal sealed record Treat(Expr Operand, SequenceType Type) : Expr;
