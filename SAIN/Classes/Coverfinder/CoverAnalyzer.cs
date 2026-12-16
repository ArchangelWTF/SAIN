using Comfort.Common;
using EFT;
using SAIN.Components;
using SAIN.Components.CoverFinder;
using SAIN.SAINComponent.Classes;
using UnityEngine;
using UnityEngine.AI;

namespace SAIN.SAINComponent.SubComponents.CoverFinder;

public class CoverAnalyzer(BotComponent bot, CoverFinderComponent coverFinder) : BotBase(bot)
{
    // Reused for path checks so failed candidates don't allocate a throwaway PathData (+ NavMeshPath).
    // On success the instance is handed to the retained CoverPoint and replaced with a fresh scratch.
    private PathData _scratchPathData = new();

    public bool CheckCreateNewCoverPoint(
        Collider collider,
        Vector3 targetPosition,
        Vector3 botPosition,
        Vector3 targetDirectionNormal,
        out CoverPoint coverPoint,
        out string reason
    )
    {
        return TryCandidate(
            new SainBotColliderData(collider),
            targetPosition,
            botPosition,
            targetDirectionNormal,
            false,
            out coverPoint,
            out reason
        );
    }

    public bool RecheckCoverPoint(
        CoverPoint coverPoint,
        Vector3 targetPosition,
        Vector3 targetDirectionNormal,
        Vector3 botPosition,
        out string reason
    )
    {
        return TryCandidate(
            new SainBotColliderData(coverPoint.Collider) { CoverPoint = coverPoint },
            targetPosition,
            botPosition,
            targetDirectionNormal,
            false,
            out _,
            out reason
        );
    }

    internal bool TryCandidate(
        in SainBotColliderData data,
        Vector3 targetPosition,
        Vector3 botPosition,
        Vector3 targetDirectionNormal,
        bool buffered,
        out CoverPoint point,
        out string reason
    )
    {
        point = null;
        if (!CheckColliderForCover(targetPosition, targetDirectionNormal, out reason, in data, buffered, out NavMeshHit navMeshHit))
        {
            return false;
        }
        var path = data.CoverPoint == null ? _scratchPathData : data.CoverPoint.PathData;
        if (!CheckPath(navMeshHit.position, path, Bot.Mover.PathOrigin(botPosition), targetPosition, true))
        {
            reason = "badPath";
            return false;
        }
        point = data.CoverPoint;
        if (point != null)
        {
            point.Position = navMeshHit.position;
        }
        else
        {
            point = new CoverPoint(Bot, data.Collider, path, navMeshHit.position);
            _scratchPathData = new PathData();
        }
        reason = string.Empty;
        return true;
    }

    private static bool FindNavMesh(
        Vector3 colliderSize,
        out string reason,
        Vector3 colliderPosition,
        Vector3 targetPosition,
        out NavMeshHit navMeshHit
    )
    {
        Vector3 target2ColliderNormal = (colliderPosition - targetPosition).normalized;
        Vector3 colliderWidth = new(colliderSize.x, 0, colliderSize.z);
        Vector3 oppositeDirectionToTarget = (target2ColliderNormal * (colliderWidth.magnitude + 0.5f));
        if (!NavMesh.SamplePosition(colliderPosition + oppositeDirectionToTarget, out navMeshHit, 0.25f, -1))
        {
            // Check for navmesh at point between collider's top and bottom
            float colliderHeight = colliderSize.y;
            Vector3 midPointColliderPosition = Vector3.Lerp(colliderPosition, colliderPosition + (Vector3.up * colliderHeight), 0.5f);
            if (!NavMesh.SamplePosition(midPointColliderPosition + oppositeDirectionToTarget, out navMeshHit, 0.25f, -1))
            {
                // Raycast from the middle point between the collider's top and bottom to find ground
                if (
                    !Physics.Raycast(
                        midPointColliderPosition + oppositeDirectionToTarget,
                        Vector3.down,
                        out RaycastHit raycastHit,
                        colliderHeight * 0.55f,
                        LayersMaskController.HighPolyWithTerrainNoGrassMask
                    )
                )
                {
                    reason = "canFindGround";
                    return false;
                }
                // We found ground, now check if there's a NavMesh at that point
                if (!NavMesh.SamplePosition(raycastHit.point, out navMeshHit, 0.25f, -1))
                {
                    reason = "noNavMeshAtPosition";
                    return false;
                }
            }
        }
        reason = string.Empty;
        return true;
    }

