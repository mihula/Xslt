using System.Reflection;
using System.Text;

namespace ApiDocs;

internal static class Program
{
    static readonly string[] AssemblyNames = ["Xslt.XPath", "Xslt.Schema", "Xslt.XQuery", "Xslt.Transform"];

    const string Usage = """
        ApiDocs: generates docs/api (Markdown reference of the public API) from the four shipped assemblies and their XML documentation.

          dotnet run --project tools/ApiDocs                    regenerate docs/api
          dotnet run --project tools/ApiDocs -- --check         exit 1 and list the files that differ when docs/api is out of date
          options: --out <dir>   output directory (default docs/api of the repository)
                   --weak        also list the members whose comment is missing or incomplete (informational)
        """;

    static int Main(string[] args)
    {
        bool check = false, weak = false;
        string? outDir = null;
        for (int i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--check": check = true; break;
                case "--weak": weak = true; break;
                case "--out" when i + 1 < args.Length: outDir = args[++i]; break;
                case "-h" or "--help": Console.WriteLine(Usage); return 0;
                default: Console.Error.WriteLine("unknown argument " + args[i] + "\n" + Usage); return 2;
            }
        }
        string? root = FindRoot();
        if (root == null) { Console.Error.WriteLine("Xslt.slnx not found above the current directory or the tool"); return 2; }
        outDir = Path.GetFullPath(outDir ?? Path.Combine(root, "docs", "api"));

        var assemblies = AssemblyNames.Select(n => Assembly.Load(n)).ToList();
        var docs = new DocSet(assemblies, a => FindXml(root, a));
        Generator gen;
        SortedDictionary<string, string> pages;
        try
        {
            gen = new Generator(assemblies, docs);
            pages = gen.Pages();
        }
        catch (InvalidOperationException ex)
        {
            Console.Error.WriteLine("error: " + ex.Message);
            return 2;
        }

        if (weak) foreach (var w in gen.Weak.Distinct().OrderBy(w => w, StringComparer.Ordinal)) Console.WriteLine("weak: " + w);

        if (check)
        {
            var problems = new List<string>();
            foreach (var (name, content) in pages)
            {
                string path = Path.Combine(outDir, name);
                if (!File.Exists(path)) problems.Add("missing: " + name);
                else if (Normalize(File.ReadAllText(path)) != content) problems.Add("differs: " + name);
            }
            if (Directory.Exists(outDir))
                foreach (var f in Directory.EnumerateFiles(outDir, "*.md").Select(Path.GetFileName).OrderBy(f => f, StringComparer.Ordinal))
                    if (!pages.ContainsKey(f!)) problems.Add("stale: " + f);
            if (problems.Count > 0)
            {
                foreach (var p in problems) Console.Error.WriteLine(p);
                Console.Error.WriteLine("docs/api is out of date: run `dotnet run --project tools/ApiDocs` and commit the result.");
                return 1;
            }
            Console.WriteLine($"docs/api is current ({gen.TypeCount} types, {gen.MemberCount} members, {pages.Count} files).");
            return 0;
        }

        Directory.CreateDirectory(outDir);
        int written = 0;
        foreach (var (name, content) in pages)
        {
            string path = Path.Combine(outDir, name);
            if (File.Exists(path) && Normalize(File.ReadAllText(path)) == content) continue;
            File.WriteAllText(path, content, new UTF8Encoding(false));
            written++;
        }
        int removed = 0;
        foreach (var f in Directory.EnumerateFiles(outDir, "*.md").ToList())
            if (!pages.ContainsKey(Path.GetFileName(f))) { File.Delete(f); removed++; }
        Console.WriteLine($"{gen.TypeCount} types, {gen.MemberCount} members, {pages.Count} files in {outDir} ({written} written, {removed} removed).");
        return 0;
    }

    static string Normalize(string s) => s.Replace("\r\n", "\n");

    static string? FindRoot()
    {
        foreach (var start in new[] { Directory.GetCurrentDirectory(), AppContext.BaseDirectory })
            for (var d = new DirectoryInfo(start); d != null; d = d.Parent)
                if (File.Exists(Path.Combine(d.FullName, "Xslt.slnx"))) return d.FullName;
        return null;
    }

    static string FindXml(string root, Assembly a)
    {
        string name = a.GetName().Name!;
        string local = Path.Combine(AppContext.BaseDirectory, name + ".xml");
        if (File.Exists(local)) return local;
        foreach (var cfg in new[] { "Release", "Debug" })
        {
            string p = Path.Combine(root, "src", name, "bin", cfg, "net10.0", name + ".xml");
            if (File.Exists(p)) return p;
        }
        return local;
    }
}
