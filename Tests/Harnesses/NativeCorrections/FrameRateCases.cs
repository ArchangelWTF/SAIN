using SAIN.Helpers;
using SAIN.SAINComponent.Classes.EnemyClasses;
using SAIN.SAINComponent.Classes.Mover;

internal static class FrameRateCases
{
    internal static void Run()
    {
        VerifyEnemyLookClock();
        foreach (int fps in new[] { 30, 40, 60, 120, 144, 240 })
        {
            float dt = 1f / fps;
            float aimError = 1f, postureError = 1f, movement = 0f;
            var sweep = new VisionSweepClock(0d);
            var posture = new MovementSampleClock();
            float accumulated = posture.Elapsed(0d);
            int batches = 0;
            var search = new CandidateProbeClock();
            int candidates = search.Take(0d);
            for (int tick = 1; tick <= fps; tick++)
            {
                double now = (double)tick / fps;
                aimError *= 1f - BotFrameTiming.Blend(.1f, dt);
                postureError *= 1f - BotFrameTiming.Blend(.2f, dt);
                accumulated += posture.Elapsed(now);
                candidates += search.Take(now);
                Check(search.Take(now) == 0, "duplicate candidate tick");
                movement = BotFrameTiming.SmoothMovement(.625f * BotFrameTiming.ReferenceStep, movement, .1f, dt);
                if (sweep.TryStart(now, out double sweepTime))
                {
                    batches++;
                    Check(Math.Abs(sweepTime - batches / 20d) < 1e-8, "per-enemy sweep timestamp");
                }
                if (sweep.TryStart(now, out _)) throw new Exception("Duplicate sweep on one frame");
            }
            Check(Math.Abs(aimError - Math.Pow(.9, 60)) < 1e-6, "aim convergence");
            Check(Math.Abs(postureError - Math.Pow(.8, 60)) < 1e-7, "native pose convergence");
            Check(Math.Abs(accumulated - 1f) < 1e-5, "lean and pose clock");
            Check(candidates == 61 && search.Take(60d) == 2, "one candidate per reference frame with bounded catch-up");
            Check(batches == 20, "LOS batches per second");
            Check(movement > .01f && movement < 3.01f, "Scav walk and unaffected PMC threshold");
            for (int tick = 0; tick < fps; tick++)
                movement = BotFrameTiming.SmoothMovement(.5f * BotFrameTiming.ReferenceStep, movement, .1f, dt);
            Check(movement < .01f, "slow strafe keeps its reference threshold");
            Check(BotFrameTiming.SmoothMovement(0f, movement, .1f, 0f) == movement, "paused movement");
            Check(sweep.TryStart(3d, out _) && !sweep.TryStart(3.001d, out _), "no burst after a hitch");

            void Check(bool result, string name)
            {
                if (!result) throw new Exception($"{name} failed at {fps} FPS");
            }
        }
        // Alternate short and long frames over exactly one second of game time.
        float error = 1f;
        for (int pair = 0; pair < 30; pair++)
            foreach (float dt in new[] { 1f / 120f, 1f / 40f })
                error *= 1f - BotFrameTiming.Blend(.1f, dt);
        if (Math.Abs(error - Math.Pow(.9, 60)) > 1e-6)
            throw new Exception("Variable render cadence changed steering");
    }

    private static void VerifyEnemyLookClock()
    {
        foreach (float delay in new[] { .27f, 1f, 2f })
        {
            Expect(InitialSight.AdjustDelay(delay, true, false, false), delay * 2.5f, "unaware PMC");
            Expect(InitialSight.AdjustDelay(delay, true, true, false), delay, "PMC reacquisition");
            Expect(InitialSight.AdjustDelay(delay, true, false, true), delay, "alerted PMC");
            Expect(InitialSight.AdjustDelay(delay, false, false, false), delay, "non-PMC first sight");
        }

        const float interval = 1f / 16f;
        var clock = new EnemyLookClock(0.9f);
        var second = new EnemyLookClock(0f);
        if (clock.IsDue(.8f) || !clock.IsDue(1f))
            throw new Exception("Initial look staggering changed");
        Expect(clock.Sample(1f, interval, true, true), 0f, "first check after spawn");
        Expect(second.Sample(1.02f, interval, true, true), 0f, "independent target");
        if (clock.IsDue(1f) || clock.IsDue(1f + interval) || !clock.IsDue(1.067f))
            throw new Exception("Polling cadence changed");
        Expect(clock.Sample(1.067f, interval, true, true), .067f, "elapsed time, not deadline overshoot");
        Expect(second.Sample(1.13f, interval, true, true), .11f, "independent elapsed time");
        Expect(clock.Sample(1.2f, interval, true, false), .133f, "visibility decay");
        Expect(clock.Sample(1.3f, interval, true, false), .1f, "continued decay");
        Expect(clock.Sample(1.4f, interval, true, true), 0f, "emerging from cover");
        Expect(clock.Sample(1.5f, .5f, false, false), 0f, "standby");
        Expect(clock.Sample(2.1f, interval, true, true), 0f, "wake");
        Expect(clock.Sample(3f, interval, true, true), 0f, "hitch");
        Expect(clock.Sample(3.1f, .31f, true, true), .1f, "hitch recovery");
        Expect(clock.Sample(3.45f, interval, true, true), .35f, "scheduled distant check");
        if (!clock.IsDue(.2f))
            throw new Exception("Clock rewind left a stale deadline");
        Expect(clock.Sample(.2f, interval, true, true), 0f, "rewind");

        foreach (int fps in new[] { 30, 60, 144, 240 })
        {
            var contact = new EnemyLookClock(0f);
            float credit = 0f, lastSample = 0f;
            contact.Sample(1f, interval, true, true);
            for (int tick = 1; tick <= fps * 5; tick++)
            {
                float now = 1f + (float)tick / fps;
                if (!contact.IsDue(now)) continue;
                credit += contact.Sample(now, interval, true, true);
                lastSample = now;
            }
            Expect(credit, lastSample - 1f, $"continuous visibility at {fps} FPS");
        }

        static void Expect(float actual, float expected, string scenario)
        {
            if (Math.Abs(actual - expected) > .00001f)
                throw new Exception($"{scenario}: expected {expected}, got {actual}");
        }
    }
}
