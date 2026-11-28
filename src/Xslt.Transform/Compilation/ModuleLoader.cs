using System.Xml;
using System.Xml.Linq;
using Xslt.Transform.Functions.Defined;

namespace Xslt.Transform.Compilation;

/// <summary>
/// Loads the principal stylesheet module and everything it includes or imports into one flat, ordered list of top-level
/// declarations. Handles simplified stylesheets, xml:base, stylesheet whitespace stripping, <c>xsl:include</c> (declarations are
/// inlined at the position of the include) and <c>xsl:import</c> (imported declarations get a lower import precedence).
/// </summary>
internal sealed class ModuleLoader(CompileContext cc, XPath.SecurityPolicy security)
{
    private global::Xslt.XPath.Security.AccessScope _access = new(security, []);
    private readonly XsltCompilerOptions options = cc.Options;
    private readonly Static.StylesheetValidator _validator = new(cc);
    private int _nextPrecedence;
    private int _nextOrder;
    /// <summary>S6: greater than zero while an imported module (or a module it includes) is being flattened; xsl:use-package is not allowed there (XTSE3008).</summary>
    private int _importDepth;

    public List<Declaration> Declarations { get; } = [];

    /// <summary>S6: the root element of the principal module (xsl:stylesheet, xsl:transform or xsl:package), after validation and use-when.</summary>
    public XElement? PrincipalRoot { get; private set; }

    public void Load(Uri baseUri, Stream stream)
    {
        // The principal module may itself be addressed by a fragment identifier (a stylesheet embedded in a source document).
        string? fragment = baseUri.IsAbsoluteUri && baseUri.Fragment.Length > 1 ? Uri.UnescapeDataString(baseUri.Fragment[1..]) : null;
        var moduleUri = WithoutFragment(baseUri);
        // The readable root is the directory of the principal module, which the host named. The stylesheet of a nested run (fn:transform) has the roots of its caller instead:
        // its module URI is the caller's stylesheet-base-uri or stylesheet-location.
        _access = Functions.NestedCompilation.ScopeOf(options, security)
                  ?? new global::Xslt.XPath.Security.AccessScope(security, [moduleUri.IsAbsoluteUri ? moduleUri.AbsoluteUri : null]);
        var doc = Parse(moduleUri, stream);
        LoadModule(doc, moduleUri, [Key(baseUri) + (fragment == null ? "" : "#" + fragment)], fragment);
    }

    private static string Key(Uri u) => u.IsAbsoluteUri ? u.GetLeftPart(UriPartial.Query) : u.OriginalString;

    /// <summary>The URI of the resource without its fragment identifier.</summary>
    private static Uri WithoutFragment(Uri u) => u.IsAbsoluteUri && u.Fragment.Length > 0 ? new Uri(u.GetLeftPart(UriPartial.Query)) : u;

    private int _moduleCount;

    private XDocument Parse(Uri baseUri, Stream stream)
    {
        // SECTEST1-F4: every module occurrence is parsed (a module reached twice has its declarations twice), so an include diamond is exponential; the count bounds it.
        if (security.Limits.MaxModuleCount is { } maxModules && ++_moduleCount > maxModules)
            throw new XsltStaticException("XSEC0002", $"The stylesheet loads more than {maxModules} modules through xsl:include and xsl:import (module count limit exceeded)");
        var settings = _access.ReaderSettings();
        try
        {
            string systemId = baseUri.IsAbsoluteUri ? baseUri.AbsoluteUri : baseUri.OriginalString;
            var buffer = new MemoryStream();
            var token = options.CompileToken;   // RT-05: reading, parsing and annotating a module poll the token of the compilation
            if (token.CanBeCanceled) global::Xslt.XPath.Security.LimitChecks.CopyToPolling(stream, buffer, token);
            else stream.CopyTo(buffer);
            buffer.Position = 0;
            XDocument doc;
            using (var reader = new DepthLimitingReader(global::Xslt.XPath.Security.PollingXmlReader.Wrap(XmlReader.Create(buffer, settings, systemId), token), cc.MaxExpressionDepth))
                doc = XDocument.Load(reader, LoadOptions.SetBaseUri | LoadOptions.PreserveWhitespace | LoadOptions.SetLineInfo);
            buffer.Position = 0;
            using (var second = global::Xslt.XPath.Security.PollingXmlReader.Wrap(XmlReader.Create(buffer, settings, systemId), token)) WrittenPrefix.Annotate(doc, second);
            return doc;
        }
        catch (XmlException e)
        {
            if (global::Xslt.XPath.Security.AccessDenial.Find(e) is { } denied) throw new XsltStaticException("XSEC0001", $"Access denied: {denied.Message}");
            throw new XsltStaticException("XTSE0010", $"The stylesheet is not well-formed XML: {e.Message}");
        }
        catch (global::Xslt.XPath.Security.AccessDeniedException e)
        {
            throw new XsltStaticException("XSEC0001", $"Access denied: {e.Message}");
        }
    }

