using System;
using System.Linq;
using System.Reflection;
using EFT;
using EFT.InventoryLogic;
using SAIN;
using SAIN.Components;
using SAIN.Components.PlayerComponentSpace;
using SAIN.Classes.Bot.Sense.Hearing;
using SAIN.Preset.Shared.Enums;
using SAIN.SAINComponent.Classes.EnemyClasses;
using UnityEngine;
using UnityEngine.AI;

namespace PortBaseline;

internal sealed class DevMemoryAndCoverTrial
{
    private static readonly MethodInfo rush = typeof(SAIN.SAINComponent.Classes.Decision.EnemyDecisionClass)
        .GetMethod("shallRushEnemy", BindingFlags.Instance | BindingFlags.NonPublic);
    private int episode = -1;
    private float next, nextPlace, seenAt, cueAt, nextRoute;
    private bool placed, hidden, heard, cancelled, walking;
    private float nextAdsInput;
    internal bool TravelLoweredSights { get; private set; }
    private string seenWeapon;
    private int collider;
    private Vector3 origin, destination;
    private float acceptedAt;
    private float nextSample, nextPlayback;
    private HearingSensor listener;
    private Action<AISoundData,Enemy> onHeard;
    private static readonly FieldInfo playback = typeof(SoundEvent).GetField("IsMovementPlayback",BindingFlags.NonPublic|BindingFlags.Instance);
    private static readonly FieldInfo gait = typeof(SoundEvent).GetField("UseGaitRange",BindingFlags.NonPublic|BindingFlags.Instance);

    internal void Detach()
    {
        if (listener != null && onHeard != null) listener.OnEnemySoundHeard -= onHeard;
        listener = null;
        onHeard = null;
    }

