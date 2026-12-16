using SAIN.Models.Enums;
using SAIN.Preset.Shared.Enums;
using UnityEngine;
using UnityEngine.AI;

namespace SAIN.SAINComponent.Classes;

public partial class SAINFriendlyFireClass
{
    private float _lastRound = float.NegativeInfinity;
    private Vector3 _muzzle;
    private Vector3 _end;
    private float _nextLaneCheck;
    private float _beganYield = -1f;
    private float _tryAgain;
    private Vector3? _step;
    private bool _waiting;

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

        _muzzle = Bot.Transform.WeaponData.FirePort;
        _end = aim;
        _lastRound = Time.time;
    }

    internal bool FilterLane(ref Vector3 input, ref Vector3 destination)
    {
        float now = Time.time;
        if (
            !GlobalSettings.General.YieldToSquadFire
            || Bot.Squad?.Members?.Count is not > 1
            || now < _tryAgain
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
            _step = null;
            _waiting = false;
            _beganYield = -1f;
            return false;
        }

        if (now >= _nextLaneCheck)
        {
            _nextLaneCheck = now + .1f;
            bool wasWaiting = _waiting;
            _waiting = false;
            var position = Bot.Position;
            var chest = position + Vector3.up * 1.2f;
            var ahead = chest + input.normalized * Mathf.Clamp(Bot.Player.Velocity.magnitude * .3f, .3f, 3f);
            foreach (var mate in Bot.Squad.Members.Values)
            {
                var lane = mate?.FriendlyFire;
                if (lane == null || mate == Bot || mate.IsDead || !mate.BotActive || now - lane._lastRound > .2f)
                {
                    continue;
                }

                var ray = lane._end - lane._muzzle;
                float length = ray.magnitude;
                if (length < 1f)
                {
                    continue;
                }

                var axis = ray / length;
                float along = Vector3.Dot(chest - lane._muzzle, axis);
                if (along <= .02f * length || along >= .98f * length)
                {
                    continue;
                }

                var offset = chest - (lane._muzzle + axis * along);
                var aheadOffset = ahead - (lane._muzzle + axis * Mathf.Clamp(Vector3.Dot(ahead - lane._muzzle, axis), 0, length));
                bool inside = offset.sqrMagnitude < .81f;
                if (!inside && (aheadOffset.sqrMagnitude >= .81f || aheadOffset.magnitude >= offset.magnitude - .05f))
                {
                    continue;
                }

                if (_beganYield < 0f)
                {
                    _beganYield = now;
                }

                if ((inside || now - _beganYield >= .8f) && !Bot.Player.IsSprintEnabled && !_step.HasValue)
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
                        _step = hit.position;
                        Bot.OnTacticalManeuver("S07", "stepping clear");
                    }
                }

                _waiting = !_step.HasValue && now - _beganYield < .8f;
                if (_waiting && !wasWaiting)
                {
                    Bot.OnTacticalManeuver("S07", "waiting on squad shot");
                }

                if (!_waiting && !_step.HasValue || now - _beganYield > 1.5f)
                {
                    _tryAgain = now + 1f;
                    _beganYield = -1f;
                    _waiting = false;
                    _step = null;
                }

                break;
            }

            if (!_waiting && !_step.HasValue)
            {
                _beganYield = -1f;
            }
        }

        if (_step is { } goal)
        {
            var delta = goal - Bot.Position;
            if (delta.sqrMagnitude <= .08f || now - _beganYield > 1.5f)
            {
                _tryAgain = now + 1f;
                _beganYield = -1f;
                _step = null;
                return false;
            }

            input = delta;
            destination = goal;
        }

        return _waiting;
    }
}
