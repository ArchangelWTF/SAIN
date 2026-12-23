using System.Reflection;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.JSInterop;
using MudBlazor.Services;
using SAIN.Preset.Shared.GlobalSettings.Categories.General;
using SAIN.Preset.Shared.Tactics;
using SAINServerMod.Web.Reflection;
using SAINServerMod.Services;
using SAINServerMod.Utils;
using SAINServerMod.Web.Components;
using SAINServerMod.Web.Pages;

if (args.Contains("--installed"))
{
    await InstalledEditor.Verify(AppContext.BaseDirectory, args.Contains("--fika"));
    return;
}
var catalog = TacticalCatalog.Settings.ToDictionary(s => s.Path);
if (args.Contains("--catalog"))
{
    Console.WriteLine(System.Text.Json.JsonSerializer.Serialize(catalog.Values.Select(f => new {
        f.Path, f.Title, f.Description, f.LegacyPath, f.IsBoolean, f.Min, f.Max })));
    return;
}
var registration = new ServiceCollection().AddLogging().AddSingleton<IJSRuntime, StaticJsRuntime>();
registration.AddMudServices();
await using var services = registration.BuildServiceProvider();
await using var renderer = new HtmlRenderer(services, services.GetRequiredService<ILoggerFactory>());
int checks = 0;
void Require(bool ok, string detail)
{
    checks++;
    if (!ok) throw new Exception(detail);
}
Task<string> Field(string path, string value, bool personal, string comparison = "")
{
    var setting = catalog[path];
    var args = ParameterView.FromDictionary(new Dictionary<string, object?>
    {
        [nameof(TacticalSettingField.Field)] = setting,
        [nameof(TacticalSettingField.Value)] = value,
        [nameof(TacticalSettingField.Comparison)] = comparison,
        [nameof(TacticalSettingField.BaseValue)] = TacticalCatalog.DefaultValue("Easy", setting),
        [nameof(TacticalSettingField.HasOverride)] = personal,
    });
    return renderer.Dispatcher.InvokeAsync(async () =>
        (await renderer.RenderComponentAsync<TacticalSettingField>(args)).ToHtmlString());
}

var general = new SAIN.Preset.Shared.GlobalSettings.Categories.General.GeneralSettings();
var scavOption = SainSearch.Collect(general, "Lighter Scav AI", false, false)
    .Single(hit => hit.Member.Member.Name == nameof(PerformanceSettings.LighterScavAI));
var scavSwitch = scavOption.Member.ToValue();
Require(scavOption.Breadcrumb == "Performance" && scavSwitch.Getter() is false && scavSwitch.Default() is false,
    "Lighter Scav AI is visible under Performance and defaults to off");
scavSwitch.Set(true);
var savedPerformance = SAINJsonUtil.Deserialize<PerformanceSettings>(SAINJsonUtil.Serialize(general.Performance))!;
Require(savedPerformance.LighterScavAI && !savedPerformance.PerformanceMode && !catalog.ContainsKey("General.Performance.LighterScavAI"),
    "Lighter Scav AI saves independently of Performance Mode and combat tactics");
Require(!SAINJsonUtil.Deserialize<PerformanceSettings>("""{"PerformanceMode":true}""")!.LighterScavAI,
    "older presets keep Lighter Scav AI off");

var diagnosticFields = SAINServerMod.Web.Reflection.SainReflection.Categories(general)
    .Single(section => section.Name == "Diagnostics").Members.ToDictionary(m => m.Member.Name);
var quietSetting = diagnosticFields[nameof(general.QuietLogging)];
var levelSetting = diagnosticFields[nameof(general.LogLevel)];
Require(quietSetting.Kind == SAINServerMod.Web.Reflection.SainFieldKind.Bool && (bool)quietSetting.GetValue()!, "global Quiet toggle");
Require(levelSetting.Kind == SAINServerMod.Web.Reflection.SainFieldKind.Enum && levelSetting.GetValue()!.ToString() == "Warnings" &&
    Enum.GetNames(levelSetting.ValueType).SequenceEqual(new[] { "Warnings", "Info", "Debug" }), "global log level choices");
