using System.Xml.Linq;
using Xslt;
using Xslt.XPath.Xdm;

namespace XsltRunner;

/// <summary>A dependency element. <see cref="Type"/> is the element's local name (spec, feature, unicode-version, ...).</summary>
public sealed record Dependency(string Type, string? Value, bool Satisfied = true)
{
    /// <summary>The name a feature is known by: the value of a <c>feature</c> element, otherwise the element name.</summary>
    public string Name => Type == "feature" ? Value ?? "" : Type;
}

public sealed class EnvSource
{
    public string Role { get; init; } = "";
    public string? File { get; init; }
    public string? Uri { get; init; }
    public string? Select { get; init; }
    public string? Validation { get; init; }
    public bool Streaming { get; init; }
    public bool DefinesStylesheet { get; init; }
    public bool XInclude { get; init; }
    /// <summary>Inline XML from a <c>content</c> child.</summary>
    public string? Content { get; init; }
    public Dictionary<string, string> Namespaces { get; init; } = [];
}

public sealed class EnvResource
{
    public string? File { get; init; }
    public string? Uri { get; init; }
    public string? Encoding { get; init; }
}

public sealed class EnvParam
{
    public QName Name { get; init; }
    public string? Select { get; init; }
    public string? SourceAttr { get; init; }
    /// <summary>The catalog's <c>as</c> attribute: the sequence type of the supplied value (an atomic type converts the select result by casting).</summary>
    public string? As { get; init; }
    public bool Static { get; init; }
    public bool Tunnel { get; init; }
    public Dictionary<string, string> Namespaces { get; init; } = [];
}

public sealed class EnvCollection
{
    public string Uri { get; init; } = "";
    public List<EnvSource> Sources { get; } = [];
}

/// <summary>A <c>package</c> element: an XSLT 3.0 package, the principal one or a library that <c>xsl:use-package</c> finds by name and version.</summary>
public sealed class PackageRef
{
    public string? File { get; init; }
    public string Role { get; init; } = "";
    /// <summary>The package name (the <c>uri</c> attribute of the catalog, or its <c>name</c>); null when the package file says it itself.</summary>
    public string? Name { get; init; }
    public string? Version { get; init; }
}

public sealed class StylesheetRef
{
    public string? File { get; init; }
    public string Role { get; init; } = "";
}

/// <summary>A <c>schema</c> element of an environment: the schema document (file, relative to the catalog), the namespace uri it declares and its role.</summary>
public sealed class SchemaRef
{
    public string? File { get; init; }
    public string? Uri { get; init; }
    public string Role { get; init; } = "";
}

public sealed class XsltEnvironment
{
    public string? Name { get; init; }
    public string BaseDir { get; init; } = "";
    /// <summary>The test-set file the environment is written in: the base URI of its inline <c>content</c> sources.</summary>
    public string SetFile { get; init; } = "";
    public List<EnvSource> Sources { get; } = [];
    public List<EnvResource> Resources { get; } = [];
    public List<EnvParam> Params { get; } = [];
    public List<EnvCollection> Collections { get; } = [];
    public List<StylesheetRef> Stylesheets { get; } = [];
    public string? ContextItemSelect { get; set; }
    public Dictionary<string, string> ContextItemNamespaces { get; set; } = [];
    public bool HasSchema { get; set; }
    /// <summary>The environment's <c>schema</c> elements (file, namespace uri, role); <see cref="HasSchema"/> is true when there is at least one.</summary>
    public List<SchemaRef> Schemas { get; } = [];
    public bool HasPackage { get; set; }
    public List<PackageRef> Packages { get; } = [];
}

public sealed class InitialMode
{
    /// <summary>A QName, or the special names <c>#default</c> / <c>#unnamed</c> (kept as QName("", "#default")).</summary>
    public QName Name { get; init; }
    public string? Select { get; init; }
    public Dictionary<string, string> Namespaces { get; init; } = [];
    public List<EnvParam> Params { get; } = [];
}

public sealed class InitialTemplate
{
    /// <summary>Null = the default xsl:initial-template.</summary>
    public QName? Name { get; init; }
    public List<EnvParam> Params { get; } = [];
}

