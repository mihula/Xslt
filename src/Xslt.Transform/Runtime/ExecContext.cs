using Xslt.Transform.Compilation;
using Xslt.Transform.Templates;
using Xslt.XPath.Evaluation;
using Xslt.XPath.Xdm;
using Xslt.XPath;

namespace Xslt.Transform.Runtime;

/// <summary>Holds "the current item" (what <c>current()</c> returns); bound as a reserved variable so XPath functions can reach it.</summary>
internal sealed class CurrentHolder : ISequence
{
    void ISequence.Seal() { }
    public static readonly QName VariableName = new("urn:xslt-transform:internal", "current");

    public IItem? Value;

    public int Count => Value == null ? 0 : 1;
    public IItem this[int index] => Value != null && index == 0 ? Value : throw new ArgumentOutOfRangeException(nameof(index));
    public IEnumerator<IItem> GetEnumerator() { if (Value != null) yield return Value; }
    System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
}

/// <summary>Reserved variable that gives XPath functions implemented by the stylesheet (xsl:function) access to the run state.</summary>
internal sealed class RunHolder(RunState run) : ISequence
{
    void ISequence.Seal() { }
    public static readonly QName VariableName = new("urn:xslt-transform:internal", "run");

    public RunState Run { get; } = run;

    public int Count => 0;
    public IItem this[int index] => throw new ArgumentOutOfRangeException(nameof(index));
    public IEnumerator<IItem> GetEnumerator() { yield break; }
    System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
}

/// <summary>A value evaluated on first use (global variables); a cycle is XTDE0640.</summary>
internal sealed class LazyValue(Func<ISequence> compute, string name) : ISequence
{
    void ISequence.Seal() { }
    private ISequence? _value;
    private bool _running;

    private ISequence Value
    {
        get
        {
            if (_value != null) return _value;
            if (_running) throw new XsltDynamicException("XTDE0640", $"Circular reference in the definition of global variable ${name}");
            _running = true;
            try { _value = compute(); }
            catch (XPathErrorException e) { Instructions.ErrorCodes.MarkUncatchable(e); throw; } // an error in a global variable is not caught by xsl:try
            finally { _running = false; }
            return _value;
        }
    }

    public int Count => Value.Count;
    public IItem this[int index] => Value[index];
    public IEnumerator<IItem> GetEnumerator() => Value.GetEnumerator();
    System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
}

/// <summary>State of one transformation run (single-threaded).</summary>
internal sealed class RunState
{
    /// <summary>The model of the package whose code is running (S6: it changes while a component of a used package runs, see <see cref="EnterPackage"/>).</summary>
    public required StylesheetModel Model { get; set; }
    public required XsltTransformation Transformation { get; init; }
    public CurrentHolder Current { get; } = new();
    /// <summary>The step, deadline and cancellation budget of the run (SEC6); null when nothing is limited. Tick sites: <c>run.Budget?.Tick()</c>.</summary>
    public global::Xslt.XPath.Security.ExecutionBudget? Budget;
    /// <summary>The security policy bound to this run's base directories.</summary>
    public global::Xslt.XPath.Security.AccessScope Access { get; set; } = null!;
    /// <summary>The current captured substrings (regex-group()), set by xsl:matching-substring.</summary>
    public Text.RegexGroupHolder RegexGroups { get; } = new();
    /// <summary>Final result trees written so far (xsl:result-document bookkeeping, WP-B6).</summary>
    public Serialization.ResultDocumentState Results { get; } = new();
    /// <summary>
    /// fn:current-output-uri (S7): the URI of the final result tree being written by the xsl:result-document body that is executing (null: the base output URI).
    /// While a sequence constructor is evaluated into a temporary tree or sequence (<see cref="TemporaryDepth"/> above zero) the function returns the empty sequence.
    /// </summary>
    public string? ResultUri { get; set; }
    public int TemporaryDepth { get; set; }
    /// <summary>Context for evaluating global variables and the base of every template body: global bindings, no local focus.</summary>
    public DynamicContext GlobalContext { get; set; } = new();

