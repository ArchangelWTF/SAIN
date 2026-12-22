using System.Collections.Generic;
using EFT;
using EFT.Interactive;
using SAIN.Components;
using SAIN.Models.Enums;
using SAIN.Preset.Shared.Enums;
using SAIN.Preset.Shared.GlobalSettings;
using SAIN.Preset.Shared.GlobalSettings.Categories.General;
using SAIN.Preset.Shared.Models.Enums;
using SAIN.Preset.Shared.Models.Preset.Personalities;
using SAIN.SAINComponent.Classes.EnemyClasses;
using SAIN.SAINComponent.Classes.Mover;
using UnityEngine;
using UnityEngine.AI;

namespace SAIN.SAINComponent.Classes.Tactics;

// Adapted from the zzap fork. The existing native modules own trade and medical support.
public class SquadCombatClass : BotComponentClassBase
{
    public enum EMode
    {
        None,
        Crossfire,
        ManeuverFire,
        ManeuverFlank,
        ManeuverRear,
    }

    private const float DECISION_THROTTLE = 0.5f;
    private const float COOLDOWN_AFTER_END = 4f;
    private const float CROSSFIRE_HOLD_MAX = 20f;
    private const float MAX_PATH_LENGTH = 35f;
    private const float ARRIVE_DIST = 0.8f;
    private const int ENTRY_PATHS_PER_FRAME = 2;
    private const float ENTRY_RESUME_WINDOW = 0.5f;

    public SquadCombatClass(BotComponent bot)
        : base(bot)
    {
        CanEverTick = false;
    }

    public bool Active
    {
        get { return _session != null; }
    }

    public EMode Mode
    {
        get { return _session?.Mode ?? EMode.None; }
    }

    internal Vector3? ReplayDestination
    {
        get { return _session?.Target; }
    }

    internal string ReplayMate
    {
        get { return _session?.Mate?.Player?.Profile?.Nickname; }
    }

    internal bool ReplayTargetInSight
    {
        get
        {
            return _session is { Arrived: true, Executed: true } s
                && Bot.GoalEnemy is { IsVisible: true, CanShoot: true } enemy
                && enemy.EnemyProfileId == s.EnemyId;
        }
    }

    internal string DisplayAction()
    {
        if (_session is not { Executed: true } s || Bot.CurrentAction is not SAIN.Layers.Combat.Solo.SquadCombatAction)
        {
            return null;
        }

        return s.Mode switch
        {
            EMode.Crossfire when s.BackDoor && s.Pushing && !s.EntryRouteObserved => "SAIN:Action:Secondary entrance:Preparing entry",
            EMode.Crossfire when s.BackDoor && s.Pushing => "SAIN:Action:Secondary entrance:Entering",
            EMode.Crossfire when s.BackDoor && s.Arrived => "SAIN:Action:Secondary entrance:Watching",
            EMode.Crossfire when s.BackDoor => "SAIN:Action:Secondary entrance:Approaching",
            EMode.Crossfire when s.Arrived => "SAIN:Action:Crossfire:In position",
            EMode.Crossfire => "SAIN:Action:Crossfire:Moving",
            EMode.ManeuverFlank when s.Arrived => "SAIN:Action:Squad maneuver:In position",
            EMode.ManeuverFlank => "SAIN:Action:Squad maneuver:Moving",
            EMode.ManeuverFire => "SAIN:Action:Squad maneuver:Supporting",
            EMode.ManeuverRear => "SAIN:Action:Squad maneuver:Watching rear",
            _ => null,
        };
    }

    public Vector3? LookTarget
    {
        get { return _session?.Look; }
    }

    private bool TacticsOn
    {
        get { return Settings.Enabled && TacticalRoleScope.Supports(Bot) && TacticalIntegration.Allows(Bot); }
    }

    private static SquadCombatSettings Settings
    {
        get { return GlobalSettingsClass.Instance.General.SquadCombat; }
    }

    private sealed class Session
    {
        public EMode Mode;
        public string EnemyId;
        public Enemy Enemy;
        public Vector3 Target;
        public Vector3 Look;
        public BotComponent Mate;
        public NavMeshPath Route;
        public bool Arrived;
        public float StartTime;
        public float ArriveTime;
        public float NextMoveOrder;
        public float HoldPose = 0.8f;
        public bool BackDoor;
        public Vector3 Doorway;
        public Vector3 HoldSpot;
        public bool Pushing;
        public bool EntryRouteObserved;
        public bool Crossed;
        public bool Extended;
        public bool Executed;
        public ApproachProgress Progress;
    }

    private Session _session;
    private float _nextDecisionTime;
    private float _cooldownUntil;
    private int _candidateIndex;

    // ---------------------------------------------------------------- decision

    /// <summary>
    /// Called from EnemyDecisionClass after the door tactic check. True while a behaviour runs or one just started.
    /// </summary>
    public bool ShallUse(Enemy enemy, out string reason)
    {
        bool selected = Decide(enemy, out reason);
        return selected;
    }

    private bool Decide(Enemy enemy, out string reason)
    {
        if (_session != null)
        {
            reason = SquadApproachEnd.ForContact(TacticsOn, _session.EnemyId, enemy?.EnemyProfileId, enemy?.IsVisible == true);
            if (reason != null)
            {
                End(reason);
                return false;
            }

            reason = "active";
            return true;
        }

        float time = Time.time;
        if (_nextDecisionTime > time)
        {
            reason = "throttled";
            return false;
        }

        _nextDecisionTime = time + DECISION_THROTTLE;

        if (!TacticsOn || _cooldownUntil > time)
        {
            reason = "disabledOrCooldown";
            return false;
        }

        if (!Bot.Squad.BotInGroup || Bot.Squad.Members == null || Bot.Squad.Members.Count <= 1)
        {
            reason = "solo";
            return false;
        }

        if (Bot.DoorTactic.Active)
        {
            reason = "doorTacticActive";
            return false;
        }

        if (enemy == null || enemy.IsVisible)
        {
            reason = "visibleOrUnderFire";
            return false;
        }

        Vector3? known = enemy.KnownPlaces.LastKnownPosition;
        if (!WithinContactRange(Bot, enemy, known, out reason))
        {
            return false;
        }

        reason = "noSquadBehaviour";
        if (Settings.Maneuver && !EntrySearchPaused && TryManeuver(enemy, known.Value, out reason))
        {
            return true;
        }

        if (!BotOwner.Memory.IsUnderFire && Settings.Crossfire && TryStartCrossfire(enemy, known.Value, out reason))
        {
            return true;
        }

        return false;
    }

