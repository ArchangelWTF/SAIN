using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using EFT;
using EFT.Interactive;
using HarmonyLib;
using SAIN;
using SAIN.Components;
using SAIN.Interop;
using SAIN.Models.Enums;
using SAIN.Models.Structs;
using SAIN.Preset.Shared.Enums;
using SAIN.Preset.Shared.Models.Preset.Personalities;
using SAIN.SAINComponent.Classes.EnemyClasses;
using UnityEngine;
using UnityEngine.AI;

namespace PortBaseline;

// Only sets up a disposable DEV group and sensory inputs. Every recorded action comes from the live brain.
internal sealed class DevSquadMapTrial
{
    private int episode = -1, cursor;
    private float next, nextCue, nextReport;
    private SpatialAudioRoom[] rooms;
    private NavMeshDoorLink[] doors;
    private Player movedPlayer;
    private Player parkedOpponent;
    private BotComponent humanLead, humanWing;
    private float? maneuverChance;
    private bool previousCrossfire;
    private Vector3 savedPosition, targetPosition, crossingPoint, leadStart, wingStart;
    private float nextAdmission;
    private GameObject sightScreen;
    private readonly HashSet<string> siegeSightings = new();
    private static readonly MethodInfo SelectCombat = AccessTools.Method(
        typeof(SAIN.SAINComponent.Classes.Decision.BotDecisionManager), "SetDecisions");
    internal bool RecordingReady { get; private set; }
    internal static bool Supports(string variant) => variant is "squad-position" or "squad-mixed" or "squad-building" or "squad-human" or "squad-yield" or "squad-entrance";

    internal static string CameraAction(string variant) => variant switch
    {
        "squad-position" => "Squad maneuver",
        "squad-building" => "Squad siege",
        "squad-human" => "Squad throw",
        "squad-entrance" => "Secondary entrance",
        _ => null
    };

    internal void RestorePlayer()
    {
        if (sightScreen != null)
        {
            sightScreen.SetActive(false);
            UnityEngine.Object.Destroy(sightScreen);
            sightScreen = null;
        }
        if (movedPlayer != null && movedPlayer.ProfileId == "6b0fd1c2e98f4606f4a332e6")
        {
            foreach (var member in new[]{humanLead,humanWing})
            {
                if (member==null || member.IsDead || member.BotOwner.BotsGroup==null) continue;
                Forget(member,movedPlayer);
                if (parkedOpponent!=null && parkedOpponent.HealthController?.IsAlive==true &&
                    !member.BotOwner.BotsGroup.IsEnemy(parkedOpponent))
                    member.BotOwner.BotsGroup.AddEnemy(parkedOpponent,EBotEnemyCause.initial);
            }
            movedPlayer.Teleport(savedPosition);
        }
        movedPlayer = null;
        parkedOpponent=null;
        humanLead=humanWing=null;
        if (maneuverChance.HasValue)
        {
            var tuning=SAINPlugin.LoadedPreset.GlobalSettings.General.SquadCombat;
            tuning.ManeuverChance=maneuverChance.Value;
            tuning.Crossfire=previousCrossfire;
            maneuverChance=null;
        }
    }

    private static void Forget(BotComponent bot,Player p)
    {
        bot.BotOwner.BotsGroup.RemoveEnemy(p);
        bot.BotOwner.Memory.DeleteInfoAboutEnemy(p);
        bot.EnemyController.RemoveEnemy(p.ProfileId);
    }

