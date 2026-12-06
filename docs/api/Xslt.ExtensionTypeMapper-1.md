# `ExtensionTypeMapper<T>` class

Namespace: `Xslt` | Package: `Xslt.XPath` | [API reference](README.md)

```
public abstract class ExtensionTypeMapper<T>
```

Maps a .NET type of the host (a record, a POCO, an enum) to one XDM item and back, so host functions can use it as parameter and result type (also as `T?`, `T[]`, `IEnumerable<T>`, `List<T>`). Register an instance with [``` ExtensionFunctionSetBuilder.AddTypeMapper(ExtensionTypeMapper<``0>) ```](Xslt.ExtensionFunctionSetBuilder.md#m-addtypemapper-t-extensiontypemapper-t) before the functions that use the type; the engine never creates a mapper or a `T` by itself. The declared item type is enforced by the function conversion rules before [`ExtensionTypeMapper.FromItem(IItem)`](#m-fromitem-iitem) runs and the produced item should match it. Exceptions thrown by a mapper become `XEXT0001` like any host failure.

## Constructors

<a id="m-extensiontypemapper"></a>
### `ExtensionTypeMapper()`

```
protected ExtensionTypeMapper();
```

## Properties

<a id="m-xdmitemtype"></a>
### `XdmItemType`

```
public abstract string XdmItemType { get; }
```

The XDM item type without an occurrence indicator, for example `map(xs:string, item()*)`, `xs:string` or `element(item)`.

## Methods

<a id="m-fromitem-iitem"></a>
### `FromItem(IItem)`

```
public abstract T? FromItem(IItem item);
```

Converts one XDM item (already coerced to [`ExtensionTypeMapper.XdmItemType`](#m-xdmitemtype)) to a .NET value.

<a id="m-toitem-t"></a>
### `ToItem(T)`

```
public abstract IItem ToItem(T? value);
```

Converts a .NET value to one XDM item. Never called with `null` for a reference type (that is the empty sequence or an error, by the declared occurrence).