    internal void Tick(int index, string scenario, GameWorld world, DevActors actors, float age,
        Action<Player> protect, Action<string,string,object> record)
    {
        float now = Time.time;
        if (episode != index)
        {
            Detach();
            episode = index;
            nextSample = nextPlayback = 0;
            next = nextPlace = nextRoute = 0;
            placed = hidden = heard = cancelled = walking = false;
            nextAdsInput = 0;
            TravelLoweredSights = false;
            seenWeapon = null;
            collider = 0;
        }
        if (now < next) return;
        next = now + .2f;
        var subject = actors.Usec;
        var hostile = actors.Bear;
        protect(subject);
        protect(hostile);
        bool free = scenario == "heard-and-cover" && (cancelled || age > 15) || scenario == "travel-pair";
        if (!FactoryDoorTrial.HoldLotPair(world, subject, hostile, free) ||
            !SAINEnableClass.GetSAIN(subject.ProfileId,out var bot)) return;
        var enemy = bot.EnemyController.CheckAddEnemy(hostile);
        if (enemy == null) return;
        if (scenario=="travel-pair" && bot.GoalEnemy==enemy && bot.AimDownSightsController.SightsLoweredWhileMoving)
            TravelLoweredSights=true;
        if (scenario == "footstep-pair")
        {
            if (!placed && now >= nextPlace)
            {
                nextPlace = now + 1;
                placed = DevPerceptionAndDecisionTrial.Place(hostile,subject,false,2f,record);
            }
            if (!placed) return;
            if (listener == null)
            {
                listener = bot.Hearing;
                onHeard = (sound, source) =>
                {
                    if (source?.EnemyProfileId != hostile.ProfileId || playback?.GetValue(sound.Sound) is not true) return;
                    record("lot2-step-heard",subject.ProfileId,new {target=source.EnemyProfileId,type=sound.SoundType.ToString(),
                        byGait=gait.GetValue(sound.Sound),baseRange=sound.Sound.Range,volume=sound.Sound.Volume,
                        distance=sound.PlayerDistance,emitted=sound.Sound.TimeCreated,received=Time.time});
                };
                listener.OnEnemySoundHeard += onHeard;
            }
            if (now >= nextPlayback)
            {
                nextPlayback = now + 2f;
                hostile.PlayStepSound();
                record("lot2-step-playback",subject.ProfileId,new {target=hostile.ProfileId,at=now,
                    distance=Vector3.Distance(subject.Position,hostile.Position)});
            }
            return;
        }
        if (scenario == "travel-pair" && now >= nextAdsInput && !bot.AimDownSightsController.SightsLoweredWhileMoving
            && bot.GoalEnemy == enemy && bot.CurrentAction?.GetType().Name == "SeekCoverAction"
            && bot.Mover.ActivePath?.Moving == true && !bot.Mover.Running && !subject.IsSprintEnabled
            && bot.Cover.CoverInUse == null && !bot.BotOwner.ShootData.Shooting && bot.Aim.AimStatus.ToString() == "NoTarget"
            && !bot.AimDownSightsController.AimingDownSights)
        {
            nextAdsInput = now + 5;
            bot.AimDownSightsController.SetADS(true, true);
            record("lot2-controlled-input", subject.ProfileId, new {target=hostile.ProfileId, input="ads-raised-on-native-route",
                physicalAds=bot.BotOwner.WeaponManager.ShootController?.IsAiming});
        }
        if (now >= nextSample)
        {
            nextSample = now + (scenario == "travel-pair" ? .2f : .5f);
            if (scenario == "equipment-memory" && enemy.IsVisible)
            {
                object Limb(EBodyPart part) => enemy.Vision.EnemyParts.Parts.TryGetValue(part,out var limb)
                    ? new {see=limb.CanBeSeen,los=limb.LineOfSight,since=limb.TimeSeen} : null;
                record("lot2-visual-conditions",subject.ProfileId,new {target=hostile.ProfileId,active=enemy.IsCurrentEnemy,
                    personal=enemy.KnownPlaces.LatestIsPersonalSight,visitFlag=enemy.KnownPlaces.LastKnownPlace?.HasSeenPersonal,
                    now,range=enemy.RealDistance,
                    knownAge=enemy.TimeSinceLastKnownUpdated,visibleSince=enemy.Vision.VisibleStartTime,
                    left=Limb(EBodyPart.LeftArm),right=Limb(EBodyPart.RightArm),flashed=bot.Flashed.IsFlashed});
            }
            if (free)
            {
                var activeCover = bot.Cover.CoverPoint_MovingTo;
                record("lot2-travel",subject.ProfileId,new {target=hostile.ProfileId,cover=activeCover?.Collider?.GetInstanceID(),
                    goal=bot.GoalEnemy?.EnemyProfileId, facing=bot.Cover.FacingContactWhileWalking,
                    route=bot.CurrentAction?.GetType().Name,decision=bot.Decision.CurrentCombatDecision.ToString(),
                    sightLowered=bot.AimDownSightsController.SightsLoweredWhileMoving,
                    physicalAds=bot.BotOwner.WeaponManager.ShootController?.IsAiming,speed=subject.Velocity.magnitude,
                    firing=bot.BotOwner.ShootData.Shooting,sprint=subject.IsSprintEnabled,
                    nativeAim=bot.AimDownSightsController.AimingDownSights,aimState=bot.Aim.AimStatus.ToString(),
                    manual=bot.ManualShoot.Reason.ToString(),running=bot.Mover.Running,path=bot.Mover.ActivePath?.Moving,
                    inCover=bot.Cover.CoverInUse!=null,ready=bot.BotOwner.WeaponManager?.HaveBullets,
                    coverRange=activeCover==null ? -1 : Vector3.Distance(subject.Position,activeCover.Position)});
            }
        }
        if (scenario == "equipment-memory")
        {
            if (!placed && now >= nextPlace)
            {
                nextPlace = now + 1;
                placed = DevPerceptionAndDecisionTrial.Place(hostile, subject, false, 5, record);
            }
            if (!placed) return;
            if (!hidden) bot.Steering.LookToPoint(hostile.Position + Vector3.up);
            var clue = enemy.Events.GetObservedOpponent().Weapon;
            var settings = SAINPlugin.LoadedPreset.GlobalSettings.General.OpponentObservations;
            if (seenWeapon == null && enemy.IsVisible && clue.Confidence > 0 &&
                hostile.HandsController?.Item is Weapon weapon && clue.Value == weapon.WeapClass)
            {
                seenWeapon = clue.Value;
                seenAt = now;
                record("lot2-opponent-seen", subject.ProfileId, new { target=hostile.ProfileId, actual=weapon.WeapClass,
                    clue=clue.Value,source=clue.Source,confidence=clue.Confidence,observed=clue.ObservedAt,lifetime=settings.WeaponMemory });
            }
            if (seenWeapon != null && !hidden && now >= nextPlace && now - seenAt > .5f)
            {
                nextPlace = now + 1;
                hidden = DevPerceptionAndDecisionTrial.Place(hostile,subject,true,0,record);
            }
            if (hidden && !enemy.IsVisible && now - seenAt <= settings.WeaponMemory + 8)
                record("lot2-opponent-hidden",subject.ProfileId,new { target=hostile.ProfileId,clue=clue.Value,
                    confidence=clue.Confidence,observed=clue.ObservedAt,lifetime=settings.WeaponMemory });
            return;
        }

        if (scenario != "travel-pair" && !heard && !enemy.IsVisible && Lot35DoorScenarios.Cue(bot,hostile,SAINSoundType.Heal))
        {
            heard = true;
            cueAt = now;
        }
        if (heard && !cancelled && now - cueAt < 5f)
            CheckRush(bot, enemy, now - cueAt, false, record);
        if (heard && !cancelled && now - cueAt >= 1.5f && !enemy.IsVisible &&
            Lot35DoorScenarios.Cue(bot,hostile,SAINSoundType.Sprint))
        {
            cancelled = true;
            CheckRush(bot, enemy, now - cueAt, true, record);
        }
        if (!free || walking) return;
        if (collider != 0 && now - acceptedAt <= 5)
        {
            float travelled = Vector3.Distance(subject.Position,origin);
            float gain = Vector3.Distance(origin,destination) - Vector3.Distance(subject.Position,destination);
            if (travelled >= .8f && gain >= .6f)
            {
                walking = true;
                record("lot2-cover-progress",subject.ProfileId,new {target=hostile.ProfileId,collider,travelled,gain,
                    elapsed=now-acceptedAt,x=subject.Position.x,y=subject.Position.y,z=subject.Position.z});
            }
            return;
        }
        if (now < nextRoute) return;
        nextRoute = now + 6;
        var point = bot.Cover.CoverPoints.FirstOrDefault(p => p.Collider != null && !p.CoverData.IsBad && !p.Spotted &&
            Vector3.Distance(subject.Position,p.Position) > 2 && Vector3.Distance(subject.Position,p.Position) < 20);
        if (point == null || !bot.Mover.GoToCoverPoint(point,false)) return;
        collider = point.Collider.GetInstanceID();
        origin = subject.Position;
        destination = point.Position;
        acceptedAt = now;
        record("lot2-cover-departure",subject.ProfileId,new {target=hostile.ProfileId,collider,
            valid=!point.CoverData.IsBad && !point.Spotted, complete=point.PathData.Path.status == NavMeshPathStatus.PathComplete,
            published=bot.Cover.CoverPoints.Contains(point),range=Vector3.Distance(origin,destination),
            x=destination.x,y=destination.y,z=destination.z});
    }

