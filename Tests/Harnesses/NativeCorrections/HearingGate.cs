using SAIN.Preset.Shared.GlobalSettings.Categories;
using Vector3 = System.Numerics.Vector3;

internal partial class HearingGate
{
    internal enum SAINSoundType { FootStep, Sprint }
    internal enum EnvironmentType { Indoor, Outdoor }
    internal sealed class AISoundData
    {
        public AISoundData Sound => this;
        public AISoundData PlayerComponent => this;
        public AISoundData Player => this;
        public AISoundData Enemy => this;
        public SAINSoundType SoundType;
        public Vector3 Position;
        public float Volume, Range, PlayerDistance;
        public bool IsMovementPlayback, IsGunShot, UseGaitRange, InLineOfSight;
        public float TimeCreated => 0;
        public float ReactionDelay => .2f;
        public string ProfileId => "source";
    }
    private sealed class Actor
    {
        internal DiagnosticJournalStub DiagnosticJournal => null;
        internal string ProfileId => "observer";
        public Actor Info=>this; public Actor Difficulty=>this; public Actor PlayerComponent=>this;
        public Actor Equipment=>this; public Actor GearInfo=>this; public Actor GoalEnemy=>this;
        public Actor Transform=>this; public Actor VelocityData=>this;
        public Actor Memory=>this; public Actor Location=>this;
        public float HearingDistanceModifier=>1; public float VelocityMagnitudeNormal=>1;
        public bool HasEarPiece, HasEnemy; public bool IsIndoors=>true;
        public string EnemyProfileId=>"source"; public Vector3 Position=>default;
        public EnvironmentType Environment=>EnvironmentType.Indoor;
    }
    private readonly Actor Bot=new();
    private Actor Player=>Bot;
    private static HearingSettings _settings => SAINPlugin.LoadedPreset.GlobalSettings.Hearing;
    private class SAINPlugin
    {
        internal static SAINPlugin LoadedPreset=new();
        internal SAINPlugin GlobalSettings=>this; internal HearingSettings Hearing=new();
    }
    private static class TacticalRoleScope { public static bool Supports(Actor b, AISoundData opponent)=>false; }
    private static class TacticalIntegration { public static bool Allows(Actor b)=>false; public static bool IsAwakeTarget(string id)=>true; }
    private static class TacticalPerception
    {
        public static float HearingRange(object f,float r,float d,float h,float env,float occ,bool gun) =>
            throw new Exception("Tactical floor hearing called while disabled");
    }
    private bool DetectGaitSound(AISoundData _) => throw new Exception("Tactical gait called while disabled");
    private static class Time { public static float time => 0; }
    private static class Mathf
    {
        public static float Max(float a,float b)=>Math.Max(a,b);
        public static float Abs(float n)=>Math.Abs(n);
        public static float Clamp(float n,float min,float max)=>Math.Clamp(n,min,max);
    }
    private static class EFTMath
    {
        public static float Roll;
        public static bool RandomBool(float chance) => Roll < chance;
    }
    private bool ShallLimitAI(AISoundData _) => false;
    private float occlusion;
    private float CalcEnvironmentMod(AISoundData _) => 1;
    private float CalcConditionMod(SAINSoundType _) => 1;
    private float CalcOcclusionMod(AISoundData _, SAINSoundType t) => occlusion;
    internal static void Verify(Action<bool,string> check)
    {
        var gate=new HearingGate();
        _settings.FloorHearing.Enabled=false;
        _settings.MovementSounds.Enabled=false;
        _settings.MaxFootstepAudioDistance=60;
        _settings.MaxFootstepAudioDistanceNoHeadphones=35;
        foreach(bool headset in new[]{true,false})
        foreach(float height in new[]{0f,3.2f,6f})
        foreach(float rainVolume in new[]{1f,.5f})
        foreach(float blocked in new[]{1f,.65f})
        foreach(float distance in new[]{5f,20f,30f,41f})
        foreach(float roll in new[]{0f,99.99f})
        {
            gate.Bot.HasEarPiece=headset;gate.occlusion=blocked;EFTMath.Roll=roll;
            var input=new AISoundData { Volume=rainVolume, Range=50, Position=new(0,height,0), PlayerDistance=distance };
            bool chance=gate.DoIDetectFootsteps(input);
            bool range=distance<=50*rainVolume*Math.Clamp(blocked,_settings.HEAR_MODIFIER_MIN_CLAMP,_settings.HEAR_MODIFIER_MAX_CLAMP);
            check(gate.CheckIfSoundHeard(input)==(chance && range),"Native detection then effective range in Off");
            input.IsMovementPlayback=true; input.UseGaitRange=true;
            check(!gate.CheckIfSoundHeard(input),"Synthetic copy suppressed in Off");
        }
    }
}
