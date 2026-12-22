using SAIN.Components;
using SAIN.Preset.Shared.Models.Preset.Personalities;
using SAIN.SAINComponent.Classes.EnemyClasses;
using UnityEngine;

namespace SAIN.SAINComponent.Classes;

public class BotSurgery : BotBase
{
    public BotSurgery(BotComponent bot)
        : base(bot) { }

    public bool SurgeryStarted
    {
        get { return _surgeryStarted; }
        set
        {
            if (_surgeryStarted != value && value)
            {
                SurgeryStartTime = Time.time;
            }

            _surgeryStarted = value;
        }
    }

    public void StartSurgery() { }

    public float SurgeryStartTime { get; private set; }

    private bool _surgeryStarted;

    public bool AreaClearForSurgery { get; private set; }

    public bool CheckAreaClearForSurgery()
    {
        AreaClearForSurgery = CheckCanStartUsingKit() && (CheckEnemies() || Tactical && CheckRelaxed());
        return AreaClearForSurgery;
    }

    internal bool Tactical
    {
        get { return GlobalSettings.General.TacticalSurgery && TacticalRoleScope.Supports(Bot) && TacticalIntegration.Allows(Bot); }
    }

    private bool _interrupted;
    private EBodyPart? _operationPart;
    private object _operationItem;
    private float _nextSafetyCheck;
    private SurgeryHandsWatch _handsWatch;
    private CancelledSurgeryReturn _cancelledReturn;

    public override void ManualUpdate()
    {
        base.ManualUpdate();
        if (UnityEngine.Time.time < _nextSafetyCheck)
        {
            return;
        }

        _nextSafetyCheck = UnityEngine.Time.time + .2f;
        var kit = BotOwner.Medecine?.SurgicalKit;

        // A hit can run EFT's CancelCurrent before this tick. That requests a weapon
        // switch but does not stop the live treatment. Cancel it through the same
        // hands operation as first aid, while its completion callback is still bound.
        void StopApplyingKit()
        {
            if (
                kit._lastIsCanceled
                && kit._using
                && kit._bodyPartToHeal is { } part
                && kit.CurUsingMeds is { } item
                && Bot.Player.HandsController is EFT.Player.MedsController hands
                && ReferenceEquals(hands.Item, item)
                && hands.CurrentOperation is { _finished: false, _onHiddenCallback: null, _onUsedCallback: not null } active
                && active._bodyPartQueue is { Count: 1 } queue
                && queue.Peek() == part
                && Bot.Player.HealthController.IsBodyPartDestroyed(part)
                && ReferenceEquals(Bot.Player.HealthController.FindActiveEffect<EFT.HealthSystem.IMedEffect>()?.MedItem, item)
                && TacticalIntegration.HasNativeAuthority(Bot)
            )
            {
                // Remove clears the queue synchronously. EFT owns the inventory,
                // medical effect, completion callback and weapon draw.
                active.Remove();
            }
        }

        // Even with tactics off, honor an interruption already requested by EFT.
        // Only the tactical path below can decide to interrupt an ongoing surgery.
        if (kit?._lastIsCanceled == true)
        {
            StopApplyingKit();
        }

        // CancelCurrent clears the public Using flag immediately. The native operation
        // can still be applying the kit, or can finish without returning the hands.
        if (
            kit?._lastIsCanceled == true
            && Bot.Player.HandsController is EFT.Player.MedsController meds
            && meds.CurrentOperation is { } operation
            && Tactical
        )
        {
            bool finished =
                operation._finished
                || (kit._bodyPartToHeal.HasValue && !Bot.Player.HealthController.IsBodyPartDestroyed(kit._bodyPartToHeal.Value));
            bool idle =
                finished && !BotOwner.Medecine.Using && Bot.Player.HealthController.FindActiveEffect<EFT.HealthSystem.IMedEffect>() == null;
            if (_cancelledReturn.ShouldRetry(UnityEngine.Time.time, operation, meds.Item, kit.CurUsingMeds ?? _operationItem, idle))
            {
                bool accepted = BotOwner.WeaponManager?.Selector?.TakePrevWeapon() == true;
                Bot.OnTacticalManeuver(
                    "H02",
                    accepted ? "retried return after cancelled surgery" : "return after cancelled surgery refused"
                );
            }
        }
        else
        {
            _cancelledReturn = default;
        }

        if (kit?.Using != true || !Tactical)
        {
            _interrupted = false;
            _handsWatch = default;
            _operationItem = null;
            _operationPart = null;
            return;
        }

        if (_operationPart != kit._bodyPartToHeal || !ReferenceEquals(_operationItem, kit.CurUsingMeds))
        {
            _interrupted = false;
            _handsWatch = default;
            _operationItem = kit.CurUsingMeds;
            _operationPart = kit._bodyPartToHeal;
        }

        if (
            _interrupted
            || kit._lastIsCanceled
            || !_operationPart.HasValue
            || !Bot.Player.HealthController.IsBodyPartDestroyed(_operationPart.Value)
        )
        {
            return;
        }

        // The hands can finish a forced transition without firing the kit callback.
        // Release only an observed, abandoned operation. Never award HP or consume a kit.
        var hands = Bot.Player.HandsController;
        if (
            _handsWatch.Lost(
                UnityEngine.Time.time,
                hands is EFT.IMedsController,
                hands is EFT.Player.FirearmController
                    && BotOwner.WeaponManager.Selector.IsWeaponReady
                    && !BotOwner.Medecine.FirstAid.Using
                    && !BotOwner.Medecine.Stimulators.Using
            )
        )
        {
            kit.Using = false;
            SurgeryStarted = false;
            _handsWatch = default;
            Bot.OnTacticalManeuver("H02", "released interrupted surgery after hands changed");
            return;
        }

        if (BotOwner.Memory.IsUnderFire || Bot.Medical.TimeSinceShot < 1f || NearestPath(0f, out _) < 12f)
        {
            _interrupted = true;
            kit.CancelCurrent();
            StopApplyingKit();
            Bot.OnTacticalManeuver("H02", "interrupted unsafe surgery");
        }
    }

