using System.Xml.Linq;
using Xslt.XPath;
using Xslt.Schema;
using Xslt.Transform.Compilation;
using Xslt.Transform.Functions.Defined;
using Xslt.XPath.Security;

namespace Xslt.Transform.Static;

/// <summary>
/// SC8: the schema components of a stylesheet. Runs once per compilation (per package) after the modules are flattened and before any expression is
/// compiled: collects the <c>xsl:import-schema</c> declarations (namespace only, <c>schema-location</c>, inline <c>xs:schema</c>), applies the
/// import precedence rule of XTSE0215, loads everything through <see cref="XsdSchemaCompiler"/> under the security policy of the compilation
/// and merges the result with <see cref="XsltCompilerOptions.SchemaSet"/>. Does nothing unless <see cref="XsltCompilerOptions.EnableSchemaAwareness"/> is true.
/// </summary>
internal static class SchemaImports
{
    private static readonly XNamespace Xs = "http://www.w3.org/2001/XMLSchema";

    /// <summary>True for an <c>xsl:import-schema</c> declaration element.</summary>
    internal static bool IsImport(XElement e) => e.Name == XsltNs.Xsl + "import-schema";

    public static void Resolve(CompileContext cc, IEnumerable<Declaration> declarations, SecurityPolicy? security, string? principalBase)
    {
        var options = cc.Options;
        if (!options.EnableSchemaAwareness) return;
        var host = options.SchemaSet;
        var imports = new List<(Declaration Decl, string? Key, XElement? Inline)>();
        foreach (var d in declarations)
        {
            if (!IsImport(d.Element)) continue;
            var el = d.Element;
            var inline = Inline(el);
            string? ns = el.Attribute("namespace")?.Value.Trim();
            if (ns is { Length: 0 }) throw new XsltStaticException("XTSE0020", "The zero-length string is not a valid value for the namespace attribute of xsl:import-schema");
            string? location = el.Attribute("schema-location")?.Value.Trim();
            string? key = ns;
            if (inline != null)
            {
                if (location != null) throw new XsltStaticException("XTSE0215", "xsl:import-schema contains an xs:schema element and has a schema-location attribute");
                string tns = inline.Attribute("targetNamespace")?.Value.Trim() ?? "";
                if (ns != null && ns != tns) throw new XsltStaticException("XTSE0215", $"The namespace '{ns}' of xsl:import-schema conflicts with the target namespace '{tns}' of the contained schema");
                key = tns;
            }
            else if (ns == null && location == null) key = "";   // no namespace, no location: a no-namespace schema is imported if one can be located
            imports.Add((d, key, inline));
        }

        XsdSchemaSet? result = host;
        if (imports.Count > 0)
        {
            // Two declarations for the same namespace: only the one with the highest import precedence is used (all of them when they tie).
            var best = new Dictionary<string, int>();
            foreach (var (d, key, _) in imports)
                if (key != null) best[key] = best.TryGetValue(key, out int p) ? Math.Max(p, d.Precedence) : d.Precedence;
            var active = imports.Where(i => i.Key == null || (i.Decl.Precedence == best[i.Key] && (host == null || !host.ContainsNamespace(i.Key)))).ToList();
            if (active.Count > 0 && Load(cc, active.Select(a => (a.Decl.Element, a.Inline)).ToList(), security, principalBase) is { } added) result = host == null ? added : XsdSchemaSet.Merge(host, added);
        }
        cc.SchemaSet = result;
        CheckTypeUses(cc);
    }

    /// <summary>XTSE1520 (the type is not a QName of an in-scope schema type), XTSE1530 (a complex type on xsl:attribute); a valid <c>type</c> is honoured at run time (SC9).</summary>
    /// <summary>XTSE3105: a template rule of a <c>typed="strict"</c> mode whose pattern starts with an element name that is no global element declaration.</summary>
    internal static void CheckStrictModePatterns(CompileContext cc, Modes.ModeTable modes)
    {
        if (cc.SchemaSet == null || cc.ModeRules.Count == 0 && cc.AllModeRules.Count == 0) return;
        foreach (var mode in modes.Names)
        {
            if (!modes.Get(mode).TypedKeywordStrict) continue;
            var rules = cc.ModeRules.TryGetValue(mode, out var own) ? own.Concat(cc.AllModeRules) : cc.AllModeRules;
            foreach (var rule in rules)
                if (rule.Pattern.FirstElementNameTest() is { } name && !cc.SchemaSet.TryGetElement(name, out _))
                    throw new XsltStaticException("XTSE3105", $"The match pattern of a template rule in the typed=\"strict\" mode '{mode}' starts with the element name '{name}', which is not a global element declaration");
        }
    }

