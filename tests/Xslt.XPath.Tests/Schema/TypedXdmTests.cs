using Xslt.XPath.Evaluation;
using Xslt.XPath.Parsing;
using Xslt.XPath.Schema;
using Xslt.XPath.Xdm;
using Xslt.XPath.Xdm.Nodes;
using static Xslt.XPath.Tests.Schema.TestSchema;

namespace Xslt.XPath.Tests.Schema;

/// <summary>Typed values, atomization, fn:data and fn:nilled over trees annotated with the programmatic test schema (SC6).</summary>
public class TypedAtomizationTests
{
    private static readonly XdmNode Doc = TypedDocument();
    private static string S(string xpath) => Str(Eval(xpath, Doc));
    private static string E(string xpath) => Code_(xpath, Doc);

    [Fact] public void Atomic_typed_value_is_the_validated_value() => Assert.Equal("true", S("data(t:root/t:age[1]) instance of xs:integer"));
    [Fact] public void Typed_value_keeps_the_schema_type_label() => Assert.Equal("true false", S("(data(t:root/t:age[1]) instance of t:Age, data(t:root/t:age[1]) instance of t:Adult)"));
    [Fact] public void Arithmetic_on_a_typed_element() => Assert.Equal("43", S("t:root/t:age[1] + 1"));
    [Fact] public void Value_comparison_on_a_typed_element() => Assert.Equal("true", S("t:root/t:age[1] eq 42"));
    [Fact] public void Nilled_element_has_the_empty_typed_value() => Assert.Equal("0", S("count(data(t:root/t:age[2]))"));
    [Fact] public void Nilled_function() => Assert.Equal("false true", S("(nilled(t:root/t:age[1]), nilled(t:root/t:age[2]))"));
    [Fact] public void Nilled_of_non_elements_is_empty() => Assert.Equal("0", S("count(nilled(t:root/t:price/@cur))"));
    [Fact] public void Nilled_of_an_untyped_element_is_false() => Assert.Equal("false", S("nilled(t:root/t:plain)"));
    [Fact] public void Nilled_without_argument() => Assert.Equal("true", S("t:root/t:age[2]/nilled()"));
    [Fact] public void Sum_skips_the_nilled_element() => Assert.Equal("42", S("sum(t:root/t:age)"));

    [Fact] public void List_type_atomizes_to_several_values() => Assert.Equal("1 2 3", S("data(t:root/t:sizes)"));
    [Fact] public void List_items_carry_the_item_type_label() => Assert.Equal("true", S("data(t:root/t:sizes)[1] instance of t:Age"));
    [Fact] public void General_comparison_over_a_list_value() => Assert.Equal("true false", S("(t:root/t:sizes = 2, t:root/t:sizes = 9)"));
    [Fact] public void Aggregates_over_a_list_value() => Assert.Equal("6 3", S("(sum(t:root/t:sizes), count(data(t:root/t:sizes)))"));
    [Fact] public void Singleton_operator_on_a_list_value_is_a_type_error() => Assert.Equal("XPTY0004", E("t:root/t:sizes eq 1"));
    [Fact] public void Value_comparison_with_a_nilled_element_is_empty() => Assert.Equal("0", S("count(t:root/t:age[2] eq 1)"));
    [Fact] public void Singleton_function_argument_from_a_nilled_element_is_empty() => Assert.Equal("0", S("count(xs:integer(t:root/t:age[2]))"));
    [Fact] public void Zero_argument_data_expands_lists() => Assert.Equal("3", S("count(t:root/t:sizes/data())"));
    [Fact] public void Data_of_an_array_of_typed_nodes_expands_lists() => Assert.Equal("3", S("count(data([t:root/t:sizes]))"));

    [Fact] public void Union_typed_value_is_the_value_of_the_accepting_member() => Assert.Equal("true true", S("(data(t:root/t:val[1]) instance of xs:integer, data(t:root/t:val[2]) instance of xs:date)"));
    [Fact] public void Union_values_are_instances_of_the_union() => Assert.Equal("true true", S("(data(t:root/t:val[1]) instance of t:IntOrDate, data(t:root/t:val[2]) instance of t:IntOrDate)"));
    [Fact] public void Union_date_member_supports_date_arithmetic() => Assert.Equal("2020-01-03", S("string(xs:date(t:root/t:val[2]) + xs:dayTimeDuration('P1D'))"));

