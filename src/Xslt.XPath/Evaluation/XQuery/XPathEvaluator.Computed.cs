using System.Xml;
using Xslt.XPath.Ast;
using Xslt.XPath.Parsing;
using Xslt.XPath.Xdm;
using Xslt.XPath.Xdm.Nodes;

namespace Xslt.XPath.Evaluation;

// Computed constructors (package XQ3): XQuery 3.1 section 3.9.3. The content rules live in ContentBuilder.
internal static partial class XPathEvaluator
{
    private const string XmlNamespace = "http://www.w3.org/XML/1998/namespace";
    private const string XmlnsNamespace = "http://www.w3.org/2000/xmlns/";

    private static ISequence EvalComputed(ComputedConstructor cc, DynamicContext c)
    {
        var sc = c.Static;
        switch (cc.Kind)
        {
            case ComputedKind.Element:
            {
                var name = cc.Name ?? ComputedQName(Eval(cc.NameExpr!, c), cc, c, element: true);
                ContentBuilder.CheckElementName(name);
                var content = ConstructorContent(cc, c);
                var b = ContentBuilder.ForElement(sc.Construction, sc.BaseUri);
                b.StartElement(name, cc.EnclosingScope == null ? null : EnclosingNamespaces(cc.EnclosingScope));
                b.AddContent(content);
                b.EndElement();
                return CountConstructed(b.Complete(), c);
            }
            case ComputedKind.Attribute:
            {
                var name = cc.Name ?? ComputedQName(Eval(cc.NameExpr!, c), cc, c, element: false);
                ContentBuilder.CheckAttributeName(name);
                return ContentBuilder.NewAttribute(name, ContentBuilder.JoinAtomized(ConstructorContent(cc, c)));
            }
            case ComputedKind.Document:
            {
                var b = ContentBuilder.ForDocument(sc.Construction, sc.BaseUri);
                b.AddContent(ConstructorContent(cc, c));
                var doc = b.Complete();
                if (c.Limits?.Budget is { } docBudget && doc.Count == 1 && doc[0] is XdmNode counted) docBudget.CountNodes(counted.Document.NodeCount);
                // the static base URI is the base URI of the new document node, not its document URI
                if (sc.BaseUri != null && doc.Count == 1 && doc[0] is XdmNode { Kind: NodeKind.Document } dn) dn.Document.NoDocumentUri = true;
                return doc;
            }
            case ComputedKind.Text:
            {
                var content = ConstructorContent(cc, c);
                if (content.Count > 0 && Atomics.ContainsArray(content)) content = Atomics.AtomizeToSequence(content);
                return content.Count == 0 ? Seq.Empty : ContentBuilder.NewText(ContentBuilder.JoinAtomized(content));
            }
            case ComputedKind.Comment:
            {
                string text = ContentBuilder.JoinAtomized(ConstructorContent(cc, c));
                if (text.Contains("--", StringComparison.Ordinal) || text.EndsWith('-'))
                    throw new XPathDynamicException("XQDY0072", "The content of a computed comment constructor contains '--' or ends with '-'");
                return ContentBuilder.NewComment(text);
            }
            case ComputedKind.ProcessingInstruction:
            {
                string target = cc.Name?.Local ?? ComputedNcName(Eval(cc.NameExpr!, c), "processing-instruction target", "XQDY0041");
                if (!IsCtorNcName(target)) throw new XPathDynamicException("XQDY0041", $"'{target}' is not a valid processing instruction target");
                if (target.Equals("xml", StringComparison.OrdinalIgnoreCase))
                    throw new XPathDynamicException("XQDY0064", "A processing instruction target cannot be 'xml' in any case");
                string data = ContentBuilder.JoinAtomized(ConstructorContent(cc, c)).TrimStart(' ', '\t', '\r', '\n');
                if (data.Contains("?>", StringComparison.Ordinal))
                    throw new XPathDynamicException("XQDY0026", "The content of a computed processing instruction constructor contains '?>'");
                return ContentBuilder.NewProcessingInstruction(target, data);
            }
            case ComputedKind.Namespace:
            {
                string prefix = cc.Name?.Local ?? ComputedNcName(Eval(cc.NameExpr!, c), "namespace prefix", "XQDY0074", allowEmpty: true);
                if (prefix.Length > 0 && !IsCtorNcName(prefix)) throw new XPathDynamicException("XQDY0074", $"'{prefix}' is not a valid namespace prefix");
                var vals = Atomics.Atomize(ConstructorContent(cc, c));
                if (vals.Length > 1) throw new XPathDynamicException("XPTY0004", "The URI of a computed namespace constructor must be a single value");
                string uri = "";
                if (vals.Length == 1)
                {
                    if (vals[0] is not (XsString or XsUntypedAtomic or XsAnyUri))
                        throw new XPathDynamicException("XPTY0004", "The URI of a computed namespace constructor must be a string");
                    uri = vals[0].StringValue;
                }
                if (prefix == "xmlns" || uri == XmlnsNamespace || uri.Length == 0 || (prefix == "xml") != (uri == XmlNamespace))
                    throw new XPathDynamicException("XQDY0101", $"The namespace node '{prefix}' = '{uri}' cannot be constructed");
                return ContentBuilder.NewNamespace(prefix, uri);
            }
            default: throw NotImplementedXQuery(cc);
        }
    }

