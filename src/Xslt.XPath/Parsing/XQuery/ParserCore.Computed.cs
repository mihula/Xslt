using Xslt.XPath.Ast;
using Xslt.XPath.Xdm;

namespace Xslt.XPath.Parsing;

// Computed constructors (package XQ3): element, attribute, document, text, comment, processing-instruction and namespace constructors.
internal sealed partial class ParserCore
{
    private static ComputedKind? ComputedKeyword(ReadOnlySpan<char> kw) => kw switch
    {
        "element" => ComputedKind.Element,
        "attribute" => ComputedKind.Attribute,
        "document" => ComputedKind.Document,
        "text" => ComputedKind.Text,
        "comment" => ComputedKind.Comment,
        "processing-instruction" => ComputedKind.ProcessingInstruction,
        "namespace" => ComputedKind.Namespace,
        _ => null,
    };

    /// <summary>
    /// True when the current token starts a computed constructor: a constructor keyword followed by <c>{</c>, or (element, attribute,
    /// processing-instruction, namespace) by a name and <c>{</c>. Consumes nothing. Called by <c>ParseStep</c> so that the keyword is not taken for a name test.
    /// </summary>
    private bool LooksLikeComputedConstructor()
    {
        if (_cur.Kind != TokenKind.Name || ComputedKeyword(NameSpan()) is not { } kind) return false;
        var look = _lex;
        var t1 = look.Next();
        if (t1.Kind == TokenKind.LBrace) return true;
        if (t1.Kind == TokenKind.Name && kind is ComputedKind.Element or ComputedKind.Attribute or ComputedKind.ProcessingInstruction or ComputedKind.Namespace)
            return look.Next().Kind == TokenKind.LBrace;
        return false;
    }

    private bool TryParseComputedConstructor(out Expr expr)
    {
        expr = null!;
        if (!LooksLikeComputedConstructor()) return false;
        var kind = ComputedKeyword(NameSpan())!.Value;
        Advance();
        QName? name = null;
        Expr? nameExpr = null;
        StaticNamespaces? scope = null;
        if (kind is ComputedKind.Element or ComputedKind.Attribute or ComputedKind.ProcessingInstruction or ComputedKind.Namespace)
        {
            if (_cur.Kind == TokenKind.Name)
            {
                string text = Text(_cur);
                if (kind == ComputedKind.Element || kind == ComputedKind.Attribute)
                    name = text.StartsWith("Q{", StringComparison.Ordinal) && text.Contains('&')
                        ? ResolveBracedWithReferences(text, _cur.Start)
                        : Resolve(text, kind == ComputedKind.Element ? _ns.DefaultElementNamespace : "", _cur.Start);
                else
                {
                    if (text.Contains(':') || text.StartsWith("Q{", StringComparison.Ordinal)) throw Fail($"'{text}' is not an NCName", _cur.Start);
                    name = new QName("", text);
                }
                Advance();
            }
            else
            {
                Expect(TokenKind.LBrace, "'{'");
                nameExpr = ParseExpr();
                Expect(TokenKind.RBrace, "'}'");
                scope = _ns.Clone();
            }
        }
        Expect(TokenKind.LBrace, "'{'");
        Expr? content = _cur.Kind == TokenKind.RBrace ? null : ParseExpr();
        Expect(TokenKind.RBrace, "'}'");
        expr = new ComputedConstructor(kind, name, nameExpr, content, scope, kind == ComputedKind.Element ? SnapshotDirScope() : null);
        return true;
    }

    private static readonly System.Text.RegularExpressions.Regex CharRef =
        new("&(#x[0-9a-fA-F]+|#[0-9]+|lt|gt|amp|quot|apos);", System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    /// <summary><c>Q{uri}local</c> whose URI holds predefined entity or character references: they are decoded, then the whitespace is normalized.</summary>
    private static QName ResolveBracedWithReferences(string text, int pos)
    {
        int close = text.IndexOf('}');
        string uri = CharRef.Replace(text[2..close], m =>
        {
            string v = m.Groups[1].Value;
            return v switch
            {
                "lt" => "<",
                "gt" => ">",
                "amp" => "&",
                "quot" => "\"",
                "apos" => "'",
                _ when v[1] == 'x' => char.ConvertFromUtf32(Convert.ToInt32(v[2..], 16)),
                _ => char.ConvertFromUtf32(int.Parse(v[1..], System.Globalization.CultureInfo.InvariantCulture)),
            };
        });
        uri = string.Join(' ', uri.Split([' ', '\t', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries));
        if (uri == "http://www.w3.org/2000/xmlns/") throw new XPathStaticException("XQST0070", "The namespace URI http://www.w3.org/2000/xmlns/ cannot be used in an EQName", pos);
        return new QName(uri, text[(close + 1)..]);
    }
}
