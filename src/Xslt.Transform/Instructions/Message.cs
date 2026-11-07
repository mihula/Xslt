using System.Runtime.CompilerServices;
using System.Xml.Linq;
using Xslt.Transform.Compilation;
using Xslt.Transform.Output;
using Xslt.Transform.Runtime;
using Xslt.XPath.Evaluation;
using Xslt.XPath.Xdm;
using Xslt.XPath;

namespace Xslt.Transform.Instructions;

/// <summary>
/// The namespace of an error code. <see cref="XPathErrorException.ErrorCode"/> carries only the local part, so a code raised by
/// <c>xsl:message error-code</c> in another namespace remembers its namespace here; every other code is in the XPath errors namespace.
/// </summary>
internal static class ErrorCodes
{
    public const string ErrNamespace = "http://www.w3.org/2005/xqt-errors";

    private static readonly ConditionalWeakTable<Exception, string> Namespaces = [];

    private static readonly ConditionalWeakTable<Exception, object> Uncatchable = [];

    /// <summary>Marks an error that xsl:try must not catch (an error in the evaluation of a global variable).</summary>
    public static void MarkUncatchable(Exception e) => Uncatchable.AddOrUpdate(e, e);

    public static bool IsCatchable(Exception e) =>
        !(e is XPathErrorException x && XPath.Security.SecurityErrorCodes.IsSecurityCode(x.ErrorCode))   // XSEC*: policy and limit violations abort the run
        && !Uncatchable.TryGetValue(e, out _);

    private static readonly ConditionalWeakTable<Exception, ISequence> Values = [];

    /// <summary>Attaches the error value (<c>$err:value</c> in an xsl:catch), for example the content of an xsl:message that terminated the run.</summary>
    public static void SetValue(Exception e, ISequence value) => Values.AddOrUpdate(e, value);

    public static ISequence? ValueOf(Exception e) => Values.TryGetValue(e, out var v) ? v : null;

    public static XsltDynamicException Raise(QName code, string message)
    {
        var e = new XsltDynamicException(code.Local, message);
        if (code.Namespace != ErrNamespace) Namespaces.Add(e, code.Namespace);
        return e;
    }

    /// <summary>The expanded code of an error: the local name the exception carries and its namespace.</summary>
    public static QName CodeOf(XPathErrorException e)
    {
        // A code raised with a namespace of its own (fn:error(QName('urn:app', 'E01'))) carries it in ErrorName. Otherwise a code of the shape of
        // the standard ones (XPTY0004, FORG0001, XTDE0030 ...) is taken to be in the errors namespace, any other one in no namespace.
        string ns = Namespaces.TryGetValue(e, out var registered) ? registered
            : e.ErrorName is { } named && named.Local == e.ErrorCode && named.Namespace != ErrNamespace ? named.Namespace
            : StandardCode.IsMatch(e.ErrorCode) ? ErrNamespace : "";
        return new(ns, e.ErrorCode, ns == ErrNamespace ? "err" : "");
    }

    private static readonly System.Text.RegularExpressions.Regex StandardCode = new("^[A-Z]{4}[0-9]{4}$");

    /// <summary>The message of an error without the leading "CODE: " the exception types add.</summary>
    public static string DescriptionOf(XPathErrorException e)
    {
        string m = e.Message, prefix = e.ErrorCode + ": ";
        return m.StartsWith(prefix, StringComparison.Ordinal) ? m[prefix.Length..] : m;
    }
}

/// <summary>
/// <c>xsl:message</c>: the message is the sequence formed by <c>select</c> and the content; <c>terminate</c> (a boolean value template in XSLT 3.0)
/// ends the run with the error <c>error-code</c> (default XTMM9000). In XSLT 3.0 content that cannot be serialized (a free-standing attribute) is reported as text.
/// </summary>
internal sealed class MessageInstruction(XPathExpression? select, SequenceConstructor body, Avt? terminate, Avt? errorCode, IReadOnlyDictionary<string, string> inScope, bool v30) : Instruction
{
    public static Instruction Compile(CompileContext cc, XElement el, Scope scope) =>
        new MessageInstruction(cc.OptionalXPath(el, "select", scope), cc.Body(el, scope), cc.OptionalAvt(el, "terminate", scope),
            cc.OptionalAvt(el, "error-code", scope), scope.Ns.Namespaces, cc.Options.ProcessorVersion == XsltProcessorVersion.Xslt30);

