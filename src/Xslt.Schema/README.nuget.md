# Xslt.Schema

A managed XML Schema (XSD) library for .NET 10, written from scratch in C# with no native or Java dependency: a schema compiler (`XsdSchemaCompiler`) that loads schema documents into an immutable `XsdSchemaSet`, and a validator (`XsdValidator`) that validates instances against it. It is built on `Xslt.XPath` (installed as a dependency) and is released in lockstep with the other packages of the family.

## Packages

| Package | Contains | Depends on |
| --- | --- | --- |
| `Xslt.XPath` | XPath 2.0 / 3.1, Functions and Operators, XDM | none |
| `Xslt.Schema` (this package) | XSD schema compiler and validator | `Xslt.XPath` |
| `Xslt.XQuery` | XQuery 3.1 compiler and evaluator | `Xslt.XPath` |
| `Xslt.Transform` | XSLT 2.0 / 3.0 processor | `Xslt.XPath`, `Xslt.Schema` |

`Xslt.Transform` depends on this package because its compiler options expose schema types. Install `Xslt.Schema` on its own when you only need schema loading and validation.

Trimming and native AOT: the package declares IsTrimmable and IsAotCompatible; host extension function registration in Xslt.XPath is the one part that is not trim-safe (see docs/packaging.md).

## Namespaces

All public types of the four packages are in two namespaces: `Xslt` (compile, run, configure, serialize, security, errors) and `Xslt.Xdm` (the data model: nodes, items, sequences, atomic values, `QName`, the streaming cursor). `using Xslt;` is enough for a host that compiles and runs; add `using Xslt.Xdm;` to read or build nodes and values. This package provides the schema loader and validator (`XsdSchemaCompiler`, `XsdSchemaSet`, `XsdValidator` and their options and results) in `Xslt`.

API reference: one page per public type, generated from the XML comments, in `docs/api/README.md` of the repository (for example `docs/api/Xslt.XsdSchemaCompiler.md`, `docs/api/Xslt.XsdValidator.md`); the IntelliSense of the package carries the same comments.

## Support level

The implementation covers XSD 1.0; XSD 1.1 is not supported (it is planned work, `docs/xsd11-plan.md`). The schema library also backs the opt-in schema-aware processing of `Xslt.Transform`, `Xslt.XPath` and `Xslt.XQuery`. See the repository documentation (`docs/schema-design.md`, `docs/spec-coverage.md`) for the current scope and known limits.

## License

Source-available under a commercial license: see `EULA.md` in this package (the EULA text is authoritative). Third-party-derived data is listed in `THIRD-PARTY-NOTICES.md`.
