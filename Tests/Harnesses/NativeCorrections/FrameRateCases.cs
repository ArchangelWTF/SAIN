using SAIN.Helpers;
using SAIN.SAINComponent.Classes.Mover;

internal static class FrameRateCases
{
    internal static void Run()
    {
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
}
