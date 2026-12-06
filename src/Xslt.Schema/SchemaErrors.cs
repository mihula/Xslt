using Xslt.Schema;

namespace Xslt;

/// <summary>Code space of a <see cref="SchemaErrorInfo"/>.</summary>
public enum SchemaErrorFamily
{
    /// <summary>Instance validity rule of XSD Part 1 or 2 (<c>cvc-*</c>); string ids, no W3C code space exists.</summary>
    InstanceValidity,
    /// <summary>Schema construction rule (<c>src-*</c>, <c>cos-*</c>, <c>e-props-correct</c>, <c>a-props-correct</c>).</summary>
    SchemaConstruction,
    /// <summary>XSLT static or dynamic error that depends on schema awareness (XTSE15xx/16xx, XTTE15xx, ...).</summary>
    Xslt,
    /// <summary>XPath or F&amp;O error whose decision now involves the schema (XPST0008, XPST0051, XPTY0004, FORG0001, FOTY0012, ...).</summary>
    XPath,
    /// <summary>Security: a denied schema load (XSEC0001).</summary>
    Security,
}

/// <summary>One catalogue entry. <see cref="Spec"/> names the specification and topic of the code.</summary>
/// <param name="Code">The error code, for example <c>XSEC0001</c>.</param>
/// <param name="Family">The family the code belongs to.</param>
/// <param name="Spec">The specification and topic the code stems from.</param>
/// <param name="Message">The standard message text of the code.</param>
public sealed record SchemaErrorInfo(string Code, SchemaErrorFamily Family, string Spec, string Message);

/// <summary>
/// The error code catalogue of the schema package, as <c>XQueryErrors</c> is planned for XQuery: one static table, codes asserted by tests (never messages).
/// XSD ids are asserted only in the unit tests of this package; the conformance suites assert the XSLT and XPath codes. The table is seeded with the codes the
/// existing engine already raises for schema constructs and the XSD ids the design names; the implementing tasks add the rest from the specifications.
/// </summary>
public static partial class SchemaErrors
{
    private static readonly SchemaErrorInfo[] Table =
    [
        // Instance validity (XSD Part 1 chapter 3, Part 2 chapter 4)
        new("cvc-complex-type.2.4.a", SchemaErrorFamily.InstanceValidity, "XSD 1 3.4.4", "Invalid content starting with element '{0}'"),
        new("cvc-complex-type.2.4.b", SchemaErrorFamily.InstanceValidity, "XSD 1 3.4.4", "The content of element '{0}' is not complete"),
        new("cvc-complex-type.3.2.2", SchemaErrorFamily.InstanceValidity, "XSD 1 3.4.4", "Attribute '{0}' is not allowed on element '{1}'"),
        new("cvc-complex-type.4", SchemaErrorFamily.InstanceValidity, "XSD 1 3.4.4", "Attribute '{0}' must appear on element '{1}'"),
        new("cvc-datatype-valid.1.2.1", SchemaErrorFamily.InstanceValidity, "XSD 2 4.1.4", "'{0}' is not a valid value of type '{1}'"),
        new("cvc-elt.1", SchemaErrorFamily.InstanceValidity, "XSD 1 3.3.4", "Cannot find the declaration of element '{0}'"),
        new("cvc-elt.4.3", SchemaErrorFamily.InstanceValidity, "XSD 1 3.3.4", "The xsi:type '{0}' is not derived from the declared type"),
        new("cvc-id.2", SchemaErrorFamily.InstanceValidity, "XSD 1 3.3.4", "Duplicate ID value '{0}'"),
        new("cvc-id.1", SchemaErrorFamily.InstanceValidity, "XSD 1 3.3.4", "IDREF '{0}' has no matching ID"),
        new("cvc-identity-constraint.4.1", SchemaErrorFamily.InstanceValidity, "XSD 1 3.11.4", "Duplicate unique value in constraint '{0}'"),
        new("cvc-identity-constraint.4.3", SchemaErrorFamily.InstanceValidity, "XSD 1 3.11.4", "Key reference '{0}' has no matching key"),

        // Schema construction (XSD Part 1, schema component constraints)
        new("src-resolve", SchemaErrorFamily.SchemaConstruction, "XSD 1 3.15.3", "Cannot resolve the reference '{0}'"),
        new("cos-nonambig", SchemaErrorFamily.SchemaConstruction, "XSD 1 3.8.6", "The content model of '{0}' violates the Unique Particle Attribution rule"),
        new("e-props-correct", SchemaErrorFamily.SchemaConstruction, "XSD 1 3.3.6", "Element declaration '{0}' is not correct"),
        new("a-props-correct", SchemaErrorFamily.SchemaConstruction, "XSD 1 3.2.6", "Attribute declaration '{0}' is not correct"),

        // XSLT (the meaning of each code is to be taken from the specification by the implementing task)
        new("XTSE1650", SchemaErrorFamily.Xslt, "XSLT 3.0 import-schema", "xsl:import-schema is not supported without schema awareness"),
        new("XTSE1660", SchemaErrorFamily.Xslt, "XSLT 3.0 validation", "A validation or type attribute needs a schema-aware processor"),
        new("XTTE1510", SchemaErrorFamily.Xslt, "XSLT 3.0 validation", "Validation failed"),
        new("XTTE1512", SchemaErrorFamily.Xslt, "XSLT 3.0 validation", "Validation failed"),
        new("XTTE1540", SchemaErrorFamily.Xslt, "XSLT 3.0 validation", "Validation failed"),
        new("XTTE1550", SchemaErrorFamily.Xslt, "XSLT 3.0 validation", "Validation of the result tree failed"),

        // XPath / F&O decided by the schema
        new("XPST0008", SchemaErrorFamily.XPath, "XPath 3.1 2.5.5", "Undeclared schema element or attribute '{0}'"),
        new("XPST0051", SchemaErrorFamily.XPath, "XPath 3.1 3.5", "Unknown atomic type '{0}'"),
        new("XPTY0004", SchemaErrorFamily.XPath, "XPath 3.1 2.5.4", "Type error: '{0}'"),
        new("FORG0001", SchemaErrorFamily.XPath, "F&O 3.1 constructors", "'{0}' is not a valid lexical form of '{1}'"),
        new("FOTY0012", SchemaErrorFamily.XPath, "F&O 3.1 fn:data", "The item has no typed value"),
        new("FODC0002", SchemaErrorFamily.XPath, "F&O 3.1 fn:doc", "Error retrieving resource"),

        // Security
        new("XSEC0001", SchemaErrorFamily.Security, "Xslt.Transform security options", "Loading the schema document '{0}' is denied by the security options"),
    ];

