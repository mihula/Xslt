using System.Globalization;
using System.Text;
using Xslt.XPath.Xdm;
using Xslt.XPath.Xdm.Nodes;

namespace Xslt.XPath.Serialization31;

/// <summary>One element of a normalized sequence: a text run (atomic values, separators, text nodes) or a node.</summary>
internal readonly record struct Piece(string? Text, INode? Node)
{
    public static Piece OfText(string s) => new(s, null);
    public static Piece OfNode(INode n) => new(null, n);
}

/// <summary>
/// Writes a normalized sequence with the xml, xhtml, html or text output method (Serialization 3.1 sections 6 to 8 and 5): namespace fixup,
/// escaping, character maps, CDATA sections, void HTML elements, DOCTYPE, content-type meta, indentation.
/// </summary>
internal sealed class MarkupWriter
{
    private const string XhtmlNs = "http://www.w3.org/1999/xhtml";
    private const string XmlNs = "http://www.w3.org/XML/1998/namespace";

    private const string SvgNs = "http://www.w3.org/2000/svg";
    private const string MathNs = "http://www.w3.org/1998/Math/MathML";

    // The elements with an empty content model: HTML 4.01 and HTML5 (html-version 5 drops basefont, frame and isindex and adds embed, source, track, wbr, keygen).
    private static readonly HashSet<string> VoidElements4 = new(StringComparer.OrdinalIgnoreCase)
    {
        "area", "base", "basefont", "br", "col", "embed", "frame", "hr", "img", "input", "isindex", "link", "meta", "param",
    };

    private static readonly HashSet<string> VoidElements5 = new(StringComparer.OrdinalIgnoreCase)
    {
        "area", "base", "br", "col", "embed", "hr", "img", "input", "link", "meta", "param", "source", "track", "wbr", "keygen",
    };

    private static readonly HashSet<string> BooleanAttributes = new(StringComparer.OrdinalIgnoreCase)
    {
        "checked", "compact", "declare", "defer", "disabled", "ismap", "multiple", "nohref", "noresize", "noshade", "nowrap", "readonly", "selected",
    };

    private static readonly HashSet<string> UriAttributes = new(StringComparer.OrdinalIgnoreCase)
    {
        "action", "archive", "background", "cite", "classid", "codebase", "data", "datasrc", "for", "href", "longdesc", "profile", "src", "usemap",
    };

    private static readonly HashSet<string> NoIndentHtml = new(StringComparer.OrdinalIgnoreCase) { "pre", "script", "style", "textarea", "xmp" };

    private readonly SerializationParameters _p;
    private readonly string _method;
    private readonly bool _html, _xhtml, _ver5;
    private readonly Func<int, bool>? _canEncode;
    private readonly StringBuilder _sb = new();

    private readonly long _max;   // SECREV2-3: the longest text this writer may produce (long.MaxValue: no limit)

    public MarkupWriter(SerializationParameters p, long? maxLength = null)
    {
        _max = maxLength ?? long.MaxValue;
        _p = p;
        _method = p.Method;
        _html = _method == "html";
        _xhtml = _method == "xhtml";
        _ver5 = (_html || _xhtml) && p.EffectiveHtmlVersion >= 5m;
        _canEncode = EncodingSupport.CanEncode(p.Encoding);
    }

    // ------------------------------------------------------------------ top level

    public string Write(List<Piece> pieces)
    {
        if (_method == "text") return WriteText(pieces);

        // SEPM0004: a standalone or doctype-system parameter needs a well-formed document entity (one root element, no text outside it).
        if (_method == "xml" && (_p.Standalone != null || _p.DoctypeSystem != null) && !IsDocumentEntity(pieces))
            throw new XPathDynamicException("SEPM0004", "The result is not a well-formed XML document entity, so standalone and doctype-system cannot be used");

        bool decl = !_p.OmitXmlDeclaration && !_html;
        if (decl)
        {
            _sb.Append("<?xml version=\"").Append(_p.Version).Append("\" encoding=\"").Append(_p.Encoding).Append('"');
            if (_p.Standalone != null) _sb.Append(" standalone=\"").Append(_p.Standalone).Append('"');
            _sb.Append("?>");
            if (_p.Indent) _sb.Append('\n');
        }

        bool doctypeDone = false;
        var scope = new Dictionary<string, string>();
        bool previousWasNode = false;
        foreach (var piece in pieces)
        {
            if (piece.Text != null)
            {
                Emit(piece.Text, Mode.Text);
                previousWasNode = false;
                continue;
            }
            var node = piece.Node!;
            if (previousWasNode && _p.Indent) _sb.Append('\n');
            if (!doctypeDone && node.Kind == NodeKind.Element)
            {
                WriteDoctype(node);
                doctypeDone = true;
            }
            WriteNode(node, scope, 0, _p.Indent);
            previousWasNode = true;
        }
        return Normalize(_sb.ToString());
    }

