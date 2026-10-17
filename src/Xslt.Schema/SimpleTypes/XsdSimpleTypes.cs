using System.Numerics;
using System.Text;
using Xslt.Schema.Components;
using Xslt.XPath;
using Xslt.XPath.Schema;
using Xslt.XPath.Xdm;

namespace Xslt.Schema.SimpleTypes;

/// <summary>Result of validating a lexical form against a simple type (<see cref="XsdSimpleTypes.Validate"/>).</summary>
internal sealed class SimpleTypeResult
{
    public bool IsValid { get; init; }
    /// <summary>The typed value: one value for an atomic type, one per item for a list type, the value of the accepting member for a union. Values of user-defined atomic types are <see cref="XsAnnotated"/>; built-in types give the plain atomic values.</summary>
    public IReadOnlyList<IAtomicValue> Values { get; init; } = [];
    /// <summary>The lexical form after whitespace normalisation (for a union: the original form).</summary>
    public string NormalizedLexical { get; init; } = "";
    /// <summary>The canonical lexical representation of the value (list items joined by a space).</summary>
    public string CanonicalLexical { get; init; } = "";
    /// <summary>For a union type: the member type that accepted the value.</summary>
    public ISchemaType? MemberType { get; init; }
    /// <summary>The XSD <c>cvc-*</c> id of the first violation (see <see cref="SchemaErrors"/>), null when valid.</summary>
    public string? ErrorCode { get; init; }
    public string? ErrorMessage { get; init; }
}

internal sealed class Outcome
{
    public bool Ok;
    public string Code = "", Message = "";
    public IAtomicValue[] Values = [], Raw = [];
    public string Normalized = "";
    public ISchemaType? Member;

    public static Outcome Fail(string code, params object?[] args) => new() { Code = code, Message = SchemaErrors.Format(code, args) };
    public static Outcome Good(IAtomicValue[] values, IAtomicValue[] raw, string normalized, ISchemaType? member = null) => new() { Ok = true, Values = values, Raw = raw, Normalized = normalized, Member = member };
}

/// <summary>
/// Simple types of XSD 1.0 (Part 2): validation of lexical forms against built-in and user-defined atomic, list and union types,
/// whitespace normalisation, typed values and canonical lexical forms, and the compilation (constraint checks) of <see cref="XsdSimpleType"/> components.
/// <para>
/// A user type is a plain <see cref="XsdSimpleType"/> (base type, derivation, facets). <see cref="Compile"/> checks the schema component constraints
/// (<c>cos-*</c> and the facet restriction rules) and installs <see cref="XsdSimpleType.Validator"/>; <see cref="Validate"/> compiles on first use. The
/// facets, bases and members of a type must not change after the first validation or compilation.
/// </para>
/// </summary>
internal static class XsdSimpleTypes
{
    /// <summary>The delegate installed in <see cref="XsdSimpleType.Validator"/> so that <see cref="ISchemaType.TryValidate"/> works.</summary>
    public static readonly SimpleTypeValidator ValidatorDelegate = Adapter;

    private static bool Adapter(XsdSimpleType type, string lexical, Func<string, string?>? resolver, out IAtomicValue[] values, out string? error)
    {
        var o = Run(type, lexical, resolver);
        values = o.Ok ? o.Values : [];
        error = o.Ok ? null : o.Message;
        return o.Ok;
    }

    // ---- public API

    /// <summary>
    /// Validates <paramref name="lexical"/> against <paramref name="type"/> (a built-in type or an <see cref="XsdSimpleType"/>). <paramref name="namespaceResolver"/> maps a
    /// prefix (empty string for the default namespace) to a namespace URI, or null when unbound; it is needed for xs:QName, xs:NOTATION and their derivations.
    /// </summary>
    public static SimpleTypeResult Validate(ISchemaType type, string lexical, Func<string, string?>? namespaceResolver = null)
    {
        var o = Run(type, lexical, namespaceResolver);
        if (!o.Ok) return new SimpleTypeResult { ErrorCode = o.Code, ErrorMessage = o.Message, NormalizedLexical = o.Normalized };
        var sb = new StringBuilder();
        foreach (var v in o.Raw) { if (sb.Length > 0) sb.Append(' '); sb.Append(ValueSpace.Canonical(v)); }
        return new SimpleTypeResult { IsValid = true, Values = o.Values, NormalizedLexical = o.Normalized, CanonicalLexical = sb.ToString(), MemberType = o.Member };
    }

    /// <summary>Checks the schema component constraints of a user-defined simple type (and compiles it for validation). An empty list means the type is correct.</summary>
    public static IReadOnlyList<SimpleTypeCheckError> Compile(XsdSimpleType type) => SimpleTypeInfo.Of(type).Errors;

    // ---- convenience factories for programmatic construction

