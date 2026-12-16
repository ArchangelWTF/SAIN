using System.Collections.Generic;
using System.Reflection;
using EFT;
using HarmonyLib;
using SAIN.Components;
using SAIN.Models.Enums;
using SAIN.Preset.Shared.Enums;
using SAIN.Preset.Shared.Models.Preset.Personalities;
using SAIN.SAINComponent.Classes.EnemyClasses;
using SAIN.SAINComponent.SubComponents;
using UnityEngine;

namespace SAIN.SAINComponent.Classes.WeaponFunction;

public class GrenadeVelocityTracker : MonoBehaviour
{
    public Vector3 Velocity { get; private set; }
    public float VelocityMagnitude { get; private set; }

    private const float GRENADE_UPDATE_FREQUENCY = 0.5f;

    public void Awake()
    {
        _grenade = this.GetComponent<Grenade>();
        _grenade.DestroyEvent += GrenadeDestroyed;
        _rigidBody = (Rigidbody)_rigidBodyField.GetValue(_grenade);
    }

    public void Update()
    {
        if (_grenade == null)
        {
            return;
        }

        if (_rigidBody == null)
        {
            GrenadeDestroyed(_grenade);
            return;
        }

        if (_nextUpdateTime < Time.time)
        {
            _nextUpdateTime = Time.time + GRENADE_UPDATE_FREQUENCY;
            Velocity = _rigidBody.velocity;
            VelocityMagnitude = Velocity.magnitude;
            //Logger.LogInfo($"Grenade {_grenade.Id} Velocity [{Velocity}] Magnitude: [{VelocityMagnitude}]");
        }
    }

    private Rigidbody _rigidBody;
    private Grenade _grenade;

    static GrenadeVelocityTracker()
    {
        _rigidBodyField = AccessTools.Field(typeof(Throwable), "Rigidbody");
    }

    private void GrenadeDestroyed(Throwable grenade)
    {
        if (grenade != null)
        {
            grenade.DestroyEvent -= GrenadeDestroyed;
        }

        Destroy(this);
    }

    private static FieldInfo _rigidBodyField;
    private float _nextUpdateTime;
}

public partial class GrenadeReactionClass : BotSubClass<BotGrenadeManager>, IBotClass
{
    /// <summary>
    /// Distance at which a grenade is tracked at all. Whether the bot reacts is governed separately
    /// by GRENADE_REACT_DISTANCE.
    /// </summary>
    private const float MAX_ENEMY_GRENADE_DIST_TOCARE = 125f;

    /// <summary>
    /// Distance at which a tracked grenade is worth reacting to.
    /// </summary>
    private const float GRENADE_REACT_DISTANCE = 18f;

    /// <summary>
    /// Beyond this range, cover between the bot and the blast is enough to justify holding position.
    /// Closer than this a frag still reaches around most things, so the bot moves regardless.
    /// </summary>
    private const float OCCLUSION_TRUST_DISTANCE = 7f;

    /// <summary>
    /// Inside this range the blast is the only thing that matters, so every personality breaks
    /// straight out of it. Pushing through a grenade at your feet is suicide, not aggression.
    /// </summary>
    private const float BLAST_OVERRIDE_DISTANCE = 6f;

    /// <summary>
    /// Angle squadmates are fanned apart by, so a group does not pile into one escape route.
    /// </summary>
    private const float SQUAD_FAN_ANGLE = 35f;

    /// <summary>
    /// Base chance a bot notices a given grenade, before difficulty scaling.
    /// </summary>
    private const float BASE_NOTICE_CHANCE = 0.8f;

    public GrenadeTrackerClass DangerGrenade { get; private set; }

    public Vector3? GrenadeDangerPoint
    {
        get { return DangerGrenade?.DangerPoint; }
    }

    public Dictionary<Throwable, GrenadeTrackerClass> EnemyGrenadesList { get; private set; } = [];

    public GrenadeReactionClass(BotGrenadeManager ThrowWeap)
        : base(ThrowWeap) { }

