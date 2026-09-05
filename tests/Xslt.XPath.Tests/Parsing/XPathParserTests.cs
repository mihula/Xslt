using Xslt.XPath.Ast;
using Xslt.XPath.Parsing;
using Xslt.XPath.Xdm;
using Path = Xslt.XPath.Ast.Path;
using Range = Xslt.XPath.Ast.Range;

namespace Xslt.XPath.Tests.Parsing;

public class XPathParserTests
{
    private static Expr P(string s, StaticNamespaces? ns = null) => XPathParser.Parse(s, ns);

    private static string Lit(Expr e) => Assert.IsType<Literal>(e).Value.StringValue;

    private static Path AsPath(string s) => Assert.IsType<Path>(P(s));

    private static Step AxisOf(PathStep ps) => ps.AxisStep!.Value;

    private static string StepName(PathStep ps) => AxisOf(ps).Test.Name.Local;

    private static void AssertBin(Expr e, BinaryOp op, out Expr l, out Expr r)
    {
        var b = Assert.IsType<Binary>(e);
        Assert.Equal(op, b.Op);
        l = b.Left; r = b.Right;
    }

    private static XPathStaticException Err(string s, StaticNamespaces? ns = null) =>
        Assert.Throws<XPathStaticException>(() => P(s, ns));

    // ---------- literals ----------

    [Fact]
    public void Integer_literal()
    {
        var l = Assert.IsType<Literal>(P("42"));
        Assert.Equal(XsType.Integer, l.Value.Type);
        Assert.Equal("42", l.Value.StringValue);
    }

    [Fact]
    public void Decimal_literal()
    {
        var l = Assert.IsType<Literal>(P("3.25"));
        Assert.Equal(XsType.Decimal, l.Value.Type);
        Assert.Equal("3.25", l.Value.StringValue);
    }

    [Fact]
    public void Leading_dot_decimal()
    {
        var l = Assert.IsType<Literal>(P(".5"));
        Assert.Equal(XsType.Decimal, l.Value.Type);
    }

    [Fact]
    public void Double_literal()
    {
        var l = Assert.IsType<Literal>(P("1.5e2"));
        Assert.Equal(XsType.Double, l.Value.Type);
        Assert.Equal("150", l.Value.StringValue);
    }

    [Fact]
    public void Double_literal_negative_exponent()
    {
        Assert.Equal(XsType.Double, Assert.IsType<Literal>(P("2E-1")).Value.Type);
    }

    [Fact]
    public void String_literal_double_quotes()
    {
        Assert.Equal("hi", Lit(P("\"hi\"")));
    }

    [Fact]
    public void String_literal_doubled_quote_escape()
    {
        Assert.Equal("it's", Lit(P("'it''s'")));
        Assert.Equal("say \"x\"", Lit(P("\"say \"\"x\"\"\"")));
    }

    [Fact]
    public void Empty_string_literal()
    {
        var l = Assert.IsType<Literal>(P("''"));
        Assert.Equal(XsType.String, l.Value.Type);
        Assert.Equal("", l.Value.StringValue);
    }

    [Fact]
    public void Range_with_integer_dots_not_decimal()
    {
        var r = Assert.IsType<Range>(P("1 to 3"));
        Assert.Equal("1", Lit(r.From));
        Assert.Equal("3", Lit(r.To));
    }

    // ---------- primaries ----------

    [Fact]
    public void Variable_reference()
    {
        var v = Assert.IsType<VarRef>(P("$x"));
        Assert.Equal("x", v.Name.Local);
        Assert.Equal("", v.Name.Namespace);
    }

    [Fact]
    public void Variable_reference_with_prefix()
    {
        var ns = new StaticNamespaces().Add("p", "urn:p");
        var v = Assert.IsType<VarRef>(P("$p:x", ns));
        Assert.Equal("urn:p", v.Name.Namespace);
    }

    [Fact]
    public void Context_item()
    {
        Assert.IsType<ContextItem>(P("."));
    }

    [Fact]
    public void Empty_sequence()
    {
        var s = Assert.IsType<Sequence>(P("()"));
        Assert.Empty(s.Items);
    }

    [Fact]
    public void Comma_sequence_is_flat_for_three_items()
    {
        var s = Assert.IsType<Sequence>(P("1, 2, 3"));
        Assert.Equal(3, s.Items.Length);
    }

    [Fact]
    public void Parenthesized_expression_unwrapped()
    {
        Assert.IsType<Literal>(P("(1)"));
    }

