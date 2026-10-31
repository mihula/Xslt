using Xslt.XPath.Xdm;

namespace Xslt.Transform.Output;

/// <summary>
/// Shared logic of the content-constructing sinks: buffers the start tag until its attributes and namespaces are complete,
/// removes duplicate attributes (last one wins), performs namespace fixup (every prefix used by an element or attribute name
/// is bound, redundant declarations are dropped) and implements the atomic-value separator rule.
/// </summary>
internal abstract class FixupSink : IResultSink
{
    private const string XmlNs = "http://www.w3.org/XML/1998/namespace";

    private readonly List<(string Prefix, string Uri)> _bindings = [];
    private readonly Stack<int> _marks = new();
    // inherit-namespaces="no" (S8b): bindings below _floor belong to ancestors whose namespaces the current element does not inherit.
    private int _floor;
    private readonly Stack<int> _floors = new();
    private readonly Stack<bool> _childNoInherit = new();
    private bool _pendingChildNoInherit;
    private bool _pending;
    private QName _pendingName;
    private readonly List<(string Prefix, string Uri)> _pendingNs = [];
    private readonly List<(QName Name, string Value)> _pendingAttrs = [];
    private int _depth;
    private bool _lastWasAtomic;

    /// <summary>Number of currently open elements.</summary>
    protected int Depth => _depth;

    protected abstract void EmitStartElement(QName name, IReadOnlyList<(string Prefix, string Uri)> namespaces, IReadOnlyList<(QName Name, string Value)> attributes);
    protected abstract void EmitEndElement();
    protected abstract void EmitText(string value);
    protected abstract void EmitComment(string value);
    protected abstract void EmitProcessingInstruction(string target, string data);

    public void StartElement(QName name)
    {
        FlushPending();
        _lastWasAtomic = false;
        _pending = true;
        _pendingName = name;
        _pendingNs.Clear();
        _pendingAttrs.Clear();
        _pendingChildNoInherit = false;
        _depth++;
    }

    /// <summary>The element being constructed does not pass its namespaces (nor those of its ancestors) on to its child elements.</summary>
    public void NoInheritNamespaces() { if (_pending) _pendingChildNoInherit = true; }

    /// <summary>Called right after <see cref="EmitStartElement"/> for an element that does not inherit the namespaces of its parent.</summary>
    protected virtual void EmitNoInheritNamespaces() { }

    public void Attribute(QName name, string value)
    {
        if (!_pending) throw NotAllowed("an attribute");
        for (int i = 0; i < _pendingAttrs.Count; i++)
        {
            if (_pendingAttrs[i].Name == name) { _pendingAttrs[i] = (name, value); return; }
        }
        _pendingAttrs.Add((name, value));
    }

    public void Namespace(string prefix, string uri)
    {
        if (!_pending) throw NotAllowed("a namespace node");
        if (prefix.Length == 0 && uri.Length > 0 && _pendingName.Namespace.Length == 0)
            throw new XsltDynamicException("XTDE0440", "A default namespace node cannot be added to an element in no namespace");
        for (int i = 0; i < _pendingNs.Count; i++)
        {
            if (_pendingNs[i].Prefix != prefix) continue;
            if (_pendingNs[i].Uri != uri)
                throw new XsltDynamicException("XTDE0430", $"Conflicting namespace nodes for prefix '{prefix}'");
            return;
        }
        _pendingNs.Add((prefix, uri));
    }

    public void EndElement()
    {
        FlushPending();
        if (_depth == 0) throw new InvalidOperationException("EndElement without an open element");
        _depth--;
        int mark = _marks.Pop();
        _bindings.RemoveRange(mark, _bindings.Count - mark);
        _floor = _floors.Pop();
        _childNoInherit.Pop();
        _lastWasAtomic = false;
        EmitEndElement();
    }

    public void Text(string value)
    {
        // A zero-length text node separates the atomic values around it (the space rule applies before such nodes are dropped).
        _lastWasAtomic = false;
        if (value.Length == 0) return;
        FlushPending();
        EmitText(value);
    }

    public void RawText(string value)
    {
        _lastWasAtomic = false;
        if (value.Length == 0) return;
        FlushPending();
        EmitRawText(value);
    }

    /// <summary>Text with output escaping disabled; sinks that do not track the property write it as ordinary text.</summary>
    protected virtual void EmitRawText(string value) => EmitText(value);

    public void Comment(string value)
    {
        FlushPending();
        _lastWasAtomic = false;
        EmitComment(value);
    }

    public void ProcessingInstruction(string target, string data)
    {
        FlushPending();
        _lastWasAtomic = false;
        EmitProcessingInstruction(target, data);
    }

    public void Item(IItem item)
    {
        if (item is XdmFunctionItem)
        {
            foreach (var x in Maps.ItemRules.Flatten(item)) { if (x is XdmFunctionItem) throw Maps.ItemRules.NotInTree(x); Item(x); }
            return;
        }
        if (item is INode node)
        {
            switch (node.Kind)
            {
                case NodeKind.Attribute: Attribute(node.Name, node.StringValue); break;
                case NodeKind.Namespace: Namespace(node.Name.Local, node.StringValue); break;
                case NodeKind.Text when RawTextNodes.IsMarked(node): RawText(node.StringValue); break;
                default: NodeCopier.Copy(this, node, true); break;
            }
            _lastWasAtomic = false;
            return;
        }
        FlushPending();
        if (_lastWasAtomic) EmitText(" ");
        string s = item.StringValue;
        if (s.Length > 0) EmitText(s);
        _lastWasAtomic = true;
    }

