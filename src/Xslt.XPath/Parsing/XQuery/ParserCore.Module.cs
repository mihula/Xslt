using System.Globalization;
using System.Text;
using Xslt.XPath.Ast;
using Xslt.XPath.Evaluation;
using Xslt.XPath.Xdm;

namespace Xslt.XPath.Parsing;

// Package XQ1: modules and the prolog. The prolog grammar (XQuery 3.1 section 4):
//   Module       ::= VersionDecl? (LibraryModule | MainModule)
//   Prolog       ::= ((DefaultNamespaceDecl | Setter | NamespaceDecl | Import) ";")* ((ContextItemDecl | AnnotatedDecl | OptionDecl) ";")*
// Namespace declarations bind prefixes in the parse-time StaticNamespaces (they precede every variable and function declaration, so
// the bodies parsed afterwards see them); the other declarations are returned in order in ModuleAst.Declarations and applied to the
// static context by Xslt.XQuery (QueryModule). Duplicate and misplaced declarations are reported here (XQST00xx).
internal sealed partial class ParserCore
{
    private const string XmlNamespace = "http://www.w3.org/XML/1998/namespace";
    private const string XmlnsNamespace = "http://www.w3.org/2000/xmlns/";
    private const string XQueryAnnotationNamespace = "http://www.w3.org/2012/xquery";

    // All prolog bookkeeping lives in one object created on first use: the XPath and XSLT default paths never allocate it (quick benchmark gate).
    private sealed class PrologState
    {
        public XQueryStaticSettings Settings = XQueryStaticSettings.Default;
        public readonly HashSet<string> DeclaredPrefixes = new(StringComparer.Ordinal), SeenOnce = new(StringComparer.Ordinal), ImportedModules = new(StringComparer.Ordinal);
        public readonly HashSet<QName> DeclaredVariables = [], DecimalFormats = [];
        public readonly HashSet<(QName, int)> DeclaredFunctions = [];
        public bool UnnamedDecimalFormat;
        public int DirDepth;
        public Dictionary<string, string>? DirScope;
        public NamespaceDecl[]? DirSnapshot;
    }

    private PrologState? _prologState;
    private PrologState Prolog => _prologState ??= new();

    private XQueryStaticSettings _settings
    {
        get => _prologState?.Settings ?? XQueryStaticSettings.Default;
        set => Prolog.Settings = value;
    }

    /// <summary>The prolog settings seen so far (boundary-space for direct constructors is applied from here at parse time by package XQ5).</summary>
    internal XQueryStaticSettings Settings => _settings;

    private HashSet<string> _declaredPrefixes => Prolog.DeclaredPrefixes;
    private HashSet<string> _seenOnce => Prolog.SeenOnce;
    private HashSet<QName> _declaredVariables => Prolog.DeclaredVariables;
    private HashSet<(QName, int)> _declaredFunctions => Prolog.DeclaredFunctions;
    private HashSet<string> _importedModules => Prolog.ImportedModules;
    private HashSet<QName> _decimalFormats => Prolog.DecimalFormats;
    private bool _unnamedDecimalFormat { get => _prologState?.UnnamedDecimalFormat ?? false; set => Prolog.UnnamedDecimalFormat = value; }

    /// <summary>Parses a main module (prolog and body) or a library module.</summary>
    public ModuleAst ParseModule()
    {
        string? version = null, encoding = null;
        if (IsKw("xquery") && (TokIsKw(Peek(), "version") || TokIsKw(Peek(), "encoding")))
        {
            Advance();
            if (IsKw("version"))
            {
                int vpos = _cur.Start;
                Advance();
                version = StringLit();
                if (version is not ("1.0" or "3.0" or "3.1"))
                    throw new XPathStaticException("XQST0031", $"XQuery version '{version}' is not supported", vpos);
                if (IsKw("encoding")) { Advance(); encoding = EncodingName(); }
            }
            else
            {
                Advance(); // encoding
                encoding = EncodingName();
            }
            ExpectSemicolon();
        }

        string? modulePrefix = null, moduleNamespace = null;
        if (IsKw("module") && TokIsKw(Peek(), "namespace"))
        {
            Advance(); Advance();
            int ppos = _cur.Start;
            modulePrefix = NCNameToken("a namespace prefix");
            Expect(TokenKind.Eq, "'='");
            int upos = _cur.Start;
            moduleNamespace = UriLiteral();
            if (moduleNamespace.Length == 0) throw new XPathStaticException("XQST0088", "The target namespace of a library module must not be the empty string", upos);
            BindPrefix(modulePrefix, moduleNamespace, ppos);
            // The module declaration is not a prolog declaration: the prolog may bind the same prefix again (XQuery 3.0 allows import module namespace foo for the module's own namespace).
            _declaredPrefixes.Remove(modulePrefix);
            ExpectSemicolon();
        }

        var decls = ParseProlog();
        Expr? body = null;
        if (moduleNamespace == null) body = ParseExpr();
        if (_cur.Kind != TokenKind.Eof) throw Fail($"unexpected {Describe(_cur)}", _cur.Start);
        return new ModuleAst(version, encoding, modulePrefix, moduleNamespace, decls.ToArray(), body);
    }

