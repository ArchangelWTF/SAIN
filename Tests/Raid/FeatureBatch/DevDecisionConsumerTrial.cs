using System;
using System.Linq;
using System.Reflection;
using EFT;
using EFT.InventoryLogic;
using HarmonyLib;
using SAIN;
using SAIN.Components;
using SAIN.Preset.Shared.Enums;
using SAIN.SAINComponent.Classes.Decision;
using SAIN.SAINComponent.Classes.EnemyClasses;
using UnityEngine;
using UnityEngine.AI;
using Random = UnityEngine.Random;

namespace PortBaseline;

// Real equipment, squad and opposing profile. Only DEV setup, probability and observed cues are directed.
internal sealed class DevDecisionConsumerTrial
{
    private const BindingFlags Methods = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
    private static MethodInfo Method(Type type, string name) => type.GetMethod(name, Methods) ?? throw new MissingMethodException(type.FullName,name);
    private int episode = -1;
    private float next, sampledAt, nextPlacement, nextDiagnostic;
    private bool targetSheltered;
    private bool injured, healed, baselineSeen, bossPlaced, finished, reloadDeferred, reloaded;
    private SelfActionDecisionClass self, treatment;
    private float hpBefore, hpAfter;
    private bool holdAtSelection, nativeAid;
    private int rounds;
    private float shelteredAt;
    private static SelfActionDecisionClass isolated;
    private static BotReload isolatedReload;
    private static bool samplingReload;
    private Harmony dispatchPatch;

    // Reserve only this DEV subject's self-action dispatcher while sampling two real
    // medical decisions. Otherwise its ordinary tick can consume the kit between samples.
    private static bool ReserveDispatcher(SelfActionDecisionClass __instance, ref ESelfActionType Decision, ref bool __result)
    {
        if (!ReferenceEquals(isolated,__instance)) return true;
        Decision=ESelfActionType.None;
        __result=false;
        return false;
    }

    // EFT and SAIN can compete for the same magazine. Let the selected SAIN call query
    // EFT normally while other updates for this subject wait until the measurement ends.
    private static bool ReserveReloadCheck(BotReload __instance, ref bool __result)
    {
        if (!ReferenceEquals(isolatedReload,__instance) || samplingReload) return true;
        __result=false;
        return false;
    }

    private void Reserve(BotComponent bot,BotReload reload)
    {
        if (dispatchPatch!=null) return;
        dispatchPatch=new Harmony("local.dev.portbaseline.medical-window");
        isolated=bot.Decision.SelfActionDecisions;
        isolatedReload=reload;
        dispatchPatch.Patch(AccessTools.Method(typeof(SelfActionDecisionClass),"GetDecision"),
            prefix:new HarmonyMethod(typeof(DevDecisionConsumerTrial),nameof(ReserveDispatcher)));
        var nativeCheck=reload.GetType().GetMethods(Methods).Single(m=>m.Name=="CanReload" && m.GetParameters().Length==3);
        dispatchPatch.Patch(nativeCheck,prefix:new HarmonyMethod(typeof(DevDecisionConsumerTrial),nameof(ReserveReloadCheck)));
    }

    internal void Release()
    {
        if (dispatchPatch==null) return;
        isolated=null;
        isolatedReload=null;
        samplingReload=false;
        dispatchPatch.UnpatchSelf();
        dispatchPatch=null;
    }

