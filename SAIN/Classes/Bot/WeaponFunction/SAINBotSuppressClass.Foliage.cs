using SAIN.Models.Enums;
using SAIN.Preset.Shared.Enums;
using SAIN.SAINComponent.Classes.EnemyClasses;
using UnityEngine;

namespace SAIN.SAINComponent.Classes.WeaponFunction;

public partial class SAINBotSuppressClass
{
    private Enemy _foliageCue;
    private Vector3 _foliageAim;
    private float _foliageReady;
    private float _foliageUntil;
    private float _nextFoliageCheck;
    private float _orientUntil;
    private bool _firingAtSound;

    // Only the local hearing path supplies cues. Use a fixed, imprecise patch
    // of leaves rather than following an invisible character or a body part.
    internal void HearFoliageCue(Enemy enemy, Vector3 estimate, float emitted, bool gunshot)
    {
        float now = Time.time;
        if (now < _nextFoliageCheck || (_foliageCue != null && now <= _foliageUntil)
            || SuppressingTarget || enemy == null || enemy.IsZombie || enemy.IsVisible
            || !(now - emitted is >= 0f and <= 1.5f)
            || !ReferenceEquals(Bot.GoalEnemy, enemy) || !enemy.EnemyKnown
            || enemy.LastKnownPosition is not Vector3 known
            || !((known - estimate).sqrMagnitude <= 36f))
        {
            return;
        }

        var settings = GlobalSettings?.General?.BushSuppression;
        if (settings?.Enabled != true)
        {
            return;
        }

        float chance = gunshot ? settings.GunshotChance : settings.RustleChance;
        float distanceSq = (Bot.Position - estimate).sqrMagnitude;
        if (chance <= 0f || !(distanceSq >= 2.25f && distanceSq <= settings.MaxDistance * settings.MaxDistance)
            || !FoliageAllowed(enemy))
        {
            return;
        }

        // A gun burst should not cause one physics query or one roll per shot.
        _nextFoliageCheck = now + .45f;
        Vector3 center = estimate + Vector3.up * .9f;
        if (!Physics.CheckSphere(center, .85f, LayersMaskController.Foliage, QueryTriggerInteraction.Collide))
        {
            return;
        }

        _nextFoliageCheck = now + settings.Cooldown;
        if (chance < 100f && Random.value >= chance / 100f)
        {
            return;
        }

        var scatter = Random.insideUnitCircle * settings.AimRadius;
        _foliageAim = center + new Vector3(scatter.x, Random.Range(-.3f, .25f), scatter.y);
        _foliageReady = now + Random.Range(.18f, .42f);
        _foliageUntil = now + 1.25f;
        _foliageCue = enemy;
    }

    private bool FoliageAllowed(Enemy enemy)
    {
        return TacticalPresetPermissions.Suppress
            && GlobalSettings.General.BushSuppression.Enabled
            && Bot.Info.PersonalitySettings.General.TARGET_SUPPRESS_TOGGLE
            && Bot.Decision.CurrentSelfDecision == ESelfActionType.None
            && !Bot.Decision.EnemyDecisions.ExecutedAvoidance
            && !Bot.Decision.EnemyDecisions.WithholdShot(enemy)
            && Bot.BotActive
            && Bot.SAINLayersActive
            && TacticalRoleScope.Supports(Bot, enemy.EnemyPlayer)
            && TacticalIntegration.Allows(Bot)
            && TacticalIntegration.IsAwakeTarget(enemy.EnemyProfileId)
            && CanSuppressEnemy(enemy);
    }

    private bool TryFoliageBurst(Enemy enemy)
    {
        float now = Time.time;
        if (now < _foliageReady)
        {
            return false;
        }

        if (now > _foliageUntil || !enemy.EnemyKnown || enemy.IsVisible || !ReferenceEquals(Bot.GoalEnemy, enemy)
            || Bot.ManualShoot.Reason != EShootReason.None || !FoliageAllowed(enemy))
        {
            _foliageCue = null;
            return false;
        }

        // Turning takes several steering ticks. Never widen the manual fire cone.
        if (Bot.Steering.AngleToPointFromLookDir(_foliageAim) > 10f || !BarrelAligned())
        {
            _orientUntil = now + .12f;
            Bot.Steering.LookToPoint(_foliageAim);
            return true;
        }

        _foliageCue = null;
        if (!ClearFoliageLane() || !SuppressPosition(_foliageAim, enemy))
        {
            return false;
        }

        _firingAtSound = true;
        _suppressTime = now + .26f;
        Bot.OnTacticalManeuver("W07", "suppressing sound in foliage");
        return true;
    }

    internal bool TurningToFoliageCue(Enemy enemy, out Vector3 point)
    {
        point = _foliageAim;
        return _foliageCue != null && ReferenceEquals(enemy, _foliageCue)
            && Time.time <= _orientUntil && Time.time <= _foliageUntil
            && !enemy.IsVisible && ReferenceEquals(Bot.GoalEnemy, enemy)
            && Bot.ManualShoot.Reason == EShootReason.None && FoliageAllowed(enemy);
    }

    private bool BarrelAligned()
    {
        var weapon = Bot.Transform.WeaponData;
        // Wait for the barrel to catch up with the head before starting a burst.
        return Vector3.Dot(weapon.PointDirection, (_foliageAim - weapon.FirePort).normalized) >= .965926f;
    }

    private bool ClearFoliageLane()
    {
        // Leaves are allowed here, but solid walls and terrain are not, even
        // when the more permissive general manual-fire rule would allow them.
        var origin = Bot.Transform.WeaponData.FirePort;
        var line = _foliageAim - origin;
        float distance = line.magnitude;
        var barrel = Bot.Transform.WeaponData.PointDirection;
        var settings = GlobalSettings.General.BushSuppression;
        // Allow for the muzzle offset and the chosen point in the bush. The hearing check uses the unscattered distance.
        float reach = settings.MaxDistance + System.Math.Max(2f, settings.AimRadius + .9f);
        return distance >= 1f && distance <= reach && barrel.sqrMagnitude > .01f
            && !Physics.Raycast(origin, line / distance, distance, LayersMaskController.HighPolyWithTerrainMask, QueryTriggerInteraction.Ignore)
            && !Physics.Raycast(origin, barrel, distance, LayersMaskController.HighPolyWithTerrainMask, QueryTriggerInteraction.Ignore);
    }

    private bool OwnsFoliageShot()
    {
        return Bot.ManualShoot.Reason == EShootReason.Suppress
            && ReferenceEquals(Bot.ManualShoot.ObservedShotTarget, EnemyBeingSuppressed)
            && Bot.ManualShoot.ShootPosition == _foliageAim;
    }

    private bool CanContinueFoliageBurst()
    {
        var enemy = EnemyBeingSuppressed;
        return enemy.EnemyKnown && !enemy.IsVisible && ReferenceEquals(Bot.GoalEnemy, enemy)
            && OwnsFoliageShot() && FoliageAllowed(enemy)
            && BarrelAligned() && ClearFoliageLane()
            && Bot.FriendlyFire.UpdateFriendlyFireStatus(_foliageAim, Bot.Transform.WeaponData.FirePort, Bot.Transform.WeaponData.PointDirection, Bot);
    }
}