    // ---------------------------------------------------------------- helpers

    private bool TokIsKw(Token t, string kw) => t.Kind == TokenKind.Name && t.Length == kw.Length && _src.AsSpan(t.Start, t.Length).SequenceEqual(kw);

    private Token PeekAt(int n)
    {
        var copy = _lex;
        Token t = default;
        for (int i = 0; i < n; i++) t = copy.Next();
        return t;
    }

    private void ExpectSemicolon() => Expect(TokenKind.Semicolon, "';'");

    private string NCNameToken(string what)
    {
        if (_cur.Kind != TokenKind.Name || Text(_cur).Contains(':') || Text(_cur).StartsWith("Q{", StringComparison.Ordinal))
            throw Fail($"expected {what} but found {Describe(_cur)}", _cur.Start);
        var s = Text(_cur);
        Advance();
        return s;
    }

    /// <summary>The value of a string literal token (the current one), which is consumed.</summary>
    private string StringLit()
    {
        if (_cur.Kind != TokenKind.String) throw Fail($"expected a string literal but found {Describe(_cur)}", _cur.Start);
        var s = StringLiteralValue(_cur);
        Advance();
        return s;
    }

    /// <summary>A URI literal: a string literal with xs:anyURI whitespace handling (leading and trailing whitespace removed, inner runs collapsed).</summary>
    private string UriLiteral()
    {
        int pos = _cur.Start;
        var s = StringLit();
        if (s.AsSpan().IndexOfAny(" \t\r\n") >= 0) s = string.Join(' ', s.Split([' ', '\t', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries));
        for (int i = s.IndexOf('%'); i >= 0; i = s.IndexOf('%', i + 1))
            if (i + 2 >= s.Length || !char.IsAsciiHexDigit(s[i + 1]) || !char.IsAsciiHexDigit(s[i + 2]))
                throw new XPathStaticException("XQST0046", $"'{s}' is not a valid URI (bad percent escape)", pos);
        return s;
    }

    /// <summary>Annotations in front of a function test (<c>%private function(*)</c>): validated like declaration annotations, then ignored.</summary>
    private void SkipTypeAnnotations()
    {
        while (_cur.Kind == TokenKind.Percent) ParseAnnotation();
        if (!(IsKw("function") && Peek().Kind == TokenKind.LParen)) throw Fail($"expected a function test after the annotations but found {Describe(_cur)}", _cur.Start);
    }

    private string EncodingName()
    {
        int pos = _cur.Start;
        var s = StringLit();
        if (s.Length == 0 || !char.IsAsciiLetter(s[0]) || !s.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '_' or '-'))
            throw new XPathStaticException("XQST0087", $"'{s}' is not a valid encoding name", pos);
        return s;
    }

    // StringLiteralValue (string literals with entity and character references) lives in ParserCore.Misc.cs.