    private static readonly List<(Vector3 point, float until)> _claimedPoints = new();
    private static readonly List<Vector3> _candidates = new();
    private static readonly float[] _ringScales = { 1f, 0.7f, 0.45f };
    private static readonly float[] _sidesteps = { 3f, 6f, 9f, 12f };

    private bool TryStartCrossfire(Enemy enemy, Vector3 known, out string reason)
    {
        reason = string.Empty;
        BotComponent engaging = null;
        foreach (var member in Bot.Squad.Members.Values)
        {
            if (member == null || ReferenceEquals(member, Bot) || !member.BotActive || member.IsDead)
            {
                continue;
            }

            Enemy theirs = member.GoalEnemy;
            if (theirs != null && theirs.EnemyProfileId == enemy.EnemyProfileId && theirs.IsVisible)
            {
                engaging = member;
                break;
            }
        }

        if (engaging == null)
        {
            reason = "noTeammateEngaging";
            return false;
        }

        Vector3 enemyPos = engaging.GoalEnemy.EnemyPosition;
        // In the donor tests, 17 of the crossfire attempts in one Factory raid found no spot (noLineOfSight) - the ring of points
        // 10-40m around the enemy lands behind walls indoors. Indoors: first hold the room's OTHER entrance (one mate fights
        // at the front door, this one blocks the back), then short-range angles incl. crouch height and "one step out" spots.
        bool indoor =
            Bot.Player.Environment == EnvironmentType.Indoor
            || engaging.Player.Environment == EnvironmentType.Indoor
            || engaging.GoalEnemy.EnemyPlayer?.Environment == EnvironmentType.Indoor;
        if (indoor && Settings.CrossfireBackDoor)
        {
            if (FindOtherEntrance(enemyPos, engaging, out Vector3 hold, out Vector3 doorway))
            {
                Start(EMode.Crossfire, enemy, hold, doorway + Vector3.up * 1.2f, engaging);
                _session.BackDoor = true;
                _session.Doorway = doorway;
                _session.HoldSpot = hold;
                reason = "crossfireBackDoor";
                return true;
            }

            if (EntrySearchPaused)
            {
                _nextDecisionTime = Time.time;
                reason = "searchingEntrances";
                return false;
            }
        }

        if (!FindAnglePoint(enemy, enemyPos, engaging.Position, out Vector3 point, out string why, indoor, out float pose))
        {
            reason = $"noCrossfirePoint({why})";
            return false;
        }

        Start(EMode.Crossfire, enemy, point, enemyPos + Vector3.up * 1.3f, engaging);
        _session.HoldPose = pose;
        reason = "crossfire";
        return true;
    }

    /// <summary>
    /// A reachable spot at roughly our current range from the enemy, rotated away from the reference
    /// position (the engaging teammate, or ourselves for a trade), clear line of sight to the enemy,
    /// and not bunched up with any teammate or another bot's chosen spot.
    /// </summary>
    internal bool FindLossWatchPosition(Enemy enemy, Vector3 lastContact, out Vector3 position)
    {
        return FindAnglePoint(enemy, lastContact, Bot.Position, out position, out _, false, out _);
    }

    private bool FindAnglePoint(
        Enemy enemy,
        Vector3 enemyPos,
        Vector3 reference,
        out Vector3 result,
        out string why,
        bool indoor,
        out float pose
    )
    {
        result = default;
        why = "none";
        pose = 0.8f;
        float bestPose = 0.8f;
        Vector3 fromEnemy = Flat(reference - enemyPos);
        if (fromEnemy.sqrMagnitude < 1f)
        {
            fromEnemy = Flat(Bot.Position - enemyPos);
        }

        float range = Mathf.Clamp(Flat(Bot.Position - enemyPos).magnitude, 10f, 40f);
        float baseAngle = Mathf.Atan2(fromEnemy.z, fromEnemy.x) * Mathf.Rad2Deg;
        float minAngle = indoor ? Mathf.Min(Settings.CrossfireMinAngle, Settings.CrossfireIndoorMinAngle) : Settings.CrossfireMinAngle;
        float bestPath = float.MaxValue;
        int tested = 0;
        int noLos = 0;
        int tooClose = 0;
        CleanClaims();

        // Candidates: (1) rotated around the enemy at three ranges, (2) sidesteps from where we stand.
        // A single ring at our own range mostly landed inside buildings/walls in the first test (Customs dorms).
        _candidates.Clear();
        foreach (float radius in RingRadii(range, indoor))
        {
            for (float offset = minAngle; offset <= 120f; offset += 15f)
            {
                for (int sign = -1; sign <= 1; sign += 2)
                {
                    float angle = (baseAngle + offset * sign) * Mathf.Deg2Rad;
                    _candidates.Add(enemyPos + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * radius);
                }
            }
        }

        Vector3 toEnemyFromBot = Flat(enemyPos - Bot.Position);
        if (toEnemyFromBot.sqrMagnitude > 1f)
        {
            Vector3 lateral = Vector3.Cross(Vector3.up, toEnemyFromBot.normalized);
            foreach (float step in _sidesteps)
            {
                _candidates.Add(Bot.Position + lateral * step);
                _candidates.Add(Bot.Position - lateral * step);
            }
        }

        Vector3 refDir = fromEnemy.normalized;
        // Spread the native queries across decisions. Never scan an entire ring in one frame.
        int count = System.Math.Min(8, _candidates.Count);
        for (int i = 0; i < count; ++i)
        {
            Vector3 raw = _candidates[_candidateIndex++ % _candidates.Count];
            if (!SampleNav(raw, out Vector3 point))
            {
                continue;
            }

            Vector3 candDir = Flat(point - enemyPos);
            if (candDir.magnitude < 5f || Vector3.Angle(candDir, refDir) < minAngle)
            {
                continue;
            }

            tested++;
            if (TooCloseToTeammates(point))
            {
                tooClose++;
                continue;
            }

            if (!SightFrom(point, enemyPos, out float candPose))
            {
                noLos++;
                continue;
            }

            if (!Bot.Mover.CanGoToPoint(point, out NavMeshPath path, true))
            {
                continue;
            }

            float length = PathLength(path);
            if (length > MAX_PATH_LENGTH || length >= bestPath)
            {
                continue;
            }

            bestPath = length;
            result = point;
            bestPose = candPose;
        }

        if (bestPath < float.MaxValue)
        {
            pose = bestPose;
            _claimedPoints.Add((result, Time.time + CROSSFIRE_HOLD_MAX));
            return true;
        }

        why =
            tested == 0 ? "noNavmesh"
            : tooClose == tested ? "bunched"
            : noLos > 0 ? "noLineOfSight"
            : "noPath";
        return false;
    }

