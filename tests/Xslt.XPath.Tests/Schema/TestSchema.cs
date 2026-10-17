using Xslt.XPath.Evaluation;
using Xslt.XPath.Parsing;
using Xslt.XPath.Schema;
using Xslt.XPath.Xdm;
using Xslt.XPath.Xdm.Nodes;

namespace Xslt.XPath.Tests.Schema;

/// <summary>
/// A programmatic <see cref="ISchemaContext"/> that does not depend on Xslt.Schema (SC2 to SC4): the SC6 test double. Its simple types behave
/// like SC2's: the validator returns <see cref="XsAnnotated"/> values for user-defined atomic types and plain values for built-in ones.
/// </summary>
internal sealed class TestType : ISchemaType
{
    public QName Name { get; init; }
    public SchemaTypeKind Kind { get; init; } = SchemaTypeKind.Simple;
    public SimpleTypeVariety Variety { get; init; } = SimpleTypeVariety.Atomic;
    public ComplexContentKind ContentKind { get; init; } = ComplexContentKind.NotApplicable;
    public ISchemaType? BaseType { get; init; }
    public XsType? PrimitiveType { get; init; }
    public ISchemaType? ItemType { get; init; }
    public IReadOnlyList<ISchemaType> MemberTypes { get; init; } = [];
    public bool IsAbstract { get; init; }
    public ISchemaType? SimpleContentType { get; init; }
    public Func<TestType, string, Func<string, string?>?, IAtomicValue[]?>? Validator { get; init; }

    public bool TryValidate(string lexical, Func<string, string?>? prefixResolver, out IAtomicValue[] values, out string? error)
    {
        values = [];
        error = null;
        if (Validator == null) { error = "complex type"; return false; }
        var r = Validator(this, lexical, prefixResolver);
        if (r == null) { error = $"'{lexical}' is not valid for {Name}"; return false; }
        values = r;
        return true;
    }

    public override string ToString() => Name.ToString();
}

internal sealed class TestElement(QName name, ISchemaType type, bool nillable = false, TestElement? head = null) : ISchemaElementDecl
{
    public QName Name => name;
    public ISchemaType Type => type;
    public bool Nillable => nillable;
    public bool IsAbstract => false;
    public ISchemaElementDecl? SubstitutionGroupHead => head;
}

internal sealed class TestAttribute(QName name, ISchemaType type) : ISchemaAttributeDecl
{
    public QName Name => name;
    public ISchemaType Type => type;
}

internal sealed class TestSchema : ISchemaContext
{
    public const string Ns = "urn:t";
    public const string Xs = "http://www.w3.org/2001/XMLSchema";

    public static QName Q(string local) => new(Ns, local, "t");
    public static ISchemaType Builtin(string local) { Assert.True(BuiltInSchemaContext.Instance.TryGetType(new QName(Xs, local), out var t)); return t; }

    public static readonly TestSchema Instance = new();

    private readonly Dictionary<QName, ISchemaType> _types = [];
    private readonly Dictionary<QName, ISchemaElementDecl> _elements = [];
    private readonly Dictionary<QName, ISchemaAttributeDecl> _attributes = [];

    // ---- simple types
    public ISchemaType Age { get; }        // xs:integer restricted to 0..150
    public ISchemaType Adult { get; }      // Age restricted to 18..150
    public ISchemaType Code { get; }       // xs:string of at most 3 characters
    public ISchemaType Sizes { get; }      // list of Age
    public ISchemaType IntOrDate { get; }  // union of xs:integer and xs:date
    public ISchemaType KindUnion { get; }  // union of Code and Age
    public ISchemaType Qn { get; }         // restriction of xs:QName
    // ---- complex types
    public ISchemaType Person { get; }     // element-only
    public ISchemaType Notes { get; }      // mixed
    public ISchemaType Money { get; }      // simple content xs:decimal
    public ISchemaType Empty { get; }      // empty content
    public ISchemaType Employee { get; }   // extension of Person
    // ---- declarations
    public TestElement PersonElement { get; }
    public TestElement EmployeeElement { get; }
    public TestElement AgeElement { get; }
    public TestAttribute IdAttribute { get; }

    private static IAtomicValue[]? ValidateAtomic(TestType t, string lexical, Func<ISchemaType, IAtomicValue, bool>? facet)
    {
        if (!Atomics.TryCast(new XsUntypedAtomic(lexical), t.PrimitiveType!.Value, out var v) || v == null) return null;
        if (facet != null && !facet(t, v)) return null;
        return [new XsAnnotated(v, t)];
    }

