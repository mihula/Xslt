# Security red-team review of the `Restricted` preset

Status: review only, documentation only, no code under `src` changed. Code read and run at main `3c58ac7` (Windows 11 build 26200, .NET SDK 10.0.402, Release build).
**Fix status (2026-11-16):** RT-01, RT-02, RT-03, RT-04 and RT-06 are fixed (RT-01/03/06: commit "Fix red-team RT-01, RT-03, RT-06"; regression tests `tests/Xslt.Transform.Tests/Security/Hostile/RedTeamRegressionTests.cs` and `tests/Xslt.XQuery.Tests/RedTeamRegressionTests.cs`). The text of those findings below is the state before the fix. RT-02 and RT-04 (and with them the XSLT-hosted form of RT-03) are fixed by the nested-run containment fix (solution review 1.2 A1, `AccessScope(caller, policy)`, tests `CallerSuppliedBaseUriTests`, `XQueryCallerSuppliedBaseUriTests`, `RedTeamRegressionTests` RT02_*); the two fixes are unified in one roots mechanism (static expressions run under `SetRootedSecurity`, XQuery roots come from the host base URI through `HostScope`). RT-05: the parts that follow from RT-01 were closed first (regex timeout, string and sequence limits, entity cap and a budget object at compile time); the `CancellationToken` overloads of every compile entry point and the parsers' polling followed (API step 10, RT-05 follow-up); see "Fix status, RT-05" below for the parsing and regex part.

**Fix status, RT-05 (2026-11-19):** parsing and compiling honour the token and the deadline. A stylesheet, an included module, a schema document and a query that never end are read in pieces under the token; every XML parse that has a budget (stylesheet modules, `xsl:import-schema` documents, `doc()`, `fn:parse-xml*`, `Transform(Stream, ..., token)`) polls it every 256 reads; the XPath of `use-when`, `as` attributes, `xsl:evaluate` and `fn:transform` is parsed with it; a regex match under a token or deadline runs in doubling slices when the policy sets no `RegexMatchTimeout` (the ReDoS of the first reproduction, `^(a+)+$` in `use-when`, now ends in `XSEC0004` or `XSEC0003` within about the time it has run, under `Permissive` as well; under `Restricted` it already ended in `XSEC0006` after 2 s); a regex whose estimated construction cost exceeds the limit of the translator (20 million units, about 1.2 s; first a length of 524 288 characters, replaced after the review, RT-05-R4) is `XSEC0002` (one `\P{L}` is 7 500 characters, so 10 000 characters of pattern built a 15 million character regex and the .NET constructor, uninterruptible, took seconds). Details, measurements and the limits of the approach: [security.md](security.md), "Compile-time cancellation and value equality" (paragraphs "Parsing and reading under the token" and "Regular expressions under a token or a deadline"). Tests: `CompileCancellationTests` (`Xslt.Transform.Tests/Security/Hostile`), `ParsePollingTests` and `RegexCancellationTests` (XPath), `CompileCancellationTests` (XQuery), `LoaderCancellationTests` (Schema); 15 of the 20 Transform tests fail on the previous commit. **Still open, so RT-05 is not closed:** the standalone `XsdSchemaCompiler.Load`/`Compile` has the internal plumbing but no public token member (an API decision; recommendation: `SchemaSecurityOptions.CancellationToken`), `XsdValidator` location hints and the streaming token source are not polled, and the uninterruptible steps that remain (one `Regex` construction, up to about 1.5 s at the cost limit of the translator, see RT-05-R4) are bounded by an estimated cost, not by time.

**Fix status, brief step 4c (R1, RT-07, RT-08):** the R1 ticks and the memory and clock fixes below are in; tests `tests/Xslt.XPath.Tests/R1BudgetTests.cs` and `tests/Xslt.Transform.Tests/Security/Hostile/MemoryBombTests.cs`. RT-07: a run with `MaxNodes`, `MaxStringLength` or a budget builds its temporary trees with a counting sink (`LimitedTreeSink`, `LimitedSequenceSink`): nodes past `MaxNodes` and text and attribute characters past `MaxStringLength` are `XSEC0002`, and every node written is one budget step, so a deep copy ticks and polls the clock; `array:join`, `array:append` and `array:insert-before` are checked against `MaxSequenceLength`. The count is per tree, not per run (a temporary tree is garbage once unreachable; what a run keeps is bounded by the trees it holds), and it covers the non-schema-aware sinks only: schema-aware stylesheets (`AnnotatingTreeSink`), XQuery node constructors and `array:flatten`/`map:merge` are not counted yet. A hard memory bound still needs the process. RT-08: the clock and the token are polled every 16 steps and at every XPath function call; the product of two integers, one of them beyond 64 bits, is refused with `XSEC0002` when it would have more than `MaxStringLength` digits (judged by bit length before the multiplication). Remaining: one step that runs long is still uninterrupted, so with the S1 value of 100 000 000 digits the last permitted multiplication (two 50-million-digit numbers) can take minutes; step 5 settled this: integer products are refused above 1 000 000 digits under a policy (printing such a number takes about 47 s, the slowest operation on a permitted value; see security.md, S1). Default (`Permissive`) and limit-free runs are unchanged: no counting sink is created, the added sites are one flag test (`quick --compare` allocations identical to the baseline).
**Fix status, brief step 4d (R2, RT-10):** `MaxOutputCharacters` is one counter per run (`OutputCounter`, held by `RunState`), shared by the principal result and every `xsl:result-document`; a nested `fn:transform` run keeps its own. Characters that a character map replaces count at their replacement length (the map applies to text and attribute values; the count is an upper bound), so a map cannot multiply the output past the limit. Other multipliers of the same kind (character references for a narrow `encoding`, normalization, indentation) are not counted. Tests: `tests/Xslt.Transform.Tests/Security/Hostile/RedTeamStep4Tests.cs`. `Permissive` and limit-free runs are unchanged: no wrapper, no counter.
**Fix status, RT-11:** `fn:parse-xml-fragment` passes the same limits as `fn:parse-xml` (`MaxNodes`, with one node for the wrapper element, `MaxDocumentBytes`), and both check the text length against `MaxStringLength` (`XSEC0002`); tests `RT11_*` in `RedTeamStep4Tests`. No change without a policy limit.
**Fix status, RT-09:** `SchemaSecurityOptions` gets `RegexMatchTimeout` (public, null by default, copied by `Clone`); `SchemaImports` copies `SecurityLimits.RegexMatchTimeout` into it, the schema compiler hands it to the pattern facets of every simple type it loads, and `XsdPattern.IsMatch` maps `RegexMatchTimeoutException` to `XSEC0006`. A policy error is no longer swallowed by `castable as` and by the union member loop of a schema cast (an `XSEC` error is not "cannot be cast"). Tests `RT09_*` in `RedTeamStep4Tests`. Not covered: patterns of schemas that the host builds programmatically, and the other findings of the schema review (RS-01, RS-02).
**Fix status, RT-13:** the static check of an expression walks a left-deep chain iteratively and every recursive pass over an expression tree (static check, streamability analysis, pattern analysers, `StreamSelect`) probes the stack and ends in the static error `XSEC0002`. Details, limits and measurements: [security.md](security.md), "Long operator chains and the stack (RT-13)"; probes `rt13-*` in `tools/SecurityFuzz`, run by `NestingBombTests`.

