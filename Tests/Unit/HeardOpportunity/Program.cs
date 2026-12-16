using SAIN.Preset.Shared.Enums;
using SAIN.Preset.Shared.GlobalSettings.Categories;
using SAIN.Preset.Shared.Models.Preset.Personalities;
using SAIN.SAINComponent.Classes.EnemyClasses;

int checks = 0;
void Expect(bool passes, string why)
{
    if (!passes) throw new Exception(why);
    checks++;
}

var memory = new HeardOpportunity();
var settings = new TacticalOpportunitySettings();
void Hear(SAINSoundType type, float at) => memory.Hear(type,at,settings);
bool Reach(float at, float distance = 4, EPersonality personality = EPersonality.Normal,
    bool fire = false, bool threat = false) => memory.Reachable(at,distance,personality,fire,threat,settings);

Expect(!memory.HasEpisode && !Reach(0), "empty per-opponent memory");
Hear(SAINSoundType.FootStep,0);
Expect(!memory.HasEpisode, "footsteps are neutral");
Hear(SAINSoundType.Reload,1);
Expect(Reach(1,12.5f) && !Reach(1,12.6f), "arrival compared with the reload window");
Expect(Reach(1,15,EPersonality.Wreckless) && !Reach(1,15,EPersonality.Normal), "personality scales reach");
Expect(!Reach(1,11,fire:true) && !Reach(1,11,threat:true), "competing threats refuse a long route");
Expect(Reach(1,9.99f,fire:true,threat:true) && !Reach(1,10,fire:true), "close exception is strict");
Hear(SAINSoundType.Reload,3.4f);
Expect(!Reach(3.5f), "repeated sound does not extend the first episode");
Hear(SAINSoundType.Heal,4);
Expect(Reach(4,20), "different sound replaces the expired episode");
Hear(SAINSoundType.Sprint,4.2f);
Expect(!Reach(4.3f), "sprint interrupts");
Hear(SAINSoundType.Surgery,5);
Expect(Reach(5,19,fire:true,threat:true) && !Reach(5,20,threat:true), "surgery close radius");
Expect(!Reach(5,26), "maximum path length");
Hear(SAINSoundType.Shot,5.1f);
Expect(!Reach(5.2f), "shot interrupts");
Expect(memory.IsInterrupted(5.2f) && !memory.IsInterrupted(50), "danger closes only the current opportunity");
Hear(SAINSoundType.Looting,6);
Expect(Reach(7) && !Reach(8), "loot window bound");
Expect(!memory.IsInterrupted(7), "new personal cue clears the interrupted episode");
Hear(SAINSoundType.Looting,37);
Expect(Reach(37), "silence rearms a repeated action");
Hear(SAINSoundType.GrenadePin,37.1f);
Expect(!Reach(37.2f), "grenade interrupts");
Hear(SAINSoundType.DryFire,38);
Expect(Reach(39) && !Reach(39.5f), "dry fire duration");
Expect(!Reach(float.NaN) && !Reach(38,float.PositiveInfinity) && !Reach(37) && !Reach(38,-1), "invalid time or path");
settings.Enabled=false;
Expect(!Reach(38), "disabled setting");
Expect(!new HeardOpportunity().Reachable(38,1,EPersonality.Normal,false,false,settings), "no cross-actor transfer");
Console.WriteLine($"{checks} personal sound opportunity checks passed.");