    [Fact] public void Simple_content_complex_type_atomizes_by_its_simple_type() => Assert.Equal("19 true", S("(t:root/t:price * 2, data(t:root/t:price) instance of xs:decimal)"));
    [Fact] public void Typed_attribute_value() => Assert.Equal("USD true", S("(data(t:root/t:price/@cur), data(t:root/t:price/@cur) instance of t:Code)"));
    [Fact] public void Mixed_content_atomizes_as_untyped_atomic() => Assert.Equal("mixed bold text true", S("(data(t:root/t:note), data(t:root/t:note) instance of xs:untypedAtomic)"));
    [Fact] public void Element_only_content_has_no_typed_value() => Assert.Equal("FOTY0012", E("data(t:root/t:person)"));
    [Fact] public void Element_only_content_in_a_comparison_is_FOTY0012() => Assert.Equal("FOTY0012", E("t:root/t:person = 'x'"));
    [Fact] public void String_value_of_element_only_content_is_still_available() => Assert.Equal("Ann", S("string(t:root/t:person)"));
    [Fact] public void Empty_content_has_the_empty_typed_value() => Assert.Equal("0", S("count(data(t:root/t:empty))"));
    [Fact] public void Untyped_node_in_a_typed_tree_stays_untyped_atomic() => Assert.Equal("true", S("data(t:root/t:plain) instance of xs:untypedAtomic"));
    [Fact] public void QName_typed_value_uses_the_in_scope_namespaces() => Assert.Equal("abc urn:t true", S("(local-name-from-QName(data(t:root/t:qn)), namespace-uri-from-QName(data(t:root/t:qn)), data(t:root/t:qn) eq xs:QName('t:abc'))"));
    [Fact] public void Document_node_is_untyped_atomic() => Assert.Equal("true", S("data(/) instance of xs:untypedAtomic"));

    [Fact]
    public void AtomizeInto_appends_every_value_of_a_list()
    {
        var node = (XdmNode)Eval("t:root/t:sizes", Doc)[0];
        var b = new Seq.Builder();
        Atomics.AtomizeInto(node, ref b);
        Assert.Equal(3, b.ToSequence().Count);
    }

    [Fact]
    public void AtomizeInto_of_a_nilled_element_appends_nothing()
    {
        var node = (XdmNode)Eval("t:root/t:age[2]", Doc)[0];
        var b = new Seq.Builder();
        Atomics.AtomizeInto(node, ref b);
        Assert.Equal(0, b.Count);
    }

    [Fact]
    public void TypedValue_of_a_single_valued_node_is_labelled()
    {
        var node = (XdmNode)Eval("t:root/t:age[1]", Doc)[0];
        var v = node.TypedValue;
        Assert.IsType<XsAnnotated>(v);
        Assert.Equal("Age", XsAnnotated.AnnotationOf(v)!.Name.Local);
        Assert.Equal("42", v.StringValue);
    }

    [Fact]
    public void Untyped_documents_are_unaffected()
    {
        var doc = XdmTreeBuilder.Parse("<r><a>1 2</a><b/></r>").Root;
        Assert.Equal("1 2", Str(Eval("data(r/a)", doc, Typed)));
        Assert.Equal("1", Str(Eval("count(data(r/a))", doc, Typed)));
        Assert.Equal("false", Str(Eval("nilled(r/b)", doc, Typed)));
        Assert.IsType<XsUntypedAtomic>(((XdmNode)Eval("r/a", doc, Typed)[0]).TypedValue);
    }
}

/// <summary><c>instance of</c>, <c>treat as</c>, node kind tests with annotations and the schema kind tests (SC6).</summary>
public class SchemaSequenceTypeTests
{
    private static readonly XdmNode Doc = TypedDocument();
    private static string S(string xpath) => Str(Eval(xpath, Doc));
    private static string E(string xpath, StaticContext? sc = null) => Code_(xpath, Doc, sc);

    [Theory]
    [InlineData("t:root/t:person instance of element(t:person, t:Person)", "true")]
    [InlineData("t:root/t:person instance of element(*, t:Person)", "true")]
    [InlineData("t:root/t:person instance of element(*, t:Employee)", "false")]
    [InlineData("t:root/t:employee instance of element(*, t:Person)", "true")]
    [InlineData("t:root/t:employee instance of element(t:employee, t:Employee)", "true")]
    [InlineData("t:root/t:person instance of element(*, xs:anyType)", "true")]
    [InlineData("t:root/t:plain instance of element(t:plain, xs:untyped)", "true")]
    [InlineData("t:root/t:plain instance of element(*, t:Person)", "false")]
    [InlineData("t:root/t:age[1] instance of element(t:age, t:Age)", "true")]
    [InlineData("t:root/t:age[1] instance of element(t:age, xs:integer)", "true")]
    [InlineData("t:root/t:age[1] instance of element(t:age, t:Adult)", "false")]
    [InlineData("t:root/t:age[2] instance of element(t:age, t:Age)", "false")]
    [InlineData("t:root/t:age[2] instance of element(t:age, t:Age?)", "true")]
    [InlineData("t:root/t:age[2] instance of element(t:age)", "true")]
    [InlineData("t:root/t:price/@cur instance of attribute(cur, t:Code)", "true")]
    [InlineData("t:root/t:price/@cur instance of attribute(*, xs:string)", "true")]
    [InlineData("t:root/t:price/@cur instance of attribute(*, t:Age)", "false")]
    public void Annotated_nodes_against_element_and_attribute_tests(string xpath, string expected) => Assert.Equal(expected, S(xpath));

