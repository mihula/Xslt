using System.Xml;
using System.Xml.Linq;

namespace Xslt.Transform.Compilation;

/// <summary>
/// Loads the principal stylesheet module and everything it includes or imports into one flat, ordered list of top-level
/// declarations. Handles simplified stylesheets, xml:base, stylesheet whitespace stripping, <c>xsl:include</c> (declarations are
/// inlined at the position of the include) and <c>xsl:import</c> (imported declarations get a lower import precedence).
/// </summary>
internal sealed class ModuleLoader(CompileContext cc)
{
    private readonly XsltCompilerOptions options = cc.Options;
    private readonly Static.StylesheetValidator _validator = new(cc);
    private int _nextPrecedence;
    private int _nextOrder;

    public List<Declaration> Declarations { get; } = [];

    public void Load(Uri baseUri, Stream stream)
    {
        var doc = Parse(baseUri, stream);
        LoadModule(Select(doc, baseUri), baseUri, [Key(baseUri)]);
    }

    private static string Key(Uri u) => u.IsAbsoluteUri ? u.GetLeftPart(UriPartial.Query) + u.Fragment : u.OriginalString;

    /// <summary>The URI of the resource without its fragment identifier.</summary>
    private static Uri WithoutFragment(Uri u) => u.IsAbsoluteUri && u.Fragment.Length > 0 ? new Uri(u.GetLeftPart(UriPartial.Query)) : u;

