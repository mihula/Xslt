# Host extension functions: design

A host application registers well-controlled C# functions and existing XSLT, XPath and XQuery code calls them as `acme:slug($s)` without a rewrite. The call looks like any function call; the host decides what is exposed and nothing is callable unless it was registered. This document is the design and the reasons behind it. The reference for hosts is the user guide [extension-functions.md](extension-functions.md); the security model is in [security.md](security.md).

## 1. Requirements

| Use case | Example | Consequence for the design |
| --- | --- | --- |
| Pure function of atomic arguments | `acme:round-to($v, 2)`, `acme:iban-valid($s)` | Fast path, no context, may be called any number of times and in any order (deterministic flag) |
| Function with focus access | `acme:path()` reads the context item, position, size | Opt-in `ExtensionContext` parameter; the function then depends on the focus (matters for `use-when`, streaming and `xsl:evaluate`) |
| Side effects | audit log, counter, database write | Not optimisable: the engine may call a function zero, one or many times; flagged non-deterministic (the default) |
| Sequences, maps, arrays, nodes | `acme:customers($region)` returns `map(*)*` | Typed mapping (section 3) |
| Host services | tax rate service, repository | A service provider reachable through `ExtensionContext`, set per set and overridable per transformation |
| Legacy extension names | stylesheets that call `ext:foo(...)` | The host may register under any namespace URI a stylesheet already uses; no stylesheet change |
| Probing | `function-available('acme:slug')`, `use-when` | An extension function is available exactly when registered, also inside `use-when` |

Not provided: extension instructions (`extension-element-prefixes`, they stay `xsl:fallback` / XTDE1450, see [xslt-support.md](xslt-support.md)), async functions, a "bind by class name from the stylesheet" mechanism (a stylesheet never names a .NET type).

## 2. Architecture

The registry machinery already exists: `FunctionLibrary` is keyed by (expanded QName, arity) and takes an `XPathFunction` delegate plus an optional signature; `EvalCall` looks a function up and invokes it with the evaluated arguments, so no evaluator change is needed for the call path. What the feature adds is a typed C# front end that turns a .NET method into an `XPathFunction` plus `FunctionSignature`, the policy around it, and the places where the XSLT layer builds its own libraries.

- **Core model** (`Xslt.XPath/Extensions`): `ExtensionFunctionSetBuilder` (not thread-safe) builds an immutable, thread-safe `ExtensionFunctionSet` (`Describe()`, `Functions`, `Namespaces`, `Contains`, `Warmup()`); `ExtensionFunctionDescriptor` and `ExtensionFunctionOptions` carry the per-function metadata; `ExtensionContext` wraps the dynamic context so the engine can evolve; `ExtensionErrorCodes` holds the `XEXT*` codes. The set registers into `StaticContext` (`AddExtensionFunctions`, `WithExtensionFunctions`), so XPath, XSLT and XQuery share one registry. `StaticContext.WithVersion` replays host registrations, so host functions survive a language-version switch.
- **Registration styles:** typed delegates (`Function`, `Function<...>` up to 8 parameters), attribute discovery of one explicit type (`Type<T>()`, `[XPathNamespace]`, `[XPathFunction]`, `[XPathOptional]`), `AddAssembly(assembly, filter)` (the only scan, only when the host calls it), `MethodInfo` registration, and `XdmSequence` / `ISequence` parameters for raw, unconverted access. Optional C# parameters, `[XPathOptional]` and `params` produce one registration per arity (`params` is bounded by `MaxVariadicArity`, default 16; a call beyond the bound still works but has no function item).
A sketch of the delegate and attribute styles (the compiled, verified versions are in the user guide):

```csharp
// Built once, immutable and thread-safe afterwards.
var ext = new ExtensionFunctionSetBuilder()
    .Namespace("urn:acme:fn", ns => ns                                  // allow-list unit: a namespace URI
        .Function("slug", (string s) => s.Trim().ToLowerInvariant())     // typed delegate, signature inferred
        .Function("path", (ExtensionContext c) => c.Position))           // ExtensionContext is injected, not an XPath parameter
    .Type(new AcmeFunctions(tax))                                        // attribute discovery of ONE explicit type
    .Build();
var options = new XsltCompilerOptions { ExtensionFunctions = ext };      // per compiler
// XPath only:  StaticContext.CreateBuilder().AddExtensionFunctions(ext).Build()
```

