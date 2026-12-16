using System.Collections.Generic;
using Comfort.Common;
using EFT;
using EFT.Ballistics;
using EFT.Interactive;
using EFT.InventoryLogic;
using SAIN.Components;
using SAIN.Models.Enums;
using SAIN.Preset.Shared.Enums;
using SAIN.Preset.Shared.GlobalSettings;
using SAIN.Preset.Shared.GlobalSettings.Categories.General;
using SAIN.Preset.Shared.Models.Preset.Personalities;
using SAIN.SAINComponent.Classes.EnemyClasses;
using SAIN.SAINComponent.Classes.Mover;
using SAIN.SAINComponent.Classes.WeaponFunction;
using UnityEngine;
using UnityEngine.AI;

namespace SAIN.SAINComponent.Classes.Tactics;

public partial class DoorTacticClass : BotComponentClassBase
{
    private const float MIN_ENEMY_DEPTH = 0.6f;
    private const float MIN_BOT_DEPTH = 0.3f;
    private const float STACK_DEPTH = 0.9f;
    private const float STACK_SIDE_GAP = 0.7f;
    private const float PEEK_DEPTH = 1.25f;
    private const float PEEK_LOOK_TIME = 0.4f;
    private const float EMERGENCY_WINDOW_AFTER_FAKE = 2.5f;

    // Longest the fake grenade may stay out waiting for the draw to land; the heal/stim hard caps.
    private const float FAKE_NADE_SHOW_TIME = 1.2f;
    private const float FAKE_HEAL_SHOW_TIME = 0.4f;
    private const float FAKE_STIM_SHOW_TIME = 0.3f;

    // 3.2 (was 2.5): the run-by now ends on an angle ~2.5m off the frame (gun on the doorway, not 0.9m beside it).
    private const float FAKE_MAX_DOOR_DIST = 3.2f;
    private const float FAKE_MAX_INFO_AGE = 60f;
    private const float FAKE_MAX_ENEMY_DOOR_DIST = 14f;

    // A momentary occlusion mid-fight is not "he's in the room behind that door": 45 of 102 sessions that never reached
    // the door ended within 1s, 73% of them started with the enemy seen 0.1s earlier (8 sims) - and each one put that
    // door on a 60s cooldown.
    // Sessions that fizzle this fast (enemy back in sight, rush, other decision) only get a short cooldown.
    private const float FIZZLE_TIME = 1.5f;
    private const float ARRIVE_DIST = 0.6f;
    private const float SESSION_MAX_TIME = 150f;
    private const float DOOR_COOLDOWN_AFTER_SESSION = 60f;
    private const float DOOR_COOLDOWN_AFTER_ROLL_FAIL = 25f;
    private const float GLOBAL_COOLDOWN = 8f;
    private const float FAIL_COOLDOWN = 30f;
    private const float VERBOSE_LOG_INTERVAL = 10f;

    public DoorTacticClass(BotComponent bot)
        : base(bot)
    {
        CanEverTick = false;
    }

    private bool MovingToward(Vector3 direction, float minSpeed)
    {
        direction.y = 0f;
        if (direction.sqrMagnitude < 0.0001f)
        {
            return false;
        }
        Vector3 v = Player.Velocity;
        v.y = 0f;
        return Vector3.Dot(v, direction.normalized) >= minSpeed;
    }

    public bool Active
    {
        get { return _session != null; }
    }

    internal object LiveSession
    {
        get { return _session != null && Time.time < _session.StartTime + SESSION_MAX_TIME ? _session : null; }
    }

    internal int PeekStyle
    {
        get { return _session?.PeekStyle ?? 0; }
    }

    internal bool JumpedOut
    {
        get { return _session?.Jumped == true; }
    }

    internal bool JumpedBack
    {
        get { return _session?.JumpedBack == true; }
    }

    public EPlan Plan
    {
        get { return _session?.Plan ?? EPlan.None; }
    }

    public EStep Step
    {
        get { return _session?.Step ?? EStep.None; }
    }

    /// <summary>
    /// Where the action should point the bot's view this tick, or null to use SAIN's normal steering.
    /// </summary>
    public Vector3? LookTarget
    {
        get { return _session?.LookTarget; }
    }

    // ---------------------------------------------------------------- decision

