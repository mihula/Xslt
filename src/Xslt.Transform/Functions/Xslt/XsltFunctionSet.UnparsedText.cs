using System.Xml;
using Xslt.XPath;
using Xslt.XPath.Functions;
using Xslt.XPath.Xdm;

namespace Xslt.Transform.Functions.Defined;

/// <summary>S8d: XSLT 3.0 functions that complete the unparsed-text family and stream availability.</summary>
internal static partial class XsltFunctionSet
{
    internal static void RegisterUnparsedTextLines(FunctionLibrary l)
    {
        l.RegisterFn("unparsed-text-lines", 1, 2, static (c, a) =>
        {
            string? href = StringArg(a[0], "unparsed-text-lines");
            if (href == null) return Seq.Empty;
            string? encoding = a.Length == 2 ? StringArg(a[1], "unparsed-text-lines") : null;
            return SplitTextLines(ReadUnparsedText(c, href, encoding, "unparsed-text-lines"));
        });
        l.RegisterFn("stream-available", 1, 1, static (c, a) => StreamAvailable(c, a[0]));
        RegisterUnparsedEntities30(l);
    }

    /// <summary>Lines are separated by LF, CR or CRLF; a final line terminator does not start another (empty) line.</summary>
    private static ISequence SplitTextLines(string text)
    {
        var b = new Seq.Builder();
        int start = 0;
        for (int i = 0; i < text.Length; i++)
        {
            char ch = text[i];
            if (ch != '\n' && ch != '\r') continue;
            b.Add(XsString.Of(text[start..i]));
            if (ch == '\r' && i + 1 < text.Length && text[i + 1] == '\n') i++;
            start = i + 1;
        }
        if (start < text.Length) b.Add(XsString.Of(text[start..]));
        return b.ToSequence();
    }

    /// <summary>
    /// stream-available(uri): true when a resource can be opened and starts as XML far enough to reach its first element
    /// (this processor does not stream, so the question is only whether a streamed read could begin).
    /// </summary>
    private static ISequence StreamAvailable(DynamicContext c, ISequence arg)
    {
        string? href = StringArg(arg, "stream-available");
        if (href == null) return XsBoolean.False;
        string absolute = href;
        if (!Uri.TryCreate(href, UriKind.Absolute, out _))
        {
            if (c.Static.BaseUri is not { } baseUri) return XsBoolean.False;
            absolute = BaseUris.TryResolve(baseUri, href) ?? href;
        }
        if (!Uri.TryCreate(absolute, UriKind.Absolute, out var uri)) return XsBoolean.False;
        try
        {
            var access = Holder(c).Run.Access;
            using var stream = access.Open(uri);
            if (stream == null) return XsBoolean.False;
            var settings = access.ReaderSettings();   // DTD policy and entity limit of the transformation
            var budget = Holder(c).Run.Budget;   // The scan up to the first element polls the budget of the run (a document that starts with millions of comments)
            using var reader = global::Xslt.XPath.Security.PollingXmlReader.Wrap(XmlReader.Create(global::Xslt.XPath.Security.PollingStream.Wrap(stream, budget), settings, uri.AbsoluteUri), budget);
            while (reader.Read())
                if (reader.NodeType == XmlNodeType.Element) return XsBoolean.True;
            return XsBoolean.False;
        }
        catch (Exception e) when (e is XmlException or IOException or UnauthorizedAccessException or global::Xslt.XPath.Security.AccessDeniedException or NotSupportedException or ArgumentException)
        {
            if (global::Xslt.XPath.Security.AccessDenial.FindAbort(e) is { } abort) throw abort;   // only a refused access answers false; a limit, timeout or cancellation the reader wrapped aborts
            return XsBoolean.False;
        }
    }
}