    [Fact]
    public void Function_call_default_namespace()
    {
        var f = Assert.IsType<FunctionCall>(P("count($x)"));
        Assert.Equal("count", f.Name.Local);
        Assert.Equal(StaticNamespaces.XPathFunctionsNamespace, f.Name.Namespace);
        Assert.Single(f.Args);
    }

    [Fact]
    public void Function_call_no_args()
    {
        var f = Assert.IsType<FunctionCall>(P("last()"));
        Assert.Empty(f.Args);
    }

    [Fact]
    public void Function_call_prefixed()
    {
        var f = Assert.IsType<FunctionCall>(P("fn:concat('a','b')"));
        Assert.Equal(StaticNamespaces.XPathFunctionsNamespace, f.Name.Namespace);
        Assert.Equal(2, f.Args.Length);
    }

    [Fact]
    public void Function_call_custom_default_function_namespace()
    {
        var ns = new StaticNamespaces { DefaultFunctionNamespace = "urn:f" };
        var f = Assert.IsType<FunctionCall>(P("foo()", ns));
        Assert.Equal("urn:f", f.Name.Namespace);
    }

    [Fact]
    public void Function_args_are_exprsingle_so_comma_separates()
    {
        var f = Assert.IsType<FunctionCall>(P("f(1, (2, 3))"));
        Assert.Equal(2, f.Args.Length);
        Assert.IsType<Sequence>(f.Args[1]);
    }

    // ---------- precedence / associativity ----------

    [Fact]
    public void Multiplication_binds_tighter_than_addition()
    {
        AssertBin(P("1 + 2 * 3"), BinaryOp.Add, out var l, out var r);
        Assert.Equal("1", Lit(l));
        AssertBin(r, BinaryOp.Mul, out _, out _);
    }

    [Fact]
    public void Subtraction_is_left_associative()
    {
        AssertBin(P("1 - 2 - 3"), BinaryOp.Sub, out var l, out var r);
        AssertBin(l, BinaryOp.Sub, out _, out _);
        Assert.Equal("3", Lit(r));
    }

    [Fact]
    public void Div_idiv_mod()
    {
        AssertBin(P("8 div 2"), BinaryOp.Div, out _, out _);
        AssertBin(P("8 idiv 2"), BinaryOp.IDiv, out _, out _);
        AssertBin(P("8 mod 2"), BinaryOp.Mod, out _, out _);
    }

    [Fact]
    public void Or_lower_than_and()
    {
        AssertBin(P("a or b and c"), BinaryOp.Or, out _, out var r);
        AssertBin(r, BinaryOp.And, out _, out _);
    }

    [Fact]
    public void And_is_left_associative()
    {
        AssertBin(P("a and b and c"), BinaryOp.And, out var l, out _);
        AssertBin(l, BinaryOp.And, out _, out _);
    }

    [Fact]
    public void Comparison_lower_than_range_and_additive()
    {
        AssertBin(P("1 + 1 = 2"), BinaryOp.GenEq, out var l, out _);
        AssertBin(l, BinaryOp.Add, out _, out _);
    }

    [Theory]
    [InlineData("a = b", BinaryOp.GenEq)]
    [InlineData("a != b", BinaryOp.GenNe)]
    [InlineData("a < b", BinaryOp.GenLt)]
    [InlineData("a <= b", BinaryOp.GenLe)]
    [InlineData("a > b", BinaryOp.GenGt)]
    [InlineData("a >= b", BinaryOp.GenGe)]
    [InlineData("a eq b", BinaryOp.ValEq)]
    [InlineData("a ne b", BinaryOp.ValNe)]
    [InlineData("a lt b", BinaryOp.ValLt)]
    [InlineData("a le b", BinaryOp.ValLe)]
    [InlineData("a gt b", BinaryOp.ValGt)]
    [InlineData("a ge b", BinaryOp.ValGe)]
    [InlineData("a is b", BinaryOp.Is)]
    [InlineData("a << b", BinaryOp.NodeBefore)]
    [InlineData("a >> b", BinaryOp.NodeAfter)]
    public void Comparison_operators(string src, object opArg)
    {
        var op = (BinaryOp)opArg;
        AssertBin(P(src), op, out var l, out var r);
        Assert.IsType<Path>(l);
        Assert.IsType<Path>(r);
    }

    [Fact]
    public void Comparison_is_non_associative()
    {
        Assert.Equal("XPST0003", Err("1 = 2 = 3").ErrorCode);
    }