    private GrenadeController grenadeController;

    public override void Init()
    {
        BindGrenadeController(BotManagerComponent.Instance?.GrenadeController);
        base.Init();
    }

    private void BindGrenadeController(GrenadeController current)
    {
        if (ReferenceEquals(grenadeController, current))
        {
            return;
        }

        if (grenadeController != null)
        {
            grenadeController.OnGrenadeCollision -= GrenadeCollision;
            grenadeController.OnBotGrenadeThrown -= ObservedGrenadeThrown;
            grenadeController.OnProjectileExploded -= OwnProjectileExploded;
            grenadeController.OnGrenadeDangerUpdated -= GrenadeDangerUpdated;
            grenadeController = null;
        }

        grenadeController = current;
        if (current == null)
        {
            return;
        }

        grenadeController.OnGrenadeCollision += GrenadeCollision;
        grenadeController.OnBotGrenadeThrown += ObservedGrenadeThrown;
        grenadeController.OnProjectileExploded += OwnProjectileExploded;
        grenadeController.OnGrenadeDangerUpdated += GrenadeDangerUpdated;
    }

    public override void ManualUpdate()
    {
        foreach (var tracker in EnemyGrenadesList.Values)
        {
            tracker?.Update();
        }

        UpdateDangerGrenade();
        UpdateOwnDanger();
        UpdateGasExposure();
        base.ManualUpdate();
    }

    private void UpdateDangerGrenade()
    {
        GrenadeTrackerClass closest = null;
        float closestSqrDist = GRENADE_REACT_DISTANCE * GRENADE_REACT_DISTANCE;
        Vector3 botPosition = Bot.Position;

        foreach (var tracker in EnemyGrenadesList.Values)
        {
            if (tracker?.Grenade == null || !tracker.CanReact)
            {
                continue;
            }

            if (IgnoreSmoke(tracker.Grenade, tracker.TimeSinceThrown))
            {
                continue;
            }

            float sqrDist = (tracker.DangerPoint - botPosition).sqrMagnitude;
            if (sqrDist < closestSqrDist)
            {
                closestSqrDist = sqrDist;
                closest = tracker;
            }
        }

        if (closest == null)
        {
            DangerGrenade = null;
            Reaction = EGrenadeReaction.None;
            return;
        }

        if (DangerGrenade != closest)
        {
            DangerGrenade = closest;
            SetReaction(GetReaction(), closestSqrDist);
            return;
        }

        EGrenadeReaction reaction = GetReaction();

        if (reaction != EGrenadeReaction.None || UsesPersonalContact)
        {
            SetReaction(reaction, closestSqrDist);
        }
    }

    private void SetReaction(EGrenadeReaction reaction, float sqrDistance)
    {
        if (Reaction == reaction)
        {
            return;
        }

        Reaction = reaction;
#if DEBUG
        if (SAINPlugin.DebugMode)
        {
            Logger.LogDebug($"[{Bot.name}] grenade reaction [{reaction}] at [{Mathf.Sqrt(sqrDistance)}m]");
        }
#endif
    }

    public EGrenadeReaction Reaction { get; private set; }

    public bool ShallAvoidGrenade()
    {
        return DangerGrenade != null && Reaction != EGrenadeReaction.None;
    }

    /// <summary>
    /// Seconds before the current danger grenade is expected to go off, or zero when there is none.
    /// </summary>
    public float EstimatedTimeRemaining
    {
        get { return DangerGrenade?.EstimatedTimeRemaining ?? 0f; }
    }

    /// <summary>
    /// True when solid geometry sits between the bot and the blast. Fragments do not turn corners, so
    /// a bot already behind something has far less reason to abandon its position than the raw
    /// distance suggests.
    /// </summary>
    public bool BlastIsOccluded()
    {
        Vector3? danger = GrenadeDangerPoint;
        if (danger == null)
        {
            return false;
        }

        Vector3 from = Bot.Transform.WeaponRoot;
        Vector3 to = danger.Value + (Vector3.up * 0.1f);
        Vector3 direction = to - from;
        float distance = direction.magnitude;
        if (distance < 0.1f)
        {
            return false;
        }

        return Physics.Raycast(from, direction.normalized, distance, LayersMaskController.HighPolyWithTerrainMask);
    }

