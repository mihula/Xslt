using Xslt.Schema.Components;
using Xslt.XPath.Xdm;

namespace Xslt.Schema.ContentModels;

/// <summary>Outcome class of <see cref="ContentModelMatcher.TryAccept(string, string)"/>.</summary>
internal enum MatchKind { Error, Element, Wildcard }

/// <summary>
/// Result of accepting one child element. <see cref="Declaration"/> is the declaration to validate the child against (the substituting member when
/// the child is a substitution group member); <see cref="Wildcard"/> carries the <c>processContents</c> to apply; on <see cref="MatchKind.Error"/> the matcher state is unchanged
/// and <see cref="ErrorCode"/> is the <c>cvc-complex-type.2.*</c> id.
/// </summary>
internal readonly struct MatchResult
{
    public MatchKind Kind { get; }
    public XsdElementDecl? Declaration { get; }
    public XsdWildcard? Wildcard { get; }
    public string? ErrorCode { get; }

    private MatchResult(MatchKind kind, XsdElementDecl? decl, XsdWildcard? wildcard, string? error) { Kind = kind; Declaration = decl; Wildcard = wildcard; ErrorCode = error; }
    public bool IsError => Kind == MatchKind.Error;
    internal static MatchResult ForElement(XsdElementDecl d) => new(MatchKind.Element, d, null, null);
    internal static MatchResult ForWildcard(XsdWildcard w) => new(MatchKind.Wildcard, null, w, null);
    internal static MatchResult Failure(string code) => new(MatchKind.Error, null, null, code);
}

/// <summary>An element name (or wildcard) that would be accepted next; see <see cref="ContentModelMatcher.GetExpected"/>.</summary>
internal sealed record ExpectedItem(QName? Name, XsdElementDecl? Declaration, XsdWildcard? Wildcard)
{
    public override string ToString() => Wildcard is { } w ? "##" + w.Variety + (w.Namespaces.Count > 0 ? "(" + string.Join(",", w.Namespaces) + ")" : "") : Name!.Value.ToString();
}

/// <summary>One position of the matcher: the current child of a group, the iteration counter, and for <c>xs:all</c> the set of children seen.</summary>
internal struct Frame
{
    public CNode Node;
    public int Child;
    public int Iter;
    public ulong Mask;
    public ulong[]? Ext;     // children 64.. of an xs:all; copy-on-write so that clones can share it
}

internal enum WalkMode { Match, Collect, Transitions }

/// <summary>
/// Drives a content model one child element at a time (the seam used by the validator): <see cref="Start(XsdComplexType)"/>, <see cref="TryAccept(string, string)"/> per child,
/// <see cref="CanEnd"/> at the end tag, <see cref="GetExpected"/> for messages. The model is a particle tree with occurrence counters; the state is a stack of
/// (node, child index, iteration) frames, so memory is proportional to the nesting depth, never to <c>maxOccurs</c>, and a step costs the size of the group it
/// touches. Matching is deterministic for schemas that satisfy Unique Particle Attribution (<see cref="ContentModelFactory.CheckContentModel"/>) and never backtracks.
/// A matcher is not thread-safe; reuse one per validation thread with <see cref="Start(XsdComplexType)"/>/<see cref="Reset"/> (no allocation after warm-up), and <see cref="Clone"/> it for look-ahead.
/// </summary>
internal sealed class ContentModelMatcher
{
    private readonly ContentModelFactory _factory;
    private CompiledContentModel? _model;
    private Frame[] _frames = new Frame[8];
    private int _depth;

    // scratch of one exploration (not part of the state)
    private readonly List<Frame> _cur = new(8);
    private WalkMode _mode;
    private string _ns = "", _local = "";
    private int _prefix;
    private LeafNode? _hitLeaf;
    private XsdElementDecl? _hitDecl;
    private List<LeafNode>? _collected;
    private List<(LeafNode Leaf, Frame[] Frames)>? _transitions;

    public ContentModelMatcher(ContentModelFactory factory) { _factory = factory; }