```csharp
[XPathNamespace("urn:acme:fn")]
public sealed class AcmeFunctions(ITaxService tax)
{
    [XPathFunction("vat")]                                      // name defaults to the kebab-case of the method name
    public decimal Vat(decimal net, string? country = null)     // optional parameter: arities 1 and 2
        => net * tax.Rate(country ?? "CZ");
}
```

- **Identity** is namespace URI, local name and arity. A function must be in a non-empty namespace the host registered; the standard namespaces and the engine's own (`fn`, `xs`, `xsi`, `map`, `array`, `math`, `xsl`, `err`, `xml`, `local`, `exsl`) are reserved (`XEXT0012`, the same set as XTSE0080), so a host can never replace a built-in. `override-extension-function` on `xsl:function` decides between a stylesheet function and a host function of the same name (default `yes`: the stylesheet function wins).
- **Scope.** The set is bound per compiler (`XsltCompilerOptions.ExtensionFunctions`, `XQueryCompiler.ExtensionFunctions`, `StaticContext`), because XPST0017 and `function-available` are decided at compile time. Per transformation only data flows: `XsltTransformation.ServiceProvider`, `CancellationToken` and the parameters. A per-transformation replacement of implementations is not offered. The set belongs to the compilation, so every package and module sees the same functions; extension functions are not stylesheet components and have no `xsl:expose`.
- **Three libraries in XSLT.** The compile context registers the set into the run-time library, the `use-when` library (`StaticFunctions`) and, for visible functions, the library `xsl:evaluate` builds, so the three views cannot disagree. The signature is registered with `FunctionLibrary.RegisterSignature`, so `f#n`, `fn:function-lookup`, `instance of function(...)` and function coercion see real types; arguments are converted and results checked dynamically (the engine has no static typing).
- **Instances and lifetime.** The host supplies every instance; the engine never creates an object by reflection on its own (no activator, no factory type). Static methods and delegates need no instance. `Type<T>(instance)` is a shared singleton (thread-safe by contract). `Type<T>()` and `AddAssembly` ask the service provider at call time (`ExtensionContext.GetService`: the transformation's provider, cached per run, else the set's); no instance is the run-time error `XEXT0016`. `Type<T>(factory, ExtensionLifetime)` gives `Singleton`, `PerTransformation` (once per run, kept in the run host; outside a run it behaves as `PerCall`) or `PerCall`. One transformation calls functions on one thread; different transformations of one executable run concurrently.
- **Run host.** When a set is active, `XsltTransformation` creates one internal `ExtensionRunHost` per run and binds it as a reserved global variable (`urn:xslt-transform:internal`, `ext-host`), the same mechanism as the run holder; no field was added to the run state. It carries the run token, the `ExecutionBudget`, the per-transformation services, the access scope and the `xsl:message` sink, and owns the lifetime cache. Without a set nothing is allocated or bound.
- **Invokers.** At `Build()` each function gets a plan; the invoker is compiled lazily on the first call as an expression tree (`ExtensionInvokerMode.Compiled`, the default) and falls back to a reflection invoker where dynamic code is unavailable or when `InvokerMode(ExtensionInvokerMode.Reflection)` is chosen. A scalar parameter that already has the right item type is read directly (an item is its own singleton sequence), so a scalar call allocates the argument array the engine allocates anyway plus the result item.

## 3. Type mapping

Parameters are converted by the XPath 3.1 function conversion rules against the declared signature; results are converted back and checked against the declared return type. The full table is in the user guide. The design points:

- Integers map to the .NET integer types (a value that does not fit is FORG0001 for arguments); `ulong` and `BigInteger` are rejected (`XEXT0010`) although `xs:integer` can exceed 64 bits internally.
- `xs:date` maps to `DateOnly`, which has no timezone: the zone is dropped, a documented loss (use `XsDate` to keep it). `DateTimeOffset` needs a timezone and takes the implicit one for a value without.
- Occurrence `?` is `Nullable<T>` or a nullable-annotated reference type (the empty sequence is `null`); lambdas carry no return nullability, so a `null` result of an unannotated lambda is `XEXT0002`; `*` and `+` map to arrays, lists and `IEnumerable<T>` (enumerated once; a failure midway discards the partial output).
- Nodes map to `INode`, `XdmNode`, `XdmDocument`; `System.Xml.Linq` and `XmlNode` are not mapped (copying has a cost and an identity meaning) but a host can write an `ExtensionTypeMapper<T>`, registered before the functions that use the type. Records and POCOs are never mapped automatically.
- Declared types are built-in XDM types only: a user-defined schema type name in a signature is `XEXT0010`, so a signature can never silently change meaning once schema types are involved.
- Async methods (`Task`, `ValueTask`) are rejected at registration (`XEXT0011`); the engine never blocks on async code.