    private EGrenadeReaction GetReaction()
    {
        if (AccountsForGas(DangerGrenade.Grenade))
        {
            return EGrenadeReaction.Scatter;
        }

        if (DangerGrenade.Grenade?.GrenadeSettings.CollisionSound == GrenadeSettings.CollisionSounds.smoke)
        {
            return EGrenadeReaction.None;
        }

        float distance = (Bot.Position - (GrenadeDangerPoint ?? Bot.Position)).magnitude;
        if (distance > OCCLUSION_TRUST_DISTANCE && BlastIsOccluded())
        {
            return EGrenadeReaction.None;
        }

        if (distance < BLAST_OVERRIDE_DISTANCE)
        {
            return EGrenadeReaction.Scatter;
        }

        switch (Bot.Info.Personality)
        {
            case EPersonality.Wreckless:
            case EPersonality.GigaChad:
            case EPersonality.Chad:
                if (UsesPersonalContact)
                {
                    return KnownContact().HasValue ? EGrenadeReaction.Push : EGrenadeReaction.Scatter;
                }

                return Bot.GoalEnemy != null ? EGrenadeReaction.Push : EGrenadeReaction.Scatter;

            case EPersonality.Rat:
            case EPersonality.Coward:
            case EPersonality.Timmy:
                return EGrenadeReaction.Retreat;

            case EPersonality.SnappingTurtle:
                return EGrenadeReaction.Relocate;

            default:
                return EGrenadeReaction.Scatter;
        }
    }

    /// <summary>
    /// Direction the bot should break in, pointing away from the blast. Squadmates reacting to the
    /// same grenade are fanned apart so a group does not pile into one escape route and eat the next one.
    /// </summary>
    public Vector3 GetEscapeDirection()
    {
        Vector3 dangerPoint = GrenadeDangerPoint ?? Bot.Position;
        Vector3 away = Bot.Position - dangerPoint;
        away.y = 0f;
        if (away.sqrMagnitude < 0.01f)
        {
            // Standing on top of it, so any direction beats staying put.
            away = -Bot.LookDirection;
            away.y = 0f;
        }

        away = away.normalized;

        // Aggressive bots advance on the thrower, but only once clear of the blast, and only if the
        // thrower is not on the far side of the grenade.
        if (
            Reaction == EGrenadeReaction.Push
            && (Bot.Position - dangerPoint).sqrMagnitude > BLAST_OVERRIDE_DISTANCE * BLAST_OVERRIDE_DISTANCE
        )
        {
            Enemy goalEnemy = Bot.GoalEnemy;
            Vector3? contact = UsesPersonalContact ? KnownContact() : goalEnemy?.EnemyPosition;
            if (contact.HasValue)
            {
                Vector3 toEnemy = contact.Value - Bot.Position;
                toEnemy.y = 0f;
                if (toEnemy.sqrMagnitude > 0.01f)
                {
                    toEnemy = toEnemy.normalized;
                    if (Vector3.Dot(away, toEnemy) > 0f)
                    {
                        away = (away + toEnemy).normalized;
                    }
                }
            }
        }

        int fanIndex = GetSquadFanIndex();
        if (fanIndex == 0)
        {
            return away;
        }

        // Alternate left/right of the escape vector, widening with each additional member.
        float angle = SQUAD_FAN_ANGLE * ((fanIndex + 1) / 2) * (fanIndex % 2 == 0 ? 1f : -1f);
        return Quaternion.Euler(0f, angle, 0f) * away;
    }