    private Stream Open(Uri target, string code)
    {
        Stream? s = null;
        try
        {
            s = options.StylesheetResolver?.Invoke(target);
            if (s == null && target.IsAbsoluteUri) s = _access.Open(target);
        }
        catch (global::Xslt.XPath.Security.AccessDeniedException e) { throw new XsltStaticException("XSEC0001", $"Access denied to the stylesheet module '{target}': {e.Message}"); }
        catch (IOException) { s = null; }
        catch (UnauthorizedAccessException) { s = null; }
        return s ?? throw new XsltStaticException(code, $"Cannot retrieve the stylesheet module '{target}'");
    }

    private static Uri Resolve(XElement directive, Uri moduleUri) => Resolve(directive, moduleUri, out _);

    /// <summary>Resolves the href of an include/import; a fragment identifier (an embedded stylesheet module) is returned separately.</summary>
    private static Uri Resolve(XElement directive, Uri moduleUri, out string? fragment)
    {
        string href = directive.Attribute("href")?.Value
            ?? throw new XsltStaticException("XTSE0010", $"xsl:{directive.Name.LocalName} requires the attribute 'href'");
        fragment = null;
        int hash = href.IndexOf('#');
        if (hash >= 0) { fragment = Uri.UnescapeDataString(href[(hash + 1)..]); href = href[..hash]; }
        if (!Uri.TryCreate(EffectiveBase(directive, moduleUri), href, out var target))
            throw new XsltStaticException("XTSE0165", $"Invalid href '{href}'");
        return target;
    }

    /// <summary>
    /// The element with the given ID: an <c>xml:id</c>, an attribute declared as ID in the internal DTD subset, the <c>id</c> of
    /// <c>xsl:stylesheet</c> / <c>xsl:transform</c> or the <c>xsl:id</c> of a literal result element (which is how an embedded stylesheet
    /// is usually addressed).
    /// </summary>
    private static XElement FindById(XDocument doc, string id, Uri target)
    {
        var idNames = new HashSet<XName> { XsltNs.XmlId };
        if (doc.DocumentType?.InternalSubset is { } subset)
            foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(subset, @"<!ATTLIST\s+[^\s>]+\s+([^\s>]+)\s+ID(?![A-Za-z])"))
                idNames.Add(m.Groups[1].Value);
        var found = doc.Root?.DescendantsAndSelf().FirstOrDefault(e =>
            e.Attributes().Any(a => idNames.Contains(a.Name) && a.Value == id)
            || (e.Name.Namespace == XsltNs.Xsl && e.Name.LocalName is "stylesheet" or "transform" && e.Attribute("id")?.Value == id)
            || e.Attribute(XsltNs.Xsl + "id")?.Value == id);
        return found ?? throw new XsltStaticException("XTSE0165", $"The fragment '#{id}' does not identify an element in '{target}'");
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

    /// <summary>
    /// Like <see cref="EffectiveBase"/> but keeps the base URI as text: .NET reads <c>d://tests/</c> as a DOS path, while XML base
    /// URIs are any absolute URI reference. Null when the module has no absolute base.
    /// </summary>
    private static string? EffectiveBaseString(XElement el, Uri moduleUri)
    {
        var chain = new List<string>();
        for (var e = el; e != null; e = e.Parent)
            if (e.Attribute(XsltNs.XmlBase)?.Value is { } v) chain.Add(v);
        string? current = moduleUri.IsAbsoluteUri ? moduleUri.AbsoluteUri : null;
        for (int i = chain.Count - 1; i >= 0; i--)
        {
            string value = chain[i].Trim();
            if (BaseUris.IsAbsolute(value)) current = value;
            else if (current != null && BaseUris.TryResolve(current, value) is { } resolved) current = resolved;
        }
        return current;
    }

