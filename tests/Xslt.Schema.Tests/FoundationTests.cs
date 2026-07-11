using Xslt.Schema;
using Xslt.Schema.Components;
using Xslt.XPath.Evaluation;
using Xslt.XPath.Schema;
using Xslt.XPath.Xdm;
using Xslt.XPath.Xdm.Nodes;

namespace Xslt.Schema.Tests;

public class UntypedZeroCostTests
{
    [Fact]
    public void Parsed_document_has_no_annotation_storage()
    {
        var doc = XdmTreeBuilder.Parse("<a x='1'><b>t</b></a>");
        Assert.False(doc.HasTypeAnnotations);
        for (int i = 0; i < doc.NodeCount; i++)
        {
            Assert.Null(doc.GetTypeAnnotation(i));
            Assert.False(doc.IsNilled(i));
        }
        Assert.Null(doc.Root.TypeAnnotation);
    }

    [Fact]
    public void Static_and_dynamic_context_default_to_the_built_in_schema_context()
    {
        Assert.Same(BuiltInSchemaContext.Instance, StaticContext.Default.Schema);
        Assert.Same(BuiltInSchemaContext.Instance, new DynamicContext().Schema);
        Assert.False(StaticContext.Default.Schema.IsSchemaAware);
    }

    [Fact]
    public void WithSchema_sets_and_resets()
    {
        var sc = StaticContext.Default.WithSchema(XsdSchemaSet.Empty);
        Assert.Same(XsdSchemaSet.Empty, sc.Schema);
        Assert.Same(XsdSchemaSet.Empty, new DynamicContext { Static = sc }.Schema);
        Assert.Same(BuiltInSchemaContext.Instance, sc.WithSchema(null).Schema);
        Assert.Same(BuiltInSchemaContext.Instance, StaticContext.Default.Schema);   // immutable: the default is untouched
    }

    [Fact]
    public void AtomizeInto_of_an_untyped_node_is_the_typed_value()
    {
        var doc = XdmTreeBuilder.Parse("<a>5</a>");
        var b = new Seq.Builder();
        Atomics.AtomizeInto(doc.Root, ref b);
        var s = b.ToSequence();
        Assert.Single(s);
        Assert.IsType<XsUntypedAtomic>(s[0]);
        Assert.Equal("5", ((IAtomicValue)s[0]).StringValue);
    }
}

public class AnnotationStorageTests
{
    private static readonly BuiltInSchemaContext Built = BuiltInSchemaContext.Instance;

    private static ISchemaType T(string local) { Assert.True(Built.TryGetType(new QName(BuiltInSchemaContext.XsNamespace, local), out var t)); return t; }

    [Fact]
    public void Builder_annotates_elements_attributes_and_nilled()
    {
        var b = new XdmTreeBuilder();
        b.StartElement(new QName("", "a"));
        b.Attribute(new QName("", "n"), "7");
        b.AnnotateLastAttribute(T("integer"));
        b.AnnotateCurrentElement(T("string"), nilled: true);
        b.StartElement(new QName("", "b"));
        b.Text("x");
        b.AnnotateCurrentElement(T("token"));
        b.EndElement();
        b.EndElement();
        var doc = b.Complete();

        Assert.True(doc.HasTypeAnnotations);
        var a = doc.GetNode(1);
        Assert.Equal("string", a.TypeAnnotation!.Name.Local);
        Assert.True(a.IsNilled);
        Assert.Equal("integer", doc.GetNode(2).TypeAnnotation!.Name.Local);   // attribute
        Assert.Equal("token", doc.GetNode(3).TypeAnnotation!.Name.Local);
        Assert.False(doc.GetNode(3).IsNilled);
        Assert.Null(doc.Root.TypeAnnotation);
        Assert.Null(doc.GetNode(4).TypeAnnotation);                           // the text node
    }

