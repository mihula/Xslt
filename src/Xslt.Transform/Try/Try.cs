using System.Xml.Linq;
using Xslt.Transform.Compilation;
using Xslt.Transform.Instructions;
using Xslt.Transform.Output;
using Xslt.Transform.Populated;
using Xslt.Transform.Runtime;
using Xslt.XPath.Evaluation;
using Xslt.XPath.Xdm;
using Xslt.XPath;

namespace Xslt.Transform.Try;

/// <summary>The variables an <c>xsl:catch</c> sees: <c>err:code</c>, <c>err:description</c>, <c>err:value</c>, <c>err:module</c>, <c>err:line-number</c>, <c>err:column-number</c>.</summary>
internal static class ErrorVariables
{
    public static readonly QName Code = new(ErrorCodes.ErrNamespace, "code", "err");
    public static readonly QName Description = new(ErrorCodes.ErrNamespace, "description", "err");
    public static readonly QName Value = new(ErrorCodes.ErrNamespace, "value", "err");
    public static readonly QName Module = new(ErrorCodes.ErrNamespace, "module", "err");
    public static readonly QName LineNumber = new(ErrorCodes.ErrNamespace, "line-number", "err");
    public static readonly QName ColumnNumber = new(ErrorCodes.ErrNamespace, "column-number", "err");

    public static Scope Declare(Scope scope)
    {
        foreach (var v in new[] { Code, Description, Value, Module, LineNumber, ColumnNumber }) scope = scope.WithVariable(v);
        return scope;
    }

    public static void Bind(ExecContext ctx, XPathErrorException error)
    {
        ctx.Bind(Code, XsQName.Of(ErrorCodes.CodeOf(error)));
        ctx.Bind(Description, XsString.Of(ErrorCodes.DescriptionOf(error)));
        // The error value is not tracked by the engine: the empty sequence. Module and position are those of the innermost instruction that failed.
        ctx.Bind(Value, ErrorCodes.ValueOf(error) ?? Seq.Empty);
        var loc = SourceLocation.Of(error);
        ctx.Bind(Module, loc.Module is { } m ? (ISequence)XsString.Of(m) : Seq.Empty);
        ctx.Bind(LineNumber, loc.Line > 0 ? (ISequence)XsInteger.Of(loc.Line) : Seq.Empty);
        ctx.Bind(ColumnNumber, loc.Line > 0 ? (ISequence)XsInteger.Of(loc.Column) : Seq.Empty);
    }
}

/// <summary>One name test of the <c>errors</c> attribute of xsl:catch: <c>*</c>, <c>*:local</c>, <c>prefix:*</c>, <c>Q{uri}*</c> or a QName.</summary>
internal readonly record struct ErrorNameTest(string? Namespace, string? Local)
{
    public static ErrorNameTest Parse(string token, Scope scope, XElement el)
    {
        if (token == "*") return new(null, null);
        if (token.StartsWith("Q{", StringComparison.Ordinal))
        {
            int close = token.IndexOf('}');
            if (close < 0) throw new XsltStaticException("XTSE0020", $"'{token}' is not a valid name test");
            string local = token[(close + 1)..];
            return new(token[2..close], local == "*" ? null : local);
        }
        int colon = token.IndexOf(':');
        if (colon < 0) return new("", token); // xpath-default-namespace does not apply
        string prefix = token[..colon], rest = token[(colon + 1)..];
        if (prefix == "*") return new(null, rest);
        if (!scope.Ns.Namespaces.TryGetValue(prefix, out var uri)) throw new XsltStaticException("XTSE0280", $"No namespace is bound to the prefix '{prefix}' in the errors attribute");
        return new(uri, rest == "*" ? null : rest);
    }

    public bool Matches(QName code) => (Namespace == null || Namespace == code.Namespace) && (Local == null || Local == code.Local);
}

