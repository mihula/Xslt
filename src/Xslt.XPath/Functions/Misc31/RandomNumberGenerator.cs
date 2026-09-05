using Xslt.XPath.Evaluation;
using Xslt.XPath.Functions.Signatures;
using Xslt.XPath.Xdm;

namespace Xslt.XPath.Functions.Misc31;

/// <summary>
/// fn:random-number-generator (F&amp;O 3.1 section 17.3). The generator is a pure function of its seed: the result map holds a number in
/// [0,1), <c>next</c> (the generator that follows) and <c>permute</c> (a deterministic shuffle). Without a seed the seed comes from the current
/// dateTime, which is stable within one execution scope, so two calls in one query agree (the spec requires this).
/// </summary>
internal static class RandomNumberGenerator
{
    private static readonly FunctionSignature NextSignature = new([], SignatureParser.Type("map(xs:string, item())"));
    private static readonly FunctionSignature PermuteSignature = new([SignatureParser.Type("item()*")], SignatureParser.Type("item()*"));

    public static ISequence Run(DynamicContext c, ISequence[] a)
    {
        ulong seed;
        if (a.Length == 0 || a[0].Count == 0) seed = Mix((ulong)c.CurrentDateTime.UtcTicks);
        else
        {
            var atom = Atomics.AtomizeItem(a[0][0]);
            seed = 14695981039346656037UL;
            foreach (char ch in atom.StringValue) seed = (seed ^ ch) * 1099511628211UL;
            seed = Mix(seed);
        }
        return Generator(seed);
    }

    private static XdmMap Generator(ulong seed)
    {
        ulong s1 = Mix(seed + 0x9E3779B97F4A7C15UL);
        double number = (s1 >> 11) * (1.0 / (1UL << 53));
        var b = new XdmMap.Builder();
        b.Set(XsString.Of("number"), new XsDouble(number));
        b.Set(XsString.Of("next"), new NativeFunctionItem(NextSignature, (_, _) => Generator(s1)));
        b.Set(XsString.Of("permute"), new NativeFunctionItem(PermuteSignature, (args, _) => Permute(args[0], s1 ^ 0xD1B54A32D192ED03UL)));
        return b.ToMap();
    }

    private static ISequence Permute(ISequence input, ulong state)
    {
        int n = input.Count;
        if (n <= 1) return input;
        var items = new IItem[n];
        for (int i = 0; i < n; i++) items[i] = input[i];
        for (int i = n - 1; i > 0; i--)
        {
            state = Mix(state + 0x9E3779B97F4A7C15UL);
            int j = (int)(state % (ulong)(i + 1));
            (items[i], items[j]) = (items[j], items[i]);
        }
        return Seq.Of(items);
    }

    /// <summary>SplitMix64 finalizer.</summary>
    private static ulong Mix(ulong z)
    {
        z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
        z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
        return z ^ (z >> 31);
    }

    private sealed class NativeFunctionItem(FunctionSignature signature, Func<ISequence[], DynamicContext, ISequence> body) : XdmFunctionItem
    {
        public override int Arity => signature.ParamTypes.Length;
        internal override FunctionSignature Signature => signature;
        public override ISequence Invoke(ReadOnlySpan<ISequence> args, DynamicContext ctx) => body(args.ToArray(), ctx);
    }
}
