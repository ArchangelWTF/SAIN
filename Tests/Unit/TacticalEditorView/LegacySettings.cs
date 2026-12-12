using SAIN.Preset.Shared.BotSettings.SAINSettings.Categories;
using SAIN.Preset.Shared.GlobalSettings.Categories;
using SAIN.Preset.Shared.GlobalSettings.Categories.General;
using SAIN.Preset.Shared.Personalities.BasePersonality.Categories;
using SAIN.Preset.Shared.Enums;
using SAINServerMod.Utils;
using SAINServerMod.Web.Reflection;

internal static class LegacySettings
{
    internal static void Verify(Action<bool, string> require)
    {
        void Hidden<T>(T owner, params string[] keys) where T : class
        {
            var members = SainReflection.Members(owner);
            foreach (var key in keys)
            {
                require(members.All(m => m.Member.Name != key), key + " hidden from editor");
                require(SainSearch.Collect(owner, key, true, true).All(h => h.Member.Member.Name != key), key + " hidden from search");
                var json = SAINJsonUtil.Serialize(owner);
                require(json.Contains("\"" + key + "\""), key + " preserved on disk");
            }
        }

        Hidden(new SAINShootSettings(),
            nameof(SAINShootSettings.AUTOMATIC_FIRE_SCATTERING_COEF));
        Hidden(new MindSettings(),
            nameof(MindSettings.GlobalAggression));
        Hidden(new SAINMindSettings(),
            nameof(SAINMindSettings.Aggression));
        Hidden(new PersonalityGeneralSettings(),
            nameof(PersonalityGeneralSettings.AggressionMultiplier));
        Hidden(new HearingSettings(),
            nameof(HearingSettings.HEAR_DISPERSION_MIN_DISTANCE_THRESH),
            nameof(HearingSettings.HEAR_MODIFIER_MAX_AFFECT_DIST),
            nameof(HearingSettings.BaseSoundRange_MovementTurnSkid),
            nameof(HearingSettings.JUMP_SOUND_RANGE),
            nameof(HearingSettings.JUMP_SOUND_INTERVAL));
        Hidden(new MoveSettings(),
            nameof(MoveSettings.BotSprintNotMovingThreshold),
            nameof(MoveSettings.EditSprintSpeed));
        Hidden(new DebugGizmoSettings(),
            nameof(DebugGizmoSettings.DebugDrawBlindCorner),
            nameof(DebugGizmoSettings.DebugDrawRecoilGizmos),
            nameof(DebugGizmoSettings.DebugSearchGizmos),
            nameof(DebugGizmoSettings.DrawDoorLinks),
            nameof(DebugGizmoSettings.DrawLightGizmos),
            nameof(DebugGizmoSettings.DrawNavMeshSamplingGizmos));
        Hidden(new DebugLogSettings(),
            nameof(DebugLogSettings.DebugHearing));
        Hidden(new FlashlightSettings(),
            nameof(FlashlightSettings.SillyMode));

        void Editable(object owner, params string[] keys)
        {
            foreach (var key in keys)
            {
                var value = SainReflection.Members(owner).Single(m => m.Member.Name == key).ToValue();
                require(value.CanWrite, key + " editable");
            }
        }
        Editable(new SAINCoreSettings(), nameof(SAINCoreSettings.VisibleDistance), nameof(SAINCoreSettings.GainSightCoef),
            nameof(SAINCoreSettings.AccuratySpeed), nameof(SAINCoreSettings.ScatteringPerMeter), nameof(SAINCoreSettings.ScatteringClosePerMeter));
        Editable(new SAINGrenadeSettings(), nameof(SAINGrenadeSettings.TimeSinceSeenBeforeThrow));
        Editable(new PersonalityCoverSettings(), nameof(PersonalityCoverSettings.ShiftCoverTimeMultiplier));
        Editable(new PersonalityRushSettings(), nameof(PersonalityRushSettings.CanBunnyHop));
        Editable(new MoveSettings(), nameof(MoveSettings.PRONE_SUPPRESS_TOGGLE), nameof(MoveSettings.BOT_NOMOVE_RECALC_TIME),
            nameof(MoveSettings.BotSprintNotMovingCheckFreq), nameof(MoveSettings.BotSprintCurrentCornerAngleMax));
        var hearing = new HearingSettings();
        Editable(hearing, nameof(HearingSettings.HEARINGDELAY_SETTINGS), nameof(HearingSettings.HEAR_DISPERSION_MIN),
            nameof(HearingSettings.HEAR_DISPERSION_BULLET_FELT_MOD));
        var baseline = SainReflection.Members(hearing).Single(m => m.Member.Name == nameof(HearingSettings.BaseHearingDelaySettings));
        var fields = SainReflection.Categories(baseline.GetValue()!, baseline.WriteBack).SelectMany(c => c.Members).ToList();
        require(fields.Count == 6, "all hearing delay fields are shown");
        var expected = new[] { .12f, .34f, .56f, .78f, .8f, 1.4f };
        for (int i = 0; i < fields.Count; i++)
        {
            var field = fields[i];
            require(field.CanWrite && field.Meta.HasRange && field.Meta.Max >= expected[i], field.Member.Name + " range");
            require(field.DefaultValue() is float reset && reset == (i < 4 ? .2f : 1f), field.Member.Name + " reset");
            field.ToValue().Set(expected[i]);
        }
        require(hearing.BaseHearingDelaySettings.Equals(new HearingDelaySettings(.12f,.34f,.56f,.78f,.8f,1.4f)),
            "all six edits reach the owning preset");
        SainSearch.Collect(hearing,"out of combat",true,true).Single(h => h.Member.Member.Name == "AtPeace").Member.ToValue().Set(.21f);
        require(hearing.BaseHearingDelaySettings.AtPeace == .21f, "search editor writes nested structs back");
        var overrides = hearing.HEARINGDELAY_SETTINGS;
        overrides[SAINSoundType.Shot] = hearing.BaseHearingDelaySettings;
        var entries = SainReflection.Members(overrides[SAINSoundType.Shot], v => overrides[SAINSoundType.Shot] = (HearingDelaySettings)v!);
        entries.Single(m => m.Member.Name == "AtPeace").ToValue().Set(.48f);
        entries.Single(m => m.Member.Name == "RandomizationMax").ToValue().Set(1.75f);
        var reopened = SAINJsonUtil.Deserialize<HearingSettings>(SAINJsonUtil.Serialize(hearing))!;
        require(reopened.BaseHearingDelaySettings.Equals(hearing.BaseHearingDelaySettings), "default hearing delay round trip");
        require(reopened.GetDelaySettings(SAINSoundType.Shot).Equals(new HearingDelaySettings(.48f,.34f,.56f,.78f,.8f,1.75f)),
            "edited dictionary entry persists without mutating the default");
        require(reopened.GetDelaySettings(SAINSoundType.Sprint).AtPeace == .21f, "unlisted sounds use the base delay");
        reopened.HEARINGDELAY_SETTINGS.Clear();
        require(SAINJsonUtil.Deserialize<HearingSettings>(SAINJsonUtil.Serialize(reopened))!.GetDelaySettings(SAINSoundType.Shot).AtPeace == .21f,
            "removed overrides stay removed");
        var saved = SAINJsonUtil.Deserialize<MoveSettings>("""{"EditSprintSpeed":true,"BotSprintNotMovingThreshold":1.1,"BotSprintCurrentCornerAngleMax":25}""")!;
        var roundTrip = SAINJsonUtil.Deserialize<MoveSettings>(SAINJsonUtil.Serialize(saved))!;
        require(roundTrip.EditSprintSpeed && roundTrip.BotSprintNotMovingThreshold == 1.1f && roundTrip.BotSprintCurrentCornerAngleMax == 25,
            "old presets keep explicit settings, including hidden fields");
#if DEBUG
        require(SainReflection.Members(new DebugGizmoSettings()).Any(m => m.Member.Name == nameof(DebugGizmoSettings.DebugDrawAimGizmos)),
            "debug builds expose the aiming overlay");
#else
        Hidden(new DebugGizmoSettings(), nameof(DebugGizmoSettings.DebugDrawAimGizmos));
#endif
    }
}