    // ---- XSLT 3.0 (S1): static variables and use-when see the declarations in document order, across xsl:include and xsl:import ----

    private sealed record Preloaded(XDocument Doc, XElement Root, Uri Target, string? Fragment, string Key);

    /// <summary>The modules named by an xsl:include / xsl:import, loaded (and their use-when and static declarations evaluated) at the position of the directive.</summary>
    private readonly Dictionary<XElement, Preloaded> _preloaded = [];

    /// <summary>The callback that loads a referenced module when the validator reaches the directive; null in XSLT 2.0 mode, where modules load after the including module.</summary>
    private Action<XElement>? Hook(Uri moduleUri, List<string> path) =>
        options.ProcessorVersion != XsltProcessorVersion.Xslt30 ? null : directive => Preload(directive, moduleUri, path);

    /// <summary>
    /// SECTEST1-F3: a chain of xsl:include / xsl:import files that is nested deeper than the stack allows ends in the static error XSEC0002 instead of a process-killing stack overflow
    /// (the chain is walked recursively in three places). The check is a stack-pointer comparison per module.
    /// </summary>
    private static void GuardModuleDepth(List<string> path)
    {
        if (!System.Runtime.CompilerServices.RuntimeHelpers.TryEnsureSufficientExecutionStack())
            throw new XsltStaticException("XSEC0002", $"The chain of xsl:include / xsl:import modules is nested too deeply ({path.Count} levels): the execution stack is exhausted (depth limit exceeded)");
    }

    private void Preload(XElement directive, Uri moduleUri, List<string> path)
    {
        GuardModuleDepth(path);
        bool isImport = directive.Name.LocalName == "import";
        var target = Resolve(directive, moduleUri, out var fragment);
        string key = Key(target) + (fragment == null ? "" : "#" + fragment);
        if (path.Contains(key)) throw new XsltStaticException(isImport ? "XTSE0210" : "XTSE0180", $"Circular xsl:{directive.Name.LocalName} of '{target}'");
        XDocument idoc;
        using (var s = Open(target, "XTSE0165")) idoc = Parse(target, s);
        path.Add(key);
        var savedLevel = cc.StaticDecls.Level;
        if (isImport) cc.StaticDecls.Level = new Static.ModuleLevel(savedLevel);   // an imported module has a lower import precedence than its importer
        XElement root;
        try { root = StylesheetElement(idoc, fragment == null ? null : FindById(idoc, fragment, target), Hook(target, path)); }
        finally { cc.StaticDecls.Level = savedLevel; path.RemoveAt(path.Count - 1); }
        _preloaded[directive] = new Preloaded(idoc, root, target, fragment, key);
    }

    private void LoadModule(XDocument doc, Uri moduleUri, List<string> path, string? fragment = null, XElement? preloadedRoot = null)
    {
        cc.Options.ThrowIfCancelled();   // RT-05: a compilation can be stopped between modules
        GuardModuleDepth(path);
        var root = preloadedRoot ?? StylesheetElement(doc, fragment == null ? null : FindById(doc, fragment, moduleUri), Hook(moduleUri, path), allowPackage: path.Count == 1);
        PrincipalRoot ??= root;
        var own = new List<XElement>();
        var imports = new List<(XElement Element, Uri ModuleUri)>();
        int importFloor = _nextPrecedence;   // the modules imported by this stylesheet level get precedences [importFloor, own precedence)
        Flatten(root, moduleUri, path, own, imports);

        foreach (var (imp, impModuleUri) in imports)
        {
            if (_preloaded.Remove(imp, out var pre))
            {
                path.Add(pre.Key);
                _importDepth++;
                try { LoadModule(pre.Doc, pre.Target, path, pre.Fragment, pre.Root); } finally { _importDepth--; }
                path.RemoveAt(path.Count - 1);
                continue;
            }
            var target = Resolve(imp, impModuleUri, out var importFragment);
            string key = Key(target) + (importFragment == null ? "" : "#" + importFragment);
            if (path.Contains(key)) throw new XsltStaticException("XTSE0210", $"Circular xsl:import of '{target}'");
            XDocument idoc;
            using (var s = Open(target, "XTSE0165")) idoc = Parse(target, s);
            path.Add(key);
            _importDepth++;
            try { LoadModule(idoc, target, path, importFragment); } finally { _importDepth--; }
            path.RemoveAt(path.Count - 1);
        }

        int precedence = _nextPrecedence++;
        foreach (var d in own)
        {
            Declarations.Add(new Declaration(d, precedence, _nextOrder++, importFloor));
        }
    }

