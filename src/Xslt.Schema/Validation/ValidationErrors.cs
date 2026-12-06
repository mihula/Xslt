using Xslt.Schema;

namespace Xslt;

public static partial class SchemaErrors
{
    /// <summary>Instance validity ids raised by the validator. A method, not a field, for the same reason as <c>LoadingEntries</c>.</summary>
    private static SchemaErrorInfo[] ValidationEntries()
    {
        const SchemaErrorFamily F = SchemaErrorFamily.InstanceValidity;
        return
        [
            new("cvc-elt.2", F, "XSD 1 3.3.4", "The declaration of element '{0}' is abstract"),
            new("cvc-elt.3.1", F, "XSD 1 3.3.4", "Element '{0}' has xsi:nil but its declaration is not nillable"),
            new("cvc-elt.3.2.1", F, "XSD 1 3.3.4", "Element '{0}' is nilled and must have no character or element content"),
            new("cvc-elt.3.2.2", F, "XSD 1 3.3.4", "Element '{0}' is nilled but its declaration has a fixed value"),
            new("cvc-elt.4.1", F, "XSD 1 3.3.4", "The xsi:type value '{0}' is not a valid QName"),
            new("cvc-elt.4.2", F, "XSD 1 3.3.4", "The xsi:type '{0}' does not resolve to a type definition"),
            new("cvc-elt.5.2.2.1", F, "XSD 1 3.3.4", "Element '{0}' has a fixed value but has element children"),
            new("cvc-elt.5.2.2.2.2", F, "XSD 1 3.3.4", "The value '{0}' of element '{1}' does not match its fixed value '{2}'"),
            new("cvc-type.2", F, "XSD 1 3.3.4", "The type definition '{0}' of element '{1}' is abstract"),
            new("cvc-type.3.1.1", F, "XSD 1 3.3.4", "Element '{0}' has a simple type and must not have attributes other than xsi:*, found '{1}'"),
            new("cvc-type.3.1.2", F, "XSD 1 3.3.4", "Element '{0}' has a simple type and must not have element children, found '{1}'"),
            new("cvc-type.3.1.3", F, "XSD 1 3.3.4", "The value '{0}' of element '{1}' is not valid: {2}"),
            new("cvc-complex-type.2.1", F, "XSD 1 3.4.4", "Element '{0}' has empty content but has {1}"),
            new("cvc-complex-type.2.2", F, "XSD 1 3.4.4", "Element '{0}' has simple content and must not have element children, found '{1}'"),
            new("cvc-complex-type.2.3", F, "XSD 1 3.4.4", "Element '{0}' has element-only content but has character data"),
            new("cvc-complex-type.2.4.c", F, "XSD 1 3.4.4", "The matching wildcard is strict, but no declaration can be found for element '{0}'"),
            new("cvc-complex-type.2.4.d", F, "XSD 1 3.4.4", "Invalid content: element '{0}' is not expected here"),
            new("cvc-attribute.3", F, "XSD 1 3.2.4", "The value '{0}' of attribute '{1}' of element '{2}' is not valid: {3}"),
            new("cvc-attribute.4", F, "XSD 1 3.2.4", "The value '{0}' of attribute '{1}' of element '{2}' does not match its fixed value '{3}'"),
            new("cvc-assess-attr.1", F, "XSD 1 3.10.4", "The attribute '{0}' matches a strict wildcard but has no declaration"),
        ];
    }
}
