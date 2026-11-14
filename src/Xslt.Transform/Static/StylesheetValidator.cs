using System.Text.RegularExpressions;
using System.Xml.Linq;
using Xslt.Transform.Compilation;

namespace Xslt.Transform.Static;

/// <summary>
/// Structural static analysis of one stylesheet module, run on the loaded element tree before declarations are collected:
/// <c>use-when</c> (elements that are excluded disappear before anything else looks at them), the element/attribute tables of the
/// specification (XTSE0010, XTSE0020, XTSE0090, XTSE0120, XTSE0130, XTSE0170, XTSE0190, XTSE0260, XTSE0805), forwards-compatible
/// behavior (unknown top-level elements and unknown attributes are ignored, unknown instructions need an <c>xsl:fallback</c>) and the
/// checks that depend only on the element itself (select versus content, duplicate parameters, reserved namespaces, ...).
/// It never touches XPath expressions: those are compiled later with the scope of the element.
/// </summary>
internal sealed partial class StylesheetValidator(CompileContext cc)
{
    private static readonly HashSet<string> ReservedNamespaces =
    [
        XsltNs.Uri, "http://www.w3.org/2005/xpath-functions", XsltNs.XmlUri, "http://www.w3.org/2001/XMLSchema",
        "http://www.w3.org/2001/XMLSchema-instance", "http://www.w3.org/2000/xmlns/",
    ];

    private static readonly HashSet<string> LreAttributes =
        [.. XsltSchema.StandardAttributes, "use-attribute-sets", "type", "validation", "inherit-namespaces"];

    [GeneratedRegex(@"^[+-]?([0-9]+(\.[0-9]*)?|\.[0-9]+)$")]
    private static partial Regex DecimalLexical();

    private bool _anyExtension;
    private readonly HashSet<string> _inputTypeAnnotations = [];

    /// <summary>Validates the module whose <c>xsl:stylesheet</c> / <c>xsl:transform</c> element is <paramref name="root"/> and applies <c>use-when</c>.</summary>
    public void ProcessModule(XElement root, Action<XElement>? onReference = null)
    {
        var savedReference = _onReference;
        _onReference = onReference;
        try { ProcessModuleCore(root); }
        finally { _onReference = savedReference; }
    }

    /// <summary>XSLT 3.0: called for each top-level xsl:include and xsl:import that survives use-when, so that the module can be loaded at that position.</summary>
    private Action<XElement>? _onReference;

    private void ProcessModuleCore(XElement root)
    {
        _anyExtension = root.DescendantsAndSelf().Any(e => e.Attribute(Scope.StdAttr(e, "extension-element-prefixes")) != null);
        if (_anyExtension && cc.Options.ProcessorVersion == XsltProcessorVersion.Xslt30) CheckExtensionNamespaces(root);
        StaticDeclarations.ResolveShadowAttributes(cc, root);
        XsltSchema.TryGet(root.Name.LocalName, cc.Options.ProcessorVersion, out var spec);
        CheckAttributes(root, spec);
        if (root.Attribute("default-validation") is { } dv)
        {
            string v = dv.Value.Trim();
            if (v is not ("strip" or "preserve" or "strict" or "lax")) throw Err("XTSE0020", $"The value '{dv.Value}' of default-validation is not allowed");
            // The permitted values are preserve and strip (XSLT 3.0 24.4; the W3C test attr/validation/validation-0110 expects XTSE0020 for strict in a schema-aware 2.0 stylesheet too).
            if (cc.Options.EnableSchemaAwareness && v is "strict" or "lax") throw Err("XTSE0020", $"The value '{dv.Value}' of default-validation is not allowed: only preserve and strip are");
            if (!cc.Options.EnableSchemaAwareness && v != "strip" && !(v == "preserve" && PreserveAllowed(root)) && !(v == "lax" && cc.Options.ProcessorVersion == XsltProcessorVersion.Xslt30)) throw Err("XTSE1660", "A basic XSLT processor supports only default-validation=\"strip\"");
        }
        if (root.Attribute("input-type-annotations") is { } ita && ita.Value.Trim() is "strip" or "preserve")
        {
            _inputTypeAnnotations.Add(ita.Value.Trim());
            if (ita.Value.Trim() == "strip" && cc.Options.EnableSchemaAwareness) cc.StripInputAnnotations = true;   // SC8
            if (_inputTypeAnnotations.Count > 1)
                throw Err("XTSE0265", "One module specifies input-type-annotations=\"strip\" and another \"preserve\"");
        }
        // use-when on the xsl:stylesheet / xsl:transform element itself excludes the whole module.
        if (!UseWhen.IsIncluded(cc, root)) root.RemoveNodes();
        ApplyUseWhen(root);

        StripBlankText(root, "XTSE0120");
        foreach (var node in root.Nodes().ToList())
        {
            if (node is not XElement child) continue;
            if (child.Name.Namespace == XNamespace.None)
                throw Err("XTSE0130", $"The top-level element '{child.Name.LocalName}' is not in a namespace");
            if (child.Name.Namespace != XsltNs.Xsl) continue; // user-defined data element
            string local = child.Name.LocalName;
            if (XsltSchema.TryGet(local, cc.Options.ProcessorVersion, out var cs) && cs.IsDeclaration) ValidateXsl(child, cs);
            else if (Forwards(child)) child.Remove();
            else throw Err("XTSE0010", $"xsl:{local} is not allowed as a top-level element");
        }
    }

