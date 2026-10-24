using System.Text;
using System.Xml;
using Xslt.XPath.Ast;
using Xslt.XPath.Evaluation;
using Xslt.XPath.Parsing;
using Xslt.XPath.Security;
using Xslt.XPath.Serialization31;
using Xslt.XPath.Xdm;
using Xslt.XPath.Xdm.Nodes;
using Xslt.XPath;

namespace Xslt.XQuery;

/// <summary>
/// Query-output serialization (package XQ7): turns the <c>declare option output:*</c> declarations of a main module, the optional
/// <c>output:parameter-document</c> and the parameters a host supplies into <see cref="SerializationParameters"/>, and serializes a result sequence with the
/// shared <see cref="Serializer31"/> (the serializer of <c>fn:serialize</c>). Nothing here runs unless the host serializes: <see cref="XQueryExecutable.Evaluate(DynamicContext)"/> is unchanged.
/// </summary>
internal static class XQueryOutput
{
    /// <summary>The serialization namespace (conventionally the prefix <c>output</c>).</summary>
    public const string Namespace = SerializationParameters.OutputNamespace;

    private const string ParameterDocument = "parameter-document";

    // use-character-maps is deliberately absent: XQuery 3.1 section 2.2.4 does not allow it in an option declaration (XQST0109).
    private static readonly HashSet<string> OptionNames = new(StringComparer.Ordinal)
    {
        ParameterDocument, "method", "allow-duplicate-names", "byte-order-mark", "cdata-section-elements", "doctype-public", "doctype-system", "encoding",
        "escape-uri-attributes", "html-version", "include-content-type", "indent", "item-separator", "json-node-output-method", "media-type",
        "normalization-form", "omit-xml-declaration", "standalone", "suppress-indentation", "undeclare-prefixes", "version",
    };

    private static readonly HashSet<string> NameListParameters = new(StringComparer.Ordinal) { "cdata-section-elements", "suppress-indentation" };

    /// <summary>
    /// The static checks of the output declarations of a module: XQST0108 (a library module has one), XQST0109 (an unknown local name in the serialization namespace),
    /// XQST0110 (a parameter declared twice, <c>output:parameter-document</c> included). Option values are checked when the result is serialized (SEPM0016).
    /// </summary>
    public static void ValidateDeclarations(IReadOnlyList<OptionDeclaration> options, bool isLibrary)
    {
        HashSet<string>? seen = null;
        foreach (var o in options)
        {
            if (o.Name.Namespace != Namespace) continue;
            if (isLibrary) throw new XPathStaticException("XQST0108", "An output declaration is not allowed in a library module");
            if (!OptionNames.Contains(o.Name.Local))
                throw new XPathStaticException("XQST0109", $"'{o.Name.Local}' is not a serialization parameter that an output declaration may specify");
            if (!(seen ??= new HashSet<string>(StringComparer.Ordinal)).Add(o.Name.Local))
                throw new XPathStaticException("XQST0110", $"The serialization parameter '{o.Name.Local}' is declared more than once");
        }
    }

    /// <summary>
    /// The parameters of a run: Serialization 3.1 defaults except that the XML declaration is written (<c>omit-xml-declaration</c> is "no"; <c>fn:serialize</c> omits it),
    /// then the <c>output:parameter-document</c>, then the output declarations, then <paramref name="overrides"/>.
    /// Errors: SEPM0016 (an invalid value of a declared option), XQST0119 (the parameter document cannot be read), SESU/SEPM codes of the serializer for the rest.
    /// </summary>
    public static SerializationParameters Resolve(StaticContext sc, IReadOnlyList<OptionDeclaration> options, DynamicContext context, XdmMap? overrides)
    {
        var p = new SerializationParameters { OmitXmlDeclaration = false };
        List<OptionDeclaration>? declared = null;
        string? parameterDocument = null;
        foreach (var o in options)
        {
            if (o.Name.Namespace != Namespace) continue;
            if (o.Name.Local == ParameterDocument) parameterDocument = o.Value;
            else (declared ??= []).Add(o);
        }
        if (parameterDocument != null) p.Overlay(LoadParameterDocument(sc, parameterDocument.Trim(), context));
        if (declared != null)
        {
            try { p.Overlay(DeclarationElement(sc, declared)); }
            catch (XPathDynamicException ex) when (ex.ErrorCode == "SEPM0017") { throw new XPathDynamicException("SEPM0016", ex.Message); }
        }
        if (overrides != null) p.Overlay(overrides);
        // SEPM0009: standalone (or a version other than 1.0) cannot be combined with omitting the XML declaration.
        if (p.Method is "xml" or "xhtml" && p.OmitXmlDeclaration && (p.Standalone != null || p.Version != "1.0"))
            throw new XPathDynamicException("SEPM0009", "The XML declaration is omitted, but the standalone or version parameter requires it");
        return p;
    }

