using SAIN.Models.Enums;
using SAIN.Preset.Shared.Enums;
using UnityEngine;
using UnityEngine.AI;

namespace SAIN.SAINComponent.Classes;

public partial class SAINFriendlyFireClass
{
    private float lastRound = float.NegativeInfinity;
    private Vector3 muzzle;
    private Vector3 end;
    private float nextLaneCheck;
    private float beganYield = -1f;
    private float tryAgain;
    private Vector3? step;
    private bool waiting;

    internal void ObserveShot()
    {
        if (Bot.Squad?.Members?.Count is not > 1 || Bot.Transform?.WeaponData == null)
        {
            return;
        }
        var aim = Bot.ManualShoot is { Reason: not EShootReason.None } manual ? manual.ShootPosition : Vector3.zero;
        if (aim == Vector3.zero && Bot.GoalEnemy?.IsVisible == true)
        {
            aim = Bot.GoalEnemy.EnemyPosition + Vector3.up * 1.2f;
        }
        if (aim == Vector3.zero)
        {
            return;
        }
        muzzle = Bot.Transform.WeaponData.FirePort;
        end = aim;
        lastRound = Time.time;
    }

    internal bool FilterLane(ref Vector3 input, ref Vector3 destination)
    {
        float now = Time.time;
        if (
            !GlobalSettings.General.YieldToSquadFire
            || Bot.Squad?.Members?.Count is not > 1
            || now < tryAgain
            || Bot.GoalEnemy?.IsVisible == true
            || Bot.BotOwner.Memory.IsUnderFire
            || Bot.Suppression.IsSuppressed
            || Bot.Medical.ProtectPosture
            || Bot.DoorTactic?.BlocksItemUse == true
            || Bot.ActiveLayer is not (ESAINLayer.Combat or ESAINLayer.Squad)
            || Bot.Decision.CurrentCombatDecision
                is ECombatDecision.AvoidGrenade
                    or ECombatDecision.Retreat
                    or ECombatDecision.SeekCover
                    or ECombatDecision.RunAway
            || !TacticalRoleScope.Supports(Bot)
            || !TacticalIntegration.Allows(Bot)
        )
        {
            step = null;
            waiting = false;
            beganYield = -1f;
            return false;
        }
        if (now >= nextLaneCheck)
        {
            nextLaneCheck = now + .1f;
            bool wasWaiting = waiting;
            waiting = false;
            var position = Bot.Position;
            var chest = position + Vector3.up * 1.2f;
            var ahead = chest + input.normalized * Mathf.Clamp(Bot.Player.Velocity.magnitude * .3f, .3f, 3f);
            foreach (var mate in Bot.Squad.Members.Values)
            {
                var lane = mate?.FriendlyFire;
                if (lane == null || mate == Bot || mate.IsDead || !mate.BotActive || now - lane.lastRound > .2f)
                {
                    continue;
                }
                var ray = lane.end - lane.muzzle;
                float length = ray.magnitude;
                if (length < 1f)
                {
                    continue;
                }
                var axis = ray / length;
                float along = Vector3.Dot(chest - lane.muzzle, axis);
                if (along <= .02f * length || along >= .98f * length)
                {
                    continue;
                }
                var offset = chest - (lane.muzzle + axis * along);
                var aheadOffset = ahead - (lane.muzzle + axis * Mathf.Clamp(Vector3.Dot(ahead - lane.muzzle, axis), 0, length));
                bool inside = offset.sqrMagnitude < .81f;
                if (!inside && (aheadOffset.sqrMagnitude >= .81f || aheadOffset.magnitude >= offset.magnitude - .05f))
                {
                    continue;
                }
                if (beganYield < 0f)
                {
                    beganYield = now;
                }
                if ((inside || now - beganYield >= .8f) && !Bot.Player.IsSprintEnabled && !step.HasValue)
                {
                    var side = Vector3.Cross(Vector3.up, axis).normalized;
                    if (Vector3.Dot(side, offset) < 0f)
                    {
                        side = -side;
                    }
                    if (
                        NavMesh.SamplePosition(position + side * 1.2f, out var hit, .35f, NavMesh.AllAreas)
                        && Mathf.Abs(hit.position.y - position.y) < .4f
                        && !NavMesh.Raycast(position, hit.position, out _, NavMesh.AllAreas)
                        && !Physics.SphereCast(chest, .25f, side, out _, 1.2f, LayersMaskController.HighPolyWithTerrainMask)
                        && Vector3.Dot(hit.position - position, side) >= .9f
                    )
                    {
                        step = hit.position;
                        Bot.OnTacticalManeuver("S07", "stepping clear");
                    }
                }
                waiting = !step.HasValue && now - beganYield < .8f;
                if (waiting && !wasWaiting)
                {
                    Bot.OnTacticalManeuver("S07", "waiting on squad shot");
                }
                if (!waiting && !step.HasValue || now - beganYield > 1.5f)
                {
                    tryAgain = now + 1f;
                    beganYield = -1f;
                    waiting = false;
                    step = null;
                }
                break;
            }
            if (!waiting && !step.HasValue)
            {
                beganYield = -1f;
            }
        }
        if (step is { } goal)
        {
            var delta = goal - Bot.Position;
            if (delta.sqrMagnitude <= .08f || now - beganYield > 1.5f)
            {
                tryAgain = now + 1f;
                beganYield = -1f;
                step = null;
                return false;
            }
            input = delta;
            destination = goal;
        }
        return waiting;
    }
}
