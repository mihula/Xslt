using XsltRunner;
using Xunit;

namespace XsltRunner.Tests;

/// <summary>P6.2-A0: bucket H runs at level 30 and its failures are "expected fail until P6", not failures or regressions.</summary>
public class StreamingBucketTests
{
    [Fact]
    public void BucketH_IsRunnableAtLevel30Only()
    {
        Assert.True(StreamingBucket.IsRunnable(Bucket.H, Applicability.Level30));
        Assert.False(StreamingBucket.IsRunnable(Bucket.H, Applicability.Level20));
        Assert.True(StreamingBucket.IsRunnable(Bucket.G, Applicability.Level30));
        Assert.False(StreamingBucket.IsRunnable(Bucket.B, Applicability.Level30));
    }

    [Theory]
    [InlineData(Status.Fail, true)]
    [InlineData(Status.Crash, true)]
    [InlineData(Status.Timeout, true)]
    [InlineData(Status.Pass, false)]
    [InlineData(Status.Skip, false)]
    public void OnlyFailedHTestsAreExpectedFail(Status status, bool expected)
    {
        Assert.Equal(expected, StreamingBucket.IsExpectedFail(Bucket.H, status));
        Assert.False(StreamingBucket.IsExpectedFail(Bucket.G, status));
    }

    [Fact]
    public void ExpectedFail_IsNeitherAFailureNorARegression()
    {
        var baseline = new[] { "s/a" };
        var rs = new[] { new TestResult("s", "h1", Status.ExpectedFail), new TestResult("s", "a", Status.Pass) };
        Assert.False(Xslt.Tools.Baseline.BaselineGate.Evaluate(baseline, Reporting.Observe(rs), _ => true, new HashSet<string>()).Failed);
        Assert.DoesNotContain("failed=1", Reporting.SummaryLine(rs, Applicability.Level30));
        Assert.Contains("expected-fail-until-P6=1", Reporting.SummaryLine(rs, Applicability.Level30));
    }
}