    [Fact]
    public void Range_binds_looser_than_additive()
    {
        var r = Assert.IsType<Range>(P("1 + 1 to 2 * 3"));
        AssertBin(r.From, BinaryOp.Add, out _, out _);
        AssertBin(r.To, BinaryOp.Mul, out _, out _);
    }

    [Fact]
    public void Union_with_pipe_and_keyword()
    {
        AssertBin(P("a | b"), BinaryOp.Union, out _, out _);
        AssertBin(P("a union b"), BinaryOp.Union, out _, out _);
    }

    [Fact]
    public void Union_is_left_associative()
    {
        AssertBin(P("a | b | c"), BinaryOp.Union, out var l, out _);
        AssertBin(l, BinaryOp.Union, out _, out _);
    }

    [Fact]
    public void Intersect_binds_tighter_than_union()
    {
        AssertBin(P("a | b intersect c"), BinaryOp.Union, out _, out var r);
        AssertBin(r, BinaryOp.Intersect, out _, out _);
    }

    [Fact]
    public void Except_left_associative()
    {
        AssertBin(P("a except b except c"), BinaryOp.Except, out var l, out _);
        AssertBin(l, BinaryOp.Except, out _, out _);
    }

    [Fact]
    public void Union_binds_tighter_than_multiplicative()
    {
        AssertBin(P("a * b | c"), BinaryOp.Mul, out _, out var r);
        AssertBin(r, BinaryOp.Union, out _, out _);
    }

    [Fact]
    public void Unary_minus()
    {
        var u = Assert.IsType<Unary>(P("-1"));
        Assert.True(u.Negate);
    }

    [Fact]
    public void Unary_plus_and_stacked()
    {
        var u = Assert.IsType<Unary>(P("+-1"));
        Assert.False(u.Negate);
        Assert.True(Assert.IsType<Unary>(u.Operand).Negate);
    }

    [Fact]
    public void Unary_binds_tighter_than_multiplication()
    {
        AssertBin(P("-2 * 3"), BinaryOp.Mul, out var l, out _);
        Assert.IsType<Unary>(l);
    }

    [Fact]
    public void Unary_binds_tighter_than_cast()
    {
        var c = Assert.IsType<Cast>(P("-1 cast as xs:integer"));
        Assert.IsType<Unary>(c.Operand);
    }

    [Fact]
    public void Minus_after_name_with_spaces_is_subtraction()
    {
        AssertBin(P("a - b"), BinaryOp.Sub, out _, out _);
    }

    // ---------- type expressions ----------

    [Fact]
    public void Instance_of_atomic()
    {
        var i = Assert.IsType<InstanceOf>(P("$x instance of xs:integer"));
        Assert.Equal("integer", i.Type.AtomicType!.Value.Local);
        Assert.Equal("http://www.w3.org/2001/XMLSchema", i.Type.AtomicType!.Value.Namespace);
        Assert.Equal(' ', i.Type.Occurrence);
    }

    [Theory]
    [InlineData("$x instance of xs:string?", '?')]
    [InlineData("$x instance of xs:string*", '*')]
    [InlineData("$x instance of xs:string+", '+')]
    public void Instance_of_occurrence(string src, char occ)
    {
        Assert.Equal(occ, Assert.IsType<InstanceOf>(P(src)).Type.Occurrence);
    }

    [Fact]
    public void Instance_of_empty_sequence_and_item()
    {
        Assert.True(Assert.IsType<InstanceOf>(P("$x instance of empty-sequence()")).Type.IsEmptySequence);
        var t = Assert.IsType<InstanceOf>(P("$x instance of item()*")).Type;
        Assert.True(t.IsAnyItem);
        Assert.Equal('*', t.Occurrence);
    }

    [Fact]
    public void Instance_of_kind_test()
    {
        var t = Assert.IsType<InstanceOf>(P("$x instance of element(foo)+")).Type;
        Assert.Equal(NodeTestKind.Element, t.KindTest);
        Assert.Equal("foo", t.KindNodeTest!.Value.Name.Local);
        Assert.Equal('+', t.Occurrence);
    }

    [Fact]
    public void Treat_as()
    {
        var t = Assert.IsType<Treat>(P("$x treat as node()"));
        Assert.Equal(NodeTestKind.AnyNode, t.Type.KindTest);
    }

    [Fact]
    public void Cast_as_optional()
    {
        var c = Assert.IsType<Cast>(P("'1' cast as xs:integer?"));
        Assert.True(c.AllowEmpty);
        Assert.Equal("integer", c.Target.Local);
    }

