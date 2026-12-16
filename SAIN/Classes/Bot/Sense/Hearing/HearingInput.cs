using System;
using System.Collections.Generic;
using EFT;
using EFT.Ballistics;
using SAIN.Components;
using SAIN.Components.BotControllerSpace.Classes;
using SAIN.Components.PlayerComponentSpace;
using SAIN.Helpers;
using SAIN.Models.Structs;
using SAIN.Preset.Shared.Enums;
using SAIN.SAINComponent;
using SAIN.SAINComponent.Classes.EnemyClasses;
using UnityEngine;

namespace SAIN.Classes.Bot.Sense.Hearing;

public class HearingInput(HearingSensor hearingSensor) : BotSubClass<HearingSensor>(hearingSensor), IBotClass
{
    private const float BOT_DEAF_TIME_INTERVAL = 0.75f;
    private const float DeafenCoef_Gunfire = 0.33f;
    private const float DeafenCoef_Suppressed = 0.33f;
    private const float DeafenCoef_Convo = 0.4f;
    private const float DeafenCoef_Generic = 0.3f;

    private const float IMPACT_HEAR_FREQUENCY = 0.5f;
    private const float IMPACT_HEAR_FREQUENCY_FAR = 0.05f;
    private const float IMPACT_MAX_HEAR_DISTANCE_SQR = 50f * 50f;
    private const float IMPACT_DANGER_DISTANCE_SQR = 25f * 25f;
    private const float IMPACT_DISPERSION_COEF = 25f;

    private bool _ignoreUnderFire = false;
    private BotHearingClass _impactSource;
    private bool _ignoreHearing = false;

    private float _botDeafenedUntilTime = -1f;

    public bool IsBotDeafened
    {
        get { return Time.time < _botDeafenedUntilTime; }
    }

    public override void Init()
    {
        PlayerComponent.OnBulletFlyBy += OnBulletFlyBy;
        _impactSource = BotManagerComponent.Instance?.BotHearing;
        if (_impactSource != null)
        {
            _impactSource.BulletImpact += BulletImpacted;
        }
        base.Init();
    }

    protected void OnBulletFlyBy(PlayerComponent Source, Shot Bullet)
    {
        Enemy Enemy = Bot.EnemyController.CheckAddEnemy(Source.Player);
        if (Enemy != null)
        {
            SoundEvent SoundEvent = new(SAINSoundType.BulletImpact, Source.Position, Source, 100, 1, 999);
            AISoundData Sound = new(SoundEvent, Bot, PlayerComponent.GetDistanceToPlayer(Source.ProfileId), Enemy);
            Vector3 BulletPosition = Bullet.CurrentPosition;
            Vector3 MyHeadPosition = Bot.Transform.HeadData.HeadPosition;
            float Dist = (BulletPosition - MyHeadPosition).magnitude;
            BaseClass.ReactToBulletFlyBy(Sound, Dist, Time.time - Bullet.TimeSinceShot);
        }
    }

    public override void ManualUpdate()
    {
        CheckResetHearing();
        base.ManualUpdate();
    }

    public event Action<AISoundData> OnFriendlySoundHeard;

    public readonly List<AISoundData> SoundDataToReactTo = [];
    public readonly List<AISoundData> AISoundCachedEvents = [];
    public readonly List<AISoundData> AISoundCachedEvents_Conversations = [];
    public readonly List<AISoundData> AISoundCachedEvents_Gunshots = [];
    public readonly List<AISoundData> AISoundCachedEvents_Gunshots_Suppressed = [];

    public bool IsIgnoringSounds(bool includingGunfire = true)
    {
        if (!Bot.BotActive)
        {
            return true;
        }

        if (Bot.GameEnding)
        {
            return true;
        }

        if (_ignoreHearing && (_ignoreUnderFire || !includingGunfire))
        {
            return true;
        }

        return false;
    }

