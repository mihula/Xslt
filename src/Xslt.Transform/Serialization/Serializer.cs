using System.Globalization;
using System.Text;
using Xslt.XPath.Xdm;

namespace Xslt.Transform.Serialization;

internal enum SerKind { Start, End, Text, RawText, Comment, ProcessingInstruction }

/// <summary>One event of a (namespace-fixed-up) result tree: the input of the <see cref="Serializer"/>.</summary>
internal readonly record struct SerEvent(
    SerKind Kind, QName Name = default, (string Prefix, string Uri)[]? Namespaces = null, (QName Name, string Value)[]? Attributes = null, string Value = "");

/// <summary>
/// Serialization of a result tree (as a list of events) according to the XSLT and XQuery Serialization 1.0 specification: the
/// xml, xhtml, html (HTML 4.01) and text methods, indentation, DOCTYPE, CDATA sections, character maps, normalization, encoding
/// representability and the serialization errors (SE*).
/// </summary>
internal sealed class Serializer
{
    private const string XhtmlNs = "http://www.w3.org/1999/xhtml";

    private static readonly HashSet<string> HtmlVoid = new(StringComparer.OrdinalIgnoreCase)
    {
        "area", "base", "basefont", "br", "col", "frame", "hr", "img", "input", "isindex", "link", "meta", "param",
    };

    private static readonly HashSet<string> XhtmlVoid = HtmlVoid;

    private const string SvgNs = "http://www.w3.org/2000/svg";
    private const string MathMlNs = "http://www.w3.org/1998/Math/MathML";

    /// <summary>The namespaces whose prefixes HTML5 and XHTML5 serialization normalizes away (XHTML, SVG, MathML).</summary>
    private static bool IsNormalizedNs(string ns) => ns is XhtmlNs or SvgNs or MathMlNs;

    /// <summary>The elements with an empty content model in HTML 5 / XHTML 5 (S7).</summary>
    private static readonly HashSet<string> Html5Void = new(StringComparer.OrdinalIgnoreCase)
    {
        "area", "base", "br", "col", "embed", "hr", "img", "input", "link", "meta", "param", "source", "track", "wbr",
    };

    private static readonly HashSet<string> BooleanAttributes = new(StringComparer.OrdinalIgnoreCase)
    {
        "checked", "compact", "declare", "defer", "disabled", "ismap", "multiple", "nohref", "noresize", "noshade", "nowrap", "readonly", "selected",
    };

    private static readonly HashSet<string> UriAttributes = new(StringComparer.OrdinalIgnoreCase)
    {
        "a/href", "a/name", "applet/codebase", "area/href", "base/href", "blockquote/cite", "body/background", "button/formaction", "command/icon",
        "del/cite", "form/action", "frame/longdesc", "frame/src", "head/profile", "html/manifest", "iframe/longdesc", "iframe/src", "img/longdesc",
        "img/src", "img/usemap", "input/formaction", "input/src", "input/usemap", "ins/cite", "link/href", "object/classid", "object/codebase",
        "object/data", "object/usemap", "q/cite", "script/src", "source/src", "video/poster", "video/src", "audio/src",
    };

    private readonly TextWriter _w;
    private readonly SerializationParameters _p;
    private readonly string _method;
    private readonly bool _html, _xhtml, _text, _xmlLike;
    private readonly bool _indent;
    private readonly Func<int, bool> _representable;
    private readonly NormalizationForm? _norm;
    private readonly bool _fullyNormalized;
    private readonly bool _xml11;
    private readonly HashSet<QName> _cdata;
    private readonly IReadOnlyDictionary<int, string>? _map;
    private readonly string _charset;
    /// <summary>html-version 5 (XSLT 3.0 <c>html-version</c>, or <c>version="5.0"</c> of the html method): HTML5 / XHTML5 rules.</summary>
    private readonly bool _html5;
    private readonly HashSet<QName>? _suppressIndentation;