    private static IEnumerable<float> RingRadii(float range, bool indoor)
    {
        if (indoor)
        {
            yield return 4f;
            yield return 6f;
            yield return 8f;
            yield return Mathf.Clamp(range * 0.7f, 8f, 14f);
            yield break;
        }

        foreach (float scale in _ringScales)
        {
            yield return Mathf.Max(range * scale, 8f);
        }
    }

    /// <summary>
    /// Can the enemy be engaged from here: standing (pose 1), crouched (0.55), or by stepping 1m out sideways from the
    /// spot (hold behind the corner, pose 0.8). Enemy chest height.
    /// </summary>
    private static bool SightFrom(Vector3 point, Vector3 enemyPos, out float pose)
    {
        int mask = LayersMaskController.HighPolyWithTerrainMask;
        Vector3 target = enemyPos + Vector3.up * 1.3f;
        pose = 1f;
        if (!Physics.Linecast(point + Vector3.up * 1.5f, target, mask))
        {
            return true;
        }

        pose = 0.55f;
        if (!Physics.Linecast(point + Vector3.up * 0.95f, target, mask))
        {
            return true;
        }

        Vector3 toEnemy = Flat(enemyPos - point);
        if (toEnemy.sqrMagnitude > 0.01f)
        {
            Vector3 lateral = Vector3.Cross(Vector3.up, toEnemy.normalized);
            for (int sign = -1; sign <= 1; sign += 2)
            {
                Vector3 step = point + lateral * sign;
                if (
                    NavMesh.SamplePosition(step, out NavMeshHit hit, 0.4f, -1)
                    && !Physics.Linecast(hit.position + Vector3.up * 1.5f, target, mask)
                )
                {
                    pose = 0.8f;
                    return true;
                }
            }
        }

        return false;
    }

    private DoorDataStruct _selectedDoor;
    private Doorway _selectedFrame;
    private SquadPlay.SiegeExit _selectedOpening;
    private float _nextOpeningSearch;
    private NavMeshPath _primaryPath;
    private float _entryPausedUntil;
    private int _entrySkip;
    private int _entrySeen;
    private int _entryPaths;

    private bool EntrySearchPaused
    {
        get { return Time.time < _entryPausedUntil; }
    }

    private static System.Numerics.Vector3 Point(Vector3 p)
    {
        return new(p.x, p.y, p.z);
    }

    private static Vector3 Position(System.Numerics.Vector3 p)
    {
        return new(p.X, p.Y, p.Z);
    }

    private bool FindOtherEntrance(Vector3 enemyPos, BotComponent mate, out Vector3 hold, out Vector3 doorway)
    {
        hold = doorway = default;
        var doors = Bot.DoorOpener.NearbyDoors(Bot.Position, MAX_PATH_LENGTH);
        CleanClaims();
        bool resuming = EntrySearchPaused;
        _entryPausedUntil = 0f;
        _entrySkip = resuming ? _entrySkip + _entryPaths : 0;
        _entrySeen = _entryPaths = 0;
        var primary = _primaryPath ??= new NavMeshPath();
        if (!NavMesh.CalculatePath(mate.Position, enemyPos, NavMesh.AllAreas, primary) || primary.status != NavMeshPathStatus.PathComplete)
        {
            return false;
        }

        var corners = System.Array.ConvertAll(primary.corners, Point);
        if (corners.Length < 2 || corners.Length > 64)
        {
            return false;
        }

        bool knownEntry = false;
        // The teammate's approach can start in a different EFT door voxel.
        foreach (var door in mate.DoorOpener.NearbyDoors(mate.Position, MAX_PATH_LENGTH))
        {
            if (DoorOpener.TryDoorway(door.Link, out var frame) && !float.IsInfinity(frame.RouteDistance(corners, MAX_PATH_LENGTH)))
            {
                knownEntry = true;
                break;
            }
        }

        bool CanHoldDoor(out Vector3 position, out Vector3 center)
        {
            center = position = default;
            foreach (var data in doors)
            {
                if (
                    data.Door == null
                    || data.Door.DoorState is not (EDoorState.Open or EDoorState.Shut)
                    || !data.Door.Operatable
                    || !DoorOpener.TryDoorway(data.Link, out var frame)
                    || !TryWatchEntry(frame, corners, enemyPos, out position, out center)
                )
                {
                    if (EntrySearchPaused)
                    {
                        return false;
                    }

                    continue;
                }

                _selectedDoor = data;
                _selectedOpening = null;
                return true;
            }

            return false;
        }

        if (knownEntry && CanHoldDoor(out hold, out doorway))
        {
            return true;
        }

        if (EntrySearchPaused)
        {
            return false;
        }

        // A mapped, walkable opening can be the second entrance even if no door leaf exists.
        if (!resuming && Time.time < _nextOpeningSearch)
        {
            return false;
        }

        _nextOpeningSearch = Time.time + 3f;
        var handler = GameWorldComponent.Instance?.Doors;
        var building = handler?.TacticalRooms.Find(enemyPos + Vector3.up, handler.ResolveController(), out _, out _);
        if (building == null)
        {
            return false;
        }

        if (!knownEntry)
        {
            foreach (var exit in building.Exits)
            {
                if (exit.TryOpeningFrame(out var entry) && !float.IsInfinity(entry.RouteDistance(corners, MAX_PATH_LENGTH)))
                {
                    knownEntry = true;
                    break;
                }
            }

            if (knownEntry && CanHoldDoor(out hold, out doorway))
            {
                return true;
            }
        }

        if (!knownEntry)
        {
            return false;
        }

        foreach (var exit in building.Exits)
        {
            if (EntrySearchPaused)
            {
                return false;
            }

            if (exit.TryOpeningFrame(out var frame) && TryWatchEntry(frame, corners, enemyPos, out hold, out doorway))
            {
                _selectedDoor = default;
                _selectedOpening = exit;
                return true;
            }
        }

        return false;
    }

