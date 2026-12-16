using System;
using System.Diagnostics;
using EFT;
using EFT.Interactive;
using EFT.InventoryLogic;
using SAIN.SAINComponent.Classes.EnemyClasses;
using UnityEngine;
using Random = UnityEngine.Random;

namespace SAIN.SAINComponent.Classes.WeaponFunction;

public partial class GrenadeThrowDecider
{
    private readonly struct Aim(Vector3 point, AIGreandeAng[] angles, Door door)
    {
        internal readonly Vector3 Point = point;
        internal readonly AIGreandeAng[] Angles = angles;
        internal readonly Door Door = door;
    }

    private static readonly AIGreandeAng[] _doorAngles = [AIGreandeAng.ang15, AIGreandeAng.ang25];
    private static readonly AIGreandeAng[] _cornerAngles = [AIGreandeAng.ang15, AIGreandeAng.ang5];
    private readonly Aim[] _aims = new Aim[5];
    private readonly AIGreandeAng[] _validAngles = new AIGreandeAng[4];
    private int _aimCount;
    private int _aimIndex;
    private int _angleIndex;
    private int _validCount;
    private int _attemptCount;
    private Enemy _throwEnemy;
    private int _lastArcFrame = -1;
    private ThrowWeap _throwItem;
    private float _startedPreparing;
    private AIGreanageThrowData _prepared;
    private AIGreandeAng _preparedAngle;
    private float _selectedAt;
    private static readonly ProjectileFrameBudget _arcBudget = new();

    public event Action<string, string> OnTacticalThrow;

    private void RecordThrow(Enemy enemy, string phase)
    {
        Bot.DiagnosticJournal?.Detail(Bot, "G01", phase, new { target = enemy.EnemyProfileId }, enemy.EnemyProfileId);
        try
        {
            OnTacticalThrow?.Invoke(enemy.EnemyProfileId, phase);
        }
        catch (Exception ex)
        {
            Logger.LogError(ex);
        }
    }

    internal void ResetTacticalThrow()
    {
        if (_throwEnemy == null)
        {
            return;
        }
        Array.Clear(_aims, 0, _aimCount);
        Array.Clear(_validThrowsBuffer, 0, _validThrowsBuffer.Length);
        _throwEnemy = null;
        _throwItem = null;
        _prepared = null;
        _aimCount = _aimIndex = _angleIndex = _validCount = _attemptCount = 0;
    }

    private bool RejectTacticalThrow(Enemy enemy, string reason)
    {
        RecordThrow(enemy, reason);
        ResetTacticalThrow();
        _nextPossibleAttempt = Time.time + 1.5f;
        return false;
    }

