namespace Xslt.Schema;

public static partial class SchemaErrors
{
    /// <summary>
    /// Codes raised by the schema loader (SC3). Kept in this file (a method, not a field: static initialisation order across partial files is
    /// undefined) so that the other schema tasks can add their own entries without touching the same lines. The <c>s4s-*</c> ids are the ones
    /// Xerces uses for violations of the schema for schemas (the XSD Recommendation defines no ids for them); the other ids are the constraint
    /// names of XSD 1.0 Part 1 and 2 (the second edition numbering as far as it could be checked).
    /// </summary>
    private static SchemaErrorInfo[] LoadingEntries()
    {
        const SchemaErrorFamily F = SchemaErrorFamily.SchemaConstruction;
        return
        [
            // schema document syntax (schema for schemas)
            new("src-parse", F, "XSD 1 4.2", "The schema document could not be read: {0}"),
            new("s4s-elt-must-match.1", F, "XSD 1 3.15", "The root element of a schema document must be xs:schema, found '{0}'"),
            new("s4s-elt-invalid-content.1", F, "XSD 1 3.15", "The content of '{0}' is not valid: element '{1}' is not allowed here"),
            new("s4s-elt-invalid-content.2", F, "XSD 1 3.15", "The content of '{0}' is not valid: xs:annotation must be the first child"),
            new("s4s-elt-missing-content", F, "XSD 1 3.15", "The content of '{0}' is incomplete: {1} is required"),
            new("s4s-att-must-appear", F, "XSD 1 3.15", "Attribute '{1}' must appear on element '{0}'"),
            new("s4s-att-not-allowed", F, "XSD 1 3.15", "Attribute '{1}' is not allowed on element '{0}'"),
            new("s4s-att-invalid-value", F, "XSD 1 3.15", "Invalid value '{2}' for attribute '{1}' of element '{0}'"),

            // loading, include, import, redefine
            new("schema_reference.4", F, "XSD 1 4.2.1", "The schema document '{0}' could not be read"),
            new("src-include.2.1", F, "XSD 1 4.2.1", "The included document '{0}' has target namespace '{1}', which differs from that of the including document"),
            new("src-import.1.1", F, "XSD 1 4.2.3", "The namespace '{0}' of an xs:import must differ from the target namespace of the importing document"),
            new("src-import.1.2", F, "XSD 1 4.2.3", "An xs:import without a namespace needs an importing document with a target namespace"),
            new("src-import.3.1", F, "XSD 1 4.2.3", "The imported document '{0}' has target namespace '{1}', expected '{2}'"),
            new("src-import.3.2", F, "XSD 1 4.2.3", "The imported document '{0}' has a target namespace but the xs:import has none"),
            new("src-redefine.5", F, "XSD 1 4.2.2", "The redefinition of type '{0}' must restrict or extend the type itself"),
            new("src-redefine.6.1.1", F, "XSD 1 4.2.2", "The redefinition of group '{0}' may contain at most one reference to the group itself"),
            new("src-redefine.6.1.2", F, "XSD 1 4.2.2", "The reference to group '{0}' in its own redefinition must have minOccurs and maxOccurs 1"),
            new("src-redefine.7.1", F, "XSD 1 4.2.2", "The redefinition of attribute group '{0}' may contain at most one reference to the group itself"),
            new("sch-props-correct.2", F, "XSD 1 3.15.6", "Duplicate definition of {0} '{1}'"),

            // QName resolution
            new("src-resolve.4.1", F, "XSD 1 3.15.3", "The reference '{0}' is to an absent namespace that is not imported by this schema document"),
            new("src-resolve.4.2", F, "XSD 1 3.15.3", "The reference '{0}' is to namespace '{1}', which is not imported by this schema document"),

            // simple types
            new("src-simple-type.2", F, "XSD 2 4.1.2", "A restriction needs either a base attribute or a simpleType child, not both and not neither"),
            new("src-simple-type.3", F, "XSD 2 4.1.2", "A list needs either an itemType attribute or a simpleType child, not both and not neither"),
            new("src-simple-type.4", F, "XSD 2 4.1.2", "A union needs memberTypes or simpleType children"),
            new("st-props-correct.2", F, "XSD 2 4.1.5", "The definition of simple type '{0}' is circular"),
            new("st-props-correct.3", F, "XSD 2 4.1.5", "Simple type '{0}' cannot be derived from '{1}': the base type is final for this derivation"),
            new("cos-st-restricts.1.1", F, "XSD 2 4.1.5", "The base type '{0}' of the restriction must be a simple type"),
            new("src-single-facet-value", F, "XSD 2 4.3", "The facet '{0}' is specified more than once"),

            // complex types
            new("src-ct.1", F, "XSD 1 3.4.3", "The base type '{0}' of a complexContent derivation must be a complex type"),
            new("src-ct.2.1", F, "XSD 1 3.4.3", "The base type '{0}' of a simpleContent derivation must be a complex type with simple content (extension: or a simple type)"),
            new("ct-props-correct.3", F, "XSD 1 3.4.6", "The definition of complex type '{0}' is circular"),
            new("ct-props-correct.4", F, "XSD 1 3.4.6", "Duplicate attribute use '{0}' in complex type '{1}'"),
            new("ct-props-correct.5", F, "XSD 1 3.4.6", "More than one attribute of type ID in complex type '{0}'"),
            new("cos-ct-extends.1.1", F, "XSD 1 3.4.6", "Complex type '{0}' cannot extend '{1}': the base type is final for extension"),
            new("derivation-ok-restriction.1", F, "XSD 1 3.4.6", "Complex type '{0}' cannot restrict '{1}': the base type is final for restriction"),

            // element and attribute declarations
            new("src-element.1", F, "XSD 1 3.3.3", "Element '{0}' has both default and fixed"),
            new("src-element.2.1", F, "XSD 1 3.3.3", "An element declaration needs exactly one of name and ref"),
            new("src-element.2.2", F, "XSD 1 3.3.3", "Element reference '{0}' must not carry '{1}'"),
            new("src-element.3", F, "XSD 1 3.3.3", "Element '{0}' has both a type attribute and an anonymous type"),
            new("e-props-correct.2", F, "XSD 1 3.3.6", "The value constraint '{1}' of element '{0}' is not valid for its type"),
            new("e-props-correct.4", F, "XSD 1 3.3.6", "The type of element '{0}' is not derived from the type of its substitution group head '{1}'"),
            new("e-props-correct.6", F, "XSD 1 3.3.6", "The substitution group of element '{0}' is circular"),
            new("src-attribute.1", F, "XSD 1 3.2.3", "Attribute '{0}' has both default and fixed"),
            new("src-attribute.2", F, "XSD 1 3.2.3", "Default of attribute '{0}' requires use=\"optional\""),
            new("src-attribute.3.1", F, "XSD 1 3.2.3", "An attribute declaration needs exactly one of name and ref"),
            new("src-attribute.3.2", F, "XSD 1 3.2.3", "Attribute reference '{0}' must not carry '{1}'"),
            new("src-attribute.4", F, "XSD 1 3.2.3", "Attribute '{0}' has both a type attribute and an anonymous type"),
            new("a-props-correct.2", F, "XSD 1 3.2.6", "The value constraint '{1}' of attribute '{0}' is not valid for its type"),
            new("a-props-correct.3", F, "XSD 1 3.2.6", "Attribute '{0}' of type ID cannot have a value constraint"),
            new("no-xmlns", F, "XSD 1 3.2.6", "An attribute cannot be named 'xmlns'"),
            new("no-xsi", F, "XSD 1 3.2.6", "An attribute cannot be in the namespace http://www.w3.org/2001/XMLSchema-instance"),
            new("src-attribute_group.3", F, "XSD 1 3.6.3", "The definition of attribute group '{0}' is circular"),
            new("ag-props-correct.2", F, "XSD 1 3.6.6", "Duplicate attribute use '{0}' in attribute group '{1}'"),
            new("ag-props-correct.3", F, "XSD 1 3.6.6", "More than one attribute of type ID in attribute group '{0}'"),

            // groups and particles
            new("mg-props-correct.2", F, "XSD 1 3.7.6", "The definition of model group '{0}' is circular"),
            new("p-props-correct.2.1", F, "XSD 1 3.9.6", "minOccurs {0} is greater than maxOccurs {1}"),
            new("cos-all-limited.1.2", F, "XSD 1 3.8.6", "An xs:all group is only allowed as the whole content model of a type or group definition"),
            new("cos-all-limited.2", F, "XSD 1 3.8.6", "The particles of an xs:all group must be element declarations with maxOccurs 0 or 1"),

            // identity constraints
            new("c-props-correct.1", F, "XSD 1 3.11.6", "keyref '{0}' has {1} fields but the referenced constraint '{2}' has {3}"),
            new("c-props-correct.2", F, "XSD 1 3.11.6", "keyref '{0}' refers to '{1}', which is neither a key nor a unique constraint"),
            new("c-selector-xpath", F, "XSD 1 3.11.6", "The selector '{0}' is not in the restricted XPath subset"),
            new("c-fields-xpath", F, "XSD 1 3.11.6", "The field '{0}' is not in the restricted XPath subset"),
        ];
    }
}
