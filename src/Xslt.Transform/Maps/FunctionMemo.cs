using System.Runtime.CompilerServices;
using System.Xml.Linq;
using Xslt.Transform.Compilation;
using Xslt.Transform.Functions.User;
using Xslt.Transform.Runtime;
using Xslt.XPath.Xdm;

namespace Xslt.Transform.Maps;

/// <summary>
/// Work package S4: <c>xsl:function cache="yes"</c> and <c>new-each-time="no"</c> (XSLT 3.0 section 10.3.4): the function returns the stored result
/// for arguments it has seen before in the same transformation. Atomic arguments are equal when type and string value are; nodes when they are
/// the same node; any other item by identity. The table belongs to the transformation (<see cref="RunState"/>), not to the stylesheet.
/// </summary>
internal static class FunctionMemo
{
    private sealed class Table : Dictionary<int, List<(ISequence[] Args, ISequence Result)>> { }

    private static readonly ConditionalWeakTable<RunState, Dictionary<UserFunction, Table>> Tables = new();

    public static bool IsRequested(CompileContext cc, XElement el)
    {
        if (cc.Options.ProcessorVersion != XsltProcessorVersion.Xslt30) return false;
        string? cache = el.Attribute("cache")?.Value.Trim();
        string? nit = el.Attribute("new-each-time")?.Value.Trim();
        return cache is "yes" or "true" or "1" || nit is "no" or "false" or "0";
    }

    public static ISequence Call(UserFunction function, RunState run, ISequence[] args, Func<ISequence> compute)
    {
        Table table;
        lock (Tables)
        {
            var perRun = Tables.GetOrCreateValue(run);
            if (!perRun.TryGetValue(function, out table!)) perRun[function] = table = new Table();
        }
        int hash = Hash(args);
        lock (table)
        {
            if (table.TryGetValue(hash, out var bucket))
                foreach (var (a, r) in bucket)
                    if (Same(a, args)) return r;
        }
        var result = compute();
        lock (table)
        {
            if (!table.TryGetValue(hash, out var bucket)) table[hash] = bucket = [];
            bucket.Add((args, result));
        }
        return result;
    }

    private static int Hash(ISequence[] args)
    {
        var h = new HashCode();
        foreach (var s in args)
        {
            h.Add(s.Count);
            foreach (var item in s)
            {
                if (item is IAtomicValue a) h.Add(a.StringValue);
                else if (item is INode n) h.Add((int)n.Kind);
            }
        }
        return h.ToHashCode();
    }

    private static bool Same(ISequence[] a, ISequence[] b)
    {
        for (int i = 0; i < a.Length; i++)
        {
            if (a[i].Count != b[i].Count) return false;
            for (int j = 0; j < a[i].Count; j++)
            {
                var x = a[i][j]; var y = b[i][j];
                if (x is XsQName qx) { if (y is not XsQName qy || !qx.Value.Equals(qy.Value)) return false; }
                else if (x is IAtomicValue ax) { if (y is not IAtomicValue ay || !ax.Type.Equals(ay.Type) || ax.StringValue != ay.StringValue) return false; }
                else if (x is INode nx) { if (y is not INode ny || !nx.IsSameNode(ny)) return false; }
                else if (!ReferenceEquals(x, y)) return false;
            }
        }
        return true;
    }
}
