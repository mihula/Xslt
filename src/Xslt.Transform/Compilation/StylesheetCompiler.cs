using Xslt.Transform.Instructions;
using Xslt.Transform.Serialization;
using Xslt.Transform.Templates;
using Xslt.Transform.Variables;
using Xslt.Transform.Whitespace;
using Xslt.XPath.Xdm;

namespace Xslt.Transform.Compilation;

/// <summary>Drives one compilation: load modules, collect declarations, build the immutable model.</summary>
internal sealed class StylesheetCompiler(XsltCompilerOptions options, XPath.SecurityPolicy security)
{
    public StylesheetModel Compile(Uri baseUri, Stream stylesheet)
    {
        // XSLT 3.0 (S6): the stylesheet is a package (implicit or explicit) that may use other packages, each compiled on its own.
        if (options.ProcessorVersion == XsltProcessorVersion.Xslt30)
            return new Packages.PackageCompiler(options, security).CompilePrincipal(baseUri, stylesheet);
        var cc = new CompileContext(options, security);
        var loader = new ModuleLoader(cc, security);
        loader.Load(baseUri, stylesheet);
        cc.Outputs.PrincipalVersion = OutputCollector.PrincipalVersionOf(loader.Declarations);
        DeclareNames(cc, loader.Declarations, security, baseUri.IsAbsoluteUri ? baseUri.AbsoluteUri : null);
        CompileDeclarations(cc, loader.Declarations);
        return Build(cc, null, null, loader.Declarations);
    }

    /// <summary>Pass 1: the names of the global variables and the stylesheet functions, so that every expression may refer to every global and call every function.</summary>
    internal static void DeclareNames(CompileContext cc, IEnumerable<Declaration> declarations, XPath.SecurityPolicy? security = null, string? principalBase = null)
    {
        if (cc.Options.EnableSchemaAwareness) Static.SchemaImports.Resolve(cc, declarations, security, principalBase);   // SC8: the schema components must be known before any expression is compiled
        foreach (var d in declarations)
        {
            var el = d.Element;
            if (el.Name == XsltNs.Xsl + "function") { Functions.User.UserFunctions.Predeclare(cc, el); continue; }
            if (el.Name.Namespace != XsltNs.Xsl || el.Name.LocalName is not ("variable" or "param")) continue;
            var scope = cc.RootScopeFor(el);
            cc.GlobalVariableNames.Add(scope.ResolveQName(CompileContext.RequiredAttr(el, "name"), false, el));
        }
    }

    /// <summary>Pass 2: compiles every declaration (imported modules first, so later registrations win ties by order).</summary>
    internal static void CompileDeclarations(CompileContext cc, IEnumerable<Declaration> declarations)
    {
        var all = declarations as IReadOnlyList<Declaration> ?? declarations.ToList();
        // Namespace aliases must be known before any literal result element is compiled.
        foreach (var d in all)
            if (d.Element.Name == XsltNs.Xsl + "namespace-alias") InstructionRegistry.CompileDeclaration(cc, d, cc.RootScopeFor(d.Element));
        cc.Aliases.Resolve();
        foreach (var d in all)
            if (d.Element.Name != XsltNs.Xsl + "namespace-alias") { cc.Options.ThrowIfCancelled(); InstructionRegistry.CompileDeclaration(cc, d, cc.RootScopeFor(d.Element)); }   // RT-05: and between declarations
    }

    /// <summary>Builds the immutable model from what the declaration handlers registered. <paramref name="link"/> (S6) carries what a package acquired from the packages it uses.</summary>
    internal static StylesheetModel Build(CompileContext cc, Packages.PackageInfo? package, Packages.PackageLink? link = null, IReadOnlyList<Declaration>? declarations = null)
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
        CheckAttributeSets(cc, sets, link?.Handle);

        cc.DecimalFormats.Resolve();
        var outputs = cc.Outputs.Build();
        var principalOutput = outputs.Unnamed with { ImplicitXhtmlAsXml = cc.Outputs.PrincipalVersion == "1.0" };
        var modeTable = Modes.ModeDeclarations.Build(cc);
        if (link != null) modeTable = modeTable.WithInherited(link.InheritedModes);
        if (cc.SchemaSet != null) Static.SchemaImports.CheckStrictModePatterns(cc, modeTable);
        // Phase 6: the streamability analysis of this package (a no-op unless XsltCompilerOptions.EnableStreamabilityAnalysis is set at XSLT 3.0); throws XTSE3430.
        var streamability = Streaming.Analysis.StreamabilityPass.Run(cc, declarations);
        return new StylesheetModel(modes, allRules, named, globals.ToArray(), sets, SourceWhitespaceRules.Create(cc.SpaceRules, cc.Options.ProcessorVersion == XsltProcessorVersion.Xslt30), principalOutput)
        {
            Outputs = outputs,
            Keys = Keys.KeySet.Build(cc.Keys),
            FailOnMultipleMatch = cc.Options.OnMultipleMatch == MultipleMatchPolicy.Fail,
            DynamicEvaluationDisabled = !cc.DynamicEvaluationAllowed,
            SchemaSet = cc.SchemaSet,
            StripInputAnnotations = cc.StripInputAnnotations,
            SchemaAware = cc.Options.EnableSchemaAwareness,
            ProcessorVersion = cc.Options.ProcessorVersion,
            ModeTable = modeTable,
            Streamability = streamability ?? Streaming.Analysis.StreamabilityMap.Empty,
            StreamingExecution = cc.Options.EnableStreaming && cc.Options.ProcessorVersion == XsltProcessorVersion.Xslt30,
            Accumulators = Accumulators.AccumulatorDefinition.Build(cc, modeTable),
            GlobalContextItem = cc.StaticDecls.GlobalContextItem,
            UserFunctions = cc.UserFunctions,
            Package = package,
            Handle = link?.Handle,
            UsedPackages = link?.UsedPackages ?? [],
            ImportedVariables = link?.ImportedVariables ?? [],
        };
    }

    private static RuleEntry[] Sort(IEnumerable<RuleEntry> rules) =>
        rules.OrderByDescending(r => r.Precedence).ThenByDescending(r => r.Priority).ThenByDescending(r => r.Order).ThenByDescending(r => r.Alternative).ToArray();

    private static void CheckAttributeSets(CompileContext cc, Dictionary<QName, AttributeSet> sets, Packages.PackageHandle? package)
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
            if (!sets.TryGetValue(n, out var set)) { state[n] = 2; return; }   // S6: a set that an acquired attribute set uses may be hidden in this package
            // S6: the parts of another package are not followed (an override can close a cycle through them: that is found at run time).
            foreach (var part in set.Parts) if (part.Owner == null || part.Owner == package) foreach (var u in part.Uses) Visit(u);
            state[n] = 2;
        }
        foreach (var n in sets.Keys) Visit(n);
    }
}