    private bool CheckColliderForCover(
        Vector3 targetPosition,
        Vector3 targetDirectionNormal,
        out string reason,
        in SainBotColliderData data,
        bool buffered,
        out NavMeshHit navMeshHit
    )
    {
        var collider = data.CoverPoint == null ? data.Collider : data.CoverPoint.Collider;
        if ((buffered || TacticalRoleScope.OwnsNativeCorrections(Bot)) && GameWorldComponent.Instance?.Doors?.IsDoorCover(collider) == true)
        {
            navMeshHit = default;
            reason = "door-leaf-or-frame";
            return false;
        }
        bool seasonal = buffered ? SeasonalCover.FilterEnabled : SeasonalCover.Active(Bot);
        if (seasonal && SeasonalCover.FoliageCoverCollider(collider))
        {
            navMeshHit = default;
            reason = "seasonal-foliage";
            return false;
        }
        var size = collider.bounds.size;
        var position = ReferenceEquals(collider, data.Collider) ? data.CurrentPosition : collider.transform.position;
        if (!FindNavMesh(size, out reason, position, targetPosition, out navMeshHit))
        {
            return false;
        }
        if (seasonal && SeasonalCover.BareFoliageAt(navMeshHit.position, targetPosition))
        {
            reason = "unprotected-foliage";
            return false;
        }
        if (!checkDistToTarget(navMeshHit.position, targetPosition))
        {
            reason = "tooCloseToTarget";
            return false;
        }
        if (!CheckCoverDirectionvsTargetDirection(targetDirectionNormal, targetPosition, navMeshHit.position))
        {
            reason = "coverBehindTarget";
            return false;
        }
        if (!CheckLineOfSightToTarget(navMeshHit.position, targetPosition, collider, size.y, 5))
        {
            reason = "pointVisibleToTarget";
            return false;
        }
        if (!checkPositionVsOtherBots(navMeshHit.position))
        {
            reason = "tooCloseToAnotherBot";
            return false;
        }
        return true;
    }

    private static bool CheckCoverDirectionvsTargetDirection(Vector3 targetDirectionNormal, Vector3 targetPosition, Vector3 coverPosition)
    {
        Vector3 dirTargetToBot = -targetDirectionNormal;
        Vector3 dirTargetToCover = (coverPosition - targetPosition).normalized;
        if (Vector3.Dot(dirTargetToBot, dirTargetToCover) < 0)
        {
            return false; // Cover is behind target
        }
        return true;
    }

    private static bool checkDistToTarget(Vector3 coverPosition, Vector3 targetPosition)
    {
        return (coverPosition - targetPosition).sqrMagnitude > CoverFinderComponent.CoverMinEnemyDistSqr;
    }

    private static bool CheckPath(Vector3 position, PathData pathData, Vector3 botPosition, Vector3 targetPosition, bool checkEnemy = true)
    {
        pathData.CalcPath(botPosition, position);
        if (pathData.Path.status != NavMeshPathStatus.PathComplete)
        {
            return false;
        }

        if (pathData.PathLength > SAINPlugin.LoadedPreset.GlobalSettings.General.Cover.MaxCoverPathLength)
        {
            return false;
        }

        if (checkEnemy && !checkPathToEnemy(pathData.Path, targetPosition))
        {
            return false;
        }

        return true;
    }

