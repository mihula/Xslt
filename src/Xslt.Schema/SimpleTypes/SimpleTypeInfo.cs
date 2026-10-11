using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using Xslt.Schema.Components;
using Xslt.XPath.Schema;
using Xslt.XPath.Xdm;

namespace Xslt.Schema.SimpleTypes;

/// <summary>A violation of a simple type schema component constraint (<c>cos-*</c>, facet restriction rules); <see cref="Code"/> is an id of the <see cref="SchemaErrors"/> table.</summary>
internal sealed record SimpleTypeCheckError(string Code, string Message);

/// <summary>Facet values in force for a type, own facets over those of its base chain (XSD Part 2, 4.1.1 and chapter 4.3).</summary>
internal sealed class EffectiveFacets
{
    public int? Length, MinLength, MaxLength, TotalDigits, FractionDigits;
    public IAtomicValue? MaxInclusive, MaxExclusive, MinInclusive, MinExclusive;
    public WhiteSpaceHandling? WhiteSpace;
    public bool HasEnumeration;
    public HashSet<string> Fixed = [];

    public EffectiveFacets Clone() => new()
    {
        Length = Length, MinLength = MinLength, MaxLength = MaxLength, TotalDigits = TotalDigits, FractionDigits = FractionDigits,
        MaxInclusive = MaxInclusive, MaxExclusive = MaxExclusive, MinInclusive = MinInclusive, MinExclusive = MinExclusive,
        WhiteSpace = WhiteSpace, HasEnumeration = HasEnumeration, Fixed = [.. Fixed],
    };
}

/// <summary>The compiled form of an <see cref="XsdSimpleType"/>: resolved variety and primitive, compiled patterns, typed enumeration and bound values, effective facets and the constraint errors found.</summary>
internal sealed class SimpleTypeInfo
{
    private static readonly ConditionalWeakTable<XsdSimpleType, SimpleTypeInfo> Table = new();
    private static readonly object Gate = new();
    [ThreadStatic] private static HashSet<XsdSimpleType>? _building;

    public readonly XsdSimpleType Type;
    public SimpleTypeVariety Variety;
    public ISchemaType? Base;
    public SimpleTypeInfo? BaseInfo;
    public XsType? Tag;                 // atomic: the nearest built-in type tag (value space and lexical parser)
    public bool IsNotation;
    public ISchemaType? Item;
    public ISchemaType[] Members = [];
    public EffectiveFacets Effective = new();
    public WhiteSpaceHandling WhiteSpace = WhiteSpaceHandling.Preserve;

    // own facets, compiled
    public int? Length, MinLength, MaxLength, TotalDigits, FractionDigits;
    public readonly List<Regex[]> Patterns = [];
    public readonly List<IAtomicValue[]> Enumeration = [];
    public IAtomicValue? MaxInclusive, MaxExclusive, MinInclusive, MinExclusive;
    public readonly List<SimpleTypeCheckError> Errors = [];

    private SimpleTypeInfo(XsdSimpleType t) { Type = t; }

    /// <summary>The compiled info of <paramref name="t"/>, built on first use. Facets and bases must not change afterwards.</summary>
    public static SimpleTypeInfo Of(XsdSimpleType t)
    {
        if (Table.TryGetValue(t, out var info)) return info;
        lock (Gate)
        {
            if (Table.TryGetValue(t, out info)) return info;
            _building ??= [];
            if (!_building.Add(t))
            {
                // Circular definition reached while building: report on a throw-away info.
                var cyc = new SimpleTypeInfo(t);
                cyc.Errors.Add(new("cos-no-circular-definition", $"The simple type '{t}' is defined in terms of itself"));
                return cyc;
            }
            try
            {
                info = new SimpleTypeInfo(t);
                info.Build();
                Table.Add(t, info);
                if (t.Validator is null) t.Validator = XsdSimpleTypes.ValidatorDelegate;
                return info;
            }
            finally { _building.Remove(t); }
        }
    }

    private void Err(string code, string message) => Errors.Add(new(code, message));

