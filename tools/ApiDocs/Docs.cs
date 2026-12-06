using System.Reflection;
using System.Xml.Linq;

namespace ApiDocs;

/// <summary>The documentation comment of one member, resolved: its own elements plus what &lt;inheritdoc/&gt; contributes.</summary>
internal sealed class DocInfo
{
    public XElement? Summary, Remarks, Returns, Value;
    public List<XElement> Examples = new();
    public Dictionary<string, XElement> Params = new(StringComparer.Ordinal);
    public Dictionary<string, XElement> TypeParams = new(StringComparer.Ordinal);
    public List<XElement> Exceptions = new();
    /// <summary>The documented source of an inherited comment that could not be loaded (a member of a framework type), for a one-line note.</summary>
    public string? InheritedFromExternal;

    static bool Blank(XElement? e) => e == null || e.Value.Trim().Length == 0 && !e.Descendants().Any();

    public bool IsEmpty => Blank(Summary) && Blank(Remarks) && Blank(Returns) && Blank(Value) && Examples.Count == 0 && Params.Count == 0 && TypeParams.Count == 0 && Exceptions.Count == 0;
}

/// <summary>Loads the XML documentation files of the assemblies and answers the comment of a reflected member.</summary>
internal sealed class DocSet
{
    readonly Dictionary<string, XElement> members = new(StringComparer.Ordinal);
    readonly Dictionary<string, MemberInfo> byId = new(StringComparer.Ordinal);
    readonly Dictionary<string, DocInfo> cache = new(StringComparer.Ordinal);
    readonly HashSet<string> active = new(StringComparer.Ordinal);

    const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;

    public DocSet(IEnumerable<Assembly> assemblies, Func<Assembly, string> xmlPath)
    {
        foreach (var asm in assemblies)
        {
            string path = xmlPath(asm);
            if (!File.Exists(path)) throw new FileNotFoundException("XML documentation file not found (build the projects with GenerateDocumentationFile): " + path);
            var doc = XDocument.Load(path, LoadOptions.PreserveWhitespace);
            foreach (var m in doc.Descendants("member"))
            {
                string? name = (string?)m.Attribute("name");
                if (name != null) members[name] = m;
            }
            foreach (var t in asm.GetTypes())
            {
                Index(t);
                foreach (var m in t.GetMembers(All))
                {
                    if (m is Type) continue;
                    Index(m);
                }
            }
        }
    }

    void Index(MemberInfo m)
    {
        try { byId.TryAdd(Ids.Of(m), m); } catch (NotSupportedException) { }
    }

    public XElement? Raw(string id) => members.TryGetValue(id, out var e) ? e : null;

    public DocInfo Get(MemberInfo m)
    {
        string id = Ids.Of(m);
        if (cache.TryGetValue(id, out var c)) return c;
        if (!active.Add(id)) return new DocInfo();
        try
        {
            var info = Build(m, id);
            cache[id] = info;
            return info;
        }
        finally { active.Remove(id); }
    }

    DocInfo Build(MemberInfo m, string id)
    {
        var info = new DocInfo();
        var el = Raw(id);
        if (el != null) Fill(info, el);
        var inh = el?.Elements("inheritdoc").FirstOrDefault();
        if (inh != null)
        {
            string? cref = (string?)inh.Attribute("cref");
            if (cref != null)
            {
                if (byId.TryGetValue(cref, out var target)) Merge(info, Get(target));
            }
            else
            {
                bool external = true;
                foreach (var cand in Candidates(m))
                {
                    if (!byId.ContainsKey(Ids.Of(cand))) continue;
                    var src = Get(cand);
                    if (!src.IsEmpty) { Merge(info, src); external = false; break; }
                }
                if (external && info.Summary == null) info.InheritedFromExternal = ExternalSource(m);
            }
        }
        if (m is PropertyInfo p && info.Summary == null && m.DeclaringType != null && Signatures.IsRecord(m.DeclaringType))
        {
            var td = Get(m.DeclaringType);
            if (td.Params.TryGetValue(p.Name, out var pe)) info.Summary = pe;
        }
        if (m is ConstructorInfo && info.Params.Count == 0 && m.DeclaringType != null && Signatures.IsRecord(m.DeclaringType))
        {
            foreach (var kv in Get(m.DeclaringType).Params) info.Params[kv.Key] = kv.Value;
        }
        return info;
    }

