using Xslt.XPath.Parsing;

namespace Xslt.XPath.Tests.Parsing;

public class XPathLexerTests
{
    private static List<(TokenKind Kind, string Text)> Lex(string s)
    {
        var lx = new XPathLexer(s);
        var list = new List<(TokenKind, string)>();
        while (true)
        {
            var t = lx.Next();
            if (t.Kind == TokenKind.Eof) return list;
            list.Add((t.Kind, s.Substring(t.Start, t.Length)));
        }
    }

    [Fact]
    public void Operators_and_punctuation()
    {
        var kinds = Lex("// / :: .. . @ $ | != <= >= << >> ( ) [ ] , ? + - = < >").Select(t => t.Kind).ToArray();
        Assert.Equal(new[]
        {
            TokenKind.SlashSlash, TokenKind.Slash, TokenKind.ColonColon, TokenKind.DotDot, TokenKind.Dot, TokenKind.At,
            TokenKind.Dollar, TokenKind.Pipe, TokenKind.Ne, TokenKind.Le, TokenKind.Ge, TokenKind.ShiftLt, TokenKind.ShiftGt,
            TokenKind.LParen, TokenKind.RParen, TokenKind.LBracket, TokenKind.RBracket, TokenKind.Comma, TokenKind.Question,
            TokenKind.Plus, TokenKind.Minus, TokenKind.Eq, TokenKind.Lt, TokenKind.Gt,
        }, kinds);
    }

    [Fact]
    public void Qname_and_wildcards()
    {
        var t = Lex("a:b p:* *:l * a");
        Assert.Equal(TokenKind.Name, t[0].Kind);
        Assert.Equal("a:b", t[0].Text);
        Assert.Equal(TokenKind.NameColonStar, t[1].Kind);
        Assert.Equal(TokenKind.StarColonName, t[2].Kind);
        Assert.Equal("*:l", t[2].Text);
        Assert.Equal(TokenKind.Star, t[3].Kind);
    }

    [Fact]
    public void Axis_separator_not_part_of_name()
    {
        var t = Lex("child::a");
        Assert.Equal("child", t[0].Text);
        Assert.Equal(TokenKind.ColonColon, t[1].Kind);
    }

    [Fact]
    public void Numbers()
    {
        var t = Lex("1 1.5 .5 1e3 1.5E-2 1.");
        Assert.Equal(new[] { TokenKind.Integer, TokenKind.Decimal, TokenKind.Decimal, TokenKind.Double, TokenKind.Double, TokenKind.Decimal },
            t.Select(x => x.Kind).ToArray());
    }

    [Fact]
    public void Number_before_dotdot()
    {
        var t = Lex("1..");
        Assert.Equal(TokenKind.Integer, t[0].Kind);
        Assert.Equal(TokenKind.DotDot, t[1].Kind);
    }

    [Fact]
    public void Strings_keep_raw_span_and_unescape()
    {
        var s = "'a''b'";
        var lx = new XPathLexer(s);
        var t = lx.Next();
        Assert.Equal(TokenKind.String, t.Kind);
        Assert.Equal(s.Length, t.Length);
        Assert.Equal("a'b", XPathLexer.UnescapeString(s, t));
    }

    [Fact]
    public void Nested_comments_skipped_and_Eof()
    {
        Assert.Empty(Lex("(: a (: b :) c :)"));
    }

    [Fact]
    public void Unknown_character_throws()
    {
        var e = Assert.Throws<XPathStaticException>(() => Lex("a # b"));
        Assert.Equal("XPST0003", e.ErrorCode);
        Assert.Equal(2, e.Position);
    }
}
