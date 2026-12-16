using SAIN.Preset.Shared.Enums;
using SAIN.SAINComponent.Classes.EnemyClasses;
using UnityEngine;
using UnityEngine.AI;

namespace SAIN.SAINComponent.Classes.Decision;

public partial class EnemyDecisionClass
{
    private bool selectedPost;
    private bool postFailed;
    private bool postApproachBlocked;
    private string postId;
    private float postSightStart;
    private float postSeenAt;
    private float postBegan;
    private float postProgressAt;
    private float nextPostCheck;
    private Vector3 postLocation;
    private int postProbe;
    private NavMeshPath postRoute;
    private Vector3 postProgress;
    private Vector3 postEnd;

    // A visible but obstructed contact refreshes the knowledge timestamp every frame.
    // Only a new personal sighting or a different location warrants a fresh path budget.
    private bool SamePost(Enemy e)
    {
        return postId == e.EnemyProfileId
            && e.LastKnownPosition is Vector3 position
            && (postLocation - position).sqrMagnitude <= 9f
            && (e.IsVisible ? postSightStart == e.Vision.VisibleStartTime : e.Vision.TimeLastSeen <= postSeenAt);
    }

    internal bool PostUnreachable(Enemy e)
    {
        return postFailed
            && SamePost(e)
            && !e.IsVisible
            && TacticalRoleScope.Supports(Bot, e.EnemyPlayer)
            && TacticalIntegration.Allows(Bot);
    }

    private void BeginPost(Enemy e, Vector3 known)
    {
        StopPostRoute();
        postId = e.EnemyProfileId;
        postLocation = known;
        postSightStart = e.Vision.VisibleStartTime;
        postSeenAt = e.Vision.TimeLastSeen;
        postProbe = 0;
        postFailed = postApproachBlocked = false;
        nextPostCheck = 0;
    }

    // Only the part of the segment below the post matters. A staircase may reach
    // the upper floor before crossing the horizontal boundary.
    private static bool EntersPost(Vector3 post, Vector3 from, Vector3 to)
    {
        var a = from - post;
        var b = to - post;
        const float ceiling = -MarksmanRules.PostHeight;
        if (a.y > ceiling && b.y > ceiling)
        {
            return false;
        }
        if (a.y > ceiling)
        {
            a += (b - a) * ((ceiling - a.y) / (b.y - a.y));
        }
        else if (b.y > ceiling)
        {
            b += (a - b) * ((ceiling - b.y) / (a.y - b.y));
        }

        if (MarksmanRules.BelowPost(post.y - from.y, a.x * a.x + a.z * a.z))
        {
            // Already inside at first sight. Permit an outward or tangential exit.
            return a.x * (b.x - a.x) + a.z * (b.z - a.z) < -.001f;
        }
        return !MarksmanRules.ClearsBase(a.x, a.z, b.x, b.z, MarksmanRules.PostRadius);
    }

    // Check from the feet, not the sampled NavMesh origin. The mover passes
    // either all future corners or just the current corner for a late sighting.
    internal bool RefusePostApproach(Enemy e, System.ReadOnlySpan<Vector3> corners)
    {
        if (
            !e.IsScavMarksman
            || !Bot.Info.Profile.IsPMC
            || !e.Seen
            || !e.EnemyKnown
            || e.LastKnownPosition is not Vector3 known
            || Bot.DoorOpener.ProtectEntryPath
            || Bot.Decision.CurrentSelfDecision != ESelfActionType.None
            || BotOwner.Medecine.Using
            || Bot.Decision.CurrentCombatDecision
                is ECombatDecision.Retreat
                    or ECombatDecision.RunAway
                    or ECombatDecision.AvoidGrenade
                    or ECombatDecision.DogFight
            || Bot.Decision.CurrentSquadDecision is ESquadDecision.Retreat or ESquadDecision.BoundingRetreat
        )
        {
            return false;
        }

        var here = Bot.Position;
        // CheckTickPath repeats this from the actual feet on every movement tick.
        // A distant destination cannot spend the local detour budget prematurely.
        if (Range(here, known) > MarksmanRules.ApproachRadius)
        {
            return false;
        }
        foreach (var next in corners)
        {
            if (EntersPost(known, here, next))
            {
                if (!TacticalRoleScope.Supports(Bot, e.EnemyPlayer) || !TacticalIntegration.Allows(Bot))
                {
                    return false;
                }
                if (!SamePost(e))
                {
                    BeginPost(e, known);
                }
                if (!postApproachBlocked)
                {
                    Bot.DiagnosticJournal?.Detail(
                        Bot,
                        "X-OPEN",
                        "avoid route below post",
                        new { fromRange = Range(here, known), toRange = Range(next, known) },
                        postId
                    );
                }
                postApproachBlocked = true;
                postSeenAt = e.Vision.TimeLastSeen;
                return true;
            }
            here = next;
        }
        return false;
    }

