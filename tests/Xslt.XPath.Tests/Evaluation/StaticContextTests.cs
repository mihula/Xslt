using Xslt.XPath.Evaluation;
using Xslt.XPath.Functions;
using Xslt.XPath.Parsing;
using Xslt.XPath.Xdm;
using Xslt.XPath.Xdm.Nodes;

namespace Xslt.XPath.Tests.Evaluation;

public class StaticContextTests
{
    private static string Join(XdmSequence s)
    {
        var parts = new List<string>();
        for (int i = 0; i < s.Count; i++) parts.Add(s[i].StringValue);
        return string.Join(" ", parts);
    }

    private static INode Doc(string xml) => X.Parse(xml);

    // ---------------------------------------------------------------- StaticContext basics

    [Fact]
    public void Default_HasStandardBindings()
    {
        var sc = StaticContext.Default;
        Assert.True(sc.Namespaces.TryResolve("fn", out var uri));
        Assert.Equal(StaticNamespaces.XPathFunctionsNamespace, uri);
        Assert.Equal(DynamicContext.CodepointCollation, sc.DefaultCollation);
        Assert.Null(sc.BaseUri);
        Assert.Null(sc.VariableNames);
        Assert.Same(FunctionLibrary.Default, sc.Functions);
    }

    [Fact]
    public void With_ReturnsCopy_OriginalUnchanged()
    {
        var a = StaticContext.Default;
        var b = a.WithNamespace("p", "urn:p").WithBaseUri("file:///x/");
        Assert.False(a.Namespaces.TryResolve("p", out _));
        Assert.True(b.Namespaces.TryResolve("p", out var u));
        Assert.Equal("urn:p", u);
        Assert.Null(a.BaseUri);
        Assert.Equal("file:///x/", b.BaseUri);
    }

    [Fact]
    public void Builder_ProducesImmutableSnapshot()
    {
        var builder = StaticContext.CreateBuilder().AddNamespace("a", "urn:a").BaseUri("urn:base");
        var sc = builder.Build();
        builder.AddNamespace("b", "urn:b");
        Assert.True(sc.Namespaces.TryResolve("a", out _));
        Assert.False(sc.Namespaces.TryResolve("b", out _));
        Assert.Equal("urn:base", sc.BaseUri);
    }

    [Fact]
    public void WithFunction_DoesNotPolluteDefaultLibrary()
    {
        var name = new QName("urn:f", "twice");
        var sc = StaticContext.Default.WithNamespace("f", "urn:f")
            .WithFunction(name, 1, 1, (_, a) => XsInteger.Of(((XsInteger)a[0].ToXdm()[0]).Value * 2));
        Assert.True(sc.Functions.TryGet(name, 1, out _));
        Assert.False(FunctionLibrary.Default.TryGet(name, 1, out _));
    }

    [Fact]
    public void WithVariables_RecordsNames()
    {
        var sc = StaticContext.Default.WithVariableNames("x", "y");
        Assert.NotNull(sc.VariableNames);
        Assert.Contains(new QName("", "x"), sc.VariableNames!);
        Assert.Null(sc.WithoutVariableCheck().VariableNames);
    }

    [Fact]
    public void DynamicContext_DelegatesToStaticContext()
    {
        var sc = StaticContext.Default.WithNamespace("p", "urn:p");
        var ctx = new DynamicContext { Static = sc };
        Assert.Same(sc.Functions, ctx.Functions);
        Assert.Same(sc.Namespaces, ctx.Namespaces);
    }

    [Fact]
    public void DynamicContext_LegacyProperties_StillWork()
    {
        var ctx = new DynamicContext();
        Assert.Null(ctx.Namespaces);
        Assert.Same(FunctionLibrary.Default, ctx.Functions);
        var ns = new StaticNamespaces();
        var lib = FunctionLibrary.CreateDefault();
        ctx.Namespaces = ns; ctx.Functions = lib;
        Assert.Same(ns, ctx.Namespaces);
        Assert.Same(lib, ctx.Functions);
    }

    // ---------------------------------------------------------------- compile once

    [Fact]
    public void Compile_ReusedAcrossContextNodes()
    {
        var e = XPathExpression.Compile("string(@id)");
        var root = Doc(X.Doc);
        var nodes = XPathEvaluator.Evaluate("/root/a", root);
        Assert.Equal(2, nodes.Count);
        Assert.Equal("1", Join(e.Evaluate(nodes[0])));
        Assert.Equal("2", Join(e.Evaluate(nodes[1])));
        Assert.Equal("1", Join(e.Evaluate(nodes[0])));
    }

    [Fact]
    public void Compile_ReusedAcrossDocuments()
    {
        var e = XPathExpression.Compile("count(//a)");
        Assert.Equal("3", Join(e.Evaluate(Doc(X.Doc))));
        Assert.Equal("1", Join(e.Evaluate(Doc("<r><a/></r>"))));
    }

