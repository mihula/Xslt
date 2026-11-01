using Xslt.XPath.Evaluation;
using Xslt.XPath.Functions.FunctionItems;
using Xslt.XPath.Functions.Formatting;
using Xslt.XPath.Functions.HigherOrder;
using Xslt.XPath.Functions.Json;
using Xslt.XPath.Functions.Maps;
using Xslt.XPath.Functions.Mathematics;
using Xslt.XPath.Functions.Misc31;
using Xslt.XPath.Functions.Signatures;
using Xslt.XPath.Xdm;

namespace Xslt.XPath.Functions;

/// <summary>
/// A group of library functions registered together. Each function area (see docs/xpath-support.md) fills its own module
/// (a file in its own directory); no package edits this list.
/// </summary>
internal interface IFunctionModule
{
    void Register(FunctionRegistry registry);
}

/// <summary>
/// Registration target handed to modules: forwards to a <see cref="FunctionLibrary"/> being built for
/// <see cref="Version"/>, skipping every function whose minimum version is higher.
/// </summary>
internal sealed class FunctionRegistry(FunctionLibrary library, XPathLanguageVersion version)
{
    /// <summary>The library under construction.</summary>
    public FunctionLibrary Library { get; } = library;
    /// <summary>The language version the library is built for.</summary>
    public XPathLanguageVersion Version { get; } = version;

    /// <summary>Registers a function for arities minArgs..maxArgs (maxArgs &lt; 0 = unbounded) when <paramref name="since"/> is not newer than <see cref="Version"/>.</summary>
    public FunctionRegistry Register(QName name, int minArgs, int maxArgs, XPathFunction fn, XPathLanguageVersion since = XPathLanguageVersion.XPath20)
    {
        if (since <= Version) Library.Register(name, minArgs, maxArgs, fn);
        return this;
    }

    /// <summary>Declares the signature of a function (see <see cref="FunctionLibrary.RegisterSignature"/>) when <paramref name="since"/> is not newer than <see cref="Version"/>.</summary>
    internal FunctionRegistry RegisterSignature(QName name, int arity, FunctionSignature signature, XPathLanguageVersion since = XPathLanguageVersion.XPath20)
    {
        if (since <= Version) Library.RegisterSignature(name, arity, signature);
        return this;
    }

    /// <summary>Registers an fn: function.</summary>
    public FunctionRegistry RegisterFn(string local, int minArgs, int maxArgs, XPathFunction fn, XPathLanguageVersion since = XPathLanguageVersion.XPath20) =>
        Register(new QName(FunctionLibrary.FnNamespace, local), minArgs, maxArgs, fn, since);
}

/// <summary>The one list of function modules, in registration order (later modules may shadow earlier entries).</summary>
internal static class FunctionModules
{
    /// <summary>The XPath 2.0 modules (the exact 2.0 table).</summary>
    public static IReadOnlyList<IFunctionModule> Core20 { get; } =
    [
        new Core20FunctionsModule(),
    ];

    /// <summary>Modules of the later work packages (X3 to X8). Empty stubs until a package fills them.</summary>
    public static IReadOnlyList<IFunctionModule> Additional { get; } =
    [
        new FunctionItemFunctionsModule(),   // X1: fn:function-name, fn:function-arity, fn:function-lookup
        new NumericConstructorModule(),      // X2: xs:numeric($arg)
        new MapFunctionsModule(),            // X3
        new ArrayFunctionsModule(),          // X3
        new HigherOrderFunctionsModule(),    // X4
        new FunctionSignaturesModule(),      // X4
        new MathFunctionsModule(),           // X5
        new Misc31FunctionsModule(),         // X5
        new JsonFunctionsModule(),           // X6
        new FormattingFunctionsModule(),     // X7
        new RegexFunctionsModule(),          // X8
    ];

    /// <summary>Every module: <see cref="Core20"/> followed by <see cref="Additional"/>.</summary>
    public static IReadOnlyList<IFunctionModule> All { get; } = [.. Core20, .. Additional];
}

/// <summary>The XPath 2.0 / F&amp;O 2.0 functions and xs: constructors, the exact pre-3.x table.</summary>
internal sealed class Core20FunctionsModule : IFunctionModule
{
    public void Register(FunctionRegistry r)
    {
        var l = r.Library;
        CoreFunctions.Register(l);
        StringFunctions.Register(l);
        ConstructorFunctions.Register(l);
        DateTimeFunctions.Register(l);
        QNameUriFunctions.Register(l);
    }
}
