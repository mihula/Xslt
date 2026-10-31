using System.Diagnostics.Tracing;
using System.Globalization;

namespace Benchmarks;

/// <summary>
/// <c>allocprofile</c>: where does a scenario allocate? An in-process listener on the runtime's <c>GCAllocationTick</c> event (one event per about 100 KB allocated, carrying the type of the object
/// that crossed the threshold) aggregates the sampled bytes by type. The sample is statistical but unbiased for a large number of iterations; use it to choose what to optimise, then confirm with the
/// exact per-iteration allocation of <c>run --filter</c>. Opt-in, not part of quick.
/// </summary>
internal static class AllocProfile
{
    private sealed class Listener : EventListener
    {
        public readonly Dictionary<string, long> Bytes = new();
        public long Total;
        private volatile bool _on;

        public bool On { get => _on; set => _on = value; }

        protected override void OnEventSourceCreated(EventSource source)
        {
            if (source.Name == "Microsoft-Windows-DotNETRuntime") EnableEvents(source, EventLevel.Verbose, (EventKeywords)0x1);
        }

        protected override void OnEventWritten(EventWrittenEventArgs e)
        {
            if (!_on || e.EventName == null || !e.EventName.StartsWith("GCAllocationTick", StringComparison.Ordinal) || e.Payload == null || e.PayloadNames == null) return;
            string? type = null; long amount = 100_000;
            for (int i = 0; i < e.PayloadNames.Count; i++)
            {
                if (e.PayloadNames[i] == "TypeName") type = e.Payload[i] as string;
                else if (e.PayloadNames[i] == "AllocationAmount64" && e.Payload[i] is long a) amount = a;
            }
            lock (Bytes) { Bytes[type ?? "?"] = Bytes.GetValueOrDefault(type ?? "?") + amount; Total += amount; }
        }
    }

    public static int Run(Dictionary<string, string> o)
    {
        int rounds = o.TryGetValue("rounds", out var r) ? int.Parse(r, CultureInfo.InvariantCulture) : 20;
        int top = o.TryGetValue("top", out var t) ? int.Parse(t, CultureInfo.InvariantCulture) : 18;
        var names = o.TryGetValue("filter", out var f) ? f.Split(',', StringSplitOptions.RemoveEmptyEntries) : [];
        if (names.Length == 0) { Console.Error.WriteLine("allocprofile needs --filter <scenario name>[,..] (exact names; also the quick-only ones)"); return 2; }
        var all = Quick.All();   // the quick profile: scale 0.1
        foreach (var name in names)
        {
            var sc = all.FirstOrDefault(x => x.Name == name);
            if (sc == null) { Console.Error.WriteLine($"unknown scenario {name}"); continue; }
            var run = sc.Setup();
            run(); run();
            using var listener = new Listener();
            Thread.Sleep(200);
            GC.Collect();
            long before = GC.GetAllocatedBytesForCurrentThread();
            listener.On = true;
            for (int i = 0; i < rounds; i++) run();
            listener.On = false;
            long exact = GC.GetAllocatedBytesForCurrentThread() - before;
            Thread.Sleep(300);   // the listener thread drains
            Console.WriteLine($"\n== {name}: {exact / rounds / 1024.0:F0} KB per round (exact), sampled {listener.Total / (double)Math.Max(1, exact) * 100:F0} percent of it");
            lock (listener.Bytes)
                foreach (var (type, bytes) in listener.Bytes.OrderByDescending(x => x.Value).Take(top))
                    Console.WriteLine($"  {bytes * 100.0 / Math.Max(1, listener.Total),5:F1} %  {type}");
        }
        return 0;
    }
}