    /// <summary>
    /// Called from EnemyDecisionClass once aggressive actions are allowed. Returns true while a
    /// tactic is running, or when a new one was just started.
    /// </summary>
    public bool ShallUse(Enemy enemy, out string reason)
    {
        if (_session != null)
        {
            if (_session.Enemy != enemy)
            {
                End("goalEnemyChanged");
                reason = "goalEnemyChanged";
                return false;
            }
            if (Time.time - _session.StartTime > SESSION_MAX_TIME)
            {
                End("sessionTimeout");
                reason = "sessionTimeout";
                return false;
            }
            reason = _session.ActiveReason;
            return true;
        }

        if (TryStartSupportRole(enemy, out reason))
        {
            return true;
        }

        if (!TryStart(enemy, false, out reason))
        {
            CountReject("door.reject", reason);
            LogVerbose(reason);
            return false;
        }
        return true;
    }

    public bool ShallHoldDoor(Enemy enemy, out string reason, bool shortHold = false)
    {
        if (_session != null)
        {
            return ShallUse(enemy, out reason);
        }
        if (!TryStart(enemy, true, out reason, shortHold))
        {
            CountReject("door.holdReject", reason);
            return false;
        }
        return true;
    }

    public bool ShallClearOnSearch(Enemy enemy, out string reason)
    {
        if (_session != null)
        {
            return ShallUse(enemy, out reason);
        }
        if (!Settings.SearchRoomClear || !Settings.RoomClear)
        {
            reason = "disabled";
            return false;
        }
        if (!TryStart(enemy, false, out reason, false, true))
        {
            CountReject("door.searchReject", reason);
            return false;
        }
        return true;
    }

    /// <summary>
    /// Is the enemy's last known position in a room behind a door close to the bot (same test the tactics use)? Cached
    /// for 0.5s per enemy - asked by the decision code every tick.
    /// </summary>
    public bool EnemyBehindDoor(Enemy enemy)
    {
        if (enemy == null)
        {
            return false;
        }
        float time = Time.time;
        if (ReferenceEquals(enemy, _behindDoorEnemy) && time < _behindDoorUntil)
        {
            return _behindDoor;
        }
        _behindDoorEnemy = enemy;
        _behindDoorUntil = time + 0.5f;
        Vector3? known = enemy.KnownPlaces.LastKnownPosition;
        _behindDoor = known != null && FindDoor(known.Value, out _, out _);
        return _behindDoor;
    }

    private Enemy _behindDoorEnemy;
    private float _behindDoorUntil;
    private bool _behindDoor;

    /// <summary>
    /// The open doorway (floor center) into the room the enemy was last known in, and the direction into that room -
    /// for grenades rolled in through the door.
    /// </summary>
    internal bool TryGetProjectileDoor(Vector3 known, out Door door, out Vector3 doorCenter, out Vector3 intoRoom)
    {
        door = null;
        doorCenter = default;
        intoRoom = default;
        if (!FindDoor(known, out DoorGeometry geo, out _))
        {
            return false;
        }
        if (geo.Data.Door == null || geo.Data.Door.DoorState != EDoorState.Open)
        {
            return false;
        }
        door = geo.Data.Door;
        doorCenter = geo.Center;
        intoRoom = -geo.BotSide;
        return true;
    }

    public bool ShallStartSupportRole(Enemy enemy, out string reason)
    {
        reason = string.Empty;
        if (_session != null || _pendingRole == null)
        {
            return false;
        }
        return TryStartSupportRole(enemy, out reason);
    }

    private static readonly HashSet<string> _uncountedRejects = new()
    {
        "disabled",
        "personalityNoTactics",
        "enemyVisibleOrNull",
        "holdDoorDisabled",
        "doorClaimedBy",
    };
    private Dictionary<(string Gate, string Reason), float> _nextRejectReports;

    private void CountReject(string prefix, string reason)
    {
        if (ActionObserved == null || string.IsNullOrEmpty(reason))
        {
            return;
        }
        int cut = reason.IndexOf('(');
        string key = cut > 0 ? reason.Substring(0, cut) : reason;
        if (_uncountedRejects.Contains(key))
        {
            return;
        }
        var gate = (prefix, key);
        float now = Time.time;
        _nextRejectReports ??= new();
        if (_nextRejectReports.TryGetValue(gate, out float next) && now < next)
        {
            return;
        }
        _nextRejectReports[gate] = now + 2f;
        Record($"{prefix}.{key}");
    }

    /// <summary>
    /// Door id of the tactic this bot is leading, or -1. Read by squad support bots every tick.
    /// </summary>
    public int LeadingDoorId
    {
        get { return _session != null && !_session.IsSupport ? _session.Door.Id : -1; }
    }

