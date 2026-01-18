using Xslt.XPath.Parsing;

namespace Xslt.XPath.Tests.Evaluation;

public class NamespaceAxisTests
{
    private const string Xml = "<r xmlns='urn:d' xmlns:a='urn:a' xmlns:b='urn:b'><c xmlns:a='urn:a2'><e xmlns=''/></c></r>";

    [Fact]
    public void Count_includes_default_declared_and_xml_namespaces() =>
        Assert.Equal("4", X.S("count(/*/namespace::*)", Xml));

    [Fact]
    public void Names_of_namespace_nodes_are_prefixes() =>
        Assert.Equal("a b xml", X.S("/*/namespace::*[name()]/name()", Xml));

    [Fact]
    public void Default_namespace_node_has_empty_name_and_uri_value()
    {
        Assert.Equal("urn:d", X.S("/*/namespace::*[not(name())]", Xml));
        Assert.Equal("", X.S("name(/*/namespace::*[not(name())])", Xml));
    }

    [Fact]
    public void Name_test_matches_prefix_and_ignores_default_element_namespace()
    {
        var ns = new StaticNamespaces { DefaultElementNamespace = "urn:other" };
        Assert.Equal("urn:b", X.S("string(/*/namespace::b)", Xml, ns));
    }

    [Fact]
    public void Redeclared_prefix_shadows_outer_binding() =>
        Assert.Equal("urn:a2", X.S("string(/*/*/namespace::a)", Xml));

    [Fact]
    public void Undeclared_default_namespace_gives_no_default_node() =>
        Assert.Equal("true", X.S("empty(/*/*/*/namespace::*[not(name())])", Xml));

    [Fact]
    public void Axis_of_non_element_is_empty() =>
        Assert.Equal("true", X.S("empty(/root/a/@id/namespace::*) and empty(/root/a/text()/namespace::*) and empty(/namespace::*)", X.Doc));

    [Fact]
    public void Parent_of_namespace_node_is_its_element() =>
        Assert.Equal("r", X.S("local-name(/*/namespace::a/..)", Xml));

    [Fact]
    public void Identity_is_per_element_and_prefix()
    {
        Assert.Equal("true", X.S("/*/namespace::b is /*/namespace::b", Xml));
        Assert.Equal("false", X.S("/*/namespace::b is /*/*/namespace::b", Xml));
    }

    [Fact]
    public void Union_removes_duplicate_namespace_nodes() =>
        Assert.Equal("4", X.S("count(/*/namespace::* | /*/namespace::*)", Xml));

    [Fact]
    public void Document_order_puts_namespaces_between_element_and_attributes_and_children()
    {
        const string x = "<r xmlns:a='urn:a' k='v'><c/></r>";
        Assert.Equal("true", X.S("/r << /r/namespace::a and /r/namespace::a << /r/@k and /r/namespace::a << /r/c", x));
        Assert.Equal("true", X.S("/r/namespace::a >> /r", x));
    }

    [Fact]
    public void Namespace_nodes_are_sorted_and_atomised()
    {
        Assert.Equal("urn:a urn:b http://www.w3.org/XML/1998/namespace", X.S("/*/namespace::*[name()]/data(.)", Xml));
        Assert.Equal("true", X.S("/*/namespace::a = 'urn:a'", Xml));
    }

    [Fact]
    public void Node_kind_tests_on_namespace_axis()
    {
        Assert.Equal("4", X.S("count(/*/namespace::node())", Xml));
        Assert.Equal("0", X.S("count(/*/namespace::text())", Xml));
        Assert.Equal("0", X.S("count(/*/namespace::element())", Xml));
    }

    [Fact]
    public void Self_and_ancestor_axes_work_from_a_namespace_node()
    {
        Assert.Equal("1", X.S("count(/*/namespace::a/self::node())", Xml));
        Assert.Equal("2", X.S("count(/*/namespace::a/ancestor::node())", Xml));
        Assert.Equal("0", X.S("count(/*/namespace::a/following-sibling::node())", Xml));
    }
}
