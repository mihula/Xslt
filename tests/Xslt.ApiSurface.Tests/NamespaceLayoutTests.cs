using System.Reflection;

namespace Xslt.ApiSurface.Tests;

/// <summary>
/// Pins the namespace layout of docs/namespace-plan.md: every public top-level type of the four shipped assemblies is in <c>Xslt</c> or <c>Xslt.Xdm</c>, and
/// no other top-level type of those assemblies has the simple name of a public type (an internal type of the same name in an enclosing namespace would
/// silently win the lookup of the name in code of that namespace).
/// </summary>
public class NamespaceLayoutTests
{
    private static readonly Assembly[] Assemblies =
    [
        typeof(Xslt.XPathExpression).Assembly, typeof(Xslt.XsdSchemaSet).Assembly, typeof(Xslt.XQueryCompiler).Assembly, typeof(Xslt.XsltCompiler).Assembly,
    ];

    private static string SimpleName(Type t)
    {
        var n = t.Name;
        var i = n.IndexOf('`');
        return i < 0 ? n : n[..i];
    }

    private static IEnumerable<Type> TopLevel(Assembly a) => a.GetTypes().Where(t => !t.IsNested && !t.Name.StartsWith('<'));

    [Fact]
    public void PublicTypesAreInXsltOrXsltXdm()
    {
        var wrong = Assemblies.SelectMany(a => TopLevel(a).Where(t => t.IsPublic))
            .Where(t => t.Namespace is not ("Xslt" or "Xslt.Xdm"))
            .Select(t => t.FullName).ToList();
        Assert.True(wrong.Count == 0, "Public types outside Xslt and Xslt.Xdm: " + string.Join(", ", wrong));
    }

    [Fact]
    public void NoOtherTypeSharesTheSimpleNameOfAPublicType()
    {
        var all = Assemblies.SelectMany(TopLevel).ToList();
        var publicNames = all.Where(t => t.IsPublic).Select(SimpleName).ToHashSet(StringComparer.Ordinal);
        var clashes = all.Where(t => !t.IsPublic && publicNames.Contains(SimpleName(t))).Select(t => t.FullName).ToList();
        Assert.True(clashes.Count == 0, "Non-public types named like a public type: " + string.Join(", ", clashes));
    }

    [Fact]
    public void PublicTypeNamesAreUniqueAcrossTheAssemblies()
    {
        var dup = Assemblies.SelectMany(a => TopLevel(a).Where(t => t.IsPublic)).GroupBy(SimpleName).Where(g => g.Count() > 1).Select(g => g.Key).ToList();
        Assert.True(dup.Count == 0, "Public types with the same simple name: " + string.Join(", ", dup));
    }
}
