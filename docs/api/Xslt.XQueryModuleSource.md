# `XQueryModuleSource` class

Namespace: `Xslt` | Package: `Xslt.XQuery` | [API reference](README.md)

```
public sealed class XQueryModuleSource
```

The text of one query module and where it came from (its location is the base URI for its own relative location hints and its identity in the module cache).

## Constructors

<a id="m-xquerymodulesource-string-string"></a>
### `XQueryModuleSource(string, string)`

```
public XQueryModuleSource(string text, string? location);
```

The text of one query module and where it came from (its location is the base URI for its own relative location hints and its identity in the module cache).

## Properties

<a id="m-location"></a>
### `Location`

```
public string? Location { get; }
```

The absolute URI the text was read from, or null when the host has none.

<a id="m-text"></a>
### `Text`

```
public string Text { get; }
```

The module text.
