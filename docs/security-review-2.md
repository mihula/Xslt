# Security review 2 (independent, adversarial)

Scope: default (nothing set) and `Restricted` as threat models, main at `60a20e0`. Windows 11, .NET 10, Release build. Probes were throw-away console programs in the scratchpad (not committed); each CONFIRMED item was run. Regression tests (skipped when the review was written, un-skipped by the fixes): `tests/Xslt.Transform.Tests/Security/Hostile/SecurityReview2Tests.cs`.

**Headline.** No file, network, write or feature-switch bypass was found. The weaknesses are resource exhaustion that evades the limits (single long steps, uncounted amplifiers). Each one ends in a hang that the 5 minute wall clock cannot interrupt, or in a raw `OutOfMemoryException` instead of `XSEC0002`.

## Status of the fixes

SECREV2-1 to SECREV2-6 are fixed, see [security.md](security.md), "SECREV2: fixes of the second independent review". The repro tests are un-skipped, reduced to a few seconds and corrected (the original bodies nested a template in a template, so they never ran as written): `SecurityReview2Tests` in `Xslt.Transform.Tests/Security/Hostile` and in `Xslt.XQuery.Tests`. Fix details that differ from the suggestions: SECREV2-1 charges one row of pairs per outer item (not `na*nb` up front, so an early hit costs little); SECREV2-2 also applies when only a wall clock is set; SECREV2-3 wraps the writer only for indented output (no allocation otherwise); SECREV2-4 counts the nodes of XQuery constructors per run on the budget (a per-tree check cannot see ten million small trees). SECREV2-7 is an owner decision (undecided); following the review's recommendation the behaviour is kept and documented (security.md "An empty builder is Legacy (SECREV2-7)", the XML documentation of `SecurityPolicyBuilder`, CHANGELOG). Of the SUSPECTED items `WordSets` is capped at 1024 entries; the `EntityCache` keying (fixed later, `386021f`) and the standalone `XsdSchemaCompiler` loaders (fixed later, RS-02) were open at that time.

## CONFIRMED findings

| Id | Severity | Status | Finding |
|---|---|---|---|
| SECREV2-1 | High (DoS) | Fixed | Relational general comparison is quadratic in one step, uninterruptible |
| SECREV2-2 | Medium | Fixed | Huge `xs:decimal` / `xs:integer` parse or print from a 10 M char string is one uninterruptible step (extends the open "integer parse" item) |
| SECREV2-3 | Medium | Fixed | Indented serialization of a deep tree is quadratic; `MaxOutputCharacters` does not see it |
| SECREV2-4 | Medium | Fixed | `fn:analyze-string`, `json-to-xml`, `parse-json`, `string-to-codepoints` and XQuery constructors exceed `MaxNodes` / `MaxSequenceLength` (raw OOM) |
| SECREV2-5 | Low-Medium | Fixed | `format-date`/`dateTime`/`time` width modifier pads past `MaxStringLength` |
| SECREV2-6 | Low | Fixed | `$err:description` of caught `unparsed-text`/`json-doc` errors carries the full host path |
| SECREV2-7 | Low (footgun) | Closed by owner decision 2026-11-20 (keep the behaviour, document it: security.md, builder XML doc, README, api-review.md section 8) | `new XsltSecurityOptions()` is `Legacy`: every protection off |

### SECREV2-1 quadratic general comparison (High)
Repro (default policy, nothing set; also XQuery under `Restricted`):
```xml
<xsl:variable name="a" select="(1 to N) ! (. * 1)"/><xsl:variable name="b" select="(-N to -1) ! (. * 1)"/>
<xsl:template match="/"><xsl:value-of select="$a &lt; $b"/></xsl:template>
```
Observed: N=30 000 5.5 s, 60 000 23 s, 120 000 94 s (quadratic, about 6 ns per pair); N=300 000 did not finish in 40 s although `WallClockTimeout` was 8 s. `MaxSequenceLength` allows N=10 000 000 (about 7 days). The whole thing consumes 3 steps. `$a = $b` with two `xsl:variable` string/integer sequences showed the same (the hash index `AtomIndex` did not engage; in XQuery `=` was indexed but `<` was not). Expected: `XSEC0003` at the deadline. Fix: tick the budget (or poll `Poll()`) inside the pair loop of `Atomics.GeneralCompare` every few thousand pairs, and/or charge `na*nb` steps up front when a budget exists; relational ops over homogeneous numeric sequences can be answered from min/max in O(n+m).

