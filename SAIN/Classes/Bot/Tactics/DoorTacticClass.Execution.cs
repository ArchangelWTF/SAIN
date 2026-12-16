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

public partial class DoorTacticClass
{
    public void Tick()
    {
        Session s = _session;
        if (s == null)
        {
            return;
        }

        float time = Time.time;
        if (!TacticsOn)
        {
            ReleaseOwnership();
            return;
        }

        // The native entry controller owns an accepted kick through its crossing.
        if (Bot.DoorOpener.HasTacticalEntry)
        {
            return;
        }

        if (
            (
                s.Step
                is EStep.StepPeekOut
                    or EStep.StepPeekBack
                    or EStep.RunByAcross
                    or EStep.RunByTurn
                    or EStep.RunByBack
                    or EStep.RunBySettle
                    or EStep.PeekOut
                    or EStep.PeekBack
            )
            && Bot.Player.MovementContext.IsGrounded
            && Bot.Medical?.ProtectPosture == true
        )
        {
            End("medical-posture");
            return;
        }

        if (!s.IsSupport && _lease != null && time >= _nextRenew)
        {
            if (!RenewReservation(_board, _lease, time))
            {
                End("reservationExpired");
                return;
            }

            _nextRenew = time + ReservationRenewInterval;
        }

        float stepTime = time - s.StepStartTime;
        if (time - s.StartTime >= SESSION_MAX_TIME)
        {
            End("sessionTimeout");
            return;
        }

        if (s.IsSupport && !LeaderStillOnDoor(s, time))
        {
            return;
        }

        if (OtherEnemyActive(s.Enemy, s.Center, s.BotSide, out string other))
        {
            if (LogOn)
            {
                Log($"{Who()} abort at step {s.Step}: {other}");
            }

            Record("door.abort.otherEnemyActive");
            End($"otherEnemyActive({other})");
            return;
        }

        if (CloseThirdPartyGunfire(s.Enemy, out string gunfire))
        {
            if (LogOn)
            {
                Log($"{Who()} abort at step {s.Step}: {gunfire}");
            }

            Record("door.abort.closeGunfire");
            End($"closeGunfire({gunfire})");
            return;
        }

        // Third party: being shot at by anyone (e.g. a distant shooter the flank check doesn't cover)
        // means the door is no longer the priority - hand the bot back to SAIN's normal combat decisions.
        if (BotOwner.Memory.IsUnderFire)
        {
            if (LogOn)
            {
                Log($"{Who()} abort at step {s.Step}: under fire (third party or unseen shooter)");
            }

            Record("door.abort.underFire");
            End("underFire");
            return;
        }

        if (Settings.SquadChecks && _nextSquadCheckTime < time)
        {
            _nextSquadCheckTime = time + 0.5f;
            if (SquadOrFlankProblem(s.Center, s.BotSide, s.Enemy, out string squadReason, s.IsSupport, s.SupportIds))
            {
                if (LogOn)
                {
                    Log($"{Who()} abort at step {s.Step}: {squadReason}");
                }

                if (ActionObserved != null)
                {
                    Record($"door.abort.{squadReason.Split('(')[0]}");
                }

                End(squadReason);
                return;
            }
        }

        switch (s.Step)
        {
            case EStep.MoveToStack:
                s.LookTarget = s.InsidePoint;
                if (MoveStep(s, s.Stack, false, stepTime))
                {
                    if (s.Plan == EPlan.Clear)
                    {
                        SetStep(s.NeedsOpenForPeek ? EStep.OpenDoorFromSide : ClearEntry(s), "atStack");
                    }
                    else if (s.Plan == EPlan.Peek)
                    {
                        SetStep(s.NeedsOpenForPeek ? EStep.OpenDoorFromSide : PeekEntry(s), "atStack");
                    }
                    else
                    {
                        SetStep(FakeOrHold(s), "atStack");
                    }
                }

                break;

            case EStep.OpenDoorFromSide:
                // Opened from beside the frame so whoever is inside can't see the bot through the gap.
                s.LookTarget = s.InsidePoint;
                if (Bot.DoorOpener.HasTacticalEntry)
                {
                    break;
                }

                if (!s.OpenAttempted)
                {
                    s.OpenAttempted = true;
                    if (
                        s.Plan == EPlan.Clear
                        && !s.ClearReal
                        && s.ClearFakesLeft == 0
                        && (Bot.DoorOpener.TryPreparedEntry(s.Door) || !ReferenceEquals(_session, s))
                    )
                    {
                        break;
                    }

                    Bot.Mover.Stop();
                    bool ok = Bot.DoorOpener.TryOpenDoorForTactic(s.Door);
                    if (LogOn)
                    {
                        Log($"{Who()} open door {s.Door.Id} from the side: interact={(ok ? "ok" : "FAILED")}");
                    }

                    if (!ok)
                    {
                        End("doorOpenFailed");
                    }

                    break;
                }

                // BSG never fires the completion callback for bot door animations; the door sits in Interacting
                // until SAIN's DoorHandler watchdog finalizes it (~3s). Giving up at 1.1s aborted 6 of 14 peeks.
                EDoorState opening = s.Door.Door != null ? s.Door.Door.DoorState : EDoorState.None;
                if (stepTime > 1.1f && (opening == EDoorState.Open || stepTime > 4.5f))
                {
                    EDoorState state = opening;
                    if (state != EDoorState.Open)
                    {
                        if (LogOn)
                        {
                            Log($"{Who()} door {s.Door.Id} still {state} after opening, giving up");
                        }

                        End("doorDidNotOpen");
                        break;
                    }

                    SetStep(s.Plan == EPlan.Clear ? ClearEntry(s) : PeekEntry(s), "doorOpened");
                }

                break;

            case EStep.RunByAcross:
                // Run-by (user suggestion): sprint along the corridor straight past the open doorway, "glancing" in,
                // to the far side of the frame...
                s.LookTarget = s.InsidePoint;
                if (RunByAbort(s))
                {
                    break;
                }

                s.RunBySprintObserved |= Bot.Player.IsSprintEnabled && Bot.Player.Velocity.sqrMagnitude > 1f;
                if (MoveStep(s, s.RunByFar, true, stepTime))
                {
                    if (s.RunBySprintObserved)
                    {
                        Record("door.sprintedPast");
                    }

                    SetStep(EStep.RunByTurn, "pastDoorway");
                }

                break;

            case EStep.RunByTurn:
                // ...turn around (a beat, gun toward the room)...
                s.LookTarget = DoorMouth(s);
                Bot.Mover.Stop();
                if (RunByAbort(s))
                {
                    break;
                }

                if (stepTime > 0.35f)
                {
                    // Back across WALKING with the gun up (2026-10-02 field report: sprinting both ways, the enemy who saw
                    // the first pass came out and the bot, gun down mid-sprint, never got a shot off), ending on an angle
                    // a couple of meters off the frame instead of right beside it.
                    s.RunByBackToAngle = FindAngleHoldPoint(s, out s.RunByBackTarget);
                    if (!s.RunByBackToAngle)
                    {
                        s.RunByBackTarget = s.Stack;
                    }

                    Player.EnableSprint(false);
                    SetStep(EStep.RunByBack, s.RunByBackToAngle ? "turnedToAngle" : "turned");
                }

                break;

            case EStep.RunByBack:
                // ...and walk past it once more, gun on the doorway, then settle in (trick / hold).
                s.LookTarget = DoorMouth(s);
                if (RunByAbort(s))
                {
                    break;
                }

                if (s.RunByArrivedAt >= 0f || MoveStep(s, s.RunByBackTarget, false, stepTime, 1f))
                {
                    if (s.RunByArrivedAt < 0f)
                    {
                        s.RunByArrivedAt = Time.time;
                        Bot.Mover.Stop();
                    }

                    if (Time.time - s.RunByArrivedAt < 2f)
                    {
                        break;
                    }

                    s.RunByArrivedAt = -1f;
                    Record(s.RunByBackToAngle ? "door.runBy.doneAngle" : "door.runBy.done");
                    s.HoldLook = DoorMouth(s);
                    if (!s.RunByBackToAngle && s.StepPeeksLeft == 0 && Settings.StepPeek && TryPrepareStepPeeks(s))
                    {
                        SetStep(EStep.StepPeekOut, "runByDoneStepPeeks");
                        break;
                    }

                    SetStep(FakeOrHold(s), "runByDone");
                }

                break;

            case EStep.RunBySettle:
                // Run-by cut short (he's coming out): off the doorway line at a walk, gun on the frame, then hold it.
                s.LookTarget = DoorMouth(s);
                if (MoveStep(s, s.RunByBackTarget, false, stepTime, 1f) || stepTime > 1.5f)
                {
                    s.HoldLook = DoorMouth(s);
                    s.WantFakeNade = false;
                    s.WantFakeHeal = false;
                    SetStep(EStep.Hold, "runBySettled");
                }

                break;

            case EStep.PeekOut:
                // Corridor-side bunny hop: sprint-jump out in front of the doorway (never into the room),
                // head snapped sideways into the room the whole time.
                s.LookTarget = s.InsidePoint;
                if (!s.Jumped)
                {
                    s.Jumped =
                        s.PeekStyle != 3
                        && MovingToward(s.PeekPoint - Bot.Position, 1.2f)
                        && JumpSafe(s.PeekPoint)
                        && (Bot.ActiveContactMotion()?.TryJump("D02", "door-out", s.PeekPoint, 1.2f) ?? Bot.Mover.TryJump());
                    if (s.Jumped)
                    {
                        Record("door.jumpOut");
                        if (LogOn)
                        {
                            Log($"{Who()} jump peek OUT at door {s.Door.Id}");
                        }
                    }
                }

                if (MoveStep(s, s.PeekPoint, true, stepTime))
                {
                    SetStep(EStep.PeekBack, "inFrontOfDoor");
                }

                break;

            case EStep.PeekBack:
                // Quick look, then bunny hop straight back to the stack point while still facing the room.
                s.LookTarget = s.InsidePoint;
                if (stepTime < (s.PeekStyle == 3 ? .15f : PEEK_LOOK_TIME))
                {
                    break;
                }

                if (!s.JumpedBack)
                {
                    s.JumpedBack =
                        s.PeekStyle != 3
                        && MovingToward(s.Stack - Bot.Position, 1.2f)
                        && JumpSafe(s.Stack)
                        && (Bot.ActiveContactMotion()?.TryJump("D02", "door-back", s.Stack, 1.2f) ?? Bot.Mover.TryJump());
                    if (s.JumpedBack)
                    {
                        Record("door.jumpBack");
                        if (LogOn)
                        {
                            Log($"{Who()} jump peek BACK at door {s.Door.Id}");
                        }
                    }
                }

                if (MoveStep(s, s.Stack, true, stepTime))
                {
                    if (s.StepPeeksLeft == 0 && Settings.StepPeek && TryPrepareStepPeeks(s))
                    {
                        SetStep(EStep.StepPeekOut, "backAtStackStepPeeks");
                        break;
                    }

                    SetStep(FakeOrHold(s), "backAtStack");
                }

                break;

            case EStep.StepPeekOut:
            case EStep.StepPeekBack:
                TickStepPeek(s, stepTime);
                break;

            case EStep.FakeNadeDraw:
                // 2026-09-27 field test: the grenade stayed out too long (draw -> 0.7s show -> put away every 0.5s)
                // and looked like a real throw being decided. Now: the draw sound is the whole trick - the grenade
                // goes away the moment the draw lands (callback), and running footsteps cancel it at any point.
                s.LookTarget = s.InsidePoint;
                if (EnemyComingOut(s, out string heardNade))
                {
                    s.FeintInterrupted = true;
                    if (LogOn)
                    {
                        Log(
                            $"{Who()} heard {heardNade} {(s.FakeNadeDrawn ? "during" : "before")} fake grenade -> cancel, gun up on the door"
                        );
                    }

                    Record("trick.cancelledOnSound");
                    SetStep(s.FakeNadeDrawn ? EStep.FakeNadeHolster : EStep.Hold, "heardComingOut");
                    break;
                }

                if (!s.FakeNadeDrawn)
                {
                    s.FakeNadeDrawn = true;
                    if (!DrawGrenadeForFake())
                    {
                        SetStep(EStep.Hold, "fakeNadeDrawFailed");
                    }

                    break;
                }

                if (!_fakeDrawPending || stepTime > FAKE_NADE_SHOW_TIME)
                {
                    SetStep(EStep.FakeNadeHolster, "fakeNadeShown");
                }

                break;

            case EStep.FakeNadeHolster:
                s.LookTarget = s.InsidePoint;
                if (RestoreAfterFeint(s))
                {
                    SetStep(EStep.Hold, "fakeNadeHolstered");
                }
                else if (DoorItemAnimation.FeintRestoreExpired(stepTime, s.FeintInterrupted))
                {
                    End("fakeNadeHolsterTimeout");
                }

                break;

            case EStep.FakeHealStart:
                s.LookTarget = s.InsidePoint;
                if (EnemyComingOut(s, out string heardHeal))
                {
                    if (LogOn)
                    {
                        Log(
                            $"{Who()} heard {heardHeal} {(s.FakeHealStarted ? "during" : "before")} fake heal/stim -> cancel, gun up on the door"
                        );
                    }

                    Record("trick.cancelledOnSound");
                    CancelFakeHeal("heardComingOut");
                    SetStep(EStep.Hold, "heardComingOut");
                    break;
                }

                if (!s.FakeHealStarted)
                {
                    s.FakeHealStarted = true;
                    Bot.Mover.Stop();
                    if (!StartFakeHeal())
                    {
                        SetStep(EStep.Hold, "fakeHealStartFailed");
                    }

                    break;
                }

                // Field test: the heal sometimes went through ("just healed"). Cancel the moment the item is in
                // hands (the sound has played by then), hard cap as a fallback.
                bool medsOut =
                    Player.HandsController is IMedsController
                    && ReferenceEquals(Player.HandsController.Item, _medicalUse?.Item)
                    && stepTime > 0.1f;
                if (medsOut || stepTime > (_medicalUse?.Stim == true ? FAKE_STIM_SHOW_TIME : FAKE_HEAL_SHOW_TIME))
                {
                    SetStep(EStep.FakeHealCancel, medsOut ? "medsInHands" : "medicalDrawDeadline");
                }

                break;

            case EStep.FakeHealCancel:
                s.LookTarget = s.InsidePoint;
                CancelFakeHeal("done");
                if (_medicalUse?.Receipt.HandedOff == true)
                {
                    End("medicalHandoff");
                    break;
                }

                if (_medicalUse?.DrawFailed == true)
                {
                    End("medicalDrawRefused");
                    break;
                }

                if (FinishMedicalRecovery())
                {
                    SetStep(EStep.Hold, "fakeHealCancelled");
                }
                else if (stepTime > 3f)
                {
                    End("medicalHandsTimeout");
                }

                break;

            case EStep.ClearFakeDraw:
                // Fake before the (maybe) real throw. Someone running out = cancel, gun up (SAIN fights once he shows).
                s.LookTarget = s.InsidePoint;
                Bot.Mover.Stop();
                if (EnemyComingOut(s, out string heardClear))
                {
                    if (LogOn)
                    {
                        Log($"{Who()} room clear: heard {heardClear} during the fake -> cancel, gun on the door");
                    }

                    Record("door.clear.fakeCancelledOnSound");
                    s.FeintInterrupted = true;
                    s.ClearFakesLeft = 0;
                    s.ClearReal = false;
                    SetStep(s.FakeNadeDrawn ? EStep.ClearFakeHolster : EStep.Hold, "heardComingOut");
                    break;
                }

                if (!s.FakeNadeDrawn)
                {
                    s.FakeNadeDrawn = true;
                    if (!DrawGrenadeForFake())
                    {
                        s.ClearFakesLeft = 0;
                        SetStep(ClearEntry(s), "fakeDrawFailed");
                    }

                    break;
                }

                if (!_fakeDrawPending || stepTime > FAKE_NADE_SHOW_TIME)
                {
                    SetStep(EStep.ClearFakeHolster, "fakeShown");
                }

                break;

            case EStep.ClearFakeHolster:
                s.LookTarget = s.InsidePoint;
                Bot.Mover.Stop();
                if (RestoreAfterFeint(s))
                {
                    if (s.ClearNextAt <= 0f)
                    {
                        // A beat between fakes / before the real one, irregular so it can't be timed.
                        s.ClearNextAt = Time.time + Random.Range(0.4f, 1.2f);
                        s.ClearFakesLeft--;
                        Record("door.clear.fake");
                    }

                    if (Time.time >= s.ClearNextAt)
                    {
                        s.ClearNextAt = 0f;
                        s.FakeNadeDrawn = false;
                        SetStep(ClearEntry(s), "fakeDone");
                    }
                }
                else if (DoorItemAnimation.FeintRestoreExpired(stepTime, s.FeintInterrupted))
                {
                    End("clearFeintWeaponRecoveryTimeout");
                }

                break;

            case EStep.ClearThrow:
                if (!DoorClearChoice.MayRelease(s.ClearReal, Settings.RoomClearGrenadeChance))
                {
                    s.ClearReal = false;
                    SetStep(EStep.ClearDash, "grenadeDisabled");
                    break;
                }

                s.LookTarget = s.RushLook;
                Bot.Mover.Stop();
                if (stepTime < 0.25f)
                {
                    break;
                }

                // Right after a fake the weapon is still coming back up - give the grenade manager a moment
                // (2026-09-29 log: 1.5s wasn't enough, the real throw fell through to "no grenade, dash anyway").
                var nadeManager = BotOwner.WeaponManager?.Grenades;
                if (stepTime < 3f && nadeManager != null && !DoorClearNativePlan.CanPrepare(nadeManager, RoomItemHandsBusy))
                {
                    break;
                }

                Vector3 nadeTarget = s.RushLook - Vector3.up * 1.2f;
                Bot.Memory.Location.ObserveTacticalEnvironment(ceiling: true);
                s.ClearReal = false;
                if (!SafeToThrowFromHere(nadeTarget, out string safeWhy))
                {
                    if (LogOn)
                    {
                        Log($"{Who()} room clear: grenade NOT thrown, own blast could reach me ({safeWhy}) -> dash");
                    }

                    Record("door.clear.nadeUnsafe");
                    SetStep(EStep.ClearDash, "nadeUnsafe");
                    break;
                }

                float fuse = ThrowIntoRoom(s, nadeTarget, "clear");
                if (fuse > 0f)
                {
                    SetStep(EStep.ClearWait, "nadeOut");
                }
                else
                {
                    SetStep(EStep.ClearDash, "noThrowDashAnyway");
                }

                break;

            case EStep.ClearWait:
                // Wait for the engine event for this inventory item and projectile.
                s.LookTarget = s.InsidePoint;
                if (Bot.Grenade.GrenadeReactionClass.TryGetOwnProjectileDangerPoint(out Vector3 nadePos))
                {
                    Vector3 away = Bot.Position - nadePos;
                    away.y = 0f;
                    Vector3 fleeRaw = Bot.Position + (away.sqrMagnitude > 0.01f ? away.normalized : s.BotSide) * 5f;
                    if (SampleNav(fleeRaw, out Vector3 flee))
                    {
                        Bot.Mover.RunToPoint(flee, true, 0.5f, ESprintUrgency.High);
                    }

                    if (!s.FledOwnNade)
                    {
                        s.FledOwnNade = true;
                        if (LogOn)
                        {
                            Log(
                                $"{Who()} room clear: own grenade {(nadePos - Bot.Position).magnitude:0.0}m away with no cover -> moving off"
                            );
                        }

                        Record("door.clear.fledOwnNade");
                    }

                    break;
                }

                Bot.Mover.Stop();
                if (_clearProjectile == null || _clearProjectile.TimedOut(Time.time))
                {
                    End("projectileUnconfirmed");
                    break;
                }

                if (_clearProjectile.Ready(Time.time))
                {
                    if (Bot.Grenade.GrenadeReactionClass.OwnProjectileThreatens(s.RushPoint))
                    {
                        break;
                    }

                    ReleaseClearProjectile();
                    SetStep(EStep.ClearDash, "blastDetected");
                }

                break;

            case EStep.ClearDash:
                // Short hard dash through the frame (no door slowdown, full speed) instead of walking in muzzle first.
                if (!s.RushPathChecked)
                {
                    s.RushPathChecked = true;
                    if (!EnsureRushPoint(s))
                    {
                        Record("door.clear.noRushPath");
                        if (LogOn)
                        {
                            Log($"{Who()} room clear: no path into the room from the stack -> hold the door instead");
                        }

                        s.HoldTime = Random.Range(4f, 8f);
                        SetStep(EStep.Hold, "noRushPath");
                        break;
                    }
                }

                Bot.Mover.SetTargetPose(1f);
                Bot.Mover.SetTargetMoveSpeed(1f);
                s.LookTarget = s.RushLook;
                if (
                    MoveStep(s, s.RushPoint, true, stepTime)
                    && Vector3.Dot(Bot.Position - s.Center, s.BotSide) < -0.25f
                    && Mathf.Abs(Bot.Position.y - s.RushPoint.y) < 0.8f
                )
                {
                    Record("door.clear.entered");
                    End("roomEntered");
                }
                else if (_session == s && stepTime > 3f)
                {
                    End("roomEntryTimeout");
                }

                break;

            case EStep.MoveToOverwatch:
                s.LookTarget = s.Center + Vector3.up * 1.2f;
                if (MoveStep(s, s.OverwatchPoint, false, stepTime))
                {
                    SetStep(EStep.Hold, "atOverwatch");
                }

                break;

            case EStep.Hold:
                s.LookTarget = s.HoldLook ?? s.Center + Vector3.up * 1.2f;
                if (!HoldPeek(s))
                {
                    Bot.Mover.Stop();
                }

                Bot.Mover.SetTargetPose(_peek != null && ReferenceEquals(_peekSession, s) && _peek.StandToSee ? 1f : s.HoldPose);
                EDoorState now = s.Door.Door != null ? s.Door.Door.DoorState : EDoorState.None;
                if (now != s.DoorStateAtHoldStart)
                {
                    if (LogOn)
                    {
                        Log($"{Who()} door {s.Door.Id} changed {s.DoorStateAtHoldStart} -> {now} while holding");
                    }

                    if (ActionObserved != null)
                    {
                        Record($"door.changedWhileHolding.{now}");
                    }

                    s.DoorStateAtHoldStart = now;
                }

                if (stepTime > s.HoldTime)
                {
                    End("holdTimeout");
                }

                break;
        }
    }

