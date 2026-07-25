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
    /// <summary>{ and } (inline function bodies; only the parser's language features decide whether they are accepted).</summary>
    LBrace, RBrace,
    /// <summary># (named function references).</summary>
    Hash,
    /// <summary>:= (let bindings).</summary>
    ColonEq,
    /// <summary>: (map constructor entries; only the parser's language features decide whether it is accepted).</summary>
    Colon,
    /// <summary>=> (arrow operator).</summary>
    Arrow,
    /// <summary>Q{uri}* (wildcard in a braced namespace).</summary>
    BracedUriStar,
    /// <summary>; and % (XQuery prolog separator and annotation marker; only lexed when the lexer is created for a prolog-capable level).</summary>
    Semicolon, Percent,
    /// <summary>XQuery <c>``[</c> (start of a string constructor; only produced when the lexer has the XQuery lexical states).</summary>
    StringConstructorStart,
}

/// <summary>Lexical token: kind plus a span into the source. Text is materialized lazily by the consumer.</summary>
internal readonly record struct Token(TokenKind Kind, int Start, int Length);
