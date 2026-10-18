using Xslt.Transform.Compilation;
using Xslt.Transform.Runtime;
using Xslt.XPath.Evaluation;
using Xslt.XPath.Functions;
using Xslt.XPath.Xdm;

namespace Xslt.Transform.Functions.User;

internal static partial class UserFunctions
{
    /// <summary>
    /// S9b: <c>function-lookup</c> finds the function as the package that contains the call sees it: code of a package whose function was overridden
    /// by a using package keeps finding the original (XSLT 3.0 section 3.5), only code of the overriding package finds the override.
    /// </summary>
    private static void RegisterLookup(CompileContext cc, QName name, int arity, FunctionSlot slot) =>
        cc.Functions.RegisterLookupOverride(name, arity, dc =>
        {
            var fn = slot.Winner!;
            if (slot.Overridden is { } original && dc.TryGetVariable(RunHolder.VariableName, out var h) && h is RunHolder holder)
            {
                var run = holder.Run;
                var owner = fn.Owner;
                bool inOverridingPackage = owner == null || run.PackageRuntimes == null || ReferenceEquals(run.PackageRuntimes[owner.Index].GlobalContext, run.GlobalContext);
                if (!inOverridingPackage) fn = original;
            }
            if (fn.DeclaredAbstract) return null;   // the overridden abstract function has no implementation to find
            var chosen = fn;
            return (c, args) =>
            {
                if (!c.TryGetVariable(RunHolder.VariableName, out var hh) || hh is not RunHolder rh)
                    throw new XsltDynamicException("XTDE0000", "A stylesheet function was called outside a transformation");
                return chosen.Call(rh.Run, args);
            };
        });
}