    [Theory]
    [InlineData("t:root/t:person instance of schema-element(t:person)", "true")]
    [InlineData("t:root/t:employee instance of schema-element(t:person)", "true")]
    [InlineData("t:root/t:person instance of schema-element(t:employee)", "false")]
    [InlineData("t:root/t:note instance of schema-element(t:person)", "false")]
    [InlineData("t:root/t:age[1] instance of schema-element(t:age)", "true")]
    [InlineData("t:root/t:age[2] instance of schema-element(t:age)", "true")]
    [InlineData("t:root/t:empty/@id instance of schema-attribute(id)", "true")]
    [InlineData("t:root/t:price/@cur instance of schema-attribute(id)", "false")]
    [InlineData("count(t:root/schema-element(t:person))", "2")]
    [InlineData("count(t:root/element(*, t:Person))", "2")]
    [InlineData("count(t:root/element(*, t:Employee))", "1")]
    [InlineData("count(t:root/t:empty/attribute::schema-attribute(id))", "1")]
    [InlineData("count(t:root/*[. instance of schema-element(t:age)])", "2")]
    public void Schema_kind_tests_and_steps(string xpath, string expected) => Assert.Equal(expected, S(xpath));

    [Fact]
    public void Document_node_with_schema_element()
    {
        var b = new XdmTreeBuilder();
        b.StartElement(Q("person")); b.AnnotateCurrentElement(Instance.Person); b.EndElement();
        var doc = b.Complete().Root;
        Assert.Equal("true", Str(Eval(". instance of document-node(schema-element(t:person))", doc)));
        Assert.Equal("true", Str(Eval(". instance of document-node(element(*, t:Person))", doc)));
        Assert.Equal("false", Str(Eval(". instance of document-node(schema-element(t:age))", doc)));
    }

    [Fact]
    public void Schema_element_for_an_undeclared_name_is_XPST0008()
    {
        Assert.Equal("XPST0008", E("t:root instance of schema-element(t:nosuch)"));
        Assert.Equal("XPST0008", E("t:root instance of schema-attribute(nosuch)"));
    }

    [Fact]
    public void Without_a_schema_the_schema_kind_tests_are_still_XPST0008()
    {
        Assert.Equal("XPST0008", E("t:root instance of schema-element(t:person)", Untyped));
        Assert.Equal("XPST0008", E("t:root instance of document-node(schema-element(t:person))", Untyped));
    }

    [Fact]
    public void Unknown_type_in_an_element_test_is_XPST0008_only_with_a_schema()
    {
        Assert.Equal("XPST0008", E("t:root instance of element(*, t:Nope)"));
        Assert.Equal("XPST0008", E("t:root/element(*, t:Nope)"));
        Assert.Equal("XPST0008", E("t:root/attribute::attribute(*, t:Nope)"));
        Assert.Equal("XPST0008", E(". instance of document-node(element(*, t:Nope))"));
        Assert.Equal("NO-ERROR", E("t:root instance of element(*, t:Nope)", Untyped));   // as before: never matches
    }

    [Fact]
    public void Annotated_trees_without_a_schema_context_still_answer_built_in_type_tests()
    {
        Assert.Equal("true false", Str(Eval("(t:root/t:price instance of element(*, xs:anyType), t:root/t:person instance of element(*, xs:string))", Doc, Untyped)));
    }

    [Theory]
    [InlineData("data(t:root/t:age[1]) instance of t:Age", "true")]
    [InlineData("data(t:root/t:age[1]) instance of t:Age?", "true")]
    [InlineData("xs:integer(5) instance of t:Age", "false")]
    [InlineData("data(t:root/t:age[1]) instance of t:Adult", "false")]
    [InlineData("t:Adult('20') instance of t:Age", "true")]
    [InlineData("t:Adult('20') instance of xs:integer", "true")]
    [InlineData("t:Adult('20') instance of xs:decimal", "true")]
    [InlineData("t:Adult('20') instance of xs:string", "false")]
    [InlineData("t:Adult('20') instance of xs:anyAtomicType", "true")]
    [InlineData("xs:integer(5) instance of t:IntOrDate", "true")]
    [InlineData("xs:date('2020-01-01') instance of t:IntOrDate", "true")]
    [InlineData("'x' instance of t:IntOrDate", "false")]
    [InlineData("t:Code('ab') instance of t:Kind", "true")]
    [InlineData("data(t:root/t:sizes) instance of t:Age+", "true")]
    [InlineData("data(t:root/t:sizes) instance of t:Adult+", "false")]
    [InlineData("(1, 2) instance of t:Age*", "false")]
    [InlineData("() instance of t:Age?", "true")]
    public void Atomic_values_against_user_types(string xpath, string expected) => Assert.Equal(expected, S(xpath));

    [Theory]
    [InlineData("1 instance of t:Sizes")]          // a list type is not an item type
    [InlineData("1 instance of t:Person")]         // nor is a complex type
    [InlineData("1 instance of t:Nope")]
    public void Types_that_are_not_atomic_or_union_item_types_are_XPST0051(string xpath) => Assert.Equal("XPST0051", E(xpath));

