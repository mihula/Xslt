namespace Xslt.XQuery.Tests;

/// <summary>Tests whose token is cancelled by a timer: they run on their own after the parallel collections, because a busy thread pool delays the timer (seen on CI runners: 2.5 s for a 400 ms token).</summary>
[CollectionDefinition("Timing", DisableParallelization = true)]
public sealed class TimingCollection { }
