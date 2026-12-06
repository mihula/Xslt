using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.RegularExpressions;

namespace ApiDocs;

internal sealed class TypeEntry
{
    public required Type Type { get; init; }
    public required string Package { get; init; }
    public required string File { get; init; }
    public required string Area { get; init; }
    public List<MemberEntry> Members { get; } = new();
}

internal sealed class MemberEntry
{
    public required MemberInfo Member { get; init; }
    public required string Group { get; init; }
    public required string Heading { get; init; }
    public required string Signature { get; init; }
    public required string Anchor { get; set; }
}

/// <summary>Builds the Markdown pages (file name to content) of the public API of the four shipped assemblies.</summary>
internal sealed class Generator
{
    readonly List<TypeEntry> types = new();
    readonly Dictionary<string, Target> links = new(StringComparer.Ordinal);
    readonly DocSet docs;
    readonly Md md;

    public int MemberCount { get; private set; }
    public List<string> Weak { get; } = new();

    static readonly string[] GroupOrder = ["Constructors", "Properties", "Methods", "Operators", "Events", "Fields", "Nested types"];

    public Generator(IReadOnlyList<Assembly> assemblies, DocSet docs)
    {
        this.docs = docs;
        md = new Md(links);
        foreach (var asm in assemblies)
        {
            string package = asm.GetName().Name!;
            foreach (var t in asm.GetExportedTypes().OrderBy(t => Ids.TypeDef(t), StringComparer.Ordinal))
            {
                if (t.GetCustomAttribute<CompilerGeneratedAttribute>() != null) continue;
                types.Add(new TypeEntry { Type = t, Package = package, File = FileName(t), Area = Areas.Of(t) });
            }
        }
        types.Sort((a, b) => StringComparer.Ordinal.Compare(Ids.TypeDef(a.Type), Ids.TypeDef(b.Type)));
        foreach (var e in types)
        {
            links[Ids.TypeId(e.Type)] = new Target(e.File, null);
            CollectMembers(e);
        }
    }

    public int TypeCount => types.Count;

    public static string FileName(Type t) => Ids.TypeDef(t).Replace('`', '-') + ".md";

    // ---- member collection ----

    static bool Visible(MethodBase m) => m.IsPublic || m.IsFamily || m.IsFamilyOrAssembly;

    static bool Generated(MemberInfo m) => m.Name.Contains('<') || m.GetCustomAttribute<CompilerGeneratedAttribute>() != null;

    void CollectMembers(TypeEntry e)
    {
        var t = e.Type;
        const BindingFlags F = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;
        var list = new List<MemberEntry>();
        void Add(MemberInfo m, string group, string sig)
        {
            list.Add(new MemberEntry { Member = m, Group = group, Heading = Signatures.MemberHeading(m), Signature = sig, Anchor = "" });
        }
        if (t.IsEnum || Signatures.IsDelegate(t))
        {
            if (t.IsEnum)
                foreach (var f in t.GetFields(BindingFlags.Public | BindingFlags.Static).OrderBy(f => Convert.ToDecimal(f.GetRawConstantValue(), System.Globalization.CultureInfo.InvariantCulture)).ThenBy(f => f.Name, StringComparer.Ordinal))
                    Add(f, "Members", f.Name);
            Finish(e, list);
            return;
        }
        foreach (var c in t.GetConstructors(F))
            if (Visible(c) && !c.IsStatic && !Generated(c)) Add(c, "Constructors", Signatures.ConstructorSignature(c));
        foreach (var p in t.GetProperties(F))
        {
            var acc = new[] { p.GetMethod, p.SetMethod }.Where(a => a != null).Cast<MethodBase>().ToList();
            if (!acc.Any(Visible) || Generated(p) || p.Name.Contains('.')) continue;
            Add(p, "Properties", Signatures.PropertySignature(p));
        }
        foreach (var m in t.GetMethods(F))
        {
            if (!Visible(m) || Generated(m) || m.Name.Contains('.')) continue;
            if (m.IsSpecialName && !Signatures.IsOperator(m)) continue;
            Add(m, Signatures.IsOperator(m) ? "Operators" : "Methods", Signatures.MethodSignature(m));
        }
        foreach (var ev in t.GetEvents(F))
        {
            if (ev.AddMethod == null || !Visible(ev.AddMethod) || Generated(ev)) continue;
            Add(ev, "Events", Signatures.EventSignature(ev));
        }
        foreach (var f in t.GetFields(F))
        {
            if (!(f.IsPublic || f.IsFamily || f.IsFamilyOrAssembly) || f.IsSpecialName || Generated(f)) continue;
            Add(f, "Fields", Signatures.FieldSignature(f));
        }
        foreach (var n in t.GetNestedTypes(BindingFlags.Public).OrderBy(n => n.Name, StringComparer.Ordinal))
            Add(n, "Nested types", "");
        Finish(e, list);
    }