    /// <summary>
    /// Stable per-bot slot within its squad, so the fan direction does not flip between frames.
    /// </summary>
    private int GetSquadFanIndex()
    {
        var squad = Bot.Squad;
        if (squad?.BotInGroup != true)
        {
            return 0;
        }

        int index = 0;
        string myId = Bot.ProfileId;
        foreach (string memberId in squad.Members.Keys)
        {
            if (memberId == myId)
            {
                return index;
            }

            index++;
        }

        return 0;
    }

    private bool UsesPersonalContact
    {
        get { return GlobalSettings.General.PersonalGrenadeReaction && TacticalRoleScope.Supports(Bot) && TacticalIntegration.Allows(Bot); }
    }

    private Vector3? KnownContact()
    {
        var enemy = Bot.GoalEnemy;
        if (enemy == null)
        {
            return null;
        }

        var seen = enemy?.KnownPlaces?.LastSeenPlace;
        var heard = enemy?.KnownPlaces?.LastHeardPlace;
        return PersonalContactMemory.Latest(enemy.IsVisible, seen?.TimeSincePositionUpdated, heard?.TimeSincePositionUpdated) switch
        {
            ContactSource.Visible => enemy.EnemyPosition,
            ContactSource.Seen => seen.Position,
            ContactSource.Heard => heard.Position,
            _ => null,
        };
    }

    private Vector3 _escapeGoal;
    private Grenade _escapeFrom;
    private float _escapeUntil;

    internal bool SpreadsWithSquad
    {
        get
        {
            return GlobalSettings.General.SpreadGrenadeEscapes
                && Bot.Squad.BotInGroup
                && TacticalRoleScope.Supports(Bot)
                && TacticalIntegration.Allows(Bot);
        }
    }

    internal bool SharesDestination(Vector3 point)
    {
        foreach (var mate in Bot.Squad.Members.Values)
        {
            if (mate == null || mate == Bot || mate.IsDead || !mate.BotActive || (mate.Position - Bot.Position).sqrMagnitude > 625f)
            {
                continue;
            }

            var other = mate.Grenade?.GrenadeReactionClass;
            if (
                other == null
                || other._escapeUntil <= Time.time
                || other._escapeFrom == null
                || other._escapeFrom != DangerGrenade?.Grenade
                || Mathf.Abs(point.y - other._escapeGoal.y) > 1.5f
            )
            {
                continue;
            }

            var offset = point - other._escapeGoal;
            if (offset.x * offset.x + offset.z * offset.z < 9f)
            {
                return true;
            }
        }

        return false;
    }

    internal void RecordEscape(Vector3 point, float until)
    {
        _escapeFrom = DangerGrenade?.Grenade;
        _escapeGoal = point;
        _escapeUntil = until;
    }

    internal void ReleaseEscape()
    {
        _escapeFrom = null;
    }

    internal bool SquadSeparating()
    {
        if (_escapeFrom == null || Bot.Squad?.Members == null)
        {
            return false;
        }

        foreach (var mate in Bot.Squad.Members.Values)
        {
            if (mate == null || mate == Bot || !mate.BotActive || mate.IsDead)
            {
                continue;
            }

            var other = mate.Grenade?.GrenadeReactionClass;
            if (
                other?._escapeFrom != _escapeFrom
                || other._escapeUntil <= Time.time
                || other.DangerGrenade?.Grenade != _escapeFrom
                || !mate.Mover.Moving
            )
            {
                continue;
            }

            var separation = Bot.Position - mate.Position;
            var relativeVelocity = Bot.Player.Velocity - mate.Player.Velocity;
            if (
                mate.Player.Velocity.sqrMagnitude > .04f
                && separation.sqrMagnitude < 625f
                && Vector3.Dot(separation, relativeVelocity) > .1f
                && (_escapeGoal - other._escapeGoal).sqrMagnitude >= 9f
            )
            {
                return true;
            }
        }

        return false;
    }

