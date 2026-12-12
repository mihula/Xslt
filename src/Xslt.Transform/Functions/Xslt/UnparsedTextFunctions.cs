using System.Text;
using Xslt.XPath.Functions;
using Xslt.XPath.Xdm;
using Xslt.XPath;

namespace Xslt.Transform.Functions.Defined;

internal static partial class XsltFunctionSet
{
    private static void RegisterUnparsedText(FunctionLibrary l)
    {
        l.RegisterFn("unparsed-text", 1, 2, static (c, a) =>
        {
            string? href = StringArg(a[0], "unparsed-text");
            if (href == null) return Seq.Empty;
            string? encoding = a.Length == 2 ? StringArg(a[1], "unparsed-text") : null;
            return XsString.Of(ReadUnparsedText(c, href, encoding, "unparsed-text"));
        });
        l.RegisterFn("unparsed-text-available", 1, 2, static (c, a) =>
        {
            string? href = StringArg(a[0], "unparsed-text-available");
            if (href == null) return XsBoolean.False;
            string? encoding = a.Length == 2 ? StringArg(a[1], "unparsed-text-available") : null;
            try { ReadUnparsedText(c, href, encoding, "unparsed-text-available"); return XsBoolean.True; }
            catch (XPathDynamicException e) when (SecurityErrorCodes.IsAvailabilityAnswer(e.ErrorCode)) { return XsBoolean.False; }   // only a refused access is "unavailable"; a limit, timeout or cancellation aborts
        });
    }

    /// <summary>
    /// Reads a text resource (F&amp;O 3.0 unparsed-text): FOUT1170 when the URI is invalid, has a fragment or cannot be read,
    /// FOUT1190 for an unknown encoding or undecodable or non-XML characters. Results are cached per run, so the function is
    /// deterministic. The transformation's <c>UnparsedTextResolver</c> supplies the text when set (it has chosen the encoding);
    /// otherwise <c>file:</c> URIs are read from disk.
    /// </summary>
    internal static string ReadUnparsedText(DynamicContext c, string href, string? encodingName, string fn)
    {
        var holder = Holder(c);
        string R(string message) => holder.Run.Access.Redact(message);   // Redact where the error is made, so that a caught error ($err:description) is clean too (no-op without RedactPaths)
        if (href.Contains('#')) throw new XPathDynamicException("FOUT1170", R($"{fn}: the URI '{href}' contains a fragment identifier"));
        string absolute = href;
        if (!Uri.TryCreate(href, UriKind.Absolute, out _))
        {
            if (c.Static.BaseUri is not { } baseUri) throw new XPathDynamicException("FOUT1170", R($"{fn}: the relative URI '{href}' has no base URI"));
            try { absolute = CallLibrary(c, "resolve-uri", XsString.Of(href), XsString.Of(baseUri)).FirstOrDefault()?.StringValue ?? href; }
            catch (XPathDynamicException) { throw new XPathDynamicException("FOUT1170", R($"{fn}: cannot resolve the URI '{href}'")); }
        }
        if (!Uri.TryCreate(absolute, UriKind.Absolute, out var uri)) throw new XPathDynamicException("FOUT1170", R($"{fn}: invalid URI '{href}'"));

        Encoding? encoding = null;
        if (encodingName != null)
        {
            try { encoding = Encoding.GetEncoding(encodingName.Trim(), EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback); }
            catch (ArgumentException) { throw new XPathDynamicException("FOUT1190", R($"{fn}: unsupported encoding '{encodingName}'")); }
        }

        var key = (uri.AbsoluteUri, fn == "json-doc" ? "\u0001json" : encodingName ?? "");   // json-doc keeps characters that are not valid in XML, so its texts are cached apart
        if (holder.UnparsedTextCache.TryGetValue(key, out var cached)) return cached;

        string text;
        try
        {
            if (holder.Run.Transformation.UnparsedTextResolver is { } resolver)
            {
                using var reader = resolver(uri);
                text = reader.ReadToEnd();
            }
            else if (uri.IsFile || uri.Scheme is "http" or "https")
            {
                using var stream = holder.Run.Access.Open(uri) ?? throw new XPathDynamicException("FOUT1170", R($"{fn}: cannot retrieve '{uri}'"));
                var bytes = new MemoryStream();
                stream.CopyTo(bytes);
                text = Decode(bytes.ToArray(), encoding);
            }
            else throw new XPathDynamicException("FOUT1170", R($"{fn}: cannot retrieve '{uri}' (only file, http and https URIs are supported without a resolver)"));
        }
        catch (XPathDynamicException) { throw; }
        catch (global::Xslt.XPath.Security.AccessDeniedException e) { throw new XPathDynamicException("XSEC0001", R($"{fn}: access denied: {e.Message}")); }
        catch (DecoderFallbackException) { throw new XPathDynamicException("FOUT1190", R($"{fn}: '{uri}' cannot be decoded")); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException)
        {
            throw new XPathDynamicException("FOUT1170", R($"{fn}: cannot read '{uri}': {e.Message}"));
        }

        if (text.Length > 0 && text[0] == '﻿') text = text[1..];
        if (fn != "json-doc" && !AllXmlChars(text)) throw new XPathDynamicException("FOUT1190", R($"{fn}: '{uri}' contains characters that are not valid in XML"));
        holder.UnparsedTextCache[key] = text;
        return text;
    }

    /// <summary>Decodes with the given encoding, or UTF-8 unless a UTF-16 or UTF-8 byte order mark says otherwise.</summary>
    private static string Decode(byte[] bytes, Encoding? encoding)
    {
        if (encoding == null)
        {
            if (bytes.Length >= 2 && bytes[0] == 0xFE && bytes[1] == 0xFF) encoding = new UnicodeEncoding(true, true, true);
            else if (bytes.Length >= 2 && bytes[0] == 0xFF && bytes[1] == 0xFE) encoding = new UnicodeEncoding(false, true, true);
            else encoding = new UTF8Encoding(false, true);
        }
        return encoding.GetString(bytes);
    }

    private static bool AllXmlChars(string s)
    {
        for (int i = 0; i < s.Length; i++)
        {
            char ch = s[i];
            if (ch is '\t' or '\n' or '\r' || (ch >= 0x20 && ch <= 0xD7FF) || (ch >= 0xE000 && ch <= 0xFFFD)) continue;
            if (char.IsHighSurrogate(ch) && i + 1 < s.Length && char.IsLowSurrogate(s[i + 1])) { i++; continue; }
            return false;
        }
        return true;
    }
}
