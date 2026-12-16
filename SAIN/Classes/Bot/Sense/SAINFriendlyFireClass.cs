using EFT;
using SAIN.Components;
using SAIN.Preset.Shared.Enums;
using UnityEngine;

namespace SAIN.SAINComponent.Classes;

public partial class SAINFriendlyFireClass : BotComponentClassBase
{
    public bool ClearShot
    {
        get { return FriendlyFireStatus != FriendlyFireStatus.FriendlyBlock; }
    }

    public FriendlyFireStatus FriendlyFireStatus { get; private set; }

    private float _crossingUntil = float.NegativeInfinity;

    internal bool HoldingForSquadmate
    {
        get { return FriendlyFireStatus == FriendlyFireStatus.FriendlyBlock && Time.time < _crossingUntil; }
    }

    public SAINFriendlyFireClass(BotComponent sain)
        : base(sain)
    {
        TickRequirement = ESAINTickState.OnlyBotInCombat;
    }

    public override void ManualUpdate()
    {
        var shoot = BotOwner.ShootData;
        if (shoot?.Shooting == true && PredictFriendlyCrossing(Bot))
        {
            var weapon = Bot.Transform.WeaponData;
            float distance = BotOwner.AimingManager?.CurrentAiming?.LastDist2Target ?? 50f;
            UpdateFriendlyFireStatus(Mathf.Max(5f, distance), weapon.FirePort, weapon.PointDirection, Bot);
        }

        if (FriendlyFireStatus == FriendlyFireStatus.FriendlyBlock)
        {
            shoot?.EndShoot();
        }

        base.ManualUpdate();
    }

    public bool UpdateFriendlyFireStatus(Vector3 target, Vector3 weaponFirePort, Vector3 weaponPointDirection, BotComponent bot)
    {
        return UpdateFriendlyFireStatus((target - weaponFirePort).magnitude, weaponFirePort, weaponPointDirection, bot);
    }

    public bool UpdateFriendlyFireStatus(float distance, Vector3 weaponFirePort, Vector3 weaponPointDirection, BotComponent bot)
    {
        if (PredictFriendlyCrossing(bot) && TeammateWillCross(bot, weaponFirePort, distance, weaponPointDirection))
        {
            if (!HoldingForSquadmate)
            {
                bot.OnTacticalManeuver("S08", "withheld for squadmate");
            }

            _crossingUntil = Time.time + .25f;
            FriendlyFireStatus = FriendlyFireStatus.FriendlyBlock;
            return false;
        }

        _crossingUntil = float.NegativeInfinity;
        FriendlyFireStatus = CheckFriendlyFireStatus(distance, weaponFirePort, weaponPointDirection, bot);
        return FriendlyFireStatus != FriendlyFireStatus.FriendlyBlock;
    }

    public static FriendlyFireStatus CheckFriendlyFireStatus(
        float distance,
        Vector3 weaponFirePort,
        Vector3 weaponPointDirection,
        BotComponent bot
    )
    {
        var members = bot.Squad?.Members;
        if (members == null || members.Count <= 1)
        {
            return FriendlyFireStatus.None;
        }

        return CheckFriendlyFire(weaponFirePort, distance, weaponPointDirection, bot);
    }

    public static FriendlyFireStatus CheckFriendlyFireStatus(
        Vector3 target,
        Vector3 weaponFirePort,
        Vector3 weaponPointDirection,
        BotComponent bot
    )
    {
        var members = bot.Squad?.Members;
        if (members == null || members.Count <= 1)
        {
            return FriendlyFireStatus.None;
        }

        return CheckFriendlyFire(weaponFirePort, (weaponFirePort - target).magnitude, weaponPointDirection, bot);
    }

    public static FriendlyFireStatus CheckFriendlyFire(
        Vector3 weaponFirePort,
        float distance,
        Vector3 weaponPointDirection,
        BotComponent bot
    )
    {
        int count = SphereCastNonAlloc(weaponFirePort, distance, weaponPointDirection);
        if (count == 0)
        {
            return FriendlyFireStatus.None;
        }

        RaycastHit[] hits = _sphereCastHits;

        for (int i = 0; i < count; i++)
        {
            var hit = hits[i];
            if (hit.collider == null)
            {
                continue;
            }

            Player player = GameWorldComponent.Instance.GameWorld.GetPlayerByCollider(hit.collider);
            if (player == null)
            {
                continue;
            }

            if (player.ProfileId == bot.ProfileId)
            {
                continue;
            }

            if (!bot.EnemyController.IsPlayerAnEnemy(player.ProfileId))
            {
                return FriendlyFireStatus.FriendlyBlock;
            }
        }

        return FriendlyFireStatus.Clear;
    }

    private static readonly RaycastHit[] _sphereCastHits = new RaycastHit[32];

    private static bool PredictFriendlyCrossing(BotComponent bot)
    {
        return GlobalSettings.General.PredictSquadCrossings
            && bot.Squad?.Members?.Count > 1
            && TacticalRoleScope.Supports(bot)
            && TacticalIntegration.Allows(bot);
    }

    // The zzap prediction used by COMET S08 samples three heights on the future body.
    // The native collider check still protects allies outside this squad.
    private static bool TeammateWillCross(BotComponent bot, Vector3 origin, float distance, Vector3 direction)
    {
        if (distance < .3f || direction.sqrMagnitude < .0001f)
        {
            return false;
        }

        direction.Normalize();
        var settings = GlobalSettings.General;
        float radiusSquared = settings.SquadCrossingRadius * settings.SquadCrossingRadius;
        foreach (var mate in bot.Squad.Members.Values)
        {
            if (mate == null || mate == bot || mate.IsDead || mate.Player == null)
            {
                continue;
            }

            Vector3 offset = mate.Position + mate.Player.Velocity * settings.SquadCrossingPrediction - origin;
            for (int height = 1; height <= 3; height++)
            {
                var point = offset + Vector3.up * (.5f * height);
                float along = Vector3.Dot(point, direction);
                if (along >= .3f && along <= distance && (point - along * direction).sqrMagnitude < radiusSquared)
                {
                    return true;
                }
            }
        }

        return false;
    }

    private static int SphereCastNonAlloc(Vector3 weaponFirePort, float targetDistance, Vector3 weaponPointDirection)
    {
        const float sphereCastRadius = 0.2f;
        return Physics.SphereCastNonAlloc(
            weaponFirePort,
            sphereCastRadius,
            weaponPointDirection,
            _sphereCastHits,
            targetDistance,
            LayersMaskController.PlayerMask
        );
    }
}
