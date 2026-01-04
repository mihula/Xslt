using Xslt.XPath.Functions;
using Xslt.XPath.Parsing;
using Xslt.XPath.Xdm;

namespace Xslt.XPath.Evaluation;

/// <summary>Immutable linked variable scope; extending it is a single small allocation.</summary>
internal sealed class VarScope(QName name, ISequence value, VarScope? parent)
{
    public readonly QName Name = name;
    public readonly ISequence Value = value;
    public readonly VarScope? Parent = parent;
}

/// <summary>
/// Dynamic evaluation context. The focus (item/position/size) is mutated and restored by the evaluator
/// to avoid per-item allocations, so one instance must not be used from several threads concurrently.
/// Variable bindings are an immutable linked list.
/// </summary>
public sealed class DynamicContext
{
    public const string CodepointCollation = "http://www.w3.org/2005/xpath-functions/collation/codepoint";

    private DateTimeOffset? _now;

    public IItem? ContextItem { get; set; }
    public int Position { get; set; } = 1;
    public int Size { get; set; } = 1;
    internal VarScope? Scope { get; set; }

    public FunctionLibrary Functions { get; set; } = FunctionLibrary.Default;
    /// <summary>Static namespaces, used e.g. to resolve prefixes in casts to xs:QName.</summary>
    public StaticNamespaces? Namespaces { get; set; }
    public string DefaultCollation => CodepointCollation;
    /// <summary>Receives fn:trace output (label, value). Null = discard.</summary>
    public Action<string, ISequence>? TraceHandler { get; set; }

    /// <summary>Current date/time; fixed on first access so it is stable during one evaluation.</summary>
    public DateTimeOffset CurrentDateTime => _now ??= DateTimeOffset.Now;

    public DynamicContext() { }

    public DynamicContext(IItem? contextItem, int position = 1, int size = 1)
    {
        ContextItem = contextItem; Position = position; Size = size;
    }

    /// <summary>Binds a variable in this context (shadows earlier bindings of the same name).</summary>
    public DynamicContext SetVariable(QName name, ISequence value)
    {
        Scope = new VarScope(name, value, Scope);
        return this;
    }

    /// <summary>Returns a copy of this context with one more variable binding (this instance is unchanged).</summary>
    public DynamicContext WithVariable(QName name, ISequence value)
    {
        var c = Clone();
        c.Scope = new VarScope(name, value, Scope);
        return c;
    }

    /// <summary>Returns a copy with another focus (this instance is unchanged).</summary>
    public DynamicContext WithFocus(IItem? item, int position, int size)
    {
        var c = Clone();
        c.ContextItem = item; c.Position = position; c.Size = size;
        return c;
    }

    public bool TryGetVariable(QName name, out ISequence value)
    {
        for (var s = Scope; s != null; s = s.Parent)
        {
            if (s.Name == name) { value = s.Value; return true; }
        }
        value = Seq.Empty;
        return false;
    }

    private DynamicContext Clone() => new()
    {
        ContextItem = ContextItem, Position = Position, Size = Size, Scope = Scope,
        Functions = Functions, Namespaces = Namespaces, TraceHandler = TraceHandler, _now = _now,
    };
}