    private void Build()
    {
        var t = Type;
        Base = t.BaseType;
        if (Base is XsdSimpleType bx)
        {
            BaseInfo = Of(bx);
            foreach (var e in BaseInfo.Errors) if (e.Code == "cos-no-circular-definition") Err(e.Code, e.Message);
        }
        var baseEff = BaseInfo?.Effective ?? ImplicitFacets(Base);

        switch (t.Derivation)
        {
            case DerivationMethod.List: BuildList(); break;
            case DerivationMethod.Union: BuildUnion(); break;
            default: BuildRestriction(); break;
        }

        Effective = baseEff.Clone();
        if (Variety == SimpleTypeVariety.List) { Effective.WhiteSpace = WhiteSpaceHandling.Collapse; Effective.Fixed.Add("whiteSpace"); }
        if (Variety == SimpleTypeVariety.Atomic && Tag is { } tg && BaseInfo is null && Effective.WhiteSpace is null) Effective.WhiteSpace = XsdSimpleTypes.BuiltInWhiteSpace(tg);
        if (t.Derivation == DerivationMethod.Restriction) CompileFacets(baseEff);
        else if (!t.Facets.IsEmpty) Err("cos-applicable-facets", $"Facets are only allowed on a restriction; '{t}' is a {t.Derivation.ToString().ToLowerInvariant()} derivation");

        WhiteSpace = Variety switch
        {
            SimpleTypeVariety.List => WhiteSpaceHandling.Collapse,
            SimpleTypeVariety.Union => WhiteSpaceHandling.Preserve,
            _ => Effective.WhiteSpace ?? WhiteSpaceHandling.Preserve,
        };

        // Keep the component consistent for the consumers that read it.
        t.Variety = Variety;
        if (Variety == SimpleTypeVariety.Atomic) t.PrimitiveType ??= Tag;
        if (Variety == SimpleTypeVariety.List) t.ItemType ??= Item;
        if (Variety == SimpleTypeVariety.Union && t.Members.Count == 0) t.Members.AddRange(Members);
    }

    // ---- derivation by restriction

    private void BuildRestriction()
    {
        var t = Type;
        if (ReferenceEquals(t, BuiltInSimpleTypes.Notation)) { Variety = SimpleTypeVariety.Atomic; Tag = XsType.QName; IsNotation = true; return; }
        if (Base is null) { Err("cos-st-restricts.1.1", $"The restriction '{t}' has no base type"); Variety = t.Variety; return; }
        if (Base.Kind != SchemaTypeKind.Simple) { Err("cos-st-restricts.1.1", $"The base type '{Base}' of '{t}' is not a simple type"); Variety = t.Variety; return; }
        if (BaseInfo is { } bi)
        {
            Variety = bi.Variety;
            Tag = bi.Tag; IsNotation = bi.IsNotation; Item = bi.Item; Members = bi.Members;
            if (t.Variety != Variety && t.Variety != SimpleTypeVariety.None && t.Variety != SimpleTypeVariety.Atomic)
                Err("cos-st-restricts", $"The variety of '{t}' differs from the variety of its base type '{Base}'");
            if (bi.Type.Final.HasFlag(DerivationSet.Restriction)) Err("cos-st-restricts.final", $"The base type '{Base}' is final for restriction");
            if (bi.Errors.Count > 0 && bi.Errors.Any(e => e.Code != "cos-no-circular-definition")) Err("st-props-correct", $"The base type '{Base}' has errors");
            return;
        }
        // built-in base
        switch (Base.Variety)
        {
            case SimpleTypeVariety.Atomic when Base.PrimitiveType is { } tag:
                Variety = SimpleTypeVariety.Atomic; Tag = tag;
                break;
            default:
                Variety = SimpleTypeVariety.Atomic;
                Err("cos-st-restricts.1.1", $"'{Base}' cannot be the base of an atomic restriction: it is not an atomic built-in type");
                break;
        }
    }

    // ---- derivation by list and by union