    [Fact]
    public void Castable_as()
    {
        var c = Assert.IsType<Castable>(P("'1' castable as xs:integer"));
        Assert.False(c.AllowEmpty);
    }

    [Fact]
    public void Type_expression_precedence_chain()
    {
        // cast binds tighter than castable, treat, instance of
        var i = Assert.IsType<InstanceOf>(P("1 treat as xs:integer instance of xs:integer"));
        Assert.IsType<Treat>(i.Operand);
        var c = Assert.IsType<Castable>(P("1 cast as xs:string castable as xs:integer"));
        Assert.IsType<Cast>(c.Operand);
    }

    [Fact]
    public void Instance_of_binds_tighter_than_intersect()
    {
        AssertBin(P("a intersect b instance of node()"), BinaryOp.Intersect, out _, out var r);
        Assert.IsType<InstanceOf>(r);
    }

    // ---------- conditionals / quantifiers ----------

    [Fact]
    public void If_expression()
    {
        var i = Assert.IsType<If>(P("if ($a) then 1 else 2"));
        Assert.IsType<VarRef>(i.Cond);
        Assert.Equal("2", Lit(i.Else));
    }

    [Fact]
    public void If_else_nests_to_the_right()
    {
        var i = Assert.IsType<If>(P("if (a) then 1 else if (b) then 2 else 3"));
        Assert.IsType<If>(i.Else);
    }

    [Fact]
    public void If_condition_can_be_sequence_expr()
    {
        var i = Assert.IsType<If>(P("if (1, 2) then 1 else 2"));
        Assert.IsType<Sequence>(i.Cond);
    }

    [Fact]
    public void For_expression_multiple_bindings()
    {
        var f = Assert.IsType<For>(P("for $a in 1 to 3, $b in $a return $a + $b"));
        Assert.Equal(2, f.Bindings.Length);
        Assert.Equal("a", f.Bindings[0].Var.Local);
        Assert.IsType<Range>(f.Bindings[0].In);
        AssertBin(f.Return, BinaryOp.Add, out _, out _);
    }

    [Fact]
    public void Some_and_every()
    {
        var s = Assert.IsType<Quantified>(P("some $x in (1,2) satisfies $x = 1"));
        Assert.False(s.Every);
        var e = Assert.IsType<Quantified>(P("every $x in (1,2), $y in (3) satisfies $x < $y"));
        Assert.True(e.Every);
        Assert.Equal(2, e.Bindings.Length);
    }

    [Fact]
    public void For_return_extends_as_far_as_possible()
    {
        var f = Assert.IsType<For>(P("for $x in a return $x or b"));
        AssertBin(f.Return, BinaryOp.Or, out _, out _);
    }

    // ---------- paths ----------

    [Fact]
    public void Lone_slash_is_rooted_path_without_steps()
    {
        var p = AsPath("/");
        Assert.True(p.Rooted);
        Assert.Null(p.Start);
        Assert.Empty(p.Steps);
    }

    [Fact]
    public void Absolute_path()
    {
        var p = AsPath("/a/b");
        Assert.True(p.Rooted);
        Assert.Equal(2, p.Steps.Length);
        Assert.Equal(Axis.Child, AxisOf(p.Steps[0]).Axis);
        Assert.Equal("b", StepName(p.Steps[1]));
    }

    [Fact]
    public void Relative_single_name_is_path_with_one_step()
    {
        var p = AsPath("a");
        Assert.False(p.Rooted);
        Assert.Null(p.Start);
        Assert.Single(p.Steps);
    }

    [Fact]
    public void Double_slash_expands_to_descendant_or_self()
    {
        var p = AsPath("//a");
        Assert.True(p.Rooted);
        Assert.Equal(2, p.Steps.Length);
        var s0 = AxisOf(p.Steps[0]);
        Assert.Equal(Axis.DescendantOrSelf, s0.Axis);
        Assert.Equal(NodeTestKind.AnyNode, s0.Test.Kind);
        Assert.Equal("a", StepName(p.Steps[1]));
    }

    [Fact]
    public void Double_slash_in_middle()
    {
        var p = AsPath("a//b");
        Assert.False(p.Rooted);
        Assert.Equal(3, p.Steps.Length);
        Assert.Equal(Axis.DescendantOrSelf, AxisOf(p.Steps[1]).Axis);
    }