    internal void Tick(int index,string variant,GameWorld world, DevActors actors, Action<Player> protect, Action<string,string,object> record)
    {
        if (index != episode)
        {
            Release();
            shelteredAt=0f;
            episode=index;
            next=nextPlacement=sampledAt=nextDiagnostic=0; targetSheltered=false;
            injured=healed=baselineSeen=bossPlaced=finished=reloadDeferred=reloaded=false;
            self=treatment=null; holdAtSelection=nativeAid=false;
            rounds=0;
        }
        if (finished || Time.time<next) return;
        next=Time.time+.35f;
        var subject=actors.Usec;
        var paired=actors.Bear;
        if (subject==null || paired==null || !SAINEnableClass.GetSAIN(subject.ProfileId,out var bot)) return;
        protect(subject); protect(paired);
        if (!FactoryDoorTrial.HoldLotPair(world,subject,paired,false)) return;
        var contact=bot.EnemyController.CheckAddEnemy(paired);
        if (contact==null) return;
        if (!contact.EnemyKnown) Lot35DoorScenarios.Cue(bot,paired,SAINSoundType.FootStep);
        if (!contact.EnemyKnown || !contact.LastKnownPosition.HasValue) return;
        if (variant=="self-action-choice") Care(bot,contact,subject,paired,record);
        else Assault(world,actors,bot,contact,protect,record);
    }

    private void Care(BotComponent bot,Enemy contact,Player subject,Player paired,Action<string,string,object> record)
    {
        self ??= new SelfActionDecisionClass(bot);
        var owner=subject.AIData.BotOwner;
        var weapon=owner.WeaponManager.ShootController?.Item;
        var mag=weapon?.GetCurrentMagazine();
        var reload=owner.WeaponManager.Reload;
        var g=SAINPlugin.LoadedPreset.GlobalSettings.General;
        var personality=bot.Info.Personality;
        bool old=g.AllowTacticalMistakes, had=g.TacticalMistakeChances.TryGetValue(personality,out float oldChance);
        float multiplier=g.TacticalMistakeMultiplier;
        try
        {
            g.AllowTacticalMistakes=true;
            g.TacticalMistakeMultiplier=1;
            g.TacticalMistakeChances[personality]=1;
            Reserve(bot,reload);
            if (!targetSheltered && HideOpponent(paired,subject,record))
            {
                targetSheltered=true;
                shelteredAt=Time.time;
            }
            if (!injured && !reload.Reloading && targetSheltered && Time.time-shelteredAt>=10f)
            {
                var h=subject.ActiveHealthController;
                float coeff=h.DamageCoeff;
                try
                {
                    h.SetDamageCoeff(1);
                    hpBefore=h.GetBodyPartHealth(EBodyPart.LeftArm,false).Current;
                    foreach (var limb in new[] {EBodyPart.LeftArm,EBodyPart.RightArm})
                    {
                        float hp=h.GetBodyPartHealth(limb,false).Current;
                        if (hp>18) h.ChangeHealth(limb,-Mathf.Min(36,hp-18),new());
                    }
                    hpAfter=h.GetBodyPartHealth(EBodyPart.LeftArm,false).Current;
                }
                finally { h.SetDamageCoeff(coeff); }
                injured=hpAfter<hpBefore;
                owner.Medecine.FirstAid.Refresh();
            }
            paired.AIData.BotOwner.ShootData.BlockFor(.65f);
            owner.ShootData.BlockFor(.65f);
            bool carriesAid=subject.Inventory.GetPlayerItems(EPlayerItems.Equipment).Any(i=>i.TemplateId.ToString()=="5755356824597772cb798962");
            if (injured && carriesAid && !healed)
            {
                if (!holdAtSelection)
                {
                    g.AllowTacticalMistakes=false;
                    bool reference=OffersAid(new SelfActionDecisionClass(bot));
                    g.AllowTacticalMistakes=true;
                    if (reference)
                    {
                        treatment=new SelfActionDecisionClass(bot);
                        holdAtSelection=!OffersAid(treatment);
                        if (holdAtSelection) sampledAt=Time.time;
                    }
                }
                else if (Time.time-sampledAt>=1)
                {
                    if (Time.time-sampledAt>=5) holdAtSelection=false;
                    else if (OffersAid(treatment))
                    {
                        healed=nativeAid=true;
                        record("lot2-medical-choice",bot.ProfileId,new {target=contact.EnemyProfileId,
                            hpBefore,hpAfter,carriesAid,urgent=false,baseline="proceed",alternative="wait",after="proceed",
                            seconds=Time.time-sampledAt,nativeFirstAid=nativeAid,nativeBaseline=true,controlledTreatmentOffer=true});
                    }
                }
            }
            if (!reloaded && mag!=null && mag.MaxCount>=8 && !reload.Reloading && owner.WeaponManager.IsReady)
            {
                if (!reloadDeferred)
                {
                    int wanted=Mathf.Max(2,mag.MaxCount/3);
                    while (mag.Count>wanted)
                    {
                        int before=mag.Count;
                        if (!mag.Cartridges.PopToNowhere(subject.InventoryController).Succeeded || mag.Count>=before) break;
                    }
                    rounds=mag.Count;
                }
                float ratio=(float)reload.BulletCount/Mathf.Max(1,reload.MaxBulletCount);
                if (ratio>=.2f && ratio<.8f)
                {
                    // TryReload checks for an actual compatible spare. Probing CanReload here would
                    // consume EFT's 0.5 s cooldown, preventing the production call in this frame.
                    object[] args={owner,reload,contact,ratio,false};
                    bool accepted;
                    samplingReload=true;
                    try { accepted=(bool)Method(typeof(SelfActionDecisionClass),"TryReload").Invoke(self,args); }
                    finally { samplingReload=false; }
                    if (!accepted && (bool)args[4]) reloadDeferred=true;
                    if (accepted && !(bool)args[4] && reloadDeferred)
                    {
                        reloaded=true;
                        record("lot2-reload-choice",bot.ProfileId,new {target=contact.EnemyProfileId,weapon=weapon.Id.ToString(),
                            rounds,capacity=mag.MaxCount,spare=true,ratio,alternative="hold",after="native reload",nativeAccepted=accepted});
                    }
                }
            }
            if (Time.time>=nextDiagnostic && !(healed && reloaded))
            {
                nextDiagnostic=Time.time+5;
                record("lot2-care-setup",bot.ProfileId,new {target=contact.EnemyProfileId,injured,healed,carriesAid,targetSheltered,
                    health=subject.HealthStatus.ToString(),trackedHealth=bot.Memory.Health.HealthStatus.ToString(),holdAtSelection,
                    knownAge=contact.TimeSinceLastKnownUpdated,trackedEnemies=bot.EnemyController.KnownEnemies.Count(),
                    contact.IsVisible,contact.InLineOfSight,seenAgo=contact.TimeSinceSeen,
                    owner.Medecine.FirstAid.Damaged,canHeal=self.CanUseFirstAid,shotAgo=bot.Medical.TimeSinceShot,
                    rounds=mag?.Count,held=reloadDeferred,reloaded,ready=owner.WeaponManager.IsReady,ratio=(float)reload.BulletCount/Mathf.Max(1,reload.MaxBulletCount)});
            }
            finished=healed && reloaded;
            if (finished) Release();
        }
        finally
        {
            g.AllowTacticalMistakes=old;g.TacticalMistakeMultiplier=multiplier;
            if (had) g.TacticalMistakeChances[personality]=oldChance; else g.TacticalMistakeChances.Remove(personality);
        }
    }