    /// <summary>
    /// Only throw if the bot can't be caught by it at the stack: the target is at least 6m away, or a wall is between the
    /// target and the bot's chest (the stack is beside the frame, so normally the wall covers it).
    /// </summary>
    private bool SafeToThrowFromHere(Vector3 target, out string why)
    {
        float dist = (target - Bot.Position).magnitude;
        bool wall = Physics.Linecast(
            target + Vector3.up * 0.3f,
            Bot.Position + Vector3.up * 1.2f,
            LayersMaskController.HighPolyWithTerrainMask
        );
        why = $"target {dist:0.0}m, wall between {wall}";
        return dist >= GrenadeReactionClass.OwnDangerRadius || wall;
    }

    private bool RoomItemHandsBusy
    {
        get { return Player.HandsController is IGrenadeController || BotOwner.WeaponManager?.Selector?.IsChanging == true; }
    }

    /// <summary>
    /// Throws whatever grenade the bot would normally use (frag first, then flash) into the room.
    /// Never when a teammate is on the room side within 6m of the target; teammates stacked on our side
    /// are behind the wall. Returns the fuse time, or 0 when nothing was thrown. (Restored from the removed breach.)
    /// </summary>
    private float ThrowIntoRoom(Session s, Vector3 target, string label)
    {
        var grenades = BotOwner.WeaponManager?.Grenades;
        if (!DoorClearNativePlan.CanPrepare(grenades, RoomItemHandsBusy))
        {
            if (ActionObserved != null)
            {
                Record($"door.breach.{label}.noGrenade");
            }

            return 0f;
        }

        var members = Bot.Squad.Members;
        if (members != null)
        {
            foreach (var member in members.Values)
            {
                if (member == null || ReferenceEquals(member, Bot) || member.IsDead)
                {
                    continue;
                }

                bool roomSide = Vector3.Dot(member.Position - s.Center, s.BotSide) < 0f;
                if (roomSide && HorizontalDistance(member.Position, target) < 6f)
                {
                    if (LogOn)
                    {
                        Log($"{Who()} {label} grenade cancelled: teammate {member.name} is inside the room near the target");
                    }

                    if (ActionObserved != null)
                    {
                        Record($"door.breach.{label}.teammateInRoom");
                    }

                    return 0f;
                }
            }
        }

        grenades.CheckGrenade();
        ThrowWeap nade = grenades.grenade;
        if (nade == null)
        {
            if (ActionObserved != null)
            {
                Record($"door.breach.{label}.noGrenade");
            }

            return 0f;
        }

        Vector3 from = Bot.Transform.WeaponData.WeaponRoot;
        Vector3 aim = target + Vector3.up * 0.25f;
        AIGreandeAng[] angles = [AIGreandeAng.ang25, AIGreandeAng.ang35, AIGreandeAng.ang15, AIGreandeAng.ang45];
        foreach (AIGreandeAng angle in angles)
        {
            AIGreanageThrowData data = AIGrenadeHelper.CanThrowGrenade2(from, aim, grenades.MaxPower * 0.9f, angle, -1f, 0.66f);
            if (!data.CanThrow)
            {
                continue;
            }

            data.GrenadeType = null;
            grenades.SetThrowParams(nade);
            if (!DoorClearNativePlan.Install(grenades, data))
            {
                continue;
            }

            float fuse = Mathf.Max(nade.GetExplDelay, 1f);
            ObserveClearProjectile(nade, fuse);
            bool accepted = false;
            try
            {
                accepted = grenades.DoThrow();
            }
            finally
            {
                if (!accepted)
                {
                    ReleaseClearProjectile();
                }
            }

            if (accepted)
            {
                if (ActionObserved != null)
                {
                    Record($"door.breach.{label}.thrown");
                }

                if (LogOn)
                {
                    Log(
                        $"{Who()} {label} grenade {nade.ShortName.Localized()} ({nade.ThrowType}, fuse {nade.GetExplDelay:0.0}s) into the room"
                    );
                }

                return fuse;
            }
        }

        if (ActionObserved != null)
        {
            Record($"door.breach.{label}.noArc");
        }

        return 0f;
    }