**Fix status, RT-12:** the redactor replaces the bound directories first, in the spellings `file:` URI (escaped and unescaped), native, forward slashes, case-insensitive; static errors of `XsltCompiler.Compile` use the directory of the stylesheet as a root (they had none). Tests `RT12_*` in `RedTeamStep4Tests`. Not changed on purpose: the values of `static-base-uri()`, `document-uri()`, `resolve-uri()` stay real URIs (redacting them would break addressing of resources); this is documented in security.md ("`RedactPaths`") and the remedy is a virtual base URI with resolvers.

Claim under test: "the library is safe to embed when it processes untrusted stylesheets, queries, schemas and documents under `SecurityPolicy.Restricted`" (the preset that becomes the default in SEC10).
Inputs: [security.md](security.md), [security-analysis.md](security-analysis.md), [security-decision-brief.md](security-decision-brief.md), [limits-specialization-analysis.md](limits-specialization-analysis.md), [extension-functions-design.md](extension-functions-design.md), the code under `src/Xslt.XPath/Security` and every file, URI and network site found by grep.

**Result in one paragraph.** The claim does not hold today. Three independent ways read any local file under `Restricted` as shipped (two at stylesheet compile time, one in XQuery), a 220 KB document or a 20-line stylesheet takes more than 3 GB of memory in about one second, and a stylesheet can hang the compiler, where no limit, budget or regex timeout exists. The run-time file and network boundary of an XSLT run (`AccessScope`, `PathGuard`) held against everything tried. All critical findings share one cause: evaluation contexts that the engine builds itself without the policy of the compilation or run, or with a read root taken from text the attacker controls.

## 1. Method and labels

- **Verified** means the input was run and the output observed. The probe was a throw-away console program outside the repository (scratchpad, not committed) that references the Release assemblies, compiles with `XsltCompilerOptions.Security = XsltSecurityOptions.From(SecurityPolicy.Restricted)`, sets the same policy on the transformation (`XsltTransformation.Security`), and for XQuery and XPath sets `XQueryCompiler.Security` or `DynamicContext.Security`. Every denial-of-service case ran in a child process with a hard timeout and `DOTNET_GCHeapHardLimit` (2 GB or 6 GB).
- **Suspected** means read in the code and not run.
- Layout used by the reproductions: the stylesheet or query lies in `.../site/`; `.../outside/` is a sibling directory that the policy must not reach, with `secret.xml` (`<secret>TOP-SECRET-XML</secret>`), `secret.json` (`{"k":"TOP-SECRET-JSON"}`) and `secret.txt`.
- "S1 values" are the limits the decision brief proposes for `Restricted` (S1 = C): `MaxSteps` 100 000 000, `MaxStringLength` 100 000 000, `MaxSequenceLength` 10 000 000, and a wall clock (20 s in the probes, 5 minutes in the brief).
- Severity is for a host that runs untrusted input under `Restricted`. A finding that needs a host opt-in names it as a precondition.
- Not re-reported as new: R1, R2, S1 to S4, SEC11-F11 and the observations of [security.md](security.md). Where the brief says "by reading, not run" and the case was run here, section 4 records the result.

## 2. Verified findings

| Id | Severity | Finding | Precondition |
|---|---|---|---|
| RT-01 | Critical, **fixed** | `doc()` and `json-doc()` in a static expression read any local file | none |
| RT-02 | Critical, **fixed** | `fn:transform` in a static expression runs under `Legacy`: dynamic code and any text file | none |
| RT-03 | Critical, **fixed** (XQuery; XSLT-hosted `load-xquery-module` open) | XQuery `declare base-uri` moves the read root: any file, any module | XQuery or XPath-only host |
| RT-04 | High, **fixed** | `fn:transform` option `stylesheet-base-uri` moves the read root of the nested run | host enabled `FnTransform` |
| RT-05 | High, **fixed** except the standalone schema loader (see the fix status) | No limit, budget, regex timeout or cancellation at compile time | none |
| RT-06 | High, **fixed** | DTD default attributes: 220 KB input, more than 3 GB of memory in 1.2 s | none |
| RT-07 | High, **fixed** under limits (see the fix status) | Memory grows without bound below every limit, also with the S1 values | none |
| RT-08 | Medium, **fixed** except for one long step (see the fix status) | Single steps that neither the step budget nor the wall clock can see | S1 values set |
| RT-09 | Medium, **fixed** under limits (step 4d+) | Schema pattern facets run without the regex timeout | host set `EnableSchemaAwareness` |
| RT-10 | Medium, **fixed** for character maps (step 4d) | `MaxOutputCharacters` is bypassed by a character map | none |
| RT-11 | Low, **fixed** (step 4d+) | `MaxNodes` is not applied to `parse-xml-fragment` | none |
| RT-12 | Low, **fixed** for errors and messages, function values documented (step 4d+) | `RedactPaths` leaks path tails after a space, and paths are readable without an error | none |
| RT-13 | High, **fixed** (2026-11-17) | A single left-associative chain of 1 000 or more links (`1+1+...`) overflows the stack of the caller's thread in the static check; the opt-in streamability analysis overflows the same way | none (XPath, XQuery and XSLT entry points, default `Restricted`) |

### RT-01 (critical): static expressions read any local file

- **Component:** `Xslt.Transform/Static/UseWhen.cs:38` (`EvaluateStatic`), `Xslt.XPath/Functions/QNameUriFunctions.cs` (`LoadDocument`, legacy branch), `json-doc`.
- **Reproduction** (`site/a1.xsl`, compile and run under `Restricted`):

```xml
<xsl:stylesheet version="3.0" xmlns:xsl="http://www.w3.org/1999/XSL/Transform">
  <xsl:variable name="x" static="yes" select="string(doc('../outside/secret.xml'))"/>
  <xsl:variable name="j" static="yes" select="string(json-doc('../outside/secret.json')?k)"/>
  <xsl:template match="/"><out xml="{$x}" json="{$j}"/></xsl:template>
</xsl:stylesheet>
```

  Observed: `<out xml="TOP-SECRET-XML" json="TOP-SECRET-JSON"/>`. The same `doc()` call in the template body is refused with `XSEC0001`.