    private bool TryWatchEntry(Doorway frame, System.Numerics.Vector3[] primary, Vector3 enemy, out Vector3 hold, out Vector3 doorway)
    {
        hold = default;
        doorway = Position(frame.Center);
        if (!SquadEntrance.TryWatchPoint(frame, primary, Point(enemy), out var watch))
        {
            return false;
        }

        if (_entrySeen++ < _entrySkip)
        {
            return false;
        }

        // Each entrance costs a full path, so the search continues on the next frame
        if (_entryPaths == ENTRY_PATHS_PER_FRAME)
        {
            _entryPausedUntil = Time.time + ENTRY_RESUME_WINDOW;
            return false;
        }

        _entryPaths++;
        if (
            !NavMesh.SamplePosition(Position(watch), out var near, .65f, NavMesh.AllAreas)
            || TooCloseToTeammates(near.position)
            || !Bot.Mover.CanGoToPoint(near.position, out var path, true)
            || path.status != NavMeshPathStatus.PathComplete
            || PathLength(path) > MAX_PATH_LENGTH
            || !float.IsInfinity(frame.RouteDistance(System.Array.ConvertAll(path.corners, Point), MAX_PATH_LENGTH))
        )
        {
            return false;
        }

        hold = near.position;
        _selectedFrame = frame;
        _claimedPoints.Add((hold, Time.time + CROSSFIRE_HOLD_MAX));
        return true;
    }

    private bool EntryUsable(bool mustBeOpen)
    {
        return _selectedOpening != null
            ? _selectedOpening.TryOpeningFrame(out _)
            : _selectedDoor.Door != null
                && (_selectedDoor.Door.DoorState == EDoorState.Open || !mustBeOpen && _selectedDoor.Door.DoorState == EDoorState.Shut);
    }

    /// <summary>
    /// The back door was held for the hold time and the enemy never came out: push in through it (pincer with the mate at
    /// the front) - GigaChad/Chad/Wreckless always, Normal 60%, others once hold 15s longer, then leave. Only while the
    /// enemy is still believed inside (known within 12m of the doorway, info under 15s old). Returns false when the
    /// session ended.
    /// </summary>
    private bool BackDoorTimeUp(Session s, float time)
    {
        Vector3? known = s.Enemy.KnownPlaces.LastKnownPosition;
        bool stillInside =
            known != null
            && s.Enemy.TimeSinceLastKnownUpdated < 15f
            && Mathf.Abs(known.Value.y - s.Doorway.y) <= 1.5f
            && Flat(known.Value - s.Doorway).magnitude < 12f;
        if (!stillInside)
        {
            End("backDoorHoldTimeout(enemyNotThereAnymore)");
            return false;
        }

        Settings.EntryChance.TryGetValue(Bot.Info.Personality, out double chance);
        if (
            Settings.CrossfireBackDoorPush
            && Random.value * 100f < chance
            && Bot.Memory.Health.HealthStatus != ETagStatus.BadlyInjured
            && Bot.Memory.Health.HealthStatus != ETagStatus.Dying
            && SAIN.SAINComponent.Classes.WeaponFunction.SAINBotSuppressClass.CalcAmmoRatio(BotOwner, out _) >= 0.5f
        )
        {
            // 2.5m through the doorway, toward where he was last known, then SAIN's own fight takes over when he shows.
            Vector3 inward = Flat(s.Doorway - s.HoldSpot);
            Vector3 raw = s.Doorway + (inward.sqrMagnitude > 0.01f ? inward.normalized : Flat(known.Value - s.Doorway).normalized) * 2.5f;
            if (
                EntryUsable(false)
                && NavMesh.SamplePosition(raw, out var hit, .6f, NavMesh.AllAreas)
                && Bot.Mover.CanGoToPoint(hit.position, out var through, true)
                && through.status == NavMeshPathStatus.PathComplete
                && !float.IsInfinity(_selectedFrame.RouteDistance(System.Array.ConvertAll(through.corners, Point), 8))
            )
            {
                if (s.Route != null)
                {
                    Bot.Mover.CancelTacticalRoute(s.Route);
                }

                s.Route = null;
                s.Pushing = true;
                s.Target = hit.position;
                s.Look = known.Value + Vector3.up * 1.3f;
                s.Arrived = false;
                s.StartTime = time;
                s.NextMoveOrder = 0f;
                return true;
            }
        }

        // Hold on only with a fresh sign he's really in there (heard / seen in the last 8s) - otherwise it's just camping a
        // door (user: "bots camping for no reason"; it also keeps the Combat layer on and ORBIT waiting).
        if (!s.Extended && s.Enemy.TimeSinceLastKnownUpdated < 8f)
        {
            s.Extended = true;
            s.ArriveTime = time - Settings.CrossfireBackDoorHoldTime + 15f;
            return true;
        }

        End("backDoorHoldTimeout");
        return false;
    }

    private bool TooCloseToTeammates(Vector3 point)
    {
        // zzap stage 2: against a grenade-heavy player keep more room between squadmates.
        float min = Settings.MinSpacing;
        foreach (var member in Bot.Squad.Members.Values)
        {
            if (member == null || ReferenceEquals(member, Bot) || !member.BotActive || member.IsDead)
            {
                continue;
            }

            if (Flat(member.Position - point).magnitude < min)
            {
                return true;
            }
        }

        foreach (var claim in _claimedPoints)
        {
            if (Flat(claim.point - point).magnitude < min)
            {
                return true;
            }
        }

        return false;
    }

    private static void CleanClaims()
    {
        _claimedPoints.RemoveAll(x => x.until < Time.time);
    }

    // ---------------------------------------------------------------- execution

    private void Start(EMode mode, Enemy enemy, Vector3 target, Vector3 look, BotComponent mate)
    {
        _session = new Session
        {
            Mode = mode,
            EnemyId = enemy.EnemyProfileId,
            Enemy = enemy,
            Target = target,
            Look = look,
            Mate = mate,
            StartTime = Time.time,
        };
    }

