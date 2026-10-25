using System.Runtime.ExceptionServices;

namespace Xslt.Transform.Runtime;

/// <summary>
/// Runs a transformation on a thread with a large stack (templates and stylesheet functions recurse on the native stack, so deep but legitimate
/// recursion needs far more than the 1 MB of an application thread). The threads are pooled: starting and joining a dedicated thread per run cost
/// about 0.35 ms of a 0.46 ms trivial transformation (docs/solution-review.md, B4). A worker waits idle for <see cref="IdleMilliseconds"/> and then exits,
/// which also releases the stack pages a deep recursion committed; at most <see cref="MaxIdle"/> workers wait at a time. The calling thread blocks
/// until the run ends, exactly as it did on <c>Thread.Join</c>. Each run sees the caller's <see cref="ExecutionContext"/> (AsyncLocal values, culture),
/// as it did on a freshly started thread. A worker whose run ended with an exception is not reused, so thread-static state (the implicit timezone scope,
/// the <c>xsl:iterate</c> stack, ...) can never leak from a failed run into the next one; after a successful run the one thread-static that is
/// assigned without a scope is cleared.
/// </summary>
internal static class LargeStackWorkers
{
    /// <summary>The stack size of a worker (reserved address space; pages are committed when touched).</summary>
    internal const int StackBytes = 256 * 1024 * 1024;
    internal const int IdleMilliseconds = 10_000;
    internal static readonly int MaxIdle = Math.Max(2, Environment.ProcessorCount);

    private static readonly object Gate = new();
    private static readonly List<Worker> Idle = [];

    /// <summary>The number of worker threads started so far (diagnostics and tests).</summary>
    internal static int StartedCount => Volatile.Read(ref _started);
    private static int _started;

    internal static T Run<T>(Func<T> body)
    {
        var job = new Job<T>(body, ExecutionContext.Capture());
        var worker = Take();
        worker.Execute(job);
        job.Error?.Throw();
        return job.Result!;
    }

    private static Worker Take()
    {
        lock (Gate)
        {
            if (Idle.Count > 0) { var w = Idle[^1]; Idle.RemoveAt(Idle.Count - 1); return w; }
        }
        return new Worker();
    }

    /// <summary>Puts a worker back after a clean run; false when the pool is full (the worker then exits).</summary>
    private static bool Release(Worker w)
    {
        lock (Gate)
        {
            if (Idle.Count >= MaxIdle) return false;
            Idle.Add(w);
            return true;
        }
    }

    /// <summary>Called by an idle worker whose wait timed out: true when it was still idle (and is now removed, so it may exit).</summary>
    private static bool TryRetire(Worker w)
    {
        lock (Gate) return Idle.Remove(w);
    }

    private abstract class JobBase
    {
        public ExceptionDispatchInfo? Error;
        public readonly ManualResetEventSlim Done = new(false);
        public abstract void Run();
    }

    private sealed class Job<T>(Func<T> body, ExecutionContext? context) : JobBase
    {
        public T? Result;
        private static readonly ContextCallback Callback = s => { var j = (Job<T>)s!; j.Result = j.body(); };
        private readonly Func<T> body = body;

        public override void Run()
        {
            try
            {
                if (context == null) Result = body();
                else ExecutionContext.Run(context, Callback, this);
            }
            catch (Exception e) { Error = ExceptionDispatchInfo.Capture(e); }
        }
    }

    private sealed class Worker
    {
        private readonly SemaphoreSlim _start = new(0);
        private JobBase? _job;

        public Worker()
        {
            Interlocked.Increment(ref _started);
            new Thread(Loop, StackBytes) { IsBackground = true, Name = "xslt-run" }.Start();
        }

        /// <summary>Hands the job to the worker thread and blocks until it has run.</summary>
        public void Execute(JobBase job)
        {
            _job = job;
            _start.Release();
            job.Done.Wait();
        }

        private void Loop()
        {
            while (true)
            {
                if (!_start.Wait(IdleMilliseconds))
                {
                    if (TryRetire(this)) return;   // still idle: leave
                    _start.Wait();                 // taken just now: its job is on the way
                }
                var job = _job!;
                _job = null;
                job.Run();
                bool reuse = job.Error == null;
                if (reuse) Text.RegexGroupHolder.Active = null;
                // Reuse decision is taken before the caller is woken, so a next Take cannot race with the release.
                if (reuse) reuse = Release(this);
                job.Done.Set();
                if (!reuse) return;
            }
        }
    }
}
