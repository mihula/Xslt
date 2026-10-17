using System.Globalization;
using System.Text;
using Xslt.XPath.Evaluation;
using Xslt.XPath.Security;
using Xslt.XPath.Xdm;
using Xslt.XPath.Xdm.Nodes;

namespace Xslt.XPath.Serialization31;

/// <summary>
/// A small standalone serializer for <c>fn:serialize</c> (work package X6): methods xml, xhtml, html, text, json and adaptive over XDM sequences,
/// maps and arrays. It does not depend on <c>Xslt.Transform</c>; the XSLT serializer keeps its own code until S7 unifies the two.
/// </summary>
internal static class Serializer31
{
    /// <summary>Serializes <paramref name="items"/> as text.</summary>
    public static string Serialize(ISequence items, SerializationParameters p) => Serialize(items, p, null);

    /// <summary>SECREV2-3: as above; the xml, xhtml, html and text methods stop at <paramref name="maxLength"/> characters (XSEC0002), counting indentation, and every result is checked against it.</summary>
    internal static string Serialize(ISequence items, SerializationParameters p, long? maxLength)
    {
        string r;
        switch (p.Method)
        {
            case "json": r = Json(items, p); break;
            case "adaptive": r = NormalizeText(Adaptive(items, p), p); break;
            default:
                r = new MarkupWriter(p, maxLength).Write(Normalize(items, p));
                break;
        }
        if (maxLength is { } max) Security.LimitChecks.String(r.Length, max);
        return r;
    }

    private static string NormalizeText(string s, SerializationParameters p) => p.NormalizationForm switch
    {
        "NFC" => s.Normalize(NormalizationForm.FormC),
        "NFD" => s.Normalize(NormalizationForm.FormD),
        "NFKC" => s.Normalize(NormalizationForm.FormKC),
        "NFKD" => s.Normalize(NormalizationForm.FormKD),
        _ => s,
    };

    /// <summary>Resolves the <c>$params</c> argument of <c>fn:serialize</c> (a map or an <c>output:serialization-parameters</c> element) and serializes.</summary>
    public static string Serialize(ISequence items, IItem? parameters) => Serialize(items, parameters, null);

    internal static string Serialize(ISequence items, IItem? parameters, long? maxLength)
    {
        var p = parameters switch
        {
            null => new SerializationParameters(),
            XdmMap m => SerializationParameters.FromMap(m),
            XdmNode { Kind: NodeKind.Element } e => SerializationParameters.FromElement(e),
            _ => throw new XPathDynamicException("XPTY0004", "The serialization parameters must be a map or an output:serialization-parameters element"),
        };
        return Serialize(items, p, maxLength);
    }

    // ------------------------------------------------------------------ sequence normalization (xml, xhtml, html, text)

    private static void Flatten(ISequence items, List<IItem> into)
    {
        StackGuard.Check();
        foreach (var item in items)
        {
            if (item is XdmArray a) { foreach (var m in a.Members) Flatten(m, into); }
            else into.Add(item);
        }
    }

    private static List<Piece> Normalize(ISequence items, SerializationParameters p)
    {
        var flat = new List<IItem>();
        Flatten(items, flat);
        var pieces = new List<Piece>();
        bool previousAtomic = false;
        for (int i = 0; i < flat.Count; i++)
        {
            var item = flat[i];
            bool atomic = item is IAtomicValue;
            if (i > 0)
            {
                if (p.ItemSeparator != null) pieces.Add(Piece.OfText(p.ItemSeparator));
                else if (atomic && previousAtomic) pieces.Add(Piece.OfText(" "));
            }
            previousAtomic = atomic;
            switch (item)
            {
                case IAtomicValue a: pieces.Add(Piece.OfText(a.StringValue)); break;
                case INode { Kind: NodeKind.Document } d:
                    foreach (var c in d.Children) pieces.Add(c.Kind == NodeKind.Text ? Piece.OfText(c.StringValue) : Piece.OfNode(c));
                    break;
                case INode { Kind: NodeKind.Text } t: pieces.Add(Piece.OfText(t.StringValue)); break;
                case INode { Kind: NodeKind.Attribute or NodeKind.Namespace } bad:
                    throw new XPathDynamicException("SENR0001", $"A top-level {bad.Kind} node cannot be serialized");
                case INode n: pieces.Add(Piece.OfNode(n)); break;
                default: throw new XPathDynamicException("SENR0001", "A function item cannot be serialized with the " + p.Method + " method");
            }
        }
        return pieces;
    }

    // ------------------------------------------------------------------ json