    /// <summary>Resolves entity and character references at the XQuery level (string literals and the URI of a braced name); other levels keep the text.</summary>
    private string ResolveReferences(string s, int pos)
    {
        if (!Has(LanguageFeatures.XQueryLexical) || s.IndexOf('&') < 0) return s;
        var t = new Token(TokenKind.String, pos, 0);
        var sb = new StringBuilder(s.Length);
        for (int i = 0; i < s.Length; i++)
        {
            char c = s[i];
            if (c != '&') { sb.Append(c); continue; }
            int semi = s.IndexOf(';', i + 1);
            if (semi < 0) throw Fail("an ampersand in a string literal must start an entity or character reference", t.Start);
            var name = s.AsSpan(i + 1, semi - i - 1);
            switch (name)
            {
                case "lt": sb.Append('<'); break;
                case "gt": sb.Append('>'); break;
                case "amp": sb.Append('&'); break;
                case "quot": sb.Append('"'); break;
                case "apos": sb.Append('\''); break;
                default:
                    if (name.Length > 1 && name[0] == '#')
                    {
                        bool hex = name[1] == 'x';
                        var digits = hex ? name[2..] : name[1..];
                        if (digits.Length == 0 || !int.TryParse(digits, hex ? NumberStyles.AllowHexSpecifier : NumberStyles.None, CultureInfo.InvariantCulture, out var cp))
                        {
                            bool wellFormed = digits.Length > 0 && digits.ToString().All(hex ? char.IsAsciiHexDigit : char.IsAsciiDigit);
                            if (wellFormed) throw new XPathStaticException("XQST0090", $"&{name.ToString()}; is not a valid character reference", t.Start);
                            throw Fail($"malformed character reference &{name.ToString()};", t.Start);
                        }
                        if (!IsXmlChar(cp)) throw new XPathStaticException("XQST0090", $"&{name.ToString()}; refers to a character that is not allowed in XML", t.Start);
                        sb.Append(char.ConvertFromUtf32(cp));
                    }
                    else throw Fail($"unknown entity reference &{name.ToString()};", t.Start);
                    break;
            }
            i = semi;
        }
        return sb.ToString();
    }

    private static bool IsXmlChar(int cp) =>
        cp == 0x9 || cp == 0xA || cp == 0xD || (cp >= 0x20 && cp <= 0xD7FF) || (cp >= 0xE000 && cp <= 0xFFFD) || (cp >= 0x10000 && cp <= 0x10FFFF);

    private void Once(string key, string code, string what, int pos)
    {
        if (!_seenOnce.Add(key)) throw new XPathStaticException(code, $"The prolog contains more than one {what}", pos);
    }

    /// <summary>Binds a prefix declared in the prolog (XQST0033 on a repeated prefix, XQST0070 for the reserved prefixes and namespaces).</summary>
    private void BindPrefix(string prefix, string uri, int pos)
    {
        if (prefix is "xmlns" or "xml") throw new XPathStaticException("XQST0070", $"The prefix {prefix} cannot be declared in the prolog", pos);
        if (uri == XmlNamespace) throw new XPathStaticException("XQST0070", "The XML namespace can only be bound to the prefix xml", pos);
        if (uri == XmlnsNamespace) throw new XPathStaticException("XQST0070", "The namespace http://www.w3.org/2000/xmlns/ cannot be bound to a prefix", pos);
        if (!_declaredPrefixes.Add(prefix)) throw new XPathStaticException("XQST0033", $"The prefix '{prefix}' is declared more than once in the prolog", pos);
        if (uri.Length == 0) _ns.Remove(prefix);
        else _ns.Add(prefix, uri);
    }

    private static bool IsReservedFunctionNamespace(string ns) =>
        ns is XmlNamespace or "http://www.w3.org/2001/XMLSchema" or "http://www.w3.org/2001/XMLSchema-instance"
            or StaticNamespaces.XPathFunctionsNamespace or "http://www.w3.org/2005/xpath-functions/math"
            or "http://www.w3.org/2005/xpath-functions/map" or "http://www.w3.org/2005/xpath-functions/array";

    // ---------------------------------------------------------------- prolog

    private List<Declaration> ParseProlog()
    {
        var list = new List<Declaration>();
        bool second = false; // the second part (context item, variables, functions, options) has started
        while (true)
        {
            bool first;
            if (IsKw("declare"))
            {
                var t1 = Peek();
                if (t1.Kind == TokenKind.Percent) first = false;
                else if (t1.Kind == TokenKind.Name)
                {
                    switch (Text(t1))
                    {
                        case "namespace": case "boundary-space": case "base-uri": case "construction": case "ordering":
                        case "copy-namespaces": case "decimal-format": first = true; break;
                        case "default":
                            if (!(PeekAt(2) is { Kind: TokenKind.Name } t2 && Text(t2) is "element" or "function" or "collation" or "order" or "decimal-format")) return list;
                            first = true;
                            break;
                        case "context": case "option": case "variable": case "function": case "updating": case "revalidation": first = false; break;
                        default: return list;
                    }
                }
                else return list;
            }
            else if (IsKw("import") && (TokIsKw(Peek(), "module") || TokIsKw(Peek(), "schema"))) first = true;
            else return list;

            if (first && second) throw Fail($"{Describe(_cur)} declaration is not allowed after a variable, function, option or context item declaration", _cur.Start);
            if (!first) second = true;
            list.Add(ParseDeclaration());
            ExpectSemicolon();
        }
    }