    /// <summary>A restriction of <paramref name="baseType"/> with the facets set by <paramref name="facets"/>.</summary>
    public static XsdSimpleType Restriction(QName name, ISchemaType baseType, Action<FacetSet>? facets = null)
    {
        var t = new XsdSimpleType { Name = name, BaseType = baseType, Derivation = DerivationMethod.Restriction, Variety = baseType.Variety == SimpleTypeVariety.None ? SimpleTypeVariety.Atomic : baseType.Variety };
        facets?.Invoke(t.Facets);
        return t;
    }

    /// <summary>A list of <paramref name="itemType"/> (derivation by list); restrict it with <see cref="Restriction"/> to add facets.</summary>
    public static XsdSimpleType ListOf(QName name, ISchemaType itemType) => new()
    {
        Name = name, BaseType = BuiltInSchemaContext.Instance.AnySimpleType, Derivation = DerivationMethod.List, Variety = SimpleTypeVariety.List, ItemType = itemType,
    };

    /// <summary>A union of <paramref name="members"/> in order (derivation by union).</summary>
    public static XsdSimpleType UnionOf(QName name, params ISchemaType[] members)
    {
        var t = new XsdSimpleType { Name = name, BaseType = BuiltInSchemaContext.Instance.AnySimpleType, Derivation = DerivationMethod.Union, Variety = SimpleTypeVariety.Union };
        t.Members.AddRange(members);
        return t;
    }

    // ---- whitespace

    /// <summary>Applies the <c>whiteSpace</c> facet value to a lexical form (XSD Part 2, 4.3.6). Only the XML whitespace characters are affected.</summary>
    public static string NormalizeWhiteSpace(string s, WhiteSpaceHandling handling)
    {
        if (handling == WhiteSpaceHandling.Preserve || s.Length == 0) return s;
        if (handling == WhiteSpaceHandling.Replace)
        {
            if (s.AsSpan().IndexOfAny('\t', '\n', '\r') < 0) return s;
            return s.Replace('\t', ' ').Replace('\n', ' ').Replace('\r', ' ');
        }
        var sb = new StringBuilder(s.Length);
        bool pendingSpace = false;
        foreach (char c in s)
        {
            if (c is ' ' or '\t' or '\n' or '\r') { pendingSpace = sb.Length > 0; continue; }
            if (pendingSpace) { sb.Append(' '); pendingSpace = false; }
            sb.Append(c);
        }
        return sb.ToString();
    }

    /// <summary>The effective whiteSpace handling of a type: the facet for an <see cref="XsdSimpleType"/> (inherited), the built-in default otherwise; collapse for lists, preserve for unions.</summary>
    public static WhiteSpaceHandling EffectiveWhiteSpace(ISchemaType type) => type switch
    {
        XsdSimpleType x => SimpleTypeInfo.Of(x).WhiteSpace,
        _ when type.Variety == SimpleTypeVariety.List => WhiteSpaceHandling.Collapse,
        _ when type.Variety == SimpleTypeVariety.Union => WhiteSpaceHandling.Preserve,
        _ when type.PrimitiveType is { } t => BuiltInWhiteSpace(t),
        _ => WhiteSpaceHandling.Preserve,
    };

    internal static WhiteSpaceHandling BuiltInWhiteSpace(XsType tag) => tag switch
    {
        XsType.String or XsType.UntypedAtomic => WhiteSpaceHandling.Preserve,
        XsType.NormalizedString => WhiteSpaceHandling.Replace,
        _ => WhiteSpaceHandling.Collapse,
    };

    /// <summary>The value range implied by a built-in derived integer type (lexical bounds, null when unbounded on that side).</summary>
    internal static (string? Min, string? Max) BuiltInRange(XsType tag) => tag switch
    {
        XsType.Byte => ("-128", "127"),
        XsType.Short => ("-32768", "32767"),
        XsType.Int => ("-2147483648", "2147483647"),
        XsType.Long => ("-9223372036854775808", "9223372036854775807"),
        XsType.UnsignedByte => ("0", "255"),
        XsType.UnsignedShort => ("0", "65535"),
        XsType.UnsignedInt => ("0", "4294967295"),
        XsType.UnsignedLong => ("0", "18446744073709551615"),
        XsType.NonNegativeInteger => ("0", null),
        XsType.PositiveInteger => ("1", null),
        XsType.NonPositiveInteger => (null, "0"),
        XsType.NegativeInteger => (null, "-1"),
        _ => (null, null),
    };

    // ---- validation engine