    public void CheckAddSoundToCache(SoundEvent Sound, float PlayerDistance)
    {
        if (Bot.Hearing.HearingInput.IsIgnoringSounds(Sound.SoundType.IsGunShot()))
        {
            return;
        }

        if (Bot.EnemyController != null)
        {
            string active = Bot.GoalEnemy?.EnemyProfileId;
            bool known =
                active != null
                && active != Sound.ProfileId
                && Bot.EnemyController.Enemies.TryGetValue(Sound.ProfileId, out var previous)
                && previous?.EnemyKnown == true;
            Enemy enemy = Bot.EnemyController.CheckAddEnemy(Sound.GetPlayer());

            if (enemy == null && Sound.SoundType != SAINSoundType.Conversation)
            {
                return;
            }

            if (
                Sound.IsAI
                && enemy != null
                && Sound.SoundType is (SAINSoundType.FootStep or SAINSoundType.Sprint or SAINSoundType.Jump or SAINSoundType.Land)
            )
            {
                var options = SAINPlugin.LoadedPreset.GlobalSettings.Hearing.MovementSounds;
                bool enabled = options?.Enabled == true;
                if (Sound.IsMovementPlayback && (!enabled || Time.time - Sound.TimeCreated > 1f))
                {
                    return;
                }
                if (
                    enabled
                    && !enemy.Hearing.AcceptMovementSound(
                        Sound.SoundType,
                        Sound.IsMovementPlayback,
                        Sound.TimeCreated,
                        options.MinimumInterval
                    )
                )
                {
                    return;
                }
            }

            AISoundData Data = new(Sound, Bot, PlayerDistance, enemy)
            {
                ReactionDelay = HearingTiming.Reaction(
                    GlobalSettings.Hearing.GetDelaySettings(Sound.SoundType),
                    active,
                    Sound.ProfileId,
                    known,
                    UnityEngine.Random.Range
                ),
            };

            switch (Sound.SoundType)
            {
                case SAINSoundType.Shot:
                    AISoundCachedEvents_Gunshots.Add(Data);
                    break;

                case SAINSoundType.SuppressedShot:
                    AISoundCachedEvents_Gunshots_Suppressed.Add(Data);
                    break;

                case SAINSoundType.Conversation:
                    AISoundCachedEvents_Conversations.Add(Data);
                    break;

                default:
                    AISoundCachedEvents.Add(Data);
                    break;
            }
        }
    }

    public void ProcessAISoundCache()
    {
        UnityEngine.Profiling.Profiler.BeginSample("Process Sounds For Bots");

        bool wasDeafened = IsBotDeafened;
        bool deafeningSoundHeard = false;

        // Process gunshots first, since they can trigger a bot to be deaf to other sounds
        if (
            AISoundCachedEvents_Gunshots.Count > 0
            && ProcessGunshots(AISoundCachedEvents_Gunshots, wasDeafened, DeafenCoef_Gunfire, SoundDataToReactTo)
        )
        {
            deafeningSoundHeard = true;
            wasDeafened = true;
        }

        if (
            AISoundCachedEvents_Gunshots_Suppressed.Count > 0
            && ProcessGunshots(AISoundCachedEvents_Gunshots_Suppressed, wasDeafened, DeafenCoef_Suppressed, SoundDataToReactTo)
        )
        {
            deafeningSoundHeard = true;
            wasDeafened = true;
        }

        // Process most sounds if we aren't deafened
        if (AISoundCachedEvents_Conversations.Count > 0)
        {
            ProcessSounds(AISoundCachedEvents_Conversations, wasDeafened, DeafenCoef_Convo, SoundDataToReactTo);
        }

        if (AISoundCachedEvents.Count > 0)
        {
            ProcessSounds(AISoundCachedEvents, wasDeafened, DeafenCoef_Generic, SoundDataToReactTo);
        }

        ProcessSoundReactions();
        ProcessImpacts();

        if (deafeningSoundHeard)
        {
            DeafenBot(BOT_DEAF_TIME_INTERVAL);
        }

        UnityEngine.Profiling.Profiler.EndSample();
    }

    private void ProcessSoundReactions()
    {
        for (int i = SoundDataToReactTo.Count - 1; i >= 0; i--)
        {
            AISoundData sound = SoundDataToReactTo[i];

            if (sound.Sound.IsValid())
            {
                if (!sound.HasArrived(sound.ReactionDelay))
                {
                    continue;
                }
                TryReactToSound(sound);
            }
            SoundDataToReactTo.RemoveAt(i);
        }
    }

    private void DeafenBot(float duration)
    {
        if (duration <= 0f)
        {
            return;
        }

        float deafenedUntilTime = Time.time + duration;

        if (deafenedUntilTime > _botDeafenedUntilTime)
        {
            _botDeafenedUntilTime = deafenedUntilTime;
        }
    }