    internal void Tick(int index, string variant, GameWorld world, DevActors actors, Action<Player> protect, Action<string,string,object> record)
    {
        if (episode != index)
        {
            RestorePlayer();
            episode = index;
            RecordingReady = false;
            next = nextCue = nextReport = nextAdmission = 0;
            cursor = 0;
            rooms = null;
            doors = null;
            siegeSightings.Clear();
        }
        float now = Time.time;
        if (now < next || actors.Usec is not { } lead || actors.Bear is not { } opponent) return;
        next = now + .15f;
        protect(lead); protect(opponent);
        opponent.AIData.BotOwner.ShootData.BlockFor(.5f);
        if (!actors.PollDoorActor(world,true,out var reason) || actors.DoorAlly is not { } wing)
        {
            if (now >= nextReport) { record("lot4-squad-setup",lead.ProfileId,new {variant,reason}); nextReport=now+3; }
            return;
        }
        protect(wing);
        if (!SAINEnableClass.GetSAIN(lead.ProfileId,out var a) || !SAINEnableClass.GetSAIN(wing.ProfileId,out var b)) return;
        Player target = variant == "squad-human" ? world.MainPlayer : opponent;
        if (target == null || variant == "squad-human" && target.ProfileId != "6b0fd1c2e98f4606f4a332e6") return;
        if (!RecordingReady)
        {
            bool staged = variant switch {
                "squad-building" => TryRoom(lead, wing, opponent, variant, record),
                "squad-entrance" => TryDoors(lead,wing,opponent,record),
                _ => TryPositions(variant, lead, wing, opponent, record)
            };
            if (!staged)
            {
                if (now>=nextReport) { record("lot4-site-pending",lead.ProfileId,new {variant,attempt=cursor}); nextReport=now+5; }
                return;
            }
            if (variant == "squad-human")
            {
                if (!target.gameObject.activeInHierarchy || !ReferenceEquals(world.GetAlivePlayerByProfileID(target.ProfileId),target))
                    return;
                movedPlayer = target;
                humanLead=a; humanWing=b; parkedOpponent=opponent;
                savedPosition = target.Position;
                // Place only the human test avatar and remove the disposable opponent as a competing contact.
                target.Teleport(targetPosition + Vector3.up*.03f);
                var team=lead.AIData.BotOwner.BotsGroup;
                Forget(a,opponent); Forget(b,opponent);
                if (!team.IsEnemy(target)) team.AddEnemy(target,EBotEnemyCause.initial);
                opponent.Teleport(savedPosition);
            }
            if (variant == "squad-position")
            {
                var tuning=SAINPlugin.LoadedPreset.GlobalSettings.General.SquadCombat;
                maneuverChance=tuning.ManeuverChance;
                previousCrossfire=tuning.Crossfire;
                tuning.ManeuverChance=100;
                // Isolate paired maneuver roles from the crossfire scenario exercised separately.
                tuning.Crossfire=false;
            }
            leadStart=lead.Position; wingStart=wing.Position;
            if (variant=="squad-position")
                AddScreen(world, (leadStart+wingStart)*.5f, targetPosition, .68f, 7f);
            if (variant=="squad-entrance" && Vector3.Dot((wingStart-targetPosition).normalized,(leadStart-targetPosition).normalized)<.55f)
                AddScreen(world, targetPosition, wingStart, 1.6f/Mathf.Max(2f,Vector3.Distance(targetPosition,wingStart)), 2.1f);
            if (variant=="squad-building")
            {
                AddScreen(world,targetPosition,leadStart,1.15f/Mathf.Max(2f,Vector3.Distance(targetPosition,leadStart)),2.2f);
                AddScreen(world,targetPosition,wingStart,1.15f/Mathf.Max(2f,Vector3.Distance(targetPosition,wingStart)),2.2f);
            }
            a.Info.SetPersonality(EPersonality.GigaChad);
            b.Info.SetPersonality(EPersonality.Normal);
            RecordingReady = true;
            record("lot4-squad-ready",lead.ProfileId,new {variant, wing=wing.ProfileId,target=target.ProfileId, targetIsAI=target.IsAI});
        }
        if (variant is "squad-building" or "squad-position" or "squad-entrance")
        {
            // Hold the test stimulus in place. The brains and movers under observation stay live.
            if (SAINEnableClass.GetSAIN(opponent.ProfileId,out var stimulus)) stimulus.Mover.PauseMovement(.5f);
            if ((target.Position-targetPosition).sqrMagnitude>.25f) Place(target,targetPosition);
            if (variant=="squad-building")
            {
                a.Mover.PauseMovement(.5f); b.Mover.PauseMovement(.5f);
                if ((a.Position-leadStart).sqrMagnitude>.25f) Place(lead,leadStart);
                if ((b.Position-wingStart).sqrMagnitude>.25f) Place(wing,wingStart);
            }
            else if (variant=="squad-entrance")
            {
                a.Mover.PauseMovement(.5f);
                if ((a.Position-leadStart).sqrMagnitude>.25f) Place(lead,leadStart);
                a.Steering.LookToPoint(targetPosition+Vector3.up);
            }
            else if (variant=="squad-position")
            {
                var leadTactic=SAINExternal.GetActiveTacticalAction(a.ProfileId);
                var wingTactic=SAINExternal.GetActiveTacticalAction(b.ProfileId);
                if (leadTactic?.StartsWith("SAIN:Action:Squad maneuver:",StringComparison.Ordinal)!=true &&
                    wingTactic?.StartsWith("SAIN:Action:Squad maneuver:",StringComparison.Ordinal)!=true)
                {
                    // Keep the pair behind the sight screen while their brains acquire the staged contact.
                    a.Mover.PauseMovement(.25f); b.Mover.PauseMovement(.25f);
                }
            }
        }
        if (variant=="squad-human")
        {
            // Let the game establish a personal sighting before introducing an ordinary physics obstruction.
            foreach (var member in new[]{a,b})
            {
                member.Mover.PauseMovement(.5f);
                var start = member==a ? leadStart : wingStart;
                if ((member.Position-start).sqrMagnitude>.25f) Place(member.Player,start);
                member.Steering.LookToPoint(target.Position+Vector3.up);
            }
            if (sightScreen==null && a.GoalEnemy?.EnemyProfileId==target.ProfileId && a.GoalEnemy.IsVisible)
            {
                if (AddScreen(world,a.Position,target.Position,.5f,3.2f))
                    record("lot4-human-occluded",a.ProfileId,new {human=target.ProfileId,personalSight=true});
            }
        }
        if (variant != "squad-yield") {
            lead.AIData.BotOwner.ShootData.BlockFor(.5f);
            wing.AIData.BotOwner.ShootData.BlockFor(.5f);
        }
        if (now >= nextCue)
        {
            nextCue = now + (variant=="squad-yield" ? 1.2f : 1f);
            foreach (var member in new[]{a,b})
            {
                var contact = member.EnemyController.CheckAddEnemy(target);
                if (contact == null) continue;
                contact.Hearing.SetHeard(new SAINHearingReport {position=target.Position, soundType=SAINSoundType.FootStep,
                    placeType=EEnemyPlaceType.Hearing,isDanger=true,shallReportToSquad=false},now);
                if (variant=="squad-building" && siegeSightings.Add(member.ProfileId) ||
                    variant is "squad-human" or "squad-entrance" or "squad-position")
                    contact.KnownPlaces.UpdateSeenPlace(target.Position,now);
                if (variant=="squad-human") contact.Status.ShotAtMeRecently = true;
            }
            if (variant=="squad-yield")
            {
                b.Mover.WalkToPoint(crossingPoint,true);
                a.Steering.LookToPoint(target.Position+Vector3.up);
            }
        }
        foreach (var member in new[]{a,b})
        {
            var contact=member.GoalEnemy;
            if ((now>=nextAdmission || variant=="squad-human") && contact?.EnemyProfileId==target.ProfileId && contact.EnemyKnown)
                ProbeAdmission(member,contact,target,variant,record);
            var caption=SAINExternal.GetActiveTacticalAction(member.ProfileId);
            var actual=member.BotActivation.CurrentAction?.GetType().Name;
            var path=member.Mover.ActivePath;
            record("lot4-squad-map-state",member.ProfileId,new {variant,group=a.Squad.SquadInfo.Id,lead=lead.ProfileId,wing=wing.ProfileId,
                opponent=target.ProfileId,targetPosition=Point(target.Position),matePosition=Point(member==a?wing.Position:lead.Position),contact=contact?.EnemyProfileId, visible=contact?.IsVisible, known=contact?.EnemyKnown,
                ai=contact?.IsAI,env=member.Player.Environment.ToString(), sheltered=member.Memory.Location.IsIndoors,
                position=Point(member.Position), destination=path==null ? null : Point(path.Destination), moving=member.Mover.Moving,
                squad=member.Decision.CurrentSquadDecision.ToString(),solo=member.Decision.CurrentCombatDecision.ToString(),actual,caption});
        }
        if (now>=nextAdmission) nextAdmission=now+.65f;
    }

