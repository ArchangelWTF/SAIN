using EFT.Ballistics;
using SAIN.Components;
using SAIN.SAINComponent.Classes.EnemyClasses;
using SAIN.SAINComponent.SubComponents.CoverFinder;
using UnityEngine;
using UnityEngine.AI;

namespace SAIN.SAINComponent.Classes;

public partial class SAINCoverClass
{
    private sealed class CoverEscape(BotComponent bot, CoverPoint point)
    {
        internal readonly Collider OriginCollider = point.Collider;
        internal readonly Vector3 CoverPosition = point.Position;
        internal readonly Vector3 Anchor = bot.Position;
        internal readonly Enemy Contact = bot.GoalEnemy!;
        internal int ArmedFrame = Time.frameCount;
        internal float Until = Time.time + 6f;
        internal bool Repeated;
        internal bool Running;
        internal bool ReplayMovement;
        internal int Candidate;
        internal NavMeshPath? FirstOpenRoute;
        internal Vector3 Destination;
        internal Vector3 Away;
        internal Vector3? KnownShooter;
        internal float Started;

        internal bool AtOrigin(CoverPoint p)
        {
            return ReferenceEquals(p.Collider, OriginCollider) && (p.Position - CoverPosition).sqrMagnitude < 1f;
        }

        internal bool Rejects(CoverPoint p)
        {
            return Repeated && AtOrigin(p);
        }

        internal bool IsOtherCover(CoverPoint? p)
        {
            return p != null && !AtOrigin(p) && !p.Spotted && !p.CoverData.IsBad;
        }
    }

    private CoverEscape _activeEscape;
    private static int _lastEscapeProbeFrame = -1;

    private CoverEscape? CurrentEscape(BotComponent b)
    {
        var e = _activeEscape;
        if (e == null)
        {
            return null;
        }
        if (
            ReferenceEquals(e.Contact, b.GoalEnemy)
            && Time.time <= e.Until
            && (e.Running || (b.Position - e.Anchor).sqrMagnitude <= 4f)
            && !e.IsOtherCover(b.Cover.CoverInUse)
            && !e.IsOtherCover(b.Cover.CoverPoint_MovingTo)
        )
        {
            return e;
        }
        _activeEscape = null;
        return null;
    }

    private void ObserveEscapeHit(BotComponent b, CoverPoint? held, DamageInfo hit)
    {
        var e = CurrentEscape(b);
        if (e != null)
        {
            if (!e.Running && Time.frameCount != e.ArmedFrame)
            {
                if (!e.Repeated)
                {
                    // The damage event identifies the shooter, but their actual transform
                    // is not evidence. Use SAIN's remembered position or the impact direction.
                    var shooter = hit.Player?.iPlayer?.ProfileId;
                    if (shooter != null && b.EnemyController.Enemies.TryGetValue(shooter, out var known))
                    {
                        e.KnownShooter = known.LastKnownPosition;
                    }
                    e.Away = e.KnownShooter.HasValue ? e.Anchor - e.KnownShooter.Value : hit.Direction;
                    e.Away.y = 0;
                    if (e.Away.sqrMagnitude < .001f)
                    {
                        e.Away = -b.Transform.LookDirection;
                        e.Away.y = 0;
                    }
                    e.Away = e.Away.sqrMagnitude > .001f ? e.Away.normalized : Vector3.forward;
                    e.Repeated = true;
                }
                e.Until = Time.time + 6f;
            }
        }
        else if (held?.Spotted == true)
        {
            var first = new CoverEscape(b, held);
            if (!first.IsOtherCover(b.Cover.CoverPoint_MovingTo))
            {
                _activeEscape = first;
            }
        }
    }