    [Theory]
    [InlineData("child::a", Axis.Child)]
    [InlineData("descendant::a", Axis.Descendant)]
    [InlineData("attribute::a", Axis.Attribute)]
    [InlineData("self::a", Axis.Self)]
    [InlineData("descendant-or-self::a", Axis.DescendantOrSelf)]
    [InlineData("following-sibling::a", Axis.FollowingSibling)]
    [InlineData("following::a", Axis.Following)]
    [InlineData("parent::a", Axis.Parent)]
    [InlineData("ancestor::a", Axis.Ancestor)]
    [InlineData("preceding-sibling::a", Axis.PrecedingSibling)]
    [InlineData("preceding::a", Axis.Preceding)]
    [InlineData("ancestor-or-self::a", Axis.AncestorOrSelf)]
    public void All_twelve_axes(string src, object axisArg)
    {
        var axis = (Axis)axisArg;
        var p = AsPath(src);
        var s = AxisOf(Assert.Single(p.Steps));
        Assert.Equal(axis, s.Axis);
        Assert.Equal(NodeTestKind.Name, s.Test.Kind);
        Assert.Equal("a", s.Test.Name.Local);
    }

    [Fact]
    public void Attribute_abbreviation()
    {
        var s = AxisOf(Assert.Single(AsPath("@id").Steps));
        Assert.Equal(Axis.Attribute, s.Axis);
        Assert.Equal("id", s.Test.Name.Local);
    }

    [Fact]
    public void Parent_abbreviation()
    {
        var p = AsPath("../a");
        var s0 = AxisOf(p.Steps[0]);
        Assert.Equal(Axis.Parent, s0.Axis);
        Assert.Equal(NodeTestKind.AnyNode, s0.Test.Kind);
    }

    [Fact]
    public void Dot_in_path_is_expression_step_start()
    {
        var p = Assert.IsType<Path>(P("./a"));
        Assert.IsType<ContextItem>(p.Start);
        Assert.Single(p.Steps);
    }

    [Fact]
    public void Predicates_on_steps()
    {
        var s = AxisOf(Assert.Single(AsPath("a[1][@x]").Steps));
        Assert.Equal(2, s.Predicates.Length);
        Assert.IsType<Literal>(s.Predicates[0]);
        Assert.IsType<Path>(s.Predicates[1]);
    }

    [Fact]
    public void Filter_expression_on_primary()
    {
        var f = Assert.IsType<Filter>(P("(1,2,3)[2]"));
        Assert.IsType<Sequence>(f.Primary);
        Assert.Single(f.Predicates);
    }

    [Fact]
    public void Filter_on_variable()
    {
        var f = Assert.IsType<Filter>(P("$x[1][2]"));
        Assert.Equal(2, f.Predicates.Length);
    }

    [Fact]
    public void Variable_start_path()
    {
        var p = Assert.IsType<Path>(P("$x/a"));
        Assert.IsType<VarRef>(p.Start);
        Assert.False(p.Rooted);
        Assert.Equal("a", StepName(Assert.Single(p.Steps)));
    }

    [Fact]
    public void Function_call_start_path()
    {
        var p = Assert.IsType<Path>(P("doc('x')//a"));
        Assert.IsType<FunctionCall>(p.Start);
        Assert.Equal(2, p.Steps.Length);
    }

    [Fact]
    public void Expression_step_after_slash()
    {
        var p = AsPath("a/count(b)");
        Assert.Equal(2, p.Steps.Length);
        Assert.NotNull(p.Steps[0].AxisStep);
        Assert.IsType<FunctionCall>(p.Steps[1].Expression);
    }

    [Fact]
    public void Rooted_path_with_parenthesized_step()
    {
        var p = AsPath("/(a|b)");
        Assert.True(p.Rooted);
        AssertBin(Assert.Single(p.Steps).Expression!, BinaryOp.Union, out _, out _);
    }

    [Fact]
    public void Slash_predicate_filter_step()
    {
        var p = AsPath("a/(b)[1]");
        Assert.IsType<Filter>(p.Steps[1].Expression);
    }

    [Fact]
    public void Path_in_binary_operand()
    {
        AssertBin(P("/a/b = 3"), BinaryOp.GenEq, out var l, out _);
        Assert.True(Assert.IsType<Path>(l).Rooted);
    }

    [Fact]
    public void Slash_followed_by_operator_is_lone_root()
    {
        AssertBin(P("/ = 1"), BinaryOp.GenEq, out var l, out _);
        Assert.Empty(Assert.IsType<Path>(l).Steps);
    }

    // ---------- node tests ----------

