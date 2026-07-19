namespace Xslt.Schema.SimpleTypes;

/// <summary>The catalogue entries of the simple type package; <see cref="SchemaErrors"/> appends them to its table (XSD Part 2, chapter 4 and the datatype schema component constraints).</summary>
internal static class SimpleTypeErrors
{
    private const string Instance = "XSD 2 4.3";

    internal static readonly SchemaErrorInfo[] Entries =
    [
        // Instance validity (datatype valid and facet valid)
        new("cvc-datatype-valid.1.2.2", SchemaErrorFamily.InstanceValidity, "XSD 2 4.1.4", "List item '{0}' is not valid for the list type '{1}': {2}"),
        new("cvc-datatype-valid.1.2.3", SchemaErrorFamily.InstanceValidity, "XSD 2 4.1.4", "'{0}' is not valid for any member of the union type '{1}'"),
        new("cvc-length-valid", SchemaErrorFamily.InstanceValidity, Instance + ".1", "'{0}' has length {1} but the length facet requires {2}"),
        new("cvc-minLength-valid", SchemaErrorFamily.InstanceValidity, Instance + ".2", "'{0}' has length {1}, shorter than minLength {2}"),
        new("cvc-maxLength-valid", SchemaErrorFamily.InstanceValidity, Instance + ".3", "'{0}' has length {1}, longer than maxLength {2}"),
        new("cvc-pattern-valid", SchemaErrorFamily.InstanceValidity, Instance + ".4", "'{0}' does not match the pattern facet of '{1}'"),
        new("cvc-enumeration-valid", SchemaErrorFamily.InstanceValidity, Instance + ".5", "'{0}' is not one of the enumerated values"),
        new("cvc-maxInclusive-valid", SchemaErrorFamily.InstanceValidity, Instance + ".7", "'{0}' is greater than maxInclusive {1}"),
        new("cvc-maxExclusive-valid", SchemaErrorFamily.InstanceValidity, Instance + ".8", "'{0}' is not less than maxExclusive {1}"),
        new("cvc-minInclusive-valid", SchemaErrorFamily.InstanceValidity, Instance + ".9", "'{0}' is less than minInclusive {1}"),
        new("cvc-minExclusive-valid", SchemaErrorFamily.InstanceValidity, Instance + ".10", "'{0}' is not greater than minExclusive {1}"),
        new("cvc-totalDigits-valid", SchemaErrorFamily.InstanceValidity, Instance + ".11", "'{0}' has more than {1} digits"),
        new("cvc-fractionDigits-valid", SchemaErrorFamily.InstanceValidity, Instance + ".12", "'{0}' has more than {1} fraction digits"),
        new("st-props-correct", SchemaErrorFamily.SchemaConstruction, "XSD 2 4.1.5", "The simple type '{0}' is not valid: {1}"),

        // Schema construction: simple type definition and facet restriction rules
        new("cos-no-circular-definition", SchemaErrorFamily.SchemaConstruction, "XSD 2 4.1.6", "{0}"),
        new("cos-st-restricts.1.1", SchemaErrorFamily.SchemaConstruction, "XSD 2 4.1.6", "{0}"),
        new("cos-st-restricts", SchemaErrorFamily.SchemaConstruction, "XSD 2 4.1.6", "{0}"),
        new("cos-st-restricts.final", SchemaErrorFamily.SchemaConstruction, "XSD 2 4.1.6", "{0}"),
        new("cos-list-of-atomic", SchemaErrorFamily.SchemaConstruction, "XSD 2 4.1.6", "{0}"),
        new("cos-no-circular-unions", SchemaErrorFamily.SchemaConstruction, "XSD 2 4.1.6", "{0}"),
        new("src-union-memberTypes-or-simpleTypes", SchemaErrorFamily.SchemaConstruction, "XSD 2 4.1.6", "{0}"),
        new("cos-applicable-facets", SchemaErrorFamily.SchemaConstruction, "XSD 2 4.1.6", "{0}"),
        new("cos-notation-enumeration", SchemaErrorFamily.SchemaConstruction, "XSD 2 3.2.19", "{0}"),
        new("src-single-facet-value", SchemaErrorFamily.SchemaConstruction, "XSD 2 4.3", "{0}"),
        new("pattern-valid-syntax", SchemaErrorFamily.SchemaConstruction, "XSD 2 4.3.4", "{0}"),
        new("enumeration-valid-restriction", SchemaErrorFamily.SchemaConstruction, "XSD 2 4.3.5", "{0}"),
        new("length-valid-restriction", SchemaErrorFamily.SchemaConstruction, "XSD 2 4.3.1", "{0}"),
        new("minLength-valid-restriction", SchemaErrorFamily.SchemaConstruction, "XSD 2 4.3.2", "{0}"),
        new("maxLength-valid-restriction", SchemaErrorFamily.SchemaConstruction, "XSD 2 4.3.3", "{0}"),
        new("minLength-less-than-equal-to-maxLength", SchemaErrorFamily.SchemaConstruction, "XSD 2 4.3.2", "{0}"),
        new("length-minLength-maxLength", SchemaErrorFamily.SchemaConstruction, "XSD 2 4.3.1", "{0}"),
        new("whiteSpace-valid-restriction", SchemaErrorFamily.SchemaConstruction, "XSD 2 4.3.6", "{0}"),
        new("maxInclusive-valid-restriction", SchemaErrorFamily.SchemaConstruction, "XSD 2 4.3.7", "{0}"),
        new("maxExclusive-valid-restriction", SchemaErrorFamily.SchemaConstruction, "XSD 2 4.3.8", "{0}"),
        new("minInclusive-valid-restriction", SchemaErrorFamily.SchemaConstruction, "XSD 2 4.3.9", "{0}"),
        new("minExclusive-valid-restriction", SchemaErrorFamily.SchemaConstruction, "XSD 2 4.3.10", "{0}"),
        new("minInclusive-less-than-equal-to-maxInclusive", SchemaErrorFamily.SchemaConstruction, "XSD 2 4.3.9", "{0}"),
        new("minExclusive-less-than-equal-to-maxExclusive", SchemaErrorFamily.SchemaConstruction, "XSD 2 4.3.10", "{0}"),
        new("minExclusive-less-than-maxInclusive", SchemaErrorFamily.SchemaConstruction, "XSD 2 4.3.10", "{0}"),
        new("minInclusive-less-than-maxExclusive", SchemaErrorFamily.SchemaConstruction, "XSD 2 4.3.9", "{0}"),
        new("totalDigits-valid-restriction", SchemaErrorFamily.SchemaConstruction, "XSD 2 4.3.11", "{0}"),
        new("fractionDigits-valid-restriction", SchemaErrorFamily.SchemaConstruction, "XSD 2 4.3.12", "{0}"),
        new("fractionDigits-totalDigits", SchemaErrorFamily.SchemaConstruction, "XSD 2 4.3.12", "{0}"),
    ];
}