    private bool AddScreen(GameWorld world, Vector3 from, Vector3 to, float fraction, float width)
    {
        var tangent=Vector3.ProjectOnPlane(to-from,Vector3.up);
        var layer=DevBarrierLayer.Select(LayersMaskController.HighPolyWithTerrainNoGrassMask,
            new[]{LayerMask.NameToLayer("HighPolyCollider"),LayerMask.NameToLayer("LowPolyCollider"),LayerMask.NameToLayer("Default")});
        if (layer<0 || tangent.sqrMagnitude<1) return false;
        if (sightScreen==null)
        {
            sightScreen=new GameObject("DEV squad sight screens");
            sightScreen.transform.SetParent(world.transform,false);
        }
        var panel=new GameObject("DEV sight obstacle"){layer=layer};
        panel.transform.SetParent(sightScreen.transform,false);
        panel.transform.SetPositionAndRotation(Vector3.Lerp(from,to,fraction)+Vector3.up*1.1f,Quaternion.LookRotation(tangent));
        panel.AddComponent<BoxCollider>().size=new Vector3(width,2.2f,.15f);
        Physics.SyncTransforms();
        return true;
    }

    // Controlled entry into an eligible production action. No action, position, caption or outcome is injected
    // when the real planner rejects it. Only used with the DEV scene's registered squad and target.
    private static void ProbeAdmission(BotComponent bot,Enemy contact,Player target,string variant,Action<string,string,object> record)
    {
        if (bot.Decision.CurrentSelfDecision!=ESelfActionType.None) return;
        var solo=ECombatDecision.None;
        var squad=ESquadDecision.None;
        string reason;
        if (variant is "squad-position" or "squad-entrance")
        {
            var planner=(SAIN.SAINComponent.Classes.Tactics.SquadCombatClass)
                AccessTools.Property(typeof(BotComponent),"SquadCombat").GetValue(bot);
            if (planner.ShallUse(contact,out reason)) solo=ECombatDecision.SquadTactic;
        }
        else if (variant=="squad-building")
        {
            var group=bot.Squad.SquadInfo;
            var siege=AccessTools.Property(group.GetType(),"Siege").GetValue(group);
            if ((bool)AccessTools.Method(siege.GetType(),"TryHold").Invoke(siege,new object[]{bot}))
                squad=ESquadDecision.WatchBuildingExit;
            reason=squad.ToString();
        }
        else if (variant=="squad-human" && !target.IsAI && !contact.IsVisible && !contact.InLineOfSight)
        {
            bool accepted=bot.Grenade.GrenadeThrowDecider.GetDecision(contact,out reason);
            record("lot4-throw-admission",bot.ProfileId,new {accepted,reason,human=target.ProfileId});
            return;
        }
        else return;
        record("lot4-controlled-admission",bot.ProfileId,new {variant,reason,solo=solo.ToString(),squad=squad.ToString()});
        if ((solo!=ECombatDecision.None || squad!=ESquadDecision.None) &&
            (bot.Decision.CurrentCombatDecision!=solo || bot.Decision.CurrentSquadDecision!=squad))
            SelectCombat.Invoke(bot.Decision.DecisionManager,new object[]{solo,squad,ESelfActionType.None,contact});
    }

