using EFT.InventoryLogic;
using SAIN.SAINComponent.Classes.Decision;
using static EFT.Player;

internal static class CombatReloadCases
{
    internal static void Run(Action<bool, string> check)
    {
        var weapon = new Weapon { Magazine = new() { Count = 2 } };
        var chamber = weapon.Chambers[0];
        chamber.ContainedItem = new Ammo();
        bool Keep(float distance = 10.2f, bool visible = true, bool clear = true, bool incoming = false, bool rushing = false)
            => CombatReload.KeepReady(weapon, visible, clear, distance, incoming, rushing);
        check(!Keep(visible: false, rushing: true), "Keep the detachable magazine ranking for a hidden opponent");
        check(Keep() && Keep(9.9f), "M4 with 3/31 must not reload at first contact on either side of 10 m");
        check(!Keep(visible: false) && !Keep(clear: false), "An obstructed shot still permits a tactical reload");
        check(!Keep(70) && Keep(70, incoming: true), "Keep distant reload ranking unless exchanging fire");
        weapon.Magazine.Count = 0;
        check(Keep(), "One chambered round can still fire");
        weapon.MalfState.State = Weapon.EMalfunctionState.Misfire;
        check(!Keep(), "A misfire cannot defend the bot");
        weapon.MalfState.State = Weapon.EMalfunctionState.None;
        chamber.ContainedItem = new Ammo { IsUsed = true };
        check(!Keep(), "A spent casing is not a last shot");
        chamber.ContainedItem = null;
        check(!Keep(), "An empty weapon must be allowed to reload");

        weapon.ReloadMode = Weapon.EReloadMode.ExternalMagazineWithInternalReloadSupport;
        var sks = new FirearmController.ReloadInternalMagWithOpenBoltOperation { _magazine = weapon.Magazine };
        var hands = new FirearmController { Item = weapon, CurrentHandsOperation = sks };
        var interruption = new CombatReload.Interruption();
        check(CombatReload.NeedToDefend(false, false, .4f), "A recent hit during reload does not require visual reacquisition");
        check(!CombatReload.NeedToDefend(false, true, 2f), "A stale hit and a possible firing lane alone must not interrupt");
        void Wait(string reason)
        {
            interruption.RequestFinish(hands);
            check(sks.Requests == 0 && !interruption.Active, reason);
        }
        Wait("Never interrupt before EFT permits it");
        sks.CanAbort = true;
        Wait("A reload flag does not imply a usable round");
        sks.AmmoToLoadIntoMag = 1;
        Wait("No cartridge left in the reserved stack");
        sks._ammoPack.Rounds.Add(new Ammo { Caliber = "wrong" });
        Wait("An incompatible round cannot be chambered");
        sks._ammoPack.Rounds.Add(new Ammo());
        sks.AmmoToLoadIntoMag = 2;
        sks._magazine = new Magazine();
        Wait("Do not interrupt a different magazine");
        sks._magazine = weapon.Magazine;
        interruption.RequestFinish(hands);
        interruption.RequestFinish(hands);
        check(sks.Requests == 1 && sks.ReloadAborted, "Finish at the next insert, once only");
        check(weapon.Magazine.Count == 0 && weapon.ChamberAmmoCount == 0, "EFT alone commits the pending cartridges");
        interruption.Observe(weapon, true, 2.83f);
        interruption.Observe(weapon, false, 4.83f);
        check(!interruption.Hold(weapon, true), "Do not block a needed reload if no round was chambered");
        chamber.ContainedItem = new Ammo();
        interruption.Observe(weapon, false, 5.77f);
        check(interruption.Hold(weapon, true), "Pilot 3: keep the SKS ready while the opponent briefly leaves view");
        interruption.Observe(weapon, false, 6.17f);
        check(interruption.Hold(weapon, true), "Pilot 5: pause starts when hands are free, not when the interrupt was requested");
        check(!interruption.Hold(weapon, false), "A safe lull still permits a top-off");
        check(!interruption.Hold(new Weapon(), true), "Do not transfer the pause to a different weapon");
        interruption.Observe(weapon, false, 7.84f);
        check(!interruption.Active && !interruption.Hold(weapon, true), "The short pause expires even under pressure");
        check(Keep(50), "Do not immediately restart a slow reload with a live target");
        check(Keep(8, visible: false, clear: false, rushing: true), "Keep a loaded SKS ready while rushing back into contact");
        check(!Keep(8, visible: false, clear: false), "A hidden enemy does not block a top-off after the rush");
        chamber.ContainedItem = null;
        check(!Keep(8, visible: false, rushing: true), "An empty SKS can still reload during a rush");
        chamber.ContainedItem = new Ammo();

        weapon.ReloadMode = Weapon.EReloadMode.InternalMagazine;
        var tube = new FirearmController.ReloadInternalMagOperation { _magazine = weapon.Magazine, AmmoToLoadIntoMag = 1 };
        hands.CurrentHandsOperation = tube;
        interruption.RequestFinish(hands);
        check(tube.Requests == 0, "A loaded chamber does not override animation safety");
        tube.CanAbort = true;
        chamber.ContainedItem = null;
        interruption.RequestFinish(hands);
        check(tube.Requests == 0, "A pending tube shell does not guarantee a live chamber");
        chamber.ContainedItem = new Ammo();
        interruption.RequestFinish(hands);
        check(tube.Requests == 1, "A chambered shell is enough to defend the bot");
        interruption.Observe(null, false, 9f);
        check(!interruption.Active, "Changing hands clears the pause");
        hands.CurrentHandsOperation = new object();
        check(!CombatReload.LoadsOneAtATime(hands), "Do not take over a detachable reload");
    }
}

namespace EFT
{
    internal partial class Player
    {
        internal partial class FirearmController
        {
            internal object CurrentHandsOperation;
            internal sealed class AmmoPack
            {
                internal readonly List<Ammo> Rounds = new();
                internal Ammo GetAmmoToReload(int i) => Rounds.ElementAtOrDefault(i);
            }
            internal abstract class ReloadInternalMagBase
            {
                internal Magazine _magazine;
                internal readonly AmmoPack _ammoPack = new();
                internal int AmmoToLoadIntoMag, Requests;
                internal bool CanAbort, ReloadAborted;
                internal void SetTriggerPressed(bool pressed)
                {
                    Requests++;
                    ReloadAborted |= pressed && CanAbort;
                }
            }
            internal sealed class ReloadInternalMagOperation : ReloadInternalMagBase { }
            internal sealed class ReloadInternalMagWithOpenBoltOperation : ReloadInternalMagBase { }
        }
    }
}
