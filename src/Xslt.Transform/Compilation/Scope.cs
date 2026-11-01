using System.Xml;
using Xslt.Transform.Functions.Defined;
using System.Xml.Linq;
using Xslt.XPath.Evaluation;
using Xslt.XPath.Xdm;

namespace Xslt.Transform.Compilation;

internal static class XsltNs
{
    public const string Uri = "http://www.w3.org/1999/XSL/Transform";
    public static readonly XNamespace Xsl = Uri;
    public static readonly XName XmlBase = XNamespace.Xml + "base";
    public static readonly XName XmlSpace = XNamespace.Xml + "space";
    public static readonly XName XmlId = XNamespace.Xml + "id";
    public const string XmlUri = "http://www.w3.org/XML/1998/namespace";

    /// <summary>True if <paramref name="s"/> is a valid NCName (an XML name without a colon).</summary>
    public static bool IsNCName(string s)
    {
        if (s.Length == 0) return false;
        try { XmlConvert.VerifyNCName(s); return true; }
        catch (XmlException) { return false; }
    }
}

/// <summary>Namespace-related static information that changes only on some elements: shared between scopes that differ only in variables.</summary>
internal sealed class NsInfo
{
    /// <summary>In-scope namespace bindings by prefix ("" is the default namespace).</summary>
    public Dictionary<string, string> Namespaces { get; init; } = [];
    public string XPathDefaultNamespace { get; init; } = "";
    /// <summary>Namespace URIs that literal result elements must not copy (exclude-result-prefixes); the XSLT namespace is always excluded.</summary>
    public HashSet<string> ExcludedUris { get; init; } = [XsltNs.Uri];
    public string BaseUri { get; init; } = "";
    /// <summary>Namespace URIs declared as extension namespaces (extension-element-prefixes) in scope.</summary>
    public HashSet<string> ExtensionUris { get; init; } = [];
    /// <summary>Backwards-compatible behavior (XSLT 2.0 section 3.8): the effective version is below 2.0.</summary>
    public bool Backwards { get; init; }
    /// <summary>Forwards-compatible behavior (XSLT 2.0 section 3.9): the effective version is above 2.0. Independent of <see cref="Backwards"/>.</summary>
    public bool Forwards { get; init; }
    /// <summary>The effective <c>[xsl:]version</c> in scope (0 when none was seen yet).</summary>
    public decimal Version { get; init; }
    /// <summary>The in-scope default-collation attribute value (a list of URIs); empty when none (WP-B3: selects the collation-aware function library).</summary>
    public string DefaultCollation { get; init; } = "";
    /// <summary>XSLT 3.0: the in-scope <c>[xsl:]expand-text</c> value; text nodes are text value templates when true.</summary>
    public bool ExpandText { get; init; }
    /// <summary>S6: the function library of the expressions in scope when it is not the one of the compilation (an overriding function sees <c>xsl:original()</c>); null otherwise.</summary>
    public Xslt.XPath.Functions.FunctionLibrary? Functions { get; init; }
}

internal sealed record VarChain(QName Name, VarChain? Next);

/// <summary>The local variables of a <see cref="VarChain"/> on top of a shared base set, without copying either (O(1) to build; a lookup walks the chain, which is short in real stylesheets and finds the nearest variable first).</summary>
internal sealed class LocalNameSet(VarChain locals, IReadOnlySet<QName> baseSet) : IReadOnlySet<QName>
{
    private HashSet<QName>? _all;
    private HashSet<QName> All
    {
        get
        {
            if (_all != null) return _all;
            var s = new HashSet<QName>(baseSet);
            for (var v = locals; v != null; v = v.Next) s.Add(v.Name);
            return _all = s;
        }
    }

    public int Count => All.Count;
    public bool Contains(QName item)
    {
        for (var v = locals; v != null; v = v.Next) if (v.Name.Equals(item)) return true;
        return baseSet.Contains(item);
    }
    public System.Collections.Generic.IEnumerator<QName> GetEnumerator() => All.GetEnumerator();
    System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
    public bool IsProperSubsetOf(IEnumerable<QName> other) => All.IsProperSubsetOf(other);
    public bool IsProperSupersetOf(IEnumerable<QName> other) => All.IsProperSupersetOf(other);
    public bool IsSubsetOf(IEnumerable<QName> other) => All.IsSubsetOf(other);
    public bool IsSupersetOf(IEnumerable<QName> other) => All.IsSupersetOf(other);
    public bool Overlaps(IEnumerable<QName> other) => All.Overlaps(other);
    public bool SetEquals(IEnumerable<QName> other) => All.SetEquals(other);
}

