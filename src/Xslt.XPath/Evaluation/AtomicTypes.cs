using Xslt.XPath.Ast;
using Xslt.XPath.Schema;
using Xslt.XPath.Xdm;

namespace Xslt.XPath.Evaluation;

/// <summary>Maps schema type names to the supported atomic types and hosts node-test matching.</summary>
internal static partial class AtomicTypes
{
    public const string XsNamespace = "http://www.w3.org/2001/XMLSchema";

    /// <summary>Resolves a supported atomic type. Returns false for xs:anyAtomicType (see <see cref="IsAnyAtomic"/>) and unknown names.</summary>
    public static bool TryResolve(QName name, out XsType type)
    {
        type = default;
        if (name.Namespace != XsNamespace) return false;
        switch (name.Local)
        {
            case "string": type = XsType.String; return true;
            case "boolean": type = XsType.Boolean; return true;
            case "integer": type = XsType.Integer; return true;
            case "decimal": type = XsType.Decimal; return true;
            case "float": type = XsType.Float; return true;
            case "double": type = XsType.Double; return true;
            case "untypedAtomic": type = XsType.UntypedAtomic; return true;
            case "anyURI": type = XsType.AnyUri; return true;
            case "QName": type = XsType.QName; return true;
            case "date": type = XsType.Date; return true;
            case "dateTime": type = XsType.DateTime; return true;
            case "time": type = XsType.Time; return true;
            case "duration": type = XsType.Duration; return true;
            case "yearMonthDuration": type = XsType.YearMonthDuration; return true;
            case "dayTimeDuration": type = XsType.DayTimeDuration; return true;
            case "gYearMonth": type = XsType.GYearMonth; return true;
            case "gYear": type = XsType.GYear; return true;
            case "gMonthDay": type = XsType.GMonthDay; return true;
            case "gDay": type = XsType.GDay; return true;
            case "gMonth": type = XsType.GMonth; return true;
            default: return TryResolveExtra(name.Local, out type);
        }
    }

    public static bool IsAnyAtomic(QName name) => name.Namespace == XsNamespace && name.Local == "anyAtomicType";

    public static bool IsNotation(QName name) => name.Namespace == XsNamespace && name.Local == "NOTATION";

    /// <summary>The union type <c>xs:numeric</c> (XPath 3.1): an item type only, never a cast target.</summary>
    public static bool IsNumericUnion(QName name) => name.Namespace == XsNamespace && name.Local == "numeric";

    /// <summary>True when <paramref name="name"/> is usable as an atomic type in <c>instance of</c> / <c>treat as</c> (XPST0051 otherwise); <c>xs:numeric</c> only when <paramref name="allowNumeric"/> (XPath 3.1).</summary>
    public static bool IsKnownItemType(QName name, bool allowNumeric = false) =>
        IsAnyAtomic(name) || IsNotation(name) || TryResolve(name, out _) || (allowNumeric && (IsNumericUnion(name) || IsErrorType(name) || IsStampType(name)));

    /// <summary>Null when <paramref name="name"/> is a valid <c>cast</c>/<c>castable</c> target; otherwise the static error (XPST0080 for abstract types, XPST0051 for unknown ones).</summary>
    public static (string Code, string Message)? CastTargetError(QName name)
    {
        if (TryResolve(name, out _)) return null;
        if (IsNumericUnion(name) || IsErrorType(name) || IsStampType(name)) return null;   // XPath 3.1 only; the static checker rejects them at lower levels
        if (IsAnyAtomic(name) || IsNotation(name)) return ("XPST0080", $"Cannot cast to {name}");
        return ("XPST0051", $"Unknown or unsupported atomic type {name}");
    }

    /// <summary>Type hierarchy: integer derives from decimal; everything else matches exactly.</summary>
    public static bool IsInstance(IAtomicValue v, XsType t) =>
        v.Type == t || (t == XsType.Decimal && Atomics.IsIntegerFamily(v.Type)) || Atomics.IsDerivedFrom(v.Type, t)
        || (t == XsType.Duration && v.Type is XsType.YearMonthDuration or XsType.DayTimeDuration);

    public static bool IsNumeric(IAtomicValue v) => Atomics.IsIntegerFamily(v.Type) || v.Type is XsType.Decimal or XsType.Float or XsType.Double;

