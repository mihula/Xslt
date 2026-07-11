using System.Collections.Concurrent;
using System.Reflection;
using Xslt.XPath.Ast;
using Xslt.XPath.Xdm;

namespace Xslt.XQuery;

/// <summary>
/// Reflection-based traversal of the expression AST. It deliberately knows no node type beyond the few that reference names, so the XQuery
/// nodes that other packages add (FLWOR, constructors, ...) are walked without changes here.
/// </summary>
internal static class AstWalker
{
    private static readonly ConcurrentDictionary<Type, PropertyInfo[]> Props = new();

    private static readonly HashSet<string> BinderTypes =
    [
        nameof(ForBinding), nameof(ForClause), nameof(LetClause), nameof(CountClause), nameof(GroupingSpec), nameof(WindowClause),
        nameof(WindowCondition), nameof(TypeswitchCase), nameof(Typeswitch), nameof(FunctionParam),
    ];

    /// <summary>Calls <paramref name="visit"/> for <paramref name="node"/> and every AST object below it (pre-order).</summary>
    public static void Visit(object? node, Action<object> visit)
    {
        switch (node)
        {
            case null: return;
            case Array arr:
                foreach (var o in arr) Visit(o, visit);
                return;
        }
        var t = node.GetType();
        if (t.Namespace != "Xslt.XPath.Ast") return;
        visit(node);
        foreach (var p in Props.GetOrAdd(t, static t => t.GetProperties(BindingFlags.Public | BindingFlags.Instance)
                     .Where(p => p.GetIndexParameters().Length == 0 && p.CanRead && !p.PropertyType.IsPrimitive && p.PropertyType != typeof(string)).ToArray()))
            Visit(p.GetValue(node), visit);
    }

    /// <summary>The variables and functions an expression refers to, ignoring variables the expression binds itself (shadowing is approximated by name).</summary>
    public static (HashSet<QName> Variables, HashSet<(QName Name, int Arity)> Functions) References(object? body, IEnumerable<QName>? boundOutside = null)
    {
        var bound = new HashSet<QName>(boundOutside ?? []);
        var refs = new List<QName>();
        var functions = new HashSet<(QName, int)>();
        Visit(body, o =>
        {
            switch (o)
            {
                case VarRef v: refs.Add(v.Name); return;
                case FunctionCall f: functions.Add((f.Name, f.Args.Length)); return;
                case NamedFunctionRef nf: functions.Add((nf.Name, nf.Arity)); return;
            }
            if (!BinderTypes.Contains(o.GetType().Name)) return;
            foreach (var p in o.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance))
            {
                if (p.PropertyType == typeof(QName) && p.GetValue(o) is QName q) bound.Add(q);
                else if (p.PropertyType == typeof(QName?) && p.GetValue(o) is QName q2) bound.Add(q2);
            }
        });
        return (refs.Where(r => !bound.Contains(r)).ToHashSet(), functions);
    }
}
