using System.Reflection;
using System.Runtime.Serialization;
using System.Text.Json;
using EFT;
using SAIN.Preset.Shared.GlobalSettings.Categories;
using SAIN;
using SAIN.Components;
using SAIN.Patches.Talk;

var player = Actor(WildSpawnType.pmcUSEC);
var botTalk = new BotTalk { _owner = new BotOwner(player) };
var manager = new BotManagerComponent();
BotManagerComponent.Instance = manager;
var talkSettings = SAINPlugin.LoadedPreset.GlobalSettings.Talk;
var checks = 0;

var field = typeof(TalkSettings).GetField(nameof(TalkSettings.MuteBotPainVoices));
Check(field.IsDefined(typeof(DataMemberAttribute)), "the setting is part of the preset contract");
Check(talkSettings.MuteBotPainVoices, "new presets mute bot pain by default");
var json = new JsonSerializerOptions { IncludeFields = true };
Check(JsonSerializer.Deserialize<TalkSettings>("{}", json).MuteBotPainVoices, "older presets default to muted");
var unmuted = new TalkSettings { MuteBotPainVoices = false };
Check(!JsonSerializer.Deserialize<TalkSettings>(JsonSerializer.Serialize(unmuted, json), json).MuteBotPainVoices,
    "an explicit choice to enable pain voices survives saving");

var observedAi = Actor(WildSpawnType.assault, playerScav: true, ai: false);
observedAi.Speaker.OnDemandOnly = false;
var localPlayer = Actor(WildSpawnType.pmcUSEC, ai: false);
localPlayer.IsYourPlayer = true;
localPlayer.Speaker.OnDemandOnly = false;
var unknown = new Player { IsAI = true, Profile = null };
(string Name, Player Player, bool Target)[] actors =
[
    ("USEC", player, true),
    ("BEAR", Actor(WildSpawnType.pmcBEAR), true),
    ("AI player scav", Actor(WildSpawnType.assault, playerScav: true), true),
    ("unmanaged AI player scav", Actor(WildSpawnType.assault, playerScav: true, managed: false), true),
    ("ordinary scav", Actor(WildSpawnType.assault), false),
    ("boss with a player-scav marker", Actor(WildSpawnType.bossTagilla, playerScav: true), false),
    ("guard", Actor(WildSpawnType.followerBully), false),
    ("raider", Actor(WildSpawnType.pmcBot), false),
    ("rogue", Actor(WildSpawnType.exUsec), false),
    ("assault group", Actor(WildSpawnType.assaultGroup, playerScav: true), false),
    ("human PMC", Actor(WildSpawnType.pmcUSEC, ai: false), false),
    ("human scav", Actor(WildSpawnType.assault, playerScav: true, ai: false), false),
    ("observed AI player scav", observedAi, true),
    ("local human with a modified speaker", localPlayer, false),
    ("unknown role", unknown, false)
];
foreach (bool patchingDisabled in new[] { false, true })
{
    talkSettings.DisableBotTalkPatching = patchingDisabled;
    foreach (bool mute in new[] { true, false })
    {
        talkSettings.MuteBotPainVoices = mute;
        foreach (var (name, actor, target) in actors)
        {
            foreach (bool alive in new[] { true, false })
            {
                actor.HealthController.IsAlive = alive;
                foreach (var phrase in Enum.GetValues<EPhraseTrigger>())
                {
                    bool deathCry = phrase == EPhraseTrigger.OnDeath || (!alive && phrase == EPhraseTrigger.OnAgony);
                    bool audible = !mute || !target || deathCry;
                    bool nativeLine = phrase is EPhraseTrigger.OnDeath or EPhraseTrigger.OnAgony or EPhraseTrigger.OnBeingHurt or EPhraseTrigger.OnBreath;
                    bool vanillaRoute = nativeLine || patchingDisabled || actor.ProfileId != "managed";
                    string context = $"{name}, {phrase}, alive={alive}, mute={mute}, vanilla={patchingDisabled}";
                    if (actor.IsAI)
                    {
                        var talk = new BotTalk { _owner = new BotOwner(actor) };
                        Check(BotTalkPatch.PatchPrefix(talk, phrase) == (audible && (vanillaRoute || !alive)), $"BotTalk.Say: {context}");
                    }
                    manager.BotHearing.Calls.Clear();
                    bool playerSay = audible && (vanillaRoute || !actor.IsAI);
                    Check(PlayerTalkPatch.PatchPrefix(actor, phrase, default, false) == playerSay, $"Player.Say: {context}");
                    Check(playerSay ? manager.BotHearing.Calls.SequenceEqual([(phrase, actor)]) : manager.BotHearing.Calls.Count == 0,
                        $"hearing: {context}");
                    Check(SpeakerPlayPatch.PatchPrefix(actor.Speaker, phrase) == audible, $"direct or queued playback: {context}");
                    Check(SpeakerPlayDirectPatch.PatchPrefix(actor.Speaker, phrase) == audible, $"indexed network playback: {context}");
                    Check(SpeakerPlayExternalPatch.PatchPrefix(actor.Speaker, phrase) == audible, $"external voice bank: {context}");
                }
            }

            actor.HealthController.IsAlive = true;
            actor.Speaker.Played.Clear();
            PlayerHurtPatch.PatchPrefix(actor, 10f);
            bool extraCry = actor.IsAI && actor.ProfileId == "managed" && !patchingDisabled && !(mute && target);
            Check(actor.Speaker.Played.Count == (extraCry ? 1 : 0), $"{name}: extra hit cry, vanilla={patchingDisabled}, mute={mute}");
        }
    }

    // Both routes must still distinguish an ordinary managed-bot phrase.
    manager.BotHearing.Calls.Clear();
    Check(BotTalkPatch.PatchPrefix(botTalk, EPhraseTrigger.OnFirstContact) == patchingDisabled, "ordinary BotTalk.Say");
    Check(PlayerTalkPatch.PatchPrefix(player, EPhraseTrigger.OnFirstContact, default, false) == patchingDisabled, "ordinary Player.Say");
    Check(manager.BotHearing.Calls.Count == (patchingDisabled ? 1 : 0), "ordinary hearing notification follows the prefix decision");
}

