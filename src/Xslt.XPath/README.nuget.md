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

## Support level

Preview (`0.x`): the public API is not frozen and may change between preview versions. Not supported: schema awareness, XML 1.1, XQuery. See the repository documentation (`docs/spec-coverage.md`) for the coverage matrix.

## License

Source-available under a commercial license: see `EULA.md` in this package (the EULA text is authoritative). Third-party-derived data is listed in `THIRD-PARTY-NOTICES.md`.
