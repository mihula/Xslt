using Xslt.XPath.Xdm;

namespace Xslt.XPath.Evaluation;

// Seams the library cannot fulfil alone (docs/architecture.md, "Language versions and function modules"). They hang off DynamicContext, each with a default
// implementation that raises the error the function would raise without the capability. Xslt.XPath never depends on
// Xslt.Transform: the host (the XSLT engine, a test runner) installs implementations.

/// <summary>Serializes an XDM sequence to text for <c>fn:serialize</c> (work package X6).</summary>
internal interface ISerializerHook
{
    /// <param name="items">The sequence to serialize.</param>
    /// <param name="parameters">The serialization parameters (a map item or an <c>output:serialization-parameters</c> element), or null.</param>
    /// <param name="context">The dynamic context of the call.</param>
    string Serialize(ISequence items, IItem? parameters, DynamicContext context);
}

/// <summary>Reads text resources for <c>fn:unparsed-text</c>, <c>unparsed-text-lines</c>, <c>unparsed-text-available</c> and <c>fn:json-doc</c>.</summary>
public interface IUnparsedTextResolver
{
    /// <summary>Returns the decoded text of the absolute <paramref name="uri"/>; throws <see cref="XPathDynamicException"/> (FOUT1170 and friends) when it cannot be retrieved.</summary>
    string Retrieve(string uri, string? encoding, DynamicContext context);

    /// <summary>
    /// The text of the absolute <paramref name="uri"/> for <c>fn:json-doc</c>: like <see cref="Retrieve"/>, but characters that are not valid in XML are passed through
    /// to the JSON parser (F&amp;O 3.1 14.7.2) instead of being an error. The default is <see cref="Retrieve"/>.
    /// </summary>
    string RetrieveJson(string uri, DynamicContext context) => Retrieve(uri, null, context);
}

/// <summary>Supplies environment variables for <c>fn:environment-variable</c> and <c>fn:available-environment-variables</c>.</summary>
public interface IEnvironmentProvider
{
    /// <summary>The value of the variable, or null when it does not exist.</summary>
    string? GetVariable(string name);
    /// <summary>The names of all available variables.</summary>
    IReadOnlyList<string> VariableNames { get; }
}

/// <summary>Parses XML text for <c>fn:parse-xml</c> and <c>fn:parse-xml-fragment</c> (and the XML half of <c>fn:json-doc</c> helpers).</summary>
internal interface IXmlParserHook
{
    /// <summary>Parses a complete document; throws <see cref="XPathDynamicException"/> FODC0006 when it is not well-formed.</summary>
    INode ParseXml(string text, string? baseUri, DynamicContext context);
    /// <summary>Parses an XML fragment (document node with the parsed content); throws FODC0006 when it is not well-formed.</summary>
    INode ParseXmlFragment(string text, string? baseUri, DynamicContext context);
}

/// <summary>
/// Resolves a named function reference (<c>f#n</c>, <c>fn:function-lookup</c>) to a user or host function: XSLT <c>xsl:function</c>,
/// stylesheet-visible host functions. Returns a function item (a type introduced by work package X1) or null when there is none,
/// in which case the caller raises XPST0017 / returns the empty sequence.
/// </summary>
internal interface IFunctionItemResolver
{
    IItem? Resolve(QName name, int arity, DynamicContext context);
}

/// <summary>Runs an XSLT transformation for <c>fn:transform</c>; the XSLT engine installs one (see <see cref="TransformHookRegistry"/>).</summary>
internal interface ITransformHook
{
    /// <summary>Performs the transformation described by the options map and returns the result map (F&amp;O 3.1 section 14.7.1).</summary>
    ISequence Transform(XdmMap options, DynamicContext context);
}

/// <summary>Process-wide default for the <c>fn:transform</c> hook, so that contexts the XSLT engine does not create itself (static evaluation) can still use it.</summary>
internal static class TransformHookRegistry
{
    /// <summary>The hook used by a context without an explicit one; null means FOXT0004.</summary>
    public static ITransformHook? Default { get; set; }
}

/// <summary>Process-wide default for the <c>fn:parse-xml</c> hook (contexts the XSLT engine does not create, such as static evaluation, still parse XML).</summary>
internal static class XmlParserHookRegistry
{
    /// <summary>The parser used by a context without an explicit one; null means FODC0006.</summary>
    public static IXmlParserHook? Default { get; set; }
}

/// <summary>
/// Loads an XQuery library module for <c>fn:load-xquery-module</c> (F&amp;O 3.1 section 14.7.2, work package XQ8). <c>Xslt.XQuery</c> implements it (<c>XQueryModuleHost</c>);
/// without an installed engine the default raises FOQM0006.
/// </summary>
internal interface IXQueryModuleLoader
{
    /// <summary>Loads the library module of <paramref name="moduleUri"/> and returns the result map with the entries <c>variables</c> and <c>functions</c>.</summary>
    /// <param name="moduleUri">The target namespace of the module (the first argument; not yet checked, the loader raises FOQM0001 for the empty string).</param>
    /// <param name="options">The options map, or null for the one-argument form.</param>
    /// <param name="context">The calling context (static base URI, security policy and budget, resolvers).</param>
    XdmMap LoadModule(string moduleUri, XdmMap? options, DynamicContext context);
}