public sealed class InitialFunction
{
    public QName Name { get; init; }
    /// <summary>The arguments, in order (<c>select</c> evaluated in the namespaces of the element; they have no names).</summary>
    public List<EnvParam> Params { get; } = [];
}

public sealed class OutputSpec
{
    public string? File { get; init; }
    public bool Serialize { get; init; }
    public bool? Tree { get; init; }
}

public sealed class TestCase
{
    public string Name { get; init; } = "";
    public string Set { get; init; } = "";
    public string Description { get; init; } = "";
    public string? EnvRef { get; init; }
    public XsltEnvironment? InlineEnv { get; init; }
    public List<Dependency> Dependencies { get; } = [];
    public List<StylesheetRef> Stylesheets { get; } = [];
    public bool HasPackage { get; set; }
    public List<PackageRef> Packages { get; } = [];
    public List<EnvParam> Params { get; } = [];
    public InitialTemplate? InitialTemplate { get; set; }
    public InitialMode? InitialMode { get; set; }
    public bool HasInitialFunction { get; set; }
    public InitialFunction? InitialFunction { get; set; }
    public OutputSpec? Output { get; set; }
    public Assertion? Result { get; init; }
}

public sealed class TestSet
{
    public string Name { get; init; } = "";
    /// <summary>Absolute path of the test-set file.</summary>
    public string File { get; init; } = "";
    public string Dir { get; init; } = "";
    public List<Dependency> Dependencies { get; } = [];
    public Dictionary<string, XsltEnvironment> Environments { get; } = new(StringComparer.Ordinal);
    public List<TestCase> Cases { get; } = [];
}

/// <summary>An entry of catalog.xml.</summary>
public sealed record SetRef(string Name, string File)
{
    /// <summary>Directory relative to the suite's tests/ folder, e.g. "misc/unicode-90".</summary>
    public string Dir
    {
        get
        {
            var parts = File.Split('/');
            return parts.Length > 2 ? string.Join('/', parts[1..^1]) : Name;
        }
    }
}

/// <summary>An assertion tree node from a test-case result element.</summary>
public sealed class Assertion
{
    public string Kind { get; init; } = "";
    public string Text { get; init; } = "";
    public Dictionary<string, string> Attrs { get; } = new(StringComparer.Ordinal);
    public List<Assertion> Children { get; } = [];
    public string BaseDir { get; init; } = "";
    /// <summary>In-scope namespace declarations of the assertion element in the catalog (default namespace excluded).</summary>
    public Dictionary<string, string> Namespaces { get; init; } = [];

    public string? Attr(string name) => Attrs.GetValueOrDefault(name);

    public static Assertion Parse(XElement e, string baseDir)
    {
        var a = new Assertion { Kind = e.Name.LocalName, Text = e.Value, BaseDir = baseDir, Namespaces = Catalog.InScopeNamespaces(e) };
        foreach (var at in e.Attributes().Where(x => !x.IsNamespaceDeclaration)) a.Attrs[at.Name.LocalName] = at.Value;
        foreach (var c in e.Elements()) a.Children.Add(Parse(c, baseDir));
        return a;
    }
}

public static class Catalog
{
    public const string Ns = "http://www.w3.org/2012/10/xslt-test-catalog";
    public const string XsltNs = "http://www.w3.org/1999/XSL/Transform";
    private static readonly XNamespace C = Ns;

    /// <summary>Reads catalog.xml; test-sets listed twice (same file) are returned once.</summary>
    public static List<SetRef> LoadSets(string suite)
    {
        var doc = XDocument.Load(Path.Combine(suite, "catalog.xml"));
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var list = new List<SetRef>();
        foreach (var e in doc.Descendants(C + "test-set"))
        {
            var file = (string?)e.Attribute("file");
            var name = (string?)e.Attribute("name");
            if (file == null || name == null || !seen.Add(file)) continue;
            list.Add(new SetRef(name, file));
        }
        return list;
    }

    public static TestSet LoadSet(string suite, string relFile)
    {
        var path = Path.GetFullPath(Path.Combine(suite, relFile.Replace('/', Path.DirectorySeparatorChar)));
        return ParseSet(XDocument.Load(path), path);
    }

