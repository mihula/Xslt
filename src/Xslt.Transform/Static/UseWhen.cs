using System.Xml.Linq;
using Xslt.Transform.Compilation;
using Xslt.XPath.Evaluation;
using Xslt.XPath.Functions;
using Xslt.XPath.Parsing;
using Xslt.XPath.Xdm;
using Xslt.XPath;

namespace Xslt.Transform.Static;

/// <summary>
/// Static evaluation of <c>[xsl:]use-when</c> (XSLT 2.0 section 3.12). The expression is compiled and evaluated while the
/// stylesheet is still being loaded: no context item, no variables except the static parameters supplied through
/// <see cref="XsltCompilerOptions.StaticParameters"/>, and the functions of the XPath library plus the four XSLT availability
/// functions (<c>system-property</c>, <c>function-available</c>, <c>element-available</c>, <c>type-available</c>), which are
/// answered from compile-time knowledge.
/// </summary>
internal static class UseWhen
{
    /// <summary>True if the element has no use-when attribute or the attribute evaluates to true.</summary>
    public static bool IsIncluded(CompileContext cc, XElement el)
    {
        var attr = el.Attribute(Scope.StdAttr(el, "use-when"));
        if (attr == null) return true;
        return Atomics.EffectiveBooleanValue(EvaluateStatic(cc, attr.Value, cc.RootScopeFor(el), el));
    }

    /// <summary>
    /// Evaluates an expression at compile time (no focus, the static variables declared so far): <c>use-when</c>, shadow attributes and
    /// static variables. In XSLT 2.0 mode the variables are the supplied static parameters, in XSLT 3.0 mode the static
    /// <c>xsl:param</c> and <c>xsl:variable</c> declarations that precede the expression.
    /// </summary>
    internal static ISequence EvaluateStatic(CompileContext cc, string text, Scope scope, XElement el)
    {
        try
        {
            // The static base URI: xml:base of the element or its ancestors when that is absolute, else the module URI.
            var expression = Compile(cc, text, scope, Functions.Defined.BaseUris.IsAbsolute(scope.Ns.BaseUri) ? scope.Ns.BaseUri : el.BaseUri);
            var dc = new DynamicContext();
            foreach (var (name, value) in StaticVariables(cc)) dc.SetVariable(name, value);
            // A static expression runs under the policy of the compilation: what fn:doc, fn:unparsed-text*, fn:json-doc and fn:transform read is below the directory of the module
            // (not of an xml:base) and the directories of the policy; in the stylesheet of a nested run, below the roots of its caller. The scope is built on the first read.
            var policy = cc.Options.Security?.Build() ?? global::Xslt.XPath.Security.SecurityPolicy.Restricted;
            dc.SetRootedSecurity(policy, el.Document?.BaseUri is { Length: > 0 } module ? module : null, Functions.NestedCompilation.ScopeOf(cc.Options, policy));
            // XQ8: with the XQuery engine installed, fn:load-xquery-module in a static expression runs under the compiler's policy (nothing is built without an engine).
            if (XQueryHookRegistry.RunFactory != null && XQueryHookRegistry.ForRun(policy, null) is { } xqueryLoader) dc.XQueryLoader = xqueryLoader;
            dc.AttachBudget(cc.Options.CompileToken);   // RT-05: a cancelled compilation also stops a static expression that is still running
            return expression.Evaluate(dc);
        }
        catch (XPathStaticException e) { throw XsltStaticException.FromXPath(e); }
        catch (XPathErrorException e) { throw XsltStaticException.FromXPath(e); }
    }

    private static IEnumerable<KeyValuePair<QName, ISequence>> StaticVariables(CompileContext cc) =>
        cc.Options.ProcessorVersion == XsltProcessorVersion.Xslt30 ? cc.StaticDecls.Values : cc.Options.StaticParameters;

    private static XPathExpression Compile(CompileContext cc, string text, Scope scope, string baseUri)
    {
        var b = StaticContext.CreateBuilder().Functions(cc.StaticFunctions).MaxExpressionDepth(cc.MaxExpressionDepth);
        foreach (var (prefix, uri) in scope.Ns.Namespaces)
            if (prefix.Length > 0) b.AddNamespace(prefix, uri);
        b.DefaultElementNamespace(scope.Ns.XPathDefaultNamespace);
        b.BaseUri(baseUri.Length > 0 ? baseUri : (scope.Ns.BaseUri.Length > 0 ? scope.Ns.BaseUri : null));
        b.XPath10Compatibility(scope.Backwards);
        if (cc.Options.ProcessorVersion == XsltProcessorVersion.Xslt30) b.LanguageVersion(XPathLanguageVersion.XPath31);   // S4: maps and arrays in use-when and static variables
        foreach (var (name, _) in StaticVariables(cc)) b.AddVariable(name);
        StaticFunctions.AddTo(b, cc, scope);
        var sc = b.Build();
        for (int attempt = 0; ; attempt++)
        {
            try { return XPathExpression.Compile(text, sc); }
            catch (XPathStaticException e) when (scope.Backwards && attempt < 64 && FallbackFunctions.TryRegister(e, scope, ref sc)) { }
        }
    }
}

