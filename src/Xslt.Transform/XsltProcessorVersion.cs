namespace Xslt.Transform;

/// <summary>The XSLT version whose rules the processor follows where XSLT 2.0 and 3.0 differ.</summary>
public enum XsltProcessorVersion
{
    /// <summary>
    /// The default: the engine follows XSLT 3.0 wherever that is a superset of working 2.0 stylesheets (see xslt-architecture.md):
    /// parameters and required parameters of the initial template, an initial mode together with an initial template,
    /// <c>required="yes"</c> on function parameters, <c>xs:QName()</c> on a run-time string, <c>generate-id()</c> in static expressions.
    /// </summary>
    Xslt30,

    /// <summary>
    /// Strict XSLT 2.0 where the versions differ (the mode of the XSLT 2.0 conformance run). It only restricts behaviour that 3.0 added:
    /// it does not turn off the XSLT 3.0 syntax the engine parses (<c>xsl:mode</c>, XPath 3.0 expressions, ...).
    /// </summary>
    Xslt20,
}

public sealed partial class XsltCompilerOptions
{
    /// <summary>Which version's rules apply where XSLT 2.0 and 3.0 differ (default: <see cref="XsltProcessorVersion.Xslt30"/>).</summary>
    public XsltProcessorVersion ProcessorVersion { get; set; } = XsltProcessorVersion.Xslt30;
}
