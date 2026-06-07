using System.Xml.Linq;
using Xslt.Transform.Compilation;
using Xslt.Transform.Modes;
using Xslt.Transform.Templates;
using Xslt.XPath.Ast;
using Xslt.XPath.Xdm;

namespace Xslt.Transform.Streaming.Analysis;

// A4: template rules of streamable modes (6.6.4, 19.10, docs/streaming-analysis.md 1.9) and attribute sets (19.8.6).
internal static partial class StreamabilityPass
{
    static partial void AnalyzeTemplatesCore(PassContext ctx) => new TemplateRuleAnalyzer(ctx).AnalyzeTemplates();

    static partial void AnalyzeAttributeSetsCore(PassContext ctx) => new TemplateRuleAnalyzer(ctx).AnalyzeAttributeSets();
}

/// <summary>
/// Template rules in modes declared <c>streamable="yes"</c> are guaranteed-streamable iff (a) the match pattern is motionless, (b) the sweep of the
/// body is motionless or consuming, (c) its type-adjusted posture for the declared <c>as</c> is grounded and (d) the defaults of the template's
/// <c>xsl:param</c>s are motionless. The context posture is striding and the context item type the match type. Attribute sets declared streamable must be
/// grounded and motionless and may only use streamable attribute sets.
/// </summary>
internal sealed class TemplateRuleAnalyzer
{
    private readonly PassContext _ctx;
    private readonly ModeTable _modes;
    private readonly InstructionAnalyzer _instructions;
    private Dictionary<QName, bool?>? _attributeSets;
    private Dictionary<QName, XElement>? _namedTemplates;

    public TemplateRuleAnalyzer(PassContext ctx)
    {
        _ctx = ctx;
        _modes = ModeDeclarations.Build(ctx.Cc);
        UserFunctionClassifier.Install(ctx.Cc, ctx.Expressions);   // A5: stylesheet function call rules (the pass runs the templates before the functions)
        _instructions = new InstructionAnalyzer(ctx, ResolveMode, IsStreamableMode, AttributeSetStreamable, FindNamedTemplate);
    }

    // ---------------------------------------------------------------- modes

    private bool IsStreamableMode(QName mode) => _modes.Get(mode).Streamable;

    /// <summary>The mode of an xsl:apply-templates (<c>mode</c> absent or <c>#default</c>: the default mode in scope; <c>#unnamed</c>; a name); null when it cannot be resolved.</summary>
    private QName? ResolveMode(XElement el)
    {
        try
        {
            var attr = el.Attribute("mode")?.Value.Trim();
            return ResolveModeToken(attr, el);
        }
        catch (Exception) { return null; }
    }

    private QName ResolveModeToken(string? token, XElement el)
    {
        if (token == null || token == "#default") return ModeSyntax.DefaultModeOf(el);
        if (token == "#unnamed") return ModeNames.Default;
        return ModeSyntax.ResolveEQName(token, _ctx.Cc.RootScopeFor(el), "XTSE0550");
    }