    private static XsltStaticException Err(string code, string message) => new(code, message);

    // ------------------------------------------------------------------ use-when

    /// <summary>Removes the child elements whose use-when evaluates to false.</summary>
    private void ApplyUseWhen(XElement parent)
    {
        foreach (var child in parent.Elements().ToList())
        {
            StaticDeclarations.ResolveShadowAttributes(cc, child);
            // An unknown top-level element is ignored in forwards-compatible mode, so its use-when is not even evaluated (forwards-008).
            if (child.Name.Namespace == XsltNs.Xsl && parent.Name.Namespace == XsltNs.Xsl && parent.Name.LocalName is "stylesheet" or "transform" or "package"
                && !(XsltSchema.TryGet(child.Name.LocalName, cc.Options.ProcessorVersion, out var known) && known.IsDeclaration) && Forwards(child))
                continue;
            if (!UseWhen.IsIncluded(cc, child)) child.Remove();
            else if (_onReference != null && parent.Name.Namespace == XsltNs.Xsl && parent.Name.LocalName is "stylesheet" or "transform" or "package"
                && child.Name.Namespace == XsltNs.Xsl && child.Name.LocalName is "include" or "import")
                _onReference(child);
            else if (parent.Name.Namespace == XsltNs.Xsl && parent.Name.LocalName is "stylesheet" or "transform" or "package" && cc.Options.ProcessorVersion == XsltProcessorVersion.Xslt30 && StaticDeclarations.IsStatic(child))
            {
                ApplyUseWhen(child); // the body of a static declaration must be empty once its excluded elements are gone
                cc.StaticDecls.Declare(cc, child);
            }
        }
    }

    // ------------------------------------------------------------------ compatibility flags and extension namespaces

    /// <summary>True if forwards-compatible behavior is in force for the element (the nearest [xsl:]version is above 2.0).</summary>
    private bool Forwards(XElement el)
    {
        for (var e = el; e != null; e = e.Parent)
        {
            bool xsl = e.Name.Namespace == XsltNs.Xsl;
            if (xsl && e.Name.LocalName is "output" or "result-document") continue;
            var v = e.Attribute(xsl ? "version" : XsltNs.Xsl + "version");
            if (v != null) return Scope.ParseVersion(v.Value) > Scope.ForwardsThreshold(cc.Options.ProcessorVersion);
        }
        return false;
    }

