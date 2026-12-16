using static Handoffs.Verify;
namespace Handoffs
{
    internal class FlashSettings {public float BlindFireDelay=1,RecoveryPoint=.5f;}
    internal partial class Flash {
        private BotComponent Bot=new();
        private Owner BotOwner=>Bot.BotOwner;
        private const float REMEMBERED_HEIGHT=1.2f, SEARCH_POINT_RANGE=140;
        private Vector3? LastSeenEnemyPoint;
        private float _flashEndTime,_blindFireTime;
        private bool IsFlashed=>_flashEndTime>Time.time;
        private FlashSettings Settings=new();
        private float GetDuration(float duration)=>duration;
        private int modifierSets;
        private void ApplyModifiers(float duration,float _recovery)=>modifierSets++;
        public static void Check() {
            var f=new Flash();Time.time=5;
            f.Bot.GoalEnemy=new(){EnemyPosition=new(3,0,9)};
            f.ApplyFlash(2,default);
            That(f.modifierSets==1 && f.BotOwner.BotsGroup.Searches==1 && f.LastSeenEnemyPoint==new Vector3(3,1.2f,9),
                "real flash retains live memory, native modifiers and search point");
            Time.time=6;f.ApplyGasFlash(4,default);
            That(f._flashEndTime==10 && f._blindFireTime==6 && f.BotOwner.BotsGroup.Searches==1 && f.modifierSets==1,
                "gas refresh changes only the deadline");
            f.Bot.Local=false;Time.time=9;f.ApplyGasFlash(5,default);
            That(f._flashEndTime==10,"foreign actor cannot extend the effect");
            f.Bot.Local=true;Time.time=11;f.ApplyGasFlash(3,default);
            That(f._flashEndTime==14 && f.modifierSets==1 && f.BotOwner.BotsGroup.Searches==2,
                "first exposure after expiry retains memory without stacking native flash stats");
            Time.time=12;f.ApplyFlash(4,default);
            That(f.modifierSets==2 && f._flashEndTime==16 && f.BotOwner.BotsGroup.Searches==3,"subsequent real flash remains native");
        }
    }
    internal enum AISoundType {gun}
    internal enum SAINSoundType {GrenadeExplosion}
    internal enum EEnemyPlaceType {Hearing}
    internal enum EBotEnemyCause {checkAddTODO}
    internal class GlobalEventDispatcher {public int Sounds; public void PlaySound(Player player,Vector3 position,float range,AISoundType kind)=>Sounds++;}
    internal class Singleton<T> where T:new(){internal static T Instance=new();}
    internal class SAINHearingReport {public Vector3 position; public SAINSoundType soundType; public EEnemyPlaceType placeType;public bool isDanger,shallReportToSquad;}
    internal class Hearing {public SAINHearingReport Report;public void SetHeard(SAINHearingReport report,float at)=>Report=report;}
    internal class EnemyList {
        public Enemy Found;
        public Enemy GetEnemy(string id,bool active)=>Found;
        public Enemy CheckAddEnemy(Player player)=>Found??=new(){EnemyPosition=new(3,0,1)};
    }
    internal class Group {
        public Dictionary<Player,bool> Enemies=[];public int Searches;
        public bool IsPlayerEnemy(Player player)=>true;
        public void AddEnemy(Player p,EBotEnemyCause reason)=>Enemies[p]=true;
        public void AddPointToSearch(Vector3 point,float range,Owner bot)=>Searches++;
    }
    internal partial class Explosions
    {
        private const float THROWER_ERROR_SHARE=.5f, KNOWN_THROWER_TIME=10f;
        private Dictionary<string,BotComponent> Bots=[];
        public static void Check() {
            var p=new Explosions();var bot=new BotComponent();p.Bots[bot.ProfileId]=bot;
            var settings=SAINPlugin.LoadedPreset.GlobalSettings.General;
            foreach(bool on in new[]{false,true})
            foreach(float distance in new[]{39.99f,40f,40.01f}) {
                settings.HearNearbyThrower=on;bot.EnemyController.Found=null;
                p.RegisterGrenadeExplosionForSAINBots(new(distance,0,0),new(),"thrower",200);
                var enemy=bot.EnemyController.Found;
                That((enemy!=null)==(on && distance<40),"new contact, toggle and strict range");
                if(enemy!=null) That(enemy.Hearing.Report.shallReportToSquad &&
                    Math.Abs((enemy.Hearing.Report.position-enemy.EnemyPosition).magnitude-(enemy.EnemyPosition-new Vector3(distance,0,0)).magnitude/2)<.001f,
                    "an unseen thrower is placed within half the throw and reported to the squad");
            }
            settings.HearNearbyThrower=false;bot.EnemyController.Found=new();
            p.RegisterGrenadeExplosionForSAINBots(new(100,0,0),new(),"known",200);
            That(bot.EnemyController.Found.Hearing.Report.shallReportToSquad &&
                Singleton<GlobalEventDispatcher>.Instance.Sounds==7,"known opponents and native sounds still work when disabled");
            var known=bot.EnemyController.Found;
            known.IsVisible=true;known.LastKnownPosition=new(40,0,0);known.TimeSinceLastKnownUpdated=1;
            p.RegisterGrenadeExplosionForSAINBots(new(100,0,0),new(),"known",200);
            That(Math.Abs((known.Hearing.Report.position-known.EnemyPosition).magnitude-10)<.001f,"a visible thrower keeps the small error");
            known.IsVisible=false;
            p.RegisterGrenadeExplosionForSAINBots(new(100,0,0),new(),"known",200);
            That(known.Hearing.Report.position==new Vector3(40,0,0),"a blast does not move a thrower the bot just located");
            known.TimeSinceLastKnownUpdated=11;
            p.RegisterGrenadeExplosionForSAINBots(new(100,0,0),new(),"known",200);
            That(known.Hearing.Report.position!=new Vector3(40,0,0),"an old position gives way to the blast");
        }
    }
}
namespace UnityEngine
{
    internal static class Random {internal static Handoffs.Vector3 onUnitSphere=>new(1,0,0);}
}