    public override void Execute(ExecContext ctx, IResultSink output)
    {
        var tree = new TreeSink();
        IResultSink sink = v30 ? new LenientSink(tree) : tree;
        try
        {
            if (select != null) foreach (var item in select.Evaluate(ctx.Dc)) sink.Item(item);
            body.Execute(ctx, sink);
        }
        catch (XPathErrorException e) when (v30 && terminate == null && e.ErrorCode != "XTDE1480")   // XTDE1480 (xsl:result-document in a temporary output state) is a misuse, not a failure to evaluate the content
        {
            // XSLT 3.0: a dynamic error in the content of a message that does not terminate must not fail the transformation (the content is lost).
            ctx.Run.Message("Error evaluating the content of xsl:message: " + ErrorCodes.DescriptionOf(e));
            return;
        }
        var content = tree.Complete().Root;
        string text = content.StringValue;
        ctx.Run.Message(text, content);
        if (terminate != null && Terminates(ctx))
        {
            var code = errorCode == null ? new QName(ErrorCodes.ErrNamespace, "XTMM9000") : ResolveCode(errorCode.Evaluate(ctx));
            var error = ErrorCodes.Raise(code, text);
            ErrorCodes.SetValue(error, content);
            throw error;
        }
    }

    /// <summary>XSLT 3.0: a message whose content cannot be serialized does not fail the transformation; a free-standing attribute or namespace becomes its string value as text.</summary>
    internal sealed class LenientSink(IResultSink inner) : IResultSink
    {
        private int _depth;

        public void StartElement(QName name) { _depth++; inner.StartElement(name); }
        public void EndElement() { _depth--; inner.EndElement(); }
        public void Attribute(QName name, string value) { if (_depth == 0) inner.Text(value); else inner.Attribute(name, value); }
        public void Namespace(string prefix, string uri) { if (_depth == 0) inner.Text(uri); else inner.Namespace(prefix, uri); }
        public void NoInheritNamespaces() => inner.NoInheritNamespaces();
        public void Text(string value) => inner.Text(value);
        public void RawText(string value) => inner.Text(value);
        public void Comment(string value) => inner.Comment(value);
        public void ProcessingInstruction(string target, string data) => inner.ProcessingInstruction(target, data);

        public void Item(IItem item)
        {
            if (_depth == 0 && item is INode { Kind: NodeKind.Attribute or NodeKind.Namespace } n) inner.Text(n.StringValue);
            else if (_depth == 0 && item is XdmFunctionItem) inner.Text(Xslt.XPath.Serialization31.Serializer31.Serialize(Seq.Of(item), new Xslt.XPath.Serialization31.SerializationParameters { Method = "adaptive" }));
            else inner.Item(item);
        }
    }

    private bool Terminates(ExecContext ctx)
    {
        string v = terminate!.Evaluate(ctx).Trim();
        return v switch
        {
            "yes" => true,
            "no" => false,
            "true" or "1" when v30 => true,
            "false" or "0" when v30 => false,
            _ => throw new XsltDynamicException("XTDE0030", $"The value '{v}' is not one of the permitted values (yes, no)"),
        };
    }

    /// <summary>
    /// An EQName (<c>Q{uri}local</c>) or lexical QName, an unprefixed name being in no namespace; a value that is not a valid name
    /// (or uses an unbound prefix) is replaced by the default code XTMM9000.
    /// </summary>
    private QName ResolveCode(string lexical)
    {
        var fallback = new QName(ErrorCodes.ErrNamespace, "XTMM9000");
        string s = lexical.Trim();
        if (s.StartsWith("Q{", StringComparison.Ordinal))
        {
            int close = s.IndexOf('}');
            string local = close > 0 ? s[(close + 1)..] : "";
            return close > 0 && XsltNs.IsNCName(local) ? new QName(s[2..close], local) : fallback;
        }
        int colon = s.IndexOf(':');
        if (colon < 0) return XsltNs.IsNCName(s) ? new QName("", s) : fallback;
        string prefix = s[..colon], rest = s[(colon + 1)..];
        if (!XsltNs.IsNCName(prefix) || !XsltNs.IsNCName(rest) || !inScope.TryGetValue(prefix, out var uri)) return fallback;
        return new QName(uri, rest, prefix);
    }
}