    [Fact] public void Unknown_user_type_without_a_schema_is_XPST0051() => Assert.Equal("XPST0051", E("1 instance of t:Age", Untyped));
    [Fact] public void Treat_as_a_user_type() => Assert.Equal("42", S("string(data(t:root/t:age[1]) treat as t:Age)"));
    [Fact] public void Treat_as_a_user_type_fails_for_a_plain_value() => Assert.Equal("XPDY0050", E("5 treat as t:Age"));

    [Fact]
    public void Function_conversion_accepts_a_labelled_value()
    {
        Assert.Equal("42", S("(function($a as t:Age) { $a })(data(t:root/t:age[1]))"));
        Assert.Equal("42", S("(function($a as t:Age) { $a })(t:root/t:age[1])"));   // atomization of the typed node
        Assert.Equal("true", S("(function($a as t:Age) { $a instance of t:Age })(t:root/t:age[1])"));
    }

    [Fact]
    public void Function_conversion_rejects_values_of_other_types()
    {
        Assert.Equal("XPTY0004", E("(function($a as t:Age) { $a })(5)"));
        Assert.Equal("XPTY0004", E("(function($a as t:Age) { $a })('7')"));
        Assert.Equal("XPTY0004", E("(function($a as t:Adult) { $a })(data(t:root/t:age[1]))"));
    }

    [Fact]
    public void Function_conversion_casts_untyped_atomic_to_the_user_type()
    {
        Assert.Equal("5 true", S("(function($a as t:Age) { ($a, $a instance of t:Age) })(t:root/t:plain)"));
        Assert.Equal("XPTY0004", E("(function($a as t:Age) { $a })(xs:untypedAtomic('200'))"));
    }

    [Fact]
    public void Function_conversion_to_a_union_type()
    {
        Assert.Equal("7 true", S("(function($a as t:IntOrDate) { ($a, $a instance of xs:integer) })(xs:untypedAtomic('7'))"));
        Assert.Equal("XPTY0004", E("(function($a as t:IntOrDate) { $a })('7')"));
    }

    [Fact]
    public void Function_conversion_to_a_kind_test_with_annotations()
    {
        Assert.Equal("Bob", S("(function($e as element(*, t:Person)) { string($e) })(t:root/t:employee)"));
        Assert.Equal("XPTY0004", E("(function($e as element(*, t:Employee)) { string($e) })(t:root/t:person)"));
        Assert.Equal("Ann", S("(function($e as schema-element(t:person)) { string($e) })(t:root/t:person)"));
    }

    [Fact]
    public void Function_signature_subtyping_uses_the_schema()
    {
        // function(t:Age) is a supertype of function(t:Adult)? No: parameters are contravariant, so a function taking t:Age is also a function(t:Adult).
        Assert.Equal("true", S("(function($a as t:Age) { $a }) instance of function(t:Adult) as item()*"));
        Assert.Equal("false", S("(function($a as t:Adult) { $a }) instance of function(t:Age) as item()*"));
        Assert.Equal("true", S("(function($e as element(*, t:Person)) { 1 }) instance of function(element(*, t:Employee)) as item()*"));
    }

    [Fact]
    public void Typeswitch_over_user_types_in_xquery_style_path()
    {
        // instance of on a sequence of mixed typed items
        Assert.Equal("true", S("(data(t:root/t:age[1]), t:Adult('30')) instance of t:Age+"));
    }
}

/// <summary><c>cast</c>, <c>castable</c> and constructor functions for user-defined atomic, list and union types (SC6).</summary>
public class SchemaCastTests
{
    private static string S(string xpath) => Str(Eval(xpath, null));
    private static string E(string xpath, StaticContext? sc = null) => Code_(xpath, null, sc);

    [Theory]
    [InlineData("'42' cast as t:Age", "42")]
    [InlineData("' 42 ' cast as t:Age", "42")]
    [InlineData("('42' cast as t:Age) instance of t:Age", "true")]
    [InlineData("('42' cast as t:Age) instance of xs:integer", "true")]
    [InlineData("xs:untypedAtomic('7') cast as t:Age", "7")]
    [InlineData("5.0 cast as t:Age", "5")]
    [InlineData("5 cast as t:Age", "5")]
    [InlineData("'abc' cast as t:Code", "abc")]
    [InlineData("5 cast as t:Code", "5")]
    [InlineData("'42' castable as t:Age", "true")]
    [InlineData("'200' castable as t:Age", "false")]
    [InlineData("'x' castable as t:Age", "false")]
    [InlineData("xs:date('2020-01-01') castable as t:Age", "false")]
    [InlineData("() castable as t:Age?", "true")]
    [InlineData("() castable as t:Age", "false")]
    [InlineData("count(() cast as t:Age?)", "0")]
    [InlineData("('20' cast as t:Adult) instance of t:Age", "true")]
    [InlineData("'17' castable as t:Adult", "false")]
    public void Atomic_user_types(string xpath, string expected) => Assert.Equal(expected, S(xpath));