/// <summary>The XSLT functions that <c>use-when</c> expressions may call (the stylesheet is not fully known yet).</summary>
internal static class StaticFunctions
{
    public static void AddTo(StaticContext.Builder b, CompileContext cc, Scope scope)
    {
        b.AddFunction(new QName(FunctionLibrary.FnNamespace, "system-property"), 1, 1, (c, a) =>
        {
            var name = ResolveLexical(Arg(a[0]), scope, false, "XTDE1390");
            return XsString.Of(name.Namespace == XsltNs.Uri ? Functions.Defined.XsltFunctionSet.XsltProperty(name.Local, cc.Options.ProcessorVersion, cc.Functions, !cc.DynamicEvaluationAllowed, cc.Options.SchemaAware && (cc.SchemaSet ?? cc.Options.SchemaSet) != null) : "");
        });
        b.AddFunction(new QName(FunctionLibrary.FnNamespace, "function-available"), 1, 2, (c, a) =>
        {
            var name = ResolveLexical(Arg(a[0]), scope, true, "XTDE1400");
            bool found;
            if (a.Length == 2)
            {
                int arity = int.Parse(Atomics.AtomizeItem(a[1][0]).StringValue, System.Globalization.CultureInfo.InvariantCulture);
                found = c.Functions.TryGet(name, arity, out _);
            }
            else
            {
                found = false;
                for (int arity = 0; arity <= 16 && !found; arity++) found = c.Functions.TryGet(name, arity, out _);
            }
            return XsBoolean.Of(found);
        });
        b.AddFunction(new QName(FunctionLibrary.FnNamespace, "element-available"), 1, 1, (c, a) =>
        {
            var name = ResolveLexical(Arg(a[0]), scope, false, "XTDE1440", defaultNamespaceApplies: true);
            return XsBoolean.Of(name.Namespace == XsltNs.Uri && InstructionRegistry.HasInstruction(name.Local, cc.Options.ProcessorVersion));
        });
        // Resources cannot be accessed while the stylesheet is being compiled (XSLT 2.0 section 3.12): the availability functions say no.
        b.AddFunction(new QName(FunctionLibrary.FnNamespace, "doc-available"), 1, 1, static (_, _) => XsBoolean.False);
        b.AddFunction(new QName(FunctionLibrary.FnNamespace, "unparsed-text-available"), 1, 2, static (_, _) => XsBoolean.False);
        b.AddFunction(new QName(FunctionLibrary.FnNamespace, "type-available"), 1, 1, (c, a) =>
        {
            var name = ResolveLexical(Arg(a[0]), scope, false, "XTDE1428", defaultNamespaceApplies: true);
            return XsBoolean.Of(HostSchema(cc) is { } schema ? schema.TryGetType(name, out _) : IsKnownType(name));   // SC8: imported schemas are in scope once resolved
        });
    }

    /// <summary>The schema components visible to <c>type-available</c> in <c>use-when</c> (SC8): the resolved set, else the host's; null for a basic compilation. Typed as the interface so that the default path does not load Xslt.Schema.</summary>
    private static Xslt.XPath.Schema.ISchemaContext? HostSchema(CompileContext cc) => cc.SchemaSet ?? (cc.Options.SchemaAware ? Validation.SchemaBridge.HostSet(cc.Options) : null);

    private static string Arg(ISequence s)
    {
        if (s.Count != 1) throw new XPathDynamicException("XPTY0004", "A single string argument is required");
        return Atomics.AtomizeItem(s[0]).StringValue;
    }

    private static bool IsKnownType(QName name)
    {
        // The constructor-type check of the XPath static checker answers this: an unknown atomic type is XPST0051.
        try
        {
            var sc = StaticContext.CreateBuilder().AddNamespace("t", name.Namespace.Length == 0 ? "urn:none" : name.Namespace).Build();
            _ = XPathExpression.Compile(name.Namespace.Length == 0 ? $"() instance of {name.Local}?" : $"() instance of t:{name.Local}?", sc);
            return true;
        }
        catch (XPathErrorException) { return false; }
    }

    private static QName ResolveLexical(string lexical, Scope scope, bool functionName, string errorCode, bool defaultNamespaceApplies = false)
    {
        string s = lexical.Trim();
        int colon = s.IndexOf(':');
        string prefix = colon < 0 ? "" : s[..colon];
        string local = colon < 0 ? s : s[(colon + 1)..];
        if (!XsltNs.IsNCName(local) || (colon >= 0 && !XsltNs.IsNCName(prefix)))
            throw new XPathDynamicException(errorCode, $"'{lexical}' is not a valid lexical QName");
        if (colon < 0)
        {
            if (functionName) return new QName(FunctionLibrary.FnNamespace, local);
            string ns = defaultNamespaceApplies && scope.Ns.Namespaces.TryGetValue("", out var d) ? d : "";
            return new QName(ns, local);
        }
        if (prefix == "xml") return new QName(XsltNs.XmlUri, local, prefix);
        if (!scope.Ns.Namespaces.TryGetValue(prefix, out var uri) || uri.Length == 0)
            throw new XPathDynamicException(errorCode, $"The prefix '{prefix}' is not declared");
        return new QName(uri, local, prefix);
    }
}