    public void Tick()
    {
        Session s = _session;
        if (s == null)
        {
            return;
        }

        float time = Time.time;
        float elapsed = time - s.StartTime;
        if (!s.Executed)
        {
            s.Executed = true;
            if (GameWorldComponent.Instance?.TacticalJournal is { Recording: true } journal)
            {
                journal.Record(Bot, "squad-approach", "executing", s.BackDoor ? "SecondaryEntrance" : s.Mode.ToString(), 0, s.EnemyId);
            }
        }

        if (s.BackDoor && (s.Mate == null || s.Mate.IsDead || s.Mate.GoalEnemy?.EnemyProfileId != s.EnemyId))
        {
            End("partnerLost");
            return;
        }

        // The base of fire and the rear guard hold their ground under fire (they are the ones drawing it); everyone else
        // drops the squad behaviour and fights.
        if (BotOwner.Memory.IsUnderFire && s.Mode != EMode.ManeuverFire && s.Mode != EMode.ManeuverRear)
        {
            End("underFire");
            return;
        }

        if (IsManeuver(s.Mode) && !TickManeuver(s, time))
        {
            return;
        }

        switch (s.Mode)
        {
            case EMode.Crossfire:
                if (s.BackDoor)
                {
                    if (s.Pushing && (_selectedOpening != null ? !_selectedOpening.TryOpeningFrame(out _) : _selectedDoor.Door == null))
                    {
                        End("passageLost");
                        return;
                    }

                    if (
                        s.Pushing
                        && !s.EntryRouteObserved
                        && s.Route != null
                        && ReferenceEquals(Bot.Mover.ActivePath?.NavMeshPath, s.Route)
                    )
                    {
                        s.EntryRouteObserved = true;
                        GameWorldComponent.Instance?.TacticalJournal.Record(
                            Bot,
                            "squad-approach",
                            "route-active",
                            "SecondaryEntrance",
                            elapsed,
                            s.EnemyId
                        );
                    }

                    if (
                        s.Pushing
                        && EntryUsable(true)
                        && _selectedFrame.Crossed(Point(Bot.Position), (int)Mathf.Sign(_selectedFrame.Side(Point(s.HoldSpot))))
                    )
                    {
                        s.Crossed = true;
                    }

                    if (s.Pushing && s.Arrived)
                    {
                        End(s.Crossed ? "backDoorPushedIn" : "passageNotCrossed");
                        return;
                    }

                    if (!s.Pushing && s.Arrived && time - s.ArriveTime > Settings.CrossfireBackDoorHoldTime && !BackDoorTimeUp(s, time))
                    {
                        return;
                    }
                }
                else if (s.Arrived && time - s.ArriveTime > CROSSFIRE_HOLD_MAX)
                {
                    End("holdTimeout");
                    return;
                }

                if (s.Enemy.TimeSinceLastKnownUpdated > 25f)
                {
                    End("enemyInfoStale");
                    return;
                }

                break;
        }

        if (!s.Arrived)
        {
            float remaining = Vector3.Distance(s.Target, Bot.Position);
            if (remaining < ARRIVE_DIST)
            {
                s.Arrived = true;
                s.ArriveTime = time;
                if (GameWorldComponent.Instance?.TacticalJournal is { Recording: true } journal)
                {
                    journal.Record(Bot, "squad-approach", "in-position", s.Mode.ToString(), elapsed, s.EnemyId);
                }
            }
            else if (s.Progress.Expired(elapsed, remaining, !s.BackDoor && s.Enemy.TimeSinceLastKnownUpdated <= 20f))
            {
                End("moveTimeout");
                return;
            }
            else if (s.NextMoveOrder < time)
            {
                s.NextMoveOrder = time + 0.75f;
                OrderSquadMove(s);
            }

            return;
        }

        if (!HoldPeek(s) && s.Route != null)
        {
            Bot.Mover.CancelTacticalRoute(s.Route);
            s.Route = null;
        }

        Bot.Mover.SetTargetPose(_peek != null && ReferenceEquals(_peekSession, s) && _peek.StandToSee ? 1f : s.HoldPose);
    }

    // zzap: holding a squad angle with the wall between the gun and the angle -> step to the first spot where it's in view.
    private void OrderSquadMove(Session s)
    {
        if (s.Route != null)
        {
            var owned = Bot.Mover.FindTacticalRoute(s.Route);
            if (owned == null)
            {
                End("routeInterrupted");
            }
            else if (s.Pushing)
            {
                owned.RequestStartSprint(ESprintUrgency.High, "secondary entrance");
            }

            return;
        }

        if (!Bot.Mover.CanGoToPoint(s.Target, out var path, true))
        {
            End("noPath");
            return;
        }

        bool accepted = s.Pushing
            ? Bot.Mover.RunToPointByWay(path, true, ARRIVE_DIST * .7f, ESprintUrgency.High, false)
            : Bot.Mover.WalkToPointByWay(path, true, ARRIVE_DIST * .7f, false);
        if (!accepted)
        {
            End("moveRefused");
        }
        else
        {
            s.Route = path;
        }
    }

    private SAIN.SAINComponent.Classes.Mover.PeekSpot _peek;
    private Session _peekSession;

    private bool HoldPeek(Session s)
    {
        var cc = GlobalSettingsClass.Instance?.General?.DoorTactics;
        if (cc == null || !cc.HoldStepToOpenAngle)
        {
            return false;
        }

        _peek ??= new SAIN.SAINComponent.Classes.Mover.PeekSpot(Bot);
        if (!ReferenceEquals(_peekSession, s))
        {
            _peekSession = s;
            _peek.Reset();
        }

        return _peek.Tick(s.Look, s.Look, cc.HoldStepToOpenAngleMax, 1.5f);
    }

    public void OnActionStopped()
    {
        if (_session == null)
        {
            return;
        }

        ECombatDecision next = Bot.Decision.CurrentCombatDecision;
        if (next == ECombatDecision.SquadTactic)
        {
            // SAINLayer restarts the current action whenever ANY decision changes (self action like reload,
            // squad decision, enemy). The combat decision is still ours, so the new action keeps this session.
            return;
        }

        var enemy = Bot.GoalEnemy;
        var reason = SquadApproachEnd.ForContact(TacticsOn, _session.EnemyId, enemy?.EnemyProfileId, enemy?.IsVisible == true);
        End(reason ?? $"interrupted({next})");
    }

