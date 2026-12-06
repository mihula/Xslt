# Xslt.XPath

A managed XPath 2.0 / 3.1, Functions and Operators (F&O) and XDM library for .NET 10, written from scratch in C# with no native or Java dependency. It is the foundation of the other packages of the family and is released in lockstep with them.

## Packages

| Package | Contains | Depends on |
| --- | --- | --- |
| `Xslt.XPath` (this package) | XPath 2.0 / 3.1, Functions and Operators, XDM | none |
| `Xslt.Schema` | XSD schema compiler and validator | `Xslt.XPath` |
| `Xslt.XQuery` | XQuery 3.1 compiler and evaluator | `Xslt.XPath` |
| `Xslt.Transform` | XSLT 2.0 / 3.0 processor | `Xslt.XPath`, `Xslt.Schema` |

XQuery is in the separate `Xslt.XQuery` package; this package evaluates XPath only.

## Quick example

```csharp
using Xslt;
using Xslt.Xdm;

const string xml = """
    <library>
      <book id="b1" year="1999"><title>Sequences</title><price>12.50</price></book>
      <book id="b2" year="2008"><title>Streams</title><price>30</price></book>
      <book id="b3" year="2015"><title>Trees</title><price>7.25</price></book>
    </library>
    """;

XdmDocument doc = XdmTreeBuilder.Parse(xml);

XdmSequence titles = XPathExpression.Compile("/library/book/title/string()").Evaluate(doc.Root);
foreach (IItem item in titles)
    Console.WriteLine(item.StringValue);   // Sequences, Streams, Trees
```

A compiled `XPathExpression` is immutable and thread-safe.

## Host extension functions

Register your own C# functions and call them from XPath (and XSLT) as `acme:slug($s)`. Nothing is callable unless you register it; the set is immutable and thread-safe.

```csharp
using Xslt;

var functions = new ExtensionFunctionSetBuilder()
    .Namespace("urn:acme:fn", ns => ns
        .Function("slug", (string s) => s.Trim().ToLowerInvariant().Replace(' ', '-')))
    .Build();

StaticContext context = StaticContext.CreateBuilder()
    .LanguageVersion(XPathLanguageVersion.XPath31)
    .AddNamespace("acme", "urn:acme:fn")
    .AddExtensionFunctions(functions)
    .Build();
XdmSequence result = XPathExpression.Compile("acme:slug('Hello World')", context).Evaluate((IItem?)null);
Console.WriteLine(result[0].StringValue);   // hello-world
```

Typed mapping between XDM and .NET, optional and variadic arguments, instance lifetimes and services, `use-when`, `xsl:evaluate` visibility, trusted reads, cancellation and error codes are described in `docs/extension-functions.md` of the repository.

Trimming and native AOT: registering host extension functions reflects over your types, so those calls carry `[RequiresUnreferencedCode]` and `[RequiresDynamicCode]` and are not trim-safe or AOT-compatible (keep the host types when trimming; there is no AOT-safe registration). The rest of the package is trim and AOT analyzer clean. See `docs/packaging.md`.

## Namespaces

All public types of the four packages are in two namespaces: `Xslt` (compile, run, configure, serialize, security, errors) and `Xslt.Xdm` (the data model: nodes, items, sequences, atomic values, `QName`, the streaming cursor). `using Xslt;` is enough for a host that compiles and runs; add `using Xslt.Xdm;` to read or build nodes and values. This package provides XPath evaluation (`XPathExpression`, `StaticContext`, `DynamicContext`), the whole of `Xslt.Xdm`, the security policy, host extension functions, the error family and `SerializationParameters`.

API reference: one page per public type, generated from the XML comments, in `docs/api/README.md` of the repository (for example `docs/api/Xslt.XPathExpression.md`, `docs/api/Xslt.SecurityPolicy.md`); the IntelliSense of the package carries the same comments.

## Support level

Schema-aware XPath (typed nodes, `schema-element`, casts to user-defined types) is an opt-in that needs a schema supplied by `Xslt.Schema`; without one, nodes atomize to `xs:untypedAtomic`. Not supported: XML 1.1, XSD 1.1 and the static typing feature. XQuery is provided by `Xslt.XQuery`. Without a policy, XPath evaluation reads files only below the static base URI, has no network and no `fn:transform`, but has no limits or budget: pass a policy (`SecurityPolicy.Restricted`) on the `DynamicContext` for untrusted input (`docs/security.md`). See the repository documentation (`docs/spec-coverage.md`) for the coverage matrix.

## License

Source-available under a commercial license: see `EULA.md` in this package (the EULA text is authoritative). Third-party-derived data is listed in `THIRD-PARTY-NOTICES.md`.
