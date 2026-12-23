using System.Text.Json;
using SAIN.Preset.Shared.GlobalSettings;
using SAIN.Preset.Shared.Tactics;
using SAINServerMod.Services;

int checks=0;
void Require(bool pass,string name) {checks++; if(!pass) throw new Exception(name);}
void Reject(Action apply,string name)
{
    try {apply();} catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or InvalidDataException) {checks++;return;}
    throw new Exception(name);
}
var current=new GlobalSettingsClass();
var sample=GlobalSettingsClass.CreateDetached();
var all=TacticalCatalog.Settings.ToArray();
Require(ReferenceEquals(GlobalSettingsClass.Instance,current),"listing profile fields preserves the active preset");
Require(all.Length>200 && all.Select(f=>f.Path).Distinct().Count()==all.Length,"complete, unique settings");
Require(!all.Any(f=>f.Path.Contains("VerboseLogs")||f.Path.Contains("ForcePersonality")||f.Path.EndsWith("BotsUseGrenades")),"native and debug fields excluded");
foreach (string name in new[] {"Easy","Normal","Hard"})
{
    sample.General.BotsUseGrenades=false;
    TacticalCatalog.Apply(TacticalCatalog.BuiltIn(name),sample);
    Require(!sample.General.BotsUseGrenades,"native preset stays intact");
    Require(sample.General.BushSuppression is { Enabled:true, RustleChance:40f, GunshotChance:65f,
        MaxDistance:35f, Cooldown:4f, AimRadius:1.1f }, name+" preserves RC3 bush reactions");
    Require(sample.General.GrenadeJudgmentChance==(name=="Hard"?50:name=="Normal"?37.5f:25),name+" donor chance");
    Require(sample.General.TacticalDifficulty.PrefireChance==(name=="Hard"?60:name=="Normal"?45:30),name+" native corner prefire");
    Require(sample.General.TacticalDifficulty.ThrowRetryMax==(name=="Hard"?6:name=="Normal"?7.5:9),name+" throw delay");
    var chad=SAIN.Preset.Shared.Models.Preset.Personalities.EPersonality.Chad;
    var assaultByPersonality = new Dictionary<string,double> {
        ["Rat"]=35, ["Normal"]=80, ["Chad"]=100, ["GigaChad"]=100,
        ["Wreckless"]=100, ["Timmy"]=60, ["SnappingTurtle"]=35, ["Coward"]=10
    };
    Require(sample.General.TacticalDifficulty.AssaultChance.Count==assaultByPersonality.Count,name+" all squad roles");
    foreach(var pair in sample.General.TacticalDifficulty.AssaultChance)
        Require(pair.Value==assaultByPersonality[pair.Key.ToString()]*(name=="Hard"?1:name=="Normal"?.75:.5),name+" "+pair.Key+" participation");
    Require(sample.General.TacticalDifficulty.AssaultRetry==(name=="Hard"?20:name=="Normal"?25:30),name+" squad retry");
    Require(sample.General.TacticalDifficulty.ChaseChance[chad]==(name=="Hard"?75:name=="Normal"?56.25:37.5),name+" corner chase chance");
    Require(sample.General.DoorTactics.RoomClearChance==45 && sample.General.DoorTactics.RoomClearWrecklessChance==60,name+" door style weights");
    Require(sample.General.DoorTactics.SearchRoomClearChance==70,name+" donor search admission is independent of difficulty");
    foreach(var field in all) field.Parse(TacticalCatalog.DefaultValue(name,field));
}
var custom=TacticalCatalog.BuiltIn("Normal"); custom.Name="Late raids";
var off = TacticalCatalog.BuiltIn(TacticalCatalog.Off);
TacticalCatalog.Apply(off,sample);
Require(!sample.CombatTacticsEnabled && !sample.General.TacticsForPmcs && !sample.General.TacticsForAiPlayerScavs,
    "Off releases every role and the tactical runtime");
