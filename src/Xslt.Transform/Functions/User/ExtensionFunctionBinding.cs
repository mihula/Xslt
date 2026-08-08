using Xslt.XPath.Extensions;
using Xslt.XPath.Functions;
using Xslt.XPath.Xdm;

namespace Xslt.Transform.Functions.User;

/// <summary>
/// EX3: binds a host <see cref="ExtensionFunctionSet"/> into the two libraries of a compilation. The run-time library gets every function with
/// its signature (so call, <c>function-available</c>, <c>function-lookup</c> and function items see it); the <c>use-when</c> library gets
/// them too so that <c>function-available</c> answers true, but a function that is not usable at compile time (not deterministic, uses the
/// focus, or switched off) raises XEXT0003 when it is called there.
/// </summary>
internal static class ExtensionFunctionBinding
{
    public static void Bind(ExtensionFunctionSet set, FunctionLibrary functions, FunctionLibrary staticFunctions)
    {
        set.RegisterInto(functions);
        set.RegisterInto(staticFunctions);
        foreach (var f in set.Functions)
        {
            if (f.AvailableInUseWhen) continue;
            var name = f.DisplayName;
            staticFunctions.Register(f.Name, f.MinArity, f.MaxArity, (_, _) =>
                throw new XPathException(ExtensionErrorCodes.Denied, $"The extension function {name} cannot be called in use-when or a static expression (it is not marked deterministic, or it uses the focus)"));
        }
    }
}