/// <summary>
/// Process-wide defaults for the <c>fn:load-xquery-module</c> hook, mirroring <see cref="TransformHookRegistry"/>. Both are null until a host calls <c>XQueryEngine.Install()</c> of
/// <c>Xslt.XQuery</c>, so <c>Xslt.XPath</c> and <c>Xslt.Transform</c> take no dependency on the XQuery engine and a host that never installs one pays nothing.
/// </summary>
internal static class XQueryHookRegistry
{
    /// <summary>The loader used by a context without an explicit one; null means FOQM0006.</summary>
    public static IXQueryModuleLoader? Default { get; set; }

    /// <summary>
    /// Creates the loader of one XSLT run from the policy and the execution budget of that run (so a nested module shares the budget and can only narrow the policy);
    /// null when no engine is installed.
    /// </summary>
    public static Func<Xslt.XPath.Security.SecurityPolicy?, Xslt.XPath.Security.ExecutionBudget?, IXQueryModuleLoader?>? RunFactory { get; set; }

    /// <summary>The loader for a run, or null when no engine is installed (one static read on the default path).</summary>
    public static IXQueryModuleLoader? ForRun(Xslt.XPath.Security.SecurityPolicy? policy, Xslt.XPath.Security.ExecutionBudget? budget) => RunFactory?.Invoke(policy, budget);

    /// <summary>Like <see cref="RunFactory"/>, with the access scope of the run: the modules the loader reads itself are read below the roots of that run (set by <c>XQueryEngine.Install</c>).</summary>
    internal static Func<Xslt.XPath.Security.SecurityPolicy?, Xslt.XPath.Security.ExecutionBudget?, Xslt.XPath.Security.AccessScope?, IXQueryModuleLoader?>? ScopedRunFactory { get; set; }

    /// <summary>The loader for a run that has an access scope; falls back to <see cref="RunFactory"/> when a host installed only that.</summary>
    internal static IXQueryModuleLoader? ForRun(Xslt.XPath.Security.SecurityPolicy? policy, Xslt.XPath.Security.ExecutionBudget? budget, Xslt.XPath.Security.AccessScope? access) =>
        ScopedRunFactory is { } scoped ? scoped(policy, budget, access) : RunFactory?.Invoke(policy, budget);
}

/// <summary>The defaults installed on every <see cref="DynamicContext"/> that has no explicit hook.</summary>
internal static class DefaultHooks
{
    public static readonly ISerializerHook Serializer = new NoSerializer();
    public static readonly IUnparsedTextResolver UnparsedText = new NoUnparsedText();
    public static readonly IEnvironmentProvider Environment = new NoEnvironment();
    public static readonly IXmlParserHook XmlParser = new NoXmlParser();
    public static readonly IFunctionItemResolver FunctionItems = new NoFunctionItems();
    public static readonly ITransformHook Transform = new NoTransform();
    public static readonly IXQueryModuleLoader XQueryLoader = new NoXQueryLoader();

    private sealed class NoXQueryLoader : IXQueryModuleLoader
    {
        public XdmMap LoadModule(string moduleUri, XdmMap? options, DynamicContext context) =>
            throw new XPathDynamicException("FOQM0006", "fn:load-xquery-module: XQuery modules are not supported by this processor");
    }

    private sealed class NoTransform : ITransformHook
    {
        public ISequence Transform(XdmMap options, DynamicContext context) =>
            throw new XPathDynamicException("FOXT0004", "fn:transform: no XSLT processor is available to the XPath engine");
    }

    private sealed class NoSerializer : ISerializerHook
    {
        public string Serialize(ISequence items, IItem? parameters, DynamicContext context) =>
            throw new XPathDynamicException("SEPM0016", "No serializer is available in this context");
    }

    private sealed class NoUnparsedText : IUnparsedTextResolver
    {
        public string Retrieve(string uri, string? encoding, DynamicContext context) =>
            throw new XPathDynamicException("FOUT1170", $"The resource '{uri}' cannot be retrieved: no text resolver is available in this context");
    }

    private sealed class NoEnvironment : IEnvironmentProvider
    {
        public string? GetVariable(string name) => null;
        public IReadOnlyList<string> VariableNames => [];
    }

    private sealed class NoXmlParser : IXmlParserHook
    {
        public INode ParseXml(string text, string? baseUri, DynamicContext context) =>
            throw new XPathDynamicException("FODC0006", "No XML parser is available in this context");
        public INode ParseXmlFragment(string text, string? baseUri, DynamicContext context) =>
            throw new XPathDynamicException("FODC0006", "No XML parser is available in this context");
    }

    private sealed class NoFunctionItems : IFunctionItemResolver
    {
        public IItem? Resolve(QName name, int arity, DynamicContext context) => null;
    }
}