quietSetting.SetValue(false);
levelSetting.SetValue(Enum.Parse(levelSetting.ValueType, "Info"));
Require(!general.QuietLogging && general.LogLevel.ToString() == "Info", "Global Settings writes effective diagnostics");

var number = await Field("General.TacticalDifficulty.PrefireChance", "27", true);
foreach (string expected in new[]{"Corner prefire chance", "Chance to prefire an eligible corner.", "Allowed range: 0 to 100",
    "value=\"27\"", "Use base value (30)"})
    Require(number.Contains(expected), expected);
var disabled = await Field("General.CoordinateSquadAssault", "false", false);
Require(disabled.Contains("type=\"checkbox\"") && !disabled.Contains(" checked"), "unchecked value");
Require(!disabled.Contains("Use base value"), "base value has no reset control");
var enabled = await Field("General.CoordinateSquadAssault", "true", true);
Require(enabled.Contains(" checked") && enabled.Contains("Coordinate squad assaults"), "labelled live switch");
Require(typeof(SainTacticsPage).GetCustomAttributes<AuthorizeAttribute>().Any(x => x.Policy == "Administrator"), "administrators only");
Require(typeof(SainTacticsPage).GetCustomAttributes<RouteAttribute>().Any(x => x.Template == "/sain/tactics"), "stable editor route");
var draft=TacticalCatalog.BuiltIn("Hard");
var journal=TacticalEditorIndex.Items;
Require(!catalog.Keys.Any(path => path.Contains("HumanOpponentsOnly")), "opponent filter is independent of every tactical profile");
Require(journal.Length==catalog.Count && journal.Select(i=>i.Field.Path).Distinct().Count()==catalog.Count,"all live fields once");
Require(journal.All(i=>!string.IsNullOrWhiteSpace(i.Help) && !string.IsNullOrWhiteSpace(i.Group)),"help and section for every field");
foreach (var field in catalog.Values)
    Require(!string.IsNullOrWhiteSpace(field.Description), $"Missing player-facing description: {field.Path}");
foreach (var sameHelp in journal.GroupBy(item => item.Help))
{
    // Columns of one personality setting intentionally use the same explanation.
    var definitions = sameHelp.Select(item => item.Field.Title.Split(" (")[0]).Distinct().ToArray();
    Require(definitions.Length == 1, $"Different settings share one description: {string.Join(", ", definitions)}");
}
Require(!journal.Any(i=>i.Field.Path.Contains("WriteTacticalJournal")),"diagnostic flag is not an editable tactical setting");
Require(TacticalEditorIndex.Find("Grenades","GrenadeJudgment.BaseChance","all",draft).Single().Field.Path=="General.GrenadeJudgmentChance","legacy name search");
Require(TacticalEditorIndex.Find("","", "switches",draft).All(i=>i.Field.IsBoolean),"switches only");
Require(TacticalEditorIndex.Find("","", "numbers",draft).Count() == catalog.Values.Count(f=>!f.IsBoolean),"all numeric settings discoverable");
var blocks = TacticalEditorLayout.Find("","","all",draft).ToArray();
var bush = blocks.Single(b => b.Key == "General.BushSuppression.Enabled");
Require(bush.Group == "Combat decisions" && bush.Entries.Length == 6 && bush.Entries.Skip(1).All(e => !e.Item.Field.IsBoolean),
    "Bush suppression groups five sliders under the switch");
Require(TacticalEditorIndex.Find("Combat decisions","bushes","numbers",draft)
    .Count(i => i.Field.Path.StartsWith("General.BushSuppression.")) == 5, "Bush options searchable by switch title");
