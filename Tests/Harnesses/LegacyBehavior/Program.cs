using SAIN.Classes.Bot.Sense.Hearing;
using SAIN.Preset.Shared.Enums;
using SAIN.Preset.Shared.GlobalSettings.Categories;

Scene.Verify();

internal partial class Scene
{
    private static int checks;
    private static void Check(bool success, string label)
    {
        if (!success) throw new Exception(label);
        checks++;
    }

    internal static void Verify()
    {
        VerifySound();
        VerifyRush();
        VerifyCover();
        VerifyMovement();
        Console.WriteLine($"{checks} legacy behavior checks passed.");
    }

    private static void VerifySound()
    {
        var settings = new HearingSettings();
        int draws = 0;
        float Sample(float min, float max)
        {
            Check(min == .5f && max == 1.5f, "ordered bounds");
            draws++;
            return max;
        }
        float Delay(string active, string source, bool known, SAINSoundType type = SAINSoundType.FootStep) =>
            HearingTiming.Reaction(settings.GetDelaySettings(type), active, source, known, Sample);
        Check(Delay(null, "a", true) == .2f && Delay("a", "a", false) == .2f, "default delay");
        settings.BaseHearingDelaySettings = new(.125f, .25f, .5f, .75f);
        Check(Delay(null, "a", false) == .125f, "peace");
        Check(Delay("a", "a", false) == .25f, "active");
        Check(Delay("b", "a", true) == .5f, "known");
        Check(Delay("b", "a", false) == .75f && draws == 0, "unknown, fixed delays do not draw");
        settings.HEARINGDELAY_SETTINGS[SAINSoundType.Shot] = new(0, .5f, .25f, .125f, 1.5f, .5f);
        Check(Delay(null, "a", false, SAINSoundType.Shot) == 0 && draws == 0, "immediate");
        var sound = new AISoundData { ReactionDelay = Delay("a", "a", true, SAINSoundType.Shot) };
        Check(sound.ReactionDelay == .75f && Delay("a", "a", true) == .25f, "sound-specific multiplier");
        var scene = new Scene();
        scene.SoundDataToReactTo.Add(sound);
        scene.SoundDataToReactTo.Add(new AISoundData { Active = false, ReactionDelay = 1 });
        settings.HEARINGDELAY_SETTINGS.Clear();
        Time.time = 10.86f;
        scene.ProcessSoundReactions();
        Check(scene.reactions == 0 && scene.SoundDataToReactTo.Count == 1, "preserve travel time and remove stale sound");
        Time.time = 10.875f;
        scene.ProcessSoundReactions();
        scene.ProcessSoundReactions();
        Check(draws == 1 && scene.reactions == 1 && scene.SoundDataToReactTo.Count == 0, "single reaction after one draw");
        Check(Delay("a", "a", true, SAINSoundType.Shot) == .25f, "fallback after removal");
        Check(HearingTiming.FlyByFactor(2.01f, 2, 2) == 1, "audible source");
        Check(HearingTiming.FlyByFactor(1, 2, 2) == 2 && HearingTiming.FlyByFactor(3, 2, 2) == 2, "unrelated sounds");

        scene._pendingImpacts.Add((12, scene.current, null, 0, 0));
        scene._pendingImpacts.Add((11, new Enemy(), null, 0, 0));
        Time.time = 11;
        scene.ProcessImpacts();
        Check(scene.reactions == 1 && scene._pendingImpacts.Count == 1, "discard stale sources and keep future impacts");
        Time.time = 12;
        scene.ProcessImpacts();
        Check(scene.reactions == 2 && scene._pendingImpacts.Count == 0, "delayed impact arrives once");
        scene.HasEnemy = true;
        scene._pendingImpacts.Add((12, scene.current, null, 0, 0));
        scene.ProcessImpacts();
        Check(scene.reactions == 2 && scene._pendingImpacts.Count == 0, "drop at-peace impacts after entering combat");

        var hearing = GlobalSettingsClass.Instance.Hearing;
        hearing.HEAR_DISPERSION_MIN = .6f;
        scene.CalcRandomizedPosition(sound, 1);
        Check(scene.radius == .6f, "minimum estimation radius");
        scene.CalcRandomizedPosition(sound, 2);
        Check(scene.radius == .8f, "unheard factor above the minimum");
        scene.CalcRandomizedPosition(sound, 200);
        Check(scene.radius == hearing.HEAR_DISPERSION_MAX_DISPERSION, "maximum still enforced");
        scene.radius = -1;
        sound.Enemy.LastKnownPlace = new(1);
        scene.CalcRandomizedPosition(sound, 2);
        Check(scene.radius == -1, "nearby last known position takes priority");
    }

