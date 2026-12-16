using System;
using System.IO;
using System.Linq;
using Comfort.Common;
using EFT;
using EFT.Interactive;
using EFT.InventoryLogic;
using Fika.Core.Main.Players;
using Fika.Core.Main.Utils;
using HarmonyLib;
using SAIN;
using SAIN.Components;
using SAIN.Interop;
using UnityEngine;
using UnityEngine.AI;

namespace SainFikaDev;

public sealed partial class NetworkTrial
{
    private static void ObservedSquadThrow(object __instance,BotComponent actor,string stage)
    {
        if(instance==null || !instance.host || !instance.armed) return;
        var state=Traverse.Create(__instance);
        instance.Log("squad-throw-effect",new {stage,actor=actor.ProfileId,human=state.Field("_contact").GetValue<string>(),
            holder=state.Field("_holder").GetValue<BotComponent>()?.ProfileId,item=state.Field("_item").GetValue<string>()});
    }
    private static void RemoteNativeDoor(ObservedPlayer __instance,WorldInteractiveObject door,InteractionResult interactionResult)
    {
        if(instance!=null && instance.host && instance.registry && !__instance.IsAI && door!=null)
            instance.Log("host-human-interaction",new {human=__instance.ProfileId,id=door.Id,action=interactionResult.InteractionType.ToString()});
    }
    private bool registry, armed, latePublished, panelPlaced, requestedFire;
    private static void ReceivedPacket(object __0)
    {
        if (instance == null || !instance.registry) return;
        var packet = Traverse.Create(__0);
        instance.Log("door-packet", new {kind=packet.Field("Kind").GetValue<byte>(), id=packet.Field("Door").GetValue<string>(),
            revision=packet.Field("Revision").GetValue<long>(), session=packet.Field("Session").GetValue<string>()});
    }
    private static bool Provision(BotComponent bot)
    {
        var controller = bot.BotOwner.WeaponManager.Grenades;
        // Use the same frag as the reference raid so the observer can reproduce the shot.
        const string referenceFrag = "58d3db5386f77426186285a0";
        var existing = bot.Player.Inventory.GetPlayerItems(EPlayerItems.Equipment).OfType<ThrowWeap>()
            .FirstOrDefault(g => g.StringTemplateId == referenceFrag);
        if (existing != null)
        {
            controller.SetThrowParams(existing);
            return ReferenceEquals(controller.grenade, existing);
        }
        var item = (ThrowWeap)Singleton<ItemFactory>.Instance.CreateItem(MongoID.Generate(true), referenceFrag, null);
        foreach (var slot in new[] { EquipmentSlot.Pockets, EquipmentSlot.TacticalVest })
        {
            if (bot.Player.Inventory.Equipment.GetSlot(slot)?.ContainedItem is not CompoundItem equipment) continue;
            foreach (var grid in equipment.Grids)
            {
                var cell = grid.FindFreeSpace(item);
                if (cell == null || !grid.AddItemWithoutRestrictions(item,cell).Succeeded) continue;
                controller.SetDirty();
                controller.UpdateCheck();
                controller.SetThrowParams(item);
                instance.Log("dev-grenade-in-inventory",new {id=bot.ProfileId,item=item.Id.ToString(),ready=ReferenceEquals(controller.grenade,item)});
                return ReferenceEquals(controller.grenade,item);
            }
        }
        return false;
    }
    private BotComponent lead, wing;
    private GameObject screen;
    private float nextReport, shotAt, nextState, triggerUntil, aimedAt, screenAt;
    private string remoteId;
    private Vector3 leadSpot, wingSpot;
    private string Signal(string name) => Path.Combine(folder,"registry-"+name+".txt");