    private Serializer(TextWriter w, SerializationParameters p, string method)
    {
        _w = w; _p = p; _method = method;
        _html = method == "html"; _xhtml = method == "xhtml"; _text = method == "text";
        _xmlLike = !_html && !_text;
        _indent = p.IndentRaw ?? false;
        _html5 = (_html && (p.IsHtml5 || p.Version is "5.0" or "5")) || (_xhtml && p.IsHtml5);
        if (p.SuppressIndentation.Count > 0) _suppressIndentation = new HashSet<QName>(p.SuppressIndentation);
        _xml11 = _xmlLike && p.Version == "1.1";
        _cdata = new HashSet<QName>(p.CdataSectionElements);
        _map = p.CharacterMap is { Count: > 0 } ? p.CharacterMap : null;
        _charset = p.Encoding;
        _representable = EncodingSupport.Representable(p.Encoding);
        (_norm, _fullyNormalized) = p.NormalizationForm switch
        {
            "none" => ((NormalizationForm?)null, false),
            "NFC" => (NormalizationForm.FormC, false),
            "NFD" => (NormalizationForm.FormD, false),
            "NFKC" => (NormalizationForm.FormKC, false),
            "NFKD" => (NormalizationForm.FormKD, false),
            "fully-normalized" => (NormalizationForm.FormC, true),
            _ => throw new XsltDynamicException("SESU0011", $"Unsupported normalization form '{p.NormalizationForm}'"),
        };
    }

    /// <summary>Serializes the events. Serialization errors raise <see cref="XsltDynamicException"/> with the SE* code.</summary>
    public static void Write(IReadOnlyList<SerEvent> events, SerializationParameters p, TextWriter w)
    {
        string method = p.MethodRaw ?? DetectMethod(events, p.ImplicitXhtmlAsXml);
        if (method.StartsWith('{')) method = "xml"; // an implementation-defined method: the closest supported one
        new Serializer(w, p, method).Run(events);
    }

    /// <summary>T11: the serializer for incremental use (see <see cref="StreamingSerializer"/>): the method must be known.</summary>
    internal static Serializer ForStreaming(SerializationParameters p, string method, TextWriter w)
    {
        if (method.StartsWith('{')) method = "xml";
        return new Serializer(w, p, method);
    }

    /// <summary>T11: what <see cref="Prepare"/> does to a comment or processing instruction (normalization); text is normalized when it is written.</summary>
    internal SerEvent PrepareMarkup(SerEvent e) => _norm != null && e.Kind is SerKind.Comment or SerKind.ProcessingInstruction ? e with { Value = Normalize(e.Value) } : e;

    private static string DetectMethod(IReadOnlyList<SerEvent> events, bool implicitXml)
    {
        int depth = 0;
        foreach (var e in events)
        {
            switch (e.Kind)
            {
                case SerKind.Start when depth == 0:
                    if (e.Name.Namespace == XhtmlNs && e.Name.Local == "html") return implicitXml ? "xml" : "xhtml";
                    if (e.Name.Namespace.Length == 0 && e.Name.Local.Equals("html", StringComparison.OrdinalIgnoreCase)) return "html";
                    return "xml";
                case SerKind.Text or SerKind.RawText when depth == 0 && !string.IsNullOrWhiteSpace(e.Value):
                    return "xml";
            }
            if (e.Kind == SerKind.Start) depth++; else if (e.Kind == SerKind.End) depth--;
        }
        return "xml";
    }

    // ------------------------------------------------------------------ checks

    private void CheckParameters()
    {
        if (_p.InvalidValue != null) throw new XsltDynamicException("SEPM0016", _p.InvalidValue);
        var enc = _p.EncodingRaw;
        if (enc != null && !EncodingSupport.IsSupported(enc))
            throw new XsltDynamicException("SESU0007", $"The encoding '{enc}' is not supported");
        string v = _p.Version;
        if (_html)
        {
            if (_p.VersionRaw != null && v is not ("4.0" or "4.01" or "5.0" or "5") && !_html5)
                throw new XsltDynamicException("SESU0013", $"Unsupported HTML version '{v}'");
        }
        else if (_xmlLike && _p.VersionRaw != null && v is not ("1.0" or "1.1"))
        {
            throw new XsltDynamicException("SESU0013", $"Unsupported XML version '{v}'");
        }
        if (_xmlLike)
        {
            if (_p.OmitXmlDeclaration && (_p.Standalone != null || (v != "1.0" && _p.DoctypeSystem != null)))
                throw new XsltDynamicException("SEPM0009", "omit-xml-declaration=yes conflicts with standalone or a doctype-system with version other than 1.0");
            if (_method == "xml" && _p.UndeclarePrefixes && v == "1.0")
                throw new XsltDynamicException("SEPM0010", "undeclare-prefixes=yes requires XML version 1.1");
        }
    }

    // ------------------------------------------------------------------ main loop