    /// <summary>XSLT 3.0: a reserved namespace (xsl, xs, xsi, fn, math, map, array, xml) cannot be an extension namespace (XTSE0085).</summary>
    private void CheckExtensionNamespaces(XElement root)
    {
        foreach (var e in root.DescendantsAndSelf())
        {
            if (e.Attribute(Scope.StdAttr(e, "extension-element-prefixes")) is not { } list) continue;
            foreach (var tok in list.Value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
            {
                string? uri = tok == "#default" ? e.GetDefaultNamespace().NamespaceName : e.GetNamespaceOfPrefix(tok)?.NamespaceName;
                if (uri != null && ReservedNamespaces.Contains(uri))
                    throw Err("XTSE0085", $"The reserved namespace '{uri}' cannot be an extension namespace");
            }
        }
    }

    private bool IsExtensionElement(XElement el)
    {
        if (!_anyExtension || el.Name.Namespace == XNamespace.None) return false;
        for (var e = el; e != null; e = e.Parent)
        {
            var list = e.Attribute(Scope.StdAttr(e, "extension-element-prefixes"));
            if (list == null) continue;
            foreach (var tok in list.Value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
            {
                string? uri = tok == "#default" ? e.GetDefaultNamespace().NamespaceName : e.GetNamespaceOfPrefix(tok)?.NamespaceName;
                if (uri == el.Name.NamespaceName) return true;
            }
        }
        return false;
    }

    // ------------------------------------------------------------------ attributes

    private void CheckAttributes(XElement el, ElementSpec? spec)
    {
        bool forwards = Forwards(el);
        foreach (var a in el.Attributes())
        {
            if (a.IsNamespaceDeclaration) continue;
            var ns = a.Name.Namespace;
            if (ns == XNamespace.None)
            {
                string name = a.Name.LocalName;
                if (spec != null && spec.Attributes.TryGetValue(name, out var info) && XsltSchema.Known(info.Since, cc.Options.ProcessorVersion))
                {
                    if (info.Kind is AttrKind.YesNo or AttrKind.Enum && !(info.Avt && a.Value.Contains('{')) && !info.Values!.Contains(a.Value.Trim())
                        && !(info.Kind == AttrKind.YesNo && XsltSchema.IsBoolean30(a.Value, cc.Options.ProcessorVersion))
                        && !(name == "standalone" && XsltSchema.IsBoolean30(a.Value, cc.Options.ProcessorVersion)))  // S7: standalone takes the 3.0 boolean spellings too
                        throw Err("XTSE0020", $"The value '{a.Value}' of the attribute {name} on xsl:{el.Name.LocalName} is not allowed");
                    // XSLT 3.0 spellings of a boolean are normalised to yes/no here, so that every reader of the attribute (output parameters, sort, ...) sees one form.
                    if ((info.Kind == AttrKind.YesNo || name == "standalone") && XsltSchema.IsBoolean30(a.Value, cc.Options.ProcessorVersion))
                        a.Value = a.Value.Trim() is "true" or "1" ? "yes" : "no";
                    if (info.Kind == AttrKind.QName && !IsLexicalQName(a.Value.Trim()))
                        throw Err("XTSE0020", $"The value '{a.Value}' of the attribute {name} on xsl:{el.Name.LocalName} is not a QName");
                    if (info.Kind == AttrKind.Char && a.Value.EnumerateRunes().Count() != 1)
                        throw Err("XTSE0020", $"The value '{a.Value}' of the attribute {name} on xsl:{el.Name.LocalName} must be a single character");
                }
                else if (!XsltSchema.StandardAttributes.Contains(name) && !XsltSchema.IsStandardAttribute30(name, cc.Options.ProcessorVersion) && !XsltSchema.IsS2StandardAttribute(name, cc.Options.ProcessorVersion))
                {
                    if (!forwards) throw Err("XTSE0090", $"The attribute '{name}' is not allowed on xsl:{el.Name.LocalName}");
                }
            }
            else if (ns == XsltNs.Xsl)
            {
                if (!forwards) throw Err("XTSE0090", $"The attribute 'xsl:{a.Name.LocalName}' is not allowed on xsl:{el.Name.LocalName}");
            }
        }
        if (spec != null)
            foreach (var r in spec.Required)
                if (el.Attribute(r) == null)
                {
                    // Schema-aware features this processor lacks (XTSE1660) are reported before a missing attribute (S8e).
                    if (cc.Options.ProcessorVersion == XsltProcessorVersion.Xslt30 && el.Name.Namespace == XsltNs.Xsl && (el.Attribute("type") != null || el.Attribute("validation") != null)) CheckValidationAttributes(el);
                    throw Err("XTSE0010", $"xsl:{el.Name.LocalName} requires the attribute '{r}'");
                }
        CheckStandardAttributes(el);
    }

    private static void CheckStandardAttributes(XElement el)
    {
        var version = el.Attribute(Scope.StdAttr(el, "version"));
        bool ownVersion = el.Name.Namespace == XsltNs.Xsl && el.Name.LocalName is "output" or "result-document";
        if (version != null && !ownVersion) Scope.ParseVersion(version.Value);
        if (el.Attribute(Scope.StdAttr(el, "default-collation")) is { } collation)
        {
            if (Xslt.XPath.Collations.TryResolveList(collation.Value, el.BaseUri) == null)
                throw Err("XTSE0125", $"None of the collation URIs '{collation.Value}' is recognized");
        }
    }

    /// <summary>validation="preserve" is accepted (and means strip) by a 3.0 processor, whatever the stylesheet version (validation-0103b/0105b/0106a use version="2.0" stylesheets and expect it to be accepted); a 2.0 processor keeps XTSE1660.</summary>
    private bool PreserveAllowed(XElement el) => cc.Options.ProcessorVersion == XsltProcessorVersion.Xslt30;

    /// <summary>XTSE1505 and XTSE1660: this processor is not schema-aware, so validation is always strip and types are unsupported.</summary>
    private void CheckValidationAttributes(XElement el)
    {
        bool v30 = cc.Options.ProcessorVersion == XsltProcessorVersion.Xslt30;
        bool xsl = el.Name.Namespace == XsltNs.Xsl;
        var type = el.Attribute(xsl ? "type" : XsltNs.Xsl + "type");
        var validation = el.Attribute(xsl ? "validation" : XsltNs.Xsl + "validation");
        if (type != null && validation != null) throw Err("XTSE1505", "Both type and validation are specified");
        if (type != null)
        {
            // SC8/SC9: a schema-aware compilation checks the type name once the schemas are known (XTSE1520, XTSE1530) and validates against it at run time.
            if (cc.Options.EnableSchemaAwareness) { (cc.TypeAttributeUses ??= []).Add(el); return; }
            throw Err("XTSE1660", "A basic XSLT processor does not support the type attribute");
        }
        if (cc.Options.EnableSchemaAwareness)
        {
            if (validation != null && validation.Value.Trim() is not ("strict" or "lax" or "preserve" or "strip" or "#default")) throw Err("XTSE0020", $"The value '{validation.Value}' is not a valid validation value");
            return;
        }
        if (validation != null && validation.Value.Trim() != "strip" && !(validation.Value.Trim() == "preserve" && PreserveAllowed(el)) && !(v30 && validation.Value.Trim() == "lax"))   // S8b: 3.0 basic processors accept preserve (there are no type annotations to preserve)
            throw Err("XTSE1660", $"A basic XSLT processor supports only validation=\"strip\", not '{validation.Value}'");
    }

    // ------------------------------------------------------------------ XSLT elements

    private void ValidateXsl(XElement el, ElementSpec spec)
    {
        CheckAttributes(el, spec);
        if (spec.Content != ContentModel.Any && spec.Content != ContentModel.TopLevel) ApplyUseWhen(el);
        ValidateContent(el, spec);
        ExtraChecks(el, spec); // after the content model: "content does not correspond" (XTSE0010) is reported before select-versus-content conflicts
    }

    private static bool IsXsl(XNode n, string local) => n is XElement e && e.Name == XsltNs.Xsl + local;

    /// <summary>
    /// Whitespace-only text that survived stylesheet whitespace stripping (xml:space="preserve") is ignored in elements that
    /// cannot contain text; any other text is an error with <paramref name="code"/>.
    /// </summary>
    private static void StripBlankText(XElement el, string code)
    {
        foreach (var t in el.Nodes().OfType<XText>().ToList())
        {
            if (!string.IsNullOrWhiteSpace(t.Value)) throw Err(code, $"Text is not allowed in {el.Name.LocalName}");
            t.Remove();
        }
    }

    private void ValidateContent(XElement el, ElementSpec spec)
    {
        string name = el.Name.LocalName;
        if (spec.Content is not (ContentModel.Any or ContentModel.Empty or ContentModel.TextOnly or ContentModel.SequenceConstructor
            or ContentModel.ParamsThenSequence or ContentModel.SortsThenSequence or ContentModel.SortsPlusSequence))
            StripBlankText(el, "XTSE0010");
        var nodes = el.Nodes().ToList();
        switch (spec.Content)
        {
            case ContentModel.Any: break;
            case ContentModel.Empty:
                if (nodes.Count > 0) throw Err("XTSE0260", $"xsl:{name} must be empty");
                break;
            case ContentModel.TextOnly:
                if (nodes.Any(n => n is XElement)) throw Err("XTSE0010", $"xsl:{name} may contain only text");
                break;
            case ContentModel.SequenceConstructor:
                ValidateSequence(nodes, el);
                break;
            case ContentModel.ParamsThenSequence:
            {
                int i = 0;
                var seen = new HashSet<string>();
                nodes = LeadingContextItem(el, nodes);
                nodes = DropBlankTextBefore(nodes, "param");
                while (i < nodes.Count && IsXsl(nodes[i], "param"))
                {
                    var p = (XElement)nodes[i];
                    ValidateXsl(p, ParamSpec);
                    if (name == "function" && (p.Attribute("select") != null || p.Nodes().Any()))
                        throw Err("XTSE0760", "A parameter of a stylesheet function must not have a default value");
                    if (name == "function" && p.Attribute("required") is { } req)
                    {
                        // XSLT 3.0 allows required="yes" on a function parameter; XSLT 2.0 has no such attribute there.
                        if (cc.Options.ProcessorVersion == XsltProcessorVersion.Xslt20 && !Forwards(p))
                            throw Err("XTSE0090", "A parameter of a stylesheet function must not have a required attribute in XSLT 2.0");
                        if (req.Value.Trim() != "yes")
                            throw Err(cc.Options.ProcessorVersion == XsltProcessorVersion.Xslt30 ? "XTSE0020" : "XTSE0090", "A parameter of a stylesheet function may only have required=\"yes\"");
                    }
                    if (!seen.Add(ExpandedName(p, p.Attribute("name")!.Value)))
                        throw Err("XTSE0580", $"Duplicate parameter name '{p.Attribute("name")!.Value}'");
                    i++;
                }
                ValidateSequence(nodes.Skip(i), el);
                break;
            }
            case ContentModel.SortsThenSequence:
            {
                nodes = DropBlankTextBefore(nodes, "sort");
                int i = ValidateSorts(nodes, el);
                ValidateSequence(nodes.Skip(i), el);
                break;
            }
            case ContentModel.SortsPlusSequence:
            {
                nodes = DropBlankTextBefore(nodes, "sort");
                int i = ValidateSorts(nodes, el);
                if (el.Attribute("select") != null)
                {
                    foreach (var rest in nodes.Skip(i))
                        if (!IsXsl(rest, "fallback")) throw Err("XTSE1040", "xsl:perform-sort with select may contain only xsl:sort and xsl:fallback");
                }
                else if (i == 0) throw Err("XTSE0010", "xsl:perform-sort requires at least one xsl:sort");
                ValidateSequence(nodes.Skip(i), el);
                break;
            }
            case ContentModel.SortsAndWithParams:
            {
                var seen = new HashSet<string>();
                bool first = true;
                foreach (var n in nodes)
                {
                    if (IsXsl(n, "sort")) { ValidateSort((XElement)n, first); first = false; }
                    else if (IsXsl(n, "with-param")) ValidateWithParam((XElement)n, seen);
                    else throw Err("XTSE0010", $"xsl:{name} may contain only xsl:sort and xsl:with-param");
                }
                break;
            }
            case ContentModel.WithParams:
            case ContentModel.WithParamsAndFallback:
            {
                var seen = new HashSet<string>();
                foreach (var n in nodes)
                {
                    if (IsXsl(n, "with-param")) ValidateWithParam((XElement)n, seen);
                    else if (spec.Content == ContentModel.WithParamsAndFallback && IsXsl(n, "fallback")) ValidateXsl((XElement)n, XsltSchema.TryGet("fallback", out var fb) ? fb : spec);
                    else throw Err("XTSE0010", $"xsl:{name} may contain only xsl:with-param");
                }
                break;
            }
            case ContentModel.Choose:
            {
                int whens = 0; bool otherwise = false;
                foreach (var n in nodes)
                {
                    if (otherwise) throw Err("XTSE0010", "Nothing may follow xsl:otherwise in xsl:choose");
                    if (IsXsl(n, "when")) { whens++; ValidateXsl((XElement)n, SpecOf("when")); }
                    else if (IsXsl(n, "otherwise")) { otherwise = true; ValidateXsl((XElement)n, SpecOf("otherwise")); }
                    else throw Err("XTSE0010", "xsl:choose may contain only xsl:when and xsl:otherwise");
                }
                if (whens == 0) throw Err("XTSE0010", "xsl:choose requires at least one xsl:when");
                break;
            }
            case ContentModel.AnalyzeString:
            {
                int stage = 0; bool matching = false, nonMatching = false;
                foreach (var n in nodes)
                {
                    if (IsXsl(n, "matching-substring") && stage == 0) { matching = true; stage = 1; ValidateXsl((XElement)n, SpecOf("matching-substring")); }
                    else if (IsXsl(n, "non-matching-substring") && stage <= 1) { nonMatching = true; stage = 2; ValidateXsl((XElement)n, SpecOf("non-matching-substring")); }
                    else if (IsXsl(n, "fallback")) { stage = 3; ValidateXsl((XElement)n, SpecOf("fallback")); }
                    else throw Err("XTSE0010", "xsl:analyze-string content must be xsl:matching-substring?, xsl:non-matching-substring?, xsl:fallback*");
                }
                if (!matching && !nonMatching) throw Err("XTSE1130", "xsl:analyze-string requires xsl:matching-substring or xsl:non-matching-substring");
                break;
            }
            case ContentModel.Attributes:
                foreach (var n in nodes)
                    if (IsXsl(n, "attribute")) ValidateXsl((XElement)n, SpecOf("attribute"));
                    else throw Err("XTSE0010", "xsl:attribute-set may contain only xsl:attribute");
                break;
            case ContentModel.OutputCharacters:
                foreach (var n in nodes)
                    if (IsXsl(n, "output-character")) ValidateXsl((XElement)n, SpecOf("output-character"));
                    else throw Err("XTSE0010", "xsl:character-map may contain only xsl:output-character");
                break;
            case ContentModel.FallbackOnly:
                foreach (var n in nodes)
                    if (IsXsl(n, "fallback")) ValidateXsl((XElement)n, SpecOf("fallback"));
                    else throw Err("XTSE0010", $"xsl:{name} may contain only xsl:fallback");
                break;
        }
    }

    private static ElementSpec SpecOf(string local) => XsltSchema.TryGet(local, out var s) ? s : throw new InvalidOperationException(local);

    private static ElementSpec ParamSpec => SpecOf("param");

    /// <summary>
    /// Whitespace-only text (kept by xml:space="preserve") before or between the leading <paramref name="local"/> children is stripped:
    /// it is not part of the sequence constructor that follows them.
    /// </summary>
    private static List<XNode> DropBlankTextBefore(List<XNode> nodes, string local)
    {
        int lastLeading = -1;
        for (int k = 0; k < nodes.Count; k++)
        {
            if (nodes[k] is XText t && string.IsNullOrWhiteSpace(t.Value)) continue;
            if (IsXsl(nodes[k], local)) { lastLeading = k; continue; }
            break;
        }
        if (lastLeading < 0) return nodes;
        for (int k = 0; k < lastLeading; k++)
            if (nodes[k] is XText) nodes[k].Remove();
        return nodes.Where(n => n.Parent != null).ToList();
    }

    private int ValidateSorts(List<XNode> nodes, XElement el)
    {
        int i = 0;
        while (i < nodes.Count && IsXsl(nodes[i], "sort")) { ValidateSort((XElement)nodes[i], i == 0); i++; }
        return i;
    }

    private void ValidateSort(XElement sort, bool first)
    {
        ValidateXsl(sort, SpecOf("sort"));
        if (!first && sort.Attribute("stable") != null) throw Err("XTSE1017", "Only the first xsl:sort may have a stable attribute");
    }

    private void ValidateWithParam(XElement wp, HashSet<string> seen)
    {
        ValidateXsl(wp, SpecOf("with-param"));
        if (!seen.Add(ExpandedName(wp, wp.Attribute("name")!.Value)))
            throw Err("XTSE0670", $"Duplicate xsl:with-param '{wp.Attribute("name")!.Value}'");
    }

    /// <summary>Prefix-independent identity of a QName attribute value ("{uri}local"); the lexical text when the prefix is unbound (reported later).</summary>
    private static string ExpandedName(XElement context, string lexical)
    {
        string s = lexical.Trim();
        int colon = s.IndexOf(':');
        if (colon < 0) return s;
        string? uri = context.GetNamespaceOfPrefix(s[..colon])?.NamespaceName;
        return uri == null ? s : "{" + uri + "}" + s[(colon + 1)..];
    }

    // ------------------------------------------------------------------ sequence constructors

    private void ValidateSequence(IEnumerable<XNode> nodes, XElement parent)
    {
        var all = nodes as IList<XNode> ?? nodes.ToList();
        // XSLT 3.0: an XSLT element that is not allowed among the instructions is a content error of this sequence constructor,
        // reported before the attributes and content of its preceding siblings are examined (S8c).
        if (cc.Options.ProcessorVersion == XsltProcessorVersion.Xslt30)
            foreach (var n in all)
                if (n is XElement { Name.Namespace: var ns } x && ns == XsltNs.Xsl) CheckInstructionAllowed(x);
        foreach (var n in all)
        {
            if (n is not XElement c) continue;
            if (c.Name.Namespace == XsltNs.Xsl) ValidateInstruction(c);
            else if (IsExtensionElement(c)) ValidateFallbacksOnly(c);
            else ValidateLiteralResultElement(c);
        }
    }

    private void CheckInstructionAllowed(XElement c)
    {
        string local = c.Name.LocalName;
        if (XsltSchema.TryGet(local, cc.Options.ProcessorVersion, out var spec) && spec.IsInstruction) return;
        if (local is "include" or "import") return;   // reported with their own codes by ValidateInstruction
        if (Forwards(c) && c.Elements(XsltNs.Xsl + "fallback").Any()) return;
        throw Err("XTSE0010", $"xsl:{local} is not allowed here");
    }

    private void ValidateInstruction(XElement c)
    {
        string local = c.Name.LocalName;
        if (XsltSchema.TryGet(local, cc.Options.ProcessorVersion, out var spec) && spec.IsInstruction) { ValidateXsl(c, spec); return; }
        if (local == "include") throw Err("XTSE0170", "xsl:include must be a top-level element");
        if (local == "import") throw Err("XTSE0190", "xsl:import must be a top-level element");
        // Not an instruction of XSLT 2.0: forwards-compatible behavior evaluates the xsl:fallback children instead.
        if (Forwards(c) && c.Elements(XsltNs.Xsl + "fallback").Any()) { ValidateFallbacksOnly(c); return; }
        throw Err("XTSE0010", $"xsl:{local} is not allowed here");
    }

    /// <summary>An extension instruction or an unknown future instruction: only its xsl:fallback children are examined.</summary>
    private void ValidateFallbacksOnly(XElement c)
    {
        ApplyUseWhen(c);
        foreach (var f in c.Elements(XsltNs.Xsl + "fallback").ToList()) ValidateXsl(f, SpecOf("fallback"));
    }

    private void ValidateLiteralResultElement(XElement el)
    {
        bool forwards = Forwards(el);
        foreach (var a in el.Attributes())
        {
            if (a.IsNamespaceDeclaration || a.Name.Namespace != XsltNs.Xsl) continue;
            if (!LreAttributes.Contains(a.Name.LocalName) && !XsltSchema.IsStandardAttribute30(a.Name.LocalName, cc.Options.ProcessorVersion) && !XsltSchema.IsS2StandardAttribute(a.Name.LocalName, cc.Options.ProcessorVersion) && !forwards)
                throw Err("XTSE0805", $"Unknown XSLT attribute xsl:{a.Name.LocalName} on a literal result element");
        }
        CheckStandardAttributes(el);
        CheckValidationAttributes(el);
        ApplyUseWhen(el);
        ValidateSequence(el.Nodes().ToList(), el);
    }

    // ------------------------------------------------------------------ element specific checks

    private void ExtraChecks(XElement el, ElementSpec spec)
    {
        // Per-package static checks (Validator.S<n>.cs); each is a no-op until its package fills it.
        CheckS1(el, spec); CheckS2(el, spec); CheckS3(el, spec); CheckS4(el, spec); CheckS5a(el, spec); CheckS5b(el, spec); CheckS6(el, spec); CheckS7(el, spec); CheckS9a(el, spec);
        string name = el.Name.LocalName;
        bool hasContent = el.Nodes().Any();
        foreach (var patternAttribute in PatternAttributes(name))
            if (el.Attribute(patternAttribute) is { } pattern) CheckNoGroupFunctions(pattern.Value);
        switch (name)
        {
            case "variable":
            case "param":
            case "with-param":
                CheckReservedName(el, "name");
                if (name == "param" && el.Attribute("required")?.Value.Trim() == "yes" && (el.Attribute("select") != null || hasContent)
                    && !(el.Parent is { } fn && fn.Name == XsltNs.Xsl + "function"))
                    throw Err("XTSE0010", "A parameter with required=\"yes\" must have no select attribute and no content");
                if (name == "param" && el.Parent is { } owner && owner.Name.LocalName is "stylesheet" or "transform" or "package" or "function"
                    && owner.Name.Namespace == XsltNs.Xsl && el.Attribute("tunnel")?.Value.Trim() == "yes")
                    throw Err("XTSE0020", "tunnel=\"yes\" is not allowed on a stylesheet or function parameter");
                if (el.Attribute("select") != null && hasContent && !(name == "param" && el.Parent is { } p && p.Name == XsltNs.Xsl + "function"))
                    throw Err("XTSE0620", $"xsl:{name} has both a select attribute and content");
                break;
            case "value-of":
                // XSLT 3.0 allows an empty xsl:value-of (no select, no content).
                if (el.Attribute("select") != null ? hasContent : !hasContent && cc.Options.ProcessorVersion == XsltProcessorVersion.Xslt20)
                    throw Err("XTSE0870", "xsl:value-of requires exactly one of select and content");
                break;
            case "attribute":
                if (el.Attribute("select") != null && hasContent) throw Err("XTSE0840", "xsl:attribute has both select and content");
                CheckValidationAttributes(el);
                break;
            case "processing-instruction":
                if (el.Attribute("select") != null && hasContent) throw Err("XTSE0880", "xsl:processing-instruction has both select and content");
                break;
            case "comment":
                if (el.Attribute("select") != null && hasContent) throw Err("XTSE0940", "xsl:comment has both select and content");
                break;
            case "namespace":
            {
                bool select = el.Attribute("select") != null;
                bool onlyFallback = el.Nodes().All(n => IsXsl(n, "fallback"));
                if (select ? !onlyFallback : !hasContent) throw Err("XTSE0910", "xsl:namespace requires exactly one of select and content");
                break;
            }
            case "number":
                if (el.Attribute("value") != null && (el.Attribute("select") != null || el.Attribute("level") != null || el.Attribute("count") != null || el.Attribute("from") != null))
                    throw Err("XTSE0975", "xsl:number value must not be combined with select, level, count or from");
                break;
            case "key":
            {
                CheckReservedName(el, "name");
                if (el.Attribute("collation") is { } keyCollation && Xslt.XPath.Collations.TryResolve(keyCollation.Value.Trim(), el.BaseUri) == null)
                    throw Err("XTSE1210", $"The collation '{keyCollation.Value}' is not recognized");
                bool use = el.Attribute("use") != null;
                if (use == hasContent) throw Err("XTSE1205", "xsl:key requires exactly one of the use attribute and content");
                break;
            }
            case "sort":
                if (el.Attribute("select") != null && hasContent) throw Err("XTSE1015", "xsl:sort has both select and content");
                break;
            case "for-each-group":
            {
                int n = new[] { "group-by", "group-adjacent", "group-starting-with", "group-ending-with" }.Count(a => el.Attribute(a) != null);
                if (n != 1) throw Err("XTSE1080", "xsl:for-each-group requires exactly one of group-by, group-adjacent, group-starting-with, group-ending-with");
                if (el.Attribute("collation") != null && el.Attribute("group-by") == null && el.Attribute("group-adjacent") == null)
                    throw Err("XTSE1090", "The collation attribute requires group-by or group-adjacent");
                break;
            }
            case "element":
            case "copy":
            case "copy-of":
            case "document":
            case "result-document":
            case "validate":
                CheckValidationAttributes(el);
                break;
            case "template":
                CheckTemplate(el);
                break;
            case "apply-templates":
                if (el.Attribute("mode") is { } m && !IsModeToken(m.Value.Trim()) && !IsS2ModeToken(m.Value.Trim()))
                    throw Err("XTSE0020", $"'{m.Value}' is not a valid mode");
                break;
            case "decimal-format":
                CheckReservedName(el, "name");
                CheckDecimalFormat(el);
                break;
            case "attribute-set":
            case "character-map":
            case "output":
                CheckReservedName(el, "name");
                break;
            case "function":
            {
                string lexical = el.Attribute("name")!.Value.Trim();
                if (!lexical.Contains(':') && !(cc.Options.ProcessorVersion == XsltProcessorVersion.Xslt30 && lexical.StartsWith("Q{", StringComparison.Ordinal))) throw Err("XTSE0740", "A stylesheet function must have a prefixed name");
                CheckReservedName(el, "name");
                break;
            }
            case "import-schema":
                if (!cc.Options.EnableSchemaAwareness) throw Err("XTSE1650", "xsl:import-schema is not supported: this processor is not schema-aware");
                break;   // SC8: the declaration is processed as a whole by SchemaImports once the modules are loaded
        }
    }

    private static string[] PatternAttributes(string element) => element switch
    {
        "template" or "key" => ["match"],
        "number" => ["count", "from"],
        "for-each-group" => ["group-starting-with", "group-ending-with"],
        _ => [],
    };

    /// <summary>current-group() and current-grouping-key() must not be used in a pattern (XTSE1060, XTSE1070).</summary>
    private static void CheckNoGroupFunctions(string pattern)
    {
        string text = StringLiteral().Replace(pattern, "''");
        if (CurrentGroup().IsMatch(text)) throw Err("XTSE1060", "current-group() must not be used in a pattern");
        if (CurrentGroupingKey().IsMatch(text)) throw Err("XTSE1070", "current-grouping-key() must not be used in a pattern");
    }

    [GeneratedRegex("'[^']*'|\"[^\"]*\"")]
    private static partial Regex StringLiteral();

    [GeneratedRegex(@"(?<![-\w.])current-group\s*\(")]
    private static partial Regex CurrentGroup();

    [GeneratedRegex(@"(?<![-\w.])current-grouping-key\s*\(")]
    private static partial Regex CurrentGroupingKey();

    /// <summary>XTSE1295 (zero-digit must be a digit with value zero) and XTSE1300 (explicitly given picture characters must be distinct).</summary>
    private static void CheckDecimalFormat(XElement el)
    {
        if (el.Attribute("zero-digit") is { } zero)
        {
            var rune = zero.Value.EnumerateRunes().First();
            if (System.Text.Rune.GetUnicodeCategory(rune) != System.Globalization.UnicodeCategory.DecimalDigitNumber
                || System.Text.Rune.GetNumericValue(rune) != 0)
                throw Err("XTSE1295", $"The zero-digit '{zero.Value}' is not a digit with value zero");
        }
        var seen = new HashSet<string>();
        foreach (var attribute in new[] { "decimal-separator", "grouping-separator", "percent", "per-mille", "zero-digit", "digit", "pattern-separator" })
            if (el.Attribute(attribute) is { } a && !seen.Add(a.Value))
                throw Err("XTSE1300", $"The character '{a.Value}' is used for more than one purpose in xsl:decimal-format");
    }

    /// <summary>A lexical QName (NCName or prefix:NCName), or an EQName Q{uri}local.</summary>
    private static bool IsLexicalQName(string s)
    {
        if (s.StartsWith("Q{", StringComparison.Ordinal))
        {
            int close = s.IndexOf('}');
            return close > 0 && XsltNs.IsNCName(s[(close + 1)..]);
        }
        int colon = s.IndexOf(':');
        return XsltNs.IsNCName(colon < 0 ? s : s[(colon + 1)..]) && (colon < 0 || XsltNs.IsNCName(s[..colon]));
    }

    private static bool IsModeToken(string t)
    {
        if (t is "#default" or "#current") return true;
        int colon = t.IndexOf(':');
        return XsltNs.IsNCName(colon < 0 ? t : t[(colon + 1)..]) && (colon < 0 || XsltNs.IsNCName(t[..colon]));
    }

    private static void CheckTemplate(XElement el)
    {
        var match = el.Attribute("match");
        var tname = el.Attribute("name");
        if (match == null && tname == null) throw Err("XTSE0500", "xsl:template requires a match or a name attribute");
        if (match == null && (el.Attribute("mode") != null || el.Attribute("priority") != null))
            throw Err("XTSE0500", "xsl:template without match must not have mode or priority");
        if (el.Attribute("priority") is { } pr && !DecimalLexical().IsMatch(pr.Value.Trim()))
            throw Err("XTSE0530", $"The priority '{pr.Value}' is not a decimal number");
        if (el.Attribute("mode") is { } mode)
        {
            var tokens = mode.Value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            if (tokens.Length == 0 || tokens.Distinct().Count() != tokens.Length || (tokens.Contains("#all") && tokens.Length > 1))
                throw Err("XTSE0550", $"Invalid mode list '{mode.Value}'");
            foreach (var t in tokens)
            {
                if (t is "#all" or "#default" or "#unnamed" || t.StartsWith("Q{", StringComparison.Ordinal)) continue; // 3.0 spellings: refused later in 2.0 mode
                int colon = t.IndexOf(':');
                string local = colon < 0 ? t : t[(colon + 1)..];
                if (!XsltNs.IsNCName(local) || (colon >= 0 && !XsltNs.IsNCName(t[..colon])))
                    throw Err("XTSE0550", $"Invalid mode name '{t}'");
            }
        }
        CheckReservedName(el, "name");
    }

    private static void CheckReservedName(XElement el, string attribute)
    {
        var a = el.Attribute(attribute);
        if (a == null) return;
        string s = a.Value.Trim();
        int colon = s.IndexOf(':');
        if (colon < 0) return;
        string? uri = s[..colon] == "xml" ? XsltNs.XmlUri : el.GetNamespaceOfPrefix(s[..colon])?.NamespaceName;
        // xsl:initial-template is the one name in the XSLT namespace that a template may have (the default initial template, XSLT 3.0).
        if (uri == XsltNs.Uri && el.Name == XsltNs.Xsl + "template" && s[(colon + 1)..] == "initial-template") return;
        if (uri != null && ReservedNamespaces.Contains(uri))
            throw Err("XTSE0080", $"The name '{s}' is in a reserved namespace");
    }
}
