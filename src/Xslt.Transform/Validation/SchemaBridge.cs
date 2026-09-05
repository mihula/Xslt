using System.Runtime.CompilerServices;
using Xslt.Schema;
using Xslt.Schema.Validation;
using Xslt.XPath.Schema;
using Xslt.XPath.Xdm;
using Xslt.XPath.Xdm.Nodes;

namespace Xslt.Transform.Validation;

/// <summary>
/// SC9: the only place of the XSLT engine that calls the schema validator (<c>Xslt.Schema</c>). Every method is <c>NoInlining</c> and takes only
/// XPath/XDM types, so a stylesheet that does not validate never loads the assembly. Maps the validator's <c>cvc-*</c> ids to XSLT type errors:
/// XTTE1510 (strict, invalid), XTTE1512 (strict, no matching top-level declaration), XTTE1515 (lax, invalid), XTTE1540 (<c>type</c>, invalid),
/// XTTE1545 (attribute type derived from xs:QName/xs:NOTATION), XTTE1555 (document-level ID/IDREF and identity constraints).
/// </summary>
internal static class SchemaBridge
{
    /// <summary>The host schema set of the options as the XPath interface (the conversion names an Xslt.Schema type, so it lives here and not in code that the default path runs).</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static ISchemaContext? HostSet(XsltCompilerOptions options) => options.SchemaSet;

    private static XsdSchemaSet? Set(ISchemaContext? schemas) => schemas as XsdSchemaSet;

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static XdmNode ValidateElement(ISchemaContext? schemas, XdmNode element, ValidationKind kind, ISchemaType? type)
    {
        var result = Run(schemas, element, kind, type);
        Check(result.Errors, kind, type, document: false, resultDocument: false);
        return result.Root ?? throw new XsltDynamicException("XTTE1510", "Validation produced no element");
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static XdmNode ValidateDocument(ISchemaContext? schemas, XdmNode document, ValidationKind kind, ISchemaType? type, bool resultDocument)
    {
        var result = Run(schemas, document, kind, type);
        Check(result.Errors, kind, type, document: true, resultDocument);
        return result.Document?.Root ?? throw new XsltDynamicException("XTTE1510", "Validation produced no document");
    }

    private static ValidationResult Run(ISchemaContext? schemas, XdmNode source, ValidationKind kind, ISchemaType? type)
    {
        var options = new SchemaValidatorOptions { Mode = Mode(kind), AllowSchemaLocationHints = false, InsertDefaults = true, StripElementOnlyWhitespace = true };
        return new XsdValidator(Set(schemas) ?? XsdSchemaSet.Empty, options).Validate(source, Mode(kind), type, buildTree: true);
    }

    private static ValidationMode Mode(ValidationKind kind) => kind == ValidationKind.Lax ? ValidationMode.Lax : ValidationMode.Strict;

    private static bool IsDocumentLevel(string code) => code.StartsWith("cvc-id.", StringComparison.Ordinal) || code.StartsWith("cvc-identity-constraint.", StringComparison.Ordinal);

    /// <remarks>
    /// ID/IDREF errors are document-level only (an element is not a validation root: XSLT 3.0 24.4.1.3). Identity constraints are checked at element level too
    /// (erratum E12: "should"; the W3C tests import-schema-120 expect the error) and are an ordinary XTTE1510/1515/1540 there. For a document node both are XTTE1555,
    /// except that identity constraints of an xsl:result-document are XTTE1510 in the W3C tests (import-schema-118, error-1555c: "correct expected error code"; ID/IDREF there stay XTTE1555, error-1555a/b).
    /// </remarks>
    private static void Check(IReadOnlyList<ValidationError> errors, ValidationKind kind, ISchemaType? type, bool document, bool resultDocument)
    {
        ValidationError? first = null, documentLevel = null;
        foreach (var e in errors)
        {
            if (e.Code.StartsWith("cvc-entity", StringComparison.Ordinal)) continue;   // constructed trees have no unparsed entities (XSLT 3.0 24.4.1.3)
            if (e.Code.StartsWith("cvc-id.", StringComparison.Ordinal) && !document) continue;
            if (document && IsDocumentLevel(e.Code) && !(resultDocument && e.Code.StartsWith("cvc-identity-constraint.", StringComparison.Ordinal))) { documentLevel ??= e; continue; }
            first ??= e;
        }
        if (first != null) throw Error(first, kind, type);
        if (document && documentLevel != null) throw new XsltDynamicException("XTTE1555", documentLevel.ToString());
    }

    private static XsltDynamicException Error(ValidationError e, ValidationKind kind, ISchemaType? type)
    {
        string code = type != null ? "XTTE1540"
            : kind == ValidationKind.Lax && !e.Code.StartsWith("cvc-elt.4.", StringComparison.Ordinal) ? "XTTE1515"   // an invalid xsi:type is a strict-level error even in lax mode (W3C validation-1702)
            : e.Code is "cvc-elt.1" or "cvc-assess-attr.1" ? "XTTE1512"
            : "XTTE1510";
        return new XsltDynamicException(code, e.ToString());
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static ISchemaType? ValidateAttribute(ISchemaContext? schemas, QName name, string value, ValidationKind kind, ISchemaType? type)
    {
        var options = new SchemaValidatorOptions { Mode = Mode(kind), AllowSchemaLocationHints = false };
        var validator = new SchemaValidator(Set(schemas) ?? XsdSchemaSet.Empty, options);
        var errors = new List<ValidationError>();
        // Prefixes of a QName value cannot be resolved for a parentless attribute: a dummy binding lets the value pass so that the type, not the lexical form, decides (XTTE1545).
        var a = validator.ValidateAttribute(name, value, Mode(kind), type, _ => "urn:x-xslt:parentless", errors);
        if (a.Type != null && ValidationRuntime.IsNamespaceSensitive(a.Type)) throw new XsltDynamicException("XTTE1545", $"The attribute '{name}' is validated against a type derived from xs:QName or xs:NOTATION");
        if (errors.Count > 0) throw Error(errors[0], kind, type);
        return a.Type;
    }
}
