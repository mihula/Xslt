using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Xslt.XPath.Evaluation;
using Xslt.XPath.Serialization31;
using Xslt.XPath.Xdm;
using Xslt.XPath.Xdm.Nodes;

namespace Xslt.XPath.Functions.Json;

/// <summary><c>fn:parse-json</c>, <c>fn:json-doc</c>, <c>fn:json-to-xml</c>, <c>fn:xml-to-json</c>.</summary>
internal static partial class JsonFunctions
{
    private static readonly string[] ParseDuplicates = ["reject", "use-first", "use-last"];
    private static readonly string[] XmlDuplicates = ["reject", "use-first", "retain"];
    private static readonly string Fn = FunctionLibrary.FnNamespace;

    // ------------------------------------------------------------------ parse-json, json-doc

    public static ISequence ParseJson(DynamicContext c, ISequence[] a)
    {
        const string fn = "fn:parse-json";
        string? text = Conv.StringOpt(a[0], fn);
        var o = JsonOptions.Read(a.Length > 1 ? a[1] : Seq.Empty, fn, ParseDuplicates);
        if (text == null) return Seq.Empty;
        return ToXdm(JsonParser.Parse(text, o, c), o);
    }

    public static ISequence JsonDoc(DynamicContext c, ISequence[] a)
    {
        const string fn = "fn:json-doc";
        string? href = Conv.StringOpt(a[0], fn);
        var o = JsonOptions.Read(a.Length > 1 ? a[1] : Seq.Empty, fn, ParseDuplicates);
        if (href == null) return Seq.Empty;
        string uri = Absolute(c, href, fn);
        string text;
        try
        {
            if (!ReferenceEquals(c.UnparsedTextResolver, DefaultHooks.UnparsedText)) text = c.UnparsedTextResolver.RetrieveJson(uri, c);   // host resolver (the XSLT run installs the policy-checked one)
            else if (!Xslt.XPath.Security.PolicyAccess.TryReadText(c, uri, null, fn, false, out text)) text = ReadLocal(uri, fn);   // SEC8: policy first; legacy without one
        }
        catch (XPathException e) when (e.ErrorCode == "FOUT1190") { throw new XPathException("FOUT1200", e.Message); }   // the resource cannot be decoded
        return ToXdm(JsonParser.Parse(text, o, c), o);
    }

    private static string Absolute(DynamicContext c, string href, string fn)
    {
        if (href.Contains('#')) throw new XPathException("FOUT1170", $"{fn}: the URI \"{href}\" contains a fragment identifier");
        if (!Uri.TryCreate(href, UriKind.RelativeOrAbsolute, out var u)) throw new XPathException("FOUT1170", $"{fn}: invalid URI \"{href}\"");
        if (u.IsAbsoluteUri) return href;
        if (c.Static.BaseUri is { } b && Uri.TryCreate(b, UriKind.Absolute, out var bu) && Uri.TryCreate(bu, href, out var r)) return r.IsFile ? r.AbsoluteUri : r.ToString();
        throw new XPathException("FOUT1170", $"{fn}: the relative URI \"{href}\" cannot be resolved: there is no base URI");
    }

    private static string ReadLocal(string uri, string fn)
    {
        if (!Uri.TryCreate(uri, UriKind.Absolute, out var u) || !u.IsFile)
            throw new XPathException("FOUT1170", $"{fn}: cannot retrieve '{uri}'");
        try { using var reader = new StreamReader(u.LocalPath, new UTF8Encoding(false, true), true); return reader.ReadToEnd(); }
        catch (DecoderFallbackException e) { throw new XPathException("FOUT1200", $"{fn}: '{uri}' cannot be decoded: {e.Message}"); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            throw new XPathException("FOUT1170", $"{fn}: cannot retrieve '{uri}': {e.Message}");
        }
    }

    private static ISequence ToXdm(JNode n, JsonOptions o)
    {
        StackGuard.Check();
        switch (n.Kind)
        {
            case JKind.Null: return Seq.Empty;
            case JKind.Bool: return XsBoolean.Of(n.BoolValue);
            case JKind.Number: return XsDouble.Of(double.Parse(n.Text, NumberStyles.Float, CultureInfo.InvariantCulture));
            case JKind.String: return XsString.Of(n.Text);
            case JKind.Array: return XdmArray.Of(n.Items!.Select(i => ToXdm(i, o)).ToList());
            default:
                {
                    var b = new XdmMap.Builder();
                    foreach (var m in n.Members!)
                    {
                        var value = ToXdm(m.Value, o);
                        var key = XsString.Of(m.Key);
                        if (b.TryAdd(key, value)) continue;
                        if (o.Duplicates == "reject") throw new XPathException("FOJS0003", $"Duplicate key \"{m.Key}\" in a JSON object");
                        if (o.Duplicates == "use-last") b.Set(key, value);
                    }
                    return b.ToMap();
                }
        }
    }