    [Fact]
    public void Failing_casts_have_the_right_codes()
    {
        Assert.Equal("FORG0001", E("'200' cast as t:Age"));
        Assert.Equal("FORG0001", E("'x' cast as t:Age"));
        Assert.Equal("FORG0001", E("'abcd' cast as t:Code"));
        Assert.Equal("XPTY0004", E("xs:date('2020-01-01') cast as t:Age"));
        Assert.Equal("XPTY0004", E("() cast as t:Age"));
        Assert.Equal("XPTY0004", E("(1, 2) cast as t:Age"));
    }

    [Theory]
    [InlineData("t:Age('7')", "7")]
    [InlineData("t:Age(7)", "7")]
    [InlineData("count(t:Age(()))", "0")]
    [InlineData("t:Age('7') instance of t:Age", "true")]
    [InlineData("t:Age('7') + 1", "8")]
    [InlineData("t:Adult(' 20 ') instance of t:Age", "true")]
    [InlineData("(t:Age#1)('9') instance of t:Age", "true")]
    [InlineData("for-each(('1', '2'), t:Age#1) = (2)", "true")]
    public void Constructor_functions(string xpath, string expected) => Assert.Equal(expected, S(xpath));

    [Fact]
    public void Constructor_function_errors()
    {
        Assert.Equal("FORG0001", E("t:Age('x')"));
        Assert.Equal("FORG0001", E("t:Age('151')"));
        Assert.Equal("XPTY0004", E("t:Age((1, 2))"));
        Assert.Equal("XPST0017", E("t:Age('1', '2')"));
        Assert.Equal("XPST0017", E("t:Age('1')", Untyped));     // no schema: an unknown function, as before
        Assert.Equal("XPST0017", E("t:Person('1')"));           // a complex type has no constructor function
    }

    [Theory]
    [InlineData("count('1 2 3' cast as t:Sizes)", "3")]
    [InlineData("'1 2 3' cast as t:Sizes", "1 2 3")]
    [InlineData("count(t:Sizes('1 2'))", "2")]
    [InlineData("('1 2' cast as t:Sizes)[1] instance of t:Age", "true")]
    [InlineData("'1 200' castable as t:Sizes", "false")]
    [InlineData("'1 2' castable as t:Sizes", "true")]
    [InlineData("1 castable as t:Sizes", "false")]
    public void List_types(string xpath, string expected) => Assert.Equal(expected, S(xpath));

    [Fact]
    public void Casting_a_non_string_to_a_list_type_is_a_type_error() => Assert.Equal("XPTY0004", E("1 cast as t:Sizes"));

    [Theory]
    [InlineData("('7' cast as t:IntOrDate) instance of xs:integer", "true")]
    [InlineData("('2020-01-02' cast as t:IntOrDate) instance of xs:date", "true")]
    [InlineData("'x' castable as t:IntOrDate", "false")]
    [InlineData("(xs:date('2020-01-02') cast as t:IntOrDate) instance of xs:date", "true")]
    [InlineData("(5 cast as t:IntOrDate) instance of xs:integer", "true")]
    [InlineData("(5 cast as t:Kind) instance of t:Code", "true")]
    [InlineData("t:IntOrDate('7') instance of xs:integer", "true")]
    public void Union_types(string xpath, string expected) => Assert.Equal(expected, S(xpath));

    [Fact] public void Cast_to_a_qname_type_uses_the_static_namespaces() => Assert.Equal("true abc", S("(t:Qn('t:abc') instance of xs:QName, local-name-from-QName(t:Qn('t:abc')))"));

    [Fact]
    public void Static_errors_for_bad_targets()
    {
        Assert.Equal("XPST0051", E("1 cast as t:Person"));
        Assert.Equal("XPST0051", E("1 castable as t:Person"));
        Assert.Equal("XPST0051", E("1 cast as t:Nope"));
        Assert.Equal("XPST0051", E("'1' cast as t:Age", Untyped));   // no schema in scope: as before
    }

    [Fact]
    public void List_and_union_targets_are_not_allowed_in_xpath_2_0()
    {
        var sc20 = Typed.WithLanguageVersion(XPathLanguageVersion.XPath20);
        Assert.Equal("XPST0051", E("'1 2' cast as t:Sizes", sc20));
        Assert.Equal("XPST0051", E("'1' cast as t:IntOrDate", sc20));
        Assert.Equal("NO-ERROR", E("'1' cast as t:Age", sc20));
    }

    [Fact]
    public void XQuery_reports_an_unknown_cast_target_as_XQST0052()
    {
        var xq = Typed.WithLanguageVersion(XPathLanguageVersion.XQuery31);
        Assert.Equal("XQST0052", E("1 cast as t:Person", xq));
    }
}

/// <summary>
/// A label (<see cref="XsAnnotated"/>) must never change what an operator or function computes: every expression is evaluated twice, with the
/// labelled value and with the plain value of the same type, and must give the same result or the same error (SC6, "XsAnnotated leakage").
/// </summary>
public class AnnotatedValueLeakTests
{
    private static readonly QName V = new("", "v");

