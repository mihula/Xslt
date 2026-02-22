using Xslt.Transform.Runtime;
using Xslt.XPath.Functions;
using Xslt.XPath.Xdm;

namespace Xslt.Transform.Functions;

/// <summary>
/// The XSLT-defined functions that are plugged into the XPath function library of every stylesheet expression
/// (through <c>StaticContext.Builder.Functions</c>). Append-only: later packages add their registration lines at the end of
/// <see cref="Register"/>.
/// </summary>
internal static class XsltFunctions
{
    public static FunctionLibrary CreateLibrary()
    {
        var library = FunctionLibrary.Default.Clone();
        Register(library, runtimeFunctions: true);
        return library;
    }

    /// <summary>The library of <c>use-when</c> expressions: without the functions that need a running transformation (document, generate-id, unparsed-text, ...).</summary>
    public static FunctionLibrary CreateStaticLibrary()
    {
        var library = FunctionLibrary.Default.Clone();
        Register(library, runtimeFunctions: false);
        return library;
    }

    private static void Register(FunctionLibrary l, bool runtimeFunctions)
    {
        l.RegisterFn("current", 0, 0, static (c, _) => Current(c));
        if (runtimeFunctions) Defined.XsltFunctionSet.Register(l);
        Grouping.GroupFunctions.Register(l);   // WP-B3
        Keys.KeyFunction.Register(l);          // WP-B3
        Sorting.CollationFunctions.Register(l);   // WP-B3: collation arguments beyond codepoint
        Serialization.OutputFunctions.Register(l);   // WP-B6: current-output-uri()
    }

    /// <summary>fn:current(): the item that was the context item at the start of the innermost instruction that sets the focus.</summary>
    private static ISequence Current(Xslt.XPath.Evaluation.DynamicContext c)
    {
        if (!c.TryGetVariable(CurrentHolder.VariableName, out var holder) || holder.Count == 0)
            throw new XPathException("XTDE1360", "current() was called but there is no current item");
        return holder[0];
    }
}
