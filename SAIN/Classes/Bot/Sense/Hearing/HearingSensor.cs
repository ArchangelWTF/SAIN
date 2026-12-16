using System;
using SAIN.Components;
using SAIN.Components.PlayerComponentSpace;
using SAIN.Helpers;
using SAIN.SAINComponent;
using SAIN.SAINComponent.Classes;
using SAIN.SAINComponent.Classes.EnemyClasses;
using UnityEngine;

namespace SAIN.Classes.Bot.Sense.Hearing;

public class HearingSensor : BotComponentClassBase
{
    public event Action<AISoundData, Enemy> OnEnemySoundHeard;

    public HearingInput HearingInput { get; }
    public HearingAnalysis HearingAnalysis { get; }
    public HearingDispersion HearingDispersion { get; }

    public HearingSensor(BotComponent sain)
        : base(sain)
    {
        TickRequirement = ESAINTickState.OnlyNoSleep;
        HearingInput = new HearingInput(this);
        HearingAnalysis = new HearingAnalysis(this);
        HearingDispersion = new HearingDispersion(this);
    }

    public override void Init()
    {
        HearingInput.Init();
        HearingAnalysis.Init();
        HearingDispersion.Init();
        base.Init();
    }

    public override void ManualUpdate()
    {
        HearingInput.ManualUpdate();
        HearingAnalysis.ManualUpdate();
        HearingDispersion.ManualUpdate();
        base.ManualUpdate();
    }

    public override void Dispose()
    {
        HearingInput.Dispose();
        HearingAnalysis.Dispose();
        HearingDispersion.Dispose();
        base.Dispose();
    }

    public void ReactToBulletFlyBy(AISoundData sound, float FlyByDistance)
    {
        ReactToBulletFlyBy(sound, FlyByDistance, Time.time);
    }

    internal void ReactToBulletFlyBy(AISoundData sound, float FlyByDistance, float shotTime)
    {
        bool underFire = FlyByDistance <= SAINPlugin.LoadedPreset.GlobalSettings.Mind.MaxUnderFireDistance;
        if (HearingInput.IsIgnoringSounds(underFire))
        {
            return;
        }

        // A flyby can precede the audible event. Match the source and emission time,
        // not an unrelated shot heard earlier in the encounter.
        float factor = HearingTiming.FlyByFactor(
            sound.Enemy.Hearing.LastAudibleShotAt,
            shotTime,
            GlobalSettings.Hearing.HEAR_DISPERSION_BULLET_FELT_MOD
        );
        Vector3 EstimatedPosition = HearingDispersion.CalcRandomizedPosition(sound, factor);
        ReactToBulletFlyBy(sound, FlyByDistance, EstimatedPosition, underFire);
        OnEnemySoundHeard?.Invoke(sound, sound.Enemy);
    }

    public void ReactToHeardSound(AISoundData sound)
    {
        Vector3 EstimatedPosition;
        if (HearingAnalysis.CheckIfSoundHeard(sound))
        {
            if (sound.IsGunShot)
            {
                var hearing = sound.Enemy.Hearing;
                hearing.LastAudibleShotAt = Mathf.Max(hearing.LastAudibleShotAt, sound.Sound.TimeCreated);
                if (!ReactToGunshot(sound))
                {
                    return;
                }
            }
            EstimatedPosition = HearingDispersion.CalcRandomizedPosition(sound, 1f);
            Bot.Squad.SquadInfo?.AddPointToSearch(sound.Enemy, EstimatedPosition, sound, Bot);
            OnEnemySoundHeard?.Invoke(sound, sound.Enemy);
        }
    }

    private readonly DistantGunfireReaction _distantGunfire = new();

    private bool ReactToGunshot(AISoundData sound)
    {
        var settings = SAINPlugin.LoadedPreset.GlobalSettings.Hearing;
        if (
            !settings.TacticalGunfire
            || sound.Enemy == null
            || !TacticalRoleScope.Supports(Bot, sound.Enemy.EnemyPlayer)
            || !TacticalIntegration.Allows(Bot)
        )
        {
            return ShallChaseGunshot(sound.PlayerDistance);
        }
        float now = Time.time;
        var enemy = sound.Enemy;
        var search = Bot.Info.PersonalitySettings.Search;
        var reaction = _distantGunfire.Decide(
            settings,
            now,
            sound.Sound.TimeCreated,
            sound.PlayerDistance,
            search.AudioStraightDistanceToIgnore,
            enemy.Status.TimeLastShotAtMe,
            enemy.Status.TimeLastShotMe,
            Bot.HasEnemy && Bot.GoalEnemy != null && Bot.GoalEnemy.EnemyProfileId != enemy.EnemyProfileId,
            search.WillChaseDistantGunshots,
            !Bot.Player.IsSprintEnabled
        );
        var journal = Bot.DiagnosticJournal;
        if (journal?.Sample(Bot.ProfileId, "P03") == true)
        {
            journal.Detail(
                Bot,
                "P03",
                "evaluated",
                new
                {
                    reaction = reaction.ToString(),
                    distance = sound.PlayerDistance,
                    age = now - sound.Sound.TimeCreated,
                    search.WillChaseDistantGunshots,
                },
                enemy.EnemyProfileId
            );
        }
        if (reaction == GunfireResponse.Native)
        {
            return ShallChaseGunshot(sound.PlayerDistance);
        }
        if (reaction == GunfireResponse.Glance)
        {
            BotOwner.Steering?.LookToPoint(sound.Position + Vector3.up * 1.2f);
        }
        return reaction == GunfireResponse.Search;
    }

    private bool ShallChaseGunshot(float Distance)
    {
        var searchSettings = Bot.Info.PersonalitySettings.Search;
        if (searchSettings.WillChaseDistantGunshots)
        {
            return true;
        }
        if (Distance > searchSettings.AudioStraightDistanceToIgnore)
        {
            return false;
        }
        return true;
    }

    private void ReactToBulletFlyBy(AISoundData sound, float ProjectionPointDistance, Vector3 EstimatedPosition, bool UnderFire)
    {
        Enemy enemy = sound.Enemy;
        if (UnderFire)
        {
            BotOwner?.HearingSensor?.OnEnemySounHearded?.Invoke(EstimatedPosition, sound.PlayerDistance, sound.SoundType.Convert());
            Bot.Memory.SetUnderFire(enemy, EstimatedPosition);
            enemy.SetEnemyAsSniper(enemy.RealDistance > Bot.Info.PersonalitySettings.General.ENEMYSNIPER_DISTANCE);
        }
        Bot.Suppression.CheckAddSuppression(enemy, ProjectionPointDistance);
        enemy.Status.RegisterEnemyFlyBy();
        Bot.Squad.SquadInfo?.AddPointToSearch(enemy, EstimatedPosition, sound, Bot);
    }
}