    private static void CheckTypeUses(CompileContext cc)
    {
        if (cc.TypeAttributeUses is not { } uses) return;
        var schema = cc.SchemaSet ?? Xslt.XPath.Schema.BuiltInSchemaContext.Instance;
        foreach (var el in uses)
        {
            bool xsl = el.Name.Namespace == XsltNs.Xsl;
            string text = el.Attribute(xsl ? "type" : XsltNs.Xsl + "type")!.Value.Trim();
            var name = ResolveTypeName(el, text) ?? throw new XsltStaticException("XTSE1520", $"The type '{text}' is not a valid QName with a declared prefix");
            if (!schema.TryGetType(name, out var type)) throw new XsltStaticException("XTSE1520", $"The type '{text}' is not a type definition of the in-scope schema components");
            if (xsl && el.Name.LocalName == "attribute" && type.Kind == Xslt.XPath.Schema.SchemaTypeKind.Complex)
                throw new XsltStaticException("XTSE1530", $"The type '{text}' of xsl:attribute is a complex type");
        }
    }

    internal static Xslt.XPath.Xdm.QName? ResolveTypeName(XElement el, string text)
    {
        if (text.StartsWith("Q{", StringComparison.Ordinal))
        {
            int close = text.IndexOf('}');
            return close < 0 || !XsltNs.IsNCName(text[(close + 1)..]) ? null : new Xslt.XPath.Xdm.QName(text[2..close].Trim(), text[(close + 1)..]);
        }
        int colon = text.IndexOf(':');
        string prefix = colon < 0 ? "" : text[..colon], local = colon < 0 ? text : text[(colon + 1)..];
        if (!XsltNs.IsNCName(local) || (colon >= 0 && !XsltNs.IsNCName(prefix))) return null;
        if (colon < 0) return new Xslt.XPath.Xdm.QName(DefaultTypeNamespace(el), local);
        var ns = el.GetNamespaceOfPrefix(prefix);
        return ns == null || ns.NamespaceName.Length == 0 ? null : new Xslt.XPath.Xdm.QName(ns.NamespaceName, local, prefix);
    }

    /// <summary>An unprefixed type name is in the namespace of the effective <c>[xsl:]xpath-default-namespace</c>, if there is one (XSLT 2.0 19.2.1.2).</summary>
    private static string DefaultTypeNamespace(XElement el)
    {
        for (var e = el; e != null; e = e.Parent)
        {
            var a = e.Attribute(e.Name.Namespace == XsltNs.Xsl ? "xpath-default-namespace" : XsltNs.Xsl + "xpath-default-namespace");
            if (a != null) return a.Value.Trim();
        }
        return "";
    }

    private const string XmlNamespaceUri = "http://www.w3.org/XML/1998/namespace";

    /// <summary>The attribute declarations of the XML namespace (xml:lang, xml:space, xml:base, xml:id): an <c>xsl:import-schema namespace="http://www.w3.org/XML/1998/namespace"</c> without a document finds this schema.</summary>
    private const string XmlNamespaceSchema = """
        <xs:schema xmlns:xs="http://www.w3.org/2001/XMLSchema" targetNamespace="http://www.w3.org/XML/1998/namespace">
          <xs:attribute name="lang"><xs:simpleType><xs:union memberTypes="xs:language"><xs:simpleType><xs:restriction base="xs:string"><xs:enumeration value=""/></xs:restriction></xs:simpleType></xs:union></xs:simpleType></xs:attribute>
          <xs:attribute name="space"><xs:simpleType><xs:restriction base="xs:NCName"><xs:enumeration value="default"/><xs:enumeration value="preserve"/></xs:restriction></xs:simpleType></xs:attribute>
          <xs:attribute name="base" type="xs:anyURI"/>
          <xs:attribute name="id" type="xs:ID"/>
          <xs:attributeGroup name="specialAttrs"><xs:attribute ref="xml:base"/><xs:attribute ref="xml:lang"/><xs:attribute ref="xml:space"/></xs:attributeGroup>
        </xs:schema>
        """;

    private static XElement? Inline(XElement el)
    {
        XElement? schema = null;
        foreach (var child in el.Elements())
        {
            if (child.Name != Xs + "schema") throw new XsltStaticException("XTSE0010", $"xsl:import-schema may contain only an xs:schema element, found '{child.Name.LocalName}'");
            if (schema != null) throw new XsltStaticException("XTSE0010", "xsl:import-schema may contain only one xs:schema element");
            schema = child;
        }
        return schema;
    }