    private static string Run(string xpath, IAtomicValue value)
    {
        var expr = XPathExpression.Compile(xpath, Typed.WithoutVariableCheck());
        try { return Str(expr.Evaluate(new DynamicContext(null).SetVariable(V, value))); }
        catch (XPathDynamicException e) { return "ERR:" + e.ErrorCode; }
    }

    private static IAtomicValue Labelled(string expr, string type)
    {
        var plain = (IAtomicValue)Eval(expr, null)[0];
        return new XsAnnotated(plain, Instance.TryGetType(Q(type), out var t) ? t : throw new InvalidOperationException(type));
    }

    public static IEnumerable<object[]> NumericExpressions() => new[]
    {
        "$v + 1", "1 + $v", "$v - 1", "$v * 2", "$v div 2", "$v idiv 5", "$v mod 5", "-$v", "+$v", "$v = 42", "42 = $v", "$v != 41", "$v eq 42", "$v lt 50", "$v ge 42",
        "$v instance of xs:integer", "$v instance of xs:decimal", "$v instance of xs:anyAtomicType", "$v instance of xs:string", "$v instance of xs:numeric", "string($v)", "string-length($v)", "number($v)", "abs($v)", "xs:string($v)",
        "xs:double($v)", "xs:decimal($v)", "xs:integer($v)", "xs:float($v)", "$v cast as xs:string", "$v cast as xs:double", "$v castable as xs:byte", "boolean($v)", "not($v)",
        "if ($v) then 1 else 0", "($v, 1, 2)[. = 42]", "sum(($v, 1))", "min(($v, 50))", "max(($v, 50))", "avg(($v, 2))", "count(($v, $v))", "distinct-values(($v, 42))",
        "index-of((1, 42), $v)", "deep-equal($v, 42)", "deep-equal(($v, 1), (42, 1))", "$v to 44", "(1 to 50)[. = $v]", "format-number($v, '#,##0.00')", "string-join(($v, $v), ',')",
        "(10, 20, 30)[$v - 41]", "concat('a', $v)", "round($v)", "ceiling($v)", "floor($v)", "round($v, -1)", "sort(($v, 3))", "reverse(($v, 3))", "subsequence((1, 2, 3), $v - 40)",
        "map { $v : 'x' }(42)", "map { 42 : 'x' }($v)", "[10, 20, 30]($v - 40)", "for $i in 1 to 3 return $i + $v", "some $i in (1, 42) satisfies $i = $v", "every $i in ($v, 42) satisfies $i = 42",
        "($v, 1)[. instance of xs:integer]", "sort(($v, 1), (), function($x) { $x })", "array:sort([$v, 1])?1",
        "xs:integer($v) = $v", "$v = ($v, 1)", "min(($v, $v))", "for-each(($v, 1), function($i) { $i + 1 })", "fold-left(($v, 1), 0, function($a, $b) { $a + $b })",
        "filter(($v, 1), function($i) { $i gt 1 })", "($v, 1) => sort()", "$v ! (. + 1)", "data($v)", "string(data($v))", "xs:untypedAtomic($v)", "codepoints-to-string(($v + 23))", "(1, 2, 3)[position() = $v - 40]", "$v castable as xs:string",
        "($v, 7) ! xs:integer(.)", "exists($v)", "empty($v)", "head(($v, 2))", "tail(($v, 2))", "fn:round-half-to-even($v, -1)", "xs:integer($v) instance of xs:integer", "(1, 2) = ($v, 3)",
        "compare(string($v), '42')", "$v + $v", "(function($a as xs:integer) { $a + 1 })($v)", "(function($a as xs:decimal) { $a + 1 })($v)",
        "(function($a as xs:anyAtomicType) { $a })($v) = 42", "(function($a as xs:string) { $a })($v)", "xs:integer($v) idiv 5", "string-to-codepoints(string($v))",
        "serialize($v)", "string(($v, 1)[1])", "avg(($v, $v))", "number($v) + 1", "($v cast as xs:untypedAtomic) = 42", "$v treat as xs:integer", "$v treat as xs:decimal",
    }.Select(e => new object[] { e });

    [Theory, MemberData(nameof(NumericExpressions))]
    public void Labelled_integer_behaves_like_the_plain_integer(string xpath)
    {
        string plain = Run(xpath, (IAtomicValue)Eval("42", null)[0]);
        string labelled = Run(xpath, Labelled("42", "Age"));
        Assert.Equal(plain, labelled);
        if (!ExpectedErrors.Contains(xpath)) Assert.False(plain.StartsWith("ERR:"), $"the reference run failed, so the row proves nothing: {plain}");
    }

    // Rows whose reference run is an error on purpose.
    private static readonly HashSet<string> ExpectedErrors = ["(function($a as xs:string) { $a })($v)", "string-length($v)"];

