using EFT;
using EFT.HealthSystem;
using EFT.InventoryLogic;
using SAIN.Components;
using SAIN.SAINComponent.Classes.EnemyClasses;
using SAIN.SAINComponent.Classes;

var watch = new SurgeryHandsWatch();
for (int i=0; i<10; i++)
    if (watch.Lost(i,false,true)) throw new Exception("Unobserved surgery was interrupted");
watch.Lost(10,true,false);
watch.Lost(11,false,true);
watch.Lost(12,false,true);
watch.Lost(13,true,false);
watch.Lost(14,false,true);
for (int i=20; i<23; i++)
    if (watch.Lost(i,false,true)) throw new Exception("Hands transition or missing observations triggered early release");
if (!watch.Lost(23,false,true)) throw new Exception("Abandoned surgery stayed active");
if (TacticalFirstAid.Describe(2) != "LightBleeding" ||
    TacticalFirstAid.Describe(5) != "Fracture, HeavyBleeding" || TacticalFirstAid.Describe(0) != "None")
    throw new Exception("AbsenseG: report individual wound flags instead of interpreting them as counts");
var care = new TacticalFirstAid();
var bot = new BotComponent();
var player = bot.Player;
var first = bot.BotOwner.Medecine.FirstAid;
var arm = EBodyPart.LeftArm;
var leg = EBodyPart.LeftLeg;
var health = player.HealthController;
var inv = player.InventoryController;
var splint = new Meds(EDamageEffectType.Fracture,10,9);
var spare = new Meds(EDamageEffectType.Fracture,10,10);
inv.Items.AddRange([splint,spare]);
health.Add<IFracture>(leg);
bool CheckFracture(bool inCombat) => inCombat ? care.Ready(bot,0) : care.TryFracture(bot,false,0);
foreach (bool combat in new[]{false,true})
{
    first.CurUsingMeds = null;
    spare.MedKitComponent.HpResource = 9;
    if (CheckFracture(combat)) throw new Exception("Unaffordable fracture");
    spare.MedKitComponent.HpResource = 10;
    if (!CheckFracture(combat) || !combat && first.CurUsingMeds != null) throw new Exception("Available fracture was missed or selected while probing");
    if (combat && (first.CurUsingMeds!=spare || first._bodyPartToHeal!=leg)) throw new Exception("Wrong item or limb");
}
health.Clear();
if (care.Ready(bot,0) || care.TryFracture(bot,false,0)) throw new Exception("Cleared effect still treated");
health.Add<ILightBleeding>(leg); health.Destroyed = leg;
first.Native = first.IsBleeding = true;
first._bodyPartToHeal = leg;
var empty = new Meds(EDamageEffectType.LightBleeding,1,0); var full = new Meds(EDamageEffectType.LightBleeding,1,1);
inv.Items.Clear(); inv.Items.AddRange([empty,full]); first.CurUsingMeds=empty;
if (care.Ready(bot,0) || TacticalFirstAid.Useful(bot,full,leg))
    throw new Exception("An HP kit cannot restore a destroyed leg");
if (TacticalFirstAid.BleedingOnLivePart(bot)) throw new Exception("Destroyed leg blocked surgery");
full.MedKitComponent.HpResourceRate = 0;
if (!care.Ready(bot,0) || first.CurUsingMeds!=full) throw new Exception("A dedicated bandage must still stop bleeding");
full.MedKitComponent.HpResource = 0;
if (care.Ready(bot,0) || TacticalFirstAid.Useful(bot,full,leg)) throw new Exception("Spent kit reused");
health.Clear(); health.Destroyed = null; first.IsBleeding = false;
if (TacticalFirstAid.Useful(bot,full,leg)) throw new Exception("Uninjured previous part");
health.Add<IFracture>(arm); first.Native = false; inv.Items.Add(splint); splint.MedKitComponent.HpResource=10;
if (!care.Ready(bot,0) || first._bodyPartToHeal!=arm || first.CurUsingMeds!=splint) throw new Exception("New injury was hidden by old kit");
bot.BotOwner.Medecine.Using=true;
if (care.Ready(bot,0)) throw new Exception("External native treatment replaced");
bot.BotOwner.Medecine.Using=false;
care.Begin(bot, splint, arm);
if (care.Finish(bot,15) || !care.Blocked(bot,splint,arm,16) || care.Blocked(bot,splint,arm,28) ||
    care.Blocked(bot,spare,arm,16)) throw new Exception("Unchanged injury must yield only the failed kit briefly");
if (care.TryFracture(bot,false,16) || care.Ready(bot,16))
    throw new Exception("A failed kit must not keep the after-contact layer active");
inv.Items.Add(spare);
if (!care.Ready(bot,16) || first.CurUsingMeds != spare)
    throw new Exception("An alternative splint must be selected during the pause");