    private void BuildList()
    {
        var t = Type;
        Variety = SimpleTypeVariety.List;
        Item = t.ItemType;
        if (Item is null) { Err("cos-list-of-atomic", $"The list type '{t}' has no item type"); return; }
        if (Item is XsdSimpleType ix)
        {
            var ii = Of(ix);
            if (ii.Variety == SimpleTypeVariety.List) Err("cos-list-of-atomic", $"The item type '{Item}' of the list type '{t}' is itself a list type");
            else if (ii.Variety == SimpleTypeVariety.Union && ii.Members.Any(IsListOrComplexMember))
                Err("cos-list-of-atomic", $"The item type '{Item}' of the list type '{t}' is a union with a list member");
            if (ix.Final.HasFlag(DerivationSet.List)) Err("cos-st-restricts.final", $"The item type '{Item}' is final for list");
            if (ii.Errors.Any(e => e.Code == "cos-no-circular-definition")) Err("cos-no-circular-definition", $"The list type '{t}' is circular");
        }
        else if (Item.Kind != SchemaTypeKind.Simple || Item.Variety != SimpleTypeVariety.Atomic)
            Err("cos-list-of-atomic", $"The item type '{Item}' of the list type '{t}' is not an atomic or union simple type");
        else if (Item.PrimitiveType is null)
            Err("cos-list-of-atomic", $"The item type '{Item}' of the list type '{t}' is not usable as list item");
    }

    private static bool IsListOrComplexMember(ISchemaType m) =>
        m is XsdSimpleType x ? Of(x) is { } i && (i.Variety == SimpleTypeVariety.List || (i.Variety == SimpleTypeVariety.Union && i.Members.Any(IsListOrComplexMember)))
        : m.Kind != SchemaTypeKind.Simple || m.Variety == SimpleTypeVariety.List;

    private void BuildUnion()
    {
        var t = Type;
        Variety = SimpleTypeVariety.Union;
        Members = [.. t.Members];
        if (Members.Length == 0) Err("cos-no-circular-unions", $"The union type '{t}' has no member types");
        foreach (var m in Members)
        {
            if (m.Kind != SchemaTypeKind.Simple) { Err("src-union-memberTypes-or-simpleTypes", $"The member '{m}' of the union '{t}' is not a simple type"); continue; }
            if (m is XsdSimpleType mx)
            {
                var mi = Of(mx);
                if (mx.Final.HasFlag(DerivationSet.Union)) Err("cos-st-restricts.final", $"The member type '{m}' is final for union");
                if (mi.Errors.Any(e => e.Code == "cos-no-circular-definition")) Err("cos-no-circular-unions", $"The union type '{t}' is circular");
            }
        }
    }

    // ---- facets

    private static EffectiveFacets ImplicitFacets(ISchemaType? builtIn)
    {
        var e = new EffectiveFacets();
        if (builtIn?.PrimitiveType is not { } tag) return e;
        e.WhiteSpace = XsdSimpleTypes.BuiltInWhiteSpace(tag);
        if (ValueSpace.Primitive(tag) != XsType.String && tag != XsType.UntypedAtomic) e.Fixed.Add("whiteSpace");
        if (ValueSpace.IsIntegerDerived(tag) || tag == XsType.Integer)
        {
            e.FractionDigits = 0; e.Fixed.Add("fractionDigits");
            var (min, max) = XsdSimpleTypes.BuiltInRange(tag);
            if (min != null) e.MinInclusive = Dec(min);
            if (max != null) e.MaxInclusive = Dec(max);
        }
        return e;
    }

    private static IAtomicValue Dec(string s) => Atomics.Cast(new XsUntypedAtomic(s), XsType.Decimal);

    private bool HasLengthSpace => Variety == SimpleTypeVariety.List || (Variety == SimpleTypeVariety.Atomic && Tag is { } t && (ValueSpace.Primitive(t) is XsType.String or XsType.AnyUri or XsType.QName or XsType.HexBinary or XsType.Base64Binary || t == XsType.UntypedAtomic));
    private bool IsOrderedSpace => Variety == SimpleTypeVariety.Atomic && Tag is { } t && ValueSpace.Primitive(t) is XsType.Decimal or XsType.Float or XsType.Double or XsType.Duration or XsType.DateTime or XsType.Time or XsType.Date
        or XsType.GYearMonth or XsType.GYear or XsType.GMonthDay or XsType.GDay or XsType.GMonth;
    private bool IsDecimalSpace => Variety == SimpleTypeVariety.Atomic && Tag is { } t && ValueSpace.Primitive(t) == XsType.Decimal;