    /// <summary>Node-test matching for axis steps (principal node kind depends on the axis).</summary>
    public static bool Matches(INode n, in NodeTest t, Axis axis, ISchemaContext? schema = null)
    {
        NodeKind principal = axis switch { Axis.Attribute => NodeKind.Attribute, Axis.Namespace => NodeKind.Namespace, _ => NodeKind.Element };
        switch (t.Kind)
        {
            case NodeTestKind.Name: return n.Kind == principal && n.Name == t.Name;
            case NodeTestKind.Wildcard: return n.Kind == principal;
            case NodeTestKind.NsWildcard: return n.Kind == principal && n.Name.Local == t.Local;
            case NodeTestKind.PrefixWildcard: return n.Kind == principal && n.Name.Namespace == t.Namespace;
            default: return MatchesKind(n, t, schema);
        }
    }

    private const string XsNs = "http://www.w3.org/2001/XMLSchema";

    /// <summary>
    /// The type annotation of <c>element(N, T)</c> / <c>attribute(N, T)</c>. Without schema support every element is xs:untyped and
    /// every attribute xs:untypedAtomic, so only those types (and their supertypes) can match.
    /// </summary>
    private static bool TypeAllows(in NodeTest t, bool attribute)
    {
        if (t.TypeName is not { } tn) return true;
        if (tn.Namespace != XsNs) return false;
        return attribute ? tn.Local is "untypedAtomic" or "anyAtomicType" or "anySimpleType" or "anyType" : tn.Local is "untyped" or "anyType";
    }

    /// <summary><c>document-node(element(...))</c>: exactly one element child, no text children, and that element matches the inner test.</summary>
    private static bool DocumentContentMatches(INode doc, in NodeTest inner, ISchemaContext? schema)
    {
        INode? element = null;
        foreach (var c in doc.Children)
        {
            if (c.Kind == NodeKind.Text) return false;
            if (c.Kind != NodeKind.Element) continue;
            if (element != null) return false;
            element = c;
        }
        return element != null && MatchesKind(element, inner, schema);
    }

    public static bool MatchesKind(INode n, in NodeTest t) => MatchesKind(n, t, null);

    /// <summary>Kind-test matching; <paramref name="schema"/> (null = built-in types only) decides <c>element(N, T)</c> on annotated nodes and the schema kind tests.</summary>
    public static bool MatchesKind(INode n, in NodeTest t, ISchemaContext? schema)
    {
        switch (t.Kind)
        {
            case NodeTestKind.AnyNode: return true;
            case NodeTestKind.Text: return n.Kind == NodeKind.Text;
            case NodeTestKind.Comment: return n.Kind == NodeKind.Comment;
            case NodeTestKind.NamespaceNode: return n.Kind == NodeKind.Namespace;
            case NodeTestKind.PI: return n.Kind == NodeKind.ProcessingInstruction && (t.Name.Local == null || n.Name.Local == t.Name.Local);
            case NodeTestKind.Document: return n.Kind == NodeKind.Document && (t.ContentTest is not { } inner || DocumentContentMatches(n, inner, schema));
            case NodeTestKind.Element: return n.Kind == NodeKind.Element && (t.Name.Local == null || n.Name == t.Name) && (t.TypeName is null || NodeTypeAllows(n, t, false, schema));
            case NodeTestKind.Attribute: return n.Kind == NodeKind.Attribute && (t.Name.Local == null || n.Name == t.Name) && (t.TypeName is null || NodeTypeAllows(n, t, true, schema));
            case NodeTestKind.SchemaElement or NodeTestKind.SchemaAttribute: return SchemaDeclarationMatches(n, t, schema);
            case NodeTestKind.Name: return n.Kind == NodeKind.Element && n.Name == t.Name;
            case NodeTestKind.Wildcard: return n.Kind == NodeKind.Element;
            case NodeTestKind.NsWildcard: return n.Kind == NodeKind.Element && n.Name.Local == t.Local;
            case NodeTestKind.PrefixWildcard: return n.Kind == NodeKind.Element && n.Name.Namespace == t.Namespace;
            default: return false;
        }
    }
}
