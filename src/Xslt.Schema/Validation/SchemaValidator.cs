using System.Text;
using System.Xml;
using Xslt.Schema.Components;
using Xslt.Schema.ContentModels;
using Xslt.Schema.Loading;
using Xslt.Schema.SimpleTypes;
using Xslt.XPath.Schema;
using Xslt.XPath.Xdm;

namespace Xslt.Schema.Validation;

/// <summary>
/// The push-style validator state machine of XSD 1.0 (Part 1, chapter 3 validation rules and 5): it consumes
/// <see cref="StartElement"/>, <see cref="NamespaceDeclaration"/>, <see cref="Attribute"/>, <see cref="Characters"/>, <see cref="EndElement"/> (plus comments and processing
/// instructions that it passes through) and produces the assessed stream on an <see cref="IValidatedContentSink"/> and the <see cref="Result"/>.
/// It is independent of any tree: <see cref="XsdValidator"/> drives it from an <see cref="XmlReader"/> or an <see cref="Xslt.XPath.Xdm.Nodes.XdmNode"/> tree, the XSLT layer can drive it
/// from a result sink.
/// <para>
/// The start tag is closed implicitly: the first <see cref="Characters"/>, <see cref="StartElement"/>, <see cref="EndElement"/>, <see cref="Comment"/> or
/// <see cref="ProcessingInstruction"/> after a <see cref="StartElement"/> triggers the assessment of the element and its attributes (so <c>xsi:type</c> may arrive
/// after other attributes). Assessment rules: elements and attributes strict/lax/skip, <c>xsi:type</c> with derivation and block checks, <c>xsi:nil</c>,
/// <c>xsi:schemaLocation</c> hints (loaded only when <see cref="SchemaValidatorOptions.AllowSchemaLocationHints"/> and the security options allow), default and fixed values,
/// attribute uses and wildcards, simple, empty, element-only and mixed content, abstract types and elements, substitution groups (through <see cref="ContentModelMatcher"/>).
/// </para>
/// A validator instance is single-threaded and runs one document (or one subtree after <see cref="BeginSubtree"/>) at a time; <see cref="StartDocument"/> resets it.
/// </summary>
internal sealed class SchemaValidator
{
    public const string XsiNamespace = "http://www.w3.org/2001/XMLSchema-instance";
    private const string XmlNamespace = "http://www.w3.org/XML/1998/namespace";

    private enum FrameKind : byte { Skip, Lax, Typed }
    private enum ContentClass : byte { None, Simple, Empty, ElementOnly, Mixed }

    private sealed class Frame
    {
        public QName Name;
        public int Index;
        public int Line, Column;
        public FrameKind Kind;
        public ContentClass Content;
        public XsdElementDecl? Decl;
        public ISchemaType? Type;            // annotation (null in a skipped run)
        public XsdComplexType? Complex;
        public ISchemaType? TextType;        // simple type of the character content
        public ContentModelMatcher? Matcher;
        public int MatcherGeneration;
        public NsScope Scope = null!;
        public StringBuilder? Text;
        public bool HasChildren, HasText, Nilled, Invalid, Assessed, ReportedContent, WantText;
        public string? Default, Fixed;
        public Dictionary<QName, int>? Counts;

        public void Reset(QName name)
        {
            Name = name; Index = 1; Line = Column = 0; Kind = FrameKind.Skip; Content = ContentClass.None; Decl = null; Type = null; Complex = null; TextType = null;
            Matcher = null; Scope = null!; Text?.Clear(); HasChildren = HasText = Nilled = Invalid = Assessed = ReportedContent = WantText = false; Default = Fixed = null; Counts?.Clear();
        }

        public int NextIndex(QName n)
        {
            Counts ??= [];
            Counts.TryGetValue(n, out int c);
            Counts[n] = ++c;
            return c;
        }
    }

    /// <summary>Namespace bindings in scope, a linked chain with one node per element that declares something.</summary>
    private sealed class NsScope(NsScope? parent, (string Prefix, string Uri)[]? declarations)
    {
        private Func<string, string?>? _resolver;
        public NsScope? Parent { get; } = parent;
        public (string Prefix, string Uri)[]? Declarations { get; } = declarations;

        public string? Resolve(string prefix)
        {
            for (var s = this; s != null; s = s.Parent)
                if (s.Declarations != null)
                    foreach (var (p, u) in s.Declarations)
                        if (p == prefix) return u.Length == 0 ? null : u;
            return prefix == "xml" ? XmlNamespace : null;
        }

        public Func<string, string?> Resolver => _resolver ??= Resolve;
    }

    // Compiled content models are per schema set and thread-safe: validators of the same set (many documents) share them.
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<XsdSchemaSet, ContentModelFactory> SharedFactories = new();