    private Declaration ParseDeclaration()
    {
        int pos = _cur.Start;
        if (IsKw("import"))
        {
            Advance();
            return IsKw("module") ? ParseModuleImport(pos) : ParseSchemaImport(pos);
        }
        Advance(); // declare
        if (_cur.Kind == TokenKind.Percent || IsKw("variable") || IsKw("function") || IsKw("updating"))
            return ParseAnnotated(pos);
        var kw = Text(_cur);
        switch (kw)
        {
            case "namespace":
            {
                Advance();
                int ppos = _cur.Start;
                var prefix = NCNameToken("a namespace prefix");
                Expect(TokenKind.Eq, "'='");
                var uri = UriLiteral();
                BindPrefix(prefix, uri, ppos);
                return new NamespaceDeclaration(prefix, uri);
            }
            case "default":
            {
                Advance();
                var what = Text(_cur);
                int dpos = _cur.Start;
                switch (what)
                {
                    case "element":
                    case "function":
                    {
                        Advance();
                        ExpectKw("namespace");
                        var uri = UriLiteral();
                        Once("default-" + what + "-namespace", "XQST0066", $"default {what} namespace declaration", dpos);
                        if (uri is XmlNamespace or XmlnsNamespace) throw new XPathStaticException("XQST0070", "The XML namespaces cannot be the default namespace", dpos);
                        if (what == "element") { _ns.DefaultElementNamespace = uri; return new DefaultNamespaceDeclaration(DefaultNamespaceKind.Element, uri); }
                        _ns.DefaultFunctionNamespace = uri;
                        return new DefaultNamespaceDeclaration(DefaultNamespaceKind.Function, uri);
                    }
                    case "collation":
                    {
                        Advance();
                        Once("default-collation", "XQST0038", "default collation declaration", dpos);
                        return new DefaultCollationDeclaration(UriLiteral());
                    }
                    case "order":
                    {
                        Advance();
                        ExpectKw("empty");
                        Once("empty-order", "XQST0069", "empty order declaration", dpos);
                        bool greatest;
                        if (IsKw("greatest")) greatest = true;
                        else if (IsKw("least")) greatest = false;
                        else throw Fail($"expected 'greatest' or 'least' but found {Describe(_cur)}", _cur.Start);
                        Advance();
                        _settings = _settings with { EmptyGreatest = greatest };
                        return new EmptyOrderDeclaration(greatest);
                    }
                    default: // decimal-format
                        Advance();
                        return ParseDecimalFormat(null, dpos);
                }
            }
            case "boundary-space":
            {
                Advance();
                Once("boundary-space", "XQST0068", "boundary-space declaration", pos);
                bool preserve = StripOrPreserve();
                _settings = _settings with { BoundarySpacePreserve = preserve };
                return new BoundarySpaceDeclaration(preserve);
            }
            case "base-uri":
                Advance();
                Once("base-uri", "XQST0032", "base URI declaration", pos);
                return new BaseUriDeclaration(UriLiteral());
            case "construction":
            {
                Advance();
                Once("construction", "XQST0067", "construction declaration", pos);
                bool preserve = StripOrPreserve();
                _settings = _settings with { ConstructionPreserve = preserve };
                return new ConstructionDeclaration(preserve);
            }
            case "ordering":
            {
                Advance();
                Once("ordering", "XQST0065", "ordering mode declaration", pos);
                bool ordered;
                if (IsKw("ordered")) ordered = true;
                else if (IsKw("unordered")) ordered = false;
                else throw Fail($"expected 'ordered' or 'unordered' but found {Describe(_cur)}", _cur.Start);
                Advance();
                _settings = _settings with { OrderingOrdered = ordered };
                return new OrderingDeclaration(ordered);
            }
            case "copy-namespaces":
            {
                Advance();
                Once("copy-namespaces", "XQST0055", "copy-namespaces declaration", pos);
                bool preserve;
                if (IsKw("preserve")) preserve = true;
                else if (IsKw("no-preserve")) preserve = false;
                else throw Fail($"expected 'preserve' or 'no-preserve' but found {Describe(_cur)}", _cur.Start);
                Advance();
                Expect(TokenKind.Comma, "','");
                bool inherit;
                if (IsKw("inherit")) inherit = true;
                else if (IsKw("no-inherit")) inherit = false;
                else throw Fail($"expected 'inherit' or 'no-inherit' but found {Describe(_cur)}", _cur.Start);
                Advance();
                _settings = _settings with { CopyNamespacesPreserve = preserve, CopyNamespacesInherit = inherit };
                return new CopyNamespacesDeclaration(preserve, inherit);
            }
            case "decimal-format":
            {
                Advance();
                if (_cur.Kind != TokenKind.Name) throw Fail($"expected a decimal format name but found {Describe(_cur)}", _cur.Start);
                var name = Resolve(Text(_cur), "", _cur.Start);
                Advance();
                return ParseDecimalFormat(name, pos);
            }
            case "context":
            {
                Advance();
                ExpectKw("item");
                Once("context-item", "XQST0099", "context item declaration", pos);
                SequenceType? type = null;
                if (IsKw("as"))
                {
                    Advance();
                    int tpos = _cur.Start;
                    type = ParseSequenceType();
                    if (type.Occurrence != ' ' || type.IsEmptySequence) throw Fail("a context item declaration needs an item type without an occurrence indicator", tpos);
                }
                var (value, external) = ParseVarValue();
                return new ContextItemDeclaration(type, value, external);
            }
            case "option":
            {
                Advance();
                if (_cur.Kind != TokenKind.Name) throw Fail($"expected an option name but found {Describe(_cur)}", _cur.Start);
                var text = Text(_cur);
                int opos = _cur.Start;
                bool unprefixed = text.IndexOf(':') < 0 && !text.StartsWith("Q{", StringComparison.Ordinal);
                var name = unprefixed ? new QName("", text) : Resolve(text, "", opos);
                Advance();
                var value = StringLit();
                if (unprefixed) throw new XPathStaticException("XQST0123", "The name of an option declaration must have a namespace prefix", opos);
                return new OptionDeclaration(name, value);
            }
            case "revalidation":
                throw Fail("revalidation declarations are not supported", _cur.Start);
        }
        throw Fail($"unexpected {Describe(_cur)} after 'declare'", _cur.Start);
    }

