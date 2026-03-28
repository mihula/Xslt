using Xslt.Transform.Compilation;
using Xslt.XPath.Evaluation;
using Xslt.XPath.Functions;
using Xslt.XPath.Xdm;
using Xslt.XPath.Xdm.Nodes;

namespace Xslt.Transform.Functions.Defined;

internal static partial class XsltFunctionSet
{
    /// <summary>The atomic and special types a processor without schema awareness reports as available (XSLT 2.0 section 18.3).</summary>
    private static readonly HashSet<string> BasicTypes =
    [
        "anyType", "anySimpleType", "untyped", "untypedAtomic", "anyAtomicType",
        "string", "boolean", "decimal", "float", "double", "duration", "dateTime", "time", "date",
        "gYearMonth", "gYear", "gMonthDay", "gDay", "gMonth", "hexBinary", "base64Binary", "anyURI", "QName",
        "integer", "dayTimeDuration", "yearMonthDuration",
    ];

    /// <summary>generate-id() alone, for the static library of XSLT 3.0 <c>use-when</c> expressions.</summary>
    internal static void RegisterGenerateId(FunctionLibrary l) => l.RegisterFn("generate-id", 0, 1, static (c, a) => GenerateId(c, a));

    private static void RegisterSystem(FunctionLibrary l)
    {
        l.RegisterFn("system-property", 1, 1, static (c, a) => SystemProperty(c, a[0]));
        l.RegisterFn("generate-id", 0, 1, static (c, a) => GenerateId(c, a));
        l.RegisterFn("element-available", 1, 1, static (c, a) => ElementAvailable(c, a[0]));
        l.RegisterFn("function-available", 1, 2, static (c, a) => FunctionAvailable(c, a));
        l.RegisterFn("type-available", 1, 1, static (c, a) => TypeAvailable(c, a[0]));
    }

    // ---------------------------------------------------------------- system-property

    private static ISequence SystemProperty(DynamicContext c, ISequence arg)
    {
        string lexical = StringArg(arg, "system-property") ?? throw TypeError("system-property", "the argument must be a string");
        var name = ResolveName(c, lexical, "") ?? throw new XPathException("XTDE1390", $"system-property: '{lexical}' is not a valid QName with a declared prefix");
        return XsString.Of(name.Namespace == XsltNs.Uri ? XsltProperty(name.Local) : "");
    }

    /// <summary>The value of an <c>xsl:</c> system property ("" when the processor does not define it).</summary>
    internal static string XsltProperty(string local) => local switch
    {
        "version" => "2.0",
        "vendor" => "Xslt.Transform",
        "vendor-url" => "",
        "product-name" => "Xslt.Transform",
        "product-version" => "0.1",
        "is-schema-aware" => "no",
        "supports-serialization" => "yes",
        "supports-backwards-compatibility" => "yes",
        "supports-namespace-axis" => "yes",
        "supports-streaming" => "no",
        "supports-dynamic-evaluation" => "no",
        "xpath-version" => "2.0",
        "xsd-version" => "1.0",
        _ => "",
    };

    // ---------------------------------------------------------------- generate-id

    private static ISequence GenerateId(DynamicContext c, ISequence[] a)
    {
        INode node;
        if (a.Length == 1)
        {
            if (a[0].Count == 0) return XsString.Empty;
            node = a[0].Count == 1 && a[0][0] is INode n ? n : throw TypeError("generate-id", "the argument must be a single node");
        }
        else
        {
            if (c.ContextItem == null) throw new XPathException("XPDY0002", "generate-id: the context item is absent");
            node = c.ContextItem as INode ?? throw TypeError("generate-id", "the context item is not a node");
        }
        return XsString.Of(NodeId(node));
    }

    /// <summary>A string that identifies the node: unique per node, stable for the process, an NCName.</summary>
    internal static string NodeId(INode node) => node switch
    {
        XdmNode x => $"d{x.Document.Id}n{x.Index}",
        NamespaceNode ns => NodeId(ns.Element) + "ns" + (ns.Prefix.Length == 0 ? "_default" : ns.Prefix.Replace('.', '_').Replace('-', '_')),
        _ => throw new InvalidOperationException("Unknown node implementation"),
    };

    // ---------------------------------------------------------------- availability tests

    private static ISequence ElementAvailable(DynamicContext c, ISequence arg)
    {
        string lexical = StringArg(arg, "element-available") ?? throw TypeError("element-available", "the argument must be a string");
        var name = ResolveName(c, lexical, "") ?? throw new XPathException("XTDE1440", $"element-available: '{lexical}' is not a valid QName with a declared prefix");
        return XsBoolean.Of(name.Namespace == XsltNs.Uri && InstructionRegistry.HasInstruction(name.Local, Holder(c).Run.Model.ProcessorVersion));
    }

    private static ISequence FunctionAvailable(DynamicContext c, ISequence[] a)
    {
        string lexical = StringArg(a[0], "function-available") ?? throw TypeError("function-available", "the first argument must be a string");
        string defaultNamespace = c.Namespaces?.DefaultFunctionNamespace ?? FunctionLibrary.FnNamespace;
        var name = ResolveName(c, lexical, defaultNamespace) ?? throw new XPathException("XTDE1400", $"function-available: '{lexical}' is not a valid QName with a declared prefix");
        var library = c.Functions;
        if (a.Length == 2)
        {
            if (a[1].Count != 1) throw TypeError("function-available", "the arity must be a single integer");
            var arity = Atomics.AtomizeItem(a[1][0]);
            if (arity is XsUntypedAtomic) arity = Atomics.Cast(arity, XsType.Integer);
            if (arity is not XsInteger n) throw TypeError("function-available", "the arity must be an integer");
            return XsBoolean.Of(n.Value >= 0 && n.Value <= int.MaxValue && library.TryGet(name, (int)n.Value, out _));
        }
        for (int arityToTry = 0; arityToTry <= 64; arityToTry++)
            if (library.TryGet(name, arityToTry, out _)) return XsBoolean.True;
        return XsBoolean.False;
    }

    private static ISequence TypeAvailable(DynamicContext c, ISequence arg)
    {
        string lexical = StringArg(arg, "type-available") ?? throw TypeError("type-available", "the argument must be a string");
        var name = ResolveName(c, lexical, "") ?? throw new XPathException("XTDE1428", $"type-available: '{lexical}' is not a valid QName with a declared prefix");
        return XsBoolean.Of(name.Namespace == FunctionLibrary.XsNamespace && BasicTypes.Contains(name.Local));
    }
}
