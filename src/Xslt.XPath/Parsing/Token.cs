namespace Xslt.XPath.Parsing;

internal enum TokenKind : byte
{
    Eof, Integer, Decimal, Double, String,
    /// <summary>NCName or QName (keywords are plain names; the parser disambiguates).</summary>
    Name,
    /// <summary>prefix:*</summary>
    NameColonStar,
    /// <summary>*:local</summary>
    StarColonName,
    Star, LParen, RParen, LBracket, RBracket, Comma, Dot, DotDot, At,
    Slash, SlashSlash, Pipe, Plus, Minus, Eq, Ne, Lt, Le, Gt, Ge, ShiftLt, ShiftGt,
    ColonColon, Dollar, Question,
    /// <summary>|| (XPath 3.0 string concatenation; only the parser's language features decide whether it is accepted).</summary>
    DoublePipe,
    /// <summary>! not followed by = (XPath 3.0 simple map operator).</summary>
    Bang,
}

/// <summary>Lexical token: kind plus a span into the source. Text is materialized lazily by the consumer.</summary>
internal readonly record struct Token(TokenKind Kind, int Start, int Length);