    private bool StripOrPreserve()
    {
        bool preserve;
        if (IsKw("preserve")) preserve = true;
        else if (IsKw("strip")) preserve = false;
        else throw Fail($"expected 'preserve' or 'strip' but found {Describe(_cur)}", _cur.Start);
        Advance();
        return preserve;
    }

    private static readonly string[] DecimalFormatProperties =
    [
        "decimal-separator", "grouping-separator", "infinity", "minus-sign", "NaN", "percent", "per-mille", "zero-digit", "digit",
        "pattern-separator", "exponent-separator",
    ];

    private Declaration ParseDecimalFormat(QName? name, int pos)
    {
        var key = name ?? default;
        if (name is null ? _unnamedDecimalFormat : _decimalFormats.Contains(key))
            throw new XPathStaticException("XQST0111", "Two decimal format declarations have the same name", pos);
        if (name is null) _unnamedDecimalFormat = true; else _decimalFormats.Add(key);
        var props = new Dictionary<string, string>(StringComparer.Ordinal);
        while (_cur.Kind == TokenKind.Name)
        {
            var prop = Text(_cur);
            if (Array.IndexOf(DecimalFormatProperties, prop) < 0) throw Fail($"'{prop}' is not a decimal format property", _cur.Start);
            int ppos = _cur.Start;
            Advance();
            Expect(TokenKind.Eq, "'='");
            if (props.ContainsKey(prop)) throw new XPathStaticException("XQST0114", $"The decimal format property '{prop}' is declared more than once", ppos);
            props[prop] = StringLit();
        }
        return new DecimalFormatDeclaration(name, props);
    }

    /// <summary><c>(:= ExprSingle) | (external (:= ExprSingle)?)</c> after a variable or context item declaration.</summary>
    private (Expr? Value, bool External) ParseVarValue()
    {
        if (_cur.Kind == TokenKind.ColonEq)
        {
            Advance();
            return (ParseExprSingle(), false);
        }
        if (IsKw("external"))
        {
            Advance();
            if (_cur.Kind == TokenKind.ColonEq)
            {
                Advance();
                return (ParseExprSingle(), true);
            }
            return (null, true);
        }
        throw Fail($"expected ':=' or 'external' but found {Describe(_cur)}", _cur.Start);
    }