object ReadField(TacticalSetting setting) => setting.Path.Split('.').Aggregate((object)sample,
    (parent, name) => parent.GetType().GetField(name)!.GetValue(parent)!);
Require(all.Where(f=>f.IsBoolean).All(f=>Equals(ReadField(f),false)) && !sample.General.BotsUseGrenades,
    "Off disables every tactical switch and preserves the SAIN preset");
var changedOff = off.Copy();
changedOff.Values["General.TacticsForPmcs"] = "true";
Reject(()=>TacticalCatalog.Apply(changedOff,sample),"Off cannot acquire enabled overrides");
TacticalCatalog.Apply(TacticalCatalog.BuiltIn("Hard"),sample);
Require(sample.CombatTacticsEnabled && sample.General.TacticsForPmcs && sample.General.TacticalDifficulty.PrefireChance==60 &&
    !sample.General.BotsUseGrenades,"Hard re-enables tactics and leaves ordinary settings alone");
custom.Values["General.TacticsForPmcs"]="false";
custom.Values["General.TacticalFear.Base.Rat"]="0.42";
TacticalCatalog.Apply(custom,sample);
Require(!sample.General.TacticsForPmcs && sample.General.TacticalFear.Base.Any(p=>p.Key.ToString()=="Rat"&&p.Value==.42),"nested setting and personality override");
TacticalCatalog.RestoreOwned(current,sample);
Require(sample.General.TacticsForPmcs && !sample.General.BotsUseGrenades,"restore native tactical fields only");
var bad=custom.Copy();
bad.Values["General.BotsUseGrenades"]="true";
Reject(()=>TacticalCatalog.Apply(bad,sample),"unknown");
Require(sample.General.TacticsForPmcs,"invalid import was atomic");
bad=custom.Copy();bad.Values["General.GrenadeJudgmentChance"]="NaN";
Reject(()=>TacticalCatalog.Validate(bad),"invalid number");
bad.Values["General.GrenadeJudgmentChance"]="101";
Reject(()=>TacticalCatalog.Validate(bad),"out of range");
bad=custom.Copy();bad.Version=2;
Reject(()=>TacticalCatalog.Validate(bad),"unsupported format");
bad=custom.Copy();bad.Values["General.Doors.DoorTransitAnticipation"]="1";bad.Values["General.Doors.DoorTransitSlowDistance"]="2";
Reject(()=>TacticalCatalog.Validate(bad),"incompatible door distances");
var folder=Directory.CreateTempSubdirectory("sain-tactical-profile-");
TacticalImport Preview(string json) {using var doc=JsonDocument.Parse(json);return TacticalPresetImport.Preview(doc.RootElement);}
var old=Preview("""{"Format":"COMET preset","Version":1,"Name":"DEV copy","Settings":{"DifficultyPreset":"Normal","EnablePmcs":false,"DoorTransit":{"Enabled":false,"FutureKey":7}}}""");
Require(old.Profile.Values.Count==2 && old.Unmapped.Single()=="DoorTransit.FutureKey = 7","review legacy mappings before saving");
TacticalCatalog.Apply(old.Profile,sample);
Require(!sample.General.TacticsForPmcs && !sample.General.Doors.DoorTransitEnabled,"legacy values applied");
Require(Preview("""{"EnablePmcs":true,"DoorTransit":{"Enabled":false}}""").Profile.Name=="Imported COMET","raw COMET configuration");
Require(Preview(JsonSerializer.Serialize(custom)).Profile.Values.Count==2,"native export envelope");
var partialDoors=Preview("""{"Format":"COMET preset","Version":1,"Name":"Door override","Settings":{"DifficultyPreset":"Easy","DoorJumpPeek":{"Chances":{"Normal":95}}}}""");
TacticalCatalog.Apply(partialDoors.Profile,sample);
var doors=sample.General.DoorTactics;
Require(doors.RoomClearNormalChance*doors.ChanceMultiplier==95,"custom absolute admission above the Easy ceiling");
Require(doors.ChadChance*doors.ChanceMultiplier==17.5 && doors.RatChance*doors.ChanceMultiplier==25,"omitted personalities retain effective Easy defaults");
Require(doors.RoomClearChance==45 && doors.SearchRoomClearChance==70,"room style and search chance remain independent");
foreach (var line in File.ReadLines(Path.Combine(AppContext.BaseDirectory,"CometDifficulty.tsv")).Skip(1))
{
    var columns=line.Split('\t');
    var source=columns[0];
    var dest=all.SingleOrDefault(f=>TacticalPresetImport.SourceNames[f.Path].Contains(source));
    var obsoleteDoorKnob=source.StartsWith("DoorRoomClear.Chances.") || source=="DoorFakeGrenade.Chances.Wreckless" ||
        source is "DoorJumpPeek.Cooldown" or "DoorRoomClear.TargetCooldown" or "DoorFakeGrenade.TargetCooldown" or
            "DoorFakeGrenade.Cooldown" or "DoorAmbush.TargetCooldown" or "DoorJumpPeek.Chances.Coward" or "DoorJumpPeek.Chances.Timmy";
    foreach(var (tier,column) in new[]{("Easy",1),("Normal",2),("Hard",3)})
    {
        var literal=columns[column];
        var nested=literal;
        foreach(var part in source.Split('.').Reverse()) nested="{"+JsonSerializer.Serialize(part)+":"+nested+"}";
        var envelope="{\"Name\":\"Reference\",\"Format\":\"COMET preset\",\"Version\":1,\"Settings\":{\"DifficultyPreset\":"+JsonSerializer.Serialize(tier)+","+nested[1..]+"}";
        var conversion=Preview(envelope);
        if(obsoleteDoorKnob)
        {
            Require(conversion.Profile.LegacyValues.TryGetValue(source,out var kept) && kept==literal,source+" retained on "+tier);
            continue;
        }
        Require(dest!=null && conversion.Profile.Values[dest.Path]==literal,source+" imported on "+tier);
        var value=decimal.Parse(TacticalCatalog.DefaultValue(tier,dest!),System.Globalization.CultureInfo.InvariantCulture);
        if(source.StartsWith("DoorJumpPeek.Chances."))
        {
            var scale=all.Single(f=>f.Path=="General.DoorTactics.ChanceMultiplier");
            value*=decimal.Parse(TacticalCatalog.DefaultValue(tier,scale),System.Globalization.CultureInfo.InvariantCulture);
        }
        Require(value==decimal.Parse(literal,System.Globalization.CultureInfo.InvariantCulture),source+" effective stock value on "+tier);
    }
}
Reject(()=>Preview("{}"),"unrecognized file");
Reject(()=>Preview("""{"Format":"SAIN.Tactics","Version":2,"Name":"Bad"}"""),"newer file version");
try
{
    var bushFile = Path.Combine(folder.FullName, "bush.json");
    File.WriteAllText(bushFile, """{"Active":"Old","Profiles":[{"Name":"Old","Base":"Hard","Values":{}}]}""");
    var bushStore = new TacticalPresetStore(bushFile);
    var profile = bushStore.Active();
    TacticalCatalog.Apply(profile, sample);
    Require(sample.General.BushSuppression.Enabled && sample.General.BushSuppression.AimRadius == 1.1f,
        "An existing custom profile inherits the RC3 values");
    profile.Values["General.BushSuppression.RustleChance"] = "0";
    profile.Values["General.BushSuppression.GunshotChance"] = "100";
    profile.Values["General.BushSuppression.MaxDistance"] = "65";
    profile.Values["General.BushSuppression.Cooldown"] = "1.5";
    profile.Values["General.BushSuppression.AimRadius"] = "0.25";
    bushStore.Save(profile, bushStore.Read().Revision, "Old");
    TacticalCatalog.Apply(new TacticalPresetStore(bushFile).Active(), sample);
    Require(sample.General.BushSuppression is { Enabled:true, RustleChance:0f, GunshotChance:100f,
        MaxDistance:65f, Cooldown:1.5f, AimRadius:.25f }, "Custom bush settings survive restart");
    foreach (var (key, value) in new[] { ("Cooldown","0"), ("RustleChance","-1"), ("GunshotChance","101"),
        ("MaxDistance","101"), ("AimRadius","NaN") })
    {
        var invalid = profile.Copy();
        invalid.Values["General.BushSuppression." + key] = value;
        Reject(() => TacticalCatalog.Validate(invalid), "Invalid bush setting " + key);
    }
    TacticalCatalog.Apply(off, sample);
    Require(!sample.General.BushSuppression.Enabled, "Tactics Off disables bush suppression");
    var file=Path.Combine(folder.FullName,"library.json");
    var opponentsFile = Path.Combine(folder.FullName,"opponents.json");
    File.WriteAllText(opponentsFile, """{"Version":1,"Active":"Hard","Profiles":[]}""");
    var opponents = new TacticalPresetStore(opponentsFile);
    Require(!opponents.Read().HumanOpponentsOnly, "existing installations default to all opponents");
    var separate = TacticalCatalog.BuiltIn("Normal"); separate.Name="Personal";
    opponents.Save(separate, opponents.Read().Revision);
    foreach (bool enabled in new[] {true, false})
    {
        opponents.SetHumanOpponentsOnly(enabled, opponents.Read().Revision);
        foreach (var name in new[] {"Normal", "Hard", "Off", "Easy", "Personal"})
        {
            opponents.Activate(name, opponents.Read().Revision);
            opponents = new TacticalPresetStore(opponentsFile);
            Require(opponents.Active(out var flag).Name == name && flag == enabled,
                $"Restart preserves opponent filter {enabled} with {name}");
        }
    }
    var store=new TacticalPresetStore(file);
    Require(store.Active().Name=="Hard"&&!File.Exists(file),"default");
    Reject(()=>store.Save(TacticalCatalog.BuiltIn("Hard"),0),"protected");
    var lower=custom.Copy();lower.Name="hard";
    Reject(()=>store.Save(lower,0),"case-insensitive protected name");
    store.Save(custom,0);
    Require(store.Read().Revision==1 && store.Active().Name=="Hard","save independent from activation");
    Reject(()=>store.Activate(custom.Name,0),"reject stale editor");
    store.Activate(custom.Name,1);
    var reload=new TacticalPresetStore(file);
    var reloaded=reload.Active();
    Require(reloaded.Name==custom.Name && reloaded.Base=="Normal","persist activation");
    var exported=JsonSerializer.Serialize(reloaded);
    var imported=JsonSerializer.Deserialize<TacticalProfile>(exported)!;
    TacticalCatalog.Apply(imported,sample);
    Require(!sample.General.TacticsForPmcs && imported.Values.Count==2,"export and import");
    var limitsFile=Path.Combine(folder.FullName,"limits.json");
    var full=new TacticalLibrary();
    for (int i=0;i<101;i++) { var copy=custom.Copy(); copy.Name="Profile "+i; full.Profiles.Add(copy); }
    File.WriteAllText(limitsFile,JsonSerializer.Serialize(full));
    var over=new TacticalPresetStore(limitsFile);
    Require(over.Read().Profiles.Count==101,"existing oversized libraries can still be read");
    over.Save(full.Profiles[0],0);
    Reject(()=>over.Save(custom,1),"cannot append above the new library limit");
    over.Delete("Profile 100",1);
    Reject(()=>over.Save(custom,2),"one hundred is the limit");
    over.Delete("Profile 99",2);
    over.Save(custom,3);
    over.Activate(custom.Name,4);
    var renamed=custom.Copy(); renamed.Name="Renamed";
    over.Save(renamed,5,custom.Name);
    Require(over.Read().Active=="Renamed" && over.Read().Profiles.Count==100,"rename preserves active selection at capacity");
    over.Delete("Renamed",6);
    Require(over.Active().Name==custom.Base,"deleting active profile restores its original base");
    Reject(()=>over.Delete("Hard",7),"built-in profiles cannot be deleted");
    var target = new TacticalPresetStore(Path.Combine(folder.FullName,"destination.json"));
    var firstEditor=target.Read();
    var secondEditor=target.Read();
    var transfer=Preview(exported).Profile;
    target.Save(transfer,firstEditor.Revision);
    Reject(()=>target.Save(transfer,secondEditor.Revision),"second editor cannot overwrite the imported preset");
    var refreshed=target.Read();
    target.Activate(transfer.Name,refreshed.Revision);
    var reopened=new TacticalPresetStore(Path.Combine(folder.FullName,"destination.json"));
    var actual=reopened.Active();
    Require(actual.Base==reloaded.Base && actual.Name==reloaded.Name && actual.Values.Count==reloaded.Values.Count &&
        actual.Values.All(p=>reloaded.Values.TryGetValue(p.Key,out var value) && value.Equals(p.Value)),
        "native preset keeps overrides across clean libraries, concurrent editors and restart");
    reload.Activate("Easy",2);
    Require(reload.Read().Profiles.Count==1 && reload.Active().Name=="Easy","switching preserves personal library");
    Reject(()=>reload.Activate("missing",3),"unknown saved profile");
    Require(new TacticalPresetStore(file).Read().Revision==3,"failed edit preserved file");
    reload.Activate(custom.Name,3);
    var changedCase=custom.Copy(); changedCase.Name=custom.Name.ToUpperInvariant();
    reload.Save(changedCase,4);
    var restored=new TacticalPresetStore(file);
    Require(restored.Read().Active==changedCase.Name && restored.Active().Name==changedCase.Name,"case change on active profile survives restart");
    var originals=Preview("""{"Format":"COMET preset","Version":1,"Name":"Older preset","Settings":{"Enabled":false,"Older":{"Multiple":[1,"two"],"Empty":{},"Absent":null},"DoorTransit":{"Enabled":true}}}""");
    restored.Save(originals.Profile,restored.Read().Revision);
    var saved=new TacticalPresetStore(file).Read().Profiles.Single(p=>p.Name=="Older preset");
    var roundtrip=Preview(JsonSerializer.Serialize(saved));
    Require(roundtrip.Profile.LegacyValues.Count==4 && roundtrip.Profile.LegacyValues["Older.Multiple"]=="[1,\"two\"]" &&
        roundtrip.Profile.LegacyValues["Older.Empty"]=="{}" && roundtrip.Profile.LegacyValues["Older.Absent"]=="null" &&
        roundtrip.Profile.LegacyValues["Enabled"]=="false","save, reopen, export and reimport keep original unmapped literals");
    roundtrip.Profile.Copy().LegacyValues.Clear();
    Require(roundtrip.Profile.LegacyValues.Count==4,"an editor draft cannot change another profile's retained values");
    TacticalCatalog.Apply(roundtrip.Profile,sample);
    Require(sample.General.Doors.DoorTransitEnabled && sample.General.TacticsForPmcs,"only verified native values are applied");
    var adjustment=Preview("""{"Format":"COMET preset","Version":1,"Name":"Example","Settings":{"CoverFeint":{"RetryDelay":32},"CornerPeek":{"Chance":7}}}""");
    TacticalCatalog.Apply(adjustment.Profile,sample);
    Require(adjustment.Unmapped.Count==0 && sample.General.TacticalDifficulty.FeintRetry==32 && sample.General.TacticalDifficulty.PeekChance==7,"source controls reach native settings");
    adjustment.Profile.Values["General.TacticalDifficulty.ThrowRetryMin"]="10";
    Reject(()=>TacticalCatalog.Validate(adjustment.Profile),"reversed interval");

    var beforeOff = restored.Read();
    restored.Activate(TacticalCatalog.Off,beforeOff.Revision);
    var reboot = new TacticalPresetStore(file);
    Require(reboot.Active().Base==TacticalCatalog.Off && reboot.Read().Profiles.Count==beforeOff.Profiles.Count,
        "Off survives a restart and preserves custom presets");
    reboot.Activate(changedCase.Name,reboot.Read().Revision);
    Require(reboot.Active().Values.SequenceEqual(changedCase.Values),"switching back restores custom settings");
    var legacyFile = Path.Combine(folder.FullName,"old-off.json");
    var legacyOff = custom.Copy();
    legacyOff.Name="off";
    File.WriteAllText(legacyFile, JsonSerializer.Serialize(new TacticalLibrary {Active="off", Profiles=[legacyOff]}));
    var legacyStore = new TacticalPresetStore(legacyFile);
    Require(legacyStore.Active().Base=="Normal" && legacyStore.Active().Name=="Off (custom)",
        "a formerly valid custom name keeps its active selection");
    legacyStore.Activate(TacticalCatalog.Off,legacyStore.Read().Revision);
    Require(new TacticalPresetStore(legacyFile).Active().Base==TacticalCatalog.Off,"fixed Off and old custom persist independently");
    if (args.Length != 0)
    {
        var sourceBytes = File.ReadAllBytes(args.Single());
        using var source = JsonDocument.Parse(File.ReadAllText(args.Single()));
        var importedFromDisk = TacticalPresetImport.Preview(source.RootElement).Profile;
        var destination = Path.Combine(folder.FullName,"upgrade.json");
        var upgrade = new TacticalPresetStore(destination);
        upgrade.Save(importedFromDisk,0);
        upgrade.Activate(importedFromDisk.Name,1);
        var bytesBefore = File.ReadAllBytes(destination);
        for (int pass = 0; pass < 2; pass++)
        {
            var stored = new TacticalPresetStore(destination).Active();
            var reimported = Preview(JsonSerializer.Serialize(stored)).Profile;
            foreach (var key in new[] {"BehaviorBaseline","PresetSource","Revision","Schema"})
                Require(reimported.LegacyValues.TryGetValue(key,out var value) &&
                    value == source.RootElement.GetProperty(key).GetRawText(),
                    "Retain the original metadata independently of the library revision: " + key);
            Require(reimported.Base == source.RootElement.GetProperty("DifficultyPreset").GetString(), "Keep the original base");
            Require(File.ReadAllBytes(destination).SequenceEqual(bytesBefore),"Read-only restart is byte-stable");
        }
        if (OperatingSystem.IsWindows())
        {
            using (var locked = File.Open(destination,FileMode.Open,FileAccess.Read,FileShare.Read))
            {
                bool refused = false;
                try { upgrade.Activate(TacticalCatalog.Off,2); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { refused = true; }
                Require(refused,"Locked destination must reject the atomic replace");
            }
            Require(File.ReadAllBytes(destination).SequenceEqual(bytesBefore) &&
                upgrade.Read().Revision == 2 && !Directory.EnumerateFiles(folder.FullName,"upgrade.json.*.tmp").Any(),
                "Failed write preserves both disk and cache and removes the staged file");
        }
        Require(File.ReadAllBytes(args.Single()).SequenceEqual(sourceBytes),"Original COMET file preserved byte for byte");
        Console.WriteLine("Archived COMET config: four metadata fields, two reopens, native reimport and failed-write rollback passed.");
    }
}
finally {folder.Delete(true);}
ClientConfigCases.Run();
Console.WriteLine($"{checks} tactical profile lifecycle checks passed across {all.Length} settings.");
