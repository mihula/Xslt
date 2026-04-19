using System.Xml.Linq;
using Xslt.Transform.Compilation;
using Xslt.Transform.Modes;
using Xslt.Transform.Templates;
using Xslt.XPath.Xdm;

namespace Xslt.Transform.Packages;

/// <summary>What a package acquired from the packages it uses, handed to the model builder.</summary>
internal sealed class PackageLink
{
    public required PackageHandle Handle { get; init; }
    public List<StylesheetModel> UsedPackages { get; init; } = [];
    public List<(QName Name, PackageHandle From)> ImportedVariables { get; init; } = [];
    public Dictionary<QName, ModeInfo> InheritedModes { get; init; } = [];
}

/// <summary>A component as one package sees it: its visibility there and the package instance that holds the declaration.</summary>
internal sealed class Binding(ComponentId id, Visibility visibility, PackageInstance declaring)
{
    public ComponentId Id { get; } = id;
    public Visibility Visibility { get; set; } = visibility;
    /// <summary>The instance whose compiled objects (function slot, named template, global variable, attribute set, mode rules) are the component.</summary>
    public PackageInstance Declaring { get; set; } = declaring;
    /// <summary>The <c>xsl:use-package</c> that brought the component in; null for a component that the package declares itself.</summary>
    public UseLink? Use { get; set; }
    public bool Overridden { get; set; }
}

/// <summary>One <c>xsl:use-package</c>: the used package (compiled on its own for this use), the <c>xsl:accept</c> rules and the overriding declarations.</summary>
internal sealed class UseLink(XElement element, PackageInstance library, List<VisibilityRule> accept, List<XElement> overrides)
{
    public XElement Element { get; } = element;
    public PackageInstance Library { get; } = library;
    public List<VisibilityRule> Accept { get; } = accept;
    /// <summary>The children of the <c>xsl:override</c> elements, in document order.</summary>
    public List<XElement> Overrides { get; } = overrides;
    public List<OverrideItem> Items { get; } = [];
}

/// <summary>An overriding declaration after it was compiled: what it replaced and the template rules it added.</summary>
internal sealed class OverrideItem(XElement declaration, Binding? binding)
{
    public XElement Declaration { get; } = declaration;
    /// <summary>The component it overrides; null for a template rule (xsl:template with match and without name).</summary>
    public Binding? Binding { get; } = binding;
    /// <summary>The template rules that the declaration added to modes of the used package (the mode, null for #all, and the rule).</summary>
    public List<(QName? Mode, RuleEntry Entry)> Rules { get; } = [];
}

/// <summary>One compiled package: its own compile context, the packages it uses and the components it sees.</summary>
internal sealed class PackageInstance(CompileContext cc, PackageHandle handle, PackageInfo info, IReadOnlyList<Declaration> declarations)
{
    public CompileContext Cc { get; } = cc;
    public PackageHandle Handle { get; } = handle;
    public PackageInfo Info { get; } = info;
    public IReadOnlyList<Declaration> Declarations { get; } = declarations;
    public List<UseLink> Uses { get; } = [];
    /// <summary>Components that two used packages both provide: an error (XTSE3050) only if the package refers to them.</summary>
    public HashSet<ComponentId> Ambiguous { get; } = [];
    /// <summary>Every component of this package: its own and those acquired from used packages (never the hidden ones).</summary>
    public Dictionary<ComponentId, Binding> Table { get; } = [];
    public StylesheetModel? Model { get; set; }
    /// <summary>The import precedence of the declarations in <c>xsl:override</c> elements: above every declaration of the used packages.</summary>
    public int OverridePrecedence { get; set; }
}
