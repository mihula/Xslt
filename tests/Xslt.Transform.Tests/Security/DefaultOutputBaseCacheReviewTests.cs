using System.Collections.Concurrent;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using Xslt.XPath;
using Xslt.XPath.Security;
using Xslt.Transform.Serialization;
using Xslt.Transform.Tests.Security.Hostile;

namespace Xslt.Transform.Tests.Security;

/// <summary>
/// PERF3 review (branch t3/perf3-review): adversarial tests of the two kept values (<c>ResultDocumentInstruction.DefaultBase</c>, <c>AccessScope.OutputRootOf</c>). They work on the
/// scope (<c>AccessScope.DenyWrite</c>) rather than on a whole transformation, so each attack is one line. Each test is paired with the mutation of the kept value that it must fail:
/// the key of the default base compared without case (case test), the root of a drive-less file URI kept (drive test), a root kept after resolving links (link test), a root kept by
/// something other than the instance of the URI (stress test). The current directory is process-wide, so the class runs in the serial "Timing" collection.
/// </summary>
[Collection("Timing")]
public sealed class DefaultOutputBaseCacheReviewTests : IDisposable
{
    private readonly string _original = Directory.GetCurrentDirectory();
    private readonly string _root = Path.Combine(Path.GetTempPath(), "xslt-perf3r-" + Guid.NewGuid().ToString("N"));
    private readonly List<Action> _cleanup = [];

    public DefaultOutputBaseCacheReviewTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        Directory.SetCurrentDirectory(_original);
        for (int i = _cleanup.Count - 1; i >= 0; i--) try { _cleanup[i](); } catch (Exception) { }
        try { Directory.Delete(_root, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    private string Dir(string name) => Directory.CreateDirectory(Path.Combine(_root, name)).FullName;

    private static AccessScope Scope(Uri? outputBase) => new(SecurityPolicy.Legacy, [], outputBase);

    private static string? DenyWrite(AccessScope scope, string dir, string file) => scope.DenyWrite(new Uri(Path.Combine(dir, file)));

    private static bool Run(string exe, string args)
    {
        using var p = Process.Start(new ProcessStartInfo(exe, args) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true })!;
        p.StandardOutput.ReadToEnd(); p.StandardError.ReadToEnd();
        p.WaitForExit();
        return p.ExitCode == 0;
    }

    /// <summary>A directory link (junction on Windows, symbolic link elsewhere) at <paramref name="link"/> to <paramref name="target"/>; false when it cannot be made here.</summary>
    private static bool MakeLink(string link, string target)
    {
        try
        {
            if (OperatingSystem.IsWindows()) return Run("cmd.exe", $"/c mklink /J \"{link}\" \"{target}\"");
            Directory.CreateSymbolicLink(link, target);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or PlatformNotSupportedException) { return false; }
    }

    [LinuxFact]
    public void TheDefaultBase_IsKeyedByTheExactDirectory_NotByItsCaseFoldedForm()
    {
        // Only a case-sensitive file system can tell the two directories apart (Linux CI); on Windows the two names are one directory and the test has nothing to attack.
        string upper = Dir("Case"), lower = Path.Combine(_root, "case");
        Assert.False(Directory.Exists(lower));   // a case-sensitive file system (LinuxFact)
        Directory.CreateDirectory(lower);
        Directory.SetCurrentDirectory(upper);
        Assert.Null(DenyWrite(Scope(ResultDocumentInstruction.DefaultBase), upper, "a.xml"));
        Directory.SetCurrentDirectory(lower);
        var scope = Scope(ResultDocumentInstruction.DefaultBase);
        Assert.Null(DenyWrite(scope, lower, "a.xml"));
        Assert.NotNull(DenyWrite(scope, upper, "a.xml"));
    }

    [WindowsFact]
    public void AFileUriWithoutADrive_HasTheRootOfTheCurrentDriveOfEachRun()
    {
        // 'file:///foo/out.xml' has the local path '/foo/out.xml' on Windows: its root is the current drive plus \foo\, so it is a function of the current directory and must not be kept.
        var used = DriveInfo.GetDrives().Select(d => char.ToUpperInvariant(d.Name[0])).ToHashSet();
        var free = Enumerable.Range('R', 'Z' - 'R' + 1).Select(c => (char)c).Where(c => !used.Contains(c)).Take(2).ToArray();
        Assert.True(free.Length >= 2, "two free drive letters are needed for subst");
        string x = $"{free[0]}:", y = $"{free[1]}:";
        string dx = Dir("dx"), dy = Dir("dy");
        Directory.CreateDirectory(Path.Combine(dx, "foo"));
        Directory.CreateDirectory(Path.Combine(dy, "foo"));
        Assert.True(Run("subst", $"{x} \"{dx}\""));
        _cleanup.Add(() => Run("subst", $"{x} /d"));
        Assert.True(Run("subst", $"{y} \"{dy}\""));
        _cleanup.Add(() => Run("subst", $"{y} /d"));

        var driveLess = new Uri("file:///foo/out.xml");
        Assert.False(Path.IsPathFullyQualified(driveLess.LocalPath));
        Directory.SetCurrentDirectory(x + "\\");
        Assert.Null(DenyWrite(Scope(driveLess), x + "\\foo", "a.xml"));
        Directory.SetCurrentDirectory(y + "\\");
        var scope = Scope(driveLess);                                  // the same instance, another current drive
        Assert.Null(DenyWrite(scope, y + "\\foo", "a.xml"));
        Assert.NotNull(DenyWrite(scope, x + "\\foo", "a.xml"));
    }

    [Fact]
    public void AKeptRootIsNotResolved_ARetargetedLinkAsCurrentDirectoryIsFollowedByTheNextRun()
    {
        string a = Dir("la"), b = Dir("lb"), link = Path.Combine(_root, "link");
        Assert.True(MakeLink(link, a), "a directory link (junction or symbolic link) could be made");
        Directory.SetCurrentDirectory(link);
        Assert.Null(DenyWrite(Scope(ResultDocumentInstruction.DefaultBase), link, "x.xml"));
        Assert.Null(DenyWrite(Scope(ResultDocumentInstruction.DefaultBase), a, "x.xml"));         // the directory behind the link, reached by its real name
        Assert.NotNull(DenyWrite(Scope(ResultDocumentInstruction.DefaultBase), b, "x.xml"));

        Directory.SetCurrentDirectory(_root);                           // a directory cannot be removed while it is the current one
        Directory.Delete(link);                                        // removes the link, not its target
        Assert.True(MakeLink(link, b));
        Directory.SetCurrentDirectory(link);                           // the same directory string, another physical directory
        var scope = Scope(ResultDocumentInstruction.DefaultBase);
        Assert.Null(DenyWrite(scope, link, "x.xml"));
        Assert.Null(DenyWrite(scope, b, "x.xml"));
        Assert.NotNull(DenyWrite(scope, a, "x.xml"));                  // a root kept after resolving would still be 'la'
    }

    [Fact]
    public void ABaseOutputUriOnAnotherHost_IsNoRoot_AlsoWhenKept()
    {
        string a = Dir("ua");
        var unc = new Uri("file://localhost/share/out.xml");
        for (int i = 0; i < 3; i++) Assert.NotNull(DenyWrite(Scope(unc), a, "x.xml"));
        Assert.Null(DenyWrite(Scope(new Uri(Path.Combine(a, "out.xml"))), a, "x.xml"));
        for (int i = 0; i < 3; i++) Assert.NotNull(DenyWrite(Scope(unc), a, "x.xml"));
    }

    [Fact]
    public void ParallelScopesWithDifferentBaseOutputUris_EachGetTheirOwnRoot()
    {
        const int Dirs = 8;
        var dirs = Enumerable.Range(0, Dirs).Select(i => Dir("p" + i)).ToArray();
        var uris = dirs.Select(d => new Uri(Path.Combine(d, "out.xml"))).ToArray();
        var failures = new ConcurrentBag<string>();
        Parallel.For(0, Dirs * 4, new ParallelOptions { MaxDegreeOfParallelism = Dirs }, n =>
        {
            int k = n % Dirs;
            for (int i = 0; i < 25; i++)
            {
                var scope = Scope(uris[k]);                            // the same instances over and over: the kept root is hit and replaced by the other threads all the time
                if (DenyWrite(scope, dirs[k], "x.xml") != null) failures.Add($"own directory {k} denied");
                if (DenyWrite(scope, dirs[(k + 1) % Dirs], "x.xml") == null) failures.Add($"directory {(k + 1) % Dirs} allowed under the root {k}");
            }
        });
        Assert.Empty(failures);
    }

    [Fact]
    public void ParallelDefaultBases_OfOneDirectory_AreTheSameValue()
    {
        string a = Dir("pd");
        Directory.SetCurrentDirectory(a);
        string expected = ResultDocumentInstruction.DefaultBase.AbsoluteUri;
        var failures = new ConcurrentBag<string>();
        Parallel.For(0, 8, _ =>
        {
            for (int i = 0; i < 40; i++)
            {
                var b = ResultDocumentInstruction.DefaultBase;
                if (b.AbsoluteUri != expected) failures.Add(b.AbsoluteUri);
                if (DenyWrite(Scope(b), a, "x.xml") != null) failures.Add("denied");
            }
        });
        Assert.Empty(failures);
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true, EntryPoint = "GetShortPathNameW")]
    private static extern uint GetShortPathName(string longPath, StringBuilder shortPath, uint length);

