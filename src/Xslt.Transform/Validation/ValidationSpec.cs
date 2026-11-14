using System.Xml.Linq;
using Xslt.Transform.Compilation;
using Xslt.Transform.Static;
using Xslt.XPath.Schema;

namespace Xslt.Transform.Validation;

/// <summary>The effective <c>validation</c> of an instruction (SC9).</summary>
internal enum ValidationKind { Strip, Preserve, Lax, Strict }

/// <summary>
/// SC9: what an instruction does with the type annotations of the nodes it constructs: the effective <c>[xsl:]validation</c> (the default comes from
/// <c>[xsl:]default-validation</c> of the innermost element that has one in the same module) or the <c>[xsl:]type</c> to validate against.
/// Parsed once at compile time and only for a schema-aware compilation; <c>Parse</c> returns null for strip, so an instruction without
/// validation is compiled exactly as before. This type refers to no <c>Xslt.Schema</c> type (the validator is reached through <see cref="SchemaBridge"/>).
/// </summary>
internal sealed class ValidationSpec(ValidationKind kind, ISchemaType? type)
{
    public ValidationKind Kind { get; } = kind;
    /// <summary>The <c>type</c> attribute: the node is validated against this simple or complex type.</summary>
    public ISchemaType? Type { get; } = type;
    /// <summary>strict, lax or a type: schema validity assessment takes place.</summary>
    public bool Validates => Type != null || Kind is ValidationKind.Strict or ValidationKind.Lax;
    public bool Preserves => Type == null && Kind == ValidationKind.Preserve;

    /// <param name="cc">The compile context (options and schema set).</param>
    /// <param name="el">The instruction element.</param>
    /// <param name="useDefault">false for xsl:source-document and xsl:stream, which validate only on an explicit request (default-validation has no effect on them).</param>
    public static ValidationSpec? Parse(CompileContext cc, XElement el, bool useDefault = true) =>
        cc.Options.EnableSchemaAwareness ? Parse(cc.SchemaSet, el, useDefault) : null;

    /// <summary>Parses at run time, for the instructions that keep no field for it (xsl:result-document): the same rules, the schema of the stylesheet model.</summary>
    public static ValidationSpec? ParseAtRun(Compilation.StylesheetModel model, XElement el) => Parse(model.SchemaSet, el, true);

    private static ValidationSpec? Parse(ISchemaContext? context, XElement el, bool useDefault)
    {
        bool xsl = el.Name.Namespace == XsltNs.Xsl;
        var typeAttr = el.Attribute(xsl ? "type" : XsltNs.Xsl + "type");
        if (typeAttr != null)
        {
            string text = typeAttr.Value.Trim();
            var name = SchemaImports.ResolveTypeName(el, text) ?? throw new XsltStaticException("XTSE1520", $"The type '{text}' is not a valid QName with a declared prefix");
            var schema = context ?? BuiltInSchemaContext.Instance;
            if (!schema.TryGetType(name, out var type)) throw new XsltStaticException("XTSE1520", $"The type '{text}' is not a type definition of the in-scope schema components");
            if (name.Namespace == BuiltInSchemaContext.XsNamespace && name.Local == "untyped") return null;   // type="xs:untyped" is strip: the element and its content stay untyped (W3C validation-0107)
            return new ValidationSpec(ValidationKind.Strict, type);
        }
        string? v = (el.Attribute(xsl ? "validation" : XsltNs.Xsl + "validation"))?.Value.Trim();
        if (v is null or "#default") return useDefault ? From(DefaultValidation(el)) : null;
        return From(KindOf(v));
    }

    private static ValidationSpec? From(ValidationKind kind) => kind == ValidationKind.Strip ? null : new ValidationSpec(kind, null);

    /// <summary><c>validation</c> value to kind; anything else is XTSE0020.</summary>
    public static ValidationKind KindOf(string value) => value switch
    {
        "strip" => ValidationKind.Strip,
        "preserve" => ValidationKind.Preserve,
        "lax" => ValidationKind.Lax,
        "strict" => ValidationKind.Strict,
        _ => throw new XsltStaticException("XTSE0020", $"The value '{value}' is not a valid validation value"),
    };

    /// <summary>The <c>[xsl:]default-validation</c> of the innermost element that has one; strip when none does. It does not cross a module boundary (the module root is the last ancestor).</summary>
    public static ValidationKind DefaultValidation(XElement el)
    {
        for (var e = el; e != null; e = e.Parent)
        {
            var a = e.Attribute(e.Name.Namespace == XsltNs.Xsl ? "default-validation" : XsltNs.Xsl + "default-validation");
            if (a != null)
            {
                var kind = KindOf(a.Value.Trim());
                if (kind is ValidationKind.Strict or ValidationKind.Lax) throw new XsltStaticException("XTSE0020", $"The value '{a.Value}' of default-validation is not allowed: only preserve and strip are");
                return kind;
            }
        }
        return ValidationKind.Strip;
    }
}
