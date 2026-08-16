using System.Xml.Linq;
using Xslt.Transform.Compilation;
using Xslt.Transform.Functions.User;
using Xslt.Transform.Instructions;
using Xslt.Transform.Modes;
using Xslt.Transform.Serialization;
using Xslt.Transform.Templates;
using Xslt.Transform.Variables;
using Xslt.XPath.Xdm;

namespace Xslt.Transform.Packages;

/// <summary>
/// Compiles a stylesheet in XSLT 3.0 mode: the principal module is a package (implicit for <c>xsl:stylesheet</c>), every <c>xsl:use-package</c>
/// is resolved through <see cref="XsltCompilerOptions.PackageResolver"/> and compiled on its own, then the components that the used package makes
/// available are linked into the using package: functions at once (they are needed to analyse expressions), named templates, attribute sets,
/// variables and modes when the using package is complete, after its <c>xsl:override</c> declarations replaced the components they override.
/// </summary>
internal sealed class PackageCompiler(XsltCompilerOptions options, XPath.Security.SecurityPolicy security)
{
    private int _precedenceCounter;

    public StylesheetModel CompilePrincipal(Uri baseUri, Stream stylesheet)
    {
        var principal = Prepare(baseUri, stylesheet, []);
        var order = new List<PackageInstance>();
        Finish(principal, order, isPrincipal: true);
        return principal.Model!;
    }

    // ---------------------------------------------------------------- loading

    private PackageInstance Prepare(Uri baseUri, Stream stream, List<string> stack)
    {
        var cc = new CompileContext(options, security);
        var loader = new ModuleLoader(cc, security);
        loader.Load(baseUri, stream);
        cc.Outputs.PrincipalVersion = OutputCollector.PrincipalVersionOf(loader.Declarations);
        var info = PackageInfo.Create(cc, loader.PrincipalRoot!, loader.Declarations);
        var inst = new PackageInstance(cc, new PackageHandle(info.Name), info, loader.Declarations);
        CheckDuplicateAccepts(loader.Declarations);
        foreach (var d in loader.Declarations)
            if (d.Element.Name == XsltNs.Xsl + "use-package") inst.Uses.Add(LoadUse(d.Element, stack));
        Link(inst);
        CheckOwnRules(inst);

        var own = loader.Declarations.Where(d => d.Element.Name != XsltNs.Xsl + "use-package" && d.Element.Name != XsltNs.Xsl + "expose").ToList();
        StylesheetCompiler.DeclareNames(cc, own, security, baseUri.IsAbsoluteUri ? baseUri.AbsoluteUri : null);
        StylesheetCompiler.CompileDeclarations(cc, own);
        inst.OverridePrecedence = 1_000_000 + ++_precedenceCounter;
        MarkAbstract(inst);
        CompileOverrides(inst);
        info.CheckDeclaredModes(loader.Declarations.Select(d => d.Element),
            mode => inst.Table.TryGetValue(new ComponentId(ComponentKind.Mode, mode), out var b) && b.Use != null);
        return inst;
    }