    private readonly List<XsdSchemaSet> _sets;
    private readonly SchemaValidatorOptions _options;
    private IValidatedContentSink? _sink;
    private IIdentityConstraintTracker? _tracker;
    private ContentModelFactory _factory;
    private int _generation;
    private readonly Stack<ContentModelMatcher> _pool = new();
    private HashSet<string>? _knownNamespaces;
    private readonly HashSet<string> _hintsTried = [];
    private readonly NsScope _rootScope = new(null, null);

    private Frame[] _frames = new Frame[16];
    private int _depth;

    // pending start tag
    private bool _pending;
    private QName _pName;
    private int _pLine, _pColumn;
    private readonly List<(string Prefix, string Uri)> _pNs = [];
    private readonly List<(QName Name, string Value)> _pAttrs = [];

    // subtree governance
    private ValidationMode? _subMode;
    private ISchemaType? _subType;
    private XsdElementDecl? _subDecl;

    // results
    private readonly List<ValidationError> _errors = [];
    private readonly List<string> _warnings = [];
    private bool _anyAssessed, _documentOpen, _rootInvalid;
    private string? _baseUri;
    private readonly bool _skipRun;

    public SchemaValidator(XsdSchemaSet schemas, SchemaValidatorOptions? options = null, IValidatedContentSink? sink = null)
    {
        ArgumentNullException.ThrowIfNull(schemas);
        _sets = [schemas];
        _options = options ?? new SchemaValidatorOptions();
        _sink = sink;
        _factory = SharedFactories.GetValue(schemas, set => new ContentModelFactory(set));
        _baseUri = _options.BaseUri;
        _skipRun = _options.Mode == ValidationMode.Skip;
    }

    /// <summary>Line (1-based) of the event being processed, set by drivers that know the source location; used for the next errors.</summary>
    public int Line { get; set; }
    public int Column { get; set; }

    /// <summary>Replaces the sink (before the first event of a run).</summary>
    public IValidatedContentSink? Sink { get => _sink; set => _sink = value; }

    public IReadOnlyList<ValidationError> Errors => _errors;
    public IReadOnlyList<string> Warnings => _warnings;

    /// <summary>The result so far (complete after <see cref="EndDocument"/>); the tree members are filled by the drivers.</summary>
    public ValidationResult Result => new(_errors.Count > 0 || _rootInvalid ? Validity.Invalid : _anyAssessed ? Validity.Valid : Validity.NotKnown, _errors.ToArray(), _warnings.ToArray());

    /// <summary>The schema sets in use: the one given at construction followed by those loaded from hints.</summary>
    public IReadOnlyList<XsdSchemaSet> SchemaSets => _sets;

    // ------------------------------------------------------------------ public events

    /// <summary>Starts a run (resets errors and state); optional for runs that validate a single element subtree.</summary>
    public void StartDocument(string? baseUri = null)
    {
        _errors.Clear(); _warnings.Clear(); _depth = 0; _pending = false; _pNs.Clear(); _pAttrs.Clear();
        _anyAssessed = false; _rootInvalid = false;
        if (baseUri != null) _baseUri = baseUri;
        _documentOpen = true;
        _tracker = CreateTracker();
        _sink?.StartDocument(_baseUri);
    }

    /// <summary>Ends the run: closes identity tracking (ID/IDREF resolution) and the sink.</summary>
    public ValidationResult EndDocument()
    {
        if (_pending) OpenElement();
        while (_depth > 0) EndElement();
        if (_tracker != null)
        {
            foreach (var e in _tracker.EndDocument()) { AddError(new ValidationError(e.Code, e.Message, "/", Line, Column)); _rootInvalid = true; }
            _tracker = null;
        }
        _sink?.EndDocument();
        _documentOpen = false;
        return Result;
    }

    /// <summary>
    /// Declares how the next root-level element is governed, for validating a subtree (<c>xsl:validate</c>, <c>validation=</c> and <c>type=</c> attributes):
    /// the <paramref name="mode"/> replaces <see cref="SchemaValidatorOptions.Mode"/>; <paramref name="type"/> (a type to validate against, as for <c>type=</c>) or
    /// <paramref name="declaration"/> (a declaration to apply, as for a named element) override the lookup of a global declaration. Consumed by the next root element.
    /// </summary>
    public void BeginSubtree(ValidationMode mode, ISchemaType? type = null, XsdElementDecl? declaration = null)
    {
        _subMode = mode; _subType = type; _subDecl = declaration;
    }

    public void NamespaceDeclaration(string prefix, string uri)
    {
        if (!_pending) throw new InvalidOperationException("NamespaceDeclaration must directly follow StartElement");
        _pNs.Add((prefix, uri));
    }

    public void StartElement(QName name)
    {
        if (_pending) OpenElement();
        _pending = true; _pName = name; _pLine = Line; _pColumn = Column;
        _pNs.Clear(); _pAttrs.Clear();
        if (!_documentOpen) { _documentOpen = true; _tracker ??= CreateTracker(); _sink?.StartDocument(_baseUri); }
    }

    public void Attribute(QName name, string value)
    {
        if (!_pending) throw new InvalidOperationException("Attribute must directly follow StartElement");
        _pAttrs.Add((name, value));
    }