    /// <summary>Room clear: next fake, the real grenade, or the dash.</summary>
    private EStep ClearEntry(Session s)
    {
        if (s.ClearFakesLeft > 0)
        {
            return EStep.ClearFakeDraw;
        }

        if (s.ClearReal)
        {
            return EStep.ClearThrow;
        }

        Record("door.clear.dash");
        return EStep.ClearDash;
    }

    /// <summary>
    /// The dash point (3m in, stepped away from his side) must be reachable through the doorway from here; otherwise
    /// try straighter / shallower spots in the room before giving up on the dash.
    /// </summary>
    private bool EnsureRushPoint(Session s)
    {
        if (Bot.Mover.CanGoToPoint(s.RushPoint, out NavMeshPath first, true) && PathLength(first) < 9f)
        {
            return true;
        }

        Vector3 axis = Vector3.Cross(s.BotSide, Vector3.up).normalized;
        float away = Mathf.Sign(Vector3.Dot(s.RushPoint - s.Center, axis));
        foreach (float depth in new[] { 2.5f, 2f, 1.5f })
        {
            foreach (float lateral in new[] { 0.6f, 0f })
            {
                Vector3 raw = s.Center - s.BotSide * depth + axis * away * lateral;
                if (!SampleNav(raw, out Vector3 point) || Vector3.Dot(point - s.Center, s.BotSide) > -0.5f)
                {
                    continue;
                }

                if (Bot.Mover.CanGoToPoint(point, out NavMeshPath path, true) && PathLength(path) < 9f)
                {
                    s.RushPoint = point;
                    return true;
                }
            }
        }

        return false;
    }