    internal string MovingFromGrenade()
    {
        if (
            DangerGrenade == null
            || Reaction == EGrenadeReaction.None
            || !Bot.Mover.Moving
            || Bot.Decision.CurrentCombatDecision != ECombatDecision.AvoidGrenade
            || Bot.Player.Velocity.sqrMagnitude < .04f
        )
        {
            return null;
        }

        if (_escapeFrom != null && _escapeFrom == DangerGrenade.Grenade && Time.time < _escapeUntil)
        {
            return "SAIN:Action:Grenade escape:Moving to squad escape point";
        }

        return "SAIN:Action:Grenade reaction:Moving away from grenade";
    }

    public override void Dispose()
    {
        ClearGasExposure();
        BindGrenadeController(null);
        ClearOwnProjectiles();

        foreach (var tracker in EnemyGrenadesList.Values)
        {
            if (tracker?.Grenade != null)
            {
                tracker.Grenade.DestroyEvent -= RemoveGrenade;
            }
        }

        EnemyGrenadesList.Clear();
        base.Dispose();
    }

    private void ObservedGrenadeThrown(Grenade grenade, Vector3 original, Vector3 forward, string profileId)
    {
        EnemyGrenadeThrown(grenade, TacticalRoleScope.OwnsNativeCorrections(Bot) ? forward : original, profileId);
    }

    public void EnemyGrenadeThrown(Grenade grenade, Vector3 dangerPoint, string profileId)
    {
        if (Bot == null || !Bot.BotActive)
        {
            return;
        }

        if (profileId == Bot.ProfileId)
        {
            Bot.Squad?.SquadInfo?.CoordinatedThrow.Released(Bot, grenade);
            Bot.Grenade.GrenadeThrowDecider.ProjectileLeftHand(grenade);
            Bot.ContactMotion?.ProjectileReleased(grenade);
            RegisterOwnProjectile(grenade);
            return;
        }

        Enemy enemy = Bot.EnemyController.GetEnemy(profileId, false);
        bool throwerIsKnownAndClose = enemy != null && enemy.RealDistance <= MAX_ENEMY_GRENADE_DIST_TOCARE;
        bool landingNearMe = (dangerPoint - Bot.Position).sqrMagnitude <= MAX_ENEMY_GRENADE_DIST_TOCARE * MAX_ENEMY_GRENADE_DIST_TOCARE;

        if (!EnemyGrenadesList.ContainsKey(grenade) && (throwerIsKnownAndClose || landingNearMe))
        {
            EnemyGrenadesList.Add(grenade, new GrenadeTrackerClass(Bot, grenade, dangerPoint, GetReactionTime(), RollWillNotice()));
            grenade.DestroyEvent += RemoveGrenade;
            return;
        }

        BotOwner.BewareGrenade.AddGrenadeDanger(dangerPoint, grenade);
    }

    private void GrenadeCollision(Grenade grenade, float maxRange)
    {
        if (EnemyGrenadesList.TryGetValue(grenade, out var Tracker))
        {
            Tracker?.CheckHeardGrenadeCollision(maxRange);
        }
    }

    private void GrenadeDangerUpdated(Grenade grenade, Vector3 Danger)
    {
        if (EnemyGrenadesList.TryGetValue(grenade, out var Tracker))
        {
            Tracker.UpdateGrenadeDanger(Danger);
        }
    }

    private void RemoveGrenade(Throwable grenade)
    {
        if (grenade != null)
        {
            grenade.DestroyEvent -= RemoveGrenade;
            EnemyGrenadesList.Remove(grenade);
        }
    }

    private bool RollWillNotice()
    {
        float chance = Mathf.Clamp01(BASE_NOTICE_CHANCE * Bot.Info.Profile.DifficultyModifier);
        return Random.value <= chance;
    }

    public float GetReactionTime()
    {
        float reactionTime = 0.25f;
        reactionTime /= Bot.Info.Profile.DifficultyModifier;
        reactionTime *= Random.Range(0.75f, 1.25f);
        return Mathf.Clamp(reactionTime, 0.2f, 1f);
    }
}