health.Current = 56;
if (care.Ready(bot,17)) throw new Exception("The HP portion must not exhaust the fracture budget");
spare.MedKitComponent.HpResource=14;
if (!care.Ready(bot,17)) throw new Exception("Affordable combined fracture and HP treatment refused");
health.Current = 60;
health.Add<ILightBleeding>(arm);
if (care.Blocked(bot,splint,arm,16)) throw new Exception("A new bleed must bypass the pause");
care.Begin(bot,splint,arm);
health.Clear();
if (!care.Finish(bot,31)) throw new Exception("Fracture removal without an HP increase is useful");
bot.Allowed=false;
if (care.Ready(bot,0)) throw new Exception("Out of scope");
var threat = bot.EnemyController.GoalEnemy = new() { RealDistance = 6.51f, IsVisible = true, CanShoot = true };
var hands = new Player.MedsController { Item = splint };
player.HandsController = hands;
first.Using = true;
if (care.TryInterrupt(bot, 40)) throw new Exception("Interrupted another owner's treatment");
care.Begin(bot, splint, arm);
void Protected(float time)
{
    if (care.TryInterrupt(bot, time) || care.Interrupted || hands.CurrentOperation.Cancels != 0)
        throw new Exception($"First aid interrupted unexpectedly at {time}");
}
Protected(41);
bot.Allowed = true;
threat.IsVisible = false;
Protected(42);
threat.IsVisible = true;
threat.CanShoot = false;
Protected(43);
threat.CanShoot = true;
threat.RealDistance = 10.01f;
Protected(44);
threat.RealDistance = 6.51f;
// A fleeting view between checks must not leave a cancellation queued behind cover.
Protected(44.05f);
threat.IsVisible = false;
Protected(44.2f);
threat.IsVisible = true;
threat.Valid = false;
Protected(45);
threat.Valid = true;
threat.Eligible = false;
Protected(46);
threat.Eligible = true;
hands.Item = spare;
Protected(47);
hands.Item = splint;
hands.CurrentOperation._finished = true;
Protected(48);
hands.CurrentOperation._finished = false;
bot.BotOwner.Medecine.SurgicalKit.Using = true;
Protected(49);
bot.BotOwner.Medecine.SurgicalKit.Using = false;
bot.BotOwner.Medecine.Stimulators.Using = true;
Protected(50);
bot.BotOwner.Medecine.Stimulators.Using = false;
SAIN.SAINPlugin.LoadedPreset.GlobalSettings.General.UseTacticalFirstAid = false;
Protected(51);
SAIN.SAINPlugin.LoadedPreset.GlobalSettings.General.UseTacticalFirstAid = true;
if (!care.TryInterrupt(bot,52) || !care.Interrupted || !care.Pending || hands.CurrentOperation.Cancels != 1)
    throw new Exception("Factory zcc-08: confirmed close contact did not interrupt first aid");
// The request can precede the native callback by several updates.
if (care.TryInterrupt(bot,53) || hands.CurrentOperation.Cancels != 1) throw new Exception("Cancellation loop");
if (care.Finish(bot,54) || care.Blocked(bot,splint,arm,55) || care.Interrupted || care.Pending)
    throw new Exception("Interrupted first aid counted as a failed kit");
bot.EnemyController.GoalEnemy = null;
bot.EnemyController.VisibleEnemies.Add(threat);
care.Begin(bot, splint, arm);
threat.RealDistance = 10f;
if (!care.TryInterrupt(bot,56) || hands.CurrentOperation.Cancels != 2)
    throw new Exception("A new close threat during post-contact treatment was ignored");
{
    var hurt = new BotComponent();
    var aid = hurt.BotOwner.Medecine.FirstAid;
    var wounds = hurt.Player.HealthController;
    var rule = new TacticalFirstAid();
    var bandage = new Meds(EDamageEffectType.LightBleeding,10,50);
    hurt.Player.InventoryController.Items.Add(bandage);
    if (rule.Needed(hurt,0)) throw new Exception("A healthy bot wants first aid");
    wounds.Add<ILightBleeding>(leg);
    if (!rule.Needed(hurt,0)) throw new Exception("A treatable wound is not seen");
    if (aid.CurUsingMeds != null || aid._bodyPartToHeal != null) throw new Exception("Asking for the need picked an item");
    bandage.MedKitComponent.HpResource = 0;
    if (rule.Needed(hurt,0)) throw new Exception("A spent kit keeps the bot waiting");
    aid.Using = true;
    if (!rule.Needed(hurt,0)) throw new Exception("The need ends during a use");
    aid.Using = false;
    hurt.Allowed = false;
    aid.Damaged = aid.HaveSmth2Use = true;
    if (!rule.Needed(hurt,0) || aid.Searches != 1) throw new Exception("Other bots follow the game's own check");
}
Console.WriteLine("Factory first aid: close contacts, protection, scope, ownership and recovery passed.");
Console.WriteLine("R62/R110: native health and item boundaries, spent/replaced supplies, post-combat probe, fracture resolution and new limb passed.");

