using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;
using Microsoft.AspNetCore.Components.Forms;
using SAIN.Preset.Shared.Tactics;
using SAINServerMod.Services;
using SAINServerMod.Web.Pages;

internal static class LibraryTabs
{
    private const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;
    private static object? Invoke(SainTacticsPage page,string method,params object[] args) =>
        typeof(SainTacticsPage).GetMethod(method,Hidden)!.Invoke(page,args);
    private static T Field<T>(SainTacticsPage page,string field) =>
        (T)typeof(SainTacticsPage).GetField(field,Hidden)!.GetValue(page)!;
    private static SainTacticsPage Open(string directory)
    {
        var config=(ConfigService)RuntimeHelpers.GetUninitializedObject(typeof(ConfigService));
        typeof(ConfigService).GetProperty(nameof(config.ModPath))!.SetValue(config,directory);
        return Open(new TacticalPresetService(config));
    }
    private static SainTacticsPage Open(TacticalPresetService service)
    {
        var page=new SainTacticsPage();
        typeof(SainTacticsPage).GetProperty("Service",Hidden)!.SetValue(page,service);
        typeof(SainTacticsPage).GetProperty("Sync",Hidden)!.SetValue(page,new SAINServerMod.Ws.SAINPresetWebSocketHandler(null!));
        Invoke(page,"OnInitialized");
        return page;
    }
    internal static async Task SaveInstalled(TacticalPresetService service)
    {
        var page = Open(service);
        Invoke(page,"CreateCopy");
        var profile = Field<TacticalProfile>(page,"draft");
        profile.Name = "Package test";
        profile.Values["General.GrenadeJudgmentChance"] = "47";
        await (Task)Invoke(page,"Save")!;
        if (Field<bool>(page,"error")) throw new Exception("Installed editor reported a save failure");
    }

    public static async Task Verify(Action<bool,string> check)
    {
        var dir=Directory.CreateTempSubdirectory("sain-editor-tabs-");
        try
        {
            var filterDir = Path.Combine(dir.FullName, "opponents");
            var filterPage = Open(filterDir);
            foreach (bool enabled in new[] { true, false })
            {
                await (Task)Invoke(filterPage, "SetHumanOpponentsOnly", enabled)!;
                foreach (string difficulty in new[] { "Normal", "Hard", "Off" })
                {
                    await (Task)Invoke(filterPage, "Choose", difficulty)!;
                    check(!Field<bool>(filterPage,"error"), "saving the filter or switching difficulty failed");
                    filterPage = Open(filterDir);
                    var library = Field<TacticalLibrary>(filterPage,"library");
                    check(library.Active == difficulty && library.HumanOpponentsOnly == enabled, "global opponent toggle survives difficulty changes and restart");
                    check(library.Profiles.Count == 0, "changing opponent scope does not create a custom profile");
                }
            }
            var first=Open(dir.FullName);
            var service=(TacticalPresetService)typeof(SainTacticsPage).GetProperty("Service",Hidden)!.GetValue(first)!;
            var second=Open(service);
            Invoke(first,"CreateCopy");
            var draft=Field<TacticalProfile>(first,"draft");
            draft.Name="test";
            draft.Values["General.GrenadeJudgmentChance"]="41";
            await (Task)Invoke(first,"Save")!;
            Invoke(second,"CreateCopy");
            await (Task)Invoke(second,"Save")!;
            check(Field<bool>(second,"error") && service.Read().Profiles.Count==1,"stale tab cannot overwrite first editor");
            Invoke(second,"Discard");
            Invoke(first,"Edit");
            Field<TacticalProfile>(first,"draft").Name="renamed";
            await (Task)Invoke(first,"Save")!;
            check(service.Read().Profiles.Single().Name=="renamed","edit renames original");
            string uri=(string)Invoke(first,"ExportUri")!;
            var bytes=Convert.FromBase64String(uri.Split(',')[1]);
            var receiver=Open(Path.Combine(dir.FullName,"new"));
            async Task Import(byte[] raw)
            {
                var file=new Upload(raw);
                await (Task)Invoke(receiver,"Import",new InputFileChangeEventArgs([file]))!;
            }
            const int limit=2*1024*1024;
            await Import(bytes.Concat(Enumerable.Repeat((byte)32,limit+1-bytes.Length)).ToArray());
            check(Field<bool>(receiver,"error"),"oversize file rejected");
            await Import(bytes.Concat(Enumerable.Repeat((byte)32,limit-bytes.Length)).ToArray());
            check(!Field<bool>(receiver,"error") && Field<bool>(receiver,"dirty"),"2 MiB file imported as a draft");
            await (Task)Invoke(receiver,"Save")!;
            var clean=Open(Path.Combine(dir.FullName,"new"));
            var newService=(TacticalPresetService)typeof(SainTacticsPage).GetProperty("Service",Hidden)!.GetValue(clean)!;
            check(newService.Read().Profiles.Single().Values["General.GrenadeJudgmentChance"]=="41","native export reopens in a separate library");
            typeof(SainTacticsPage).GetField("confirmDelete",Hidden)!.SetValue(first,true);
            await (Task)Invoke(first,"Delete")!;
            check(service.Read().Profiles.Count==0 && service.Active().Name=="Hard","delete with confirmation");
        }
        finally { dir.Delete(true); }
    }

    private sealed class Upload(byte[] data) : IBrowserFile
    {
        public string Name=>"profile.json";
        public string ContentType=>"application/json";
        public long Size=>data.Length;
        public DateTimeOffset LastModified=>DateTimeOffset.UnixEpoch;
        public Stream OpenReadStream(long maxAllowedSize=512000, CancellationToken cancellationToken=default) =>
            data.Length<=maxAllowedSize ? new MemoryStream(data,false) : throw new IOException("File too large.");
    }
}
