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
internal sealed class SourceWhitespaceRules
{
    private readonly SpaceRule[] _rules;

    private SourceWhitespaceRules(SpaceRule[] rules) { _rules = rules; }

    public static SourceWhitespaceRules? Create(List<SpaceRule> rules)
    {
        if (rules.Count == 0) return null;
        // Best rule first: higher precedence, then higher priority, then later declaration.
        var sorted = rules.OrderByDescending(r => r.Precedence).ThenByDescending(r => r.Priority).ThenByDescending(r => r.Order).ToArray();
        return new SourceWhitespaceRules(sorted);
    }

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
            cc.SpaceRules.Add(new SpaceRule(ns, local, strip, d.Precedence, priority, d.Order));
        }
    }
}

/// <summary>Removes whitespace-only text nodes from a source tree according to the stylesheet's strip-space rules.</summary>
internal static class SourceStripper
{
    /// <summary>
    /// Returns the node of a stripped copy of <paramref name="node"/>'s document that corresponds to <paramref name="node"/>.
    /// (A whitespace-only text node that is itself removed maps to the node at its position.)
    /// </summary>
    public static INode Strip(XdmNode node, SourceWhitespaceRules rules)
    {
        var doc = node.Document;
        var tree = new TreeSink(doc.BaseUri);
        NodeCopier.Copy(new StripFilter(tree, rules), doc.Root, true);
        var copy = tree.Complete();

        int removedBefore = 0;
        for (int i = 1; i < node.Index; i++)
        {
            var n = doc.GetNode(i);
            if (n.Kind == NodeKind.Text && IsWhitespace(n.StringValue) && n.Parent is { Kind: NodeKind.Element } p && rules.ShouldStrip(p.Name))
                removedBefore++;
        }
        return copy.GetNode(node.Index - removedBefore);
    }

    private static bool IsWhitespace(string s)
    {
        foreach (char c in s) if (c is not (' ' or '\t' or '\r' or '\n')) return false;
        return true;
    }

    private sealed class StripFilter(IResultSink inner, SourceWhitespaceRules rules) : IResultSink
    {
        private readonly Stack<bool> _strip = new();

        public void StartElement(QName name) { _strip.Push(rules.ShouldStrip(name)); inner.StartElement(name); }
        public void Attribute(QName name, string value) => inner.Attribute(name, value);
        public void Namespace(string prefix, string uri) => inner.Namespace(prefix, uri);
        public void EndElement() { _strip.Pop(); inner.EndElement(); }
        public void Text(string value)
        {
            if (_strip.Count > 0 && _strip.Peek() && IsWhitespace(value)) return;
            inner.Text(value);
        }
        public void Comment(string value) => inner.Comment(value);
        public void ProcessingInstruction(string target, string data) => inner.ProcessingInstruction(target, data);
        public void Item(IItem item) => inner.Item(item);
    }
}