    private sealed class OpenElement
    {
        public QName Name;
        public bool HasText;       // a text child: mixed content, no indentation inside
        public bool HasMarkup;     // an element/comment/PI child was written
        public bool Cdata, Raw;
        public bool Void;
        public bool Empty;         // written in the short form (no content at all)
        public string OutName = "";    // the element name as written (an XHTML5 element loses its prefix)
        public string DefaultNs = "";  // the default namespace in scope in the output (XHTML5 prefix normalization)
        public bool XhtmlLike;         // an XHTML element of the xhtml method
        public bool Suppressed;        // inside an element named by suppress-indentation
    }

    // Loop state (fields so that the batch loop and the incremental one of T11 share Step).
    private readonly List<OpenElement> _open = [];
    private int _topElements;
    private bool _rootSeen;
    private bool _needsWellFormed;
    private bool _wroteTop;       // something was written at top level (for indentation between top-level nodes)
    private int _skipDepth;       // inside a head/meta element that is replaced by the generated one
    private readonly StringBuilder _pendingWhitespace = new(); // HTML5: whitespace before the first element is written after the DOCTYPE

    /// <summary>Checks the parameters and writes the byte order mark and the XML declaration; <paramref name="anyEvents"/> says whether the result has content (indentation).</summary>
    internal void Begin(bool anyEvents)
    {
        CheckParameters();
        if ((_p.ByteOrderMarkRaw ?? false)) _w.Write((char)0xFEFF);
        if (_xmlLike && !_p.OmitXmlDeclaration)
        {
            WriteDeclaration();
            if (_indent && anyEvents) _w.Write('\n');
        }
        _needsWellFormed = _xmlLike && (_p.Standalone != null || _p.DoctypeSystem != null);
    }

    internal void Finish()
    {
        if (_pendingWhitespace.Length > 0) _w.Write(_pendingWhitespace.ToString());
    }

    private void Run(IReadOnlyList<SerEvent> src)
    {
        CheckParameters();
        var events = Prepare(src);
        Begin(events.Count > 0);

        // Pre-pass: which elements have text children?
        var hasText = new bool[events.Count];
        var stack = new Stack<int>();
        for (int i = 0; i < events.Count; i++)
        {
            var e = events[i];
            if (e.Kind == SerKind.Start) stack.Push(i);
            else if (e.Kind == SerKind.End) stack.Pop();
            else if ((e.Kind is SerKind.Text or SerKind.RawText) && e.Value.Length > 0 && stack.Count > 0) hasText[stack.Peek()] = true;
        }

        for (int i = 0; i < events.Count; i++)
            Step(events[i], hasText[i], i + 1 < events.Count && events[i + 1].Kind == SerKind.End);
        Finish();
    }

    internal void Step(SerEvent e, bool hasTextFlag, bool nextIsEnd)
    {
        var open = _open;
        var parent = open.Count > 0 ? open[^1] : null;
        switch (e.Kind)
        {
            case SerKind.Start:
            {
                if (_skipDepth > 0) { _skipDepth++; break; }
                if (parent == null)
                {
                    _topElements++;
                    if (_needsWellFormed && _topElements > 1) throw new XsltDynamicException("SEPM0004", "The result has more than one element child of the document node");
                }
                if (parent is { Name: var pn } && IsContentTypeMeta(e, pn))
                {
                    _skipDepth = 1; break;
                }
                if (!_rootSeen)
                {
                    _rootSeen = true;
                    WriteDoctype(e.Name);
                    if (_pendingWhitespace.Length > 0) { _w.Write(_pendingWhitespace.ToString()); _pendingWhitespace.Clear(); }
                }
                BeforeMarkup(parent, open.Count, ref _wroteTop);
                bool suppressed = (parent?.Suppressed ?? false) || (_suppressIndentation != null && _suppressIndentation.Contains(new QName(e.Name.Namespace, e.Name.Local)));
                var o = StartElement(e, nextIsEnd, hasTextFlag || suppressed, parent);
                o.Suppressed = suppressed;
                open.Add(o);
                if (parent != null) parent.HasMarkup = true;
                // Content type meta element (html and xhtml).
                if ((_html || _xhtml) && _p.IncludeContentType && IsHead(e.Name))
                {
                    o.HasMarkup = true;
                    if (_indent && !hasTextFlag) NewLine(open.Count);
                    WriteMeta(e.Name.Namespace == XhtmlNs);
                }
                break;
            }
            case SerKind.End:
            {
                if (_skipDepth > 0) { _skipDepth--; break; }
                var o = open[^1];
                open.RemoveAt(open.Count - 1);
                EndElement(o, o.Empty, open.Count);
                break;
            }
            case SerKind.Text or SerKind.RawText:
            {
                if (_skipDepth > 0 || e.Value.Length == 0) break;
                if (parent == null)
                {
                    if (_needsWellFormed && !string.IsNullOrWhiteSpace(e.Value)) throw new XsltDynamicException("SEPM0004", "The result has text at the top level");
                    _wroteTop = true;
                    if (_html5 && !_rootSeen && string.IsNullOrWhiteSpace(e.Value) && e.Kind == SerKind.Text) { _pendingWhitespace.Append(e.Value); break; }
                }
                WriteText(e, parent);
                break;
            }
            case SerKind.Comment:
                if (_skipDepth > 0) break;
                BeforeMarkup(parent, open.Count, ref _wroteTop);
                if (parent != null) parent.HasMarkup = true;
                if (_text) break;
                WriteComment(e.Value);
                break;
            case SerKind.ProcessingInstruction:
                if (_skipDepth > 0) break;
                BeforeMarkup(parent, open.Count, ref _wroteTop);
                if (parent != null) parent.HasMarkup = true;
                if (_text) break;
                WritePi(e.Name.Local, e.Value);
                break;
        }
    }