    public void Characters(string text)
    {
        if (_pending) OpenElement();
        if (text.Length == 0 || _depth == 0) return;
        var f = _frames[_depth - 1];
        if (f.Kind != FrameKind.Skip)
        {
            if (f.Nilled)
            {
                if (!f.ReportedContent) { f.ReportedContent = true; Fail(f, "cvc-elt.3.2.1", f.Name); }
            }
            else if (f.Kind == FrameKind.Typed)
            {
                switch (f.Content)
                {
                    case ContentClass.Empty:
                        if (!f.ReportedContent) { f.ReportedContent = true; Fail(f, "cvc-complex-type.2.1", f.Name, "character content"); }
                        break;
                    case ContentClass.ElementOnly:
                        if (!f.ReportedContent && !IsWhitespace(text)) { f.ReportedContent = true; Fail(f, "cvc-complex-type.2.3", f.Name); }
                        break;
                }
            }
            if (f.WantText) (f.Text ??= new StringBuilder()).Append(text);
        }
        f.HasText = true;
        if (_options.StripElementOnlyWhitespace && f.Kind == FrameKind.Typed && f.Content == ContentClass.ElementOnly && !f.Nilled && IsWhitespace(text)) return;
        _sink?.Text(text);
    }

    public void Comment(string value)
    {
        if (_pending) OpenElement();
        _sink?.Comment(value);
    }

    public void ProcessingInstruction(string target, string data)
    {
        if (_pending) OpenElement();
        _sink?.ProcessingInstruction(target, data);
    }

    public void EndElement()
    {
        if (_pending) OpenElement();
        if (_depth == 0) throw new InvalidOperationException("No open element");
        var f = _frames[_depth - 1];
        Complete(f);
        _depth--;
        if (_depth > 0 && f.Invalid) _frames[_depth - 1].Invalid = true;
        else if (_depth == 0 && f.Invalid) _rootInvalid = true;
        if (f.Matcher != null && f.MatcherGeneration == _generation) _pool.Push(f.Matcher);
        f.Matcher = null;
    }

    /// <summary>
    /// Validates one attribute outside any element (XSLT <c>xsl:attribute validation=</c>): against <paramref name="type"/> when given, else against the global
    /// attribute declaration of the name (strict: error when missing, lax: untyped result). The attribute is not added to the run's error list when
    /// <paramref name="errors"/> is supplied; the result carries the typed value.
    /// </summary>
    public ValidatedAttribute ValidateAttribute(QName name, string value, ValidationMode mode = ValidationMode.Strict, ISchemaType? type = null, Func<string, string?>? namespaces = null, List<ValidationError>? errors = null)
    {
        var decl = type == null ? FindAttribute(name) : null;
        var t = type ?? decl?.Type;
        if (t == null)
        {
            if (mode == ValidationMode.Strict)
            {
                var err = new ValidationError("cvc-assess-attr.1", SchemaErrors.Format("cvc-assess-attr.1", name), "/@" + name, Line, Column);
                if (errors != null) errors.Add(err); else AddError(err);
                return new ValidatedAttribute { Name = name, Value = value, Validity = Validity.Invalid };
            }
            return new ValidatedAttribute { Name = name, Value = value, Validity = Validity.NotKnown };
        }
        var r = XsdSimpleTypes.Validate(t, value, namespaces);
        if (!r.IsValid)
        {
            var err = new ValidationError("cvc-attribute.3", SchemaErrors.Format("cvc-attribute.3", value, name, "(none)", r.ErrorMessage), "/@" + name, Line, Column, r.ErrorCode);
            if (errors != null) errors.Add(err); else AddError(err);
            return new ValidatedAttribute { Name = name, Value = value, Type = t, Validity = Validity.Invalid, Declaration = decl };
        }
        return new ValidatedAttribute { Name = name, Value = value, Type = t, TypedValue = r.Values, Validity = Validity.Valid, Declaration = decl };
    }

    private IIdentityConstraintTracker? CreateTracker() =>
        _options.IdentityTrackerFactory is { } factory ? factory(_sets[0]) : _options.CheckIdentityConstraints ? new IdentityConstraintTracker() : null;

    // ------------------------------------------------------------------ opening an element

