# Host extension functions: user guide

This guide is for the host application that embeds `Xslt.XPath` and `Xslt.Transform` and wants stylesheets and XPath expressions to call its own C# code as `acme:slug($s)`. The host registers well-defined functions; the stylesheet author only sees function calls and never names a .NET type, assembly or method. Nothing is callable unless the host registered it.

Every code sample in this guide is compiled and run by `tests/Xslt.Transform.Tests/Extensions/DocumentationExamplesTests.cs` and the documented output is asserted there. API reference of the types: [ExtensionFunctionSetBuilder](api/Xslt.ExtensionFunctionSetBuilder.md), [ExtensionFunctionSet](api/Xslt.ExtensionFunctionSet.md), [ExtensionNamespaceBuilder](api/Xslt.ExtensionNamespaceBuilder.md), [ExtensionContext](api/Xslt.ExtensionContext.md), [ExtensionFunctionOptions](api/Xslt.ExtensionFunctionOptions.md), [ExtensionTypeMapper&lt;T&gt;](api/Xslt.ExtensionTypeMapper-1.md), [XPathFunctionAttribute](api/Xslt.XPathFunctionAttribute.md), [ExtensionErrorCodes](api/Xslt.ExtensionErrorCodes.md); the whole area is listed in [api/README.md](api/README.md#extension-functions). The design rationale is in [extension-functions-design.md](extension-functions-design.md); the security model is in [security.md](security.md#host-extension-functions).

Contents: [quick start](#quick-start) · [registration styles](#registration-styles) · [namespaces](#namespaces-and-the-reserved-set) · [type mapping](#type-mapping) · [optionals and params](#optional-parameters-and-params) · [instances and services](#instances-lifetimes-and-services) · [calling from a stylesheet](#calling-from-a-stylesheet) · [determinism and use-when](#determinism-and-use-when) · [xsl:evaluate](#visibility-in-xslevaluate) · [security](#security) · [streaming](#streaming-metadata) · [performance](#performance) · [inspecting a set](#inspecting-a-set) · [troubleshooting](#troubleshooting) · [worked example](#worked-example-invoices) · [limits](#what-is-not-supported)

## Quick start

Build an immutable `ExtensionFunctionSet` once, hand it to `XsltCompilerOptions.ExtensionFunctions`, compile, run.

```csharp
var ext = new ExtensionFunctionSetBuilder()
    .Namespace("urn:acme:fn", ns => ns
        .Function("slug", (string s) => s.Trim().ToLowerInvariant().Replace(' ', '-'), o => o.Deterministic())
        .Function("round-to", (decimal v, int places) => Math.Round(v, places), o => o.Deterministic())
        .Function("where", (ExtensionContext c) => c.Position + "/" + c.Size))
    .Build();

const string stylesheet = """
    <xsl:stylesheet version="3.0" xmlns:xsl="http://www.w3.org/1999/XSL/Transform"
                    xmlns:acme="urn:acme:fn" exclude-result-prefixes="acme">
      <xsl:output method="text"/>
      <xsl:template match="/">
        <xsl:value-of select="acme:slug('  Hello World '), acme:round-to(3.14159, 2)"/>
        <xsl:text>|</xsl:text>
        <xsl:for-each select="('a', 'b')"><xsl:value-of select="acme:where()"/>;</xsl:for-each>
      </xsl:template>
    </xsl:stylesheet>
    """;

var options = new XsltCompilerOptions { ExtensionFunctions = ext };
XsltExecutable compiled = new XsltCompiler(options).Compile(new Uri("file:///acme/report.xsl"), new MemoryStream(Encoding.UTF8.GetBytes(stylesheet)));
XsltTransformation t = compiled.CreateTransformation();
t.InitialContextItem = XdmTreeBuilder.Parse("<doc/>").Root;
string output = t.Transform().Serialize();
```

`output` is `hello-world 3.14|1/2;2/2;`. The set is thread-safe and can be shared by every compiler; the `XsltExecutable` is shared by many threads; one `XsltTransformation` runs on one thread at a time.

The snippets in the rest of this guide are template bodies. They run inside this wrapper (a template matching the document node, text output, prefix `acme` bound to `urn:acme:fn`, and `err` and `xs` bound as usual):

```xml
<xsl:stylesheet version="3.0" xmlns:xsl="http://www.w3.org/1999/XSL/Transform" xmlns:acme="urn:acme:fn"
                xmlns:err="http://www.w3.org/2005/xqt-errors" xmlns:xs="http://www.w3.org/2001/XMLSchema"
                exclude-result-prefixes="acme err xs">
  <xsl:output method="text"/>
  <xsl:template match="/"> ...snippet... </xsl:template>
</xsl:stylesheet>
```

Facts that hold everywhere:

- **Opt-in.** `XsltCompilerOptions.ExtensionFunctions` is `null` by default. With `null` or an empty set nothing is registered, bound or allocated and the default path is unchanged (the 2.0 and 3.0 conformance gates and the quick benchmark are identical).
- **Compile time binding.** The set is bound when the stylesheet is compiled, so an unregistered name is `XPST0017` at compile time and `function-available` is decided at compile time too. There is no per-transformation replacement of implementations; per transformation only data flows (`Services`, `CancellationToken`, parameters).
- **XSLT versions.** The functions work in XSLT 2.0 and 3.0 mode (`XsltCompilerOptions.ProcessorVersion`, default `Xslt30`) and from every module, included, imported and `xsl:use-package` package of the compilation.

### Using the set without XSLT

The same set works in plain XPath (and is the single registry the XSLT compiler uses):

```csharp
StaticContext context = StaticContext.CreateBuilder()
    .LanguageVersion(XPathLanguageVersion.XPath31)    // the default level is XPath 2.0
    .AddNamespace("acme", "urn:acme:fn")
    .AddExtensionFunctions(ext)
    .Build();
XdmSequence result = XPathExpression.Compile("acme:slug('Hello World')", context).Evaluate((IItem?)null);
```

`result[0].StringValue` is `hello-world`. `function-lookup` and named function references (`acme:slug#1`) work in XPath; `function-available` is an XSLT function, so an XPath-only host asks `function-lookup` or `ExtensionFunctionSet.Contains` instead. `StaticContext.WithExtensionFunctions(set)` is the immutable-copy form of the builder call. A plain XPath evaluation has no host object: `ExtensionContext.CancellationToken` is `None`, there is no message sink, and `ResolveReadAccess` denies. XQuery has its own section: [Using the set from XQuery](#using-the-set-from-xquery).

## Registration styles

All styles feed the same builder, `ExtensionFunctionSetBuilder`. A builder is not thread-safe; the set it builds is. Any rejected registration throws `ExtensionRegistrationException` (an `ArgumentException`) whose `ErrorCode` is an `XEXT00xx` code, see [troubleshooting](#troubleshooting).

### Delegates

The .NET signature of the delegate is the XPath signature: parameter types, optional parameters and the result type are mapped as described under [type mapping](#type-mapping).

```csharp
var set = new ExtensionFunctionSetBuilder()
    .Function("urn:acme:fn", "upper", (string s) => s.ToUpperInvariant())                  // explicit parameter types
    .Function<string, string>("urn:acme:fn", "bang", s => s + "!")                         // implicit lambda: typed overload
    .Namespace("urn:acme:fn", ns => ns
        .Function("twice", (long n) => n * 2)
        .Function("pi", () => Math.PI))
    .Build();
```

`acme:upper('abc'), acme:bang('hi'), acme:twice(7), acme:pi()` gives `ABC hi! 14 3.141592653589793`.

- `Function(namespace, name, Delegate, configure?)` reads the delegate's `MethodInfo`; lambdas with explicit parameter types (and defaults or `params`) bind to it. `Function<T1, ..., TResult>(namespace, name, Func<...>)` exists for 0 to 8 parameters and catches lambdas with implicit parameter types. Both exist on the namespace block too.
- A first parameter of type `ExtensionContext` is injected, is not an XPath parameter and makes the function depend on the focus ([determinism](#determinism-and-use-when)).
- `configure` receives an `ExtensionFunctionOptions` (`Deterministic`, `VisibleInDynamicEvaluation`, `Trusted`, `CallTimeout`, `AvailableInUseWhen`, `Streamability`, `Description`, `Returns`), described in the sections below.
- A function returning `void` returns the empty sequence. `Task`, `Task<T>`, `ValueTask` results are rejected with `XEXT0011`: the engine never blocks on async code.
- Lambdas lose nullable annotations of the return type: `(string[] items) => items.Length > 0 ? items[0] : null` returns `string` and a `null` is `XEXT0002`. Write the return type (`string? (string[] items) => ...`) to get the occurrence `?` (the empty sequence for `null`).

### Raw access: `XdmSequence` parameters

There is no separate "raw function" registration. When the typed mapping is in the way (a function that inspects its arguments, a catch-all), declare the parameters as `XdmSequence` (or `ISequence`): the argument arrives unconverted, as the `item()*` it is, and a `params object[]` array (each argument one item) makes the function variadic. A result of `XdmSequence` is not converted either; `Returns("...")` states and checks its XDM type.

```csharp
var raw = new ExtensionFunctionSetBuilder()
    .Function("urn:acme:fn", "count-args", (params object[] args) => args.Length)                // any number of single items, unconverted
    .Function("urn:acme:fn", "first", (XdmSequence items) => items.IsEmpty ? XdmSequence.Empty : XdmSequence.Of(items.First),
        o => o.Returns("item()?"))                                                           // item()* in, item()? out
    .Build();
```

`acme:count-args(1, 2, 3), acme:count-args(), acme:first(('x', 'y'))` gives `3 0 x`. A function that needs the `ExtensionContext` takes it as an additional first parameter, as for every typed function.

### Attributes: `Type<T>()`

Attribute discovery is opt-in per type. `[XPathNamespace]` names the namespace of the class, `[XPathFunction]` marks the public methods that become functions. Only attributed methods are ever registered, never all public methods and never inherited `object` members; an attributed method that is not public is an error, not silently skipped.

```csharp
[XPathNamespace("urn:acme:fn")]
public sealed class AcmeFunctions(ITaxService tax)
{
    [XPathFunction("vat")]                                      // name defaults to kebab-case of the method name
    public decimal Vat(decimal net, string? country = null)     // optional parameter: arities 1 and 2
        => net * tax.Rate(country ?? "CZ");

    [XPathFunction("concat-all")]
    public string ConcatAll(params string[] parts) => string.Concat(parts);   // variadic

    [XPathFunction("sum-weights", Deterministic = true, Streamability = ExtensionStreamability.Motionless)]
    [return: XPathType("xs:double")]
    public double Sum(IReadOnlyList<double> weights) => weights.Sum();
}
```

`[XPathFunction]` has the named properties `Deterministic`, `VisibleInDynamicEvaluation`, `Trusted`, `Streamability` and `Description`, the same as `ExtensionFunctionOptions`. The name defaults to the kebab-case of the method (`ConcatAll` becomes `concat-all`, `XMLParser` becomes `xml-parser`). A type without `[XPathNamespace]`, or without any attributed method, is rejected by `Type` (`XEXT0015`). Registration of a type is all or nothing.

How instance methods get their object is the host's decision; the engine never constructs a type (there is no activator, no factory type and no reflection to create objects). A shared instance:

```csharp
var withInstance = new ExtensionFunctionSetBuilder()
    .Type(new AcmeFunctions(new FixedTax(0.21m)))     // bound to this instance: shared, must be thread-safe
    .Build();
```

`acme:vat(100), acme:vat(100, 'DE'), acme:concat-all('a', 'b', 'c'), acme:sum-weights((1, 2, 3))` gives `21 19 abc 6` (`ITaxService` is a host interface with `decimal Rate(string country)`; the sample `FixedTax(0.21m)` returns 0.19 for `DE`; `xs:decimal` is written without trailing zeros). An instance from a service provider:

```csharp
var set = new ExtensionFunctionSetBuilder()
    .Type<AcmeFunctions>()                            // instance methods ask the service provider for an AcmeFunctions
    .Build();
var provider = new Provider(new AcmeFunctions(new FixedTax(0.21m)));   // in an application: your DI container's scope
```

The provider is passed per transformation (`t.ServiceProvider = provider`, see [instances](#instances-lifetimes-and-services)). `acme:vat(100)` then gives `21`. Without a provider (or when it returns `null`) the call fails with `XEXT0016`. Static methods and static classes need no instance (`Type(typeof(StaticClass))`, the non-generic overload, is the only form for a static class).

### `AddAssembly`

The only assembly scan, and it happens only when the host calls it. It registers every public type that carries `[XPathNamespace]` and has `[XPathFunction]` methods and passes the filter; a type without the namespace attribute is never touched.

```csharp
var set = new ExtensionFunctionSetBuilder()
    .AddAssembly(typeof(Acme.Functions.TextFunctions).Assembly, t => t.Namespace == "Acme.Functions")
    .Build();
```

With a static class `[XPathNamespace("urn:acme:text")] public static class TextFunctions` the set contains the namespace `urn:acme:text` and `Q{urn:acme:text}shout('hi'), Q{urn:acme:text}initials('John Doe')` gives `HI! JD`. Types are processed in ordinal name order and the call is all or nothing (a rejected signature registers nothing). Instance methods of scanned types need a service provider, as for `Type<T>()`. Always pass a filter in an application whose assemblies hold other `[XPathNamespace]` types.

### Methods

`Function(namespace, name, MethodInfo, target?, configure?)` registers one method (static: no target; instance: a target). Open generic methods, `ref`/`out` parameters and `Task` results are rejected.

```csharp
var method = new ExtensionFunctionSetBuilder()
    .Function("urn:acme:fn", "max", typeof(Math).GetMethod(nameof(Math.Max), [typeof(long), typeof(long)])!)
    .Build();
```

`acme:max(4, 9)` gives `9`.

## Namespaces and the reserved set

A function lives in a non-empty namespace the host chooses (the namespace is the unit of the allow-list). The host cannot register in the standard namespaces or in namespaces the engine owns; the set is exposed as `ExtensionFunctionSetBuilder.ReservedNamespaces`:

| Reserved namespace | Prefix by convention |
| --- | --- |
| `http://www.w3.org/2005/xpath-functions` | `fn` |
| `http://www.w3.org/2001/XMLSchema`, `.../XMLSchema-instance` | `xs`, `xsi` |
| `http://www.w3.org/2005/xpath-functions/math`, `/map`, `/array` | `math`, `map`, `array` |
| `http://www.w3.org/1999/XSL/Transform` | `xsl` |
| `http://www.w3.org/2005/xqt-errors` | `err` |
| `http://www.w3.org/XML/1998/namespace` | `xml` |
| `http://www.w3.org/2005/xquery-local-functions` | `local` |
| `http://exslt.org/common` | `exsl` (the engine's own `exsl:node-set`) |

```csharp
Assert.Contains("http://www.w3.org/2005/xpath-functions", ExtensionFunctionSetBuilder.ReservedNamespaces);
```

Registering in a reserved namespace or in the empty namespace is `XEXT0012`. A host can therefore never replace a built-in function.

To restrict a builder to the namespaces your application intends to expose (a guard against a stray registration, for instance from `AddAssembly`):

```csharp
var builder = new ExtensionFunctionSetBuilder().AllowNamespaces("urn:acme:fn");
builder.Function("urn:acme:fn", "ok", () => 1);              // fine
// builder.Function("urn:other", "no", () => 1);             // XEXT0014: not in the allow-list
```

Identity of a function is namespace URI, local name and arity. Registering the same name with an overlapping arity is `XEXT0013`; different arities of one name are fine:

```csharp
// the same name with an overlapping arity is XEXT0013:
//   .Function(ns, "f", (string a) => a).Function(ns, "f", (string a) => a)       // arity 1 twice
//   .Function(ns, "f", (string a, string b = "") => a)                           // arities 1 and 2, overlaps
// different arities of one name are fine:
var overloads = new ExtensionFunctionSetBuilder()
    .Function("urn:acme:fn", "f", (string a) => "one")
    .Function("urn:acme:fn", "f", (string a, string b) => "two")
    .Build();
```

`acme:f('a'), acme:f('a', 'b')` gives `one two`. The function name must be an NCName (`XEXT0015` otherwise).

**Legacy namespaces.** A stylesheet binds the prefix itself, so the host registers under whatever namespace URI an existing stylesheet already uses and the stylesheet needs no change:

```csharp
var legacy = new ExtensionFunctionSetBuilder()
    .Function("http://example.com/legacy-ext", "format-money", (decimal v) => v.ToString("N2", CultureInfo.InvariantCulture))
    .Build();
// an existing stylesheet that declares xmlns:ext="http://example.com/legacy-ext" and calls ext:format-money(...) now runs unchanged
```

`ext:format-money(1234.5)` gives `1,234.50`. This is not an extension *instruction* mechanism: `extension-element-prefixes` and extension elements stay as they are ([xslt-support.md](xslt-support.md)).

## Type mapping

Arguments are converted by the XPath function conversion rules against the declared signature before the host code runs; the result is converted back and, for declared types, checked. The converters are generated once per function (see [performance](#performance)).

| XDM type | .NET parameter and result types | Notes |
| --- | --- | --- |
| `xs:string` | `string` | `xs:untypedAtomic` and `xs:anyURI` arguments are accepted by the conversion rules. `[XPathType("xs:anyURI")]` or `"xs:untypedAtomic"` on a `string` declares those types instead |
| `xs:boolean` | `bool` | |
| `xs:integer` | `long`, `int`, `short`, `byte`, `sbyte`, `uint`, `ushort` | a value that does not fit the .NET type is `FORG0001` (argument) or an error on the result. `ulong` and `BigInteger` are rejected (`XEXT0010`); use `long`, or `decimal` for larger values |
| `xs:decimal`, `xs:double`, `xs:float` | `decimal`, `double`, `float` | numeric promotion applies (an integer argument is accepted for `double`); a `double` is not accepted for a `decimal` parameter |
| `xs:anyURI` | `Uri` (also `string` with `[XPathType("xs:anyURI")]`) | |
| `xs:QName` | `QName` (`Xslt.Xdm`) | the value is expanded; no namespace bindings are needed |
| `xs:dateTime`, `xs:date`, `xs:time` | `DateTimeOffset`, `DateOnly`, `TimeOnly` | `DateTimeOffset` requires a timezone (the value is converted); a `DateOnly` keeps no timezone: the zone of an `xs:date` is dropped. Use `XsDateTime`, `XsDate`, `XsTime` for the XDM values themselves |
| `xs:dayTimeDuration`, `xs:yearMonthDuration`, `xs:duration` | `TimeSpan` for `xs:dayTimeDuration`; `XsDayTimeDuration`, `XsYearMonthDuration`, `XsDuration` | there is no faithful .NET type for months |
| `xs:base64Binary`, `xs:hexBinary` | `byte[]`, `ReadOnlyMemory<byte>` | base64 by default; `[XPathType("xs:hexBinary")]` selects hex |
| `xs:anyAtomicType`, `item()` | `IAtomicValue`, `IItem`; `object` for atomics (string, bool, long, decimal, double, `DateTimeOffset`...) | `[XPathType]` can narrow the type |
| any sequence | `ISequence`, `XdmSequence` | the raw, unconverted path; declare the checked result type with `Returns("xs:integer*")` |
| occurrence `?` | `Nullable<T>`, or a nullable-annotated reference type | the empty sequence is `null` |
| occurrence `*` | arrays, `IReadOnlyList<T>`, `IEnumerable<T>`, `List<T>`, `IList<T>`, `ICollection<T>`, `ImmutableArray<T>` (parameters); any `IEnumerable<T>` (results) | an `IEnumerable<T>` result is enumerated once; a failure midway discards the partial output. `+` is written `[XPathType("xs:string+")]` (the empty sequence is then `XPTY0004`) |
| nodes | `INode`, `XdmNode`, `XdmDocument` (`[XPathType("element()")]` etc. narrow the kind) | identity and document order are kept. `System.Xml.Linq` types and `XmlNode` are not mapped; build results with `XdmTreeBuilder` |
| `map(*)`, `array(*)`, `function(*)` | `XdmMap`, `XdmArray`, `XdmFunctionItem` | |
| `map(xs:string, T)` | `Dictionary<string, T>`, `IReadOnlyDictionary<string, T>` | values map by their own rules; results are copied into an `XdmMap` |
| `function(A) as R` | `Func<R>`, `Func<A, R>`, `Func<A1, A2, R>` | a function item passed in becomes a delegate; it runs on the same thread inside the same transformation |
| host types (records, POCOs, enums) | through `AddTypeMapper(ExtensionTypeMapper<T>)` | see below; not mapped automatically |
| no value | `void` | the empty sequence |

The mapping in action (the guide's rows, exercised in `TypeMapping_TableRowsInAction`):

```csharp
var set = new ExtensionFunctionSetBuilder()
    .AddTypeMapper(new MoneyMapper())                                           // host types first: mappers apply to later registrations
    .Namespace("urn:acme:fn", ns => ns
        .Function("days-between", (DateOnly a, DateOnly b) => (long)(b.DayNumber - a.DayNumber))
        .Function("tomorrow", (DateOnly d) => d.AddDays(1))
        .Function("at-noon", (DateOnly d) => new DateTimeOffset(d.Year, d.Month, d.Day, 12, 0, 0, TimeSpan.Zero))
        .Function("hours", (TimeSpan span) => span.TotalHours)
        .Function("first-or-none", string? (string[] items) => items.Length > 0 ? items[0] : null)   // explicit string? result type: () for null
        .Function("opt-length", (string? s) => s?.Length)                                    // long? result and string? parameter
        .Function("squares", (long n) => Enumerable.Range(1, (int)n).Select(i => (long)i * i))
        .Function("lengths", (string[] words) => words.ToDictionary(w => w, w => (long)w.Length))   // becomes map(xs:string, xs:integer)
        .Function("total", (IReadOnlyDictionary<string, long> m) => m.Values.Sum())
        .Function("hex", ([XPathType("xs:hexBinary")] byte[] data) => data.Length)
        .Function("uri-host", (Uri uri) => uri.Host)
        .Function("count-nodes", (INode[] nodes) => nodes.Length)
        .Function("apply", (Func<string, string> f, string v) => f(v))
        .Function("small", (int n) => n)
        .Function("price", (decimal amount) => new Money(amount, "CZK"))
        .Function("amount-of", (Money m) => m.Amount))
    .Build();
```

| Call (XPath 3.1) | Result |
| --- | --- |
| `acme:days-between(xs:date('2026-01-01'), xs:date('2026-01-31'))` | `30` |
| `acme:tomorrow(xs:date('2026-02-28'))` | `2026-03-01` |
| `acme:at-noon(xs:date('2026-05-04'))` | `2026-05-04T12:00:00Z` |
| `acme:hours(xs:dayTimeDuration('P1DT12H'))` | `36` |
| `acme:first-or-none(('a', 'b'))`, `count(acme:first-or-none(()))` | `a`, `0` |
| `acme:opt-length('abc')`, `count(acme:opt-length(()))` | `3`, `0` |
| `acme:squares(3)` | `1 4 9` |
| `map:get(acme:lengths(('ab', 'cde')), 'ab')` | `2` |
| `acme:total(map{'a': 2, 'b': 3})` | `5` |
| `acme:hex(xs:hexBinary('CAFE'))` | `2` |
| `acme:uri-host(xs:anyURI('https://example.com/x'))` | `example.com` |
| `acme:count-nodes(/r/a)` over `<r><a/><a/></r>` | `2` |
| `acme:apply(upper-case#1, 'hello')` | `HELLO` |
| `acme:small(3000000000)` | error `FORG0001` (does not fit an `int`) |
| `acme:small('x')`, `acme:small((1, 2))` | error `XPTY0004` (type, cardinality) |
| `map:get(acme:price(5), 'currency')`, `acme:amount-of(map{'amount': 5.0, 'currency': 'EUR'})` | `CZK`, `5` |

**Host types.** A mapper turns one host type into one XDM item and back. It is the host's object; the engine never creates a mapper or a `T`. Register it before the functions that use the type, because the analysis happens at registration:

```csharp
private sealed record Money(decimal Amount, string Currency);

private sealed class MoneyMapper : ExtensionTypeMapper<Money>
{
    public override string XdmItemType => "map(xs:string, item()*)";
    public override IItem ToItem(Money value) => XdmMap.Empty.Put(XsString.Of("amount"), XsDecimal.Of(value.Amount)).Put(XsString.Of("currency"), XsString.Of(value.Currency));
    public override Money FromItem(IItem item) { var m = (XdmMap)item; return new Money(((XsDecimal)m.Get(XsString.Of("amount"))[0]).Value, m.Get(XsString.Of("currency"))[0].StringValue); }
}
```

An unmapped host type in a signature is `XEXT0010`. Exceptions thrown by a mapper become `XEXT0001`.

**Overriding the XDM type.** `[XPathType("...")]` (on a parameter, a lambda parameter, or `[return: ...]`) states the XDM type the .NET type alone does not say, and `Returns("...")` does the same for results of `ISequence` and `XdmSequence`; the result is then checked against it:

```csharp
var set = new ExtensionFunctionSetBuilder()
    .Namespace("urn:acme:fn", ns => ns
        .Function("host-of", ([XPathType("xs:anyURI")] string uri) => new Uri(uri).Host)
        .Function("evens", (XdmSequence items) => items, o => o.Returns("xs:integer*")))     // checked against xs:integer*
    .Build();
```

`acme:host-of(xs:anyURI('http://example.org/a'))` gives `example.org`, `acme:evens((1, 2))` gives `1 2`, and `acme:evens(('a'))` fails with `XPTY0004` (the message says it is the result of an extension function). An override the .NET type cannot hold, an unknown type name, or a user-defined schema type name is `XEXT0010`: until a signature can refer to schema types, only built-in types are known.

**Error codes of the conversion**, in the order they are checked: the call (`XPTY0004` for a cardinality or type that does not satisfy the signature, `FORG0001` for an untyped value that cannot be cast or an integer that does not fit), then the host code (`XEXT0001`), then the result (`XEXT0002` for `null` of a mandatory result or an unmappable value, `XPTY0004` for a result outside the declared type). In XSLT 1.0 compatibility mode (`version="1.0"` stylesheets) the first-item reduction of the arguments applies as for built-in functions.

## Optional parameters and params

One registration covers a range of arities; the engine registers one signature per arity, so `function-available`, `function-lookup` and function items see exactly the arities that exist.

```csharp
var set = new ExtensionFunctionSetBuilder()
    .Function("urn:acme:fn", "greet", (string name, string? suffix = null) => "Hello " + name + suffix)         // arities 1 and 2
    .Function("urn:acme:fn", "pad", (string s, [XPathOptional] long? width) => s.PadLeft((int)(width ?? 0), '*')) // no C# default needed
    .Function("urn:acme:fn", "join-all", (string sep, params string[] parts) => string.Join(sep, parts))          // 1 or more arguments
    .Build();
```

`acme:greet('Ann'), acme:greet('Ann', '!'), acme:pad('ab', 4), acme:pad('ab'), acme:join-all('-', 'a', 'b', 'c'), acme:join-all('-')` with separator `|` gives `Hello Ann|Hello Ann!|**ab|ab|a-b-c|`. `function-available('acme:greet', 1), function-available('acme:greet', 3), function-available('acme:join-all', 1), function-available('acme:join-all', 40)` gives `true false true true`.

- A parameter with a C# default value, or a nullable parameter marked `[XPathOptional]` (works on lambda parameters; it needs `string?` or `Nullable<T>`), is optional together with every parameter after it, which must be optional too. An omitted parameter is `null` (or the C# default).
- A `params` array makes the function variadic. Typed signatures (for function items and `function-lookup`) exist for the fixed arity plus `MaxVariadicArity` more (default 16, `builder.MaxVariadicArity(n)`); a call with more arguments still works, there is just no function item for it.
- Invalid shapes (an optional before a required parameter, `[XPathOptional]` on a non-nullable or `params` parameter) are `XEXT0015`.

## Instances, lifetimes and services

The host supplies every instance. The engine never creates one.

| Need | Registration | Instance |
| --- | --- | --- |
| Static method, delegate, singleton service | `Function(...)`, `Type(typeof(Static))`, `Type(instance)` | the delegate's target or the instance you passed: shared by all transformations, thread-safe by contract |
| Instance from the host's container | `Type<T>()` or `AddAssembly` | looked up at call time through `ExtensionContext.GetService`: the transformation's provider (`t.ServiceProvider`), else the set's (`builder.Services(provider)`); missing means `XEXT0016` |
| Host factory with a lifetime | `Type<T>(Func<IServiceProvider?, T> factory, ExtensionLifetime lifetime)` | see below |

```csharp
var perRun = new ExtensionFunctionSetBuilder()
    .Type<CounterFunctions>(sp => new CounterFunctions(), ExtensionLifetime.PerTransformation)
    .Build();
```

With a method `[XPathFunction("next")] public long Next() => ++_n;` in `CounterFunctions`, `acme:next(), acme:next(), acme:next()` gives:

| Lifetime | First run | Second run |
| --- | --- | --- |
| `PerTransformation`: the factory runs once per run, the instance is kept for the run | `1 2 3` | `1 2 3` |
| `Singleton`: the factory runs once, with the provider of the set; shared, must be thread-safe | `1 2 3` | `4 5 6` |
| `PerCall`: the factory runs for every call | `1 1 1` | `1 1 1` |

Outside a transformation (plain XPath) `PerTransformation` behaves as `PerCall`. A factory that returns `null` is `XEXT0016`. Instances are not disposed by the engine; the provider owns them. Value types need an explicit instance.

**Services.** A function that declares an `ExtensionContext` reaches the host's services with `GetService<T>()`, `GetRequiredService<T>()` (a missing service is `XEXT0001`) or `Services`. `XsltTransformation.ServiceProvider` (an `IServiceProvider`, default `null`) is per transformation and wins over the provider of the set; the set's provider is the fallback. Instances obtained from the transformation provider are kept for the rest of the run (one resolution per type), `null` results are not cached. `fn:transform` nested runs do not inherit `Services` or the function set.

**Threads.** One transformation calls functions on one thread, never concurrently. Different transformations of one executable run concurrently, so shared instances (`Type(instance)`, singletons, captured state of delegates) must be thread-safe. The set itself never changes after `Build()`.

**`ExtensionContext`.** A public sealed class that wraps the engine's context; do not keep it after the call. Members: `ContextItem`, `Position`, `Size` (throw `XPDY0002` when there is no context item; `HasContextItem` asks), `StaticBaseUri`, `CurrentDateTime`, `ImplicitTimezoneMinutes`, `Services`, `GetService`, `CancellationToken`, `Message(string)`, `IsTrusted`, `ResolveReadAccess`, `OpenRead`, `FunctionName`.

## Calling from a stylesheet

- A registered function is called like any function: `acme:slug($s)`, `Q{urn:acme:fn}slug($s)`, as a function item `acme:slug#1`, through `function-lookup(QName('urn:acme:fn', 'slug'), 1)`, or as an argument to higher-order functions.
- `function-available('acme:slug')` and `function-available('acme:slug', 1)` are true exactly for registered names and arities, also inside `use-when`. This is how a stylesheet can branch on a host function being present: `use-when="not(function-available('acme:slug'))"`.
- A call of an unregistered name or arity is `XPST0017` at compile time. In `version="1.0"` (backwards compatible) stylesheets an unknown prefixed function is `XTDE1425` when evaluated and a registered one is called normally.
- **Name clashes with `xsl:function`.** A stylesheet function with the same name and arity wins by default. `override-extension-function="no"` (XSLT 3.0; `override` in 2.0) makes the host function win and drops the stylesheet declaration:

```csharp
const string yes = """<xsl:function name="acme:label"><xsl:param name="s"/><xsl:sequence select="'sheet:' || $s"/></xsl:function>""";
const string no = """<xsl:function name="acme:label" override-extension-function="no"><xsl:param name="s"/><xsl:sequence select="'sheet:' || $s"/></xsl:function>""";
// acme:label('x') gives sheet:x with the first declaration and host:x with the second
```

  (for a set with `Function("urn:acme:fn", "label", (string s) => "host:" + s)`.)
- **Packages and modules.** The set belongs to the compilation, so every module and every `xsl:use-package` package sees the same functions. Extension functions are not stylesheet components: there is no `xsl:expose` for them.
- **Extension instructions** (`extension-element-prefixes`) are not part of this feature and behave as documented in [xslt-support.md](xslt-support.md).

## Determinism and use-when

`Deterministic()` tells the engine the function has no side effects and depends only on its arguments. It is `false` by default, because the engine may call a function zero, one or many times and in any order (templates are not ordered, a variable may be skipped, `use-when` runs at compile time). A function with side effects (audit log, counter, database write) must stay non-deterministic and be written to tolerate that.

`use-when` (and static variables) are evaluated while the stylesheet compiles, without a focus. A *call* there is allowed only when the function is deterministic and does not declare an `ExtensionContext`, or when the host overrides it with `AvailableInUseWhen(true)`; any other registered function is available (`function-available` is true) but a call raises `XEXT0003` at compile time.

```csharp
var set = new ExtensionFunctionSetBuilder()
    .Function("urn:acme:fn", "slug", (string s) => s.ToLowerInvariant(), o => o.Deterministic())     // callable in use-when
    .Function("urn:acme:fn", "stamp", () => "now")                                                    // default: not deterministic
    .Function("urn:acme:fn", "edition", () => "pro", o => o.AvailableInUseWhen(true))                 // explicit override
    .Build();
```

| `use-when` expression | Result |
| --- | --- |
| `acme:slug('X') = 'x'` | the instruction is kept |
| `function-available('acme:stamp')` | the instruction is kept (availability is always allowed) |
| `acme:stamp() = 'now'` | compile error `XEXT0003` |
| `acme:edition() = 'pro'` | the instruction is kept (explicit override) |
| `not(function-available('acme:missing'))` | the instruction is kept (the name is not registered) |

A deterministic function that takes an `ExtensionContext` is still refused in `use-when` (`XEXT0003`): it depends on the focus. The flag is also what a later engine version may use for caching and hoisting; today it controls only `use-when` availability and the `Describe()` listing.

## Visibility in xsl:evaluate

`xsl:evaluate` (and `fn:transform` and dynamic code in general) takes its text from data, so an untrusted string could try to call anything the host registered. Therefore host functions are **hidden from dynamically evaluated code by default**. A function the host wants dynamic code to call is marked `VisibleInDynamicEvaluation()`:

```csharp
var set = new ExtensionFunctionSetBuilder()
    .Function("urn:acme:fn", "internal", (string s) => "internal:" + s)                                   // static code only
    .Function("urn:acme:fn", "safe", (string s) => "safe:" + s, o => o.VisibleInDynamicEvaluation())     // also in dynamic code
    .Build();
```

| Code | Result |
| --- | --- |
| `acme:internal('x')` in the stylesheet | `internal:x` |
| `<xsl:evaluate xpath="'Q{urn:acme:fn}safe(''x'')'"/>` | `safe:x` |
| `<xsl:evaluate xpath="'Q{urn:acme:fn}internal(''x'')'"/>` | error `XTDE3160` (the function is simply invisible there) |
| `function-available('acme:internal'), function-available('acme:safe')` in the stylesheet | `true true` |
| `count(function-lookup(QName('urn:acme:fn', 'internal'), 1))`, the same for `safe`, inside `xsl:evaluate` | `0 1` |

Static code sees every registered function; only dynamic code is restricted, and in dynamic code `function-lookup` and `function-available` also see only the visible ones, so a hidden function cannot be reached by building its name at run time (a lookup result of a hidden function is the empty sequence, so calling it is `XPTY0004`). A public stylesheet function declared with `override-extension-function="no"` does not leak the host function behind it. With `XsltCompilerOptions.AllowDynamicEvaluation = false` the instruction itself is off. The default security policy is `Restricted`, under which `xsl:evaluate` is off too (`XTDE3175`); the table above assumes `Security = SecurityPolicyBuilder.Legacy` (or `Features |= SecurityFeatures.DynamicEvaluation`) on the compiler options. `fn:transform` nested runs are compiled without the host function set at all.

## Using the set from XQuery

`XQueryCompiler.ExtensionFunctions` takes the same `ExtensionFunctionSet`; a plain `StaticContext` with `AddExtensionFunctions(set)` works as well.

```csharp
var compiler = new XQueryCompiler { ExtensionFunctions = set };
var exe = compiler.Compile("declare namespace acme = 'urn:acme:fn'; acme:slug('Hello World')");
var result = exe.Evaluate((IItem?)null);   // hello-world
```

- The call syntax, typed conversion, error codes (`XEXT0001` host failure, catchable by `try/catch`) and the allow-list are the same as in XPath and XSLT. The prolog needs `declare namespace` for the prefix. Without a set (the default) nothing is registered and nothing is allocated; an unregistered name or arity is `XPST0017`.
- `declare function acme:slug($s as xs:string) as xs:string external;` binds by namespace, local name and arity to the set; the declared types are checked on top (`XPTY0004`). When nothing is registered for it, the declaration itself is the static error `XPST0017`. A library module may declare external functions and export them.
- Imported library modules and `CompileLibrary` use the same set.
- `fn:load-xquery-module` is dynamic code: the loaded module sees only functions flagged `VisibleInDynamicEvaluation()` (rule of [`xsl:evaluate`](#visibility-in-xslevaluate)); calling a hidden one fails the load with `FOQM0003`.
- A plain XQuery run has no host object: no cancellation token or message sink, and `ResolveReadAccess` denies.

## Security

The security model in one paragraph: **extension functions are trusted host code.** The file and network policy (`SecurityPolicyBuilder`, `SecurityPolicy`) governs what the engine reads on behalf of the stylesheet; it does not constrain what C# code does on its own. A stylesheet author can call every registered function, so an untrusted stylesheet should only run against a set the host is willing to expose. The controls the engine gives the host:

| Control | What it does |
| --- | --- |
| No set, no functions | `ExtensionFunctions == null` (the default) or an empty set exposes nothing. There is no extra switch in the policy: the switch is the set itself |
| Allow-list | `AllowNamespaces`, explicit registration per function and arity, never an implicit scan; `ReservedNamespaces` cannot be used |
| `VisibleInDynamicEvaluation` | default false; see [above](#visibility-in-xslevaluate) |
| `Deterministic` / `AvailableInUseWhen` | compile-time calls only for functions that opt in |
| `Trusted()` | only a trusted function may read resources through the engine (`ResolveReadAccess`, `OpenRead`), under the transformation's policy |
| `CallTimeout`, `CancellationToken` | cooperative time and cancellation limits |
| `ExceptionDetail` | what of a host exception reaches the stylesheet |

`SecurityFeatures.ExtensionFunctions` exists in the policy enum but has no effect: the engine does not read it. Use the absence of a function set (or a set that contains only what the stylesheet may call).

### Errors from host code

Any exception thrown by host code, except `OperationCanceledException` and out-of-memory, becomes the dynamic error `XEXT0001`. It is catchable by `xsl:try`/`xsl:catch` (and XQuery `try/catch`); the original exception is the `InnerException` of the engine exception for in-process logging. To raise your own error code, throw `XPathDynamicException(code, message)`: it passes through unchanged and is catchable as well.

```csharp
var set = new ExtensionFunctionSetBuilder()
    .Function("urn:acme:fn", "parse-int", (string s) => int.Parse(s))                                  // throws FormatException
    .Function("urn:acme:fn", "checked", new Func<string, string>(s =>
        throw new XPathDynamicException("ACME0001", "invalid order " + s)))                                   // own error code
    .Build();
```

```xml
<xsl:try>
  <xsl:value-of select="acme:parse-int('x1')"/>
  <xsl:catch>failed with <xsl:value-of select="local-name-from-QName($err:code)"/></xsl:catch>
</xsl:try>
```

This prints `failed with XEXT0001`; unguarded, the run fails with `XEXT0001`, and `acme:checked('7')` fails with `ACME0001`.

**The default message never leaks.** It names the function and the exception type (`Extension function Q{urn:acme:fn}parse-int#1 failed: FormatException`): no exception message, no stack trace, also not in `$err:description` or `xsl:message`. The host chooses more:

```csharp
var set = new ExtensionFunctionSetBuilder()
    .ExceptionDetail(ExtensionExceptionDetail.TypeAndMessage)      // default is Type; Full adds the stack trace (debugging only)
    // ...
```

### XSEC and XEXT errors

`XEXT*` are errors of the extension function feature; `XSEC*` are the security family and always abort the run: they are **not** catchable by `xsl:try`, whether the engine or host code raised them (host code can throw `SecurityPolicyException.Denied(...)` and friends).

```csharp
var set = new ExtensionFunctionSetBuilder()
    .Function("urn:acme:fn", "deny", new Func<string>(() => throw SecurityPolicyException.Denied("not allowed here")))   // XSEC0001
    .Function("urn:acme:fn", "boom", new Func<string>(() => throw new InvalidOperationException("x")))                    // XEXT0001
    .Build();
```

`acme:deny()` inside `xsl:try` ends the run with `XSEC0001`; `acme:boom()` inside `xsl:try` is caught.

| Situation | Code | Catchable by `xsl:try` |
| --- | --- | --- |
| host code threw | `XEXT0001` | yes |
| host code threw `XPathDynamicException(code, ...)` | that code | yes |
| result not convertible | `XEXT0002` | yes |
| call denied (untrusted read, `use-when` call of a non-deterministic function) | `XEXT0003` | yes (at compile time in `use-when`: a static error) |
| instance method without instance | `XEXT0016` | yes |
| policy denied a read of a trusted function | `XSEC0001` | no |
| run cancelled | `XSEC0004` | no |
| step budget, wall clock budget, call timeout | `XSEC0003` | no |
| limit exceeded (for example messages) | `XSEC0002` | no |

### Reading resources: `Trusted`

Host code that reads files or URLs on its own is outside the policy. A function that should honour the transformation's policy asks the engine, and only a function registered `Trusted()` may:

```csharp
var set = new ExtensionFunctionSetBuilder()
    .Function("urn:acme:fn", "read-text", (ExtensionContext c, string uri) =>
    {
        using var reader = new StreamReader(c.OpenRead(new Uri(uri)));   // checked against the transformation's policy
        return reader.ReadToEnd();
    }, o => o.Trusted())
    .Function("urn:acme:fn", "read-untrusted", (ExtensionContext c, string uri) => c.OpenRead(new Uri(uri)).Length)   // not Trusted
    .Build();
```

`ResolveReadAccess(uri)` returns the absolute URI (a relative one is resolved against the static base URI) after the check; `OpenRead(uri)` opens it (file, http, https) with the symlink and redirect checks of the policy. An untrusted function is denied with `XEXT0003` (catchable). For a trusted one the policy decides:

```csharp
// t.Security.FileAccess = FileAccessMode.Deny;                       -> XSEC0001, not catchable
// t.Security.FileAccess = FileAccessMode.BaseRelative;
// t.Security.AllowedDirectories.Add(directory);                      -> reads inside the directory
```

With `Deny` or with `BaseRelative` and a file outside the stylesheet's and the allowed directories the call fails with `XSEC0001`; with the directory allowed `acme:read-text(...)` returns the file text. Outside a transformation (plain XPath) there is no policy and `ResolveReadAccess` is denied (`XEXT0003`). Nothing forces host code to call these members; they are for well-behaved functions.

### Cancellation and time limits

`XsltTransformation.CancellationToken`, `SecurityLimits.MaxSteps` and `WallClockTimeout` form the run budget, which is checked before every extension call. The token reaches the function as `ExtensionContext.CancellationToken`. `CallTimeout(TimeSpan)` adds a per-call limit; it is cooperative: the function sees a token linked to the run token that is cancelled after the timeout. Synchronous host code that ignores the token cannot be interrupted (there are no thread aborts), so functions doing I/O or looping should take the token.

```csharp
var set = new ExtensionFunctionSetBuilder()
    .Function("urn:acme:fn", "slow-lookup", (ExtensionContext c, string key) =>
    {
        c.CancellationToken.WaitHandle.WaitOne(TimeSpan.FromSeconds(10));    // stands in for I/O that takes the token
        c.CancellationToken.ThrowIfCancellationRequested();
        return "value of " + key;
    }, o => o.CallTimeout(TimeSpan.FromMilliseconds(100)))                    // per call, cooperative
    .Function("urn:acme:fn", "log", (ExtensionContext c, string text) => { c.Message("log: " + text); return text; })
    .Build();
```

The 100 ms limit expires inside `acme:slow-lookup('k')` and the run ends with `XSEC0003`, even inside `xsl:try`. The timeout is per call, not per run. A run cancelled from outside:

```csharp
using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(100));
// t.CancellationToken = cts.Token;      // a cancelled run ends with XSEC0004, also while a function waits on c.CancellationToken
```

An `OperationCanceledException` thrown by host code ends the run with `XSEC0004` (or `XSEC0003` when only the call timeout expired); neither is catchable.

`ExtensionContext.Message(text)` writes to `XsltTransformation.MessageHandler` in order with `xsl:message` (a handler that adds to a list receives `log: a` after `acme:log('a')`), counts against `Limits.MaxMessages` and goes through `RedactPaths`; outside a transformation it is dropped. A function should use it instead of the console.

### The default

```csharp
var none = new XsltCompilerOptions();                                              // ExtensionFunctions is null
var empty = new XsltCompilerOptions { ExtensionFunctions = ExtensionFunctionSet.Empty };
// a stylesheet that calls acme:slug(...) fails to compile with XPST0017 under both
```

and `function-available('acme:slug')` is `false`.

## Streaming metadata

The static streamability analysis (`EnableStreamabilityAnalysis`, off by default) knows nothing about host code, so by default a call is `Unknown` and `Unknown` never produces an error: a stylesheet that uses host functions is accepted and a streaming execution of the surrounding construct falls back to the in-memory path with the identical result. A host may declare more:

```csharp
var set = new ExtensionFunctionSetBuilder()
    .Function("urn:acme:fn", "net-to-gross", (decimal net) => net * 1.21m,
        o => o.Deterministic().Streamability(ExtensionStreamability.Motionless))       // reads only its atomic argument
    .Build();
```

`ExtensionStreamability.Unclassified` is the default. `Motionless` says the function only reads its atomic arguments: the analysis then treats it like a built-in function with grounded, motionless operands and a grounded result (a streamed node argument is atomized by the call conversion, so it is allowed). `Build()` refuses `Motionless` with `XEXT0015` when a parameter is not atomic (a node parameter, `item()`). `Describe()` marks it `motionless`.

Today the declaration only keeps the analysis from reporting `Unknown`: the streaming executor accepts no prefixed function in a streamed body, so even a `Motionless` call runs in memory. No node is ever handed to a host function while streaming. See [streaming-analysis.md](streaming-analysis.md) and [streaming-execution.md](streaming-execution.md).

## Trimming and native AOT

All four assemblies declare `IsTrimmable` and `IsAotCompatible`: a build with the trim and AOT analyzers gives 0 warnings. That is true because the one place that reflects over host types, the extension-function machinery, is annotated rather than rewritten. The registration entry points are annotated so that a consumer who publishes trimmed or AOT gets the warning at the call: the typed `Function<...>(Func<...>)` overloads carry `[RequiresDynamicCode]` (the call is bound with expression trees compiled at run time), and the overloads that take a `Delegate`, a `MethodInfo` or a `Type`, `Type<T>(...)` and `AddAssembly(...)` carry `[RequiresUnreferencedCode]` as well (host types and members are discovered and mapped by reflection, so keep them). Nothing else in the public surface needs dynamic code. XPath, XQuery and XSLT without host extension functions do not use reflection over host types. The internal chain below those entry points (`DelegatePlan.Analyze`, the `TypeMapper` mapping methods, `ExtensionDiscovery.Find`, `AddMethod`, `AddDelegate`, `RegisterType`) carries the same two attributes, so the analyzer shows every path from a public call to a reflection or `MakeGenericType` site.

There is no AOT-safe registration path: every overload analyses the host signature with reflection and closes generic converters over the host types, and the lazily compiled expression-tree invoker is only the later stage (the reflection invoker it falls back to still needs the plan). A host that must publish trimmed uses the registration APIs only if it keeps the host types (`TrimmerRootAssembly`, `DynamicDependency` or `[DynamicallyAccessedMembers]` on its own types) and accepts the warning at the call; a native-AOT host cannot use host extension functions and runs XPath, XQuery and XSLT with the built-in function library only. What was checked: the analyzers (0 warnings), and a trimmed self-contained publish of a console application that compiles and runs a stylesheet (`samples/trim-smoke.ps1`, run once on Windows x64; it does not register extension functions). A native-AOT publish and a trimmed run that registers extension functions were not run. `AddTypeMapper` is not annotated: it only stores a generic mapper and is used by the annotated registration path.

## Performance

- **Invokers.** At `Build()` each function gets a plan; the invoker is compiled lazily on the first call with an expression tree (`ExtensionInvokerMode.Compiled`, the default) and falls back to a reflection invoker where dynamic code is unavailable (`RuntimeFeature.IsDynamicCodeCompiled` false). `InvokerMode(ExtensionInvokerMode.Reflection)` selects the reflection invoker explicitly. NativeAOT is not a target. The reflection invoker is about 4 times slower and allocates about 3 times more per call (1.6 us and 208 bytes against 0.4 us and 64 bytes for a string function); results are identical.
- **`Warmup()`.** The first call of an unwarmed function pays the expression-tree compile (about 1.7 ms). `ExtensionFunctionSet.Warmup()` compiles every invoker now (in parallel for sets of 8 or more functions: 500 functions in about 60 ms); the first call afterwards costs about 10 us. Call it at start-up when the first request must be fast. It is safe to call repeatedly and concurrently.
- **Cost per call.** A scalar call (`string`, `long`, `int`, `double`, `bool`) allocates the argument array the engine allocates for every call plus the result item (nothing for cached small integers and booleans); a function declares `ExtensionContext` only when it needs it (the context is 80 bytes and created per call only for such functions); a node-sequence argument costs one typed array. Against an `xsl:function` doing the same work an extension call took 14 ms and 7 MB where the stylesheet function took 99 ms and 80 MB (40,000 calls). Unit tests assert the allocation per call, so a regression fails a test, not only a benchmark.
- **Registration.** `Build()` of 500 functions takes about 12 ms (mostly reflection while analysing delegates); registering 5,000 functions about 100 ms (the duplicate check is linear).
- **Concurrency.** The set and the invokers are immutable after the lazy build; scaling is bounded by allocation and GC like the built-in functions.

```csharp
var set = new ExtensionFunctionSetBuilder()
    .InvokerMode(ExtensionInvokerMode.Compiled)        // default; ExtensionInvokerMode.Reflection avoids dynamic code
    .Function("urn:acme:fn", "slug", (string s) => s.ToLowerInvariant().Replace(' ', '-'))
    .Build();
set.Warmup();                                          // compile every invoker now instead of at the first call of each function
```

Both modes give identical results for every parameter and result shape. Measurements and method: [benchmarking.md](benchmarking.md#host-extension-functions).

## Inspecting a set

`ExtensionFunctionSet.Describe()` is a deterministic listing for audit logs and golden tests, one sorted line per function. `Functions` lists `ExtensionFunctionDescriptor`s (name, arities, parameter and result types, flags), `Namespaces` the allow-listed namespaces, `Contains(QName, arity)` and `TryGetDescriptor` ask about one function.

```csharp
var set = new ExtensionFunctionSetBuilder()
    .Namespace("urn:acme:fn", ns => ns
        .Function("slug", (string s) => s.ToLowerInvariant(), o => o.Deterministic().Description("URL-safe name"))
        .Function("greet", (string name, string? suffix = null) => "Hello " + name + suffix)
        .Function("where", (ExtensionContext c) => c.Position))
    .Build();
string listing = set.Describe();
```

`listing` is:

```
Q{urn:acme:fn}greet(xs:string, xs:string?) as xs:string [arity 1..2]
Q{urn:acme:fn}slug(xs:string) as xs:string [deterministic, use-when] - URL-safe name
Q{urn:acme:fn}where() as xs:integer [context]
```

## Troubleshooting

### The XEXT error codes

Registration codes are the `ErrorCode` of an `ExtensionRegistrationException` (thrown by the builder call, or by `Build()` for the streamability check); run-time codes are the error code of the `XPathErrorException` raised during compilation or the run. The constants are in `ExtensionErrorCodes`.

| Code | When | Typical cause and fix |
| --- | --- | --- |
| `XEXT0001` | run time | Host code threw. Look at the `InnerException` in-process; raise `ExceptionDetail` while debugging; throw `XPathDynamicException(code, message)` for a code of your own |
| `XEXT0002` | run time | The result cannot be converted to the declared type: `null` for a mandatory result (declare `string?`, with an explicit lambda return type) or an unmappable value |
| `XEXT0003` | run time or compile time | Denied: an untrusted function used `ResolveReadAccess`/`OpenRead` (register `Trusted()`), or a non-deterministic or focus-dependent function was called in `use-when` (mark `Deterministic()`, or `AvailableInUseWhen(true)`) |
| `XEXT0010` | registration | A .NET type in a signature is not mapped (host type without a mapper, `ulong`, `BigInteger`, `ref`/`out`, open generic method), an `[XPathType]` or `Returns` override the type cannot hold, or an unknown XDM type name (including user-defined schema types) |
| `XEXT0011` | registration | `Task`, `Task<T>`, `ValueTask`, `ValueTask<T>` result: the engine never blocks on async code; return the value synchronously |
| `XEXT0012` | registration | The namespace is empty or reserved (`ExtensionFunctionSetBuilder.ReservedNamespaces`) |
| `XEXT0013` | registration | The same namespace, name and an overlapping arity registered twice (also two mappers for one type) |
| `XEXT0014` | registration | The namespace is not in the builder's `AllowNamespaces` list |
| `XEXT0015` | registration | Invalid registration: a function name that is not an NCName, a type without `[XPathNamespace]` or without attributed methods, a non-public attributed method, an instance method without instance or a static method with a target, a bad optional/`params` shape, `Motionless` with non-atomic parameters, a mapper without an item type |
| `XEXT0016` | run time | An instance method was called but the host supplied no instance: no `Services` provider, the provider has no such service, or a factory returned `null` |

### Other errors you will meet

| Symptom | Cause |
| --- | --- |
| `XPST0017` at compile time | The name or the arity is not registered, the namespace prefix is bound to a different URI than the set uses, the set was not given to this compiler (`ExtensionFunctions` is `null`), or the call is in dynamic code and the function is not `VisibleInDynamicEvaluation` (`XTDE3160` for `xsl:evaluate`) |
| `XPTY0004` | The arguments or the result do not satisfy the signature (wrong type, a sequence for a single parameter, `Returns` check failed) |
| `FORG0001` | An untyped argument could not be cast, or an integer does not fit the .NET type (`int`, `byte`, ...) |
| `XTDE1425` | A `version="1.0"` stylesheet called an unknown prefixed function |
| `XPDY0002` from `ExtensionContext` | `ContextItem`, `Position` or `Size` read where there is no context item; check `HasContextItem` |
| `XSEC0003` / `XSEC0004` | Call timeout, wall clock or step budget exceeded, or the run was cancelled: not catchable by design |
| A function runs more or fewer times than expected | The engine may call a function zero, one or many times, in any order; mark pure functions `Deterministic()` and keep side effects idempotent |
| `acme:vat(...)` works in one run and `XEXT0016` in another | The transformation has no `Services` (or a provider without the type); a per-transformation provider is not inherited by `fn:transform` |
| A stylesheet function with the same name is called instead of the host function | `override-extension-function` defaults to `yes`; write `no` on the declaration |

Every XEXT code can be provoked from tests (`Troubleshooting_EveryXextCodeCanBeProvoked`).

## Worked example: invoices

A host with tenants, a per-tenant VAT rate source, and a stylesheet that renders invoice lines. The function set is built once per application, the stylesheet is compiled once, and every request runs its own transformation with the tenant's services.

```csharp
public sealed record Rate(string Country, decimal Value);

public interface IRateSource { decimal VatRate(string country); }

public sealed class TenantRates(IReadOnlyList<Rate> rates) : IRateSource
{
    public decimal VatRate(string country) =>
        rates.FirstOrDefault(r => r.Country == country)?.Value ?? throw new KeyNotFoundException(country);
}

[XPathNamespace("urn:acme:invoice")]
public static class InvoiceFunctions
{
    [XPathFunction("vat-rate")]
    public static decimal VatRate(ExtensionContext context, string country) =>
        context.GetRequiredService<IRateSource>().VatRate(country);         // the tenant's rates, supplied per transformation

    [XPathFunction("money", Deterministic = true)]
    public static string Money(decimal amount, string? currency = null) =>
        amount.ToString("N2", CultureInfo.InvariantCulture) + " " + (currency ?? "CZK");

    [XPathFunction("audit")]
    public static void Audit(ExtensionContext context, string text) => context.Message("audit: " + text);
}
```

Host code:

```csharp
// once per application
ExtensionFunctionSet functions = new ExtensionFunctionSetBuilder()
    .Type(typeof(InvoiceFunctions))                       // static class: the non-generic overload
    .Build();
functions.Warmup();

const string stylesheet = """
    <xsl:stylesheet version="3.0" xmlns:xsl="http://www.w3.org/1999/XSL/Transform"
                    xmlns:xs="http://www.w3.org/2001/XMLSchema"
                    xmlns:inv="urn:acme:invoice" exclude-result-prefixes="inv xs">
      <xsl:output method="text"/>
      <xsl:template match="/invoice">
        <xsl:variable name="rate" select="inv:vat-rate(@country)"/>
        <xsl:for-each select="line">
          <xsl:value-of select="@item || ': ' || inv:money(xs:decimal(@net) * (1 + $rate), @currency)"/>
          <xsl:text>&#10;</xsl:text>
        </xsl:for-each>
        <xsl:sequence select="inv:audit('rate ' || $rate || ' applied')"/>
      </xsl:template>
    </xsl:stylesheet>
    """;
XsltExecutable executable = new XsltCompiler(new XsltCompilerOptions { ExtensionFunctions = functions })
    .Compile(new Uri("file:///acme/invoice.xsl"), new MemoryStream(Encoding.UTF8.GetBytes(stylesheet)));

// once per request: the executable is shared, the transformation and the services are not
string Render(string xml, IRateSource rates, List<string> log)
{
    XsltTransformation t = executable.CreateTransformation();
    t.InitialContextItem = XdmTreeBuilder.Parse(xml).Root;
    t.ServiceProvider = new Provider(rates);                    // IServiceProvider: the tenant's services
    t.MessageHandler = log.Add;                          // receives ExtensionContext.Message and xsl:message
    return t.Transform().Serialize();
}
```

For `<invoice country="CZ"><line item="Widget" net="100" currency="CZK"/><line item="Gadget" net="250.50"/></invoice>` and a tenant whose CZ rate is 0.21, `Render` returns

```
Widget: 121.00 CZK
Gadget: 303.11 CZK
```

and `log` holds `audit: rate 0.21 applied`. The same executable rendered concurrently for two tenants with rates 0.10 and 0.20 gives `110.00 / 275.55` and `120.00 / 300.60`. For an unknown country the host's `KeyNotFoundException` becomes `XEXT0001` (the message has the function and the exception type only). Note `xs:decimal(@net)`: an untyped attribute in arithmetic would be a `double`, which is not accepted for a `decimal` parameter.

`Provider` in these samples is a trivial `IServiceProvider` that returns the object it holds for a requested type; in an application it is the scope of your container.

## What is not supported

- **Extension instructions** (`extension-element-prefixes`, vendor extension elements): not planned. EXSLT and `saxon:` are not provided; `exsl:node-set` is the engine's own.
- **Async functions.** `Task`/`ValueTask` are rejected (`XEXT0011`).
- **`ulong` and `BigInteger`** parameters and results (`XEXT0010`).
- **`System.Xml.Linq` and `XmlNode`** are not mapped; return `XdmNode`/`XdmDocument` built with `XdmTreeBuilder`, or write a mapper.
- **Per-transformation replacement of implementations** (only data: `Services`, `CancellationToken`, parameters).
- **Schema types in signatures.** Only built-in XDM types; a user-defined schema type name is `XEXT0010` until signatures can refer to schema types ([schema-design.md](schema-design.md)).
- **XQuery:** a module loaded from an XSLT run with `fn:load-xquery-module` receives no host functions (an XQuery host gets the dynamic-visible subset, see [Using the set from XQuery](#using-the-set-from-xquery)); static typing and extension instructions are not provided.
- **Nested `fn:transform` runs** receive neither the function set nor `Services`.
- **Source generator** for the invokers and NativeAOT: not a target (the reflection invoker is the fallback).
- **A dedicated exception for argument errors:** throw `XPathDynamicException` with the code you need.

## Where things live

| What | Where |
| --- | --- |
| Public API | `src/Xslt.XPath/Extensions/` (`ExtensionFunctionSetBuilder`, `ExtensionFunctionSet`, `ExtensionFunctionDescriptor`, `ExtensionFunctionOptions`, `ExtensionContext`, `ExtensionTypeMapper<T>`, attributes, `ExtensionErrorCodes`) |
| XSLT binding | `XsltCompilerOptions.ExtensionFunctions`, `XsltTransformation.ServiceProvider`, `XsltTransformation.CancellationToken` |
| The tests of this guide | `tests/Xslt.Transform.Tests/Extensions/DocumentationExamplesTests.cs` |
| Behaviour tests | `tests/Xslt.XPath.Tests/Extensions/`, `tests/Xslt.Transform.Tests/Extensions/`, `tests/Xslt.Transform.Tests/Streaming/ExtensionStreamabilityTests.cs` |
| Runner fixtures | `XsltRunner --extension-fixtures` ([testing.md](testing.md)) |
| Design, decisions, measurements | [extension-functions-design.md](extension-functions-design.md), [benchmarking.md](benchmarking.md) |
