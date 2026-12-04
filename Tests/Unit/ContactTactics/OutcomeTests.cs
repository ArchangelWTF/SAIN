using SAIN.SAINComponent.Classes.Tactics.Contact;

internal static class OutcomeTests
{
    internal static int Run()
    {
        int n = 0;
        void Check(bool v, string why)
        {
            n++;
            if (!v)
                throw new Exception("E04: " + why);
        }
        bool Recognized(double age = 3, double lifetime = 8, bool visible = false, double sight = -1,
            bool gun = false, double sound = -1) =>
            TacticalOutcomes.RecognizedAttacker(age, lifetime, visible, sight, gun, sound);
        Check(Recognized(visible: true, sight: .5), "fresh personal sight at boundary");
        Check(Recognized(gun: true, sound: .75), "fresh personal gunshot at boundary");
        Check(!Recognized(sight: .1, sound: .2), "hidden or non-gun memory alone cannot identify shooter");
        Check(!Recognized(visible: true, sight: .501, gun: true, sound: .751), "expired sensory evidence");
        Check(!Recognized(visible: true) && !Recognized(gun: true), "missing personal evidence");
        Check(!Recognized(age: 8, gun: true, sound: .1), "preset lifetime excludes expired contact");
        Check(!Recognized(age: -1, visible: true, sight: 0) && !Recognized(double.NaN, gun: true, sound: 0),
            "future or unknown contact age");
        Check(!Recognized(lifetime: double.PositiveInfinity, visible: true, sight: 0), "invalid lifetime");
        var c = new OutcomeConfig();
        c.Validate();
        Check(
            c.Enabled
                && c.EvaluationWindow == 6
                && c.MinimumResults == 2
                && c.PenaltyCap == 10
                && c.BonusCap == 5
                && c.Retention == 30,
            "defaults"
        );
        foreach (
            var edit in new Action<OutcomeConfig>[]
            {
                x => x.EvaluationWindow = double.NaN,
                x => x.EvaluationWindow = 13,
                x => x.MinimumResults = 1,
                x => x.PenaltyCap = 21,
                x => x.BonusCap = -1,
                x => x.Retention = double.PositiveInfinity,
            }
        )
        {
            var bad = new OutcomeConfig();
            edit(bad);
            bool ok = false;
            try
            {
                bad.Validate();
            }
            catch (ArgumentException)
            {
                ok = true;
            }
            Check(ok, "invalid settings");
        }
        OutcomeFrame F(double t, string action = "Cover") =>
            new()
            {
                Now = t,
                Target = "enemy",
                Instance = 7,
                Action = action,
                Owned = true,
                Origin = new(0, 0, 0),
                Known = new(20, 0, 0),
                Destination = new(2, 0, 0),
                HasDestination = true,
                ExposureKnown = true,
                Exposure = .8,
            };
        OutcomeTrace Good(TacticalOutcomes m, double t, Action<OutcomeFrame>? change = null)
        {
            var f = F(t);
            m.Observe(f, c);
            OutcomeTrace trace = new();
            for (int i = 1; i <= 14; i++)
            {
                f = F(t + i * .1);
                f.Origin = new(2, 0, 0);
                f.Exposure = .1;
                f.Protected = true;
                change?.Invoke(f);
                trace = m.Observe(f, c);
            }
            return trace;
        }
        void Detach(TacticalOutcomes m, double t)
        {
            for (int i = 0; i <= 8; i++)
            {
                var f = F(t + i * .1);
                f.Owned = false;
                m.Observe(f, c);
            }
        }
        OutcomeTrace Review(TacticalOutcomes m, double t, Action<OutcomeFrame>? change = null)
        {
            var f = F(t);
            change?.Invoke(f);
            return m.Review(f, new[] { ("Cover", (ContactPoint?)f.Destination) }, c);
        }
        var mem = new TacticalOutcomes();
        Check(Good(mem, 0).Result == "favorable", "observed protection");
        Check(Review(mem, 1.4).Effects[0].Delta == 0, "one result insufficient");
        Detach(mem, 1.5);
        Good(mem, 2.4);
        var evidence = Review(mem, 3.8);
        Check(
            evidence.Effects[0].Delta == 5 && evidence.Effects[0].Results == 2,
            "two comparable results"
        );
        for (int i = 39; i <= 180; i++)
        {
            var f = F(i * .1);
            f.Protected = true;
            f.Exposure = .1;
            mem.Observe(f, c);
        }
        Check(mem.HistoryCount == 2, "no repeat trials during one continuous action");
        foreach (
            var edit in new Action<OutcomeFrame>[]
            {
                f => f.Target = "other",
                f => f.Instance = 8,
                f => f.Visible = true,
                f => f.Hurt = true,
                f => f.Origin = new(4, 0, 0),
                f => f.Known = new(20, 2, 0),
                f => f.Destination = new(7, 0, 0),
                f => f.Known = new(50, 0, 0),
            }
        )
            Check(Review(mem, 18, edit).Effects[0].Delta == 0, "comparable context only");
        Check(Review(mem, 18, f => { f.ContactLifetime = 40; f.ContactAge = 30; }).Effects[0].Delta > 0,
            "longer preset contact lifetime is respected in review");
        Check(Review(mem, 18, f => { f.ContactLifetime = 2; f.ContactAge = 2; }).Effects.Length == 0,
            "short preset contact lifetime also bounds review");
        Check(Review(mem, 40).Effects[0].Delta == 0, "retention");
        Check(Review(new(), 3.8).Effects[0].Delta == 0, "observer isolation");
        foreach (
            var edit in new Action<OutcomeFrame>[]
            {
                f => f.Protected = false,
                f => f.Exposure = .7,
                f => f.ExposureKnown = false,
                f => f.Health = .95,
                f => f.Owned = false,
                f => f.Paused = true,
            }
        )
        {
            var m = new TacticalOutcomes();
            Good(m, 0, edit);
            Check(m.HistoryCount == 0, "arrival silence/ambiguous interruption not a success");
        }
        var gap = new TacticalOutcomes();
        gap.Observe(F(0), c);
        var g = F(2);
        g.Protected = true;
        g.Exposure = .1;
        Check(gap.Observe(g, c).Result == "neutral" && gap.HistoryCount == 0, "gap neutral");
        var idle = new TacticalOutcomes();
        for (int i = 0; i <= 65; i++)
            idle.Observe(F(i * .1, "Hold"), c);
        Check(
            idle.Trace.Result == "neutral" && idle.HistoryCount == 0,
            "holding without evidence neutral"
        );
        OutcomeTrace Bad(TacticalOutcomes m, double t, bool ambiguous = false, bool forced = true)
        {
            var f = F(t, "Push");
            m.Observe(f, c);
            m.Hit(t + .05, ambiguous ? "other" : "enemy", 7, 20);
            f = F(t + .1, "Push");
            f.Health = .8;
            f.Owned = false;
            f.ForcedRetreat = forced;
            return m.Observe(f, c);
        }
        var hurt = new TacticalOutcomes();
        Check(Bad(hurt, 0).Result == "unfavorable", "own hit followed by forced retreat");
        Detach(hurt, .2);
        Bad(hurt, 1.1);
        var q = F(1.21, "Push");
        var penalty = hurt.Review(q, new[] { ("Push", (ContactPoint?)q.Destination) }, c);
        Check(penalty.Effects[0].Delta == -10, "bounded penalty");
        Check(Bad(new(), 0, true).Result == "neutral", "unidentified or other shooter neutral");
        Check(Bad(new(), 0, false, false).Result == "neutral", "damage alone not defeat");
        var covering = new TacticalOutcomes();
        covering.Observe(F(0), c);
        covering.Hit(.05, "enemy", 7, 10);
        var cv = F(.1);
        cv.Health = .8;
        cv.ForcedRetreat = true;
        Check(covering.Observe(cv, c).Result == "pending", "already in cover not forced retreat");
        var late = new TacticalOutcomes();
        late.Observe(F(0), c);
        late.Hit(7, "enemy", 7, 20);
        Check(late.Observe(F(7), c).RecognizedDamage == 0, "late damage ignored");
        var lateRetreat = new TacticalOutcomes();
        for (int i = 0; i <= 59; i++)
            lateRetreat.Observe(F(i * .1, "Push"), c);
        lateRetreat.Hit(5.95, "enemy", 7, 20);
        var lr = F(6.1, "Push");
        lr.Health = .8;
        lr.Owned = false;
        lr.ForcedRetreat = true;
        Check(
            lateRetreat.Observe(lr, c).Result == "neutral" && lateRetreat.HistoryCount == 0,
            "retreat after evaluation deadline stays neutral"
        );
        var clean = new TacticalOutcomes();
        Good(clean, 0);
        clean.Retain(new HashSet<string>());
        Check(clean.HistoryCount == 0, "native forgetting");
        foreach (
            var edit in new Action<OutcomeFrame>[]
            {
                f => f.Scoped = false,
                f => f.HasContact = false,
                f => f.ContactAge = 25,
                f => f.ContactAge = double.NaN,
                f => f.Exposure = double.NaN,
                f => f.Health = -1,
            }
        )
        {
            var m = new TacticalOutcomes();
            Good(m, 0);
            var f = F(1.5);
            edit(f);
            Check(m.Observe(f, c).State == "ended" && m.HistoryCount == 0, "scope/invalid clears");
        }
        mem.Clear();
        Check(mem.HistoryCount == 0 && !mem.HasAttempt, "encounter end");
        evidence.Effects[0].Delta = 999;
        var copy = evidence.Copy();
        copy.Effects[0].Delta = 0;
        Check(evidence.Effects[0].Delta == 999, "immutable diagnostic snapshots");
        // Repeated out-of-scope samples must not clone the full trace every tick.
        var perfIdle = new TacticalOutcomes();
        perfIdle.Clear("outcome-out-of-scope");
        long allocated = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 1000; i++)
            perfIdle.Clear("outcome-out-of-scope");
        Check(
            GC.GetAllocatedBytesForCurrentThread() - allocated == 0,
            "repeated idle cleanup is allocation free"
        );
        var options = new[] { "Hold", "Search", "Push", "FallBack", "Flank", "Cover", "Grenade" }
            .Select(x => (x, (ContactPoint?)new ContactPoint(2, 0, 0)))
            .ToArray();
        var reviewFrame = F(20);
        var noDestinations = options.Select(o => (o.Item1, (ContactPoint?)null)).ToArray();
        Check(perfIdle.HistoryCount == 0 &&
            Newtonsoft.Json.JsonConvert.SerializeObject(perfIdle.Review(reviewFrame, options, c)) ==
            Newtonsoft.Json.JsonConvert.SerializeObject(perfIdle.Review(reviewFrame, noDestinations, c)),
            "first contact preserves all seven outcome effects without reading native destinations");
        for (int i = 0; i < 100; i++)
            perfIdle.Review(reviewFrame, options, c);
        allocated = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 1000; i++)
            perfIdle.Review(reviewFrame, options, c);
        long perReview = (GC.GetAllocatedBytesForCurrentThread() - allocated) / 1000;
        Check(perReview <= 2048, "seven-choice review allocation bound: " + perReview);
        Console.WriteLine($"E04 seven-choice review: {perReview} bytes/call (desktop harness).");
        Console.WriteLine($"E04: {n} tactical outcome checks passed");
        return n;
    }
}