    [Fact]
    public void Standalone_root_keeps_annotations_aligned()
    {
        var b = new XdmTreeBuilder(null, new XdmTreeBuilderOptions { StandaloneRoot = true });
        b.StartElement(new QName("", "a"));
        b.AnnotateCurrentElement(T("decimal"));
        b.EndElement();
        var doc = b.Complete();
        Assert.Equal("decimal", doc.Root.TypeAnnotation!.Name.Local);
    }

    [Fact]
    public void Annotating_without_an_open_element_throws()
    {
        var b = new XdmTreeBuilder();
        Assert.Throws<InvalidOperationException>(() => b.AnnotateCurrentElement(T("string")));
        Assert.Throws<InvalidOperationException>(() => b.AnnotateLastAttribute(T("string")));
    }
}

public class BuiltInContextTests
{
    private static ISchemaType Get(string local) { Assert.True(BuiltInSchemaContext.Instance.TryGetType(new QName(BuiltInSchemaContext.XsNamespace, local), out var t)); return t; }

    [Theory]
    [InlineData("byte", "integer", true)]
    [InlineData("byte", "decimal", true)]
    [InlineData("integer", "byte", false)]
    [InlineData("NCName", "string", true)]
    [InlineData("ID", "token", true)]
    [InlineData("string", "decimal", false)]
    [InlineData("yearMonthDuration", "duration", true)]
    [InlineData("date", "anyAtomicType", true)]
    [InlineData("anyAtomicType", "anySimpleType", true)]
    [InlineData("untyped", "anyType", true)]
    public void Derivation(string type, string ancestor, bool expected) =>
        Assert.Equal(expected, ((ISchemaContext)BuiltInSchemaContext.Instance).IsDerived(Get(type), Get(ancestor)));

    [Fact]
    public void Primitive_tags_and_names_are_exposed()
    {
        Assert.Equal(XsType.Byte, Get("byte").PrimitiveType);
        Assert.Equal(SchemaTypeKind.Complex, Get("untyped").Kind);
        Assert.Null(Get("anyType").BaseType);
        Assert.Same(Get("integer"), BuiltInSchemaContext.Instance.Of(XsType.Integer));
        Assert.False(BuiltInSchemaContext.Instance.TryGetType(new QName("urn:x", "integer"), out _));
        Assert.False(BuiltInSchemaContext.Instance.TryGetElement(new QName("", "a"), out _));
    }

    [Fact]
    public void Built_in_validation_uses_the_cast_code()
    {
        Assert.True(Get("integer").TryValidate(" 42 ", null, out var v, out _));
        Assert.Equal("42", v[0].StringValue);
        Assert.False(Get("byte").TryValidate("300", null, out _, out var err));
        Assert.NotNull(err);
        Assert.False(Get("anyType").TryValidate("x", null, out _, out _));
    }
}

public class AnnotatedAtomicTests
{
    [Fact]
    public void Wrapper_keeps_type_tag_value_and_label()
    {
        var label = BuiltInSchemaContext.Instance.Of(XsType.Integer);
        var v = new XsAnnotated(XsInteger.Of(5), label);
        Assert.Equal(XsType.Integer, v.Type);
        Assert.Equal("5", v.StringValue);
        Assert.Same(label, XsAnnotated.AnnotationOf(v));
        Assert.IsType<XsInteger>(XsAnnotated.Unwrap(v));
        Assert.Null(XsAnnotated.AnnotationOf(XsInteger.Of(5)));
        // wrapping a wrapper replaces the label instead of nesting
        var other = BuiltInSchemaContext.Instance.Of(XsType.Long);
        Assert.Same(other, XsAnnotated.AnnotationOf(new XsAnnotated(v, other)));
        Assert.IsType<XsInteger>(new XsAnnotated(v, other).Value);
    }
}