    private bool TryRoom(Player a,Player b,Player target,string variant,Action<string,string,object> record)
    {
        var handler = GameWorldComponent.Instance?.Doors;
        if (handler == null) return false;
        var index = AccessTools.Property(handler.GetType(),"TacticalRooms").GetValue(handler);
        var controller = AccessTools.Method(handler.GetType(),"ResolveController").Invoke(handler,null);
        var query = AccessTools.Method(index.GetType(),"Find");
        rooms ??= UnityEngine.Object.FindObjectsOfType<SpatialAudioRoom>()
            .Where(x=>x!=null && x.IsValid && !x.IsOutdoor && x.Colliders!=null)
            .OrderBy(x=>(x.Bounds.center-a.Position).sqrMagnitude).ToArray();
        if (rooms.Length == 0) return false;
        for (int i=0;i<Math.Min(4,rooms.Length);i++)
        {
            var room=rooms[cursor++ % rooms.Length];
            var center=room.Bounds.center;
            if (!NavMesh.SamplePosition(center,out var inside,4f,NavMesh.AllAreas)) continue;
            object[] args={inside.position+Vector3.up,controller,null,null};
            object building=query.Invoke(index,args);
            if (building==null) continue;
            var exits=(IList)AccessTools.Field(building.GetType(),"Exits").GetValue(building);
            if (exits.Count!=2) continue;
            var spots=new List<Vector3>(2);
            foreach (object exit in exits)
            {
                var origin=(Vector3)AccessTools.Field(exit.GetType(),"Center").GetValue(exit);
                var contains=AccessTools.Method(building.GetType(),"ContainsPosition");
                var visible=AccessTools.Method(exit.GetType(),"VisibleFrom");
                for(int d=3;d<=24 && spots.Count<exits.IndexOf(exit)+1;d+=3)
                for (int n=0;n<12;n++)
                {
                    if (!NavMesh.SamplePosition(origin+Quaternion.Euler(0,n*30,0)*Vector3.forward*d,out var nav,2f,NavMesh.AllAreas)) continue;
                    var eye=nav.position+Vector3.up*1.5f;
                    if ((bool)contains.Invoke(building,new object[]{eye}) || !(bool)visible.Invoke(exit,new object[]{eye,35d})
                        || Physics.Raycast(eye,Vector3.up,10f,LayersMaskController.HighPolyWithTerrainMask,QueryTriggerInteraction.Ignore)
                        || !Physics.Linecast(eye,inside.position+Vector3.up*1.3f,LayersMaskController.HighPolyWithTerrainMask,QueryTriggerInteraction.Ignore)
                        || spots.Exists(p=>(p-nav.position).sqrMagnitude<4)) continue;
                    spots.Add(nav.position);
                    break;
                }
                if (spots.Count!=exits.IndexOf(exit)+1) break;
            }
            if (spots.Count!=2) continue;
            Place(a,spots[0]); Place(b,spots[1]); Place(target,inside.position); targetPosition=inside.position;
            record("lot4-native-room",a.ProfileId,new {variant,room=room.name,exits=exits.Cast<object>().Select(e=>AccessTools.Field(e.GetType(),"Id").GetValue(e)).ToArray()});
            return true;
        }
        if (Time.time>=nextReport) { record("lot4-room-survey",a.ProfileId,new {tested=cursor,count=rooms.Length}); nextReport=Time.time+5; }
        return false;
    }

