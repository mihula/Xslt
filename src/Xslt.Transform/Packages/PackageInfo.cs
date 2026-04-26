using System.Xml.Linq;
using Xslt.Transform.Compilation;
using Xslt.Transform.Modes;
using Xslt.Transform.Templates;
using Xslt.XPath.Xdm;

namespace Xslt.Transform.Packages;

/// <summary>A component declared in a package: its symbolic identifier, its declaration and its visibility in the declaring package.</summary>
internal sealed class PackageComponent(ComponentId id, XElement? element, Visibility? declared)
{
    public ComponentId Id { get; } = id;
    /// <summary>The declaration; null for a mode that is only used (implicitly declared).</summary>
    public XElement? Element { get; } = element;
    public Visibility? Declared { get; } = declared;
    public Visibility Effective { get; set; } = Visibility.Private;
}

/// <summary>
/// What a package says about itself: name, version, explicit or implicit, its manifest (xsl:expose) and the visibility of every component
/// it declares (XSLT 3.0 section 3.6.3.1). An <c>xsl:stylesheet</c> is an implicit package: its named templates and modes are public.
/// </summary>
internal sealed class PackageInfo
{
    public XElement Root { get; }
    public bool IsExplicit { get; }
    public string? Name { get; }
    public PackageVersion Version { get; }
    /// <summary>The <c>declared-modes</c> attribute: whether every mode used in the package needs an <c>xsl:mode</c> declaration (default yes for an explicit package).</summary>
    public bool DeclaredModes { get; }
    /// <summary>The mode that the <c>default-mode</c> attribute of the package element names (the unnamed mode when there is none).</summary>
    public QName TopDefaultMode { get; }
    public IReadOnlyList<VisibilityRule> Expose { get; }
    public Dictionary<ComponentId, PackageComponent> Components { get; } = [];
    /// <summary>The public or final modes that the package acquired from the packages it uses (they can be initial modes too).</summary>
    public HashSet<QName> AcceptedModes { get; } = [];

    private PackageInfo(XElement root, bool isExplicit, string? name, PackageVersion version, bool declaredModes, QName defaultMode, List<VisibilityRule> expose)
    {
        Root = root; IsExplicit = isExplicit; Name = name; Version = version; DeclaredModes = declaredModes; TopDefaultMode = defaultMode; Expose = expose;
    }

    /// <summary>Analyses the package whose root element is <paramref name="root"/> and whose modules contribute <paramref name="declarations"/>.</summary>
    public static PackageInfo Create(CompileContext cc, XElement root, IReadOnlyList<Declaration> declarations)
    {
        bool isExplicit = root.Name == XsltNs.Xsl + "package";
        string? name = root.Attribute("name")?.Value.Trim();
        var version = PackageVersion.One;
        if (isExplicit && root.Attribute("package-version") is { } pv)
            version = PackageVersion.Parse(pv.Value) ?? throw new XsltStaticException("XTSE0020", $"'{pv.Value}' is not a valid package version");
        bool declaredModes = isExplicit && !(root.Attribute("declared-modes") is { } dm && dm.Value.Trim() is "no" or "false" or "0");
        var rules = new List<VisibilityRule>();
        if (!isExplicit)
        {
            // An implicit package exposes all its named templates and modes (they can be overridden by an explicit xsl:expose, a declared visibility wins).
            rules.Add(new VisibilityRule(root, ComponentKind.Mode, [new NameToken { AnyName = true }], Visibility.Public));
            rules.Add(new VisibilityRule(root, ComponentKind.Template, [new NameToken { AnyName = true }], Visibility.Public));
        }
        foreach (var d in declarations)
            if (d.Element.Name == XsltNs.Xsl + "expose") rules.Add(VisibilityRule.Parse(d.Element, accept: false));
        var topMode = ModeSyntax.DefaultModeOf(root);
        var info = new PackageInfo(root, isExplicit, name, version, declaredModes, topMode, rules);
        info.Collect(cc, declarations);
        info.ResolveVisibilities(isExplicit);
        return info;
    }

    // ---------------------------------------------------------------- the declared components