    [Fact]
    public void Compile_VariablesPerEvaluation()
    {
        var sc = StaticContext.Default.WithVariableNames("n");
        var e = XPathExpression.Compile("$n * 2", sc);
        var c1 = new DynamicContext().SetVariable(new QName("", "n"), XsInteger.Of(4));
        var c2 = new DynamicContext().SetVariable(new QName("", "n"), XsInteger.Of(10));
        Assert.Equal("8", Join(e.Evaluate(c1)));
        Assert.Equal("20", Join(e.Evaluate(c2)));
    }

    [Fact]
    public void Compile_NullStaticContextUsesDefault()
    {
        var e = XPathExpression.Compile("1 + 1");
        Assert.Same(StaticContext.Default, e.StaticContext);
        Assert.Equal("2", Join(e.Evaluate(new DynamicContext())));
    }

    [Fact]
    public void Compile_KeepsSourceAndAst()
    {
        var e = XPathExpression.Compile("1 to 3");
        Assert.Equal("1 to 3", e.Source);
        Assert.NotNull(e.Ast);
        Assert.Equal("1 to 3", e.ToString());
    }

    // ---------------------------------------------------------------- static errors

    [Fact]
    public void Compile_UnknownFunction_XPST0017()
    {
        var ex = Assert.Throws<XPathStaticException>(() => XPathExpression.Compile("nosuch(1)"));
        Assert.Equal("XPST0017", ex.ErrorCode);
    }

    [Fact]
    public void Compile_WrongArity_XPST0017()
    {
        var ex = Assert.Throws<XPathStaticException>(() => XPathExpression.Compile("count()"));
        Assert.Equal("XPST0017", ex.ErrorCode);
    }

    [Fact]
    public void Compile_UnknownFunctionNestedInPredicate_XPST0017()
    {
        var ex = Assert.Throws<XPathStaticException>(() => XPathExpression.Compile("/a[nosuch()]"));
        Assert.Equal("XPST0017", ex.ErrorCode);
    }

    [Fact]
    public void Compile_UnboundVariable_XPST0008_WhenVarsDeclared()
    {
        var sc = StaticContext.Default.WithVariableNames("x");
        var ex = Assert.Throws<XPathStaticException>(() => XPathExpression.Compile("$x + $y", sc));
        Assert.Equal("XPST0008", ex.ErrorCode);
    }

    [Fact]
    public void Compile_Variable_NotChecked_WhenNoVarsDeclared()
    {
        var e = XPathExpression.Compile("$late");
        var ctx = new DynamicContext().SetVariable(new QName("", "late"), XsString.Of("ok"));
        Assert.Equal("ok", Join(e.Evaluate(ctx)));
    }

    [Fact]
    public void Compile_ForVariableIsInScope()
    {
        var sc = StaticContext.Default.WithVariableNames();
        var e = XPathExpression.Compile("for $i in 1 to 3 return $i * 2", sc);
        Assert.Equal("2 4 6", Join(e.Evaluate(new DynamicContext())));
    }

    [Fact]
    public void Compile_ForVariableOutOfScope_XPST0008()
    {
        var sc = StaticContext.Default.WithVariableNames();
        var ex = Assert.Throws<XPathStaticException>(() => XPathExpression.Compile("(for $i in 1 to 3 return $i), $i", sc));
        Assert.Equal("XPST0008", ex.ErrorCode);
    }

    [Fact]
    public void Compile_QuantifiedVariableInScope()
    {
        var sc = StaticContext.Default.WithVariableNames();
        var e = XPathExpression.Compile("some $i in (1,2,3) satisfies $i = 2", sc);
        Assert.Equal("true", Join(e.Evaluate(new DynamicContext())));
    }

    [Fact]
    public void Compile_UnknownPrefix_XPST0081()
    {
        var ex = Assert.Throws<XPathStaticException>(() => XPathExpression.Compile("/zz:a"));
        Assert.Equal("XPST0081", ex.ErrorCode);
    }

    [Fact]
    public void Compile_SyntaxError_XPST0003()
    {
        var ex = Assert.Throws<XPathStaticException>(() => XPathExpression.Compile("1 +"));
        Assert.Equal("XPST0003", ex.ErrorCode);
    }

    // ---------------------------------------------------------------- namespaces & functions

    [Fact]
    public void Compile_DefaultElementNamespace()
    {
        var sc = StaticContext.Default.WithDefaultElementNamespace("urn:d");
        var e = XPathExpression.Compile("count(/root/item)", sc);
        Assert.Equal("2", Join(e.Evaluate(Doc("<root xmlns='urn:d'><item/><item/></root>"))));
        Assert.Equal("0", Join(e.Evaluate(Doc("<root><item/></root>"))));
    }

    [Fact]
    public void Compile_PrefixBinding()
    {
        var sc = StaticContext.Default.WithNamespace("p", "urn:p");
        var e = XPathExpression.Compile("count(/r/p:x)", sc);
        Assert.Equal("1", Join(e.Evaluate(Doc("<r xmlns:q='urn:p'><q:x/><x/></r>"))));
    }