    private static bool IsDocumentEntity(List<Piece> pieces)
    {
        int elements = 0;
        foreach (var piece in pieces)
        {
            if (piece.Text != null) { if (!IsWhitespace(piece.Text)) return false; }
            else if (piece.Node!.Kind == NodeKind.Element) elements++;
            else if (piece.Node.Kind == NodeKind.Text && !IsWhitespace(piece.Node.StringValue)) return false;
        }
        return elements == 1;
    }

    private string WriteText(List<Piece> pieces)
    {
        foreach (var piece in pieces)
        {
            if (piece.Text != null) Emit(piece.Text, Mode.Raw);
            else if (piece.Node!.Kind is NodeKind.Element or NodeKind.Text) Emit(piece.Node.StringValue, Mode.Raw);
        }
        return Normalize(_sb.ToString());
    }

    private string Normalize(string s)
    {
        return _p.NormalizationForm switch
        {
            "NFC" => s.Normalize(NormalizationForm.FormC),
            "NFD" => s.Normalize(NormalizationForm.FormD),
            "NFKC" => s.Normalize(NormalizationForm.FormKC),
            "NFKD" => s.Normalize(NormalizationForm.FormKD),
            _ => s,
        };
    }

    private void WriteDoctype(INode root)
    {
        string name = root.Name.Local;
        string? pub = _p.DoctypePublic, sys = _p.DoctypeSystem;
        if (_html || _xhtml)
        {
            // HTML5: no system identifier means the short DOCTYPE; the html method keeps a public identifier, xhtml (an XML method) drops it.
            if (_ver5 && sys == null && (pub == null || _xhtml) && root.Name.Local.Equals("html", StringComparison.OrdinalIgnoreCase))
            {
                _sb.Append("<!DOCTYPE html>");
                if (_p.Indent) _sb.Append('\n');
                return;
            }
            if (sys == null && pub == null) return;
            name = "html";
        }
        if (sys == null && pub == null) return;
        if (sys == null && !_html) return;   // a public identifier needs a system identifier in XML
        _sb.Append("<!DOCTYPE ").Append(name);
        if (pub != null) _sb.Append(" PUBLIC \"").Append(pub).Append('"').Append(sys != null ? " \"" + sys + "\"" : "");
        else if (sys != null) _sb.Append(" SYSTEM \"").Append(sys).Append('"');
        _sb.Append('>');
        if (_p.Indent) _sb.Append('\n');
    }

    // ------------------------------------------------------------------ nodes

    private void WriteNode(INode node, Dictionary<string, string> scope, int depth, bool indentOk, bool raw = false)
    {
        if (_sb.Length > _max) TooLong();
        switch (node.Kind)
        {
            case NodeKind.Element: WriteElement(node, scope, depth, indentOk, raw); break;
            case NodeKind.Text: Emit(node.StringValue, raw ? Mode.Raw : Mode.Text); break;
            case NodeKind.Comment: _sb.Append("<!--").Append(node.StringValue).Append("-->"); break;
            case NodeKind.ProcessingInstruction:
                _sb.Append("<?").Append(node.Name.Local);
                if (node.StringValue.Length > 0) _sb.Append(' ').Append(node.StringValue);
                _sb.Append(_html ? ">" : "?>");
                break;
            default: throw new XPathDynamicException("SENR0001", $"A {node.Kind} node cannot be serialized");
        }
    }

    private static bool IsWhitespace(string s)
    {
        foreach (char c in s) if (c is not (' ' or '\t' or '\n' or '\r')) return false;
        return true;
    }

