using Xslt.Schema.Validation;
using Xslt.XPath;
using Xslt.XPath.Schema;
using Xslt.XPath.Xdm;
using Xslt.XPath.Xdm.Nodes;

namespace Xslt.Schema;

/// <summary>SC11c: the XQuery 3.1 <c>validate</c> expression (section 3.24) over <see cref="XsdValidator"/>.</summary>
internal static class XQueryValidation
{
    public static INode Validate(XsdSchemaSet schemas, INode node, string mode, ISchemaType? type)
    {
        if (node is not XdmNode source) throw new XPathDynamicException("XQTY0030", "The operand of validate must be a node of the engine's tree model");
        if (source.Kind == NodeKind.Document)
        {
            int elements = 0;
            foreach (var ch in source.Children) if (ch.Kind == NodeKind.Element) elements++;
            if (elements != 1) throw new XPathDynamicException("XQDY0061", "The operand of validate is a document node that does not have exactly one element child");
        }
        else if (source.Kind != NodeKind.Element) throw new XPathDynamicException("XQTY0030", "The operand of validate must be a document or element node");
        var vm = mode == "lax" ? ValidationMode.Lax : ValidationMode.Strict;
        if (type == null && vm == ValidationMode.Strict)
        {
            // strict: the element must have a top-level declaration (an xsi:type does not replace it)
            var root = source.Kind == NodeKind.Element ? source : source.Children.First(ch => ch.Kind == NodeKind.Element);
            if (!schemas.TryGetElement(root.Name, out _)) throw new XPathDynamicException("XQDY0084", $"There is no top-level element declaration for '{root.Name}' (validate strict)");
        }
        var options = new SchemaValidatorOptions { Mode = vm, AllowSchemaLocationHints = false, InsertDefaults = true, StripElementOnlyWhitespace = true };
        var result = new XsdValidator(schemas, options).Validate(source, vm, type, buildTree: true);
        foreach (var e in result.Errors)
        {
            if (e.Code.StartsWith("cvc-entity", StringComparison.Ordinal)) continue;
            string code = type == null && vm == ValidationMode.Strict && e.Code is "cvc-elt.1" or "cvc-assess-attr.1" ? "XQDY0084" : "XQDY0027";
            throw new XPathDynamicException(code, e.ToString());
        }
        return result.Root ?? throw new XPathDynamicException("XQDY0027", "Validation produced no node");
    }
}