- **Second channel, no output needed:** `<xsl:include _href="{$x}.xsl"/>` gave `XTSE0165: Cannot retrieve the stylesheet module '[redacted]/TOP-SECRET-XML.xsl'`, so a host that only compiles (validation service) and returns the error text leaks the file too.
- **Why it escapes:** `EvaluateStatic` evaluates `use-when`, static variables and parameters and shadow attributes in a bare `new DynamicContext()`: no policy, no document resolver. `PolicyAccess.Effective` is then null (`PolicyRequiredWithoutHost` is false), and `LoadDocument` falls into the branch before SEC8, `File.OpenRead` on any path, with the process-wide `LegacyDocCache`. Only `doc-available` and `unparsed-text-available` are overridden for static use; `unparsed-text` itself fails with `FOUT1170` (no resolver), which is why this was not noticed.
- **Fix (small, about 40 lines plus tests):** build the static context with the policy of the compilation: `dc.Security = policy`, a `DocumentResolver` and `UnparsedTextResolver` over the `AccessScope` of the compilation (`ModuleLoader._access`), or simply refuse resource functions in static expressions (as recalled, XSLT 3.0 lets a processor treat resources as unavailable there; the specification was not fetched). Add a test per static construct. Flipping `PolicyRequiredWithoutHost` (SEC10b) would also close this path, but far too late in the plan and only as a side effect.

### RT-02 (critical): `fn:transform` in a static expression runs under `Legacy`

- **Component:** `Xslt.Transform/Functions/FnTransform.S8d.cs:22` (`RegisterDefault`) and `:26` (policy fallback), `UseWhen.cs:38`.
- **Reproduction** (`site/a3.xsl`, `Restricted`, which has `fn:transform` and `xsl:evaluate` off): a static variable holds a stylesheet as text whose initial template is `<r><xsl:value-of select="unparsed-text('secret.txt')"/></r>`; a second static variable calls

```
transform(map{ 'stylesheet-text': $inner,
               'stylesheet-base-uri': 'file:///<...>/outside/x.xsl',
               'initial-template': QName('http://www.w3.org/1999/XSL/Transform', 'initial-template') })?output
```

  Observed: `<out t="TOP-SECRET-TEXT line one&#xA;"/>`. A variant whose nested stylesheet contains `<xsl:evaluate xpath="'1+1'"/>` returned `2`.
- **Why it escapes:** a static context has no hook of its own, so `DynamicContext.TransformHook` returns `TransformHookRegistry.Default`, which is `new FnTransformHook(null)`. Its policy is `runSecurity ?? c.Security ?? parent?.Policy ?? SecurityPolicy.Legacy`; all three are null here, so the nested run gets `Legacy`: `FnTransform` and `DynamicEvaluation` on, no limits, and file access below the directory of a base URI that the caller chooses (RT-04). The feature switch that should raise `XSEC0005` is read from the wrong policy.
- **Not a write primitive:** secondary results of a nested run are collected by a handler (`FnTransform.S8d.cs:186`) and returned in the map; no file was created in the probe.
- **Fix (small, with RT-01):** the same context change gives the hook the compile policy (`c.Security`). Independently, change the last fallback from `Legacy` to `Restricted` (or raise `XSEC0005`): a context without any policy must never be more capable than a context with one.

### RT-03 (critical): XQuery `declare base-uri` moves the read root

- **Component:** `Xslt.XPath/Security/PolicyAccess.cs:44` (`ScopeFor`: the root is `c.Static.BaseUri`), `Xslt.XQuery/Modules/ModuleResolver.cs:70` (the root is the base URI of the importing module).
- **Reproduction** (`site/c1.xq`, `XQueryCompiler { StaticBaseUri = ".../site/c1.xq", Security = Restricted }`):

```xquery
declare base-uri "file:///<...>/outside/";
(unparsed-text('secret.txt'), string(doc('secret.xml')), json-doc('secret.json')?k)
```

  Observed: `TOP-SECRET-TEXT line one | TOP-SECRET-XML | TOP-SECRET-JSON`. Without the declaration the absolute URI of the same file is `XSEC0001`.
  Second reproduction: `declare base-uri "file:///<...>/outside/"; import module namespace e = 'urn:e' at 'evil.xqm'; e:f()` loaded and ran the module from outside the root.
- **Why it escapes:** under `BaseRelative` the readable root is "the directory of the static base URI", and the query text sets the static base URI. `declare base-uri "file:///C:/";` makes the whole drive the root. The same holds for an imported module, whose own location becomes the root of its imports.
- **XSLT is not affected by the direct form:** `xml:base` on an instruction did not move the root (`XSEC0001`, verified), because the run binds its roots once (`XsltTransformation.cs:154`) and installs its own resolvers. See RT-04 for the indirect form.
- **Fix (small to medium, about 60 lines):** bind the roots when the host hands the base URI in (`XQueryCompiler.StaticBaseUri`, the `StaticContext` the host built), store them in `SecurityState`, and use those for every read and import. A base URI declared in the prolog or changed by a module must only affect URI resolution. This must be done before SEC10b.

### RT-04 (high, needs `FnTransform`): `stylesheet-base-uri` moves the read root of a nested run

