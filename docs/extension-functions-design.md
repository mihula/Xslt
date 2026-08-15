# Host extension functions: design (EX1)

Status: design; EX0 (core model) and EX3 (XSLT integration) are implemented, the other packages are not (EX3 listed below). Roadmap row: "Host extension functions" in [roadmap.md](roadmap.md). Facts below were checked against the code of this branch; anything not checked is marked *(unverified)*. Task ids EX0..EX9 are implementation tasks; "EX1" as a package name is this analysis only.

## Decisions (owner, 2026-11-12)

These answer open questions 2, 3, 4, 9, 10 and 11 of section 11 and override the proposals above where they differ. Questions 1, 5, 6, 7, 8, 12 and 13 stay open.

1. **Object lifetime (question 2).** The host supplies instances. Lifetime beyond that is per transformation, through a service provider the host passes in (`ExtensionContext.Services`, set per transformation by the XSLT integration). The engine never creates objects by reflection on its own: there is no factory type, no activator, no `Type<T>()` that instantiates. Static methods and singletons (a delegate bound to a host instance) work without a provider. Thread-safety of host objects stays with the host.
2. **Async and node mapping (questions 3, 4).** Methods returning `Task` or `ValueTask` (also `Task<T>`, `ValueTask<T>`) are rejected at registration with a clear error (`XEXT0011`); the engine does not block on them. XDM nodes (`INode`, `XdmNode`, `XdmDocument`) are the default node mapping. `System.Xml.Linq` types (`XElement`, `XNode`) are mapped only through explicit converters the host asks for.
3. **Errors and `use-when` (questions 10, 11).** A host exception becomes `XEXT0001` (no stack trace by default; `ExceptionDetail` raises it) and is catchable by `xsl:try`/`xsl:catch` and XQuery `try/catch`. The code family stays `XEXT*`. Extension functions in `use-when` are allowed only for functions the host marks deterministic (and that do not use the focus); availability checks (`function-available`) work for every registered function.
4. **NativeAOT (question 9).** Not a target. JIT expression-tree invokers as designed; a reflection invoker is kept as a fallback (selected by `ExtensionInvokerMode.Reflection`, and used automatically when dynamic code is not available) because it is cheap.

EX0 (core model, implemented) follows these decisions: `Xslt.XPath.Extensions` (`ExtensionFunctionSetBuilder`, `ExtensionFunctionSet`, `ExtensionFunctionDescriptor`, `ExtensionContext`, `ExtensionErrorCodes`), delegate registration for string, double, long, int, decimal, bool, `IItem`, `ISequence`, `XdmSequence` and arrays or sequences of the scalar ones, `RawFunction`, `StaticContext.AddExtensionFunctions` / `WithExtensionFunctions` and `XsltCompilerOptions.ExtensionFunctions` (data only until EX3). The error codes in use: `XEXT0001` host failure, `XEXT0002` result not convertible, `XEXT0003` denied (EX3/EX4), `XEXT0010` unsupported type, `XEXT0011` async, `XEXT0012` reserved namespace, `XEXT0013` duplicate, `XEXT0014` not in the allow-list, `XEXT0015` invalid registration.

## 1. Requirements and use cases

Goal: a host application registers well-controlled C# functions and existing XSLT and XPath code (and later XQuery) calls them as `acme:slug($s)` without a rewrite. The call looks like any function call; the host decides what is exposed.

| Use case | Example | Consequence for the design |
| --- | --- | --- |
| Pure function of atomic arguments | `acme:round-to($v, 2)`, `acme:iban-valid($s)` | Fast path, no context, may be called any number of times and in any order (deterministic flag) |
| Function with focus access | `acme:path()` reads the context item, position, size | Opt-in `ExtensionContext` parameter; the function then depends on the focus (matters for streaming and `xsl:evaluate`) |
| Side effects | audit log, counter, database write | Not optimisable: the engine may call a function zero, one or many times (templates are not ordered, `xsl:variable` may be skipped); must be documented and flagged `Deterministic = false` (default) |
| Returns sequences, maps, arrays, nodes | `acme:customers($region)` returns `map(*)*`, `acme:parse-edi($s)` returns a document | Type mapping in section 3 |
| Host services (DI) | tax rate service, repository | `IServiceProvider` reachable through `ExtensionContext.Services`, set per compiler and overridable per transformation |
| Legacy extension names | stylesheets that call `ext:foo(...)` and are now fixed in one place | The host may register under any namespace URI the stylesheet already uses; no stylesheet change |
| Probing | `function-available('acme:slug')`, `use-when` | An extension function is available exactly when registered (also inside `use-when`) |

Out of scope for the first version: extension instructions (`extension-element-prefixes`, they stay `xsl:fallback`/XTDE1450, see [xslt-support.md](xslt-support.md)), async functions, a Java-style "bind by class name from the stylesheet" mechanism (the stylesheet never names a .NET type, see section 4).

## 2. What exists today (verified)

