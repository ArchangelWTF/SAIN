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
    private ReplayObserver replay;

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
        replay ??= new ReplayObserver(this);
    }

    private void StopReplay()
    {
        replay?.Detach();
        replay = null;
    }

    internal void ReplayExecution(string feature, string stage)
    {
        replay?.Maneuver(feature, stage);
    }

    internal void ReplaySquadShot()
    {
        replay?.SquadShot();
    }

    private sealed class ReplayObserver
    {
        private readonly BotComponent bot;
        private readonly TacticalReplayTimeline timeline;
        private EBodyPart? medicalPart;
        private string treatment;
        private string interruption;
        private string pendingSurgeryResult;
        private float surgeryReleased;
        private bool injured;
        private bool facing;
        private bool lowered;
        private bool prone;
        private bool stayed;
        private bool flank;
        private string escape;
        private string avoidance;
        private string avoidanceTarget;
        private string pendingJump;
        private float jumpExpiry;
        private string choiceTarget;
        private string refusedTarget;
        private string refusal;
        private CombatTactic? lastChoice;
        private CombatTactic? lastRefusal;
        private float nextChoice;
        private float nextRefusal;
        private bool visibleChoice;

        internal ReplayObserver(BotComponent bot)
        {
            this.bot = bot;
            timeline = new TacticalReplayTimeline(Publish);
            if (bot.Decision?.EnemyDecisions != null)
            {
                bot.Decision.EnemyDecisions.UtilityEvaluated += Utility;
            }
            prone = bot.Player.MovementContext.IsInPronePose;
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
            bot.DiagnosticJournal?.Detail(bot, "execution", kind, new { action, detail }, bot.GoalEnemy?.EnemyProfileId);
            TacticalReplayFeed.Publish(bot.ProfileId, bot.Player?.Profile?.Nickname, kind, action, detail, Time.realtimeSinceStartup);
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
            bool visible = bot.Decision.EnemyDecisions.ReplayVisibleChoice;
            if (result == "accepted")
            {
                if (target == choiceTarget && lastChoice == choice && visible == visibleChoice && now < nextChoice)
                {
                    return;
                }
                lastChoice = choice;
                choiceTarget = target;
                visibleChoice = visible;
                nextChoice = now + 5f;
            }
            else
            {
                if (now < nextRefusal && target == refusedTarget && (lastRefusal == choice && refusal == result || now < nextRefusal - 4f))
                {
                    return;
                }
                lastRefusal = choice;
                refusedTarget = target;
                refusal = result;
                nextRefusal = now + 5f;
            }
            string detail = FormattableString.Invariant($"{(visible ? "visible" : "hidden")}|{score:0.##}|{result}");
            TacticalReplayFeed.Publish(bot.ProfileId, bot.Player?.Profile?.Nickname, "decision", choice.ToString(), detail, now);
        }

        internal void Detach()
        {
            if (bot.Decision?.EnemyDecisions != null)
            {
                bot.Decision.EnemyDecisions.UtilityEvaluated -= Utility;
            }
            if (bot.DoorTactic != null)
            {
                bot.DoorTactic.ActionObserved -= Door;
            }
            if (bot.Search?.Decider != null)
            {
                bot.Search.Decider.TacticalSearchObserved -= Search;
            }
            timeline.Close();
        }

        internal void Maneuver(string feature, string stage)
        {
            if (feature == "M12" && stage == "jump accepted")
            {
                ArmJump("TacticalJump");
            }
            if (feature == "H02" && stage == "interrupted unsafe surgery")
            {
                interruption = bot.Medical.TimeSinceShot < 1f ? "hit" : "threat";
            }
            timeline.Maneuver(feature, stage);
        }

        internal void SquadShot()
        {
            if (bot.SquadCombat?.ReplayTargetInSight != true)
            {
                return;
            }
            switch (bot.SquadCombat.DisplayAction())
            {
                case "SAIN:Action:Crossfire:In position":
                    timeline.Maneuver("S01", "crossfire shot");
                    break;
            }
        }

        private void ArmJump(string action)
        {
            pendingJump = action;
            jumpExpiry = Time.realtimeSinceStartup + 1f;
        }

        private void Door(string id, string receipt, string plan, string step)
        {
            if (receipt == "door.jumpOut" || receipt == "door.jumpBack")
            {
                ArmJump("DoorwayJump");
            }
            timeline.Door(receipt, plan, step);
        }

        private void Search(string target, string phase, float speed, float pose)
        {
            if (phase == "quiet-search")
            {
                timeline.Gesture("StartedQuietApproach");
            }
            if (phase == "silent-search")
            {
                timeline.Gesture("SearchedAfterSilence");
            }
            if (phase == "search-check-position-empty")
            {
                timeline.Gesture("EndedEmptySearch");
            }
        }

        private void Rising(ref bool last, bool current, string action)
        {
            if (current && !last)
            {
                timeline.Gesture(action);
            }
            last = current;
        }

        internal void Sample()
        {
            if (pendingJump != null)
            {
                if (Time.realtimeSinceStartup > jumpExpiry)
                {
                    pendingJump = null;
                }
                else if (!bot.Player.MovementContext.IsGrounded)
                {
                    if (pendingJump == "DoorwayJump")
                    {
                        timeline.Door("door.takeoff", "", "");
                    }
                    else
                    {
                        timeline.Maneuver("M12", "takeoff observed");
                    }
                    pendingJump = null;
                }
            }
            var grenades = bot.Grenade?.GrenadeReactionClass;
            timeline.Activity(TacticalReplayTimeline.Gas, grenades?.GasVariant != null ? "InsideGas" : null);
            timeline.Activity(TacticalReplayTimeline.Flash, bot.Flashed?.IsFlashed == true ? "FlashAffected" : null);
            var moving = grenades?.MovingFromGrenade();
            if (moving == "SAIN:Action:Grenade escape:Moving to squad escape point" && !grenades.SquadSeparating())
            {
                moving = "SAIN:Action:Grenade reaction:Moving away from grenade";
            }
            if (moving != escape)
            {
                timeline.Gesture(
                    moving switch
                    {
                        "SAIN:Action:Grenade escape:Moving to squad escape point" => "ScatteredFromGrenade",
                        "SAIN:Action:Grenade reaction:Moving away from grenade" => "FledGrenade",
                        _ => null,
                    }
                );
            }
            escape = moving;
            Rising(
                ref flank,
                bot.SquadCombat?.ReplayTargetInSight == true && bot.SquadCombat.DisplayAction() == "SAIN:Action:Squad maneuver:In position",
                "EngagedFromFlank"
            );
            var decision = bot.Decision.CurrentCombatDecision;
            bool nowProne = bot.Player.MovementContext.IsInPronePose;
            if (nowProne && !prone && decision == ECombatDecision.AvoidGrenade)
            {
                timeline.Gesture("DroppedProneGrenade");
            }
            prone = nowProne;
            Rising(ref facing, bot.Cover?.FacingContactWhileWalking == true, "FacedThreatToCover");
            Rising(ref lowered, bot.AimDownSightsController?.SightsLoweredWhileMoving == true, "LoweredSightsMoving");
            Rising(
                ref stayed,
                bot.Decision.CurrentSquadDecision == ESquadDecision.HoldPositions
                    && bot.Squad?.SquadInfo?.ObservedAssault.Display(bot) == "SAIN:Action:Squad rearguard:Holding position",
                "StayedBackFromAssault"
            );
            string avoid =
                bot.Decision.EnemyDecisions?.ExecutedAvoidance != true ? null
                : decision == ECombatDecision.Freeze ? "LetEnemyPass"
                : "BreakContact";
            string target = avoid == null ? null : bot.Decision.EnemyDecisions.ReplayAvoidanceTarget;
            if (avoid != null && (avoid != avoidance || target != avoidanceTarget))
            {
                string reason = bot.Decision.EnemyDecisions.TakeReplayAvoidanceReason();
                if (reason != "withdrawal-resumed")
                {
                    timeline.Gesture(avoid, reason);
                }
            }
            avoidance = avoid;
            avoidanceTarget = target;
            SampleMedicine();
            if (pendingSurgeryResult != null)
            {
                if (Time.realtimeSinceStartup - surgeryReleased > 8f)
                {
                    pendingSurgeryResult = null;
                }
                else if (
                    bot.BotOwner.Medecine?.Using == false
                    && bot.Player.HandsController is EFT.Player.FirearmController
                    && bot.BotOwner.WeaponManager?.Selector?.IsWeaponReady == true
                )
                {
                    timeline.Gesture(pendingSurgeryResult);
                    pendingSurgeryResult = null;
                }
            }
        }

        private bool Affected(string action, EBodyPart? part)
        {
            if (!part.HasValue || bot.Player.HealthController == null)
            {
                return false;
            }
            var health = bot.Player.HealthController;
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
            var meds = bot.BotOwner.Medecine;
            bool operating = meds?.SurgicalKit?.Using == true;
            bool dressing = meds?.FirstAid?.Using == true;
            timeline.Activity(TacticalReplayTimeline.Stim, meds?.Stimulators?.Using == true ? "UsingStim" : null);
            var part =
                operating ? meds.SurgicalKit._bodyPartToHeal
                : dressing ? meds.FirstAid._bodyPartToHeal
                : null;
            if (
                part == medicalPart
                && (
                    operating && treatment == "PerformingSurgery"
                    || dressing && !operating && treatment != null && treatment != "PerformingSurgery"
                    || !dressing && !operating && treatment == null
                )
            )
            {
                return;
            }

            if (treatment != null)
            {
                timeline.Activity(TacticalReplayTimeline.Medical, null);
                string reason = interruption ?? (meds?.SurgicalKit?._lastIsCanceled == true ? "cancelled" : null);
                bool healed = injured && !Affected(treatment, medicalPart);
                string result = TacticalReplayActions.MedicationResult(treatment, healed, reason);
                if (treatment == "PerformingSurgery" && !healed)
                {
                    pendingSurgeryResult = result;
                    surgeryReleased = Time.realtimeSinceStartup;
                }
                else
                {
                    timeline.Gesture(result);
                }
            }
            treatment =
                operating ? "PerformingSurgery"
                : !dressing ? null
                : Affected("TreatingHeavyBleed", part) ? "TreatingHeavyBleed"
                : Affected("TreatingLightBleed", part) ? "TreatingLightBleed"
                : Affected("TreatingFracture", part) ? "TreatingFracture"
                : "UsingFirstAid";
            if (operating)
            {
                pendingSurgeryResult = null;
            }
            medicalPart = part;
            injured = Affected(treatment, part);
            interruption = null;
            timeline.Activity(TacticalReplayTimeline.Medical, treatment);
        }
    }
}
