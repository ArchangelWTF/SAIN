using EFT;
using SAIN;
using SAIN.Components;
using SAIN.Patches.Talk;

// F-L04 retains native SAIN behavior. Exercise the real prefix return values and
// hearing notification; the EFT voice bank, Harmony binding and speakers are outside this test.
var player = new Player { IsAI = true };
var botTalk = new BotTalk { _owner = player };
var manager = new BotManagerComponent();
BotManagerComponent.Instance = manager;
var talkSettings = SAINPlugin.LoadedPreset.GlobalSettings.Talk;
var checks = 0;

foreach (bool patchingDisabled in new[] { false, true })
{
    talkSettings.DisableBotTalkPatching = patchingDisabled;
    foreach (var phrase in new[] { EPhraseTrigger.OnBeingHurt, EPhraseTrigger.OnAgony, EPhraseTrigger.OnDeath })
    {
        manager.BotHearing.Calls.Clear();
        Check(BotTalkPatch.PatchPrefix(botTalk, phrase), $"BotTalk.Say allows {phrase}, patchingDisabled={patchingDisabled}");
        Check(PlayerTalkPatch.PatchPrefix(player, phrase, default, false), $"Player.Say allows {phrase}, patchingDisabled={patchingDisabled}");
        Check(manager.BotHearing.Calls.SequenceEqual([(phrase, player)]), $"hearing receives {phrase} once from the same player");
    }

    // Both routes must still distinguish an ordinary managed-bot phrase.
    manager.BotHearing.Calls.Clear();
    Check(BotTalkPatch.PatchPrefix(botTalk, EPhraseTrigger.OnFirstContact) == patchingDisabled, "ordinary BotTalk.Say");
    Check(PlayerTalkPatch.PatchPrefix(player, EPhraseTrigger.OnFirstContact, default, false) == patchingDisabled, "ordinary Player.Say");
    Check(manager.BotHearing.Calls.Count == (patchingDisabled ? 1 : 0), "ordinary hearing notification follows the prefix decision");
}

talkSettings.DisableBotTalkPatching = false;
player.MovementContext.OnPainkillers = true;
PlayerHurtPatch.PatchPrefix(player, 4f);
Check(player.Speaker.Played.Count == 0, "minor pain on painkillers does not request an extra clip");
PlayerHurtPatch.PatchPrefix(player, 5f);
Check(player.Speaker.Played.SequenceEqual([EPhraseTrigger.OnBeingHurt]), "larger hit may request the injury phrase");
SAINEnableClass.Bot.Talk.PlayerInEarshot = false;
PlayerHurtPatch.PatchPrefix(player, 5f);
Check(player.Speaker.Played.Count == 1, "SAIN does not request an extra hurt clip outside earshot");

Console.WriteLine($"F-L04 native SAIN voice prefixes: {checks} checks passed.");

void Check(bool condition, string message)
{
    if (!condition)
        throw new InvalidOperationException(message);
    checks++;
}