    private static void CheckRush(BotComponent bot, Enemy enemy, float age, bool afterSprint, Action<string,string,object> record)
    {
        var options = SAINPlugin.LoadedPreset.GlobalSettings.General.HeardOpportunities;
        bool original = options.Enabled;
        var rushSettings = bot.Info.PersonalitySettings.Rush;
        bool eligible = rushSettings.CanRushEnemyReloadHeal;
        bool Evaluate(out string reason)
        {
            var args = new object[]{enemy,null};
            bool accepted = (bool)rush.Invoke(bot.Decision.EnemyDecisions,args);
            reason = args[1] as string;
            return accepted;
        }
        try
        {
            options.Enabled = false;
            bool off = Evaluate(out var reasonOff);
            options.Enabled = true;
            bool on = Evaluate(out var reasonOn);
            var injury = enemy.Events.GetObservedOpponent().Injury;
            record("lot2-heard-rush",bot.ProfileId,new { target=enemy.EnemyProfileId,age,afterSprint,off,on,reasonOff,
                reasonOn,eligible,clue=injury.Source,confidence=injury.Confidence,visible=enemy.IsVisible,
                complete=enemy.Path.PathToEnemyStatus==NavMeshPathStatus.PathComplete,length=enemy.Path.PathLength });
            if (!eligible && !enemy.IsVisible && enemy.Path.PathToEnemyStatus==NavMeshPathStatus.PathComplete)
            {
                rushSettings.CanRushEnemyReloadHeal = true;
                options.Enabled = false;
                off = Evaluate(out reasonOff);
                options.Enabled = true;
                on = Evaluate(out reasonOn);
                record("lot2-eligible-rush",bot.ProfileId,new {target=enemy.EnemyProfileId,age,afterSprint,off,on,reasonOff,reasonOn,
                    clue=injury.Source,confidence=injury.Confidence,visible=enemy.IsVisible,complete=true,length=enemy.Path.PathLength});
            }
        }
        finally { rushSettings.CanRushEnemyReloadHeal = eligible; options.Enabled = original; }
    }
}
