using Xslt.XPath;
using Xslt.XPath.Security;
using Xslt.XPath.Xdm;
using Xslt.Transform.Serialization;

namespace Xslt.Transform.Tests.Security;

/// <summary>
/// PERF3: the default base output URI (the current directory) and the writable root derived from a base output URI are kept between runs. These tests pin that the keep does not change
/// what is writable: the root of a run without <c>BaseOutputUri</c> is the current directory at the start of that run, it follows a change of the directory between two runs, an explicit
/// <c>BaseOutputUri</c> is the root whatever the current directory is (also when the same <see cref="Uri"/> instance is reused), and a mode that denies files stays denied. The allocation
/// test pins the reason for the change: the cost of the default base used to grow by about 20 bytes per character of the current directory and run.
/// The current directory is process-wide, so the class runs in the serial "Timing" collection.
/// </summary>
[Collection("Timing")]
public sealed class DefaultOutputBaseTests : IDisposable
{
    private readonly string _original = Directory.GetCurrentDirectory();
    private readonly string _root = Path.Combine(Path.GetTempPath(), "xslt-perf3-" + Guid.NewGuid().ToString("N"));
    private readonly string _a, _b;

    public DefaultOutputBaseTests()
    {
        _a = Path.Combine(_root, "a");
        _b = Path.Combine(_root, "b");
        Directory.CreateDirectory(_a);
        Directory.CreateDirectory(_b);
    }

    public void Dispose()
    {
        Directory.SetCurrentDirectory(_original);
        try { Directory.Delete(_root, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    private static string FileUri(string dir, string name) => new Uri(Path.Combine(dir, name)).AbsoluteUri;

    /// <summary>Runs a stylesheet that writes one result document to <paramref name="href"/>; the error code, or null when it was written.</summary>
    private string? Write(string href, Action<XsltTransformation>? setup = null)
    {
        string xsl = T.Body($"<xsl:result-document href=\"{href}\"><out/></xsl:result-document>");
        var t = T.Compile(xsl, new XsltCompilerOptions { Security = SecurityPolicyBuilder.Legacy }, FileUri(_root, "main.xsl")).CreateTransformation();
        t.InitialContextItem = XdmTreeBuilder.Parse("<doc/>").Root;
        setup?.Invoke(t);
        try { t.Transform(); return null; }
        catch (XPathErrorException e) { return e.ErrorCode; }
    }

    [Fact]
    public void WithoutABaseOutputUri_TheRootIsTheCurrentDirectory_AndFollowsAChangeBetweenRuns()
    {
        string toA = FileUri(_a, "x.xml"), toB = FileUri(_b, "x.xml");
        Directory.SetCurrentDirectory(_a);
        Assert.Null(Write(toA));
        Assert.Null(Write(toA));                          // the second run reuses what the first one kept
        Assert.Equal("XSEC0001", Write(toB));
        Directory.SetCurrentDirectory(_b);
        Assert.Equal("XSEC0001", Write(toA));              // a kept root must not outlive the directory it was made from
        Assert.Null(Write(toB));
        Directory.SetCurrentDirectory(_a);
        Assert.Null(Write(toA));
        Assert.Equal("XSEC0001", Write(toB));
        Assert.True(File.Exists(Path.Combine(_a, "x.xml")));
        Assert.True(File.Exists(Path.Combine(_b, "x.xml")));
    }

    [Fact]
    public void WithoutABaseOutputUri_ARelativeHrefLandsInTheCurrentDirectoryOfThatRun()
    {
        Directory.SetCurrentDirectory(_a);
        Assert.Null(Write("rel.xml"));
        Directory.SetCurrentDirectory(_b);
        Assert.Null(Write("rel.xml"));
        Assert.True(File.Exists(Path.Combine(_a, "rel.xml")));
        Assert.True(File.Exists(Path.Combine(_b, "rel.xml")));
    }

    [Fact]
    public void AnExplicitBaseOutputUri_IsTheRoot_WhateverTheCurrentDirectoryIs_AlsoWhenTheInstanceIsReused()
    {
        Directory.SetCurrentDirectory(_b);
        var baseUri = new Uri(Path.Combine(_a, "out.xml"));
        for (int i = 0; i < 3; i++)                        // the same instance, so the kept root is used from the second run on
        {
            Assert.Null(Write(FileUri(_a, "e.xml"), t => t.BaseOutputUri = baseUri));
            Assert.Equal("XSEC0001", Write(FileUri(_b, "e.xml"), t => t.BaseOutputUri = baseUri));
        }
        // another instance with another directory replaces the kept one
        var other = new Uri(Path.Combine(_b, "out.xml"));
        Assert.Equal("XSEC0001", Write(FileUri(_a, "e2.xml"), t => t.BaseOutputUri = other));
        Assert.Null(Write(FileUri(_b, "e2.xml"), t => t.BaseOutputUri = other));
        Assert.Null(Write(FileUri(_a, "e3.xml"), t => t.BaseOutputUri = baseUri));
    }

    [Fact]
    public void WhenFilesAreDenied_TheDefaultBaseIsNotARoot()
    {
        Directory.SetCurrentDirectory(_a);
        Assert.Equal("XSEC0001", Write("denied.xml", t => t.Security.ResultDocumentAccess = FileAccessMode.Deny));
        Assert.Equal("XSEC0001", Write("denied.xml", t => t.Security.ResultDocumentAccess = FileAccessMode.Deny));
        Assert.False(File.Exists(Path.Combine(_a, "denied.xml")));
        Assert.Null(Write("allowed.xml"));                 // the same directory, not denied
    }

    [Fact]
    public void TheDefaultBase_CostsTheSameWhateverTheLengthOfTheCurrentDirectory()
    {
        // Before PERF3 one scope with the default base copied the directory about ten times: 20 bytes per character. Now it is the one string of Directory.GetCurrentDirectory (2 bytes per character).
        string shortDir = _a;
        string longDir = Path.Combine(_root, new string('l', 60), new string('m', 60));
        Directory.CreateDirectory(longDir);
        long Measure(string dir)
        {
            Directory.SetCurrentDirectory(dir);
            for (int i = 0; i < 20; i++) _ = new AccessScope(SecurityPolicy.Permissive, [], ResultDocumentInstruction.DefaultBase);   // warm-up
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 200; i++) _ = new AccessScope(SecurityPolicy.Permissive, [], ResultDocumentInstruction.DefaultBase);
            return (GC.GetAllocatedBytesForCurrentThread() - before) / 200;
        }
        long small = Measure(shortDir), large = Measure(longDir);
        int extraChars = longDir.Length - shortDir.Length;
        Assert.True(extraChars > 100);
        Assert.True(large - small <= 4L * extraChars, $"scope with the default base: {small} bytes in a directory of {shortDir.Length} characters, {large} bytes in one of {longDir.Length}");
    }
}