    private Declaration ParseAnnotated(int pos)
    {
        var annotations = new List<Annotation>();
        while (_cur.Kind == TokenKind.Percent) annotations.Add(ParseAnnotation());
        if (IsKw("updating")) throw Fail("updating functions are not supported (XQuery Update is out of scope)", _cur.Start);
        int publicCount = 0, privateCount = 0;
        foreach (var a in annotations)
        {
            if (a.Name.Namespace != XQueryAnnotationNamespace) continue;
            if (a.Name.Local == "public") publicCount++; else privateCount++;
        }
        if (publicCount + privateCount > 1)
            throw new XPathStaticException(IsKw("variable") ? "XQST0116" : "XQST0106", "A declaration can have at most one of the annotations %public and %private", pos);
        if (IsKw("variable")) return ParseVariableDeclaration(annotations.ToArray());
        if (IsKw("function")) return ParseFunctionDeclaration(annotations.ToArray());
        throw Fail($"expected 'variable' or 'function' after the annotations but found {Describe(_cur)}", _cur.Start);
    }

    private Annotation ParseAnnotation()
    {
        Advance(); // %
        if (_cur.Kind != TokenKind.Name) throw Fail($"expected an annotation name but found {Describe(_cur)}", _cur.Start);
        int npos = _cur.Start;
        var name = Resolve(Text(_cur), XQueryAnnotationNamespace, npos);
        Advance();
        if (name.Namespace == XQueryAnnotationNamespace ? name.Local is not ("public" or "private") : IsReservedFunctionNamespace(name.Namespace))
            throw new XPathStaticException("XQST0045", $"The annotation %{name} is not allowed", npos);
        var values = new List<IAtomicValue>();
        if (_cur.Kind == TokenKind.LParen)
        {
            Advance();
            while (true)
            {
                if (_cur.Kind is not (TokenKind.String or TokenKind.Integer or TokenKind.Decimal or TokenKind.Double))
                    throw Fail($"expected a literal as an annotation parameter but found {Describe(_cur)}", _cur.Start);
                values.Add(((Literal)ParsePrimary()).Value);
                if (_cur.Kind != TokenKind.Comma) break;
                Advance();
            }
            Expect(TokenKind.RParen, "')'");
        }
        return new Annotation(name, values.ToArray());
    }

    private Declaration ParseVariableDeclaration(Annotation[] annotations)
    {
        Advance(); // variable
        Expect(TokenKind.Dollar, "'$'");
        if (_cur.Kind != TokenKind.Name) throw Fail("expected a variable name", _cur.Start);
        int npos = _cur.Start;
        var name = Resolve(Text(_cur), "", npos);
        Advance();
        SequenceType? type = null;
        if (IsKw("as")) { Advance(); type = ParseSequenceType(); }
        var (value, external) = ParseVarValue();
        if (!_declaredVariables.Add(name)) throw new XPathStaticException("XQST0049", $"The variable ${name} is declared more than once", npos);
        return new VariableDeclaration(name, type, value, external, annotations);
    }

    private Declaration ParseFunctionDeclaration(Annotation[] annotations)
    {
        Advance(); // function
        if (_cur.Kind != TokenKind.Name) throw Fail($"expected a function name but found {Describe(_cur)}", _cur.Start);
        int npos = _cur.Start;
        var text = Text(_cur);
        if (text.IndexOf(':') < 0 && !text.StartsWith("Q{", StringComparison.Ordinal) && (IsReservedFunctionName(text) || IsKindTestName(text)))
            throw Fail($"'{text}' is a reserved function name", npos);
        var name = Resolve(text, _ns.DefaultFunctionNamespace, npos);
        Advance();
        Expect(TokenKind.LParen, "'('");
        var ps = new List<FunctionParam>();
        if (_cur.Kind != TokenKind.RParen)
        {
            while (true)
            {
                Expect(TokenKind.Dollar, "'$'");
                if (_cur.Kind != TokenKind.Name) throw Fail("expected a parameter name", _cur.Start);
                int ppos = _cur.Start;
                var pname = Resolve(Text(_cur), "", ppos);
                Advance();
                foreach (var prev in ps)
                    if (prev.Name == pname) throw new XPathStaticException("XQST0039", $"Duplicate parameter name ${pname} in the declaration of {name}", ppos);
                SequenceType? ptype = null;
                if (IsKw("as")) { Advance(); ptype = ParseSequenceType(); }
                ps.Add(new FunctionParam(pname, ptype));
                if (_cur.Kind != TokenKind.Comma) break;
                Advance();
            }
        }
        Expect(TokenKind.RParen, "')'");
        SequenceType? ret = null;
        if (IsKw("as")) { Advance(); ret = ParseSequenceType(); }
        Expr? body = null;
        bool external = false;
        if (IsKw("external")) { Advance(); external = true; }
        else
        {
            Expect(TokenKind.LBrace, "'{'");
            body = _cur.Kind == TokenKind.RBrace ? new Sequence([]) : ParseExpr();
            Expect(TokenKind.RBrace, "'}'");
        }
        if (name.Namespace.Length == 0) throw new XPathStaticException("XQST0060", "The name of a declared function must be in a namespace", npos);
        if (IsReservedFunctionNamespace(name.Namespace)) throw new XPathStaticException("XQST0045", $"The function {name} is in a reserved namespace", npos);
        if (!_declaredFunctions.Add((name, ps.Count)))
            throw new XPathStaticException("XQST0034", $"The function {name}#{ps.Count} is declared more than once", npos);
        return new FunctionDeclaration(name, ps.ToArray(), ret, body, external, annotations);
    }