    /// <summary>
    /// The element that is the stylesheet module: the document element, or, when the URI has a fragment identifier, the element with
    /// that ID (an attribute declared as ID in the internal DTD subset, or xml:id) such as <c>module.xml#embedded</c> (XSLT 2.0 section 3.10.1).
    /// </summary>
    private static XElement Select(XDocument doc, Uri uri)
    {
        string fragment = uri.IsAbsoluteUri ? Uri.UnescapeDataString(uri.Fragment.TrimStart('#')) : "";
        if (fragment.Length == 0) return doc.Root ?? throw new XsltStaticException("XTSE0010", "The stylesheet has no document element");
        var idNames = new HashSet<XName> { XsltNs.XmlSpace.Namespace + "id" };
        if (doc.DocumentType?.InternalSubset is { } subset)
            foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(subset, @"<!ATTLIST\s+[^\s>]+\s+([^\s>]+)\s+ID(?![A-Za-z])"))
                idNames.Add(m.Groups[1].Value);
        // The id attribute of xsl:stylesheet / xsl:transform (and xsl:id of a literal result element of a simplified stylesheet) identifies the module
        // even without a DTD, which is how an embedded stylesheet is usually addressed.
        var found = doc.Root?.DescendantsAndSelf().FirstOrDefault(e =>
            e.Attributes().Any(a => idNames.Contains(a.Name) && a.Value == fragment)
            || (e.Name.Namespace == XsltNs.Xsl && e.Name.LocalName is "stylesheet" or "transform" && e.Attribute("id")?.Value == fragment)
            || (e.Attribute(XsltNs.Xsl + "id")?.Value == fragment));
        return found ?? throw new XsltStaticException("XTSE0165", $"The fragment identifier '#{fragment}' does not identify an element of '{uri}'");
    }

    /// <summary>Resolves external DTD subsets and entities of stylesheet modules from the file system only (never over the network).</summary>
    private sealed class FileOnlyResolver : XmlResolver
    {
        public override object? GetEntity(Uri absoluteUri, string? role, Type? ofObjectToReturn) =>
            absoluteUri.IsFile && File.Exists(absoluteUri.LocalPath) ? File.OpenRead(absoluteUri.LocalPath) : null;
    }

    private static XDocument Parse(Uri baseUri, Stream stream)
    {
        var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Parse, XmlResolver = new FileOnlyResolver() };
        try
        {
            using var reader = XmlReader.Create(stream, settings, baseUri.IsAbsoluteUri ? baseUri.AbsoluteUri : baseUri.OriginalString);
            return XDocument.Load(reader, LoadOptions.SetBaseUri | LoadOptions.PreserveWhitespace);
        }
        catch (XmlException e)
        {
            throw new XsltStaticException("XTSE0010", $"The stylesheet is not well-formed XML: {e.Message}");
        }
    }

    private Stream Open(Uri target, string code)
    {
        Stream? s = null;
        try
        {
            s = options.StylesheetResolver?.Invoke(WithoutFragment(target));
            if (s == null && target.IsAbsoluteUri && target.IsFile && File.Exists(target.LocalPath)) s = File.OpenRead(target.LocalPath);
        }
        catch (IOException) { s = null; }
        catch (UnauthorizedAccessException) { s = null; }
        return s ?? throw new XsltStaticException(code, $"Cannot retrieve the stylesheet module '{target}'");
    }

    private static Uri Resolve(XElement directive, Uri moduleUri)
    {
        string href = directive.Attribute("href")?.Value
            ?? throw new XsltStaticException("XTSE0010", $"xsl:{directive.Name.LocalName} requires the attribute 'href'");
        var baseUri = EffectiveBase(directive, moduleUri);
        // A base URI made from a DOS path does not split a fragment identifier off the relative reference: use the canonical form.
        if (baseUri.IsAbsoluteUri) baseUri = new Uri(baseUri.AbsoluteUri);
        if (!Uri.TryCreate(baseUri, href, out var target))
            throw new XsltStaticException("XTSE0165", $"Invalid href '{href}'");
        return target;
    }

    /// <summary>The base URI of an element: the module URI adjusted by the xml:base attributes of the element and its ancestors.</summary>
    private static Uri EffectiveBase(XElement el, Uri moduleUri)
    {
        // An element that came from an external parsed entity has the entity's URI as its base (the parser recorded it) unless xml:base says otherwise.
        bool hasXmlBase = false;
        for (var e = el; e != null && !hasXmlBase; e = e.Parent) hasXmlBase = e.Attribute(XsltNs.XmlBase) != null;
        if (!hasXmlBase && el.BaseUri.Length > 0 && Uri.TryCreate(el.BaseUri, UriKind.Absolute, out var recorded)
            && !string.Equals(recorded.AbsoluteUri, new Uri(moduleUri.IsAbsoluteUri ? moduleUri.AbsoluteUri : "file:///").AbsoluteUri, StringComparison.Ordinal))
            return recorded;
        var chain = new List<string>();
        for (var e = el; e != null; e = e.Parent)
            if (e.Attribute(XsltNs.XmlBase)?.Value is { } v) chain.Add(v);
        var current = moduleUri;
        for (int i = chain.Count - 1; i >= 0; i--)
        {
            if (Uri.TryCreate(current.IsAbsoluteUri ? current : new Uri("file:///"), chain[i], out var next) && (current.IsAbsoluteUri || next.IsAbsoluteUri))
                current = next;
        }
        return current;
    }

    private void LoadModule(XElement rootElement, Uri moduleUri, List<string> path)
    {
        var root = StylesheetElement(rootElement);
        var own = new List<XElement>();
        var imports = new List<XElement>();
        Flatten(root, moduleUri, path, own, imports);

        foreach (var imp in imports)
        {
            var target = Resolve(imp, moduleUri);
            string key = Key(target);
            if (path.Contains(key)) throw new XsltStaticException("XTSE0210", $"Circular xsl:import of '{target}'");
            XDocument idoc;
            using (var s = Open(target, "XTSE0165")) idoc = Parse(WithoutFragment(target), s);
            path.Add(key);
            LoadModule(Select(idoc, target), WithoutFragment(target), path);
            path.RemoveAt(path.Count - 1);
        }

        int precedence = _nextPrecedence++;
        foreach (var d in own)
        {
            // Pin the effective base URI on the declaration so it survives flattening (the module's own URI is lost otherwise).
            var b = EffectiveBase(d, moduleUri);
            if (b.IsAbsoluteUri) d.SetAttributeValue(XsltNs.XmlBase, b.AbsoluteUri);
            Declarations.Add(new Declaration(d, precedence, _nextOrder++));
        }
    }

    private void Flatten(XElement stylesheet, Uri moduleUri, List<string> path, List<XElement> own, List<XElement> imports)
    {
        bool seenDeclaration = false;
        foreach (var child in stylesheet.Elements())
        {
            if (child.Name == XsltNs.Xsl + "include")
            {
                var target = Resolve(child, moduleUri);
                string key = Key(target);
                if (path.Contains(key)) throw new XsltStaticException("XTSE0180", $"Circular xsl:include of '{target}'");
                XDocument idoc;
                using (var s = Open(target, "XTSE0165")) idoc = Parse(WithoutFragment(target), s);
                var iroot = StylesheetElement(Select(idoc, target));
                path.Add(key);
                Flatten(iroot, WithoutFragment(target), path, own, imports);
                path.RemoveAt(path.Count - 1);
                seenDeclaration = true;
            }
            else if (child.Name == XsltNs.Xsl + "import")
            {
                if (seenDeclaration) throw new XsltStaticException("XTSE0200", "xsl:import must precede all other top-level elements");
                imports.Add(child);
            }
            else
            {
                own.Add(child);
                seenDeclaration = true;
            }
        }
    }

    /// <summary>Returns the xsl:stylesheet / xsl:transform element of a module (synthesizing it for a simplified stylesheet), after whitespace stripping.</summary>
    private XElement StylesheetElement(XElement root)
    {
        StripStylesheetWhitespace(root);
        if (root.Name == XsltNs.Xsl + "stylesheet" || root.Name == XsltNs.Xsl + "transform")
        {
            if (root.Attribute("version") == null)
                throw new XsltStaticException("XTSE0010", $"xsl:{root.Name.LocalName} requires the attribute 'version'");
            _validator.ProcessModule(root);
            return root;
        }
        if (root.Name.Namespace == XsltNs.Xsl)
            throw new XsltStaticException("XTSE0010", $"The document element xsl:{root.Name.LocalName} is not xsl:stylesheet or xsl:transform");
        var ver = root.Attribute(XsltNs.Xsl + "version")
            ?? throw new XsltStaticException("XTSE0150", "The document element is not an XSLT element and has no xsl:version attribute");

        // Simplified stylesheet: <xsl:stylesheet version="..."><xsl:template match="/">root</xsl:template></xsl:stylesheet>
        string version = ver.Value;
        ver.Remove();
        root.Remove();
        var template = new XElement(XsltNs.Xsl + "template", new XAttribute("match", "/"), root);
        var wrapper = new XElement(XsltNs.Xsl + "stylesheet", new XAttribute("version", version), template);
        _validator.ProcessModule(wrapper);
        return wrapper;
    }

    /// <summary>
    /// Removes whitespace-only text nodes that are not in xsl:text or under xml:space="preserve", and all comments and
    /// processing instructions.
    /// </summary>
    internal static void StripStylesheetWhitespace(XElement root)
    {
        foreach (var n in root.DescendantNodes().Where(n => n is XComment or XProcessingInstruction).ToList()) n.Remove();
        MergeAdjacentText(root);
        foreach (var t in root.DescendantNodes().OfType<XText>().ToList())
        {
            if (t.Parent == null || !IsWhitespace(t.Value)) continue;
            if (Preserved(t.Parent)) continue;
            t.Remove();
        }
    }

    private static void MergeAdjacentText(XElement el)
    {
        foreach (var e in el.DescendantsAndSelf())
        {
            XText? prev = null;
            foreach (var n in e.Nodes().ToList())
            {
                if (n is XText t)
                {
                    if (prev != null) { prev.Value += t.Value; t.Remove(); }
                    else prev = t;
                }
                else prev = null;
            }
        }
    }

    private static bool IsWhitespace(string s)
    {
        foreach (char c in s) if (c is not (' ' or '\t' or '\r' or '\n')) return false;
        return true;
    }

    private static bool Preserved(XElement parent)
    {
        if (parent.Name == XsltNs.Xsl + "text") return true;
        for (var e = parent; e != null; e = e.Parent)
        {
            var sp = e.Attribute(XsltNs.XmlSpace)?.Value;
            if (sp == "preserve") return true;
            if (sp == "default") return false;
        }
        return false;
    }
}
