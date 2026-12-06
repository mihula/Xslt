using System.Collections.Immutable;
using Xslt.XPath.Ast;
using Xslt.XPath.Evaluation;
using Xslt.XPath.Xdm;
using Xslt.XPath;

namespace Xslt.Xdm;

/// <summary>
/// An XDM map (XPath 3.1 section 2.1.1): an immutable collection of entries from atomic keys to sequences. A map is a function item of
/// arity 1 (the key to the value, the empty sequence for an absent key). Keys are compared with <c>op:same-key</c> (<see cref="MapKeyComparer"/>);
/// the original key item is kept. Entries iterate in insertion order (the order is implementation-dependent in the specification).
/// </summary>
public sealed class XdmMap : XdmFunctionItem
{
    /// <summary>One entry; <see cref="Order"/> is the insertion index used for deterministic iteration.</summary>
    /// <param name="Key">The key; the original key item is kept.</param>
    /// <param name="Value">The value, any sequence.</param>
    /// <param name="Order">The insertion index of the entry.</param>
    public readonly record struct Entry(IAtomicValue Key, ISequence Value, long Order);

    private static readonly SequenceType AnyAtomicParam = new(new QName(AtomicTypes.XsNamespace, "anyAtomicType"), null, ' ');
    private static readonly FunctionSignature MapSignature = new([AnyAtomicParam], FunctionSignature.Any);

    private readonly ImmutableDictionary<IAtomicValue, Entry> _dict;
    private readonly long _next;
    private Entry[]? _ordered;

    /// <summary>The map without entries.</summary>
    public static readonly XdmMap Empty = new(ImmutableDictionary.Create<IAtomicValue, Entry>(MapKeyComparer.Instance), 0);

    private XdmMap(ImmutableDictionary<IAtomicValue, Entry> dict, long next) { _dict = dict; _next = next; }

    /// <summary>The number of entries.</summary>
    public int Size => _dict.Count;

    /// <summary>Always 1: a map is a function from a key to a value.</summary>
    public override int Arity => 1;
    internal override FunctionSignature Signature => MapSignature;

    /// <summary>True when the map has an entry for the key (keys are compared with the XDM 3.1 same-key rule).</summary>
    public bool ContainsKey(IAtomicValue key) => _dict.ContainsKey(key);

    /// <summary>Gets the value for the key; returns false when there is no entry.</summary>
    public bool TryGet(IAtomicValue key, out ISequence value)
    {
        if (_dict.TryGetValue(key, out var e)) { value = e.Value; return true; }
        value = Seq.Empty;
        return false;
    }

    /// <summary>The value for <paramref name="key"/>, the empty sequence when absent.</summary>
    public ISequence Get(IAtomicValue key) => _dict.TryGetValue(key, out var e) ? e.Value : Seq.Empty;

    /// <summary>A map with the entry added; an existing entry for the same key is replaced (keeping its position and the new key item).</summary>
    public XdmMap Put(IAtomicValue key, ISequence value)
    {
        if (_dict.TryGetValue(key, out var old))
            return new XdmMap(_dict.Remove(key).Add(key, new Entry(key, value, old.Order)), _next);
        return new XdmMap(_dict.Add(key, new Entry(key, value, _next)), _next + 1);
    }

    /// <summary>A map without the entry for <paramref name="key"/> (the same map when absent).</summary>
    public XdmMap Remove(IAtomicValue key) => _dict.ContainsKey(key) ? new XdmMap(_dict.Remove(key), _next) : this;

    /// <summary>The entries in insertion order.</summary>
    public IReadOnlyList<Entry> Entries
    {
        get
        {
            if (_ordered == null)
            {
                var a = _dict.Values.ToArray();
                Array.Sort(a, static (x, y) => x.Order.CompareTo(y.Order));
                _ordered = a;
            }
            return _ordered;
        }
    }

    /// <summary>The keys.</summary>
    public IEnumerable<IAtomicValue> Keys => Entries.Select(static e => e.Key);

    /// <summary>The values, in the order of <see cref="Keys"/>.</summary>
    public IEnumerable<ISequence> Values => Entries.Select(static e => e.Value);

    /// <summary>Returns the value for the key given as the argument (a single atomic value, else XPTY0004), or the empty sequence when there is none.</summary>
    public override ISequence Invoke(ReadOnlySpan<ISequence> args, DynamicContext ctx)
    {
        var atoms = Atomics.AtomizeToSequence(args[0]);
        if (atoms.Count != 1) throw new XPathDynamicException("XPTY0004", "The key of a map lookup must be a single atomic value");
        return Get((IAtomicValue)atoms[0]);
    }

    /// <summary>Mutable builder for constructors: collects entries, rejecting duplicate keys.</summary>
    public sealed class Builder
    {
        private readonly Dictionary<IAtomicValue, Entry> _b = new(MapKeyComparer.Instance);
        private long _next;

        /// <summary>The number of entries added so far.</summary>
        public int Count => _b.Count;

        /// <summary>Adds an entry; false when the key is already present (nothing changes).</summary>
        public bool TryAdd(IAtomicValue key, ISequence value)
        {
            if (_b.ContainsKey(key)) return false;
            _b.Add(key, new Entry(key, value, _next++));
            return true;
        }

        /// <summary>Adds or replaces an entry.</summary>
        public void Set(IAtomicValue key, ISequence value)
        {
            if (_b.TryGetValue(key, out var old)) _b[key] = new Entry(key, value, old.Order);
            else _b.Add(key, new Entry(key, value, _next++));
        }

        /// <summary>Creates the immutable map.</summary>
        public XdmMap ToMap() => _b.Count == 0 ? Empty : new XdmMap(_b.ToImmutableDictionary(static kv => kv.Key, static kv => kv.Value, MapKeyComparer.Instance), _next);
    }
}