    private void Flatten(XElement stylesheet, Uri moduleUri, List<string> path, List<XElement> own, List<(XElement Element, Uri ModuleUri)> imports)
    {
        GuardModuleDepth(path);
        bool seenDeclaration = false;
        foreach (var child in stylesheet.Elements())
        {
            if (child.Name == XsltNs.Xsl + "include")
            {
                Uri target; string key; XElement iroot;
                if (_preloaded.Remove(child, out var pre)) { target = pre.Target; key = pre.Key; iroot = pre.Root; }
                else
                {
                    target = Resolve(child, moduleUri, out var fragment);
                    key = Key(target) + (fragment == null ? "" : "#" + fragment);
                    if (path.Contains(key)) throw new XsltStaticException("XTSE0180", $"Circular xsl:include of '{target}'");
                    XDocument idoc;
                    using (var s = Open(target, "XTSE0165")) idoc = Parse(target, s);
                    iroot = StylesheetElement(idoc, fragment == null ? null : FindById(idoc, fragment, target));
                }
                path.Add(key);
                Flatten(iroot, target, path, own, imports);
                path.RemoveAt(path.Count - 1);
                seenDeclaration = true;
            }
            else if (child.Name == XsltNs.Xsl + "import")
            {
                // XSLT 3.0 lets xsl:import appear among the other declarations (the W3C tests static-021 and use-when-0137 do so).
                if (seenDeclaration && options.ProcessorVersion != XsltProcessorVersion.Xslt30) throw new XsltStaticException("XTSE0200", "xsl:import must precede all other top-level elements");
                imports.Add((child, moduleUri));
            }
            else
            {
                // Pin the effective base URI on the declaration so it survives flattening: the URI of the module that contains
                // the declaration (not of the module that includes it) is what relative URIs in its expressions resolve against.
                if (_importDepth > 0 && child.Name == XsltNs.Xsl + "use-package")
                    throw new XsltStaticException("XTSE3008", "xsl:use-package is not allowed in a module that is imported into a package");
                string? b = EffectiveBaseString(child, moduleUri);
                if (b != null) child.SetAttributeValue(XsltNs.XmlBase, b);
                own.Add(child);
                seenDeclaration = true;
            }
        }
    }

    /// <summary>Returns the xsl:stylesheet / xsl:transform element of a module (synthesizing it for a simplified stylesheet), after whitespace stripping.</summary>
    private XElement StylesheetElement(XDocument doc, XElement? embedded = null, Action<XElement>? onReference = null, bool allowPackage = false)
    {
        var root = embedded ?? doc.Root ?? throw new XsltStaticException("XTSE0010", "The stylesheet has no document element");
        StripStylesheetWhitespace(root);
        if (root.Name == XsltNs.Xsl + "stylesheet" || root.Name == XsltNs.Xsl + "transform"
            || (root.Name == XsltNs.Xsl + "package" && options.ProcessorVersion == XsltProcessorVersion.Xslt30))   // S6: an explicit package
        {
            if (root.Name == XsltNs.Xsl + "package" && !allowPackage)
                throw new XsltStaticException("XTSE0165", "An xsl:package cannot be included or imported as a stylesheet module");
            if (root.Attribute("version") == null && !(options.ProcessorVersion == XsltProcessorVersion.Xslt30 && root.Attribute("_version") != null))   // a shadow attribute can supply it (S1)
                throw new XsltStaticException("XTSE0010", $"xsl:{root.Name.LocalName} requires the attribute 'version'");
            _validator.ProcessModule(root, onReference);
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
