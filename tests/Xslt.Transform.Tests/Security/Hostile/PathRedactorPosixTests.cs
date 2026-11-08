using Xslt.XPath;
using Xslt.XPath.Security;

namespace Xslt.Transform.Tests.Security.Hostile;

/// <summary>
/// PathRedactor and bare POSIX paths (process.md, "Linux" finding): an absolute path that is not below a policy root and has no <c>file:</c> scheme was left in error
/// texts. Redacted now: a path after a clear marker word ("file", "path", "cannot open", "access to ..."), a path the exception names, and the policy roots. An XPath
/// or QName text with slashes is left alone. The tests are string tests and run on every platform.
/// </summary>
public sealed class PathRedactorPosixTests
{
    [Theory]
    [InlineData("Could not find file '/home/x/data/a.xml'.", "Could not find file '[redacted]/a.xml'.")]
    [InlineData("Access to the path '/etc/passwd' is denied.", "Access to the path '[redacted]/passwd' is denied.")]
    [InlineData("cannot open /var/lib/app/x.xsl: no such file", "cannot open [redacted]/x.xsl: no such file")]
    [InlineData("Cannot open /var/lib/app/x.xsl.", "Cannot open [redacted]/x.xsl.")]
    [InlineData("FOUT1170: unparsed-text: cannot read file /srv/site/d.txt, reason", "FOUT1170: unparsed-text: cannot read file [redacted]/d.txt, reason")]
    [InlineData("could not find the file \"/data.xml\"", "could not find the file \"[redacted]/data.xml\"")]
    [InlineData("Could not find a part of the path '/home/user/some/dir/f.xml'.", "Could not find a part of the path '[redacted]/f.xml'.")]
    public void PathAfterAMarker_IsRedacted(string text, string expected) => Assert.Equal(expected, PathRedactor.Redact(text));

    [Theory]
    [InlineData("XPST0008: undeclared variable in /root/item[1]/@id")]
    [InlineData("The path expression /doc/item has more than one node")]
    [InlineData("Path /doc/item[1] is not a function")]
    [InlineData("path /doc/item(1)")]
    [InlineData("file /doc/@id = 'x'")]
    [InlineData("Cannot cast /a/b to xs:integer")]
    [InlineData("Invalid QName a/b in /etc")]
    [InlineData("Expected a node but found /home")]
    [InlineData("the step //item/@id is not allowed")]
    [InlineData("XTDE0640: unknown attribute /x/y in the expression child::a/b")]
    [InlineData("division of 10 by 5 / 2 /3")]
    [InlineData("the file path expression /doc is wrong")]
    [InlineData("the file /a is bad")]
    public void XPathAndQNameTexts_AreUnchanged(string text) => Assert.Equal(text, PathRedactor.Redact(text));

    [Fact]
    public void WindowsAndUriForms_AreAsBefore()
    {
        Assert.Equal("a [redacted]/x.xml b", PathRedactor.Redact("a file:///C:/dir/x.xml b"));
        Assert.Equal("Could not find file '[redacted]/x.txt'.", PathRedactor.Redact(@"Could not find file 'C:\data\site\x.txt'."));
        Assert.Equal("see [redacted]/s", PathRedactor.Redact(@"see \\host\share\dir\s"));
        Assert.Equal("nothing here", PathRedactor.Redact("nothing here"));
    }

    [Fact]
    public void ThePathAnExceptionNames_IsRedactedWhereverItAppears()
    {
        var e = new FileNotFoundException("The file was not found.", "/srv/app/private/z.xml");
        string text = "failed: /srv/app/private/z.xml (reading z, tried again at /srv/app/private/z.xml)";
        string redacted = PathRedactor.Redact(text, null, PathRedactor.PathsOf(e));
        Assert.DoesNotContain("/srv/app", redacted);
        Assert.Contains("[redacted]/z.xml", redacted);
        Assert.Empty(PathRedactor.PathsOf(new IOException("x")));
    }

    [Fact]
    public void PolicyRoots_StillWin_AndRootlessPathsAfterMarkersFollow()
    {
        string redacted = PathRedactor.Redact("Could not find file '/srv/site/sub/a.xml' next to /srv/site/main.xsl", ["/srv/site"]);
        Assert.DoesNotContain("srv", redacted);
        Assert.Contains("[redacted]/sub/a.xml", redacted);
    }

    [Fact]
    public void ScopeRedaction_UsesTheSameRules_OnlyWhenThePolicyAsks()
    {
        var on = new AccessScope(SecurityPolicy.Restricted, []);
        Assert.Equal("Could not find file '[redacted]/a.xml'.", on.Redact("Could not find file '/home/x/a.xml'."));
        var off = new AccessScope(SecurityPolicy.Permissive, []);
        Assert.Equal("Could not find file '/home/x/a.xml'.", off.Redact("Could not find file '/home/x/a.xml'."));
        Assert.DoesNotContain("/srv/q", on.Redact("x", new FileNotFoundException("m", "/srv/q/f.xml")));
        Assert.Equal("failed /srv/q/f.xml", off.Redact("failed /srv/q/f.xml", new FileNotFoundException("m", "/srv/q/f.xml")));
        Assert.Equal("failed [redacted]/f.xml", on.Redact("failed /srv/q/f.xml", new FileNotFoundException("m", "/srv/q/f.xml")));
    }
}