    internal bool NeedsPostDetour(Enemy e, ESquadDecision order)
    {
        return postApproachBlocked
            && order
                is (
                    ESquadDecision.Search
                    or ESquadDecision.GroupSearch
                    or ESquadDecision.PushSuppressedEnemy
                    or ESquadDecision.Surround
                    or ESquadDecision.Help
                )
            && e is { IsScavMarksman: true, Seen: true, EnemyKnown: true }
            && SamePost(e)
            && TacticalRoleScope.Supports(Bot, e.EnemyPlayer)
            && TacticalIntegration.Allows(Bot);
    }

    private bool ShouldRepositionForPost(Enemy e)
    {
        if (
            !e.IsScavMarksman
            || !Bot.Info.Profile.IsPMC
            || !e.Seen
            || !e.EnemyKnown
            || e.IsVisible && e.CanShoot
            || e.LastKnownPosition is not Vector3 known
            || Bot.Decision.CurrentSelfDecision != ESelfActionType.None
            || Bot.Decision.CurrentSquadDecision != ESquadDecision.None && !NeedsPostDetour(e, Bot.Decision.CurrentSquadDecision)
            || BotOwner.Medecine.Using
            || Bot.DoorOpener.ProtectEntryPath
            || ImmediateDanger(e)
            || !e.IsVisible && Bot.EnemyController.VisibleEnemies.Count > 0
        )
        {
            return false;
        }

        bool same = SamePost(e);
        if (same && (postProbe > 0 || postApproachBlocked))
        {
            return !postFailed;
        }
        var offset = known - Bot.Position;
        if (!MarksmanRules.BelowPost(offset.y, offset.x * offset.x + offset.z * offset.z))
        {
            return false;
        }
        if (!same)
        {
            BeginPost(e, known);
        }
        return !postFailed;
    }

    internal void StopPostRoute()
    {
        if (postRoute != null)
        {
            Bot.Mover.CancelTacticalRoute(postRoute);
        }
        postRoute = null;
    }

