using System.Runtime.CompilerServices;
using Xslt.XPath.Ast;
using Xslt.XPath.Xdm;
using Path = Xslt.XPath.Ast.Path;
using Range = Xslt.XPath.Ast.Range;

namespace Xslt.Transform.Streaming.Analysis;

/// <summary>
/// The static type inference of XSLT 3.0 section 19.1 (not schema-aware, 19.1.3): the U-type of an expression, given the U-type of the context
/// item. It is an over-approximation: whatever cannot be determined gives <see cref="UType.Any"/>. Shared by the expression (A1), path (A2) and
/// call (A3) rules. Variable types are kept per <see cref="Env"/> (<see cref="SetVariableType"/>) so that <c>Env</c> itself is unchanged.
/// </summary>
internal static class StaticTypes
{
    private const string FnNs = "http://www.w3.org/2005/xpath-functions";
    private const string MathNs = "http://www.w3.org/2005/xpath-functions/math";
    private const string XsNs = "http://www.w3.org/2001/XMLSchema";

    private static readonly ConditionalWeakTable<Env, Dictionary<QName, UType>> VarTypes = new();

    /// <summary>Records the static type of a variable binding (a for/let/some/every variable: the type of its bound expression).</summary>
    public static void SetVariableType(Env env, QName name, UType type) => VarTypes.GetOrCreateValue(env)[name] = type;

    /// <summary>Forgets a variable binding (leaving its scope).</summary>
    public static void RemoveVariableType(Env env, QName name) => VarTypes.GetOrCreateValue(env).Remove(name);

    /// <summary>The recorded type of a variable, or null when none is known (the declared type of a parameter is set by the declaration analysers).</summary>
    public static UType? VariableType(Env env, QName name) => VarTypes.GetOrCreateValue(env).TryGetValue(name, out var t) ? t : null;

    /// <summary>
    /// The static type of <paramref name="e"/> when the context item has type <paramref name="cit"/>. <paramref name="predicate"/> says the expression
    /// is (the top of) a predicate, where an arithmetic expression is numeric (19.1) instead of U{A}.
    /// </summary>
    public static UType Infer(Expr e, UType cit, Env env, bool predicate = false)
    {
        CompileGuard.Check();
        switch (e)
        {
            case Literal l: return OfXsType(l.Value.Type);
            case VarRef v: return VariableType(env, v.Name) ?? UType.Any;
            case ContextItem: return cit;
            case Sequence s: return s.Items.Aggregate(UType.None, (acc, i) => acc | Infer(i, cit, env));
            case Range: return UType.Decimal;
            case Unary: return predicate ? UType.Numeric : UType.Atomic;
            case Binary b: return InferBinary(b, cit, env, predicate);
            case If i: return Infer(i.Then, cit, env) | Infer(i.Else, cit, env);
            case For f: return InferBound(f.Bindings, f.Return, cit, env);
            case Let l: return InferBound(l.Bindings, l.Return, cit, env);
            case Quantified: return UType.Boolean;
            case Cast c: return OfTypeName(c.Target) ?? UType.Atomic;
            case Castable or InstanceOf: return UType.Boolean;
            case Treat t: return OfSequenceType(t.Type);
            case SimpleMap m: return Infer(m.Right, Infer(m.Left, cit, env), env);
            case Filter f: return Infer(f.Primary, cit, env);
            case Path p: return InferPath(p, cit, env);
            case FunctionCall fc: return InferCall(fc, cit, env);
            case Switch sw: return sw.Cases.Aggregate(Infer(sw.Default, cit, env), (acc, c) => acc | Infer(c.Return, cit, env));
            case MapConstructor or SquareArrayConstructor or CurlyArrayConstructor or InlineFunction or NamedFunctionRef or PartialCall:
                return UType.Function;
            default: return UType.Any;
        }
    }

    private static UType InferBinary(Binary b, UType cit, Env env, bool predicate)
    {
        switch (b.Op)
        {
            case BinaryOp.Or or BinaryOp.And or BinaryOp.Is or BinaryOp.NodeBefore or BinaryOp.NodeAfter:
            case >= BinaryOp.GenEq and <= BinaryOp.ValGe:
                return UType.Boolean;
            case BinaryOp.Union: return (Infer(b.Left, cit, env) | Infer(b.Right, cit, env)) & UType.Node;
            case BinaryOp.Intersect: return Infer(b.Left, cit, env) & Infer(b.Right, cit, env) & UType.Node;
            case BinaryOp.Except: return Infer(b.Left, cit, env) & UType.Node;
            default: return predicate ? UType.Numeric : UType.Atomic;
        }
    }

    private static UType InferBound(ForBinding[] bindings, Expr ret, UType cit, Env env)
    {
        var saved = new List<(QName Name, UType? Old)>();
        foreach (var b in bindings)
        {
            saved.Add((b.Var, VariableType(env, b.Var)));
            SetVariableType(env, b.Var, Infer(b.In, cit, env));
        }
        var result = Infer(ret, cit, env);
        for (int i = saved.Count - 1; i >= 0; i--)
        {
            if (saved[i].Old is { } old) SetVariableType(env, saved[i].Name, old);
            else RemoveVariableType(env, saved[i].Name);
        }
        return result;
    }