    [Fact]
    public void Wildcards()
    {
        Assert.Equal(NodeTestKind.Wildcard, AxisOf(Assert.Single(AsPath("*").Steps)).Test.Kind);
        var ns = AxisOf(Assert.Single(AsPath("*:foo").Steps)).Test;
        Assert.Equal(NodeTestKind.NsWildcard, ns.Kind);
        Assert.Equal("foo", ns.Local);
        var nss = new StaticNamespaces().Add("p", "urn:p");
        var pw = AxisOf(Assert.Single(Assert.IsType<Path>(P("p:*", nss)).Steps)).Test;
        Assert.Equal(NodeTestKind.PrefixWildcard, pw.Kind);
        Assert.Equal("urn:p", pw.Namespace);
    }

    [Fact]
    public void Wildcard_with_axis_and_attribute()
    {
        var s = AxisOf(Assert.Single(AsPath("@*").Steps));
        Assert.Equal(Axis.Attribute, s.Axis);
        Assert.Equal(NodeTestKind.Wildcard, s.Test.Kind);
    }

    [Theory]
    [InlineData("node()", NodeTestKind.AnyNode)]
    [InlineData("text()", NodeTestKind.Text)]
    [InlineData("comment()", NodeTestKind.Comment)]
    [InlineData("processing-instruction()", NodeTestKind.PI)]
    [InlineData("document-node()", NodeTestKind.Document)]
    [InlineData("element()", NodeTestKind.Element)]
    [InlineData("element(*)", NodeTestKind.Element)]
    [InlineData("attribute()", NodeTestKind.Attribute)]
    public void Kind_tests(string src, object kindArg)
    {
        var kind = (NodeTestKind)kindArg;
        var s = AxisOf(Assert.Single(AsPath(src).Steps));
        Assert.Equal(kind, s.Test.Kind);
    }

    [Fact]
    public void Kind_test_attribute_implies_attribute_axis()
    {
        var s = AxisOf(Assert.Single(AsPath("attribute(id)").Steps));
        Assert.Equal(Axis.Attribute, s.Axis);
        Assert.Equal("id", s.Test.Name.Local);
    }

    [Fact]
    public void Element_kind_test_with_name_is_child_axis()
    {
        var s = AxisOf(Assert.Single(AsPath("element(foo)").Steps));
        Assert.Equal(Axis.Child, s.Axis);
        Assert.Equal("foo", s.Test.Name.Local);
    }

    [Fact]
    public void PI_target_name_and_string()
    {
        Assert.Equal("xml-stylesheet", AxisOf(Assert.Single(AsPath("processing-instruction(xml-stylesheet)").Steps)).Test.Name.Local);
        Assert.Equal("t", AxisOf(Assert.Single(AsPath("processing-instruction('t')").Steps)).Test.Name.Local);
    }

    [Fact]
    public void Document_node_with_element_test()
    {
        var s = AxisOf(Assert.Single(AsPath("document-node(element(a))").Steps));
        Assert.Equal(NodeTestKind.Document, s.Test.Kind);
    }

    [Fact]
    public void Document_node_keeps_inner_element_test()
    {
        var t = AxisOf(Assert.Single(AsPath("document-node(element(a))").Steps)).Test;
        Assert.Equal("a", Assert.IsType<NodeTest>(t.ContentTest).Name.Local);
        Assert.Equal(NodeTestKind.Element, t.ContentTest!.Value.Kind);
        Assert.Null(AxisOf(Assert.Single(AsPath("document-node()").Steps)).Test.ContentTest);
        Assert.Null(AxisOf(Assert.Single(AsPath("document-node(element(*))").Steps)).Test.ContentTest!.Value.Name.Local);
    }

    [Fact]
    public void Explicit_axis_is_recorded()
    {
        Assert.True(AxisOf(Assert.Single(AsPath("child::document-node()").Steps)).ExplicitAxis);
        Assert.False(AxisOf(Assert.Single(AsPath("document-node()").Steps)).ExplicitAxis);
        Assert.True(AxisOf(Assert.Single(AsPath("attribute::a").Steps)).ExplicitAxis);
        Assert.False(AxisOf(Assert.Single(AsPath("@a").Steps)).ExplicitAxis);
        Assert.False(AxisOf(Assert.Single(AsPath("a").Steps)).ExplicitAxis);
    }