    private void OpenElement()
    {
        _pending = false;
        var name = _pName;
        var parent = _depth > 0 ? _frames[_depth - 1] : null;
        if (_depth == _frames.Length) Array.Resize(ref _frames, _frames.Length * 2);
        var f = _frames[_depth] ??= new Frame();
        f.Reset(name);
        _depth++;
        f.Line = _pLine; f.Column = _pColumn;
        f.Scope = new NsScope(parent?.Scope ?? _rootScope, _pNs.Count > 0 ? _pNs.ToArray() : null);
        if (parent != null) { f.Index = parent.NextIndex(name); parent.HasChildren = true; }

        // xsi attributes (they stay in the attribute list; they are not assessed as ordinary attributes)
        string? xsiType = null, xsiNil = null, xsiLocation = null, xsiNoNsLocation = null;
        foreach (var (an, av) in _pAttrs)
        {
            if (an.Namespace != XsiNamespace) continue;
            switch (an.Local)
            {
                case "type": xsiType = av; break;
                case "nil": xsiNil = av; break;
                case "schemaLocation": xsiLocation = av; break;
                case "noNamespaceSchemaLocation": xsiNoNsLocation = av; break;
            }
        }

        // 1. what governs the element: a declaration, a type, a lax or a skip decision
        bool root = parent == null;
        var mode = root ? (_subMode ?? _options.Mode) : ValidationMode.Strict;
        bool skip = false;
        XsdElementDecl? decl = null;
        ISchemaType? type = null;
        ISchemaType? governing = root ? _subType : null;
        if (root) { var sd = _subDecl; _subMode = null; _subType = null; _subDecl = null; decl = sd; }

        if (root)
        {
            if (mode == ValidationMode.Skip) skip = true;
            else
            {
                if (_options.AllowSchemaLocationHints) ProcessHints(xsiLocation, xsiNoNsLocation, f.Scope);
                if (decl == null && governing == null) decl = FindElement(name);
                if (decl == null && governing == null && xsiType == null)
                {
                    if (mode == ValidationMode.Strict) { Fail(f, "cvc-elt.1", name); skip = true; }
                   
                }
            }
        }
        else if (parent!.Kind == FrameKind.Skip) skip = true;
        else
        {
            if (_options.AllowSchemaLocationHints) ProcessHints(xsiLocation, xsiNoNsLocation, f.Scope);
            if (parent.Nilled)
            {
                if (!parent.ReportedContent) { parent.ReportedContent = true; Fail(parent, "cvc-elt.3.2.1", parent.Name); }
                skip = true;
            }
            else switch (parent.Kind)
            {
                case FrameKind.Lax:
                    decl = FindElement(name);
                    break;
                default:
                    if (parent.Complex == null)
                    {
                        Fail(parent, "cvc-type.3.1.2", parent.Name, name);
                        skip = true;
                    }
                    else
                    {
                        var matcher = parent.Matcher ??= Acquire(parent);
                        var m = matcher.TryAccept(name.Local, name.Namespace);
                        if (m.IsError) { ChildError(parent, m.ErrorCode!, matcher, name); skip = true; }
                        else if (m.Kind == MatchKind.Element) decl = m.Declaration;
                        else
                        {
                            var w = m.Wildcard!;
                            if (w.ProcessContents == ProcessContents.Skip) skip = true;
                            else
                            {
                                decl = FindElement(name);
                                if (decl == null && xsiType == null)
                                {
                                    if (w.ProcessContents == ProcessContents.Strict) { Fail(parent, "cvc-complex-type.2.4.c", name); skip = true; }
                                   
                                }
                            }
                        }
                    }
                    break;
            }
        }

        // 2. the type
        if (!skip)
        {
            type = governing ?? decl?.Type;
            if (decl is { Abstract: true } && governing == null) Fail(f, "cvc-elt.2", name);
            if (xsiType != null && governing == null)
            {
                if (!TryResolveQName(xsiType, f.Scope, out var qn)) Fail(f, "cvc-elt.4.1", xsiType);
                else if (FindType(qn) is not { } xt) Fail(f, "cvc-elt.4.2", xsiType);
                else if (type != null && !DerivationOk(xt, type, decl?.Block ?? DerivationSet.None)) Fail(f, "cvc-elt.4.3", xsiType);
                else { type = xt; }
            }
        }

        // 3. frame classification
        f.Decl = decl;
        if (skip) { f.Kind = FrameKind.Skip; f.Type = _skipRun ? null : BuiltInSchemaContext.Instance.AnyType; }
        else if (type == null || (type is BuiltInSchemaType { Kind: SchemaTypeKind.Complex }))
        {
            f.Kind = FrameKind.Lax; f.Assessed = type != null || decl != null;
            f.Type = type ?? BuiltInSchemaContext.Instance.AnyType;
        }
        else
        {
            f.Kind = FrameKind.Typed; f.Assessed = true; f.Type = type;
            if (type is XsdComplexType { Abstract: true } abs) Fail(f, "cvc-type.2", abs, name);
            if (type is XsdComplexType ct)
            {
                f.Complex = ct;
                f.Content = ct.ContentKind switch
                {
                    ComplexContentKind.Empty => ContentClass.Empty,
                    ComplexContentKind.Simple => ContentClass.Simple,
                    ComplexContentKind.Mixed => ContentClass.Mixed,
                    _ => ContentClass.ElementOnly,
                };
                if (f.Content == ContentClass.Simple) f.TextType = ct.SimpleContentType ?? BuiltInSchemaContext.Instance.AnySimpleType;
            }
            else { f.Content = ContentClass.Simple; f.TextType = type; }
        }
        if (f.Assessed) _anyAssessed = true;
        if (decl != null && f.Kind != FrameKind.Skip) { f.Default = decl.Default; f.Fixed = decl.Fixed; }
        f.WantText = f.Content == ContentClass.Simple || (f.Fixed != null && f.Kind != FrameKind.Skip);

        // 4. xsi:nil
        if (xsiNil != null && !skip)
        {
            var nr = XsdSimpleTypes.Validate(BuiltInSchemaContext.Instance.Of(XsType.Boolean), xsiNil);
            if (!nr.IsValid) Fail(f, "cvc-datatype-valid.1.2.1", xsiNil, "xs:boolean");
            else if (decl != null)
            {
                if (!decl.Nillable) Fail(f, "cvc-elt.3.1", name);
                else if (nr.NormalizedLexical is "true" or "1")
                {
                    f.Nilled = true;
                    if (decl.Fixed != null) Fail(f, "cvc-elt.3.2.2", name);
                }
            }
        }

        // 5. attributes
        var attrs = AssessAttributes(f);

        if (_tracker != null) attrs = TrackStart(f, decl, attrs);
        var start = new ValidatedElementStart
        {
            Name = name,
            Namespaces = _pNs.Count > 0 ? _pNs.ToArray() : [],
            Attributes = attrs,
            Type = f.Type,
            Nilled = f.Nilled,
            Declaration = decl,
            Assessed = f.Assessed,
        };
        _sink?.StartElement(start);
    }

