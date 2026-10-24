using Xslt.Transform.Runtime;
using Xslt.XPath.Functions;
using Xslt.XPath.Xdm;
using Xslt.XPath;

namespace Xslt.Transform.Functions;

/// <summary>
/// The XSLT-defined functions that are plugged into the XPath function library of every stylesheet expression
/// (through <c>StaticContext.Builder.Functions</c>). Append-only: later packages add their registration lines at the end of
/// <see cref="Register"/>.
/// </summary>
internal static class XsltFunctions
{
    public static FunctionLibrary CreateLibrary(XsltProcessorVersion version = XsltProcessorVersion.Xslt20)
    {
        // XSLT 3.0 starts from the 3.1 library, so signatures registered on it later (stylesheet functions as function items, S4) are shared by every static context.
        var library = (version == XsltProcessorVersion.Xslt30 ? FunctionLibrary.Default31 : FunctionLibrary.Default).Clone();
        Register(library);
        if (version == XsltProcessorVersion.Xslt30) Register30(library);
        return library;
    }

    /// <summary>
    /// The library of <c>use-when</c> expressions (static evaluation): the core functions only, plus the availability functions that
    /// <c>StaticFunctions</c> adds. No function that needs a running transformation (current(), key(), document(), unparsed-text(), ...);
    /// XSLT 3.0 also allows generate-id() in static expressions.
    /// </summary>
    public static FunctionLibrary CreateStaticLibrary(XsltProcessorVersion version)
    {
        var library = FunctionLibrary.Default.Clone();
        if (version == XsltProcessorVersion.Xslt30)
        {
            Defined.XsltFunctionSet.RegisterGenerateId(library);
            Defined.XsltFunctionSet.RegisterStaticSystemProperties(library);
        }
        return library;
    }

    /// <summary>The functions that exist only in an XSLT 3.0 processor; one line per work package.</summary>
    private static void Register30(FunctionLibrary l)
    {
        Defined.XsltFunctionSet.RegisterS1(l);
        Defined.XsltFunctionSet.RegisterS5a(l);
        Defined.XsltFunctionSet.RegisterS5b(l);   // current-merge-group, current-merge-key
        Defined.XsltFunctionSet.RegisterS8d(l);   // unparsed-text-lines, stream-available, 2-argument unparsed-entity-*
        Maps.CopyFunctions.Register(l);   // S4: copy-of, snapshot
        Defined.XsltFunctionSet.RegisterS8e(l);   // exsl:node-set
    }

    private static void Register(FunctionLibrary l)
    {
        l.RegisterFn("current", 0, 0, static (c, _) => Current(c));
        Defined.XsltFunctionSet.Register(l);
        Grouping.GroupFunctions.Register(l);   // WP-B3
        Keys.KeyFunction.Register(l);          // WP-B3
        Serialization.OutputFunctions.Register(l);   // WP-B6: current-output-uri()
    }

    /// <summary>fn:current(): the item that was the context item at the start of the innermost instruction that sets the focus.</summary>
    private static ISequence Current(Xslt.XPath.Evaluation.DynamicContext c)
    {
        // XSLT 3.0: a dynamic call of current#0 is a dynamic error.
        if (c.InvokedThroughItem is { Local: "current" } via && via.Namespace == FunctionLibrary.FnNamespace)
            throw new XPathDynamicException("XTDE1360", "The function current() cannot be called dynamically");
        if (!c.TryGetVariable(CurrentHolder.VariableName, out var holder) || holder.Count == 0)
            throw new XPathDynamicException("XTDE1360", "current() was called but there is no current item");
        return holder[0];
    }
}