    public CompiledContentModel? Model => _model;

    /// <summary>Starts matching the children of an element of <paramref name="type"/> (resets any previous state).</summary>
    public void Start(XsdComplexType type) => Start(_factory.GetModel(type));

    public void Start(CompiledContentModel model) { _model = model; _depth = 0; }

    /// <summary>Back to the start of the current content model.</summary>
    public void Reset() => _depth = 0;

    /// <summary>An independent copy of the state (shares the compiled model; copies only the frames in use).</summary>
    public ContentModelMatcher Clone()
    {
        var c = new ContentModelMatcher(_factory);
        c.CopyStateFrom(this);
        return c;
    }

    /// <summary>Overwrites this matcher's model and position with those of <paramref name="other"/>.</summary>
    public void CopyStateFrom(ContentModelMatcher other)
    {
        _model = other._model;
        _depth = other._depth;
        if (_frames.Length < other._depth) _frames = new Frame[other._frames.Length];
        Array.Copy(other._frames, _frames, other._depth);
    }

    /// <summary>Number of frames in use (nesting depth of the current position).</summary>
    public int Depth => _depth;

    public MatchResult TryAccept(QName name) => TryAccept(name.Local, name.Namespace);

    /// <summary>Accepts the next child element if the content model allows it at this position; otherwise returns an error and leaves the state untouched.</summary>
    public MatchResult TryAccept(string localName, string namespaceUri)
    {
        var model = _model ?? throw new InvalidOperationException("Start() has not been called");
        switch (model.ContentKind)
        {
            case Xslt.XPath.Schema.ComplexContentKind.Empty: return MatchResult.Failure(ContentModelCodes.EmptyContentHasElement);
            case Xslt.XPath.Schema.ComplexContentKind.Simple: return MatchResult.Failure(ContentModelCodes.SimpleContentHasElement);
        }
        if (model.Root is null) return MatchResult.Failure(ContentModelCodes.NoElementExpected);
        _mode = WalkMode.Match; _ns = namespaceUri; _local = localName; _hitLeaf = null; _hitDecl = null;
        if (Run() && _hitLeaf is { } leaf)
        {
            if (leaf.Wildcard is { } w) return MatchResult.ForWildcard(w);
            return MatchResult.ForElement(_hitDecl!);
        }
        return MatchResult.Failure(HasAnyExpected() ? ContentModelCodes.UnexpectedElement : ContentModelCodes.NoElementExpected);
    }

    /// <summary>True when the children seen so far form a complete content (all required particles satisfied): the end tag may come now.</summary>
    public bool CanEnd()
    {
        var model = _model ?? throw new InvalidOperationException("Start() has not been called");
        var root = model.Root;
        if (root is null) return true;
        if (_depth == 0) return root.Nullable;
        for (int k = _depth - 1; k >= 0; k--)
        {
            ref var f = ref _frames[k];
            if (f.Node is LeafNode l) { if (f.Iter < l.Min) return false; continue; }
            var g = (GroupNode)f.Node;
            if (g.Kind == Compositor.Sequence)
            {
                for (int j = f.Child + 1; j < g.Children.Length; j++) if (!g.Children[j].Nullable) return false;
            }
            else if (g.Kind == Compositor.All && !AllComplete(g, in f)) return false;
            if (f.Iter < g.Min && !g.BodyNullable) return false;
        }
        return true;
    }

    /// <summary>The element names and wildcards that would be accepted next (substitution group members expanded, abstract declarations omitted).</summary>
    public IReadOnlyList<ExpectedItem> GetExpected()
    {
        var result = new List<ExpectedItem>();
        var model = _model;
        if (model?.Root is null || model.ContentKind is Xslt.XPath.Schema.ComplexContentKind.Empty or Xslt.XPath.Schema.ComplexContentKind.Simple) return result;
        _collected = new List<LeafNode>();
        _mode = WalkMode.Collect;
        Run();
        foreach (var leaf in _collected)
        {
            if (leaf.Wildcard is { } w) { result.Add(new ExpectedItem(null, null, w)); continue; }
            if (!leaf.Decl!.Abstract) result.Add(new ExpectedItem(leaf.Decl.Name, leaf.Decl, null));
            foreach (var m in leaf.Members) result.Add(new ExpectedItem(m.Name, m, null));
        }
        _collected = null;
        return result;
    }

