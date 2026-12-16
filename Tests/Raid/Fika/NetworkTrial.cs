using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using BepInEx;
using Comfort.Common;
using EFT;
using EFT.Bots;
using EFT.Interactive;
using EFT.UI;
using Fika.Core.Main.Players;
using Fika.Core.Main.Utils;
using Fika.Core.Networking.Http;
using Fika.Core.Networking.Models.Headless;
using Fika.Core.UI.Custom;
using HarmonyLib;
using JsonType;
using Newtonsoft.Json;
using SAIN.Interop;
using SPT.Common.Http;
using UnityEngine;
using UnityEngine.AI;

namespace SainFikaDev;

[BepInPlugin("local.dev.sain.fika.trial", "SAIN DEV network trial", "1.0.0")]
[BepInDependency("me.sol.sain")]
[BepInDependency("com.fika.core")]
public sealed partial class NetworkTrial : BaseUnityPlugin
{
    private string role, folder, subject, watchedDoor;
    private bool host, requestPending, joined, deploymentRequested;
    private float next, sampled, nextError, steadyUntil;
    private System.Threading.Timer clock;
    private int scheduled;
    private int commandNumber;
    private Door door;
    private TrialCamera film;
    private static NetworkTrial instance;

    private void Awake()
    {
        var client = new DirectoryInfo(BepInEx.Paths.BepInExRootPath).Parent;
        role = client.Name;
        if ((role != "Observer" && role != "Headless") || !File.Exists(Path.Combine(client.Parent.FullName, "dev-lab.json")))
            return;
        host = role == "Headless";
        folder = Path.Combine(client.Parent.FullName, "session");
        Directory.CreateDirectory(folder);
        registry = File.Exists(Path.Combine(client.Parent.FullName,"registry-network.enabled"));
        instance = this;
        var patch = new Harmony("local.dev.sain.fika.measure");
        patch.Patch(AccessTools.Method(typeof(DoorMotionNetwork), nameof(DoorMotionNetwork.Apply)),
                    postfix: new HarmonyMethod(typeof(NetworkTrial), nameof(Applied)));
        if (registry)
        {
            var squadThrow=typeof(SAIN.Components.BotComponent).Assembly.GetType("SAIN.SAINComponent.Classes.SquadPlay.SquadThrow",true);
            patch.Patch(AccessTools.DeclaredMethod(squadThrow,"Log"),postfix:new HarmonyMethod(typeof(NetworkTrial),nameof(ObservedSquadThrow)));
            patch.Patch(AccessTools.DeclaredMethod(typeof(ObservedPlayer),nameof(ObservedPlayer.ExecuteInteraction)),postfix:new HarmonyMethod(typeof(NetworkTrial),nameof(RemoteNativeDoor)));
        }
        Log("boot", new { role, pid=System.Diagnostics.Process.GetCurrentProcess().Id });
        var context = System.Threading.SynchronizationContext.Current;
        if(context == null) throw new InvalidOperationException("Unity main thread context unavailable");
        clock = new System.Threading.Timer(_ =>
        {
            if(System.Threading.Interlocked.Exchange(ref scheduled, 1) != 0) return;
            context.Post(__ =>
            {
                try { Pump(); }
                finally { System.Threading.Interlocked.Exchange(ref scheduled, 0); }
            }, null);
        }, null, 500, 140);
    }

    internal void Log(string kind, object data)
    {
        var row = new { utc=DateTime.UtcNow.ToString("o"), kind, role, data };
        File.AppendAllText(Path.Combine(folder, role+".jsonl"), JsonConvert.SerializeObject(row)+"\n");
    }

    private static void Applied(string id, int state, float angle, bool __result)
    {
        if (instance != null && !instance.host)
            instance.Log("received-door",new {id,state,angle,applied=__result});
    }

    private static float[] Point(Vector3 p) => new[] {p.x,p.y,p.z};

    private void Start() => Log("started", new { active = isActiveAndEnabled });
    private void OnApplicationQuit() => clock?.Dispose();
    private bool integrationChecked;

    // SAIN loads the transport in Start, after every plugin has completed Awake.
    private void CheckTransport()
    {
        var owner = DoorMotionNetwork.Ready.Method.Module.Assembly;
        if (owner.GetName().Name != "SAIN.Fika.Integration" ||
            MovementRecoveryNetwork.Teleport?.Method.Module.Assembly != owner)
            throw new InvalidOperationException("The embedded transport must own both callbacks.");
        if (registry)
        {
            var bridge = owner.GetType("SAIN.FikaInterop.DoorBridge", true);
            new Harmony("local.dev.sain.fika.measure").Patch(AccessTools.DeclaredMethod(bridge, "Receive"),
                prefix: new HarmonyMethod(typeof(NetworkTrial), nameof(ReceivedPacket)));
        }
        Log("transport", new { assembly = owner.FullName, module = owner.ManifestModule.ModuleVersionId });
        integrationChecked = true;
    }

    private void Pump()
    {
        if (folder == null) return;
        try
        {
            if (!integrationChecked && DoorMotionNetwork.Ready != null)
                CheckTransport();
            Tick();
        }
        catch (Exception ex)
        {
            if (Time.realtimeSinceStartup < nextError) return;
            nextError = Time.realtimeSinceStartup + 10;
            Log("frame-error", ex.ToString());
        }
    }

