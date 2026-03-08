using Xslt.Transform.Compilation;

namespace Xslt.Transform;

/// <summary>A compiled stylesheet. Immutable and safe to share between threads; each run uses its own <see cref="XsltTransformation"/>.</summary>
public sealed class XsltExecutable
{
    internal StylesheetModel Model { get; }

    internal XsltSecurityOptions Security { get; }
    internal string? BaseUri { get; }

    internal XsltExecutable(StylesheetModel model, XsltSecurityOptions security, string? baseUri) { Model = model; Security = security; BaseUri = baseUri; }

    /// <summary>Creates the per-run state (cheap).</summary>
    public XsltTransformation CreateTransformation() => new(this);
}