    // Alternate entrance uses physical EFT door frames. The acoustic exits used for a siege may be open portals.
    private bool TryDoors(Player lead,Player wing,Player target,Action<string,string,object> record)
    {
        doors ??= UnityEngine.Object.FindObjectsOfType<NavMeshDoorLink>()
            .Where(d=>d?.Door!=null && d.Door.Operatable && d.Door.DoorState is EDoorState.Open or EDoorState.Shut)
            .OrderByDescending(d=>d.Door.Id?.IndexOf("_AZS_", StringComparison.OrdinalIgnoreCase)>=0)
            .ThenBy(d=>(d.transform.position-lead.Position).sqrMagnitude).ToArray();
        int mask=LayersMaskController.HighPolyWithTerrainMask;
        for (int attempt=0;attempt<Math.Min(3,doors.Length);attempt++)
        {
            var primary=doors[cursor++ % doors.Length];
            if (!FactoryDoorTrial.ReadMotionFrame(primary,out var primaryFrame,out var front,out var axis,out _)) continue;
            var normal=Vector3.Cross(Vector3.up,axis).normalized;
            foreach (int side in new[]{-1,1})
            {
                if (!Ground(front+normal*side*2.5f,out var inside) || !Ground(front-normal*side*4.5f,out var first) ||
                    Physics.Linecast(first+Vector3.up*1.5f,inside+Vector3.up*1.25f,mask,QueryTriggerInteraction.Ignore)) continue;
                var route = new NavMeshPath();
                if (!NavMesh.CalculatePath(first, inside, NavMesh.AllAreas, route) || route.status!=NavMeshPathStatus.PathComplete)
                    continue;
                var corners=Array.ConvertAll(route.corners, p=>new System.Numerics.Vector3(p.x,p.y,p.z));
                if (float.IsInfinity((float)AccessTools.Method(primaryFrame.GetType(),"RouteDistance").Invoke(primaryFrame,new object[]{corners,35f})))
                    continue;
                foreach (var secondary in doors)
                {
                    if (primary.Door==secondary.Door || (secondary.transform.position-inside).sqrMagnitude>196 ||
                        !FactoryDoorTrial.ReadMotionFrame(secondary,out var secondaryFrame,out var back,out var across,out _) ||
                        Mathf.Abs(back.y-inside.y)>1.4f || (back-front).sqrMagnitude<9) continue;
                    if (!float.IsInfinity((float)AccessTools.Method(secondaryFrame.GetType(),"RouteDistance").Invoke(secondaryFrame,new object[]{corners,35f}))) continue;
                    var outward=Vector3.Cross(Vector3.up,across).normalized;
                    outward *= -Mathf.Sign(Vector3.Dot(inside-back,outward));
                    if (!Ground(back+outward*2.5f,out var hold) || (first-hold).sqrMagnitude<18) continue;
                    for (int turn=0;turn<8;turn++)
                    {
                        if (!Ground(hold+Quaternion.Euler(0,turn*45,0)*outward*1.8f,out var second) ||
                            !Physics.Linecast(second+Vector3.up*1.45f,inside+Vector3.up*1.25f,mask,QueryTriggerInteraction.Ignore) ||
                            !Physics.Linecast(hold+Vector3.up*1.45f,inside+Vector3.up*1.25f,mask,QueryTriggerInteraction.Ignore) ||
                            NavMesh.Raycast(second,hold,out _,NavMesh.AllAreas)) continue;
                        Place(lead,first); Place(wing,second); Place(target,inside);
                        targetPosition=inside;
                        record("lot4-native-room",lead.ProfileId,new {variant="squad-entrance",room="EFT door links",
                            exits=new[]{primary.Door.Id,secondary.Door.Id}});
                        return true;
                    }
                }
            }
        }
        return false;
    }

