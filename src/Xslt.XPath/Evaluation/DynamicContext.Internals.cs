using Xslt.XPath.Functions;
using Xslt.XPath.Xdm;

using Xslt.XPath.Evaluation;
namespace Xslt.XPath;

/// <summary>Immutable linked variable scope; extending it is a single small allocation.</summary>
internal class VarScope(QName name, ISequence value, VarScope? parent)
{
    public readonly QName Name = name;
    public readonly ISequence Value = value;
    public readonly VarScope? Parent = parent;
}

/// <summary>
/// The bottom of a variable chain whose bindings were copied into a dictionary (<see cref="DynamicContext.IndexVariables"/>): a lookup that reaches it asks the
/// dictionary instead of walking on. Used for the global variables of a stylesheet with many of them; a chain without it behaves exactly as before.
/// </summary>
internal sealed class IndexedVarScope(Dictionary<QName, ISequence> index) : VarScope(Marker, Seq.Empty, null)
{
    private static readonly QName Marker = new("urn:xslt:internal", "indexed-variable-scope");
    public readonly Dictionary<QName, ISequence> Index = index;
}
