using System.Xml.Linq;
using Xslt.Transform.Compilation;
using Xslt.Transform.Output;
using Xslt.Transform.Runtime;

namespace Xslt.Transform.Static;

/// <summary>
/// Instructions this processor does not implement: elements of a later XSLT version in forwards-compatible mode and extension
/// instructions (XSLT 2.0 sections 3.9 and 18.2). Their <c>xsl:fallback</c> children are evaluated instead; an extension
/// instruction without fallback is the dynamic error XTDE1450 when (and only when) it is evaluated.
/// </summary>
internal static class FallbackInstructions
{
    /// <summary>Compiles an unknown XSLT element (forwards-compatible behavior) or an extension element.</summary>
    public static Instruction Compile(CompileContext cc, XElement el, Scope scope, bool extension)
    {
        var fallbacks = new List<SequenceConstructor>();
        foreach (var f in el.Elements(XsltNs.Xsl + "fallback"))
            fallbacks.Add(cc.Body(f, scope.Enter(f)));
        if (fallbacks.Count > 0) return new Concatenation(fallbacks.ToArray());
        if (!extension) throw new XsltStaticException("XTSE0010", $"Unknown XSLT element xsl:{el.Name.LocalName}");
        return new Unavailable(el.Name.LocalName);
    }

    /// <summary>The instruction compiled for an <c>xsl:fallback</c> that is evaluated as an ordinary instruction: it does nothing.</summary>
    public static readonly Instruction Ignored = new Concatenation([]);

    private sealed class Concatenation(SequenceConstructor[] parts) : Instruction
    {
        public override void Execute(ExecContext ctx, IResultSink output)
        {
            foreach (var p in parts) p.Execute(ctx, output);
        }
    }

    private sealed class Unavailable(string name) : Instruction
    {
        public override void Execute(ExecContext ctx, IResultSink output) =>
            throw new XsltDynamicException("XTDE1450", $"The extension instruction '{name}' is not available and has no xsl:fallback");
    }
}