    /// <summary>The declared options as an <c>output:serialization-parameters</c> element, so that the one validation of <see cref="SerializationParameters"/> applies.</summary>
    private static XdmNode DeclarationElement(StaticContext sc, List<OptionDeclaration> declared)
    {
        var b = new XdmTreeBuilder();
        b.StartElement(new QName(Namespace, "serialization-parameters", "output"));
        foreach (var o in declared)
        {
            b.StartElement(new QName(Namespace, o.Name.Local, "output"));
            b.Attribute(new QName("", "value"), NameListParameters.Contains(o.Name.Local) ? ExpandNames(sc, o.Name.Local, o.Value) : o.Value);
            b.EndElement();
        }
        b.EndElement();
        var doc = b.Complete();
        foreach (var child in doc.Root.Children)
            if (child is XdmNode { Kind: NodeKind.Element } e) return e;
        throw new InvalidOperationException("no element built");
    }

    /// <summary>Resolves the lexical QNames of a name-list option against the static context (an unprefixed name takes the default element namespace) into EQNames.</summary>
    private static string ExpandNames(StaticContext sc, string parameter, string value)
    {
        var sb = new StringBuilder();
        foreach (var token in value.Split([' ', '\t', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
        {
            if (sb.Length > 0) sb.Append(' ');
            if (token.StartsWith("Q{", StringComparison.Ordinal))
            {
                int close = token.IndexOf('}');
                if (close < 0 || !IsNCName(token[(close + 1)..])) throw Invalid(parameter, token);
                sb.Append(token);
                continue;
            }
            int colon = token.IndexOf(':');
            string prefix = colon < 0 ? "" : token[..colon], local = colon < 0 ? token : token[(colon + 1)..];
            if (!IsNCName(local) || (colon >= 0 && !IsNCName(prefix))) throw Invalid(parameter, token);
            string uri;
            if (colon < 0) uri = sc.DefaultElementNamespace;
            else if (!sc.Namespaces.TryResolve(prefix, out uri!)) throw Invalid(parameter, token);
            sb.Append("Q{").Append(uri).Append('}').Append(local);
        }
        return sb.ToString();

        static XPathDynamicException Invalid(string parameter, string token) => new("SEPM0016", $"'{token}' is not a valid name in the value of output:{parameter}");
    }

    private static bool IsNCName(string s)
    {
        if (s.Length == 0 || s.IndexOf(':') >= 0) return false;
        try { XmlConvert.VerifyNCName(s); return true; } catch (XmlException) { return false; }
    }

    private static XdmNode LoadParameterDocument(StaticContext sc, string uri, DynamicContext context)
    {
        try
        {
            var u = new QName("", "uri");
            var names = new HashSet<QName>(sc.VariableNames ?? new HashSet<QName>()) { u };
            var expr = XPathExpression.Compile("fn:doc($uri)", sc.WithVariables(names));
            var cloned = context.CloneWithStatic(sc);
            cloned.ShareSecurityOf(context);   // a clone may come without the security state of the run: the same policy, roots and document cache
            var dyn = cloned.WithVariable(u, XsString.Of(uri));
            var result = expr.Evaluate(dyn);
            if (result.Count == 1 && result[0] is XdmNode doc)
                foreach (var child in doc.Children)
                    if (child is XdmNode { Kind: NodeKind.Element } e)
                    {
                        if (e.Name.Namespace == Namespace && e.Name.Local == "serialization-parameters") return e;
                        break;
                    }
            throw new XPathDynamicException("XQST0119", $"The parameter document '{uri}' does not contain an output:serialization-parameters element");
        }
        catch (XPathDynamicException ex) when (ex is SecurityPolicyException || ex.ErrorCode.StartsWith("XSEC", StringComparison.Ordinal)) { throw; }   // a policy denial stays visible
        catch (XPathDynamicException ex) when (ex.ErrorCode != "XQST0119")
        {
            throw new XPathDynamicException("XQST0119", $"The parameter document '{uri}' cannot be read: {ex.ErrorCode}: {ex.Message}");
        }
        catch (XPathStaticException ex)
        {
            throw new XPathDynamicException("XQST0119", $"The parameter document '{uri}' cannot be read: {ex.ErrorCode}: {ex.Message}");
        }
    }

    /// <summary>Serializes <paramref name="result"/>; enforces <c>MaxOutputCharacters</c> of the policy of the run (XSEC0002).</summary>
    public static string Serialize(XdmSequence result, SerializationParameters p, SecurityPolicy? policy)
    {
        var text = Serializer31.Serialize(result, p);
        if (policy?.Limits.MaxOutputCharacters is { } max && text.Length > max)
            throw SecurityPolicyException.LimitExceeded($"The output exceeds the limit of {max} characters (MaxOutputCharacters)");
        return text;
    }

    /// <summary>The encoding named by the parameters (the serializer has already rejected unknown names with SESU0007).</summary>
    public static Encoding GetEncoding(SerializationParameters p)
    {
        try { Encoding.RegisterProvider(CodePagesEncodingProvider.Instance); } catch (Exception) { /* optional */ }
        string name = p.Encoding.Trim();
        return name.ToLowerInvariant() switch
        {
            "utf-8" or "utf8" => new UTF8Encoding(p.ByteOrderMark),
            "utf-16" => new UnicodeEncoding(bigEndian: true, byteOrderMark: p.ByteOrderMark),
            "utf-16le" => new UnicodeEncoding(false, p.ByteOrderMark),
            "utf-16be" => new UnicodeEncoding(true, p.ByteOrderMark),
            _ => Encoding.GetEncoding(name, EncoderFallback.ReplacementFallback, DecoderFallback.ReplacementFallback),
        };
    }
}
