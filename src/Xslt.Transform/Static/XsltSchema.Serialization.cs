namespace Xslt.Transform.Static;

// The XSLT 3.0 element and attribute rows of serialization (b.E(..., since30: true) for a new element, a leading '^' on an attribute
// that is new on an existing element).
internal static partial class XsltSchema
{
    private static void RegisterSerialization(Builder b)
    {
        // xsl:output 3.0 (build-tree and item-separator are tagged in the core row; html-version and suppress-indentation stay untagged there, see the comment).
        b.A("output", "^json-node-output-method ^allow-duplicate-names:yn ^parameter-document");
        // xsl:result-document 3.0: the serialization attributes added in 3.0 are attribute value templates like the 2.0 ones.
        b.A("result-document", "^html-version:~ ^suppress-indentation:~ ^build-tree:yn~ ^item-separator:~ ^json-node-output-method:~ ^allow-duplicate-names:yn~ ^parameter-document:~");
        // xsl:attribute-set/@streamable: accepted (a streamability property, no effect in the non-streaming processor).
        b.A("attribute-set", "^streamable:yn");
    }
}