    // ------------------------------------------------------------------ json-to-xml

    public static ISequence JsonToXml(DynamicContext c, ISequence[] a)
    {
        const string fn = "fn:json-to-xml";
        string? text = Conv.StringOpt(a[0], fn);
        var options = a.Length > 1 ? a[1] : Seq.Empty;
        var o = JsonOptions.Read(options, fn, XmlDuplicates);
        bool validate = options.Count == 1 && options[0] is XdmMap om && om.TryGet(XsString.Of("validate"), out var vv) && ValidateRequested(vv, fn);
        // SC11c: validation needs a schema-aware context that holds the schema for the functions namespace and can validate nodes.
        var validator = validate ? c.Schema as Schema.ISchemaNodeValidator : null;
        if (validate && (validator == null || !c.Schema.TryGetElement(new QName(Fn, "map"), out _)))
            throw new XPathException("FOJS0004", $"{fn}: schema validation is not supported");
        // duplicates: the default retains them, except that validation (unique keys) rejects them; retain is inconsistent with validate.
        bool dupGiven = options.Count == 1 && options[0] is XdmMap dm && dm.TryGet(XsString.Of("duplicates"), out _);
        if (validate && dupGiven && o.Duplicates == "retain") throw new XPathException("FOJS0005", $"{fn}: the option duplicates=retain is inconsistent with validate=true");
        if (!dupGiven) o.Duplicates = validate ? "reject" : "retain";
        if (text == null) return Seq.Empty;
        if (text.Length > 0 && text[0] == '﻿') text = text[1..];   // a leading byte order mark is accepted
        var tree = JsonParser.Parse(text, o, c);
        var b = new XdmTreeBuilder(c.Static.BaseUri);
        WriteXml(b, tree, null, o, root: true);
        var doc = b.Complete().Root;
        if (validator == null) return doc;
        try { return validator.Validate(doc, "strict", null); }
        catch (XPathException e) when (e.ErrorCode is "XQDY0027" or "XQDY0084" or "XQDY0061") { throw new XPathException("FOJS0004", $"{fn}: the result is not valid against the JSON schema: {e.Message}"); }
    }

    /// <summary>The validate option is a single xs:boolean (an untyped value is converted); anything else is a type error.</summary>
    private static bool ValidateRequested(ISequence v, string fn)
    {
        var atoms = Atomics.AtomizeToSequence(v);
        if (atoms.Count == 1 && atoms[0] is XsBoolean b) return b.Value;
        if (atoms.Count == 1 && atoms[0] is XsUntypedAtomic u && u.Value.Trim() is "true" or "1" or "false" or "0") return u.Value.Trim() is "true" or "1";
        throw new XPathException("XPTY0004", $"{fn}: the option 'validate' must be a single xs:boolean");
    }

    private static bool IsTrue(ISequence v)
    {
        var atoms = Atomics.AtomizeToSequence(v);
        return atoms.Count == 1 && (atoms[0] is XsBoolean { Value: true } || atoms[0] is XsUntypedAtomic u && u.Value.Trim() is "true" or "1");
    }

    private static void WriteXml(XdmTreeBuilder b, JNode n, JMember? member, JsonOptions o, bool root = false)
    {
        string local = n.Kind switch
        {
            JKind.Null => "null", JKind.Bool => "boolean", JKind.Number => "number", JKind.String => "string", JKind.Array => "array", _ => "map",
        };
        b.StartElement(new QName(Fn, local));
        if (root) b.Namespace("", Fn);
        if (member is { } m)
        {
            if (m.KeyEscaped && o.Escape) b.Attribute(new QName("", "escaped-key"), "true");
            b.Attribute(new QName("", "key"), m.Key);
        }
        if (n.Kind == JKind.String && n.Escaped && o.Escape) b.Attribute(new QName("", "escaped"), "true");
        switch (n.Kind)
        {
            case JKind.Bool: b.Text(n.BoolValue ? "true" : "false"); break;
            case JKind.Number or JKind.String: b.Text(n.Text); break;
            case JKind.Array: foreach (var i in n.Items!) WriteXml(b, i, null, o); break;
            case JKind.Object:
                {
                    var seen = new HashSet<string>(StringComparer.Ordinal);
                    foreach (var mm in n.Members!)
                    {
                        if (!seen.Add(mm.Key))
                        {
                            if (o.Duplicates == "reject") throw new XPathException("FOJS0003", $"Duplicate key \"{mm.Key}\" in a JSON object");
                            if (o.Duplicates == "use-first") continue;
                        }
                        WriteXml(b, mm.Value, mm, o);
                    }
                    break;
                }
        }
        b.EndElement();
    }