**Error codes.** A call of an unregistered function is XPST0017 (static; XTDE1425 at run time in backwards-compatible mode). Arguments that do not satisfy the signature are XPTY0004 (an untyped value that cannot be cast, FORG0001). A host exception becomes `XEXT0001`, catchable by `xsl:try` and XQuery `try/catch`; the default message names the function and the exception type only, never the exception message or a stack trace (`ExceptionDetail` raises this, `Full` adds the stack trace for debugging); the original exception is the `InnerException`. A host that wants its own code throws `XPathDynamicException(code, message)`, which passes through unchanged. A result that cannot be converted is `XEXT0002`. `XEXT0003` is raised for a call in `use-when` of a function that is not allowed there and for `ResolveReadAccess` / `OpenRead` by an untrusted function. `XSEC*` raised by host code (for example `SecurityPolicyException.Denied`) passes the adapter unchanged and is not catchable. The registration codes `XEXT0010` to `XEXT0015` and the run-time code `XEXT0016` are listed in the guide.

## 4. Security

Principles: nothing is callable unless the host registered it; the stylesheet never names a .NET type, assembly or method; the set is built from explicit types or delegates.

- **Opt-in.** `ExtensionFunctions` is null by default; behaviour without it is unchanged. There is no policy switch: `SecurityFeatures.ExtensionFunctions` exists in the enum but nothing reads it; the switch is the set itself.
- **Allow-list.** The unit is a namespace (`AllowNamespaces`); within it every function and arity is an explicit registration. `Type<T>()` registers only public methods carrying `[XPathFunction]`, never inherited `object` members, never `ref`/`out`/pointer/open-generic signatures (a build-time error with the method name). Registration of a type or an assembly is all or nothing.
- **Trust level.** The file and network policy governs what the engine reads on behalf of the stylesheet; it does not constrain what C# code does. Extension functions are trusted host code, and an untrusted stylesheet should only run against a set the host is willing to expose. A function registered `Trusted()` may read through the engine under the transformation's policy (`ExtensionContext.ResolveReadAccess`, `OpenRead`); an untrusted one is denied with `XEXT0003`.
- **Dynamic evaluation.** `xsl:evaluate`, `fn:transform` and `fn:load-xquery-module` take their text from data, so a function is hidden from them by default (`VisibleInDynamicEvaluation()` opts in). A hidden function in `xsl:evaluate` is XTDE3160 and is absent from `function-lookup` and `function-available` inside dynamic code. Nested `fn:transform` runs receive neither the set nor the services.
- **`use-when`.** Availability is true for registered functions; a call there is allowed only for functions that are deterministic, do not use the focus (or carry the explicit `AvailableInUseWhen`), otherwise `XEXT0003` at compile time.
- **Cancellation and time.** The wrapper of the run-time library polls the execution budget before every call (token and wall clock; XSEC0004 / XSEC0003, not catchable). `ExtensionContext.CancellationToken` is the run token; `CallTimeout` links a per-call token with `CancelAfter` and is cooperative only (synchronous host code that ignores the token cannot be interrupted). `ExtensionContext.Message(string)` routes to the transformation's message handler.
- **Trimming.** The registration entry points are annotated `[RequiresUnreferencedCode]` / `[RequiresDynamicCode]` because host types are analysed with reflection; there is no AOT-safe registration path. NativeAOT hosts use the built-in function library only. The guide describes what was checked.

## 5. Streaming, packages, `use-when`

- **Streaming.** The static analysis treats a call of an extension function as `Unknown`, and `Unknown` never produces an error, so a stylesheet that uses host functions is accepted and runs in memory. `ExtensionStreamability` is `Unclassified` (default) or `Motionless` (the function only reads its atomic arguments; checked at `Build()`: every parameter must be atomic, `XEXT0015` otherwise). The analyzer then treats the call like a built-in function with grounded, motionless operands and a grounded result; a function that declares an `ExtensionContext` is classified only over a grounded focus. Today the declaration only keeps the analysis from reporting `Unknown`: the streaming executor accepts no prefixed function in a streamed body, so even a `Motionless` call runs in memory and no node is ever handed to a host function while streaming.
- **Packages.** Every package compilation builds its compile context from the same options, so packages need no extra code. A precompiled package shared across compilers with different sets is the host's responsibility.
- **XSLT modes.** In 2.0 mode a missing function is XPST0017, in `version="1.0"` stylesheets XTDE1425 when evaluated; a registered function is called normally in both.

## 6. XQuery and schema interplay

