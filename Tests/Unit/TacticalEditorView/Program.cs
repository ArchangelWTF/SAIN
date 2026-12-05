using System.Reflection;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using SAIN.Preset.Shared.Tactics;
using SAINServerMod.Services;
using SAINServerMod.Web.Components;
using SAINServerMod.Web.Pages;

var catalog = TacticalCatalog.Settings.ToDictionary(s => s.Path);
if (args.Contains("--catalog"))
{
    Console.WriteLine(System.Text.Json.JsonSerializer.Serialize(catalog.Values.Select(f => new {
        f.Path, f.Title, f.Description, f.LegacyPath, f.IsBoolean, f.Min, f.Max })));
    return;
}
await using var services = new ServiceCollection().AddLogging().BuildServiceProvider();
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

var number = await Field("General.TacticalDifficulty.PrefireChance", "27", true);
foreach (string expected in new[]{"Corner prefire chance", "Chance to prefire an eligible corner.", "Allowed range: 0 to 100",
    "value=\"27\"", "Use base value (30)"})
    Require(number.Contains(expected), expected);
var disabled = await Field("General.CoordinateSquadAssault", "false", false);
Require(disabled.Contains("type=\"checkbox\"") && !disabled.Contains("checked"), "unchecked value");
Require(!disabled.Contains("Use base value"), "base value has no reset control");
var enabled = await Field("General.CoordinateSquadAssault", "true", true);
Require(enabled.Contains("checked") && enabled.Contains("Coordinate squad assaults"), "labelled live switch");
Require(typeof(SainTacticsPage).GetCustomAttributes<AuthorizeAttribute>().Any(x => x.Policy == "Administrator"), "administrators only");
Require(typeof(SainTacticsPage).GetCustomAttributes<RouteAttribute>().Any(x => x.Template == "/sain/tactics"), "stable editor route");
var draft=TacticalCatalog.BuiltIn("Hard");
var journal=TacticalEditorIndex.Items;
Require(journal.Length==catalog.Count && journal.Select(i=>i.Field.Path).Distinct().Count()==catalog.Count,"all live fields once");
Require(journal.All(i=>!string.IsNullOrWhiteSpace(i.Help) && !string.IsNullOrWhiteSpace(i.Group)),"help and section for every field");
Require(!journal.Any(i=>i.Field.Path.Contains("WriteTacticalJournal")),"diagnostic flag is not an editable tactical setting");
Require(TacticalEditorIndex.Find("Grenades","GrenadeJudgment.BaseChance","all",draft).Single().Field.Path=="General.GrenadeJudgmentChance","legacy name search");
Require(TacticalEditorIndex.Find("","", "switches",draft).All(i=>i.Field.IsBoolean),"switches only");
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
Console.WriteLine($"{checks} rendered tactical editor checks passed across {catalog.Count} published fields.");
