using Xslt.Transform.Instructions;
using Xslt.Transform.Modes;
using Xslt.Transform.Output;
using Xslt.Transform.Runtime;
using Xslt.XPath.Xdm;

namespace Xslt.Transform.Templates;

/// <summary>
/// Work package S2: the built-in template rule families of XSLT 3.0 section 6.7 other than the 2.0 text-only-copy rules (which
/// <see cref="TemplateExecution"/> keeps for nodes): <c>shallow-copy</c>, <c>deep-copy</c>, <c>shallow-skip</c>, <c>deep-skip</c> and <c>fail</c>,
/// selected by <c>xsl:mode on-no-match</c>, and the rules for items that are not nodes.
/// </summary>
internal static class BuiltInRules
{
    public static void Apply(ExecContext ctx, IItem item, int position, int size, QName mode, ModeInfo info, Dictionary<QName, ISequence>? passed, IResultSink output)
    {
        if (info.OnNoMatch == OnNoMatch.Fail)
            throw new XsltDynamicException("XTDE0555", "No template rule matches the item and the mode has on-no-match=\"fail\"");
        if (item is not INode node)
        {
            // XSLT 3.0 section 6.7: for an array, text-only-copy and shallow-skip apply the templates to its members (S4)
            if (item is XdmArray array && info.OnNoMatch is OnNoMatch.TextOnlyCopy or OnNoMatch.ShallowSkip)
            {
                var members = new Seq.Builder();
                foreach (var member in array.Members) foreach (var m in member) members.Add(m);
                TemplateExecution.ApplyTo(ctx, members.ToSequence(), mode, passed, output);
                return;
            }
            switch (info.OnNoMatch)
            {
                case OnNoMatch.ShallowCopy or OnNoMatch.DeepCopy: output.Item(item); break;
                case OnNoMatch.TextOnlyCopy: output.Text(item.StringValue); break;   // like a text node: the value as text, adjacent values are not separated
            }
            return;
        }
        // The built-in rules run with the item as the focus (xsl:copy, and the apply-templates of the rule, need it).
        var run = ctx.Run;
        var focus = new ExecContext(run, run.GlobalContext.WithFocus(node, position, size), mode, null);
        switch (info.OnNoMatch)
        {
            case OnNoMatch.ShallowCopy:
            {
                Instruction copy = new CopyInstruction(true, [], new SequenceConstructor([new ApplyToChildren(passed, true)], false));
                if (run.Model.SchemaAware) copy = Validation.ValidationDecorators.Preserve(copy);   // XSLT 3.0 6.7.3: the rule is xsl:copy validation="preserve"
                copy.Execute(focus, output);
                break;
            }
            case OnNoMatch.DeepCopy:
                DeepCopy(ctx, node, output);
                break;
            case OnNoMatch.ShallowSkip:
                if (node.Kind is NodeKind.Document or NodeKind.Element) new ApplyToChildren(passed, true).Execute(focus, output);
                break;
            case OnNoMatch.DeepSkip:
                if (node.Kind == NodeKind.Document) new ApplyToChildren(passed, false).Execute(focus, output);
                break;
        }
    }

    private static void DeepCopy(ExecContext ctx, INode node, IResultSink output)
    {
        bool preserve = ctx.Run.Model.SchemaAware;   // XSLT 3.0 6.7.2: the rule is xsl:copy-of validation="preserve"
        if (node.Kind == NodeKind.Document && output is SequenceSink)
        {
            var tree = preserve ? Output.AnnotationFactory.NewTree(null, false) : new TreeSink();
            NodeCopier.Copy(tree, node, true, preserve);
            var copy = tree.Complete();
            Functions.Defined.XsltFunctionSet.InheritUnparsedEntities(copy, node);
            output.Item(copy.Root);
        }
        else if (node.Kind == NodeKind.Element && output is SequenceSink seq)
        {
            seq.LastCompleted = null;
            NodeCopier.Copy(output, node, true, preserve);
            if (seq.LastCompleted != null) Functions.Defined.XsltFunctionSet.CopyBaseUri(seq.LastCompleted, node, deep: true);
        }
        else NodeCopier.Copy(output, node, true, preserve);
    }

    /// <summary><c>xsl:apply-templates select="@*, node()" mode="#current"</c> (or <c>select="node()"</c>) on the context node, passing the parameters on.</summary>
    private sealed class ApplyToChildren(Dictionary<QName, ISequence>? passed, bool withAttributes) : Instruction
    {
        public override void Execute(ExecContext ctx, IResultSink output)
        {
            var node = (INode)ctx.Dc.ContextItem!;
            var b = new Seq.Builder();
            if (withAttributes && node.Kind == NodeKind.Element) foreach (var a in node.Attributes) b.Add(a);
            foreach (var c in node.Children) b.Add(c);
            TemplateExecution.ApplyTo(ctx, b.ToSequence(), ctx.Mode, passed, output);
        }
    }
}
