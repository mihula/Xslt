namespace Xslt.XPath.Xdm.Nodes;

/// <summary>
/// The prolog settings that influence node construction (XQuery 3.1 sections 4.8 and 4.9). Type annotations are not supported (no schemas), so the
/// construction mode only documents the choice: both modes yield untyped nodes.
/// </summary>
/// <param name="PreserveNamespaces">copy-namespaces <c>preserve</c> (default) keeps all in-scope namespaces of a copied element; <c>no-preserve</c> keeps only the ones its name and attributes use.</param>
/// <param name="InheritNamespaces">copy-namespaces <c>inherit</c> (default) lets a child element see the in-scope namespaces of its new parent; <c>no-inherit</c> does not.</param>
/// <param name="StripTypes">construction <c>strip</c> (default) or <c>preserve</c>.</param>
internal sealed record ConstructionOptions(bool PreserveNamespaces = true, bool InheritNamespaces = true, bool StripTypes = true)
{
    public static ConstructionOptions Default { get; } = new();
}

/// <summary>
/// The node construction runtime of XQuery (XQuery 3.1 sections 3.9.1.3 and 3.9.3): builds one new tree whose top-level node is a fresh element or
/// document, from start tags, attributes and content sequences. Both computed constructors and (XQ5) direct constructors drive it.
/// <list type="bullet">
/// <item><see cref="AddContent"/> takes the value of ONE enclosed expression: adjacent atomic values become one text node (single spaces between
/// them), arrays are flattened, nodes are copied with a new identity (documents contribute their children), attribute and namespace nodes must
/// precede all other content (XQTY0024), duplicate attributes raise XQDY0025, function items XQTY0105. Atomic values of different calls are not
/// separated; literal text of a direct constructor goes through <see cref="AddText"/>.</item>
/// <item>Namespace fixup: the element name, copied and constructed attribute names and (copy-namespaces <c>preserve</c>) the in-scope namespaces of
/// copied elements get declarations as needed; an element or attribute whose prefix a namespace node of the content binds to another URI receives a generated prefix; two namespace nodes binding one prefix to different URIs raise XQDY0102.</item>
/// </list>
/// A builder produces exactly one node. Use <see cref="ForElement"/> or <see cref="ForDocument"/>, then
/// <see cref="StartElement"/> ... <see cref="EndElement"/> (an element builder: exactly one root element), then <see cref="Complete"/>. The static
/// <c>New*</c> methods build the other node kinds. Every result is the root of its own tree (document order, <c>is</c> and <c>root()</c> follow).
/// </summary>
internal sealed class ContentBuilder
{
    private const string XmlNs = "http://www.w3.org/XML/1998/namespace";
    private const string XmlnsNs = "http://www.w3.org/2000/xmlns/";

    private sealed class Frame
    {
        public QName Name;
        public readonly List<(QName Name, string Value)> Attrs = [];
        public readonly HashSet<(string Ns, string Local)> AttrKeys = [];
        public readonly Dictionary<string, string> Explicit = new(StringComparer.Ordinal);
        public IEnumerable<(string Prefix, string Uri)>? Implicit;
        public bool NoInherit;
        public Dictionary<string, string> ParentScope = [];
        public Dictionary<string, string> Scope = [];
        public bool Flushed, HasContent;
        /// <summary>Prefixes this element only got through its own element and attribute names (not declared): a direct child constructor does not inherit them.</summary>
        public HashSet<string>? NameDerived;
        public bool DirectChild;
    }

    private readonly XdmTreeBuilder _tb;
    private readonly ConstructionOptions _opt;
    private readonly bool _document;
    private readonly Stack<Frame> _frames = new();
    private static readonly Dictionary<string, string> NoScope = [];
    private bool _rootDone, _rootStarted;

    private ContentBuilder(bool document, ConstructionOptions? options, string? baseUri)
    {
        _document = document;
        _opt = options ?? ConstructionOptions.Default;
        _tb = new XdmTreeBuilder(baseUri, document ? null : new XdmTreeBuilderOptions { StandaloneRoot = true });
    }

    /// <summary>A builder whose single top-level node is an element (<paramref name="baseUri"/>: the static base URI, the base URI of the element).</summary>
    public static ContentBuilder ForElement(ConstructionOptions? options = null, string? baseUri = null) => new(false, options, baseUri);

