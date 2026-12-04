using EFT;
using SAIN.Models.Enums;
using SAIN.SAINComponent.Classes.WeaponFunction;
using UnityEngine;

var controller = new AimDownSightsController();
var bot = controller.Bot;
var weapon = controller.BotOwner.WeaponManager.ShootController;
var hardAim = (BotAimingData)controller.BotOwner.AimingManager.CurrentAiming;
int checks = 0;
void Check(bool valid, string name)
{
    if (!valid) throw new Exception(name);
    checks++;
}
void Tick(float time) { Time.time = time; controller.ManualUpdate(); }

Tick(1);
Check(!controller.SightsLoweredWhileMoving && weapon.Commands.Count == 0, "Sights initially down remain under native control");
controller.SetADS(true, true);
Tick(1.3f);
Check(controller.SightsLoweredWhileMoving && !hardAim.HardAim && weapon.Commands.SequenceEqual([true,false]),
    "Eligible movement lowers both native controls");
Tick(1.4f);
Check(weapon.Commands.Count == 2, "Confirmed physical command is not repeated");
controller.GivePriorityToFire();
Check(weapon.IsAiming && hardAim.HardAim && !controller.SightsLoweredWhileMoving && controller.NativeQueries == 1,
    "Preparing a shot restores the current native wish immediately");
Tick(1.5f);
Check(weapon.IsAiming && !controller.SightsLoweredWhileMoving, "Recent shot and stability delay protect aim");
Tick(2);
Check(controller.SightsLoweredWhileMoving, "Stable travel can resume");
controller.NativeWish = false;
bot.Cover.CoverInUse = new();
Tick(2.1f);
Check(!controller.SightsLoweredWhileMoving && !weapon.IsAiming && controller.NativeQueries == 2,
    "Arrival at cover recomputes a changed native wish");
bot.Cover.CoverInUse = null;
controller.NativeWish = true;
controller.SetADS(true, true);
bot.Aim.AimStatus = AimStatus.Aiming;
Tick(3);
Check(!controller.SightsLoweredWhileMoving && weapon.IsAiming, "An active aiming solution takes priority");
bot.Aim.AimStatus = AimStatus.NoTarget;
bot.Mover.ActivePath.Status = EBotMoveStatus.DoorInteraction;
Tick(3.3f);
Check(!controller.SightsLoweredWhileMoving && weapon.IsAiming, "Door interaction retains the weapon");
bot.Mover.ActivePath.Status = EBotMoveStatus.Moving;
Tick(3.6f);
Check(controller.SightsLoweredWhileMoving, "Walking resumes outside the doorway");
bot.Authority = false;
int prior = controller.NativeQueries;
Tick(3.7f);
Check(!controller.SightsLoweredWhileMoving && controller.NativeQueries == prior,
    "A handover releases ownership without commanding another controller");
Console.WriteLine($"{checks} live-controller method checks passed for M10.");
