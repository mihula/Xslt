# `XsDate` class

Namespace: `Xslt.Xdm` | Package: `Xslt.XPath` | [API reference](README.md)

```
public sealed class XsDate : ItemBase, IAtomicValue, IEquatable<XsDate>
```

xs:date. Proleptic Gregorian calendar; year 0 = 1 BCE (XML Schema 1.1 semantics, so "0000-01-01" is accepted). Timezone is an optional offset in minutes (-840..840); null = no timezone.

Inherits from [`ItemBase`](Xslt.Xdm.ItemBase.md)

Implements [`IAtomicValue`](Xslt.Xdm.IAtomicValue.md), [`IEquatable<XsDate>`](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

## Constructors

<a id="m-xsdate-long-int-int-int"></a>
### `XsDate(long, int, int, int?)`

```
public XsDate(long year, int month, int day, int? timezoneMinutes = null);
```

Creates an xs:date; `timezoneMinutes` is the offset from UTC in minutes, or null for none. Throws [`XPathDynamicException`](Xslt.XPathDynamicException.md) (`FORG0001` or `FODT*`) for components out of range.

**Parameters**

- `year`: The year; its absolute value must not exceed [`XsDate.MaxAbsYear`](#m-maxabsyear).
- `month`: The month, 1 to 12.
- `day`: The day of the month, valid for the month and year.
- `timezoneMinutes`: The offset from UTC in minutes (-840 to 840), or `null` for no timezone.

**Exceptions**

- [`XPathDynamicException`](Xslt.XPathDynamicException.md): The year is out of range (`FODT0001`), or the month, day or timezone is invalid (`FORG0001`).

## Properties

<a id="m-day"></a>
### `Day`

```
public int Day { get; }
```

The day of the month.

<a id="m-hastimezone"></a>
### `HasTimezone`

```
public bool HasTimezone { get; }
```

True when the value has a timezone.

<a id="m-month"></a>
### `Month`

```
public int Month { get; }
```

The month (1 to 12).

<a id="m-stringvalue"></a>
### `StringValue`

```
public override string StringValue { get; }
```

Canonical lexical form: year with at least 4 digits, timezone "Z" for offset 0.

<a id="m-timezoneminutes"></a>
### `TimezoneMinutes`

```
public int? TimezoneMinutes { get; }
```

Timezone offset from UTC in minutes, or null when the value has no timezone.

<a id="m-type"></a>
### `Type`

```
public XsType Type { get; }
```

The type tag of the value.

<a id="m-year"></a>
### `Year`

```
public long Year { get; }
```

The year (may be negative or exceed four digits).

## Methods

<a id="m-adjusttotimezone-int"></a>
### `AdjustToTimezone(int?)`

```
public XsDate AdjustToTimezone(int? newTimezoneMinutes);
```

Returns this date moved to another timezone (null removes it). For a value that has a timezone the instant "date T00:00:00 at tz" is converted and the date part of the result is taken (fn:adjust-date-to-timezone); a value without timezone simply gains the new one.

**Parameters**

- `newTimezoneMinutes`: The new offset from UTC in minutes (-840 to 840), or `null` to remove the timezone.

**Returns**

The adjusted date.

**Exceptions**

- [`XPathDynamicException`](Xslt.XPathDynamicException.md): The offset is out of range (`FODT0003`).

<a id="m-civilfromdays-long-long-int-int"></a>
### `CivilFromDays(long, long, int, int)`

```
public static void CivilFromDays(long z, out long year, out int month, out int day);
```

Converts a day count since 1970-01-01 to year, month and day.

**Parameters**

- `z`: The day count since 1970-01-01.
- `year`: Receives the year.
- `month`: Receives the month, 1 to 12.
- `day`: Receives the day of the month.

<a id="m-daysfromcivil-long-int-int"></a>
### `DaysFromCivil(long, int, int)`

```
public static long DaysFromCivil(long y, int m, int d);
```

Days since 1970-01-01 (proleptic Gregorian, astronomical year numbering).

**Parameters**

- `y`: The year.
- `m`: The month, 1 to 12.
- `d`: The day of the month.

**Returns**

The day count; negative before 1970-01-01.

<a id="m-daysinmonth-long-int"></a>
### `DaysInMonth(long, int)`

```
public static int DaysInMonth(long year, int month);
```

The number of days in the month of the year.

**Parameters**

- `year`: The year.
- `month`: The month, 1 to 12.

**Returns**

The number of days; 31 for a month outside 1 to 12.

<a id="m-equals-xsdate"></a>
### `Equals(XsDate)`

```
public bool Equals(XsDate? other);
```

Structural equality of the components (same lexical value); use Atomics.ValueCompare for xs:date eq.

**Parameters**

- `other`: The date to compare with.

**Returns**

`true` when year, month, day and timezone are the same.

<a id="m-equals-object"></a>
### `Equals(object)`

```
public override bool Equals(object? obj);
```

True when `obj` is an [`XsDate`]() equal to this one (see [`XsDate.Equals(XsDate)`](#m-equals-xsdate)).

**Parameters**

- `obj`: The object to compare with.

**Returns**

`true` when the objects are equal.

<a id="m-gethashcode"></a>
### `GetHashCode()`

```
public override int GetHashCode();
```

Overrides or implements `object.GetHashCode`.

<a id="m-isleapyear-long"></a>
### `IsLeapYear(long)`

```
public static bool IsLeapYear(long year);
```

True when the proleptic Gregorian year is a leap year.

**Parameters**

- `year`: The year.

**Returns**

`true` when the year is a leap year.

<a id="m-normalizetoutc-int"></a>
### `NormalizeToUtc(int)`

```
public XsDate NormalizeToUtc(int implicitTimezoneMinutes = 0);
```

Normalizes to timezone Z (UTC); a value without timezone is first given the implicit timezone.

**Parameters**

- `implicitTimezoneMinutes`: The timezone offset in minutes given to a value that has none.

**Returns**

The date in timezone Z.

<a id="m-parse-string"></a>
### `Parse(string)`

```
public static XsDate Parse(string text);
```

Parses the lexical form of xs:date; throws [`XPathDynamicException`](Xslt.XPathDynamicException.md) (`FORG0001` for a malformed lexical form, `FODT*` codes for values out of range) when the text is not valid.

**Parameters**

- `text`: The lexical form; surrounding XML whitespace is ignored.

**Returns**

The parsed date.

**Exceptions**

- [`ArgumentNullException`](https://learn.microsoft.com/dotnet/api/system.argumentnullexception): `text` is `null`.
- [`XPathDynamicException`](Xslt.XPathDynamicException.md): The text is not a valid xs:date (`FORG0001`, or a `FODT*` code for a year out of range).

<a id="m-tostring"></a>
### `ToString()`

```
public override string ToString();
```

Overrides or implements `object.ToString`.

<a id="m-toutcminutes-int"></a>
### `ToUtcMinutes(int)`

```
public long ToUtcMinutes(int implicitTimezoneMinutes);
```

Minutes since 1970-01-01T00:00:00Z of the start of this day, using `implicitTimezoneMinutes` when the value has no timezone (F&O 10.4 comparison semantics for xs:date).

**Parameters**

- `implicitTimezoneMinutes`: The timezone offset in minutes used when the value has none.

**Returns**

The minute count; negative before the epoch.

<a id="m-toutcticks"></a>
### `ToUtcTicks()`

```
public long ToUtcTicks();
```

Uses `Atomics.ImplicitTimezoneMinutes`.

<a id="m-toutcticks-int"></a>
### `ToUtcTicks(int)`

```
public long ToUtcTicks(int implicitTimezoneMinutes);
```

Same instant in .NET-style 100ns ticks (relative to 1970-01-01 UTC).

**Parameters**

- `implicitTimezoneMinutes`: The timezone offset in minutes used when the value has none.

**Returns**

The tick count; negative before the epoch.

<a id="m-tryparse-readonlyspan-char-xsdate"></a>
### `TryParse(ReadOnlySpan<char>, XsDate)`

```
public static bool TryParse(ReadOnlySpan<char> text, out XsDate result);
```

Parses the lexical form of xs:date; returns false instead of throwing when the text is not valid.

**Parameters**

- `text`: The lexical form; surrounding XML whitespace is ignored.
- `result`: Receives the date, or `null` when parsing fails.

**Returns**

`true` when the text is a valid xs:date.

<a id="m-tryparse-string-xsdate"></a>
### `TryParse(string, XsDate)`

```
public static bool TryParse(string? text, out XsDate result);
```

Parses the lexical form of xs:date; returns false instead of throwing when the text is not valid.

**Parameters**

- `text`: The lexical form; surrounding XML whitespace is ignored.
- `result`: Receives the date, or `null` when parsing fails.

**Returns**

`true` when the text is a valid xs:date.

## Fields

<a id="m-maxabsyear"></a>
### `MaxAbsYear`

```
public const long MaxAbsYear = 4294967296;
```

Largest absolute year supported (keeps minute arithmetic inside long).