    private bool TryEscapeExposedCover(BotComponent b, CoverEscape e)
    {
        if (e.Running)
        {
            if (
                !e.ReplayMovement
                && b.Mover.ActivePath is { Moving: true } owned
                && (owned.Destination - e.Destination).sqrMagnitude < 1f
                && (b.Position - e.Anchor).sqrMagnitude >= .04f
            )
            {
                e.ReplayMovement = true;
                b.ReplayExecution("C16", "left cover");
            }
            // SAIN queues a new path behind the one it is cancelling. Give it
            // one handoff before testing ownership, never restart a lost path.
            if (
                (b.Position - e.Destination).sqrMagnitude > 1f
                && (
                    Time.time - e.Started < .35f
                    || b.Mover.ActivePath is { Moving: true } active && (active.Destination - e.Destination).sqrMagnitude < 1f
                )
            )
            {
                return true;
            }
            _activeEscape = null;
            return false;
        }
        if (_lastEscapeProbeFrame == Time.frameCount)
        {
            return false;
        }
        _lastEscapeProbeFrame = Time.frameCount;

        // Try a shorter step if the wider points are all unreachable.
        Vector3? threat = e.KnownShooter;
        Vector3 away = e.Away;
        Vector3 side = new(-away.z, 0, away.x);
        if ((b.GetInstanceID() & 1) != 0)
        {
            side = -side;
        }
        Vector3 offset = (e.Candidate % 3) switch
        {
            0 => side,
            1 => -side,
            _ => away,
        };
        float distance = e.Candidate < 3 ? 9f : 4f;
        e.Candidate++;
        NavMeshPath? route = null;
        if (
            b.Mover.CanGoToPoint(e.Anchor + offset * distance, out var candidate, true, 1f)
            && candidate.status == NavMeshPathStatus.PathComplete
        )
        {
            var corners = candidate.corners;
            if (corners.Length >= 2)
            {
                var end = corners[corners.Length - 1];
                if (
                    threat.HasValue
                    && Physics.Linecast(
                        end + Vector3.up,
                        threat.Value + Vector3.up,
                        LayersMaskController.HighPolyWithTerrainMask,
                        QueryTriggerInteraction.Ignore
                    )
                )
                {
                    route = candidate;
                }
                else
                {
                    e.FirstOpenRoute ??= candidate;
                }
            }
        }
        bool finishedRing = e.Candidate == 3 || e.Candidate == 6;
        if (route == null && (!finishedRing || (e.Candidate == 3 && e.FirstOpenRoute == null)))
        {
            return false;
        }
        route ??= e.FirstOpenRoute;
        if (b.DiagnosticJournal is { } journal)
        {
            journal.Detail(
                b,
                "C16",
                "escape-probe",
                new
                {
                    probes = e.Candidate,
                    origin = new
                    {
                        e.Anchor.x,
                        e.Anchor.y,
                        e.Anchor.z,
                    },
                    requested = new
                    {
                        x = e.Anchor.x + offset.x * distance,
                        y = e.Anchor.y + offset.y * distance,
                        z = e.Anchor.z + offset.z * distance,
                    },
                    routeFound = route != null,
                }
            );
        }
        if (route != null && b.Mover.RunToPointByWay(route, true, .75f, SAIN.Models.Enums.ESprintUrgency.High, false))
        {
            var corners = route.corners;
            e.Destination = corners[corners.Length - 1];
            e.Running = true;
            e.Started = Time.time;
            e.Until = Time.time + 6f;
            if (Logger.InfoEnabled)
            {
                Logger.LogInfo($"Cover escape {b.ProfileId} started, probes={e.Candidate}, origin={e.Anchor}, destination={e.Destination}");
            }
            b.OnTacticalManeuver("C16", "escape route started");
            return true;
        }
        if (Logger.InfoEnabled)
        {
            Logger.LogInfo($"Cover escape {b.ProfileId} failed, probes={e.Candidate}, origin={e.Anchor}, routeFound={route != null}");
        }
        b.OnTacticalManeuver("C16", route == null ? "no reachable escape point" : "escape route declined");
        // Retry only on fresh damage at this spot, including when SAIN never
        // reacquired the original point. Native movement runs in the meantime.
        e.Repeated = false;
        e.ArmedFrame = Time.frameCount;
        e.KnownShooter = null;
        e.FirstOpenRoute = null;
        e.Candidate = 0;
        return false;
    }

    private bool ExposureActive
    {
        get
        {
            return Bot.GoalEnemy != null
                && SAINPlugin.LoadedPreset.GlobalSettings.General.LeaveSpottedCover
                && TacticalRoleScope.Supports(Bot)
                && TacticalIntegration.Allows(Bot);
        }
    }

    internal bool CanKeepCover(CoverPoint point)
    {
        return point != null
            && point.Collider != null
            && SeasonalCover.SeasonalCoverUsable(Bot, point)
            && (!ExposureActive || !point.Spotted && CurrentEscape(Bot)?.Rejects(point) != true);
    }
}