    private bool TryTacticalThrow(Enemy enemy)
    {
        var known = enemy.KnownPlaces;
        var place = known.LastKnownPlace;
        var grenades = BotOwner.WeaponManager.Grenades;
        if (
            !ReferenceEquals(enemy, Bot.GoalEnemy)
            || place == null
            || grenades.grenade == null
            || !(ReferenceEquals(place, known.LastSeenPlace) || ReferenceEquals(place, known.LastHeardPlace))
            || enemy.TimeSinceLastKnownUpdated is < 0 or > 20
            || BotOwner.Memory.IsUnderFire
            || enemy.Path.PathLength < 10
            || Bot.Memory.Health.HealthStatus is ETagStatus.BadlyInjured or ETagStatus.Dying
            || (Bot.Position - place.Position).sqrMagnitude
                > GlobalSettings.General.TacticalThrowRange * GlobalSettings.General.TacticalThrowRange
        )
        {
            return RejectTacticalThrow(enemy, "insufficient-contact");
        }
        foreach (var other in Bot.EnemyController.VisibleEnemies)
        {
            if (!ReferenceEquals(enemy, other))
            {
                return RejectTacticalThrow(enemy, "other-visible-contact");
            }
        }
        if (
            _throwEnemy != null
            && (
                !ReferenceEquals(enemy, _throwEnemy)
                || !ReferenceEquals(_throwItem, grenades.grenade)
                || Time.time < _startedPreparing
                || Time.time - _startedPreparing > 2f
            )
        )
        {
            ResetTacticalThrow();
        }
        if (_lastArcFrame == Time.frameCount || !_arcBudget.TryBegin(Time.frameCount))
        {
            return false;
        }
        _lastArcFrame = Time.frameCount;
        long start = Stopwatch.GetTimestamp();
        try
        {
            if (_throwEnemy == null)
            {
                if (!CheckFriendlyDistances(place.Position))
                {
                    return RejectTacticalThrow(enemy, "friendly-near-target");
                }
                _throwEnemy = enemy;
                _throwItem = grenades.grenade;
                _startedPreparing = Time.time;
                PrepareAims(enemy, place);
                RecordThrow(enemy, "searching");
                return false;
            }
            if (_aimIndex >= _aimCount)
            {
                return RejectTacticalThrow(enemy, "no-native-arc");
            }
            var aim = _aims[_aimIndex];
            if (
                !CheckFriendlyDistances(aim.Point)
                || !float.IsFinite(aim.Point.sqrMagnitude)
                || !ReferenceEquals(aim.Door, null) && (aim.Door == null || aim.Door.DoorState != EDoorState.Open)
            )
            {
                if (_prepared != null)
                {
                    return RejectTacticalThrow(enemy, "target-changed");
                }
                NextAim();
                return false;
            }
            var origin = Bot.Transform.WeaponData.WeaponRoot;
            if (_prepared != null)
            {
                // Keep the accepted aim and angle, then ask EFT again from the current hand position.
                if (!ReferenceEquals(_prepared, grenades.AIGreanageThrowData))
                {
                    return RejectTacticalThrow(enemy, "preparation-replaced");
                }
                float age = Time.time - _selectedAt;
                if (!float.IsFinite(age) || age < 0f || age >= GlobalSettings.General.PreparedThrowLifetime)
                {
                    return RejectTacticalThrow(enemy, "native-preparation-expired");
                }
                if (!grenades.ReadyToThrow)
                {
                    return false;
                }
                var fresh = NativeArc(origin, aim.Point, _preparedAngle);
                if (!ValidArc(fresh))
                {
                    return RejectTacticalThrow(enemy, "native-revalidation-failed");
                }
                // SetThrowData also notifies the squad. Only publish a changed ballistic solution.
                if (
                    (fresh.Position - _prepared.Position).sqrMagnitude > .000001f
                    || (fresh.Direction - _prepared.Direction).sqrMagnitude > .000001f
                    || Mathf.Abs(fresh.Force - _prepared.Force) > .0001f
                )
                {
                    if (!grenades.SetThrowData(fresh))
                    {
                        return RejectTacticalThrow(enemy, "native-revalidation-failed");
                    }
                    _prepared = fresh;
                }
                bool thrown = TryThrowGrenade();
                if (thrown)
                {
                    RecordThrow(enemy, "thrown");
                    ResetTacticalThrow();
                }
                return thrown;
            }
            if (_attemptCount >= 12)
            {
                return RejectTacticalThrow(enemy, "attempt-limit");
            }
            var angle = aim.Angles[_angleIndex++];
            _attemptCount++;
            var arc = NativeArc(origin, aim.Point, angle);
            if (ValidArc(arc))
            {
                _validAngles[_validCount] = angle;
                _validThrowsBuffer[_validCount++] = arc;
            }
            if (_angleIndex < aim.Angles.Length)
            {
                return false;
            }
            if (_validCount == 0)
            {
                NextAim();
                return false;
            }
            int choice = Random.Range(0, _validCount);
            if (Random.value < GetThrowBestRange())
            {
                for (int i = 0; i < _validCount; i++)
                {
                    if (_validThrowsBuffer[i].Force < _validThrowsBuffer[choice].Force)
                    {
                        choice = i;
                    }
                }
            }
            _prepared = _validThrowsBuffer[choice];
            _selectedAt = _prepared.CreatedTime;
            _preparedAngle = _validAngles[choice];
            if (!grenades.SetThrowData(_prepared))
            {
                return RejectTacticalThrow(enemy, "native-preparation-refused");
            }
            RecordThrow(enemy, "prepared");
            return false;
        }
        finally
        {
            _arcBudget.Charge(Stopwatch.GetTimestamp() - start);
        }
    }

