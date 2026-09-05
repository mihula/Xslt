using Xslt.XPath.Xdm;

namespace Xslt.XPath.Ast;

// XQuery 3.1 AST (package XQ0): data only. Every node derives from XQueryExpr, which XPathEvaluator.Eval routes to EvalXQuery.
// Parsing and evaluation of each node belong to the packages named on the partial-class stubs in Parsing/XQuery and Evaluation/XQuery.
// XQuery nodes only exist in trees parsed at XPathLanguageVersion.XQuery31; the XPath levels and Xslt.Transform never see them.

/// <summary>Base of all XQuery-only expression nodes.</summary>
internal abstract record XQueryExpr : Expr;

// ---------------------------------------------------------------- FLWOR (XQ2)

internal abstract record FlworClause;

/// <summary><c>for $v as T allowing empty at $p in e</c> (one binding per clause).</summary>
internal sealed record ForClause(QName Var, SequenceType? Type, bool AllowingEmpty, QName? PositionVar, Expr In) : FlworClause;
internal sealed record LetClause(QName Var, SequenceType? Type, Expr Value) : FlworClause;
internal sealed record WhereClause(Expr Condition) : FlworClause;
internal sealed record CountClause(QName Var) : FlworClause;

/// <summary>One grouping key of <c>group by $v := e collation "uri"</c> (Value null: the variable is already bound).</summary>
internal readonly record struct GroupingSpec(QName Var, SequenceType? Type, Expr? Value, string? Collation);
internal sealed record GroupByClause(GroupingSpec[] Specs) : FlworClause;

/// <summary>One <c>order by</c> key: <c>EmptyGreatest</c> null = prolog default.</summary>
internal readonly record struct OrderSpec(Expr Key, bool Descending, bool? EmptyGreatest, string? Collation);
internal sealed record OrderByClause(bool Stable, OrderSpec[] Specs) : FlworClause;

/// <summary>Variables of a window start or end condition; every one is optional.</summary>
internal readonly record struct WindowCondition(QName? Current, QName? Position, QName? Previous, QName? Next, Expr When);
internal sealed record WindowClause(bool Sliding, QName Var, SequenceType? Type, Expr In, WindowCondition Start, bool OnlyEnd, WindowCondition? End) : FlworClause;

/// <summary>XQuery FLWOR: in XQuery mode every clause sequence parses to this node (the XPath <c>For</c>/<c>Let</c> nodes stay for the XPath dialect).</summary>
internal sealed record Flwor(FlworClause[] Clauses, Expr Return) : XQueryExpr;

// ---------------------------------------------------------------- other expression forms (XQ4)

/// <summary>A <c>case $v as T1 | T2 return e</c> clause of a <see cref="Typeswitch"/> (Var null when no variable is bound).</summary>
internal readonly record struct TypeswitchCase(QName? Var, SequenceType[] Types, Expr Return);
internal sealed record Typeswitch(Expr Operand, TypeswitchCase[] Cases, QName? DefaultVar, Expr Default) : XQueryExpr;

/// <summary>A name test of a catch clause: <c>*</c>, <c>prefix:*</c>, <c>*:local</c> or an exact name (resolved by the parser).</summary>
internal readonly record struct CatchNameTest(NodeTestKind Kind, QName Name = default, string? Namespace = null, string? Local = null);
internal readonly record struct CatchClause(CatchNameTest[] Names, Expr Body);
internal sealed record TryCatch(Expr Try, CatchClause[] Catches) : XQueryExpr;

/// <summary><c>(# name text #)</c> pragma.</summary>
internal readonly record struct Pragma(QName Name, string Content);
/// <summary>Pragmas around an optional body (<c>Body</c> null when none).</summary>
internal sealed record ExtensionExpr(Pragma[] Pragmas, Expr? Body) : XQueryExpr;

/// <summary><c>ordered { e }</c> / <c>unordered { e }</c>.</summary>
internal sealed record OrderedExpr(bool Ordered, Expr Body) : XQueryExpr;

/// <summary><c>validate [lax|strict|type T] { e }</c>: always raises XQST0075 (no schema awareness).</summary>
internal sealed record ValidateExpr(string Mode, QName? TypeName, Expr Body) : XQueryExpr;

// ---------------------------------------------------------------- constructors (XQ3 runtime, XQ5 direct)

/// <summary>An attribute of a direct element constructor: a name and content parts (literal text parts are <see cref="Literal"/> of xs:string, enclosed expressions any <see cref="Expr"/>).</summary>
internal sealed record DirAttribute(QName Name, Expr[] Parts);