    private static UType InferPath(Path p, UType cit, Env env)
    {
        var t = p.Start is { } start ? Infer(start, cit, env) : p.Rooted ? UType.Document : cit;
        foreach (var s in p.Steps)
            t = s.AxisStep is { } step ? OfStep(step.Axis, step.Test, t) : Infer(s.Expression!, t, env);
        return t;
    }

    /// <summary>The type of an axis step: K(axis, context item type) intersected with the kinds the node test selects (19.1).</summary>
    public static UType OfStep(Axis axis, NodeTest test, UType cit) => AxisKinds(axis, cit) & TestKinds(test, axis);

    private const UType ContentKinds = UType.Element | UType.Text | UType.Comment | UType.ProcessingInstruction;

    /// <summary>K(axis, CIT) of the 19.1 table.</summary>
    public static UType AxisKinds(Axis axis, UType cit)
    {
        bool elem = cit.Intersects(UType.Element), elemOrDoc = cit.Intersects(UType.CanHaveChildren);
        return axis switch
        {
            Axis.Self => cit,
            Axis.Attribute => elem ? UType.Attribute : UType.None,
            Axis.Namespace => elem ? UType.Namespace : UType.None,
            Axis.Child or Axis.Descendant => elemOrDoc ? ContentKinds : UType.None,
            Axis.DescendantOrSelf => (elemOrDoc ? ContentKinds : UType.None) | cit,
            Axis.Following or Axis.Preceding or Axis.FollowingSibling or Axis.PrecedingSibling =>
                cit == UType.None || cit == UType.Document ? UType.None : ContentKinds,
            Axis.Parent or Axis.Ancestor => cit == UType.None || cit == UType.Document ? UType.None : UType.Element | UType.Document,
            Axis.AncestorOrSelf => (cit == UType.None || cit == UType.Document ? UType.None : UType.Element | UType.Document) | cit,
            _ => UType.Node,
        };
    }

    /// <summary>The node kinds a node test can select on an axis (a name test selects the principal node kind of the axis).</summary>
    public static UType TestKinds(NodeTest t, Axis axis) => t.Kind switch
    {
        NodeTestKind.Name or NodeTestKind.PrefixWildcard when axis == Axis.Namespace && AxisPostures.NamespaceNodeNeverMatches(t) => UType.None,   // P6.4b
        NodeTestKind.Name or NodeTestKind.Wildcard or NodeTestKind.NsWildcard or NodeTestKind.PrefixWildcard =>
            axis == Axis.Attribute ? UType.Attribute : axis == Axis.Namespace ? UType.Namespace : UType.Element,
        NodeTestKind.AnyNode => UType.Node,
        NodeTestKind.Text => UType.Text,
        NodeTestKind.Comment => UType.Comment,
        NodeTestKind.PI => UType.ProcessingInstruction,
        NodeTestKind.Document => UType.Document,
        NodeTestKind.Element or NodeTestKind.SchemaElement => UType.Element,   // SC8: the schema kind tests have the kind of element() and attribute() (the analysis is not schema-aware)
        NodeTestKind.Attribute or NodeTestKind.SchemaAttribute => UType.Attribute,
        NodeTestKind.NamespaceNode => UType.Namespace,
        _ => UType.Node,
    };

    // ---- function calls

    private static readonly HashSet<string> StringFns = new(StringComparer.Ordinal)
    {
        "string", "name", "local-name", "concat", "string-join", "normalize-space", "normalize-unicode", "substring", "substring-before",
        "substring-after", "upper-case", "lower-case", "translate", "replace", "encode-for-uri", "generate-id", "format-number", "format-date",
        "format-dateTime", "format-time", "unparsed-text", "serialize", "default-collation", "iri-to-uri", "escape-html-uri", "codepoints-to-string",
    };

    private static readonly HashSet<string> BooleanFns = new(StringComparer.Ordinal)
    {
        "not", "exists", "empty", "boolean", "contains", "starts-with", "ends-with", "matches", "true", "false", "deep-equal", "lang", "nilled",
        "has-children", "doc-available", "unparsed-text-available", "element-available", "function-available", "type-available", "current-merge-group-exists",
    };

    private static readonly HashSet<string> IntegerFns = new(StringComparer.Ordinal) { "count", "string-length", "position", "last" };

    private static readonly HashSet<string> NumericFns = new(StringComparer.Ordinal) { "abs", "ceiling", "floor", "round", "round-half-to-even" };

    private static readonly HashSet<string> UriFns = new(StringComparer.Ordinal) { "base-uri", "document-uri", "namespace-uri", "resolve-uri", "static-base-uri" };

    /// <summary>Transmission arguments (19.8.9): the result type is intersected with their types.</summary>
    private static readonly Dictionary<string, int[]> TransmissionArgs = new(StringComparer.Ordinal)
    {
        ["head"] = [0], ["tail"] = [0], ["remove"] = [0], ["subsequence"] = [0], ["unordered"] = [0], ["zero-or-one"] = [0], ["one-or-more"] = [0],
        ["exactly-one"] = [0], ["trace"] = [0], ["insert-before"] = [0, 2], ["outermost"] = [0],
    };