    /// <summary>A builder whose top-level node is a document node (its content is added with <see cref="AddContent"/>).</summary>
    public static ContentBuilder ForDocument(ConstructionOptions? options = null, string? baseUri = null) => new(true, options, baseUri);

    // ------------------------------------------------------------------ element structure

    /// <summary>Starts an element. Nested starts are children (a nested element is NOT copied: it inherits like a copied child under <c>no-inherit</c>).</summary>
    public void StartElement(QName name) => StartElement(name, null);

    /// <summary>
    /// Starts an element that also has the namespace bindings <paramref name="staticNamespaces"/> in scope: the namespaces declared by the direct
    /// element constructors that lexically enclose a constructor evaluated inside an enclosed expression (XQuery 3.1 section 3.9.1.2).
    /// </summary>
    public void StartElement(QName name, IEnumerable<(string Prefix, string Uri)>? staticNamespaces) => StartElement(name, staticNamespaces, directChild: false);

    /// <summary>
    /// As above; <paramref name="directChild"/> is true for an element of a direct element constructor: it inherits the namespaces its parent declares, but not those
    /// the parent only uses in its own element and attribute names (XQuery 3.1 section 3.9.1.2, QT3 K2-NameTest-30).
    /// </summary>
    public void StartElement(QName name, IEnumerable<(string Prefix, string Uri)>? staticNamespaces, bool directChild)
    {
        if (_frames.Count == 0 && (_rootDone || _rootStarted)) throw new InvalidOperationException("An element builder produces exactly one root element");
        if (_frames.Count == 0) _rootStarted = true;
        StartCore(name, noInherit: !_opt.InheritNamespaces, implicitNs: staticNamespaces);
        if (directChild && _frames.Count > 1) _frames.Peek().DirectChild = true;
    }

    /// <summary>Declares a namespace on the element just started (direct constructor <c>xmlns</c> attribute, or a namespace node). XQDY0102 when the prefix is bound to another URI; XQTY0024 after content.</summary>
    public void AddNamespaceDeclaration(string prefix, string uri)
    {
        if (_frames.Count == 0) throw new XPathDynamicException("XPTY0004", "A document node constructor cannot contain a namespace node");
        var f = _frames.Peek();
        if (f.HasContent) throw new XPathDynamicException("XQTY0024", "A namespace node follows other content in an element constructor");
        if (f.Explicit.TryGetValue(prefix, out var old) && old != uri)
            throw new XPathDynamicException("XQDY0102", $"The namespace prefix '{prefix}' is bound to two different URIs in one element constructor");
        f.Explicit[prefix] = uri;
    }

    /// <summary>Adds an attribute to the element just started: XQDY0025 for a duplicate expanded name, XQTY0024 after content.</summary>
    public void AddAttribute(QName name, string value)
    {
        if (_frames.Count == 0) throw new XPathDynamicException("XPTY0004", "A document node constructor cannot contain an attribute node");
        var f = _frames.Peek();
        if (f.HasContent) throw new XPathDynamicException("XQTY0024", "An attribute node follows other content in an element constructor");
        AddAttributeCore(f, name, value);
    }

    private static void AddAttributeCore(Frame f, QName name, string value)
    {
        if (!f.AttrKeys.Add((name.Namespace, name.Local)))
            throw new XPathDynamicException("XQDY0025", $"Duplicate attribute {name} in an element constructor");
        f.Attrs.Add((name, IsXmlId(name) ? NormalizeXmlId(value) : value));
    }

    // xml:id is processed as an attribute of type ID: its value is whitespace-normalized (xml:id Version 1.0 section 4).
    private static bool IsXmlId(QName n) => n.Local == "id" && n.Namespace == XmlNs;
    private static string NormalizeXmlId(string v) => string.Join(' ', v.Split([' ', (char)9, (char)10, (char)13], StringSplitOptions.RemoveEmptyEntries));

    public void EndElement()
    {
        if (_frames.Count == 0) throw new InvalidOperationException("No open element");
        var f = _frames.Peek();
        if (!f.Flushed) Flush(f);
        _tb.EndElement();
        _frames.Pop();
        if (_frames.Count == 0) _rootDone = true;
    }

