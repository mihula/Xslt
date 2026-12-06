using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;

namespace ApiDocs;

/// <summary>C# signatures of types and members, rendered from reflection (with nullable annotations).</summary>
internal static class Signatures
{
    static readonly NullabilityInfoContext Nic = new();

    static readonly Dictionary<Type, string> Keywords = new()
    {
        [typeof(void)] = "void", [typeof(bool)] = "bool", [typeof(byte)] = "byte", [typeof(sbyte)] = "sbyte", [typeof(short)] = "short",
        [typeof(ushort)] = "ushort", [typeof(int)] = "int", [typeof(uint)] = "uint", [typeof(long)] = "long", [typeof(ulong)] = "ulong",
        [typeof(float)] = "float", [typeof(double)] = "double", [typeof(decimal)] = "decimal", [typeof(char)] = "char",
        [typeof(string)] = "string", [typeof(object)] = "object", [typeof(nint)] = "nint", [typeof(nuint)] = "nuint",
    };

    static NullabilityInfo? Info(Func<NullabilityInfo> f)
    {
        try { return f(); } catch (Exception) { return null; }
    }

    static string Suffix(Type t, NullabilityInfo? ni) => ni != null && !t.IsValueType && ni.ReadState == NullabilityState.Nullable ? "?" : "";

    /// <summary>The C# name of a type: keywords, short names, generics, arrays, tuples and nullable annotations; ref kinds are the caller's business.</summary>
    public static string TypeName(Type t, NullabilityInfo? ni = null)
    {
        if (t.IsByRef) return TypeName(t.GetElementType()!, ni?.ElementType);
        if (t.IsPointer) return TypeName(t.GetElementType()!) + "*";
        if (t.IsArray)
        {
            int rank = t.GetArrayRank();
            return TypeName(t.GetElementType()!, ni?.ElementType) + "[" + new string(',', rank - 1) + "]" + Suffix(t, ni);
        }
        if (t.IsGenericParameter) return t.Name + Suffix(t, ni);
        var under = Nullable.GetUnderlyingType(t);
        if (under != null) return TypeName(under, ni?.GenericTypeArguments is { Length: > 0 } a ? a[0] : null) + "?";
        if (Keywords.TryGetValue(t, out var kw)) return kw + Suffix(t, ni);
        var args = t.IsGenericType ? t.GetGenericArguments() : Type.EmptyTypes;
        if (t.IsGenericType && t.FullName != null && t.FullName.StartsWith("System.ValueTuple`", StringComparison.Ordinal))
            return "(" + string.Join(", ", args.Select((a, i) => TypeName(a, Arg(ni, i)))) + ")" + Suffix(t, ni);
        string name = Ids.StripArity(t.Name);
        if (t.IsNested) name = TypeName(t.DeclaringType!) + "." + name;
        if (args.Length > 0)
        {
            int own = args.Length;
            int skip = 0;
            if (t.IsNested && t.DeclaringType!.IsGenericType) { skip = t.DeclaringType.GetGenericArguments().Length; own = args.Length - skip; }
            if (own > 0) name += "<" + string.Join(", ", args.Skip(skip).Select((a, i) => TypeName(a, Arg(ni, skip + i)))) + ">";
        }
        return name + Suffix(t, ni);
    }

    static NullabilityInfo? Arg(NullabilityInfo? ni, int i) => ni != null && i < ni.GenericTypeArguments.Length ? ni.GenericTypeArguments[i] : null;


    // ---- types ----

    public static bool IsRecord(Type t) =>
        t.IsClass ? t.GetMethod("<Clone>$", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance) != null
                  : t.IsValueType && !t.IsEnum && t.GetMethod("PrintMembers", BindingFlags.NonPublic | BindingFlags.Instance, null, [typeof(StringBuilder)], null) is { } pm
                    && pm.GetCustomAttribute<CompilerGeneratedAttribute>() != null;

    public static bool IsDelegate(Type t) => t.BaseType == typeof(MulticastDelegate);

    public static string Kind(Type t)
    {
        if (t.IsEnum) return "enum";
        if (t.IsInterface) return "interface";
        if (IsDelegate(t)) return "delegate";
        if (t.IsValueType) return IsRecord(t) ? "record struct" : "struct";
        return IsRecord(t) ? "record" : "class";
    }

    static string Access(bool pub, bool prot) => pub ? "public" : prot ? "protected" : "internal";

