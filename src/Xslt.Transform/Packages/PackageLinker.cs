using Xslt.Transform.Compilation;
using Xslt.XPath.Xdm;

namespace Xslt.Transform.Packages;

/// <summary>Binds the compiled components of a package to the package and to the visibilities its manifest gives them.</summary>
internal static class PackageLinker
{
    /// <summary>The name <c>xsl:original</c>: what an overriding declaration calls to reach the declaration it replaced.</summary>
    public static readonly QName OriginalName = new(XsltNs.Uri, "original", "xsl");

    /// <summary>Records on every compiled component the package that contains its declaration (what is already recorded stays: an overriding declaration belongs to the overriding package).</summary>
    public static void AssignOwner(CompileContext cc, PackageHandle handle)
    {
        foreach (var entry in cc.NamedTemplates.Values) entry.Rule.Owner ??= handle;
        foreach (var list in cc.ModeRules.Values) foreach (var e in list) e.Rule.Owner ??= handle;
        foreach (var e in cc.AllModeRules) e.Rule.Owner ??= handle;
        foreach (var slot in cc.UserFunctions.Values) if (slot.Winner is { } f) f.Owner ??= handle;
        foreach (var g in cc.Globals) g.Owner ??= handle;
        foreach (var parts in cc.AttributeSets.Values) foreach (var p in parts) p.Owner ??= handle;
    }

    /// <summary>
    /// Copies the visibility of the top-level package's named templates and functions to the compiled components, where the initial template and
    /// the initial function are looked up (a component that is neither public nor final cannot be entered from outside the package).
    /// </summary>
    public static void ApplyVisibility(PackageInstance package)
    {
        bool Exposed(ComponentId id) => package.Table.TryGetValue(id, out var b) && b.Visibility is Visibility.Public or Visibility.Final;
        foreach (var (name, entry) in package.Cc.NamedTemplates)
            entry.Rule.IsPublic = Exposed(new ComponentId(ComponentKind.Template, name));
        foreach (var ((name, arity), slot) in package.Cc.UserFunctions)
            if (slot.Winner is { } function)
                function.IsPublic = Exposed(new ComponentId(ComponentKind.Function, name, arity));
    }
}