    /// <summary>The finished node: the element of an element builder, the document node of a document builder.</summary>
    public INode Complete()
    {
        if (_frames.Count != 0) throw new InvalidOperationException("Unclosed element");
        if (!_document && !_rootDone) throw new InvalidOperationException("No element was constructed");
        return _tb.Complete().Root;
    }

    // ------------------------------------------------------------------ content

    /// <summary>Adds literal text (no separators; empty text is dropped).</summary>
    public void AddText(string text)
    {
        if (text.Length == 0) return;
        PrepareContent();
        _tb.Text(text);
    }

    public void AddComment(string text)
    {
        PrepareContent();
        _tb.Comment(text);
    }

    public void AddProcessingInstruction(string target, string data)
    {
        PrepareContent();
        _tb.ProcessingInstruction(target, data);
    }

    /// <summary>Adds the value of one enclosed expression (see the class remarks).</summary>
    public void AddContent(ISequence content)
    {
        System.Text.StringBuilder? run = null;
        for (int i = 0; i < content.Count; i++) AddItem(content[i], ref run);
        if (run != null) AddText(run.ToString());
    }

    private void AddItem(IItem item, ref System.Text.StringBuilder? run)
    {
        if (item is XdmArray) StackGuard.Check();
        switch (item)
        {
            case IAtomicValue a:
                if (run == null) run = new System.Text.StringBuilder(); else run.Append(' ');
                run.Append(a.StringValue);
                return;
            case XdmArray arr:
                foreach (var member in arr.Members)
                    for (int i = 0; i < member.Count; i++) AddItem(member[i], ref run);
                return;
            case INode n:
                if (run != null) { AddText(run.ToString()); run = null; }
                AddNode(n);
                return;
            default:
                throw new XPathDynamicException("XQTY0105", "A function item cannot be part of the content of a constructed node");
        }
    }

    private void AddNode(INode n)
    {
        switch (n.Kind)
        {
            case NodeKind.Document:
                foreach (var c in n.Children) AddNode(c);
                break;
            case NodeKind.Element: CopyElement(n, top: true); break;
            case NodeKind.Attribute: AddAttribute(n.Name, n.StringValue); break;
            case NodeKind.Namespace:
                // the xml prefix is implicitly bound on every element: it needs no declaration
                if (n.Name.Local == "xml") { if (_frames.Count == 0) AddNamespaceDeclaration("xml", n.StringValue); else if (_frames.Peek().HasContent) throw new XPathDynamicException("XQTY0024", "A namespace node follows other content in an element constructor"); }
                else AddNamespaceDeclaration(n.Name.Local, n.StringValue);
                break;
            case NodeKind.Text: AddText(n.StringValue); break;
            case NodeKind.Comment: AddComment(n.StringValue); break;
            case NodeKind.ProcessingInstruction: AddProcessingInstruction(n.Name.Local, n.StringValue); break;
        }
    }

    private void CopyElement(INode e, bool top)
    {
        PrepareContent();
        IEnumerable<(string, string)>? implicitNs = null;
        if (_opt.PreserveNamespaces && e is XdmNode xn)
            implicitNs = xn.InScopeNamespaces().Where(ns => ns.prefix != "xml").ToList();
        StartCore(e.Name, noInherit: top ? !_opt.InheritNamespaces : e is XdmNode { IsNoInheritRoot: true }, implicitNs);   // a nested element keeps the no-inherit mark it was constructed with
        var f = _frames.Peek();
        foreach (var a in e.Attributes) AddAttributeCore(f, a.Name, a.StringValue);
        foreach (var c in e.Children)
        {
            if (c.Kind == NodeKind.Element) CopyElement(c, top: false);
            else AddNode(c);
        }
        EndElement();
    }

    /// <summary>Flushes the enclosing start tag and records that non-attribute content exists.</summary>
    private void PrepareContent()
    {
        if (_frames.Count == 0) return;
        var f = _frames.Peek();
        if (!f.Flushed) Flush(f);
        f.HasContent = true;
    }

    // ------------------------------------------------------------------ start tag, namespace fixup

    private void StartCore(QName name, bool noInherit, IEnumerable<(string, string)>? implicitNs)
    {
        if (_frames.Count > 0)
        {
            var parent = _frames.Peek();
            if (!parent.Flushed) Flush(parent);
            parent.HasContent = true;
        }
        var f = new Frame { Name = name, Implicit = implicitNs };
        if (_frames.Count > 0)
        {
            f.ParentScope = _frames.Peek().Scope;
            f.NoInherit = noInherit;
        }
        _frames.Push(f);
    }