    public void End(string result)
    {
        Session s = _session;
        if (s == null)
        {
            return;
        }

        _session = null;
        _peekSession = null;
        _peek?.Reset();
        if (s.Route != null)
        {
            Bot.Mover.CancelTacticalRoute(s.Route);
        }

        GameWorldComponent.Instance?.TacticalJournal.Record(Bot, "squad-approach", "finished", result, Time.time - s.StartTime, s.EnemyId);
        _cooldownUntil = Time.time + COOLDOWN_AFTER_END;
        Bot.Mover.SetTargetMoveSpeed(1f);
        Bot.Mover.SetTargetPose(1f);
        if (s.Mode == EMode.ManeuverFlank)
        {
            OnFlankerEnded(result);
        }
    }

    public override void Dispose()
    {
        End("disposed");
        base.Dispose();
    }

    // ---------------------------------------------------------------- squad maneuver (suppress + flank)
    // The donor squad plan ( "while fighting, split the squad - one suppresses, one flanks"): SAIN's own squad layer only
    // acts after the enemy has been out of sight for 10 s, and the zzap squad behaviours above are each bot on its own. Here
    // the squad shares one plan per enemy: 2+ members within 35 m on the same hidden enemy 15-80 m away -> the most
    // aggressive healthy member with ammo flanks to an angle 35 deg+ off, the rest hold and suppress his last known spot,
    // with 3+ the one farthest back watches the rear. Suppressors hold fire while the flanker is near their line. The plan
    // lives on its own (a member's session can end and restart without ending it), lasts 25 s at most, and the squad waits
    // 25 s before another one on that enemy. Plans are keyed by squad id, cleared at raid end (ClearStatic).
    private sealed class ManeuverPlan
    {
        public string Key;
        public string EnemyId;
        public BotComponent Rear;
        public object Group;
        public readonly HashSet<BotComponent> Suppressors = new();

        public bool Includes(BotComponent bot)
        {
            return bot != null
                && ReferenceEquals(bot.BotOwner.BotsGroup, Group)
                && bot.Squad.Members.TryGetValue(bot.ProfileId, out var current)
                && ReferenceEquals(current, bot)
                && (ReferenceEquals(bot, Flanker) || ReferenceEquals(bot, Rear) || Suppressors.Contains(bot));
        }

        public float StartTime;
        public float Until;
        public bool FlankerArrived;
        public float ConvergeUntil;
        public bool Done;
        public string DoneWhy;
        public BotComponent Flanker;
        public bool FlankerStarted;
    }

    private const float MANEUVER_TIME = 25f;
    private const float MANEUVER_CONVERGE = 5f;
    private const float MANEUVER_SQUAD_RADIUS = 35f;

    private static readonly Dictionary<string, ManeuverPlan> _plans = new();
    private static readonly Dictionary<string, float> _planCooldown = new();
    private static readonly Dictionary<string, (bool ok, float until)> _planRoll = new();
    private static readonly List<BotComponent> _maneuverMembers = new();

    /// <summary>Raid end: shared squad state (plans, cover claims, claimed angle points) must not carry into the next raid.</summary>
    public static void ClearStatic()
    {
        _plans.Clear();
        _planCooldown.Clear();
        _planRoll.Clear();
        _maneuverMembers.Clear();
        _claimedPoints.Clear();
    }

    private static bool IsManeuver(EMode mode)
    {
        return mode == EMode.ManeuverFire || mode == EMode.ManeuverFlank || mode == EMode.ManeuverRear;
    }

    private string SquadKey
    {
        get { return Bot.Squad.SquadInfo?.Id; }
    }

    private static bool WithinContactRange(BotComponent member, Enemy enemy, Vector3? known, out string reason)
    {
        if (known == null || enemy.TimeSinceLastKnownUpdated > 20f)
        {
            reason = "enemyInfoStale";
            return false;
        }

        float max = Settings.MaxEnemyDistance;
        reason = Flat(known.Value - member.Position).sqrMagnitude <= max * max ? null : "enemyTooFar";
        return reason == null;
    }

    private bool TryManeuver(Enemy enemy, Vector3 known, out string reason)
    {
        reason = string.Empty;
        string squad = SquadKey;
        if (string.IsNullOrEmpty(squad))
        {
            return false;
        }

        float time = Time.time;
        if (_plans.TryGetValue(squad, out ManeuverPlan plan) && (plan.Done || time > plan.Until))
        {
            FinishPlan(plan);
            plan = null;
        }

        if (plan == null && !AssessManeuver(enemy, known, squad, out plan, out reason))
        {
            return false;
        }

        if (Bot.Decision.CurrentSelfDecision != ESelfActionType.None || plan.EnemyId != enemy.EnemyProfileId)
        {
            reason = "maneuverOnOtherEnemy";
            return false;
        }

        if (!plan.Includes(Bot))
        {
            reason = "maneuverNoRole";
            return false;
        }

        if (ReferenceEquals(Bot, plan.Flanker))
        {
            return StartFlank(plan, enemy, known, out reason);
        }

        if (plan.FlankerArrived)
        {
            reason = "maneuverConverging";
            return false;
        }

        if (ReferenceEquals(Bot, plan.Rear))
        {
            Vector3 away = Flat(Bot.Position - known);
            Vector3 look =
                Bot.Position + (away.sqrMagnitude > 0.01f ? away.normalized : -Bot.Transform.LookDirection) * 10f + Vector3.up * 1.3f;
            Start(EMode.ManeuverRear, enemy, Bot.Position, look, null);
            _session.Arrived = true;
            _session.ArriveTime = time;
            reason = "maneuverRear";
            return true;
        }

        if (plan.Suppressors.Contains(Bot))
        {
            Start(EMode.ManeuverFire, enemy, Bot.Position, known + Vector3.up * 1.3f, plan.Flanker);
            _session.Arrived = true;
            _session.ArriveTime = time;
            reason = "maneuverFire";
            return true;
        }

        reason = "maneuverNoRole";
        return false;
    }

