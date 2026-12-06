# Xslt.Transform

A managed XSLT 2.0 / XSLT 3.0 processor for .NET 10 with no native or Java dependency. It is built on `Xslt.XPath` and `Xslt.Schema` (both installed as dependencies; all packages of the family are released in lockstep). A stylesheet is compiled once into an immutable, thread-safe executable that can run many times. The default is the XSLT 3.0 processor, also for a stylesheet that says `version="2.0"`; set `XsltCompilerOptions.ProcessorVersion = XsltProcessorVersion.Xslt20` for the strict 2.0 rules.

## Quick example

```csharp
using Xslt;
using Xslt.Xdm;

XdmDocument doc = XdmTreeBuilder.Parse("<library><book><title>Trees</title><price>7.25</price></book></library>");

const string xsl = """
    <xsl:stylesheet version="2.0" xmlns:xsl="http://www.w3.org/1999/XSL/Transform">
      <xsl:output method="text"/>
      <xsl:template match="/">
        <xsl:for-each select="library/book">
          <xsl:sort select="price" data-type="number"/>
          <xsl:value-of select="concat(title, ': ', format-number(price, '0.00'), '&#10;')"/>
        </xsl:for-each>
      </xsl:template>
    </xsl:stylesheet>
    """;

var executable = new XsltCompiler().Compile(
    new Uri("file:///stylesheet.xsl"), new MemoryStream(System.Text.Encoding.UTF8.GetBytes(xsl)));
var run = executable.CreateTransformation();   // per-run state; the executable is shared and thread-safe
run.InitialContextItem = doc.Root;
Console.Write(run.Transform().Serialize());
```

Errors carry the W3C code (`XsltStaticException`, `XsltDynamicException`).

## Host extension functions

Register C# functions and call them from a stylesheet as `acme:slug(...)`. Nothing is callable unless the host registered it; without a set the processor is unchanged.

```csharp
using Xslt;

var functions = new ExtensionFunctionSetBuilder()
    .Namespace("urn:acme:fn", ns => ns
        .Function("slug", (string s) => s.Trim().ToLowerInvariant().Replace(' ', '-')))
    .Build();

// the stylesheet declares xmlns:acme="urn:acme:fn" and calls acme:slug('Hello World')
var executable = new XsltCompiler(new XsltCompilerOptions { ExtensionFunctions = functions })
    .Compile(new Uri("file:///stylesheet.xsl"), stylesheetStream);
```

`xsl:evaluate` sees only functions marked `VisibleInDynamicEvaluation()`; per-transformation services, cancellation and time limits, `use-when` rules and the `XEXT` error codes are described in `docs/extension-functions.md` of the repository.

Trimming and native AOT: registering host extension functions reflects over your types, so those calls carry `[RequiresUnreferencedCode]` and `[RequiresDynamicCode]` and are not trim-safe or AOT-compatible (keep the host types when trimming; there is no AOT-safe registration). The rest of the package is trim and AOT analyzer clean. See `docs/packaging.md`.

## Packages

| Package | Contains | Depends on |
| --- | --- | --- |
| `Xslt.XPath` | XPath 2.0 / 3.1, Functions and Operators, XDM | none |
| `Xslt.Schema` | XSD schema compiler and validator | `Xslt.XPath` |
| `Xslt.XQuery` | XQuery 3.1 compiler and evaluator | `Xslt.XPath` |
| `Xslt.Transform` (this package) | XSLT 2.0 / 3.0 processor | `Xslt.XPath`, `Xslt.Schema` |

`Xslt.Schema` is a dependency because the compiler options expose its schema types. `Xslt.XQuery` is not a dependency; add it only if you want `XQueryEngine.Install()` to enable `fn:load-xquery-module` in stylesheets.

## Namespaces

All public types of the four packages are in two namespaces: `Xslt` (compile, run, configure, serialize, security, errors) and `Xslt.Xdm` (the data model: nodes, items, sequences, atomic values, `QName`, the streaming cursor). `using Xslt;` is enough for a host that compiles and runs; add `using Xslt.Xdm;` to read or build nodes and values. This package provides the XSLT compiler and transformation (`XsltCompiler`, `XsltCompilerOptions`, `XsltExecutable`, `XsltTransformation`, `XdmResult`) in `Xslt`.

API reference: one page per public type, generated from the XML comments, in `docs/api/README.md` of the repository (for example `docs/api/Xslt.XsltCompiler.md`, `docs/api/Xslt.XsltExecutable.md`); the IntelliSense of the package carries the same comments.

## Support level

Schema-aware processing (`xsl:import-schema`, `xsl:validate`, `validation` and `type`, XSD 1.0) is available as an opt-in through `XsltCompilerOptions.EnableSchemaAwareness` and `SchemaSet`; untyped processing is the default. Host extension functions are supported. Streamable constructs run through the in-memory fallback unless the opt-in `EnableStreaming` applies. Not supported: XML 1.1, XSD 1.1, the static typing feature and extension instructions. The default security policy of `XsltCompilerOptions` is the secure `Restricted` preset (files only below the stylesheet and input directories, no network, no `xsl:evaluate`, no `fn:transform`, resource limits); widen it explicitly for trusted input (`docs/security.md`). An empty `new SecurityPolicyBuilder()` is `Legacy` (every protection off), not `Restricted`: start from `SecurityPolicyBuilder.Restricted` or edit `new XsltCompilerOptions().Security` in place. See the repository documentation (`docs/spec-coverage.md`, `docs/security.md`).

## License

Source-available under a commercial license: see `EULA.md` in this package (the EULA text is authoritative). Third-party-derived data is listed in `THIRD-PARTY-NOTICES.md`.
