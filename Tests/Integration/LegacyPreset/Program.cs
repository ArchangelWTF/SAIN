using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using System.Text.Json;
using System.Text.Json.Serialization;
using SAIN.Preset.Shared.BotSettings.SAINSettings;
using SAIN.Preset.Shared.BotSettings.SAINSettings.Categories;
using SAIN.Preset.Shared.Enums;
using SAIN.Preset.Shared.GlobalSettings;
using SAIN.Preset.Shared;
using SAINServerMod.Extensions;

// Execute the built SAIN binding and the actual EFT Current getters without starting a raid.
string game = args[0];
string clientPath = Path.GetFullPath(args[1]);
string[] paths = [Path.GetDirectoryName(clientPath), Path.Combine(game, "EscapeFromTarkov_Data/Managed"),
    Path.Combine(game, "BepInEx/core"), Path.Combine(game, "BepInEx/plugins/spt")];
AssemblyLoadContext.Default.Resolving += (ctx, name) =>
{
    foreach (var folder in paths)
    {
        var path = Path.Combine(folder, name.Name + ".dll");
        if (File.Exists(path)) return ctx.LoadFromAssemblyPath(path);
    }
    return null;
};
var eft = Assembly.Load("Assembly-CSharp");
var client = AssemblyLoadContext.Default.LoadFromAssemblyPath(clientPath);
var type = eft.GetType("BotSettingsComponents", true);
var native = RuntimeHelpers.GetUninitializedObject(type);
void Init(string key)
{
    var field = type.GetField(key);
    field.SetValue(native, RuntimeHelpers.GetUninitializedObject(field.FieldType));
}
Init("Core");
Init("Look");
var apply = client.GetType("SAIN.Extensions.SainSettingsExtensions", true)
    .GetMethod("Apply", [typeof(SAINCoreSettings), type]);
var currentType = eft.GetType("BotCurrentSettings", true);
var modify = currentType.GetMethod("Apply");
var modifier = modify.GetParameters()[0].ParameterType;
void Scale(object current, DifficultySettings settings)
{
    var mods = Activator.CreateInstance(modifier);
    modifier.GetField("VisibleDistCoef").SetValue(mods, settings.VisibleDistCoef);
    modifier.GetField("RuntimeVisionEffectK").SetValue(mods, settings.GainSightCoef);
    modifier.GetField("AccuratySpeedCoef").SetValue(mods, settings.ACCURACY_SPEED_COEF);
    modifier.GetField("ScatteringCoef").SetValue(mods, settings.ScatteringCoef);
    modify.Invoke(current, [mods, -1f]);
}
string[] names = ["CurrentVisibleDistance", "RuntimeVisionEffectsK", "CurrentAccuratySpeed", "CurrentScattering", "CurrentScatteringClose"];
var getters = names.Select(n => currentType.GetProperty(n)).ToArray();
int checks = 0;
float[] Check(object current, SAINCoreSettings values, DifficultySettings global, DifficultySettings role)
{
    apply.Invoke(null, [values, native]);
    float[] expected = [
        values.VisibleDistance * (global.VisibleDistCoef * role.VisibleDistCoef),
        values.GainSightCoef * (global.GainSightCoef * role.GainSightCoef),
        values.AccuratySpeed * (global.ACCURACY_SPEED_COEF * role.ACCURACY_SPEED_COEF),
        values.ScatteringPerMeter * (global.ScatteringCoef * role.ScatteringCoef),
        values.ScatteringClosePerMeter * (global.ScatteringCoef * role.ScatteringCoef)
    ];
    var actual = getters.Select(g => (float)g.GetValue(current)).ToArray();
    for (int i = 0; i < actual.Length; i++)
    {
        if (!float.IsFinite(actual[i]) || Math.Abs(expected[i] - actual[i]) > .0001f)
            throw new Exception($"{names[i]} expected {expected[i]}, got {actual[i]}");
        checks++;
    }
    return actual;
}

var json = new JsonSerializerOptions { IncludeFields = true, Converters = { new JsonStringEnumConverter() } };
using var file = JsonDocument.Parse(File.ReadAllText(args[2]));
var preset = file.RootElement;
var global = preset.GetProperty("GlobalSettings").GetProperty("Difficulty").Deserialize<DifficultySettings>(json);
var groups = preset.GetProperty("BotSettings").EnumerateObject().ToArray();
Dictionary<ESainWildSpawnType, SAINSettingsGroupClass> NewGroups() => groups.ToDictionary(g => Enum.Parse<ESainWildSpawnType>(g.Name, true),
    g => new SAINSettingsGroupClass(Enum.GetValues<ESainBotDifficulty>()) { WildSpawnType = Enum.Parse<ESainWildSpawnType>(g.Name, true) });
foreach (var difficulty in new[] { SAINDifficulty.veryhard, SAINDifficulty.deathwish })
{
    var tuned = GlobalSettingsClass.CreateDetached();
    difficulty.ApplyTuning(tuned, NewGroups());
    if (tuned.Shoot.BOT_RECOIL_COEF != .55f || tuned.Shoot.BOT_RECOIL_DECAY_COEF != .3f)
        throw new Exception($"Unexpected recoil tuning for {difficulty}");
}
var generated = NewGroups();
var standard = GlobalSettingsClass.CreateDetached();
SAINDifficulty.hard.ApplyTuning(standard, generated);
foreach (var group in groups)
{
    foreach (var entry in group.Value.GetProperty("Settings").EnumerateObject())
    {
        var role = Enum.Parse<ESainWildSpawnType>(group.Name, true);
        var level = Enum.Parse<ESainBotDifficulty>(entry.Name, true);
        var defaults = generated[role].Settings[level];
        var savedCore = entry.Value.GetProperty("Core").Deserialize<SAINCoreSettings>(json);
        var savedScale = entry.Value.GetProperty("Difficulty").Deserialize<DifficultySettings>(json);
        foreach (var (label, profile, common, local) in new[] {
            ("Base", defaults.Core, standard.Difficulty, defaults.Difficulty),
            ("Saved", savedCore, global, savedScale) })
        {
            object current = Activator.CreateInstance(currentType, [native, null]);
            Scale(current, common);
            Scale(current, local);
            var baseline = Check(current, profile, common, local);
            var edited = new SAINCoreSettings { VisibleDistance = 331, GainSightCoef = 1.31f,
                AccuratySpeed = .47f, ScatteringPerMeter = .076f, ScatteringClosePerMeter = .041f };
            Check(current, edited, common, local);
            var reloaded = Check(current, profile, common, local);
            if (!baseline.SequenceEqual(reloaded)) throw new Exception("Reload drift");
            if (level == ESainBotDifficulty.normal && group.Name is "pmcUSEC" or "assault")
                Console.WriteLine($"{label} {role} {level} = {string.Join(", ", baseline)}");
        }
    }
}
Console.WriteLine($"{checks} native settings checks passed for {groups.Length} roles across base, saved, edited and reloaded values.");