    private void TryReactToSound(AISoundData Sound)
    {
        if (Sound.Enemy != null)
        {
            BaseClass.ReactToHeardSound(Sound);
        }
        else
        {
            OnFriendlySoundHeard?.Invoke(Sound);
        }
    }

    private static bool ProcessSounds(List<AISoundData> Sounds, bool PreviouslyDeaf, float DeafenCoef, List<AISoundData> Results)
    {
        bool DeafeningShot = false;
        int Count = Sounds.Count;
        if (Count > 0)
        {
            Sounds.Sort((a, b) => a.PlayerDistance.CompareTo(b.PlayerDistance));
            for (int i = 0; i < Count; i++)
            {
                AISoundData Sound = Sounds[i];
                // If Sounds is closer than or equal to the input fraction of the Baserange of this sound, always report it. If we are checking gunshots, then this sound will deafen the bot for a duration.
                if (Sound.PlayerDistance <= Sound.Sound.BaseRangeWithVolume)
                {
                    if (PreviouslyDeaf && Sound.PlayerDistance > Sound.Sound.BaseRangeWithVolume * DeafenCoef)
                    {
                        continue;
                    }

                    Results.Add(Sound);
                }
            }
            Sounds.Clear();
        }
        return DeafeningShot;
    }

    private static bool ProcessGunshots(List<AISoundData> Sounds, bool previouslyDeaf, float DeafenCoef, List<AISoundData> Results)
    {
        bool DeafeningShot = false;
        int Count = Sounds.Count;
        if (Count > 0)
        {
            Sounds.Sort((a, b) => a.PlayerDistance.CompareTo(b.PlayerDistance));
            for (int i = 0; i < Count; i++)
            {
                AISoundData Sound = Sounds[i];
                // If Sounds is closer than or equal to the input fraction of the Baserange of this sound, always report it. If we are checking gunshots, then this sound will deafen the bot for a duration.
                if (Sound.PlayerDistance <= Sound.Sound.BaseRangeWithVolume)
                {
                    bool thisShotDeafened = Sound.PlayerDistance <= Sound.Sound.BaseRangeWithVolume * DeafenCoef;
                    if (previouslyDeaf && !thisShotDeafened)
                    {
                        continue;
                    }

                    if (!DeafeningShot)
                    {
                        DeafeningShot = thisShotDeafened;
                    }

                    Results.Add(Sound);
                }
            }
            Sounds.Clear();
        }
        return DeafeningShot;
    }

    private void CheckResetHearing()
    {
        if (!_ignoreHearing)
        {
            if (_ignoreUnderFire)
            {
                _ignoreUnderFire = false;
            }

            return;
        }
        if (_ignoreUntilTime > 0 && _ignoreUntilTime < Time.time)
        {
            _ignoreHearing = false;
            _ignoreUnderFire = false;
            return;
        }
        if (Bot.EnemyController.VisibleEnemies.Count > 0)
        {
            _ignoreHearing = false;
            _ignoreUnderFire = false;
            return;
        }
    }

    public override void Dispose()
    {
        if (_impactSource != null)
        {
            _impactSource.BulletImpact -= BulletImpacted;
        }
        _impactSource = null;
        SoundDataToReactTo.Clear();
        _pendingImpacts?.Clear();
        AISoundCachedEvents.Clear();
        AISoundCachedEvents_Conversations.Clear();
        AISoundCachedEvents_Gunshots.Clear();
        AISoundCachedEvents_Gunshots_Suppressed.Clear();
        PlayerComponent.OnBulletFlyBy -= OnBulletFlyBy;
        base.Dispose();
    }