    /// <summary>Merges adjacent text events and applies normalization to text, attribute values, comments and PIs.</summary>
    private List<SerEvent> Prepare(IReadOnlyList<SerEvent> src)
    {
        var list = new List<SerEvent>(src.Count);
        var sb = new StringBuilder();
        void FlushText()
        {
            if (sb.Length == 0) return;
            list.Add(new SerEvent(SerKind.Text, Value: sb.ToString()));
            sb.Clear();
        }
        foreach (var e in src)
        {
            switch (e.Kind)
            {
                case SerKind.Text: sb.Append(e.Value); break;
                case SerKind.RawText: FlushText(); list.Add(e); break;
                case SerKind.Start:
                    FlushText();
                    list.Add(e);
                    break;
                case SerKind.Comment or SerKind.ProcessingInstruction:
                    FlushText();
                    list.Add(_norm != null ? e with { Value = Normalize(e.Value) } : e);
                    break;
                default: FlushText(); list.Add(e); break;
            }
        }
        FlushText();
        return list;
    }

    private string Normalize(string s)
    {
        if (_norm == null || s.Length == 0) return s;
        string n;
        try { n = s.Normalize(_norm.Value); }
        catch (ArgumentException) { return s; }
        if (_fullyNormalized && n.Length > 0)
        {
            var cat = CharUnicodeInfo.GetUnicodeCategory(n, 0);
            if (cat is UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark or UnicodeCategory.EnclosingMark)
                throw new XsltDynamicException("SERE0012", "A text node or attribute value starts with a combining character under fully-normalized serialization");
        }
        return n;
    }

    // ------------------------------------------------------------------ prolog

    private void WriteDeclaration()
    {
        _w.Write("<?xml version=\"");
        _w.Write(_p.Version);
        _w.Write("\" encoding=\"");
        _w.Write(_p.Encoding);
        _w.Write('"');
        if (_p.Standalone != null) { _w.Write(" standalone=\""); _w.Write(_p.Standalone); _w.Write('"'); }
        _w.Write("?>");
    }

    private void WriteDoctype(QName root)
    {
        if (_text) return;
        string? sys = _p.DoctypeSystem, pub = _p.DoctypePublic;
        if (_html)
        {
            if (sys == null && pub == null)
            {
                if (_html5) _w.Write("<!DOCTYPE html>");
                return;
            }
            _w.Write("<!DOCTYPE HTML");
            if (pub != null)
            {
                _w.Write(" PUBLIC "); WriteLiteral(pub);
                if (sys != null) { _w.Write(' '); WriteLiteral(sys); }
            }
            else { _w.Write(" SYSTEM "); WriteLiteral(sys!); }
            _w.Write('>');
            if (_indent) _w.Write('\n');
            return;
        }
        if (_xhtml && _html5 && sys == null)
        {
            // XHTML5: <!DOCTYPE html> before an html element (the name keeps the case it was written in), also when only a public identifier was given.
            if (root.Local.Equals("html", StringComparison.OrdinalIgnoreCase) && (root.Namespace.Length == 0 || root.Namespace == XhtmlNs))
            {
                _w.Write("<!DOCTYPE " + root.Local + ">");
                if (_indent) _w.Write('\n');
            }
            return;
        }
        if (sys == null) return; // xml and xhtml: doctype-public alone is ignored
        _w.Write("<!DOCTYPE ");
        _w.Write(root.Prefix.Length > 0 ? root.Prefix + ":" + root.Local : root.Local);
        if (pub != null) { _w.Write(" PUBLIC "); WriteLiteral(pub); _w.Write(' '); WriteLiteral(sys); }
        else { _w.Write(" SYSTEM "); WriteLiteral(sys); }
        _w.Write('>');
        if (_indent) _w.Write('\n');
    }