    private bool TacticsOn
    {
        get { return Settings.Enabled && TacticalRoleScope.Supports(Bot) && TacticalIntegration.Allows(Bot); }
    }

    private bool HasResumeFor(Enemy enemy)
    {
        return DoorContactWindow.CanResume(Settings.ResumeAfterThirdParty, _resumeEnemyId, enemy?.EnemyProfileId, _resumeUntil, Time.time);
    }

    internal bool TryResumeInterruptedDoor(Enemy enemy)
    {
        return _session == null && HasResumeFor(enemy) && TryStart(enemy, false, out _);
    }

    private bool TryStart(Enemy enemy, bool holdStance, out string reason, bool shortHold = false, bool searchClear = false)
    {
        if (!TacticsOn)
        {
            reason = "disabled";
            return false;
        }
        // A failed push roll only means "don't push this door": holding it from the side is still on.
        bool rollCooldownOnly = holdStance && _cooldownFromRoll;
        if (_nextAllowedTime > Time.time && !rollCooldownOnly)
        {
            reason = "globalCooldown";
            return false;
        }
        EPersonality personality = Bot.Info.Personality;
        bool testMode = Settings.TestModeAllPmcGigaChad && Bot.Info.Profile.IsPMC;
        if (testMode)
        {
            personality = EPersonality.GigaChad;
        }
        if (holdStance && (!Settings.RoomTrap || !Settings.HoldStanceDoorTrap))
        {
            reason = "holdDoorDisabled";
            return false;
        }
        float baseChance =
            holdStance ? 1f
            : searchClear ? Settings.SearchRoomClearChance / 100f
            : GetBaseChance(personality);
        bool resuming = HasResumeFor(enemy);
        if (!resuming && baseChance <= 0f)
        {
            reason = "personalityNoTactics";
            return false;
        }
        if (enemy == null || enemy.IsVisible)
        {
            reason = "enemyVisibleOrNull";
            return false;
        }
        Vector3? lastKnown = enemy.KnownPlaces.LastKnownPosition;
        if (lastKnown == null)
        {
            reason = "noLastKnown";
            return false;
        }
        if (
            resuming
            && (
                !ReferenceEquals(Bot.GoalEnemy, enemy)
                || !enemy.EnemyKnown
                || !Bot.SAINLayersActive
                || Bot.GameEnding
                || BotOwner.Memory.IsUnderFire
                || Bot.Grenade.GrenadeDangerPoint != null
                || Bot.Decision.CurrentSelfDecision != ESelfActionType.None
            )
        )
        {
            reason = "resumeNativePriority";
            return false;
        }
        if (!resuming && enemy.Seen && enemy.TimeSinceSeen < Settings.ApproachUnseenDelay)
        {
            reason = "justLostSight";
            return false;
        }
        if (
            !DoorContactWindow.IsCurrent(
                enemy.TimeSinceLastKnownUpdated,
                searchClear,
                resuming,
                Settings.ApproachContactLifetime,
                Settings.SearchRoomClearMaxInfoAge,
                Settings.ResumeWindow
            )
        )
        {
            reason = "lastKnownTooOld";
            return false;
        }
        if (!FindDoor(lastKnown.Value, out DoorGeometry geo, out reason, resuming ? _resumeDoorId : null))
        {
            return false;
        }
        // After the door is known: enemies heard on the room side of it are the room problem itself (a squad in there),
        // not a third party - before, a second enemy in the room blocked every door tactic.
        if (OtherEnemyActive(enemy, geo.Center, geo.BotSide, out string otherEnemy))
        {
            // Also stops the third-party resume from pulling the bot back to the door while that enemy is around.
            reason = $"otherEnemyActive({otherEnemy})";
            return false;
        }
        if (resuming && CloseThirdPartyGunfire(enemy, out reason))
        {
            return false;
        }

        float time = Time.time;
        if (
            _doorCooldowns.TryGetValue(geo.Data.Id, out float until)
            && until > time
            && !(rollCooldownOnly && geo.Data.Id == _rollFailedDoor)
        )
        {
            reason = "doorCooldown";
            return false;
        }

        if (DoorClaimedByOther(geo.Data.Id, out string holder, true))
        {
            reason = $"doorClaimedBy({holder})";
            return false;
        }
        if (Settings.SquadChecks && SquadOrFlankProblem(geo.Center, geo.BotSide, enemy, out string squadReason, false, null))
        {
            reason = squadReason;
            return false;
        }

        float quiet = enemy.TimeSinceLastKnownUpdated;
        bool stalemate = quiet >= 10f && quiet <= 60f;
        float chance =
            testMode ? 1f
            : searchClear ? baseChance
            : Mathf.Clamp01(baseChance * Settings.ChanceMultiplier * (stalemate ? 1.8f : 1f));
        if (stalemate && !holdStance && !searchClear)
        {
            Record("door.stalemateBoost");
        }
        if (!resuming && !holdStance && Random.value > chance)
        {
            _doorCooldowns[geo.Data.Id] = time + DOOR_COOLDOWN_AFTER_ROLL_FAIL;
            _nextAllowedTime = time + GLOBAL_COOLDOWN;
            _cooldownFromRoll = true;
            _rollFailedDoor = geo.Data.Id;
            reason = $"rollFailed({chance:0.00})";
            if (ActionObserved != null)
            {
                Record($"door.rollFailed.{personality}");
            }
            if (LogOn)
            {
                Log(
                    $"{Who()} skipped door {geo.Data.Id}: chance roll failed ({chance:0.00}), door cooldown {DOOR_COOLDOWN_AFTER_ROLL_FAIL}s"
                );
            }
            return false;
        }

        // A resume always starts a fresh approach to the same door. An interrupted
        // stationary hold, item animation or projectile sequence cannot be restored.
        if (resuming)
        {
            holdStance = shortHold = searchClear = false;
        }
        Session session = BuildSession(personality, enemy, geo, holdStance, out reason, searchClear);
        if (resuming && session != null)
        {
            session.FirstStep = EStep.MoveToStack;
        }
        if (session != null && shortHold)
        {
            session.HoldTime = Mathf.Min(session.HoldTime, Random.Range(8f, 15f));
        }
        // Can the bot actually walk to its spot beside the frame? (8 sims: sessions ending "noPath:MoveToStack" after 0.0s,
        // the same bot again 60s later.) A loop round through other rooms doesn't count either.
        if (session != null && !StackReachable(session, out string pathWhy))
        {
            float usedEdge = Mathf.Sign(Vector3.Dot(session.Stack - geo.Center, geo.Axis));
            Vector3 nearStack = session.Stack;
            if (usedEdge != 0f && FindStackPoint(geo, -usedEdge, out Vector3 otherStack, true))
            {
                session.Stack = otherStack;
                if (StackReachable(session, out string otherWhy))
                {
                    Record("door.stackOtherEdge");
                    pathWhy = null;
                }
                else
                {
                    session.Stack = nearStack;
                    pathWhy = otherWhy;
                }
            }
            if (pathWhy != null)
            {
                session = null;
                reason = pathWhy;
            }
        }
        if (session == null)
        {
            _doorCooldowns[geo.Data.Id] = time + DOOR_COOLDOWN_AFTER_ROLL_FAIL;
            _nextAllowedTime = time + GLOBAL_COOLDOWN;
            _cooldownFromRoll = false;
            if (LogOn)
            {
                Log($"{Who()} could not plan at door {geo.Data.Id}: {reason}");
            }
            if (ActionObserved != null)
            {
                Record($"door.planFailed.{reason}", doorId: geo.Data.Id);
            }
            return false;
        }

        session.FromHold = holdStance;
        session.FromSearch = searchClear;
        if (!TryClaim(geo.Data.Id, time))
        {
            reason = "reservationBusy";
            return false;
        }
        _session = session;
        if (resuming)
        {
            _resumeUntil = 0f;
            session.ResumeMovePending = true;
            Record("door.resumeRequested", session);
            if (LogOn)
            {
                Log($"{Who()} restarting at door {geo.Data.Id} after {_resumeReason}");
            }
        }
        if (holdStance)
        {
            Record(session.FirstStep == EStep.Hold ? "door.hold.stay" : "door.hold.reposition");
        }
        if (ActionObserved != null)
        {
            Record(
                holdStance ? $"door.start.hold.{session.Plan}"
                : searchClear ? $"door.start.search.{session.Plan}"
                : $"door.start.{personality}.{session.Plan}"
            );
        }
        if (LogOn)
        {
            Log(
                $"{Who()} START plan={session.Plan}{(holdStance ? " (hold stance)" : searchClear ? " (search: clear before entering)" : "")} door={geo.Data.Id} doorState={geo.Data.Door.DoorState} "
                    + $"botDist={geo.BotDistance:0.0}m enemyDepth={geo.EnemyDepth:0.0}m sinceKnown={enemy.TimeSinceLastKnownUpdated:0.0}s "
                    + $"fakeNade={session.WantFakeNade} fakeHeal={session.WantFakeHeal} hold={session.HoldTime:0}s"
            );
        }
        SetStep(session.FirstStep, "start");
        if (Settings.SquadRoles)
        {
            AssignSquadRoles(session, geo);
        }
        reason = $"start:{session.Plan}";
        return true;
    }

