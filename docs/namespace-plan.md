# Namespace layout

The public types of the four packages are in two namespaces. The namespace names what a host does with a type, not which package or which internal layer it lives in; a namespace spans the assemblies. The overview for hosts is in [api-design.md](api-design.md) section 2.

| Namespace | Contents | Public types |
| --- | --- | ---: |
| `Xslt` | everything a host calls or configures, from all four packages: compilers, executables, options, transformation, result, contexts, `XPathExpression`, security policy and builder, limits, features, extension function builders, the error family (`XPathErrorException` and children, `XsltStaticException`, `XsltDynamicException`, `SecurityPolicyException`), `SerializationParameters`, schema loading and validation (`XsdSchemaCompiler`, `XsdSchemaSet`, `XsdValidator`, ...), `XQueryCompiler` and friends | 90 |
| `Xslt.Xdm` | the data model a host reads and builds: `INode`, `IItem`, `ISequence`, `XdmSequence`, `XdmMap`, `XdmArray`, `XdmTreeBuilder`, `XdmDocument`, `XdmNode`, `QName`, the atomic `Xs*` types, and the streaming cursor types (`StreamingCursor`, `StreamingOptions`, `StreamNode`) | 44 |

Where each type is declared:

| Package (assembly) | Public types declared |
| --- | --- |
| `Xslt.XPath` | 43 in `Xslt` (evaluation, security, extensions, errors, `StaticNamespaces`, `SerializationParameters`); 44 in `Xslt.Xdm` |
| `Xslt.Schema` | 19 in `Xslt` |
| `Xslt.XQuery` | 10 in `Xslt` |
| `Xslt.Transform` | 18 in `Xslt` |

What does not follow the namespaces: the assembly and package names (`Xslt.XPath.dll`, `Xslt.Transform.dll`, ...), the folders, all internal namespaces (`Xslt.XPath.Functions`, `Xslt.Transform.Static`, `Xslt.Schema.ContentModels`, ...) and the test project namespaces. Internal types keep the namespace of their folder, so `InternalsVisibleTo` tests and the folder structure are untouched. A file that declares a public and an internal type keeps the internal types in a sibling file `<name>.Internals.cs` with the namespace of the folder.

## Rule of thumb

`using Xslt;` is enough for a host that compiles, runs and serializes (`XsltCompiler`, `XsltExecutable.Transform(Uri | Stream)`, `XdmResult.Serialize()`, policy, errors, schema loading, XQuery, XPath evaluation). Add `using Xslt.Xdm;` when the host reads or builds nodes and typed values (`XdmTreeBuilder.Load`, `INode`, the items of an `XdmSequence`, the streaming cursor). A host needs one or two `using` lines in every case:

| Host | `using` lines |
| --- | ---: |
| XSLT: run and serialize | 1 (`Xslt`), 2 with an explicit input document |
| XPath only | 2 (`Xslt`, `Xslt.Xdm`) when it reads result items, else 1 |
| XQuery | 2 or 1, as XPath |
| Schema validation plus XSLT plus streaming | 2 |

A type belongs in `Xslt.Xdm` when it is part of the XDM (an item, a node, a sequence, an atomic value, `QName`, a tree builder) or of the streaming cursor over XML; every other public type belongs in `Xslt`. A new public type goes into one of the two; a third public namespace is not added.

Why two namespaces and not one: the data model has 44 types, 25 of them the `Xs*` atomic value classes and `QName`; merged with the 90 host types the root namespace would list 134 types and the value classes would crowd the entry types in IntelliSense. A host that only runs transformations never needs the second namespace. Counter-argument: a namespace that spans four assemblies hides which package a type needs (a host that references only `Xslt.XPath` sees `Xslt` with fewer types than one that also references `Xslt.Transform`; the compiler says "type not found" rather than "add the package"); the package READMEs, [packaging.md](packaging.md) and the XML docs say which package provides what.

## Guards

- The simple name of a public type is unique across the four assemblies and no non-public top-level type of the four assemblies has the name of a public type: code in an internal namespace such as `Xslt.Transform.Static` finds a name in its own and enclosing namespaces before it looks at a `using`, so an internal type of the same name would silently win. `tests/Xslt.ApiSurface.Tests/NamespaceLayoutTests.cs` checks this by reflection, together with "every public top-level type is in `Xslt` or `Xslt.Xdm`".
- The API baseline (`tests/Xslt.ApiSurface.Tests/api-baseline`, [api-design.md](api-design.md) section 8) lists the namespace of every public type.
- The repository's own projects (`src`, `tests`, `tools`) import `Xslt.Xdm` through a global using in `Directory.Build.props`; the sample projects and every document sample write the `using` lines like a host.
- Doc samples and sample hosts compile against the public surface only (`tests/Xslt.Consumer.Tests`, `samples/`), with `using Xslt;` and `using Xslt.Xdm;`.