    // ------------------------------------------------------------------ xml-to-json

    [GeneratedRegex(@"^[+-]?(\d+(\.\d*)?|\.\d+)([eE][+-]?\d+)?$", RegexOptions.CultureInvariant)]
    private static partial Regex NumberLexical();

    public static ISequence XmlToJson(DynamicContext c, ISequence[] a)
    {
        const string fn = "fn:xml-to-json";
        bool indent = false;
        if (a.Length > 1 && a[1].Count == 1 && a[1][0] is XdmMap om)
        {
            if (om.TryGet(XsString.Of("indent"), out var iv))
            {
                var atoms = Atomics.AtomizeToSequence(iv);
                if (atoms.Count != 1) throw new XPathException("XPTY0004", $"{fn}: the indent option must be a single xs:boolean");
                indent = atoms[0] switch
                {
                    XsBoolean b => b.Value,
                    XsUntypedAtomic u when u.Value.Trim() is "true" or "1" => true,
                    XsUntypedAtomic u when u.Value.Trim() is "false" or "0" => false,
                    _ => throw new XPathException("XPTY0004", $"{fn}: the indent option must be an xs:boolean"),
                };
            }
        }
        else if (a.Length > 1 && a[1].Count != 1) throw new XPathException("XPTY0004", $"{fn}: the options argument must be a map");
        if (a[0].Count == 0) return Seq.Empty;
        if (a[0].Count > 1 || a[0][0] is not INode node) throw new XPathException("XPTY0004", $"{fn}: the argument must be a single node");

        INode? element = null;
        if (node.Kind == NodeKind.Document)
        {
            foreach (var ch in node.Children)
            {
                if (ch.Kind == NodeKind.Element)
                {
                    if (element != null) throw new XPathException("FOJS0006", $"{fn}: the document has more than one element child");
                    element = ch;
                }
                else if (ch.Kind == NodeKind.Text && !IsBlank(ch.StringValue)) throw new XPathException("FOJS0006", $"{fn}: text at the top level of the document");
            }
            if (element == null) throw new XPathException("FOJS0006", $"{fn}: the document has no element child");
        }
        else if (node.Kind == NodeKind.Element) element = node;
        else throw new XPathException("FOJS0006", $"{fn}: the input must be an element or a document node");

        var w = new JsonTextWriter(indent);
        ConvertElement(element, w);
        return XsString.Of(w.ToString());
    }

    private static bool IsBlank(string s)
    {
        foreach (char ch in s) if (ch is not (' ' or '\t' or '\n' or '\r')) return false;
        return true;
    }

    private static bool? ParseBoolean(string s) => s.Trim(' ', '\t', '\n', '\r') switch
    {
        "true" or "1" => true,
        "false" or "0" => false,
        _ => null,
    };

    private static string TextContent(INode e, string what)
    {
        var sb = new StringBuilder();
        foreach (var ch in e.Children)
        {
            if (ch.Kind == NodeKind.Text) sb.Append(ch.StringValue);
            else if (ch.Kind == NodeKind.Element) throw new XPathException("FOJS0006", $"A {what} element cannot have element children");
        }
        return sb.ToString();
    }

