using Xslt.XPath.Functions;
using Xslt.XPath.Schema;
using Xslt.XPath.Xdm;

namespace Xslt.XPath.Evaluation;

/// <summary>
/// <c>cast</c>, <c>castable</c> and constructor functions for the user-defined simple types of the in-scope schema (atomic, list and union;
/// XPath 3.1 section 3.18.3, F&amp;O 3.1 section 19.1). Only reached when a type name is not a built-in one and the static context carries a
/// schema-aware <see cref="ISchemaContext"/>, so the untyped paths never enter this class.
/// </summary>
internal static class SchemaCasting
{
    /// <summary>
    /// Null when <paramref name="type"/> may be the target of <c>cast</c> / <c>castable</c> / a constructor function; otherwise the static error:
    /// XPST0051 when it is not a simple type that is allowed (complex types, and at XPath 2.0 level list and union types), XPST0080 for abstract simple types.
    /// </summary>
    public static (string Code, string Message)? TargetError(ISchemaType type, XPathLanguageVersion version)
    {
        if (type.Kind != SchemaTypeKind.Simple) return ("XPST0051", $"{type.Name} is a complex type: it cannot be a cast target");
        if (type.Name.Local is "anySimpleType" or "anyAtomicType" or "NOTATION") return ("XPST0080", $"Cannot cast to {type.Name}");
        if (type.Variety is SimpleTypeVariety.List or SimpleTypeVariety.Union && version < XPathLanguageVersion.XPath30)
            return ("XPST0051", $"{type.Name} is a list or union type: only atomic types are cast targets in XPath 2.0");
        return null;
    }

    /// <summary>Casts one atomic value to a simple type of the schema; a list type gives several values, a union the value of the first member that accepts it.</summary>
    public static ISequence Cast(IAtomicValue source, ISchemaType target, DynamicContext c)
    {
        source = XsAnnotated.Unwrap(source);
        switch (target.Variety)
        {
            case SimpleTypeVariety.List:
            {
                if (source is not (XsString or XsUntypedAtomic)) throw new XPathDynamicException("XPTY0004", $"Cannot cast {source.Type} to the list type {target.Name}");
                return Validate(source.StringValue, target, c);
            }
            case SimpleTypeVariety.Union:
            {
                if (source is XsString or XsUntypedAtomic) return Validate(source.StringValue, target, c);
                foreach (var member in target.MemberTypes)
                {
                    try { return Cast(source, member, c); }
                    catch (XPathDynamicException e) when (e is not Security.SecurityPolicyException) { /* the next member */ }
                }
                throw new XPathDynamicException("FORG0001", $"The value \"{source.StringValue}\" cannot be cast to any member type of {target.Name}");
            }
            default:
            {
                if (target.PrimitiveType is not { } tag) throw new XPathDynamicException("XPST0080", $"Cannot cast to {target.Name}");
                // The value is first cast to the built-in type the user type derives from (so a double becomes a decimal lexically, a date fails for an integer type), then its canonical lexical form is validated against the facets.
                string lexical = source is XsString or XsUntypedAtomic ? source.StringValue : XPathEvaluator.CastAtomic(source, tag, c).StringValue;
                return Validate(lexical, target, c);
            }
        }
    }

    private static ISequence Validate(string lexical, ISchemaType type, DynamicContext c)
    {
        if (!type.TryValidate(lexical, Resolver(c), out var values, out var error))
            throw new XPathDynamicException("FORG0001", $"The value \"{lexical}\" is not valid for {Describe(type)}: {error}");
        if (values.Length == 1) return Label(values[0], type);
        var b = new Seq.Builder();
        foreach (var v in values) b.Add(v);
        return b.ToSequence();
    }

    /// <summary>A value of a user-defined atomic type carries its label (a value of a union is labelled by the member that accepted it, which the type already did).</summary>
    private static IAtomicValue Label(IAtomicValue v, ISchemaType type) =>
        v is XsAnnotated || type.Variety != SimpleTypeVariety.Atomic || type.Name.Namespace == BuiltInSchemaContext.XsNamespace ? v : new XsAnnotated(v, type);

    private static Func<string, string?> Resolver(DynamicContext c) => prefix =>
    {
        var ns = c.Namespaces;
        if (prefix.Length == 0) return ns?.DefaultElementNamespace ?? "";
        return ns != null && ns.TryResolve(prefix, out var uri) ? uri : null;
    };

    private static string Describe(ISchemaType t) => t.IsAnonymous ? "(anonymous type)" : t.Name.ToString();

    // ---------------------------------------------------------------- constructor functions

    /// <summary>The constructor function of a user-defined simple type: <c>my:T($arg as xs:anyAtomicType?) as my:T?</c>; false when the name is no simple type of the schema.</summary>
    public static bool TryGetConstructor(QName name, int arity, ISchemaContext schema, XPathLanguageVersion version, out XPathFunction function)
    {
        function = null!;
        if (arity != 1 || !AtomicTypes.TryResolveSchemaType(name, schema, out var type) || TargetError(type, version) != null) return false;
        function = (c, args) =>
        {
            var arg = args[0];
            if (arg.Count == 0) return Seq.Empty;
            var atoms = Atomics.AtomizeToSequence(arg);
            if (atoms.Count != 1) throw new XPathDynamicException("XPTY0004", $"The argument of the constructor function {name} must be a single atomic value or empty");
            return Cast((IAtomicValue)atoms[0], type, c);
        };
        return true;
    }
}