    private bool AssessManeuver(Enemy enemy, Vector3 known, string squad, out ManeuverPlan plan, out string reason)
    {
        plan = null;
        float time = Time.time;
        string key = squad + ":" + enemy.EnemyProfileId;
        if (_planCooldown.TryGetValue(key, out float cd) && time < cd)
        {
            reason = "maneuverCooldown";
            return false;
        }

        float dist = Flat(known - Bot.Position).magnitude;
        if (dist < 15f || dist > 80f || enemy.TimeSinceLastKnownUpdated > 10f)
        {
            reason = "maneuverRange";
            return false;
        }

        if (
            BotOwner.Memory.IsUnderFire
            || Bot.Decision.CurrentSelfDecision != ESelfActionType.None
            || Bot.Squad.SquadInfo.ObservedAssault.HasRole(Bot, enemy)
            || Bot.DoorTactic.Active
        )
        {
            reason = "maneuverStormOrDoor";
            return false;
        }

        // members close by on the same enemy (profile id - kb 2.46), nobody seeing him right now (that's crossfire's job)
        _maneuverMembers.Clear();
        foreach (var member in Bot.Squad.Members.Values)
        {
            if (
                member == null
                || !member.BotActive
                || member.IsDead
                || !ReferenceEquals(member.BotOwner.BotsGroup, BotOwner.BotsGroup)
                || !TacticalRoleScope.Supports(member)
                || !TacticalIntegration.Allows(member)
                || (member.Position - Bot.Position).sqrMagnitude > MANEUVER_SQUAD_RADIUS * MANEUVER_SQUAD_RADIUS
            )
            {
                continue;
            }

            Enemy theirs = member.GoalEnemy;
            if (theirs == null || theirs.EnemyProfileId != enemy.EnemyProfileId || member.DoorTactic.Active)
            {
                continue;
            }

            if (theirs.IsVisible)
            {
                reason = "maneuverSomeoneSees";
                return false;
            }

            // A nearby teammate can still be outside their own contact range.
            // Check what they know, not the leader's evidence or the actual target position.
            var tactics = member.SquadCombat;
            if (
                tactics == null
                || !WithinContactRange(member, theirs, theirs.KnownPlaces.LastKnownPosition, out _)
                || member.Suppression.CurrentState is ESuppressionState.Heavy or ESuppressionState.Extreme
                || !SquadRoleAvailability.CanJoinManeuver(
                    tactics.Active,
                    tactics._cooldownUntil,
                    time,
                    member.Decision.CurrentSelfDecision != ESelfActionType.None || member.Decision.SelfActionDecisions.WantsFirstAid
                )
            )
            {
                continue;
            }

            _maneuverMembers.Add(member);
        }

        if (_maneuverMembers.Count < 2)
        {
            reason = "maneuverTooFew";
            return false;
        }

        if (!_planRoll.TryGetValue(key, out var roll) || time > roll.until)
        {
            roll = (Random.value * 100f < Settings.ManeuverChance, time + 30f);
            _planRoll[key] = roll;
        }

        if (!roll.ok)
        {
            reason = "maneuverRollFailed";
            return false;
        }

        // flanker: most aggressive personality first, then health, then ammo; Timmy / Rat / Coward / Turtle never flank
        BotComponent flanker = null;
        float best = float.MinValue;
        foreach (var m in _maneuverMembers)
        {
            float score = FlankScore(m);
            if (score > best || (score == best && string.CompareOrdinal(m.ProfileId, flanker?.ProfileId) < 0))
            {
                best = score;
                flanker = m;
            }
        }

        if (flanker == null || best < 0f)
        {
            _planCooldown[key] = time + 10f;
            reason = "maneuverNoFlanker";
            return false;
        }

        plan = new ManeuverPlan
        {
            Key = key,
            EnemyId = enemy.EnemyProfileId,
            Group = BotOwner.BotsGroup,
            Flanker = flanker,
            StartTime = time,
            Until = time + MANEUVER_TIME,
        };
        BotComponent rear = null;
        if (_maneuverMembers.Count >= 3)
        {
            float far = -1f;
            foreach (var m in _maneuverMembers)
            {
                if (ReferenceEquals(m, flanker))
                {
                    continue;
                }

                float d = Flat(m.Position - known).sqrMagnitude;
                if (d > far || (d == far && string.CompareOrdinal(m.ProfileId, rear?.ProfileId) < 0))
                {
                    far = d;
                    rear = m;
                }
            }
        }

        foreach (var m in _maneuverMembers)
        {
            if (ReferenceEquals(m, flanker) || ReferenceEquals(m, rear))
            {
                continue;
            }

            if (SAIN.SAINComponent.Classes.WeaponFunction.SAINBotSuppressClass.CalcAmmoRatio(m.BotOwner, out _) >= 0.33f)
            {
                plan.Suppressors.Add(m);
            }
        }

        if (
            plan.Suppressors.Count == 0
            && rear != null
            && SAIN.SAINComponent.Classes.WeaponFunction.SAINBotSuppressClass.CalcAmmoRatio(rear.BotOwner, out _) >= 0.33f
        )
        {
            plan.Suppressors.Add(rear);
            rear = null;
        }

        if (plan.Suppressors.Count == 0)
        {
            _planCooldown[key] = time + 10f;
            reason = "maneuverNoSuppressor";
            plan = null;
            return false;
        }

        plan.Rear = rear;
        _plans[squad] = plan;
        if (GameWorldComponent.Instance?.TacticalJournal is { WritesActions: true } journal)
        {
            journal.Record(flanker, "squad-plan", "flanker-reserved", Bot.ProfileId, plan.Suppressors.Count, plan.EnemyId);
        }

        reason = "maneuverStart";
        return true;
    }

    private static float FlankScore(BotComponent m)
    {
        // The base of fire and the rear guard may hold under fire. A flanker would immediately abort.
        if (m.BotOwner.Memory.IsUnderFire)
        {
            return -10f;
        }

        float rank = m.Info.Personality switch
        {
            EPersonality.GigaChad or EPersonality.Chad or EPersonality.Wreckless => 2f,
            EPersonality.Normal => 1f,
            _ => -10f,
        };
        var health = m.Memory.Health.HealthStatus;
        if (health == ETagStatus.BadlyInjured || health == ETagStatus.Dying)
        {
            return -10f;
        }

        float ammo = SAIN.SAINComponent.Classes.WeaponFunction.SAINBotSuppressClass.CalcAmmoRatio(m.BotOwner, out _);
        if (ammo < 0.5f || m.Decision.CurrentSelfDecision != ESelfActionType.None || m.Decision.SelfActionDecisions.WantsFirstAid)
        {
            return -10f;
        }

        return rank + (health == ETagStatus.Healthy ? 0.5f : 0f) + ammo * 0.3f;
    }

