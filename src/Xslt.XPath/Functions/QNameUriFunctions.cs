using System.Text;
using System.Text.RegularExpressions;
using Xslt.XPath.Evaluation;
using Xslt.XPath.Xdm;
using Xslt.XPath.Xdm.Nodes;

namespace Xslt.XPath.Functions;

/// <summary>fn:QName family, namespace-introspection, URI, codepoint-equal and normalize-unicode functions.</summary>
internal static class QNameUriFunctions
{
    private const string XmlNs = "http://www.w3.org/XML/1998/namespace";

    public static void Register(FunctionLibrary l)
    {
        l.RegisterFn("QName", 2, 2, static (_, a) =>
        {
            const string fn = "fn:QName";
            string uri = Conv.StringOpt(a[0], fn) ?? "";
            string lex = Conv.StringReq(a[1], fn).Trim(' ', '\t', '\r', '\n');
            return new XsQName(ParseLexical(lex, uri, fn));
        });
        l.RegisterFn("resolve-QName", 2, 2, static (_, a) =>
        {
            const string fn = "fn:resolve-QName";
            string? lex = Conv.StringOpt(a[0], fn);
            var el = ElementArg(a[1], fn);
            if (lex == null) return Seq.Empty;
            lex = lex.Trim(' ', '\t', '\r', '\n');
            int colon = lex.IndexOf(':');
            string prefix = colon < 0 ? "" : lex[..colon];
            string? uri = null;
            foreach (var (p, u) in el.InScopeNamespaces())
                if (p == prefix) { uri = u; break; }
            if (colon >= 0 && uri == null)
            {
                if (!IsNcName(prefix) || !IsNcName(lex[(colon + 1)..])) throw new XPathException("FOCA0002", $"{fn}: invalid lexical QName \"{lex}\"");
                throw new XPathException("FONS0004", $"{fn}: no namespace binding for prefix \"{prefix}\"");
            }
            return new XsQName(ParseLexical(lex, uri ?? "", fn));
        });
        l.RegisterFn("prefix-from-QName", 1, 1, static (c, a) =>
        {
            var q = QNameOpt(a[0], "fn:prefix-from-QName", c);
            return q == null || q.Value.Prefix.Length == 0 ? Seq.Empty : Atomics.Cast(XsString.Of(q.Value.Prefix), XsType.NcName);   // the result is an xs:NCName (F&O 3.1)
        });
        l.RegisterFn("local-name-from-QName", 1, 1, static (c, a) =>
        {
            var q = QNameOpt(a[0], "fn:local-name-from-QName", c);
            return q == null ? Seq.Empty : Atomics.Cast(XsString.Of(q.Value.Local), XsType.NcName);   // the result is an xs:NCName (F&O 3.1)
        });
        l.RegisterFn("namespace-uri-from-QName", 1, 1, static (c, a) =>
        {
            var q = QNameOpt(a[0], "fn:namespace-uri-from-QName", c);
            return q == null ? Seq.Empty : XsAnyUri.Of(q.Value.Namespace);
        });
        l.RegisterFn("namespace-uri-for-prefix", 2, 2, static (_, a) =>
        {
            const string fn = "fn:namespace-uri-for-prefix";
            string prefix = Conv.StringOpt(a[0], fn) ?? "";
            var el = ElementArg(a[1], fn);
            foreach (var (p, u) in el.InScopeNamespaces())
                if (p == prefix) return u.Length == 0 ? Seq.Empty : XsAnyUri.Of(u);
            return Seq.Empty;
        });
        l.RegisterFn("in-scope-prefixes", 1, 1, static (_, a) =>
        {
            var el = ElementArg(a[0], "fn:in-scope-prefixes");
            var b = new Seq.Builder();
            foreach (var (p, _) in el.InScopeNamespaces()) b.Add(XsString.Of(p));
            return b.ToSequence();
        });

        // ---- URIs
        l.RegisterFn("iri-to-uri", 1, 1, static (_, a) =>
            XsString.Of(Escape(Conv.StringOrEmpty(a[0], "fn:iri-to-uri"), static c => c > 0x7E || c <= 0x20 || "\"<>\\^`{|}".Contains(c))));
        l.RegisterFn("escape-html-uri", 1, 1, static (_, a) =>
            XsString.Of(Escape(Conv.StringOrEmpty(a[0], "fn:escape-html-uri"), static c => c > 0x7E || c < 0x20)));
        l.RegisterFn("encode-for-uri", 1, 1, static (_, a) =>
            XsString.Of(Escape(Conv.StringOrEmpty(a[0], "fn:encode-for-uri"),
                static c => !(c < 0x80 && (char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.' or '~')))));
        l.RegisterFn("resolve-uri", 1, 2, static (c, a) =>
        {
            const string fn = "fn:resolve-uri";
            string? rel = Conv.StringOpt(a[0], fn);
            string? bas = a.Length == 2 ? Conv.StringReq(a[1], fn) : c.Static.BaseUri;
            if (rel == null) return Seq.Empty;
            if (bas == null) throw new XPathException("FONS0005", $"{fn}: no base URI is available");
            return XsAnyUri.Of(ResolveUri(rel, bas, fn));
        });
        l.RegisterFn("static-base-uri", 0, 0, static (c, _) => c.Static.BaseUri is { } b ? XsAnyUri.Of(b) : Seq.Empty);
        l.RegisterFn("default-collation", 0, 0, static (c, _) => XsString.Of(c.DefaultCollation));

        // ---- strings
        l.RegisterFn("codepoint-equal", 2, 2, static (_, a) =>
        {
            var x = Conv.StringOpt(a[0], "fn:codepoint-equal");
            var y = Conv.StringOpt(a[1], "fn:codepoint-equal");
            return x == null || y == null ? Seq.Empty : XsBoolean.Of(string.Equals(x, y, StringComparison.Ordinal));
        });
        l.RegisterFn("normalize-unicode", 1, 2, static (_, a) =>
        {
            const string fn = "fn:normalize-unicode";
            string s = Conv.StringOrEmpty(a[0], fn);
            string form = a.Length == 2 ? Conv.StringReq(a[1], fn).Trim(' ', '\t', '\r', '\n').ToUpperInvariant() : "NFC";
            if (form.Length == 0) return XsString.Of(s);
            NormalizationForm nf = form switch
            {
                "NFC" => NormalizationForm.FormC, "NFD" => NormalizationForm.FormD,
                "NFKC" => NormalizationForm.FormKC, "NFKD" => NormalizationForm.FormKD,
                _ => throw new XPathException("FOCH0003", $"{fn}: unsupported normalization form \"{form}\""),
            };
            try { return XsString.Of(s.Normalize(nf)); }
            catch (ArgumentException) { return XsString.Of(s); } // lone surrogates: leave unchanged
        });

        // ---- documents
        l.RegisterFn("doc", 1, 1, static (c, a) =>
        {
            string? uri = Conv.StringOpt(a[0], "fn:doc");
            return uri == null ? Seq.Empty : LoadDocument(c, uri, "fn:doc") ?? throw new XPathException("FODC0002", $"fn:doc: cannot retrieve \"{uri}\"");
        });
        l.RegisterFn("doc-available", 1, 1, static (c, a) =>
        {
            string? uri = Conv.StringOpt(a[0], "fn:doc-available");
            if (uri == null) return XsBoolean.False;
            try { return XsBoolean.Of(LoadDocument(c, uri, "fn:doc-available") != null); }
            catch (XPathException e) when (!Security.SecurityErrorCodes.IsSecurityCode(e.ErrorCode) || c.SecurityState is not { XsltRun: false }) { return XsBoolean.False; }   // XPath-only and XQuery: a policy denial aborts, it is not "unavailable"
        });
        l.RegisterFn("document-uri", 1, 1, static (_, a) =>
        {
            var n = a[0].Count == 0 ? null : a[0].Count == 1 ? a[0][0] as INode ?? throw Conv.TypeError("fn:document-uri", "expected a node") : throw Conv.TypeError("fn:document-uri", "more than one item");
            return n is XdmNode { Kind: NodeKind.Document } d && !d.Document.NoDocumentUri && d.BaseUri is { } u ? XsAnyUri.Of(u) : Seq.Empty;
        });
        l.RegisterFn("collection", 0, 1, static (c, a) =>
        {
            string? uri = a.Length == 0 ? null : Conv.StringOpt(a[0], "fn:collection");
            string? abs = null;
            if (uri != null)
            {
                if (!IsValidUriText(uri)) throw new XPathException("FODC0004", $"fn:collection: invalid URI \"{uri}\"");
                abs = UriParts.Match(uri).Groups[2].Success ? uri : c.Static.BaseUri is { } b ? ResolveUri(uri, b, "fn:collection") : uri;
            }
            return c.CollectionResolver?.Invoke(abs)
                ?? throw new XPathException("FODC0002", abs == null ? "fn:collection: no default collection is available" : $"fn:collection: collection \"{abs}\" is not available");
        });

        // ---- collation arguments and the static default collation (compare, contains, ..., min, max)
        CollationAwareFunctions.Register(l);
    }

    // ------------------------------------------------------------------ helpers

    private static bool IsNcName(string s)
    {
        if (s.Length == 0) return false;
        try { System.Xml.XmlConvert.VerifyNCName(s); return true; }
        catch (System.Xml.XmlException) { return false; }
    }

    private static QName ParseLexical(string lex, string uri, string fn)
    {
        int colon = lex.IndexOf(':');
        if (colon < 0)
        {
            if (!IsNcName(lex)) throw new XPathException("FOCA0002", $"{fn}: invalid lexical QName \"{lex}\"");
            return new QName(uri, lex);
        }
        string prefix = lex[..colon], local = lex[(colon + 1)..];
        if (!IsNcName(prefix) || !IsNcName(local)) throw new XPathException("FOCA0002", $"{fn}: invalid lexical QName \"{lex}\"");
        if (uri.Length == 0) throw new XPathException("FOCA0002", $"{fn}: prefix \"{prefix}\" requires a namespace URI");
        return new QName(uri, local, prefix);
    }

    private static XsQName? QNameOpt(ISequence arg, string fn, DynamicContext c)
    {
        if (arg.Count == 0) return null;
        if (arg.Count > 1) throw Conv.TypeError(fn, "a sequence of more than one item is not allowed as the argument");
        var atom = Atomics.AtomizeItem(arg[0]);
        // from 3.0 on an untypedAtomic argument (a node, say) cannot be coerced to xs:QName: XPTY0117
        if (atom is XsUntypedAtomic && c.Static.LanguageVersion >= XPathLanguageVersion.XPath30)
            throw new XPathException("XPTY0117", $"{fn}: an untyped value cannot be converted to xs:QName");
        return atom as XsQName ?? throw Conv.TypeError(fn, "expected xs:QName");
    }

    private static XdmNode ElementArg(ISequence arg, string fn)
    {
        if (arg.Count != 1) throw Conv.TypeError(fn, "expected exactly one element node");
        return arg[0] is XdmNode { Kind: NodeKind.Element } e ? e : throw Conv.TypeError(fn, "expected an element node");
    }

    private static string Escape(string s, Func<char, bool> needsEscape)
    {
        StringBuilder? sb = null;
        for (int i = 0; i < s.Length; i++)
        {
            char c = s[i];
            if (!needsEscape(c)) { sb?.Append(c); continue; }
            if (sb == null) { sb = new StringBuilder(s.Length + 8); sb.Append(s, 0, i); }
            int len = char.IsHighSurrogate(c) && i + 1 < s.Length && char.IsLowSurrogate(s[i + 1]) ? 2 : 1;
            foreach (byte b in Encoding.UTF8.GetBytes(s.Substring(i, len))) sb.Append('%').Append(b.ToString("X2"));
            i += len - 1;
        }
        return sb?.ToString() ?? s;
    }

    // RFC 3986 appendix B
    private static readonly Regex UriParts = new(@"^(([^:/?#]+):)?(//([^/?#]*))?([^?#]*)(\?([^#]*))?(#(.*))?$", RegexOptions.Compiled | RegexOptions.Singleline);

    private static bool IsValidUriText(string s)
    {
        foreach (char c in s)
            if (c <= 0x20 || c == 0x7F || "\"<>\\^`{|}".Contains(c)) return false;
        // RFC 3986: a URI reference has at most one '#' (the fragment delimiter); '#' is not allowed inside the fragment.
        int hash = s.IndexOf('#');
        if (hash >= 0 && s.IndexOf('#', hash + 1) >= 0) return false;
        // '[' and ']' only delimit an IP literal inside the authority
        if (s.AsSpan().IndexOfAny('[', ']') >= 0)
        {
            var m = UriParts.Match(s);
            if (m.Groups[5].Value.AsSpan().IndexOfAny('[', ']') >= 0 || m.Groups[7].Value.AsSpan().IndexOfAny('[', ']') >= 0
                || m.Groups[9].Value.AsSpan().IndexOfAny('[', ']') >= 0) return false;
        }
        return IsStructurallyValidUri(s);
    }

    /// <summary>Lenient check used for the xs:anyURI cast: percent escapes, scheme syntax and the colon-in-first-segment rule only.</summary>
    internal static bool IsStructurallyValidUri(string s)
    {
        for (int i = 0; i < s.Length; i++)
            if (s[i] == '%' && (i + 2 >= s.Length || !char.IsAsciiHexDigit(s[i + 1]) || !char.IsAsciiHexDigit(s[i + 2]))) return false;
        var m = UriParts.Match(s);
        if (m.Groups[2].Success) return SchemeRx.IsMatch(m.Groups[2].Value);
        // no scheme: a colon in the first path segment of a relative reference is not allowed
        if (!m.Groups[3].Success)
        {
            string path = m.Groups[5].Value;
            int slash = path.IndexOf('/');
            if ((slash < 0 ? path : path[..slash]).Contains(':')) return false;
        }
        return true;
    }

    private static readonly Regex SchemeRx = new("^[A-Za-z][A-Za-z0-9+.-]*$", RegexOptions.Compiled);

    private static string ResolveUri(string rel, string bas, string fn)
    {
        if (!IsValidUriText(rel)) throw new XPathException("FORG0002", $"{fn}: invalid URI \"{rel}\"");
        var rm = UriParts.Match(rel);
        if (rm.Groups[2].Success) return rel; // already absolute
        if (!IsValidUriText(bas)) throw new XPathException("FORG0002", $"{fn}: invalid base URI \"{bas}\"");
        var bm = UriParts.Match(bas);
        if (!bm.Groups[2].Success || bas.Contains('#')) throw new XPathException("FORG0002", $"{fn}: the base URI \"{bas}\" is not absolute");

        string scheme = bm.Groups[2].Value;
        bool hasAuth; string auth, path; bool hasQuery; string query;
        if (rm.Groups[3].Success)
        {
            hasAuth = true; auth = rm.Groups[4].Value; path = RemoveDots(rm.Groups[5].Value);
            hasQuery = rm.Groups[6].Success; query = rm.Groups[7].Value;
        }
        else
        {
            hasAuth = bm.Groups[3].Success; auth = bm.Groups[4].Value;
            string rp = rm.Groups[5].Value;
            if (rp.Length == 0)
            {
                path = bm.Groups[5].Value;
                if (rm.Groups[6].Success) { hasQuery = true; query = rm.Groups[7].Value; }
                else { hasQuery = bm.Groups[6].Success; query = bm.Groups[7].Value; }
            }
            else
            {
                if (rp[0] == '/') path = RemoveDots(rp);
                else
                {
                    string bp = bm.Groups[5].Value;
                    string merged = hasAuth && bp.Length == 0 ? "/" + rp : bp[..(bp.LastIndexOf('/') + 1)] + rp;
                    path = RemoveDots(merged);
                }
                hasQuery = rm.Groups[6].Success; query = rm.Groups[7].Value;
            }
        }
        var sb = new StringBuilder();
        sb.Append(scheme).Append(':');
        if (hasAuth) sb.Append("//").Append(auth);
        sb.Append(path);
        if (hasQuery) sb.Append('?').Append(query);
        if (rm.Groups[8].Success) sb.Append('#').Append(rm.Groups[9].Value);
        return sb.ToString();
    }

    private static string RemoveDots(string path)
    {
        var input = path;
        var output = new List<string>();
        // Segment-based variant of RFC 3986 5.2.4.
        if (!input.Contains('.')) return input;
        bool abs = input.StartsWith('/');
        var segs = input.Split('/');
        int start = abs ? 1 : 0;
        for (int i = start; i < segs.Length; i++)
        {
            string s = segs[i];
            bool last = i == segs.Length - 1;
            if (s == ".") { if (last) output.Add(""); }
            else if (s == "..")
            {
                if (output.Count > 0) output.RemoveAt(output.Count - 1);
                if (last) output.Add("");
            }
            else output.Add(s);
        }
        return (abs ? "/" : "") + string.Join('/', output);
    }

    // Only the behaviour before SEC8 (no policy on the context, PolicyAccess.PolicyRequiredWithoutHost false) uses this process-wide cache; with a policy the documents are cached in the
    // state of the context (per run). SEC10 removes this field together with the legacy branch of LoadDocument.
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, WeakReference<XdmNode>> LegacyDocCache = new();

    /// <summary>
    /// Loads a document: a host <c>DocumentResolver</c> first (trusted); then, under the policy of the context (<see cref="Security.PolicyAccess"/>), through the access rules (XSEC0001 when denied,
    /// FODC0002 when missing), cached per run; without a policy (legacy, see <see cref="Security.PolicyAccess.PolicyRequiredWithoutHost"/>) from the local file system relative to the static base URI.
    /// </summary>
    private static INode? LoadDocument(DynamicContext c, string uri, string fn)
    {
        string abs;
        try { abs = IsValidUriText(uri) ? (UriParts.Match(uri).Groups[2].Success ? uri : c.Static.BaseUri is { } b ? ResolveUri(uri, b, fn) : uri) : throw new XPathException("FODC0005", $"{fn}: invalid URI"); }
        catch (XPathException ex) when (ex.ErrorCode == "FORG0002") { throw new XPathException("FODC0005", ex.Message); }
        if (c.DocumentResolver?.Invoke(abs) is { } resolved) return resolved;
        if (Security.PolicyAccess.Effective(c) is { } policy) return Security.PolicyAccess.LoadDocument(c, policy, abs);
        if (LegacyDocCache.TryGetValue(abs, out var wr) && wr.TryGetTarget(out var cached)) return cached;
        try
        {
            if (!Uri.TryCreate(abs, UriKind.Absolute, out var u) || !u.IsFile) return null;
            using var fs = File.OpenRead(u.LocalPath);
            var doc = XdmTreeBuilder.Load(fs, u.AbsoluteUri).Root;
            LegacyDocCache[abs] = new WeakReference<XdmNode>(doc);
            return doc;
        }
        catch (Exception ex) when (ex is IOException or System.Xml.XmlException or UnauthorizedAccessException) { return null; }
    }
}