    /// <summary>
    /// Compiles the declarations; null when no schema document was found (not an error by itself: only references to names that were not imported are,
    /// XSLT 3.0 section 3.16). The read roots of the policy are the principal module only, as for <c>xsl:include</c>: an <c>xml:base</c> written in the
    /// stylesheet resolves the location but never widens what may be read.
    /// </summary>
    private static XsdSchemaSet? Load(CompileContext cc, List<(XElement Element, XElement? Inline)> items, SecurityPolicy? security, string? principalBase)
    {
        var policy = security ?? SecurityPolicy.Restricted;
        var access = Functions.NestedCompilation.ScopeOf(cc.Options, policy) ?? new AccessScope(policy, [principalBase]);   // a nested stylesheet (fn:transform): the roots of its caller
        var options = cc.Options;
        var compiler = new XsdSchemaCompiler
        {
            // The SecurityPolicyBuilder of the stylesheet, copied: DOCTYPE handling and the entity limit apply to the schema documents. File and network
            // reads go through the resolver below (which enforces the whole policy, including ReadRules), so the loader's own checks are not the gate:
            // a read that the resolver declined (a missing file) must not turn into a bogus XSEC0001 there.
            Security = new SchemaSecurityOptions
            {
                Dtd = policy.Dtd,
                MaxCharactersFromEntities = policy.Limits.MaxEntityCharacters ?? 0,
                FileAccess = FileAccessMode.Unrestricted,
                AllowNetwork = false,   // RS-01: the resolver is the only reader; a null from it is "not found", never a retry over an unguarded network path
                RedactPaths = policy.Redaction.RedactPaths,
                RegexMatchTimeout = policy.Limits.RegexMatchTimeout,   // RT-09: pattern facets of the schema
            },
            Resolver = (location, ns) => Open(options, access, location, ns),
            Cancellation = options.CompileToken,   // RT-05: reading and compiling the schema documents poll the token of the compilation
        };
        compiler.UseFullChecking();
        bool any = false;
        try
        {
            foreach (var (el, inline) in items)
            {
                string? baseUri = el.Attribute(XsltNs.XmlBase)?.Value;
                string? ns = el.Attribute("namespace")?.Value.Trim();
                if (inline != null) { compiler.Add(inline, baseUri); any = true; continue; }
                Uri? uri;
                string? location = el.Attribute("schema-location")?.Value.Trim();
                if (location != null)
                {
                    string? absolute = baseUri != null ? BaseUris.TryResolve(baseUri, location) : BaseUris.IsAbsolute(location) ? location : null;
                    if (absolute == null || !Uri.TryCreate(absolute, UriKind.Absolute, out uri)) continue;   // a hint that cannot be resolved locates nothing
                }
                else uri = new Uri("urn:x-schema:" + (ns ?? ""));
                using var stream = Open(options, access, uri, ns);
                if (stream == null)
                {
                    // the XML namespace has no schema document of its own to find: its attribute declarations are built in (the 3.0 test suite imports it for xml:lang, xml:id)
                    if (location == null && ns == XmlNamespaceUri) { compiler.Add(XDocument.Parse(XmlNamespaceSchema).Root!, null); any = true; }
                    continue;   // otherwise: no schema document found, not an error by itself
                }
                var buffer = new MemoryStream();
                if (options.CompileToken.CanBeCanceled) global::Xslt.XPath.Security.LimitChecks.CopyToPolling(stream, buffer, options.CompileToken);
                else stream.CopyTo(buffer);
                if (TargetNamespaceOf(buffer.ToArray(), options.CompileToken) is { } declared && declared != (ns ?? ""))   // an absent namespace attribute is the synthesized xs:import without namespace: a no-namespace schema
                    throw new XsltStaticException("XTSE0220", $"The schema document '{uri}' has the target namespace '{declared}', not '{ns ?? ""}' as xsl:import-schema says");
                buffer.Position = 0;
                compiler.Load(buffer, uri);
                any = true;
            }
            if (!any) return null;
            var compiled = compiler.Compile();
            if (compiled.Errors.FirstOrDefault() is { } error)
            {
                if (error.Code == "XSEC0001") throw new XsltStaticException("XSEC0001", $"Access denied: {error.Message}");
                throw new XsltStaticException("XTSE0220", $"The imported schema is not valid: {error.Code}: {error.Message}");
            }
            return compiled.Schemas;
        }
        catch (AccessDeniedException e)
        {
            throw new XsltStaticException("XSEC0001", $"Access denied: {e.Message}");
        }
    }

    /// <summary>The <c>targetNamespace</c> of the root element of a schema document ("" when absent); null when the document cannot be read (the loader reports that).</summary>
    private static string? TargetNamespaceOf(byte[] bytes, CancellationToken token)
    {
        try
        {
            using var reader = global::Xslt.XPath.Security.PollingXmlReader.Wrap(System.Xml.XmlReader.Create(new MemoryStream(bytes), new System.Xml.XmlReaderSettings { DtdProcessing = System.Xml.DtdProcessing.Ignore, XmlResolver = null }), token);   // RT-05 review: the scan for the root element polls too
            if (!reader.ReadToFollowing("schema", "http://www.w3.org/2001/XMLSchema")) return null;
            return reader.GetAttribute("targetNamespace") ?? "";
        }
        catch (System.Xml.XmlException) { return null; }
    }

    /// <summary>The host resolver first (trusted), then the security policy; the pseudo location of a namespace-only import has no content of its own.</summary>
    private static Stream? Open(XsltCompilerOptions options, AccessScope access, Uri location, string? ns)
    {
        if (options.SchemaResolver?.Invoke(location, ns) is { } hosted) return hosted;
        if (location.Scheme == "urn") return null;
        return access.Open(location);
    }
}