    private EStep PeekEntry(Session s)
    {
        if (s.PeekStyle == 0)
        {
            OpenSegment(s.Door.Link, out Vector3 leafA, out Vector3 leafB);
            bool leafClear = DistanceToSegmentFlat(s.PeekPoint, leafA, leafB) >= 0.5f;
            if (!leafClear)
            {
                Record("door.jumpLeafTooClose");
            }

            bool laneClear = JumpLaneClear(s.Stack, s.PeekPoint);
            if (!laneClear)
            {
                Record("door.jumpFrameInTheWay");
            }

            bool pmc = Bot.Info.Profile.IsPMC;
            if (!pmc)
            {
                Record("door.jumpNotPmc");
            }

            bool jumpOk = pmc && leafClear && laneClear && JumpSafe(s.PeekPoint);
            bool runByOk = FindRunByPoint(s);
            bool rollRunBy = Random.value * 100f < Settings.RunByChance;
            // 1 = jump peek, 2 = run-by, 3 = plain step out (neither is safe here).
            s.PeekStyle =
                runByOk && (!jumpOk || rollRunBy) ? 2
                : jumpOk ? 1
                : 3;
            if (!jumpOk && pmc)
            {
                Record("door.jumpUnsafe");
            }

            if (LogOn)
            {
                Log(
                    $"{Who()} peek style at door {s.Door.Id}: {(s.PeekStyle == 2 ? "RUN-BY" : s.PeekStyle == 1 ? "jump peek" : "plain step peek")} (jumpSafe={jumpOk}, runByPoint={runByOk})"
                );
            }

            if (s.PeekStyle == 3)
            {
                Record("door.peek.plain");
            }

            if (s.PeekStyle == 2)
            {
                Record("door.runBy.start");
            }
        }

        return s.PeekStyle == 2 ? EStep.RunByAcross : EStep.PeekOut;
    }