    private void WriteLiteral(string s)
    {
        char q = s.Contains('"') ? '\'' : '"';
        _w.Write(q); _w.Write(s); _w.Write(q);
    }

    // ------------------------------------------------------------------ indentation

    private void NewLine(int depth)
    {
        _w.Write('\n');
        for (int i = 0; i < depth; i++) _w.Write("  ");
    }

    /// <summary>Indentation before an element, comment or PI child.</summary>
    private void BeforeMarkup(OpenElement? parent, int depth, ref bool wroteTop)
    {
        if (!_indent || _text) { if (parent == null) wroteTop = true; return; }
        if (parent == null)
        {
            // Top level: separate the nodes with newlines (the XML declaration and DOCTYPE already end with one when indenting).
            if (wroteTop) _w.Write('\n');
            wroteTop = true;
            return;
        }
        if (parent.HasText) return;
        NewLine(depth);
    }

    // ------------------------------------------------------------------ elements

    private static string Qualified(QName n) => n.Prefix.Length > 0 ? n.Prefix + ":" + n.Local : n.Local;

    private bool IsHtmlName(QName n, string name) =>
        n.Local.Equals(name, StringComparison.OrdinalIgnoreCase) && (n.Namespace.Length == 0 || (n.Namespace == XhtmlNs && (_xhtml || (_html && (_html5 || _p.TreatXhtmlNamespaceAsHtml)))));

    private bool IsHead(QName n) => IsHtmlName(n, "head");

    private bool IsContentTypeMeta(SerEvent e, QName parent)
    {
        if (!(_html || _xhtml) || !_p.IncludeContentType || !IsHead(parent) || !IsHtmlName(e.Name, "meta")) return false;
        if (e.Attributes == null) return false;
        foreach (var (n, v) in e.Attributes)
        {
            if (n.Local.Equals("http-equiv", StringComparison.OrdinalIgnoreCase) && v.Equals("content-type", StringComparison.OrdinalIgnoreCase)) return true;
            if (_html5 && n.Namespace.Length == 0 && n.Local.Equals("charset", StringComparison.OrdinalIgnoreCase)) return true;
        }
        return false;
    }

    private void WriteMeta(bool xhtmlNamespaceHead = false)
    {
        if (_html5)
        {
            _w.Write("<meta charset=\"");
            WriteAttributeValue(_charset, false);
            _w.Write(_xhtml ? "\" />" : "\">");
            return;
        }
        string media = _p.MediaType ?? "text/html";
        _w.Write("<meta http-equiv=\"");
        WriteAttributeValue("Content-Type", false);
        _w.Write("\" content=\"");
        WriteAttributeValue(media + "; charset=" + _charset, false);
        _w.Write(_xhtml ? "\" />" : "\">");
        // Before HTML 5 a head in the XHTML namespace is not an HTML element, so the meta element added to it is not void either.
        if (_html && !_html5 && xhtmlNamespaceHead && _p.TreatXhtmlNamespaceAsHtml) _w.Write("</meta>");
    }

