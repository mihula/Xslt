using System.Runtime.ExceptionServices;
using Xslt.XPath;
using Xslt.XPath.Ast;
using Xslt.XPath.Evaluation;
using Xslt.XPath.Xdm;

namespace Xslt.XPath.Extensions.Invoker;

/// <summary>State shared by the functions of one set (immutable).</summary>
internal sealed class ExtensionRuntime(IServiceProvider? services, ExtensionExceptionDetail detail)
{
    public IServiceProvider? Services { get; } = services;
    public ExtensionExceptionDetail Detail { get; } = detail;
}

/// <summary>
/// The <see cref="Functions.XPathFunction"/> registered in the library for one extension function: creates the <see cref="ExtensionContext"/>
/// when declared, calls the (lazily built) invoker, checks a declared result type and maps host exceptions to XEXT0001.
/// </summary>
internal sealed class ExtensionFunctionAdapter
{
    private readonly QName _name;
    private readonly string _display;
    private readonly bool _usesContext;
    private readonly Lazy<InvokerDelegate> _invoker;
    private readonly SequenceType? _resultCheck;
    private readonly ExtensionRuntime _runtime;

    public ExtensionFunctionAdapter(QName name, string display, bool usesContext, Func<InvokerDelegate> invokerFactory, SequenceType? resultCheck, ExtensionRuntime runtime)
    {
        _name = name; _display = display; _usesContext = usesContext; _resultCheck = resultCheck; _runtime = runtime;
        _invoker = new Lazy<InvokerDelegate>(invokerFactory, LazyThreadSafetyMode.ExecutionAndPublication);
    }

    /// <summary>Builds the invoker now (the expression tree compile otherwise happens on the first call).</summary>
    public void Warmup() => _ = _invoker.Value;

    public ISequence Invoke(DynamicContext c, ISequence[] args)
    {
        try
        {
            var ec = _usesContext ? new ExtensionContext(c, _name, _runtime.Services) : null;
            var result = _invoker.Value(c, ec, args);
            return _resultCheck == null ? result : Coercion.Coerce(result, _resultCheck, c, $"result of extension function {_display}");
        }
        catch (XPathErrorException) { throw; }
        catch (Exception e) when (e is not (OperationCanceledException or OutOfMemoryException))
        {
            throw Map(e);
        }
    }

    private XPathDynamicException Map(Exception e)
    {
        string text = _runtime.Detail switch
        {
            ExtensionExceptionDetail.TypeAndMessage => $"Extension function {_display} failed: {e.GetType().Name}: {e.Message}",
            ExtensionExceptionDetail.Full => $"Extension function {_display} failed: {e}",
            _ => $"Extension function {_display} failed: {e.GetType().Name}",
        };
        return new XPathDynamicException(ExtensionErrorCodes.HostFailure, text, e);
    }
}