    /// <summary>
    /// XTSE3050, detected from the declarations alone (before the used packages are read): two xsl:use-package elements for the same package
    /// that both accept the same named component with a visibility other than hidden or absent.
    /// </summary>
    private static void CheckDuplicateAccepts(IEnumerable<Declaration> declarations)
    {
        var seen = new HashSet<string>();
        foreach (var d in declarations)
        {
            if (d.Element.Name != XsltNs.Xsl + "use-package") continue;
            string package = d.Element.Attribute("name")?.Value.Trim() ?? "";
            var inThisUse = new HashSet<string>();
            foreach (var accept in d.Element.Elements(XsltNs.Xsl + "accept"))
            {
                string? visibility = accept.Attribute("visibility")?.Value.Trim();
                if (visibility is null or "hidden" or "absent") continue;
                string component = (accept.Attribute("component")?.Value ?? "").Trim();
                int hash = component.IndexOf('#');
                if (hash >= 0) component = component[..hash];
                foreach (var token in (accept.Attribute("names")?.Value ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
                {
                    if (token.Contains('*')) continue;
                    string t = token;
                    int h = t.LastIndexOf('#');
                    if (h > 0) t = t[..h];
                    // The prefix is resolved against the element: the same expanded name can be written with different prefixes.
                    string expanded = t;
                    int colon = t.IndexOf(':');
                    if (colon > 0 && !t.StartsWith("Q{", StringComparison.Ordinal) && accept.GetNamespaceOfPrefix(t[..colon]) is { } ns) expanded = "Q{" + ns.NamespaceName + "}" + t[(colon + 1)..];
                    inThisUse.Add(package + "|" + component + "|" + expanded);
                }
            }
            foreach (var key in inThisUse)
                if (!seen.Add(key))
                    throw new XsltStaticException("XTSE3050", $"The component {key.Split('|')[2]} is accepted by more than one xsl:use-package for the package {package}");
        }
    }

    private UseLink LoadUse(XElement el, List<string> stack)
    {
        string name = el.Attribute("name")!.Value.Trim();
        // A range that is not a version range matches no package.
        string? rangeText = el.Attribute("package-version")?.Value;
        var range = PackageVersion.Range.Parse(rangeText);
        // Text that is no version range at all is an error; a value in quotes looks like an XPath string and just matches no package.
        if (range == null && !(rangeText!.Trim().Length > 1 && rangeText.Trim()[0] is '\'' or '"'))
            throw new XsltStaticException("XTSE0020", $"'{rangeText}' is not a valid package version range");
        var source = (range == null ? null : Find(name, range)) ?? throw new XsltStaticException("XTSE3000", $"No package named '{name}' that matches the version range '{el.Attribute("package-version")?.Value ?? "*"}' is available");
        if (stack.Contains(name)) throw new XsltStaticException("XTSE3005", $"The package '{name}' uses itself, directly or indirectly");
        stack.Add(name);
        PackageInstance library;
        try
        {
            using var stream = source.Open();
            library = Prepare(source.BaseUri, stream, stack);
        }
        finally { stack.RemoveAt(stack.Count - 1); }
        var accept = new List<VisibilityRule>();
        var overrides = new List<XElement>();
        foreach (var child in el.Elements())
        {
            if (child.Name == XsltNs.Xsl + "accept") accept.Add(VisibilityRule.Parse(child, accept: true));
            else if (child.Name == XsltNs.Xsl + "override") overrides.AddRange(child.Elements());
        }
        return new UseLink(el, library, accept, overrides);
    }

    /// <summary>The highest version of the package that the range matches.</summary>
    private XsltPackageSource? Find(string name, PackageVersion.Range range)
    {
        var candidates = options.PackageResolver?.Invoke(name);
        if (candidates == null) return null;
        XsltPackageSource? best = null;
        PackageVersion? bestVersion = null;
        foreach (var c in candidates)
        {
            if (c.Name != name || PackageVersion.Parse(c.Version ?? "1") is not { } v || !range.Matches(v)) continue;
            if (bestVersion == null || (options.PackageVersionPolicy == PackageVersionPolicy.Lowest ? v.CompareTo(bestVersion) < 0 : v.CompareTo(bestVersion) > 0)) { best = c; bestVersion = v; }
        }
        return best;
    }

    // ---------------------------------------------------------------- linking: which components does the package see

    private static ComponentId? IdOf(CompileContext cc, XElement el)
    {
        if (el.Attribute("name") is not { } nameAttr) return null;
        var name = cc.RootScopeFor(el).ResolveQName(nameAttr.Value, false, el);
        return el.Name.LocalName switch
        {
            "template" => new ComponentId(ComponentKind.Template, name),
            "function" => new ComponentId(ComponentKind.Function, name, el.Elements(XsltNs.Xsl + "param").Count()),
            "variable" or "param" => new ComponentId(ComponentKind.Variable, name),
            "attribute-set" => new ComponentId(ComponentKind.AttributeSet, name),
            _ => null,
        };
    }

    private static Visibility? AcceptedVisibility(Visibility used, Visibility accepted) => (accepted, used) switch
    {
        (Visibility.Public, Visibility.Public or Visibility.Abstract) => Visibility.Public,   // an abstract component accepted as public stays unimplemented: XTDE3052 when used
        (Visibility.Private, Visibility.Public or Visibility.Final) => Visibility.Private,
        (Visibility.Final, Visibility.Public or Visibility.Final) => Visibility.Final,
        (Visibility.Abstract, Visibility.Abstract) => Visibility.Abstract,
        (Visibility.Hidden, Visibility.Public or Visibility.Final or Visibility.Abstract) => Visibility.Hidden,
        (Visibility.Absent, Visibility.Abstract) => Visibility.Absent,
        _ => null,
    };

    /// <summary>The visibility of a component acquired from a used package: that of the best matching xsl:accept, else the one it has in the used package.</summary>
    private static Visibility AcceptVisibility(UseLink use, ComponentId id, Visibility used)
    {
        // An abstract component of a used package is hidden unless xsl:accept says otherwise.
        // Explicit tokens beat partial wildcards beat *; the last element in document order wins within a class.
        for (var cls = VisibilityRule.MatchClass.Explicit; cls > VisibilityRule.MatchClass.None; cls--)
        {
            VisibilityRule? rule = null;
            foreach (var r in use.Accept) if (r.Match(id) == cls) rule = r;
            if (rule == null) continue;
            var result = AcceptedVisibility(used, rule.Visibility);
            if (result != null) return result.Value;
            if (cls == VisibilityRule.MatchClass.Explicit)
                throw new XsltStaticException("XTSE3040", $"xsl:accept gives {id} the visibility {rule.Visibility}, which is incompatible with its visibility {used} in the used package");
        }
        // Without an xsl:accept a used package's public or final component can be used by the package but is not passed on to a package that uses this one
        // (accept-913, use-package-176); an abstract component is hidden.
        return used == Visibility.Abstract ? Visibility.Hidden : Visibility.Private;
    }

    private void Link(PackageInstance u)
    {
        foreach (var c in u.Info.Components.Values) u.Table[c.Id] = new Binding(c.Id, c.Effective, u);

        foreach (var use in u.Uses)
        {
            var libTable = use.Library.Table;
            foreach (var rule in use.Accept)
                foreach (var t in rule.Tokens)
                    if (t.IsExplicit && !libTable.Keys.Any(id => (rule.Kind == null || id.Kind == rule.Kind) && t.Matches(id)))
                        throw new XsltStaticException("XTSE3030", $"The names attribute of xsl:accept names a {rule.Kind} that the used package does not have");
            foreach (var (id, lb) in libTable)
            {
                if (id.Kind == ComponentKind.Mode && id.Name == ModeNames.Default) continue;   // the unnamed mode is local to its package
                if (lb.Visibility == Visibility.Private && use.Accept.Any(r => r.Match(id) == VisibilityRule.MatchClass.Explicit))
                    throw new XsltStaticException("XTSE3040", $"xsl:accept names the {id}, which is private in the used package");
                if (lb.Visibility is Visibility.Private or Visibility.Hidden or Visibility.Absent) continue;   // hidden in the using package
                var vis = AcceptVisibility(use, id, lb.Visibility);
                if (vis is Visibility.Hidden or Visibility.Absent) continue;
                if (u.Table.TryGetValue(id, out var existing) && existing.Use == null && id.Kind == ComponentKind.Mode && u.Info.Components[id].Element == null)
                    existing = null;   // a mode that the package only uses (no xsl:mode) is the accepted one
                if (existing != null && use.Overrides.Any(d => IdOf(u.Cc, d) is { } oid && oid.Equals(id)))
                    continue;   // overridden here: the xsl:override pass below reports a homonymous declaration of the package (XTSE3055)
                if (existing != null)
                {
                    throw new XsltStaticException("XTSE3050", $"The {id} is declared or accepted more than once in the package");
                }
                u.Table[id] = new Binding(id, vis, lb.Declaring) { Use = use };
            }
        }

        // xsl:override: the declaration replaces the component of the used package with the same symbolic identifier.
        var seen = new HashSet<ComponentId>();
        foreach (var use in u.Uses)
        {
            foreach (var decl in use.Overrides)
            {
                if (decl.Name == XsltNs.Xsl + "template" && decl.Descendants(XsltNs.Xsl + "apply-imports").Any())
                    throw new XsltStaticException("XTSE3460", "xsl:apply-imports appears in a template rule declared within xsl:override (use xsl:next-match)");
                var id = IdOf(u.Cc, decl);
                if (id == null)
                {
                    use.Items.Add(new OverrideItem(decl, null));   // a template rule
                    continue;
                }
                var cid = id.Value;
                if (use.Accept.Any(r => r.Match(cid) == VisibilityRule.MatchClass.Explicit))
                    throw new XsltStaticException("XTSE3051", $"The {cid} is named by both xsl:accept and xsl:override");
                if (u.Info.Components.TryGetValue(cid, out var own) && own.Element != null)
                    throw new XsltStaticException(cid.Kind == ComponentKind.Function ? "XTSE0770" : "XTSE3055", $"The overriding declaration of the {cid} is homonymous with another declaration of the package");
                if (!seen.Add(cid))
                {
                    // Two overriding declarations of one component are the duplicate declaration of the kind of component.
                    string duplicate = cid.Kind switch { ComponentKind.Function => "XTSE0770", ComponentKind.Template => "XTSE0660", ComponentKind.Variable => "XTSE0630", _ => "XTSE3055" };
                    throw new XsltStaticException(duplicate, $"The {cid} is overridden more than once");
                }
                if (!use.Library.Table.TryGetValue(cid, out var lb))
                    throw new XsltStaticException("XTSE3058", $"The overriding declaration of the {cid} matches no component of the used package");
                if (lb.Visibility is not (Visibility.Public or Visibility.Abstract))
                    throw new XsltStaticException("XTSE3060", $"The {cid} of the used package is {lb.Visibility}, which cannot be overridden");
                if (lb.Declaring.Info.Components.TryGetValue(cid, out var originalComponent) && originalComponent.Element != null)
                    Compatibility.Check(decl, originalComponent.Element, cid.Kind);
                // The visibility of an overriding component is the one it declares, else private; an implicit package exposes its named templates.
                var declared = VisibilityText.Parse(decl.Attribute("visibility")?.Value) ?? (!u.Info.IsExplicit && cid.Kind == ComponentKind.Template ? Visibility.Public : Visibility.Private);
                var binding = new Binding(cid, declared, lb.Declaring) { Use = use, Overridden = true };
                u.Table[cid] = binding;
                use.Items.Add(new OverrideItem(decl, binding));
            }
        }

        // Functions and variables must be known to the expressions of the package before any of them is compiled.
        foreach (var b in u.Table.Values)
        {
            if (b.Use == null) continue;
            var cc = u.Cc;
            if (b.Id.Kind == ComponentKind.Function)
            {
                var key = (b.Id.Name, b.Id.Arity);
                var slot = b.Declaring.Cc.UserFunctions[key];
                cc.UserFunctions[key] = slot;
                UserFunctions.RegisterSlot(cc, b.Id.Name, b.Id.Arity, slot);
                if (b.Declaring.Cc.Functions.TryGetSignature(b.Id.Name, b.Id.Arity, out var signature)) cc.Functions.RegisterSignature(b.Id.Name, b.Id.Arity, signature);
            }
            else if (b.Id.Kind == ComponentKind.Variable) cc.GlobalVariableNames.Add(b.Id.Name);
        }
    }

    /// <summary>The abstract components of a package cannot be invoked (XTDE3052) unless a using package overrides them, which replaces the compiled object.</summary>
    private static void MarkAbstract(PackageInstance u)
    {
        foreach (var c in u.Info.Components.Values)
        {
            if (c.Declared != Visibility.Abstract) continue;
            switch (c.Id.Kind)
            {
                case ComponentKind.Function:
                    if (u.Cc.UserFunctions.TryGetValue((c.Id.Name, c.Id.Arity), out var slot) && slot.Winner is { } f) f.IsAbstract = true;
                    break;
                case ComponentKind.Template:
                    if (u.Cc.NamedTemplates.TryGetValue(c.Id.Name, out var t)) t.Rule.IsAbstract = true;
                    break;
                case ComponentKind.Variable:
                    foreach (var g in u.Cc.Globals.Where(g => g.Name == c.Id.Name)) g.IsAbstract = true;
                    break;
                case ComponentKind.AttributeSet:
                    if (u.Cc.AttributeSets.TryGetValue(c.Id.Name, out var parts)) foreach (var part in parts) part.IsAbstract = true;
                    break;
            }
        }
    }

    /// <summary>A template rule of the package itself cannot be added to a mode of a used package: that is what xsl:override is for (XTSE3050).</summary>
    private static void CheckOwnRules(PackageInstance u)
    {
        foreach (var d in u.Declarations)
        {
            var el = d.Element;
            if (el.Name != XsltNs.Xsl + "template" || el.Attribute("match") == null) continue;
            foreach (var (mode, owner) in PackageInfo.UsedModes([el]))
                if (ReferenceEquals(owner, el) && u.Table.TryGetValue(new ComponentId(ComponentKind.Mode, mode), out var b) && b.Use != null)
                    throw new XsltStaticException("XTSE3050", $"The package adds a template rule to the mode {mode} of a used package outside xsl:override");
        }
    }

    // ---------------------------------------------------------------- overriding declarations

    private static string NextOriginalName(PackageInstance u) => "original-" + (u.Cc.NamedTemplates.Count + u.Cc.AttributeSets.Count + u.Uses.Count);

    private void CompileOverrides(PackageInstance u)
    {
        var cc = u.Cc;
        int order = 1_000_000;
        foreach (var use in u.Uses)
        {
            foreach (var item in use.Items)
            {
                var decl = item.Declaration;
                var d = new Declaration(decl, u.OverridePrecedence, order++, 0);
                var scope = cc.RootScopeFor(decl);
                var binding = item.Binding;
                bool hasOriginal = binding != null && binding.Declaring.Table.TryGetValue(binding.Id, out var original) && original.Visibility == Visibility.Public;
                switch (decl.Name.LocalName)
                {
                    case "function":
                    {
                        var key = (binding!.Id.Name, binding.Id.Arity);
                        var slot = cc.UserFunctions[key];
                        var previous = slot.Winner;
                        if (previous != null) { previous.Owner ??= binding.Declaring.Handle; slot.Overridden = previous; }   // the replaced function keeps running in its own package
                        if (hasOriginal && previous != null)
                        {
                            var library = cc.Functions.Clone();
                            library.Register(PackageLinker.OriginalName, key.Arity, (dc, args) =>
                            {
                                if (!dc.TryGetVariable(Runtime.RunHolder.VariableName, out var h) || h is not Runtime.RunHolder holder)
                                    throw new XsltDynamicException("XTDE0000", "A stylesheet function was called outside a transformation");
                                return previous.Call(holder.Run, args);
                            });
                            library.RegisterLookupOverride(PackageLinker.OriginalName, key.Arity, _ => null);   // function-lookup does not find xsl:original
                            scope = scope.WithFunctions(library);
                        }
                        InstructionRegistry.CompileDeclaration(cc, d, scope);
                        if (slot.Winner is { } w && !ReferenceEquals(w, previous)) w.Owner = u.Handle;
                        break;
                    }
                    case "template":
                    {
                        if (binding != null && hasOriginal) RewriteOriginal(u, decl, binding);
                        if (decl.Attribute("match") != null) CheckOverrideModes(u, decl);
                        var ruleSnapshot = SnapshotRules(cc);
                        InstructionRegistry.CompileDeclaration(cc, d, scope);
                        foreach (var (mode, entry) in NewRules(cc, ruleSnapshot))
                        {
                            entry.Rule.Owner = u.Handle;
                            item.Rules.Add((mode, entry));
                            if (mode is { } m) CheckOverridableMode(use, m);
                        }
                        if (binding != null && cc.NamedTemplates.TryGetValue(binding.Id.Name, out var tpl)) tpl.Rule.Owner = u.Handle;
                        break;
                    }
                    case "variable":
                    case "param":
                    {
                        if (hasOriginal) scope = scope.WithVariable(PackageLinker.OriginalName);
                        InstructionRegistry.CompileDeclaration(cc, d, scope);
                        var g = cc.Globals.LastOrDefault(x => x.Name == binding!.Id.Name && x.Precedence == u.OverridePrecedence);
                        if (g != null) g.Owner = u.Handle;
                        break;
                    }
                    case "attribute-set":
                    {
                        if (hasOriginal) RewriteOriginal(u, decl, binding!);
                        InstructionRegistry.CompileDeclaration(cc, d, scope);
                        if (cc.AttributeSets.TryGetValue(binding!.Id.Name, out var parts)) foreach (var p in parts) p.Owner = u.Handle;
                        break;
                    }
                }
            }
        }
    }

    /// <summary>The template rules registered so far (to find those that an overriding declaration adds).</summary>
    private static Dictionary<QName, int> SnapshotRules(CompileContext cc)
    {
        var snapshot = new Dictionary<QName, int> { [AllModes] = cc.AllModeRules.Count };
        foreach (var (mode, list) in cc.ModeRules) snapshot[mode] = list.Count;
        return snapshot;
    }

    private static readonly QName AllModes = new("", "#all");

    private static IEnumerable<(QName? Mode, RuleEntry Entry)> NewRules(CompileContext cc, Dictionary<QName, int> before)
    {
        for (int i = before[AllModes]; i < cc.AllModeRules.Count; i++) yield return (null, cc.AllModeRules[i]);
        foreach (var (mode, list) in cc.ModeRules)
            for (int i = before.TryGetValue(mode, out int n) ? n : 0; i < list.Count; i++) yield return (mode, list[i]);
    }

    /// <summary>XTSE3440: a template rule in xsl:override names modes explicitly (not #all, #unnamed or the unnamed default mode).</summary>
    private static void CheckOverrideModes(PackageInstance u, XElement template)
    {
        var defaultMode = ModeSyntax.DefaultModeOf(template);
        string? attr = template.Attribute("mode")?.Value;
        if (attr == null)
        {
            if (defaultMode == ModeNames.Default) throw new XsltStaticException("XTSE3440", "A template rule in xsl:override needs a mode attribute (the default mode is the unnamed mode)");
            return;
        }
        foreach (var tok in attr.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
        {
            if (tok is "#all" or "#unnamed" || (tok == "#default" && defaultMode == ModeNames.Default))
                throw new XsltStaticException("XTSE3440", $"The mode '{tok}' is not allowed on a template rule in xsl:override");
        }
    }

    /// <summary>A template rule in xsl:override needs a public mode in the used package (what the using package accepted it as does not matter).</summary>
    private static void CheckOverridableMode(UseLink use, QName mode)
    {
        if (!use.Library.Table.TryGetValue(new ComponentId(ComponentKind.Mode, mode), out var b))
            throw new XsltStaticException("XTSE3058", $"The template rule in xsl:override names the mode {mode}, which the used package does not have");
        if (b.Visibility != Visibility.Public)
            throw new XsltStaticException("XTSE3060", $"The template rule in xsl:override names the mode {mode}, whose visibility in the used package is {b.Visibility}");
    }

    /// <summary>
    /// <c>xsl:original</c> in an overriding named template or attribute set is a reference to the component that was overridden: it is renamed to a hidden
    /// component of the using package that holds the original (one for each overriding declaration).
    /// </summary>
    private static bool RewriteOriginal(PackageInstance u, XElement decl, Binding binding)
    {
        bool any = false;
        string unique = NextOriginalName(u);
        var hidden = new QName("urn:xslt-transform:original", unique);
        string lexical = $"Q{{{hidden.Namespace}}}{hidden.Local}";
        if (decl.Name.LocalName == "template")
        {
            foreach (var call in decl.DescendantsAndSelf(XsltNs.Xsl + "call-template").Where(c => IsOriginal(c.Attribute("name")?.Value, c)))
            {
                call.SetAttributeValue("name", lexical);
                any = true;
            }
            if (any && binding.Declaring.Cc.NamedTemplates.TryGetValue(binding.Id.Name, out var original))
                u.Cc.NamedTemplates[hidden] = (original.Rule, -1);
        }
        else if (decl.Attribute("use-attribute-sets") is { } uses)
        {
            var tokens = uses.Value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Select(t => IsOriginal(t, decl) ? lexical : t).ToList();
            if (tokens.Contains(lexical))
            {
                uses.Value = string.Join(' ', tokens);
                if (binding.Declaring.Cc.AttributeSets.TryGetValue(binding.Id.Name, out var parts)) u.Cc.AttributeSets[hidden] = parts;
                any = true;
            }
        }
        return any;
    }

    private static bool IsOriginal(string? lexical, XElement context)
    {
        if (lexical == null) return false;
        string s = lexical.Trim();
        int colon = s.IndexOf(':');
        return colon > 0 && s[(colon + 1)..] == "original" && context.GetNamespaceOfPrefix(s[..colon])?.NamespaceName == XsltNs.Uri;
    }

    // ---------------------------------------------------------------- finishing: the overridden components are replaced, the models are built

    private void Finish(PackageInstance u, List<PackageInstance> order, bool isPrincipal)
    {
        foreach (var use in u.Uses)
        {
            ApplyOverrides(u, use);
            Finish(use.Library, order, isPrincipal: false);
        }
        var link = new PackageLink { Handle = u.Handle };
        Inject(u, link);
        PackageLinker.AssignOwner(u.Cc, u.Handle);

        if (isPrincipal)
        {
            // A package that still contains an abstract component cannot be the top-level package.
            foreach (var b in u.Table.Values)
                if (b.Visibility == Visibility.Abstract) throw new XsltStaticException("XTSE3080", $"The top-level package contains the abstract {b.Id}");
            foreach (var b in u.Table.Values)
                if (b.Use != null && b.Id.Kind == ComponentKind.Mode && b.Visibility is Visibility.Public or Visibility.Final) u.Info.AcceptedModes.Add(b.Id.Name);
            PackageLinker.ApplyVisibility(u);
            link.UsedPackages.AddRange(order.Select(i => i.Model!));
        }
        u.Model = StylesheetCompiler.Build(u.Cc, u.Info, link, u.Declarations);
        u.Handle.Index = order.Count;
        order.Add(u);
    }

    /// <summary>Puts the overriding declarations of a use into the compiled objects of the package that declares the overridden components.</summary>
    private static void ApplyOverrides(PackageInstance u, UseLink use)
    {
        foreach (var item in use.Items)
        {
            var b = item.Binding;
            if (b != null)
            {
                var declaring = b.Declaring;
                switch (b.Id.Kind)
                {
                    case ComponentKind.Template:
                        if (declaring.Cc.NamedTemplates.TryGetValue(b.Id.Name, out var replaced)) replaced.Rule.Owner ??= declaring.Handle;
                        if (u.Cc.NamedTemplates.TryGetValue(b.Id.Name, out var tpl)) declaring.Cc.NamedTemplates[b.Id.Name] = tpl;
                        break;
                    case ComponentKind.Variable:
                    {
                        var replacement = u.Cc.Globals.LastOrDefault(g => g.Name == b.Id.Name && g.Precedence == u.OverridePrecedence);
                        if (replacement == null) break;
                        replacement.Original = declaring.Cc.Globals.Where(g => g.Name == b.Id.Name).OrderByDescending(g => g.Precedence).FirstOrDefault();
                        if (replacement.Original != null) replacement.Original.Owner ??= declaring.Handle;
                        declaring.Cc.Globals.RemoveAll(g => g.Name == b.Id.Name);
                        declaring.Cc.Globals.Add(replacement);
                        u.Cc.Globals.Remove(replacement);
                        break;
                    }
                    case ComponentKind.AttributeSet:
                        if (u.Cc.AttributeSets.TryGetValue(b.Id.Name, out var parts))
                        {
                            // The overriding set may use xsl:original: the hidden set that holds the original parts must exist in the declaring package as well.
                            if (declaring.Cc.AttributeSets.TryGetValue(b.Id.Name, out var originalParts))
                            {
                                foreach (var p in originalParts) p.Owner ??= declaring.Handle;
                                foreach (var part in parts)
                                    foreach (var used in part.Uses)
                                        if (used.Namespace == "urn:xslt-transform:original") declaring.Cc.AttributeSets[used] = originalParts;
                            }
                            declaring.Cc.AttributeSets[b.Id.Name] = parts;
                        }
                        break;
                }
            }
            foreach (var (mode, entry) in item.Rules)
            {
                PackageInstance? target = mode == null ? null : use.Library.Table[new ComponentId(ComponentKind.Mode, mode.Value)].Declaring;
                if (target == null) use.Library.Cc.AllModeRules.Add(entry);
                else
                {
                    if (!target.Cc.ModeRules.TryGetValue(mode!.Value, out var list)) target.Cc.ModeRules[mode.Value] = list = [];
                    list.Add(entry);
                }
            }
        }
    }

    /// <summary>Gives the package the components of the used packages that are bound at run time: named templates, attribute sets, variables and modes.</summary>
    private static void Inject(PackageInstance u, PackageLink link)
    {
        foreach (var b in u.Table.Values)
        {
            if (b.Use == null || b.Declaring == u) continue;
            var declaring = b.Declaring;
            switch (b.Id.Kind)
            {
                case ComponentKind.Template:
                    if (!b.Overridden && declaring.Cc.NamedTemplates.TryGetValue(b.Id.Name, out var tpl)) u.Cc.NamedTemplates[b.Id.Name] = tpl;
                    break;
                case ComponentKind.AttributeSet:
                    if (!b.Overridden && declaring.Cc.AttributeSets.TryGetValue(b.Id.Name, out var parts)) u.Cc.AttributeSets[b.Id.Name] = parts;
                    break;
                case ComponentKind.Variable:
                    link.ImportedVariables.Add((b.Id.Name, declaring.Handle));
                    break;
                case ComponentKind.Mode:
                {
                    if (!u.Cc.ModeRules.TryGetValue(b.Id.Name, out var rules)) u.Cc.ModeRules[b.Id.Name] = rules = [];
                    var present = new HashSet<RuleEntry>(rules, ReferenceEqualityComparer.Instance);
                    if (declaring.Cc.ModeRules.TryGetValue(b.Id.Name, out var inherited))
                        foreach (var e in inherited) if (present.Add(e)) rules.Add(e);
                    foreach (var e in declaring.Cc.AllModeRules) if (present.Add(e)) rules.Add(e);
                    if (declaring.Model != null) link.InheritedModes[b.Id.Name] = declaring.Model.ModeTable.Get(b.Id.Name);
                    break;
                }
            }
        }
    }
}