    /// <summary>Reports the element and its attributes to the identity tracker (document order: element, then attributes) and records the ID roles it answers.</summary>
    private List<ValidatedAttribute> TrackStart(Frame f, XsdElementDecl? decl, List<ValidatedAttribute> attrs)
    {
        _tracker!.StartElement(f.Name, f.Kind == FrameKind.Skip ? null : decl);
        foreach (var a in attrs)
        {
            if (a.Name.Namespace == XsiNamespace && a.Name.Local is "type" or "nil" or "schemaLocation" or "noNamespaceSchemaLocation") continue;
            var r = _tracker.Attribute(a.Name, a.Value, f.Kind == FrameKind.Skip ? null : a.Type);
            a.IdKind = r.Kind;
            foreach (var e in r.Errors) { f.Invalid = true; AddError(new ValidationError(e.Code, e.Message, PathOf(_depth) + "/@" + a.Name, f.Line, f.Column)); }
        }
        return attrs;
    }

    // ------------------------------------------------------------------ attributes

    private List<ValidatedAttribute> AssessAttributes(Frame f)
    {
        var result = new List<ValidatedAttribute>(_pAttrs.Count + 2);
        var present = f.Complex != null && f.Complex.AttributeUses.Count > 0 ? new HashSet<QName>() : null;
        bool simpleReported = false;
        foreach (var (an, av) in _pAttrs)
        {
            if (f.Kind == FrameKind.Skip || (an.Namespace == XsiNamespace && an.Local is "type" or "nil" or "schemaLocation" or "noNamespaceSchemaLocation"))
            {
                result.Add(new ValidatedAttribute { Name = an, Value = av });
                continue;
            }
            present?.Add(an);
            if (f.Kind == FrameKind.Lax) { result.Add(AssessGlobalAttribute(f, an, av, strict: false)); continue; }
            if (f.Complex == null)
            {
                // simple type: no attributes allowed
                if (!simpleReported) { simpleReported = true; Fail(f, "cvc-type.3.1.1", f.Name, an); }
                result.Add(new ValidatedAttribute { Name = an, Value = av, Validity = Validity.Invalid });
                continue;
            }
            var ct = f.Complex;
            XsdAttributeUse? use = null;
            foreach (var u in ct.AttributeUses) if (u.Declaration.Name == an) { use = u; break; }
            if (use != null && !use.Prohibited)
            {
                result.Add(AssessAttributeValue(f, use.Declaration, use.Fixed ?? (use.Default == null ? use.Declaration.Fixed : null), an, av));
                continue;
            }
            if (use == null && ct.AttributeWildcard is { } w && w.Allows(an.Namespace))
            {
                if (w.ProcessContents == ProcessContents.Skip) { result.Add(new ValidatedAttribute { Name = an, Value = av }); continue; }
                result.Add(AssessGlobalAttribute(f, an, av, strict: w.ProcessContents == ProcessContents.Strict));
                continue;
            }
            Fail(f, "cvc-complex-type.3.2.2", an, f.Name);
            result.Add(new ValidatedAttribute { Name = an, Value = av, Validity = Validity.Invalid });
        }

        if (f.Complex != null)
        {
            foreach (var u in f.Complex.AttributeUses)
            {
                if (u.Prohibited || (present != null && present.Contains(u.Declaration.Name))) continue;
                if (u.Required) { Fail(f, "cvc-complex-type.4", u.Declaration.Name, f.Name); continue; }
                string? dv = u.Fixed ?? u.Default ?? u.Declaration.Fixed ?? u.Declaration.Default;
                if (dv == null || !_options.InsertDefaults) continue;
                var r = XsdSimpleTypes.Validate(u.Declaration.Type, dv, f.Scope.Resolver);
                result.Add(new ValidatedAttribute
                {
                    Name = u.Declaration.Name, Value = dv, Type = u.Declaration.Type, TypedValue = r.IsValid ? r.Values : null,
                    Defaulted = true, Validity = r.IsValid ? Validity.Valid : Validity.Invalid, Declaration = u.Declaration,
                });
            }
        }
        return result;
    }