    [WindowsFact]
    public void ABaseOutputUriWithAShortName_IsNotKept_BecauseTheShortNameCanMoveToAnotherDirectory()
    {
        // Path.GetFullPath expands a ~ (8.3) name against the file system, so the root of such a URI is not a function of the URI: it changes when another directory takes the short name.
        string a = Dir("LongDirectoryNameAAAA");
        var sb = new StringBuilder(520);
        Assert.NotEqual(0u, GetShortPathName(a, sb, 520));
        string shortA = sb.ToString();
        Assert.Contains('~', shortA);                                   // 8.3 names are enabled on this volume
        var u = new Uri(Path.Combine(shortA, "out.xml"));
        Assert.Null(DenyWrite(Scope(u), a, "x.xml"));
        Assert.Null(DenyWrite(Scope(u), a, "x.xml"));                   // the second scope may use a kept root

        Directory.Move(a, Path.Combine(_root, "moved"));
        string b = Dir("LongDirectoryNameBBBB");
        sb.Clear();
        Assert.NotEqual(0u, GetShortPathName(b, sb, 520));
        Assert.Equal(shortA, sb.ToString(), ignoreCase: true);          // B took the short name of A
        var kept = Scope(u);                                           // built while the kept root is the one of u (a scope of another instance would replace it)
        var fresh = Scope(new Uri(u.OriginalString));                  // the same text, a new instance: what the code computed before PERF3
        foreach (string dir in new[] { a, b })
            Assert.Equal(DenyWrite(fresh, dir, "x.xml") == null, DenyWrite(kept, dir, "x.xml") == null);
    }

    [Fact]
    public void AKeptRoot_GivesEveryPolicyTheAnswerOfAFreshUri()
    {
        string a = Dir("pa"), b = Dir("pb");
        SecurityPolicy[] sequence = [SecurityPolicy.Legacy, SecurityPolicy.Permissive, SecurityPolicy.Restricted, SecurityPolicy.Legacy, SecurityPolicy.Restricted, SecurityPolicy.Permissive];
        var u = new Uri(Path.Combine(a, "out.xml"));
        foreach (var policy in sequence)
        {
            _ = Scope(u);                                              // the kept root is the one of u
            var kept = new AccessScope(policy, [], u);                 // a hit
            var fresh = new AccessScope(policy, [], new Uri(u.OriginalString));
            foreach (string dir in new[] { a, b })
            {
                var target = new Uri(Path.Combine(dir, "x.xml"));
                Assert.Equal(fresh.DenyWrite(target) == null, kept.DenyWrite(target) == null);
            }
        }
    }
}
