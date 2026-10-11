using System.Xml;
using System.Xml.Linq;

namespace Qt3Runner;

/// <summary>A dependency element: type, value (space separated alternatives) and the satisfied flag (default true).</summary>
public sealed record Dependency(string Type, string Value, bool Satisfied = true);

public sealed class EnvSource
{
    public string Role { get; init; } = ".";
    /// <summary>True when the element has no role attribute (it then binds the context item only if no source names the role "." itself).</summary>
    public bool ImplicitRole { get; init; }
    public string? File { get; init; }
    public string? Uri { get; init; }
    public string? Validation { get; init; }
}

/// <summary>A collection element: its uri (empty = default collection) and either source files or a query yielding the items.</summary>
public sealed class EnvCollection
{
    public string Uri { get; init; } = "";
    public List<EnvSource> Sources { get; } = [];
    public string? Query { get; init; }
}

public sealed class EnvParam
{
    public string Name { get; init; } = "";
    /// <summary>Namespace URI of a prefixed <see cref="Name"/> (resolved with the in-scope namespaces of the param element), else empty.</summary>
    public string Namespace { get; init; } = "";
    public string? Select { get; init; }
    public bool Declared { get; init; }
    public string? As { get; init; }
}

/// <summary>A <c>schema</c> element of an environment: the schema document (file, relative to the catalog), the namespace uri it declares and its role.</summary>
public sealed class SchemaRef
{
    public string? File { get; init; }
    public string? Uri { get; init; }
    public string Role { get; init; } = "";
}

public sealed class QtEnvironment
{
    public string? Name { get; init; }
    public string BaseDir { get; init; } = "";
    public List<EnvSource> Sources { get; } = [];
    public List<EnvParam> Params { get; } = [];
    public List<(string Prefix, string Uri)> Namespaces { get; } = [];
    public string? StaticBaseUri { get; set; }
    public List<(string Uri, bool IsDefault)> Collations { get; } = [];
    public string? ContextItemSelect { get; set; }
    public bool HasSchema { get; set; }
    /// <summary>The environment's <c>schema</c> elements (file, namespace uri); <see cref="HasSchema"/> is true when there is at least one.</summary>
    public List<SchemaRef> Schemas { get; } = [];
    public bool HasResources { get; set; }
    public List<(string Uri, string File, string? Encoding)> Resources { get; } = [];
    public List<EnvCollection> Collections { get; } = [];
    /// <summary>The environment's decimal-format elements (key "" = unnamed, else "Q{uri}local").</summary>
    internal Dictionary<string, Xslt.XPath.Functions.Formatting.DecimalFormat> DecimalFormats { get; } = [];
}

public sealed class TestCase
{
    public string Name { get; init; } = "";
    public string Set { get; init; } = "";
    public string Description { get; init; } = "";
    public string? EnvRef { get; init; }
    public QtEnvironment? InlineEnv { get; init; }
    public List<Dependency> Dependencies { get; } = [];
    public string? Test { get; init; }
    public string? TestFile { get; init; }
    public bool HasModule { get; init; }
    /// <summary>The test's <c>module</c> elements (namespace uri, file resolved against the test-set directory, optional location hint) for the module resolver (package XQ6).</summary>
    public List<(string Uri, string File, string? Location)> Modules { get; } = [];
    public Assertion? Result { get; init; }
}

public sealed class TestSet
{
    public string Name { get; init; } = "";
    public string FilePath { get; init; } = "";
    public string Dir => Path.GetDirectoryName(FilePath) ?? "";
    public List<Dependency> Dependencies { get; } = [];
    public Dictionary<string, QtEnvironment> Environments { get; } = new(StringComparer.Ordinal);
    public List<TestCase> Cases { get; } = [];
}

public sealed class Catalog
{
    public string Root { get; init; } = "";
    public Dictionary<string, QtEnvironment> Environments { get; } = new(StringComparer.Ordinal);
    public List<(string Name, string File)> Sets { get; } = [];

    public static readonly XNamespace Ns = "http://www.w3.org/2010/09/qt-fots-catalog";