    private void RegistryTick(GameWorld world,float now)
    {
        if (!registry || world == null || !string.Equals(world.LocationId,"factory4_day",StringComparison.OrdinalIgnoreCase)) return;
        // A live observer has to survive the loading screen and the door trial.
        if (host)
            foreach (var actor in world.AllAlivePlayersList.OfType<FikaBot>())
                actor.AIData?.BotOwner?.ShootData?.BlockFor(.6f);
        if (host && !latePublished && !File.Exists(Signal("door")))
        {
            var leaf=FindObjectsOfType<Door>().FirstOrDefault(d=>d.GetType()==typeof(Door) && d.DoorState==EDoorState.Shut && d.isActiveAndEnabled && !d.ForceLocalInteraction && !string.IsNullOrEmpty(d.Id));
            if (leaf!=null && FikaBackendUtils.IsServer && DoorMotionNetwork.Ready?.Invoke()==true)
            {
                float shut=leaf.GetAngle(EDoorState.Shut);
                float reverse=shut-Mathf.DeltaAngle(shut,leaf.GetAngle(EDoorState.Open));
                if (DoorMotionNetwork.Align(leaf,EDoorState.Open,reverse))
                {
                    DoorMotionNetwork.Completed(leaf);
                    DoorMotionNetwork.Publish(leaf);
                    latePublished=true;
                    Log("before-arrival",new {id=leaf.Id, angle=reverse, group=FikaBackendUtils.GroupId,
                        remotePresent=world.AllAlivePlayersList.Any(p=>p is ObservedPlayer && !p.IsAI)});
                    File.WriteAllText(Signal("door"),leaf.Id);
                }
            }
        }
        if (!armed || now<nextState) return;
        nextState=now+.2f;
        if (host) RegistrySquad(world,now);
        else RegistryShooter(world,now);
    }

    private static void IntroduceOpponent(BotComponent actor, EFT.IPlayer player)
    {
        var group=actor.BotOwner.BotsGroup;
        if (!group.IsEnemy(player)) group.AddEnemy(player,EBotEnemyCause.initial);
        actor.EnemyController.CheckAddEnemy(player);
    }