    private void Collect(CompileContext cc, IReadOnlyList<Declaration> declarations)
    {
        foreach (var d in declarations.OrderBy(d => d.Precedence).ThenBy(d => d.Order))
        {
            var el = d.Element;
            if (el.Name.Namespace != XsltNs.Xsl) continue;
            var scope = cc.RootScopeFor(el);
            Visibility? declared = DeclaredVisibility(el);
            switch (el.Name.LocalName)
            {
                case "template":
                    if (el.Attribute("name") is { } tn) Put(new ComponentId(ComponentKind.Template, scope.ResolveQName(tn.Value, false, el)), el, declared);
                    break;
                case "function":
                {
                    int arity = el.Elements(XsltNs.Xsl + "param").Count();
                    if (el.Attribute("name") is { } fn) Put(new ComponentId(ComponentKind.Function, scope.ResolveQName(fn.Value, false, el), arity), el, declared);
                    break;
                }
                case "variable":
                case "param":
                    if (cc.StaticDecls.ByElement.ContainsKey(el)) break;   // static variables and parameters are private to their module
                    // A required stylesheet parameter must be visible from outside (XSLT 3.0 test suite: XTSE0090 for a private one).
                    if (el.Name.LocalName == "param" && el.Attribute("required")?.Value.Trim() is "yes" or "true" or "1"
                        && el.Attribute("visibility")?.Value.Trim() is "private" or "hidden")
                        throw new XsltStaticException("XTSE0090", "The visibility attribute of a required stylesheet parameter must be public, final or abstract");
                    if (el.Attribute("name") is { } vn) Put(new ComponentId(ComponentKind.Variable, scope.ResolveQName(vn.Value, false, el)), el, declared);
                    break;
                case "attribute-set":
                    if (el.Attribute("name") is { } an) Put(new ComponentId(ComponentKind.AttributeSet, scope.ResolveQName(an.Value, false, el)), el, declared);
                    break;
                case "mode":
                {
                    var mode = el.Attribute("name") is { } mn ? ModeName(mn.Value, el) : ModeNames.Default;
                    Put(new ComponentId(ComponentKind.Mode, mode), el, declared);
                    break;
                }
            }
        }
        // Modes that are only used (xsl:template/@mode, xsl:apply-templates/@mode) are implicitly declared.
        foreach (var (mode, _) in UsedModes(declarations.Select(d => d.Element)))
        {
            var id = new ComponentId(ComponentKind.Mode, mode);
            if (!Components.ContainsKey(id)) Components[id] = new PackageComponent(id, null, null);
        }
    }

    private void Put(ComponentId id, XElement el, Visibility? declared) => Components[id] = new PackageComponent(id, el, declared);

    private static Visibility? DeclaredVisibility(XElement el) => el.Attribute("visibility") is { } v ? VisibilityText.Parse(v.Value) : null;

    /// <summary>The mode named by the value of an <c>xsl:mode/@name</c> attribute.</summary>
    internal static QName ModeName(string value, XElement el)
    {
        string v = value.Trim();
        if (v is "#unnamed" or "#default") return ModeNames.Default;
        return ModeSyntax.ResolveEQName(v, p => el.GetNamespaceOfPrefix(p)?.NamespaceName, "XTSE0020");
    }

