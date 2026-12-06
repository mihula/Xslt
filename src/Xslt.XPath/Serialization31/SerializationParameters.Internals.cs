using System.Globalization;
using System.Text;
using Xslt.XPath.Xdm;

namespace Xslt.XPath.Serialization31;

/// <summary>Which code points an output encoding can represent (the serializer escapes the others).</summary>
internal static class EncodingSupport
{
    /// <summary>Marker returned for an unknown encoding name.</summary>
    public static readonly Func<int, bool> Unsupported = static _ => false;
    private static readonly Func<int, bool> All = static _ => true;
    private static bool _registered;

    /// <summary>The predicate for the encoding, null when every character is representable, <see cref="Unsupported"/> for an unknown name.</summary>
    public static Func<int, bool>? CanEncode(string name)
    {
        switch (name.Trim().ToLowerInvariant())
        {
            case "utf-8" or "utf8" or "utf-16" or "utf-16le" or "utf-16be" or "utf-32" or "utf-32le" or "utf-32be" or "utf-16 ": return null;
            case "us-ascii" or "ascii": return static cp => cp < 0x80;
            case "iso-8859-1" or "latin1" or "iso_8859-1": return static cp => cp < 0x100;
        }
        if (!_registered)
        {
            try { System.Text.Encoding.RegisterProvider(CodePagesEncodingProvider.Instance); } catch (Exception) { /* optional */ }
            _registered = true;
        }
        try
        {
            var enc = System.Text.Encoding.GetEncoding(name, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback);
            return cp =>
            {
                try { enc.GetBytes(char.ConvertFromUtf32(cp)); return true; }
                catch (Exception) { return false; }
            };
        }
        catch (ArgumentException) { return Unsupported; }
    }
}
