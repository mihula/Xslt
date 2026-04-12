using Xslt.Transform.Compilation;
using Xslt.Transform.Variables;
using Xslt.XPath.Ast;
using Xslt.XPath.Xdm;

namespace Xslt.Transform.Maps;

/// <summary>
/// Work package S4: a stylesheet function seen as a function item (<c>f#2</c>, <c>function-lookup</c>) carries the signature of its
/// declaration, so <c>instance of function(xs:long) as element(e)</c> and the coercion of the arguments of a dynamic call work.
/// </summary>
internal static class FunctionSignatures
{
    public static void Register(CompileContext cc, QName name, SeqType?[] parameterTypes, SeqType? resultType)
    {
        var ps = new SequenceType[parameterTypes.Length];
        for (int i = 0; i < ps.Length; i++) ps[i] = parameterTypes[i]?.Parsed ?? FunctionSignature.Any;
        cc.Functions.RegisterSignature(name, ps.Length, new FunctionSignature(ps, resultType?.Parsed ?? FunctionSignature.Any));
    }
}
