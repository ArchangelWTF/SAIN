using System;
using EFT.HealthSystem;
using SAIN.Interop;
using SAIN.Preset.Shared.Enums;
using SAIN.SAINComponent.Classes;
using SAIN.SAINComponent.Classes.Decision;
using UnityEngine;

namespace SAIN.Components;

public partial class BotComponent
{
    private ReplayObserver _replay;

    private void SyncReplay(bool active)
    {
        if (
            (!TacticalReplayFeed.Observed && DiagnosticJournal == null)
            || !active
            || IsDead
            || !TacticalRoleScope.Supports(this)
            || !TacticalIntegration.Allows(this)
        )
        {
            StopReplay();
            return;
        }
        _replay ??= new ReplayObserver(this);
    }

    private void StopReplay()
    {
        _replay?.Detach();
        _replay = null;
    }

    internal void ReplayExecution(string feature, string stage)
    {
        _replay?.Maneuver(feature, stage);
    }

    internal void ReplaySquadShot()
    {
        _replay?.SquadShot();
    }

    private sealed class ReplayObserver
    {
        private readonly BotComponent _bot;
        private readonly TacticalReplayTimeline _timeline;
        private EBodyPart? _medicalPart;
        private string _treatment;
        private string _interruption;
        private string _pendingSurgeryResult;
        private float _surgeryReleased;
        private bool _injured;
        private bool _facing;
        private bool _lowered;
        private bool _prone;
        private bool _stayed;
        private bool _flank;
        private string _escape;
        private string _avoidance;
        private string _avoidanceTarget;
        private string _pendingJump;
        private float _jumpExpiry;
        private string _choiceTarget;
        private string _refusedTarget;
        private string _refusal;
        private CombatTactic? _lastChoice;
        private CombatTactic? _lastRefusal;
        private float _nextChoice;
        private float _nextRefusal;
        private bool _visibleChoice;

        internal ReplayObserver(BotComponent bot)
        {
            _bot = bot;
            _timeline = new TacticalReplayTimeline(Publish);
            if (bot.Decision?.EnemyDecisions != null)
            {
                bot.Decision.EnemyDecisions.UtilityEvaluated += Utility;
            }
            _prone = bot.Player.MovementContext.IsInPronePose;
            if (bot.DoorTactic != null)
            {
                bot.DoorTactic.ActionObserved += Door;
            }
            if (bot.Search?.Decider != null)
            {
                bot.Search.Decider.TacticalSearchObserved += Search;
            }
        }

        private void Publish(string kind, string action, string detail)
        {
            _bot.DiagnosticJournal?.Detail(_bot, "execution", kind, new { action, detail }, _bot.GoalEnemy?.EnemyProfileId);
            TacticalReplayFeed.Publish(_bot.ProfileId, _bot.Player?.Profile?.Nickname, kind, action, detail, Time.realtimeSinceStartup);
        }

        // Keep evidence for the player even without the extended journal. These are
        // evaluated choices, not proof that the corresponding motion was completed.
        private void Utility(string target, CombatTactic choice, double score, string result)
        {
            if (!TacticalReplayFeed.Observed)
            {
                return;
            }
            float now = Time.realtimeSinceStartup;
            bool visible = _bot.Decision.EnemyDecisions.ReplayVisibleChoice;
            if (result == "accepted")
            {
                if (target == _choiceTarget && _lastChoice == choice && visible == _visibleChoice && now < _nextChoice)
                {
                    return;
                }
                _lastChoice = choice;
                _choiceTarget = target;
                _visibleChoice = visible;
                _nextChoice = now + 5f;
            }
            else
            {
                if (
                    now < _nextRefusal
                    && target == _refusedTarget
                    && (_lastRefusal == choice && _refusal == result || now < _nextRefusal - 4f)
                )
                {
                    return;
                }
                _lastRefusal = choice;
                _refusedTarget = target;
                _refusal = result;
                _nextRefusal = now + 5f;
            }
            string detail = FormattableString.Invariant($"{(visible ? "visible" : "hidden")}|{score:0.##}|{result}");
            TacticalReplayFeed.Publish(_bot.ProfileId, _bot.Player?.Profile?.Nickname, "decision", choice.ToString(), detail, now);
        }