    private OpenElement StartElement(SerEvent e, bool nextIsEnd, bool hasText, OpenElement? parent)
    {
        var name = e.Name;
        var o = new OpenElement { Name = name, HasText = hasText, OutName = Qualified(name), DefaultNs = parent?.DefaultNs ?? "" };
        if (_text) { return o; }
        bool htmlLike = _html && (name.Namespace.Length == 0 || name.Namespace == XhtmlNs);
        bool xhtmlLike = _xhtml && (name.Namespace == XhtmlNs || (_html5 && name.Namespace.Length == 0));
        o.XhtmlLike = xhtmlLike;
        // XHTML5: an element in the XHTML namespace is written without a prefix, the namespace becomes the default namespace.
        bool strip = _html5 && IsNormalizedNs(name.Namespace) && name.Prefix.Length > 0;
        if (strip) o.OutName = name.Local;
        if (htmlLike)
        {
            // In the HTML serialization of nodes inside JSON and adaptive output (XSLT 3.0), before HTML 5 an element in the XHTML namespace is not an HTML element: an empty meta, br ... is written with an end tag.
            o.Void = (name.Namespace.Length == 0 || _html5 || !_p.TreatXhtmlNamespaceAsHtml) && (_html5 ? Html5Void : HtmlVoid).Contains(name.Local);
            o.Raw = name.Local.Equals("script", StringComparison.OrdinalIgnoreCase) || name.Local.Equals("style", StringComparison.OrdinalIgnoreCase);
        }
        else if (xhtmlLike) o.Void = (_html5 ? Html5Void : XhtmlVoid).Contains(name.Local);
        if (!_html) o.Cdata = _cdata.Contains(new QName(name.Namespace, name.Local));

        _w.Write('<'); _w.Write(o.OutName);
        if (e.Namespaces != null)
            foreach (var (p, u) in e.Namespaces)
            {
                if (_html && (p.Length == 0 && u.Length == 0)) continue;
                if (_html5)
                {
                    // Prefix normalization: the declarations of the XHTML, SVG and MathML namespaces go (an attribute that needs one gets it below); a redundant default declaration too.
                    if (p.Length > 0 && IsNormalizedNs(u)) continue;
                    if (p.Length == 0 && u == o.DefaultNs && (_xhtml || u.Length > 0)) continue;
                }
                _w.Write(p.Length == 0 ? " xmlns=\"" : " xmlns:" + p + "=\"");
                WriteAttributeValue(u, false);
                _w.Write('"');
                if (p.Length == 0) o.DefaultNs = u;
            }
        if (strip && o.DefaultNs != name.Namespace)
        {
            _w.Write(" xmlns=\"" + name.Namespace + "\"");
            o.DefaultNs = name.Namespace;
        }
        if (_html5 && e.Attributes != null)
        {
            // An attribute in the XHTML, SVG or MathML namespace keeps its prefix, so the declaration of that prefix is written on its element.
            List<string>? declared = null;
            foreach (var (an, _) in e.Attributes)
            {
                if (an.Prefix.Length == 0 || !IsNormalizedNs(an.Namespace) || (declared != null && declared.Contains(an.Prefix))) continue;
                _w.Write(" xmlns:" + an.Prefix + "=\"" + an.Namespace + "\"");
                (declared ??= []).Add(an.Prefix);
            }
        }
        if (e.Attributes != null)
            foreach (var (an, av) in e.Attributes) WriteAttribute(name, an, av, htmlLike || xhtmlLike);
        // Close the tag unless this is an empty element written in the short form.
        bool empty = nextIsEnd && !((_html || _xhtml) && _p.IncludeContentType && IsHead(name));
        o.Empty = empty;
        if (_html)
        {
            _w.Write('>');
        }
        else if (empty)
        {
            if (_xhtml && xhtmlLike) _w.Write(o.Void ? " />" : ">");
            else _w.Write("/>");
        }
        else _w.Write('>');
        return o;
    }

    private void EndElement(OpenElement o, bool wasEmpty, int depthAfter)
    {
        if (_text) return;
        if (_html)
        {
            if (!(o.Void && (o.Name.Namespace.Length == 0 || o.Name.Namespace == XhtmlNs)))
            {
                if (_indent && !o.HasText && o.HasMarkup) NewLine(depthAfter);
                _w.Write("</"); _w.Write(o.OutName); _w.Write('>');
            }
            return;
        }
        if (wasEmpty)
        {
            if (_xhtml && o.XhtmlLike && !o.Void) { _w.Write("</"); _w.Write(o.OutName); _w.Write('>'); }
            return;
        }
        if (_indent && !o.HasText && o.HasMarkup) NewLine(depthAfter);
        _w.Write("</"); _w.Write(o.OutName); _w.Write('>');
    }

