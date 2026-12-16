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
        public bool Using, IsWeaponReady=true, Repaired, EffectActive;
        public int Returns;
        public bool TakePrevWeapon() { Returns++; return true; }
        public object FindActiveEffect<T>() => EffectActive ? this : null;
        public object HandsController;
        public Actor Memory=>this;
        public Actor Player=>this;
        public Actor Medical=>this;
        public Actor HealthController=>this;
        public Actor Medecine=>this;
        public bool IsUnderFire,IsBleeding;
        public float TimeSinceShot=20;
        public Kit SurgicalKit=new();
        public bool IsBodyPartDestroyed(Limb part)=>!Repaired;
        public void OnTacticalManeuver(string feature,string result) {}
    }
    private static class TacticalFirstAid
    {
        public static bool BleedingOnLivePart(Actor actor) => actor.IsBleeding;
    }
    private Actor Bot=new();
    private Actor BotOwner=>Bot;
    private object _operationItem;
    private SAIN.SAINComponent.Classes.SurgeryHandsWatch _handsWatch;
    private SAIN.SAINComponent.Classes.CancelledSurgeryReturn _cancelledReturn;
    private bool SurgeryStarted;
    private Limb? _operationPart;
    private bool Tactical=true,_interrupted;
    private float _nextSafetyCheck;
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
            check(probe.CheckCanStartUsingKit() && kit.Starts==0 && ReferenceEquals(probe._operationItem,original),"adopt external kit and allow its native callbacks");
            actor.IsUnderFire=true;UnityEngine.Time.time+=1;probe.ManualUpdate();
            UnityEngine.Time.time+=1;probe.ManualUpdate();
            check(callbacks==1 && ReferenceEquals(kit.CurUsingMeds,original),"native cancellation exactly once, delayed or immediate callback");
            kit.Using=false;UnityEngine.Time.time+=1;probe.ManualUpdate();
            check(probe._operationItem==null && !probe._operationPart.HasValue,"release after native treatment ends");
        }
        void Tick(int seconds)
        {
            for (int i=0;i<seconds;i++) { UnityEngine.Time.time+=1; probe.ManualUpdate(); }
        }
        // The native cancellation reports Using=false while the surgical effect can
        // still run. Only the original kit may be recovered after it finishes.
        var hands = new EFT.Player.MedsController { Item = kit.CurUsingMeds };
        kit._lastIsCanceled = true;
        actor.HandsController = hands;
        Tick(22);
        check(actor.Returns == 0, "a cancelled but still active surgery cannot be interrupted twice");
        actor.Repaired = actor.EffectActive = true;
        Tick(5);
        check(actor.Returns == 0, "the native effect takes precedence even after HP changes");
        actor.EffectActive = false;
        Tick(3);
        check(actor.Returns == 0, "allow the native return to finish");
        Tick(1);
        check(actor.Returns == 1, "a cancelled kit still in hand after repair gets a return request");
        Tick(120);
        check(actor.Returns == 2, "accepted but ineffective returns have a bounded retry");
        actor.HandsController = new EFT.Player.FirearmController();
        Tick(1);
        actor.HandsController = new EFT.Player.MedsController { Item = new object() };
        Tick(10);
        check(actor.Returns == 2, "unrelated treatment is left alone");
        actor.HandsController = hands;
        Tick(2);
        actor.HandsController = new EFT.Player.FirearmController();
        Tick(10);
        check(actor.Returns == 2, "successful native return ends recovery");
        actor.HandsController = hands;
        Tick(1);
        hands.Item = new object();
        Tick(10);
        check(actor.Returns == 2, "a different item in the same controller cannot inherit a retry");
        hands.Item = kit.CurUsingMeds;
        actor.Repaired = false;
        hands._finished = true;
        Tick(1);
        kit.CurUsingMeds = null;
        UnityEngine.Time.time += 30f;
        Tick(3);
        check(actor.Returns == 2, "unobserved time cannot count toward an idle return");
        Tick(1);
        check(actor.Returns == 3, "a finished native operation survives a kit refresh");
    }
}
namespace EFT
{
    internal class IMedsController {}
    internal class Player
    {
        public class FirearmController {}
        public class MedsController : IMedsController
        {
            public object Item;
            public MedsController CurrentOperation => this;
            public bool _finished = false;
        }
    }
}
namespace EFT.HealthSystem { internal interface IMedEffect {} }
namespace UnityEngine {internal static class Time { public static float time; } }