/// <summary>One <c>xsl:catch</c>.</summary>
internal sealed class CatchClause(ErrorNameTest[] tests, XPathExpression? select, SequenceConstructor? body)
{
    public static CatchClause Compile(CompileContext cc, XElement el, Scope scope)
    {
        var inner = ErrorVariables.Declare(scope.Enter(el));
        var tokens = (el.Attribute("errors")?.Value ?? "*").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        var tests = tokens.Select(t => ErrorNameTest.Parse(t, inner, el)).ToArray();
        if (tests.Length == 0) tests = [new(null, null)];
        var select = cc.OptionalXPath(el, "select", inner);
        return new CatchClause(tests, select, select == null ? cc.Body(el, inner) : null);
    }

    public bool Matches(QName code) => tests.Any(t => t.Matches(code));

    public void Execute(ExecContext ctx, XPathErrorException error, IResultSink output)
    {
        var inner = ctx.Fork();
        ErrorVariables.Bind(inner, error);
        if (select != null) { foreach (var item in select.Evaluate(inner.Dc)) output.Item(item); }
        else body!.Execute(inner, output);
    }
}

/// <summary>
/// <c>xsl:try</c>: evaluates its content (or <c>select</c>) and, if that raises a dynamic error, the first <c>xsl:catch</c> whose <c>errors</c> match.
/// With <c>rollback-output</c> (the default) what the failed attempt wrote is discarded: it is held in a <see cref="BufferingSink"/> until the attempt succeeds.
/// </summary>
internal sealed class TryInstruction(XPathExpression? select, SequenceConstructor? body, CatchClause[] catches, bool rollback) : Instruction
{
    public static Instruction Compile(CompileContext cc, XElement el, Scope scope)
    {
        var select = cc.OptionalXPath(el, "select", scope);
        var catches = el.Elements(XsltNs.Xsl + "catch").Select(c => CatchClause.Compile(cc, c, scope)).ToArray();
        SequenceConstructor? body = null;
        if (select == null) body = cc.Body(el.Nodes().TakeWhile(n => !(n is XElement e && e.Name == XsltNs.Xsl + "catch")), scope);
        bool rollback = el.Attribute("rollback-output") is not { } rb || rb.Value.Trim() is "yes" or "true" or "1";
        return new TryInstruction(select, body, catches, rollback);
    }

    public override void Execute(ExecContext ctx, IResultSink output)
    {
        var holder = ctx.Run.Current;
        var savedCurrent = holder.Value;
        var savedTunnel = ctx.Run.Tunnel;
        OutputBuffer? buffer = null;
        try
        {
            // With rollback-output="no" the output is still held back, so that an error after output was written can be reported
            // as XTDE3530 (the state of the result tree cannot be recovered) instead of silently leaving partial content behind.
            buffer = OutputBuffer.For(output);
            var sink = buffer.Sink;
            if (select != null) { foreach (var item in select.Evaluate(ctx.Dc)) sink.Item(item); }
            else body!.Execute(ctx.Fork(), sink);
            buffer.Flush(output);
        }
        catch (XPathErrorException e) when (ErrorCodes.IsCatchable(e) && FindCatch(e) != null)
        {
            if (!rollback && buffer is { ExceedsRollbackLimit: true })
                throw new XsltDynamicException("XTDE3530", $"xsl:try cannot recover after output was written because rollback-output=\"no\" and more than {OutputBuffer.RollbackLimit} events were written (the error was {ErrorCodes.CodeOf(e).Local})");
            if (!rollback) buffer?.Flush(output);   // rollback-output="no": what was written before the error stays
            holder.Value = savedCurrent;
            ctx.Run.Tunnel = savedTunnel;
            FindCatch(e)!.Execute(ctx, e, output);
        }
    }

    private CatchClause? FindCatch(XPathErrorException e)
    {
        var code = ErrorCodes.CodeOf(e);
        foreach (var c in catches) if (c.Matches(code)) return c;
        return null;
    }
}