    public bool CheckCanStartUsingKit()
    {
        var med = BotOwner?.Medecine;
        var kit = med?.SurgicalKit;
        if (kit == null || med?.FirstAid == null)
        {
            return false;
        }

        if (med.FirstAid.IsBleeding && (!Tactical || TacticalFirstAid.BleedingOnLivePart(Bot)))
        {
            return false;
        }

        return Tactical && kit.Using || kit.ShallStartUse();
    }

    private static (float chance, float quiet, float dist) Relaxed(EPersonality p)
    {
        return p switch
        {
            EPersonality.Rat => (80f, 20f, 30f),
            EPersonality.Coward => (80f, 20f, 35f),
            EPersonality.SnappingTurtle => (70f, 20f, 30f),
            EPersonality.Timmy => (60f, 25f, 40f),
            EPersonality.Chad => (35f, 30f, 45f),
            EPersonality.GigaChad => (25f, 30f, 50f),
            EPersonality.Wreckless => (15f, 35f, 50f),
            _ => (50f, 25f, 40f),
        };
    }

    private bool CheckRelaxed()
    {
        var (chance, quiet, dist) = Relaxed(Bot.Info.Personality);
        if (BotOwner.Medecine.SurgicalKit.Using && _relaxedActive)
        {
            bool keep = Bot.Medical.TimeSinceShot >= 1f && NearestPath(0f, out _) >= dist * 0.5f;
            if (!keep)
            {
                _relaxedActive = false;
            }

            return keep;
        }

        _relaxedActive = false;
        var cover = Bot.Cover.MedicalCoverAtFeet();
        if (cover == null || NearestPath(quiet, out bool quietOk) < dist || !quietOk)
        {
            return false;
        }

        if (Time.time >= _relaxedRollUntil)
        {
            _relaxedRollUntil = Time.time + 20f;
            _relaxedRollHit = Random.value * 100f < chance;
        }

        if (!_relaxedRollHit)
        {
            return false;
        }

        _relaxedActive = true;
        return true;
    }

    /// <summary>Shortest path to a living known enemy (0 when one is in sight); quietOk = none seen or heard within quiet s.</summary>
    private float NearestPath(float quiet, out bool quietOk)
    {
        quietOk = true;
        float nearest = float.MaxValue;
        foreach (Enemy enemy in Bot.EnemyController.KnownEnemies)
        {
            if (enemy.IsVisible)
            {
                quietOk = false;
                return 0f;
            }

            if ((enemy.Seen && enemy.TimeSinceSeen < quiet) || enemy.TimeSinceLastKnownUpdated < quiet)
            {
                quietOk = false;
            }

            nearest = Mathf.Min(nearest, enemy.Path.PathLength);
        }

        return nearest;
    }

    private bool _relaxedActive;
    private bool _relaxedRollHit;
    private float _relaxedRollUntil;

    private bool CheckEnemies()
    {
        if (_nextCheckEnemiesTime < Time.time)
        {
            _nextCheckEnemiesTime = Time.time + 0.1f;
            const float minPathDist = 80f;
            const float minTimeSinceLastKnown = 60f;
            const float minTimeSinceSeen = 60f;

            _allClear = true;
            EnemyList enemies = Bot.EnemyController.KnownEnemies;
            foreach (Enemy enemy in enemies)
            {
                if (enemy.IsVisible)
                {
                    _allClear = false;
                    break;
                }

                if (enemy.Seen && enemy.TimeSinceSeen < minTimeSinceSeen)
                {
                    _allClear = false;
                    break;
                }

                if (enemy.TimeSinceLastKnownUpdated < minTimeSinceLastKnown)
                {
                    _allClear = false;
                    break;
                }

                if (enemy.Path.PathLength < minPathDist)
                {
                    _allClear = false;
                    break;
                }
            }
        }

        return _allClear;
    }

    private bool checkEnemies(float minPathDist, float minTimeSinceLastKnown)
    {
        bool allClear = true;
        var enemies = Bot.EnemyController.Enemies;
        foreach (var enemy in enemies.Values)
        {
            if (!checkThisEnemy(enemy, minPathDist, minTimeSinceLastKnown))
            {
                allClear = false;
                break;
            }
        }

        return allClear;
    }

    private bool checkThisEnemy(Enemy enemy, float minPathDist, float minTimeSinceLastKnown)
    {
        if (enemy?.EnemyPlayer?.HealthController.IsAlive == true && (enemy.Seen || enemy.Heard) && enemy.TimeSinceLastKnownUpdated < 360f)
        {
            if (enemy.IsVisible)
            {
                return false;
            }

            if (enemy.TimeSinceLastKnownUpdated < minTimeSinceLastKnown)
            {
                return false;
            }

            if (enemy.Path.PathLength < minPathDist)
            {
                return false;
            }
        }

        return true;
    }

    private bool _allClear;
    private float _nextCheckEnemiesTime;
}