- **Component:** `FnTransform.S8d.cs` (`Compile`, `:273`: `new AccessScope(security, [parent?.BaseUri, staticBase])`, and the nested executable's base URI).
- **Reproduction:** the stylesheet of RT-02 with the `transform()` call in the template body, policy `Restricted with { Features = DynamicEvaluation | FnTransform }`. Observed: `t="TOP-SECRET-TEXT line one&#xA;"`.
- **Why it escapes:** the nested run inherits the policy object (`NarrowedBy`), but the policy says "below the base directories" and the nested run derives its base directory from the option `stylesheet-base-uri`. [security.md](security.md) states that a nested run "can only narrow, never widen"; for file access that is false as soon as the feature is on. By reading, not run: `stylesheet-location` is checked against a scope that includes the static base URI of the calling expression, which `xml:base` in the stylesheet sets, so the nested stylesheet itself can probably be loaded from anywhere as well.
- **Fix (small):** a nested run takes the read and write roots of its caller's `AccessScope` and adds none of its own; `stylesheet-base-uri` and `base-output-uri` only resolve URIs.

### RT-05 (high): nothing bounds compile time

- **Component:** `UseWhen.cs` (`EvaluateStatic`), `XsltCompiler.Compile` (no `CancellationToken`).
- **Reproductions** (each as the `use-when` of a template, `Restricted`, also with the S1 values):
  - `matches('aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaab', '^(a+)+$')`: no result after 40 s (killed). The same expression at run time ends in `XSEC0006` after 2.2 s.
  - `some $a in 1 to 2000000000, $b in 1 to 2000000000 satisfies $a + $b eq 0`: no result after 40 s (killed).
  - `parse-xml` of a billion-laughs text in a static variable expanded 5 400 000 characters; the cap of the policy is 1 000 000 (the hook finds no run and falls back to the .NET default).
- **Why it escapes:** the static context has no policy (RT-01), so no `RegexMatchTimeout`, no string or sequence limit, no `ExecutionBudget`; and `Compile` takes no token, so the host cannot stop it either. A service that only compiles untrusted stylesheets is exposed with no run at all.
- **Fix (small to medium):** with the RT-01 change, call `SetRunSecurity(policy, ExecutionBudget.Create(policy.Limits, token))` on the static context, add `Compile(..., CancellationToken)`, and let the parser hook read the limits from `c.Security` when there is no run. The S1 decision should say whether compile time shares the step and time limits of a run or has its own.

### RT-06 (high): DTD default attributes amplify 220 KB into gigabytes

- **Component:** `Xslt.XPath/Xdm/Nodes/XdmTreeBuilder.cs` (`ReadFrom`, attribute loop at `:152`), reached from `DefaultDocumentLoader.Load` and `XsltXmlParserHook.ParseXml`.
- **Reproduction 1:** `site/attdef.xml` (220 045 bytes): `<!DOCTYPE r [<!ATTLIST a x CDATA "D...D">]><r><a/>...<a/></r>` with a 100 000-character default and 30 000 `a` elements; stylesheet body `count(doc('attdef.xml')//a)`. Observed under `Restricted` with a 6 GB heap limit: `OutOfMemoryException` after 1.2 s, peak working set 3 153 MB.
- **Reproduction 2, no file:** `count(parse-xml('<!DOCTYPE r [<!ATTLIST a x CDATA "' || string-join((1 to 100000) ! 'D') || '">]><r>' || string-join((1 to 30000) ! '<a/>') || '</r>')//a)`. Same result (1.1 s, 3 155 MB).
- **Why it escapes:** `Restricted` allows the internal subset. `MaxCharactersFromEntities` counts entity expansion only; a defaulted attribute is not an entity. `MaxNodes` (10 000 000) sees 60 000 nodes. `MaxDocumentBytes` is unset and would see 220 KB anyway. The amplification is the product of two lengths, so it is quadratic in the input size. The failure is a raw `OutOfMemoryException`, not an `XSEC` code, and in a shared process it takes the other tenants with it.
- **Sound variant:** the same DTD in the stylesheet module itself compiled in 1.1 s with 69 MB (verified).
- **Fix (small, about 20 lines):** in the attribute loop, charge `reader.IsDefault` attribute values against the entity budget of the document (`XdmTreeBuilderOptions` gets the cap), and end in the same error as the entity cap. Better and still small: one character budget per loaded document (text plus attribute values) derived from `MaxDocumentBytes` or a new `MaxDocumentCharacters`, which also covers RT-11.

### RT-07 (high): memory grows without bound below every limit

- **Component:** `Xslt.Transform/Output/TreeSink.cs` and `XdmTreeBuilder.Text` (temporary trees), `Xslt.XPath/Functions/Maps/ArrayFunctions.cs:56` (`array:join`), `xsl:copy-of` into a variable.
- **Reproductions** (`Restricted` plus the S1 values, 2 GB heap limit):
  - Text doubling through a temporary tree, 36 iterations:

```xml
<xsl:iterate select="1 to 36"><xsl:param name="s" select="'x'"/>
  <xsl:next-iteration><xsl:with-param name="s"><xsl:value-of select="$s"/><xsl:value-of select="$s"/></xsl:with-param></xsl:next-iteration>
</xsl:iterate>
```

    Observed: `OutOfMemoryException` in `XdmTreeBuilder.EnsureText` after 1.0 s, peak 1 887 MB.
  - `array:size(fold-left(1 to 34, [1], function($a, $i) { array:join(($a, $a)) }))`: `OutOfMemoryException` in `XdmArray.Of` after 2.3 s, peak 2 047 MB.
  - Tree doubling, 30 iterations of `<b><xsl:copy-of select="$t"/><xsl:copy-of select="$t"/></b>`: no result after 40 s with a 20 s wall clock (killed); the copy neither ticks nor polls the clock.
- **Why it escapes:** `MaxStringLength` is checked at `concat`, `||`, `string-join` and `replace` only, `MaxSequenceLength` at the range, `tokenize`, comma, `for` and `!` only, and `MaxNodes` at the loaders only. Text written to a result tree, array and map sizes, and constructed nodes are not counted anywhere, and each doubling is a handful of steps. The brief says the S1 values "do not cap memory"; these cases show how little is needed: three instructions and 36 steps.
- **Fix (medium, about 150 lines):** count constructed nodes and text characters of a run in the tree sink (one counter object per run, present only when `MaxNodes` or `MaxStringLength` is set, the null-reference pattern of D4), check array and map sizes against `MaxSequenceLength` in `array:join`, `array:append`, `array:insert-before`, `map:merge`, and make deep copy tick per node. A hard memory bound still needs the process, as [security-analysis.md](security-analysis.md) section 7 says; the documentation should say that an `OutOfMemoryException` can leave the engine.

### RT-08 (medium, with the S1 values): steps the budget cannot see

- **Component:** `Xslt.XPath/Security/ExecutionBudget.cs` (`Tick`: the clock and the token are polled every 1024 steps), integer arithmetic on `BigInteger`.
- **Reproductions** (wall clock 20 s):
  - `string-length(string(fold-left(1 to 26, 10, function($a, $i) { $a * $a })))`: no result after 60 s (killed). 26 multiplications, the last ones on numbers of tens of millions of digits; `xs:integer` has no size limit.
  - `sum(for $i in 1 to 300 return string-length(translate($big, 'x', string($i mod 10))))` with `$big` of 50 000 000 characters (below `MaxStringLength`): the run ended with `XSEC0003` after 44.8 s, more than twice the timeout, because fewer than 1024 steps had been taken when the time was up.
- **Why it escapes:** a step has no cost bound, and the clock is only looked at on every 1024th step. With steps of 0.1 to 2 s (a regex just under its own timeout is one) the overrun is minutes.
- **Fix (small):** poll the clock by time, not by count (for example on every tick whose cheap `Environment.TickCount64` read differs from the last one, or every 16 steps), poll it in the string, sequence and regex check sites, and give `xs:integer` a digit limit under a policy (`FOAR0002` above, say, `MaxStringLength` digits).

### RT-09 (medium, needs `EnableSchemaAwareness`): pattern facets without a regex timeout

- **Component:** `Xslt.Schema/SimpleTypes/XsdPattern.cs:24` (`RegexTranslator.Get(..., strictXsd10: true)` without `matchTimeout`).
- **Reproduction** (`XsltCompilerOptions.EnableSchemaAwareness = true`, `Restricted`): an inline `xsl:import-schema` with `<xs:simpleType name="t"><xs:restriction base="xs:string"><xs:pattern value="(a+)+b"/></xs:restriction></xs:simpleType>` and the body `'aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaac' castable as m:t`. Observed: no result after 40 s (killed); `RegexMatchTimeout` is 2 s.
- **Why it escapes:** the schema library compiles its patterns itself and has no access to the limits. The same applies to validation of an untrusted instance against an untrusted schema with the standalone `XsdValidator`.
- **Fix (small to medium):** a `RegexMatchTimeout` on `SchemaSecurityOptions`, copied from the policy in `SchemaImports`, passed to `XsdPattern.TryCompile`, and `RegexMatchTimeoutException` mapped to `XSEC0006` in the facet check.

### RT-10 (medium): character maps bypass `MaxOutputCharacters`

- **Component:** `Xslt.Transform/Output/LimitedFinalSink.cs` (counts events before serialization), `Serializer`.
- **Reproduction** (`Restricted with MaxOutputCharacters = 5000`): `<xsl:character-map name="m"><xsl:output-character character="x" string="A...A (1000)"/></xsl:character-map>`, `<xsl:output use-character-maps="m"/>`, body `<out><xsl:value-of select="string-join((1 to 900) ! 'x')"/></out>`. Observed: success, serialized result 901 129 characters.
- **Why it escapes:** the limit counts what enters the final sink; the map multiplies each character afterwards by a factor the stylesheet chooses (bounded only by the size of the stylesheet). With the default limit of 100 000 000 a 1 MB replacement string allows 10^14 characters. Smaller multipliers of the same kind were not run: character references for a narrow `encoding`, `normalization-form`, indentation.
- **Fix (small):** count in the serializer's writer (a counting `TextWriter` wrapper, present only with the limit), or charge the replacement length when a map is active.

### RT-11 (low): `MaxNodes` is not applied to `parse-xml-fragment`

- **Component:** `Xslt.Transform/Functions/XsltXmlParserHook.S8d.cs:49` (`XdmTreeBuilder.Parse("<w>" + text + "</w>")` without options).
- **Reproduction** (`MaxNodes = 100`): `count(parse-xml-fragment(string-join((1 to 5000) ! '<a/>'))//*)` returned 5000; the same through `parse-xml` is `XSEC0002`.
- **Fix (small):** pass the same options as `ParseXml`. Covered by the per-run counter of RT-07 if that is built.

### RT-12 (low): what `RedactPaths` does not hide

- **Component:** `Xslt.XPath/Security/PathRedactor.cs`.
- **Reproductions** (`Restricted`, stylesheet in `.../data/my site dir/`):
  - `unparsed-text('nested%20dir/none.txt')`: `FOUT1170: unparsed-text: cannot retrieve '[redacted]/my site dir/nested dir/none.txt'`. `xsl:include href="nested%20dir/none.xsl"`: `XTSE0165: Cannot retrieve the stylesheet module '[redacted]/my site dir/nested%20dir/none.xsl'`. Everything after the first space survives, including the directory the run is bound to. The cause: the root is replaced only in its native form (`C:\...\my site dir\`), the message carries the URI form with forward slashes and unescaped spaces, and the pattern stops at whitespace. (A `doc()` error for the same directory was redacted correctly, because that message keeps `%20`.)
  - No error needed: `<out sb="{static-base-uri()}" du="{document-uri(doc('a.xml'))}" cd="{resolve-uri('x')}"/>` writes the full host paths into the result. `xsl:message` and `fn:error` texts with the same value are redacted (verified), the result is not.
- **Why it matters:** low, but [security.md](security.md) presents redaction as hiding host paths; a tenant learns the directory layout whenever it wants.
- **Fix (small):** also replace the roots in their `file:` URI forms (escaped and unescaped, case-insensitive on Windows) before the pattern runs; document that `static-base-uri()` and friends return real URIs and that a host that minds must compile with a virtual base URI and resolvers.

### RT-13 (high, fixed): a long operator chain overflows the stack

- **Component:** `Xslt.XPath/Evaluation/XPathExpression.cs` (`Checker.Check`), `Xslt.Transform/Streaming/Analysis/*` (opt-in streamability analysis), `Xslt.XPath/Xdm/Streaming/StreamSelect.cs`.
- **Reproduction** (default `Restricted`, a 1 MB thread stack, which is the caller's stack for the XPath and XQuery entry points): `XPathExpression.Compile("1" + string.Concat(Enumerable.Repeat("+1", 1000)))`, the same as an XQuery main expression or prolog `declare variable $v := ...`, and as a stylesheet `select`/AVT/global variable compiled on the caller's thread. Output of the child process: `Stack overflow. Repeated 441 times: at XPathExpression+Checker.Check`. 600 links worked. The chain `a or b or ...`, `'a' || 'a' || ...` (a `concat` call tree), `a | a`, `x ! y`, `f()()()`, `a?b`, `a except a` fail the same way; a flat comma sequence, a long path `a/a/a/...` and chained predicates do not (one node with an array). The parser's chain budget (4 000) does not protect later recursive passes. With `EnableStreamabilityAnalysis = true` a streamable mode with a 1 000-link `select` overflows in `PostureSweepAnalyzer.WalkExpressions`/`ContainsCurrentGroup`.
- **Why it matters:** uncatchable process death from one 4 KB expression, with the defaults, in a host that accepts expressions or stylesheets from tenants. Not the budget, `try/catch` or a time limit helps.
- **Fix:** see the fix status above. Verified by 270 child-process probes (1 000 and 3 900 links, 1 MB thread and main thread, `restricted` and `legacy`).
- **Residual risks:** (1) evaluation of a chain longer than about 600 links on a 1 MB caller stack ends in `XSEC0002` (a clean error, not a crash; the XSLT worker with 256 MB runs 4 000); an iterative evaluator for arithmetic, boolean and set chains would lift that. (2) The AST node types are records: `ToString()`, `Equals` and `GetHashCode` on a deep tree recurse; nothing in the library calls them on a whole tree today. (3) A future recursive pass over `Expr` that forgets the guard reintroduces the problem; the probes `rt13-*` catch it for the entry points they cover.

## 3. Suspected findings (read, not run)

| Id | Severity | Finding | Why not run |
|---|---|---|---|
| RS-01 | Medium (needs `EnableSchemaAwareness` and network with an allow-list) | Schema load fall-through. `SchemaImports.cs` gives the schema compiler a resolver over `AccessScope` and sets `FileAccess = Unrestricted`, `AllowNetwork = policy.Read.AllowsNetwork`. When the resolver returns null (404, over the size cap, timeout), `SchemaCompilation.cs` retries through `SchemaAccess.Open`, whose `HttpClient` (`SchemaLoadOptions.cs:119`) follows redirects automatically, has no host allow-list and no private-address check. A server on the allow-list can answer the first request with 404 and the second with a redirect to `169.254.169.254`. Fix (small): when a resolver is supplied, null means "not found"; set `AllowNetwork = false` and `FileAccess = Deny` in the copied options. | needs a two-phase local HTTP server |
| RS-02 | Medium (standalone use of `Xslt.Schema`) | `SchemaAccess` is a second, weaker access check: a lexical prefix test only (no link or junction resolution, no stream or device check, no re-check after open), the unguarded `HttpClient` above, no cancellation, and `XsdSchemaCompiler.Load(Uri)` opens the root document unchecked. `xs:include`/`xs:import`/`xs:redefine` of an untrusted schema therefore have the weaknesses SEC7 removed from `AccessScope`. Location hints are off by default (sound). Fix (medium): delete `SchemaAccess.DenyRead/Open` and route through `AccessScope` (`Xslt.Schema` already sees the internals of `Xslt.XPath`). | time; junction setup |
| RS-03 | Medium (fn:transform fallback closed in SEC10b; `fn:load-xquery-module` without a policy still open) | The planned XPath-only and XQuery default "a context without a policy behaves as `Legacy`" keeps `FnTransform` and `LoadXQueryModule` on and takes the root from the static base URI. With RT-03 and RT-04 unfixed that default reads any file. Also the fallback of `FnTransformHook` is `Legacy` (RT-02: closed for static expressions; the fallback itself stays until SEC10b). The default for a context without a policy should have the features of `Restricted`. | design, nothing to run before SEC10b |
| RS-04 | Low | Process-wide settable statics: `TransformHookRegistry.Default`, `XmlParserHookRegistry.Default`, `XQueryHookRegistry.Default/RunFactory`, `Atomics.ImplicitTimezoneMinutes` are public setters; any code in the process can replace the hook that every run without an explicit one uses. `XQueryEngine.Install(moduleResolver)` installs one trusted resolver for all tenants, and `Install`/`Uninstall` race with running transformations. Fix: set-once, or internal with one documented installer. | no exploit without host code |
| RS-05 | Low, **EntityCache part fixed** (`386021f`; tests `EntityCacheScopeTests`, `EntityCacheKeyingTests`) | Caches shared between runs: `UnparsedEntities.EntityCache` was keyed by the document object and filled under the policy of the first run that asks (a document the host shared between tenants kept that answer; it is keyed by the access scope of the run, then the document, now); `NumberFormat.Cache` stops caching after 1000 entries, so one tenant can fill it with junk and slow `xsl:number` for everyone; `RegexTranslator.Cache` is cleared at 512 entries (same effect, plus compile cost). `LegacyDocCache` is reachable from static expressions (RT-01) and can serve stale content across compilations. None leaks data by itself. | effect is performance only |
| RS-06 | Low | Every run and every nested `fn:transform` starts a thread with a 256 MB stack (`XsltTransformation.cs:112`); with `MaxNestedTransforms = 8` one run can reserve 2 GB of address space, and a host with many concurrent runs multiplies that. Reserve is not commit on Windows; the effect on Linux containers with a memory limit was not measured. | needs a load test |
| RS-07 | Low | `PathGuard.ResolveLinks` touches the file system (existence and link target of every parent) for a path that is outside the roots before the containment test, and returns distinct reasons (link cannot be resolved, stream, device). Timing and reason are a weak oracle for the existence of directories outside the roots. Fix: test the lexical form against the lexical roots first when no link is involved, and use one reason. | timing measurement |
| RS-08 | Low | `NetworkFetcher.IsBlocked` does not treat the deprecated IPv4-compatible IPv6 form (`::a.b.c.d`) as IPv4, so `::127.0.0.1` is not classified as loopback. Most stacks do not route it. Only relevant with the network on and such a literal on the allow-list or returned by DNS. | network is off in `Restricted` |

Also suspected and already listed in the brief (S2, not run here either): the XSLT `*-available` functions answer `false` for `XSEC0002` to `XSEC0004` raised during a load.

## 4. Checked and found sound

| Area | How it was checked | Result |
|---|---|---|
| Run-time reads in XSLT: `doc`, `document`, `unparsed-text`, `json-doc` outside the root | run: relative `../`, absolute, and with `xml:base` pointing outside on the instruction | `XSEC0001` each time, text redacted |
| Path and URI spellings (XPath-only, `unparsed-text`, `Restricted`) | run, 29 forms: `../`, `..%2F`, `%2e%2e/`, backslashes, `file://localhost/`, `file:/C:/`, `site/../outside`, `..%5C`, upper-case scheme, mixed-case directory, `::$DATA` (outside and inside), `//?/C:/`, `file://127.0.0.1/c$/`, trailing dot, trailing `%20`, `dir./`, `NUL`, `CON`, `CONIN$`, `COM1`, `aux.txt`, double encoding `%252f`, overlong UTF-8 `%c0%ae`, full-width dots and slashes, query string, fragment | every outside form denied (`XSEC0001`) or not found (`FOUT1170`); aliases of a file inside the root (case, trailing dot or space) read that file, which is inside; UNC refused before any I/O; streams and `\\?\` refused; `CON`, `COM1`, `CONIN$`, `aux.txt` gave `FOUT1170` without blocking on this OS build (S4 stays valid: OS-dependent) |
| Junctions, symbolic links, 8.3 names, result-document writes | existing `FileSystemHostileTests` read; not re-run | not contradicted by anything found |
| `xsl:result-document` under `Restricted` | read (`AccessScope.DenyWrite`); nested `fn:transform` secondary results go to a collecting handler, no file appeared in the RT-02 probe | no write primitive found |
| `collection()`, `uri-collection()` | run | `FODC0002`, no built-in loader |
| `environment-variable`, `available-environment-variables`, `system-property` | run | empty, empty, fixed strings (`Xslt.Transform`, `0.1`, a placeholder URL) |
| External entities, parameter entities, external DTD subset | run: a document below the root with `<!ENTITY % p SYSTEM "file:///.../outside/secret.txt"> %p;`, a general external entity, and an external subset | nothing loaded, no content in the result, internal ATTLIST default applied |
| Entity expansion at run time | existing `EntityExpansionTests` read; billion laughs through `parse-xml` in a static expression run (RT-05 shows the compile-time gap only) | run-time cap holds per the tests |
| `xsl:import-schema` with a location outside the root; `xs:include` of an outside file from an inline schema | run with `EnableSchemaAwareness = true` | `XSEC0001` (static) both times; without `EnableSchemaAwareness`: `XTSE1650` |
| `xsl:include`/`xsl:import` outside the root, `xsl:use-package` | read (`ModuleLoader.cs:32`, packages only through the host resolver) | sound by reading |
| Regex at run time | run (XQuery `matches` with `^(a+)+$`) | `XSEC0006` after 2.2 s |
| Depth bombs in parser, evaluator, serializer, JSON, regex translator, stylesheet nesting, deep source trees | `tools/SecurityFuzz probe --policy restricted --quick` run at this commit | ALL PASS (about 60 probes) |
| Infinite recursion in XQuery on a 1 MB main-thread stack | run: `declare function local:f($x) { local:f($x + 1) + 1 }; local:f(1)` | `XSEC0002` after 0.2 s, no crash |
| Thread-static state after an aborted run | read: every XSLT run executes on its own thread (`OnLargeStack`), so `IterateFrame._stack` and `RegexGroupHolder.Active` die with it; `XQueryModuleHost._depth` and the timezone scope are restored in `finally`; decimal formats are `AsyncLocal` | no pooled thread is poisoned |
| Process, assembly loading, reflection emit, script | grep of `src` for `Process.Start`, `Assembly.Load`, `Activator.`, `Reflection.Emit`, `DynamicMethod`, `Type.GetType(` | no hit |
| Extension functions and `Services` | read ([security.md](security.md) EX4, `ExtensionContext`) | host-registered only; nothing reachable without registration |
| HTTP client | read `NetworkFetcher.cs` (manual redirects, per-hop check, check on the connected address, no proxy, no cookies) | sound by reading except RS-08; existing `NetworkHostileTests` not re-run |
| A DTD with large default attributes in the stylesheet module itself | run | compiled in 1.1 s, 69 MB |
| `format-integer(100000000000, 'I')`, `xsl:number value="3000000000" format="I"` | run | no blow-up (falls back to digits) |

Claims of the brief that were "by reading, not run" and were run here:

| Claim (brief section) | Result |
|---|---|
| R1: a quantified expression is not stopped by `MaxSteps` or the wall clock | confirmed: `some $a in 1 to 9000000, $b in 1 to 9000000 satisfies $a + $b eq 0` with a 20 s wall clock was still running after 40 s |
| R1: inline-function recursion bypasses `MaxRecursionDepth` | confirmed: `let $f := function($f, $n) { $f($f, $n + 1) } return $f($f, 1)` under `Restricted` ended in `XSEC0002` from the stack probe only after 10.7 s and 422 MB |
| D3: XQuery has no budget | confirmed: a FLWOR over 10^10 tuples with the S1 values on `XQueryCompiler.Security` was still running after 40 s |

## 5. What was not tested

- **Linux and macOS:** `/proc`, `/dev`, FIFOs, case-sensitive roots, symbolic links without privileges. Everything ran on one Windows build.
- **Network:** no HTTP server was started; redirects, DNS rebinding, slow bodies and RS-01, RS-08 rest on reading and on the existing tests, which were not re-run.
- **Links:** junction and symlink races (swap between check and open), the write path with links. Read only.
- **Concurrency:** no stress run of concurrent transformations with different policies; section 4 and RS-04, RS-05 are from reading.
- **Schema library:** depth and derivation bombs, content-model (UPA) blow-up, identity constraints, the standalone validator on hostile instances. Only the pattern facet (RT-09) and two access cases were run.
- **Streaming, packages, accumulators, merge, extension functions:** read at the access boundary only.
- **Fuzzing:** the fuzzer was not run; only the probe set.
- **S2 side finding** (limit errors swallowed by `*-available`) and `stylesheet-location` with `xml:base` (RT-04): not run.
- **Timing side channels** and RS-07: not measured.
- **Serialization multipliers** other than the character map (RT-10).
- No finding was checked against a fix; sizes are estimates from the code read.

## 6. Prioritised fix list and fit with the decision brief (section 5)

Counts of verified findings: critical 3, high 4, medium 3, low 2. Suspected: medium 3, low 5.

| Priority | Fix | Findings | Size | Where in the plan |
|---|---|---|---|---|
| 1 | Static evaluation under the policy of the compilation: policy, resolvers over the compilation's `AccessScope`, transform hook, budget and limits on the static `DynamicContext`; `Compile` with a `CancellationToken`; the last fallback of `FnTransformHook` is never `Legacy` | RT-01, RT-02, RT-05 | small to medium, one package | **new step 4f, before step 6 (SEC10a)**. Without it the flip makes a default that reads any file at compile time |
| 2 | Roots are bound from what the host supplies, never from the static base URI the text can change; nested runs inherit their caller's roots | RT-03, RT-04, RS-03 | small to medium | RT-04 as **new step 4g before step 6**; RT-03 and RS-03 are a **precondition of step 10 (SEC10b)** and should be written into its content. For XQuery hosts that use `Restricted` today it is urgent regardless of the flip |
| 3 | Character budget for defaulted attributes (or per loaded document) | RT-06, RT-11 | small | **new step 4h before step 6**; independent of everything else |
| 4 | Count what is constructed: nodes and text of temporary trees per run, array and map sizes, ticks in deep copy | RT-07 | medium | extend **step 4c (R1)**. S1 (step 5) promises "stop a runaway stylesheet"; with only the R1 ticks it stops loops, not three-line memory bombs. If this is not done, step 5 must say so in the documentation |
| 5 | Clock polled by time, integer size limit, limits polled in the string and regex sites | RT-08 | small | with **step 4c**, gate of **step 5**: add "a run with fewer than 1024 expensive steps ends within twice the timeout" |
| 6 | Output counted after serialization | RT-10 | small | with **step 4d (R2)**, same file and same counter object |
| 7 | Regex timeout in the schema library; schema reads only through `AccessScope` | RT-09, RS-01, RS-02 | medium | not on the path to step 6 unless `EnableSchemaAwareness` is meant to be safe under `Restricted`; then before step 6. Otherwise state in [security.md](security.md) that schema-aware processing of untrusted schemas is not covered yet |
| 8 | Redaction of URI-form roots; document path-returning functions | RT-12 | small | with **step 4e** (documentation step) |
| 9 | Registries set-once, cache hygiene, stack size as an option, path oracle | RS-04 to RS-08 | small each | after step 6, API review |

Effect on the LIM steps and the cost principle:

- Fixes 1 and 2 put a policy on contexts that had none. That is compile-time work and XQuery entry-point work, not the hot path of a run; it must still pass `quick` (step 2 gate), and it interacts with LIM1 only in that `SetRunSecurity` gains a second caller. Do fix 1 after LIM1 (step 2) or rebase it; both touch `DynamicContext` set-up but not the same lines.
- Fix 4 adds counters at tree construction. They must follow D4 (a null reference when no limit is set) so that the `Permissive` baseline stays byte-identical; under `Restricted` they are a new per-node cost that LIM0's `--policy restricted` profile has to measure before step 5.
- Fix 5 changes when the clock is read; the `budget` profile (step 2 and step 11 gates) should be re-run after it.
- Nothing here contradicts decisions D1 to D6, S1 to S5 or R1 to R3. Two of them need an addition: S1 (the values are not a memory or time bound without fixes 4 and 5) and step 10 (the roots and the feature set of the no-policy default, fix 2).

Suggested gate for the flip (step 6), in addition to the existing ones: each verified reproduction of section 2 without a precondition (RT-01, RT-02, RT-05, RT-06, RT-07, RT-10) is a test in `tests/Xslt.Transform.Tests/Security/Hostile/` that ends in an `XSEC` code, and `CapabilityMatrixTests` gains the rows "static expression" and "nested run roots".

## RT-05 independent review (2026-11-19, reviewer: not the author, brief "break it")

Scope: commit `b2263a2` (parsing, compiling and regex matching under the token and deadline). Gates re-run on the reviewed tree: `Qt3Runner --xpath 20/31`, `XsltRunner --xslt 30`, `XsdTestRunner` baselines unchanged; `quick --compare` (permissive and restricted) 0 regressions, `xp-regex-matches` and `xp-compile-only` byte-identical. The polling wrappers are transparent: with `PollingXmlReader`/`PollingStream` forced on for every parse (no token, no-op poll) the XSLT 3.0 baseline (10 877) and QT3 3.1 baseline (22 049) still pass.

| Label | Severity | Finding | Reproduction (test) | Status |
| --- | --- | --- | --- | --- |
| RT-05-R1 | Medium, fixed | The cap on the translated length is checked after each piece, but a character class is one atom: `[\p{L}...]` with 60 000 escapes (300 KB pattern) allocated 3.5 GB and took 3 s before XSEC0002, 200 000 would run out of memory. | `RegexSliceReviewTests.ACharacterClass_IsAnAtom_AndTheCapStopsItWhileItIsRead` (allocation bound) | `CharClass.Weight`, checked in `ParseClass`: 3 ms, 2 MB |
| RT-05-R2 | Medium, fixed | An input that is one enormous text node, comment, attribute value or CDATA section is a single `XmlReader.Read`; the 256-read poll never runs. `Transform(Stream, token)` read all 300 MB after the cancel and then succeeded. | `Rt05ReviewTests.Transform_AnInputThatIsOneEnormousNode_IsStoppedByTheToken` | `PollingStream` (polls each read) for `Transform(Stream)`, `DefaultDocumentLoader`, schema documents; `stream-available` and the schema root-element scan poll too (`StreamAvailable_OfADocument...`) |
| RT-05-R3 | Low (default-path cost), fixed | `Wrap(reader, budget)` wrapped whenever a budget existed. `Restricted` (the default policy) has `MaxNodes` and `MaxRecursionDepth`, so every `doc()` and `parse-xml` on the default path got a wrapper, a delegate and a forwarded call per property read, with nothing to poll. | `PollingReaderTransparencyTests.ABudgetThatCannotStopAnything_IsNoWrapper` | `Wrap` returns the reader itself unless `budget.Interruptible` |
| RT-05-R4 | Medium, fixed (owner: "do the best") | The 524 288-character cap rejected patterns that built fine before (non-catchable XSEC0002 on the default path): 41 repetitions of \w, 56 of \W, 71 of \p{L}, 156 of \C. Measured: construction is linear for repeated classes (100 \w: 84 ms; 1 000: 0.25 s) and quadratic in the number of branches of an alternation, and in the adjacent literal nodes of a concatenation (an escaped character, a one-character class, an astral character, a non-capturing group): 67 000 escaped dots 1.2 s, 38 000 times a word and an escaped dot 5.4 s, spaces as \uXXXX escapes 1.7 s at the old cap. So the cap refused what was cheap and accepted what was slow. | `RegexCostRuleTests` (counts that must build, families that must be refused, bounded time of the accepted maximum), `RegexSliceReviewTests` | Fixed: the cap is an estimated cost, not a length (security.md, "Regular expressions under a token or a deadline": weights, measurements, limits). 1 000 \w, 1 000 \W, 1 500 \p{L}, 100 000 dots, 20 000 keyword words and any amount of plain text build; the slowest accepted pattern measured 1.6 s; ordinary text with spaces and punctuation is translated as characters, not escapes, so it is linear. A nested class subtraction counts its enclosing classes (R1 semantics kept: one class is capped while it is read, at 4 194 304 units, 60 000 \p{L}: 2 ms and 2 MB). **Strongest counter-argument:** the weights are calibrated on one runtime and one machine, and the estimate is a model of the constructor, not a measurement; a slower machine or a changed BCL makes the accepted maximum slower (the shape holds, the constants move), and the constructor stays uninterruptible for the 1.5 s it can still take. What would change it: a BCL that builds nodes in linear time (the quadratic terms go), or a host that needs more than the limit (a documented opt-in raising it, not done: no request). |
| RT-05-R5 | Low, fixed | A `WallClockTimeout` without a token did not stop the parse of a stylesheet module (4 s for 6 million comments under a 300 ms deadline) or of an `xsl:evaluate` expression: the compile-time and parser polls keyed on the token only, although security.md says "the token and the deadline". | `Rt05DeadlineOnlyReviewTests` (two facts, un-skipped), `Rt05CompileBudgetTests` | Fixed: a compilation has a budget (token plus the policy deadline, `XsltCompilerOptions.CompileBudget`); the module copy and readers, the XPath parser and the schema document copy poll it; `xsl:evaluate` passes the budget of the run. No wrapper and no poll without a token and a deadline. Under the default policy (`Restricted`, deadline 5 min) a compilation now has a budget and wrappers: cost in CHANGELOG. Open: the schema loader and a running `use-when` expression still use the token (or a fresh deadline). |
| RT-05-R6 | Info | A regex that needs more than one slice (no policy `RegexMatchTimeout`, token or deadline set) runs 2 to 3.5 times as long as without a token (restart plus the timeout check of the engine): a 22-character `(a+)+$` backtrack took 1.6 s plain and 5.5 s under a token. The answer, the number of `xsl:message` calls and the function side effects are unchanged (arguments are evaluated once; the retry re-runs only the pure match). | `Rt05ReviewTests.SlowButSuccessfulMatch_UnderAToken_...` (counts the timed-out slices through first-chance exceptions) | accepted |

Checked and found correct: the arguments of a retried function are materialised sequences (no double evaluation); a slice timeout never leaks as `RegexMatchTimeoutException` (every call site that can receive a sliced regex has the retry catch; `XsdPattern` only ever gets the policy timeout); XSEC0004/XSEC0003 from a cancelled `doc()`, `parse-xml`, regex match are not catchable by `xsl:try` or XQuery `try/catch *`; a cancelled parse or compile leaves no entry in the document, module, `xsl:evaluate` or regex caches (they are filled after success); chunk boundaries of the text readers (surrogate pairs at 8192, 16384 and 81920 characters, BOM, declared encodings UTF-8/16/32/Latin-1, empty input, 5 MB single line, CRLF) give the same result with and without a token. Mutation check of the new tests: the poll in `PollingXmlReader.Read`, the translator poll and cap, `ReadToEnd`, `RegexRetry`, the token of `fn:transform`, `xsl:evaluate` and `Transform(Stream)` each turn a test red; survivors: the second reader wrap of `ModuleLoader` (the same buffer is parsed twice; only a cancel in the last 255 reads of the first pass would show it), the three loop polls of `SchemaCompilation.Run` (the poll in `ProcessDocument` catches a pre-cancelled token first) and the token of the `as` attribute parse (the declaration loop catches it next); `CopyToPolling` in `SchemaImports` was not mutated (its test streams never end and would fill memory).

Still open from the author's list: the standalone `XsdSchemaCompiler` has no public token, `XsdValidator` and the streaming token source are not polled (they stay open; `XsdValidator` location hints, `StreamedSourceDocument` and `IStreamTokenSource` are the remaining unpolled `XmlReader.Create` sites, plus the host-configured catalog `XDocument.Load` in `SchemaLoadOptions`).