    private void RegistrySquad(GameWorld world,float now)
    {
        var remote=world.AllAlivePlayersList.OfType<ObservedPlayer>().FirstOrDefault(p=>!p.IsAI && p.HealthController.IsAlive);
        if (remote==null) return;
        if (lead==null || wing==null || lead.IsDead || wing.IsDead)
        {
            if (lead!=null) return;
            if(now>=nextReport)
            {
                nextReport=now+5;
                foreach(var test in world.AllAlivePlayersList.OfType<FikaBot>())
                    if(SAINEnableClass.GetSAIN(test.ProfileId,out var candidate))
                        Log("available-squad",new {bot=test.ProfileId,role=candidate.Info?.Profile?.WildSpawnType.ToString(),members=candidate.Squad?.Members?.Count,grenade=candidate.BotOwner?.WeaponManager?.Grenades?.HaveGrenade});
            }
            foreach (var b in world.AllAlivePlayersList.OfType<FikaBot>())
            {
                if (!SAINEnableClass.GetSAIN(b.ProfileId,out var candidate) || candidate.IsDead ||
                    candidate.Info?.Profile?.WildSpawnType is not (WildSpawnType.pmcUSEC or WildSpawnType.pmcBEAR) || candidate.Squad?.Members==null) continue;
                var mate=candidate.Squad.Members.Values.FirstOrDefault(x=>x!=null && x!=candidate && x.BotActive && !x.IsDead);
                if (mate==null || !Provision(candidate)) continue;
                // This lane on the upper Factory floor kept a native throw arc clear in the reference raid.
                var referenceOrigin = new Vector3(2.7f, 7.3f, 63.1f);
                if (!NavMesh.SamplePosition(referenceOrigin, out var start, .7f, NavMesh.AllAreas) ||
                    !NavMesh.SamplePosition(new Vector3(-15.28f, 7.34f, 63.1f), out var end, .7f, NavMesh.AllAreas) ||
                    NavMesh.Raycast(start.position, end.position, out _, NavMesh.AllAreas) ||
                    Physics.Linecast(start.position + Vector3.up * 1.4f, end.position + Vector3.up * 1.4f,
                        LayersMaskController.HighPolyWithTerrainMask, QueryTriggerInteraction.Ignore)) continue;
                var first = start.position;
                var playerSpot = end.position;
                var dir=(playerSpot-first).normalized;
                if (!NavMesh.SamplePosition(first+Vector3.Cross(Vector3.up,dir)*2,out var side,1.3f,NavMesh.AllAreas)) continue;
                lead=candidate; wing=mate;remoteId=remote.ProfileId;leadSpot=first;wingSpot=side.position;
                lead.Player.Teleport(leadSpot);wing.Player.Teleport(wingSpot);
                // Keep the witness alive through repeated real shots. Attribution still comes from native damage.
                lead.Player.ActiveHealthController?.SetDamageCoeff(.08f);
                IntroduceOpponent(lead,remote);IntroduceOpponent(wing,remote);
                Log("registry-squad",new {lead=lead.ProfileId,wing=wing.ProfileId,human=remoteId,site=Point(playerSpot),group=FikaBackendUtils.GroupId});
                File.WriteAllLines(Signal("site"),new[]{lead.ProfileId,playerSpot.x.ToString("R",System.Globalization.CultureInfo.InvariantCulture),playerSpot.y.ToString("R",System.Globalization.CultureInfo.InvariantCulture),playerSpot.z.ToString("R",System.Globalization.CultureInfo.InvariantCulture)});
                break;
            }
        }
        if (lead==null) return;
        if (panelPlaced && now-screenAt>18f && !lead.BotOwner.WeaponManager.Grenades.ThrowindNow)
        {
            Destroy(screen); panelPlaced=false;screenAt=now;
            if(File.Exists(Signal("cover"))) File.Delete(Signal("cover"));
        }
        foreach (var bot in new[]{lead,wing})
        {
            var spot=bot==lead?leadSpot:wingSpot;
            bot.BotOwner.ShootData.BlockFor(.5f);
            bot.Mover.PauseMovement(.5f);
            if (panelPlaced && bot.Mover.Running) bot.Mover.Stop();
            if ((bot.Position-spot).sqrMagnitude>1) bot.Player.Teleport(spot);
            bot.Steering.LookToPoint(remote.Position+Vector3.up);
            var e=bot.GoalEnemy;
            if (e==null || e.EnemyProfileId!=remoteId) continue;
            bool fired=e.Status.ShotMeRecently||e.Status.ShotAtMeRecently;
            Log("remote-contact",new {bot=bot.ProfileId,human=e.EnemyProfileId,ai=e.IsAI,visible=e.IsVisible,los=e.InLineOfSight,hit=e.Status.ShotMeRecently,nearShot=e.Status.ShotAtMeRecently});
            if (fired && !panelPlaced && now-screenAt>3f && (remote.Position-leadSpot).sqrMagnitude>40)
            {
                var direction=Vector3.ProjectOnPlane(remote.Position-leadSpot,Vector3.up);
                screen=new GameObject("DEV remote contact obstruction");
                screen.layer=LayerMask.NameToLayer("HighPolyCollider");
                screen.transform.SetPositionAndRotation(Vector3.Lerp(leadSpot,remote.Position,.63f)+Vector3.up,Quaternion.LookRotation(direction));
                screen.AddComponent<BoxCollider>().size=new Vector3(4f,2.1f,.15f);
                Physics.SyncTransforms();panelPlaced=true;screenAt=now;
                File.WriteAllText(Signal("cover"),bot.ProfileId);
                Log("remote-obstructed",new {bot=bot.ProfileId,human=remoteId});
            }
            if (panelPlaced && e.EnemyKnown && !e.IsVisible && !e.InLineOfSight)
            {
                bool accepted=bot.Grenade.GrenadeThrowDecider.GetDecision(e,out var reason);
                if (!accepted) PrepareFilmArc(now,bot);
                Log("remote-native-request",new {bot=bot.ProfileId,human=remoteId,accepted,reason,throwing=bot.BotOwner.WeaponManager.Grenades.ThrowindNow,
                    actualItem=bot.BotOwner.WeaponManager.Grenades.grenade?.Id.ToString(),self=bot.Decision.CurrentSelfDecision.ToString(),
                    known=e.EnemyKnown,eligible=bot.Info.FileSettings.Core.CanGrenade});
            }
        }
    }

    private float filmReadyAt;
    private float nextArc;
    private static readonly AIGreandeAng[] TestAngles = [AIGreandeAng.ang15, AIGreandeAng.ang25, AIGreandeAng.ang35, AIGreandeAng.ang45];
    private static readonly System.Reflection.MethodInfo RequestPrepared = AccessTools.Method(
        typeof(SAIN.SAINComponent.Classes.WeaponFunction.GrenadeThrowDecider), "TryThrowGrenade");

