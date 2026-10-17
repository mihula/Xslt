using System.Globalization;
using System.Text;
using Xslt.XPath.Evaluation;
using Xslt.XPath.Security;
using Xslt.XPath.Xdm;

namespace Xslt.XPath.Functions.Json;

internal enum JKind { Null, Bool, Number, String, Array, Object }

/// <summary>A parsed JSON value. Numbers keep their lexical form; strings are already decoded (or partly kept escaped, see <see cref="Escaped"/>).</summary>
internal sealed class JNode
{
    public JKind Kind;
    public bool BoolValue;
    /// <summary>The lexical number or the string value.</summary>
    public string Text = "";
    /// <summary>The string still contains backslash escapes (escape=true).</summary>
    public bool Escaped;
    public List<JNode>? Items;
    public List<JMember>? Members;
}

internal readonly record struct JMember(string Key, bool KeyEscaped, JNode Value);

/// <summary>The options shared by <c>fn:parse-json</c>, <c>fn:json-doc</c> and <c>fn:json-to-xml</c>.</summary>
internal sealed class JsonOptions
{
    public bool Liberal;
    public bool Escape;
    public string Duplicates = "use-first";
    public XdmFunctionItem? Fallback;

    /// <summary>Reads the options map; <paramref name="allowedDuplicates"/> are the valid values of <c>duplicates</c> for the calling function.</summary>
    public static JsonOptions Read(ISequence options, string fn, string[] allowedDuplicates)
    {
        var o = new JsonOptions();
        if (options.Count == 0) return o;
        if (options.Count != 1 || options[0] is not XdmMap m)
            throw new XPathDynamicException("XPTY0004", $"{fn}: the options argument must be a map");
        if (OptionValue(m, "liberal") is { } lib) o.Liberal = Bool(lib, "liberal", fn);
        if (OptionValue(m, "escape") is { } esc) o.Escape = Bool(esc, "escape", fn);
        if (OptionValue(m, "duplicates") is { } dup)
        {
            string d = Str(dup, "duplicates", fn);
            if (Array.IndexOf(allowedDuplicates, d) < 0)
                throw new XPathDynamicException("FOJS0005", $"{fn}: invalid value '{d}' for the duplicates option");
            o.Duplicates = d;
        }
        if (OptionValue(m, "fallback") is { } fb)
        {
            if (fb.Count != 1 || fb[0] is not XdmFunctionItem f || f.Arity != 1)
                throw new XPathDynamicException("XPTY0004", $"{fn}: the fallback option must be a function item of arity 1");
            o.Fallback = f;
        }
        if (o.Escape && o.Fallback != null)
            throw new XPathDynamicException("FOJS0005", $"{fn}: the fallback option cannot be used with escape=true");
        return o;
    }

    private static ISequence? OptionValue(XdmMap m, string key) => m.TryGet(XsString.Of(key), out var v) ? v : null;

    private static IAtomicValue One(ISequence v, string opt, string fn)
    {
        var atoms = Atomics.AtomizeToSequence(v);
        if (atoms.Count != 1) throw new XPathDynamicException("XPTY0004", $"{fn}: the option '{opt}' must be a single value");
        return (IAtomicValue)atoms[0];
    }

    private static bool Bool(ISequence v, string opt, string fn)
    {
        var a = One(v, opt, fn);
        if (a is XsBoolean b) return b.Value;
        if (a is XsUntypedAtomic u)
        {
            switch (u.Value.Trim())
            {
                case "true" or "1": return true;
                case "false" or "0": return false;
            }
        }
        throw new XPathDynamicException("XPTY0004", $"{fn}: the option '{opt}' must be an xs:boolean");
    }

    private static string Str(ISequence v, string opt, string fn)
    {
        var a = One(v, opt, fn);
        if (a is XsString or XsUntypedAtomic or XsAnyUri) return a.StringValue;
        throw new XPathDynamicException("XPTY0004", $"{fn}: the option '{opt}' must be an xs:string");
    }
}

/// <summary>A strict RFC 7159 JSON parser with the string handling of F&amp;O 3.1 (escape and fallback options).</summary>
internal sealed class JsonParser
{
    private readonly string _s;
    private readonly JsonOptions _o;
    private readonly DynamicContext _ctx;
    private int _i;

    // SECREV2-4: the number of JSON values (each becomes an item or an element) is bounded by MaxNodes and a container's members by MaxSequenceLength; long.MaxValue without a policy.
    private readonly long _maxValues, _maxMembers;
    private long _values;

    private JsonParser(string text, JsonOptions o, DynamicContext ctx)
    {
        _s = text; _o = o; _ctx = ctx;
        _maxValues = LimitChecks.MaxNodes(ctx) ?? long.MaxValue;
        _maxMembers = LimitChecks.MaxSequence(ctx) ?? long.MaxValue;
    }

