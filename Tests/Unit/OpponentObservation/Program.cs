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
Console.WriteLine($"{checks} perceived opponent checks passed.");