    private void CompileFacets(EffectiveFacets baseEff)
    {
        var f = Type.Facets;
        var eff = Effective;
        bool fixedViolation(string name, bool different) { if (different && baseEff.Fixed.Contains(name)) { Err(name + "-valid-restriction", $"The facet {name} of '{Type}' is fixed in the base type and cannot be changed"); return true; } return false; }

        // ---- applicability (cos-applicable-facets)
        void NotApplicable(string name) => Err("cos-applicable-facets", $"The facet {name} does not apply to '{Type}'");
        if ((f.Length != null || f.MinLength != null || f.MaxLength != null) && !HasLengthSpace)
        {
            if (f.Length != null) NotApplicable("length");
            if (f.MinLength != null) NotApplicable("minLength");
            if (f.MaxLength != null) NotApplicable("maxLength");
        }
        if ((f.MaxInclusive != null || f.MaxExclusive != null || f.MinInclusive != null || f.MinExclusive != null) && !IsOrderedSpace)
        {
            if (f.MaxInclusive != null) NotApplicable("maxInclusive");
            if (f.MaxExclusive != null) NotApplicable("maxExclusive");
            if (f.MinInclusive != null) NotApplicable("minInclusive");
            if (f.MinExclusive != null) NotApplicable("minExclusive");
        }
        if ((f.TotalDigits != null || f.FractionDigits != null) && !IsDecimalSpace)
        {
            if (f.TotalDigits != null) NotApplicable("totalDigits");
            if (f.FractionDigits != null) NotApplicable("fractionDigits");
        }
        if (f.WhiteSpace != null && Variety == SimpleTypeVariety.Union) NotApplicable("whiteSpace");

        // ---- whiteSpace
        if (f.WhiteSpace is { } ws && Variety != SimpleTypeVariety.Union)
        {
            var baseWs = baseEff.WhiteSpace ?? WhiteSpaceHandling.Preserve;
            if (Variety == SimpleTypeVariety.List && ws != WhiteSpaceHandling.Collapse) Err("whiteSpace-valid-restriction", "The whiteSpace of a list type must be collapse");
            else if (ws < baseWs) Err("whiteSpace-valid-restriction", $"whiteSpace {ws} is less restrictive than {baseWs} of the base type");
            else if (fixedViolation("whiteSpace", ws != baseWs)) { }
            else eff.WhiteSpace = ws;
        }

        // ---- lengths
        CompileCount("length", f.Length, baseEff.Length, v => Length = v, v => eff.Length = v, (own, bs) => own != bs, "length");
        CompileCount("minLength", f.MinLength, baseEff.MinLength, v => MinLength = v, v => eff.MinLength = v, (own, bs) => own < bs, "minLength");
        CompileCount("maxLength", f.MaxLength, baseEff.MaxLength, v => MaxLength = v, v => eff.MaxLength = v, (own, bs) => own > bs, "maxLength");
        if (eff.MinLength is { } mn && eff.MaxLength is { } mx && mn > mx) Err("minLength-less-than-equal-to-maxLength", $"minLength {mn} is greater than maxLength {mx}");
        if (eff.Length is { } len)
        {
            if (eff.MinLength is { } mn2 && len < mn2) Err("length-minLength-maxLength", $"length {len} is less than minLength {mn2}");
            if (eff.MaxLength is { } mx2 && len > mx2) Err("length-minLength-maxLength", $"length {len} is greater than maxLength {mx2}");
        }

        // ---- digits
        CompileCount("totalDigits", f.TotalDigits, baseEff.TotalDigits, v => TotalDigits = v, v => eff.TotalDigits = v, (own, bs) => own > bs, "totalDigits");
        if (f.TotalDigits is <= 0) Err("totalDigits-valid-restriction", "totalDigits must be a positive integer");
        CompileCount("fractionDigits", f.FractionDigits, baseEff.FractionDigits, v => FractionDigits = v, v => eff.FractionDigits = v, (own, bs) => own > bs, "fractionDigits");
        if (eff.FractionDigits is { } fd && eff.TotalDigits is { } td && fd > td) Err("fractionDigits-totalDigits", $"fractionDigits {fd} is greater than totalDigits {td}");

        // ---- patterns
        foreach (var step in f.Patterns)
        {
            var rxs = new List<Regex>();
            foreach (var p in step)
            {
                if (XsdPattern.TryCompile(p, f.PatternTimeout, out var rx, out var perr)) rxs.Add(rx!);
                else Err("pattern-valid-syntax", $"The pattern '{p}' is not a valid XSD regular expression: {perr}");
            }
            if (rxs.Count > 0 && rxs.Count == step.Count) Patterns.Add([.. rxs]);
        }

        // ---- ordering facets
        if (IsOrderedSpace && Base is not null)
        {
            MaxInclusive = Bound("maxInclusive", f.MaxInclusive);
            MaxExclusive = Bound("maxExclusive", f.MaxExclusive);
            MinInclusive = Bound("minInclusive", f.MinInclusive);
            MinExclusive = Bound("minExclusive", f.MinExclusive);
            if (f.MaxInclusive != null && f.MaxExclusive != null) Err("src-single-facet-value", "maxInclusive and maxExclusive cannot both be specified");
            if (f.MinInclusive != null && f.MinExclusive != null) Err("src-single-facet-value", "minInclusive and minExclusive cannot both be specified");

            // restriction rules against the base (XSD Part 2, 4.3.7 to 4.3.10)
            if (MaxInclusive is { } a)
            {
                Check("maxInclusive", a, baseEff.MaxInclusive, c => c <= 0, "less than or equal to the base maxInclusive");
                Check("maxInclusive", a, baseEff.MaxExclusive, c => c < 0, "less than the base maxExclusive");
                Check("maxInclusive", a, baseEff.MinInclusive, c => c >= 0, "greater than or equal to the base minInclusive");
                Check("maxInclusive", a, baseEff.MinExclusive, c => c > 0, "greater than the base minExclusive");
                FixedBound("maxInclusive", a, baseEff.MaxInclusive);
                eff.MaxInclusive = a; eff.MaxExclusive = null;
            }
            if (MaxExclusive is { } b)
            {
                Check("maxExclusive", b, baseEff.MaxExclusive, c => c <= 0, "less than or equal to the base maxExclusive");
                Check("maxExclusive", b, baseEff.MaxInclusive, c => c <= 0, "less than or equal to the base maxInclusive");
                Check("maxExclusive", b, baseEff.MinInclusive, c => c > 0, "greater than the base minInclusive");
                Check("maxExclusive", b, baseEff.MinExclusive, c => c > 0, "greater than the base minExclusive");
                FixedBound("maxExclusive", b, baseEff.MaxExclusive);
                eff.MaxExclusive = b; eff.MaxInclusive = null;
            }
            if (MinInclusive is { } c1)
            {
                Check("minInclusive", c1, baseEff.MinInclusive, c => c >= 0, "greater than or equal to the base minInclusive");
                Check("minInclusive", c1, baseEff.MinExclusive, c => c > 0, "greater than the base minExclusive");
                Check("minInclusive", c1, baseEff.MaxInclusive, c => c <= 0, "less than or equal to the base maxInclusive");
                Check("minInclusive", c1, baseEff.MaxExclusive, c => c < 0, "less than the base maxExclusive");
                FixedBound("minInclusive", c1, baseEff.MinInclusive);
                eff.MinInclusive = c1; eff.MinExclusive = null;
            }
            if (MinExclusive is { } d1)
            {
                Check("minExclusive", d1, baseEff.MinExclusive, c => c >= 0, "greater than or equal to the base minExclusive");
                Check("minExclusive", d1, baseEff.MinInclusive, c => c >= 0, "greater than or equal to the base minInclusive");
                Check("minExclusive", d1, baseEff.MaxInclusive, c => c < 0, "less than the base maxInclusive");
                Check("minExclusive", d1, baseEff.MaxExclusive, c => c < 0, "less than the base maxExclusive");
                FixedBound("minExclusive", d1, baseEff.MinExclusive);
                eff.MinExclusive = d1; eff.MinInclusive = null;
            }
            // consistency of the combined bounds (minInclusive <= maxInclusive and so on)
            Consistency("minInclusive", "maxInclusive", eff.MinInclusive, eff.MaxInclusive, c => c <= 0, "minInclusive-less-than-equal-to-maxInclusive");
            Consistency("minExclusive", "maxExclusive", eff.MinExclusive, eff.MaxExclusive, c => c <= 0, "minExclusive-less-than-equal-to-maxExclusive");
            Consistency("minExclusive", "maxInclusive", eff.MinExclusive, eff.MaxInclusive, c => c < 0, "minExclusive-less-than-maxInclusive");
            Consistency("minInclusive", "maxExclusive", eff.MinInclusive, eff.MaxExclusive, c => c < 0, "minInclusive-less-than-maxExclusive");
        }

        // ---- enumeration (the values must be valid in the base type)
        if (f.Enumeration.Count > 0 && Base is not null)
        {
            foreach (var ev in f.Enumeration)
            {
                var o = XsdSimpleTypes.Run(Base, ev.Lexical, ev.Namespaces is { } ns ? p => ns.TryGetValue(p, out var u) ? u : null : null);
                if (!o.Ok) { Err("enumeration-valid-restriction", $"The enumeration value '{ev.Lexical}' is not valid in the base type '{Base}': {o.Message}"); continue; }
                Enumeration.Add(o.Raw);
            }
        }
        eff.HasEnumeration = baseEff.HasEnumeration || f.Enumeration.Count > 0;
        if (IsNotation && !eff.HasEnumeration && !ReferenceEquals(Type, BuiltInSimpleTypes.Notation))
            Err("cos-notation-enumeration", $"A type derived from xs:NOTATION needs an enumeration facet ('{Type}')");

        // facets declared fixed in this step become fixed for the derivations of this type
        foreach (var fx in f.Fixed) eff.Fixed.Add(fx);

        void CompileCount(string name, int? own, int? baseVal, Action<int> setOwn, Action<int> setEff, Func<int, int, bool> violates, string id)
        {
            if (own is not { } v) return;
            if (v < 0 && name != "totalDigits") { Err(id + "-valid-restriction", $"The value of {name} must be a non-negative integer"); return; }
            if (baseVal is { } bv && violates(v, bv)) { Err(id + "-valid-restriction", $"{name} {v} is not a valid restriction of the base value {bv}"); return; }
            if (fixedViolation(name, baseVal is { } b0 && b0 != v)) return;
            setOwn(v); setEff(v);
        }

        void Check(string facet, IAtomicValue own, IAtomicValue? baseVal, Func<int, bool> ok, string expectation)
        {
            if (baseVal is null) return;
            var c = ValueSpace.TryCompare(own, baseVal);
            if (c is null || !ok(c.Value)) Err(facet + "-valid-restriction", $"{facet} {own.StringValue} must be {expectation} ({baseVal.StringValue})");
        }

        void FixedBound(string facet, IAtomicValue own, IAtomicValue? baseVal)
        {
            if (baseVal is not null && baseEff.Fixed.Contains(facet) && !ValueSpace.AreEqual(own, baseVal))
                Err(facet + "-valid-restriction", $"{facet} is fixed in the base type to {baseVal.StringValue}");
        }

        void Consistency(string lowName, string highName, IAtomicValue? low, IAtomicValue? high, Func<int, bool> ok, string id)
        {
            if (low is null || high is null) return;
            var c = ValueSpace.TryCompare(low, high);
            if (c is null || !ok(c.Value)) Err(id, $"{lowName} {low.StringValue} conflicts with {highName} {high.StringValue}");
        }
    }

    private IAtomicValue? Bound(string name, string? lexical)
    {
        if (lexical is null) return null;
        var o = XsdSimpleTypes.Run(Base!, lexical, null);
        if (!o.Ok || o.Raw.Length != 1) { Err(name + "-valid-restriction", $"The value '{lexical}' of {name} is not valid in the base type '{Base}'"); return null; }
        return o.Raw[0];
    }
}