    private bool HasAnyExpected()
    {
        _collected = new List<LeafNode>();
        _mode = WalkMode.Collect;
        Run();
        bool any = _collected.Count > 0;
        _collected = null;
        _mode = WalkMode.Match;
        return any;
    }

    // ---------------------------------------------------------------- state access for the analyzer

    internal Frame[] SnapshotFrames()
    {
        var f = new Frame[_depth];
        Array.Copy(_frames, f, _depth);
        return f;
    }

    internal void LoadFrames(CompiledContentModel model, Frame[] frames)
    {
        _model = model;
        if (_frames.Length < frames.Length) _frames = new Frame[frames.Length + 4];
        Array.Copy(frames, _frames, frames.Length);
        _depth = frames.Length;
    }

    /// <summary>All transitions out of the current state, ignoring names: (leaf, resulting frames).</summary>
    internal List<(LeafNode Leaf, Frame[] Frames)> GetTransitions()
    {
        _transitions = [];
        _mode = WalkMode.Transitions;
        Run();
        var t = _transitions;
        _transitions = null;
        return t;
    }

    // ---------------------------------------------------------------- the walk

    private bool Run()
    {
        var root = _model!.Root;
        if (root is null) return false;
        _cur.Clear();
        if (_depth == 0)
        {
            _prefix = 0;
            return Enter(root, 1);
        }
        for (int k = _depth - 1; k >= 0; k--)
        {
            var f = _frames[k];
            _prefix = k; _cur.Clear();
            if (f.Node is LeafNode leaf)
            {
                if (f.Iter < leaf.Max && Hit(leaf, new Frame { Node = leaf, Iter = f.Iter + 1 })) return true;
                if (f.Iter < leaf.Min) return false;
                continue;
            }
            var g = (GroupNode)f.Node;
            switch (g.Kind)
            {
                case Compositor.Sequence:
                    for (int j = f.Child + 1; j < g.Children.Length; j++)
                    {
                        _cur.Add(new Frame { Node = g, Child = j, Iter = f.Iter });
                        if (Enter(g.Children[j], 1)) return true;
                        _cur.Clear();
                        if (!g.Children[j].Nullable) return false;      // a required particle follows: this iteration cannot end here
                    }
                    break;
                case Compositor.All:
                    for (int j = 0; j < g.Children.Length; j++)
                        if (!Seen(in f, j) && Hit((LeafNode)g.Children[j], Mark(f, j))) return true;
                    if (!AllComplete(g, in f)) return false;
                    break;
            }
            // the current iteration is complete: start another one, or leave the group
            if (f.Iter < g.Max)
            {
                _cur.Clear();
                if (Enter(g, f.Iter + 1)) return true;
            }
            if (f.Iter < g.Min && !g.BodyNullable) return false;
        }
        return false;
    }

    /// <summary>Begins iteration <paramref name="iter"/> of <paramref name="node"/> with its first child element. Failed calls leave <c>_cur</c> as they found it.</summary>
    private bool Enter(CNode node, int iter)
    {
        if (node is LeafNode leaf) return Hit(leaf, new Frame { Node = leaf, Iter = iter });
        var g = (GroupNode)node;
        switch (g.Kind)
        {
            case Compositor.Sequence:
                for (int j = 0; j < g.Children.Length; j++)
                {
                    _cur.Add(new Frame { Node = g, Child = j, Iter = iter });
                    if (Enter(g.Children[j], 1)) return true;
                    _cur.RemoveAt(_cur.Count - 1);
                    if (!g.Children[j].Nullable) break;
                }
                return false;
            case Compositor.Choice:
                for (int j = 0; j < g.Children.Length; j++)
                {
                    _cur.Add(new Frame { Node = g, Child = j, Iter = iter });
                    if (Enter(g.Children[j], 1)) return true;
                    _cur.RemoveAt(_cur.Count - 1);
                }
                return false;
            default: // All
            {
                var fresh = new Frame { Node = g, Iter = iter };
                for (int j = 0; j < g.Children.Length; j++)
                    if (Hit((LeafNode)g.Children[j], Mark(fresh, j))) return true;
                return false;
            }
        }
    }

