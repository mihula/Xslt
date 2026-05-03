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

    /// <summary>
    /// A pseudo namespace node that an instruction with <c>inherit-namespaces="no"</c> adds to the element it just started: the children of that
    /// element do not inherit its namespaces, so each child that does not declare the default namespace itself undeclares it (xmlns="").
    /// </summary>
    internal const string NoInheritMarker = "no-inherit-namespaces";

    private readonly List<(string Prefix, string Uri)> _bindings = [];
    private readonly Stack<bool> _noInherit = new();
    private bool _pendingNoInherit;
    private readonly Stack<int> _marks = new();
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
        _pendingNoInherit = false;
        _depth++;
    }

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
        if (prefix == NoInheritMarker) { _pendingNoInherit = true; return; }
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
        _noInherit.Pop();
        _bindings.RemoveRange(mark, _bindings.Count - mark);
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
        for (int i = _bindings.Count - 1; i >= 0; i--) if (_bindings[i].Prefix == prefix) return _bindings[i].Uri;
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
        for (int i = _bindings.Count - 1; i >= 0; i--)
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

    private void FlushPending()
    {
        if (!_pending) return;
        _pending = false;
        var decls = _pendingNs;
        var name = _pendingName;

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
            if (decls.Exists(d => d.Prefix == name.Prefix))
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
        decls.RemoveAll(d =>
        {
            string inherited = "";
            for (int i = _bindings.Count - 1; i >= 0; i--)
                if (_bindings[i].Prefix == d.Prefix) { inherited = _bindings[i].Uri; break; }
            return inherited == d.Uri;
        });

        // A child of an element with inherit-namespaces="no" does not inherit the default namespace of its parent.
        if (_noInherit.Count > 0 && _noInherit.Peek() && !decls.Exists(d => d.Prefix.Length == 0))
        {
            string inheritedDefault = "";
            for (int i = _bindings.Count - 1; i >= 0; i--)
                if (_bindings[i].Prefix.Length == 0) { inheritedDefault = _bindings[i].Uri; break; }
            // The default namespace the element itself needs is declared on it; any other inherited one is undeclared.
            if (inheritedDefault.Length > 0) decls.Add(("", name.Prefix.Length == 0 ? name.Namespace : ""));
        }
        _marks.Push(_bindings.Count);
        _noInherit.Push(_pendingNoInherit);
        _bindings.AddRange(decls);
        EmitStartElement(name, decls, _pendingAttrs);
    }
}
