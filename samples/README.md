# Sample hosts

Four small console applications that use the library the way a customer would: only through the four NuGet packages, restored from the packed `.nupkg` files in a local feed folder (`samples/.feed`, created by the script), with no project reference and no `InternalsVisibleTo`. They are the check that the public API is usable without friend access before it is called frozen ([solution-review.md](../docs/solution-review.md)); gaps they found are recorded in [api-review.md](../docs/api-review.md) section 9.

| Sample | Packages | Shows |
| --- | --- | --- |
| `XsltHost` | `Xslt.Transform` | an XSLT transformation of a file under the default `Restricted` policy; the stylesheet reads a price list outside its own directory, which is refused (`XSEC0001`) until the host adds that one directory to `Security.AllowedDirectories` |
| `XPathHost` | `Xslt.XPath`, `Xslt.XQuery` | a host extension function used from an XPath expression and from an XQuery; a step budget (`XSEC0003`) and a `CancellationToken` (`XSEC0004`) |
| `SchemaHost` | `Xslt.Schema`, `Xslt.Transform` | an XSD compiled once, validation from a stream (with error codes), validation and a `StreamingCursor` pass over a 100,000-element generated document, and a schema-aware XSLT run with the same schema set |
| `SchemaAwareHost` | `Xslt.Transform` | opt-in schema awareness under the default `Restricted` policy: the same stylesheet (`xsl:import-schema`, strict validation of the source, typed `xs:decimal`/`xs:positiveInteger`/`xs:date` values, `xsl:validate`) is refused without `EnableSchemaAwareness` (`XTSE1650`), refused with it while the schema directory is outside the stylesheet's (`XSEC0001`), runs once the host names that one directory in `Security.AllowedDirectories`, and rejects a document that breaks the schema (`XTTE1510`) |

Namespaces a host imports (NS1, [api-review.md](../docs/api-review.md) section 10): `XPathHost` `Xslt.XPath` and `Xslt.XPath.Xdm` (plus `Xslt.XQuery`), `XsltHost` `Xslt.Transform`, `Xslt.XPath` (for `XPathErrorException`) and `Xslt.XPath.Xdm`, `SchemaHost` `Xslt.Schema`, `Xslt.Transform`, `Xslt.XPath.Xdm` and `Xslt.XPath.Xdm.Streaming`, `SchemaAwareHost` `Xslt.Transform`, `Xslt.XPath` (for `XPathErrorException`) and `Xslt.XPath.Xdm`.

Every sample prints what it does, exits with a non-zero code when a result differs from what it states and prints `<name> OK` as its last line; `run-samples.ps1` fails when that line is missing from a sample's output (the smoke check), and the samples build with `TreatWarningsAsErrors`.

## Run

```
pwsh samples/run-samples.ps1 [-PackageDirectory <dir>] [-Configuration Release]
```

With `-PackageDirectory` (the output of `dotnet pack Xslt.slnx -c Release -p:IncludeToolFriends=false -o <dir>`) the script restores the samples from those packages; without it the script packs the solution itself into a temporary directory first. It copies the four `.nupkg` files into `samples/.feed`, restores into its own package cache `samples/.packages` (so that an earlier pack of the same version is never taken from the user cache), then builds and runs each sample. The CI workflow runs it after the pack step on Windows and Linux. `samples/Directory.Build.props` stops the repository's build settings from applying to the samples, and the samples are not part of `Xslt.slnx` (they restore from the packed feed, which `dotnet restore Xslt.slnx` does not have; the pack-then-run script is their build and test step).
