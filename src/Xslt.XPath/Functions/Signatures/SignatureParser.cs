using Xslt.XPath.Ast;
using Xslt.XPath.Xdm;

namespace Xslt.XPath.Functions.Signatures;

/// <summary>
/// Parser for the compact signature notation of <see cref="SignatureData"/>: <c>name: T1, T2 -&gt; R</c> with the parameters from the first
/// <c>[</c> on optional (one signature per arity), and for the sequence types themselves (<c>xs:string?</c>, <c>item()*</c>, <c>node()</c>,
/// <c>function(item()) as xs:boolean</c>, <c>map(xs:string, item())</c>, <c>array(*)</c>, <c>element(fn:analyze-string-result)</c>).
/// </summary>
internal static class SignatureParser
{
    public const string Fn = "http://www.w3.org/2005/xpath-functions";
    public const string Xs = "http://www.w3.org/2001/XMLSchema";
    public const string Map = "http://www.w3.org/2005/xpath-functions/map";
    public const string Array = "http://www.w3.org/2005/xpath-functions/array";
    public const string Math = "http://www.w3.org/2005/xpath-functions/math";

    /// <summary>Resolves the prefixes <c>fn xs map array math</c>; no prefix means <c>fn</c>.</summary>
    public static QName Name(string qname)
    {
        int i = qname.IndexOf(':');
        if (i < 0) return new QName(Fn, qname);
        string local = qname[(i + 1)..];
        return qname[..i] switch
        {
            "fn" => new QName(Fn, local),
            "xs" => new QName(Xs, local),
            "map" => new QName(Map, local),
            "array" => new QName(Array, local),
            "math" => new QName(Math, local),
            var p => throw new FormatException($"unknown prefix {p} in signature name {qname}"),
        };
    }

    /// <summary>Parses one sequence type (with occurrence indicator, none meaning exactly one).</summary>
    public static SequenceType Type(string text)
    {
        var p = new Reader(text);
        var t = p.ParseType();
        p.SkipSpace();
        if (!p.AtEnd) throw new FormatException($"unexpected text in sequence type '{text}'");
        return t;
    }

    /// <summary>Parses <c>P1, P2, [P3] -&gt; R</c> and returns the signatures for every arity it denotes (arity, signature).</summary>
    public static IEnumerable<(int Arity, FunctionSignature Signature)> Signatures(string spec)
    {
        int arrow = spec.LastIndexOf("->", StringComparison.Ordinal);
        if (arrow < 0) throw new FormatException($"missing -> in signature '{spec}'");
        var ret = Type(spec[(arrow + 2)..].Trim());
        string head = spec[..arrow].Trim();
        int firstOptional = head.IndexOf('[');
        string required = firstOptional < 0 ? head : head[..firstOptional];
        string optional = firstOptional < 0 ? "" : head[(firstOptional + 1)..head.LastIndexOf(']')];
        var req = SplitTypes(required);
        var opt = SplitTypes(optional);
        for (int n = 0; n <= opt.Count; n++)
        {
            var ps = new List<SequenceType>(req);
            ps.AddRange(opt.Take(n));
            yield return (ps.Count, new FunctionSignature([.. ps], ret));
        }
    }

    /// <summary>Splits a comma separated list of types at top-level commas (not inside parentheses) and drops empty entries and bracket characters.</summary>
    private static List<SequenceType> SplitTypes(string s)
    {
        var parts = new List<SequenceType>();
        int depth = 0, start = 0;
        for (int i = 0; i <= s.Length; i++)
        {
            char c = i < s.Length ? s[i] : ',';
            if (c == '(') depth++;
            else if (c == ')') depth--;
            else if (c == ',' && depth == 0)
            {
                string piece = s[start..i].Trim().Trim('[', ']').Trim();
                if (piece.Length > 0) parts.Add(Type(piece));
                start = i + 1;
            }
        }
        return parts;
    }

    private sealed class Reader(string s)
    {
        private int _i;
        public bool AtEnd => _i >= s.Length;
        public void SkipSpace() { while (_i < s.Length && s[_i] == ' ') _i++; }

        private bool Eat(string lit)
        {
            SkipSpace();
            if (string.CompareOrdinal(s, _i, lit, 0, lit.Length) != 0) return false;
            _i += lit.Length;
            return true;
        }

