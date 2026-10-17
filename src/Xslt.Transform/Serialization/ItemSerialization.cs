using Xslt.Transform.Output;
using Xslt.XPath.Xdm;
using Xslt.XPath;
using Ser31 = Xslt.XPath.Serialization31;

namespace Xslt.Transform.Serialization;

/// <summary>
/// Serialization of a result that is a sequence of items (XSLT 3.0, work package S7): the json and adaptive methods go through the shared
/// <see cref="Ser31.Serializer31"/> (the serializer of <c>fn:serialize</c>); the markup and text methods replay the items into the event serializer.
/// </summary>
internal static class ItemSerialization
{
    public static void Write(ISequence items, OutputParameters p, TextWriter w)
    {
        if (p.InvalidValue != null) throw new XsltDynamicException("SEPM0016", p.InvalidValue);
        if (p.IsItemMethod)
        {
            string text;
            try { text = Ser31.Serializer31.Serialize(items, ToSer31(p)); }
            catch (XPathErrorException e) when (e is not XsltDynamicException) { throw new XsltDynamicException(e.ErrorCode, e.Message); }
            if (p.ByteOrderMarkRaw == true) w.Write('﻿');
            w.Write(text);
            return;
        }
        // xml, html, xhtml and text: the items are normalized like the content of a document node (item-separator between all of them).
        var sink = new SerializerSink(w, p);
        IResultSink target = new SeparatorSink(sink, p.ItemSeparator);
        foreach (var item in items)
        {
            if (item is XdmFunctionItem)
                foreach (var x in Maps.ItemRules.Flatten(item))
                    if (x is XdmFunctionItem) throw new XsltDynamicException("SENR0001", "A map or function item cannot be serialized with the " + p.Method + " output method");
            if (item is INode { Kind: NodeKind.Attribute or NodeKind.Namespace })
                throw new XsltDynamicException("SENR0001", "An attribute or namespace node cannot be serialized with the " + p.Method + " output method");
            target.Item(item);
        }
        sink.Finish();
    }

    /// <summary>The parameters of the shared serializer for the given XSLT output definition.</summary>
    internal static Ser31.SerializationParameters ToSer31(OutputParameters p)
    {
        var r = new Ser31.SerializationParameters
        {
            Method = p.Method,
            AllowDuplicateNames = p.AllowDuplicateNames,
            ByteOrderMark = p.ByteOrderMarkRaw ?? false,
            DoctypePublic = p.DoctypePublic,
            DoctypeSystem = p.DoctypeSystem,
            Encoding = p.Encoding,
            EscapeUriAttributes = p.EscapeUriAttributes,
            IncludeContentType = p.IncludeContentType,
            Indent = p.Indent,
            ItemSeparator = p.ItemSeparator,
            JsonNodeOutputMethod = StripBraces(p.JsonNodeOutputMethod),
            MediaType = p.MediaType,
            NormalizationForm = p.NormalizationForm == "fully-normalized" ? "NFC" : p.NormalizationForm,
            OmitXmlDeclaration = p.OmitXmlDeclarationRaw ?? false,
            Standalone = p.Standalone,
            UndeclarePrefixes = p.UndeclarePrefixes,
            Version = p.VersionRaw ?? "1.0",
        };
        r.HtmlVersion = 4.01m;   // the default html-version of this processor (the same as the html method of the event serializer)
        if (p.HtmlVersionRaw != null && decimal.TryParse(p.HtmlVersionRaw, System.Globalization.NumberStyles.AllowDecimalPoint, System.Globalization.CultureInfo.InvariantCulture, out var hv)) r.HtmlVersion = hv;
        r.NodeSerializer = (node, method, forJson) =>
        {
            var np = p with { MethodRaw = method, ItemSeparatorRaw = null, TreatXhtmlNamespaceAsHtml = true };
            // Inside a JSON string the markup is one line without declaration, and the character map applies to the whole string afterwards.
            if (forJson) np = np with { OmitXmlDeclarationRaw = true, IndentRaw = false, CharacterMap = null };
            try
            {
                using var w = new StringWriter();
                SerializerSink.Serialize(node, np, w);
                return w.ToString();
            }
            catch (XsltDynamicException e) when (!forJson && e.ErrorCode == "SERE0008")
            {
                // Adaptive output has no serialization error for a character the encoding cannot represent in a comment or processing instruction.
                using var w = new StringWriter();
                SerializerSink.Serialize(node, np with { EncodingRaw = "UTF-8" }, w);
                return w.ToString();
            }
        };
        foreach (var q in p.CdataSectionElements) r.CdataSectionElements.Add(q);
        if (p.CharacterMap != null) foreach (var kv in p.CharacterMap) r.CharacterMaps[kv.Key] = kv.Value;
        return r;
    }

