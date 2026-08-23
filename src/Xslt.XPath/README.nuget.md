# Xslt.XPath

A managed XPath 2.0 / 3.1, Functions and Operators (F&O) and XDM library for .NET 10, written from scratch in C# with no native or Java dependency. It is the foundation of `Xslt.Transform` and is released in lockstep with it.

## Quick example

```csharp
using Xslt.XPath.Evaluation;
using Xslt.XPath.Xdm;
using Xslt.XPath.Xdm.Nodes;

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
using Xslt.XPath.Extensions;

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

## Support level

Preview (`0.x`): the public API is not frozen and may change between preview versions. Not supported: schema awareness, XML 1.1, XQuery. See the repository documentation (`docs/spec-coverage.md`) for the coverage matrix.

## License

Source-available under a commercial license: see `EULA.md` in this package (the EULA text is authoritative). Third-party-derived data is listed in `THIRD-PARTY-NOTICES.md`.