    /// <summary>
    /// Whether the html or xhtml method treats the element as an HTML element: no namespace (html method; xhtml only from HTML5 on) or the XHTML namespace
    /// (the xhtml method; the html method from HTML5 on).
    /// </summary>
    private bool IsHtmlElement(QName n) =>
        (_html || _xhtml) && (n.Namespace.Length == 0 ? _html || _ver5 : n.Namespace == XhtmlNs && (_ver5 || _xhtml));

    /// <summary>HTML5 prefix normalization: elements of these namespaces are written without a prefix (XHTML for both methods, SVG and MathML for xhtml).</summary>
    private bool IsNormalizedNamespace(string ns) => _ver5 && (ns == XhtmlNs || (_xhtml && (ns == SvgNs || ns == MathNs)));

    private bool IsVoid(string local) => (_ver5 ? VoidElements5 : VoidElements4).Contains(local);

    private bool IsSuppressed(QName name, bool htmlLike)
    {
        if (_p.SuppressIndentation.Contains(name)) return true;
        // Names of HTML elements are matched without regard to case, and a name in no namespace in the parameter also names an HTML element in the XHTML namespace.
        return htmlLike && _p.SuppressIndentation.Any(q => (q.Namespace.Length == 0 || q.Namespace == name.Namespace) && q.Local.Equals(name.Local, StringComparison.OrdinalIgnoreCase));
    }