    private void Tick()
    {
        if (folder == null) return;
        var world = Singleton<GameWorld>.Instance;
        float now=Time.realtimeSinceStartup;
        RegistryTick(world,now);
        if (registry && host && now < steadyUntil && !string.IsNullOrEmpty(subject) &&
            SAIN.SAINEnableClass.GetSAIN(subject, out var witness) && !witness.IsDead)
            witness.Mover.PauseMovement(.5f);
        if (now >= sampled && world != null && (host || world.MainPlayer != null))
        {
            sampled=now+.15f;
            if (door != null)
                Log("door",new {id=door.Id,state=door.DoorState.ToString(),angle=door.CurrentAngle, rotation=Point(door.transform.eulerAngles)});
            if (!string.IsNullOrEmpty(subject))
            {
                var p=world.AllAlivePlayersList.FirstOrDefault(x=>x.ProfileId==subject);
                if (p!=null) Log("body", new {id=p.ProfileId,pos=Point(p.Position),type=p.GetType().Name,alive=p.HealthController?.IsAlive});
            }
        }
        if (now<next) return;
        next=now+1;
        if(!host && joined && !deploymentRequested)
        {
            var startButton=GameObject.Find("FikaStartButton")?.GetComponent<DefaultUIButton>();
            if(startButton!=null && startButton.isActiveAndEnabled)
            {
                startButton.OnClick.Invoke();
                deploymentRequested=true;
                Log("deploy",new {group=FikaBackendUtils.GroupId});
            }
        }
        try
        {
            var file=Path.Combine(folder,role+"-"+(commandNumber+1)+".txt");
            if (!File.Exists(file)) return;
            string[] args=File.ReadAllText(file).Trim().Split('|');
            commandNumber++;
            Log("command",new {n=commandNumber,op=args[0]});
            if (args[0]=="status")
            {
                Log("status",new {world=world?.LocationId,profile=TarkovApplication.Exist(out var app)?app.Session?.Profile?.Info?.Nickname:null,
                    menu=FindObjectOfType<MenuScreen>()?.isActiveAndEnabled, server=FikaBackendUtils.IsServer,group=FikaBackendUtils.GroupId,
                    doorReady=DoorMotionNetwork.Ready?.Invoke(),players=world?.AllAlivePlayersList.Select(x=>new {id=x.ProfileId,type=x.GetType().Name}).ToArray()});
                return;
            }
            if (args[0]=="quit") { Application.Quit(); return; }
            if (!Uri.TryCreate(RequestHandler.Host,UriKind.Absolute,out var backend) || !backend.IsLoopback || backend.Port!=6979)
                throw new InvalidOperationException("The isolated backend is required");
            if (!host && args[0]=="start") { _=StartObserver(); return; }
            if (world==null || (!host && world.MainPlayer==null) || !string.Equals(world.LocationId,"factory4_day",StringComparison.OrdinalIgnoreCase) || host!=FikaBackendUtils.IsServer)
                throw new InvalidOperationException("Factory network world is not ready");
            if (registry && args[0]=="squad-start") { armed=true;return; }
            if (registry && !host && args[0]=="human-door")
            {
                var leaf=world.FindDoor(args[1]) as Door;
                if (leaf==null || world.MainPlayer is not FikaPlayer human) throw new InvalidOperationException("Real client door unavailable");
                var action=args[2]=="close"?EInteractionType.Close:EInteractionType.Open;
                human.ExecuteInteraction(leaf,new InteractionResult(action));
                Log("client-interaction",new {id=leaf.Id,human=human.ProfileId,action=action.ToString()});
                return;
            }
            if (args[0]=="doors")
            {
                Log("doors",FindObjectsOfType<Door>().Where(x=>x.GetType()==typeof(Door) && x.DoorState==EDoorState.Shut)
                    .Select(x=>new {id=x.Id,pos=Point(x.transform.position)}).ToArray()); return;
            }
            if(args[0]=="watch-door")
            {
                watchedDoor=args[1];door=world.FindDoor(watchedDoor) as Door;
                if(door==null) throw new InvalidOperationException("Door missing");
                if(!host) Capture(door.transform,false);
            }
            if (registry && !host && args[0]=="finish-clip") { film?.Stop(); film=null; return; }
            if (registry && !host && args[0]=="film-throw")
            {
                var player=world.AllAlivePlayersList.First(p=>p.ProfileId==args[1]);
                Capture(player.Transform.Original,true,310f);
                Log("throw-camera",new {id=player.ProfileId,clip=commandNumber});
                return;
            }
            if(args[0]=="watch-bot")
            {
                subject=args[1];
                if (host && registry) steadyUntil=Time.realtimeSinceStartup+9;
                var player=world.AllAlivePlayersList.First(x=>x.ProfileId==subject);
                Log("bot-controller",new {id=subject,type=player.GetType().Name,health=player.ActiveHealthController?.GetType().Name});
                if(!host) Capture(player.Transform.Original,true);
            }
            if(host && args[0]=="door-correction")
            {
                if (door==null || door.GetType()!=typeof(Door) || door.DoorState==EDoorState.Locked || DoorMotionNetwork.Ready?.Invoke()!=true)
                    throw new InvalidOperationException("Door transport or leaf unavailable");
                var reversed=args[1]=="reverse";
                var target=reversed?EDoorState.Open:EDoorState.Shut;
                float shut=door.GetAngle(EDoorState.Shut);
                float angle=reversed ? shut-Mathf.DeltaAngle(shut,door.GetAngle(EDoorState.Open)):shut;
                if(!DoorMotionNetwork.Align(door,target,angle)) throw new InvalidOperationException("Alignment refused");
                DoorMotionNetwork.Completed(door);
                DoorMotionNetwork.Publish(door);
                Log("published-door",new {id=door.Id,state=door.DoorState.ToString(),angle=door.CurrentAngle,scenario=args[1]});
            }
            if(host && args[0]=="recover")
            {
                var bot=world.AllAlivePlayersList.OfType<FikaBot>().First(p=>p.ProfileId==subject);
                var from=bot.Position;
                var heading=bot.Transform.Original;
                foreach(var dir in new[]{heading.right,-heading.right,heading.forward,-heading.forward})
                {
                    if(!NavMesh.SamplePosition(from+dir*1.6f,out var hit,.4f,NavMesh.AllAreas) || Vector3.Distance(from,hit.position)<1.1f || NavMesh.Raycast(from,hit.position,out _,NavMesh.AllAreas)) continue;
                    if(MovementRecoveryNetwork.Teleport?.Invoke(bot,hit.position)!=true)continue;
                    Log("relocated",new {id=subject,from=Point(from),goal=Point(hit.position),actual=Point(bot.Position)}); return;
                }
                throw new InvalidOperationException("Recovery refused or no safe navigation point");
            }
        }
        catch(Exception ex){Log("error",ex.ToString());}
    }