    private Declaration ParseModuleImport(int pos)
    {
        Advance(); // module
        string? prefix = null;
        int ppos = _cur.Start;
        if (IsKw("namespace"))
        {
            Advance();
            ppos = _cur.Start;
            prefix = NCNameToken("a namespace prefix");
            Expect(TokenKind.Eq, "'='");
        }
        int upos = _cur.Start;
        var uri = UriLiteral();
        if (uri.Length == 0) throw new XPathStaticException("XQST0088", "The target namespace of a module import must not be the empty string", upos);
        var hints = ParseLocationHints();
        if (!_importedModules.Add(uri)) throw new XPathStaticException("XQST0047", $"The module namespace '{uri}' is imported more than once", pos);
        if (prefix != null) BindPrefix(prefix, uri, ppos);
        return new ModuleImport(prefix, uri, hints);
    }

    private bool _schemaDefault;
    private readonly HashSet<string> _importedSchemas = new(StringComparer.Ordinal);

    private Declaration ParseSchemaImport(int pos)
    {
        Advance(); // schema
        _schemaDefault = false;
        string? prefix = null;
        int ppos = _cur.Start;
        if (IsKw("namespace"))
        {
            Advance();
            ppos = _cur.Start;
            prefix = NCNameToken("a namespace prefix");
            Expect(TokenKind.Eq, "'='");
        }
        else if (IsKw("default"))
        {
            Advance();
            ExpectKw("element");
            ExpectKw("namespace");
            _schemaDefault = true;
        }
        bool isDefault = prefix == null && _schemaDefault;
        var uri = UriLiteral();
        if (prefix is "xml" or "xmlns") throw new XPathStaticException("XQST0070", $"The prefix {prefix} cannot be declared in the prolog", ppos);
        if (prefix != null && uri.Length == 0) throw new XPathStaticException("XQST0057", "A schema import that binds a prefix needs a target namespace", ppos);
        var hints = ParseLocationHints();
        // Without a schema-aware static context the engine has no schema feature (XQST0009, as always); with one, the imported schema is the in-scope schema
        // (host supplied; location hints are not read).
        if (SchemaContext == null)
            throw new XPathStaticException("XQST0009", $"Schema import of '{uri}' is not supported (the engine is not schema aware)", pos);
        if (!_importedSchemas.Add(uri)) throw new XPathStaticException("XQST0058", $"More than one schema import specifies the target namespace '{uri}'", pos);
        if (!SchemaContext.HasNamespace(uri)) throw new XPathStaticException("XQST0059", $"The schema for the namespace '{uri}' cannot be found", pos);
        if (prefix != null) BindPrefix(prefix, uri, ppos);
        else if (isDefault)
        {
            Once("default-element-namespace", "XQST0066", "default element namespace declaration", pos);
            _ns.DefaultElementNamespace = uri;
        }
        return new SchemaImport(prefix, uri, hints);
    }

    private string[] ParseLocationHints()
    {
        if (!IsKw("at")) return [];
        var hints = new List<string>();
        do
        {
            Advance(); // at / ,
            hints.Add(UriLiteral());
        } while (_cur.Kind == TokenKind.Comma);
        return hints.ToArray();
    }
}
