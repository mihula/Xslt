using System.Runtime.CompilerServices;
using Xslt.Transform.Keys;
using Xslt.Transform.Runtime;
using Xslt.XPath.Evaluation;
using Xslt.XPath.Xdm;
using Xslt.XPath;

namespace Xslt.Transform.Grouping;

/// <summary>
/// Per-run state of the sorting/grouping/key package: the current group and grouping key of the innermost active
/// <c>xsl:for-each-group</c> (dynamic, like the XSLT dynamic context) and the key indexes. It is bound once in the global
/// dynamic context as a reserved variable (an empty sequence) so that XPath functions, which only see the
/// <see cref="DynamicContext"/>, can reach it; instructions reach it through <see cref="For"/>.
/// </summary>
internal sealed class DynamicState : ISequence
{
    void ISequence.Seal() { }
    public static readonly QName VariableName = new("urn:xslt-transform:internal", "dynamic-state");

    private static readonly ConditionalWeakTable<RunState, DynamicState> States = new();

    public RunState Run { get; }
    /// <summary>The current group (null when absent).</summary>
    public ISequence? CurrentGroup { get; set; }
    /// <summary>The current grouping key (null when absent, always for positional grouping).</summary>
    public ISequence? CurrentGroupingKey { get; set; }
    public KeyIndexes Keys { get; } = new();

    public DynamicState(RunState run)
    {
        Run = run;
        States.AddOrUpdate(run, this);
    }

    public static DynamicState For(RunState run) => States.TryGetValue(run, out var s) ? s : new DynamicState(run);

    /// <summary>The state bound in <paramref name="c"/> (see <see cref="XsltTransformation"/>); XPDY0002 when the context is not an XSLT run.</summary>
    public static DynamicState From(DynamicContext c) =>
        c.TryGetVariable(VariableName, out var v) && v is DynamicState s ? s : throw new XPathDynamicException("XPDY0002", "No XSLT transformation is running");

    public int Count => 0;
    public IItem this[int index] => throw new ArgumentOutOfRangeException(nameof(index));
    public IEnumerator<IItem> GetEnumerator() { yield break; }
    System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
}