    private void Capture(Transform target,bool player,float seconds=13f)
    {
        film?.Stop();
        film=gameObject.AddComponent<TrialCamera>();
        film.StartClip(target,player,Path.Combine(folder,"clip-"+commandNumber),seconds);
    }

    private async Task StartObserver()
    {
        if (requestPending || joined) return;
        requestPending=true;
        try
        {
            if (!TarkovApplication.Exist(out var app) || app.Session?.Profile?.Info?.Nickname!="DEV" || FindObjectOfType<MenuScreen>()?.isActiveAndEnabled!=true)
                throw new InvalidOperationException("Observer DEV menu is not ready");
            var settings=app.CurrentRaidSettings;
            settings.Side=ESideType.Pmc;
            settings.SelectedLocation=app.Session.LocationSettings.locations.Values.First(x=>x.Id=="factory4_day");
            settings.SelectedDateTime=EDateTime.CURR;
            settings.RaidMode=ERaidMode.Local;settings.IsPveOffline=true;settings.isInTransition=false;
            settings.BotSettings=new BotControllerSettings(false,EBotAmount.AsOnline);
            var available=FikaRequestHandler.GetAvailableHeadlesses();
            if(available.Length!=1)throw new InvalidOperationException("Expected one available headless, got "+available.Length);
            var req=new StartHeadlessRequest{HeadlessSessionID=available[0].HeadlessSessionID,Time=settings.SelectedDateTime,
                LocationId=settings.SelectedLocation._Id,SpawnPlace=settings.PlayersSpawnPlace,MetabolismDisabled=settings.MetabolismDisabled,
                BotSettings=settings.BotSettings,Side=settings.Side,TimeAndWeatherSettings=settings.TimeAndWeatherSettings,WavesSettings=settings.WavesSettings,
                CustomRaidSettings=FikaBackendUtils.CustomRaidSettings};
            var response=await FikaRequestHandler.StartHeadless(req);
            if(!string.IsNullOrEmpty(response.Error))throw new InvalidOperationException(response.Error);
            string match=string.IsNullOrEmpty(response.MatchId)?available[0].HeadlessSessionID:response.MatchId;
            Log("requested",new {match});
            FikaBackendUtils.IsHeadlessRequester=true;
            if(registry)
            {
                // A fresh observer uses the normal lobby. Give the headless time to persist a real door correction first.
                for (int frames=0;frames<100 && !File.Exists(Signal("door"));frames++) await Task.Delay(300);
            }
            for(int i=0;i<120;i++)
            {
                await Task.Delay(1500);
                var matches=FikaRequestHandler.LocationRaids(settings);
                if(!matches.Any(x=>x.IsHeadless && x.ServerId==match))continue;
                if(!await MatchMakerUIScript.JoinMatch(app.Session.Profile.Id,match,null,false))throw new InvalidOperationException("Fika refused the observer");
                Log("joined",new {group=FikaBackendUtils.GroupId});
                joined=true;
                await app.OnReadyToStartMatchingAsync();
                return;
            }
            throw new TimeoutException("Headless lobby did not appear");
        }
        catch(Exception ex){Log("start-error",ex.ToString());}
        finally{requestPending=false;}
    }
}
