using System.Xml.Linq;
using Xslt.Transform.Compilation;
using Xslt.Transform.Output;
using Xslt.Transform.Runtime;
using Xslt.Transform.Variables;
using Xslt.XPath.Evaluation;
using Xslt.XPath.Xdm;

namespace Xslt.Transform.Iterate;

/// <summary>The state of the iteration that is running: what <c>xsl:next-iteration</c> and <c>xsl:break</c> report back to <see cref="IterateInstruction"/>.</summary>
internal sealed class IterateFrame
{
    /// <summary>Set by xsl:next-iteration: the parameter values it supplies.</summary>
    public Dictionary<QName, ISequence>? Next;
    /// <summary>Set by xsl:break.</summary>
    public bool Broken;

    // The run is single-threaded; the frames of nested iterations (an xsl:iterate inside a called template) stack up.
    [ThreadStatic] private static Stack<IterateFrame>? _stack;

    public static IterateFrame Push() { var f = new IterateFrame(); (_stack ??= new()).Push(f); return f; }
    public static void Pop() => _stack!.Pop();
    public static IterateFrame Current => _stack is { Count: > 0 } ? _stack.Peek() : throw new XsltDynamicException("XTDE3120", "xsl:next-iteration or xsl:break outside xsl:iterate");
}

/// <summary>A parameter of xsl:iterate: the initial value is evaluated once, with the focus of the xsl:iterate instruction.</summary>
internal sealed class IterateParam(VarDef def)
{
    public QName Name { get; } = def.Name;

    public static IterateParam Compile(CompileContext cc, XElement el, Scope scope)
    {
        var def = VariableValue.Compile(cc, el, scope);
        if (def.Select == null && def.Body == null && def.Type != null && !def.Type.Matches(Seq.Empty))
            throw new XsltStaticException("XTSE3520", $"The parameter ${def.Name} of xsl:iterate has no default value and its type does not allow the empty sequence");
        return new IterateParam(def);
    }

    public ISequence Initial(ExecContext ctx) => def.EvaluateParamDefault(ctx);

    public ISequence Supplied(ISequence value) =>
        def.Type == null ? value : def.Type.Convert(value, VariableValue.ParameterTypeError, $"The value supplied for parameter ${Name}");
}

/// <summary><c>xsl:iterate</c>: a loop whose body can pass new parameter values to the next iteration or leave the loop early.</summary>
internal sealed class IterateInstruction(XPathExpression select, IterateParam[] parameters, SequenceConstructor? onCompletion, XPathExpression? onCompletionSelect, SequenceConstructor body) : Instruction
{
    public static Instruction Compile(CompileContext cc, XElement el, Scope scope)
    {
        var select = cc.XPath(CompileContext.RequiredAttr(el, "select"), scope, el);
        var nodes = el.Nodes().ToList();
        int i = 0;
        var ps = new List<IterateParam>();
        // Initial values are evaluated in the context of xsl:iterate and do not see the other parameters.
        while (i < nodes.Count && (nodes[i] is XText tx && string.IsNullOrWhiteSpace(tx.Value) || nodes[i] is XElement pe && pe.Name == XsltNs.Xsl + "param"))
        {
            if (nodes[i] is XElement p) ps.Add(IterateParam.Compile(cc, p, scope.Enter(p)));
            i++;
        }
        var inner = scope;
        foreach (var p in ps) inner = inner.WithVariable(p.Name);
        SequenceConstructor? onCompletion = null;
        XPathExpression? onCompletionSelect = null;
        while (i < nodes.Count && nodes[i] is XText t && string.IsNullOrWhiteSpace(t.Value)) i++;
        if (i < nodes.Count && nodes[i] is XElement oc && oc.Name == XsltNs.Xsl + "on-completion")
        {
            var ocScope = inner.Enter(oc);
            onCompletionSelect = cc.OptionalXPath(oc, "select", ocScope);
            if (onCompletionSelect == null) onCompletion = cc.Body(oc, ocScope);
            i++;
        }
        return new IterateInstruction(select, ps.ToArray(), onCompletion, onCompletionSelect, cc.Body(nodes.Skip(i), inner));
    }

