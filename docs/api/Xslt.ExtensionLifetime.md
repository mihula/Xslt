# `ExtensionLifetime` enum

Namespace: `Xslt` | Package: `Xslt.XPath` | [API reference](README.md)

```
public enum ExtensionLifetime
```

How the instance of a type registered with a host factory ([`ExtensionFunctionSetBuilder.Type()`](Xslt.ExtensionFunctionSetBuilder.md#m-type-t-func-iserviceprovider-t-extensionlifetime-action-extensionfunctionoptions)) is obtained. The engine only calls the host's factory; it never creates objects itself.

## Members

| Name | Value | Description |
| --- | --- | --- |
| <a id="m-percall"></a>`PerCall` | 2 | The factory runs for every call. |
| <a id="m-pertransformation"></a>`PerTransformation` | 1 | The factory runs once per transformation (the instance is kept for the run); outside a transformation (plain XPath) it behaves as [`ExtensionLifetime.PerCall`](#m-percall). |
| <a id="m-singleton"></a>`Singleton` | 0 | The factory runs once, on first use, with the provider of the function set; the instance is shared by all transformations and must be thread-safe. |