        private void Expect(string lit)
        {
            if (!Eat(lit)) throw new FormatException($"expected '{lit}' at {_i} in '{s}'");
        }

        private string Ident()
        {
            SkipSpace();
            int st = _i;
            while (_i < s.Length && (char.IsLetterOrDigit(s[_i]) || s[_i] is '-' or ':' or '_' or '.')) _i++;
            if (st == _i) throw new FormatException($"identifier expected at {st} in '{s}'");
            return s[st.._i];
        }

        public SequenceType ParseType()
        {
            var (item, empty) = ParseItem();
            if (empty) return item with { IsEmptySequence = true };
            char occ = ' ';
            if (_i < s.Length && s[_i] is '?' or '*' or '+') occ = s[_i++];
            return item with { Occurrence = occ };
        }

        private (SequenceType Type, bool Empty) ParseItem()
        {
            string id = Ident();
            switch (id)
            {
                case "empty-sequence":
                    Expect("("); Expect(")");
                    return (new SequenceType(null, null, '*', IsEmptySequence: true), true);
                case "item":
                    Expect("("); Expect(")");
                    return (new SequenceType(null, null, ' ', IsAnyItem: true), false);
                case "node": return (Kind(NodeTestKind.AnyNode), false);
                case "text": return (Kind(NodeTestKind.Text), false);
                case "comment": return (Kind(NodeTestKind.Comment), false);
                case "processing-instruction": return (Kind(NodeTestKind.PI), false);
                case "namespace-node": return (Kind(NodeTestKind.NamespaceNode), false);
                case "document-node": return (DocumentNode(), false);
                case "element": return (NamedKind(NodeTestKind.Element), false);
                case "attribute": return (NamedKind(NodeTestKind.Attribute), false);
                case "function": return (FunctionType(), false);
                case "map": return (MapType(), false);
                case "array": return (ArrayType(), false);
            }
            if (id.StartsWith("xs:", StringComparison.Ordinal)) return (new SequenceType(Name(id), null, ' '), false);
            throw new FormatException($"unknown item type '{id}' in '{s}'");
        }

        private SequenceType Kind(NodeTestKind k)
        {
            Expect("("); Expect(")");
            return new SequenceType(null, k, ' ');
        }

        private SequenceType NamedKind(NodeTestKind k)
        {
            Expect("(");
            if (Eat(")")) return new SequenceType(null, k, ' ');
            if (Eat("*")) { Expect(")"); return new SequenceType(null, k, ' '); }
            var name = Name(Ident());
            Expect(")");
            return new SequenceType(null, k, ' ', KindNodeTest: new NodeTest(k, name));
        }

        private SequenceType DocumentNode()
        {
            Expect("(");
            if (Eat(")")) return new SequenceType(null, NodeTestKind.Document, ' ');
            Eat("element");
            Expect("("); Expect("*"); Expect(")"); Expect(")");
            return new SequenceType(null, NodeTestKind.Document, ' ',
                KindNodeTest: new NodeTest(NodeTestKind.Document, Content: [new NodeTest(NodeTestKind.Element)]));
        }

        private SequenceType FunctionType()
        {
            Expect("(");
            if (Eat("*")) { Expect(")"); return new SequenceType(null, null, ' ', Function: new FunctionTypeSpec(null, null)); }
            var ps = new List<SequenceType>();
            if (!Eat(")"))
            {
                do ps.Add(ParseType()); while (Eat(","));
                Expect(")");
            }
            Expect("as");
            var ret = ParseType();
            return new SequenceType(null, null, ' ', Function: new FunctionTypeSpec([.. ps], ret));
        }

        private SequenceType MapType()
        {
            Expect("(");
            if (Eat("*")) { Expect(")"); return new SequenceType(null, null, ' ', Map: new MapTypeSpec(null, null)); }
            var k = ParseType();
            Expect(",");
            var v = ParseType();
            Expect(")");
            return new SequenceType(null, null, ' ', Map: new MapTypeSpec(k, v));
        }

        private SequenceType ArrayType()
        {
            Expect("(");
            if (Eat("*")) { Expect(")"); return new SequenceType(null, null, ' ', Array: new ArrayTypeSpec(null)); }
            var m = ParseType();
            Expect(")");
            return new SequenceType(null, null, ' ', Array: new ArrayTypeSpec(m));
        }
    }
}