| Fact | Where |
| --- | --- |
| `FunctionLibrary` is public: `Register(QName, min, max, XPathFunction)`, `RegisterSignature(QName, arity, FunctionSignature)`, `TryGet`, `Clone`. Keyed by (expanded QName, arity); `maxArgs < 0` registers a variadic function. `delegate ISequence XPathFunction(DynamicContext, ISequence[])` receives raw, unconverted arguments. | `src/Xslt.XPath/Functions/FunctionLibrary.cs` |
| Built-in functions convert their own arguments (`Conv.StringOpt`, `DoubleOpt`, ...); the evaluator does not use signatures for calls: `EvalCall` looks the function up (`c.Functions.TryGet`), evaluates the arguments into a new `ISequence[]` and invokes it. Signatures are only used for function items (`f#n`, `function-lookup`, dynamic calls) through `BuiltInFunctionItem`, which coerces with `Coercion.Coerce`. | `XPathEvaluator.EvalCall`, `FunctionItemFactory.Lookup`, `Coercion.cs` |
| `StaticContext.WithFunction` / `Builder.AddFunction` clone the library and register; `WithVersion` replays host registrations (`_custom`) on another version's library, so host functions survive a language-version switch. | `StaticContext.cs`, `FunctionLibrary.WithVersion` |
| Unknown function: XPST0017 at compile time (checker) or run time. XSLT backwards-compatible mode instead binds an unknown prefixed function to XTDE1425 at run time. | `XPathExpression.Compile`, `Static/FallbackFunctions.cs` |
| `function-available` (XSLT) is `library.TryGet` over the library in force (arity 0..64 when no arity is given); in `use-when` the same function exists in `StaticFunctions` (arity 0..16). Both use a different library from the run-time one: `CompileContext.StaticFunctions` is `FunctionLibrary.Default.Clone()` plus a few additions, `CompileContext.Functions` is the XSLT library. | `Functions/Xslt/SystemFunctions.cs`, `Static/UseWhen.cs`, `Compilation/CompileContext.cs` |
| `xsl:evaluate` builds its own library: `Default31` plus an allow-list of XSLT functions plus public stylesheet functions. Host functions are therefore invisible to dynamic code until a rule adds them. | `Evaluate/EvaluateInstruction.cs` (`AllowedFunctions`, `BuildLibrary`) |
| Stylesheet functions go through `FunctionSlot`/`RegisterSlot` into the same library; a reserved namespace is XTSE0080. `override-extension-function` is parsed and validated (XTSE0020 against `override`) but has no effect because no extension function exists. | `Functions/User/UserFunctions.cs`, `Static/Validator.S1.cs` |
| Packages: each `xsl:use-package` scope gets `cc.Functions.Clone()` plus `xsl:original`; everything else shares `cc.Functions`. | `Packages/PackageCompiler.cs` |
| Precedent for a built-in "extension" function: `exsl:node-set` registered in `RegisterS8e`. | `Functions/Xslt/XsltFunctionSet.S8e.cs` |
| Host seam already present: `IFunctionItemResolver` (named function references to host functions, default resolves nothing) and `DynamicContext` hooks. `XsltCompilerOptions` is a `sealed partial class` extended by tagged partial files; `XsltTransformation` likewise. | `Evaluation/Hooks.cs`, `XsltCompilerOptions.*.cs` |
| One transformation runs on one worker thread; `XsltExecutable` is shared by many threads. No `CancellationToken` exists anywhere in `src`. `xsl:try` catches `XPathErrorException` only (when `ErrorCodes.IsCatchable`). | `XsltTransformation.cs`, `Try/`, grep |
| The signature table (`SignatureData`, `SignatureParser`) is `internal`; `FunctionSignature(SequenceType[], SequenceType)` is public and its types are AST `SequenceType` (QName + occurrence), so a user-defined type name is representable. | `Functions/Signatures/`, `Xdm/Functions/XdmFunctionItem.cs` |
| XDM values: `XsString`, `XsBoolean`, `XsInteger` (`long` based: unverified for values beyond `long`), `XsDecimal`, `XsDouble`, `XsFloat`, `XsAnyUri`, `XsQName`, temporal types, `XdmMap`/`XdmArray` (immutable, `Put`, `XdmArray.Of`), `INode`, `XdmSequence` (struct). Sequences are flat; an item is its own singleton sequence. | `src/Xslt.XPath/Xdm/` |

Conclusion: the registry machinery is almost enough. What is missing: a typed C# front end that turns a .NET method into (`XPathFunction`, `FunctionSignature`), the policy around it, and the places where the XSLT layer builds private libraries (`StaticFunctions`, `EvaluateInstruction`, package scopes).

## 3. Public API proposal

New public namespace `Xslt.XPath.Extensions` in `Xslt.XPath` (so the XPath-only host, XSLT and XQuery share it). Everything is registered into a `FunctionLibrary` plus `RegisterSignature`; no evaluator change is needed for the call path.

```csharp
// Build once, immutable and thread-safe afterwards.
var ext = new ExtensionFunctionSetBuilder()
    .Namespace("urn:acme:fn", ns => ns                       // allow-list unit: a namespace URI
        .Function("slug", (string s) => Slugger.Make(s))       // typed builder, signature inferred
        .Function("round-to", (decimal v, int places) => Math.Round(v, places))
        .Function("path", (ExtensionContext c) => c.ContextItem is INode n ? NodePath.Of(n) : "")
        .Function("customers", (string region) => repo.Find(region),   // IEnumerable<Customer> -> map(*)*
                  f => f.Returns("map(xs:string, item()*)*").Deterministic(false))
        .Type<AcmeFunctions>())                                // attribute discovery of ONE explicit type
    .Services(serviceProvider)                                 // optional DI root
    .Build();

var options = new XsltCompilerOptions { ExtensionFunctions = ext };       // per compiler
var compiled = new XsltCompiler(options).Compile(baseUri, stream);
var t = compiled.CreateTransformation();
t.Services = scopedProvider;                                              // per transformation (optional)
t.CancellationToken = ct;                                                 // per transformation (optional)
// XPath only:  StaticContext.CreateBuilder().AddExtensionFunctions(ext).Build()
```

Attribute discovery (opt-in per type, never an assembly scan unless the host calls `AddAssembly(asm, filter)`):

```csharp
[XPathNamespace("urn:acme:fn")]
public sealed class AcmeFunctions(ITaxService tax)             // instance: lifetime chosen at registration
{
    [XPathFunction("vat")]                                      // name defaults to kebab-case of the method name
    public decimal Vat(decimal net, string? country = null)     // optional parameter -> arities 1 and 2
        => tax.Rate(country ?? "CZ") * net;

    [XPathFunction("concat-all")]
    public string ConcatAll(params string[] parts) => string.Concat(parts);   // variadic, see below

    [XPathFunction("sum-weights", Streamability = ExtensionStreamability.Motionless)]
    [return: XPathType("xs:double")]
    public double Sum(IReadOnlyList<double> weights) => weights.Sum();
}
```