    private bool TryPositions(string variant,Player a,Player b,Player target,Action<string,string,object> record)
    {
        int trial=cursor++ % 25;
        var seed=a.Position+Quaternion.Euler(0,30*(trial%12),0)*Vector3.forward*((trial+11)/12*6);
        if (!DevContactSite.Find(seed,variant=="squad-yield"?14:22,out var origin,out targetPosition)) return false;
        var forward=Vector3.ProjectOnPlane(targetPosition-origin,Vector3.up).normalized;
        var side=Vector3.Cross(Vector3.up,forward);
        if (variant is "squad-human" or "squad-position")
        {
            if (!Ground(origin+side*4,out var mate)) return false;
            Place(a,origin); Place(b,mate); Place(target,targetPosition);
            return true;
        }
        if (variant=="squad-yield")
        {
            var middle=(targetPosition+origin)*.5f;
            if (!Ground(middle+side*2,out var first) || !Ground(middle-side*3,out crossingPoint)) return false;
            Place(a,origin); Place(b,first); Place(target,targetPosition);
            return true;
        }
        // Find an actual scene obstruction for one or both participants.
        var hidden=new List<Vector3>(2);
        for(int step=0;step<48;step++)
        {
            var guess=origin+Quaternion.Euler(0,30*(step%12),0)*forward*(3f+3*(step/12));
            if (!Ground(guess,out var pos) || (pos-targetPosition).sqrMagnitude<225 ||
                !Physics.Linecast(pos+Vector3.up*1.45f,targetPosition+Vector3.up*1.25f,LayersMaskController.HighPolyWithTerrainMask,QueryTriggerInteraction.Ignore)
                || hidden.Exists(h=>(h-pos).sqrMagnitude<6)) continue;
            hidden.Add(pos);
            if(hidden.Count==2) break;
        }
        if (hidden.Count==0) return false;
        Place(a,origin); Place(b,hidden[0]); Place(target,targetPosition);
        return true;
    }
    private static bool Ground(Vector3 guess,out Vector3 point)
    {
        point=default;
        if(!NavMesh.SamplePosition(guess,out var hit,1.2f,NavMesh.AllAreas)) return false;
        point=hit.position;
        return !Physics.CheckCapsule(point+Vector3.up*.4f,point+Vector3.up*1.4f,.22f,LayersMaskController.HighPolyWithTerrainMask,QueryTriggerInteraction.Ignore);
    }
    private static float[] Point(Vector3 p)=>new[]{p.x,p.y,p.z};
    private static void Place(Player p,Vector3 at)=>p.Teleport(at+Vector3.up*.03f);
}
