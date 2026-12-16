using static Handoffs.Verify;
namespace Handoffs {
    internal partial class Woods {
        private BotComponent Bot=new();
        private string _observationFeature="A01";
        private ECombatDecision _confirmedChoice=ECombatDecision.SeekCover;
        private bool _actualObserved=true;
        private CoverPoint _lastReportedCover;
        private Vector3 _lastReportedCoverPosition;
        private Session _session;
        private Config Settings=new();
        private string _resumeEnemyId;
        private float _resumeUntil;
        private int attempts;

        private Owner BotOwner=>Bot.BotOwner;
        private void CountReject(string gate,string reason){}
        private bool ShallUse(Enemy enemy,out string reason){reason="active";return true;}
        private bool TryStart(Enemy e,bool hold,out string reason,bool shortHold=false,bool searchClear=false)
        {
            attempts++; reason="disabled";return TacticsOn && DoorAge(e,searchClear,HasResumeFor(e),out reason);
        }
        public static void Check()
        {
            var check=new Woods();
            var target=new Enemy();
            Time.time=10;
            check._resumeEnemyId=target.EnemyProfileId;check._resumeUntil=11;
            That(!check.TryResumeInterruptedDoor(new(){EnemyProfileId="other"}) && check.attempts==0,"another enemy cannot resume the ambush");
            That(check.TryResumeInterruptedDoor(target) && check.attempts==1,"old enemy reaches the door actuator again");
            check.Bot.Local=false;
            That(!check.TryResumeInterruptedDoor(target),"actor outside tactical authority stays native");
            check.Bot.Local=true;check._session=new();
            That(!check.TryResumeInterruptedDoor(target) && check.attempts==2,"no duplicate active session");
            check._session=null;Time.time=11;
            That(!check.TryResumeInterruptedDoor(target),"expired resume window");
            foreach (bool on in new[]{false,true})
            foreach (float age in new[]{59.999f,60,60.001f,119.999f,120,120.001f})
            {
                check.Settings.Enabled=on;check.Settings.SearchRoomClear=on;target.TimeSinceLastKnownUpdated=age;
                That(check.TryStart(target,false,out _)==(on && age<=60),"regular door on/off and lifetime");
                That(check.ShallClearOnSearch(target,out _)==(on && age<=120),"search door on/off and lifetime");
            }
            check.Settings.Enabled=true;check.Settings.SearchRoomClear=false;target.TimeSinceLastKnownUpdated=10;
            That(!check.ShallClearOnSearch(target,out _) && check.TryStart(target,false,out _),"turning off search leaves regular door available");
            var log=SAIN.Components.GameWorldComponent.Instance.TacticalJournal;
            foreach(string id in new[]{"A01","A02"}) {
                log.Events.Clear();check._observationFeature=id;
                var cached=new CoverPoint{Position=new(3,0,8)};
                var chosen=new CoverPoint{Position=new(7,3,9)};
                check.Bot.Cover.CoverInUse=cached;check.Bot.Cover.CoverPoint_MovingTo=chosen;
                check.ObserveNativeCover(true,target);check.ObserveNativeCover(true,target);
                That(log.Events.SequenceEqual([id+"|one|7,3,9"]),"actual mover cover reported once");
                chosen.Position=new(7,4,9);check.ObserveNativeCover(true,target);
                That(log.Events.Count==2 && log.Events[^1]==id+"|one|7,4,9","tracked cover's destination changed");
                chosen.CoverData.IsBad=true;check.ObserveNativeCover(true,target);
                check.Bot.Cover.CoverPoint_MovingTo=null;check.Bot.Cover.CoverInUse=null;check.ObserveNativeCover(true,target);
                That(check._lastReportedCover==null && check._observationFeature==id && log.Events.Count==2,"pending search preserves intent");
                check.Bot.Cover.CoverInUse=cached;check.ObserveNativeCover(false,target);
                That(log.Events.Count==2,"native takeover has no tactical cover receipt");
                check.ObserveNativeCover(true,target);That(log.Events[^1]==id+"|one|3,0,8","native fallback cover observed");
            }
        }
    }
}
namespace SAIN.Components {
    internal class GameWorldComponent {
        public static GameWorldComponent Instance=new();
        public Journal TacticalJournal=new();
    }
    internal class Journal {
        public bool Recording=true;public List<string> Events=[];
        public void Record(Handoffs.BotComponent bot,string kind,string stage,string detail,string target,string feature)
            =>Events.Add(feature+"|"+target+"|"+detail);
    }
}
