using System.Text;
using Xslt.XPath.Security;
using Xslt.XPath.Evaluation;
using Xslt.XPath.Xdm;
using Xslt.XPath.Xdm.Nodes;

namespace Xslt.XPath.Functions.Misc31;

/// <summary>The 3.0/3.1 string functions: contains-token, collation-key, tokenize#1, string-join (3.1 argument type), default-language, generate-id.</summary>
internal static class StringFunctions31
{
    /// <summary>The collation of an optional collation argument (FOCH0002 when unknown), else the static default.</summary>
    private static XPathCollation CollationOf(DynamicContext c, ISequence[] a, int index, string fn)
    {
        if (a.Length <= index) return c.Static.NonCodepointDefaultCollation ?? CodepointCollation.Instance;
        string uri = Conv.StringReq(a[index], fn);
        return c.Static.Collations.TryResolve(uri, c.Static.BaseUri)
            ?? throw new XPathDynamicException("FOCH0002", $"{fn}: unsupported collation \"{uri}\"");
    }

    private static bool IsXmlSpace(char ch) => ch is ' ' or '\t' or '\n' or '\r';

    public static ISequence ContainsToken(DynamicContext c, ISequence[] a)
    {
        const string fn = "fn:contains-token";
        var inputs = Conv.Strings(a[0], fn);
        string token = Conv.StringReq(a[1], fn);
        var k = CollationOf(c, a, 2, fn);
        token = token.Trim(' ', '\t', '\n', '\r');
        if (token.Length == 0) return XsBoolean.False;
        foreach (var s in inputs)
            foreach (var t in s.Split([' ', '\t', '\n', '\r'], StringSplitOptions.RemoveEmptyEntries))
                if (k.Equal(t, token)) return XsBoolean.True;
        return XsBoolean.False;
    }

    public static ISequence CollationKey(DynamicContext c, ISequence[] a)
    {
        const string fn = "fn:collation-key";
        string key = Conv.StringReq(a[0], fn);
        var k = CollationOf(c, a, 1, fn);
        return new XsBinary(Encoding.UTF8.GetBytes(k.Key(key)), XsType.Base64Binary);
    }

    /// <summary>tokenize($input): normalize-space, then split on single spaces.</summary>
    public static ISequence Tokenize1(ISequence[] a)
    {
        var s = Conv.StringOrEmpty(a[0], "fn:tokenize");
        var b = new Seq.Builder();
        foreach (var t in s.Split([' ', '\t', '\n', '\r'], StringSplitOptions.RemoveEmptyEntries)) b.Add(XsString.Of(t));
        return b.ToSequence();
    }

    /// <summary>string-join: 3.1 accepts xs:anyAtomicType* (every item is converted to its string value); a one-argument form joins without separator.</summary>
    public static ISequence StringJoin(DynamicContext c, ISequence[] a)
    {
        const string fn = "fn:string-join";
        if (c.Static.LanguageVersion < XPathLanguageVersion.XPath31) Conv.Strings(a[0], fn);   // 3.0: xs:string* only
        string sep = a.Length > 1 ? Conv.StringReq(a[1], fn) : "";
        var items = a[0];
        var sb = new StringBuilder();
        long max = LimitChecks.MaxString(c) ?? long.MaxValue;   // one null test, hoisted out of the loop
        bool first = true;
        for (int i = 0; i < items.Count; i++)
        {
            var item = items[i];
            if (Atomics.IsTyped(item))
            {
                // a typed node can atomize to several values (list types) or none
                var atoms = new Seq.Builder();
                Atomics.AtomizeInto((INode)item, ref atoms);
                var seq = atoms.ToSequence();
                for (int k = 0; k < seq.Count; k++)
                {
                    if (!first) sb.Append(sep);
                    first = false;
                    sb.Append(((IAtomicValue)seq[k]).StringValue);
                }
            }
            else
            {
                if (!first) sb.Append(sep);
                first = false;
                sb.Append(Atomics.AtomizeItem(item).StringValue);
            }
            if (sb.Length > max) LimitChecks.String(sb.Length, max);
        }
        return XsString.Of(sb.ToString());
    }

    public static ISequence DefaultLanguage() => Atomics.Cast(XsString.Of("en"), XsType.Language);

    public static ISequence GenerateId(DynamicContext c, ISequence[] a)
    {
        INode node;
        if (a.Length == 1)
        {
            if (a[0].Count == 0) return XsString.Empty;
            node = a[0].Count == 1 && a[0][0] is INode n ? n : throw Conv.TypeError("fn:generate-id", "the argument must be a single node");
        }
        else node = Conv.ContextItem(c) as INode ?? throw Conv.TypeError("fn:generate-id", "the context item is not a node");
        return XsString.Of(NodeId(node));
    }

    private static string NodeId(INode node) => node switch
    {
        XdmNode x => $"d{x.Document.Id}n{x.Index}",
        Xdm.Nodes.NamespaceNode ns => NodeId(ns.Element) + "ns" + (ns.Prefix.Length == 0 ? "_default" : ns.Prefix.Replace('.', '_').Replace('-', '_')),
        _ => throw new InvalidOperationException("Unknown node implementation"),
    };
}