    private void WriteAttribute(QName element, QName name, string value, bool htmlElement)
    {
        _w.Write(' '); _w.Write(Qualified(name));
        if (_html && htmlElement && name.Namespace.Length == 0 && BooleanAttributes.Contains(name.Local) && value.Equals(name.Local, StringComparison.OrdinalIgnoreCase))
            return;
        _w.Write("=\"");
        bool uri = (_html || _xhtml) && htmlElement && _p.EscapeUriAttributes && name.Namespace.Length == 0 && UriAttributes.Contains(element.Local + "/" + name.Local);
        if (uri) value = EscapeUri(value);
        WriteAttributeValue(value, uri);
        _w.Write('"');
    }

    private static string EscapeUri(string s)
    {
        try { s = s.Normalize(NormalizationForm.FormC); } catch (ArgumentException) { /* lone surrogate: leave as is */ }
        StringBuilder? sb = null;
        for (int i = 0; i < s.Length; i++)
        {
            char c = s[i];
            if (c >= 0x20 && c <= 0x7E) { sb?.Append(c); continue; }
            sb ??= new StringBuilder(s, 0, i, s.Length + 16);
            int cp = c;
            int len = 1;
            if (char.IsHighSurrogate(c) && i + 1 < s.Length && char.IsLowSurrogate(s[i + 1])) { cp = char.ConvertToUtf32(c, s[i + 1]); len = 2; }
            foreach (byte b in Encoding.UTF8.GetBytes(char.ConvertFromUtf32(cp))) sb.Append('%').Append(b.ToString("X2"));
            i += len - 1;
        }
        return sb?.ToString() ?? s;
    }

    // ------------------------------------------------------------------ character output

    private void WriteCharRef(int cp, bool decimalForm)
    {
        _w.Write(decimalForm ? "&#" + cp.ToString(CultureInfo.InvariantCulture) + ";" : "&#x" + cp.ToString("X", CultureInfo.InvariantCulture) + ";");
    }

    /// <summary>
    /// Splits text into runs mapped by a character map (written verbatim) and unmapped runs. Normalization applies to the unmapped
    /// runs only: character mapping happens on the original characters, and its result is never normalized.
    /// </summary>
    private IEnumerable<(string Text, bool Mapped)> Segments(string s)
    {
        if (_map == null) { yield return (Normalize(s), false); yield break; }
        var sb = new StringBuilder();
        foreach (var (cp, _) in CodePoints(s))
        {
            if (_map.TryGetValue(cp, out var m))
            {
                if (sb.Length > 0) { yield return (Normalize(sb.ToString()), false); sb.Clear(); }
                yield return (m, true);
            }
            else if (cp < 0x10000) sb.Append((char)cp);
            else sb.Append(char.ConvertFromUtf32(cp));
        }
        if (sb.Length > 0) yield return (Normalize(sb.ToString()), false);
    }

    private void WriteAttributeValue(string value, bool uriEscaped)
    {
        foreach (var (s, mapped) in uriEscaped ? new[] { (Normalize(value), false) } : Segments(value))
        {
            if (mapped) { _w.Write(s); continue; }
            for (int i = 0; i < s.Length; i++)
            {
                int cp = s[i];
                if (char.IsHighSurrogate(s[i]) && i + 1 < s.Length && char.IsLowSurrogate(s[i + 1])) { cp = char.ConvertToUtf32(s[i], s[i + 1]); i++; }
                if (_html)
                {
                    if (cp is >= 0x7F and <= 0x9F && !uriEscaped && !_html5) throw new XsltDynamicException("SERE0014", $"The character U+{cp:X4} cannot be serialized by the HTML method");
                    if (cp == '&') { _w.Write(i + 1 < s.Length && s[i + 1] == '{' ? "&" : "&amp;"); }
                    else if (cp == '"') _w.Write("&quot;");
                    else if (!_representable(cp) || (_html5 && cp is >= 0x7F and <= 0x9F && !uriEscaped)) WriteCharRef(cp, true);
                    else WriteCodePoint(cp);
                    continue;
                }
                switch (cp)
                {
                    case '&': _w.Write("&amp;"); continue;
                    case '<': _w.Write("&lt;"); continue;
                    case '>': _w.Write("&gt;"); continue;
                    case '"': _w.Write(_xhtml ? "&#34;" : "&quot;"); continue;
                    case '\t': _w.Write("&#x9;"); continue;
                    case '\n': _w.Write("&#xA;"); continue;
                    case '\r': _w.Write("&#xD;"); continue;
                }
                if (NeedsRef(cp)) WriteCharRef(cp, false);
                else WriteCodePoint(cp);
            }
        }
    }