    private static TestType Atomic(string local, ISchemaType baseType, XsType tag, Func<ISchemaType, IAtomicValue, bool>? facet = null)
    {
        return new TestType
        {
            Name = Q(local), BaseType = baseType, PrimitiveType = tag,
            Validator = (self, lexical, _) => ValidateAtomic(self, lexical, facet),
        };
    }

    private static long Int(IAtomicValue v) => ((XsInteger)XsAnnotated.Unwrap(v)).Value;

    private TestSchema()
    {
        Age = Atomic("Age", Builtin("integer"), XsType.Integer, (_, v) => Int(v) is >= 0 and <= 150);
        Adult = Atomic("Adult", Age, XsType.Integer, (_, v) => Int(v) is >= 18 and <= 150);
        Code = Atomic("Code", Builtin("string"), XsType.String, (_, v) => v.StringValue.Length <= 3);
        Sizes = new TestType
        {
            Name = Q("Sizes"), Variety = SimpleTypeVariety.List, BaseType = Builtin("anySimpleType"), ItemType = Age,
            Validator = (self, lexical, resolver) =>
            {
                var items = new List<IAtomicValue>();
                foreach (var token in lexical.Split([' ', '\t', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
                {
                    if (!Age.TryValidate(token, resolver, out var vs, out _)) return null;
                    items.AddRange(vs);
                }
                return [.. items];
            },
        };
        IntOrDate = new TestType
        {
            Name = Q("IntOrDate"), Variety = SimpleTypeVariety.Union, BaseType = Builtin("anySimpleType"),
            MemberTypes = [Builtin("integer"), Builtin("date")],
            Validator = (self, lexical, resolver) =>
            {
                foreach (var m in self.MemberTypes)
                    if (m.TryValidate(lexical, resolver, out var vs, out _)) return vs;
                return null;
            },
        };
        KindUnion = new TestType
        {
            Name = Q("Kind"), Variety = SimpleTypeVariety.Union, BaseType = Builtin("anySimpleType"),
            MemberTypes = [Code, Age],
            Validator = (self, lexical, resolver) =>
            {
                foreach (var m in self.MemberTypes)
                    if (m.TryValidate(lexical, resolver, out var vs, out _)) return vs;
                return null;
            },
        };
        Qn = new TestType
        {
            Name = Q("Qn"), BaseType = Builtin("QName"), PrimitiveType = XsType.QName,
            Validator = (self, lexical, resolver) => Builtin("QName").TryValidate(lexical, resolver, out var vs, out _) ? [new XsAnnotated(vs[0], self)] : null,
        };

        Person = new TestType { Name = Q("Person"), Kind = SchemaTypeKind.Complex, Variety = SimpleTypeVariety.None, ContentKind = ComplexContentKind.ElementOnly, BaseType = Builtin("anyType") };
        Employee = new TestType { Name = Q("Employee"), Kind = SchemaTypeKind.Complex, Variety = SimpleTypeVariety.None, ContentKind = ComplexContentKind.ElementOnly, BaseType = Person };
        Notes = new TestType { Name = Q("Notes"), Kind = SchemaTypeKind.Complex, Variety = SimpleTypeVariety.None, ContentKind = ComplexContentKind.Mixed, BaseType = Builtin("anyType") };
        Money = new TestType { Name = Q("Money"), Kind = SchemaTypeKind.Complex, Variety = SimpleTypeVariety.None, ContentKind = ComplexContentKind.Simple, BaseType = Builtin("anyType"), SimpleContentType = Builtin("decimal") };
        Empty = new TestType { Name = Q("Empty"), Kind = SchemaTypeKind.Complex, Variety = SimpleTypeVariety.None, ContentKind = ComplexContentKind.Empty, BaseType = Builtin("anyType") };

        foreach (var t in new[] { Age, Adult, Code, Sizes, IntOrDate, KindUnion, Qn, Person, Employee, Notes, Money, Empty }) _types[t.Name] = t;
        PersonElement = new TestElement(Q("person"), Person);
        EmployeeElement = new TestElement(Q("employee"), Employee, head: PersonElement);
        AgeElement = new TestElement(Q("age"), Age, nillable: true);
        IdAttribute = new TestAttribute(new QName("", "id"), Code);
        foreach (var e in new[] { PersonElement, EmployeeElement, AgeElement }) _elements[e.Name] = e;
        _attributes[IdAttribute.Name] = IdAttribute;
    }

    public bool IsSchemaAware => true;

    public bool TryGetType(QName name, out ISchemaType type) => _types.TryGetValue(name, out type!) || BuiltInSchemaContext.Instance.TryGetType(name, out type);
    public bool TryGetElement(QName name, out ISchemaElementDecl declaration) => _elements.TryGetValue(name, out declaration!);
    public bool TryGetAttribute(QName name, out ISchemaAttributeDecl declaration) => _attributes.TryGetValue(name, out declaration!);

    // ---------------------------------------------------------------- documents and evaluation

    public static StaticContext Typed => Xslt.XPath.Evaluation.StaticContext.Default
        .WithLanguageVersion(XPathLanguageVersion.XPath31).WithNamespace("t", Ns).WithSchema(Instance);

    public static StaticContext Untyped => Xslt.XPath.Evaluation.StaticContext.Default.WithLanguageVersion(XPathLanguageVersion.XPath31).WithNamespace("t", Ns);

    /// <summary>
    /// <c>&lt;t:root&gt;</c> with typed children: t:age 42 (Age), t:age nilled, t:sizes "1 2 3" (Sizes), t:val 7 and t:val 2020-01-02 (IntOrDate),
    /// t:price 9.50 (Money, @cur Code), t:note mixed (Notes), t:person (Person, element-only), t:empty (Empty), t:qn "t:abc" (Qn), plain untyped t:plain.
    /// </summary>
    public static XdmNode TypedDocument()
    {
        var s = Instance;
        var b = new XdmTreeBuilder();
        b.StartElement(Q("root"));
        b.Namespace("t", Ns);
        Leaf(b, "age", "42", s.Age);
        b.StartElement(Q("age")); b.AnnotateCurrentElement(s.Age, nilled: true); b.EndElement();
        Leaf(b, "sizes", "1 2 3", s.Sizes);
        Leaf(b, "val", "7", s.IntOrDate);
        Leaf(b, "val", "2020-01-02", s.IntOrDate);
        b.StartElement(Q("price")); b.Attribute(new QName("", "cur"), "USD"); b.AnnotateLastAttribute(s.Code); b.Text("9.50"); b.AnnotateCurrentElement(s.Money); b.EndElement();
        b.StartElement(Q("note")); b.Text("mixed "); b.StartElement(Q("b")); b.Text("bold"); b.EndElement(); b.Text(" text"); b.AnnotateCurrentElement(s.Notes); b.EndElement();
        b.StartElement(Q("person")); b.StartElement(Q("name")); b.Text("Ann"); b.EndElement(); b.AnnotateCurrentElement(s.Person); b.EndElement();
        b.StartElement(Q("employee")); b.StartElement(Q("name")); b.Text("Bob"); b.EndElement(); b.AnnotateCurrentElement(s.Employee); b.EndElement();
        b.StartElement(Q("empty")); b.Attribute(new QName("", "id"), "ab"); b.AnnotateLastAttribute(s.Code); b.AnnotateCurrentElement(s.Empty); b.EndElement();
        Leaf(b, "qn", "t:abc", s.Qn);
        b.StartElement(Q("plain")); b.Text("5"); b.EndElement();
        b.EndElement();
        return b.Complete().Root;
    }

    private static void Leaf(XdmTreeBuilder b, string name, string text, ISchemaType type)
    {
        b.StartElement(Q(name));
        b.Text(text);
        b.AnnotateCurrentElement(type);
        b.EndElement();
    }

    public static ISequence Eval(string xpath, INode? context = null, StaticContext? sc = null)
    {
        var expr = XPathExpression.Compile(xpath, sc ?? Typed);
        return expr.Evaluate(new DynamicContext(context));
    }

    public static string Code_(string xpath, INode? context = null, StaticContext? sc = null)
    {
        try { Eval(xpath, context, sc); }
        catch (XPathDynamicException e) { return e.ErrorCode; }
        catch (XPathStaticException e) { return e.ErrorCode; }
        return "NO-ERROR";
    }

    public static string Str(ISequence s) => string.Join(" ", Enumerable.Range(0, s.Count).Select(i => s[i].StringValue));
}
