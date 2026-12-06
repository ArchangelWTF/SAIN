using EFT;
using EFT.HealthSystem;
using EFT.InventoryLogic;
using SAIN.Components;
using SAIN.SAINComponent.Classes;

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
bool CheckFracture(bool inCombat) => inCombat ? care.Ready(bot) : care.TryFracture(bot,false);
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
if (care.Ready(bot) || care.TryFracture(bot,false)) throw new Exception("Cleared effect still treated");
health.Add<ILightBleeding>(leg); health.Destroyed = leg;
first.Native = first.IsBleeding = true;
first._bodyPartToHeal = leg;
var empty = new Meds(EDamageEffectType.LightBleeding,1,0); var full = new Meds(EDamageEffectType.LightBleeding,1,1);
inv.Items.Clear(); inv.Items.AddRange([empty,full]); first.CurUsingMeds=empty;
if (!care.Ready(bot) || first.CurUsingMeds!=full) throw new Exception("Bleeding destroyed leg missed usable kit");
full.MedKitComponent.HpResource = 0;
if (care.Ready(bot) || TacticalFirstAid.Useful(bot,full,leg)) throw new Exception("Spent kit reused");
health.Clear(); health.Destroyed = null; first.IsBleeding = false;
if (TacticalFirstAid.Useful(bot,full,leg)) throw new Exception("Uninjured previous part");
health.Add<IFracture>(arm); first.Native = false; inv.Items.Add(splint); splint.MedKitComponent.HpResource=10;
if (!care.Ready(bot) || first._bodyPartToHeal!=arm || first.CurUsingMeds!=splint) throw new Exception("New injury was hidden by old kit");
bot.BotOwner.Medecine.Using=true;
if (care.Ready(bot)) throw new Exception("External native treatment replaced");
bot.BotOwner.Medecine.Using=false;
bot.Allowed=false;
if (care.Ready(bot)) throw new Exception("Out of scope");
Console.WriteLine("R62/R110: native health and item boundaries, spent/replaced supplies, post-combat probe, fracture resolution and new limb passed.");

namespace EFT {
    enum EBodyPart { Common,Head,Chest,LeftArm,LeftLeg }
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
        public (float Maximum,float Current,float Normalized) GetBodyPartHealth(EBodyPart p,bool value) => (60,60,1);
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
    class Meds {
        public Kit MedKitComponent=new(); public Effects HealthEffectsComponent=new();
        public Meds(EDamageEffectType e,float cost,float stock) { HealthEffectsComponent.DamageEffects.Add(e,new(){Cost=cost}); MedKitComponent.HpResource=stock; }
    }
    class Stimulator():Meds(EDamageEffectType.Fracture,0,0) {}
}
namespace SAIN.Components {
    class BotComponent { public Player Player=new(); public BotOwner BotOwner=new(); public bool Allowed=true; }
    class Player { public Health HealthController=new(); public Inventory InventoryController=new(); }
    class Inventory { public List<Meds> Items=[]; public void GetAcceptableItemsNonAlloc<T>(EquipmentSlot[] slots,List<Meds> dest)=>dest.AddRange(Items); }
    class BotOwner { public Medecine Medecine=new(); public Settings Settings=new(); public Weapons WeaponManager=new(); }
    class Weapons { public WeaponState Grenades=new(), Reload=new(); }
    class WeaponState { public bool Reloading,ThrowindNow; }
    class Settings { public Files FileSettings=new(); }
    class Files { public Mind Mind=new(); }
    class Mind { public float PART_PERCENT_TO_HEAL=.9f; public bool MEDS_ONLY_SAFE_CONTAINER; }
    class Medecine { public FirstAid FirstAid=new(); public bool Using; }
    class FirstAid { public bool Native,IsBleeding; public EBodyPart? _bodyPartToHeal; public Meds CurUsingMeds; public bool ShallStartUse()=>Native; public bool CanUseByTime()=>true; }
    static class TacticalRoleScope { public static bool Supports(BotComponent b)=>b.Allowed; }
    static class TacticalIntegration { public static bool Allows(BotComponent b)=>b.Allowed; }
}
namespace SAIN {
    static class SAINPlugin { public static Preset LoadedPreset=new(); }
    class Preset { public Global GlobalSettings=new(); }
    class Global { public General General=new(); }
    class General { public bool UseTacticalFirstAid=true; }
}