    [Fact]
    public void Compile_DefaultFunctionNamespace_ResolvesCustomFunctions()
    {
        var sc = StaticContext.Default
            .WithDefaultFunctionNamespace("urn:my")
            .WithFunction(new QName("urn:my", "hello"), 0, 0, (_, _) => XsString.Of("hi"));
        var e = XPathExpression.Compile("hello()", sc);
        Assert.Equal("hi", Join(e.Evaluate(new DynamicContext())));
    }

    [Fact]
    public void Compile_CustomFunctionViaPrefix_UsesStaticLibraryAtEvaluation()
    {
        var sc = StaticContext.CreateBuilder()
            .AddNamespace("f", "urn:f")
            .AddFunction(new QName("urn:f", "answer"), 0, 0, (_, _) => XsInteger.Of(42))
            .Build();
        var e = XPathExpression.Compile("f:answer() + 1", sc);
        Assert.Equal("43", Join(e.Evaluate(new DynamicContext())));
    }

    [Fact]
    public void Compile_CustomFunction_UnknownWithDefaultContext()
    {
        var ns = StaticContext.Default.WithNamespace("f", "urn:f");
        var ex = Assert.Throws<XPathStaticException>(() => XPathExpression.Compile("f:answer()", ns));
        Assert.Equal("XPST0017", ex.ErrorCode);
    }

    // ---------------------------------------------------------------- XdmSequence results

    [Fact]
    public void Evaluate_ReturnsXdmSequence_Items()
    {
        var e = XPathExpression.Compile("(1, 'a', 2.5)");
        XdmSequence r = e.Evaluate(new DynamicContext());
        Assert.Equal(3, r.Count);
        Assert.Equal("a", r[1].StringValue);
    }

    [Fact]
    public void Evaluate_EmptyResult()
    {
        var r = XPathExpression.Compile("()").Evaluate(new DynamicContext());
        Assert.True(r.IsEmpty);
    }

    [Fact]
    public void EvaluateToXdm_MatchesISequenceEvaluate()
    {
        var expr = XPathParser.Parse("//a/@id", new StaticNamespaces());
        var ctx = new DynamicContext(Doc(X.Doc));
        var seq = XPathEvaluator.Evaluate(expr, ctx);
        var xdm = XPathEvaluator.EvaluateToXdm(expr, ctx);
        Assert.Equal(seq.Count, xdm.Count);
        Assert.Equal("1 2 3", Join(xdm));
    }

    [Fact]
    public void Evaluate_RestoresFocusOfSuppliedContext()
    {
        var root = Doc(X.Doc);
        var ctx = new DynamicContext(root, 1, 1);
        XPathExpression.Compile("//a").Evaluate(ctx);
        Assert.Same(root, ctx.ContextItem);
    }

    [Fact]
    public void Evaluate_ExplicitFunctionOverrideOnContextIsRespected()
    {
        var sc = StaticContext.CreateBuilder().AddNamespace("f", "urn:f")
            .AddFunction(new QName("urn:f", "v"), 0, 0, (_, _) => XsString.Of("static")).Build();
        var e = XPathExpression.Compile("f:v()", sc);
        var lib = sc.Functions.Clone().Register(new QName("urn:f", "v"), 0, 0, (_, _) => XsString.Of("dynamic"));
        var ctx = new DynamicContext { Functions = lib };
        Assert.Equal("dynamic", Join(e.Evaluate(ctx)));
    }

    // ---------------------------------------------------------------- concurrency

    [Fact]
    public void Compiled_EvaluatedConcurrently_WithSeparateContexts()
    {
        var sc = StaticContext.Default.WithVariableNames("k");
        var e = XPathExpression.Compile("sum(for $i in 1 to 200 return $i * $k) + count(//a)", sc);
        var root = Doc(X.Doc);
        var errors = new System.Collections.Concurrent.ConcurrentBag<string>();
        Parallel.For(1, 65, new ParallelOptions { MaxDegreeOfParallelism = 8 }, k =>
        {
            for (int rep = 0; rep < 20; rep++)
            {
                var ctx = new DynamicContext(root).SetVariable(new QName("", "k"), XsInteger.Of(k));
                var got = Join(e.Evaluate(ctx));
                var want = (200 * 201 / 2 * k + 3).ToString();
                if (got != want) errors.Add($"k={k}: {got} != {want}");
            }
        });
        Assert.Empty(errors);
    }

    [Fact]
    public void Compiled_ConcurrentWithDifferentContextNodes()
    {
        var e = XPathExpression.Compile("concat(name(), ':', string(@id))");
        var root = Doc(X.Doc);
        var nodes = XPathEvaluator.Evaluate("//a", root);
        var errors = new System.Collections.Concurrent.ConcurrentBag<string>();
        Parallel.For(0, 200, i =>
        {
            var n = nodes[i % nodes.Count];
            var want = "a:" + (i % nodes.Count + 1);
            var got = Join(e.Evaluate(new DynamicContext(n)));
            if (got != want) errors.Add($"{got} != {want}");
        });
        Assert.Empty(errors);
    }
}
