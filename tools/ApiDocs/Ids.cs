using System.Reflection;
using System.Text;

namespace ApiDocs;

/// <summary>Documentation comment ids ("T:Ns.Type", "M:Ns.Type.Method(System.String)") built from reflection, the key of the XML documentation files.</summary>
internal static class Ids
{
    public static string StripArity(string name)
    {
        int i = name.IndexOf('`');
        return i < 0 ? name : name[..i];
    }

    /// <summary>Namespace-qualified name of a type without generic arity; nested types are joined with a dot.</summary>
    public static string TypeBase(Type t)
    {
        if (t.IsNested) return TypeBase(t.DeclaringType!) + "." + StripArity(t.Name);
        return (string.IsNullOrEmpty(t.Namespace) ? "" : t.Namespace + ".") + StripArity(t.Name);
    }

    /// <summary>The id of a type definition without the "T:" prefix: the base name plus the arity marker.</summary>
    public static string TypeDef(Type t)
    {
        string b = TypeBase(t);
        if (t.IsGenericTypeDefinition)
        {
            string n = t.Name;
            int i = n.IndexOf('`');
            if (i >= 0) b += n[i..];
        }
        return b;
    }

    public static string TypeId(Type t) => "T:" + TypeDef(t);

    static string ParamType(Type t)
    {
        if (t.IsByRef) return ParamType(t.GetElementType()!) + "@";
        if (t.IsPointer) return ParamType(t.GetElementType()!) + "*";
        if (t.IsArray)
        {
            string e = ParamType(t.GetElementType()!);
            int rank = t.GetArrayRank();
            return rank == 1 ? e + "[]" : e + "[" + string.Join(",", Enumerable.Repeat("0:", rank)) + "]";
        }
        if (t.IsGenericParameter) return (t.DeclaringMethod != null ? "``" : "`") + t.GenericParameterPosition;
        if (t.IsConstructedGenericType)
        {
            var def = t.GetGenericTypeDefinition();
            return TypeBase(def) + "{" + string.Join(",", t.GetGenericArguments().Select(ParamType)) + "}";
        }
        return TypeBase(t);
    }

    static string ParamList(ParameterInfo[] ps) => ps.Length == 0 ? "" : "(" + string.Join(",", ps.Select(p => ParamType(p.ParameterType))) + ")";

    public static string Of(MemberInfo m)
    {
        switch (m)
        {
            case Type t:
                return TypeId(t);
            case ConstructorInfo c:
                return "M:" + TypeDef(c.DeclaringType!) + (c.IsStatic ? ".#cctor" : ".#ctor") + ParamList(c.GetParameters());
            case MethodInfo mi:
            {
                var sb = new StringBuilder("M:").Append(TypeDef(mi.DeclaringType!)).Append('.').Append(mi.Name.Replace('.', '#'));
                if (mi.IsGenericMethodDefinition) sb.Append("``").Append(mi.GetGenericArguments().Length);
                sb.Append(ParamList(mi.GetParameters()));
                if (mi.Name is "op_Implicit" or "op_Explicit") sb.Append('~').Append(ParamType(mi.ReturnType));
                return sb.ToString();
            }
            case PropertyInfo p:
                return "P:" + TypeDef(p.DeclaringType!) + "." + p.Name + ParamList(p.GetIndexParameters());
            case FieldInfo f:
                return "F:" + TypeDef(f.DeclaringType!) + "." + f.Name;
            case EventInfo e:
                return "E:" + TypeDef(e.DeclaringType!) + "." + e.Name;
        }
        throw new NotSupportedException(m.GetType().Name);
    }
}