    private ValidatedAttribute AssessGlobalAttribute(Frame f, QName an, string av, bool strict)
    {
        var decl = FindAttribute(an);
        if (decl != null) return AssessAttributeValue(f, decl, decl.Fixed, an, av);
        if (strict) Fail(f, "cvc-assess-attr.1", an);
        return new ValidatedAttribute { Name = an, Value = av, Validity = strict ? Validity.Invalid : Validity.NotKnown };
    }

    private ValidatedAttribute AssessAttributeValue(Frame f, XsdAttributeDecl decl, string? fixedValue, QName an, string av)
    {
        var type = decl.Type ?? BuiltInSchemaContext.Instance.AnySimpleType;
        var r = XsdSimpleTypes.Validate(type, av, f.Scope.Resolver);
        if (!r.IsValid)
        {
            FailAttribute(f, "cvc-attribute.3", an, r.ErrorCode, av, an, f.Name, r.ErrorMessage);
            return new ValidatedAttribute { Name = an, Value = av, Type = type, Validity = Validity.Invalid, Declaration = decl };
        }
        if (fixedValue != null)
        {
            var fr = XsdSimpleTypes.Validate(type, fixedValue, f.Scope.Resolver);
            if (!fr.IsValid || fr.CanonicalLexical != r.CanonicalLexical)
            {
                FailAttribute(f, "cvc-attribute.4", an, null, av, an, f.Name, fixedValue);
                return new ValidatedAttribute { Name = an, Value = av, Type = type, Validity = Validity.Invalid, Declaration = decl };
            }
        }
        return new ValidatedAttribute { Name = an, Value = av, Type = type, TypedValue = r.Values, Validity = Validity.Valid, Declaration = decl };
    }

    // ------------------------------------------------------------------ completing an element

    private void Complete(Frame f)
    {
        IReadOnlyList<IAtomicValue>? typed = null;
        bool defaulted = false;
        string text = f.Text?.ToString() ?? "";
        if (f.Kind == FrameKind.Typed && !f.Nilled)
        {
            switch (f.Content)
            {
                case ContentClass.Simple:
                {
                    if (text.Length == 0 && !f.HasChildren && !f.HasText && (f.Fixed ?? f.Default) is { } dv && _options.InsertDefaults)
                    {
                        text = dv; defaulted = true;
                        _sink?.Text(dv);
                    }
                    var r = XsdSimpleTypes.Validate(f.TextType!, text, f.Scope.Resolver);
                    if (!r.IsValid)
                    {
                        FailValue(f, "cvc-type.3.1.3", r.ErrorCode, text, f.Name, r.ErrorMessage);
                    }
                    else
                    {
                        typed = r.Values;
                        if (f.Fixed is { } fx && !defaulted)
                        {
                            var fr = XsdSimpleTypes.Validate(f.TextType!, fx, f.Scope.Resolver);
                            if (!fr.IsValid || fr.CanonicalLexical != r.CanonicalLexical) Fail(f, "cvc-elt.5.2.2.2.2", text, f.Name, fx);
                        }
                    }
                    break;
                }
                case ContentClass.ElementOnly:
                case ContentClass.Mixed:
                {
                    var matcher = f.Matcher ??= Acquire(f);
                    if (!matcher.CanEnd())
                    {
                        string expected = ExpectedText(matcher);
                        AddError(new ValidationError("cvc-complex-type.2.4.b", $"The content of element '{f.Name}' is not complete" + (expected.Length > 0 ? $"; one of {expected} is expected" : ""), PathOf(_depth), Line, Column));
                        f.Invalid = true;
                    }
                    else if (f.Content == ContentClass.Mixed) ValueConstraintOfMixed(f, ref text, ref defaulted);
                    break;
                }
            }
        }
        else if (f.Kind == FrameKind.Lax && f.Decl != null && !f.Nilled && f.Assessed) ValueConstraintOfMixed(f, ref text, ref defaulted);

        var idKind = IdentityIdKind.None;
        if (_tracker != null)
        {
            bool simple = f.Kind == FrameKind.Typed && f.Content == ContentClass.Simple && !f.Nilled;
            var r = _tracker.EndElement(simple ? text : null, simple ? f.TextType : null, f.Nilled);
            idKind = r.Kind;
            foreach (var e in r.Errors) { f.Invalid = true; AddError(new ValidationError(e.Code, e.Message, PathOf(_depth), Line, Column)); }
        }
        var validity = f.Kind == FrameKind.Skip ? Validity.NotKnown
            : f.Invalid ? Validity.Invalid
            : f.Assessed ? Validity.Valid : Validity.NotKnown;
        var end = new ValidatedElementEnd
        {
            Name = f.Name, Validity = validity, Type = f.Type, Nilled = f.Nilled, TypedValue = typed, DefaultInserted = defaulted, Declaration = f.Decl, IdKind = idKind,
        };
        _sink?.EndElement(end);
    }

