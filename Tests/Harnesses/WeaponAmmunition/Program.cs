using System;
using EFT.InventoryLogic;

var owner = new BotOwner();
var gun = new Weapon();
var manager = owner.WeaponManager;
int checks = 0;
void Check(BotOwner source, int expectedCount, float expectedRatio)
{
    float result = Reader.CalcAmmoRatio(source, out int count);
    if (count != expectedCount || Math.Abs(result - expectedRatio) > .000001f || !float.IsFinite(result))
        throw new Exception($"Ammo {count}, ratio {result}; expected {expectedCount}, {expectedRatio}");
    float detailed = Reader.CalcAmmoRatio(source, out int detailedCount, out int capacity);
    if (detailedCount != count || result != detailed || (capacity > 0 ? (float)count / capacity : 0f) != result)
        throw new Exception("Inconsistent loaded count or capacity");
    checks++;
}
Check(null, 0, 0);
Check(owner, 0, 0);
manager.ShootController.Item = gun;
gun.Mag = new Magazine { MaxCount = 20 };
manager.Reload.BulletCount = 21; // Native BotReload.BulletCount includes one chambered cartridge.
Check(owner, 21, 1.05f);
manager.Reload.BulletCount = 14;
Check(owner, 14, .7f);
gun.Mag = null;
manager.Reload.BulletCount = 0;
Check(owner, 0, 0);
manager.Reload.BulletCount = 1; // EFT can report one during an internal reload with the bolt open.
Check(owner, 1, 0);
gun.Mag = new Magazine { MaxCount = 30 };
Check(owner, 1, 1f/30);
gun.ReloadMode = Weapon.EReloadMode.OnlyBarrel;
gun.Chambers = new object[2];
Check(owner, 1, .5f);
manager.Reload.BulletCount = 2;
Check(owner, 2, 1f);
manager.Reload.BulletCount = 1;
gun.Chambers = null;
Check(owner, 1, 0);
manager.Reload = null;
Check(owner, 0, 0);
Console.WriteLine($"{checks} native weapon ammunition checks passed.");

internal class BotOwner { public WeaponManager WeaponManager = new(); }
internal class WeaponManager { public Reload Reload = new(); public Shooter ShootController = new(); }
internal class Reload { public int BulletCount; }
internal class Shooter { public Weapon Item; }
internal class Magazine { public int MaxCount; }
namespace EFT.InventoryLogic
{
    internal class Weapon
    {
        internal enum EReloadMode { Magazine, OnlyBarrel }
        public EReloadMode ReloadMode;
        public object[] Chambers;
        public Magazine Mag;
        public Magazine GetCurrentMagazine() => Mag;
    }
}