    private void BulletImpacted(Shot bullet)
    {
        if (IsIgnoringSounds(true))
        {
            return;
        }

        float currentTime = Time.time;

        if (_nextHearImpactTime > currentTime)
        {
            return;
        }

        if (Bot.HasEnemy)
        {
            return;
        }

        var player = bullet.Player?.iPlayer;
        if (player == null)
        {
            return;
        }

        var enemy = Bot.EnemyController.GetEnemy(player.ProfileId, true);
        if (enemy == null)
        {
            return;
        }

        if (!SoundListenerStarted(enemy.EnemyPlayerComponent))
        {
            return;
        }

        if (Bot.PlayerComponent.AIData.PlayerLocation.InBunker != enemy.EnemyPlayerComponent.AIData.PlayerLocation.InBunker)
        {
            return;
        }

        float sqrDistance = (bullet.CurrentPosition - Bot.Position).sqrMagnitude;

        if (sqrDistance > IMPACT_MAX_HEAR_DISTANCE_SQR)
        {
            _nextHearImpactTime = currentTime + IMPACT_HEAR_FREQUENCY_FAR;
            return;
        }
        _nextHearImpactTime = currentTime + IMPACT_HEAR_FREQUENCY;

        float dispersion = Mathf.Max(Mathf.Sqrt(sqrDistance) / IMPACT_DISPERSION_COEF, GlobalSettings.Hearing.HEAR_DISPERSION_MIN);
        Vector3 random = UnityEngine.Random.onUnitSphere;
        random.y = 0;
        random = random.normalized * dispersion;
        Vector3 estimatedPos = enemy.EnemyPosition + random;

        SAINHearingReport report = new()
        {
            position = estimatedPos,
            soundType = SAINSoundType.BulletImpact,
            placeType = EEnemyPlaceType.Hearing,
            isDanger = sqrDistance < IMPACT_DANGER_DISTANCE_SQR,
            shallReportToSquad = true,
        };

        // This callback already represents the impact at the listener. It bypasses the sound queue.
        float delay = HearingTiming.Reaction(
            GlobalSettings.Hearing.GetDelaySettings(SAINSoundType.BulletImpact),
            null,
            enemy.EnemyProfileId,
            false,
            UnityEngine.Random.Range
        );
        if (delay == 0f)
        {
            ReportImpact(enemy, report, currentTime, sqrDistance, dispersion);
        }
        else
        {
            (_pendingImpacts ??= new()).Add((currentTime + delay, enemy, report, sqrDistance, dispersion));
        }
    }

    private List<(float Due, Enemy Source, SAINHearingReport Report, float DistanceSqr, float Dispersion)> _pendingImpacts;

    private void ProcessImpacts()
    {
        if (_pendingImpacts == null || _pendingImpacts.Count == 0)
        {
            return;
        }
        float now = Time.time;
        for (int i = 0; i < _pendingImpacts.Count; )
        {
            var pending = _pendingImpacts[i];
            if (pending.Due > now)
            {
                i++;
                continue;
            }
            _pendingImpacts.RemoveAt(i);
            if (
                Bot.HasEnemy
                || IsIgnoringSounds(true)
                || Bot.EnemyController.GetEnemy(pending.Source.EnemyProfileId, true) != pending.Source
            )
            {
                continue;
            }
            ReportImpact(pending.Source, pending.Report, now, pending.DistanceSqr, pending.Dispersion);
        }
    }

    private void ReportImpact(Enemy enemy, SAINHearingReport report, float currentTime, float sqrDistance, float dispersion)
    {
        enemy.Hearing.SetHeard(report, currentTime);
        var estimatedPos = report.position;
        Bot.DiagnosticJournal?.Detail(
            Bot,
            "bullet-impact",
            "heard-impact",
            new
            {
                distance = Mathf.Sqrt(sqrDistance),
                dispersion,
                estimateX = estimatedPos.x,
                estimateY = estimatedPos.y,
                estimateZ = estimatedPos.z,
                report.isDanger,
            },
            enemy.EnemyProfileId
        );
    }

    private bool SoundListenerStarted(PlayerComponent player)
    {
        if (!player.IsAI)
        {
            return true;
        }

        if (!_hearingStarted)
        {
            if (!PlayerComponent.AIData.AISoundPlayer.SoundMakerStarted)
            {
                return false;
            }
            _hearingStarted = true;
        }

        return true;
    }

    private bool _hearingStarted;

    public bool SetIgnoreHearingExternal(bool value, bool ignoreUnderFire, float duration, out string reason)
    {
        // Only allow the bot to ignore hearing if it's not in combat
        if (value)
        {
            if (Bot.GoalEnemy?.IsVisible == true)
            {
                reason = "Enemy Visible";
                return false;
            }
            if (BotOwner.Memory.IsUnderFire && !ignoreUnderFire)
            {
                reason = "Under Fire";
                return false;
            }
        }

        _ignoreUnderFire = ignoreUnderFire;
        _ignoreHearing = value;

        if (value && duration > 0f)
        {
            _ignoreUntilTime = Time.time + duration;
        }
        else
        {
            _ignoreUntilTime = -1f;
        }

        reason = string.Empty;
        return true;
    }

    private float _nextHearImpactTime;
    private float _ignoreUntilTime;
}