    private static string Json(ISequence items, SerializationParameters p)
    {
        var w = new JsonTextWriter(p.Indent);
        var canEncode = EncodingSupport.CanEncode(p.Encoding);
        var flat = new List<IItem>();
        foreach (var i in items) flat.Add(i);
        if (flat.Count > 1) throw new XPathDynamicException("SERE0023", "The JSON output method serializes a single item; the sequence has " + flat.Count);
        if (flat.Count == 0) w.Raw("null");
        else JsonItem(flat[0], w, p, canEncode);
        return w.ToString();
    }

    private static void JsonSequence(ISequence value, JsonTextWriter w, SerializationParameters p, Func<int, bool>? canEncode)
    {
        if (value.Count == 0) { w.Raw("null"); return; }
        if (value.Count > 1) throw new XPathDynamicException("SERE0023", "A JSON array member or object value must be a single item");
        JsonItem(value[0], w, p, canEncode);
    }

    private static void JsonItem(IItem item, JsonTextWriter w, SerializationParameters p, Func<int, bool>? canEncode)
    {
        StackGuard.Check();
        switch (item)
        {
            case XdmMap m:
                {
                    w.Open('{');
                    var seen = new HashSet<string>(StringComparer.Ordinal);
                    foreach (var e in m.Entries)
                    {
                        string key = e.Key.StringValue;
                        if (!seen.Add(key) && !p.AllowDuplicateNames) throw new XPathDynamicException("SERE0022", $"Duplicate key \"{key}\" in a JSON object");
                        w.Key(JsonEscape.String(NormalizeText(key, p), canEncode, Maps(p)));
                        JsonSequence(e.Value, w, p, canEncode);
                    }
                    w.Close('}');
                    break;
                }
            case XdmArray a:
                w.Open('[');
                foreach (var member in a.Members) JsonSequence(member, w, p, canEncode);
                w.Close(']');
                break;
            case XdmFunctionItem: throw new XPathDynamicException("SERE0021", "A function item cannot be serialized as JSON");
            case XsBoolean b: w.Raw(b.Value ? "true" : "false"); break;
            case XsDouble or XsFloat or XsDecimal or XsInteger or XsBigInteger:
                {
                    var atom = (IAtomicValue)item;
                    if (atom is XsDouble { Value: var dv } && !double.IsFinite(dv) || atom is XsFloat { Value: var fv } && !float.IsFinite(fv))
                        throw new XPathDynamicException("SERE0020", "NaN and infinity cannot be serialized as JSON numbers");
                    w.Raw(atom.StringValue);
                    break;
                }
            case IAtomicValue atomic: w.QuotedString(JsonEscape.String(NormalizeText(atomic.StringValue, p), canEncode, Maps(p))); break;
            case INode { Kind: NodeKind.Attribute or NodeKind.Namespace } bad:
                throw new XPathDynamicException("SENR0001", $"A {bad.Kind} node cannot be serialized");
            case INode node:
                w.QuotedString(JsonEscape.String(NormalizeText(SerializeNode(node, p, p.JsonNodeOutputMethod), p), canEncode, Maps(p)));
                break;
            default: throw new XPathDynamicException("SERE0021", "Unsupported item in JSON output");
        }
    }

    private static IReadOnlyDictionary<int, string>? Maps(SerializationParameters p) => p.CharacterMaps.Count > 0 ? p.CharacterMaps : null;

    private static string SerializeNode(INode node, SerializationParameters p, string method)
    {
        if (p.NodeSerializer != null) return p.NodeSerializer(node, method, true);
        var inner = p.With(method, indent: false, omitDeclaration: true);
        return Serialize(node, inner);
    }

    // ------------------------------------------------------------------ adaptive

    private static string Adaptive(ISequence items, SerializationParameters p)
    {
        var sb = new StringBuilder();
        string separator = p.ItemSeparator ?? "\n";
        bool first = true;
        foreach (var item in items)
        {
            if (!first) sb.Append(separator);
            first = false;
            AdaptiveItem(item, sb, p);
        }
        return sb.ToString();
    }

