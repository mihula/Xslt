# `XPathNamespaceAttribute` class

Namespace: `Xslt` | Package: `Xslt.XPath` | [API reference](README.md)

```
public sealed class XPathNamespaceAttribute : Attribute
```

Declares the namespace URI of the extension functions of a class. Required by [`ExtensionFunctionSetBuilder.Type(Action<ExtensionFunctionOptions>)`](Xslt.ExtensionFunctionSetBuilder.md#m-type-t-action-extensionfunctionoptions) and the only way [`ExtensionFunctionSetBuilder.AddAssembly(Assembly, Func<Type, Boolean>, Action<ExtensionFunctionOptions>)`](Xslt.ExtensionFunctionSetBuilder.md#m-addassembly-assembly-func-type-bool-action-extensionfunctionoptions) recognises a class: a type without it is never registered.

Inherits from [`Attribute`](https://learn.microsoft.com/dotnet/api/system.attribute)

## Constructors

<a id="m-xpathnamespaceattribute-string"></a>
### `XPathNamespaceAttribute(string)`

```
public XPathNamespaceAttribute(string namespaceUri);
```

Declares the namespace URI of the extension functions of the type.

## Properties

<a id="m-namespaceuri"></a>
### `NamespaceUri`

```
public string NamespaceUri { get; }
```

The namespace URI (non-empty, not reserved).