talkSettings.MuteBotPainVoices = true;
var world = new GameWorld();
Comfort.Common.Singleton<GameWorld>.Instance = world;
var detached = Actor(WildSpawnType.pmcBEAR);
detached.Speaker.TrackTransform = null;
world.Players[detached.Speaker.Id] = detached;
Check(!SpeakerPlayPatch.PatchPrefix(detached.Speaker, EPhraseTrigger.OnFight), "detached transform resolves the registered speaker");
var unrelatedSpeaker = new BaseSpeaker { Id = detached.Speaker.Id, TrackTransform = null };
Check(SpeakerPlayPatch.PatchPrefix(unrelatedSpeaker, EPhraseTrigger.OnFight), "a reused ID does not mute an unrelated speaker");
Comfort.Common.Singleton<GameWorld>.Instance = null;

talkSettings.DisableBotTalkPatching = false;
talkSettings.MuteBotPainVoices = false;
player.Speaker.Played.Clear();
player.MovementContext.OnPainkillers = true;
PlayerHurtPatch.PatchPrefix(player, 4f);
Check(player.Speaker.Played.Count == 0, "minor pain on painkillers does not request an extra clip");
PlayerHurtPatch.PatchPrefix(player, 5f);
Check(player.Speaker.Played.SequenceEqual([EPhraseTrigger.OnBeingHurt]), "larger hit may request the injury phrase");
SAINEnableClass.Bot.Talk.PlayerInEarshot = false;
PlayerHurtPatch.PatchPrefix(player, 5f);
Check(player.Speaker.Played.Count == 1, "SAIN does not request an extra hurt clip outside earshot");

Console.WriteLine($"F-L04 native SAIN voice prefixes: {checks} checks passed.");

static Player Actor(WildSpawnType role, bool playerScav = false, bool ai = true, bool managed = true)
{
    var actor = new Player { IsAI = ai, ProfileId = managed ? "managed" : "unmanaged" };
    actor.Speaker.OnDemandOnly = !ai;
    actor.Profile.Info.Settings.Role = role;
    actor.Profile.PlayerScavMarker = playerScav;
    return actor;
}

void Check(bool condition, string message)
{
    if (!condition)
        throw new InvalidOperationException(message);
    checks++;
}