    private bool StackReachable(Session s, out string why)
    {
        why = null;
        float straight = HorizontalDistance(Bot.Position, s.Stack);
        if (straight < ARRIVE_DIST * 1.5f)
        {
            return true;
        }
        if (!Bot.Mover.CanGoToPoint(s.Stack, out NavMeshPath path, true))
        {
            why = "noPathToStack";
            return false;
        }
        float length = PathLength(path);
        float limit = s.Plan == EPlan.Peek ? Mathf.Max(20f, straight * 4f) : Mathf.Max(14f, straight * 3f);
        if (length > limit)
        {
            why = "stackPathDetour";
            if (LogOn)
            {
                Log(
                    $"{Who()} stack path {length:0}m vs straight {straight:0}m (limit {limit:0}m, plan {s.Plan}, height diff {s.Stack.y - Bot.Position.y:0.0}m)"
                );
            }
            return false;
        }
        return true;
    }

    private static float GetBaseChance(EPersonality personality)
    {
        switch (personality)
        {
            case EPersonality.GigaChad:
                return Settings.GigaChadChance / 100f;
            case EPersonality.Chad:
                return Settings.ChadChance / 100f;
            case EPersonality.SnappingTurtle:
                return Settings.SnappingTurtleChance / 100f;
            case EPersonality.Rat:
                return Settings.RatChance / 100f;
            case EPersonality.Wreckless:
                return Settings.RoomClear ? Settings.RoomClearWrecklessChance / 100f : 0f;
            case EPersonality.Normal:
                return Settings.RoomClear ? Settings.RoomClearNormalChance / 100f : 0f;
            default:
                return 0f;
        }
    }

