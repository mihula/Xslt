namespace Xslt.XPath.Functions.Formatting;

/// <summary>Alphabetic numbering sequences of other scripts (bijective numbering over a fixed alphabet).</summary>
internal sealed class Alphabets
{
    private static readonly Dictionary<int, Alphabets> ByFirstLetter = Build();

    private readonly int[] _letters;

    private Alphabets(int[] letters) { _letters = letters; }

    private static Dictionary<int, Alphabets> Build()
    {
        // Greek: the 25 consecutive letters alpha to omega (including final sigma), used for letter-value alphabetic and traditional
        // alike (traditional Greek numeral signs are not provided, which the specification allows for unsupported sequences).
        var greek = new Alphabets(Enumerable.Range(0x03B1, 25).ToArray());
        // Uppercase Greek: alpha to omega without the unassigned code point 0x03A2 (24 letters, no final sigma).
        var greekUpper = new Alphabets(Enumerable.Range(0x0391, 25).Where(c => c != 0x03A2).ToArray());
        return new Dictionary<int, Alphabets> { [0x03B1] = greek, [0x0391] = greekUpper };
    }

    public static Alphabets? Find(int firstLetter, string? letterValue) => ByFirstLetter.GetValueOrDefault(firstLetter);

    /// <summary>Formats n (at least 1) in bijective numbering; 0 and other out-of-range values use the fallback.</summary>
    public string Format(long n, string fallback)
    {
        if (n < 1) return fallback;
        var parts = new List<string>();
        int radix = _letters.Length;
        while (n > 0)
        {
            n--;
            parts.Insert(0, char.ConvertFromUtf32(_letters[(int)(n % radix)]));
            n /= radix;
        }
        return string.Concat(parts);
    }
}