    // R48 checks remote attribution after a native request. G01's choice of arc has its own trials.
    // Once the observer is filming, a physical arc can also be supplied as an explicit test stimulus.
    private void PrepareFilmArc(float now, BotComponent actor)
    {
        if (actor!=lead || !File.Exists(Signal("film")) || actor.GoalEnemy?.EnemyProfileId != remoteId) return;
        if (filmReadyAt<=0) filmReadyAt=now+20;
        if (now<filmReadyAt || now<nextArc || now-screenAt>12) return;
        nextArc=now+.65f;
        var enemy=actor.GoalEnemy;
        if (!(enemy.Status.ShotMeRecently || enemy.Status.ShotAtMeRecently) || !enemy.LastKnownPosition.HasValue) return;
        var grenades=actor.BotOwner.WeaponManager.Grenades;
        if (grenades.ThrowindNow || grenades.grenade==null) return;
        var decider=actor.Grenade.GrenadeThrowDecider;
        if (grenades.ReadyToThrow && grenades.AIGreanageThrowData!=null && grenades.AIGreanageThrowData.IsUpToDate()
            && (bool)RequestPrepared.Invoke(decider,null)) return;
        var target=enemy.LastKnownPosition.Value;
        foreach (var angle in TestAngles)
        {
            var solution=AIGrenadeHelper.CanThrowGrenade2(actor.Transform.WeaponData.WeaponRoot,
                target+Vector3.up*.25f,grenades.MaxPower*.9f,angle,-1f,0f);
            if (solution==null || !solution.CanThrow || !float.IsFinite(solution.Force) || solution.Force<=0) continue;
            if (grenades.SetThrowData(solution))
            {
                bool ready = grenades.ReadyToThrow;
                bool accepted = ready && (bool)RequestPrepared.Invoke(decider,null);
                Log("dev-native-arc",new {id=actor.ProfileId,human=remoteId,angle=angle.ToString(),force=solution.Force,
                    ready,accepted,grenade=grenades.grenade?.StringTemplateId});
            }
            break;
        }
    }

    private void RegistryShooter(GameWorld world,float now)
    {
        var p=world.MainPlayer;
        if (p?.HandsController is not Player.FirearmController gun || !File.Exists(Signal("site"))) return;
        if (requestedFire && now>=triggerUntil) {gun.SetTriggerPressed(false);requestedFire=false;}
        if (File.Exists(Signal("cover"))) return;
        var values=File.ReadAllLines(Signal("site"));
        if (values.Length!=4) return;
        var target=world.GetAlivePlayerByProfileID(values[0]);
        if (target==null) return;
        var culture=System.Globalization.CultureInfo.InvariantCulture;
        var place=new Vector3(float.Parse(values[1],culture),float.Parse(values[2],culture),float.Parse(values[3],culture));
        if ((p.Position-place).sqrMagnitude>2) { p.Teleport(place); aimedAt=now; }
        var dir=(target.Position+Vector3.up*.62f-gun.FireportPosition).normalized;
        p.MovementContext.Rotation=new Vector2(Mathf.Atan2(dir.x,dir.z)*Mathf.Rad2Deg,-Mathf.Asin(dir.y)*Mathf.Rad2Deg);
        if (now>=nextReport)
        {
            nextReport=now+3;
            Log("shooter-aim",new {dot=Vector3.Dot(gun.WeaponDirection,dir),gun=gun.Item.Id.ToString(), site=Point(p.Position),target=target.ProfileId});
        }
        if (now-aimedAt<1 || now<shotAt || Vector3.Dot(gun.WeaponDirection,dir)<.96f) return;
        shotAt=now+3;triggerUntil=now+.08f;requestedFire=true;
        gun.SetTriggerPressed(true);
        Log("client-trigger",new {human=p.ProfileId,target=target.ProfileId,distance=Vector3.Distance(p.Position,target.Position),dot=Vector3.Dot(gun.WeaponDirection,dir)});
    }
}
