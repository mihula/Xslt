using Xslt.XPath;
using Xslt.XPath.Security;
using Xslt.XPath.Xdm;

namespace Xslt.Transform.Output;

/// <summary>
/// RT-07: a <see cref="TreeSink"/> for a run with limits. It counts the nodes and the characters written to the one tree it builds and ends in <c>XSEC0002</c> past
/// <c>MaxNodes</c> or <c>MaxStringLength</c>, and counts one budget step per node (so a deep copy ticks and polls the clock). A run without those limits gets a plain
/// <see cref="TreeSink"/> from <c>RunState.NewTree</c>, which neither counts nor tests anything: the default path is unchanged.
/// The limit is per tree, not per run: a temporary tree is garbage once it is unreachable, and what a run holds is bounded by the trees it keeps.
/// </summary>
internal sealed class LimitedTreeSink(string? baseUri, bool standaloneRoot, long maxNodes, long maxCharacters, ExecutionBudget? budget) : TreeSink(baseUri, standaloneRoot)
{
    private long _nodes, _characters;

    private void Count(long nodes, long characters)
    {
        budget?.Tick();
        if ((_nodes += nodes) > maxNodes)
            throw SecurityPolicyException.LimitExceeded($"A constructed tree of more than {maxNodes} nodes exceeds the limit (MaxNodes)");
        if ((_characters += characters) > maxCharacters)
            throw SecurityPolicyException.LimitExceeded($"A constructed tree holding more than {maxCharacters} characters of text exceeds the limit (MaxStringLength)");
    }

    protected override void EmitStartElement(QName name, IReadOnlyList<(string Prefix, string Uri)> namespaces, IReadOnlyList<(QName Name, string Value)> attributes)
    {
        long chars = 0;
        for (int i = 0; i < attributes.Count; i++) chars += attributes[i].Value.Length;
        Count(1 + attributes.Count, chars);
        base.EmitStartElement(name, namespaces, attributes);
    }

    protected override void EmitText(string value) { Count(1, value.Length); base.EmitText(value); }
    protected override void EmitComment(string value) { Count(1, value.Length); base.EmitComment(value); }
    protected override void EmitProcessingInstruction(string target, string data) { Count(1, data.Length); base.EmitProcessingInstruction(target, data); }
}

/// <summary>RT-07: a <see cref="SequenceSink"/> whose constructed trees are <see cref="LimitedTreeSink"/>s.</summary>
internal sealed class LimitedSequenceSink(string? baseUri, long maxNodes, long maxCharacters, ExecutionBudget? budget) : SequenceSink(baseUri)
{
    protected override TreeSink NewTree(string? baseUri, bool standaloneRoot) => new LimitedTreeSink(baseUri, standaloneRoot, maxNodes, maxCharacters, budget);
}