    /// <summary>Default and fixed values of an element with mixed content (or the ur-type): an empty element receives the value, otherwise a fixed value must be matched by the character content as a string.</summary>
    private void ValueConstraintOfMixed(Frame f, ref string text, ref bool defaulted)
    {
        if (f.Fixed is { } fx)
        {
            if (f.HasChildren) Fail(f, "cvc-elt.5.2.2.1", f.Name);
            else if (!f.HasText && _options.InsertDefaults) { defaulted = true; text = fx; _sink?.Text(fx); }
            else if (text != fx) Fail(f, "cvc-elt.5.2.2.2.2", text, f.Name, fx);
        }
        else if (f.Default is { } dv && !f.HasChildren && !f.HasText && _options.InsertDefaults)
        {
            defaulted = true; text = dv; _sink?.Text(dv);
        }
    }

    // ------------------------------------------------------------------ errors

    private void Fail(Frame f, string code, params object?[] args)
    {
        f.Invalid = true;
        AddError(new ValidationError(code, SchemaErrors.Format(code, args), PathOf(_depth), f.Line > 0 ? f.Line : Line, f.Line > 0 ? f.Column : Column));
    }

    private void FailValue(Frame f, string code, string? inner, params object?[] args)
    {
        f.Invalid = true;
        AddError(new ValidationError(code, SchemaErrors.Format(code, args), PathOf(_depth), Line, Column, inner));
    }

    private void FailAttribute(Frame f, string code, QName attribute, string? inner, params object?[] args)
    {
        f.Invalid = true;
        AddError(new ValidationError(code, SchemaErrors.Format(code, args), PathOf(_depth) + "/@" + attribute, f.Line > 0 ? f.Line : Line, f.Line > 0 ? f.Column : Column, inner));
    }

    private void ChildError(Frame parent, string code, ContentModelMatcher matcher, QName child)
    {
        parent.Invalid = true;
        string message = code switch
        {
            ContentModelCodes.UnexpectedElement => $"Invalid content was found starting with element '{child}'" + (ExpectedText(matcher) is { Length: > 0 } e ? $"; one of {e} is expected" : ""),
            ContentModelCodes.EmptyContentHasElement => SchemaErrors.Format("cvc-complex-type.2.1", parent.Name, $"element '{child}'"),
            ContentModelCodes.SimpleContentHasElement => SchemaErrors.Format("cvc-complex-type.2.2", parent.Name, child),
            _ => SchemaErrors.Format("cvc-complex-type.2.4.d", child),
        };
        AddError(new ValidationError(code, message, PathOf(_depth - 1) , _pLine > 0 ? _pLine : Line, _pLine > 0 ? _pColumn : Column));
    }

    private static string ExpectedText(ContentModelMatcher matcher)
    {
        var items = matcher.GetExpected();
        if (items.Count == 0) return "";
        return "'{" + string.Join(", ", items.Select(i => i.ToString())) + "}'";
    }

    private void AddError(ValidationError e)
    {
        if (_options.MaxErrors > 0 && _errors.Count >= _options.MaxErrors) return;
        _errors.Add(e);
    }

    private string CurrentPath() => PathOf(_depth);

    private string PathOf(int depth)
    {
        if (depth <= 0) return "/";
        var sb = new StringBuilder();
        for (int i = 0; i < depth; i++)
        {
            var fr = _frames[i];
            sb.Append('/').Append(fr.Name.ToString());
            if (fr.Index > 1) sb.Append('[').Append(fr.Index).Append(']');
        }
        return sb.ToString();
    }

    // ------------------------------------------------------------------ matchers and lookups

    private ContentModelMatcher Acquire(Frame f)
    {
        ContentModelMatcher m = _pool.Count > 0 ? _pool.Pop() : _factory.CreateMatcher();
        m.Start(f.Complex!);
        f.MatcherGeneration = _generation;
        return m;
    }

    private IEnumerable<XsdElementDecl> CollectElements() => _sets.SelectMany(s => s.Elements);

    private XsdElementDecl? FindElement(QName name)
    {
        foreach (var s in _sets) if (s.TryGetElement(name, out var d)) return (XsdElementDecl)d;
        return null;
    }

    private XsdAttributeDecl? FindAttribute(QName name)
    {
        foreach (var s in _sets) if (s.TryGetAttribute(name, out var d)) return (XsdAttributeDecl)d;
        return null;
    }

    private ISchemaType? FindType(QName name)
    {
        foreach (var s in _sets) if (s.TryGetType(name, out var t)) return t;
        return null;
    }