    // PERF2: the copy of the global context that every template application needs (focus and parameters are its own) is recycled when the application ends, instead of one object
    // per application. Single-threaded like the run; the free list belongs to one global context (a package switch empties it).
    private Stack<DynamicContext>? _freeFocus;
    private DynamicContext? _freeFocusOwner;

    /// <summary>A copy of <see cref="GlobalContext"/> with the given focus, to be given back with <see cref="ReturnFocusContext"/> when the template body has run.</summary>
    public DynamicContext RentFocusContext(IItem? item, int position, int size)
    {
        var g = GlobalContext;
        if (!ReferenceEquals(g, _freeFocusOwner)) { _freeFocus?.Clear(); _freeFocusOwner = g; }
        if (_freeFocus != null && _freeFocus.TryPop(out var dc)) { dc.Reuse(g, item, position, size); return dc; }
        return g.WithFocus(item, position, size);
    }

    /// <summary>Gives a context from <see cref="RentFocusContext"/> back; it is kept only while it is still an unchanged copy of the global context.</summary>
    public void ReturnFocusContext(DynamicContext dc)
    {
        var g = GlobalContext;
        if (!ReferenceEquals(g, _freeFocusOwner) || (_freeFocus?.Count ?? 0) >= 64 || !dc.TryRecycle(g)) return;   // 64: enough for the nesting of ordinary stylesheets; a deep recursion does not keep its whole depth alive
        (_freeFocus ??= new()).Push(dc);
    }
    public Func<string, INode?>? DocumentResolver { get; set; }

    /// <summary>T3: the streamed execution of the xsl:source-document body that is running (null outside one, and always null without <c>StreamingExecution</c>).</summary>
    public Streaming.Execution.StreamScope? Stream { get; set; }

    /// <summary>S6: the model and global context of every package of the stylesheet, by <see cref="Packages.PackageHandle.Index"/>; null when there is only one package.</summary>
    public Packages.PackageRuntime[]? PackageRuntimes { get; set; }

    /// <summary>
    /// Runs the code of a component that belongs to <paramref name="owner"/>: until the returned scope is disposed, <see cref="Model"/> and
    /// <see cref="GlobalContext"/> are the ones of that package (a no-op without packages, or when the owner is the running package).
    /// </summary>
    public Packages.PackageScope EnterPackage(Packages.PackageHandle? owner)
    {
        if (owner == null || PackageRuntimes == null) return default;
        var runtime = PackageRuntimes[owner.Index];
        if (ReferenceEquals(runtime.GlobalContext, GlobalContext)) return default;
        var scope = new Packages.PackageScope(this, Model, GlobalContext);
        Model = runtime.Model;
        GlobalContext = runtime.GlobalContext;
        return scope;
    }

    /// <summary>Tunnel parameters supplied by the host at the initial boundary (null when none).</summary>
    public Dictionary<QName, ISequence>? InitialTunnelParameters { get; set; }
    /// <summary>The tunnel parameters in effect for the template being executed (dynamically scoped, see <c>ParamBinding</c>); null when empty.</summary>
    public Dictionary<QName, ISequence>? Tunnel { get; set; }

    /// <summary>The frozen security policy of this run (SEC9: message caps, path redaction, the <c>xsl:evaluate</c> switch). Null only before the run starts.</summary>
    public global::Xslt.XPath.Security.SecurityPolicy? Policy { get; set; }

    private long _messages, _messageChars;

    private Output.OutputCounter? _outputLimit;
    /// <summary>R2: the output character counter of this run, shared by the principal result and every result document; null (nothing counted) without <c>MaxOutputCharacters</c>.</summary>
    public Output.OutputCounter? OutputLimit => _outputLimit ??= Policy?.Limits.MaxOutputCharacters is { } max ? new Output.OutputCounter(max) : null;

    /// <summary>True when constructed trees are counted: a run with <c>MaxNodes</c>, <c>MaxStringLength</c> or a budget (RT-07).</summary>
    private bool TreeLimitsActive => Policy?.Limits is { } l && (l.MaxNodes != null || l.MaxStringLength != null || Budget != null);