    /// <summary>A leaf is reached. Match mode: accept it if the name fits (true stops the walk); other modes record it and continue.</summary>
    private bool Hit(LeafNode leaf, Frame last)
    {
        switch (_mode)
        {
            case WalkMode.Match:
                if (!LeafMatches(leaf, out var decl)) return false;
                _cur.Add(last);
                int total = _prefix + _cur.Count;
                if (_frames.Length < total) Array.Resize(ref _frames, Math.Max(total, _frames.Length * 2));
                for (int i = 0; i < _cur.Count; i++) _frames[_prefix + i] = _cur[i];
                _depth = total;
                _hitLeaf = leaf; _hitDecl = decl;
                return true;
            case WalkMode.Collect:
                if (!_collected!.Contains(leaf)) _collected.Add(leaf);
                return false;
            default:
            {
                var frames = new Frame[_prefix + _cur.Count + 1];
                Array.Copy(_frames, frames, _prefix);
                for (int i = 0; i < _cur.Count; i++) frames[_prefix + i] = _cur[i];
                frames[^1] = last;
                _transitions!.Add((leaf, frames));
                return false;
            }
        }
    }

    private bool LeafMatches(LeafNode leaf, out XsdElementDecl? decl)
    {
        decl = null;
        if (leaf.Wildcard is { } w) return w.Allows(_ns);
        var d = leaf.Decl!;
        if (!d.Abstract && d.Name.Local == _local && d.Name.Namespace == _ns) { decl = d; return true; }
        foreach (var m in leaf.Members)
            if (m.Name.Local == _local && m.Name.Namespace == _ns) { decl = m; return true; }
        return false;
    }

    // xs:all bookkeeping: bit j of Mask (children 0..63) or of Ext (64..) is set once child j was seen
    private static bool Seen(in Frame f, int j) =>
        j < 64 ? (f.Mask & (1UL << j)) != 0 : f.Ext is { } e && (j - 64) / 64 < e.Length && (e[(j - 64) / 64] & (1UL << ((j - 64) % 64))) != 0;

    private static Frame Mark(Frame f, int j)
    {
        if (j < 64) { f.Mask |= 1UL << j; return f; }
        int word = (j - 64) / 64;
        var ext = new ulong[Math.Max(word + 1, f.Ext?.Length ?? 0)];
        f.Ext?.CopyTo(ext, 0);
        ext[word] |= 1UL << ((j - 64) % 64);
        f.Ext = ext;
        return f;
    }

    private static bool AllComplete(GroupNode g, in Frame f)
    {
        for (int j = 0; j < g.Children.Length; j++)
            if (g.Children[j].Min > 0 && !Seen(in f, j)) return false;
        return true;
    }

    // ---------------------------------------------------------------- canonical state keys (Unique Particle Attribution search)

    internal static string StateKey(Frame[] frames)
    {
        var sb = new System.Text.StringBuilder(frames.Length * 8);
        foreach (var f in frames)
        {
            int iter = f.Node.Max == int.MaxValue ? Math.Min(f.Iter, Math.Max(f.Node.Min, 1)) : f.Iter;
            sb.Append(f.Node.Id).Append(':').Append(f.Child).Append(':').Append(iter);
            if (f.Mask != 0) sb.Append(':').Append(f.Mask);
            if (f.Ext != null) foreach (var w in f.Ext) sb.Append(',').Append(w);
            sb.Append('/');
        }
        return sb.ToString();
    }
}