/// <summary>
/// Compile-time scope of one stylesheet element: namespaces, xpath-default-namespace, excluded prefixes, base URI and the
/// local variables visible to following siblings. Immutable; <see cref="Enter"/> and <see cref="WithVariable"/> derive new scopes.
/// </summary>
internal sealed class Scope
{
    private readonly CompileContext _cc;
    private StaticContext? _static;

    public CompileContext Cc => _cc;
    public NsInfo Ns { get; }
    public VarChain? Vars { get; }

    public Scope(CompileContext cc, NsInfo ns, VarChain? vars) { _cc = cc; Ns = ns; Vars = vars; }

    public static Scope Initial(CompileContext cc) => new(cc, new NsInfo(), null);

    /// <summary>S6: the same scope with another function library for its expressions.</summary>
    public Scope WithFunctions(Xslt.XPath.Functions.FunctionLibrary functions) => new(_cc, new NsInfo
    {
        Namespaces = Ns.Namespaces, XPathDefaultNamespace = Ns.XPathDefaultNamespace, ExcludedUris = Ns.ExcludedUris, BaseUri = Ns.BaseUri,
        ExtensionUris = Ns.ExtensionUris, Backwards = Ns.Backwards, Forwards = Ns.Forwards, Version = Ns.Version, DefaultCollation = Ns.DefaultCollation,
        ExpandText = Ns.ExpandText, Functions = functions,
    }, Vars);

    public Scope WithVariable(QName name) => new(_cc, Ns, new VarChain(name, Vars));

    /// <summary>True when the effective version is below 2.0 (XPath 1.0 backwards-compatible behavior).</summary>
    public bool Backwards => Ns.Backwards;

    /// <summary>True when the effective version is above 2.0 (forwards-compatible behavior).</summary>
    public bool Forwards => Ns.Forwards;

    /// <summary>The attribute name of the standard attribute <paramref name="local"/> on <paramref name="el"/> (unprefixed on XSLT elements, in the XSLT namespace elsewhere).</summary>
    public static XName StdAttr(XElement el, string local) =>
        el.Name.Namespace == XsltNs.Xsl ? local : XsltNs.Xsl + local;

    /// <summary>The highest <c>version</c> a processor in the given mode processes without forwards-compatible behavior (2.0 or 3.0).</summary>
    public static decimal ForwardsThreshold(XsltProcessorVersion mode) => mode == XsltProcessorVersion.Xslt30 ? 3.0m : 2.0m;

    /// <summary>Parses the value of a <c>version</c> attribute (an xs:decimal) or raises XTSE0110.</summary>
    public static decimal ParseVersion(string value)
    {
        string v = value.Trim();
        if (v.Length == 0 || v.Any(c => !(char.IsAsciiDigit(c) || c is '.' or '+' or '-'))
            || !decimal.TryParse(v, System.Globalization.NumberStyles.AllowLeadingSign | System.Globalization.NumberStyles.AllowDecimalPoint,
                System.Globalization.CultureInfo.InvariantCulture, out var d))
            throw new XsltStaticException("XTSE0110", $"The value '{value}' of the version attribute is not a decimal number");
        return d;
    }

    /// <summary>Parses <c>expand-text</c>: yes, no, true, false, 1 or 0 (whitespace around the value is ignored); anything else is XTSE0020.</summary>
    public static bool ParseExpandText(string value) => value.Trim() switch
    {
        "yes" or "true" or "1" => true,
        "no" or "false" or "0" => false,
        _ => throw new XsltStaticException("XTSE0020", $"The value '{value}' of expand-text is not yes, no, true, false, 1 or 0"),
    };