    /// <summary>True when a rule of this template can be applied in a mode declared streamable: <c>#all</c> covers every declared mode.</summary>
    private bool InStreamableMode(XElement template)
    {
        var attr = template.Attribute("mode")?.Value;
        if (attr == null) return IsStreamableMode(ModeSyntax.DefaultModeOf(template));
        foreach (var tok in attr.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
        {
            if (tok == "#all") { if (_modes.Names.Any(IsStreamableMode)) return true; continue; }
            if (IsStreamableMode(ResolveModeToken(tok, template))) return true;
        }
        return false;
    }

    // ---------------------------------------------------------------- attribute sets and named templates

    private bool? AttributeSetStreamable(QName name)
    {
        if (_attributeSets == null)
        {
            _attributeSets = [];
            foreach (var d in _ctx.Declarations.Where(d => d.Element.Name == XsltNs.Xsl + "attribute-set"))
            {
                if (d.Element.Attribute("name") is not { } n) continue;
                QName q;
                try { q = _ctx.Cc.RootScopeFor(d.Element).ResolveQName(n.Value.Trim(), false, d.Element); }
                catch (Exception) { continue; }
                bool yes = d.Element.Attribute("streamable")?.Value.Trim() is "yes" or "true" or "1";
                _attributeSets[q] = _attributeSets.TryGetValue(q, out var prev) && prev == false ? false : yes;
            }
        }
        return _attributeSets.TryGetValue(name, out var r) ? r : null;
    }

    private XElement? FindNamedTemplate(QName name)
    {
        if (_namedTemplates == null)
        {
            _namedTemplates = [];
            foreach (var d in _ctx.Declarations.Where(d => d.Element.Name == XsltNs.Xsl + "template"))
            {
                if (d.Element.Attribute("name") is not { } n) continue;
                try { _namedTemplates[_ctx.Cc.RootScopeFor(d.Element).ResolveQName(n.Value.Trim(), false, d.Element)] = d.Element; }
                catch (Exception) { }
            }
        }
        return _namedTemplates.GetValueOrDefault(name);
    }

    // ---------------------------------------------------------------- template rules

    public void AnalyzeTemplates()
    {
        foreach (var d in _ctx.Declarations)
        {
            var el = d.Element;
            if (el.Name != XsltNs.Xsl + "template" || el.Attribute("match") == null) continue;
            try
            {
                if (InStreamableMode(el)) { _ctx.Log.Analysed(el); AnalyzeTemplate(el); }
            }
            catch (Exception) { _ctx.Log.Undecided(el); /* an analysis failure of one template accepts that template (compile time); execution does not */ }
        }
        _instructions.AnalyzeStandaloneSourceDocuments(_ctx.Declarations.Select(d => d.Element), ScopeAt);
    }

    /// <summary>The static scope at an element: its namespaces, plus the variables and parameters visible to it (preceding sibling variables of every ancestor, the parameters of the enclosing template, function or iterate).</summary>
    private Scope ScopeAt(XElement el)
    {
        var scope = _ctx.Cc.RootScopeFor(el);
        foreach (var anc in el.AncestorsAndSelf().Reverse())
        {
            if (anc.Parent == null) continue;
            if (anc.Parent.Name.Namespace == XsltNs.Xsl && anc.Parent.Name.LocalName is "template" or "function" or "iterate" && anc.Name != XsltNs.Xsl + "param")
                foreach (var p in anc.Parent.Elements(XsltNs.Xsl + "param")) scope = WithName(scope, p);
            foreach (var prev in anc.ElementsBeforeSelf())
                if (prev.Name == XsltNs.Xsl + "variable" || (prev.Name == XsltNs.Xsl + "param" && anc.Parent.Name.LocalName is not ("template" or "function" or "iterate"))) scope = WithName(scope, prev);
        }
        return scope;
    }

    private static Scope WithName(Scope scope, XElement var)
    {
        if (var.Attribute("name") is not { } n) return scope;
        try { return scope.WithVariable(scope.ResolveQName(n.Value.Trim(), false, var)); }
        catch (Exception) { return scope; }
    }

    private void AnalyzeTemplate(XElement el)
    {
        var cc = _ctx.Cc;
        var scope = cc.RootScopeFor(el);
        var pattern = _instructions.ParseExpr(el.Attribute("match")!.Value, el, scope);
        var env = new Env(cc, _ctx.Violations, el);
        var matchType = UType.Node;
        if (pattern != null)
        {
            matchType = PatternAnalyzer.MatchType(pattern);
            if (PatternAnalyzer.Analyze(pattern, _ctx.Expressions, env).IsViolation)
                _ctx.Violations.Add("st-pattern", $"the match pattern '{el.Attribute("match")!.Value.Trim()}' of a template rule in a streamable mode is not a motionless pattern", el);
        }
        var focus = Focus.Striding(matchType);
        int before = _ctx.Violations.Items.Count;

        var children = el.Nodes().ToList();
        int i = 0;
        while (i < children.Count && IsLeading(children[i]))
        {
            if (children[i] is XElement { Name.LocalName: "param" } pe)
            {
                var inner = scope.Enter(pe);
                AnalyzeParamDefault(pe, focus, inner);
                if (pe.Attribute("name") is { } pn)
                    try { scope = scope.WithVariable(inner.ResolveQName(pn.Value.Trim(), false, pe)); } catch (Exception) { }
            }
            i++;
        }
        var body = _instructions.Constructor(children.Skip(i), focus, scope, el);
        if (body.Value.IsUnknown) { _ctx.Log.Undecided(el); return; }
        if (_ctx.Violations.Items.Count > before) return;

        if (body.Value.IsViolation)
        {
            _ctx.Violations.Add("st-template", "the body of a template rule in a streamable mode is roaming or free-ranging", el);
            return;
        }
        var asAttr = el.Attribute("as");
        SequenceType? asType = null;
        if (asAttr != null)
        {
            asType = (_instructions.ParseExpr("() instance of " + asAttr.Value, el, scope) as InstanceOf)?.Type;
            if (asType == null) { _ctx.Log.Undecided(el); return; }
        }
        var adjusted = _instructions.TypeAdjust(body.Value, asType, body.Type);
        if (adjusted.IsUnknown) { _ctx.Log.Undecided(el); return; }
        if (adjusted.IsViolation || !adjusted.IsGrounded)
            _ctx.Violations.Add("st-template", $"the body of a template rule in a streamable mode must be grounded (posture {body.Value.Posture.ToString().ToLowerInvariant()} for the required type)", el);
    }

    /// <summary>
    /// The posture and sweep of the body of a declared-streamable stylesheet function (19.8.5): its sequence constructor analysed with focus roaming and item
    /// type U{}, with the first parameter bound to <paramref name="firstParameter"/> (the value its category gives a reference to the streaming parameter).
    /// Unknown when the body cannot be analysed.
    /// </summary>
    public PostureSweep FunctionBody(XElement fn, IReadOnlyList<QName> parameterNames, PostureSweep firstParameter, UType? firstType)
    {
        var scope = _ctx.Cc.RootScopeFor(fn);
        foreach (var p in parameterNames) scope = scope.WithVariable(p);
        _instructions.ClearStreamingVariables();
        _instructions.BindStreamingVariable(parameterNames[0], firstParameter, firstType);
        try
        {
            var nodes = fn.Nodes().Where(n => n is not XElement { Name.LocalName: "param", Name.NamespaceName: XsltNs.Uri });
            return _instructions.Constructor(nodes, Focus.Roaming, scope, fn).Value;
        }
        finally { _instructions.ClearStreamingVariables(); }
    }

    private static bool IsLeading(XNode n) => n switch
    {
        XText t => t.Value.Trim().Length == 0,
        XElement e => e.Name.Namespace == XsltNs.Xsl && e.Name.LocalName is "param" or "context-item",
        _ => true,
    };

    /// <summary>(d): the default value of a template parameter (select or content) is motionless.</summary>
    private void AnalyzeParamDefault(XElement param, in Focus focus, Scope scope)
    {
        PostureSweep value;
        if (param.Attribute("select") is { } sel)
        {
            var ast = _instructions.ParseExpr(sel.Value, param, scope);
            if (ast == null) return;
            value = _ctx.Expressions.WalkOutermost(ast, focus, new Env(_ctx.Cc, _ctx.Violations, param));
        }
        else if (param.Nodes().Any(n => n is XElement))
            value = _instructions.Constructor(param.Nodes(), focus, scope, param).Value;
        else return;
        if (value.IsUnknown) return;
        if (value.IsViolation || value.Sweep != Sweep.Motionless)
            _ctx.Violations.Add("st-template", "the default value of a parameter of a template rule in a streamable mode is not motionless", param);
    }

    // ---------------------------------------------------------------- attribute sets (19.8.6)

    public void AnalyzeAttributeSets()
    {
        foreach (var d in _ctx.Declarations)
        {
            var el = d.Element;
            if (el.Name != XsltNs.Xsl + "attribute-set" || el.Attribute("streamable")?.Value.Trim() is not ("yes" or "true" or "1")) continue;
            try { _ctx.Log.Analysed(el); AnalyzeAttributeSet(el); }
            catch (Exception) { _ctx.Log.Undecided(el); }
        }
    }

    private void AnalyzeAttributeSet(XElement el)
    {
        var scope = _ctx.Cc.RootScopeFor(el);
        var focus = Focus.Striding(UType.Element);
        foreach (var tok in (el.Attribute("use-attribute-sets")?.Value ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
        {
            QName q;
            try { q = scope.ResolveQName(tok, false, el); } catch (Exception) { continue; }
            if (AttributeSetStreamable(q) == false)
                _ctx.Violations.Add("st-attribute-set", $"the streamable attribute set uses the attribute set '{tok}' that is not declared streamable", el);
        }
        foreach (var attr in el.Elements(XsltNs.Xsl + "attribute"))
        {
            var r = _instructions.Instruction(attr, focus, scope.Enter(attr));
            if (r.Value.IsUnknown) { _ctx.Log.Undecided(el); continue; }
            if (!r.Value.IsViolation && !r.Value.IsGroundedMotionless)
                _ctx.Violations.Add("st-attribute-set", "an xsl:attribute of a streamable attribute set is not grounded and motionless", attr);
        }
    }
}