var displayed = blocks.SelectMany(b => b.Entries).Select(e => e.Item.Field.Path).ToArray();
Require(displayed.Length == catalog.Count && catalog.Keys.ToHashSet().SetEquals(displayed), "all settings displayed exactly once");
foreach (var block in blocks)
{
    Require(block.Entries[0].Item.Field.Path == block.Key, $"owner first in {block.Key}");
    var cells = block.Entries.Where(e => e.Personality != null).Select(e => (e.Row,e.Personality)).ToList();
    Require(cells.Count == cells.Distinct().Count(), $"unique cells in {block.Key}");
}
Require(blocks.Single(b => b.Key == "General.TacticalEnvironment.CornerPrefire").Entries.Last().Item.Field.Path ==
    "General.TacticalDifficulty.PrefireChance", "difficulty value grouped with its native switch");
Require(blocks.Single(b => b.Key == "General.TacticalFear.Enabled").Entries.Count(e => e.Personality != null) ==
    catalog.Keys.Count(p => p.StartsWith("General.TacticalFear.Base.") || p.StartsWith("General.TacticalFear.Sensitivity.")), "fear matrix");
Require(blocks.Single(b => b.Key == "General.DoorTactics.RoomClear").Entries.Count(e => e.Personality == "GigaChad / Chad") == 1,
    "two personalities share a single room clear setting");
Require(!TacticalEditorIndex.Find("Doors","SquadStorm.Enabled","all",draft).Any(),"group and search intersect");
draft.Values["General.GrenadeJudgmentChance"]="41.5";
Require(TacticalEditorIndex.Find("","","overrides",draft).Single().Field.Path=="General.GrenadeJudgmentChance","only personal override");
Require(!TacticalEditorIndex.Find("","nonsensical test search","all",draft).Any(),"empty result");
Require(journal.Single(i=>i.Field.Path=="General.SightCloseDistance").Help.Contains("close-range"),"distance has specific help");
var compared = await Field("General.TacticalDifficulty.PrefireChance", "27", true, "Normal");
Require(compared.Contains("Normal reference: 45") && compared.Contains("Use base value (30)") &&
    compared.Contains("value=\"27\""), "comparing a reference preserves both the input and the actual base");
Require(!number.Contains("reference:"), "no secondary value unless comparison is requested");
foreach (var item in journal)
    foreach (var level in new[] { "Easy", "Normal", "Hard" })
        Require(item.Field.Parse(TacticalCatalog.DefaultValue(level, item.Field)) != null,
            $"reference value for {item.Field.Path} in {level}");
// Render the endpoints that the component sends, then round-trip the same native units.
var precise = TacticalCatalog.BuiltIn("Hard");
precise.Values["General.TacticalDifficulty.PrefireChance"] = "33.25";
precise.Values["General.TacticalDifficulty.AssaultRetry"] = "17.5";
precise.Values["General.TacticalThrowRange"] = "32.75";
precise.Values["General.BushSuppression.RustleChance"] = "70";
precise.Values["General.BushSuppression.GunshotChance"] = "90";
precise.Values["General.BushSuppression.MaxDistance"] = "65";
precise.Values["General.BushSuppression.Cooldown"] = "1.5";
precise.Values["General.BushSuppression.AimRadius"] = "0.25";
var nativeSettings = new SAIN.Preset.Shared.GlobalSettings.GlobalSettingsClass();
TacticalCatalog.Apply(precise,nativeSettings);
Require(nativeSettings.General.TacticalDifficulty.PrefireChance==33.25f &&
    nativeSettings.General.TacticalDifficulty.AssaultRetry==17.5f && nativeSettings.General.TacticalThrowRange==32.75f,
    "percentage points, seconds and metres use the value shown in the editor");
