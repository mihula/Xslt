namespace Xslt.Schema.Validation;

/// <summary>Catalogue entries of the identity-constraint and ID/IDREF/ENTITY checks (XSD Part 1, 3.11.4 and 3.3.4; Part 2, 3.3.11). <see cref="SchemaErrors"/> appends them; the first definition of a code wins.</summary>
internal static class IdentityErrors
{
    internal static readonly SchemaErrorInfo[] Entries =
    [
        new("cvc-identity-constraint.3", SchemaErrorFamily.InstanceValidity, "XSD 1 3.11.4", "Field of identity constraint '{0}' must select at most one node with a simple value: {1}"),
        new("cvc-identity-constraint.4.1", SchemaErrorFamily.InstanceValidity, "XSD 1 3.11.4", "Duplicate unique value in constraint '{0}'"),
        new("cvc-identity-constraint.4.2.1", SchemaErrorFamily.InstanceValidity, "XSD 1 3.11.4", "Key constraint '{0}': a selected element lacks a value for field {1}"),
        new("cvc-identity-constraint.4.2.2", SchemaErrorFamily.InstanceValidity, "XSD 1 3.11.4", "Duplicate key value in constraint '{0}'"),
        new("cvc-identity-constraint.4.3", SchemaErrorFamily.InstanceValidity, "XSD 1 3.11.4", "Key reference '{0}' has no matching key"),
        new("src-identity-constraint.xpath", SchemaErrorFamily.SchemaConstruction, "XSD 1 3.11.6", "Invalid XPath '{1}' in identity constraint '{0}': {2}"),
        new("cvc-id.1", SchemaErrorFamily.InstanceValidity, "XSD 1 3.3.4", "IDREF '{0}' has no matching ID"),
        new("cvc-id.2", SchemaErrorFamily.InstanceValidity, "XSD 1 3.3.4", "Duplicate ID value '{0}'"),
        new("cvc-entity.declared", SchemaErrorFamily.InstanceValidity, "XSD 2 3.3.11", "ENTITY value '{0}' is not declared as an unparsed entity"),
    ];
}