    public static string TypeSignature(Type t)
    {
        var sb = new StringBuilder();
        if (t.IsEnum && t.GetCustomAttribute<FlagsAttribute>() != null) sb.Append("[Flags]\n");
        if (t.GetCustomAttribute<ObsoleteAttribute>() is { } ob) sb.Append("[Obsolete").Append(string.IsNullOrEmpty(ob.Message) ? "" : "(\"" + ob.Message + "\")").Append("]\n");
        sb.Append(t.IsPublic || t.IsNestedPublic ? "public " : "protected ");
        string kind = Kind(t);
        if (kind == "class" || kind == "record")
        {
            if (t.IsAbstract && t.IsSealed) sb.Append("static ");
            else if (t.IsAbstract) sb.Append("abstract ");
            else if (t.IsSealed) sb.Append("sealed ");
        }
        else if (kind is "struct" or "record struct")
        {
            if (t.GetCustomAttributes().Any(a => a.GetType().Name == "IsReadOnlyAttribute")) sb.Append("readonly ");
            if (t.IsByRefLike) sb.Append("ref ");
        }
        if (kind == "delegate")
        {
            var inv = t.GetMethod("Invoke")!;
            sb.Append("delegate ").Append(ReturnName(inv)).Append(' ').Append(Ids.StripArity(t.Name)).Append(GenericParams(t)).Append('(').Append(Parameters(inv, false)).Append(')');
            sb.Append(Constraints(t));
            sb.Append(';');
            return sb.ToString();
        }
        sb.Append(kind).Append(' ').Append(Ids.StripArity(t.Name)).Append(GenericParams(t));
        var bases = new List<string>();
        if (t.IsEnum) { var u = Enum.GetUnderlyingType(t); if (u != typeof(int)) bases.Add(TypeName(u)); }
        else
        {
            if (t.IsClass && t.BaseType != null && t.BaseType != typeof(object)) bases.Add(TypeName(t.BaseType));
            foreach (var i in DirectInterfaces(t)) bases.Add(TypeName(i));
        }
        if (bases.Count > 0) sb.Append(" : ").Append(string.Join(", ", bases));
        sb.Append(Constraints(t));
        return sb.ToString();
    }

    /// <summary>The interfaces a type declares or adds: not those of its base type and not those implied by another listed interface.</summary>
    public static List<Type> DirectInterfaces(Type t)
    {
        var all = t.GetInterfaces();
        var inherited = new HashSet<Type>(t.BaseType?.GetInterfaces() ?? Type.EmptyTypes);
        var implied = new HashSet<Type>(all.SelectMany(i => i.GetInterfaces()));
        return all.Where(i => !inherited.Contains(i) && !implied.Contains(i))
                  .OrderBy(i => TypeName(i), StringComparer.Ordinal).ToList();
    }

    static string GenericParams(Type t)
    {
        if (!t.IsGenericTypeDefinition) return "";
        int skip = t.IsNested && t.DeclaringType!.IsGenericTypeDefinition ? t.DeclaringType.GetGenericArguments().Length : 0;
        var ps = t.GetGenericArguments().Skip(skip).ToArray();
        if (ps.Length == 0) return "";
        return "<" + string.Join(", ", ps.Select(p => Variance(p) + p.Name)) + ">";
    }

    static string Variance(Type p)
    {
        var a = p.GenericParameterAttributes & GenericParameterAttributes.VarianceMask;
        return a == GenericParameterAttributes.Covariant ? "out " : a == GenericParameterAttributes.Contravariant ? "in " : "";
    }

    static string Constraints(Type t)
    {
        if (!t.IsGenericTypeDefinition) return "";
        return ConstraintList(t.GetGenericArguments());
    }

    static string ConstraintList(Type[] ps)
    {
        var sb = new StringBuilder();
        foreach (var p in ps)
        {
            var cs = new List<string>();
            var a = p.GenericParameterAttributes;
            if ((a & GenericParameterAttributes.ReferenceTypeConstraint) != 0) cs.Add("class");
            if ((a & GenericParameterAttributes.NotNullableValueTypeConstraint) != 0) cs.Add("struct");
            foreach (var c in p.GetGenericParameterConstraints())
                if (c != typeof(ValueType)) cs.Add(TypeName(c));
            if ((a & GenericParameterAttributes.DefaultConstructorConstraint) != 0 && (a & GenericParameterAttributes.NotNullableValueTypeConstraint) == 0) cs.Add("new()");
            if (cs.Count > 0) sb.Append(" where ").Append(p.Name).Append(" : ").Append(string.Join(", ", cs));
        }
        return sb.ToString();
    }

    // ---- members ----

    static string ReturnName(MethodInfo m)
    {
        var rt = m.ReturnType;
        string prefix = rt.IsByRef ? "ref " : "";
        return prefix + TypeName(rt, Info(() => Nic.Create(m.ReturnParameter)));
    }