    private XsltDynamicException NotAllowed(string what) =>
        _depth == 0
            ? new XsltDynamicException("XTDE0420", $"Cannot add {what} to a document node")
            : new XsltDynamicException("XTDE0410", $"Cannot add {what} after children have been added to the element");

    private string? InScope(string prefix, List<(string Prefix, string Uri)> decls)
    {
        for (int i = decls.Count - 1; i >= 0; i--) if (decls[i].Prefix == prefix) return decls[i].Uri;
        for (int i = _bindings.Count - 1; i >= _floor; i--) if (_bindings[i].Prefix == prefix) return _bindings[i].Uri;
        return prefix == "xml" ? XmlNs : null;
    }

    private static void SetDecl(List<(string Prefix, string Uri)> decls, string prefix, string uri)
    {
        for (int i = 0; i < decls.Count; i++)
        {
            if (decls[i].Prefix == prefix) { decls[i] = (prefix, uri); return; }
        }
        decls.Add((prefix, uri));
    }

    private string PrefixFor(string ns, string preferred, List<(string Prefix, string Uri)> decls, bool derive = false, int first = 0)
    {
        if (ns == XmlNs) return "xml";
        if (preferred.Length > 0 && InScope(preferred, decls) == ns) return preferred;
        // The prefix requested by the name is kept whenever it is free: the stylesheet asked for that declaration.
        if (preferred.Length > 0 && InScope(preferred, decls) == null) { SetDecl(decls, preferred, ns); return preferred; }
        for (int i = decls.Count - 1; i >= 0; i--)
            if (decls[i].Prefix.Length > 0 && decls[i].Uri == ns && InScope(decls[i].Prefix, decls) == ns) return decls[i].Prefix;
        for (int i = _bindings.Count - 1; i >= _floor; i--)
            if (_bindings[i].Prefix.Length > 0 && _bindings[i].Uri == ns && InScope(_bindings[i].Prefix, decls) == ns) return _bindings[i].Prefix;
        string p = preferred;
        if (p.Length == 0 || InScope(p, decls) != null)
        {
            // Generated prefixes are ns0, ns1, ...; a conflicting element prefix p becomes p_0, p_1, ... (the first one not in scope).
            int n = derive && preferred.Length > 0 ? first : 0;
            string stem = derive && preferred.Length > 0 ? preferred + "_" : "ns";
            do { p = stem + n++; } while (InScope(p, decls) != null);
        }
        SetDecl(decls, p, ns);
        return p;
    }

    // Loops instead of Exists/RemoveAll with lambdas: the closures allocated a display class and a delegate for every element start (perf track item 4).
    private static bool HasPrefix(List<(string Prefix, string Uri)> decls, string prefix)
    {
        for (int i = 0; i < decls.Count; i++) if (decls[i].Prefix == prefix) return true;
        return false;
    }

    /// <summary>Removes the declarations that bind a prefix to the URI it already has in scope from the parent.</summary>
    private void DropInherited(List<(string Prefix, string Uri)> decls)
    {
        int w = 0;
        for (int r = 0; r < decls.Count; r++)
        {
            var d = decls[r];
            string inherited = "";
            for (int i = _bindings.Count - 1; i >= _floor; i--)
                if (_bindings[i].Prefix == d.Prefix) { inherited = _bindings[i].Uri; break; }
            if (inherited != d.Uri) decls[w++] = d;
        }
        if (w < decls.Count) decls.RemoveRange(w, decls.Count - w);
    }
    private void FlushPending()
    {
        if (!_pending) return;
        _pending = false;
        var decls = _pendingNs;
        var name = _pendingName;
        bool noInherit = _childNoInherit.Count > 0 && _childNoInherit.Peek();
        int outerFloor = _floor;
        if (noInherit) _floor = _bindings.Count;

        // Element name.
        if (name.Namespace.Length == 0)
        {
            if (name.Prefix.Length != 0) name = new QName("", name.Local);
            string? def = InScope("", decls);
            if (!string.IsNullOrEmpty(def)) SetDecl(decls, "", "");
        }
        else if (name.Prefix != "xml" && InScope(name.Prefix, decls) != name.Namespace)
        {
            // A namespace node of this very element that binds the prefix to another URI wins: the element gets another prefix.
            if (HasPrefix(decls, name.Prefix))
                name = new QName(name.Namespace, name.Local, PrefixFor(name.Namespace, name.Prefix, decls, true));
            else SetDecl(decls, name.Prefix, name.Namespace);
        }

        // Attribute names.
        for (int i = 0; i < _pendingAttrs.Count; i++)
        {
            var (an, av) = _pendingAttrs[i];
            if (an.Namespace.Length == 0)
            {
                if (an.Prefix.Length != 0) _pendingAttrs[i] = (new QName("", an.Local), av);
                continue;
            }
            string p = PrefixFor(an.Namespace, an.Prefix, decls, true, 1);
            if (p != an.Prefix) _pendingAttrs[i] = (new QName(an.Namespace, an.Local, p), av);
        }

        // Drop declarations that are already in scope from the parent.
        DropInherited(decls);

        _marks.Push(_bindings.Count);
        _floors.Push(outerFloor);
        _childNoInherit.Push(_pendingChildNoInherit);
        _bindings.AddRange(decls);
        EmitStartElement(name, decls, _pendingAttrs);
        if (noInherit) EmitNoInheritNamespaces();
    }
}
