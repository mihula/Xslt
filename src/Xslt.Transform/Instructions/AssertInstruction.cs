using System.Xml.Linq;
using Xslt.Transform.Compilation;
using Xslt.Transform.Output;
using Xslt.Transform.Runtime;
using Xslt.XPath.Evaluation;
using Xslt.XPath.Xdm;

namespace Xslt.Transform.Instructions;

/// <summary>
/// <c>xsl:assert</c> (XSLT 3.0 section 22.1): when assertions are enabled (<see cref="XsltCompilerOptions.EnableAssertions"/>) and the
/// <c>test</c> expression is false, the dynamic error XTMM9001 (or the QName given by <c>error-code</c>) is raised with the message built from
/// <c>select</c> and the content. Disabled, the instruction compiles to nothing. Work package S1.
/// </summary>
internal sealed class AssertInstruction(XPathExpression test, XPathExpression? select, SequenceConstructor body, Avt? errorCode, Scope scope, XElement el) : Instruction
{
    public static Instruction Compile(CompileContext cc, XElement el, Scope scope)
    {
        var testExpr = cc.XPath(CompileContext.RequiredAttr(el, "test"), scope, el);
        var select = cc.OptionalXPath(el, "select", scope);
        var body = cc.Body(el, scope);
        var errorCode = cc.OptionalAvt(el, "error-code", scope);
        if (!cc.Options.EnableAssertions) return Static.FallbackInstructions.Ignored;
        return new AssertInstruction(testExpr, select, body, errorCode, scope, el);
    }

    public override void Execute(ExecContext ctx, IResultSink output)
    {
        if (Atomics.EffectiveBooleanValue(test.Evaluate(ctx.Dc))) return;
        var sink = new TreeSink();
        if (select != null) foreach (var item in select.Evaluate(ctx.Dc)) sink.Item(item);
        body.Execute(ctx, sink);
        string message = sink.Complete().Root.StringValue;
        if (message.Length == 0) message = "Assertion failed";
        string code = "XTMM9001";
        if (errorCode != null)
        {
            var name = scope.ResolveQName(errorCode.Evaluate(ctx), false, el, "XTDE0030");
            code = name.Namespace.Length == 0 ? name.Local : $"Q{{{name.Namespace}}}{name.Local}";
        }
        throw new XsltDynamicException(code, message);
    }
}
