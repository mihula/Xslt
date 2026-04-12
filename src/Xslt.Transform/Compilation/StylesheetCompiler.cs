using Xslt.Transform.Instructions;
using Xslt.Transform.Serialization;
using Xslt.Transform.Templates;
using Xslt.Transform.Variables;
using Xslt.Transform.Whitespace;
using Xslt.XPath.Xdm;

namespace Xslt.Transform.Compilation;

/// <summary>Drives one compilation: load modules, collect declarations, build the immutable model.</summary>
internal sealed class StylesheetCompiler(XsltCompilerOptions options, XsltSecurityOptions security)
{
    public StylesheetModel Compile(Uri baseUri, Stream stylesheet)
    {
        var cc = new CompileContext(options);
        var loader = new ModuleLoader(cc, security);
        loader.Load(baseUri, stylesheet);
        cc.Outputs.PrincipalVersion = OutputCollector.PrincipalVersionOf(loader.Declarations);

        // Pass 1: names of the global variables and parameters, so that every expression may refer to every global.
        foreach (var d in loader.Declarations)
        {
            var el = d.Element;
            if (el.Name == XsltNs.Xsl + "function") { Functions.User.UserFunctions.Predeclare(cc, el); continue; }
            if (el.Name.Namespace != XsltNs.Xsl || el.Name.LocalName is not ("variable" or "param")) continue;
            var scope = cc.RootScopeFor(el);
            cc.GlobalVariableNames.Add(scope.ResolveQName(CompileContext.RequiredAttr(el, "name"), false, el));
        }

        // Namespace aliases must be known before any literal result element is compiled.
        foreach (var d in loader.Declarations)
            if (d.Element.Name == XsltNs.Xsl + "namespace-alias") InstructionRegistry.CompileDeclaration(cc, d, cc.RootScopeFor(d.Element));
        cc.Aliases.Resolve();

        // Pass 2: compile every declaration (imported modules first, so later registrations win ties by order).
        foreach (var d in loader.Declarations)
            if (d.Element.Name != XsltNs.Xsl + "namespace-alias") InstructionRegistry.CompileDeclaration(cc, d, cc.RootScopeFor(d.Element));

        return Build(cc);
    }

    private static StylesheetModel Build(CompileContext cc)
    {
        // Mode tables: the rules of a mode plus the #all rules, best first.
        var allRules = Sort(cc.AllModeRules);
        var modes = new Dictionary<QName, RuleEntry[]> { [Templates.ModeNames.Default] = Sort(cc.AllModeRules) };
        foreach (var (mode, list) in cc.ModeRules) modes[mode] = Sort(list.Concat(cc.AllModeRules));
        if (cc.ModeRules.TryGetValue(Templates.ModeNames.Default, out var def)) modes[Templates.ModeNames.Default] = Sort(def.Concat(cc.AllModeRules));

        var named = cc.NamedTemplates.ToDictionary(kv => kv.Key, kv => kv.Value.Rule);
        foreach (var site in cc.CallSites)
        {
            if (!named.TryGetValue(site.Name, out var target))
                throw new XsltStaticException("XTSE0650", $"No template named '{site.Name}' exists");
            foreach (var p in site.ParameterNames)
                if (!site.Lenient && !target.Params.Any(d => d.Name == p && !d.Tunnel))
                    throw new XsltStaticException("XTSE0680", $"The template '{site.Name}' has no parameter ${p}");
            // A required parameter must be supplied by every xsl:call-template (tunnel parameters arrive implicitly: WP-B2 must exempt them here).
            foreach (var d in target.Params)
                if (d.Required && !d.Tunnel && !site.ParameterNames.Contains(d.Name))
                    throw new XsltStaticException("XTSE0690", $"The call of template '{site.Name}' does not supply the required parameter ${d.Name}");
        }

        // Global variables: for one name the declaration with the highest import precedence wins; a tie is XTSE0630.
        var globals = new List<GlobalVariable>();
        foreach (var group in cc.Globals.GroupBy(g => g.Name))
        {
            int best = group.Max(g => g.Precedence);
            var winners = group.Where(g => g.Precedence == best).ToList();
            if (winners.Count > 1) throw new XsltStaticException("XTSE0630", $"Duplicate global variable or parameter '{group.Key}'");
            globals.Add(winners[0]);
        }

        var sets = new Dictionary<QName, AttributeSet>();
        foreach (var (name, parts) in cc.AttributeSets)
            sets[name] = new AttributeSet(name, parts.OrderBy(p => p.Precedence).ToArray());
        CheckAttributeSets(cc, sets);

        cc.DecimalFormats.Resolve();
        var outputs = cc.Outputs.Build();
        var principalOutput = outputs.Unnamed with { ImplicitXhtmlAsXml = cc.Outputs.PrincipalVersion == "1.0" };
        var modeTable = Modes.ModeDeclarations.Build(cc);
        return new StylesheetModel(modes, allRules, named, globals.ToArray(), sets, SourceWhitespaceRules.Create(cc.SpaceRules), principalOutput)
        {
            Outputs = outputs,
            Keys = Keys.KeySet.Build(cc.Keys),
            FailOnMultipleMatch = cc.Options.OnMultipleMatch == MultipleMatchPolicy.Fail,
            ProcessorVersion = cc.Options.ProcessorVersion,
            ModeTable = modeTable,
            Accumulators = Accumulators.AccumulatorDefinition.Build(cc, modeTable),
            GlobalContextItem = cc.StaticDecls.GlobalContextItem,
            UserFunctions = cc.UserFunctions,
        };
    }

    private static RuleEntry[] Sort(IEnumerable<RuleEntry> rules) =>
        rules.OrderByDescending(r => r.Precedence).ThenByDescending(r => r.Priority).ThenByDescending(r => r.Order).ThenByDescending(r => r.Alternative).ToArray();

    private static void CheckAttributeSets(CompileContext cc, Dictionary<QName, AttributeSet> sets)
    {
        foreach (var use in cc.AttributeSetUses)
            if (!sets.ContainsKey(use)) throw new XsltStaticException("XTSE0710", $"The attribute set '{use}' is not defined");
        // Circular references (XTSE0720): depth-first search over the "uses" graph.
        var state = new Dictionary<QName, int>(); // 1 = visiting, 2 = done
        void Visit(QName n)
        {
            if (state.TryGetValue(n, out int s))
            {
                if (s == 1) throw new XsltStaticException("XTSE0720", $"Circular reference in attribute set '{n}'");
                return;
            }
            state[n] = 1;
            foreach (var part in sets[n].Parts) foreach (var u in part.Uses) Visit(u);
            state[n] = 2;
        }
        foreach (var n in sets.Keys) Visit(n);
    }
}