### SECREV2-2 huge number literal/parse (Medium)
`string-length(string(xs:decimal('1' || string-join((1 to 10000000) ! '0'))))` and `xs:integer(string-join((1 to 9000000) ! '9'))` ran past 60 s / 100 s with `WallClockTimeout` 30 s (killed by external timeout). Input is below `MaxStringLength` (100 M). Documented as open ("parse guard") only for `xs:integer`; `xs:decimal` is also affected. Fix: refuse digit strings above 1 000 000 digits in the integer/decimal constructors under a policy (same bound as the product limit).

### SECREV2-3 indent amplification (Medium)
```xml
<xsl:output indent="yes"/>
<xsl:template match="/"><xsl:copy-of select="parse-xml(string-join((1 to 5000) ! '&lt;a>') || string-join((1 to 5000) ! '&lt;/a>'))"/></xsl:template>
```
Observed: counted output about 35 000 characters, serialized 50 024 997 characters (1430x). Depth 20 000 (counted 140 000) raised `OutOfMemoryException` in 3.9 s with a 2 GB heap; depth 60 000 parses fine and would serialize to about 7e9 characters. Same through `serialize($tree, map{'indent':true()})` (OOM after 15 s; the returned string also exceeds `MaxStringLength`). Fix: count indentation in the serializer writer (counting `TextWriter`, only with the limit), and apply `MaxStringLength` to the result of `serialize()`.

### SECREV2-4 uncounted amplifiers (Medium)
With a 6 GB heap and `Restricted` defaults: `json-to-xml('[' || $big || '1]')` (67 M char JSON, 33 M elements) ended in `OutOfMemoryException` after 24 s; `count(analyze-string($big,'a')/*)` with a 33-67 M char string: OOM in 6-12 s; `array:size(parse-json(...))` returned 33 554 433 (limit 10 M); `count(string-to-codepoints($big))` with a 67 M string returned 134 M items for two calls (lazy, but over `MaxSequenceLength`). XQuery `count(for $i in 1 to 9000000 return <a><b/><c/></a>)` under `Restricted`: OOM after 17 s (27 M nodes vs `MaxNodes` 10 M; already listed as "not counted yet"). Big string built with `fold-left(1 to 25, 'a', function($s,$i){$s||$s})`. Expected: `XSEC0002`. Fix: pass the `MaxNodes` counting sink to `analyze-string`/`json-to-xml` result construction, check array/map sizes in `parse-json`, check `string-to-codepoints` length against `MaxSequenceLength`.

### SECREV2-5 format-date width (Low-Medium)
`string-length(format-date(xs:date('2000-01-01'), '[Y0001,300000000]'))` returned 300 000 000 (limit 100 M, no error); `,1000000000` gave OOM with a 2 GB heap. Fix: check the requested min width against `MaxStringLength` in the date and number formatters.

### SECREV2-6 caught error text (Low)
`<xsl:try><xsl:value-of select="unparsed-text('missing.txt')"/><xsl:catch><xsl:value-of select="$err:description"/></xsl:catch></xsl:try>` writes `unparsed-text: cannot retrieve 'file:///C:/.../site/missing.txt'` (same for `json-doc`). `doc()` errors in the same position are redacted. Low because `static-base-uri()` already returns the real URI (documented). Also an existence oracle below the root only. Fix: redact when the error is created, not at the engine boundary.