        internal void Detach()
        {
            if (_bot.Decision?.EnemyDecisions != null)
            {
                _bot.Decision.EnemyDecisions.UtilityEvaluated -= Utility;
            }
            if (_bot.DoorTactic != null)
            {
                _bot.DoorTactic.ActionObserved -= Door;
            }
            if (_bot.Search?.Decider != null)
            {
                _bot.Search.Decider.TacticalSearchObserved -= Search;
            }
            _timeline.Close();
        }

        internal void Maneuver(string feature, string stage)
        {
            if (feature == "M12" && stage == "jump accepted")
            {
                ArmJump("TacticalJump");
            }
            if (feature == "H02" && stage == "interrupted unsafe surgery")
            {
                _interruption = _bot.Medical.TimeSinceShot < 1f ? "hit" : "threat";
            }
            _timeline.Maneuver(feature, stage);
        }

        internal void SquadShot()
        {
            if (_bot.SquadCombat?.ReplayTargetInSight != true)
            {
                return;
            }
            switch (_bot.SquadCombat.DisplayAction())
            {
                case "SAIN:Action:Crossfire:In position":
                    _timeline.Maneuver("S01", "crossfire shot");
                    break;
            }
        }

        private void ArmJump(string action)
        {
            _pendingJump = action;
            _jumpExpiry = Time.realtimeSinceStartup + 1f;
        }

        private void Door(string id, string receipt, string plan, string step)
        {
            if (receipt == "door.jumpOut" || receipt == "door.jumpBack")
            {
                ArmJump("DoorwayJump");
            }
            _timeline.Door(receipt, plan, step);
        }

        private void Search(string target, string phase, float speed, float pose)
        {
            if (phase == "quiet-search")
            {
                _timeline.Gesture("StartedQuietApproach");
            }
            if (phase == "silent-search")
            {
                _timeline.Gesture("SearchedAfterSilence");
            }
            if (phase == "search-check-position-empty")
            {
                _timeline.Gesture("EndedEmptySearch");
            }
        }

        private void Rising(ref bool last, bool current, string action)
        {
            if (current && !last)
            {
                _timeline.Gesture(action);
            }
            last = current;
        }

        internal void Sample()
        {
            if (_pendingJump != null)
            {
                if (Time.realtimeSinceStartup > _jumpExpiry)
                {
                    _pendingJump = null;
                }
                else if (!_bot.Player.MovementContext.IsGrounded)
                {
                    if (_pendingJump == "DoorwayJump")
                    {
                        _timeline.Door("door.takeoff", "", "");
                    }
                    else
                    {
                        _timeline.Maneuver("M12", "takeoff observed");
                    }
                    _pendingJump = null;
                }
            }
            var grenades = _bot.Grenade?.GrenadeReactionClass;
            _timeline.Activity(TacticalReplayTimeline.Gas, grenades?.GasVariant != null ? "InsideGas" : null);
            _timeline.Activity(TacticalReplayTimeline.Flash, _bot.Flashed?.IsFlashed == true ? "FlashAffected" : null);
            var moving = grenades?.MovingFromGrenade();
            if (moving == "SAIN:Action:Grenade escape:Moving to squad escape point" && !grenades.SquadSeparating())
            {
                moving = "SAIN:Action:Grenade reaction:Moving away from grenade";
            }
            if (moving != _escape)
            {
                _timeline.Gesture(
                    moving switch
                    {
                        "SAIN:Action:Grenade escape:Moving to squad escape point" => "ScatteredFromGrenade",
                        "SAIN:Action:Grenade reaction:Moving away from grenade" => "FledGrenade",
                        _ => null,
                    }
                );
            }
            _escape = moving;
            Rising(
                ref _flank,
                _bot.SquadCombat?.ReplayTargetInSight == true
                    && _bot.SquadCombat.DisplayAction() == "SAIN:Action:Squad maneuver:In position",
                "EngagedFromFlank"
            );
            var decision = _bot.Decision.CurrentCombatDecision;
            bool nowProne = _bot.Player.MovementContext.IsInPronePose;
            if (nowProne && !_prone && decision == ECombatDecision.AvoidGrenade)
            {
                _timeline.Gesture("DroppedProneGrenade");
            }
            _prone = nowProne;
            Rising(ref _facing, _bot.Cover?.FacingContactWhileWalking == true, "FacedThreatToCover");
            Rising(ref _lowered, _bot.AimDownSightsController?.SightsLoweredWhileMoving == true, "LoweredSightsMoving");
            Rising(
                ref _stayed,
                _bot.Decision.CurrentSquadDecision == ESquadDecision.HoldPositions
                    && _bot.Squad?.SquadInfo?.ObservedAssault.Display(_bot) == "SAIN:Action:Squad rearguard:Holding position",
                "StayedBackFromAssault"
            );
            string avoid =
                _bot.Decision.EnemyDecisions?.ExecutedAvoidance != true ? null
                : decision == ECombatDecision.Freeze ? "LetEnemyPass"
                : "BreakContact";
            string target = avoid == null ? null : _bot.Decision.EnemyDecisions.ReplayAvoidanceTarget;
            if (avoid != null && (avoid != _avoidance || target != _avoidanceTarget))
            {
                string reason = _bot.Decision.EnemyDecisions.TakeReplayAvoidanceReason();
                if (reason != "withdrawal-resumed")
                {
                    _timeline.Gesture(avoid, reason);
                }
            }
            _avoidance = avoid;
            _avoidanceTarget = target;
            SampleMedicine();
            if (_pendingSurgeryResult != null)
            {
                if (Time.realtimeSinceStartup - _surgeryReleased > 8f)
                {
                    _pendingSurgeryResult = null;
                }
                else if (
                    _bot.BotOwner.Medecine?.Using == false
                    && _bot.Player.HandsController is EFT.Player.FirearmController
                    && _bot.BotOwner.WeaponManager?.Selector?.IsWeaponReady == true
                )
                {
                    _timeline.Gesture(_pendingSurgeryResult);
                    _pendingSurgeryResult = null;
                }
            }
        }

