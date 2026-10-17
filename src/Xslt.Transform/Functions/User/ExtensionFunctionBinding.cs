using Xslt.XPath.Extensions;
using Xslt.XPath.Functions;
using Xslt.XPath.Security;
using Xslt.XPath.Xdm;
using Xslt.XPath;

namespace Xslt.Transform.Functions.User;

/// <summary>
/// EX3: binds a host <see cref="ExtensionFunctionSet"/> into the two libraries of a compilation. The run-time library gets every function with
/// its signature (so call, <c>function-available</c>, <c>function-lookup</c> and function items see it); the <c>use-when</c> library gets
/// them too so that <c>function-available</c> answers true, but a function that is not usable at compile time (not deterministic, uses the
/// focus, or switched off) raises XEXT0003 when it is called there. EX4: run-time registrations go through <see cref="Wrap"/> (cancellation check,
/// call timeout, trust flag), and <see cref="RegisterVisible"/> gives <c>xsl:evaluate</c> the functions flagged visible to dynamic code.
/// </summary>
internal static class ExtensionFunctionBinding
{
    public static void Bind(ExtensionFunctionSet set, FunctionLibrary functions, FunctionLibrary staticFunctions)
    {
        foreach (var f in set.Functions) Register(functions, f);
        set.RegisterInto(staticFunctions);
        foreach (var f in set.Functions)
        {
            if (f.AvailableInUseWhen) continue;
            var name = f.DisplayName;
            staticFunctions.Register(f.Name, f.MinArity, f.MaxArity, (_, _) =>
                throw new XPathDynamicException(ExtensionErrorCodes.Denied, $"The extension function {name} cannot be called in use-when or a static expression (it is not marked deterministic, or it uses the focus)"));
        }
    }

    /// <summary>
    /// EX4: registers into the library of <c>xsl:evaluate</c> exactly the functions flagged <c>VisibleInDynamicEvaluation</c> (an untrusted string must not
    /// reach a function the host did not mark). A name that a stylesheet function owns (and that does not defer to the host) is left to that function.
    /// </summary>
    public static void RegisterVisible(ExtensionFunctionSet set, FunctionLibrary library, Dictionary<(QName Name, int Arity), FunctionSlot> userFunctions)
    {
        foreach (var f in set.Functions)
        {
            if (!f.VisibleInDynamicEvaluation) continue;
            if (userFunctions.Any(u => u.Key.Name == f.Name && f.Covers(u.Key.Arity) && !u.Value.HostWins)) continue;
            Register(library, f);
        }
    }

    private static void Register(FunctionLibrary library, ExtensionFunctionDescriptor f)
    {
        library.Register(f.Name, f.MinArity, f.MaxArity, Wrap(f));
        if (f.Signature != null) library.RegisterSignature(f.Name, f.MinArity, f.Signature);
    }

    /// <summary>
    /// EX4: the run-time entry of a host function. Outside a transformation (no host object) it is the function itself. In one it first checks the budget
    /// (cancellation and wall clock, XSEC0004/XSEC0003), then calls; a function with a call timeout or the trusted flag gets a one-call variable that
    /// <see cref="ExtensionContext"/> reads, and a cooperative cancellation caused only by the call timeout becomes XSEC0003.
    /// </summary>
    private static XPathFunction Wrap(ExtensionFunctionDescriptor f)
    {
        var call = f.Function;
        var timeout = f.CallTimeout;
        bool trusted = f.Trusted;
        string display = f.DisplayName;
        return (dc, args) =>
        {
            if (!dc.TryGetVariable(ExtensionRunHost.VariableName, out var h) || h is not ExtensionRunHost host) return call(dc, args);
            host.Budget?.Poll();
            if (timeout == null && !trusted) return call(dc, args);
            if (timeout == null) return call(dc.WithVariable(ExtensionCallState.VariableName, new ExtensionCallState(host.Token, true)), args);
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(host.Token);
            cts.CancelAfter(timeout.Value);
            try { return call(dc.WithVariable(ExtensionCallState.VariableName, new ExtensionCallState(cts.Token, trusted)), args); }
            catch (OperationCanceledException) when (cts.IsCancellationRequested && !host.Token.IsCancellationRequested)
            {
                throw SecurityPolicyException.BudgetExhausted($"The extension function {display} exceeded its call timeout of {timeout.Value.TotalSeconds:0.###} s");
            }
        };
    }
}