    /// <summary>A small labelled integer used directly as a position, index, key or count: the consumers that look at the raw item (not at an atomized value).</summary>
    public static IEnumerable<object[]> PositionalExpressions() => new[]
    {
        "(10, 20, 30)[$v]", "[10, 20, 30]?($v)", "map { 2: 'x' }?($v)", "array:get([10, 20, 30], $v)", "map:get(map { 2: 'x' }, $v)", "$v ! data()", "(10, 20, 30)[position() = $v]",
        "subsequence((10, 20, 30), $v)", "subsequence((10, 20, 30), 1, $v)", "(10, 20, 30)[last() - $v + 1]", "remove((1, 2, 3), $v)", "insert-before((1, 2, 3), $v, 9)",
        "array:size(array:remove([1, 2, 3], $v))", "array:size(array:subarray([1, 2, 3], $v))", "array:size(array:insert-before([1, 2, 3], $v, 9))", "substring('abcd', $v, $v)", "codepoints-to-string($v + 64)",
        "1 to $v", "for $i in 1 to $v return $i * 2", "format-integer($v, 'w')", "round(10 div 3, $v)", "round-half-to-even(1.2345, $v)", "tokenize('a b c', ' ')[$v]",
        "(1, 2, 3)[$v] instance of xs:integer", "exactly-one($v)", "zero-or-one($v)", "one-or-more($v)", "(1 to 5)[. = $v]", "(1 to 5)[. gt $v]", "((1, 2, 3), (4, 5, 6))[$v]",
        "(10, 20, 30) ! (. + $v)", "(10, 20, 30)[. mod $v = 0]", "[1, 2, 3] => array:size() + $v",
        "array:get(array { 5, 6, 7 }, $v)", "(1, 2, 3)[xs:integer($v)]", "head((10, 20, 30)[$v])", "(10, 20, 30)[position() ge $v]", "map { 'a': $v }?a + 1", "[$v, 3]?1 + 1",
        "map:contains(map { 2: 'x' }, $v)", "map:remove(map { 2: 'x', 3: 'y' }, $v) => map:size()",
        "map:put(map { }, $v, 'z')?2", "map:keys(map:entry($v, 'z'))", "index-of((1, 2, 3), $v)", "(1, 2, 3)[. = $v]", "(1, 2, 3)[. = ($v, 7)]", "not(($v, 2) = 2)",
    }.Select(e => new object[] { e });

    [Theory, MemberData(nameof(PositionalExpressions))]
    public void Labelled_small_integer_used_as_position_or_key(string xpath)
    {
        string plain = Run(xpath, (IAtomicValue)Eval("2", null)[0]);
        string labelled = Run(xpath, Labelled("2", "Age"));
        Assert.Equal(plain, labelled);
        Assert.False(plain.StartsWith("ERR:"), $"the reference run failed, so the row proves nothing: {plain}");
    }

    public static IEnumerable<object[]> StringExpressions() => new[]
    {
        "$v = 'abc'", "'abc' = $v", "$v eq 'abc'", "$v lt 'b'", "$v ne 'x'", "string($v)", "string-length($v)", "upper-case($v)", "lower-case($v)", "concat($v, 'x')", "contains($v, 'b')",
        "starts-with($v, 'a')", "ends-with($v, 'c')", "substring($v, 2)", "substring-before($v, 'b')", "substring-after($v, 'b')", "matches($v, 'b')", "replace($v, 'b', 'x')",
        "tokenize($v, 'b')", "translate($v, 'abc', 'xyz')", "normalize-space($v)", "normalize-unicode($v)", "compare($v, 'abd')", "xs:anyURI($v)", "xs:token($v)", "xs:NCName($v)",
        "$v cast as xs:token", "$v cast as xs:untypedAtomic", "$v instance of xs:string", "$v instance of xs:token", "$v instance of xs:anyURI", "distinct-values(($v, 'abc'))",
        "index-of(('abc', 'x'), $v)", "string-to-codepoints($v)", "boolean($v)", "if ($v) then 1 else 0", "string-join(($v, 'z'), '-')", "deep-equal($v, 'abc')", "($v, 'a')[. = 'abc']",
        "max(($v, 'abd'))", "min(($v, 'abd'))", "sort(($v, 'aaa'))", "map { $v : 1 }('abc')", "map { 'abc' : 1 }($v)", "encode-for-uri($v)", "iri-to-uri($v)",
        "(function($a as xs:string) { $a })($v)", "(function($a as xs:anyAtomicType) { $a })($v)", "(function($a as xs:string?) { string-length($a) })($v)", "escape-html-uri($v)",
        "contains-token($v, 'abc')", "codepoint-equal($v, 'abc')", "resolve-uri($v, 'http://x/')", "$v || 'x'", "string(($v, 1)[1])", "xs:string($v) instance of xs:string",
        "fn:format-integer(string-length($v), '0')", "for-each(($v, 'x'), upper-case#1)", "serialize($v)",
        "xs:QName(concat('t:', $v))", "$v castable as xs:NCName", "fn:parse-json('\"' || $v || '\"')", "lower-case(string($v))", "count(($v, $v))",
    }.Select(e => new object[] { e });