    [Fact]
    public void Element_test_keeps_type_annotation()
    {
        var ns = new StaticNamespaces();
        var t = AxisOf(Assert.Single(AsPath("element(a, xs:untyped?)").Steps)).Test;
        Assert.Equal("untyped", t.TypeName!.Value.Local);
        Assert.True(t.TypeNillable);
        var u = AxisOf(Assert.Single(AsPath("element(a, xs:untyped)").Steps)).Test;
        Assert.False(u.TypeNillable);
        Assert.Null(AxisOf(Assert.Single(AsPath("element(a)").Steps)).Test.TypeName);
        Assert.Equal("untypedAtomic", AxisOf(Assert.Single(AsPath("attribute(a, xs:untypedAtomic)").Steps)).Test.TypeName!.Value.Local);
    }

    [Fact]
    public void Text_kind_test_on_descendant_axis()
    {
        var p = AsPath("//text()");
        Assert.Equal(NodeTestKind.Text, AxisOf(p.Steps[1]).Test.Kind);
    }

    // ---------- namespaces ----------

    [Fact]
    public void Unprefixed_element_uses_default_element_namespace()
    {
        var ns = new StaticNamespaces { DefaultElementNamespace = "urn:d" };
        var s = AxisOf(Assert.Single(Assert.IsType<Path>(P("a", ns)).Steps));
        Assert.Equal("urn:d", s.Test.Name.Namespace);
    }

    [Fact]
    public void Unprefixed_attribute_has_no_namespace()
    {
        var ns = new StaticNamespaces { DefaultElementNamespace = "urn:d" };
        Assert.Equal("", AxisOf(Assert.Single(Assert.IsType<Path>(P("@a", ns)).Steps)).Test.Name.Namespace);
        Assert.Equal("", AxisOf(Assert.Single(Assert.IsType<Path>(P("attribute::a", ns)).Steps)).Test.Name.Namespace);
    }

    [Fact]
    public void Prefixed_name_resolved()
    {
        var ns = new StaticNamespaces().Add("p", "urn:p");
        var q = AxisOf(Assert.Single(Assert.IsType<Path>(P("p:a", ns)).Steps)).Test.Name;
        Assert.Equal("urn:p", q.Namespace);
        Assert.Equal("p", q.Prefix);
    }

    [Fact]
    public void Predefined_prefixes()
    {
        var q = AxisOf(Assert.Single(AsPath("xml:lang").Steps)).Test.Name;
        Assert.Equal("http://www.w3.org/XML/1998/namespace", q.Namespace);
        Assert.Equal("http://www.w3.org/2001/XMLSchema", Assert.IsType<Cast>(P("1 cast as xs:string")).Target.Namespace);
    }

    [Fact]
    public void Unknown_prefix_gives_XPST0081()
    {
        Assert.Equal("XPST0081", Err("zz:a").ErrorCode);
        Assert.Equal("XPST0081", Err("zz:f()").ErrorCode);
        Assert.Equal("XPST0081", Err("zz:*").ErrorCode);
        Assert.Equal("XPST0081", Err("$zz:v").ErrorCode);
        Assert.Equal("XPST0081", Err("1 cast as zz:t").ErrorCode);
    }

    // ---------- keywords as names ----------

    [Fact]
    public void Keywords_as_element_names_div_div_div()
    {
        AssertBin(P("div div div"), BinaryOp.Div, out var l, out var r);
        Assert.Equal("div", StepName(Assert.Single(Assert.IsType<Path>(l).Steps)));
        Assert.Equal("div", StepName(Assert.Single(Assert.IsType<Path>(r).Steps)));
    }

    [Fact]
    public void Keywords_in_rooted_path()
    {
        var p = AsPath("/if/for");
        Assert.Equal("if", StepName(p.Steps[0]));
        Assert.Equal("for", StepName(p.Steps[1]));
    }

    [Fact]
    public void And_or_as_names()
    {
        AssertBin(P("and and or"), BinaryOp.And, out var l, out var r);
        Assert.Equal("and", StepName(Assert.Single(Assert.IsType<Path>(l).Steps)));
        Assert.Equal("or", StepName(Assert.Single(Assert.IsType<Path>(r).Steps)));
        AssertBin(P("or or and"), BinaryOp.Or, out _, out _);
    }

    [Fact]
    public void Operator_keywords_as_names_in_steps()
    {
        foreach (var kw in new[] { "to", "mod", "idiv", "eq", "union", "intersect", "except", "instance", "cast", "return", "satisfies", "then", "else", "in", "some", "every" })
            Assert.Equal(kw, StepName(Assert.Single(AsPath(kw).Steps)));
    }

