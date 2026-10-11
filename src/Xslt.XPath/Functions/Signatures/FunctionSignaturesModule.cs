using Xslt.XPath.Evaluation;
using Xslt.XPath.Xdm;

namespace Xslt.XPath.Functions.Signatures;

/// <summary>
/// Work package X4: the full built-in function signature table (XPath and XQuery Functions and Operators 3.1) registered with
/// <see cref="FunctionLibrary.RegisterSignature"/>, so that <c>f#n</c>, <c>fn:function-lookup</c> and <c>instance of function(...)</c> see
/// real parameter and result types for every library function. The table also covers the <c>xs:</c> constructor functions.
/// A signature for a function the library does not (yet) contain is harmless: signatures are only consulted for existing functions.
/// </summary>
internal sealed class FunctionSignaturesModule : IFunctionModule
{
    private static readonly Lazy<IReadOnlyList<(QName Name, int Arity, FunctionSignature Signature)>> Table = new(Build);

    /// <summary>Every (name, arity, signature) of the table.</summary>
    internal static IReadOnlyList<(QName Name, int Arity, FunctionSignature Signature)> All => Table.Value;

    public void Register(FunctionRegistry registry)
    {
        foreach (var (name, arity, sig) in Table.Value)
            registry.RegisterSignature(name, arity, sig, XPathLanguageVersion.XPath20);
    }

    private static IReadOnlyList<(QName Name, int Arity, FunctionSignature Signature)> Build()
    {
        var list = new List<(QName Name, int Arity, FunctionSignature Signature)>();
        foreach (var text in new[] { SignatureData.Fn, SignatureData.Math, SignatureData.Map, SignatureData.Array })
        {
            foreach (var raw in text.Split('\n'))
            {
                string line = raw.Trim();
                if (line.Length == 0) continue;
                int colon = line.IndexOf(": ", StringComparison.Ordinal);
                if (colon < 0) colon = line.IndexOf(":-", StringComparison.Ordinal);
                var name = SignatureParser.Name(line[..colon]);
                foreach (var (arity, sig) in SignatureParser.Signatures(line[(colon + 1)..]))
                    list.Add((name, arity, sig));
            }
        }

        // fn:concat takes two or more arguments.
        var any = SignatureParser.Type("xs:anyAtomicType?");
        var str = SignatureParser.Type("xs:string");
        for (int n = 2; n <= 100; n++)
            list.Add((new QName(SignatureParser.Fn, "concat"), n, new FunctionSignature(Enumerable.Repeat(any, n).ToArray(), str)));

        // Constructor functions xs:T($arg as xs:anyAtomicType?) as xs:T?.
        foreach (var t in SignatureData.ConstructorTypes)
        {
            var q = new QName(SignatureParser.Xs, t);
            list.Add((q, 1, new FunctionSignature([any], new Ast.SequenceType(q, null, '?'))));
        }
        foreach (var (listType, itemType) in new[] { ("NMTOKENS", "NMTOKEN"), ("IDREFS", "IDREF"), ("ENTITIES", "ENTITY") })
            list.Add((new QName(SignatureParser.Xs, listType), 1,
                new FunctionSignature([any], new Ast.SequenceType(new QName(SignatureParser.Xs, itemType), null, '*'))));
        return list;
    }
}
