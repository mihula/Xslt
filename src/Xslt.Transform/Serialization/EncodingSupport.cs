using System.Text;

namespace Xslt.Transform.Serialization;

/// <summary>Encoding names of the <c>encoding</c> serialization parameter: which are supported and which characters they can represent.</summary>
internal static class EncodingSupport
{
    private static readonly object Gate = new();
    private static bool _registered;

    private static void Register()
    {
        lock (Gate)
        {
            if (_registered) return;
            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
            _registered = true;
        }
    }

    private static Encoding? Find(string name)
    {
        Register();
        try { return Encoding.GetEncoding(name.Trim(), EncoderFallback.ExceptionFallback, DecoderFallback.ReplacementFallback); }
        catch (ArgumentException) { return null; }
    }

    public static bool IsSupported(string name) => Find(name) != null;

    /// <summary>A predicate telling whether a code point is representable in the encoding.</summary>
    public static Func<int, bool> Representable(string name)
    {
        var enc = Find(name);
        if (enc == null) return static _ => true;
        if (enc is UTF8Encoding or UnicodeEncoding or UTF32Encoding) return static cp => cp is < 0xD800 or > 0xDFFF;
        var cache = new Dictionary<int, bool>();
        return cp =>
        {
            if (cp < 0x80) return true;
            if (cache.TryGetValue(cp, out var r)) return r;
            try { enc.GetByteCount(char.ConvertFromUtf32(cp)); r = true; }
            catch (EncoderFallbackException) { r = false; }
            catch (ArgumentException) { r = false; }
            return cache[cp] = r;
        };
    }
}
