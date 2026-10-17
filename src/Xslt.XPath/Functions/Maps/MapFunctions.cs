using Xslt.XPath.Evaluation;
using Xslt.XPath.Xdm;
using static Xslt.XPath.Functions.Maps.MapArrayHelpers;

namespace Xslt.XPath.Functions.Maps;

/// <summary>The map:* functions of F&amp;O 3.1 section 17.</summary>
internal static class MapFunctions
{
    public static void Register(FunctionRegistry r)
    {
        QName N(string local) => new(MapNamespace, local);

        r.Register(N("size"), 1, 1, static (_, a) => XsInteger.Of(MapArg(a[0], "map:size").Size), Since);
        r.Register(N("contains"), 2, 2, static (_, a) => XsBoolean.Of(MapArg(a[0], "map:contains").ContainsKey(Key(a[1], "map:contains"))), Since);
        r.Register(N("get"), 2, 2, static (_, a) => MapArg(a[0], "map:get").Get(Key(a[1], "map:get")), Since);
        r.Register(N("put"), 3, 3, static (_, a) => MapArg(a[0], "map:put").Put(Key(a[1], "map:put"), a[2]), Since);
        r.Register(N("entry"), 2, 2, static (_, a) => XdmMap.Empty.Put(Key(a[0], "map:entry"), a[1]), Since);
        r.Register(N("keys"), 1, 1, static (_, a) => Seq.Of(MapArg(a[0], "map:keys").Keys.Cast<IItem>().ToArray()), Since);
        r.Register(N("remove"), 2, 2, static (_, a) =>
        {
            var m = MapArg(a[0], "map:remove");
            foreach (var k in Keys(a[1])) m = m.Remove(k);
            return m;
        }, Since);
        r.Register(N("merge"), 1, 2, static (_, a) => Merge(a[0], a.Length > 1 ? a[1] : null), Since);
        r.Register(N("for-each"), 2, 2, static (c, a) =>
        {
            var m = MapArg(a[0], "map:for-each");
            var f = FuncArg(a[1], "map:for-each");
            var parts = new List<ISequence>();
            foreach (var e in m.Entries) parts.Add(f.Call([e.Key, e.Value], c));
            return Concat(parts);
        }, Since);
        r.Register(N("find"), 2, 2, static (_, a) =>
        {
            var key = Key(a[1], "map:find");
            var found = new List<ISequence>();
            Find(a[0], key, found);
            return XdmArray.Of(found);
        }, Since);
    }

    private static void Find(ISequence input, IAtomicValue key, List<ISequence> found)
    {
        foreach (var item in input)
        {
            if (item is XdmArray arr)
                foreach (var m in arr.Members) Find(m, key, found);
            else if (item is XdmMap map)
            {
                if (map.TryGet(key, out var v)) found.Add(v);
                foreach (var e in map.Entries) Find(e.Value, key, found);
            }
        }
    }

    private static XdmMap Merge(ISequence maps, ISequence? options)
    {
        string duplicates = "use-first";
        if (options != null)
        {
            var o = MapArg(options, "map:merge");
            if (o.TryGet(XsString.Of("duplicates"), out var d))
            {
                var atoms = Atomics.AtomizeToSequence(d);
                if (atoms.Count != 1 || atoms[0] is not (XsString or XsUntypedAtomic or XsAnyUri))
                    throw new XPathDynamicException("XPTY0004", "map:merge: the duplicates option must be an xs:string");
                duplicates = ((IAtomicValue)atoms[0]).StringValue;
            }
            if (duplicates is not ("use-first" or "use-last" or "use-any" or "combine" or "reject"))
                throw new XPathDynamicException("FOJS0005", $"map:merge: invalid duplicates option \"{duplicates}\"");
        }
        var list = new List<XdmMap>();
        foreach (var item in maps)
            list.Add(item as XdmMap ?? throw TypeErr("map:merge", "the first argument must be a sequence of maps"));
        if (list.Count == 0) return XdmMap.Empty;

        if (list.Count == 1) return list[0];

        var result = new XdmMap.Builder();
        Dictionary<IAtomicValue, List<ISequence>>? combined = duplicates == "combine" ? new(MapKeyComparer.Instance) : null;
        foreach (var m in list)
            foreach (var e in m.Entries)
            {
                if (combined != null)
                {
                    if (combined.TryGetValue(e.Key, out var parts)) parts.Add(e.Value);
                    else { combined[e.Key] = [e.Value]; result.TryAdd(e.Key, e.Value); }
                    continue;
                }
                if (result.TryAdd(e.Key, e.Value)) continue;
                if (duplicates == "reject") throw new XPathDynamicException("FOJS0003", "map:merge: duplicate key " + e.Key.StringValue);
                if (duplicates == "use-last") result.Set(e.Key, e.Value);
            }
        if (combined != null)
            foreach (var (k, parts) in combined)
                if (parts.Count > 1) result.Set(k, Concat(parts));
        return result.ToMap();
    }
}