    static string Slug(string s)
    {
        var sb = new StringBuilder();
        foreach (char c in s.ToLowerInvariant())
        {
            if (char.IsAsciiLetterOrDigit(c)) sb.Append(c);
            else if (sb.Length > 0 && sb[^1] != '-') sb.Append('-');
        }
        return sb.ToString().Trim('-');
    }

    void Finish(TypeEntry e, List<MemberEntry> list)
    {
        // The members of an enum keep their value order.
        var sorted = e.Type.IsEnum ? list : list
            .OrderBy(m => Array.IndexOf(GroupOrder, m.Group) is var i && i < 0 ? 99 : i)
            .ThenBy(m => m.Member is MethodInfo mi && Signatures.IsOperator(mi) ? Signatures.OperatorSymbol(mi) : m.Member.Name, StringComparer.Ordinal)
            .ThenBy(m => m.Member is MethodBase mb ? mb.GetParameters().Length : 0)
            .ThenBy(m => m.Heading, StringComparer.Ordinal)
            .ToList();
        var used = new HashSet<string>(StringComparer.Ordinal);
        foreach (var m in sorted)
        {
            if (m.Member is Type) continue;
            string slug = "m-" + Slug(m.Heading);
            string a = slug;
            for (int n = 2; !used.Add(a); n++) a = slug + "-" + n;
            m.Anchor = a;
            links[Ids.Of(m.Member)] = new Target(e.File, a);
            MemberCount++;
        }
        e.Members.AddRange(sorted);
    }

    // ---- pages ----

    public SortedDictionary<string, string> Pages()
    {
        var result = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (var e in types) result[e.File] = TypePage(e);
        result["README.md"] = Index();
        return result;
    }

    string TypeLink(Type t)
    {
        var def = t.IsConstructedGenericType ? t.GetGenericTypeDefinition() : t;
        return md.Cref(Ids.TypeId(def), Signatures.TypeName(t));
    }

    void Block(StringBuilder sb, string? s)
    {
        if (string.IsNullOrWhiteSpace(s)) return;
        sb.Append(s.TrimEnd()).Append("\n\n");
    }

