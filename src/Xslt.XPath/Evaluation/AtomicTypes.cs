using Xslt.XPath.Ast;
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
            default: return TryResolveExtra(name.Local, out type);
        }
    }

    public static bool IsAnyAtomic(QName name) => name.Namespace == XsNamespace && name.Local == "anyAtomicType";

    /// <summary>Type hierarchy: integer derives from decimal; everything else matches exactly.</summary>
    public static bool IsInstance(IAtomicValue v, XsType t) =>
        v.Type == t || (t == XsType.Decimal && Atomics.IsIntegerFamily(v.Type)) || Atomics.IsDerivedFrom(v.Type, t);

    public static bool IsNumeric(IAtomicValue v) => Atomics.IsIntegerFamily(v.Type) || v.Type is XsType.Decimal or XsType.Float or XsType.Double;

    /// <summary>Node-test matching for axis steps (principal node kind depends on the axis).</summary>
    public static bool Matches(INode n, in NodeTest t, Axis axis)
    {
        NodeKind principal = axis == Axis.Attribute ? NodeKind.Attribute : NodeKind.Element;
        switch (t.Kind)
        {
            case NodeTestKind.Name: return n.Kind == principal && n.Name == t.Name;
            case NodeTestKind.Wildcard: return n.Kind == principal;
            case NodeTestKind.NsWildcard: return n.Kind == principal && n.Name.Local == t.Local;
            case NodeTestKind.PrefixWildcard: return n.Kind == principal && n.Name.Namespace == t.Namespace;
            default: return MatchesKind(n, t);
        }
    }

    public static bool MatchesKind(INode n, in NodeTest t)
    {
        switch (t.Kind)
        {
            case NodeTestKind.AnyNode: return true;
            case NodeTestKind.Text: return n.Kind == NodeKind.Text;
            case NodeTestKind.Comment: return n.Kind == NodeKind.Comment;
            case NodeTestKind.PI: return n.Kind == NodeKind.ProcessingInstruction && (t.Name.Local == null || n.Name.Local == t.Name.Local);
            case NodeTestKind.Document: return n.Kind == NodeKind.Document;
            case NodeTestKind.Element: return n.Kind == NodeKind.Element && (t.Name.Local == null || n.Name == t.Name);
            case NodeTestKind.Attribute: return n.Kind == NodeKind.Attribute && (t.Name.Local == null || n.Name == t.Name);
            case NodeTestKind.Name: return n.Kind == NodeKind.Element && n.Name == t.Name;
            case NodeTestKind.Wildcard: return n.Kind == NodeKind.Element;
            case NodeTestKind.NsWildcard: return n.Kind == NodeKind.Element && n.Name.Local == t.Local;
            case NodeTestKind.PrefixWildcard: return n.Kind == NodeKind.Element && n.Name.Namespace == t.Namespace;
            default: return false;
        }
    }
}
