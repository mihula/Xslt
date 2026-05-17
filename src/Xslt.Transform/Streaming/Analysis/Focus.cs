using System.Xml.Linq;
using Xslt.Transform.Compilation;
using Xslt.XPath.Xdm;

namespace Xslt.Transform.Streaming.Analysis;

/// <summary>The focus an expression is evaluated in (19.2 and 19.5): the posture and the static type of the context item.</summary>
internal readonly record struct Focus(Posture Posture, UType ItemType)
{
    /// <summary>A grounded context (a non-streamed item): everything navigated from it is grounded.</summary>
    public static Focus Grounded { get; } = new(Posture.Grounded, UType.Any);
    /// <summary>The context of a template rule in a streamable mode, or of xsl:source-document streamable="yes": striding.</summary>
    public static Focus Striding(UType itemType) => new(Posture.Striding, itemType);
    /// <summary>No usable context item: xsl:function bodies, xsl:on-completion, other declarations (19.5: roaming, item type U{}).</summary>
    public static Focus Roaming { get; } = new(Posture.Roaming, UType.None);
}

/// <summary>What the walker needs besides the focus: the compile context, where violations go, the variables in scope and the declaration being analysed.</summary>
internal sealed class Env(CompileContext cc, ViolationList violations, XElement? declaration = null)
{
    public CompileContext Cc { get; } = cc;
    public ViolationList Violations { get; } = violations;
    public XElement? Declaration { get; } = declaration;

    /// <summary>Variables in scope that are not grounded and motionless (19.8.8.12 says a variable reference is grounded and motionless unless it is bound to a streaming function parameter, so this only holds those).</summary>
    public Dictionary<QName, PostureSweep> Variables { get; } = [];
}
