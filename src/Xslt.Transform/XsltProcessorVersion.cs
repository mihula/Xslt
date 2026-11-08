namespace Xslt.Transform;

/// <summary>
/// The XSLT version whose rules the processor follows (the "processor mode" of docs/xslt3-plan.md, decision 1). This enum is the
/// plan's <c>XsltLanguageVersion</c>; the name <c>XsltProcessorVersion</c> and the property <see cref="XsltCompilerOptions.ProcessorVersion"/>
/// predate the plan and are kept so that the public API stays one coherent surface. It decides (1) which XSLT elements and attributes
/// exist (the version-tagged <c>XsltSchema</c>), (2) where XSLT 2.0 and 3.0 behaviour differs, and (3) later the XPath language level.
/// </summary>
public enum XsltProcessorVersion
{
    /// <summary>
    /// The default: the engine follows XSLT 3.0 wherever that is a superset of working 2.0 stylesheets (see xslt-architecture.md):
    /// parameters and required parameters of the initial template, an initial mode together with an initial template,
    /// <c>required="yes"</c> on function parameters, <c>xs:QName()</c> on a run-time string, <c>generate-id()</c> in static expressions.
    /// The XSLT 3.0 element and attribute table applies, whatever the <c>version</c> attribute of the stylesheet says (a <c>version="2.0"</c> stylesheet may use 3.0 constructs).
    /// </summary>
    Xslt30,

    /// <summary>
    /// Strict XSLT 2.0 (the mode of the XSLT 2.0 conformance run): an XSLT 3.0-only element is XTSE0010, a 3.0-only attribute
    /// XTSE0090, <c>element-available</c> says no for 3.0 elements, and the behaviour switches that 3.0 changed follow 2.0.
    /// XPath 3.x syntax is still parsed in this mode until work package X0 gives the XPath parser a language level.
    /// </summary>
    Xslt20,
}

public sealed partial class XsltCompilerOptions
{
    /// <summary>Which version's rules apply (default: <see cref="XsltProcessorVersion.Xslt30"/>; the XSLT 2.0 conformance run sets <see cref="XsltProcessorVersion.Xslt20"/>).</summary>
    public XsltProcessorVersion ProcessorVersion { get; set; } = XsltProcessorVersion.Xslt30;
}
