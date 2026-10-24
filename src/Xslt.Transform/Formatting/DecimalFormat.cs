using System.Globalization;
using System.Text;
using System.Xml.Linq;
using Xslt.Transform.Compilation;
using Xslt.XPath.Xdm;
using Xslt.XPath;

namespace Xslt.Transform.Formatting;

/// <summary>The symbols of one decimal format (XSLT 2.0 section 16.4.1). Characters are Unicode code points.</summary>
internal sealed record DecimalFormat(
    int DecimalSeparator, int GroupingSeparator, string Infinity, int MinusSign, string NaN,
    int Percent, int PerMille, int ZeroDigit, int Digit, int PatternSeparator, int ExponentSeparator = 'e')   // ExponentSeparator: XSLT 3.0 only (S4a)
{
    public static readonly DecimalFormat Default = new('.', ',', "Infinity", '-', "NaN", '%', 0x2030, '0', '#', ';');

    public static string Str(int codePoint) => char.ConvertFromUtf32(codePoint);
}

/// <summary>
/// All <c>xsl:decimal-format</c> declarations of a stylesheet. Declarations are collected while the stylesheet is compiled;
/// <see cref="Resolve"/> (called once at the end of compilation) merges them per name by import precedence and raises the
/// static errors XTSE1290 and XTSE1300. The format-number function reads the resolved formats at run time.
/// </summary>
internal sealed class DecimalFormats
{
    private static readonly string[] CharAttributes =
        ["decimal-separator", "grouping-separator", "minus-sign", "percent", "per-mille", "zero-digit", "digit", "pattern-separator"];

    private sealed record Declared(QName Name, Dictionary<string, string> Values, int Precedence);

    /// <summary>The key of the unnamed decimal format.</summary>
    private static readonly QName UnnamedKey = new("urn:xslt-transform:internal", "unnamed-decimal-format");

    private readonly List<Declared> _declared = [];
    private bool _v30;   // XSLT 3.0 mode: exponent-separator exists and takes part in the distinctness check (S4a)
    private Dictionary<QName, DecimalFormat> _resolved = new() { [UnnamedKey] = DecimalFormat.Default };

    // ---------------------------------------------------------------- declaration

    public static void CompileDeclaration(CompileContext cc, Declaration d, Scope scope)
    {
        var el = d.Element;
        foreach (var attribute in el.Attributes())
        {
            if (attribute.IsNamespaceDeclaration || attribute.Name.Namespace != XNamespace.None) continue;
            string local = attribute.Name.LocalName;
            // The standard attributes of XSLT 2.0 section 3.5 are allowed on every XSLT element.
            if (local is not ("name" or "infinity" or "NaN" or "version" or "exclude-result-prefixes" or "extension-element-prefixes"
                    or "xpath-default-namespace" or "default-collation" or "use-when") && Array.IndexOf(CharAttributes, local) < 0
                && !(local == "exponent-separator" && cc.Options.ProcessorVersion == XsltProcessorVersion.Xslt30)
                && !scope.Forwards && !Static.XsltSchema.IsStandardAttribute30(local, cc.Options.ProcessorVersion))
                throw new XsltStaticException("XTSE0090", $"Unknown attribute '{local}' on xsl:decimal-format");
        }
        var name = el.Attribute("name") is { } n ? scope.ResolveQName(n.Value, false, el) : UnnamedKey;
        var values = new Dictionary<string, string>();
        foreach (string attr in CharAttributes)
        {
            if (el.Attribute(attr) is not { } a) continue;
            if (CountCodePoints(a.Value) != 1)
                throw new XsltStaticException("XTSE0020", $"The decimal-format attribute '{attr}' must be a single character, found '{a.Value}'");
            values[attr] = a.Value;
        }
        if (cc.Options.ProcessorVersion == XsltProcessorVersion.Xslt30)
        {
            cc.DecimalFormats._v30 = true;
            if (el.Attribute("exponent-separator") is { } ex)
            {
                if (CountCodePoints(ex.Value) != 1) throw new XsltStaticException("XTSE0020", $"The decimal-format attribute 'exponent-separator' must be a single character, found '{ex.Value}'");
                values["exponent-separator"] = ex.Value;
            }
        }
        foreach (string attr in new[] { "infinity", "NaN" })
            if (el.Attribute(attr) is { } a) values[attr] = a.Value;
        if (values.TryGetValue("zero-digit", out var zd))
        {
            int cp = char.ConvertToUtf32(zd, 0);
            if (CharUnicodeInfo.GetUnicodeCategory(cp) != UnicodeCategory.DecimalDigitNumber || CharUnicodeInfo.GetDecimalDigitValue(zd, 0) != 0)
                throw new XsltStaticException("XTSE1295", $"The zero-digit '{zd}' is not a digit with the value zero");
        }
        cc.DecimalFormats._declared.Add(new Declared(name, values, d.Precedence));
    }