    /// <summary>The scope inside <paramref name="el"/> (same instance when the element changes nothing).</summary>
    public Scope Enter(XElement el, bool outsideModule = false)
    {
        bool isXsl = el.Name.Namespace == XsltNs.Xsl;
        // xsl:output and xsl:result-document have their own version attribute (the serialization version): not the standard one.
        bool ownVersion = isXsl && el.Name.LocalName is "output" or "result-document";
        var verAttr = ownVersion || outsideModule ? null : el.Attribute(isXsl ? "version" : XsltNs.Xsl + "version");
        XName xpd = isXsl ? "xpath-default-namespace" : XsltNs.Xsl + "xpath-default-namespace";
        XName erp = isXsl ? "exclude-result-prefixes" : XsltNs.Xsl + "exclude-result-prefixes";
        bool hasNsDecl = false;
        foreach (var a in el.Attributes()) if (a.IsNamespaceDeclaration) { hasNsDecl = true; break; }
        // Standard attributes on an ancestor of an embedded stylesheet module have no effect (XSLT 2.0 section 3.7); its namespace declarations still count.
        var xpdAttr = outsideModule ? null : el.Attribute(xpd);
        // extension-element-prefixes excludes the namespaces from the result exactly like exclude-result-prefixes.
        var erpAttr = outsideModule ? null : el.Attribute(erp);
        var eepAttr = outsideModule ? null : el.Attribute(isXsl ? "extension-element-prefixes" : XsltNs.Xsl + "extension-element-prefixes");
        var baseAttr = el.Attribute(XsltNs.XmlBase);
        var dcAttr = outsideModule ? null : el.Attribute(isXsl ? "default-collation" : XsltNs.Xsl + "default-collation");
        var etAttr = outsideModule || _cc.Options.ProcessorVersion != XsltProcessorVersion.Xslt30 ? null : el.Attribute(isXsl ? "expand-text" : XsltNs.Xsl + "expand-text");
        if (!hasNsDecl && xpdAttr == null && erpAttr == null && eepAttr == null && baseAttr == null && dcAttr == null && verAttr == null && etAttr == null) return this;

        var ns = hasNsDecl ? new Dictionary<string, string>(Ns.Namespaces) : Ns.Namespaces;
        if (hasNsDecl)
        {
            foreach (var a in el.Attributes())
            {
                if (!a.IsNamespaceDeclaration) continue;
                string prefix = a.Name.Namespace == XNamespace.Xmlns ? a.Name.LocalName : "";
                ns[prefix] = a.Value;
            }
        }
        var excluded = Ns.ExcludedUris;
        var extension = Ns.ExtensionUris;
        foreach (var list in new[] { erpAttr, eepAttr })
        {
            if (list == null) continue;
            bool isExtension = list == eepAttr;
            if (ReferenceEquals(excluded, Ns.ExcludedUris)) excluded = new HashSet<string>(excluded);
            if (isExtension && ReferenceEquals(extension, Ns.ExtensionUris)) extension = new HashSet<string>(extension);
            foreach (var tok in list.Value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
            {
                if (tok == "#all" && !isExtension) foreach (var all in ns.Values) excluded.Add(all);
                else if (tok == "#default")
                {
                    if (!ns.TryGetValue("", out var d) || d.Length == 0)
                        throw new XsltStaticException(isExtension ? "XTSE1430" : "XTSE0809", $"#default is used in {list.Name.LocalName} but there is no default namespace");
                    excluded.Add(d);
                    if (isExtension) extension!.Add(d);
                }
                else if (tok != "#all" && ns.TryGetValue(tok, out var uri))
                {
                    excluded.Add(uri);
                    if (isExtension) extension!.Add(uri);
                }
                else throw new XsltStaticException(isExtension ? "XTSE1430" : "XTSE0808", $"{list.Name.LocalName} names the undeclared prefix '{tok}'");
            }
        }
        decimal version = Ns.Version;
        bool backwards = Ns.Backwards, forwards = Ns.Forwards;
        if (verAttr != null)
        {
            version = ParseVersion(verAttr.Value);
            backwards = version < 2.0m;
            forwards = version > ForwardsThreshold(_cc.Options.ProcessorVersion);
        }
        string baseUri = Ns.BaseUri;
        if (baseAttr != null)
        {
            string value = baseAttr.Value.Trim();
            baseUri = BaseUris.IsAbsolute(value) || baseUri.Length == 0 ? value : BaseUris.TryResolve(baseUri, value) ?? value;
        }
        return new Scope(_cc, new NsInfo
        {
            Namespaces = ns,
            XPathDefaultNamespace = xpdAttr?.Value.Trim() ?? Ns.XPathDefaultNamespace,
            ExcludedUris = excluded,
            ExtensionUris = extension,
            BaseUri = baseUri,
            Version = version,
            Backwards = backwards,
            Forwards = forwards,
            DefaultCollation = dcAttr?.Value.Trim() ?? Ns.DefaultCollation,
            ExpandText = etAttr == null ? Ns.ExpandText : ParseExpandText(etAttr.Value),
            Functions = Ns.Functions,
        }, Vars);
    }

    /// <summary>The XPath static context for expressions in this scope (built once per scope).</summary>
    public StaticContext Static => _static ??= BuildStatic();

    private StaticContext BuildStatic()
    {
        var b = StaticContext.CreateBuilder().Functions(Ns.Functions ?? _cc.Functions);
        b.BaseUri(Ns.BaseUri.Length > 0 ? Ns.BaseUri : null);
        if (Ns.DefaultCollation.Length > 0)
        {
            if (Collations.TryResolveList(Ns.DefaultCollation, Ns.BaseUri) == null)
                throw new XsltStaticException("XTSE0125", $"None of the collations in default-collation=\"{Ns.DefaultCollation}\" is supported");
            b.DefaultCollation(Ns.DefaultCollation);
        }
        // XSLT 2.0: the statically known namespaces are the in-scope namespaces of the element; 'fn' is not predeclared (XPST0081).
        b.WithoutPredeclaredPrefix("fn");
        foreach (var (prefix, uri) in Ns.Namespaces)
            if (prefix.Length > 0 || (uri.Length > 0 && _cc.Options.ProcessorVersion == XsltProcessorVersion.Xslt30)) b.AddNamespace(prefix, uri);   // S9b: the default xmlns is kept (key "") for the unprefixed names of element-available
        b.DefaultElementNamespace(Ns.XPathDefaultNamespace);
        b.XPath10Compatibility(Ns.Backwards);
        b.StrictQNameConstructor(_cc.Options.ProcessorVersion == XsltProcessorVersion.Xslt20);
        b.MaxExpressionDepth(_cc.MaxExpressionDepth);
        // XPath language level of every expression of the stylesheet follows the processor mode (docs/architecture.md, "Language versions and function modules").
        b.LanguageVersion(_cc.Options.ProcessorVersion == XsltProcessorVersion.Xslt20 ? XPathLanguageVersion.XPath20 : XPathLanguageVersion.XPath31);
        // Always declare at least the reserved variable so that undeclared $variables are static errors (XPST0008).
        // The reserved variables, the globals and the local variables as one persistent set: the locals are the linked VarChain, shared by all scopes that extend it.
        b.VariableNames(Vars == null ? _cc.StaticVariableBase() : new LocalNameSet(Vars, _cc.StaticVariableBase()));
        var built = b.Build();
        return _cc.SchemaSet is { } schema ? built.WithSchema(schema) : built;   // SC8: schema-aware stylesheets only
    }

    /// <summary>Resolves a lexical QName using the in-scope namespaces. Unprefixed names use the default namespace only when <paramref name="useDefaultNamespace"/> is true.</summary>
    public QName ResolveQName(string lexical, bool useDefaultNamespace, XElement el, string errorCode = "XTSE0020")
    {
        string s = lexical.Trim();
        // XSLT 3.0: an EQName Q{uri}local names a QName without a prefix (the empty URI is no namespace).
        if (_cc.Options.ProcessorVersion == XsltProcessorVersion.Xslt30 && s.StartsWith("Q{", StringComparison.Ordinal))
        {
            int close = s.IndexOf('}');
            if (close < 0 || !XsltNs.IsNCName(s[(close + 1)..]) || s.IndexOf('{', 2) >= 0)
                throw new XsltStaticException(errorCode, $"'{lexical}' is not a valid EQName");
            return new QName(s[2..close].Trim(), s[(close + 1)..]);
        }
        int colon = s.IndexOf(':');
        string prefix = colon < 0 ? "" : s[..colon];
        string local = colon < 0 ? s : s[(colon + 1)..];
        if (!XsltNs.IsNCName(local) || (colon >= 0 && !XsltNs.IsNCName(prefix)))
            throw new XsltStaticException(errorCode, $"'{lexical}' is not a valid QName");
        if (colon < 0)
        {
            string ns = useDefaultNamespace && Ns.Namespaces.TryGetValue("", out var d) ? d : "";
            return new QName(ns, local);
        }
        if (prefix == "xml") return new QName(XsltNs.XmlUri, local, prefix);
        if (!Ns.Namespaces.TryGetValue(prefix, out var uri) || uri.Length == 0)
            throw new XsltStaticException("XTSE0280", $"The prefix '{prefix}' in '{lexical}' is not declared");
        return new QName(uri, local, prefix);
    }
}