    private static bool checkPathToEnemy(NavMeshPath path, Vector3 targetPosition)
    {
        const float PATH_NODE_MIN_DIST_SQR = 0.5f;
        Vector3[] corners = path.corners;
        for (int i = 0; i < corners.Length - 1; i++)
        {
            if (IsPositionNearLineSegment(targetPosition, corners[i], corners[i + 1], PATH_NODE_MIN_DIST_SQR))
            {
                return false;
            }
        }

        return true;
    }

    public static bool IsPositionNearLineSegment(Vector3 position, Vector3 start, Vector3 end, float maxDistanceSqr)
    {
        // Direction vector from start to end
        Vector3 lineDir = end - start;
        float lineLengthSqr = lineDir.sqrMagnitude;
        if (lineLengthSqr < 0.01f)
        {
            return (position - start).sqrMagnitude <= maxDistanceSqr;
        }

        // Project position onto the line (clamped to segment)
        float t = Vector3.Dot(position - start, lineDir) / lineLengthSqr;
        t = Mathf.Clamp01(t); // Clamp between 0 and 1 for segment

        Vector3 closestPoint = start + t * lineDir;
        float dist = (position - closestPoint).sqrMagnitude;

        return dist <= maxDistanceSqr;
    }

    private bool checkPositionVsOtherBots(Vector3 position)
    {
        string profileID = Bot.ProfileId;

        if (checkIfPlayerCollidersNear(position, profileID, 0.5f))
        {
            return false;
        }

        var members = Bot.Squad.Members;
        if (members != null)
        {
            foreach (var member in Bot.Squad.Members.Values)
            {
                if (member != null && member.ProfileId != profileID)
                {
                    foreach (var coverPoint in member.Cover.CoverPoints)
                    {
                        if (isDistanceTooClose(coverPoint, position))
                        {
                            return false;
                        }
                    }
                }
            }
        }

        return true;
    }

    private static bool checkIfPlayerCollidersNear(Vector3 point, string botProfileId, float radius)
    {
        for (int i = 0; i < _playerColliderArray.Length; i++)
        {
            _playerColliderArray[i] = null;
        }

        Physics.OverlapSphereNonAlloc(point, radius, _playerColliderArray, LayersMaskController.PlayerMask);

        int count = 0;
        Collider foundCollider = null;
        foreach (var collider in _playerColliderArray)
        {
            if (collider == null)
            {
                continue;
            }

            count++;
            if (count > 1)
            {
                return true;
            }
            foundCollider = collider;
        }
        if (count == 0)
        {
            return false;
        }

        var player = Singleton<GameWorld>.Instance?.GetPlayerByCollider(foundCollider);
        if (player == null)
        {
            return false;
        }
        if (player.ProfileId == botProfileId)
        {
            return false;
        }
        return true;
    }

    private static Collider[] _playerColliderArray = new Collider[5];

    private static bool isDistanceTooClose(CoverPoint point, Vector3 position)
    {
        const float DistanceToBotCoverThresh = 0.5f;
        const float distSqr = DistanceToBotCoverThresh * DistanceToBotCoverThresh;
        return point != null && (position - point.Position).sqrMagnitude < distSqr;
    }

    /// <returns> false if the collider does not block LoS to the target Position</returns>
    private static bool CheckLineOfSightToTarget(
        Vector3 position,
        Vector3 targetPosition,
        Collider collider,
        float colliderHeight,
        int maxIterations = 5
    )
    {
        const float RANDOM_SPHERE_RADIUS = 0.25f;
        const float RAY_MAX_DISTANCE = 3f;

        float heightOffset = colliderHeight - RANDOM_SPHERE_RADIUS;

        Vector3 offset = Vector3.up * heightOffset;
        Vector3 raisedTargetPosition = targetPosition + Vector3.up;

        for (int i = 0; i < maxIterations; i++)
        {
            Vector3 rayOrigin = position + offset + (Random.onUnitSphere * RANDOM_SPHERE_RADIUS);
            Ray ray = new() { origin = rayOrigin, direction = raisedTargetPosition - rayOrigin };
            if (!collider.Raycast(ray, out _, RAY_MAX_DISTANCE))
            {
                return false;
            }
        }
        return true;
    }
}