    internal static Outcome Run(ISchemaType type, string lexical, Func<string, string?>? ns)
    {
        if (type is XsdSimpleType x) return RunUser(SimpleTypeInfo.Of(x), lexical, ns);
        if (type.Kind != SchemaTypeKind.Simple) return Outcome.Fail("cvc-datatype-valid.1.2.1", lexical, type);
        switch (type.Variety)
        {
            case SimpleTypeVariety.List:
                return RunList(type, type.ItemType, null, lexical, ns);
            case SimpleTypeVariety.Union:
                return RunUnion(type, [.. type.MemberTypes], null, lexical, ns);
        }
        if (type.PrimitiveType is not { } tag)
        {
            // xs:anySimpleType and xs:anyAtomicType: any lexical form, no further typing.
            var any = new XsUntypedAtomic(lexical);
            return Outcome.Good([any], [any], lexical);
        }
        string norm = NormalizeWhiteSpace(lexical, BuiltInWhiteSpace(tag));
        if (!ParseAtomic(tag, norm, ns, out var v)) return Outcome.Fail("cvc-datatype-valid.1.2.1", lexical, type);
        return Outcome.Good([v!], [v!], norm);
    }

    private static Outcome RunUser(SimpleTypeInfo i, string lexical, Func<string, string?>? ns)
    {
        if (i.Errors.Count > 0) return Outcome.Fail("st-props-correct", i.Type, i.Errors[0].Message);
        switch (i.Variety)
        {
            case SimpleTypeVariety.Atomic:
            {
                string norm = NormalizeWhiteSpace(lexical, i.WhiteSpace);
                if (i.Tag is not { } tag || !ParseAtomic(tag, norm, ns, out var v)) return Outcome.Fail("cvc-datatype-valid.1.2.1", lexical, i.Type);
                for (var c = i; c != null; c = c.BaseInfo)
                {
                    int? len = tag switch
                    {
                        _ when ValueSpace.Primitive(tag) is XsType.String or XsType.AnyUri || tag == XsType.UntypedAtomic => ValueSpace.CodePointLength(norm),
                        _ when ValueSpace.Primitive(tag) is XsType.HexBinary or XsType.Base64Binary => ((XsBinary)v!).Length,
                        _ => null,           // xs:QName and xs:NOTATION: the length facets do not constrain (XSD Part 2 errata)
                    };
                    var fail = CheckFacets(c, norm, [v!], len, i.Type);
                    if (fail != null) return fail;
                }
                return Outcome.Good([new XsAnnotated(v!, i.Type)], [v!], norm);
            }
            case SimpleTypeVariety.List:
            {
                string norm = NormalizeWhiteSpace(lexical, WhiteSpaceHandling.Collapse);
                var items = RunList(i.Type, i.Item, i, norm, ns);
                return items;
            }
            case SimpleTypeVariety.Union:
                return RunUnion(i.Type, i.Members, i, lexical, ns);
            default:
                return Outcome.Fail("cvc-datatype-valid.1.2.1", lexical, i.Type);
        }
    }

    private static Outcome RunList(ISchemaType type, ISchemaType? itemType, SimpleTypeInfo? info, string collapsed, Func<string, string?>? ns)
    {
        if (itemType is null) return Outcome.Fail("cvc-datatype-valid.1.2.1", collapsed, type);
        collapsed = NormalizeWhiteSpace(collapsed, WhiteSpaceHandling.Collapse);
        var values = new List<IAtomicValue>();
        var raw = new List<IAtomicValue>();
        int count = 0;
        if (collapsed.Length > 0)
        {
            foreach (var item in collapsed.Split(' '))
            {
                var o = Run(itemType, item, ns);
                if (!o.Ok) return Outcome.Fail("cvc-datatype-valid.1.2.2", item, type, o.Message);
                values.AddRange(o.Values); raw.AddRange(o.Raw);
                count++;
            }
        }
        var rawArr = raw.ToArray();
        for (var c = info; c != null; c = c.BaseInfo)
        {
            var fail = CheckFacets(c, collapsed, rawArr, count, type);
            if (fail != null) return fail;
        }
        return Outcome.Good([.. values], rawArr, collapsed);
    }

    private static Outcome RunUnion(ISchemaType type, ISchemaType[] members, SimpleTypeInfo? info, string lexical, Func<string, string?>? ns)
    {
        Outcome? hit = null; ISchemaType? by = null;
        foreach (var m in members)
        {
            var o = Run(m, lexical, ns);
            if (o.Ok) { hit = o; by = m; break; }
        }
        if (hit is null) return Outcome.Fail("cvc-datatype-valid.1.2.3", lexical, type);
        for (var c = info; c != null; c = c.BaseInfo)
        {
            var fail = CheckFacets(c, lexical, hit.Raw, null, type);
            if (fail != null) return fail;
        }
        return Outcome.Good(hit.Values, hit.Raw, lexical, by);
    }