    private static bool IsXmlns(string prefix) => prefix == "xmlns";

    private void Flush(Frame f)
    {
        f.Flushed = true;
        var scope = f.NoInherit ? new Dictionary<string, string>(StringComparer.Ordinal) : new Dictionary<string, string>(f.ParentScope, StringComparer.Ordinal);
        var decls = new List<(string Prefix, string Uri)>();
        // a direct child does not see the bindings its parent has only by the parent's own names
        Dictionary<string, string>? hiddenBase = null;
        if (f.DirectChild && !f.NoInherit && _frames.Count > 1)
        {
            Frame? parent = null;
            int depth = 0;
            foreach (var fr in _frames) { if (depth++ == 1) { parent = fr; break; } }
            if (parent?.NameDerived is { Count: > 0 } nd)
                foreach (var p in nd)
                    if (scope.TryGetValue(p, out var pu)) { (hiddenBase ??= [])[p] = pu; scope.Remove(p); }
        }
        bool nameDerivedPhase = false;

        void Declare(string prefix, string uri)
        {
            if (hiddenBase != null && uri.Length > 0 && hiddenBase.TryGetValue(prefix, out var hu) && hu == uri)
            {
                // the child itself needs the binding the parent only used: it is in scope for the child without a new declaration
                hiddenBase.Remove(prefix);
                scope[prefix] = uri;
                if (nameDerivedPhase) (f.NameDerived ??= []).Add(prefix);
                return;
            }
            if (nameDerivedPhase && uri.Length > 0) (f.NameDerived ??= []).Add(prefix);
            for (int i = 0; i < decls.Count; i++)
                if (decls[i].Prefix == prefix) { decls[i] = (prefix, uri); goto set; }
            decls.Add((prefix, uri));
        set:
            if (uri.Length == 0) scope.Remove(prefix); else scope[prefix] = uri;
        }

        // explicit declarations (direct constructor xmlns attributes, namespace nodes of the content)
        foreach (var (p, u) in f.Explicit)
        {
            if (u.Length == 0 && p.Length == 0) { if (scope.ContainsKey("")) Declare("", ""); continue; }
            if (!scope.TryGetValue(p, out var cur) || cur != u) Declare(p, u);
        }
        // namespaces of a copied element (copy-namespaces preserve)
        if (f.Implicit != null)
            foreach (var (p, u) in f.Implicit)
            {
                if (f.Explicit.ContainsKey(p)) continue;
                if (!scope.TryGetValue(p, out var cur) || cur != u) Declare(p, u);
            }

        nameDerivedPhase = true;
        // the element name
        var name = f.Name;
        if (name.Namespace.Length == 0)
        {
            if (scope.TryGetValue("", out var dflt) && dflt.Length > 0)
            {
                if (f.Explicit.TryGetValue("", out var ex) && ex.Length > 0)
                    throw new XPathDynamicException("XQDY0102", $"The element {name} is in no namespace but the content declares a default namespace");
                Declare("", "");
            }
        }
        else if (name.Namespace == XmlNs) name = new QName(XmlNs, name.Local, "xml");
        else
        {
            string p = name.Prefix;
            if (!scope.TryGetValue(p, out var cur) || cur != name.Namespace)
            {
                if (f.Explicit.TryGetValue(p, out var ex) && ex != name.Namespace)
                {
                    // a namespace node of the content binds the element's prefix to another URI: the element gets another prefix
                    string? chosen = null;
                    foreach (var kv in scope)
                        if (kv.Key.Length > 0 && kv.Value == name.Namespace) { chosen = kv.Key; break; }
                    if (chosen == null)
                    {
                        for (int n = 1; ; n++)
                            if (!scope.ContainsKey("ns" + n)) { chosen = "ns" + n; break; }
                        Declare(chosen, name.Namespace);
                    }
                    name = new QName(name.Namespace, name.Local, chosen);
                }
                else Declare(p, name.Namespace);
            }
        }

        // attribute names that carry a namespace
        var attrs = new List<(QName Name, string Value)>(f.Attrs.Count);
        foreach (var (an, value) in f.Attrs)
        {
            if (an.Namespace.Length == 0) { attrs.Add((an, value)); continue; }
            if (an.Namespace == XmlNs) { attrs.Add((new QName(XmlNs, an.Local, "xml"), value)); continue; }
            string prefix = an.Prefix;
            if (prefix.Length > 0 && scope.TryGetValue(prefix, out var bound) && bound == an.Namespace) { attrs.Add((an, value)); continue; }
            string? chosen = null;
            foreach (var kv in scope)
                if (kv.Key.Length > 0 && kv.Value == an.Namespace) { chosen = kv.Key; break; }
            if (chosen == null)
            {
                if (prefix.Length > 0 && !scope.ContainsKey(prefix)) chosen = prefix;
                else
                {
                    for (int n = 1; ; n++)
                        if (!scope.ContainsKey("ns" + n)) { chosen = "ns" + n; break; }
                }
                Declare(chosen, an.Namespace);
            }
            attrs.Add((new QName(an.Namespace, an.Local, chosen), value));
        }

        f.Scope = scope;
        _tb.StartElement(name);
        if (f.NoInherit) _tb.NoInheritNamespaces();
        if (hiddenBase is { Count: > 0 }) _tb.HideNamespaces([.. hiddenBase.Keys]);
        foreach (var (p, u) in decls) _tb.Namespace(p, u);
        foreach (var (an, value) in attrs) _tb.Attribute(an, value);
    }