    [Theory, MemberData(nameof(StringExpressions))]
    public void Labelled_string_behaves_like_the_plain_string(string xpath)
    {
        string plain = Run(xpath, new XsString("abc"));
        string labelled = Run(xpath, Labelled("'abc'", "Code"));
        Assert.Equal(plain, labelled);
        Assert.False(plain.StartsWith("ERR:"), $"the reference run failed, so the row proves nothing: {plain}");
    }

    [Fact]
    public void Labelled_date_behaves_like_the_plain_date()
    {
        var date = (IAtomicValue)Eval("xs:date('2020-01-02')", null)[0];
        var labelled = new XsAnnotated(date, Instance.Age);   // the label type is irrelevant to the operators
        foreach (var xpath in new[] { "$v + xs:dayTimeDuration('P1D')", "year-from-date($v)", "$v lt xs:date('2021-01-01')", "format-date($v, '[Y]')", "string($v)", "$v cast as xs:dateTime", "xs:gYear($v)", "$v = xs:date('2020-01-02')", "adjust-date-to-timezone($v, ())", "$v - xs:date('2020-01-01')" })
            Assert.Equal(Run(xpath, date), Run(xpath, labelled));
    }

    [Fact]
    public void Labelled_boolean_and_double()
    {
        foreach (var (plain, expr) in new[] { (Eval("true()", null)[0], "true()"), (Eval("1.5e0", null)[0], "1.5e0") })
        {
            var p = (IAtomicValue)plain;
            var l = new XsAnnotated(p, Instance.Age);
            foreach (var xpath in new[] { "boolean($v)", "not($v)", "$v and true()", "if ($v) then 1 else 2", "$v = $v", "string($v)", "$v instance of xs:boolean", "$v instance of xs:double", "number($v) + 1", "sum(($v, 1))" })
                Assert.Equal(Run(xpath, p), Run(xpath, l));
            Assert.NotNull(expr);
        }
    }

    [Fact]
    public void Labelled_value_in_effective_boolean_value()
    {
        var l = Labelled("5", "Age");
        Assert.True(Atomics.EffectiveBooleanValue(l));
        Assert.False(Atomics.EffectiveBooleanValue(Labelled("0", "Age")));
    }
}

/// <summary>Opt-in: without a schema context every behaviour is the one from before SC6.</summary>
public class UntypedBehaviourTests
{
    private static string S(string xpath, INode? ctx = null) => Str(Eval(xpath, ctx, Untyped));

    [Fact]
    public void Built_in_type_names_still_work_without_a_schema()
    {
        Assert.Equal("true", S("5 instance of xs:integer"));
        Assert.Equal("5", S("'5' cast as xs:integer"));
        Assert.Equal("5", S("xs:integer('5')"));
    }

    [Fact]
    public void Parser_without_a_schema_rejects_schema_kind_tests_at_parse_time()
    {
        var ex = Assert.Throws<XPathStaticException>(() => Xslt.XPath.Parsing.XPathParser.Parse("schema-element(a)", version: XPathLanguageVersion.XPath31));
        Assert.Equal("XPST0008", ex.ErrorCode);
        // a non-schema-aware context behaves the same
        ex = Assert.Throws<XPathStaticException>(() => Xslt.XPath.Parsing.XPathParser.Parse("schema-attribute(a)", version: XPathLanguageVersion.XPath31, schema: BuiltInSchemaContext.Instance));
        Assert.Equal("XPST0008", ex.ErrorCode);
    }

    [Fact]
    public void Parser_with_a_schema_produces_the_schema_node_tests()
    {
        var ast = Xslt.XPath.Parsing.XPathParser.Parse("schema-element(t:person)", new Xslt.XPath.Parsing.StaticNamespaces().Add("t", Ns), version: XPathLanguageVersion.XPath31, schema: Instance);
        var step = Assert.IsType<Xslt.XPath.Ast.Path>(ast).Steps[0].AxisStep!.Value;
        Assert.Equal(Xslt.XPath.Ast.NodeTestKind.SchemaElement, step.Test.Kind);
        Assert.Equal(Q("person").Local, step.Test.Name.Local);
    }

    [Fact]
    public void Untyped_trees_have_no_annotations_and_untyped_values()
    {
        var doc = XdmTreeBuilder.Parse("<r a='1'><i>2</i></r>");
        Assert.False(doc.HasTypeAnnotations);
        Assert.Equal("true", S("/r/i instance of element(i, xs:untyped)", doc.Root));
        Assert.Equal("true", S("/r/@a instance of attribute(a, xs:untypedAtomic)", doc.Root));
        Assert.Equal("true", S("data(/r/i) instance of xs:untypedAtomic", doc.Root));
        Assert.Equal("false", S("nilled(/r/i)", doc.Root));
    }

    [Fact]
    public void Typed_value_of_an_untyped_node_is_not_labelled()
    {
        var node = (XdmNode)XdmTreeBuilder.Parse("<a>5</a>").Root.Children.First();
        Assert.IsType<XsUntypedAtomic>(node.TypedValue);
        Assert.IsType<XsUntypedAtomic>(Atomics.AtomizeItem(node));
    }
}
