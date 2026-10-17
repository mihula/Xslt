using System.Xml.Linq;
using Xslt.Transform.Compilation;

namespace Xslt.Transform.Static;

// Work package S3: its static checks that depend only on the element itself (xsl:iterate, xsl:try, xsl:on-empty, xsl:fork, xsl:message).
// Called for every XSLT element after the shared checks (StylesheetValidator.ExtraChecks); see docs/xslt3-plan.md, decision 4.
internal sealed partial class StylesheetValidator
{
    private static readonly XName Iterate = XsltNs.Xsl + "iterate";

    private static bool Significant(XNode n) =>
        !(n is XText t && string.IsNullOrWhiteSpace(t.Value)) && !(n is XElement e && e.Name == XsltNs.Xsl + "fallback");

    private void CheckS3(XElement el, ElementSpec spec)
    {
        if (el.Name.Namespace != XsltNs.Xsl) return;
        switch (el.Name.LocalName)
        {
            case "iterate": CheckIterate(el); break;
            case "on-completion":
                if (el.Attribute("select") != null && el.Nodes().Any(Significant)) throw Err("XTSE3125", "xsl:on-completion has both a select attribute and content");
                break;
            case "break":
                if (el.Attribute("select") != null && el.Nodes().Any(Significant)) throw Err("XTSE3125", "xsl:break has both a select attribute and content");
                CheckInsideIterate(el);
                break;
            case "next-iteration": CheckNextIteration(el); break;
            case "try": CheckTry(el); break;
            case "catch":
                if (el.Attribute("select") != null && el.Nodes().Any(Significant)) throw Err("XTSE3150", "xsl:catch has both a select attribute and content");
                break;
            case "on-empty":
            case "on-non-empty":
                if (el.Attribute("select") != null && el.Nodes().Any(Significant)) throw Err("XTSE3185", $"xsl:{el.Name.LocalName} has both a select attribute and content");
                if (el.Name.LocalName == "on-empty" && el.NodesAfterSelf().Any(Significant))
                    throw Err("XTSE0010", "xsl:on-empty must be the last instruction of its sequence constructor");
                break;
            case "fork": CheckFork(el); break;
            case "sequence":
            {
                bool v30 = cc.Options.ProcessorVersion == XsltProcessorVersion.Xslt30;
                bool content = el.Nodes().Any(Significant);
                if (!v30 && content) throw Err("XTSE0010", "xsl:sequence may contain only xsl:fallback");
                if (el.Attribute("select") != null && content) throw Err("XTSE3185", "xsl:sequence has both a select attribute and content");
                if (!v30 && el.Attribute("select") == null) throw Err("XTSE0010", "xsl:sequence requires the attribute 'select'");
                break;
            }
            case "element":
                if (el.Attribute("inherit-namespaces") is { } inh && !(cc.Options.ProcessorVersion == XsltProcessorVersion.Xslt30
                        ? inh.Value.Trim() is "yes" or "no" or "true" or "false" or "1" or "0" : inh.Value.Trim() is "yes" or "no"))
                    throw Err("XTSE0020", $"The value '{inh.Value}' of the attribute inherit-namespaces on xsl:element is not allowed");
                break;
            case "message":
                if (el.Attribute("terminate") is { } t && !t.Value.Contains('{')
                    && !(cc.Options.ProcessorVersion == XsltProcessorVersion.Xslt30 ? t.Value.Trim() is "yes" or "no" or "true" or "false" or "1" or "0" : t.Value.Trim() is "yes" or "no"))
                    throw Err("XTSE0020", $"The value '{t.Value}' of the attribute terminate on xsl:message is not allowed");
                break;
        }
    }

    /// <summary>The position of xsl:param and xsl:on-completion is a content-model error (XTSE0010): reported before the attributes of the parameters are looked at.</summary>
    private static void CheckIterateOrder(List<XNode> nodes)
    {
        int k = 0;
        while (k < nodes.Count && IsXsl(nodes[k], "param")) k++;
        if (k < nodes.Count && IsXsl(nodes[k], "on-completion")) k++;
        if (nodes.Skip(k).Any(n => IsXsl(n, "param") || IsXsl(n, "on-completion")))
            throw Err("XTSE0010", "xsl:param and xsl:on-completion must come first in xsl:iterate (parameters before on-completion before the body)");
    }

    private void CheckIterate(XElement el)
    {
        ApplyUseWhen(el);
        var nodes = DropBlankTextBefore(el.Nodes().ToList(), "param");
        int i = 0;
        CheckIterateOrder(nodes);
        var seen = new HashSet<string>();
        while (i < nodes.Count && IsXsl(nodes[i], "param"))
        {
            var p = (XElement)nodes[i];
            ValidateXsl(p, ParamSpec);
            if (!seen.Add(ExpandedName(p, p.Attribute("name")!.Value))) throw Err("XTSE0580", $"Duplicate parameter name '{p.Attribute("name")!.Value}'");
            if (p.Attribute("tunnel")?.Value.Trim() == "yes") throw Err("XTSE0020", "tunnel=\"yes\" is not allowed on a parameter of xsl:iterate");
            i++;
        }
        if (i < nodes.Count && IsXsl(nodes[i], "on-completion")) { ValidateXsl((XElement)nodes[i], SpecOf("on-completion")); i++; }
        ValidateSequence(nodes.Skip(i), el);
        CheckTailPositions(el);
    }