    // ---------------------------------------------------------------- geometry

    private struct DoorGeometry
    {
        public DoorDataStruct Data;
        public Vector3 Center;
        public Vector3 Axis;
        public Vector3 BotSide;
        public float HalfWidth;
        public float BotDistance;
        public float EnemyDepth;
    }

    private bool FindDoor(Vector3 enemyPos, out DoorGeometry best, out string reason, int? requiredDoor = null)
    {
        best = default;
        var doors = Bot.DoorOpener.NearbyDoors(Bot.Position, Settings.ApproachDoorDistance);
        if (doors == null || doors.Count == 0)
        {
            reason = "noDoorsInVoxel";
            return false;
        }

        Vector3 botPos = Bot.Position;
        float bestDist = float.MaxValue;
        bool found = false;
        reason = "noDoorBetween";

        for (int i = 0; i < doors.Count; i++)
        {
            DoorDataStruct data = doors[i];
            if (data.Door == null || data.Link == null || requiredDoor.HasValue && data.Id != requiredDoor.Value)
            {
                continue;
            }
            EDoorState state = data.Door.DoorState;
            if (state != EDoorState.Open && state != EDoorState.Shut)
            {
                continue;
            }

            if (!DoorOpener.TryDoorway(data.Link, out var frame))
            {
                continue;
            }
            Vector3 center = new(frame.Center.X, frame.Center.Y, frame.Center.Z);
            Vector3 axis = new(frame.Axis.X, 0f, frame.Axis.Z);
            float width = frame.HalfWidth * 2f;
            Vector3 normal = Vector3.Cross(Vector3.up, axis);

            Vector3 toBot = botPos - center;
            toBot.y = 0f;
            float botDist = toBot.magnitude;
            if (botDist > Settings.ApproachDoorDistance || botDist >= bestDist)
            {
                continue;
            }
            if (Mathf.Abs(center.y - botPos.y) > 1.8f)
            {
                continue;
            }

            Vector3 toEnemy = enemyPos - center;
            toEnemy.y = 0f;
            if (Mathf.Abs(center.y - enemyPos.y) > 2f || toEnemy.magnitude > Settings.ApproachContactDistance)
            {
                continue;
            }

            float botDot = Vector3.Dot(toBot, normal);
            float enemyDot = Vector3.Dot(toEnemy, normal);
            if (Mathf.Abs(botDot) < MIN_BOT_DEPTH || Mathf.Abs(enemyDot) < MIN_ENEMY_DEPTH)
            {
                continue;
            }
            if (Mathf.Sign(botDot) == Mathf.Sign(enemyDot))
            {
                continue;
            }

            // The link's Close1/Close2_Normal/MidClose sit at door height, not on the floor; every stack/peek/
            // close point sampled from there was >0.7m above the navmesh -> "noStackPointOnNavmesh" on every
            // door in the first two raids. Drop the center to the floor on the bot's side.

            best = new DoorGeometry
            {
                Data = data,
                Center = center,
                Axis = axis,
                BotSide = normal * Mathf.Sign(botDot),
                HalfWidth = width * 0.5f,
                BotDistance = botDist,
                EnemyDepth = Mathf.Abs(enemyDot),
            };
            bestDist = botDist;
            found = true;
        }
        return found;
    }