    /// <summary>Type Derivation OK (XSD Part 1, 3.4.6 and 3.14.6) for <c>xsi:type</c>: only the derivation methods used on the way are tested against the declaration's block and the declared type's block (not the block of intermediate types), a union accepts types derived from its members.</summary>
    private static bool DerivationOk(ISchemaType derived, ISchemaType declared, DerivationSet block)
    {
        if (TypeDerivation.TryGetMethods(derived, declared, out var methods, out _) && (methods & (block | TypeDerivation.BlockOf(declared))) == 0) return true;
        if (declared.Variety == SimpleTypeVariety.Union && derived.Kind == SchemaTypeKind.Simple)
            foreach (var m in declared.MemberTypes)
                if (DerivationOk(derived, m, block)) return true;
        return false;
    }

    private static bool TryResolveQName(string value, NsScope scope, out QName name)
    {
        name = default;
        string v = value.Trim();
        int colon = v.IndexOf(':');
        string prefix = colon < 0 ? "" : v[..colon], local = colon < 0 ? v : v[(colon + 1)..];
        if (!IsNCName(local) || (colon >= 0 && !IsNCName(prefix))) return false;
        string? ns = scope.Resolve(prefix);
        if (colon >= 0 && ns == null) return false;
        name = new QName(ns ?? "", local, prefix);
        return true;
    }

    private static bool IsNCName(string s)
    {
        if (s.Length == 0) return false;
        try { XmlConvert.VerifyNCName(s); return true; } catch (XmlException) { return false; }
    }

    private static bool IsWhitespace(string s)
    {
        foreach (char c in s) if (c is not (' ' or '\t' or '\r' or '\n')) return false;
        return true;
    }

    // ------------------------------------------------------------------ schema location hints

    private void ProcessHints(string? schemaLocation, string? noNamespaceLocation, NsScope scope)
    {
        if (schemaLocation != null)
        {
            var parts = schemaLocation.Split([' ', '\t', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i + 1 < parts.Length; i += 2) TryLoadHint(parts[i], parts[i + 1]);
        }
        if (noNamespaceLocation != null) TryLoadHint("", noNamespaceLocation.Trim());
    }

    private bool NamespaceKnown(string ns)
    {
        if (_knownNamespaces == null)
        {
            _knownNamespaces = [];
            foreach (var s in _sets)
            {
                foreach (var t in s.Types) _knownNamespaces.Add(t.Name.Namespace);
                foreach (var e in s.Elements) _knownNamespaces.Add(e.Name.Namespace);
                foreach (var a in s.Attributes) _knownNamespaces.Add(a.Name.Namespace);
            }
        }
        return _knownNamespaces.Contains(ns);
    }

    private void TryLoadHint(string ns, string location)
    {
        if (NamespaceKnown(ns)) return;
        try
        {
            Uri? baseUri = _baseUri != null && Uri.TryCreate(_baseUri, UriKind.Absolute, out var b) ? b : null;
            if (!Uri.TryCreate(location, UriKind.RelativeOrAbsolute, out var loc)) { _warnings.Add($"schema location '{location}' is not a valid URI"); return; }
            if (!loc.IsAbsoluteUri)
            {
                if (baseUri == null) { _warnings.Add($"schema location '{location}' is relative and the instance has no base URI"); return; }
                loc = new Uri(baseUri, loc);
            }
            if (!_hintsTried.Add(ns + "|" + loc.AbsoluteUri)) return;
            var security = _options.Security ?? new SchemaSecurityOptions();
            var compiler = new XsdSchemaCompiler { Security = security, Resolver = _options.SchemaResolver }.UseFullChecking();
            if (_options.SchemaResolver != null) compiler.Load(loc);
            else
            {
                var access = new SchemaAccess(security);
                Stream? stream;
                try
                {
                    if (access.DenyRead(loc, baseUri, []) is { } reason) { _warnings.Add(access.Redact($"XSEC0001: schema location hint '{location}' ignored: {reason}")); return; }
                    stream = access.Open(loc, baseUri, []);
                }
                catch (Xslt.XPath.Security.AccessDeniedException e) { _warnings.Add(access.Redact($"XSEC0001: schema location hint '{location}' ignored: {e.Message}")); return; }
                using var hint = stream;
                if (hint == null) { _warnings.Add($"schema location hint '{location}' could not be read"); return; }
                compiler.Load(hint, loc);
            }
            var result = compiler.Compile();
            if (result.HasErrors) { _warnings.Add($"schema location hint '{location}' ignored: {result.Errors.First()}"); return; }   // the diagnostics are redacted by the compiler
            _sets.Add(result.Schemas);
            _knownNamespaces = null;
            _factory = new ContentModelFactory(CollectElements());
            _generation++;
            _pool.Clear();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or XmlException or UriFormatException or InvalidOperationException)
        {
            _warnings.Add($"schema location hint '{location}' ignored: {e.Message}");
        }
    }
}
