using SAIN.Preset.Shared.GlobalSettings.Categories;
using SAIN.SAINComponent.Classes.EnemyClasses;

int checks = 0;
void Expect(bool passes, string why)
{
    if (!passes) throw new Exception(why);
    checks++;
}

var config = new TacticalOpponentSettings();
bool CanSee(bool visible = true, bool personal = true, float age = 0, float elapsed = 1, float distance = 10)
    => OpponentObservationMemory.CanSee(config,visible,personal,age,elapsed,distance);
Expect(CanSee(distance:50,age:.5f,elapsed:.5f), "inclusive distance and time boundaries");
Expect(!CanSee(visible:false) && !CanSee(personal:false), "personal sight required");
Expect(!CanSee(age:.51f) && !CanSee(elapsed:.49f) && !CanSee(distance:50.1f), "old, brief or distant observations rejected");
Expect(!CanSee(distance:float.NaN) && !CanSee(elapsed:float.PositiveInfinity), "invalid observation");
var memory = new OpponentObservationMemory();
memory.RecordWeapon("smg",10);
memory.Body = new("visible-protection","seen-torso",10,.6f);
memory.Head = new("none-visible","seen-head",10,.6f);
memory.Injury = new("possibly-injured","heard-surgery",10,.35f);
Expect(memory.Read(10,config).Weapon.Source == "seen-hands", "independent weapon source");
Expect(memory.Read(12.5f,config).Weapon.Confidence == .4f, "confidence fades from the original sample");
Expect(memory.Read(13,config).Injury.Value == null && memory.Read(13,config).Head.Value == "none-visible", "injury expires independently");
Expect(memory.Read(15,config).Weapon.Value == null && memory.Read(15,config).Body.Value == "visible-protection", "different protection lifetime");
Expect(memory.Read(25,config).Head.Value == null && memory.Read(9,config).Head.Value == null, "never return future or expired observations");
memory.RecordWeapon("modded-unknown",30);
Expect(memory.Read(30,config).Weapon.Value == null, "unknown hands remain unknown");
Expect(new OpponentObservationMemory().Read(10,config).Body.Value == null, "different opponents have independent records");
config.Enabled = false;
Expect(!CanSee() && memory.Read(10,config).Injury.Value == null, "disabled configuration");
config.WeaponRange = 8;
config.ProtectionRange = 100;
config.Update();
Expect(config.ProtectionRange == 8, "protection range bounded by weapon observation range");
var unarmored = new OpponentClue("none-visible", "seen-torso", 10, .6f);
var pistol = new OpponentClue("pistol", "seen-hands", 10, .8f);
var contact = new OpponentObservation(pistol, unarmored, default, default);
float Score(float now, bool heard = false) => SAIN.SAINComponent.Classes.Decision.SquadAssaultEvidence.Score(contact, now, heard);
Expect(Math.Abs(Score(10) - .6f) < .001f, "squad uses personally observed equipment");
Expect(Math.Abs(Score(10, true) - 1f) < .001f, "personal hearing and visual cues combine");
Expect(Score(23) == 0 && Score(9) == 0, "expired and future equipment ignored");
Expect(SAIN.SAINComponent.Classes.Decision.SquadAssaultEvidence.Score(default, 10, false) == 0, "unobserved equipment adds no weakness");
foreach (bool isAi in new[] {true, false})
{
    var enemy = new ObservedEnemy();
    var events = new EnemyEvents(enemy);
    enemy.EnemyPlayer.IsAI = isAi;
    enemy.EnemyPlayer.HandsController.Item = new EFT.InventoryLogic.Weapon { WeapClass = "pistol" };
    enemy.Vision.VisibleStartTime = 18;
    foreach (var part in Enum.GetValues<EFT.EBodyPart>())
        enemy.Vision.EnemyParts.Parts[part] = new Part { TimeSeen = 18 };
    float next = 0;
    void Observe(float time)
    {
        UnityEngine.Time.time = time;
        UnityEngine.Time.frameCount++;
        events.ObserveVisibleOpponent(10, ref next);
    }
    enemy.IsVisible = false;
    Observe(20);
    Expect(events.GetObservedOpponent().Weapon.Value == null, $"hidden equipment, AI={isAi}");
    enemy.IsVisible = true;
    Observe(21);
    var seen = events.GetObservedOpponent();
    Expect(seen.Weapon.Value == "pistol" && seen.Body.Value == "none-visible" && seen.Head.Value == "none-visible",
        $"visible equipment read from the actor, AI={isAi}");
    float SquadScore() => SAIN.SAINComponent.Classes.Decision.SquadAssaultEvidence.Score(events.GetObservedOpponent(), UnityEngine.Time.time, false);
    Expect(Math.Abs(SquadScore() - .75f) < .001f, $"unarmored score, AI={isAi}");
    enemy.EnemyPlayer.Inventory.Equipment.Slots[EFT.InventoryLogic.EquipmentSlot.ArmorVest] =
        new EFT.InventoryLogic.Slot { ContainedItem = new EFT.InventoryLogic.Item { Armor = new() } };
    Observe(22);
    Expect(events.GetObservedOpponent().Body.Value == "visible-protection" && Math.Abs(SquadScore() - .45f) < .001f,
        $"visible armor changes squad decision input, AI={isAi}");
    // A replacement contact for the same human starts with no equipment clues.
    var nextEncounter = new EnemyEvents(enemy);
    Expect(nextEncounter.GetObservedOpponent().Weapon.Value == null, "Old encounter did not seed the next one");
    enemy.EnemyPlayer.HandsController.Item = new EFT.InventoryLogic.Weapon { WeapClass = "assaultRifle" };
    enemy.IsVisible = false;
    float nextScan = 0;
    UnityEngine.Time.time = 23;
    UnityEngine.Time.frameCount++;
    nextEncounter.ObserveVisibleOpponent(10, ref nextScan);
    Expect(nextEncounter.GetObservedOpponent().Weapon.Value == null, "An unseen equipment swap remains unknown");
    enemy.IsVisible = true;
    UnityEngine.Time.time = 24;
    UnityEngine.Time.frameCount++;
    nextEncounter.ObserveVisibleOpponent(10, ref nextScan);
    Expect(nextEncounter.GetObservedOpponent().Weapon.Value != null &&
        nextEncounter.GetObservedOpponent().Weapon.Value != "pistol", "Personally seeing the new weapon updates the new encounter");
    UnityEngine.Time.time = 60;
    Expect(SquadScore() == 0, $"expired equipment, AI={isAi}");
}
Console.WriteLine($"{checks} perceived opponent checks passed.");