    private static void ConvertElement(INode e, JsonTextWriter w)
    {
        if (e.Name.Namespace != Fn) throw new XPathException("FOJS0006", $"Unexpected element {e.Name} in the input of fn:xml-to-json");
        bool escaped = false;
        foreach (var attr in e.Attributes)
        {
            if (attr.Name.Namespace == Fn) throw new XPathException("FOJS0006", $"Unexpected attribute '{attr.Name}' in the functions namespace on {e.Name}");
            if (attr.Name.Namespace.Length != 0) continue;
            switch (attr.Name.Local)
            {
                case "key": break;
                case "escaped" or "escaped-key":
                    if (ParseBoolean(attr.StringValue) is not { } flag) throw new XPathException("FOJS0006", $"Invalid value for the {attr.Name.Local} attribute");
                    if (attr.Name.Local == "escaped") escaped = flag;
                    break;
                default: throw new XPathException("FOJS0006", $"Unexpected attribute '{attr.Name.Local}' on {e.Name}");
            }
        }
        switch (e.Name.Local)
        {
            case "null":
                foreach (var ch in e.Children)
                    if (ch.Kind == NodeKind.Element || ch.Kind == NodeKind.Text && !IsBlank(ch.StringValue))
                        throw new XPathException("FOJS0006", "A null element must be empty");
                w.Raw("null");
                break;
            case "boolean":
                w.Raw(ParseBoolean(TextContent(e, "boolean")) switch
                {
                    true => "true",
                    false => "false",
                    null => throw new XPathException("FOJS0006", "Invalid content of a boolean element"),
                });
                break;
            case "number":
                {
                    string t = TextContent(e, "number").Trim(' ', '\t', '\n', '\r');
                    if (!NumberLexical().IsMatch(t)) throw new XPathException("FOJS0006", $"Invalid number '{t}'");
                    double d = double.Parse(t, NumberStyles.Float, CultureInfo.InvariantCulture);
                    if (!double.IsFinite(d)) throw new XPathException("FOJS0006", $"Invalid number '{t}'");
                    w.Raw(XsDouble.Of(d).StringValue);
                    break;
                }
            case "string":
                {
                    string t = TextContent(e, "string");
                    w.QuotedString(escaped ? JsonEscape.PartlyEscaped(t) : JsonEscape.String(t));
                    break;
                }
            case "array":
                w.Open('[');
                foreach (var ch in e.Children)
                {
                    if (ch.Kind == NodeKind.Element) ConvertElement(ch, w);
                    else if (ch.Kind == NodeKind.Text && !IsBlank(ch.StringValue)) throw new XPathException("FOJS0006", "Text is not allowed in an array element");
                }
                w.Close(']');
                break;
            case "map":
                {
                    w.Open('{');
                    var keys = new HashSet<string>(StringComparer.Ordinal);
                    foreach (var ch in e.Children)
                    {
                        if (ch.Kind == NodeKind.Text)
                        {
                            if (!IsBlank(ch.StringValue)) throw new XPathException("FOJS0006", "Text is not allowed in a map element");
                            continue;
                        }
                        if (ch.Kind != NodeKind.Element) continue;
                        string? key = null;
                        bool keyEscaped = false;
                        foreach (var attr in ch.Attributes)
                        {
                            if (attr.Name.Namespace.Length != 0) continue;
                            if (attr.Name.Local == "key") key = attr.StringValue;
                            else if (attr.Name.Local == "escaped-key" && ParseBoolean(attr.StringValue) is { } kf) keyEscaped = kf;
                            else if (attr.Name.Local == "escaped-key") throw new XPathException("FOJS0006", "Invalid value for the escaped-key attribute");
                        }
                        if (key == null) throw new XPathException("FOJS0006", "A child of a map element needs a key attribute");
                        if (!keys.Add(keyEscaped ? JsonEscape.Unescape(key) : key)) throw new XPathException("FOJS0006", $"Duplicate key \"{key}\"");
                        w.Key(keyEscaped ? JsonEscape.PartlyEscaped(key) : JsonEscape.String(key));
                        ConvertElement(ch, w);
                    }
                    w.Close('}');
                    break;
                }
            default: throw new XPathException("FOJS0006", $"Unexpected element {e.Name} in the input of fn:xml-to-json");
        }
    }

    // ------------------------------------------------------------------ serialize

    public static ISequence Serialize(DynamicContext c, ISequence[] a)
    {
        IItem? parameters = null;
        if (a.Length > 1 && a[1].Count > 0)
        {
            if (a[1].Count > 1) throw new XPathException("XPTY0004", "fn:serialize: the serialization parameters must be a single map or element");
            parameters = a[1][0];
            if (parameters is not (XdmMap or XdmNode { Kind: NodeKind.Element }))
                throw new XPathException("XPTY0004", "fn:serialize: the serialization parameters must be a map or an output:serialization-parameters element");
        }
        var hook = c.Serializer;
        if (ReferenceEquals(hook, DefaultHooks.Serializer)) hook = StandaloneSerializerHook.Instance;
        return XsString.Of(hook.Serialize(a[0], parameters, c));
    }
}
