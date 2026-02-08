using System.Globalization;
using System.Xml.Linq;
using Xslt.Transform.Compilation;
using Xslt.Transform.Patterns;
using Xslt.Transform.Variables;
using Xslt.XPath.Xdm;

namespace Xslt.Transform.Templates;

/// <summary>Compiles the top-level <c>xsl:template</c> declaration.</summary>
internal static class TemplateDeclaration
{
    public static void Compile(CompileContext cc, Declaration d, Scope scope)
    {
        var el = d.Element;
        string? match = CompileContext.Attr(el, "match");
        string? nameAttr = CompileContext.Attr(el, "name");
        string? priorityAttr = CompileContext.Attr(el, "priority");
        string? modeAttr = CompileContext.Attr(el, "mode");
        if (match == null && nameAttr == null)
            throw new XsltStaticException("XTSE0500", "xsl:template must have a match or a name attribute");
        if (match == null && (priorityAttr != null || modeAttr != null))
            throw new XsltStaticException("XTSE0500", "xsl:template without a match attribute must not have priority or mode");

        QName? name = nameAttr == null ? null : scope.ResolveQName(nameAttr, false, el);

        double? priority = null;
        if (priorityAttr != null)
        {
            if (!double.TryParse(priorityAttr.Trim(), NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out double pr))
                throw new XsltStaticException("XTSE0530", $"Invalid priority '{priorityAttr}'");
            priority = pr;
        }

        // Leading xsl:param children are the template's parameters; each default may refer to the earlier ones.
        var children = el.Nodes().ToList();
        var parameters = new List<ParamDeclaration>();
        int idx = 0;
        var bodyScope = scope;
        while (idx < children.Count && children[idx] is XElement pe && pe.Name == XsltNs.Xsl + "param")
        {
            var pd = ParamDeclaration.Compile(cc, pe, bodyScope.Enter(pe));
            if (parameters.Any(x => x.Name == pd.Name)) throw new XsltStaticException("XTSE0580", $"Duplicate template parameter ${pd.Name}");
            parameters.Add(pd);
            bodyScope = bodyScope.WithVariable(pd.Name);
            idx++;
        }
        var body = cc.Body(children.Skip(idx), bodyScope);
        var rule = new TemplateRule(name, parameters.ToArray(), body) { ResultType = VariableValue.CompileType(cc, el, bodyScope) };

        if (name != null)
        {
            if (cc.NamedTemplates.TryGetValue(name.Value, out var existing))
            {
                if (existing.Precedence == d.Precedence)
                    throw new XsltStaticException("XTSE0660", $"Duplicate named template '{name}'");
                if (existing.Precedence > d.Precedence) name = null; // the imported one is overridden
            }
            if (name != null) cc.NamedTemplates[name.Value] = (rule, d.Precedence);
        }

        if (match == null) return;
        var modes = ParseModes(modeAttr, scope, el);
        foreach (var pattern in Pattern.Compile(cc, match, scope, el))
        {
            double p = priority ?? pattern.DefaultPriority;
            var entry = new RuleEntry(pattern, p, d.Precedence, d.Order, rule);
            foreach (var m in modes)
            {
                if (m == AllModes) cc.AllModeRules.Add(entry);
                else
                {
                    if (!cc.ModeRules.TryGetValue(m, out var list)) cc.ModeRules[m] = list = [];
                    list.Add(entry);
                }
            }
        }
    }

    private static readonly QName AllModes = new("", "#all");

    private static List<QName> ParseModes(string? attr, Scope scope, XElement el)
    {
        var result = new List<QName>();
        if (attr == null) { result.Add(ModeNames.Default); return result; }
        foreach (var tok in attr.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
        {
            if (tok == "#default") result.Add(ModeNames.Default);
            else if (tok == "#all") result.Add(AllModes);
            else if (tok == "#current") throw new XsltStaticException("XTSE0550", "#current is not allowed in the mode attribute of xsl:template");
            else result.Add(scope.ResolveQName(tok, false, el, "XTSE0550"));
        }
        if (result.Count == 0) throw new XsltStaticException("XTSE0550", "The mode attribute is empty");
        return result;
    }
}