- **XQuery.** `XQueryCompiler.ExtensionFunctions` (a plain `StaticContext` with `AddExtensionFunctions` works as well) is applied at `Compile` / `CompileLibrary` on a private copy of the library; null or empty takes no extra step. `declare function ns:f($x) external;` binds by expanded name and arity to the set; the declared types are applied on top of the host function's own signature (XPTY0004), and no binding is the static error XPST0017 at the declaration. Imported library modules inherit the set; a module loaded by `fn:load-xquery-module` inherits only `VisibleInDynamicEvaluation` functions (`ExtensionFunctionSet.DynamicSubset`), a module loaded from an XSLT run none. A plain XQuery or XPath run has no host object: no cancellation token, message sink or `Trusted` read access (`ResolveReadAccess` denies).
- **Schema.** Signature types are AST `SequenceType` QNames and arguments go through the normal conversion, so schema types could be supported later by the same path; today only built-in XDM types are known (`XEXT0010` for others). An extension function that receives a labelled (schema-annotated) atomic value directly, not through atomization, may need `XsAnnotated.Unwrap` ([schema-design.md](schema-design.md)).

## 7. Tests and gates

- **Unit tests:** `tests/Xslt.XPath.Tests/Extensions` and `tests/Xslt.Transform.Tests/Extensions` cover registration (duplicates, reserved namespaces, arities), the type mapping rows and error codes, discovery (rejected signatures), exception mapping and `ExceptionDetail`, `xsl:try`, cancellation and call timeouts, `function-available` / `function-lookup` / `instance of function(...)`, `use-when`, `xsl:evaluate` visibility, `override-extension-function` both ways, packages, per-transformation services, concurrent transformations on one executable and allocation per call (`GC.GetAllocatedBytesForCurrentThread`). `DocumentationExamplesTests` compiles and runs every sample of the guide and of the package readmes and asserts the documented output; `tests/Xslt.XQuery.Tests/ExtensionFunctionTests.cs` covers XQuery.
- **W3C suites.** Extension functions flip no W3C test: the one test with the dependency (`misc/catalog/catalog-010`) needs a vendor RELAX NG function. The tests that touch extension functions without the dependency (`fn/extension-functions`, `attr/version/version-013`, `decl/function/function-0109` to `0117`) pass and must not regress. The XSLT runner has `--extension-fixtures`: it registers `ExtensionFunctionFixtures.Set` (the namespace `urn:xslt-runner:ext-fixtures`) and a runner-owned mini catalog (`tools/XsltRunner/extension-catalog`, W3C catalog format, with the support-table value rule for `extension-function` dependencies) so the real runner path is exercised; it is never part of a baseline run. With `--streaming-execution` it also takes part in the differential streaming gate.
- **Gates for every change:** build with warnings as errors, the unit tests, the QT3 and XSLT baselines identical, the streaming differential unchanged, and the extension benchmark scenarios (group `ext`, one opt-in quick scenario) for anything touching `EvalCall`; see [benchmarking.md](benchmarking.md).
- **Performance facts.** After warm-up a string, long, int, double or bool function allocates exactly its result item; `ExtensionContext` (80 bytes) is created per call only for functions that declare it; `Warmup()` compiles every invoker (in parallel for sets of 8 or more functions); registration is not quadratic. The reflection invoker is about 4 times slower and allocates about 3 times more per call. Allocation tests assert these, so a regression fails a test rather than only a benchmark.

## 8. Known limitations

- `function-lookup` of a function hidden from dynamic code, used inside `xsl:evaluate`, returns the empty sequence, so calling the result is XPTY0004, not XTDE3160 (which is raised for a direct call of the hidden name).
- `function-available` is an XSLT function; a plain XPath host uses `function-lookup` or `ExtensionFunctionSet.Contains`.
- `fn:transform` nested runs do not inherit the set or the services; XQuery and plain XPath have no host object (token none, no policy).
- No `Action` (void) typed overloads (a void lambda goes through the `Delegate` overload); no per-function namespace override in `[XPathFunction]`; no `ExtensionArgumentException` (throw `XPathDynamicException` with the code you need).
- `ulong` and `BigInteger` are not mapped; `DateOnly` drops the timezone.

## 9. Planned

None scheduled. Possible follow-ups, if wanted: a source generator for the invokers (would also give an AOT-safe registration path), extension instructions on the same registry, a library struct for `xs:date` that keeps the timezone, and executing `Motionless` host functions in streamed bodies once the streaming executor accepts prefixed function calls ([streaming-execution.md](streaming-execution.md)).
