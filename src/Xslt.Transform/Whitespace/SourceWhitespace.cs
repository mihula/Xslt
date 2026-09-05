using System.Xml.Linq;
using Xslt.Transform.Compilation;
using Xslt.Transform.Output;
using Xslt.XPath.Xdm;
using Xslt.XPath.Xdm.Nodes;

namespace Xslt.Transform.Whitespace;

/// <summary>One name test of xsl:strip-space / xsl:preserve-space.</summary>
internal sealed record SpaceRule(string? Namespace, string? Local, bool Strip, int Precedence, double Priority, int Order)
{
    public bool Matches(QName name) =>
        (Namespace == null || name.Namespace == Namespace) && (Local == null || name.Local == Local);
}

/// <summary>The whitespace rules for source documents; null in the model when the stylesheet declares none.</summary>
internal sealed partial class SourceWhitespaceRules
{
    private readonly SpaceRule[] _rules;

    private SourceWhitespaceRules(SpaceRule[] rules) { _rules = rules; }

    public static SourceWhitespaceRules? Create(List<SpaceRule> rules, bool strictConflicts = false)
    {
        if (rules.Count == 0) return null;
        if (strictConflicts) CheckConflicts(rules);
        // Best rule first: higher precedence, then higher priority, then later declaration.
        var sorted = rules.OrderByDescending(r => r.Precedence).ThenByDescending(r => r.Priority).ThenByDescending(r => r.Order).ToArray();
        return new SourceWhitespaceRules(sorted);
    }

    /// <summary>T3: every rule strips whitespace-only text under every element (<c>xsl:strip-space elements="*"</c> and nothing else), which the streaming cursor does with one option.</summary>
    public bool StripsEverywhere => _rules.All(r => r.Strip && r.Namespace == null && r.Local == null);

    public bool ShouldStrip(QName elementName)
    {
        foreach (var r in _rules) if (r.Matches(elementName)) return r.Strip;
        return false;
    }

    /// <summary>Handler for xsl:strip-space and xsl:preserve-space.</summary>
    public static void CompileDeclaration(CompileContext cc, Declaration d, Scope scope)
    {
        var el = d.Element;
        bool strip = el.Name.LocalName == "strip-space";
        string elements = CompileContext.RequiredAttr(el, "elements");
        foreach (var tok in elements.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
        {
            string? ns, local;
            double priority;
            if (tok.StartsWith("Q{", StringComparison.Ordinal))
            {
                // EQName: Q{uri}local or Q{uri}*
                int close = tok.IndexOf('}');
                if (close < 0) throw new XsltStaticException("XTSE0020", $"'{tok}' is not a valid name test");
                ns = tok[2..close];
                string rest = tok[(close + 1)..];
                if (rest == "*") { local = null; priority = -0.25; }
                else if (XsltNs.IsNCName(rest)) { local = rest; priority = 0; }
                else throw new XsltStaticException("XTSE0020", $"'{tok}' is not a valid name test");
            }
            else if (tok == "*") { ns = null; local = null; priority = -0.5; }
            else if (tok.StartsWith("*:", StringComparison.Ordinal)) { ns = null; local = tok[2..]; priority = -0.25; }
            else if (tok.EndsWith(":*", StringComparison.Ordinal))
            {
                string prefix = tok[..^2];
                if (!scope.Ns.Namespaces.TryGetValue(prefix, out var uri))
                    throw new XsltStaticException("XTSE0280", $"The prefix '{prefix}' is not declared");
                ns = uri; local = null; priority = -0.25;
            }
            else
            {
                var q = scope.ResolveQName(tok, false, el);
                bool unprefixed = !tok.Contains(':');
                ns = unprefixed ? scope.Ns.XPathDefaultNamespace : q.Namespace;
                local = q.Local; priority = 0;
            }
            if (cc.Options.ProcessorVersion == XsltProcessorVersion.Xslt30
                && cc.SpaceRules.Any(r => r.Precedence == d.Precedence && r.Strip != strip && r.Namespace == ns && r.Local == local))
                throw new XsltStaticException("XTSE0270", $"The name test '{tok}' appears in both xsl:strip-space and xsl:preserve-space with the same import precedence");
            cc.SpaceRules.Add(new SpaceRule(ns, local, strip, d.Precedence, priority, d.Order));
        }
    }
}

/// <summary>Removes whitespace-only text nodes from a source tree according to the stylesheet's strip-space rules.</summary>
internal static class SourceStripper
{
    /// <summary>
    /// Returns the node of a stripped copy of <paramref name="node"/>'s document that corresponds to <paramref name="node"/>.
    /// Null when the node is a whitespace-only text node that is itself stripped.
    /// </summary>
    public static INode? Strip(XdmNode node, SourceWhitespaceRules rules)
    {
        var doc = node.Document;
        // A whitespace-only text node that is itself stripped no longer exists: there is nothing to map it to.
        if (node.Kind == NodeKind.Text && IsWhitespace(node.StringValue) && node.Parent is { Kind: NodeKind.Element } owner
            && Stripped(owner, rules))
            return null;
        // SC9: the annotations of a validated source survive the removal of whitespace (the copy keeps them when the source has any).
        bool annotated = doc.HasTypeAnnotations;
        var tree = annotated ? AnnotationFactory.NewTree(doc.BaseUri, false) : new TreeSink(doc.BaseUri);
        NodeCopier.Copy(new StripFilter(tree, rules), doc.Root, true, annotated);
        var copy = tree.Complete();

        int removedBefore = 0;
        for (int i = 1; i < node.Index; i++)
        {
            var n = doc.GetNode(i);
            if (n.Kind == NodeKind.Text && IsWhitespace(n.StringValue) && n.Parent is { Kind: NodeKind.Element } p && Stripped(p, rules))
                removedBefore++;
        }
        return copy.GetNode(node.Index - removedBefore);
    }