    /// <summary>The namespace of a param whose name has a prefix (declared on or above the param element); empty otherwise.</summary>
    private static string ParamNamespace(XElement param)
    {
        var name = (string?)param.Attribute("name") ?? "";
        int colon = name.IndexOf(':');
        return colon < 0 ? "" : param.GetNamespaceOfPrefix(name[..colon])?.NamespaceName ?? "";
    }

    public static Catalog Load(string suiteDir) => Parse(LoadXml(Path.Combine(suiteDir, "catalog.xml")), suiteDir);

    public static Catalog Parse(XDocument doc, string suiteDir)
    {
        var cat = new Catalog { Root = suiteDir };
        var root = doc.Root!;
        foreach (var e in root.Elements(Ns + "environment"))
        {
            var env = ParseEnvironment(e, suiteDir);
            if (env.Name != null) cat.Environments[env.Name] = env;
        }
        foreach (var e in root.Elements(Ns + "test-set"))
            cat.Sets.Add(((string?)e.Attribute("name") ?? "", (string?)e.Attribute("file") ?? ""));
        return cat;
    }

    public static XDocument LoadXml(string path)
    {
        var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Ignore, XmlResolver = null };
        using var r = XmlReader.Create(path, settings);
        return XDocument.Load(r);
    }

    public static TestSet LoadSet(string suiteDir, string file)
    {
        var path = Path.GetFullPath(Path.Combine(suiteDir, file.Replace('/', Path.DirectorySeparatorChar)));
        return ParseSet(LoadXml(path), path);
    }

    public static TestSet ParseSet(XDocument doc, string filePath)
    {
        var root = doc.Root!;
        var dir = Path.GetDirectoryName(filePath) ?? "";
        var set = new TestSet { Name = (string?)root.Attribute("name") ?? Path.GetFileNameWithoutExtension(filePath), FilePath = filePath };
        foreach (var d in root.Elements(Ns + "dependency")) set.Dependencies.Add(ParseDependency(d));
        foreach (var e in root.Elements(Ns + "environment"))
        {
            var env = ParseEnvironment(e, dir);
            if (env.Name != null) set.Environments[env.Name] = env;
        }
        foreach (var tc in root.Elements(Ns + "test-case"))
        {
            var envEl = tc.Element(Ns + "environment");
            string? envRef = (string?)envEl?.Attribute("ref");
            QtEnvironment? inline = envEl != null && envRef == null ? ParseEnvironment(envEl, dir) : null;
            var testEl = tc.Element(Ns + "test");
            var resultEl = tc.Element(Ns + "result");
            var c = new TestCase
            {
                Name = (string?)tc.Attribute("name") ?? "",
                Set = set.Name,
                Description = (string?)tc.Element(Ns + "description") ?? "",
                EnvRef = envRef,
                InlineEnv = inline,
                Test = testEl != null && testEl.Attribute("file") == null ? testEl.Value : null,
                TestFile = (string?)testEl?.Attribute("file") is { } f ? Path.GetFullPath(Path.Combine(dir, f)) : null,
                HasModule = tc.Elements(Ns + "module").Any(),
                Result = resultEl?.Elements().FirstOrDefault() is { } first ? Assertion.Parse(first, dir) : null,
            };
            foreach (var d in tc.Elements(Ns + "dependency")) c.Dependencies.Add(ParseDependency(d));
            foreach (var m in tc.Elements(Ns + "module"))
                if ((string?)m.Attribute("uri") is { } mu && (string?)m.Attribute("file") is { } mf) c.Modules.Add((mu, Path.GetFullPath(Path.Combine(dir, mf)), (string?)m.Attribute("location")));
            set.Cases.Add(c);
        }
        return set;
    }

    public static Dependency ParseDependency(XElement d) =>
        new((string?)d.Attribute("type") ?? "", (string?)d.Attribute("value") ?? "",
            !string.Equals((string?)d.Attribute("satisfied"), "false", StringComparison.OrdinalIgnoreCase));

    public static QtEnvironment ParseEnvironment(XElement e, string baseDir)
    {
        var env = new QtEnvironment { Name = (string?)e.Attribute("name"), BaseDir = baseDir };
        foreach (var c in e.Elements())
        {
            switch (c.Name.LocalName)
            {
                case "source":
                    env.Sources.Add(new EnvSource
                    {
                        Role = (string?)c.Attribute("role") ?? ".", ImplicitRole = c.Attribute("role") == null, File = (string?)c.Attribute("file"),
                        Uri = (string?)c.Attribute("uri"), Validation = (string?)c.Attribute("validation"),
                    });
                    break;
                case "param":
                    env.Params.Add(new EnvParam
                    {
                        Name = (string?)c.Attribute("name") ?? "", Select = (string?)c.Attribute("select"),
                        Namespace = ParamNamespace(c),
                        Declared = (string?)c.Attribute("declared") == "true", As = (string?)c.Attribute("as"),
                    });
                    break;
                case "namespace":
                    env.Namespaces.Add(((string?)c.Attribute("prefix") ?? "", (string?)c.Attribute("uri") ?? ""));
                    break;
                case "static-base-uri":
                    env.StaticBaseUri = (string?)c.Attribute("uri");
                    break;
                case "collation":
                    env.Collations.Add(((string?)c.Attribute("uri") ?? "", (string?)c.Attribute("default") == "true"));
                    break;
                case "context-item":
                    env.ContextItemSelect = (string?)c.Attribute("select");
                    break;
                case "schema": env.HasSchema = true; env.Schemas.Add(new SchemaRef { File = (string?)c.Attribute("file"), Uri = (string?)c.Attribute("uri"), Role = (string?)c.Attribute("role") ?? "" }); break;
                case "resource":
                    env.HasResources = true;
                    if ((string?)c.Attribute("uri") is { } ru && (string?)c.Attribute("file") is { } rf) env.Resources.Add((ru, rf, (string?)c.Attribute("encoding")));
                    break;
                case "collection":
                {
                    env.HasResources = true;
                    var col = new EnvCollection { Uri = (string?)c.Attribute("uri") ?? "", Query = c.Elements().FirstOrDefault(x => x.Name.LocalName == "query")?.Value };
                    foreach (var s in c.Elements().Where(x => x.Name.LocalName == "source"))
                        col.Sources.Add(new EnvSource { Role = (string?)s.Attribute("role") ?? ".", File = (string?)s.Attribute("file"), Uri = (string?)s.Attribute("uri"), Validation = (string?)s.Attribute("validation") });
                    env.Collections.Add(col);
                    break;
                }
                case "decimal-format":
                {
                    var d = Xslt.XPath.Functions.Formatting.DecimalFormat.Default;
                    int Cp(string attr, int dflt) => (string?)c.Attribute(attr) is { Length: > 0 } v ? char.ConvertToUtf32(v, 0) : dflt;
                    var fmt = new Xslt.XPath.Functions.Formatting.DecimalFormat(
                        Cp("decimal-separator", d.DecimalSeparator), Cp("grouping-separator", d.GroupingSeparator),
                        (string?)c.Attribute("infinity") ?? d.Infinity, Cp("minus-sign", d.MinusSign), (string?)c.Attribute("NaN") ?? d.NaN,
                        Cp("percent", d.Percent), Cp("per-mille", d.PerMille), Cp("zero-digit", d.ZeroDigit), Cp("digit", d.Digit),
                        Cp("pattern-separator", d.PatternSeparator), Cp("exponent-separator", d.ExponentSeparator));
                    string key = "";
                    if ((string?)c.Attribute("name") is { } dn)
                    {
                        int colon = dn.IndexOf(':');
                        string uri = colon < 0 ? "" : c.GetNamespaceOfPrefix(dn[..colon])?.NamespaceName ?? "";
                        key = "Q{" + uri + "}" + (colon < 0 ? dn : dn[(colon + 1)..]);
                    }
                    env.DecimalFormats[key] = fmt;
                    break;
                }
                // function-library etc.: ignored.
            }
        }
        return env;
    }
}
