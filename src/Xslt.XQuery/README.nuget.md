# Xslt.XQuery

A managed XQuery 3.1 compiler and evaluator for .NET 10, written from scratch in C# with no native or Java dependency. `XQueryCompiler` compiles a query (or a library module) once; `XQueryContext` carries the dynamic inputs such as the context item and external variables. It is built on `Xslt.XPath` (installed as a dependency) and is released in lockstep with the other packages of the family.

`XQueryEngine.Install()` is the opt-in that makes `fn:load-xquery-module` available to XSLT runs of `Xslt.Transform`; `Xslt.Transform` itself does not depend on this package.

## Packages

| Package | Contains | Depends on |
| --- | --- | --- |
| `Xslt.XPath` | XPath 2.0 / 3.1, Functions and Operators, XDM | none |
| `Xslt.Schema` | XSD schema compiler and validator | `Xslt.XPath` |
| `Xslt.XQuery` (this package) | XQuery 3.1 compiler and evaluator | `Xslt.XPath` |
| `Xslt.Transform` | XSLT 2.0 / 3.0 processor | `Xslt.XPath`, `Xslt.Schema` |

Trimming and native AOT: the package declares IsTrimmable and IsAotCompatible; host extension function registration in Xslt.XPath is the one part that is not trim-safe (see docs/packaging.md).

## Namespaces

All public types of the four packages are in two namespaces: `Xslt` (compile, run, configure, serialize, security, errors) and `Xslt.Xdm` (the data model: nodes, items, sequences, atomic values, `QName`, the streaming cursor). `using Xslt;` is enough for a host that compiles and runs; add `using Xslt.Xdm;` to read or build nodes and values. This package provides the XQuery compiler and executable (`XQueryCompiler`, `XQueryExecutable`, `XQueryContext`, module resolvers) in `Xslt`.

API reference: one page per public type, generated from the XML comments, in `docs/api/README.md` of the repository (for example `docs/api/Xslt.XQueryCompiler.md`, `docs/api/Xslt.XQueryExecutable.md`); the IntelliSense of the package carries the same comments.

## Support level

Schema import and `validate` work when the host supplies a schema (`Xslt.Schema`, opt-in). Not supported: XQuery Update, Full Text and Scripting, an XQuery 1.0 mode, and the static typing feature. Without a policy, a query reads files only below the static base URI, has no network and no `fn:transform`, but has no limits or budget: set `XQueryCompiler.Security` (for example `SecurityPolicy.Restricted`) for untrusted queries (`docs/security.md`). See the repository documentation (`docs/xquery-support.md`, `docs/spec-coverage.md`) for the coverage matrix.

## License

Source-available under a commercial license: see `EULA.md` in this package (the EULA text is authoritative). Third-party-derived data is listed in `THIRD-PARTY-NOTICES.md`.