    // Tables of the implementing packages are appended here (simple types; loader, in Loading/LoadingErrors.cs). The first definition of a code wins.
    private static readonly SchemaErrorInfo[] AllEntries = IndexAll();

    private static readonly Dictionary<string, SchemaErrorInfo> ByCode = AllEntries.ToDictionary(e => e.Code, StringComparer.Ordinal);

    private static SchemaErrorInfo[] IndexAll()
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        return [.. Table.Concat(Schema.SimpleTypes.SimpleTypeErrors.Entries).Concat(LoadingEntries()).Concat(ValidationEntries()).Concat(Schema.Validation.IdentityErrors.Entries).Where(e => seen.Add(e.Code))];
    }

    /// <summary>Every error code the schema package can raise, with family, specification reference and message template.</summary>
    public static IReadOnlyList<SchemaErrorInfo> All => AllEntries;

    /// <summary>Looks up an error code; returns false when the code is unknown.</summary>
    public static bool TryGet(string code, out SchemaErrorInfo info) => ByCode.TryGetValue(code, out info!);

    /// <summary>Looks up an error code; throws <see cref="KeyNotFoundException"/> when the code is unknown.</summary>
    public static SchemaErrorInfo Get(string code) => ByCode.TryGetValue(code, out var i) ? i : throw new KeyNotFoundException("Unknown schema error code " + code);

    /// <summary>The message of <paramref name="code"/> with its placeholders filled.</summary>
    public static string Format(string code, params object?[] args) => string.Format(System.Globalization.CultureInfo.InvariantCulture, Get(code).Message, args);
}
