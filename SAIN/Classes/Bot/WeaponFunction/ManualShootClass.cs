using EFT;
using EFT.Ballistics;
using EFT.Interactive;
using SAIN.Components;
using SAIN.Models.Enums;
using SAIN.SAINComponent.Classes.EnemyClasses;
using UnityEngine;

namespace SAIN.SAINComponent.Classes.WeaponFunction;

public class ManualShootClass : BotComponentClassBase
{
    private const float LANE_CHECK_INTERVAL = 0.15f;
    private const float LANE_TARGET_TOLERANCE_SQR = 0.25f * 0.25f;

    public ManualShootClass(BotComponent bot)
        : base(bot)
    {
        TickRequirement = ESAINTickState.OnlyNoSleep;
    }

    public override void Init()
    {
        Bot.EnemyController.Events.OnEnemyRemoved += CheckClearEnemy;
        base.Init();
    }

    public override void ManualUpdate()
    {
        CheckReset();
        base.ManualUpdate();
    }

    public override void Dispose()
    {
        Bot.EnemyController.Events.OnEnemyRemoved -= CheckClearEnemy;
        base.Dispose();
    }

    private Enemy ManualShootEnemy;

    internal Enemy ObservedShotTarget
    {
        get { return ManualShootEnemy; }
    }

    private void CheckClearEnemy(string ID, Enemy Enemy)
    {
        if (Enemy == ManualShootEnemy)
        {
            Reset();
        }
    }

    public void Reset()
    {
        BotOwner.ShootData.EndShoot();
        Reason = EShootReason.None;
        ShootPosition = Vector3.zero;
        ManualShootEnemy = null;
    }

    private void CheckReset()
    {
        if (
            Reason != EShootReason.None
            && (
                ManualShootEnemy?.EnemyPlayer?.HealthController?.IsAlive != true
                || !BotOwner.WeaponManager.HaveBullets
                || !ClearManualLane(ManualShootEnemy, ShootPosition, Reason)
                || _timeStartManualShoot + 2f < Time.time
            )
        )
        {
            Reset();
        }
    }

    public bool TryShoot(Enemy Enemy, Vector3 targetPos, bool checkFF = true, EShootReason reason = EShootReason.None)
    {
        if (Enemy?.IsScavMarksman == true && Enemy.UnsuitedForPost())
        {
            return false;
        }

        if (Bot.Decision.EnemyDecisions.WithholdShot(Enemy) || Bot.ContactMotion?.AirFireHeld() == true)
        {
            return false;
        }

        Bot.AimDownSightsController.GivePriorityToFire();
        if (
            Enemy != null
            && CanShoot(checkFF)
            && Bot.Steering.AngleToPointFromLookDir(targetPos) <= 10
            && ClearManualLane(Enemy, targetPos, reason)
            && Bot.FriendlyFire.UpdateFriendlyFireStatus(
                targetPos,
                Bot.Transform.WeaponData.FirePort,
                Bot.Transform.WeaponData.PointDirection,
                Bot
            )
        )
        {
            if (!Shooting)
            {
                if (BotOwner.ShootData.Shoot())
                {
                    _timeStartManualShoot = Time.time;
                }
                else
                {
                    return false;
                }
            }

            ManualShootEnemy = Enemy;
            ShootPosition = targetPos;
            Reason = reason;
            return true;
        }

        Reset();
        return false;
    }

    private bool ClearManualLane(Enemy enemy, Vector3 target, EShootReason reason)
    {
        if (
            enemy == null
            || enemy.IsVisible
            || !GlobalSettings.General.CheckManualFireGeometry
            || !TacticalRoleScope.Supports(Bot)
            || !TacticalIntegration.Allows(Bot)
        )
        {
            return true;
        }

        if (
            Time.time < _laneCheckTime
            && _laneEnemyId == enemy.EnemyProfileId
            && _laneReason == reason
            && (target - _laneTarget).sqrMagnitude < LANE_TARGET_TOLERANCE_SQR
        )
        {
            return _laneClear;
        }

        _laneCheckTime = Time.time + LANE_CHECK_INTERVAL;
        _laneEnemyId = enemy.EnemyProfileId;
        _laneReason = reason;
        _laneTarget = target;
        return _laneClear = CheckManualLane(enemy, target, reason);
    }

    private bool CheckManualLane(Enemy enemy, Vector3 target, EShootReason reason)
    {
        Vector3 origin = Bot.Transform.WeaponData.FirePort;
        Vector3 line = target - origin;
        float distance = line.magnitude;
        if (!float.IsFinite(distance))
        {
            return false;
        }

        if (
            distance < .5f
            || !Physics.Raycast(origin, line / distance, out var hit, distance, LayersMaskController.HighPolyWithTerrainMask)
        )
        {
            return true;
        }

        if (
            distance - hit.distance < .75f
            || hit.collider.GetComponentInParent<Door>() != null
            || hit.collider.GetComponentInParent<BallisticCollider>()?.TypeOfMaterial is MaterialType.Glass or MaterialType.GlassShattered
        )
        {
            return true;
        }

        return Mathf.Abs((enemy.LastKnownPosition ?? target).y - Bot.Position.y) < 2.3f
            && (reason == EShootReason.Blindfire || hit.distance >= 2.5f);
    }

    public bool Shooting
    {
        get { return BotOwner.ShootData.Shooting; }
    }

    public bool CanShoot(bool checkFF = true)
    {
        if (checkFF && !Bot.FriendlyFire.ClearShot)
        {
            //BotOwner.ShootData.EndShoot();
            //return false;
        }

        BotWeaponManager weaponManager = BotOwner.WeaponManager;
        if (weaponManager.IsMelee)
        {
            return false;
        }

        if (!weaponManager.IsWeaponReady)
        {
            return false;
        }

        if (weaponManager.Reload.Reloading)
        {
            return false;
        }

        if (!BotOwner.ShootData.CanShootByState)
        {
            return false;
        }

        if (!weaponManager.HaveBullets)
        {
            return false;
        }

        return true;
    }

    private float _timeStartManualShoot;
    private float _laneCheckTime;
    private string _laneEnemyId;
    private EShootReason _laneReason;
    private Vector3 _laneTarget;
    private bool _laneClear;

    public Vector3 ShootPosition { get; set; }

    public EShootReason Reason { get; private set; }
}
