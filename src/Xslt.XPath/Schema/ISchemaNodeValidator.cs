using Xslt.XPath.Xdm;

namespace Xslt.XPath.Schema;

/// <summary>
/// Optional capability of an <see cref="ISchemaContext"/> (SC11c): validates a document or element node and returns an annotated copy; the XQuery
/// <c>validate</c> expression calls it. Implemented by the schema package; a context without it makes the expression XQST0075.
/// </summary>
internal interface ISchemaNodeValidator
{
    /// <summary>Validates <paramref name="node"/> (document or element) in <paramref name="mode"/> (<c>strict</c>, <c>lax</c> or <c>type</c> with <paramref name="type"/>). Throws <see cref="XPathDynamicException"/> XQDY0027 (invalid), XQDY0084 (strict without a top-level declaration) or XQDY0061.</summary>
    INode Validate(INode node, string mode, ISchemaType? type);
}