namespace EFT {
    enum EBodyPart { Common,Head,Chest,LeftArm,LeftLeg,RightArm,RightLeg,Stomach }
    enum EDamageEffectType { Fracture,LightBleeding,HeavyBleeding }
}
namespace EFT.HealthSystem {
    interface IFracture { EBodyPart BodyPart {get;} }
    interface ILightBleeding { } interface IHeavyBleeding { }
    class Injury(EBodyPart part): IFracture, ILightBleeding,IHeavyBleeding { public EBodyPart BodyPart=>part; }
    class Health {
        public EBodyPart? Destroyed; readonly List<(Type Type,Injury Wound)> effects = [];
        public void Add<T>(EBodyPart p) => effects.Add((typeof(T),new(p)));
        public void Clear() => effects.Clear();
        public bool IsBodyPartDestroyed(EBodyPart p) => Destroyed==p;
        public float Current = 60;
        public (float Maximum,float Current,float Normalized) GetBodyPartHealth(EBodyPart p,bool value) => (60,Current,Current/60);
        public T FindActiveEffect<T>(EBodyPart? p=null) where T:class => effects.FirstOrDefault(e=>e.Type==typeof(T) && (p==null || e.Wound.BodyPart==p)).Wound as T;
        public IEnumerable<T> FindActiveEffects<T>() where T:class => effects.Where(e=>e.Type==typeof(T)).Select(e=>e.Wound as T);
        public bool CanApplyItem(Meds med,EBodyPart part) => effects.Any(e=>e.Wound.BodyPart==part);
    }
}
namespace EFT.InventoryLogic {
    enum EquipmentSlot { Pockets,TacticalVest,Backpack,SecuredContainer,ArmBand }
    class Spec { public float Cost; }
    class Effects { public Dictionary<EDamageEffectType,Spec> DamageEffects = new(); }
    class Kit { public float HpResourceRate=25, HpResource; }
    class Meds { public int StackObjectsCount = 1;
        public Kit MedKitComponent=new(); public Effects HealthEffectsComponent=new();
        public Meds(EDamageEffectType e,float cost,float stock) { HealthEffectsComponent.DamageEffects.Add(e,new(){Cost=cost}); MedKitComponent.HpResource=stock; }
    }
    class Stimulator():Meds(EDamageEffectType.Fracture,0,0) {}
}
namespace SAIN.Components {
    class BotComponent { public Journal DiagnosticJournal => null; public class Journal { public void Detail(object bot,string key,string stage,object info,string target=null) {} } public Player Player=new(); public BotOwner BotOwner=new(); public bool Allowed=true; public Enemies EnemyController=new(); }
    class Enemies { public Enemy GoalEnemy; public List<Enemy> VisibleEnemies = []; }
    class Player {
        public Health HealthController=new(); public Inventory InventoryController=new();
        public object HandsController;
        public class MedsController { public Meds Item; public Operation CurrentOperation=new(); }
        public class Operation { public bool _finished; public int Cancels; public void Remove() => Cancels++; }
    }
    class Inventory { public List<Meds> Items=[]; public void GetAcceptableItemsNonAlloc<T>(EquipmentSlot[] slots,List<Meds> dest)=>dest.AddRange(Items); }
    class BotOwner { public Medecine Medecine=new(); public Settings Settings=new(); public Weapons WeaponManager=new(); }
    class Weapons { public WeaponState Grenades=new(), Reload=new(); }
    class WeaponState { public bool Reloading,ThrowindNow; }
    class Settings { public Files FileSettings=new(); }
    class Files { public Mind Mind=new(); }
    class Mind { public float PART_PERCENT_TO_HEAL=.9f; public bool MEDS_ONLY_SAFE_CONTAINER; }
    class Medecine { public FirstAid FirstAid=new(), SurgicalKit=new(), Stimulators=new(); public bool Using; }
    class FirstAid { public bool Using;
        public bool Native,IsBleeding; public EBodyPart? _bodyPartToHeal; public Meds CurUsingMeds; public bool Damaged,HaveSmth2Use; public int Searches; public void FindDamagedPart()=>Searches++; public bool ShallStartUse()=>Native; public bool CanUseByTime()=>true; }
    static class TacticalRoleScope { public static bool Supports(BotComponent b)=>b.Allowed; public static bool AllowsOpponent(BotComponent b,bool eligible)=>eligible; }
    static class TacticalIntegration { public static bool Allows(BotComponent b)=>b.Allowed; }
}
namespace SAIN.SAINComponent.Classes.EnemyClasses {
    class Enemy { public bool IsVisible, CanShoot, Valid=true, Eligible=true; public float RealDistance;
        public bool CheckValid()=>Valid; public string EnemyProfileId=>"contact"; public bool EnemyPlayer=>Eligible; }
}
namespace SAIN {
    static class SAINPlugin { public static Preset LoadedPreset=new(); }
    class Preset { public Global GlobalSettings=new(); }
    class Global { public General General=new(); }
    class General { public bool UseTacticalFirstAid=true; }
}