    /// <summary>The rules say strip (and no xml:space="preserve"), or the element has a schema type with element-only content (its whitespace text is never significant, whatever xsl:preserve-space says: SC11b).</summary>
    private static bool Stripped(INode owner, SourceWhitespaceRules rules)
    {
        var type = (owner as XdmNode)?.TypeAnnotation;
        if (type != null)
        {
            if (type.ContentKind == Xslt.XPath.Schema.ComplexContentKind.ElementOnly) return true;
            if (IsSimpleContent(type)) return false;   // the whitespace of a simple-content element is its value (W3C strip-space-008)
        }
        return rules.ShouldStrip(owner.Name) && !PreservedBySpaceAttribute(owner);
    }

    private static bool IsSimpleContent(Xslt.XPath.Schema.ISchemaType t) =>
        t.Kind == Xslt.XPath.Schema.SchemaTypeKind.Simple || t.ContentKind == Xslt.XPath.Schema.ComplexContentKind.Simple;

    private static bool IsWhitespace(string s)
    {
        foreach (char c in s) if (c is not (' ' or '\t' or '\r' or '\n')) return false;
        return true;
    }

    private const string XmlNamespace = "http://www.w3.org/XML/1998/namespace";

    /// <summary>True if the nearest <c>xml:space</c> attribute on the element or its ancestors says "preserve" (whitespace is then kept whatever the rules say).</summary>
    private static bool PreservedBySpaceAttribute(INode element)
    {
        for (INode? e = element; e is { Kind: NodeKind.Element }; e = e.Parent)
            foreach (var a in e.Attributes)
                if (a.Name.Local == "space" && a.Name.Namespace == XmlNamespace) return a.StringValue.Trim() == "preserve";
        return false;
    }

    private sealed class StripFilter(IResultSink inner, SourceWhitespaceRules rules) : IResultSink
    {
        public void ElementType(Xslt.XPath.Schema.ISchemaType type, bool nilled)
        {
            if (_strip.Count > 0)
            {
                if (type.ContentKind == Xslt.XPath.Schema.ComplexContentKind.ElementOnly) { _strip.Pop(); _strip.Push((true, false)); }
                else if (IsSimpleContent(type)) { var top = _strip.Pop(); _strip.Push((false, top.Preserve)); }
            }
            inner.ElementType(type, nilled);
        }
        public void TypedAttribute(QName name, string value, Xslt.XPath.Schema.ISchemaType type) => inner.TypedAttribute(name, value, type);
        // Per open element: whitespace-only text is dropped (the rules say strip and no xml:space="preserve" is in scope).
        private readonly Stack<(bool Strip, bool Preserve)> _strip = new();

        public void StartElement(QName name)
        {
            bool inheritedPreserve = _strip.Count > 0 && _strip.Peek().Preserve;
            _strip.Push((rules.ShouldStrip(name), inheritedPreserve));
            inner.StartElement(name);
        }

        public void Attribute(QName name, string value)
        {
            if (name.Local == "space" && name.Namespace == XmlNamespace && _strip.Count > 0)
            {
                var top = _strip.Pop();
                _strip.Push((top.Strip, value.Trim() == "preserve"));
            }
            inner.Attribute(name, value);
        }

        public void Namespace(string prefix, string uri) => inner.Namespace(prefix, uri);
        public void NoInheritNamespaces() => inner.NoInheritNamespaces();
        public void EndElement() { _strip.Pop(); inner.EndElement(); }
        public void Text(string value)
        {
            if (_strip.Count > 0 && _strip.Peek() is { Strip: true, Preserve: false } && IsWhitespace(value)) return;
            inner.Text(value);
        }
        public void Comment(string value) => inner.Comment(value);
        public void ProcessingInstruction(string target, string data) => inner.ProcessingInstruction(target, data);
        public void Item(IItem item) => inner.Item(item);
    }
}