    string TypePage(TypeEntry e)
    {
        var t = e.Type;
        md.CurrentFile = e.File;
        var d = docs.Get(t);
        var sb = new StringBuilder();
        string kind = Signatures.Kind(t);
        sb.Append("# ").Append(Md.Code(Signatures.TypeName(t))).Append(' ').Append(kind).Append("\n\n");
        sb.Append("Namespace: `").Append(t.Namespace).Append("` | Package: `").Append(e.Package).Append("` | [API reference](README.md)\n\n");
        sb.Append("```\n").Append(Signatures.TypeSignature(t)).Append("\n```\n\n");
        if (d.Summary != null) Block(sb, md.Blocks(d.Summary));
        else Weak.Add(Ids.TypeId(t) + ": no summary");
        if (t.IsGenericTypeDefinition && d.TypeParams.Count > 0)
        {
            sb.Append("**Type parameters**\n\n");
            foreach (var p in t.GetGenericArguments())
                if (d.TypeParams.TryGetValue(p.Name, out var pe)) sb.Append("- ").Append(Md.Code(p.Name)).Append(": ").Append(md.Inline(pe)).Append('\n');
            sb.Append('\n');
        }
        if (kind is "class" or "record")
        {
            var chain = new List<string>();
            for (var b = t.BaseType; b != null && b != typeof(object); b = b.BaseType) chain.Add(TypeLink(b));
            if (chain.Count > 0) sb.Append("Inherits from ").Append(string.Join(" > ", chain)).Append("\n\n");
        }
        var ifaces = Signatures.DirectInterfaces(t);
        if (ifaces.Count > 0 && kind != "enum") sb.Append(t.IsInterface ? "Extends " : "Implements ").Append(string.Join(", ", ifaces.Select(TypeLink))).Append("\n\n");
        var derived = types.Where(x => !x.Type.IsInterface && x.Type != t && x.Type.BaseType is { } bt && (bt.IsConstructedGenericType ? bt.GetGenericTypeDefinition() : bt) == t)
                           .Select(x => md.Cref(Ids.TypeId(x.Type), Signatures.TypeName(x.Type))).ToList();
        if (t.IsInterface)
            derived = types.Where(x => x.Type != t && !x.Type.IsInterface && x.Type.GetInterfaces().Any(i => (i.IsConstructedGenericType ? i.GetGenericTypeDefinition() : i) == t))
                           .Select(x => md.Cref(Ids.TypeId(x.Type), Signatures.TypeName(x.Type))).ToList();
        if (derived.Count > 0) sb.Append(t.IsInterface ? "Implemented in this API by " : "Derived in this API by ").Append(string.Join(", ", derived)).Append("\n\n");
        if (d.Remarks != null) { sb.Append("## Remarks\n\n"); Block(sb, md.Blocks(d.Remarks)); }
        if (d.Examples.Count > 0) { sb.Append("## Example\n\n"); foreach (var ex in d.Examples) Block(sb, md.Blocks(ex)); }
        if (d.Exceptions.Count > 0) { sb.Append("## Exceptions\n\n"); Exceptions(sb, d); }

        if (t.IsEnum) EnumMembers(sb, e);
        else if (Signatures.IsDelegate(t)) DelegateMembers(sb, t);
        else
        {
            foreach (var g in e.Members.GroupBy(m => m.Group))
            {
                sb.Append("## ").Append(g.Key).Append("\n\n");
                if (g.Key == "Nested types")
                {
                    foreach (var m in g)
                    {
                        var nt = (Type)m.Member;
                        var nd = docs.Get(nt);
                        sb.Append("- ").Append(md.Cref(Ids.TypeId(nt), Signatures.TypeName(nt))).Append(": ").Append(md.FirstSentence(nd.Summary)).Append('\n');
                    }
                    sb.Append('\n');
                    continue;
                }
                foreach (var m in g) MemberSection(sb, t, m);
            }
        }
        return Finalize(sb);
    }

    static string GenericSuffix(Type t)
    {
        if (!t.IsGenericTypeDefinition) return "";
        var ps = t.GetGenericArguments();
        return "<" + string.Join(", ", ps.Select(p => p.Name)) + ">";
    }

    static string Finalize(StringBuilder sb)
    {
        string s = sb.ToString().TrimEnd('\n') + "\n";
        return s;
    }

    void Exceptions(StringBuilder sb, DocInfo d)
    {
        foreach (var ex in d.Exceptions)
        {
            string cref = (string?)ex.Attribute("cref") ?? "";
            sb.Append("- ").Append(md.Cref(cref));
            string text = md.Inline(ex);
            if (text.Length > 0) sb.Append(": ").Append(text);
            sb.Append('\n');
        }
        sb.Append('\n');
    }