    /// <summary>Every mode that a template rule or an <c>xsl:apply-templates</c> in the given declarations names (explicitly or through <c>default-mode</c>).</summary>
    internal static IEnumerable<(QName Mode, XElement Element)> UsedModes(IEnumerable<XElement> declarations)
    {
        foreach (var decl in declarations)
        {
            foreach (var el in decl.DescendantsAndSelf())
            {
                if (el.Name.Namespace != XsltNs.Xsl) continue;
                bool template = el.Name.LocalName == "template" && el.Attribute("match") != null;
                bool apply = el.Name.LocalName == "apply-templates";
                if (!template && !apply) continue;
                string? attr = el.Attribute("mode")?.Value;
                if (attr == null) { yield return (ModeSyntax.DefaultModeOf(el), el); continue; }
                foreach (var tok in attr.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
                {
                    if (tok is "#all" or "#current") continue;
                    if (tok == "#default") yield return (ModeSyntax.DefaultModeOf(el), el);
                    else if (tok == "#unnamed") yield return (ModeNames.Default, el);
                    else yield return (ModeSyntax.ResolveEQName(tok, p => el.GetNamespaceOfPrefix(p)?.NamespaceName, "XTSE0550"), el);
                }
            }
        }
    }

    // ---------------------------------------------------------------- visibility

    private void ResolveVisibilities(bool isExplicit)
    {
        foreach (var c in Components.Values) c.Effective = Compute(c, Expose, isExplicit);
        // XTSE3020: a token of xsl:expose that is not a wildcard has to match a component of the package (a function name needs its arity).
        foreach (var rule in Expose)
        {
            foreach (var t in rule.Tokens)
            {
                if (t.MissingArity) throw new XsltStaticException("XTSE3020", $"The function name {t.Local} in the names attribute of xsl:expose needs an arity");
                if (t.IsWildcard) continue;
                // A global parameter is not a variable for xsl:expose (its visibility is declared on the xsl:param).
                if (!Components.Values.Any(c => (rule.Kind == null || c.Id.Kind == rule.Kind) && t.Matches(c.Id) && c.Element?.Name != XsltNs.Xsl + "param"))
                    throw new XsltStaticException("XTSE3020", $"The names attribute of xsl:expose names a {rule.Kind} that the package does not declare");
            }
        }
    }

    /// <summary>The visibility of a component in its declaring package: explicit expose, else declared, else wildcard expose, else private.</summary>
    internal static Visibility Compute(PackageComponent c, IReadOnlyList<VisibilityRule> rules, bool isExplicit)
    {
        VisibilityRule? explicitRule = null, partial = null, all = null;
        foreach (var r in rules)
        {
            switch (r.Match(c.Id))
            {
                case VisibilityRule.MatchClass.Explicit: explicitRule = r; break;
                case VisibilityRule.MatchClass.Partial: partial = r; break;
                case VisibilityRule.MatchClass.All: all = r; break;
            }
        }
        if (explicitRule != null)
        {
            // Exposing a component as abstract is possible only when the component is declared abstract (XTSE3025).
            if (c.Declared == null && explicitRule.Visibility == Visibility.Abstract)
                throw new XsltStaticException("XTSE3025", $"{c.Id} is not declared abstract, so xsl:expose cannot make it abstract");
            if (c.Declared is { } declared)
            {
                // The table of 3.6.3.1: the result is the exposed visibility; only some combinations are allowed.
                var exposed = explicitRule.Visibility;
                bool ok = exposed switch
                {
                    Visibility.Public => declared == Visibility.Public,
                    Visibility.Private => declared is Visibility.Public or Visibility.Private or Visibility.Final,
                    Visibility.Final => declared is Visibility.Public or Visibility.Final,
                    Visibility.Abstract => declared == Visibility.Abstract,
                    _ => false,
                };
                if (!ok) throw new XsltStaticException("XTSE3010", $"The visibility {exposed} given by xsl:expose is inconsistent with the declared visibility {declared} of {c.Id}");
            }
            return explicitRule.Visibility;
        }
        if (c.Declared is { } d) return d;
        var wildcard = partial ?? all;
        if (wildcard is { Visibility: Visibility.Abstract })
            throw new XsltStaticException("XTSE3025", $"{c.Id} is not declared abstract, so xsl:expose cannot make it abstract");
        if (wildcard != null) return wildcard.Visibility;
        // A mode that is only used (no xsl:mode) is nonetheless an eligible initial mode unless a xsl:expose gave it another visibility (package-001f, package-001j).
        // A global parameter is public unless something says otherwise: it is how a stylesheet is parameterised from outside.
        return (c.Id.Kind == ComponentKind.Mode && c.Element == null) || c.Element?.Name == XsltNs.Xsl + "param" ? Visibility.Public : Visibility.Private;
    }

    public Visibility VisibilityOf(ComponentId id) => Components.TryGetValue(id, out var c) ? c.Effective : Visibility.Private;

    // ---------------------------------------------------------------- declared modes (XTSE3085)

    /// <summary>XTSE3085: with <c>declared-modes</c> every mode used by a template or xsl:apply-templates must have an xsl:mode declaration.</summary>
    public void CheckDeclaredModes(IEnumerable<XElement> declarations, Func<QName, bool>? acceptedFromUsedPackage = null)
    {
        if (!DeclaredModes) return;
        if (Root.Attribute("default-mode") != null && !(Components.TryGetValue(new ComponentId(ComponentKind.Mode, TopDefaultMode), out var top) && top.Element != null)
            && acceptedFromUsedPackage?.Invoke(TopDefaultMode) != true)
            throw new XsltStaticException("XTSE3085", "The default-mode of the package names a mode that has no xsl:mode declaration");
        foreach (var (mode, el) in UsedModes(declarations))
        {
            var id = new ComponentId(ComponentKind.Mode, mode);
            if (Components.TryGetValue(id, out var c) && c.Element != null) continue;
            if (acceptedFromUsedPackage?.Invoke(mode) == true) continue;
            throw new XsltStaticException("XTSE3085", $"The mode {(mode == ModeNames.Default ? "(unnamed)" : mode.ToString())} used by xsl:{el.Name.LocalName} is not declared by an xsl:mode");
        }
    }

    /// <summary>True when the mode may be the initial mode of a transformation: it is public or final, the unnamed mode, or the <c>default-mode</c> of the package.</summary>
    public bool IsEligibleMode(QName mode)
    {
        if (mode == ModeNames.Default || mode == TopDefaultMode || AcceptedModes.Contains(mode)) return true;
        return Components.TryGetValue(new ComponentId(ComponentKind.Mode, mode), out var c) && c.Effective is Visibility.Public or Visibility.Final;
    }
}