    /// <summary>
    /// Samples the navmesh near a planned point and rejects results that snapped through the wall
    /// onto the enemy's side of the door.
    /// </summary>
    private static readonly float[] _stackDepths = { STACK_DEPTH, 1.3f, 0.6f, 1.8f };
    private static readonly float[] _stackGaps = { STACK_SIDE_GAP, 0.4f, 1.1f, 0.15f };

    /// <summary>
    /// Beside the frame on the bot's side. The first test (Customs) failed with the single 0.9m/0.7m spot on
    /// several doors (frame close to a corner or a narrow corridor), so try a few depths/gaps on both edges,
    /// preferring the edge closer to the bot. The spot must stay outside the doorway's width (not visible
    /// straight through the opening).
    /// </summary>
    private static bool FindStackPoint(DoorGeometry geo, float side, out Vector3 result, bool thisEdgeOnly = false)
    {
        for (int i = 0; i < (thisEdgeOnly ? 1 : 2); i++)
        {
            float edge = i == 0 ? side : -side;
            foreach (float depth in _stackDepths)
            {
                foreach (float gap in _stackGaps)
                {
                    Vector3 raw = geo.Center + geo.BotSide * depth + geo.Axis * edge * (geo.HalfWidth + gap);
                    if (!SampleOnBotSide(raw, geo, out result))
                    {
                        continue;
                    }
                    if (Mathf.Abs(Vector3.Dot(result - geo.Center, geo.Axis)) < geo.HalfWidth * 0.9f)
                    {
                        continue;
                    }
                    // Not where the leaf swings to: opening the door from there shoves the leaf into the bot's face
                    // (it then walked into it, jittered and spun - field report + screenshot).
                    OpenSegment(geo.Data.Link, out Vector3 openA, out Vector3 openB);
                    if (
                        DistanceToSegmentFlat(result, openA, openB) < 0.8f
                        || DoorSwingSpace.StandsInSwing(geo.Data.Door, result)
                        || !DoorPanelClearance.CanStandAt(geo.Data.Door, result)
                    )
                    {
                        continue;
                    }
                    return true;
                }
            }
        }
        result = default;
        return false;
    }

    private static void OpenSegment(NavMeshDoorLink link, out Vector3 a, out Vector3 b)
    {
        a = link.Close1;
        b = link.Close2_Normal;
    }

    private static float DistanceToSegmentFlat(Vector3 p, Vector3 a, Vector3 b)
    {
        p.y = 0f;
        a.y = 0f;
        b.y = 0f;
        Vector3 ab = b - a;
        float t = ab.sqrMagnitude < 0.0001f ? 0f : Mathf.Clamp01(Vector3.Dot(p - a, ab) / ab.sqrMagnitude);
        return (a + ab * t - p).magnitude;
    }

    private static bool SampleOnBotSide(Vector3 point, DoorGeometry geo, out Vector3 result)
    {
        if (!SampleNav(point, out result))
        {
            return false;
        }
        return Vector3.Dot(result - geo.Center, geo.BotSide) > 0.3f;
    }

    private static bool SampleNav(Vector3 point, out Vector3 result)
    {
        if (NavMesh.SamplePosition(point, out NavMeshHit hit, 0.7f, -1))
        {
            result = hit.position;
            return true;
        }
        result = point;
        return false;
    }

    // ---------------------------------------------------------------- planning