    /// <summary>XTSE3120: xsl:next-iteration and xsl:break must be in a tail position of the body of an enclosing xsl:iterate.</summary>
    private static void CheckInsideIterate(XElement el)
    {
        if (!el.Ancestors(Iterate).Any()) throw Err("XTSE0010", $"xsl:{el.Name.LocalName} must be within xsl:iterate");
    }

    /// <summary>
    /// Run once the whole xsl:iterate is validated (so that content errors win over position errors). The tail positions of the body are
    /// the last instruction and, recursively, the last instruction of xsl:if, xsl:when, xsl:otherwise, the body of xsl:try and xsl:catch.
    /// </summary>
    private static void CheckTailPositions(XElement iterate)
    {
        foreach (var el in iterate.Descendants().Where(d => d.Name == XsltNs.Xsl + "break" || d.Name == XsltNs.Xsl + "next-iteration"))
        {
            if (el.Ancestors(Iterate).First() != iterate) continue; // belongs to a nested xsl:iterate
            string name = el.Name.LocalName;
            XElement child = el;
            for (var p = el.Parent; p != null; child = p, p = p.Parent)
            {
                if (p == iterate)
                {
                    if (IsXsl(child, "param") || IsXsl(child, "on-completion")) throw Err("XTSE3120", $"xsl:{name} is not allowed in xsl:on-completion");
                    if (p.Nodes().Last(Significant) != child) throw Err("XTSE3120", $"xsl:{name} must be the last instruction of the body of xsl:iterate");
                    break;
                }
                if (p.Name.Namespace != XsltNs.Xsl || p.Name.LocalName is not ("if" or "when" or "otherwise" or "choose" or "try" or "catch"))
                    throw Err("XTSE3120", $"xsl:{name} is not in a tail position of xsl:iterate");
                if (p.Name.LocalName == "choose" || (p.Name.LocalName == "try" && IsXsl(child, "catch"))) continue;
                var siblings = p.Name.LocalName == "try" ? p.Nodes().TakeWhile(n => !IsXsl(n, "catch")) : p.Nodes();
                if (siblings.Last(Significant) != child) throw Err("XTSE3120", $"xsl:{name} is not in a tail position of xsl:iterate");
            }
        }
    }

    private void CheckNextIteration(XElement el)
    {
        CheckInsideIterate(el);
        var iterate = el.Ancestors(Iterate).First();
        var declared = iterate.Elements(XsltNs.Xsl + "param").Select(p => ExpandedName(p, p.Attribute("name")?.Value ?? "")).ToHashSet();
        foreach (var wp in el.Elements(XsltNs.Xsl + "with-param"))
        {
            if (wp.Attribute("tunnel")?.Value.Trim() == "yes") throw Err("XTSE0020", "tunnel=\"yes\" is not allowed on xsl:with-param of xsl:next-iteration");
            if (wp.Attribute("name") is { } n && !declared.Contains(ExpandedName(wp, n.Value)))
                throw Err("XTSE3130", $"xsl:next-iteration supplies '{n.Value}', which is not a parameter of the enclosing xsl:iterate");
        }
    }

    private void CheckTry(XElement el)
    {
        ApplyUseWhen(el);
        var nodes = el.Nodes().ToList();
        int firstCatch = nodes.FindIndex(n => IsXsl(n, "catch"));
        if (firstCatch < 0) throw Err("XTSE0010", "xsl:try requires at least one xsl:catch");
        var body = nodes.Take(firstCatch).ToList();
        foreach (var n in nodes.Skip(firstCatch))
        {
            if (IsXsl(n, "catch")) ValidateXsl((XElement)n, SpecOf("catch"));
            else if (Significant(n)) throw Err("XTSE0010", "xsl:try may contain only the instructions to try followed by xsl:catch elements");
        }
        if (el.Attribute("select") != null && body.Any(Significant))
            throw Err("XTSE3140", "xsl:try has both a select attribute and content");
        ValidateSequence(body, el);
        if (el.Attribute("rollback-output") is { } rb && rb.Value.Trim() is not ("yes" or "no" or "true" or "false" or "1" or "0"))
            throw Err("XTSE0020", $"The value '{rb.Value}' of the attribute rollback-output on xsl:try is not allowed");
    }

    private void CheckFork(XElement el)
    {
        ApplyUseWhen(el);
        foreach (var n in el.Nodes())
        {
            if (!Significant(n)) { if (n is XElement) ValidateXsl((XElement)n, SpecOf("fallback")); continue; }
            if (n is XElement e && (IsXsl(e, "sequence") || IsXsl(e, "for-each-group"))) ValidateXsl(e, SpecOf(e.Name.LocalName));
            else throw Err("XTSE0010", "xsl:fork may contain only xsl:sequence and xsl:for-each-group");
        }
    }
}
