using System.Collections.Immutable;
using Xslt.XPath.Ast;
using Xslt.XPath.Evaluation;
using Xslt.XPath.Xdm;
using Xslt.XPath;

namespace Xslt.Xdm;

/// <summary>
/// An XDM array (XPath 3.1 section 2.1.2): an immutable list of members, each a sequence (possibly empty or of several items).
/// An array is a function item of arity 1 (position to member). Atomizing an array atomizes its members in order.
/// </summary>
public sealed class XdmArray : XdmFunctionItem
{
    private static readonly SequenceType IntegerParam = new(new QName(AtomicTypes.XsNamespace, "integer"), null, ' ');
    private static readonly FunctionSignature ArraySignature = new([IntegerParam], FunctionSignature.Any);

    private readonly ImmutableArray<ISequence> _members;

    /// <summary>The array without members.</summary>
    public static readonly XdmArray Empty = new(ImmutableArray<ISequence>.Empty);

    private XdmArray(ImmutableArray<ISequence> members) => _members = members;

    /// <summary>Creates an array whose members are the given sequences.</summary>
    public static XdmArray Of(IEnumerable<ISequence> members)
    {
        var a = members.ToImmutableArray();
        return a.IsEmpty ? Empty : new XdmArray(a);
    }

    /// <summary>The number of members.</summary>
    public int Size => _members.Length;

    /// <summary>The members, in order.</summary>
    public IReadOnlyList<ISequence> Members => _members;

    /// <summary>The member at the 1-based <paramref name="position"/>; FOAY0001 when out of bounds.</summary>
    public ISequence Get(long position)
    {
        if (position < 1 || position > _members.Length)
            throw new XPathDynamicException("FOAY0001", $"Array index {position} is out of bounds (the array has {_members.Length} members)");
        return _members[(int)position - 1];
    }

    /// <summary>Always 1: an array is a function from a position to a member.</summary>
    public override int Arity => 1;
    internal override FunctionSignature Signature => ArraySignature;

    /// <summary>Returns the member at the 1-based position given as the argument (a single xs:integer, else XPTY0004); raises FOAY0001 when it is out of range.</summary>
    public override ISequence Invoke(ReadOnlySpan<ISequence> args, DynamicContext ctx)
    {
        var atoms = Atomics.AtomizeToSequence(args[0]);
        if (atoms.Count != 1 || atoms[0] is not XsInteger i)
            throw new XPathDynamicException("XPTY0004", "The position of an array lookup must be a single xs:integer");
        return Get(i.Value);
    }

    /// <summary>Adds the atomized members, flattened, to <paramref name="b"/> (FOTY0013 for a member holding a function item).</summary>
    internal void AtomizeInto(ref Seq.Builder b)
    {
        StackGuard.Check();
        foreach (var m in _members)
            for (int i = 0; i < m.Count; i++)
            {
                var item = m[i];
                if (item is XdmArray inner) inner.AtomizeInto(ref b);
                else if (Atomics.IsTyped(item)) Atomics.AtomizeInto((INode)item, ref b);   // schema-annotated node: its typed value may be a list
                else b.Add(Atomics.AtomizeItem(item));
            }
    }
}