/// <summary>A namespace declaration <c>xmlns[:prefix]="uri"</c> of a direct element constructor (prefix "" = default namespace).</summary>
internal readonly record struct NamespaceDecl(string Prefix, string Uri);

/// <summary><c>&lt;name attrs&gt;content&lt;/name&gt;</c>: content items are literal text (<see cref="Literal"/>), nested constructors or enclosed expressions.</summary>
/// <remarks><c>EnclosingScope</c> holds the namespaces declared by the direct constructors that lexically enclose this one (null when none; the prolog ones are not included). They are in scope for the new element even under copy-namespaces no-inherit, and also when the constructor sits in an enclosed expression.</remarks>
internal sealed record DirElem(QName Name, NamespaceDecl[] NamespaceDecls, DirAttribute[] Attributes, Expr[] Content, NamespaceDecl[]? EnclosingScope = null) : XQueryExpr;
internal sealed record DirComment(string Text) : XQueryExpr;
internal sealed record DirPI(string Target, string Content) : XQueryExpr;

/// <summary>Computed constructor kinds.</summary>
internal enum ComputedKind { Element, Attribute, Document, Text, Comment, ProcessingInstruction, Namespace }

/// <summary><c>element name { content }</c> and friends: <c>Name</c> for a literal name, <c>NameExpr</c> for <c>{ expr }</c> (both null for document/text/comment).</summary>
/// <remarks><c>EnclosingScope</c> (element constructors) is the namespaces declared by the enclosing direct constructors, as for <see cref="DirElem"/>. <c>InScope</c> is a snapshot of the parse-time namespaces (prolog declarations and enclosing direct-constructor <c>xmlns</c> scopes) taken when <c>NameExpr</c> is present: a string name is resolved with it at run time.</remarks>
internal sealed record ComputedConstructor(ComputedKind Kind, QName? Name, Expr? NameExpr, Expr? Content, Xslt.XPath.Parsing.StaticNamespaces? InScope = null, NamespaceDecl[]? EnclosingScope = null) : XQueryExpr;

/// <summary>String constructor <c>``[ text `{ expr }` text ]``</c> (the parser may desugar it to concatenation).</summary>
internal sealed record StringConstructor(Expr[] Parts) : XQueryExpr;

// ---------------------------------------------------------------- modules and prolog (XQ1, XQ6)

internal abstract record Declaration;

/// <summary>Annotation <c>%name("literal", ...)</c> on a function or variable declaration.</summary>
internal readonly record struct Annotation(QName Name, IAtomicValue[] Values);

internal sealed record NamespaceDeclaration(string Prefix, string Uri) : Declaration;
internal enum DefaultNamespaceKind { Element, Function }
internal sealed record DefaultNamespaceDeclaration(DefaultNamespaceKind Kind, string Uri) : Declaration;
internal sealed record BaseUriDeclaration(string Uri) : Declaration;
internal sealed record BoundarySpaceDeclaration(bool Preserve) : Declaration;
internal sealed record OrderingDeclaration(bool Ordered) : Declaration;
internal sealed record EmptyOrderDeclaration(bool Greatest) : Declaration;
internal sealed record ConstructionDeclaration(bool Preserve) : Declaration;
internal sealed record CopyNamespacesDeclaration(bool PreserveNamespaces, bool InheritNamespaces) : Declaration;
internal sealed record DefaultCollationDeclaration(string Uri) : Declaration;
internal sealed record DecimalFormatDeclaration(QName? Name, IReadOnlyDictionary<string, string> Properties) : Declaration;
internal sealed record OptionDeclaration(QName Name, string Value) : Declaration;
internal sealed record VariableDeclaration(QName Name, SequenceType? Type, Expr? Value, bool External, Annotation[] Annotations) : Declaration;
internal sealed record ContextItemDeclaration(SequenceType? Type, Expr? Value, bool External) : Declaration;
internal sealed record FunctionDeclaration(QName Name, FunctionParam[] Params, SequenceType? ReturnType, Expr? Body, bool External, Annotation[] Annotations) : Declaration;
internal sealed record ModuleImport(string? Prefix, string Uri, string[] LocationHints) : Declaration;
internal sealed record SchemaImport(string? Prefix, string Uri, string[] LocationHints) : Declaration;

/// <summary>A parsed main or library module. <c>ModuleNamespace</c> is set for library modules (<c>Body</c> null then).</summary>
internal sealed record ModuleAst(string? Version, string? Encoding, string? ModulePrefix, string? ModuleNamespace, Declaration[] Declarations, Expr? Body)
{
    public bool IsLibrary => ModuleNamespace != null;
}