    private static bool OffersAid(SelfActionDecisionClass decision)
    {
        object[] args={ESelfActionType.None};
        return (bool)Method(typeof(SelfActionDecisionClass),"StartBotHeal").Invoke(decision,args)
            && (ESelfActionType)args[0]==ESelfActionType.FirstAid;
    }

    internal static bool HideOpponent(Player target,Player subject,Action<string,string,object> record)
    {
        var eye=subject.Position+Vector3.up*1.45f;
        foreach (float radius in new[]{24f,18f,12f,8f})
            for (int i=0;i<24;i++)
            {
                var point=subject.Position+Quaternion.Euler(0,15*i,0)*Vector3.forward*radius;
                if (!NavMesh.SamplePosition(point,out var ground,2.4f,NavMesh.AllAreas) ||
                    !Physics.Linecast(eye,ground.position+Vector3.up*1.45f,LayersMaskController.HighPolyWithTerrainMask,QueryTriggerInteraction.Ignore)) continue;
                target.Teleport(ground.position+Vector3.up*.03f);
                record("lot2-controlled-input",subject.ProfileId,new {target=target.ProfileId,input="contact-withdraws-for-safe-treatment"});
                return true;
            }
        return false;
    }

    private static bool Commitment(BotComponent bot, Enemy enemy,float minRoll,out float roll)
    {
        var before=Random.state;
        try
        {
            int seed=0;
            do { Random.InitState(++seed); roll=Random.value; } while (roll<minRoll);
            Random.InitState(seed);
            return (bool)Method(typeof(SquadDecisionClass),"CommitAssault").Invoke(new SquadDecisionClass(bot),new object[]{enemy});
        }
        finally { Random.state=before; }
    }

