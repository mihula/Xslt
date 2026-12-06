# `XsTemporal` class

Namespace: `Xslt.Xdm` | Package: `Xslt.XPath` | [API reference](README.md)

```
public abstract class XsTemporal : ItemBase, IAtomicValue
```

Common base of xs:dateTime, xs:time and the xs:gXxx types (xs:date is [`XsDate`](Xslt.Xdm.XsDate.md)).

Inherits from [`ItemBase`](Xslt.Xdm.ItemBase.md)

Implements [`IAtomicValue`](Xslt.Xdm.IAtomicValue.md)

Derived in this API by [`XsDateTime`](Xslt.Xdm.XsDateTime.md), [`XsGDay`](Xslt.Xdm.XsGDay.md), [`XsGMonth`](Xslt.Xdm.XsGMonth.md), [`XsGMonthDay`](Xslt.Xdm.XsGMonthDay.md), [`XsGYear`](Xslt.Xdm.XsGYear.md), [`XsGYearMonth`](Xslt.Xdm.XsGYearMonth.md), [`XsTime`](Xslt.Xdm.XsTime.md)

## Properties

<a id="m-hastimezone"></a>
### `HasTimezone`

```
public bool HasTimezone { get; }
```

True when the value has a timezone.

<a id="m-stringvalue"></a>
### `StringValue`

```
public override string StringValue { get; }
```

The canonical lexical form, with the timezone.

<a id="m-timezoneminutes"></a>
### `TimezoneMinutes`

```
public int? TimezoneMinutes { get; }
```

Timezone offset from UTC in minutes, or null when the value has no timezone.

<a id="m-type"></a>
### `Type`

```
public abstract XsType Type { get; }
```

The type tag of the value.

## Methods

<a id="m-equals-object"></a>
### `Equals(object)`

```
public override bool Equals(object? obj);
```

Overrides or implements `object.Equals`.

<a id="m-format-stringbuilder"></a>
### `Format(StringBuilder)`

```
protected abstract void Format(StringBuilder sb);
```

Appends the lexical form without the timezone.

<a id="m-gethashcode"></a>
### `GetHashCode()`

```
public override int GetHashCode();
```

Overrides or implements `object.GetHashCode`.

<a id="m-tostring"></a>
### `ToString()`

```
public override string ToString();
```

Overrides or implements `object.ToString`.