public class ComponentModelTests
{
    [Fact]
    public void Schema_set_lookups_and_built_in_fallback()
    {
        var b = new XsdSchemaSetBuilder();
        var money = new XsdSimpleType { Name = new QName("urn:t", "money"), Variety = SimpleTypeVariety.Atomic, PrimitiveType = XsType.Decimal };
        money.Facets.FractionDigits = 2;
        var item = new XsdElementDecl { Name = new QName("urn:t", "item"), Type = money, Nillable = true };
        var special = new XsdElementDecl { Name = new QName("urn:t", "special"), Type = money, SubstitutionGroup = item };
        Assert.True(b.AddType(money));
        Assert.False(b.AddType(money));
        Assert.True(b.AddElement(item));
        Assert.True(b.AddElement(special));
        var set = b.Build();

        Assert.True(set.IsSchemaAware);
        Assert.True(set.TryGetType(new QName("urn:t", "money"), out var t));
        Assert.Same(money, t);
        Assert.True(set.TryGetType(new QName(BuiltInSchemaContext.XsNamespace, "string"), out _));
        Assert.True(set.TryGetElement(new QName("urn:t", "special"), out var e));
        Assert.True(e.IsSubstitutableFor(item));
        Assert.False(((ISchemaElementDecl)item).IsSubstitutableFor(special));
        Assert.False(set.TryGetAttribute(new QName("", "x"), out _));
    }

    [Fact]
    public void User_types_derive_from_built_ins_through_the_base_chain()
    {
        var ctx = BuiltInSchemaContext.Instance;
        ctx.TryGetType(new QName(BuiltInSchemaContext.XsNamespace, "integer"), out var integer);
        ctx.TryGetType(new QName(BuiltInSchemaContext.XsNamespace, "decimal"), out var dec);
        var age = new XsdSimpleType { Name = new QName("urn:t", "age"), BaseType = integer, PrimitiveType = XsType.Integer };
        Assert.True(age.IsDerivedFrom(dec));
        Assert.False(dec.IsDerivedFrom(age));
        Assert.False(age.TryValidate("5", null, out _, out var error));   // validation arrives with SC2
        Assert.NotNull(error);
    }

    [Fact]
    public void Wildcards_particles_and_constraints_hold_data()
    {
        var w = new XsdWildcard { Variety = NamespaceConstraintVariety.Not };
        w.Namespaces.Add("urn:t");
        Assert.False(w.Allows("urn:t"));
        Assert.True(w.Allows("urn:other"));
        Assert.True(new XsdWildcard().Allows("anything"));

        var seq = new XsdModelGroup { Compositor = Compositor.Sequence };
        seq.Particles.Add(new XsdParticle { MinOccurs = 0, MaxOccurs = XsdParticle.Unbounded, Term = new XsdWildcard { ProcessContents = ProcessContents.Lax } });
        var ct = new XsdComplexType { Name = new QName("urn:t", "c"), Content = ComplexContentKind.ElementOnly, Particle = new XsdParticle { Term = seq } };
        Assert.True(seq.Particles[0].IsEmptiable);
        Assert.Equal(SchemaTypeKind.Complex, ct.Kind);
        Assert.False(ct.TryValidate("x", null, out _, out _));

        var key = new XsdIdentityConstraint { Name = new QName("urn:t", "k"), Category = IdentityConstraintCategory.Key, Selector = "item" };
        key.Fields.Add("@id");
        var kr = new XsdIdentityConstraint { Category = IdentityConstraintCategory.KeyRef, Refer = key };
        Assert.Same(key, kr.Refer);

        var f = new FacetSet();
        Assert.True(f.IsEmpty);
        f.Enumeration.Add(new EnumerationValue("a"));
        Assert.False(f.IsEmpty);
    }

    [Fact]
    public void Error_catalogue_has_unique_codes_and_formats_messages()
    {
        Assert.Equal(SchemaErrors.All.Count, SchemaErrors.All.Select(e => e.Code).Distinct().Count());
        Assert.Equal(SchemaErrorFamily.Xslt, SchemaErrors.Get("XTSE1650").Family);
        Assert.Equal(SchemaErrorFamily.Security, SchemaErrors.Get("XSEC0001").Family);
        Assert.Contains("a.xsd", SchemaErrors.Format("XSEC0001", "a.xsd"));
        Assert.False(SchemaErrors.TryGet("nope", out _));
    }
}