    [Fact]
    public void Keyword_function_names_allowed()
    {
        Assert.IsType<FunctionCall>(P("for()"));
        Assert.IsType<FunctionCall>(P("some(1)"));
    }

    [Fact]
    public void Name_with_hyphen_and_dots()
    {
        Assert.Equal("a-b.c", StepName(Assert.Single(AsPath("a-b.c").Steps)));
    }

    [Fact]
    public void Star_as_multiplication_vs_wildcard()
    {
        AssertBin(P("* * *"), BinaryOp.Mul, out var l, out var r);
        Assert.Equal(NodeTestKind.Wildcard, AxisOf(Assert.Single(Assert.IsType<Path>(l).Steps)).Test.Kind);
        Assert.Equal(NodeTestKind.Wildcard, AxisOf(Assert.Single(Assert.IsType<Path>(r).Steps)).Test.Kind);
    }

    [Fact]
    public void For_as_element_name_followed_by_slash()
    {
        var p = AsPath("for/x");
        Assert.Equal("for", StepName(p.Steps[0]));
    }

    // ---------- comments and whitespace ----------

    [Fact]
    public void Comments_are_skipped()
    {
        AssertBin(P("1 (: one :) + (: two :) 2"), BinaryOp.Add, out _, out _);
    }

    [Fact]
    public void Nested_comments()
    {
        Assert.Equal("1", Lit(P("(: a (: b (: c :) :) d :) 1")));
    }

    [Fact]
    public void Comment_between_axis_tokens()
    {
        Assert.Equal(Axis.Child, AxisOf(Assert.Single(AsPath("child (: x :) :: (: y :) a").Steps)).Axis);
    }

    [Fact]
    public void Unterminated_comment_is_error()
    {
        var e = Err("1 (: oops");
        Assert.Equal("XPST0003", e.ErrorCode);
        Assert.Equal(2, e.Position);
    }

    // ---------- errors ----------

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("1 +")]
    [InlineData("(1")]
    [InlineData("1)")]
    [InlineData("a[1")]
    [InlineData("if (1) then 2")]
    [InlineData("for $x in 1")]
    [InlineData("for $x return 1")]
    [InlineData("some $x in 1")]
    [InlineData("'abc")]
    [InlineData("1 2")]
    [InlineData("a b")]
    [InlineData("a !b")]
    [InlineData("foo::a")]
    [InlineData("@")]
    [InlineData("1 instance of")]
    [InlineData("1 cast xs:integer")]
    [InlineData("a//")]
    [InlineData("a/")]
    [InlineData("1a")]
    [InlineData("#")]
    [InlineData("if(1) then 2 else 3 + 1 +")]
    [InlineData("1 + if (a) then 1 else 2")]
    [InlineData("child::foo()")]
    public void Syntax_errors_give_XPST0003(string src)
    {
        var e = Err(src);
        Assert.Equal("XPST0003", e.ErrorCode);
        Assert.True(e.Position >= 0);
    }

    [Fact]
    public void Error_position_points_at_offending_token()
    {
        Assert.Equal(4, Err("1 + )").Position);
        Assert.Equal(2, Err("a b").Position);
    }

    [Fact]
    public void Namespace_axis_parses_with_prefix_name_test()
    {
        var path = Assert.IsType<Xslt.XPath.Ast.Path>(XPathParser.Parse("namespace::a"));
        var step = path.Steps[0].AxisStep!.Value;
        Assert.Equal(Xslt.XPath.Ast.Axis.Namespace, step.Axis);
        Assert.Equal("", step.Test.Name.Namespace);
        Assert.Equal("a", step.Test.Name.Local);
    }

    [Fact]
    public void Null_expression_throws_ArgumentNull()
    {
        Assert.Throws<ArgumentNullException>(() => XPathParser.Parse(null!));
    }

    // ---------- realistic ----------

    [Fact]
    public void Realistic_predicate_expression()
    {
        var p = AsPath("/catalog/book[@price > 10 and starts-with(title, 'X')]/title");
        Assert.Equal(3, p.Steps.Length);
        var preds = AxisOf(p.Steps[1]).Predicates;
        AssertBin(Assert.Single(preds), BinaryOp.And, out var l, out var r);
        AssertBin(l, BinaryOp.GenGt, out _, out _);
        Assert.IsType<FunctionCall>(r);
    }

    [Fact]
    public void Realistic_for_with_if()
    {
        var f = Assert.IsType<For>(P("for $i in 1 to 10 return if ($i mod 2 = 0) then $i else ()"));
        Assert.IsType<If>(f.Return);
    }
}
