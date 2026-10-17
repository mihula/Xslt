using Xslt.Transform.Compilation;
using Xslt.XPath.Evaluation;
using Xslt.XPath.Functions;
using Xslt.XPath.Xdm;
using Xslt.XPath.Xdm.Nodes;
using Xslt.XPath;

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
        var name = ResolveName(c, lexical, "") ?? throw new XPathDynamicException("XTDE1390", $"system-property: '{lexical}' is not a valid QName with a declared prefix");
        return XsString.Of(name.Namespace == XsltNs.Uri ? XsltProperty(name.Local, Holder(c).Run.Model.ProcessorVersion, c.Functions, Holder(c).Run.DynamicEvaluationDisabled, Holder(c).Run.Model.SchemaSet != null) : "");
    }

    /// <summary>The <c>xsl:</c> system properties by local name, in the order <c>available-system-properties()</c> reports them.</summary>
    private static readonly string[] XsltPropertyNames =
    [
        "version", "vendor", "vendor-url", "product-name", "product-version", "is-schema-aware", "supports-serialization",
        "supports-backwards-compatibility", "supports-namespace-axis", "supports-streaming", "supports-dynamic-evaluation",
        "supports-higher-order-functions", "xpath-version", "xsd-version",
    ];

    /// <summary>
    /// The value of an <c>xsl:</c> system property ("" when the processor does not define it). XSLT 3.0 mode reports version 3.0 and XPath
    /// 3.1; <c>supports-higher-order-functions</c> is "yes" exactly when the function library has <c>fn:filter#2</c>, so it follows the XPath
    /// implementation by itself.
    /// </summary>
    internal static string XsltProperty(string local, XsltProcessorVersion mode, FunctionLibrary? library = null, bool dynamicEvaluationDisabled = false, bool schemaAware = false)
    {
        bool v30 = mode == XsltProcessorVersion.Xslt30;
        return local switch
        {
            "version" => v30 ? "3.0" : "2.0",
            "vendor" => "Xslt.Transform",
            "vendor-url" => "https://example.org/xslt-transform",
            "product-name" => "Xslt.Transform",
            "product-version" => "0.1",
            "is-schema-aware" => schemaAware ? "yes" : "no",   // SC8: yes only for a schema-aware compilation that has a schema set
            "supports-serialization" => "yes",
            "supports-backwards-compatibility" => "yes",
            "supports-namespace-axis" => "yes",
            "supports-streaming" => "no",
            "supports-dynamic-evaluation" => v30 && !dynamicEvaluationDisabled ? "yes" : "no",
            "supports-higher-order-functions" when v30 => library != null && library.TryGet(new QName(FunctionLibrary.FnNamespace, "filter"), 2, out _) ? "yes" : "no",
            "xpath-version" => v30 ? "3.1" : "2.0",
            "xsd-version" => "1.0",
            _ => "",
        };
    }

    /// <summary>The names of the system properties of the <c>xsl:</c> namespace the processor defines (<c>available-system-properties()</c>).</summary>
    internal static IEnumerable<QName> AvailableSystemProperties(XsltProcessorVersion mode, FunctionLibrary? library)
    {
        foreach (var n in XsltPropertyNames)
            if (XsltProperty(n, mode, library).Length > 0) yield return new QName(XsltNs.Uri, n, "xsl");
    }

    /// <summary>XSLT 3.0 functions of the S1 package, registered only for a processor in XSLT 3.0 mode.</summary>
    internal static void RegisterS1(FunctionLibrary l)
    {
        l.RegisterFn("available-system-properties", 0, 0, static (c, _) =>
            new ArraySequence(AvailableSystemProperties(Holder(c).Run.Model.ProcessorVersion, c.Functions).Select(q => (IItem)XsQName.Of(q)).ToArray()));
    }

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
            if (c.ContextItem == null) throw new XPathDynamicException("XPDY0002", "generate-id: the context item is absent");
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
        string elementDefault = Holder(c).Run.Model.ProcessorVersion == XsltProcessorVersion.Xslt30 && c.Namespaces is { } sn && sn.TryResolve("", out var dflt) ? dflt : "";
        var name = ResolveName(c, lexical, elementDefault) ?? throw new XPathDynamicException("XTDE1440", $"element-available: '{lexical}' is not a valid QName with a declared prefix");
        var mode = Holder(c).Run.Model.ProcessorVersion;
        // XSLT 3.0: true for every XSLT element the processor knows (also stylesheet, transform, package, with-param, when, ...), as the
        // catalog test catalog-006 expects; XSLT 2.0 keeps instructions (and the declarations known to the registry) only.
        return XsBoolean.Of(name.Namespace == XsltNs.Uri && (InstructionRegistry.HasInstruction(name.Local, mode)
            || (mode == XsltProcessorVersion.Xslt30 && Xslt.Transform.Static.XsltSchema.TryGet(name.Local, mode, out _))));
    }

    private static ISequence FunctionAvailable(DynamicContext c, ISequence[] a)
    {
        string lexical = StringArg(a[0], "function-available") ?? throw TypeError("function-available", "the first argument must be a string");
        string defaultNamespace = c.Namespaces?.DefaultFunctionNamespace ?? FunctionLibrary.FnNamespace;
        var name = ResolveName(c, lexical, defaultNamespace) ?? throw new XPathDynamicException("XTDE1400", $"function-available: '{lexical}' is not a valid QName with a declared prefix");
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
        var name = ResolveName(c, lexical, "") ?? throw new XPathDynamicException("XTDE1428", $"type-available: '{lexical}' is not a valid QName with a declared prefix");
        if (Holder(c).Run.Model.SchemaSet != null && c.Schema is { IsSchemaAware: true } schema) return XsBoolean.Of(schema.TryGetType(name, out _));   // SC8: every in-scope schema type, user-defined or built-in (an interface call: the default path does not load Xslt.Schema)
        if (Holder(c).Run.Model.SchemaAware && name.Namespace == FunctionLibrary.XsNamespace)   // SC11b: a schema-aware processor without an imported schema still has every built-in type
            return XsBoolean.Of(Xslt.XPath.Schema.BuiltInSchemaContext.Instance.TryGetType(name, out _) || name.Local is "NOTATION" or "NMTOKENS" or "IDREFS" or "ENTITIES");
        return XsBoolean.Of(name.Namespace == FunctionLibrary.XsNamespace && BasicTypes.Contains(name.Local));
    }
}