    public static TestSet ParseSet(XDocument doc, string path)
    {
        var root = doc.Root!;
        var dir = Path.GetDirectoryName(path)!;
        var set = new TestSet { Name = (string?)root.Attribute("name") ?? Path.GetFileNameWithoutExtension(path), File = path, Dir = dir };
        set.Dependencies.AddRange(ParseDependencies(root.Element(C + "dependencies")));
        foreach (var env in root.Elements(C + "environment"))
        {
            var e = ParseEnvironment(env, dir, path);
            if (e.Name != null) set.Environments[e.Name] = e;
        }
        foreach (var tc in root.Descendants(C + "test-case"))
            set.Cases.Add(ParseCase(tc, set));
        return set;
    }

    public static List<Dependency> ParseDependencies(XElement? deps)
    {
        var list = new List<Dependency>();
        if (deps == null) return list;
        foreach (var d in deps.Elements())
            list.Add(new Dependency(d.Name.LocalName, (string?)d.Attribute("value"), !string.Equals((string?)d.Attribute("satisfied"), "false", StringComparison.Ordinal)));
        return list;
    }

    /// <summary>In-scope prefix declarations of an element (nearest declaration wins; the default namespace is left out).</summary>
    public static Dictionary<string, string> InScopeNamespaces(XElement e)
    {
        var d = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var anc in e.AncestorsAndSelf().Reverse())
            foreach (var a in anc.Attributes().Where(x => x.IsNamespaceDeclaration))
            {
                if (a.Name.Namespace == XNamespace.None) continue; // xmlns="..." default namespace
                d[a.Name.LocalName] = a.Value;
            }
        return d;
    }

    /// <summary>Resolves a QName attribute value (prefix:local, Q{uri}local or local) with the given in-scope namespaces.</summary>
    public static QName ResolveQName(string text, IReadOnlyDictionary<string, string> ns)
    {
        text = text.Trim();
        if (text.StartsWith("Q{", StringComparison.Ordinal))
        {
            int i = text.IndexOf('}');
            return new QName(text[2..i], text[(i + 1)..]);
        }
        int c = text.IndexOf(':');
        if (c < 0) return new QName("", text);
        var prefix = text[..c];
        return new QName(ns.TryGetValue(prefix, out var uri) ? uri : prefix == "xsl" ? XsltNs : "", text[(c + 1)..], prefix);
    }

    private static XsltEnvironment ParseEnvironment(XElement env, string dir, string setFile)
    {
        var e = new XsltEnvironment { Name = (string?)env.Attribute("name"), BaseDir = dir, SetFile = setFile };
        foreach (var c in env.Elements())
        {
            switch (c.Name.LocalName)
            {
                case "source": e.Sources.Add(ParseSource(c)); break;
                case "resource": e.Resources.Add(new EnvResource { File = (string?)c.Attribute("file"), Uri = (string?)c.Attribute("uri"), Encoding = (string?)c.Attribute("encoding") }); break;
                case "param": e.Params.Add(ParseParam(c)); break;
                case "context-item": e.ContextItemSelect = (string?)c.Attribute("select"); e.ContextItemNamespaces = InScopeNamespaces(c); break;
                case "collection":
                {
                    var col = new EnvCollection { Uri = (string?)c.Attribute("uri") ?? "" };
                    foreach (var s in c.Elements(C + "source")) col.Sources.Add(ParseSource(s));
                    e.Collections.Add(col);
                    break;
                }
                case "stylesheet": e.Stylesheets.Add(ParseStylesheet(c)); break;
                case "schema": e.HasSchema = true; e.Schemas.Add(new SchemaRef { File = (string?)c.Attribute("file"), Uri = (string?)c.Attribute("uri"), Role = (string?)c.Attribute("role") ?? "" }); break;
                case "package": e.HasPackage = true; e.Packages.Add(ParsePackage(c)); break;
            }
        }
        return e;
    }

    private static PackageRef ParsePackage(XElement c) => new()
    {
        File = (string?)c.Attribute("file"), Role = (string?)c.Attribute("role") ?? "",
        Name = (string?)c.Attribute("uri") ?? (string?)c.Attribute("name"), Version = (string?)c.Attribute("package-version"),
    };

    private static StylesheetRef ParseStylesheet(XElement c) => new() { File = (string?)c.Attribute("file"), Role = (string?)c.Attribute("role") ?? "" };

    private static EnvSource ParseSource(XElement c) => new()
    {
        Role = (string?)c.Attribute("role") ?? "",
        File = (string?)c.Attribute("file"),
        Uri = (string?)c.Attribute("uri"),
        Select = (string?)c.Attribute("select"),
        Validation = (string?)c.Attribute("validation"),
        Streaming = (string?)c.Attribute("streaming") == "true",
        DefinesStylesheet = (string?)c.Attribute("defines-stylesheet") == "true",
        XInclude = (string?)c.Attribute("xinclude") == "true",
        Content = c.Element(C + "content")?.Value,
        Namespaces = InScopeNamespaces(c),
    };

    private static EnvParam ParseParam(XElement c)
    {
        var ns = InScopeNamespaces(c);
        return new EnvParam
        {
            Name = ResolveQName((string?)c.Attribute("name") ?? "", ns),
            Select = (string?)c.Attribute("select"),
            SourceAttr = (string?)c.Attribute("source"),
            As = (string?)c.Attribute("as"),
            Static = (string?)c.Attribute("static") == "yes",
            Tunnel = (string?)c.Attribute("tunnel") == "yes",
            Namespaces = ns,
        };
    }

    private static TestCase ParseCase(XElement tc, TestSet set)
    {
        XsltEnvironment? inline = null;
        string? envRef = null;
        var envEl = tc.Element(C + "environment");
        if (envEl != null)
        {
            envRef = (string?)envEl.Attribute("ref");
            if (envRef == null) inline = ParseEnvironment(envEl, set.Dir, set.File);
        }
        var resultEl = tc.Element(C + "result");
        var firstAssert = resultEl?.Elements().FirstOrDefault();
        var t = new TestCase
        {
            Name = (string?)tc.Attribute("name") ?? "",
            Set = set.Name,
            Description = tc.Element(C + "description")?.Value ?? "",
            EnvRef = envRef,
            InlineEnv = inline,
            Result = firstAssert == null ? null : Assertion.Parse(firstAssert, set.Dir),
        };
        t.Dependencies.AddRange(ParseDependencies(tc.Element(C + "dependencies")));
        var test = tc.Element(C + "test");
        if (test != null)
        {
            foreach (var c in test.Elements())
            {
                switch (c.Name.LocalName)
                {
                    case "stylesheet": t.Stylesheets.Add(ParseStylesheet(c)); break;
                    case "package": t.HasPackage = true; t.Packages.Add(ParsePackage(c)); break;
                    case "param": t.Params.Add(ParseParam(c)); break;
                    case "initial-template":
                    {
                        var ns = InScopeNamespaces(c);
                        var n = (string?)c.Attribute("name");
                        var it = new InitialTemplate { Name = n == null ? null : ResolveQName(n, ns) };
                        foreach (var p in c.Elements(C + "param")) it.Params.Add(ParseParam(p));
                        t.InitialTemplate = it;
                        break;
                    }
                    case "initial-mode":
                    {
                        var ns = InScopeNamespaces(c);
                        var n = (string?)c.Attribute("name") ?? "#default";
                        var im = new InitialMode
                        {
                            Name = n.StartsWith('#') ? new QName("", n) : ResolveQName(n, ns),
                            Select = (string?)c.Attribute("select"),
                            Namespaces = ns,
                        };
                        foreach (var p in c.Elements(C + "param")) im.Params.Add(ParseParam(p));
                        t.InitialMode = im;
                        break;
                    }
                    case "initial-function":
                    {
                        var ns = InScopeNamespaces(c);
                        var f = new InitialFunction { Name = ResolveQName((string?)c.Attribute("name") ?? "", ns) };
                        foreach (var p in c.Elements(C + "param")) f.Params.Add(ParseParam(p));
                        t.InitialFunction = f;
                        t.HasInitialFunction = true;
                        break;
                    }
                    case "output":
                        t.Output = new OutputSpec
                        {
                            File = (string?)c.Attribute("file"),
                            Serialize = (string?)c.Attribute("serialize") == "yes",
                            Tree = c.Attribute("tree") == null ? null : (string?)c.Attribute("tree") == "yes",
                        };
                        break;
                }
            }
        }
        return t;
    }
}
