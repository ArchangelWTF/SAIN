using SAIN.SAINComponent.Classes.EnemyClasses;
using UnityEngine;

internal static class SamplingChecks
{
    internal static void RunCrowdedScene(Action<bool, string> check)
    {
        var sampler = new SceneExposure();
        sampler.RefreshFixtures(Time.time);
        var targets = Enumerable.Range(0, 32).Select(_ => new EFT.Player()).ToArray();
        var seenInShade = new bool[targets.Length];
        for (int frame = 0; frame < 100; frame++)
        {
            Time.frameCount++;
            Time.realtimeSinceStartup = Time.time += 1f / 60f;
            int before = sampler.AiSamples;
            for (int observer = 0; observer < 4; observer++)
            for (int i = 0; i < targets.Length; i++)
            {
                float level = sampler.Read(targets[i], Vector3.up, Time.time, true);
                seenInShade[i] |= level >= 0f && level < 0.6f;
            }
            sampler.MeasurePendingAi(Time.time);
            check(
                sampler.AiSamples - before <= 1,
                "32 targets, four observers: one AI sample per frame"
            );
            check(sampler.PendingAi < targets.Length, "waiting targets are deduplicated");
        }
        check(seenInShade.All(v => v), "late targets are served despite sustained demand");
        int pending = sampler.PendingAi;
        sampler.ResetCounters();
        sampler.MeasurePendingAi(Time.time);
        check(
            sampler.AiSamples == 0 && sampler.PendingAi == pending,
            "summary rollover preserves the frame budget and queue"
        );
        var raid = sampler.AiLightingFrames;
        check(
            raid.MaxSamplesPerFrame == 1 && raid.FramesOverBudget == 0,
            "raid totals survive diagnostic rollover under sustained demand"
        );
        // Exercise the actual sampling path if a sampler recovery allows another read in the same frame.
        for (int repeat = 0; repeat < 2; repeat++)
        {
            sampler.Reset();
            sampler.RefreshFixtures(Time.time);
            sampler.Read(targets[0], Vector3.up, Time.time, true);
        }
        check(
            raid.MaxSamplesPerFrame == 3 && raid.FramesOverBudget == 1,
            "three real measurements count one violating frame even across sampler resets"
        );
        sampler.EndRaid();
        check(
            raid.MaxSamplesPerFrame == 3
                && sampler.AiLightingFrames.MaxSamplesPerFrame == 0
                && sampler.AiLightingFrames.FramesOverBudget == 0,
            "ending the raid retains final totals for the writer and starts fresh for the next raid"
        );
    }
}