    private void Assault(GameWorld world,DevActors actors,BotComponent bot,Enemy paired,Action<Player> protect,Action<string,string,object> record)
    {
        if (!actors.PollDoorActor(world,true,out var status)) return;
        var ally=actors.DoorAlly;
        protect(ally);
        if (!bot.Squad.Members.ContainsKey(ally.ProfileId)) return;
        var decider=bot.Decision.EnemyDecisions;
        var caution=Method(typeof(EnemyDecisionClass),"AssaultCaution");
        if (!baselineSeen)
        {
            double baseline=(double)caution.Invoke(decider,new object[]{paired});
            baselineSeen=baseline==0 && Commitment(bot,paired,.98f,out _);
            if (!baselineSeen) return;
        }
        if (!actors.PollDoorActor(world,false,out status,opposingRole:WildSpawnType.bossBully))
        {
            record("lot2-assault-setup",bot.ProfileId,new {detail=status}); return;
        }
        var boss=actors.DoorThird;
        protect(boss);
        var enemy=bot.EnemyController.CheckAddEnemy(boss);
        if (enemy==null) return;
        if (Time.time>=nextPlacement && !enemy.IsVisible && !enemy.Seen)
        {
            nextPlacement=Time.time+3;
            bossPlaced|=DevPerceptionAndDecisionTrial.Place(boss,actors.Usec,false,5,record);
            bot.Steering.LookToPoint(boss.Position+Vector3.up);
            Lot35DoorScenarios.Cue(bot,boss,SAINSoundType.FootStep);
        }
        if (!(enemy.IsVisible || enemy.Seen) || enemy.LastKnownPosition==null) return;
        double direct=(double)caution.Invoke(decider,new object[]{enemy});
        double cue=(double)caution.Invoke(decider,new object[]{paired});
        bool bossAccepted=Commitment(bot,enemy,.98f,out float roll);
        bool pairedAccepted=Commitment(bot,paired,.98f,out _);
        if (direct<=0 || cue<=0 || bossAccepted || pairedAccepted) return;
        // A low draw still permits commitment on this same real contact.
        var oldState=Random.state;
        bool lowAccepted=false;
        try
        {
            int seed=0;
            do { Random.InitState(++seed); } while (Random.value>.01f);
            Random.InitState(seed);
            lowAccepted=(bool)Method(typeof(SquadDecisionClass),"CommitAssault").Invoke(new SquadDecisionClass(bot),new object[]{enemy});
        }
        finally { Random.state=oldState; }
        if (!lowAccepted) return;
        record("lot2-escort-assault",bot.ProfileId,new {target=paired.EnemyProfileId,boss=boss.ProfileId,role=boss.Profile.Info.Settings.Role.ToString(),
            ally=ally.ProfileId,sharedSquad=true,sawBoss=enemy.Seen || enemy.IsVisible,direct,cue,roll,baselineAccepted=baselineSeen,
            directAccepted=bossAccepted,cueAccepted=pairedAccepted,lowAccepted,controlledOpportunity=true});
        finished=true;
    }
}
