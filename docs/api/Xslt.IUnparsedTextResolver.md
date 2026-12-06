# `IUnparsedTextResolver` interface

Namespace: `Xslt` | Package: `Xslt.XPath` | [API reference](README.md)

```
public interface IUnparsedTextResolver
```

Reads text resources for `fn:unparsed-text`, `unparsed-text-lines`, `unparsed-text-available` and `fn:json-doc`.

## Methods

<a id="m-retrieve-string-string-dynamiccontext"></a>
### `Retrieve(string, string, DynamicContext)`

```
string Retrieve(string uri, string? encoding, DynamicContext context);
```

Returns the decoded text of the absolute `uri`; throws [`XPathDynamicException`](Xslt.XPathDynamicException.md) (FOUT1170 and friends) when it cannot be retrieved.

<a id="m-retrievejson-string-dynamiccontext"></a>
### `RetrieveJson(string, DynamicContext)`

```
string RetrieveJson(string uri, DynamicContext context);
```

The text of the absolute `uri` for `fn:json-doc`: like [`IUnparsedTextResolver.Retrieve(String, String, DynamicContext)`](#m-retrieve-string-string-dynamiccontext), but characters that are not valid in XML are passed through to the JSON parser (F&O 3.1 14.7.2) instead of being an error. The default is [`IUnparsedTextResolver.Retrieve(String, String, DynamicContext)`](#m-retrieve-string-string-dynamiccontext).