    private void WriteElement(INode e, Dictionary<string, string> parentScope, int depth, bool indentOk, bool raw)
    {
        var name = e.Name;
        var scope = parentScope;
        var decls = new List<(string Prefix, string Uri)>();
        var attrs = new List<(string QName, string Value, string Local)>();
        bool htmlLike = IsHtmlElement(name);
        bool normalized = IsNormalizedNamespace(name.Namespace);
        bool plain = _html && name.Namespace.Length == 0 && htmlLike;     // an HTML element in no namespace carries no namespace declarations in the html method

        void Declare(string prefix, string uri)
        {
            if (scope.TryGetValue(prefix, out var u)) { if (u == uri) return; }
            else if (uri.Length == 0) return;
            if (ReferenceEquals(scope, parentScope)) scope = new Dictionary<string, string>(parentScope);
            scope[prefix] = uri;
            decls.Add((prefix, uri));
        }

        if (!plain)
        {
            if (e is XdmNode xn)
                foreach (var (pfx, uri) in xn.InScopeNamespaces())
                {
                    if (pfx == "xml") continue;
                    if (pfx.Length > 0 && IsNormalizedNamespace(uri)) continue;   // the prefix is normalized away
                    Declare(pfx, uri);
                }
            Declare(normalized ? "" : name.Prefix, name.Namespace);
        }
        foreach (var a in e.Attributes)
        {
            var an = a.Name;
            string qn = an.Local;
            if (!plain && an.Namespace.Length > 0 && an.Namespace != XmlNs)
            {
                string? prefix = null;
                if (an.Prefix.Length > 0 && scope.TryGetValue(an.Prefix, out var u) && u == an.Namespace) prefix = an.Prefix;
                if (prefix == null)
                    foreach (var kv in scope)
                        if (kv.Key.Length > 0 && kv.Value == an.Namespace) { prefix = kv.Key; break; }
                if (prefix == null)
                {
                    prefix = an.Prefix.Length > 0 && !scope.ContainsKey(an.Prefix) ? an.Prefix : "ns" + (scope.Count + 1).ToString(CultureInfo.InvariantCulture);
                    Declare(prefix, an.Namespace);
                }
                qn = prefix + ":" + an.Local;
            }
            else if (an.Namespace == XmlNs) qn = "xml:" + an.Local;
            attrs.Add((qn, a.StringValue, an.Local));
        }

        string elementName = !plain && !normalized && name.Prefix.Length > 0 && name.Namespace.Length > 0 ? name.Prefix + ":" + name.Local : name.Local;
        bool isVoid = htmlLike && IsVoid(name.Local);
        // An element written with an end tag even when empty: the HTML elements and, for xhtml, every element of no namespace or of HTML5's XHTML/SVG/MathML namespaces.
        bool endTagWhenEmpty = htmlLike || (_xhtml && (name.Namespace.Length == 0 || IsNormalizedNamespace(name.Namespace)));

        _sb.Append('<').Append(elementName);
        foreach (var (prefix, uri) in decls)
        {
            _sb.Append(' ').Append(prefix.Length == 0 ? "xmlns" : "xmlns:" + prefix).Append("=\"");
            Emit(uri, Mode.Attribute);
            _sb.Append('"');
        }
        foreach (var (qn, value, local) in attrs)
        {
            _sb.Append(' ').Append(qn);
            if (htmlLike && _html && BooleanAttributes.Contains(local) && value.Equals(local, StringComparison.OrdinalIgnoreCase)) continue;
            _sb.Append("=\"");
            string v = htmlLike && _p.EscapeUriAttributes && UriAttributes.Contains(local) ? EscapeUri(value) : value;
            Emit(v, raw ? Mode.Raw : Mode.Attribute);
            _sb.Append('"');
        }

        var children = e.Children.ToList();
        bool headMeta = htmlLike && _p.IncludeContentType && name.Local.Equals("head", StringComparison.OrdinalIgnoreCase);
        if (headMeta)
            children.RemoveAll(c => c.Kind == NodeKind.Element && c.Name.Local.Equals("meta", StringComparison.OrdinalIgnoreCase) &&
                c.Attributes.Any(a => a.Name.Local.Equals("http-equiv", StringComparison.OrdinalIgnoreCase) && a.StringValue.Equals("Content-Type", StringComparison.OrdinalIgnoreCase)));

        if (children.Count == 0 && !headMeta)
        {
            if (isVoid) _sb.Append(_xhtml ? " />" : ">");
            else if (endTagWhenEmpty) _sb.Append("></").Append(elementName).Append('>');
            else _sb.Append("/>");
            return;
        }
        if (isVoid && !headMeta)
        {
            _sb.Append(_xhtml ? " />" : ">");
            return;
        }
        _sb.Append('>');

        bool suppressed = IsSuppressed(name, htmlLike) || (htmlLike && NoIndentHtml.Contains(name.Local))
            || attrs.Any(a => a.QName == "xml:space" && a.Value == "preserve");
        bool hasText = children.Any(c => c.Kind == NodeKind.Text && !IsWhitespace(c.StringValue));
        bool hasElement = children.Any(c => c.Kind == NodeKind.Element) || headMeta;
        bool childIndent = indentOk && !suppressed && !hasText && hasElement;
        bool cdata = _p.CdataSectionElements.Contains(name) && !(_html && htmlLike);   // the html method has no CDATA sections for HTML elements
        // No escaping inside script and style (text and attribute values of the whole subtree).
        bool rawText = raw || (htmlLike && _html && (name.Local.Equals("script", StringComparison.OrdinalIgnoreCase) || name.Local.Equals("style", StringComparison.OrdinalIgnoreCase)));

        if (headMeta)
        {
            if (childIndent) Newline(depth + 1);
            WriteMeta();
        }
        foreach (var child in children)
        {
            if (child.Kind == NodeKind.Text)
            {
                string text = child.StringValue;
                if (childIndent && IsWhitespace(text)) continue;
                if (cdata && text.Length > 0) WriteCdata(text);
                else Emit(text, rawText ? Mode.Raw : Mode.Text);
                continue;
            }
            if (childIndent) Newline(depth + 1);
            WriteNode(child, scope, depth + 1, childIndent, rawText);
        }
        if (childIndent) Newline(depth);
        _sb.Append("</").Append(elementName).Append('>');
    }

    private void Newline(int depth)
    {
        _sb.Append('\n').Append(' ', 2 * depth);
        if (_sb.Length > _max) TooLong();   // SECREV2-3: indentation is quadratic in the depth of a tree and counted nowhere else
    }

    private void TooLong() => throw Security.SecurityPolicyException.LimitExceeded($"The serialized text exceeds the limit of {_max} characters (MaxStringLength)");

    private void WriteMeta()
    {
        string media = _p.MediaType ?? (_xhtml ? "application/xhtml+xml" : "text/html");
        _sb.Append("<meta http-equiv=\"Content-Type\" content=\"").Append(media).Append("; charset=").Append(_p.Encoding).Append(_xhtml ? "\" />" : "\">");
    }