    public static JNode Parse(string text, JsonOptions o, DynamicContext ctx)
    {
        var p = new JsonParser(text, o, ctx);
        p.SkipWs();
        var v = p.Value(0);
        p.SkipWs();
        if (p._i < text.Length) throw p.Error("unexpected content after the JSON value");
        return v;
    }

    private XPathDynamicException Error(string msg) => new("FOJS0001", $"Invalid JSON at offset {_i}: {msg}");

    private void SkipWs()
    {
        while (_i < _s.Length && _s[_i] is ' ' or '\t' or '\n' or '\r') _i++;
    }

    private JNode Value(int depth)
    {
        if (depth > 2000) throw Error("nesting too deep");
        if (++_values > _maxValues) throw SecurityPolicyException.LimitExceeded($"The JSON text has more than {_maxValues} values (MaxNodes)");
        StackGuard.Check();   // SEC13 (SEC11-F5): 2000 levels do not fit a small thread stack; XSEC0002 instead of a stack overflow
        if (_i >= _s.Length) throw Error("unexpected end of input");
        char c = _s[_i];
        switch (c)
        {
            case '{': return ParseObject(depth);
            case '[': return ParseArray(depth);
            case '"':
                {
                    var (text, escaped) = ReadString();
                    return new JNode { Kind = JKind.String, Text = text, Escaped = escaped };
                }
            case 't': Literal("true"); return new JNode { Kind = JKind.Bool, BoolValue = true };
            case 'f': Literal("false"); return new JNode { Kind = JKind.Bool };
            case 'n': Literal("null"); return new JNode { Kind = JKind.Null };
            default:
                if (c == '-' || (c >= '0' && c <= '9')) return new JNode { Kind = JKind.Number, Text = ReadNumber() };
                throw Error($"unexpected character '{c}'");
        }
    }

    private void Literal(string word)
    {
        if (string.CompareOrdinal(_s, _i, word, 0, word.Length) != 0) throw Error($"expected '{word}'");
        _i += word.Length;
    }

    private string ReadNumber()
    {
        int start = _i;
        if (_s[_i] == '-') _i++;
        if (_i >= _s.Length) throw Error("incomplete number");
        if (_s[_i] == '0') _i++;
        else if (_s[_i] is >= '1' and <= '9') { while (_i < _s.Length && char.IsAsciiDigit(_s[_i])) _i++; }
        else throw Error("invalid number");
        if (_i < _s.Length && _s[_i] == '.')
        {
            _i++;
            int d = _i;
            while (_i < _s.Length && char.IsAsciiDigit(_s[_i])) _i++;
            if (_i == d) throw Error("invalid number: no digits after the decimal point");
        }
        if (_i < _s.Length && _s[_i] is 'e' or 'E')
        {
            _i++;
            if (_i < _s.Length && _s[_i] is '+' or '-') _i++;
            int d = _i;
            while (_i < _s.Length && char.IsAsciiDigit(_s[_i])) _i++;
            if (_i == d) throw Error("invalid number: no digits in the exponent");
        }
        return _s[start.._i];
    }

    private JNode ParseArray(int depth)
    {
        _i++;
        var n = new JNode { Kind = JKind.Array, Items = [] };
        SkipWs();
        if (_i < _s.Length && _s[_i] == ']') { _i++; return n; }
        while (true)
        {
            SkipWs();
            n.Items!.Add(Value(depth + 1));
            if (n.Items.Count > _maxMembers) LimitChecks.Sequence(n.Items.Count, _maxMembers);
            SkipWs();
            if (_i >= _s.Length) throw Error("unterminated array");
            if (_s[_i] == ',') { _i++; continue; }
            if (_s[_i] == ']') { _i++; return n; }
            throw Error($"unexpected character '{_s[_i]}' in an array");
        }
    }

    private JNode ParseObject(int depth)
    {
        _i++;
        var n = new JNode { Kind = JKind.Object, Members = [] };
        SkipWs();
        if (_i < _s.Length && _s[_i] == '}') { _i++; return n; }
        while (true)
        {
            SkipWs();
            if (_i >= _s.Length || _s[_i] != '"') throw Error("expected a string key");
            var (key, keyEscaped) = ReadString();
            SkipWs();
            if (_i >= _s.Length || _s[_i] != ':') throw Error("expected ':'");
            _i++;
            SkipWs();
            var v = Value(depth + 1);
            n.Members!.Add(new JMember(key, keyEscaped, v));
            if (n.Members.Count > _maxMembers) LimitChecks.Sequence(n.Members.Count, _maxMembers);
            SkipWs();
            if (_i >= _s.Length) throw Error("unterminated object");
            if (_s[_i] == ',') { _i++; continue; }
            if (_s[_i] == '}') { _i++; return n; }
            throw Error($"unexpected character '{_s[_i]}' in an object");
        }
    }