    /// <summary>
    /// A jumping body (0.35m radius, chest height) from the stack to the peek point must not clip the door frame -
    /// the field test showed the hop catching the frame corner.
    /// </summary>
    private static bool JumpLaneClear(Vector3 from, Vector3 to)
    {
        Vector3 a = from + Vector3.up * 1.1f;
        Vector3 b = to + Vector3.up * 1.1f;
        Vector3 dir = b - a;
        float len = dir.magnitude;
        if (len < 0.05f)
        {
            return true;
        }

        return !Physics.SphereCast(a, 0.35f, dir / len, out _, len, LayersMaskController.HighPolyWithTerrainMask);
    }

    /// <summary>
    /// Headroom for a jump (a low ceiling cuts it off / bounces the bot) and no step between here and the landing spot
    /// (entrance stairs: the landing snags and the bot gets stuck).
    /// </summary>
    private bool JumpSafe(Vector3 landing)
    {
        Vector3 head = Bot.Position + Vector3.up * 1.7f;
        if (Physics.Raycast(head, Vector3.up, 0.6f, LayersMaskController.HighPolyWithTerrainMask))
        {
            return false;
        }

        if (Physics.Raycast(landing + Vector3.up * 1.7f, Vector3.up, 0.6f, LayersMaskController.HighPolyWithTerrainMask))
        {
            return false;
        }

        return Mathf.Abs(landing.y - Bot.Position.y) <= 0.25f;
    }

    /// <summary>
    /// Mirror of the stack on the other side of the doorway (corridor side), so the run crosses the whole opening.
    /// </summary>
    private bool FindRunByPoint(Session s)
    {
        Vector3 axis = Vector3.Cross(s.BotSide, Vector3.up).normalized;
        Vector3 center = s.Center;
        float stackSide = Mathf.Sign(Vector3.Dot(s.Stack - center, axis));
        if (stackSide == 0f)
        {
            stackSide = 1f;
        }

        float halfWidth = Mathf.Max(0.4f, Mathf.Abs(Vector3.Dot(s.Stack - center, axis)) - 0.4f);
        string lastWhy = "noNavmesh";
        // Three lane depths (was 1.1m only): a narrow corridor or a leaf swinging into it blocked the single lane on most
        // doors (8 sims: lane blocked 2-6 times per raid against 1-2 run-bys).
        foreach (float depth in new[] { 1.1f, 0.8f, 1.5f })
        {
            foreach (float extra in new[] { 1.4f, 1.0f, 1.8f })
            {
                Vector3 raw = center + s.BotSide * depth - axis * stackSide * (halfWidth + extra);
                if (!NavMesh.SamplePosition(raw, out NavMeshHit hit, 0.5f, -1))
                {
                    continue;
                }

                if (Vector3.Dot(hit.position - center, s.BotSide) < 0.3f)
                {
                    lastWhy = "farSideOffNavmesh";
                    continue;
                }

                if (!RunByLaneClear(s, s.Stack, hit.position, out lastWhy))
                {
                    continue;
                }

                if (Bot.Mover.CanGoToPoint(hit.position, out NavMeshPath path, true) && PathLength(path) < 9f)
                {
                    s.RunByFar = hit.position;
                    return true;
                }

                lastWhy = "noPath";
            }
        }

        if (ActionObserved != null)
        {
            Record($"door.runBy.noPoint.{lastWhy}");
        }

        return false;
    }

    /// <summary>
    /// The straight run from the stack across the doorway must not hit the open leaf (a door that opens into the
    /// corridor sticks out across it - the bot would run face-first into it, like the "stuck at the door" clip) or
    /// anything else on the navmesh (NavMesh.Raycast: the leaf's carve may not be in yet).
    /// </summary>
    private static bool RunByLaneClear(Session s, Vector3 from, Vector3 to, out string why)
    {
        if (NavMesh.Raycast(from, to, out _, -1))
        {
            why = "laneBlocked";
            return false;
        }

        OpenSegment(s.Door.Link, out Vector3 openA, out Vector3 openB);
        float length = HorizontalDistance(from, to);
        int samples = Mathf.Max(2, Mathf.CeilToInt(length / 0.25f));
        for (int i = 0; i <= samples; i++)
        {
            Vector3 p = Vector3.Lerp(from, to, i / (float)samples);
            if (DistanceToSegmentFlat(p, openA, openB) < 0.55f)
            {
                why = "leafInTheWay";
                return false;
            }
        }

        why = null;
        return true;
    }