    // Native combat decisions request the throw. While one is pending, continue its bounded
    // calculation on the normal bot update, independent of the combat decision refresh interval.
    internal void ContinueTacticalThrow()
    {
        if (_throwEnemy == null)
        {
            return;
        }
        if (!ReferenceEquals(_throwEnemy, Bot.GoalEnemy) || !TacticalRoleScope.Supports(Bot) || !TacticalIntegration.Allows(Bot))
        {
            ResetTacticalThrow();
            return;
        }
        if (_prepared == null)
        {
            TryTacticalThrow(_throwEnemy);
        }
    }

    private void NextAim()
    {
        _aimIndex++;
        _angleIndex = _validCount = 0;
    }

    private AIGreanageThrowData NativeArc(Vector3 origin, Vector3 target, AIGreandeAng angle)
    {
        return AIGrenadeHelper.CanThrowGrenade2(origin, target, _maxPower * .9f, angle, -1f, 0f);
    }

    private static bool ValidArc(AIGreanageThrowData data)
    {
        return data != null
            && data.CanThrow
            && float.IsFinite(data.Position.sqrMagnitude)
            && float.IsFinite(data.Target.sqrMagnitude)
            && float.IsFinite(data.Force)
            && data.Force > 0
            && data.Ang is > 0 and < 90;
    }

    private Vector3 Dispersed(Vector3 target, float distance)
    {
        var direction = (target - Bot.Position).normalized;
        return Randomize(target, direction, GetThrowDispersion(distance)) + Vector3.up * (.25f + GetHeightJitter(distance));
    }

    private void PrepareAims(Enemy enemy, EnemyPlace place)
    {
        Bot.Memory.Location.ObserveTacticalEnvironment(ceiling: true);
        var known = place.Position;
        float distance = place.DistanceToBot;
        var settings = GlobalSettings.General;
        bool indoors = Bot.Memory.Location.IsIndoors || Player.Environment == EnvironmentType.Indoor;
        _aims[_aimCount++] = new(Dispersed(known, distance), indoors && distance < 6 ? _doorAngles : _outdoorAngles, null);
        if (settings.GrenadeCornerTargets && enemy.VisiblePathPoint is Vector3 corner)
        {
            float separation = Vector3.Distance(corner, known);
            if (separation <= settings.TacticalThrowCornerDistance)
            {
                _aims[_aimCount++] = new(Dispersed(corner, separation), _cornerAngles, null);
            }
        }
        if (
            !settings.GrenadeDoorTargets
            || Bot.DoorTactic == null
            || !Bot.DoorTactic.TryGetProjectileDoor(known, out var door, out var center, out var intoRoom)
        )
        {
            return;
        }
        AddDoorAim(door, center, intoRoom, settings.DoorThrowDepthFirst);
        AddDoorAim(door, center, intoRoom, settings.DoorThrowDepthSecond);
        AddDoorAim(door, center, intoRoom, settings.DoorThrowDepthThird);
    }

    private void AddDoorAim(Door door, Vector3 center, Vector3 normal, float depth)
    {
        var point = center + normal * depth;
        if (
            (point - Bot.Position).sqrMagnitude < 36
            && !Physics.Linecast(point + Vector3.up * .3f, Bot.Position + Vector3.up * 1.2f, LayersMaskController.HighPolyWithTerrainMask)
        )
        {
            return;
        }
        _aims[_aimCount++] = new(point + Vector3.up * .25f, _doorAngles, door);
    }
}