    private static ISequence ConstructorContent(ComputedConstructor cc, DynamicContext c) =>
        cc.Content == null ? Seq.Empty : Eval(cc.Content, c);

    private static bool IsCtorNcName(string s)
    {
        if (s.Length == 0) return false;
        try { XmlConvert.VerifyNCName(s); return true; }
        catch (XmlException) { return false; }
    }

    private static IAtomicValue ComputedNameValue(ISequence v, string what)
    {
        IAtomicValue[] a;
        try { a = Atomics.Atomize(v); }
        catch (XPathDynamicException) { throw new XPathDynamicException("XPTY0004", $"The {what} must be a single atomic value"); }
        if (a.Length != 1) throw new XPathDynamicException("XPTY0004", $"The {what} must be exactly one atomic value, not {a.Length}");
        return a[0];
    }

    private static string ComputedNcName(ISequence v, string what, string errorCode, bool allowEmpty = false)
    {
        if (allowEmpty && v.Count == 0) return "";   // an empty namespace prefix expression declares the default namespace
        var a = ComputedNameValue(v, what);
        if (a is not (XsString or XsUntypedAtomic)) throw new XPathDynamicException("XPTY0004", $"The {what} must be a string, not {a.Type}");
        string s = a.StringValue.Trim(' ', '\t', '\r', '\n');
        if (s.Length == 0 && allowEmpty) return s;
        if (!IsCtorNcName(s)) throw new XPathDynamicException(errorCode, $"'{s}' is not a valid NCName");
        return s;
    }

    /// <summary>The name of a computed element or attribute from the value of its name expression (xs:QName, or a string / untyped value resolved with the in-scope namespaces of the constructor).</summary>
    private static QName ComputedQName(ISequence v, ComputedConstructor cc, DynamicContext c, bool element)
    {
        var a = ComputedNameValue(v, "name of a computed constructor");
        if (a is XsQName q) return q.Value;
        if (a is not (XsString or XsUntypedAtomic)) throw new XPathDynamicException("XPTY0004", $"The name of a computed constructor must be xs:QName, xs:string or xs:untypedAtomic, not {a.Type}");
        string s = a.StringValue.Trim(' ', '\t', '\r', '\n');
        if (s.StartsWith("Q{", StringComparison.Ordinal))
        {
            int close = s.IndexOf('}');
            string braced = close < 0 ? "" : string.Join(' ', s[2..close].Split([' ', '\t', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries));
            string loc = close < 0 ? s : s[(close + 1)..];
            if (close < 0 || !IsCtorNcName(loc) || braced.Contains('{') || braced.Contains('}'))
                throw new XPathDynamicException("XQDY0074", $"'{s}' is not a valid QName");
            return new QName(braced, loc);
        }
        var ns = cc.InScope ?? c.Namespaces ?? c.Static.Namespaces;
        int colon = s.IndexOf(':');
        string prefix = colon < 0 ? "" : s[..colon], local = colon < 0 ? s : s[(colon + 1)..];
        if ((colon >= 0 && !IsCtorNcName(prefix)) || !IsCtorNcName(local))
            throw new XPathDynamicException("XQDY0074", $"'{s}' is not a valid QName");
        if (colon < 0) return new QName(element ? ns.DefaultElementNamespace : "", local);
        string? uri = null;
        if (!ns.TryResolve(prefix, out var u))
        {
            u = prefix switch
            {
                "math" => "http://www.w3.org/2005/xpath-functions/math",
                "map" => "http://www.w3.org/2005/xpath-functions/map",
                "array" => "http://www.w3.org/2005/xpath-functions/array",
                _ => null,
            };
            if (u == null) throw new XPathDynamicException("XQDY0074", $"The namespace prefix '{prefix}' of '{s}' is not bound");
        }
        uri = u;
        return new QName(uri, local, prefix);
    }
}
