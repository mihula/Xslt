using Xslt.XPath.Xdm;
using Xslt.XPath;

namespace Xslt;

/// <summary>
/// Maps a .NET type of the host (a record, a POCO, an enum) to one XDM item and back, so host functions can use it as parameter and result type
/// (also as <c>T?</c>, <c>T[]</c>, <c>IEnumerable&lt;T&gt;</c>, <c>List&lt;T&gt;</c>). Register an instance with
/// <see cref="ExtensionFunctionSetBuilder.AddTypeMapper{T}"/> before the functions that use the type; the engine never creates a mapper or a
/// <typeparamref name="T"/> by itself. The declared item type is enforced by the function conversion rules before <see cref="FromItem"/> runs
/// and the produced item should match it. Exceptions thrown by a mapper become <c>XEXT0001</c> like any host failure.
/// </summary>
public abstract class ExtensionTypeMapper<T>
{
    /// <summary>The XDM item type without an occurrence indicator, for example <c>map(xs:string, item()*)</c>, <c>xs:string</c> or <c>element(item)</c>.</summary>
    public abstract string XdmItemType { get; }

    /// <summary>Converts a .NET value to one XDM item. Never called with <c>null</c> for a reference type (that is the empty sequence or an error, by the declared occurrence).</summary>
    public abstract IItem ToItem(T value);

    /// <summary>Converts one XDM item (already coerced to <see cref="XdmItemType"/>) to a .NET value.</summary>
    public abstract T FromItem(IItem item);
}