    public override void Execute(ExecContext ctx, IResultSink output)
    {
        var items = select.Evaluate(ctx.Dc);
        int n = items.Count;
        var values = new ISequence[parameters.Length];
        for (int k = 0; k < values.Length; k++) values[k] = parameters[k].Initial(ctx);
        var holder = ctx.Run.Current;
        var savedCurrent = holder.Value;
        var outer = ctx.WithoutCurrentRule();   // no current template rule inside the loop, as in xsl:for-each
        bool broken = false;
        var budget = ctx.Run.Budget;
        try
        {
            for (int i = 0; i < n && !broken; i++)
            {
                budget?.Tick();
                var item = items[i];
                var it = outer.Fork();
                it.Dc.ContextItem = item; it.Dc.Position = i + 1; it.Dc.Size = n;
                holder.Value = item;
                for (int k = 0; k < values.Length; k++) it.Bind(parameters[k].Name, values[k]);
                var frame = IterateFrame.Push();
                try { body.Execute(it, output); }
                finally { IterateFrame.Pop(); }
                if (frame.Broken) { broken = true; break; }
                // A parameter that xsl:next-iteration does not supply keeps its value; so does every parameter when the body ends without it.
                if (frame.Next != null)
                    for (int k = 0; k < values.Length; k++)
                        if (frame.Next.TryGetValue(parameters[k].Name, out var v)) values[k] = parameters[k].Supplied(v);
            }
        }
        finally { holder.Value = savedCurrent; }
        if (broken || (onCompletion == null && onCompletionSelect == null)) return;
        // xsl:on-completion runs with the final parameter values and an absent focus.
        var done = outer.Fork();
        done.Dc.ContextItem = null; done.Dc.Position = 0; done.Dc.Size = 0;
        holder.Value = null;
        try
        {
            for (int k = 0; k < values.Length; k++) done.Bind(parameters[k].Name, values[k]);
            if (onCompletionSelect != null) { foreach (var v in onCompletionSelect.Evaluate(done.Dc)) output.Item(v); }
            else onCompletion!.Execute(done, output);
        }
        finally { holder.Value = savedCurrent; }
    }
}

/// <summary><c>xsl:next-iteration</c>: supplies the parameter values of the next iteration (evaluated in the context of the current one).</summary>
internal sealed class NextIterationInstruction(WithParam[] parameters) : Instruction
{
    public static Instruction Compile(CompileContext cc, XElement el, Scope scope)
    {
        var ps = new List<WithParam>();
        foreach (var child in el.Elements(XsltNs.Xsl + "with-param")) ps.Add(WithParam.Compile(cc, child, scope.Enter(child)));
        return new NextIterationInstruction(ps.ToArray());
    }

    public override void Execute(ExecContext ctx, IResultSink output)
    {
        var frame = IterateFrame.Current;
        var supplied = new Dictionary<QName, ISequence>();
        foreach (var p in parameters) supplied[p.Name] = p.Evaluate(ctx);
        frame.Next = supplied;
    }
}

/// <summary><c>xsl:break</c>: leaves the loop; its content (or select) is added to the result.</summary>
internal sealed class BreakInstruction(XPathExpression? select, SequenceConstructor? body) : Instruction
{
    public static Instruction Compile(CompileContext cc, XElement el, Scope scope)
    {
        var select = cc.OptionalXPath(el, "select", scope);
        return new BreakInstruction(select, select == null ? cc.Body(el, scope) : null);
    }

    public override void Execute(ExecContext ctx, IResultSink output)
    {
        if (select != null) { foreach (var item in select.Evaluate(ctx.Dc)) output.Item(item); }
        else body!.Execute(ctx, output);
        IterateFrame.Current.Broken = true;
    }
}