    private bool StartFlank(ManeuverPlan plan, Enemy enemy, Vector3 known, out string reason)
    {
        // angle off the base of fire: reference = the suppressors' middle (else our own spot)
        Vector3 reference = Bot.Position;
        int n = 0;
        Vector3 sum = Vector3.zero;
        foreach (var member in Bot.Squad.Members.Values)
        {
            if (member != null && !member.IsDead && plan.Suppressors.Contains(member) && plan.Includes(member))
            {
                sum += member.Position;
                n++;
            }
        }

        if (n > 0)
        {
            reference = sum / n;
        }

        bool indoor = Bot.Player.Environment == EnvironmentType.Indoor;
        if (!FindAnglePoint(enemy, known, reference, out Vector3 point, out string why, indoor, out float pose))
        {
            plan.Done = true;
            plan.DoneWhy = $"noFlankPoint({why})";
            reason = plan.DoneWhy;
            return false;
        }

        Start(EMode.ManeuverFlank, enemy, point, known + Vector3.up * 1.3f, null);
        plan.FlankerStarted = true;
        _session.HoldPose = pose;
        reason = "maneuverFlank";
        return true;
    }

    /// <summary>Per-tick plan checks for a maneuver session. False = the session ended.</summary>
    private bool TickManeuver(Session s, float time)
    {
        string squad = SquadKey;
        if (squad == null || !_plans.TryGetValue(squad, out ManeuverPlan plan) || plan.EnemyId != s.EnemyId || !plan.Includes(Bot))
        {
            End("planGone");
            return false;
        }

        if (plan.Flanker == null || plan.Flanker.IsDead || !plan.Includes(plan.Flanker))
        {
            plan.Done = true;
            plan.DoneWhy = "flankerDown"; // the trade behaviour picks his killer up
        }

        // the flanker never took its role (busy with something else) -> nobody holds fire for nothing
        if (!plan.Done && !plan.FlankerStarted && time - plan.StartTime > 3f)
        {
            plan.Done = true;
            plan.DoneWhy = "flankerNoShow";
            if (GameWorldComponent.Instance?.TacticalJournal is { WritesActions: true } journal)
            {
                var member = plan.Flanker;
                var target = member.GoalEnemy;
                string block = target?.EnemyProfileId != plan.EnemyId ? "contact-changed"
                    : target.IsVisible ? "visible"
                    : !WithinContactRange(member, target, target.KnownPlaces.LastKnownPosition, out var unavailable) ? unavailable
                    : member.Decision.CurrentSelfDecision != ESelfActionType.None ? member.Decision.CurrentSelfDecision.ToString()
                    : member.Decision.CurrentCombatDecision.ToString();
                journal.Record(member, "squad-plan", "flanker-absent", block, time - plan.StartTime, plan.EnemyId);
            }
        }

        if (plan.FlankerArrived && time > plan.ConvergeUntil)
        {
            plan.Done = true;
            plan.DoneWhy ??= "converged";
        }

        if (plan.Done || time > plan.Until)
        {
            End(plan.Done ? $"plan({plan.DoneWhy})" : "planTimeout");
            return false;
        }

        if (s.Mode == EMode.ManeuverFlank && s.Arrived && !plan.FlankerArrived)
        {
            plan.FlankerArrived = true;
            plan.ConvergeUntil = time + MANEUVER_CONVERGE;
        }

        return true;
    }

    private void OnFlankerEnded(string result)
    {
        string squad = SquadKey;
        if (
            squad == null
            || !_plans.TryGetValue(squad, out ManeuverPlan plan)
            || !ReferenceEquals(plan.Flanker, Bot)
            || !plan.Includes(Bot)
            || plan.Done
        )
        {
            return;
        }

        if (result.StartsWith("enemySpotted") || plan.FlankerArrived)
        {
            // he sees him from the new angle (or got there): a few seconds for everyone to converge, then the plan ends
            if (!plan.FlankerArrived)
            {
                plan.FlankerArrived = true;
                plan.ConvergeUntil = Time.time + MANEUVER_CONVERGE;
            }

            return;
        }

        plan.Done = true;
        plan.DoneWhy = $"flanker:{result}";
    }

    private void FinishPlan(ManeuverPlan plan)
    {
        string squad = SquadKey;
        if (squad != null && _plans.TryGetValue(squad, out ManeuverPlan current) && ReferenceEquals(current, plan))
        {
            _plans.Remove(squad);
        }

        _planCooldown[plan.Key] = Time.time + Settings.ManeuverRetry;
    }

    /// <summary>
    /// For the base of fire: suppress now? Not while the flanker stands within 2 m of the line from this bot to the target
    /// (he's crossing it, or already near the enemy).
    /// </summary>
    public bool ManeuverMaySuppress(out Vector3 target)
    {
        target = default;
        Session s = _session;
        if (s == null || s.Mode != EMode.ManeuverFire || s.Enemy?.KnownPlaces?.LastKnownPosition is not Vector3 known)
        {
            return false;
        }

        target = known + Vector3.up * 1.3f;
        // the flanker is on his angle (or sees him): stop throwing rounds into that area
        string squad = SquadKey;
        if (squad != null && _plans.TryGetValue(squad, out ManeuverPlan plan) && plan.FlankerArrived)
        {
            return false;
        }

        BotComponent flanker = s.Mate;
        if (flanker == null || flanker.IsDead)
        {
            return true;
        }

        Vector3 a = Bot.Position;
        Vector3 b = known;
        Vector3 p = flanker.Position;
        Vector3 ab = Flat(b - a);
        float len2 = ab.sqrMagnitude;
        float t = len2 > 0.01f ? Mathf.Clamp01(Vector3.Dot(Flat(p - a), ab) / len2) : 0f;
        float dist = Flat(p - (a + ab * t)).magnitude;
        if (dist < 2f)
        {
            return false;
        }

        return true;
    }

    // ---------------------------------------------------------------- helpers

    private static Vector3 Flat(Vector3 v)
    {
        v.y = 0f;
        return v;
    }

    private static bool SampleNav(Vector3 point, out Vector3 result)
    {
        if (NavMesh.SamplePosition(point, out NavMeshHit hit, 2f, -1) && Mathf.Abs(hit.position.y - point.y) <= 1.5f)
        {
            result = hit.position;
            return true;
        }

        result = point;
        return false;
    }

    private static float PathLength(NavMeshPath path)
    {
        float length = 0f;
        var corners = path.corners;
        for (int i = 1; i < corners.Length; i++)
        {
            length += (corners[i] - corners[i - 1]).magnitude;
        }

        return length;
    }
}