    private bool NeedsRef(int cp) =>
        !_representable(cp) || cp is >= 0x7F and <= 0x9F || (_xml11 && (cp is >= 1 and <= 0x1F || cp == 0x2028));

    private void WriteCodePoint(int cp)
    {
        if (cp < 0x10000) _w.Write((char)cp);
        else _w.Write(char.ConvertFromUtf32(cp));
    }

    private void WriteText(SerEvent e, OpenElement? parent)
    {
        if (_text)
        {
            foreach (var (seg, mapped) in Segments(e.Value))
            {
                if (mapped) { _w.Write(seg); continue; }
                foreach (var (cp, _) in CodePoints(seg))
                {
                    if (!_representable(cp)) throw new XsltDynamicException("SERE0008", $"The character U+{cp:X4} cannot be represented in the encoding {_p.Encoding}");
                    WriteCodePoint(cp);
                }
            }
            return;
        }
        if (e.Kind == SerKind.RawText)
        {
            foreach (var (cp, _) in CodePoints(e.Value))
            {
                if (!_representable(cp)) WriteCharRef(cp, _html);
                else WriteCodePoint(cp);
            }
            return;
        }
        if (parent is { Cdata: true } && !_html) { WriteCdata(Normalize(e.Value)); return; }
        bool raw = parent is { Raw: true }; // script and style content of the HTML method is not escaped
        foreach (var (seg, mapped) in Segments(e.Value))
        {
            if (mapped) { _w.Write(seg); continue; }
            foreach (var (cp, _) in CodePoints(seg))
            {
                if (_html && cp is >= 0x7F and <= 0x9F && !_html5) throw new XsltDynamicException("SERE0014", $"The character U+{cp:X4} cannot be serialized by the HTML method");
                if (!raw)
                {
                    switch (cp)
                    {
                        case '&': _w.Write("&amp;"); continue;
                        case '<': _w.Write("&lt;"); continue;
                        case '>': _w.Write("&gt;"); continue;
                        case '\r' when !_html: _w.Write("&#xD;"); continue;
                    }
                }
                if (_html ? (!_representable(cp) || (_html5 && cp is >= 0x7F and <= 0x9F)) : NeedsRef(cp)) WriteCharRef(cp, _html);
                else WriteCodePoint(cp);
            }
        }
    }

    private void WriteCdata(string s)
    {
        bool inCdata = false;
        void Open() { if (!inCdata) { _w.Write("<![CDATA["); inCdata = true; } }
        void Close() { if (inCdata) { _w.Write("]]>"); inCdata = false; } }
        var cps = CodePoints(s).ToList();
        for (int i = 0; i < cps.Count; i++)
        {
            int cp = cps[i].Cp;
            if (!_representable(cp)) { Close(); WriteCharRef(cp, false); continue; }
            Open();
            // "]]>" must not appear inside a CDATA section: split it between the second ']' and '>'.
            if (cp == '>' && i >= 2 && cps[i - 1].Cp == ']' && cps[i - 2].Cp == ']')
            {
                _w.Write("]]><![CDATA[>");
                continue;
            }
            WriteCodePoint(cp);
        }
        Close();
    }

    private static IEnumerable<(int Cp, bool Pair)> CodePoints(string s)
    {
        for (int i = 0; i < s.Length; i++)
        {
            if (char.IsHighSurrogate(s[i]) && i + 1 < s.Length && char.IsLowSurrogate(s[i + 1]))
            {
                yield return (char.ConvertToUtf32(s[i], s[i + 1]), true);
                i++;
            }
            else yield return (s[i], false);
        }
    }

    private void WriteComment(string value)
    {
        CheckRepresentable(value, "comment");
        _w.Write("<!--"); _w.Write(value); _w.Write("-->");
    }

    private void WritePi(string target, string data)
    {
        if (_html && data.Contains('>')) throw new XsltDynamicException("SERE0015", "A processing instruction contains '>' and cannot be serialized by the HTML method");
        CheckRepresentable(data, "processing instruction");
        _w.Write("<?"); _w.Write(target);
        if (data.Length > 0) { _w.Write(' '); _w.Write(data); }
        _w.Write(_html ? ">" : "?>");
    }

    private void CheckRepresentable(string s, string what)
    {
        foreach (var (cp, _) in CodePoints(s))
            if (!_representable(cp)) throw new XsltDynamicException("SERE0008", $"A character in a {what} cannot be represented in the encoding {_p.Encoding}");
    }
}