    internal bool MoveForPost(Enemy e)
    {
        if (
            !selectedPost
            || postFailed
            || !SamePost(e)
            || e.IsVisible && e.CanShoot
            || ImmediateDanger(e)
            || Bot.Decision.CurrentSelfDecision != ESelfActionType.None
            || Bot.Decision.CurrentSquadDecision != ESquadDecision.None
            || BotOwner.Medecine.Using
            || BotOwner.WeaponManager.Reload.Reloading
            || Bot.DoorOpener.ProtectEntryPath
            || !TacticalRoleScope.Supports(Bot, e.EnemyPlayer)
            || !TacticalIntegration.Allows(Bot)
            || e.KnownPlaces.LastKnownPlace is not { } last
        )
        {
            StopPostRoute();
            return false;
        }

        float now = Time.time;
        Vector3 here = Bot.Position;
        if (postRoute != null)
        {
            if ((here - postProgress).sqrMagnitude >= .36f)
            {
                postProgress = here;
                postProgressAt = now;
            }
            if ((here - postEnd).sqrMagnitude <= 2.25f)
            {
                StopPostRoute();
                nextPostCheck = now + .65f;
            }
            else if (now - postBegan < 12f && now - postProgressAt < 2f && Bot.Mover.FindTacticalRoute(postRoute) != null)
            {
                return true;
            }
            else
            {
                StopPostRoute();
            }
        }

        if (now < nextPostCheck)
        {
            return true;
        }
        if (postProbe == 0)
        {
            postBegan = now;
        }
        if (postProbe >= 12 || now - postBegan >= 12f)
        {
            postFailed = true;
            Bot.DiagnosticJournal?.Detail(Bot, "X-OPEN", "post unreachable", new { postProbe }, postId);
            return true;
        }

        // Probe one path at a time. Only use the recorded position, never a hidden transform.
        if (postProbe == 0 && Bot.Mover.Moving)
        {
            Bot.Mover.Stop();
        }
        int i = postProbe++;
        nextPostCheck = now + .18f;
        Vector3 away = here - last.Position;
        away.y = 0;
        float range = away.magnitude;
        bool outside = range >= MarksmanRules.PostRadius;
        var candidate = PostCandidate(here, away, range, i);
        if (!Bot.Mover.CanGoToPoint(candidate, out var path, true, 2f))
        {
            return true;
        }
        var corners = path.corners;
        if (corners.Length < 2)
        {
            return true;
        }
        var end = corners[corners.Length - 1];
        if ((end - here).sqrMagnitude <= 2.25f)
        {
            return true;
        }
        if (Range(end, last.Position) < (outside ? MarksmanRules.PostRadius : Mathf.Max(range + 2f, 12f)))
        {
            return true;
        }
        float length = 0;
        for (int j = 1; j < corners.Length; ++j)
        {
            var start = j == 1 ? here : corners[j - 1];
            length += (corners[j] - start).magnitude;
            if (length > 36f || EntersPost(last.Position, start, corners[j]))
            {
                return true;
            }
        }
        Vector3 eye = end + Bot.Transform.EyePosition - here;
        if (
            Physics.Linecast(eye, last.EnemyHeadAtPosition(), LayersMaskController.HighPolyWithTerrainMaskAI)
            || !Bot.Mover.WalkToPointByWay(path, checkSameWay: false)
        )
        {
            return true;
        }
        postRoute = path;
        postProgress = here;
        postProgressAt = now;
        postEnd = end;
        Bot.DiagnosticJournal?.Detail(
            Bot,
            "X-OPEN",
            outside ? "detour around post" : "move away from post",
            new
            {
                range,
                length,
                postProbe,
            },
            postId
        );
        return true;
    }

    private static Vector3 PostCandidate(Vector3 here, Vector3 away, float range, int i)
    {
        if (range >= MarksmanRules.PostRadius)
        {
            // Approach the near side or step sideways instead of backing away
            // from a distant contact when the original path runs under it.
            var radial = away.normalized;
            var side = new Vector3(radial.z, 0, -radial.x);
            float lateral = (i % 6) switch
            {
                0 => 0,
                1 => 8,
                2 => -8,
                3 => 15,
                4 => -15,
                _ => 22,
            };
            float advance = Mathf.Clamp(range - MarksmanRules.PostRadius - 2f, -2f, 20f);
            return here - radial * (i < 6 ? advance : -5f) + side * (i < 6 ? lateral : -lateral);
        }

        float angle =
            range < 1f
                ? i * 137.5f
                : (i % 6) switch
                {
                    0 => 0,
                    1 => 45,
                    2 => -45,
                    3 => 80,
                    4 => -80,
                    _ => 20,
                };
        var direction = Quaternion.Euler(0, angle, 0) * (range < 1f ? Vector3.forward : away.normalized);
        return here + direction * (i < 6 ? 14f : 23f);
    }
}