### SECREV2-7 builder footgun (Low)
`new XsltCompilerOptions { Security = new XsltSecurityOptions { AllowNetwork = true } }` (an empty builder with one tweak) compiles to Legacy: `xsl:evaluate` ran (`1+1` gave `2`), 20 M item sequences allowed, `xsl:result-document` wrote `site/w-empty.txt`, no limits, no redaction (file reads stayed base-relative). Documented, but the obvious way to configure is the unsafe one. Suggest obsoleting the public parameterless constructor or making `XsltCompilerOptions.Security` setters require `From(Restricted)`; at least an XML-doc warning.

## SUSPECTED (read, not run)
- `Xslt.Schema` `SchemaCompilation.Syntax.cs: WordSets` is a process-wide dictionary that grows by every distinct attribute-list value of any schema compiled (never evicted): slow memory leak for a schema-aware multi-tenant host.
- `UnparsedEntities.EntityCache` keyed by document object (RS-05): first run's access decides; low. **Fixed** (`386021f`: keyed by the access scope of the run, then the document; tests `EntityCacheScopeTests`, `EntityCacheKeyingTests`).
- `XsdSchemaCompiler.Load`/`SchemaLoadOptions` still use `File.OpenRead` and an unguarded `HttpClient` for standalone `Xslt.Schema` use (RS-02 still open as read; the XSLT import path goes through `AccessScope` and was sound when run).

## Areas checked and found SOUND (run unless marked)
- XSLT reads under the default: `doc`, `document` (also with a second argument whose `xml:base` is outside), `unparsed-text`, `-lines`, `json-doc`, `xsl:source-document`, `xsl:stream`, `xsl:merge-source`, `xsl:include`, `xsl:import`, `xsl:import-schema` (location and inline `xs:include`/`xs:import`, http), `collection()`/`uri-collection()` (no loader), a junction inside the root pointing outside, `..`, `#fragment`, absolute URIs: all `XSEC0001`/`FODC0002`. `*-available` return `false`.
- Static expressions (`use-when`, static variable/param, `xml:base` on them): `doc`, `unparsed-text`, `json-doc`, `fn:transform` all refused; `environment-variable` empty; budget and regex timeout apply (`XSEC0003`, `XSEC0006`, `XSEC0002`).
- Feature switches: `xsl:evaluate` (`XTDE3175`, `system-property` `no`), `fn:transform` directly, via `apply(transform#1)` and `function-lookup`: `XSEC0005`; `load-xquery-module`: FOQM0006 / FOQM0002; `xsl:result-document` to the output dir, outside, absolute: denied, no file created.
- Nested runs with the features on (`fn:transform`): `stylesheet-base-uri`, `base-output-uri`, `stylesheet-location`, `stylesheet-node`, `package-location`, nested `xsl:result-document`: reads outside the caller's roots refused, no file written, `delivery-format=saved` unknown.
- XPath-only and XQuery no-policy default (SEC10b) with and without a host base URI, incl. `declare base-uri`, `import module at`, `function-lookup(unparsed-text)`, `fn:transform`, `load-xquery-module` with `content`: contained or refused.
- Per-run `t.Security` override: widening happens only if the host assigns it (documented); a cached `xsl:evaluate` expression compiled under a Permissive run is not reused to widen a later Restricted run on the same executable (4 interleaved runs).
- Schema compilation: nested `maxOccurs` content models up to 5000 compile in 0.5 s (counted occurrences are not expanded); ambiguous ones are rejected.
- Collation-based `distinct-values`, `sort`, `deep-equal`, `index-of`, `for-each-group` at 200 000 to 2 000 000 items: linear.
- Concurrency: no parallel execution in the engine; the static caches reviewed (`Numberer.Cache`, `WordSets`) are locked.

## Not done
Linux/macOS, network server tests, symlink races, UNC and 8.3 spellings beyond the earlier red-team list, XQuery module import under `Restricted`, fuzzing, benchmarks and conformance gates (not run per instructions).
