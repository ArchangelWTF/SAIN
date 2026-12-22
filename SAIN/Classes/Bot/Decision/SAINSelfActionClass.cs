using EFT;
using EFT.InventoryLogic;
using SAIN.Components;
using SAIN.Preset.Shared.Enums;
using UnityEngine;

namespace SAIN.SAINComponent.Classes.Decision;

public class SAINSelfActionClass : BotComponentClassBase
{
    private const float NO_COVER_GRACE = 1f;

    public SAINSelfActionClass(BotComponent sain)
        : base(sain)
    {
        TickRequirement = ESAINTickState.OnlyNoSleep;
    }

    private float _handsBusyTimer;
    private float _nextCheckTime;
    private ESelfActionType _waitDecision;
    private float _waitStartTime;
    internal CombatReload.Interruption InterruptedReload;

    // TODO: this should be getting called from the main layers and not in a random manual update. Similar to steer by priority
    public override void ManualUpdate()
    {
        base.ManualUpdate();
        if (InterruptedReload.Active)
        {
            InterruptedReload.Observe(Player.HandsController?.Item as Weapon, BotOwner.WeaponManager?.Reload?.Reloading == true, Time.time);
        }

        var receipt = Bot.Decision?.SelfActionDecisions?.AidReceipt;
        if (receipt?.Pending == true)
        {
            if (BotOwner.Medecine?.Using == false && Player.HandsController is not IMedsController)
            {
                receipt.Finish(Bot, Time.time);
            }
            else if (receipt.TryInterrupt(Bot, Time.time))
            {
                _firstAidTimer = Mathf.Max(_firstAidTimer, Time.time + 3f);
            }
        }

        if (!Bot.SAINLayersActive)
        {
            return;
        }

        if (_nextCheckTime > Time.time)
        {
            return;
        }

        if (_nextHealTime > Time.time)
        {
            return;
        }

        var decision = Bot.Decision.CurrentSelfDecision;
        if (decision == ESelfActionType.None)
        {
            _nextCheckTime = Time.time + 1f;
            _waitDecision = ESelfActionType.None;
            return;
        }

        if (decision != _waitDecision)
        {
            _waitDecision = decision;
            _waitStartTime = Time.time;
        }

        if (decision == ESelfActionType.Reload)
        {
            _nextCheckTime = Time.time + 1f;
            return;
        }

        if (UsingMeds)
        {
            _nextCheckTime = Time.time + 1f;
            return;
        }

        if (BotOwner.WeaponManager.Reload.Reloading)
        {
            _nextCheckTime = Time.time + 1f;
            return;
        }

        if (Bot.Medical.TimeSinceShot < 0.5f)
        {
            return;
        }

        _nextCheckTime = Time.time + 0.2f;

        if (_handsBusyTimer > Time.time)
        {
            return;
        }

        if (Player.HandsController.IsInInteractionStrictCheck())
        {
            _handsBusyTimer = Time.time + 0.5f;
            return;
        }

        if (decision != ESelfActionType.Surgery && !ReadyForMeds())
        {
            return;
        }

        bool didAction = false;
        switch (decision)
        {
            case ESelfActionType.FirstAid:
                didAction = DoFirstAid();
                break;
            case ESelfActionType.Surgery:
                // The brain owns surgery. Polling its decision must not postpone first aid.
                return;
            case ESelfActionType.Stims:
                didAction = DoStims();
                break;

            default:
                break;
        }

        if (didAction)
        {
            _nextHealTime = Time.time + 5f;
        }
    }

    // Meds take both hands, so the bot gets behind something first. It stops waiting when there is no cover or the way there is too long.
    private bool ReadyForMeds()
    {
        // These bots get a full shelter check when the use starts
        if (TacticalRoleScope.OwnsNativeCorrections(Bot) || Bot.GoalEnemy == null)
        {
            return true;
        }

        ECoverSeekingState state = Bot.Cover.CoverSeekingState;
        if (state == ECoverSeekingState.HoldInCover)
        {
            return true;
        }

        float waited = Time.time - _waitStartTime;
        return waited >= Bot.Decision.SelfActionDecisions.CoverWaitLimit || state == ECoverSeekingState.NoCover && waited > NO_COVER_GRACE;
    }

    private bool UsingMeds
    {
        get { return BotOwner.Medecine?.Using == true; }
    }

    internal bool FirstAidCooldown
    {
        get { return Time.time <= _firstAidTimer || Time.time < _nextHealTime; }
    }

    public bool DoFirstAid()
    {
        return TryStartFirstAid(null);
    }

    internal bool TryStartFirstAid(Vector3? lastContact)
    {
        var heal = BotOwner.Medecine?.FirstAid;
        if (heal == null || BotOwner.IsDead)
        {
            return false;
        }

        if (
            _firstAidTimer < Time.time
            && Bot.Decision.SelfActionDecisions.CanUseFirstAid
            && Bot.Cover.CanStartTreatmentHere(lastContact, firstAid: true)
        )
        {
            bool scoped = TacticalFirstAid.Scoped(Bot);
            if (scoped && TacticalFirstAid.ImmediateThreat(Bot) != null)
            {
                return false;
            }

            _firstAidTimer = Time.time + 5f;
            if (scoped && heal._bodyPartToHeal is EBodyPart part && heal.CurUsingMeds is EFT.InventoryLogic.Meds med)
            {
                Bot.Decision.SelfActionDecisions.AidReceipt.Begin(Bot, med, part);
            }

            heal.TryApplyToCurrentPart();
            // The game starts nothing when the item cannot be applied to the part or a reload is running
            return heal.Using || Player.HandsController is IMedsController;
        }

        return false;
    }

    private float _firstAidTimer;

    public bool DoSurgery()
    {
        var surgery = BotOwner.Medecine?.SurgicalKit;
        if (surgery == null || BotOwner.IsDead)
        {
            return false;
        }

        if (_trySurgeryTime < Time.time && surgery.ShallStartUse() && Bot.Cover.CanStartTreatmentHere())
        {
            _trySurgeryTime = Time.time + 5f;
            surgery.ApplyToCurrentPart();
            return true;
        }

        return false;
    }

    private float _trySurgeryTime;

    public bool DoStims()
    {
        var stims = BotOwner.Medecine?.Stimulators;
        if (stims == null || BotOwner.IsDead)
        {
            return false;
        }

        if (_stimTimer < Time.time && stims.CanUseNow())
        {
            _stimTimer = Time.time + 3f;
            try
            {
                stims.TryApply();
            }
            catch { }
            return true;
        }

        return false;
    }

    private float _stimTimer;

    private bool HaveStimsToHelp()
    {
        return false;
    }

    public void BotCancelReload()
    {
        if (BotOwner.WeaponManager?.Reload?.Reloading == true && Player.HandsController is Player.FirearmController firearm)
        {
            InterruptedReload.RequestFinish(firearm);
        }
    }

    private float _nextHealTime = 0f;
}