    private static int CountCodePoints(string s)
    {
        int n = 0;
        for (int i = 0; i < s.Length; i += char.IsHighSurrogate(s[i]) && i + 1 < s.Length ? 2 : 1) n++;
        return n;
    }

    // ---------------------------------------------------------------- resolution

    /// <summary>Merges the declarations of each name (the attribute value of the highest import precedence wins) and checks them.</summary>
    public void Resolve()
    {
        var resolved = new Dictionary<QName, DecimalFormat> { [UnnamedKey] = DecimalFormat.Default };
        foreach (var group in _declared.GroupBy(x => x.Name))
        {
            var merged = new Dictionary<string, string>();
            foreach (string attr in CharAttributes.Concat(["infinity", "NaN", "exponent-separator"]))
            {
                var specs = group.Where(g => g.Values.ContainsKey(attr)).ToList();
                if (specs.Count == 0) continue;
                int best = specs.Max(g => g.Precedence);
                var values = specs.Where(g => g.Precedence == best).Select(g => g.Values[attr]).Distinct().ToList();
                if (values.Count > 1)
                    throw new XsltStaticException("XTSE1290", $"Conflicting values for '{attr}' in the decimal format '{group.Key.Local}'");
                merged[attr] = values[0];
            }
            var def = DecimalFormat.Default;
            int Cp(string attr, int dflt) => merged.TryGetValue(attr, out var v) ? char.ConvertToUtf32(v, 0) : dflt;
            var fmt = new DecimalFormat(
                Cp("decimal-separator", def.DecimalSeparator), Cp("grouping-separator", def.GroupingSeparator),
                merged.GetValueOrDefault("infinity", def.Infinity), Cp("minus-sign", def.MinusSign), merged.GetValueOrDefault("NaN", def.NaN),
                Cp("percent", def.Percent), Cp("per-mille", def.PerMille), Cp("zero-digit", def.ZeroDigit),
                Cp("digit", def.Digit), Cp("pattern-separator", def.PatternSeparator), Cp("exponent-separator", def.ExponentSeparator));
            var signs = new[] { fmt.DecimalSeparator, fmt.GroupingSeparator, fmt.Percent, fmt.PerMille, fmt.ZeroDigit, fmt.Digit, fmt.PatternSeparator };
            if (_v30) signs = [.. signs, fmt.ExponentSeparator];
            if (signs.Distinct().Count() != signs.Length)
                throw new XsltStaticException("XTSE1300", $"The characters of the decimal format '{(group.Key == UnnamedKey ? "(unnamed)" : group.Key.Local)}' are not distinct");
            resolved[group.Key] = fmt;
        }
        _resolved = resolved;
    }

    /// <summary>The decimal format named by the lexical QName (null: the unnamed one); XTDE1280 when it does not exist.</summary>
    public DecimalFormat Get(string? lexicalName, Xslt.XPath.Parsing.StaticNamespaces? namespaces, string errorCode = "XTDE1280")
    {
        if (lexicalName == null) return _resolved[UnnamedKey];
        string s = lexicalName.Trim();
        int colon = s.IndexOf(':');
        string prefix = colon < 0 ? "" : s[..colon];
        string local = colon < 0 ? s : s[(colon + 1)..];
        if (!XsltNs.IsNCName(local) || (colon >= 0 && !XsltNs.IsNCName(prefix)))
            throw new XPathDynamicException(errorCode, $"'{lexicalName}' is not a valid decimal-format name");
        string uri = "";
        if (colon >= 0)
        {
            if (prefix == "xml") uri = XsltNs.XmlUri;
            else if (namespaces == null || !namespaces.TryResolve(prefix, out uri!) || uri.Length == 0)
                throw new XPathDynamicException(errorCode, $"The prefix '{prefix}' of the decimal-format name '{lexicalName}' is not declared");
        }
        return _resolved.TryGetValue(new QName(uri, local), out var f)
            ? f
            : throw new XPathDynamicException(errorCode, $"The stylesheet declares no decimal-format named '{lexicalName}'");
    }
}