    private void SetStep(EStep step, string why)
    {
        Session s = _session;
        if (s == null)
        {
            return;
        }
        if (LogOn)
        {
            Log($"{Who()} step {s.Step} -> {step} ({why}) t={Time.time - s.StartTime:0.0}s");
        }
        if (why == "atStack")
        {
            Record("door.stack.arrived");
        }
        s.Step = step;
        if (ActionObserved != null)
        {
            Record($"step.{step}");
        }
        s.StepStartTime = Time.time;
        s.ProgressCheckTime = 0f;
        s.NextMoveOrderTime = 0f;
        if (step == EStep.Hold)
        {
            s.DoorStateAtHoldStart = s.Door.Door != null ? s.Door.Door.DoorState : EDoorState.None;
        }
    }

    /// <summary>
    /// Called by DoorTacticAction.Stop: the combat layer switched to another decision (usually
    /// StandAndShoot because the enemy showed up) or the layer went inactive.
    /// </summary>
    public void OnActionStopped()
    {
        if (_session != null && Bot.Decision.CurrentCombatDecision == ECombatDecision.DoorTactic)
        {
            // SAINLayer restarts the action on ANY decision change (self action, squad decision). Still our
            // decision -> the new DoorTacticAction continues this session; don't cancel tricks or end it.
            Record("door.actionRestartKept");
            return;
        }
        if (_session == null)
        {
            return;
        }
        ECombatDecision next = Bot.Decision.CurrentCombatDecision;
        string why =
            next == ECombatDecision.StandAndShoot ? "enemySpotted(StandAndShoot)"
            : BotOwner.Memory.IsUnderFire ? $"underFire(interrupted:{next})"
            : $"interrupted({next})";
        End(why);
    }

    public void End(string result)
    {
        Session s = _session;
        if (s == null)
        {
            return;
        }
        if (s.FakeNadeDrawn || _fakeDrawPending)
        {
            ForceRestoreWeapon();
        }
        if (s.IsSupport)
        {
            ReleaseSupport(ref _activeSupport);
        }
        ReleaseClearProjectile();
        _session = null;
        // The tactic walks at 0.45-0.7 and crouches; SAIN's StandAndShoot never resets either, so without this
        // the bot kept slow-walking (and backing off at slow-walk speed) after the tactic ended (first raid test).
        Bot.Mover.SetTargetMoveSpeed(1f);
        Bot.Mover.SetTargetPose(1f);
        CancelFakeHeal("sessionEnd");
        if (_lease != null)
        {
            _board.Release(_lease);
            _lease = null;
            Record("reservation.released", s);
        }
        string resultKey = result.Contains("(") ? result.Substring(0, result.IndexOf('(')) : result.Split(':')[0];
        if (ActionObserved != null)
        {
            Record($"door.end.{s.Plan}.{resultKey}", s);
        }
        float time = Time.time;
        _doorCooldowns[s.Door.Id] = time + DOOR_COOLDOWN_AFTER_SESSION;
        _nextAllowedTime = time + GLOBAL_COOLDOWN;
        _cooldownFromRoll = false;
        if (
            time - s.StartTime < FIZZLE_TIME
            && (resultKey == "enemySpotted" || resultKey == "rushInstead" || resultKey == "interrupted" || resultKey == "goalEnemyChanged")
        )
        {
            // Never got going (he came back in sight / SAIN switched straight away): not a used-up door. 60s here blocked
            // the real chance a few seconds later.
            _doorCooldowns[s.Door.Id] = time + 8f;
            _nextAllowedTime = time + 3f;
            Record("door.fizzled");
        }
        if (
            resultKey == "moveTimeout"
            || resultKey == "stuck"
            || resultKey == "noPath"
            || resultKey == "doorDidNotOpen"
            || resultKey == "doorOpenFailed"
        )
        {
            // Failed to even get going: don't chain straight into the next door (one bot started 8 sessions in a row).
            _nextAllowedTime = time + FAIL_COOLDOWN;
        }
        if (
            !s.IsSupport
            && !Bot.DoorOpener.HasTacticalEntry
            && Settings.ResumeAfterThirdParty
            && IsThirdPartyResult(result)
            && s.Enemy != null
        )
        {
            // Come back to this door once the third party is dealt with: short cooldown, no re-roll.
            _doorCooldowns[s.Door.Id] = time + 5f;
            _nextAllowedTime = time + 3f;
            _resumeDoorId = s.Door.Id;
            _resumeEnemyId = s.Enemy.EnemyProfileId;
            _resumeUntil = time + Settings.ResumeWindow;
            _resumeReason = result;
            Record("door.resumeArmed", s);
            if (LogOn)
            {
                Log(
                    $"{Who()} door {s.Door.Id} dropped for a third party ({result}) - will resume within {Settings.ResumeWindow:0}s if the room enemy is still there"
                );
            }
        }
        if (LogOn)
        {
            Log(
                $"{Who()} END plan={s.Plan} lastStep={s.Step} result={result} duration={time - s.StartTime:0.0}s "
                    + $"jumped={s.Jumped} fakeNade={s.FakeNadeDrawn} fakeHeal={s.FakeHealStarted} enemyVisibleNow={s.Enemy?.IsVisible}"
            );
        }
    }