    /// <summary>
    /// The XSLT output definition for parameters that a host passes through the public <see cref="Ser31.SerializationParameters"/>. Everything the host's object holds is taken as specified
    /// (the class cannot say "absent"; the lossy exceptions are the item separator, <c>version</c> and <c>html-version</c>, which count as specified only when set), so the
    /// automatic choice of the output method from the shape of the result tree does not apply: the class default <c>xml</c> is an explicit <c>xml</c>.
    /// </summary>
    internal static OutputParameters FromSer31(Ser31.SerializationParameters p) => new()
    {
        MethodRaw = p.Method,
        VersionRaw = p.HasVersion ? p.Version : null,
        EncodingRaw = p.Encoding,
        OmitXmlDeclarationRaw = p.OmitXmlDeclaration,
        IndentRaw = p.Indent,
        StandaloneRaw = p.Standalone ?? "omit",
        MediaTypeRaw = p.MediaType,
        DoctypePublicRaw = p.DoctypePublic,
        DoctypeSystemRaw = p.DoctypeSystem,
        EscapeUriAttributesRaw = p.EscapeUriAttributes,
        IncludeContentTypeRaw = p.IncludeContentType,
        UndeclarePrefixesRaw = p.UndeclarePrefixes,
        ByteOrderMarkRaw = p.ByteOrderMark,
        NormalizationFormRaw = p.NormalizationForm,
        ItemSeparatorRaw = p.ItemSeparator,
        JsonNodeOutputMethodRaw = p.JsonNodeOutputMethod,
        AllowDuplicateNamesRaw = p.AllowDuplicateNames,
        HtmlVersionRaw = p.HasHtmlVersion ? p.HtmlVersion.ToString(System.Globalization.CultureInfo.InvariantCulture) : null,
        CdataSectionElements = [.. p.CdataSectionElements],
        SuppressIndentation = [.. p.SuppressIndentation],
        CharacterMap = p.CharacterMaps.Count == 0 ? null : new Dictionary<int, string>(p.CharacterMaps),
    };

    private static string StripBraces(string method) => method.StartsWith('{') ? "xml" : method;
}

/// <summary>Writes an item-separator between the top-level items that are pushed into a sink (before every item but the first).</summary>
internal sealed class SeparatorSink(IResultSink inner, string? separator) : IResultSink
{
    private int _depth;
    private bool _any;

    private void TopLevelItem()
    {
        if (_depth > 0) return;
        if (_any && separator != null) inner.Text(separator);
        _any = true;
    }

    public void StartElement(QName name) { TopLevelItem(); inner.StartElement(name); _depth++; }
    public void Attribute(QName name, string value) => inner.Attribute(name, value);
    public void Namespace(string prefix, string uri) => inner.Namespace(prefix, uri);
    public void NoInheritNamespaces() => inner.NoInheritNamespaces();
    public void EndElement() { _depth--; inner.EndElement(); }
    public void Text(string value) { if (value.Length > 0) TopLevelItem(); inner.Text(value); }
    public void Comment(string value) { TopLevelItem(); inner.Comment(value); }
    public void ProcessingInstruction(string target, string data) { TopLevelItem(); inner.ProcessingInstruction(target, data); }
    public void Item(IItem item) { TopLevelItem(); inner.Item(item); }
}