    private void WriteCdata(string text)
    {
        _sb.Append("<![CDATA[");
        int i = 0;
        while (i < text.Length)
        {
            int cp = char.IsHighSurrogate(text[i]) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]) ? char.ConvertToUtf32(text[i], text[i + 1]) : text[i];
            int len = cp > 0xFFFF ? 2 : 1;
            if (_p.CharacterMaps.TryGetValue(cp, out var mapped)) { _sb.Append("]]>").Append(mapped).Append("<![CDATA["); }
            else if (_canEncode != null && !_canEncode(cp))
                _sb.Append("]]>&#x").Append(cp.ToString("X", CultureInfo.InvariantCulture)).Append(";<![CDATA[");
            else if (cp == ']' && i + 2 < text.Length && text[i + 1] == ']' && text[i + 2] == '>')
            {
                _sb.Append("]]]]><![CDATA[>");   // "]]>" must not occur inside a CDATA section: split it
                i += 3;
                continue;
            }
            else _sb.Append(text, i, len);
            i += len;
        }
        _sb.Append("]]>");
    }

    // ------------------------------------------------------------------ escaping

    private enum Mode { Text, Attribute, Raw }

    private static string EscapeUri(string s)
    {
        var sb = new StringBuilder(s.Length);
        foreach (var b in s.EnumerateRunes())
        {
            if (b.Value is >= 0x20 and <= 0x7E) { sb.Append((char)b.Value); continue; }
            var bytes = new byte[4];
            int n = b.EncodeToUtf8(bytes);
            for (int k = 0; k < n; k++) sb.Append('%').Append(bytes[k].ToString("X2", CultureInfo.InvariantCulture));
        }
        return sb.ToString();
    }

    private void Emit(string s, Mode mode)
    {
        for (int i = 0; i < s.Length; i++)
        {
            char c = s[i];
            int cp = c;
            if (char.IsHighSurrogate(c) && i + 1 < s.Length && char.IsLowSurrogate(s[i + 1])) cp = char.ConvertToUtf32(c, s[i + 1]);
            if (_p.CharacterMaps.Count > 0 && _p.CharacterMaps.TryGetValue(cp, out var mapped))
            {
                _sb.Append(mapped);
                if (cp > 0xFFFF) i++;
                continue;
            }
            if (mode == Mode.Attribute && _html && c == '&' && i + 1 < s.Length && s[i + 1] == '{') { _sb.Append('&'); continue; }   // HTML: "&{" is not escaped in attribute values
            if (mode != Mode.Raw)
            {
                string? esc = mode == Mode.Text ? EscapeTextChar(c) : EscapeAttributeChar(c);
                if (esc != null) { _sb.Append(esc); continue; }
            }
            if (_canEncode != null && !_canEncode(cp)) _sb.Append("&#x").Append(cp.ToString("X", CultureInfo.InvariantCulture)).Append(';');
            else if (cp > 0xFFFF) _sb.Append(c).Append(s[i + 1]);
            else _sb.Append(c);
            if (cp > 0xFFFF) i++;
        }
    }

    private string? EscapeTextChar(char c) => c switch
    {
        '&' => "&amp;",
        '<' => "&lt;",
        '>' => "&gt;",
        '\r' => "&#xD;",
        (>= (char)0x7F and <= (char)0x9F) or (char)0x2028 when !_html => "&#x" + ((int)c).ToString("X", CultureInfo.InvariantCulture) + ";",
        _ => null,
    };

    private string? EscapeAttributeChar(char c)
    {
        switch (c)
        {
            case '&': return "&amp;";
            case '"': return "&quot;";
        }
        if (_html) return null;
        return c switch
        {
            '<' => "&lt;",
            '>' => "&gt;",
            '\t' => "&#x9;",
            '\n' => "&#xA;",
            '\r' => "&#xD;",
            (>= (char)0x7F and <= (char)0x9F) or (char)0x2028 => "&#x" + ((int)c).ToString("X", CultureInfo.InvariantCulture) + ";",
            _ => null,
        };
    }
}