    private static void AdaptiveItem(IItem item, StringBuilder sb, SerializationParameters p)
    {
        StackGuard.Check();
        switch (item)
        {
            case XdmMap m:
                sb.Append("map{");
                bool first = true;
                foreach (var e in m.Entries)
                {
                    if (!first) sb.Append(',');
                    first = false;
                    AdaptiveItem(e.Key, sb, p);
                    sb.Append(':');
                    AdaptiveSequence(e.Value, sb, p);
                }
                sb.Append('}');
                break;
            case XdmArray a:
                sb.Append('[');
                for (int i = 0; i < a.Size; i++)
                {
                    if (i > 0) sb.Append(',');
                    AdaptiveSequence(a.Members[i], sb, p);
                }
                sb.Append(']');
                break;
            case XdmFunctionItem f:
                sb.Append(f.Name is { } n ? (n.Namespace == "http://www.w3.org/2005/xpath-functions" ? "fn:" : "") + n.Local + "#" + f.Arity : "(anonymous-function)#" + f.Arity);
                break;
            case XsString or XsUntypedAtomic or XsAnyUri: sb.Append('"').Append(Mapped(item.StringValue.Replace("\"", "\"\""), p)).Append('"'); break;
            case XsQName q: sb.Append("Q{").Append(q.Value.Namespace).Append('}').Append(q.Value.Local); break;
            case XsBoolean b: sb.Append(b.Value ? "true()" : "false()"); break;
            case XsInteger or XsBigInteger or XsDecimal: sb.Append(item.StringValue); break;
            case XsDouble { Value: var dv }:
                if (double.IsNaN(dv)) sb.Append("NaN");
                else if (double.IsInfinity(dv)) sb.Append(dv > 0 ? "INF" : "-INF");
                else
                {
                    // Serialization 3.1 section 8: a double always shows an exponent, so that it cannot be mistaken for a decimal ("1.0e0").
                    string s = item.StringValue;
                    int e = s.IndexOfAny(['E', 'e']);
                    if (e >= 0) sb.Append(s[..e]).Append(s[..e].Contains('.') ? "" : ".0").Append('e').Append(s[(e + 1)..]);
                    else sb.Append(s).Append(s.IndexOf('.') >= 0 ? "" : ".0").Append("e0");
                }
                break;
            case IAtomicValue atomic: sb.Append(AtomicConstructor(atomic)); break;
            case INode { Kind: NodeKind.Attribute } attr:
                sb.Append(attr.Name.ToString()).Append("=\"").Append(attr.StringValue.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;").Replace("\"", "&quot;")).Append('"');
                break;
            case INode { Kind: NodeKind.Namespace } ns:
                sb.Append(ns.Name.Local.Length == 0 ? "xmlns" : "xmlns:" + ns.Name.Local).Append("=\"").Append(ns.StringValue).Append('"');
                break;
            case INode node:
                sb.Append(p.NodeSerializer != null ? p.NodeSerializer(node, "xml", false) : Serialize(node, p.With("xml", omitDeclaration: true)));
                break;
        }
    }

    private static void AdaptiveSequence(ISequence s, StringBuilder sb, SerializationParameters p)
    {
        if (s.Count == 1) { AdaptiveItem(s[0], sb, p); return; }
        sb.Append('(');
        for (int i = 0; i < s.Count; i++)
        {
            if (i > 0) sb.Append(',');
            AdaptiveItem(s[i], sb, p);
        }
        sb.Append(')');
    }

    /// <summary>Applies the character maps (use-character-maps) to the text of an adaptive string.</summary>
    private static string Mapped(string s, SerializationParameters p)
    {
        if (p.CharacterMaps.Count == 0) return s;
        var sb = new StringBuilder(s.Length);
        for (int i = 0; i < s.Length; i++)
        {
            bool pair = char.IsHighSurrogate(s[i]) && i + 1 < s.Length && char.IsLowSurrogate(s[i + 1]);
            int cp = pair ? char.ConvertToUtf32(s[i], s[i + 1]) : s[i];
            if (p.CharacterMaps.TryGetValue(cp, out var mapped)) sb.Append(mapped); else sb.Append(s, i, pair ? 2 : 1);
            if (pair) i++;
        }
        return sb.ToString();
    }

    private static string AtomicConstructor(IAtomicValue a)
    {
        string type = a.Type switch
        {
            XsType.UntypedAtomic => "untypedAtomic",
            XsType.AnyUri => "anyURI",
            XsType.QName => "QName",
            XsType.Float => "float",
            XsType.Date => "date",
            XsType.DateTime => "dateTime",
            XsType.Time => "time",
            XsType.Duration => "duration",
            XsType.YearMonthDuration or XsType.DayTimeDuration => "duration",   // Serialization 3.1 section 8: the subtypes are written as xs:duration
            XsType.GYearMonth => "gYearMonth",
            XsType.GYear => "gYear",
            XsType.GMonthDay => "gMonthDay",
            XsType.GDay => "gDay",
            XsType.GMonth => "gMonth",
            XsType.HexBinary => "hexBinary",
            XsType.Base64Binary => "base64Binary",
            var t => char.ToLowerInvariant(t.ToString()[0]) + t.ToString()[1..],
        };
        return "xs:" + type + "(\"" + a.StringValue.Replace("\"", "\"\"") + "\")";
    }
}

/// <summary>
/// An <see cref="ISerializerHook"/> backed by <see cref="Serializer31"/>; <c>fn:serialize</c> uses it when the host installs no serializer.
/// </summary>
internal sealed class StandaloneSerializerHook : ISerializerHook
{
    public static readonly StandaloneSerializerHook Instance = new();

    public string Serialize(ISequence items, IItem? parameters, DynamicContext context) => Serializer31.Serialize(items, parameters, LimitChecks.MaxString(context));
}