    private static bool IsXmlChar(int cp) =>
        cp is 0x9 or 0xA or 0xD || cp is >= 0x20 and <= 0xD7FF || cp is >= 0xE000 and <= 0xFFFD || cp is >= 0x10000 and <= 0x10FFFF;

    private (string Text, bool Escaped) ReadString()
    {
        _i++;   // opening quote
        var sb = new StringBuilder();
        bool escaped = false;
        while (true)
        {
            if (_i >= _s.Length) throw Error("unterminated string");
            char c = _s[_i];
            if (c == '"') { _i++; break; }
            if (c < 0x20) throw Error("a control character must be escaped in a string");
            if (c == '\\')
            {
                int start = _i;
                if (_i + 1 >= _s.Length) throw Error("unterminated escape sequence");
                char n = _s[_i + 1];
                int cp;
                switch (n)
                {
                    case '"': cp = '"'; _i += 2; break;
                    case '\\': cp = '\\'; _i += 2; break;
                    case '/': cp = '/'; _i += 2; break;
                    case 'b': cp = '\b'; _i += 2; break;
                    case 'f': cp = '\f'; _i += 2; break;
                    case 'n': cp = '\n'; _i += 2; break;
                    case 'r': cp = '\r'; _i += 2; break;
                    case 't': cp = '\t'; _i += 2; break;
                    case 'u':
                        cp = Hex4(_i + 2);
                        _i += 6;
                        if (cp is >= 0xD800 and <= 0xDBFF && _i + 5 < _s.Length + 0 && _s[_i] == '\\' && _s[_i + 1] == 'u' && TryHex4(_i + 2, out int lo) && lo is >= 0xDC00 and <= 0xDFFF)
                        {
                            cp = char.ConvertToUtf32((char)cp, (char)lo);
                            _i += 6;
                        }
                        break;
                    default: throw Error($"invalid escape sequence '\\{n}'");
                }
                AppendDecoded(sb, cp, _s[start.._i], ref escaped);
                continue;
            }
            int raw = c;
            int len = 1;
            if (char.IsHighSurrogate(c) && _i + 1 < _s.Length && char.IsLowSurrogate(_s[_i + 1])) { raw = char.ConvertToUtf32(c, _s[_i + 1]); len = 2; }
            if (IsXmlChar(raw) && !(_o.Escape && raw is >= 0x7F and <= 0x9F)) sb.Append(_s, _i, len);
            else AppendDecoded(sb, raw, _s.Substring(_i, len), ref escaped);
            _i += len;
        }
        return (sb.ToString(), escaped);
    }

    private int Hex4(int at)
    {
        if (!TryHex4(at, out int v)) throw Error("invalid \\u escape sequence");
        return v;
    }

    private bool TryHex4(int at, out int value)
    {
        value = 0;
        if (at + 4 > _s.Length) return false;
        for (int k = 0; k < 4; k++) if (!Uri.IsHexDigit(_s[at + k])) return false;
        value = int.Parse(_s.AsSpan(at, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        return true;
    }

    /// <summary>Appends the code point decoded from <paramref name="original"/> according to the escape and fallback options.</summary>
    private void AppendDecoded(StringBuilder sb, int cp, string original, ref bool escaped)
    {
        if (_o.Escape)
        {
            if (cp == '\\') { sb.Append("\\\\"); escaped = true; return; }
            if (!IsXmlChar(cp) || cp < 0x20 || cp is >= 0x7F and <= 0x9F)
            {
                escaped = true;
                switch (cp)
                {
                    case '\b': sb.Append("\\b"); return;
                    case '\f': sb.Append("\\f"); return;
                    case '\n': sb.Append("\\n"); return;
                    case '\r': sb.Append("\\r"); return;
                    case '\t': sb.Append("\\t"); return;
                }
                if (cp > 0xFFFF)
                {
                    string pair = char.ConvertFromUtf32(cp);
                    sb.Append("\\u").Append(((int)pair[0]).ToString("X4", CultureInfo.InvariantCulture)).Append("\\u").Append(((int)pair[1]).ToString("X4", CultureInfo.InvariantCulture));
                }
                else sb.Append("\\u").Append(cp.ToString("X4", CultureInfo.InvariantCulture));
                return;
            }
        }
        else if (!IsXmlChar(cp))
        {
            sb.Append(_o.Fallback != null ? CallFallback(original) : "�");
            return;
        }
        if (cp > 0xFFFF) sb.Append(char.ConvertFromUtf32(cp)); else sb.Append((char)cp);
    }

    private string CallFallback(string original)
    {
        var r = _o.Fallback!.Call([XsString.Of(original)], _ctx);
        var atoms = Atomics.AtomizeToSequence(r);
        if (atoms.Count != 1 || atoms[0] is not (XsString or XsUntypedAtomic or XsAnyUri))
            throw new XPathDynamicException("XPTY0004", "The fallback function must return a single xs:string");
        return atoms[0].StringValue;
    }
}
