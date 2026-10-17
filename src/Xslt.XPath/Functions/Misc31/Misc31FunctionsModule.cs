using Xslt.XPath.Evaluation;
using Xslt.XPath.Xdm;

namespace Xslt.XPath.Functions.Misc31;

/// <summary>
/// Work package X5: 3.0/3.1 additions to existing functions and the small new ones. Every entry carries its minimum version, so
/// XPath 2.0 mode never sees them. fn:random-number-generator is in RandomNumberGenerator.cs.
/// </summary>
internal sealed class Misc31FunctionsModule : IFunctionModule
{
    public void Register(FunctionRegistry r)
    {
        const XPathLanguageVersion V30 = XPathLanguageVersion.XPath30;
        const XPathLanguageVersion V31 = XPathLanguageVersion.XPath31;

        // ---- numeric
        r.RegisterFn("round", 2, 2, static (_, a) => RoundFunction.Round(a), V30);

        // ---- strings
        r.RegisterFn("contains-token", 2, 3, static (c, a) => StringFunctions31.ContainsToken(c, a), V31);
        r.RegisterFn("collation-key", 1, 2, static (c, a) => StringFunctions31.CollationKey(c, a), V31);
        r.RegisterFn("tokenize", 1, 1, static (_, a) => StringFunctions31.Tokenize1(a), V30);
        r.RegisterFn("string-join", 1, 2, static (c, a) => StringFunctions31.StringJoin(c, a), V30);
        r.RegisterFn("default-language", 0, 0, static (_, _) => StringFunctions31.DefaultLanguage(), V30);
        r.RegisterFn("generate-id", 0, 1, static (c, a) => StringFunctions31.GenerateId(c, a), V30);
        r.RegisterFn("analyze-string", 2, 3, static (c, a) => AnalyzeString.Run(c, a), V30);

        // ---- zero-argument forms (context item)
        r.RegisterFn("data", 0, 0, static (c, _) => Conv.ContextItem(c) is var item && Atomics.IsTyped(item) ? Atomics.AtomizeToSequenceTyped(Seq.Of(item)) : Atomics.AtomizeItem(item), V30);
        r.RegisterFn("nilled", 0, 0, static (c, _) =>
            Conv.ContextItem(c) is INode { Kind: NodeKind.Element } en ? XsBoolean.Of(en is Xdm.Nodes.XdmNode { IsNilled: true }) : Conv.ContextItem(c) is INode ? Seq.Empty : throw Conv.TypeError("fn:nilled", "the context item is not a node"), V30);
        r.RegisterFn("document-uri", 0, 0, static (c, _) =>
            Conv.ContextItem(c) is Xdm.Nodes.XdmNode { Kind: NodeKind.Document } d && !d.Document.NoDocumentUri && d.BaseUri is { } u ? XsAnyUri.Of(u)
            : Conv.ContextItem(c) is INode ? Seq.Empty : throw Conv.TypeError("fn:document-uri", "the context item is not a node"), V30);
        r.RegisterFn("trace", 1, 1, static (c, a) =>
        {
            c.TraceHandler?.Invoke("", a[0]);
            return a[0];
        }, V30);

        // ---- resources (through the hooks of DynamicContext)
        r.RegisterFn("parse-xml", 1, 1, static (c, a) => ResourceFunctions.ParseXml(c, a, fragment: false), V30);
        r.RegisterFn("parse-xml-fragment", 1, 1, static (c, a) => ResourceFunctions.ParseXml(c, a, fragment: true), V30);
        r.RegisterFn("unparsed-text", 1, 2, static (c, a) => ResourceFunctions.UnparsedText(c, a), V30);
        r.RegisterFn("unparsed-text-lines", 1, 2, static (c, a) => ResourceFunctions.UnparsedTextLines(c, a), V30);
        r.RegisterFn("unparsed-text-available", 1, 2, static (c, a) => ResourceFunctions.UnparsedTextAvailable(c, a), V30);
        r.RegisterFn("environment-variable", 1, 1, static (c, a) => ResourceFunctions.EnvironmentVariable(c, a), V30);
        r.RegisterFn("available-environment-variables", 0, 0, static (c, _) => ResourceFunctions.AvailableEnvironmentVariables(c), V30);
        r.RegisterFn("uri-collection", 0, 1, static (c, a) => ResourceFunctions.UriCollection(c, a), V30);
        r.RegisterFn("random-number-generator", 0, 1, static (c, a) => RandomNumberGenerator.Run(c, a), V31);

        // ---- optional features this engine does not offer. The functions exist (function-lookup finds them) and report the standard
        // "not supported" errors, as F&O 3.1 prescribes for processors without the feature.
        // XQ8: the loader is a hook (Xslt.XQuery installs one); the default raises FOQM0006.
        r.RegisterFn("load-xquery-module", 1, 2, static (c, a) =>
            a[0].Count == 1 && (a.Length == 1 || (a[1].Count == 1 && a[1][0] is XdmMap))
                ? c.XQueryLoader.LoadModule(a[0][0].StringValue, a.Length > 1 ? (XdmMap)a[1][0] : null, c)
                : throw new XPathDynamicException("XPTY0004", "fn:load-xquery-module: the arguments must be a single xs:string and a single map"), V31);
        // xs:error (XSD 1.1): a type without values; its constructor function accepts only the empty sequence.
        var errorName = new QName(FunctionLibrary.XsNamespace, "error");
        r.Register(errorName, 1, 1, static (_, a) => a[0].Count == 0 ? Seq.Empty : throw new XPathDynamicException("FORG0001", "No value can be cast to xs:error"), V31);
        r.RegisterSignature(errorName, 1, new FunctionSignature([Signatures.SignatureParser.Type("xs:anyAtomicType?")], Signatures.SignatureParser.Type("empty-sequence()")), V31);
        // xs:dateTimeStamp (XSD 1.1): an xs:dateTime that has a timezone. Its values are ordinary xs:dateTime items.
        var stampName = new QName(FunctionLibrary.XsNamespace, "dateTimeStamp");
        r.Register(stampName, 1, 1, static (c, a) => a[0].Count == 0 ? Seq.Empty
            : a[0].Count == 1 ? AtomicTypes.CastToStamp(Atomics.AtomizeItem(a[0][0]), c)
            : throw new XPathDynamicException("XPTY0004", "xs:dateTimeStamp: a sequence of more than one item is not allowed as the argument"), V31);
        r.RegisterSignature(stampName, 1, new FunctionSignature([Signatures.SignatureParser.Type("xs:anyAtomicType?")], Signatures.SignatureParser.Type("xs:dateTimeStamp?")), V31);
        r.RegisterFn("transform", 1, 1, static (c, a) => a[0].Count == 1 && a[0][0] is XdmMap options ? c.TransformHook.Transform(options, c)
            : throw new XPathDynamicException("XPTY0004", "fn:transform: the argument must be a single map"), V31);
    }
}