    public static string Parameters(MethodBase m, bool extensionThis)
    {
        var ps = m.GetParameters();
        var parts = new List<string>();
        for (int i = 0; i < ps.Length; i++)
        {
            var p = ps[i];
            var sb = new StringBuilder();
            if (i == 0 && extensionThis) sb.Append("this ");
            if (p.GetCustomAttribute<ParamArrayAttribute>() != null) sb.Append("params ");
            var pt = p.ParameterType;
            if (pt.IsByRef) sb.Append(p.IsOut ? "out " : p.IsIn ? "in " : "ref ");
            sb.Append(TypeName(pt, Info(() => Nic.Create(p)))).Append(' ').Append(p.Name);
            if (p.HasDefaultValue) sb.Append(" = ").Append(Literal(p.RawDefaultValue, pt));
            parts.Add(sb.ToString());
        }
        return string.Join(", ", parts);
    }

    static string Literal(object? v, Type t)
    {
        var u = Nullable.GetUnderlyingType(t) ?? t;
        if (v == null || v is DBNull) return t.IsValueType && Nullable.GetUnderlyingType(t) == null ? "default" : "null";
        if (u.IsEnum)
        {
            var o = Enum.ToObject(u, v);
            string? n = Enum.GetName(u, o);
            return n != null ? u.Name + "." + n : "(" + u.Name + ")" + Convert.ToString(v, System.Globalization.CultureInfo.InvariantCulture);
        }
        return v switch
        {
            string s => "\"" + s.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\n", "\\n").Replace("\r", "\\r").Replace("\t", "\\t") + "\"",
            bool b => b ? "true" : "false",
            char c => "'" + c + "'",
            float f => f.ToString("R", System.Globalization.CultureInfo.InvariantCulture) + "f",
            double d => d.ToString("R", System.Globalization.CultureInfo.InvariantCulture),
            decimal m => m.ToString(System.Globalization.CultureInfo.InvariantCulture) + "m",
            IFormattable fm => fm.ToString(null, System.Globalization.CultureInfo.InvariantCulture),
            _ => v.ToString() ?? "default",
        };
    }

    static string Mods(MethodBase m)
    {
        // The members of an interface are public and abstract by definition.
        if (m.DeclaringType!.IsInterface) return m.IsStatic ? "static " : "";
        var sb = new StringBuilder(m.IsPublic ? "public " : m.IsFamily || m.IsFamilyOrAssembly ? "protected " : "internal ");
        if (m.IsStatic) sb.Append("static ");
        else if (m is MethodInfo mi)
        {
            if (mi.IsAbstract) sb.Append("abstract ");
            else if (mi.IsVirtual && !mi.IsFinal)
                sb.Append(mi.GetBaseDefinition() != mi && (mi.Attributes & MethodAttributes.NewSlot) == 0 ? "override " : "virtual ");
            else if (mi.IsVirtual && mi.IsFinal && mi.GetBaseDefinition() != mi && (mi.Attributes & MethodAttributes.NewSlot) == 0) sb.Append("sealed override ");
        }
        return sb.ToString();
    }

    static bool Visible(MethodBase m) => m.IsPublic || m.IsFamily || m.IsFamilyOrAssembly;

    public static bool IsExtension(MethodInfo m) => m.IsStatic && m.GetCustomAttribute<ExtensionAttribute>() != null;

    static string OperatorName(string name) => name switch
    {
        "op_Addition" => "+", "op_Subtraction" => "-", "op_Multiply" => "*", "op_Division" => "/", "op_Modulus" => "%",
        "op_Equality" => "==", "op_Inequality" => "!=", "op_LessThan" => "<", "op_GreaterThan" => ">", "op_LessThanOrEqual" => "<=",
        "op_GreaterThanOrEqual" => ">=", "op_UnaryNegation" => "-", "op_UnaryPlus" => "+", "op_LogicalNot" => "!", "op_OnesComplement" => "~",
        "op_BitwiseAnd" => "&", "op_BitwiseOr" => "|", "op_ExclusiveOr" => "^", "op_LeftShift" => "<<", "op_RightShift" => ">>",
        "op_Increment" => "++", "op_Decrement" => "--", "op_True" => "true", "op_False" => "false",
        _ => name,
    };

    public static bool IsOperator(MethodInfo m) => m.IsSpecialName && m.Name.StartsWith("op_", StringComparison.Ordinal);

    public static string OperatorSymbol(MethodInfo m) => OperatorName(m.Name);