    /// <summary>A sink for a tree built by this run: a plain <see cref="Output.TreeSink"/>, or a counting one when limits are active (RT-07; the schema-aware sinks are not counted yet).</summary>
    public Output.TreeSink NewTree(string? baseUri = null, bool standaloneRoot = false) =>
        TreeLimitsActive ? new Output.LimitedTreeSink(baseUri, standaloneRoot, Policy!.Limits.MaxNodes ?? long.MaxValue, Policy.Limits.MaxStringLength ?? long.MaxValue, Budget) : new Output.TreeSink(baseUri, standaloneRoot);

    /// <summary>A sequence sink for this run (see <see cref="NewTree"/>).</summary>
    public Output.SequenceSink NewSequenceSink(string? baseUri, bool keepRawText, bool finalOutputState, bool annotated)
    {
        var sink = TreeLimitsActive
            ? new Output.LimitedSequenceSink(baseUri, Policy!.Limits.MaxNodes ?? long.MaxValue, Policy.Limits.MaxStringLength ?? long.MaxValue, Budget)
            : new Output.SequenceSink(baseUri);
        sink.KeepRawText = keepRawText; sink.FinalOutputState = finalOutputState; sink.Annotated = annotated;
        return sink;
    }

    /// <summary>True when <c>xsl:evaluate</c> is off, by the stylesheet's compiled options or by the policy of this run (a per-run policy can switch it off even if the compiler's allowed it).</summary>
    public bool DynamicEvaluationDisabled =>
        Model.DynamicEvaluationDisabled || (Policy != null && !Policy.Features.HasFlag(global::Xslt.XPath.Security.SecurityFeatures.DynamicEvaluation));

    /// <summary>Redacts the host paths in a text that leaves the engine when the policy asks (SEC9); the text itself otherwise.</summary>
    public string Redact(string text) => Policy is { Redaction.RedactPaths: true } ? Access.Redact(text) : text;

    public void Message(string text, INode? content = null)
    {
        if (Policy is { } p)
        {
            // SEC9: opt-in caps on what a run may send to the host's message sink (F13).
            var limits = p.Limits;
            if (limits.MaxMessages is { } maxMessages && ++_messages > maxMessages)
                throw global::Xslt.XPath.Security.SecurityPolicyException.LimitExceeded($"The run produced more than {maxMessages} messages (MaxMessages)");
            if (limits.MaxMessageCharacters is { } maxChars && (_messageChars += text.Length) > maxChars)
                throw global::Xslt.XPath.Security.SecurityPolicyException.LimitExceeded($"The messages of the run exceed {maxChars} characters (MaxMessageCharacters)");
            if (p.Redaction.RedactPaths) text = Access.Redact(text);
        }
        if (content != null) Transformation.MessageNodeHandler?.Invoke(content);
        Transformation.MessageHandler?.Invoke(text);
    }
}

/// <summary>Execution context of an instruction: the XPath dynamic context (focus and variables) plus XSLT state.</summary>
internal sealed class ExecContext
{
    public RunState Run { get; }
    public DynamicContext Dc { get; }
    /// <summary>The mode in effect for <c>#current</c>.</summary>
    public QName Mode { get; }
    public TemplateRule? Rule { get; }
    /// <summary>The template rule alternative chosen for the context item: the "current template rule" of <c>xsl:apply-imports</c> and <c>xsl:next-match</c>; null when absent.</summary>
    public RuleEntry? Matched { get; }

    public ExecContext(RunState run, DynamicContext dc, QName mode, TemplateRule? rule, RuleEntry? matched = null)
    {
        Run = run; Dc = dc; Mode = mode; Rule = rule; Matched = matched;
    }

    public IItem? ContextItem => Dc.ContextItem;

    /// <summary>A context with its own variable scope (a copy of the focus); bindings added to it do not leak back.</summary>
    public ExecContext Fork() => new(Run, Dc.WithFocus(Dc.ContextItem, Dc.Position, Dc.Size), Mode, Rule, Matched);

    /// <summary>The same focus and variables, but with no current template rule (inside xsl:for-each and similar instructions, XSLT 2.0 section 6.6).</summary>
    public ExecContext WithoutCurrentRule() => Matched == null && Rule == null ? this : new(Run, Dc, Mode, null, null);

    public void Bind(QName name, ISequence value) => Dc.SetVariable(name, value);
}