    internal void ReleaseOwnership()
    {
        Bot.DoorOpener?.ResetEntryOwnership();
        _fakeItemAnimation = null;
        End("ownershipReleased");
        _medicalUse = null;
        ReleaseSupport(ref _pendingRole);
        _busyBoard = null;
        _busyOwner = null;
        _busyUntil = 0f;
        _nextRejectReports?.Clear();
        _resumeDoorId = -1;
        _resumeEnemyId = null;
        _resumeReason = null;
        _resumeUntil = 0f;
        _emergencyWindowUntil = 0f;
        ReleaseRecovery();
        _emergencyDoorId = -1;
        _doorCooldowns.Clear();
        _nextAllowedTime = 0f;
        _peek?.Reset();
        _peekSession = null;
    }

    public override void Dispose()
    {
        ReleaseOwnership();
        base.Dispose();
    }

    private static DoorTacticSettings Settings
    {
        get { return GlobalSettingsClass.Instance.General.DoorTactics; }
    }

    public event System.Action<string, string, string, string> ActionObserved;
    public int ActionDoorId { get; private set; } = -1;

    internal object JournalContext
    {
        get
        {
            return new
            {
                leaseOwner = _lease?.Owner,
                leaseUntil = _lease?.Until,
                leaseDeadline = _lease?.Deadline,
                start = _session?.StartTime,
                stepStart = _session?.StepStartTime,
                holdSeconds = _session?.HoldTime,
                peekStyle = _session?.PeekStyle,
                sideX = _session?.BotSide.x,
                sideZ = _session?.BotSide.z,
                x = _session?.Center.x,
                y = _session?.Center.y,
                z = _session?.Center.z,
            };
        }
    }

    private bool _observerWarning;

    private void Record(string action, Session session = null, int? doorId = null)
    {
        var observers = ActionObserved;
        if (observers == null)
        {
            return;
        }
        session ??= _session;
        ActionDoorId = doorId ?? session?.Door.Id ?? _lease?.Door ?? -1;
        var plan = (session?.Plan ?? EPlan.None).ToString();
        var step = (session?.Step ?? EStep.None).ToString();
        foreach (System.Action<string, string, string, string> observe in observers.GetInvocationList())
        {
            try
            {
                observe(Bot.ProfileId, action, plan, step);
            }
            catch (System.Exception ex)
            {
                if (!_observerWarning)
                {
                    Logger.LogWarning("Door tactic observer failed: " + ex.Message);
                }
                _observerWarning = true;
            }
        }
    }

    private string Who()
    {
        return $"[DoorTactic] [{Bot.name}] [{Bot.Info.Personality}]";
    }

    private static bool LogOn
    {
        get { return Settings.DiagnosticLogs; }
    }

    private static void Log(string message)
    {
        if (Settings.DiagnosticLogs)
        {
            Logger.LogInfo(message);
        }
    }

    private void LogVerbose(string reason)
    {
        if (!Settings.VerboseLogs)
        {
            return;
        }
        if (reason == "personalityNoTactics" || reason == "disabled" || _nextVerboseLogTime > Time.time)
        {
            return;
        }
        _nextVerboseLogTime = Time.time + VERBOSE_LOG_INTERVAL;
        Logger.LogDebug($"{Who()} not used: {reason}");
    }

    private Session _session;

    private PeekSpot _peek;
    private Session _peekSession;

    private bool HoldPeek(Session s)
    {
        var cc = Settings;
        if (cc == null || !cc.HoldStepToOpenAngle || s.LookTarget == null)
        {
            return false;
        }
        _peek ??= new PeekSpot(Bot);
        if (!ReferenceEquals(_peekSession, s))
        {
            _peekSession = s;
            _peek.Reset();
        }
        return _peek.Tick(s.LookTarget.Value, s.Center, cc.HoldStepToOpenAngleMax, 0.8f);
    }

    private float _nextAllowedTime;
    private bool _cooldownFromRoll;
    private int _rollFailedDoor = -1;
    private float _nextVerboseLogTime;
    private readonly Dictionary<int, float> _doorCooldowns = new();
}