    // ------------------------------------------------------------------ free-standing nodes

    private static XdmTreeBuilder Standalone(string? baseUri = null) => new(baseUri, new XdmTreeBuilderOptions { StandaloneRoot = true });

    /// <summary>A parentless attribute node.</summary>
    public static INode NewAttribute(QName name, string value)
    {
        var b = Standalone();
        if (name.Namespace == XmlNs) name = new QName(XmlNs, name.Local, "xml");
        else if (name.Namespace.Length > 0 && name.Prefix.Length == 0) name = new QName(name.Namespace, name.Local, "ns1");   // a prefix is generated
        b.Attribute(name, IsXmlId(name) ? NormalizeXmlId(value) : value);
        return b.Complete().Root;
    }

    /// <summary>A parentless text node (the value may be empty).</summary>
    public static INode NewText(string value)
    {
        var b = Standalone();
        b.FreeText(value);
        return b.Complete().Root;
    }

    public static INode NewComment(string value)
    {
        var b = Standalone();
        b.Comment(value);
        return b.Complete().Root;
    }

    public static INode NewProcessingInstruction(string target, string data)
    {
        var b = Standalone();
        b.ProcessingInstruction(target, data);
        return b.Complete().Root;
    }

    /// <summary>A parentless namespace node (prefix "" = the default namespace; the URI must not be empty).</summary>
    public static INode NewNamespace(string prefix, string uri) => NamespaceNode.CreateParentless(prefix, uri);

    /// <summary>The atomized string of a content sequence as used by attribute, text, comment and processing-instruction constructors: items atomized (arrays flattened), joined with single spaces.</summary>
    public static string JoinAtomized(ISequence content)
    {
        if (content.Count == 0) return "";
        var vals = Atomics.Atomize(content);
        if (vals.Length == 1) return vals[0].StringValue;
        return string.Join(' ', vals.Select(static v => v.StringValue));
    }

    /// <summary>Checks the name of a constructed element (XQDY0096: reserved prefix or namespace).</summary>
    public static void CheckElementName(QName name)
    {
        if (IsXmlns(name.Prefix) || name.Namespace == XmlnsNs || ReservedXml(name))
            throw new XPathDynamicException("XQDY0096", $"The name {name} of a constructed element uses a reserved prefix or namespace");
    }

    /// <summary>Checks the name of a constructed attribute (XQDY0044).</summary>
    public static void CheckAttributeName(QName name)
    {
        if (IsXmlns(name.Prefix) || (name.Prefix.Length == 0 && name.Local == "xmlns") || name.Namespace == XmlnsNs || ReservedXml(name))
            throw new XPathDynamicException("XQDY0044", $"The name {name} of a constructed attribute uses a reserved prefix or namespace");
    }

    private static bool ReservedXml(QName n) =>
        (n.Prefix == "xml" && n.Namespace != XmlNs) || (n.Prefix.Length > 0 && n.Prefix != "xml" && n.Namespace == XmlNs);
}
