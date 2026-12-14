using UnityEngine;
internal class MedicalTick {public virtual void ManualUpdate() {}}
internal partial class SurgeryProbe
{
    internal enum Limb { Leg, Arm }
    internal class Kit
    {
        public bool Using, _lastIsCanceled;
        public Limb? _bodyPartToHeal;
        public object CurUsingMeds;
        public int Cancels,Starts;
        public Action Canceled;
        public void CancelCurrent(){Cancels++;Canceled?.Invoke();}
        public bool ShallStartUse(){Starts++;return false;}
    }
    internal class Actor
    {
        public Actor FirstAid=>this;
        public Actor Stimulators=>this;
        public Actor WeaponManager=>this;
        public Actor Selector=>this;
        public bool Using, IsWeaponReady=true;
        public object HandsController;
        public Actor Memory=>this;
        public Actor Player=>this;
        public Actor Medical=>this;
        public Actor HealthController=>this;
        public Actor Medecine=>this;
        public bool IsUnderFire,IsBleeding;
        public float TimeSinceShot=20;
        public Kit SurgicalKit=new();
        public bool IsBodyPartDestroyed(Limb part)=>true;
        public void OnTacticalManeuver(string feature,string result) {}
    }
    private static class TacticalFirstAid
    {
        public static bool BleedingOnLivePart(Actor actor) => actor.IsBleeding;
    }
    private Actor Bot=new();
    private Actor BotOwner=>Bot;
    private object operationItem;
    private SAIN.SAINComponent.Classes.SurgeryHandsWatch handsWatch;
    private bool SurgeryStarted;
    private Limb? operationPart;
    private bool Tactical=true,interrupted;
    private float nextSafetyCheck;
    private float NearestPath(float quiet,out bool ok){ok=true;return 99;}
    internal static void Verify(Action<bool,string> check)
    {
        var probe=new SurgeryProbe();var actor=probe.Bot;var kit=actor.SurgicalKit;
        kit.Using=true;kit._bodyPartToHeal=Limb.Arm;kit.CurUsingMeds=new object();
        actor.HandsController=new EFT.IMedsController();
        UnityEngine.Time.time+=1;probe.ManualUpdate();
        actor.HandsController=new EFT.Player.FirearmController();
        for(int i=0;i<3;i++){UnityEngine.Time.time+=1;probe.ManualUpdate();}
        check(kit.Using,"short hand transitions are allowed");
        UnityEngine.Time.time+=1;probe.ManualUpdate();
        check(!kit.Using && kit.Cancels==0,"a stale operation is released without another switch");
        foreach(bool callbackEndsUse in new[]{false,true})
        {
            kit.Using=true;kit._bodyPartToHeal=Limb.Leg;var original=kit.CurUsingMeds=new object();
            int callbacks=0;kit.Canceled=()=>{callbacks++;if(callbackEndsUse)kit.Using=false;};
            actor.IsUnderFire=false;
            UnityEngine.Time.time+=1;probe.ManualUpdate();
            check(probe.CheckCanStartUsingKit() && kit.Starts==0 && ReferenceEquals(probe.operationItem,original),"adopt external kit and allow its native callbacks");
            actor.IsUnderFire=true;UnityEngine.Time.time+=1;probe.ManualUpdate();
            UnityEngine.Time.time+=1;probe.ManualUpdate();
            check(callbacks==1 && ReferenceEquals(kit.CurUsingMeds,original),"native cancellation exactly once, delayed or immediate callback");
            kit.Using=false;UnityEngine.Time.time+=1;probe.ManualUpdate();
            check(probe.operationItem==null && !probe.operationPart.HasValue,"release after native treatment ends");
        }
    }
}
namespace EFT {internal class IMedsController {} internal class Player {public class FirearmController {}}}
namespace UnityEngine {internal static class Time { public static float time; } }