    public static string MethodSignature(MethodInfo m)
    {
        var sb = new StringBuilder(Mods(m));
        if (m.Name is "op_Implicit" or "op_Explicit")
            sb.Append(m.Name == "op_Implicit" ? "implicit" : "explicit").Append(" operator ").Append(TypeName(m.ReturnType));
        else if (IsOperator(m)) sb.Append(ReturnName(m)).Append(" operator ").Append(OperatorName(m.Name));
        else sb.Append(ReturnName(m)).Append(' ').Append(m.Name).Append(MethodGenericParams(m));
        sb.Append('(').Append(Parameters(m, IsExtension(m))).Append(')');
        if (m.IsGenericMethodDefinition) sb.Append(ConstraintList(m.GetGenericArguments()));
        sb.Append(';');
        return sb.ToString();
    }

    static string MethodGenericParams(MethodInfo m) =>
        m.IsGenericMethodDefinition ? "<" + string.Join(", ", m.GetGenericArguments().Select(a => a.Name)) + ">" : "";

    public static string ConstructorSignature(ConstructorInfo c) =>
        Mods(c) + Ids.StripArity(c.DeclaringType!.Name) + "(" + Parameters(c, false) + ");";

    static bool IsInit(MethodInfo? setter) =>
        setter != null && setter.ReturnParameter.GetRequiredCustomModifiers().Any(t => t.FullName == "System.Runtime.CompilerServices.IsExternalInit");

    public static string PropertySignature(PropertyInfo p)
    {
        // Only accessors a caller can see are shown; an accessor that is less accessible than the property carries its own modifier.
        var get = p.GetMethod is { } g && Visible(g) ? g : null;
        var set = p.SetMethod is { } s && Visible(s) ? s : null;
        var main = (get != null && (get.IsPublic || set == null) ? get : set != null && set.IsPublic ? set : get ?? set)!;
        var sb = new StringBuilder(Mods(main));
        string Acc(MethodInfo? a, string kw)
        {
            if (a == null) return "";
            string vis = main.IsPublic && !a.IsPublic && !p.DeclaringType!.IsInterface ? "protected " : "";
            return vis + kw + "; ";
        }
        sb.Append(p.PropertyType.IsByRef ? "ref " : "").Append(TypeName(p.PropertyType, Info(() => Nic.Create(p))));
        var ix = p.GetIndexParameters();
        sb.Append(' ');
        if (ix.Length > 0)
        {
            sb.Append("this[").Append(string.Join(", ", ix.Select(i => TypeName(i.ParameterType, Info(() => Nic.Create(i))) + " " + i.Name))).Append(']');
        }
        else sb.Append(p.Name);
        sb.Append(" { ").Append(Acc(get, "get")).Append(Acc(set, IsInit(set) ? "init" : "set")).Append('}');
        return sb.ToString();
    }

    public static string FieldSignature(FieldInfo f)
    {
        var sb = new StringBuilder(f.IsPublic ? "public " : f.IsFamily || f.IsFamilyOrAssembly ? "protected " : "internal ");
        if (f.IsLiteral) sb.Append("const ");
        else
        {
            if (f.IsStatic) sb.Append("static ");
            if (f.IsInitOnly) sb.Append("readonly ");
        }
        sb.Append(TypeName(f.FieldType, Info(() => Nic.Create(f)))).Append(' ').Append(f.Name);
        if (f.IsLiteral) sb.Append(" = ").Append(Literal(f.GetRawConstantValue(), f.FieldType));
        sb.Append(';');
        return sb.ToString();
    }

    public static string EventSignature(EventInfo e)
    {
        var add = e.AddMethod!;
        var sb = new StringBuilder(Mods(add));
        sb.Append("event ").Append(TypeName(e.EventHandlerType!, Info(() => Nic.Create(e)))).Append(' ').Append(e.Name).Append(';');
        return sb.ToString();
    }

    /// <summary>The heading text of a member: its name with the parameter types.</summary>
    public static string MemberHeading(MemberInfo m)
    {
        switch (m)
        {
            case ConstructorInfo c:
                return Ids.StripArity(c.DeclaringType!.Name) + "(" + string.Join(", ", c.GetParameters().Select(p => TypeName(p.ParameterType))) + ")";
            case MethodInfo mi when mi.Name is "op_Implicit" or "op_Explicit":
                return (mi.Name == "op_Implicit" ? "implicit" : "explicit") + " operator " + TypeName(mi.ReturnType) + "(" + TypeName(mi.GetParameters()[0].ParameterType) + ")";
            case MethodInfo mi when IsOperator(mi):
                return "operator " + OperatorName(mi.Name);
            case MethodInfo mi:
                return mi.Name + MethodGenericParams(mi) + "(" + string.Join(", ", mi.GetParameters().Select(p => TypeName(p.ParameterType))) + ")";
            case PropertyInfo p when p.GetIndexParameters().Length > 0:
                return "this[" + string.Join(", ", p.GetIndexParameters().Select(i => TypeName(i.ParameterType))) + "]";
            default:
                return m.Name;
        }
    }
}