Registration rules:

- **Identity**: namespace URI + local name + arity. Optional C# parameters, nullable trailing parameters with `[XPathOptional]` and `params` arrays produce one registration per arity (the same way `SignatureParser` expands `[optional]` parameters). `params` is bounded (`MaxVariadicArity`, default 16, signatures are registered per arity as for `fn:concat`); the variadic delegate is registered with `maxArgs < 0` so the function stays callable beyond the declared bound with an unnamed signature *(function items beyond the bound: open question 7)*.
- **Namespaces**: a function must be in a non-empty namespace the host registered. Registering in `fn`, `xs`, `map`, `array`, `math`, `xsl`, `err`, `xml` or `xsi` namespaces, or in any namespace already used by the engine (`exsl` unless the host chooses to replace it), is a build-time `ArgumentException` (same reserved set as XTSE0080, `UserFunctions.ReservedNamespaces`). Duplicate (namespace, name, arity) in one set is an error.
- **Typed builder**: `Function<...>(string name, Delegate | Func<...>)` for up to 8 parameters (typed overloads, no boxing) plus `Function(string name, Delegate d)` that reads the delegate's `MethodInfo`. `ExtensionContext` as the first parameter is injected and is not an XPath parameter. `.Returns("xs:string*")` / `[XPathType("...")]` overrides the inferred XDM type (needed for `object`, `IEnumerable<object>`, user-defined types, `element(...)`).
- **Raw escape hatch**: `RawFunction(name, min, max, Func<ExtensionContext, ISequence[], ISequence>, FunctionSignature?)` for hosts that want full control (maps directly to `FunctionLibrary.Register`).
- **Instances and state**: static methods need none. Instance methods are bound to an instance (`Type<T>(T instance)`, shared, must be thread-safe) or to a lifetime: `Singleton` (default for instances passed in), `PerTransformation` (created by `Func<IServiceProvider, T>` once per run and cached in the run state), `PerCall`. The engine calls functions of one transformation on one thread, never concurrently *(verified: one worker thread per `Transform()`)*; across transformations of one `XsltExecutable` they can run concurrently, so singletons must be thread-safe. The builder produces an immutable `ExtensionFunctionSet`; nothing in it changes after `Build()`.
- **Scope**: per compiler (`XsltCompilerOptions.ExtensionFunctions`, copied into the executable like `Security`) is the primary and only binding point, because XPST0017 and `function-available` are decided at compile time. Per transformation only data flows: `XsltTransformation.Services`, `CancellationToken`, and the transformation parameters. A per-transformation replacement of implementations is not offered (open question 6).
- **`ExtensionContext`** (a public sealed class wrapping `DynamicContext`, so the engine can evolve): `ContextItem`, `Position`, `Size` (throw XPDY0002 when absent, exactly like `Conv.ContextItem`), `StaticBaseUri`, `CurrentDateTime`, `ImplicitTimezone`, `Services`, `CancellationToken`, `Message(string)` (routes to the transformation's message handler, so a function does not write to the console), `FunctionName`. Using it marks the function `UsesFocus` (default inferred from the parameter presence).

Metadata per function (builder or attribute): `Deterministic` (default false, enables caching/hoisting later), `Streamability`, `VisibleInDynamicEvaluation` (default false), `AvailableInUseWhen` (default: availability yes, calls only if `Deterministic` and `UsesFocus` is false), `Description` (shown in the exceptions and in a dump of the set).

## 4. Type mapping XDM and .NET

Parameters are converted by the XPath 3.1 function conversion rules against the declared signature; results are converted back and checked against the declared return type. The conversion code is generated once per function (section 6).

| XDM type | .NET parameter/return types | Notes |
| --- | --- | --- |
| `xs:string` | `string` | `xs:untypedAtomic` and `xs:anyURI` are accepted (conversion rules); a returned `null` is an error unless the type is optional |
| `xs:boolean` | `bool` | |
| `xs:integer` | `long`, `int`, `short`, `byte`, `sbyte`, `uint`, `ushort`; `ulong` and `BigInteger` only if `XsInteger` is unbounded *(unverified, today `long`)* | A value that does not fit the .NET type is FORG0001 (arguments) or XPTY0004 (result) |
| `xs:decimal`, `xs:double`, `xs:float` | `decimal`, `double`, `float` | numeric promotion integer -> decimal -> float -> double as in the rules; a `double` parameter accepts an integer argument |
| `xs:anyURI` | `Uri` (valid absolute or relative) or `string` with `[XPathType("xs:anyURI")]` | |
| `xs:QName` | `Xslt.XPath.Xdm.QName` | namespace bindings of the call site are not needed, the value is expanded |
| `xs:dateTime`, `xs:date`, `xs:time` | `DateTimeOffset`, `DateOnly`, `TimeOnly` | a value without timezone takes the implicit timezone of the dynamic context for `DateTimeOffset`; `xs:date` has no `DateOnly` timezone (the zone is dropped, documented loss); a raw `XsDateTime` can be requested instead |
| `xs:dayTimeDuration`, `xs:yearMonthDuration`, `xs:duration` | `TimeSpan` for dayTime; `XsDuration` for the others | no faithful .NET type for months |
| `xs:base64Binary`, `xs:hexBinary` | `byte[]`, `ReadOnlyMemory<byte>` | |
| `xs:anyAtomicType`, `item()`, `item()*`, `node()*` | `IAtomicValue`, `IItem`, `ISequence`, `XdmSequence`, `INode`; `object` for atomics with dynamic mapping (string, bool, long, decimal, double, DateTimeOffset, ...) | `ISequence`/`XdmSequence` parameters are the raw, unconverted path and need an explicit `[XPathType]` |
| Occurrence `?` | `Nullable<T>`, or a reference type annotated nullable (`string?`) | empty sequence <-> `null` |
| Occurrence `*`, `+` | `T[]`, `IReadOnlyList<T>`, `IEnumerable<T>`, `List<T>`, `ImmutableArray<T>`, `XdmSequence` | arguments are materialised lists (the engine already holds an array, `IReadOnlyList<T>` over an atomic type allocates only the converted array); return `IEnumerable<T>` is enumerated once into a builder (lazy results are not streamed into the evaluator; a function that throws midway raises the mapped error, partial output is discarded). `+` with an empty result is XPTY0004 |
| Nodes | `INode`, `XdmNode`, `XdmDocument`; `element()`, `attribute()` etc. via `[XPathType]` with a node kind check | A returned node keeps its identity and document order. `System.Xml.Linq` and `XmlNode` are not mapped in v1 (copying has a cost and an identity meaning; open question 4). A host may return a freshly built `XdmDocument` (e.g. from `XdmTreeBuilder`) |
| `map(K, V)` | `XdmMap`; `IReadOnlyDictionary<string, T>`, `Dictionary<string, T>` for `map(xs:string, T)` | values converted by their own mapping; return maps are copied into an `XdmMap` |
| `array(T)` | `XdmArray`; `IReadOnlyList<T>` only with `[XPathType("array(*)")]` (otherwise a list means a sequence) | |
| `function(...)` | `XdmFunctionItem`, or a typed delegate `Func<...>` | a function item passed in becomes a delegate that calls it with the argument conversion of its own signature; callbacks run on the same thread inside the same transformation |
| no value | `void` returns the empty sequence | `Task`, `Task<T>`, `ValueTask`, `async` methods are rejected at `Build()` (open question 3) |
| Records and POCOs | not mapped automatically | a host maps to `XdmMap` itself (function returns `XdmMap`) or registers a mapper (`ExtensionTypeMapper<T>`, part of task EX1') |

Declared types are AST `SequenceType` values with QNames, so a host can declare `acme:money` (a user-defined schema type) as the XDM type of a `decimal` parameter. Until schema awareness exists the engine knows only built-in types; an unknown type name in a signature is a build-time error (`XEXT0010`) so a signature can never silently mean something else after the schema work (section 8).

**Function conversion rules and error codes** (checked by the generated adapter, in this order): argument count (cannot happen for a statically bound call; a dynamic call with the wrong arity is FOAP0001 as for every function item); cardinality and type of each argument per the conversion rules (atomization, `xs:untypedAtomic` cast to the declared type, numeric and URI promotion; failure XPTY0004; an untyped value that cannot be cast, FORG0001); XSLT 1.0 compatibility mode (`XPath10Compat.ConvertArguments` already runs before every call, so first-item reduction applies as for built-ins). The result is checked against the declared return type (cardinality and type: XPTY0004; the message says it is the result of an extension function). The error-code policy for XSLT:

| Situation | Code |
| --- | --- |
| Call of an unregistered function | XPST0017 (static); in backwards-compatible mode XTDE1425 at run time (existing behaviour, `FallbackFunctions`) |
| `function-available` with an invalid or unbound QName | XTDE1400 (existing, tests `extension-functions-0103`, `-0104`) |
| Arguments do not satisfy the declared signature | XPTY0004; the host may throw `ExtensionArgumentException` to raise XTDE1420 for its own additional rules |
| Host code threw | `XEXT0001` (new, a project code like `XSEC0001`), message "Extension function acme:slug#1 failed" plus exception type; details per `ExceptionDetail` option (section 5); the original exception is the `InnerException` |
| Host code wants a specific code | throw `XPathException(code, message)` (code is a string): passes through unchanged and is catchable by `xsl:try` |
| Result not convertible (unmapped type, null for a mandatory result) | `XEXT0002` |
| Denied by policy (not allow-listed, dynamic evaluation, `use-when`) | `XEXT0003` at run time; XPST0017 where the function is simply invisible (section 5) |

**Use of the static signature**: (1) the signature is registered with `FunctionLibrary.RegisterSignature`, so `f#n`, `fn:function-lookup`, `instance of function(xs:string) as xs:string` and coercion of function arguments (`Coercion.CoerceFunction`) see real types; `fn:function-arity` and `fn:function-name` need nothing extra; (2) `function-available($name, $arity)` and `fn:function-lookup` answer true exactly for registered arities; (3) the same `ExtensionFunctionSet` is the single source for the XSLT library, the `use-when` library and (if allowed) the `xsl:evaluate` library, so the three views cannot disagree; (4) the static type of arguments is not inferred by the engine (it has no static typing), so the signature is enforced dynamically only, which is what the specification requires.

## 5. Security

Principles: nothing is callable unless the host registered it; the stylesheet never names a .NET type, assembly or method (no `clr-namespace:` binding, no reflection from XPath); the set is built from explicit types or delegates.

- **Opt-in**: `XsltCompilerOptions.ExtensionFunctions` is null by default. Behaviour without it is unchanged (the 2.0/3.0 gates must stay identical).
- **Allow-list**: the unit is a namespace; within it, every function and arity is an explicit registration. `ExtensionFunctionSetBuilder.Type<T>()` registers only public methods carrying `[XPathFunction]`, never all public methods, never inherited `object` members, never methods with `ref`/`out`/pointer/generic-open signatures (build-time error with the method name). `AddAssembly(assembly, predicate)` is the only scan and the host must call it; the result is logged by `ExtensionFunctionSet.Describe()` (a deterministic listing for audit and golden tests).
- **Mapping of exceptions**: any `Exception` except `OperationCanceledException`, `OutOfMemoryException`, `StackOverflowException`, `ThreadAbort`-like fatal ones becomes `XEXT0001` (catchable). The XPath message contains the function name and the exception type name by default; `ExceptionDetail = TypeAndMessage` adds `Message`; `Full` adds the ToString (stack trace) and is documented as a debugging aid. The default never copies a stack trace or an inner message into an XSLT error or into `xsl:message`. The original exception is always kept as `InnerException` of the thrown engine exception for in-process logging. `OperationCanceledException` is not an `XPathErrorException`, so `xsl:try` cannot catch it *(verified: only `XPathErrorException` is caught)*; it propagates out of `Transform()`.
- **Cancellation and time**: no engine-wide cancellation exists today *(verified)*. EX4 adds `XsltTransformation.CancellationToken` stored on the run state and exposed through `ExtensionContext.CancellationToken`, checked before each extension call (and by `xsl:iterate`/recursion guard hooks if the owner wants a general feature, see question 8). `ExtensionFunctionOptions.CallTimeout` creates a linked token with `CancelAfter` per call; it is cooperative only: synchronous host code that ignores the token cannot be interrupted (no thread aborts). Host functions doing I/O are expected to take the token.
- **Interplay with `XsltSecurityOptions`**: the file/network policy does not apply to what host code does ([security.md](security.md): resolvers supplied by the host are trusted). Extension functions get the same trust level; the document says so explicitly. `ExtensionContext` offers `ResolveReadAccess(Uri)` that applies the transformation's `FileAccess` policy so a well-behaved function can honour it *(optional, EX4)*. `XsltSecurityOptions` gets no new switch: the switch is `ExtensionFunctions == null`. An untrusted stylesheet running with a host set is the host's decision, stated in the threat model (a stylesheet author can call anything registered).
- **Dynamic evaluation**: `xsl:evaluate`, `fn:transform` and `fn:function-lookup` take their text from data. Default `VisibleInDynamicEvaluation = false` per function (or per namespace): `EvaluateInstruction.BuildLibrary` copies only visible extension functions, so an untrusted string cannot reach a function the host did not mark; a hidden function in a dynamic expression is XPST0017/XTDE3160, as for a private stylesheet function. `fn:function-lookup` in static code is unrestricted for visible functions. With `AllowDynamicEvaluation = false` nothing changes (the instruction is off).
- **`use-when`**: availability is true for registered functions; a call inside `use-when` is allowed only for functions flagged deterministic with no focus use and `AvailableInUseWhen`; otherwise `XEXT0003` at compile time (a `use-when` expression must not depend on the run).
- **Fn-reserved and shadowing**: a host cannot replace a built-in; `override-extension-function` on `xsl:function` decides between a stylesheet function and a host function with the same name (default `yes`: the stylesheet function wins; `no`: the host function wins and the declaration is dropped). Tests `function-0109`..`0117` already exercise the attribute syntax.

## 6. Performance

- No reflection per call: at `Build()` each function gets one compiled invoker `Func<ExtensionContext, ISequence[], ISequence>` built with expression trees (or `Delegate.CreateDelegate` for plain static methods with identity-mapped parameters); the adapter is registered as the `XPathFunction`. Compilation is lazy on first call (a `Lazy` per function) so building a large set does not cost start-up; `ExtensionFunctionSet.Warmup()` compiles all. Expression-tree compilation is not AOT friendly *(NativeAOT status of the product is unverified, open question 9)*; the fallback is a reflection invoker, selected by a switch, plus a later source generator.
- Per call the engine already allocates the `ISequence[]` of arguments (`EvalCall`, verified) and does a dictionary lookup keyed by (QName, arity); the adapter adds no allocation for scalar parameters: an argument that is already the right item type (`args[i] is XsString s`) is read directly because an item is its own singleton sequence; only conversion paths (untyped cast, promotion) go through `Coercion`. Results of `string`, `bool`, `long`, `double`, `decimal` map to `XsString.Of`, `XsBoolean.Of`, `XsInteger.Of` (small values cached) with no intermediate objects. Sequence parameters allocate one typed array/list; sequence results use `Seq.Builder`.
- Contexts: `ExtensionContext` is a lightweight struct-like wrapper created once per call only when the function declares it (a `UsesFocus` flag decides; most functions skip it).
- Benchmarks (EX9): extension call versus an equivalent built-in (`fn:upper-case`) and an `xsl:function` at 1e6 calls, allocation per call (target: scalar function no more than the built-in plus the result item), cold start of `Build()` with 200 functions. Gate: no regression of the existing benchmark baseline (see [benchmarking.md](benchmarking.md)).

## 7. Streaming, packages, `use-when`

- **Streaming**: the static analysis treats a call of an extension function as `Unknown` and `Unknown` never produces an error ([streaming-analysis.md](streaming-analysis.md): "Doubtful means accepted"; rule table row `FunctionCall`). So a stylesheet that uses host functions is accepted by default and runs in memory (the streaming executor falls back, [streaming-execution.md](streaming-execution.md)). A host may declare `Streamability`: `Unclassified` (default, Unknown), `Motionless` (the function only reads its atomized arguments; analysed like a built-in function with grounded, motionless operands and a grounded, motionless result; function with a node parameter is rejected for this category at `Build()` unless the parameter is atomic). Passing a streamed node (cursor `StreamNode`) to a host function requires materialising the subtree: until the streaming executor offers it, the executor treats a call with node arguments as non-streamable and falls back *(owner decision, question 5)*. The streaming gate (`--streaming-execution`) must stay identical.
- **Packages and modules**: the set belongs to the compilation (`CompileContext`), so every package, included and imported module and `xsl:use-package` sees the same functions; there is no per-package set and no `xsl:expose` for extension functions (they are not stylesheet components). `xsl:original`/override handling of `xsl:function` is untouched. A package compiled separately and shared across compilers with different sets is the host's responsibility: the compiled `XsltExecutable` records the set identity; EX3 checks that `use-package` of a pre-compiled package fails clearly if it called a function the importing set lacks *(precompiled packages are not a feature of this engine today, unverified)*.
- **`use-when` and static parameters**: see section 5; `function-available` in `use-when` is true for registered functions (this is the typical way stylesheets branch on extension availability, W3C tests `extension-functions-0101`/`0102`).
- **XSLT 2.0 mode and backwards-compatible mode**: unchanged. In 2.0 mode a missing function is XPST0017 or, in `version="1.0"` stylesheets, XTDE1425 when evaluated; a registered function is called normally.

## 8. Interop with XQuery and schema work

- **XQuery**: `XQueryCompiler.StaticContext` is an XPath `StaticContext` *(verified)*, so `StaticContext.Builder.AddExtensionFunctions(set)` makes the functions callable from XQuery with no extra code. XQuery's `declare function f($x) external;` (planned in X-wave, [xquery-design.md](xquery-design.md)) binds by name to the same set; the XQuery prolog also needs `declare namespace acme = "urn:acme:fn"`, which is the standard rule. EX6 only wires the compiler option and the `external` binding once the XQuery parser has it (no change to the parser by this package).
- **Schema**: signature types are AST `SequenceType` QNames; the converter calls `Coercion.Coerce` for the declared type, so once [schema-design.md](schema-design.md) delivers user-defined atomic types and typed values the same code path validates arguments against `acme:money` and labels results (a result of CLR type `decimal` declared as `acme:money` is cast/validated by the schema layer; EX0 leaves one internal seam `IExtensionTypeResolver` that defaults to "built-in types only, others XEXT0010"). A schema-aware node parameter (`schema-element(...)`) maps to `INode` with the matching check from the schema layer. No code in this package reads a schema.
- **Static typing feature**: remains out of scope (roadmap); signatures are enforced dynamically.

## 9. Test strategy and gates

1. **Unit tests** (new `tests/Xslt.XPath.Tests/Extensions`, `tests/Xslt.Transform.Tests/Extensions`): registration (duplicates, reserved namespaces, optional/params arities), type mapping table (each row, each error code, overflow, null/empty, `*` and `+`), conversion rules (untyped, promotion, XSLT 1.0 mode), exception mapping and `ExceptionDetail` levels, `xsl:try` catching host codes, cancellation, `function-available`/`function-lookup`/`function-arity`/`instance of function(...)`, `use-when` calls, `xsl:evaluate` visibility, `override-extension-function` both ways, package scopes, per-transformation `Services`, concurrent transformations on one executable (singleton thread safety), allocation test (`GC.GetAllocatedBytesForCurrentThread`) for a scalar call.
2. **W3C suites**. Counted in this repo's `xslt30-test` checkout: **1 test** carries the dependency `<extension-function value="Q{http://relaxng.org/ns/structure/1.0}schema-report#1"/>`: `misc/catalog/catalog-010` (needs a RELAX NG validator function, Saxon's; the stylesheet has a `use-when="not(function-available(...))"` branch). The runner's `SupportTable` lists `extension-function` as unsupported (`UnsupportedEntries`, owner text "S8 if decided"; `xslt-support.md` says "never"); `ValueRules["extension-function"]` is the hook to turn it on per `Q{uri}name#arity`. Tests that touch extension functions without the dependency already pass and must not regress: the 7 tests of `fn/extension-functions` (0101-0104, 0201 at level 20; 0105 and 0106 also test instructions at level 30), `attr/version/version-013`, and `decl/function/function-0109`..`0117` (`override-extension-function`). Conclusion: the feature flips **0 suite tests**; the value is customer functionality, so the conformance work is "no regression" plus a runner capability: `ExtensionFunctionFixtures` (a small `ExtensionFunctionSet` in the runner under a test namespace) and a new `--extension-fixtures` mode with a **runner-owned mini catalog** (`tests/Xslt.Transform.Tests/Extensions/Stylesheets/*.xsl` plus a test-set file in the same catalog format) so the real runner path (dependency evaluation, buckets) is exercised. The `RelaxNG` dependency stays unsatisfied (declare it with an explicit reason in `SupportTable`, replacing "S8 if decided").
3. **QT3**: no extension-function dependency in the XPath catalog was found *(unverified: `qt3tests` is present in the checkout but was not grepped)*; the QT3 runner is unaffected.
4. **Gates** (every task): `dotnet build -warnaserror` zero warnings; existing unit tests; QT3 20 and 31 baselines identical; XSLT 20 and 30 baselines identical (`--check-baseline`); streaming differential unchanged; benchmark baseline compare for EX9 and for any task that touches `EvalCall`. New code is internal except the API in section 3; `docs` updates in EX8.

## 10. Task breakdown (single sonnet agents, separate worktrees)

Sizes: S under 300 changed lines, M 300 to 900, L 900 to 2000. Files are new unless stated. XSLT-layer tasks use the repository's tagged partial-file convention (`XsltCompilerOptions.EX3.cs`) to avoid merge conflicts.

| Task | Goal | Main files | Depends on | Parallel | Risk | Gate | Size |
| --- | --- | --- | --- | --- | --- | --- | --- |
| EX0 Core model | `Xslt.XPath/Extensions`: `ExtensionFunctionSetBuilder`, `ExtensionFunctionSet` (immutable, `Describe()`), `ExtensionContext`, metadata types, reserved-namespace check, registration into `FunctionLibrary`/`StaticContext` (`AddExtensionFunctions`, `WithExtensionFunctions`), raw functions with explicit signatures (no mapping yet), `XEXT*` codes, exception wrapper and `ExceptionDetail` | `src/Xslt.XPath/Extensions/*.cs`, small additions in `StaticContext.cs` | none | no (everything else builds on it) | low | unit tests, build, QT3 31 identical | M |
| EX1' Type mapper | .NET type to XDM type and both converters with fast paths, per section 4; expression-tree invoker generation, `Warmup`; public `[XPathType]`, `ExtensionTypeMapper<T>` | `Extensions/Mapping/*.cs`, `Extensions/Invoker/*.cs` | EX0 | with EX3, EX5 | high (conversion rules, optional/params arities) | mapping tests per table row, allocation test | L |
| EX2 Attribute discovery and typed builder | `Type<T>()`, `[XPathNamespace]`, `[XPathFunction]`, `[XPathOptional]`, instance lifetimes, delegate overloads (`Function<...>` up to 8), `AddAssembly` | `Extensions/Discovery/*.cs` | EX0, EX1' | after EX1'; parallel with EX4 | medium | discovery tests incl. rejected signatures | M |
| EX3 XSLT integration | `XsltCompilerOptions.ExtensionFunctions`, `CompileContext` (library + `StaticFunctions` for `use-when` availability), `function-available`, fallbacks (XTDE1425 interplay), `override-extension-function` semantics in `UserFunctions.RegisterSlot`, packages, `exsl` conflict rule; update `xslt-support.md` entries only in EX8 | `XsltCompilerOptions.EX3.cs`, `Compilation/CompileContext.cs`, `Static/UseWhen.cs`, `Functions/User/*`, `Packages/PackageCompiler.cs` | EX0 (raw functions suffice) | with EX1', EX5 | medium (three libraries) | XSLT 20/30 baselines identical, new XSLT tests | M |
| EX4 Security and runtime services | `VisibleInDynamicEvaluation` in `EvaluateInstruction.BuildLibrary`, `XsltTransformation.Services` and `CancellationToken` plumbing to `ExtensionContext`, `CallTimeout`, per-transformation lifetime cache in the run state, message routing, `ResolveReadAccess` | `XsltTransformation.EX4.cs`, `Evaluate/EvaluateInstruction.cs`, `Runtime/RunState*` | EX0, EX3 | with EX2 | medium | security tests, `xsl:evaluate` tests, cancellation tests | M |
| EX5 Streaming interplay | `Streamability` metadata mapped to the analyzer (`Unknown` default, `Motionless` category), streamed-node arguments fall back, differential gate check | `Streaming/Analysis/*` (function call rule), `Streaming/Execution/*` guard | EX0, EX3 | with EX1', EX4 | medium | streaming differential identical, analysis unit tests | S |
| EX6 XQuery wiring | `XQueryCompiler` accepts the set, `declare function ... external` binding once the XQuery parser has it | `src/Xslt.XQuery/*` (partial file) | EX0; XQuery prolog work (not ours) | late, optional, may move after the XQuery waves | low | XQuery tests, `--xquery 31` unchanged | S |
| EX7 Tests and runner | Mini catalog, `ExtensionFunctionFixtures`, `SupportTable` entry rewritten (reason text, value rule for fixture mode), baselines unchanged, integration tests across XPath/XSLT/packages/concurrency | `tests/*/Extensions`, `tools/XsltRunner/Applicability.cs`, `tests/XsltRunner.Tests` | EX3, EX4 (EX1' for mapping cases) | with EX9 | low | all gates | M |
| EX8 Documentation | `docs/extension-functions.md` (user guide with the examples of section 3 verified by tests), update `features.md`, `spec-coverage.md`, `xslt-support.md` (known limits row, profile row), `security.md` (extension function trust paragraph), `xdm.md` (mapping), roadmap row to done, nuget readme | docs, `README.nuget.md` | EX3, EX4 | with EX9 | low | docs build/links check | S |
| EX9 Performance | benchmark scenarios, allocation tests, `Warmup`, reflection fallback switch | `tools/Benchmarks`, tests | EX1', EX3 | with EX7, EX8 | medium | baseline compare | S |

**Waves.** W1: EX0. W2 (parallel): EX1', EX3, EX5. W3 (parallel): EX2 (after EX1'), EX4 (after EX3). W4 (parallel): EX7, EX9, EX8 (docs last in the wave, after EX7 confirms examples). W5 (optional, when the XQuery prolog is in): EX6. Merge order inside a wave is by task number; each task rebases on main before the gate. A thin vertical slice (EX0 + EX3 with a raw delegate) can be delivered after W2 start to give early feedback.

## 11. Open questions for the owner

1. **Reserved set**: is it acceptable that a host can never override a built-in or a W3C namespace (also not `exsl`)? Alternative: allow replacing `exsl:node-set` and vendor namespaces explicitly.
2. *(Decided 2026-11-12, see Decisions.)* **Lifetimes**: default lifetime of an instance passed to `Type<T>(instance)` is singleton and thread-safe-by-contract; should the default instead be per transformation through a factory?
3. *(Decided 2026-11-12, see Decisions.)* **Async**: reject `Task` methods (proposed) or block on them (`GetAwaiter().GetResult()`, deadlock risk on single-threaded sync contexts)?
4. *(Decided 2026-11-12, see Decisions.)* **LINQ to XML / `XmlNode`**: map them (copy in, copy out) or require XDM nodes and `XdmTreeBuilder` (proposed)?
5. **Streaming**: do hosts need node arguments in streamed mode, i.e. is materialising a subtree for a host call acceptable?
6. **Per-transformation function replacement** (same signature, different implementation, e.g. per tenant) or only per-transformation services (proposed)?
7. **Variadic bound**: is a registered bound of 16 arities plus an untyped open-ended registration fine, or must function items exist for every arity?
8. **Cancellation and timeouts**: add a general `CancellationToken` to the whole run (loop and recursion checkpoints) as part of EX4, or keep it to extension calls only?
9. *(Decided 2026-11-12, see Decisions.)* **AOT / trimming**: is NativeAOT or trimming a target? If yes, expression-tree compilation needs the reflection or source-generated fallback as the default.
10. *(Decided 2026-11-12, see Decisions.)* **Error-code namespace**: `XEXT0001..0010` as proposed (like `XSEC0001`), or codes in an `err`-style namespace? Should `XEXT0001` be catchable by `xsl:try` (proposed yes)?
11. *(Decided 2026-11-12, see Decisions.)* **`use-when` calls**: allow calls of deterministic host functions at compile time (proposed), or availability only?
12. **Date mapping**: `DateOnly` drops the timezone of `xs:date`; accept, or map dates to a library struct that keeps it?
13. **Extension instructions** (`extension-element-prefixes`) for hosts: wanted as a follow-up package on the same registry?

## EX3 status (XSLT integration, implemented)

Done: `XsltCompilerOptions.ExtensionFunctions` (EX0) is now bound by the compiler. `CompileContext` registers the set (functions and signatures) into the run-time library and into `StaticFunctions` (the `use-when` library), so calls, `function-available` (in `use-when` and at run time), `function-lookup` and `f#n` see the functions. In `use-when` and static variables a call is allowed only for functions with `AvailableInUseWhen` (deterministic, no focus, or the explicit override); any other registered function is available but raises `XEXT0003` when called there. Backwards-compatible mode keeps `XTDE1425` for unknown names and wrong arities; registered ones are called normally. `override-extension-function` (and the 2.0 `override`) works in `UserFunctions`: `yes` (default) the stylesheet function wins, `no` makes a host function with the same name and arity win and the declaration is dropped (the decision lives in `FunctionSlot.HostWins`, so a package that acquires the function sees it too). Packages need no extra code: every package compilation builds its `CompileContext` from the same options. The `exsl` conflict rule is the builder's reserved namespace check (`XEXT0012`), so no host function can collide with `exsl:node-set`. Host exceptions are `XEXT0001` and catchable by `xsl:try`. With no set (or an empty set) nothing is registered or allocated. Tests: `tests/Xslt.Transform.Tests/Extensions/ExtensionIntegrationTests.cs`. Not in EX3: `xsl:evaluate` visibility, `Services`, cancellation (EX4).

## EX4 status (security and runtime services, implemented)

Done, all lazy and active only when `ActiveExtensionFunctions` is non-null (without it nothing is allocated or bound, a test asserts the global context has no extra variable):

- **Host object per run.** `XsltTransformation.EX4.cs` creates one `ExtensionRunHost` (internal, `Xslt.XPath.Extensions`) per run and binds it as a reserved variable in the global context of every package (`urn:xslt-transform:internal`, `ext-host`). It carries the run token, the `ExecutionBudget`, the per-transformation `Services`, the `AccessScope` and the `xsl:message` sink, and owns the lifetime cache. No field was added to `RunState`; the reserved variable is the same mechanism as `RunHolder`.
- **`XsltTransformation.Services`** (`IServiceProvider?`, default null). `ExtensionContext.Services` returns it when set, else the provider of the set. `ExtensionContext.GetService(Type)`, `GetService<T>()`, `GetRequiredService<T>()` ask the transformation provider and keep the instance for the rest of the run (per-transformation lifetime cache, null results not cached), then fall back to the set provider. The engine never creates an instance; instances are not disposed by the engine (the provider owns them). Not inherited by `fn:transform` nested runs.
- **Cancellation.** The wrapper `ExtensionFunctionBinding.Wrap` (registered for the run-time library only, the `use-when` library keeps the plain function) polls the budget before every call (token and wall clock, XSEC0004/XSEC0003, not catchable). `ExtensionContext.CancellationToken` is the run token. A host `OperationCanceledException` ends the run with XSEC0004 as before (the adapter never mapped it).
- **`ExtensionFunctionOptions.CallTimeout(TimeSpan)`** (positive; descriptor property `CallTimeout`). The wrapper links a token to the run token with `CancelAfter`, binds it for the call (`ExtensionCallState` variable) and `ExtensionContext.CancellationToken` returns it. Cooperative only. An `OperationCanceledException` caused by the timeout alone becomes XSEC0003 (not catchable); one caused by the run token stays XSEC0004. Functions without a timeout and without `Trusted` cost one scope lookup and one budget poll per call; with neither feature the call variable is not allocated.
- **`ExtensionContext.Message(string)`** goes to `run.Message`, so it reaches `XsltTransformation.MessageHandler` in order with `xsl:message`.
- **`Trusted` and `ResolveReadAccess`.** `ExtensionFunctionOptions.Trusted()` (descriptor `Trusted`, `ExtensionContext.IsTrusted`). `ExtensionContext.ResolveReadAccess(Uri)` returns the absolute URI (relative resolved against the static base URI) after `AccessScope.DenyRead`, and `OpenRead(Uri)` opens it through `AccessScope.Open` (symlink and redirect checks included). Interpretation of the package text: only a function registered Trusted may read through the engine at all; an untrusted function gets XEXT0003 (catchable), a trusted one is subject to the transformation's policy and a denial is XSEC0001 (not catchable). Host code that reads files on its own stays outside the policy, as in section 5.
- **`xsl:evaluate`.** `EvaluateInstruction.BuildLibrary` registers only functions flagged `VisibleInDynamicEvaluation` (wrapped, with signatures). Hidden functions give XTDE3160 and are absent from `function-lookup` and `function-available` inside dynamic code (static code is unchanged). Fix on the way: a public stylesheet function declared with `override-extension-function="no"` (the slot defers to the host) no longer pulls the host function into the dynamic library through the user-function loop.
- **Error classes through host code.** XSEC* raised by host code (for example `SecurityPolicyException.Denied`) is an `XPathException` and passes the adapter unchanged, so `xsl:try` does not catch it; ordinary host exceptions stay XEXT0001 and catchable.

Open: `fn:transform` nested runs do not inherit `Services`; XQuery and plain XPath use have no host object (token None, no policy: `ResolveReadAccess` denies). Question 8 (general cancellation) is answered by SEC6: the run budget already polls the token; EX4 only adds the check before each extension call.