    private static UType InferCall(FunctionCall fc, UType cit, Env env)
    {
        var name = fc.Name;
        if (name.Namespace == XsNs) return OfTypeName(name) ?? UType.Atomic;
        if (name.Namespace == MathNs) return UType.Double;
        if (name.Namespace != FnNs && name.Namespace.Length != 0) return UType.Any;
        var local = name.Local;
        if (local == "current" && fc.Args.Length == 0) return cit;
        if (local == "root") return UType.Node;
        if (local == "data") return UType.Atomic;
        UType declared = StringFns.Contains(local) ? UType.String
            : BooleanFns.Contains(local) ? UType.Boolean
            : IntegerFns.Contains(local) ? UType.Decimal
            : local == "number" ? UType.Double
            : NumericFns.Contains(local) ? UType.Numeric
            : UriFns.Contains(local) ? UType.AnyUri
            : local is "outermost" or "innermost" or "copy-of" or "snapshot" ? UType.Node
            : UType.Any;
        if (TransmissionArgs.TryGetValue(local, out var idx))
        {
            var union = UType.None;
            foreach (var i in idx)
                if (i < fc.Args.Length) union |= Infer(fc.Args[i], cit, env);
            declared &= union;
        }
        return declared;
    }

    // ---- type names and sequence types

    public static UType OfXsType(XsType t) => t switch
    {
        XsType.UntypedAtomic => UType.UntypedAtomic,
        XsType.Boolean => UType.Boolean,
        XsType.Float => UType.Float,
        XsType.Double => UType.Double,
        XsType.AnyUri => UType.AnyUri,
        XsType.QName => UType.QName,
        XsType.Date => UType.Date,
        XsType.DateTime => UType.DateTime,
        XsType.Time => UType.Time,
        XsType.Duration or XsType.YearMonthDuration or XsType.DayTimeDuration => UType.Duration,
        XsType.GYearMonth => UType.GYearMonth,
        XsType.GYear => UType.GYear,
        XsType.GMonthDay => UType.GMonthDay,
        XsType.GDay => UType.GDay,
        XsType.GMonth => UType.GMonth,
        XsType.HexBinary => UType.HexBinary,
        XsType.Base64Binary => UType.Base64Binary,
        XsType.String or XsType.NormalizedString or XsType.Token or XsType.Language or XsType.NmToken or XsType.Name or XsType.NcName
            or XsType.Id or XsType.IdRef or XsType.Entity => UType.String,
        _ => UType.Decimal, // decimal, integer and every derived integer type
    };

    /// <summary>The primitive U-type of an xs: type name, or null when it is not a known atomic type of the XML Schema namespace.</summary>
    public static UType? OfTypeName(QName n)
    {
        if (n.Namespace != XsNs) return null;
        switch (n.Local)
        {
            case "anyAtomicType": return UType.Atomic;
            case "untypedAtomic": return UType.UntypedAtomic;
            case "string" or "normalizedString" or "token" or "language" or "NMTOKEN" or "Name" or "NCName" or "ID" or "IDREF" or "ENTITY": return UType.String;
            case "boolean": return UType.Boolean;
            case "decimal" or "integer" or "long" or "int" or "short" or "byte" or "nonNegativeInteger" or "positiveInteger" or "nonPositiveInteger"
                or "negativeInteger" or "unsignedLong" or "unsignedInt" or "unsignedShort" or "unsignedByte": return UType.Decimal;
            case "double": return UType.Double;
            case "float": return UType.Float;
            case "dateTime" or "dateTimeStamp": return UType.DateTime;
            case "date": return UType.Date;
            case "time": return UType.Time;
            case "gYear": return UType.GYear;
            case "gYearMonth": return UType.GYearMonth;
            case "gMonth": return UType.GMonth;
            case "gMonthDay": return UType.GMonthDay;
            case "gDay": return UType.GDay;
            case "anyURI": return UType.AnyUri;
            case "QName": return UType.QName;
            case "NOTATION": return UType.Notation;
            case "base64Binary": return UType.Base64Binary;
            case "hexBinary": return UType.HexBinary;
            case "duration" or "yearMonthDuration" or "dayTimeDuration": return UType.Duration;
            default: return null;
        }
    }

    /// <summary>The U-type of the item type of a sequence type (the occurrence indicator is irrelevant; <c>empty-sequence()</c> is U{}).</summary>
    public static UType OfSequenceType(SequenceType t)
    {
        if (t.IsEmptySequence) return UType.None;
        if (t.IsAnyItem) return UType.Any;
        if (t.Function is not null || t.Map is not null || t.Array is not null) return UType.Function;
        if (t.AtomicType is { } a) return OfTypeName(a) ?? UType.Any;
        if (t.KindTest is { } k) return TestKinds(new NodeTest(k), Axis.Child);
        return UType.Any;
    }
}