    /// <summary>
    /// Try a 0.8 m step first and shorten it when the doorway cannot accommodate it.
    /// </summary>
    private bool TryPrepareStepPeeks(Session s)
    {
        if (!s.PeekPointOk || s.Door.Door == null || s.Door.Door.DoorState != EDoorState.Open)
        {
            return false;
        }

        Vector3 axis = Vector3.Cross(s.BotSide, Vector3.up).normalized;
        Vector3 toward = -System.Math.Sign(Vector3.Dot(s.Stack - s.Center, axis)) * axis;
        for (int attempt = 0; attempt < 3; attempt++)
        {
            float distance = .8f * (1f - .2f * attempt);
            if (
                NavMesh.SamplePosition(s.Stack + toward * distance, out NavMeshHit hit, 0.4f, -1)
                && HorizontalDistance(s.Stack, hit.position) >= 0.4f
                && DoorPanelClearance.CanStandAt(s.Door.Door, hit.position)
            )
            {
                s.StepPoint = hit.position;
                s.StepObservedAt = -1f;
                s.StepPeeksLeft = Random.Range(2, 4);
                s.StepCrouch = Random.value < 0.5f;
                s.StepHoldTime = Random.Range(0.15f, 0.3f);
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Alternate which side of the room the step peeks check (left/right of the room point along the door axis).
    /// </summary>
    private static Vector3 geoAxisOffset(Session s)
    {
        Vector3 side = Vector3.Cross(Vector3.up, s.BotSide).normalized;
        return side * (s.StepPeeksLeft % 2 == 0 ? 1.5f : -1.5f);
    }

    private bool MoveStep(
        Session s,
        Vector3 target,
        bool sprint,
        float stepTime,
        float walkSpeed = 0.75f,
        float arrivalDistance = ARRIVE_DIST
    )
    {
        if (
            s.Step == EStep.MoveToStack
            && !s.ApproachObserved
            && s.NextMoveOrderTime > 0f
            && Bot.Mover.Moving
            && Bot.Player.Velocity.sqrMagnitude > .04f
        )
        {
            s.ApproachObserved = true;
            Record("door.stack.moving");
        }

        if (HorizontalDistance(Bot.Position, target) < arrivalDistance)
        {
            ConfirmResume(s);
            return true;
        }

        if (stepTime > Settings.ApproachMoveLimit)
        {
            End($"moveTimeout:{s.Step}");
            return false;
        }

        // Not getting anywhere (wedged behind a door leaf / against a wall): give up after 2.5s instead of pushing
        // into it for the full 12s (2026-09-27 video: 2.5m to the stack took 12s and ended in moveTimeout).
        if (stepTime < 0.1f || s.ProgressCheckTime <= 0f)
        {
            s.ProgressCheckTime = Time.time + 2.5f;
            s.ProgressCheckPos = Bot.Position;
        }
        else if (Time.time > s.ProgressCheckTime)
        {
            if (HorizontalDistance(Bot.Position, s.ProgressCheckPos) < 0.4f)
            {
                End($"stuck:{s.Step}");
                return false;
            }

            s.ProgressCheckTime = Time.time + 2.5f;
            s.ProgressCheckPos = Bot.Position;
        }

        if (s.NextMoveOrderTime < Time.time)
        {
            s.NextMoveOrderTime = Time.time + 0.75f;
            bool ok = sprint
                ? Bot.Mover.RunToPoint(target, true, ARRIVE_DIST * 0.7f, ESprintUrgency.High)
                : Bot.Mover.WalkToPoint(target, true, arrivalDistance * 0.7f, checkSameWay: arrivalDistance == ARRIVE_DIST);
            if (!ok)
            {
                End($"noPath:{s.Step}");
                return false;
            }

            ConfirmResume(s);
            if (s.IsSupport)
            {
                ObserveSupportPath();
            }
        }

        if (!sprint)
        {
            // Approach at 0.75: at 0.45 a bot needed ~13s for an 8m approach and timed out at the door (second raid
            // test: 5 trap / 2 peek moveTimeouts, one bot restarting on door after door while walking slowly).
            Bot.Mover.SetTargetMoveSpeed(walkSpeed);
        }

        return false;
    }

    private void ConfirmResume(Session s)
    {
        if (!s.ResumeMovePending)
        {
            return;
        }

        s.ResumeMovePending = false;
        Record("door.resume", s);
    }

    /// <summary>Just inside the frame at chest height - where someone stepping out of the room shows up first.</summary>
    private static Vector3 DoorMouth(Session s)
    {
        return s.Center - s.BotSide * 0.4f + Vector3.up * 1.3f;
    }

    private static bool InDoorwayLine(Session s, Vector3 position)
    {
        Vector3 axis = Vector3.Cross(s.BotSide, Vector3.up).normalized;
        return Mathf.Abs(Vector3.Dot(position - s.Center, axis)) < s.HalfWidth + 0.35f;
    }

    /// <summary>
    /// During the run-by: he's heard coming at the doorway (running, the door, a jump, or his footsteps right at the
    /// frame) -> stop the show: off the doorway line at a walk (to whichever end is closer, or stay if already off it),
    /// gun on the frame, hold. SAIN takes the shot the moment he's in sight.
    /// </summary>
    private bool RunByAbort(Session s)
    {
        if (!EnemyComingOut(s, out string heard) && !RoomEnemyAtDoor(s, out heard))
        {
            return false;
        }

        Player.EnableSprint(false);
        Bot.Mover.Stop();
        Vector3 position = Bot.Position;
        if (InDoorwayLine(s, position))
        {
            s.RunByBackTarget = HorizontalDistance(position, s.Stack) <= HorizontalDistance(position, s.RunByFar) ? s.Stack : s.RunByFar;
        }
        else
        {
            s.RunByBackTarget = position;
        }

        Record("door.runBy.abortHeard");
        if (LogOn)
        {
            Log($"{Who()} run-by cut short at {s.Step}: heard {heard} -> off the doorway line, gun on the frame");
        }

        SetStep(EStep.RunBySettle, "heardComingOut");
        return true;
    }

    /// <summary>The room enemy's footsteps (even walking) right at the doorway within the last second.</summary>
    private bool RoomEnemyAtDoor(Session s, out string what)
    {
        what = string.Empty;
        var hearing = s.Enemy?.KnownPlaces.LastHeardPlace;
        if (hearing == null || hearing.TimeSincePositionUpdated > 1f || hearing.SoundType != SAINSoundType.FootStep)
        {
            return false;
        }

        float toDoor = HorizontalDistance(hearing.Position, s.Center);
        if (toDoor > 4f)
        {
            return false;
        }

        what = $"footsteps from {s.Enemy.EnemyName} {toDoor:0.0}m from the door";
        return true;
    }

    private static readonly float[] _angleDepths = { 2.4f, 2.0f, 2.9f };
    private static readonly float[] _angleWidths = { 0.8f, 0.4f, 1.3f };

    /// <summary>
    /// Where to hold after a run-by: on the stack's side of the frame, 2-2.9m back from the doorway and a bit wider than
    /// the frame, with the doorway mouth in clear view - someone stepping out shows up 2-3m in front of the gun instead
    /// of at arm's length beside it - and reachable in a straight line from here.
    /// </summary>
    private bool FindAngleHoldPoint(Session s, out Vector3 point)
    {
        Vector3 axis = Vector3.Cross(s.BotSide, Vector3.up).normalized;
        float side = Mathf.Sign(Vector3.Dot(s.Stack - s.Center, axis));
        Vector3 mouth = DoorMouth(s);
        Vector3 from = Bot.Position;
        foreach (float depth in _angleDepths)
        {
            foreach (float wide in _angleWidths)
            {
                Vector3 raw = s.Center + s.BotSide * depth + axis * side * (s.HalfWidth + wide);
                if (!SampleNav(raw, out Vector3 candidate) || Vector3.Dot(candidate - s.Center, s.BotSide) < 1.4f)
                {
                    continue;
                }

                if (Physics.Linecast(candidate + Vector3.up * 1.4f, mouth, LayersMaskController.HighPolyWithTerrainMask))
                {
                    continue;
                }

                if (NavMesh.Raycast(from, candidate, out _, -1))
                {
                    continue;
                }

                point = candidate;
                return true;
            }
        }

        Record("door.runBy.noAnglePoint");
        point = default;
        return false;
    }

    private static float HorizontalDistance(Vector3 a, Vector3 b)
    {
        a.y = 0f;
        b.y = 0f;
        return (a - b).magnitude;
    }

    /// <summary>
    /// Decides at the frame whether the planned fake is worth doing right now (2026-09-27: fakes fired "out of the
    /// blue" with nobody around to bait, so it looked like a random heal/throw). Only when the room enemy was heard
    /// or located within the last 60s, is within 14m of the door, nobody is running at us, and the bot is at the frame.
    /// </summary>
    private EStep FakeOrHold(Session s)
    {
        if ((!s.WantFakeNade && !s.WantFakeHeal) || (s.Plan is EPlan.Trap or EPlan.Ambush && !Settings.RoomTrapAllowsFeints))
        {
            return EStep.Hold;
        }

        string what = s.WantFakeNade ? "fake grenade" : "fake heal/stim";
        string why = null;
        Enemy enemy = s.Enemy;
        Vector3? known = enemy?.KnownPlaces.LastKnownPosition;
        if (enemy == null || known == null || enemy.TimeSinceLastKnownUpdated > FAKE_MAX_INFO_AGE)
        {
            why = "enemyInfoOld";
        }
        else if (HorizontalDistance(known.Value, s.Center) > FAKE_MAX_ENEMY_DOOR_DIST)
        {
            why = "enemyNotNearDoor";
        }
        else if (EnemyComingOut(s, out string heard))
        {
            why = $"heard({heard})";
        }
        else if (!CloseEnoughForFake(s, what))
        {
            why = "tooFarFromDoor";
        }
        else if (!SafeForFake(s, out string unsafeWhy))
        {
            why = unsafeWhy;
        }

        if (why != null)
        {
            if (LogOn)
            {
                Log($"{Who()} {what} skipped: {why}");
            }

            if (ActionObserved != null)
            {
                Record($"trick.skipped.{why.Split('(')[0]}");
            }

            s.WantFakeNade = false;
            s.WantFakeHeal = false;
            return EStep.Hold;
        }

        return s.WantFakeNade ? EStep.FakeNadeDraw : EStep.FakeHealStart;
    }

    /// <summary>
    /// 2026-09-28 field report: fakes were tried outdoors "because nobody can see me right now" with the whole body in the
    /// open, and the bot died mid-fake. A fake is only safe from real cover: (1) no known enemy has a line of sight to the
    /// bot's chest from where it was last known, (2) indoors, or boxed in (5 of 8 directions blocked within 4m at chest
    /// height - a single wall at your back outdoors doesn't count), (3) not being shot at.
    /// </summary>
    private bool SafeForFake(Session s, out string why)
    {
        if (BotOwner.Memory.IsUnderFire)
        {
            why = "underFire";
            return false;
        }

        Vector3 chest = Bot.Position + Vector3.up * 1.3f;
        var enemies = Bot.EnemyController.KnownEnemies;
        for (int i = 0; i < enemies.Count; i++)
        {
            Enemy e = enemies[i];
            if (e == null)
            {
                continue;
            }

            if (e.IsVisible)
            {
                why = $"exposed({e.EnemyName} visible)";
                return false;
            }

            Vector3? pos = e.KnownPlaces.LastKnownPosition;
            if (pos == null || e.TimeSinceLastKnownUpdated > 30f)
            {
                continue;
            }

            if (!Physics.Linecast(pos.Value + Vector3.up * 1.5f, chest, LayersMaskController.HighPolyWithTerrainMask))
            {
                why = $"exposed(line of sight to {e.EnemyName})";
                return false;
            }
        }

        if (!Bot.Memory.Location.IsIndoors)
        {
            int blocked = 0;
            for (int k = 0; k < 8; k++)
            {
                Vector3 dir = Quaternion.Euler(0f, k * 45f, 0f) * Vector3.forward;
                if (Physics.Raycast(chest, dir, 4f, LayersMaskController.HighPolyWithTerrainMask))
                {
                    blocked++;
                }
            }

            if (blocked < 5)
            {
                why = $"exposed(outdoors, open {8 - blocked}/8 sides)";
                return false;
            }
        }

        why = null;
        return true;
    }

    /// <summary>
    /// Fakes only work right at the frame: the point is that the enemy bolts out at the sound and runs into
    /// the bot's gun a moment later. From further back it's just a noise and the gun isn't up in time.
    /// </summary>
    private bool CloseEnoughForFake(Session s, string what)
    {
        float dist = HorizontalDistance(Bot.Position, s.Center);
        if (dist <= FAKE_MAX_DOOR_DIST)
        {
            return true;
        }

        if (LogOn)
        {
            Log($"{Who()} {what} skipped: {dist:0.0}m from the door (max {FAKE_MAX_DOOR_DIST:0.0}m)");
        }

        Record("trick.tooFarFromDoor");
        return false;
    }

    private bool DrawGrenadeForFake()
    {
        var grenades = BotOwner.WeaponManager?.Grenades;
        if (grenades == null || grenades.ThrowindNow || !grenades.HaveGrenade || !HasReadyWeapon || BlocksItemUse)
        {
            if (LogOn)
            {
                Log($"{Who()} fake grenade skipped: no grenade or already throwing");
            }

            return false;
        }

        grenades.CheckGrenade();
        var nade = grenades.grenade;
        if (nade == null)
        {
            if (LogOn)
            {
                Log($"{Who()} fake grenade skipped: CheckGrenade found none");
            }

            return false;
        }

        var animation = new DoorItemAnimation(nade, Player.HandsController.Item, Time.time + 2.5f);
        _fakeItemAnimation = animation;
        int sourceDoor = _session.Door.Id;
        _putAwayIssuedTime = -100f;
        _nextHolsterAttempt = 0f;
        _lastFakeNadeTime = Time.time;
        Callback<IGrenadeController> callback = result =>
        {
            if (!ReferenceEquals(animation, _fakeItemAnimation) || !Alive())
            {
                return;
            }

            bool ownsHands = animation.CompleteCallback(
                _fakeItemAnimation,
                Player.HandsController?.Item,
                result.Value != null && ReferenceEquals(result.Value, Player.HandsController)
            );
            Record(ownsHands ? "fakeNade.drawn" : "fakeNade.drawFailed", doorId: sourceDoor);
            if (ownsHands && BotOwner.WeaponManager?.Grenades.ThrowindNow == false)
            {
                // The draw sound has played - that was the trick. Put it straight away, whatever step we're in
                // (or if the tactic already ended), so a live grenade never sits in hand.
                var held = Player.HandsController?.Item;
                bool ok = BotOwner.WeaponManager?.Selector?.TakePrevWeapon() == true;
                animation.RecordPutAway(held, ok);
                if (ok)
                {
                    _putAwayIssuedTime = Time.time;
                }

                if (LogOn)
                {
                    Log($"{Who()} fake grenade drawn -> put away at once: TakePrevWeapon={ok}");
                }

                Record(ok ? "fakeNade.putAwayOnLand" : "fakeNade.putAwayOnLandRefused", doorId: sourceDoor);
            }
        };
        Player.SetInHands(nade, callback);
        ObserveHandsWindow(FAKE_NADE_SHOW_TIME + EMERGENCY_WINDOW_AFTER_FAKE);
        return true;
    }

    /// <summary>
    /// Puts the weapon back if a grenade is in hands and no real throw is running. Returns true
    /// when the selector and the restored native weapon are ready.
    /// </summary>
    /// <summary>The bot's player is alive (hands/weapon changes must never be issued to a corpse).</summary>
    private bool Alive()
    {
        return Player != null && Player.HealthController?.IsAlive == true;
    }

    private bool RestoreAfterFeint(Session session)
    {
        return RestoreWeaponIfHoldingGrenade()
            || _fakeItemAnimation?.FeintWeaponRestored(Player.HandsController?.Item, ArmedFirearmInHands, session.FeintInterrupted) == true;
    }

    private bool RestoreWeaponIfHoldingGrenade()
    {
        if (!Alive())
        {
            return false;
        }

        // Field log: the holster step ran while the draw animation was still in progress (hands not a grenade yet),
        // "succeeded" at once, then the draw finished and the bot stood 5s with a live grenade in hand - and SAIN's
        // normal throw logic threw it at the player who rushed in. Wait until the draw has landed (callback) first.
        if (_fakeDrawPending)
        {
            return false;
        }

        if (!(_fakeItemAnimation?.InHands(Player.HandsController?.Item) ?? false) || Player.HandsController is not IGrenadeController)
        {
            bool ready = HasReadyWeapon;
            if (ready)
            {
                _fakeItemAnimation = null;
            }

            return ready;
        }

        var weaponManager = BotOwner.WeaponManager;
        if (weaponManager == null || weaponManager.Grenades.ThrowindNow || weaponManager.Selector.IsChanging)
        {
            return false;
        }

        // The put-away issued in the draw callback is still animating: don't hammer TakePrevWeapon (log showed 3 refusals).
        if (Time.time - _putAwayIssuedTime < 1.5f)
        {
            return false;
        }

        if (_nextHolsterAttempt < Time.time)
        {
            _nextHolsterAttempt = Time.time + 0.2f;
            var held = Player.HandsController?.Item;
            bool ok = weaponManager.Selector.TakePrevWeapon();
            _fakeItemAnimation?.RecordPutAway(held, ok);
            if (LogOn)
            {
                Log($"{Who()} fake grenade put away: TakePrevWeapon={ok}");
            }

            Record(ok ? "fakeNade.putAway" : "fakeNade.putAwayRefused");
        }

        return false;
    }

    private float _nextHolsterAttempt;
    private float _putAwayIssuedTime = -100f;
    private DoorItemAnimation _fakeItemAnimation;

    private bool ArmedFirearmInHands
    {
        get
        {
            return Player.HandsController?.Item is Weapon
                && Player.HandsController is not (IGrenadeController or IMedsController)
                && BotOwner.WeaponManager?.HaveBullets == true;
        }
    }

    private bool HasReadyWeapon
    {
        get { return ArmedFirearmInHands && !BotOwner.WeaponManager.Selector.IsChanging; }
    }

    private bool _fakeDrawPending
    {
        get { return _fakeItemAnimation?.Pending(Time.time) == true; }
    }

    internal bool OwnsIdleSelection
    {
        get { return _fakeItemAnimation != null && (_fakeDrawPending || LiveSession != null && BlocksItemUse); }
    }

    internal bool BlocksItemUse
    {
        get
        {
            if (_fakeItemAnimation == null)
            {
                return false;
            }

            var hands = Player.HandsController?.Item;
            float now = Time.time;
            if (_fakeItemAnimation.Returned(now, hands, HasReadyWeapon))
            {
                _fakeItemAnimation = null;
                return false;
            }

            return _fakeItemAnimation.BlocksUse(now, hands, BotOwner.WeaponManager?.Grenades.ThrowindNow == true);
        }
    }

    private float _lastFakeNadeTime = -100f;

    /// <summary>
    /// The fake grenade is a bluff: for a few seconds after it, SAIN's normal grenade logic must not turn it into
    /// a real throw at whoever reacts to the sound (GrenadeThrowDecider checks this).
    /// </summary>
    public bool RecentFakeGrenade
    {
        get { return Time.time - _lastFakeNadeTime < 8f; }
    }

    /// <summary>
    /// Used when the tactic is interrupted (usually because the enemy just appeared) so the bot
    /// never starts a firefight with a fake grenade still in its hands. Mirrors what
    /// BotGrenadeController.EndAll does after a real throw: TakePrevWeapon, and if that is refused
    /// right now, retry once shortly after.
    /// </summary>
    private void ForceRestoreWeapon()
    {
        var animation = _fakeItemAnimation;
        if (
            animation == null
            || !Alive()
            || Player.HandsController is not IGrenadeController
            || !animation.InHands(Player.HandsController.Item)
        )
        {
            return;
        }

        var weaponManager = BotOwner.WeaponManager;
        if (weaponManager == null || weaponManager.Grenades.ThrowindNow)
        {
            return;
        }

        if (Time.time - _putAwayIssuedTime < 1.5f)
        {
            // Already being put away (fake grenade callback).
            return;
        }

        bool ok = weaponManager.Selector.TakePrevWeapon();
        if (LogOn)
        {
            Log($"{Who()} interrupted with a grenade in hands, TakePrevWeapon={ok}");
        }

        if (!ok)
        {
            BotOwner.AITaskManager.RegisterDelayedTask(
                BotOwner,
                1f,
                () =>
                {
                    if (
                        ReferenceEquals(animation, _fakeItemAnimation)
                        && Alive()
                        && Player.HandsController is IGrenadeController
                        && animation.InHands(Player.HandsController.Item)
                        && !weaponManager.Grenades.ThrowindNow
                    )
                    {
                        bool restored = weaponManager.Selector.TakePrevWeapon();
                        if (LogOn)
                        {
                            Log($"{Who()} retry put away grenade: TakePrevWeapon={restored}");
                        }
                    }
                }
            );
        }
    }

    // ---------------------------------------------------------------- squad / multiple enemies
}