foreach (var entry in precise.Values)
{
    var html=await Field(entry.Key,entry.Value,true);
    Require(html.Contains($"value=\"{entry.Value}\""),"exact displayed decimal "+entry.Key);
}
foreach(var setting in catalog.Values.Where(v=>!v.IsBoolean && v.Min.HasValue && v.Max.HasValue))
{
    var floor=setting.Min.GetValueOrDefault();
    var ceiling=setting.Max.GetValueOrDefault();
    string Literal(double value)=>value.ToString("R",System.Globalization.CultureInfo.InvariantCulture);
    Require(setting.Parse(Literal(floor))!=null && setting.Parse(Literal(ceiling))!=null,"inclusive endpoints "+setting.Path);
    foreach(var wrong in new[]{floor-1,ceiling+1,double.NaN,double.PositiveInfinity})
    {
        bool rejected=false;
        try {setting.Parse(Literal(wrong));}catch(ArgumentException){rejected=true;}
        Require(rejected,"invalid value accepted "+setting.Path);
    }
}
var legacyDoors = new DoorSettings();
var doorFields = SainReflection.Members(legacyDoors);
Require(doorFields.Select(m => m.Member.Name).SequenceEqual(new[] { nameof(DoorSettings.DisableAllDoors) }),
    "only Disable All Doors is editable in the legacy door section");
var doorView = await renderer.Dispatcher.InvokeAsync(async () =>
    (await renderer.RenderComponentAsync<SainSettingsEditor>(ParameterView.FromDictionary(
        new Dictionary<string, object?> { [nameof(SainSettingsEditor.Target)] = legacyDoors }))).ToHtmlString());
Require(doorView.Contains("Disable All Doors") && !doorView.Contains("No Door Animations") &&
    !doorView.Contains("Always Push Open Doors"), "the rendered legacy door section offers only the working switch");
var disableDoors = doorFields.Single().ToValue();
Require(disableDoors.Getter() is false && disableDoors.Default() is false, "Disable All Doors starts and resets to off");
disableDoors.Set(true);
Require(legacyDoors.DisableAllDoors, "Disable All Doors remains editable");
foreach (var query in new[] { "No Door Animations", "Always Push Open Doors" })
    Require(SainSearch.Collect(legacyDoors, query, true, true).Count == 0, "legacy search hides " + query);
var savedDoors = SAINJsonUtil.Deserialize<DoorSettings>("""{"NoDoorAnimations":false,"InvertDoors":false,"DisableAllDoors":true}""")!;
var reopenedDoors = SAINJsonUtil.Deserialize<DoorSettings>(SAINJsonUtil.Serialize(savedDoors))!;
Require(!reopenedDoors.NoDoorAnimations && !reopenedDoors.InvertDoors && reopenedDoors.DisableAllDoors,
    "older custom presets retain the hidden keys and the selected door override on save");
LegacySettings.Verify(Require);
var hearingOwner = new SAIN.Preset.Shared.GlobalSettings.Categories.HearingSettings();
var delayDictionary = SainReflection.Members(hearingOwner).Single(m => m.Member.Name == "HEARINGDELAY_SETTINGS");
async Task<string> RenderDelays() => await renderer.Dispatcher.InvokeAsync(async () =>
    (await renderer.RenderComponentAsync<SainDictionaryEditor>(ParameterView.FromDictionary(
        new Dictionary<string, object?> { [nameof(SainDictionaryEditor.Member)] = delayDictionary }))).ToHtmlString());
Require((await RenderDelays()).Contains("Add sound override"), "empty delay overrides can be configured");
hearingOwner.HEARINGDELAY_SETTINGS[SAIN.Preset.Shared.Enums.SAINSoundType.Shot] = new();
Require((await RenderDelays()).Contains("Shot"), "saved sound override is listed");
await LibraryTabs.Verify(Require);
Console.WriteLine($"{checks} rendered tactical editor checks passed across {catalog.Count} published fields.");

sealed class StaticJsRuntime : IJSRuntime
{
    public ValueTask<T> InvokeAsync<T>(string identifier, object?[]? args) => ValueTask.FromResult(default(T)!);
    public ValueTask<T> InvokeAsync<T>(string identifier, CancellationToken token, object?[]? args) => InvokeAsync<T>(identifier, args);
}