    /// <summary>Pattern, length, enumeration, bound and digit facets of one derivation step (null when all hold). <paramref name="patternInput"/> is the lexical form the patterns see.</summary>
    private static Outcome? CheckFacets(SimpleTypeInfo c, string patternInput, IAtomicValue[] raw, int? length, ISchemaType reported)
    {
        foreach (var step in c.Patterns)
        {
            bool any = false;
            foreach (var rx in step) if (XsdPattern.IsMatch(rx, patternInput)) { any = true; break; }
            if (!any) return Outcome.Fail("cvc-pattern-valid", patternInput, reported);
        }
        if (length is { } n)
        {
            if (c.Length is { } l && n != l) return Outcome.Fail("cvc-length-valid", patternInput, n, l);
            if (c.MinLength is { } mn && n < mn) return Outcome.Fail("cvc-minLength-valid", patternInput, n, mn);
            if (c.MaxLength is { } mx && n > mx) return Outcome.Fail("cvc-maxLength-valid", patternInput, n, mx);
        }
        if (c.Enumeration.Count > 0)
        {
            bool found = false;
            foreach (var e in c.Enumeration)
            {
                if (e.Length != raw.Length) continue;
                bool same = true;
                for (int k = 0; k < e.Length && same; k++) same = ValueSpace.AreEqual(e[k], raw[k]);
                if (same) { found = true; break; }
            }
            if (!found) return Outcome.Fail("cvc-enumeration-valid", patternInput);
        }
        if (c.Variety == SimpleTypeVariety.Atomic && raw.Length == 1)
        {
            var v = raw[0];
            if (c.MaxInclusive is { } a && ValueSpace.TryCompare(v, a) is not (<= 0)) return Outcome.Fail("cvc-maxInclusive-valid", patternInput, a.StringValue);
            if (c.MaxExclusive is { } b && ValueSpace.TryCompare(v, b) is not (< 0)) return Outcome.Fail("cvc-maxExclusive-valid", patternInput, b.StringValue);
            if (c.MinInclusive is { } d && ValueSpace.TryCompare(v, d) is not (>= 0)) return Outcome.Fail("cvc-minInclusive-valid", patternInput, d.StringValue);
            if (c.MinExclusive is { } e2 && ValueSpace.TryCompare(v, e2) is not (> 0)) return Outcome.Fail("cvc-minExclusive-valid", patternInput, e2.StringValue);
            if (c.TotalDigits != null || c.FractionDigits != null)
            {
                var (total, frac) = ValueSpace.Digits(v);
                if (c.TotalDigits is { } td && total > td) return Outcome.Fail("cvc-totalDigits-valid", patternInput, td);
                if (c.FractionDigits is { } fd && frac > fd) return Outcome.Fail("cvc-fractionDigits-valid", patternInput, fd);
            }
        }
        return null;
    }

    // ---- lexical parsing of built-in atomic types

    private static bool ParseAtomic(XsType tag, string norm, Func<string, string?>? ns, out IAtomicValue? value)
    {
        value = null;
        try
        {
            if (tag == XsType.UntypedAtomic) { value = new XsUntypedAtomic(norm); return true; }
            if (tag == XsType.QName) return ParseQName(norm, ns, out value);
            if (HasYearZero(tag, norm)) return false;      // XSD 1.0 has no year 0000
            if (!Atomics.TryCast(new XsUntypedAtomic(norm), tag, out var v) || v is null) return false;
            value = v;
            return true;
        }
        catch (Exception e) when (e is FormatException or OverflowException or ArgumentException or InvalidOperationException or XPathDynamicException) { return false; }
    }

    private static bool HasYearZero(XsType tag, string s)
    {
        if (tag is not (XsType.DateTime or XsType.Date or XsType.GYearMonth or XsType.GYear)) return false;
        int p = s.Length > 0 && s[0] == '-' ? 1 : 0;
        return string.CompareOrdinal(s, p, "0000", 0, 4) == 0 && (s.Length == p + 4 || !char.IsAsciiDigit(s[p + 4]));
    }

    private static bool ParseQName(string norm, Func<string, string?>? ns, out IAtomicValue? value)
    {
        value = null;
        int colon = norm.IndexOf(':');
        string prefix = colon < 0 ? "" : norm[..colon], local = colon < 0 ? norm : norm[(colon + 1)..];
        if (!IsNcName(local) || (colon >= 0 && !IsNcName(prefix))) return false;
        string? uri;
        if (colon < 0) uri = ns?.Invoke("") ?? "";                // unprefixed: the default namespace applies (XSD Part 2, 3.2.18)
        else { uri = ns?.Invoke(prefix); if (uri is null) return false; }
        value = new XsQName(new QName(uri, local, prefix));
        return true;
    }

    private static bool IsNcName(string s) => s.Length > 0 && Atomics.TryCast(new XsUntypedAtomic(s), XsType.NcName, out var v) && v != null;
}