    void EnumMembers(StringBuilder sb, TypeEntry e)
    {
        sb.Append("## Members\n\n| Name | Value | Description |\n| --- | --- | --- |\n");
        foreach (var m in e.Members)
        {
            var f = (FieldInfo)m.Member;
            var d = docs.Get(f);
            string value = Convert.ToString(f.GetRawConstantValue(), System.Globalization.CultureInfo.InvariantCulture) ?? "";
            if (d.Summary == null) Weak.Add(Ids.Of(f) + ": no summary");
            sb.Append("| <a id=\"").Append(m.Anchor).Append("\"></a>").Append(Md.Code(f.Name)).Append(" | ").Append(value).Append(" | ").Append(Md.Cell(d.Summary != null ? md.Inline(d.Summary) : "")).Append(" |\n");
            MemberCount += 0;
        }
        sb.Append('\n');
    }

    void DelegateMembers(StringBuilder sb, Type t)
    {
        var inv = t.GetMethod("Invoke")!;
        var d = docs.Get(t);
        var ps = inv.GetParameters();
        if (ps.Length > 0 && ps.Any(p => d.Params.ContainsKey(p.Name!)))
        {
            sb.Append("## Parameters\n\n");
            foreach (var p in ps) if (d.Params.TryGetValue(p.Name!, out var pe)) sb.Append("- ").Append(Md.Code(p.Name!)).Append(": ").Append(md.Inline(pe)).Append('\n');
            sb.Append('\n');
        }
        if (d.Returns != null) { sb.Append("## Returns\n\n"); Block(sb, md.Blocks(d.Returns)); }
    }

    void MemberSection(StringBuilder sb, Type declaring, MemberEntry m)
    {
        var mem = m.Member;
        var d = docs.Get(mem);
        sb.Append("<a id=\"").Append(m.Anchor).Append("\"></a>\n");
        sb.Append("### ").Append(Md.Code(m.Heading)).Append("\n\n");
        sb.Append("```\n").Append(m.Signature).Append("\n```\n\n");
        if (d.Summary != null) Block(sb, md.Blocks(d.Summary));
        else if (d.InheritedFromExternal != null) sb.Append("Overrides or implements ").Append(Md.Code(d.InheritedFromExternal)).Append(".\n\n");
        else if (mem is ConstructorInfo { IsStatic: false } ctor0 && ctor0.GetParameters().Length == 0 && d.IsEmpty) { }
        else if (d.IsEmpty) Weak.Add(Ids.Of(mem) + ": no documentation");
        else Weak.Add(Ids.Of(mem) + ": no summary");

        if (mem is MethodInfo { IsGenericMethodDefinition: true } gm && d.TypeParams.Count > 0)
        {
            sb.Append("**Type parameters**\n\n");
            foreach (var p in gm.GetGenericArguments())
                if (d.TypeParams.TryGetValue(p.Name, out var pe)) sb.Append("- ").Append(Md.Code(p.Name)).Append(": ").Append(md.Inline(pe)).Append('\n');
            sb.Append('\n');
        }
        if (mem is MethodBase mb)
        {
            var ps = mb.GetParameters();
            if (ps.Length > 0)
            {
                var documented = ps.Where(p => d.Params.ContainsKey(p.Name!)).ToList();
                if (documented.Count > 0)
                {
                    sb.Append("**Parameters**\n\n");
                    foreach (var p in documented) sb.Append("- ").Append(Md.Code(p.Name!)).Append(": ").Append(md.Inline(d.Params[p.Name!])).Append('\n');
                    sb.Append('\n');
                }
                if (documented.Count < ps.Length) Weak.Add(Ids.Of(mem) + ": " + (ps.Length - documented.Count) + " of " + ps.Length + " parameters undocumented");
            }
            if (d.Returns != null) { sb.Append("**Returns**\n\n"); Block(sb, md.Blocks(d.Returns)); }
        }
        if (mem is PropertyInfo pi)
        {
            var ix = pi.GetIndexParameters();
            var documented = ix.Where(p => d.Params.ContainsKey(p.Name!)).ToList();
            if (documented.Count > 0)
            {
                sb.Append("**Parameters**\n\n");
                foreach (var p in documented) sb.Append("- ").Append(Md.Code(p.Name!)).Append(": ").Append(md.Inline(d.Params[p.Name!])).Append('\n');
                sb.Append('\n');
            }
            if (d.Value != null) { sb.Append("**Value**\n\n"); Block(sb, md.Blocks(d.Value)); }
        }
        if (d.Exceptions.Count > 0) { sb.Append("**Exceptions**\n\n"); Exceptions(sb, d); }
        if (d.Remarks != null) { sb.Append("**Remarks**\n\n"); Block(sb, md.Blocks(d.Remarks)); }
        if (d.Examples.Count > 0) { sb.Append("**Example**\n\n"); foreach (var ex in d.Examples) Block(sb, md.Blocks(ex)); }
    }

