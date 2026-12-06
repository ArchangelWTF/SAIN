using System.Diagnostics;
using System.Runtime.CompilerServices;
using Newtonsoft.Json.Linq;
using SAIN.Components;
using SAIN.Components.Review;
using SAIN.Interop;

internal static class QueueBudgetCases
{
    internal static void Verify()
    {
        long clock = 0;
        int sequence = 0;
        var numbers = new List<int>();
        var lost = new List<int>();
        void Event(string json)
        {
            numbers.Add((int)JObject.Parse(json)["sequence"]);
            clock += Stopwatch.Frequency;
        }
        void Summary(string json)
        {
            if (JObject.Parse(json)["journalReport"]?["queueDropped"] is JToken count)
                lost.Add((int)count);
        }
        TacticalDecisions.Published += Event;
        TacticalDecisions.SummaryPublished += Summary;
        var session = new ReviewSession("budget", true, true, () => ++sequence, () => clock);
        try
        {
            session.Start(); // start plus the three configuration events
            for (int i = 0; i < 2100; ++i)
            {
                var e = new TacticalRaidJournal.Entry("budget", ++sequence, 1, "bot", "target", "action", "started", "probe", 0);
                session.Record(e, "A03", "Search", "one");
            }
            session.Tick();
            if (numbers.Count != 1) throw new Exception("A slow consumer must finish its callback and yield the frame");
            clock += 100 * Stopwatch.Frequency;
            session.Tick();
            if (numbers.Count != 2) throw new Exception("A late frame must not repay the previous frame budget");
            session.Close();
            if (numbers.Count != 2049 || numbers.Take(2048).Where((n, i) => n != i).Any() ||
                numbers[^1] != sequence || lost.Count == 0 || lost.Any(n => n != 56))
                throw new Exception("Bounded FIFO, exact overflow count and terminal marker");
        }
        finally
        {
            session.Close();
            TacticalDecisions.Published -= Event;
            TacticalDecisions.SummaryPublished -= Summary;
        }
        var weak = ClosedSession();
        GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
        if (weak.IsAlive || TacticalDecisions.GetRaidSession() != null)
            throw new Exception("Closed journal retained by its publisher");
        Console.WriteLine("2048 accepted records in order, 56 dropped, one slow callback per tick, closed owner collected.");
        if (!Measure(false).SequenceEqual(Measure(true)))
            throw new Exception("Raw subscriber changed summary contents");
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference ClosedSession()
    {
        var session = new ReviewSession("retired", true, true, () => 1);
        session.Close();
        return new WeakReference(session);
    }

    private static List<string> Measure(bool raw)
    {
        const int events = 128;
        int count = 0;
        var summaries = new List<string>();
        void Event(string value) => count++;
        void Summary(string value)
        {
            if (value.Length == 0) throw new Exception("Empty summary");
            summaries.Add(value);
        }
        if (raw) TacticalDecisions.Published += Event;
        TacticalDecisions.SummaryPublished += Summary;
        int seq = 0;
        var session = new ReviewSession("allocations", true, true, () => ++seq);
        try
        {
            session.Start(); session.Flush();
            long start = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < events; ++i)
                session.Record(new("allocations", ++seq, 1, "actor", "target", "action", "started", "Search", 0), "A03", "Search", "one");
            long projected = GC.GetAllocatedBytesForCurrentThread();
            session.Flush();
            long flushed = GC.GetAllocatedBytesForCurrentThread();
            session.Close();
            long finished = GC.GetAllocatedBytesForCurrentThread();
            if (count != (raw ? events + 5 : 0) || summaries.Count == 0) throw new Exception("Consumer output changed");
            Console.WriteLine($"raw={raw}: snapshot {(projected-start)/events} B/event, delivery {(flushed-projected)/events} B/event, end reports {finished-flushed} B");
            return summaries;
        }
        finally
        {
            session.Close();
            if (raw) TacticalDecisions.Published -= Event;
            TacticalDecisions.SummaryPublished -= Summary;
        }
    }
}
