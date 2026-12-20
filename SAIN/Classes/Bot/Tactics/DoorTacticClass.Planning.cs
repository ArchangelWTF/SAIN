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
    private sealed class Session
    {
        private string _activeReason;
        private EPlan _reasonPlan;
        private EStep _reasonStep;

        public string ActiveReason
        {
            get
            {
                if (_activeReason == null || _reasonPlan != Plan || _reasonStep != Step)
                {
                    _reasonPlan = Plan;
                    _reasonStep = Step;
                    _activeReason = $"active:{Plan}/{Step}";
                }

                return _activeReason;
            }
        }

        public bool ApproachObserved;
        public bool RunBySprintObserved;
        public EPlan Plan;
        public Enemy Enemy;
        public DoorDataStruct Door;
        public Vector3 Center;
        public Vector3 BotSide;
        public Vector3 InsidePoint;
        public Vector3 Stack;
        public Vector3 PeekPoint;
        public bool WantFakeNade;
        public bool WantFakeHeal;
        public bool FakeHealStarted;
        public float HoldTime;
        public float HoldPose;
        public EStep FirstStep;
        public bool ResumeMovePending;
        public EStep Step;
        public float StartTime;
        public float StepStartTime;
        public float NextMoveOrderTime;
        public bool Jumped;
        public bool JumpedBack;
        public bool OpenAttempted;
        public bool NeedsOpenForPeek;
        public bool FakeNadeDrawn;
        public int StepPeeksLeft;
        public int PeekStyle; // 0 = undecided, 1 = jump peek, 2 = run-by
        public Vector3 RunByFar;
        public Vector3 StepPoint;
        public bool StepCrouch;
        public bool StepDeparted;
        public float StepObservedAt = -1f;
        public float RunByArrivedAt = -1f;
        public float StepHoldTime;
        public float ProgressCheckTime;
        public Vector3 ProgressCheckPos;
        public bool PeekPointOk;
        public EDoorState DoorStateAtHoldStart;
        public Vector3? LookTarget;
        public Vector3? HoldLook;
        public bool IsSupport;
        public BotComponent Leader;
        public Vector3 OverwatchPoint;
        public float LeaderGoneTime = -1f;
        public bool ClearReal;
        public bool FeintInterrupted;
        public int ClearFakesLeft;
        public float ClearNextAt;
        public Vector3 RushPoint;
        public Vector3 RushLook;
        public bool FledOwnNade;
        public bool FromHold;
        public bool FromSearch;
        public float HalfWidth;
        public bool RushPathChecked;
        public bool RunByBackToAngle;
        public Vector3 RunByBackTarget;
        public readonly HashSet<string> SupportIds = new();
    }

    private Session BuildSession(
        EPersonality personality,
        Enemy enemy,
        DoorGeometry geo,
        bool holdStance,
        out string reason,
        bool searchClear = false
    )
    {
        bool testMode = Settings.TestModeAllPmcGigaChad && Bot.Info.Profile.IsPMC;
        bool doorOpen = geo.Data.Door.DoorState == EDoorState.Open;
        var grenades = BotOwner.WeaponManager?.Grenades;
        bool haveNade = grenades != null && grenades.HaveGrenade;

        var s = new Session
        {
            Enemy = enemy,
            Door = geo.Data,
            Center = geo.Center,
            BotSide = geo.BotSide,
            HalfWidth = geo.HalfWidth,
            InsidePoint = geo.Center - geo.BotSide * 1.5f + Vector3.up * 1.2f,
            StartTime = Time.time,
        };

        // Stack beside the frame on the bot's side, on whichever edge is closer to the bot.
        float side = Mathf.Sign(Vector3.Dot(Bot.Position - geo.Center, geo.Axis));
        if (side == 0f)
        {
            side = 1f;
        }

        Vector3 mouth = geo.Center + geo.BotSide * .65f + Vector3.up * 1.2f;
        bool retainHold = holdStance && CanHoldFromHere(geo, mouth);
        if (retainHold)
        {
            s.Stack = Bot.Position;
        }
        else if (!FindStackPoint(geo, side, out s.Stack))
        {
            bool nav = NavMesh.SamplePosition(geo.Center + geo.BotSide * STACK_DEPTH, out NavMeshHit near, 3f, -1);
            if (LogOn)
            {
                Log(
                    $"{Who()} no stack point at door {geo.Data.Id}: center y={geo.Center.y:0.00} linkMid y={geo.Data.Link.MidClose.y:0.00} "
                        + $"bottomY={geo.Data.Link.BottomY:0.00} width={geo.HalfWidth * 2f:0.00} nearestNav={(nav ? $"{(near.position - (geo.Center + geo.BotSide * STACK_DEPTH)).magnitude:0.00}m away" : "none within 3m")}"
                );
            }

            reason = "noStackPointOnNavmesh";
            return null;
        }

        bool peekPointOk = SampleOnBotSide(geo.Center + geo.BotSide * PEEK_DEPTH, geo, out s.PeekPoint);
        s.PeekPointOk = peekPointOk;

        if (holdStance)
        {
            if (personality == EPersonality.Rat)
            {
                s.Plan = EPlan.Ambush;
                s.FirstStep = EStep.MoveToStack;
                s.HoldTime = Random.Range(40f, 80f);
                s.HoldPose = 0.2f;
            }
            else
            {
                BuildTrap(s);
                s.HoldTime = personality == EPersonality.SnappingTurtle ? Random.Range(30f, 60f) : Random.Range(15f, 35f);
                s.HoldPose = personality == EPersonality.SnappingTurtle ? 0.4f : 0.7f;
                float holdFake =
                    personality switch
                    {
                        EPersonality.GigaChad => Settings.GigaChadFakeTrickChance,
                        EPersonality.Chad => Settings.ChadFakeTrickChance,
                        EPersonality.Normal => Settings.NormalFakeTrickChance,
                        _ => 0f,
                    } / 100f;
                bool holdTrick = Random.value < (testMode ? 1f : holdFake);
                bool holdNadeOk = Settings.FakeGrenade && haveNade;
                s.WantFakeHeal = holdTrick && CanFakeHeal() && (!holdNadeOk || Random.value * 100f < Settings.FakeMedicalPreference);
                s.WantFakeNade = holdTrick && !s.WantFakeHeal && holdNadeOk;
            }

            s.HoldLook = mouth;
            if (retainHold)
            {
                s.FirstStep = EStep.Hold;
                s.HoldPose = Bot.Mover.Pose.PoseValue.TargetValue;
            }

            reason = string.Empty;
            return s;
        }

        if (searchClear)
        {
            // Going in anyway (search) - the only question is how: fakes / grenade / dash.
            BuildClear(s, geo, enemy, haveNade, doorOpen, true);
            reason = string.Empty;
            return s;
        }

        EPlan pushPick = EPlan.None;
        bool normalPeeker = personality == EPersonality.Normal && Bot.Info.Profile.IsPMC;
        if (personality == EPersonality.GigaChad || personality == EPersonality.Chad || normalPeeker)
        {
            pushPick = PickPushPlan(personality, enemy, geo, peekPointOk, haveNade);
        }

        bool clearPersonality =
            personality == EPersonality.Wreckless || (personality == EPersonality.Normal && !normalPeeker) || pushPick == EPlan.Clear;
        if (Settings.RoomClear && clearPersonality)
        {
            BuildClear(s, geo, enemy, haveNade, doorOpen);
            reason = string.Empty;
            return s;
        }

        switch (personality)
        {
            case EPersonality.GigaChad:
            case EPersonality.Chad:
            case EPersonality.Normal: // only a PMC Normal whose pick was Peek gets here (else Clear above, or base chance 0)
                // Shut door: opened first from the stack point beside the frame, out of the room's line of sight.
                bool peekAllowed = Settings.JumpPeek && peekPointOk;
                bool trapAllowed = personality == EPersonality.GigaChad && Settings.RoomTrap;
                if (peekAllowed && (!trapAllowed || pushPick == EPlan.Peek))
                {
                    s.Plan = EPlan.Peek;
                    s.FirstStep = EStep.MoveToStack;
                    s.NeedsOpenForPeek = !doorOpen;
                    float fakeChance = testMode
                        ? 1f
                        : (
                            personality == EPersonality.GigaChad ? Settings.GigaChadFakeTrickChance
                            : personality == EPersonality.Normal ? Settings.NormalFakeTrickChance
                            : Settings.ChadFakeTrickChance
                        ) / 100f;
                    bool trick = Random.value < fakeChance;
                    bool nadeOk = Settings.FakeGrenade && haveNade;
                    s.WantFakeHeal = trick && CanFakeHeal() && (!nadeOk || Random.value * 100f < Settings.FakeMedicalPreference);
                    s.WantFakeNade = trick && !s.WantFakeHeal && nadeOk;
                    s.HoldTime = Random.Range(3f, 6f);
                    s.HoldPose = 0.8f;
                }
                else if (trapAllowed)
                {
                    BuildTrap(s);
                    s.HoldTime = Random.Range(20f, 40f);
                    s.HoldPose = 0.7f;
                    s.WantFakeHeal = CanFakeHeal() && Random.value < Settings.GigaChadTrapFakeHealChance / 100f;
                    // Trap holders fake too: grenade draw sound right at the frame, gun straight back up.
                    s.WantFakeNade =
                        !s.WantFakeHeal
                        && Settings.FakeGrenade
                        && haveNade
                        && Random.value < (testMode ? 1f : Settings.GigaChadFakeTrickChance / 100f);
                }
                else
                {
                    reason = "tacticsDisabledForPersonality";
                    return null;
                }

                break;

            case EPersonality.SnappingTurtle:
                if (!Settings.RoomTrap)
                {
                    reason = "roomTrapDisabled";
                    return null;
                }

                BuildTrap(s);
                s.HoldTime = Random.Range(45f, 90f);
                s.HoldPose = 0.4f;
                break;

            case EPersonality.Rat:
                if (!Settings.RoomTrap)
                {
                    reason = "roomTrapDisabled";
                    return null;
                }

                s.Plan = EPlan.Ambush;
                s.FirstStep = EStep.MoveToStack;
                s.HoldTime = Random.Range(60f, 120f);
                s.HoldPose = 0.2f;
                break;

            default:
                reason = "personalityNoTactics";
                return null;
        }

        reason = string.Empty;
        return s;
    }

    /// <summary>
    /// Hold the door from beside the frame. The door is left as it is: closing it and then running off with a
    /// door grenade was removed (field test: bots "closed the door and ran far away" for no visible reason).
    /// </summary>
    /// <summary>
    /// GigaChad/Chad: clear the room, info peek, or trap the door - weighted by the situation (user 2026-09-29: "why this
    /// move, here?"), logged with the reasons:
    ///   clear - he's gone quiet in there (stalemate), he's weak, mates are close to back it up, we're healthy with ammo;
    ///   peek  - we don't really know where he is (info a few seconds old, not deep in the room) -> get eyes first;
    ///   trap  - he's likely to come out (heard moving toward the door) or we're hurt / low on ammo (GigaChad only).
    /// </summary>
    private EPlan PickPushPlan(EPersonality personality, Enemy enemy, DoorGeometry geo, bool peekPointOk, bool haveNade)
    {
        var why = LogOn ? new System.Text.StringBuilder() : null;
        float quiet = enemy.TimeSinceLastKnownUpdated;
        var health = Bot.Memory.Health.HealthStatus;
        float ammo = SAINBotSuppressClass.CalcAmmoRatio(BotOwner, out _);
        float wClear = Settings.RoomClear ? Settings.RoomClearChance / 45f : 0f;
        float wPeek = Settings.JumpPeek && peekPointOk ? Settings.GigaChadPeekChance / 55f : 0f;
        float wTrap = personality == EPersonality.GigaChad && Settings.RoomTrap ? (100f - Settings.GigaChadPeekChance) / 45f : 0f;
        if (quiet >= 10f && wClear > 0f)
        {
            wClear += 1.5f;
            why?.Append($"he's been quiet {quiet:0}s (stalemate) -> clear; ");
        }

        float weakness = EnemyWeakness.Score(Bot, enemy);
        if (weakness >= 0.5f && wClear > 0f)
        {
            wClear += 1f;
            why?.Append($"he's weak -> clear; ");
        }

        int mates = 0;
        var members = Bot.Squad?.Members;
        if (members != null)
        {
            foreach (var m in members.Values)
            {
                if (m != null && !ReferenceEquals(m, Bot) && !m.IsDead && (m.Position - geo.Center).magnitude < 15f)
                {
                    mates++;
                }
            }
        }

        if (mates > 0 && wClear > 0f)
        {
            wClear += 0.7f * mates;
            why?.Append($"{mates} mate(s) close to back it up -> clear; ");
        }

        if (health != ETagStatus.Healthy || ammo < 0.5f)
        {
            wClear *= 0.3f;
            wPeek *= 0.7f;
            if (wTrap > 0f)
            {
                wTrap += 1.5f;
            }

            why?.Append("hurt/low ammo -> hold, don't push; ");
        }

        if (quiet >= 2f && quiet < 10f && geo.EnemyDepth < 3f && wPeek > 0f)
        {
            wPeek += 1f;
            why?.Append("not sure where he is -> peek first; ");
        }

        var hearing = enemy.KnownPlaces.LastHeardPlace;
        if (
            hearing != null
            && hearing.TimeSincePositionUpdated < 3f
            && (hearing.SoundType == SAINSoundType.FootStep || hearing.SoundType == SAINSoundType.Sprint)
            && (hearing.Position - geo.Center).magnitude < 5f
            && wTrap > 0f
        )
        {
            wTrap += 1.5f;
            why?.Append("he's moving by the door -> trap it; ");
        }

        float total = wClear + wPeek + wTrap;
        if (total <= 0f)
        {
            return EPlan.None;
        }

        float roll = Random.value * total;
        EPlan pick =
            roll < wClear ? EPlan.Clear
            : roll < wClear + wPeek ? EPlan.Peek
            : EPlan.Trap;
        if (why != null)
        {
            Log(
                $"{Who()} door plan {pick} (weights clear {wClear:0.0} / peek {wPeek:0.0} / trap {wTrap:0.0}) because: {(why.Length > 0 ? why.ToString() : "nothing special")}"
            );
        }

        if (ActionObserved != null)
        {
            Record($"door.pick.{pick}");
        }

        return pick;
    }

    private void BuildClear(Session s, DoorGeometry geo, Enemy enemy, bool haveNade, bool doorOpen, bool searching = false)
    {
        s.Plan = EPlan.Clear;
        s.FirstStep = EStep.MoveToStack;
        s.NeedsOpenForPeek = !doorOpen;
        // Situation-weighted (user 2026-09-29: "weight each move by the situation, and say why"):
        //   grenade - he's gone quiet in there (camping), deep in the room, or holding right behind the door;
        //   dash    - he's moving/repositioning (not set up yet), weak, or we're a healthy pusher;
        //   fakes   - more when he's camping (bait him out / keep him guessing), none when he's on the move.
        var hearing = enemy.KnownPlaces.LastHeardPlace;
        bool moving =
            hearing != null
            && hearing.TimeSincePositionUpdated < 2f
            && (hearing.SoundType == SAINSoundType.FootStep || hearing.SoundType == SAINSoundType.Sprint);
        bool camping = !moving && enemy.TimeSinceLastKnownUpdated > 3f;
        float weakness = EnemyWeakness.Score(Bot, enemy);
        var health = Bot.Memory.Health.HealthStatus;
        bool healthy = health == ETagStatus.Healthy;
        var why = LogOn ? new System.Text.StringBuilder() : null;
        bool allowFakes = Settings.FakeGrenade && Settings.RoomClearAllowsFeints && (!searching || Settings.SearchRoomClearAllowsFeints);
        (s.ClearReal, s.ClearFakesLeft) = DoorClearChoice.Choose(
            haveNade,
            Settings.RoomClearGrenadeChance,
            geo.EnemyDepth,
            camping,
            moving,
            weakness,
            healthy,
            Bot.Info.PersonalitySettings.Rush.CanRushEnemyReloadHeal,
            allowFakes,
            static () => Random.value,
            why
        );
        if (why != null)
        {
            Log($"{Who()} room clear: {(s.ClearReal ? "grenade then dash" : "dash")} after {s.ClearFakesLeft} fake(s). {why}");
        }

        s.HoldTime = Random.Range(2f, 4f);
        s.HoldPose = 1f;
        // Dash point: 3m into the room, stepped 1m away from the side the enemy was last known on so the bot doesn't
        // land on top of him and has an angle on his corner.
        Vector3? known = enemy.KnownPlaces.LastKnownPosition;
        float away = 0f;
        if (known != null)
        {
            away = -Mathf.Sign(Vector3.Dot(known.Value - geo.Center, geo.Axis));
        }

        Vector3 raw = geo.Center - geo.BotSide * 3f + geo.Axis * away;
        s.RushPoint = SampleNav(raw, out Vector3 point) ? point : geo.Center - geo.BotSide * 2f;
        s.RushLook = known != null ? known.Value + Vector3.up * 1.2f : s.InsidePoint;
    }

    private bool CanHoldFromHere(DoorGeometry geo, Vector3 mouth)
    {
        OpenSegment(geo.Data.Link, out var a, out var b);
        return DistanceToSegmentFlat(Bot.Position, a, b) >= .8f
            && DoorPanelClearance.CanStandAt(geo.Data.Door, Bot.Position)
            && !Physics.Linecast(
                Bot.Transform.EyePosition,
                mouth,
                LayersMaskController.HighPolyWithTerrainMask,
                QueryTriggerInteraction.Ignore
            )
            && !Physics.Linecast(
                Bot.Transform.WeaponRoot,
                mouth,
                LayersMaskController.HighPolyWithTerrainMask,
                QueryTriggerInteraction.Ignore
            );
    }

    private static void BuildTrap(Session s)
    {
        s.Plan = EPlan.Trap;
        s.FirstStep = EStep.MoveToStack;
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

    // ---------------------------------------------------------------- execution

    /// <summary>
    /// Advances the running tactic. Called from DoorTacticAction.Update.
    /// </summary>
}
