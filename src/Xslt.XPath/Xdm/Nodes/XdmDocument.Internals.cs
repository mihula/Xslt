using System.Collections;
using Xslt.XPath.Schema;

namespace Xslt.XPath.Xdm;

/// <summary>
/// Annotation storage of a validated <see cref="XdmDocument"/>: <see cref="Ids"/> has one entry per node, an index into <see cref="Types"/>
/// where 0 (a null type) means not annotated (xs:untyped for elements, xs:untypedAtomic for attributes), so a zero-initialised array is the untyped state.
/// </summary>
internal sealed class XdmAnnotations(int[] ids, ISchemaType?[] types, BitArray? nilled)
{
    public readonly int[] Ids = ids;
    /// <summary>The distinct annotation types; entry 0 is null.</summary>
    public readonly ISchemaType?[] Types = types;
    /// <summary>Nilled elements (xsi:nil true) by node index; null when none.</summary>
    public readonly BitArray? Nilled = nilled;
}