    private static void VerifyRush()
    {
        var scene = new Scene { blocked = true };
        scene.FileSettings.Move.JUMP_TOGGLE = true;
        var rush = scene.PersonalitySettings.Rush;
        rush.CanBunnyHop = false;
        rush.BunnyHopChance = 100;
        scene.checkJumpEnemyInSight();
        Check(scene.jumps == 0 && !scene._jumpedThisRush, "blocked attempt");
        Time.time += 4;
        scene.blocked = false;
        scene.checkJumpEnemyInSight();
        Check(scene.jumps == 1 && !scene._shallBunnyHop, "independent first jump");
        Time.time += 4;
        scene.checkJumpEnemyInSight();
        Check(scene.jumps == 1, "no repeat after timer");
        Time.time += 4;
        rush.CanBunnyHop = true;
        scene.checkJumpEnemyInSight();
        scene.checkJumpEnemyInSight();
        Check(scene.jumps == 3 && scene._shallBunnyHop, "repeat allowed");
        rush.CanBunnyHop = false;
        scene.checkJumpEnemyInSight();
        Check(scene.jumps == 3 && !scene._shallBunnyHop, "live switch");
    }

    private static void VerifyCover()
    {
        var enemy = new Enemy { TimeSinceSeen = 3 };
        var scene = new Scene();
        scene.FileSettings.Grenade.TimeSinceSeenBeforeThrow = 4;
        Check(!scene.CanThrowAtEnemy(enemy, out var reason) && reason == "enemySeenRecent", "hidden cooldown");
        scene.FileSettings.Grenade.TimeSinceSeenBeforeThrow = 3;
        Check(scene.CanThrowAtEnemy(enemy, out _), "cooldown boundary");
        enemy.IsVisible = true;
        Check(!scene.CanThrowAtEnemy(enemy, out _), "visibility still gated");
        scene._canThrowAtVisEnemies = true;
        scene.FileSettings.Grenade.TimeSinceSeenBeforeThrow = 6;
        Check(scene.CanThrowAtEnemy(enemy, out _), "independent visible setting");
        enemy.IsVisible = false;
        var cover = scene.PersonalitySettings.Cover;
        cover.CanShiftCoverPosition = true;
        cover.ShiftCoverTimeMultiplier = 1;
        Check(!scene.shallShiftCover(enemy, out _), "default wait");
        cover.ShiftCoverTimeMultiplier = .5f;
        Check(scene.shallShiftCover(enemy, out _) && scene.ShiftResetTimer == Time.time + 15, "short wait");
        Check(!scene.shallShiftCover(enemy, out _) && scene.TimeForNewShift == Time.time + 10, "unchanged cooldown");
        Time.time += 11;
        enemy.Seen = false;
        enemy.TimeSinceSeen = 9;
        cover.ShiftCoverTimeMultiplier = 2;
        Check(!scene.shallShiftCover(enemy, out _) && !scene.shallShiftCover(null, out _), "long wait");
        enemy.TimeSinceSeen = 11;
        Check(scene.shallShiftCover(enemy, out _), "factor applied once");
        var move = GlobalSettingsClass.Instance.Move;
        move.PRONE_TOGGLE = scene.FileSettings.Move.PRONE_TOGGLE = true;
        foreach (bool global in new[] { false, true })
        foreach (bool local in new[] { false, true })
        {
            move.PRONE_SUPPRESS_TOGGLE = global;
            scene.FileSettings.Move.PRONE_SUPPRESS_TOGGLE = local;
            Check(scene.TrySetProneConditional(enemy) == (global && local) && scene.prone == (global && local), "both permissions");
        }
        move.PRONE_SUPPRESS_TOGGLE = false;
        scene.CurrentSelfDecision = ESelfActionType.FirstAid;
        Check(scene.TrySetProneConditional(enemy), "independent self action");
    }

    private static void VerifyMovement()
    {
        var scene = new Scene();
        var move = GlobalSettingsClass.Instance.Move;
        move.BotSprintCurrentCornerAngleMax = 45;
        Check(scene.GetSprintStatus(default) == EBotSprintStatus.Running, "35 degrees below limit");
        move.BotSprintCurrentCornerAngleMax = 25;
        Check(scene.GetSprintStatus(default) == EBotSprintStatus.Turning, "35 degrees above limit");
        move.BotSprintNotMovingCheckFreq = 1;
        move.BOT_NOMOVE_RECALC_TIME = 3;
        Time.time = 50;
        Check(!scene.CheckStuck(false, new()), "first sample");
        Time.time += .75f;
        Check(!scene.CheckStuck(false, new()) && scene._lastCheckStuckTime == 50, "sample interval");
        Time.time = 52.25f;
        Check(!scene.CheckStuck(false, new()) && scene._lastCheckStuckTime == Time.time, "custom wait");
        Time.time += 1;
        Check(scene.CheckStuck(false, new()) && scene.PathRecalcRequested, "stuck path recalculated");
        Check(new Scene { obstruction = true }.CheckStuck(false, new()), "obstruction remains immediate");
        var leaf = new Scene { detour = true, obstruction = true };
        Check(leaf.CheckStuck(false, new()) && !leaf.PathRecalcRequested && leaf._timeNotMoving < 0, "walking round a leaf keeps the path");
    }
}
