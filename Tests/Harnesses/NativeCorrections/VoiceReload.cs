internal partial class VoiceSubscription
{
    internal sealed class SAINPresetClass
    {
        public SAINPresetClass GlobalSettings => this;
        public SAIN.Preset.Shared.GlobalSettings.Categories.TalkSettings Talk = new();
    }
    protected static class PresetHandler
    {
        internal static event Action<SAINPresetClass> OnPresetUpdated;
        internal static void Reload(SAINPresetClass p) => OnPresetUpdated?.Invoke(p);
    }
    protected virtual void UpdatePresetSettings(SAINPresetClass p) { }
}
internal partial class VoiceReload
{
    private sealed class VoiceState
    {
        public bool CanFakeDeathRare, CanBegForLife, CanTaunt, BotTaunts, CanRespondToEnemyVoice;
        public float FakeDeathChance, TauntMaxDistance, TauntFrequency;
        public VoiceState Mind => this;
        public VoiceState Talk => this;
        public VoiceState GroupTalk => this;
        internal readonly List<SAINPresetClass> Applied = new();
        public void updateConfigSettings(SAINPresetClass p) => Applied.Add(p);
    }
    private VoiceState Bot = new();
    private VoiceState PersonalitySettings => Bot;
    private VoiceState FileSettings => Bot;
    private static class TacticalRoleScope { public static bool OwnsNativeCorrections(VoiceState b)=>true; }
    private static class Logger { public static void LogAndNotifyError(string message)=>throw new Exception(message); }
    private bool CanFakeDeath,CanBegForLife,CanTaunt,_canRespondToEnemy;
    private float _randomizationFactor=1,FakeDeathChance,TauntDist,TauntFreq,
        _friendlyResponseChance,_friendlyResponseChanceAI,_friendlyResponseDistance,_friendlyResponseDistanceAI,
        _friendlyResponseFrequencyLimit,_friendlyResponseMinRandom,_friendlyResponseMaxRandom;

    internal static void Verify(Action<bool,string> check)
    {
        var voice = new VoiceReload();
        voice.Init();
        try
        {
            foreach (float n in new[]{3f,57f,0f})
            {
                var preset = new SAINPresetClass();
                preset.Talk.FriendlyReponseChance=n;
                voice.Bot.FakeDeathChance=n/2;
                PresetHandler.Reload(preset);
                check(voice.Bot.Applied.Last()==preset && voice.FakeDeathChance==n/2 && voice._friendlyResponseChance==n,
                    "Existing group, own voice and new preset share the same reload");
            }
        }
        finally { voice.Dispose(); }
        PresetHandler.Reload(new());
        check(voice.Bot.Applied.Count==3,"Disposed talk owner unsubscribed");
    }
}