    static void Fill(DocInfo d, XElement el)
    {
        d.Summary = el.Element("summary");
        d.Remarks = el.Element("remarks");
        d.Returns = el.Element("returns");
        d.Value = el.Element("value");
        d.Examples.AddRange(el.Elements("example"));
        foreach (var p in el.Elements("param")) if ((string?)p.Attribute("name") is { } n) d.Params[n] = p;
        foreach (var p in el.Elements("typeparam")) if ((string?)p.Attribute("name") is { } n) d.TypeParams[n] = p;
        d.Exceptions.AddRange(el.Elements("exception"));
    }

    static void Merge(DocInfo d, DocInfo src)
    {
        d.Summary ??= src.Summary;
        d.Remarks ??= src.Remarks;
        d.Returns ??= src.Returns;
        d.Value ??= src.Value;
        if (d.Examples.Count == 0) d.Examples.AddRange(src.Examples);
        foreach (var kv in src.Params) d.Params.TryAdd(kv.Key, kv.Value);
        foreach (var kv in src.TypeParams) d.TypeParams.TryAdd(kv.Key, kv.Value);
        if (d.Exceptions.Count == 0) d.Exceptions.AddRange(src.Exceptions);
    }

    static string? ExternalSource(MemberInfo m)
    {
        if (m is MethodInfo mi)
        {
            var bd = mi.GetBaseDefinition();
            if (bd != mi && bd.DeclaringType != null) return Signatures.TypeName(bd.DeclaringType) + "." + bd.Name;
            foreach (var i in mi.DeclaringType!.GetInterfaces())
            {
                if (mi.DeclaringType.IsInterface) break;
                var map = mi.DeclaringType.GetInterfaceMap(i);
                int ix = Array.FindIndex(map.TargetMethods, t => t == mi);
                if (ix >= 0) return Signatures.TypeName(i) + "." + map.InterfaceMethods[ix].Name;
            }
        }
        return null;
    }

    /// <summary>The members an &lt;inheritdoc/&gt; without cref takes its comment from: the overridden member, then the interface members it implements.</summary>
    IEnumerable<MemberInfo> Candidates(MemberInfo m)
    {
        switch (m)
        {
            case Type t:
                if (t.BaseType != null) yield return Def(t.BaseType);
                foreach (var i in t.GetInterfaces()) yield return Def(i);
                break;
            case MethodInfo mi:
                foreach (var c in MethodCandidates(mi)) yield return c;
                break;
            case PropertyInfo p:
                foreach (var acc in new[] { p.GetMethod, p.SetMethod })
                {
                    if (acc == null) continue;
                    foreach (var c in MethodCandidates(acc))
                    {
                        var dt = c.DeclaringType!;
                        if (dt.IsConstructedGenericType) dt = dt.GetGenericTypeDefinition();
                        var prop = dt.GetProperties(All | BindingFlags.FlattenHierarchy).FirstOrDefault(x => x.GetMethod?.MetadataToken == c.MetadataToken || x.SetMethod?.MetadataToken == c.MetadataToken);
                        if (prop != null) yield return prop;
                    }
                    break;
                }
                break;
        }
    }

    static Type Def(Type t) => t.IsConstructedGenericType ? t.GetGenericTypeDefinition() : t;

    static IEnumerable<MethodInfo> MethodCandidates(MethodInfo mi)
    {
        var bd = mi.GetBaseDefinition();
        if (bd != mi) yield return Origin(bd);
        var dt = mi.DeclaringType!;
        if (dt.IsInterface) yield break;
        foreach (var i in dt.GetInterfaces())
        {
            var map = dt.GetInterfaceMap(i);
            int ix = Array.FindIndex(map.TargetMethods, t => t == mi);
            if (ix >= 0) yield return Origin(map.InterfaceMethods[ix]);
        }
    }

    static MethodInfo Origin(MethodInfo m)
    {
        var dt = m.DeclaringType!;
        if (!dt.IsConstructedGenericType) return m;
        var def = dt.GetGenericTypeDefinition();
        return def.GetMethods(All).First(x => x.MetadataToken == m.MetadataToken);
    }
}