        private bool Affected(string action, EBodyPart? part)
        {
            if (!part.HasValue || _bot.Player.HealthController == null)
            {
                return false;
            }
            var health = _bot.Player.HealthController;
            return action switch
            {
                "PerformingSurgery" => health.IsBodyPartDestroyed(part.Value),
                "TreatingFracture" => health.FindActiveEffect<IFracture>(part.Value) != null,
                "TreatingHeavyBleed" => health.FindActiveEffect<IHeavyBleeding>(part.Value) != null,
                "TreatingLightBleed" => health.FindActiveEffect<ILightBleeding>(part.Value) != null,
                _ => false,
            };
        }

        private void SampleMedicine()
        {
            var meds = _bot.BotOwner.Medecine;
            bool operating = meds?.SurgicalKit?.Using == true;
            bool dressing = meds?.FirstAid?.Using == true;
            _timeline.Activity(TacticalReplayTimeline.Stim, meds?.Stimulators?.Using == true ? "UsingStim" : null);
            var part =
                operating ? meds.SurgicalKit._bodyPartToHeal
                : dressing ? meds.FirstAid._bodyPartToHeal
                : null;
            if (
                part == _medicalPart
                && (
                    operating && _treatment == "PerformingSurgery"
                    || dressing && !operating && _treatment != null && _treatment != "PerformingSurgery"
                    || !dressing && !operating && _treatment == null
                )
            )
            {
                return;
            }

            if (_treatment != null)
            {
                _timeline.Activity(TacticalReplayTimeline.Medical, null);
                string reason = _interruption ?? (meds?.SurgicalKit?._lastIsCanceled == true ? "cancelled" : null);
                bool healed = _injured && !Affected(_treatment, _medicalPart);
                string result = TacticalReplayActions.MedicationResult(_treatment, healed, reason);
                if (_treatment == "PerformingSurgery" && !healed)
                {
                    _pendingSurgeryResult = result;
                    _surgeryReleased = Time.realtimeSinceStartup;
                }
                else
                {
                    _timeline.Gesture(result);
                }
            }
            _treatment =
                operating ? "PerformingSurgery"
                : !dressing ? null
                : Affected("TreatingHeavyBleed", part) ? "TreatingHeavyBleed"
                : Affected("TreatingLightBleed", part) ? "TreatingLightBleed"
                : Affected("TreatingFracture", part) ? "TreatingFracture"
                : "UsingFirstAid";
            if (operating)
            {
                _pendingSurgeryResult = null;
            }
            _medicalPart = part;
            _injured = Affected(_treatment, part);
            _interruption = null;
            _timeline.Activity(TacticalReplayTimeline.Medical, _treatment);
        }
    }
}
