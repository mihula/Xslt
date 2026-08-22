using System.Xml.Linq;
using Xslt.Transform.Compilation;
using Xslt.Transform.Output;
using Xslt.Transform.Runtime;
using Xslt.XPath.Xdm;
using Xslt.XPath.Xdm.Nodes;

namespace Xslt.Transform.Validation;

/// <summary>
/// <c>xsl:validate</c> (XSLT 3.0): the sequence constructor must produce exactly one element or document node (XTTE1550), which is validated like the
/// result of the other validating instructions: strict by default, <c>validation</c> or <c>type</c> choose another; strip returns an untyped copy and
/// preserve the node with the annotations it has. Without schema awareness only strip, preserve and lax (which do nothing here) are allowed, strict and
/// <c>type</c> are XTSE1660.
/// </summary>
internal sealed class ValidateInstruction(SequenceConstructor body, ValidationSpec spec) : Instruction
{
    public static Instruction Compile(CompileContext cc, XElement el, Scope scope)
    {
        var validation = el.Attribute("validation")?.Value.Trim();
        if (el.Attribute("type") != null && el.Attribute("validation") != null) throw new XsltStaticException("XTSE1505", "Both type and validation are specified");
        if (!cc.Options.SchemaAware)
        {
            if (el.Attribute("type") != null || validation is null or "strict" or "#default")
                throw new XsltStaticException("XTSE1660", "xsl:validate with validation=\"strict\" or a type attribute needs a schema-aware processor");
            if (validation is not ("strip" or "preserve" or "lax")) throw new XsltStaticException("XTSE0020", $"The value '{validation}' is not a valid validation value");
            return new ValidateInstruction(cc.Body(el, scope), new ValidationSpec(ValidationKind.Strip, null));
        }
        var spec = ValidationSpec.Parse(cc, el, useDefault: false)
            ?? new ValidationSpec(validation is null or "#default" ? ValidationKind.Strict : ValidationKind.Strip, null);
        return new ValidateInstruction(cc.Body(el, scope), spec);
    }

    public override void Execute(ExecContext ctx, IResultSink output)
    {
        var result = body.Evaluate(ctx);
        if (result.Count != 1 || result[0] is not XdmNode { Kind: NodeKind.Element or NodeKind.Document } node)
            throw new XsltDynamicException("XTTE1550", "The content of xsl:validate must produce exactly one element or document node");
        if (spec.Validates)
        {
            output.Item(node.Kind == NodeKind.Document ? ValidationRuntime.ValidateDocument(ctx, node, spec) : ValidationRuntime.ValidateElement(ctx, node, spec));
        }
        else if (spec.Preserves) output.Item(node);
        else
        {
            var tree = new TreeSink(null, standaloneRoot: node.Kind == NodeKind.Element);
            NodeCopier.Copy(tree, node, true);
            output.Item(tree.Complete().Root);
        }
    }
}
