using System.Reflection;

namespace Xslt.ApiSurface.Tests;

/// <summary>
/// The data model is closed (docs/api-design.md, "The data model is closed"): <c>ISequence</c> carries an <c>internal</c> abstract member, <c>ItemBase</c> has a
/// <c>private protected</c> constructor and <c>XdmFunctionItem</c> an internal abstract member, so nothing outside the library can implement or derive the item types.
/// A consumer cannot be written in this project without a compile error, so the shape is pinned by reflection.
/// </summary>
public class ClosedDataModelTests
{
    private static readonly Assembly XPath = typeof(Xslt.XPath.XPathExpression).Assembly;

    [Fact]
    public void ISequence_has_an_internal_abstract_member()
    {
        var members = typeof(Xslt.XPath.Xdm.ISequence).GetMethods(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.DeclaredOnly);
        Assert.Contains(members, m => m.IsAbstract && m.IsAssembly);
    }

    [Fact]
    public void No_public_item_class_can_be_derived_from_outside()
    {
        var offenders = new List<string>();
        foreach (var t in XPath.GetExportedTypes().Where(t => t.IsClass && typeof(Xslt.XPath.Xdm.IItem).IsAssignableFrom(t)))
        {
            if (t.IsSealed) continue;
            var ctors = t.GetConstructors(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            if (ctors.Any(c => c.IsPublic || c.IsFamily || c.IsFamilyOrAssembly))
                offenders.Add(t.FullName!);
        }
        Assert.True(offenders.Count == 0, "externally derivable item classes: " + string.Join(", ", offenders));
    }

    [Fact]
    public void XdmFunctionItem_has_an_internal_abstract_member()
    {
        var members = typeof(Xslt.XPath.Xdm.XdmFunctionItem).GetMembers(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.DeclaredOnly);
        Assert.Contains(members, m => m is PropertyInfo p && (p.GetMethod?.IsAbstract ?? false) && p.GetMethod.IsAssembly
                                      || m is MethodInfo mi && mi.IsAbstract && mi.IsAssembly);
    }
}