    // ---- index ----

    string Index()
    {
        md.CurrentFile = "README.md";
        var sb = new StringBuilder();
        sb.Append("# API reference\n\n");
        sb.Append("Reference of the public API of the four packages, one page per public type, generated from the XML documentation comments of the shipped assemblies. ");
        sb.Append("Do not edit the pages by hand: change the comment in the source and regenerate with `dotnet run --project tools/ApiDocs`; ");
        sb.Append("`dotnet run --project tools/ApiDocs -- --check` fails when the pages are out of date (see [api-design.md](../api-design.md), \"API reference\"). ");
        sb.Append("The guides explain how the types work together; this reference lists every public type and member with its signature.\n\n");
        sb.Append("All public types live in two namespaces, `Xslt` (compile, run, configure, serialize, secure, errors) and `Xslt.Xdm` (the data model and the streaming cursor); see [namespace-plan.md](../namespace-plan.md). ");
        sb.Append("The package column names the NuGet package that ships the type.\n\n");

        sb.Append("Counts include nested types, which have their own pages.\n\n");
        sb.Append("| Package | Types | Public members |\n| --- | --- | --- |\n");
        foreach (var g in types.GroupBy(t => t.Package).OrderBy(g => PackageOrder(g.Key)))
            sb.Append("| `").Append(g.Key).Append("` | ").Append(g.Count()).Append(" | ").Append(g.Sum(t => CountMembers(t))).Append(" |\n");
        sb.Append('\n');

        foreach (var t in types)
            if (!Areas.Order(t.Type.Namespace!).Contains(t.Area)) throw new InvalidOperationException("namespace " + t.Type.Namespace + " or area " + t.Area + " is not in the index layout of tools/ApiDocs/Areas.cs");
        foreach (var ns in types.Select(t => t.Type.Namespace!).Distinct().OrderBy(n => n, StringComparer.Ordinal))
        {
            var inNs = types.Where(t => t.Type.Namespace == ns).ToList();
            int nested = inNs.Count(t => t.Type.IsNested);
            sb.Append("## Namespace `").Append(ns).Append("` (").Append(inNs.Count - nested).Append(" types and ").Append(nested).Append(nested == 1 ? " nested type)" : " nested types)").Append("\n\n");
            foreach (var area in Areas.Order(ns))
            {
                var inArea = inNs.Where(t => t.Area == area).ToList();
                if (inArea.Count == 0) continue;
                sb.Append("### ").Append(area).Append("\n\n");
                var desc = Areas.Description(area);
                if (desc != null) sb.Append(desc).Append("\n\n");
                sb.Append("| Type | Kind | Package | Summary |\n| --- | --- | --- | --- |\n");
                foreach (var e in inArea)
                {
                    var d = docs.Get(e.Type);
                    sb.Append("| ").Append(md.Cref(Ids.TypeId(e.Type), Signatures.TypeName(e.Type))).Append(" | ").Append(Signatures.Kind(e.Type)).Append(" | `")
                      .Append(e.Package).Append("` | ").Append(Md.Cell(md.FirstSentence(d.Summary))).Append(" |\n");
                }
                sb.Append('\n');
            }
        }
        return Finalize(sb);
    }

    static string NameOnly(Type t) => Ids.StripArity(t.Name) + GenericSuffix(t);

    static int PackageOrder(string p) => p switch { "Xslt.XPath" => 0, "Xslt.Schema" => 1, "Xslt.XQuery" => 2, _ => 3 };

    static int CountMembers(TypeEntry e) => e.Members.Count(m => m.Member is not Type);
}
