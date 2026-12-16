using System.Reflection;
using System.Runtime.CompilerServices;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.JSInterop;
using MudBlazor.Services;
using SAIN.Preset.Shared.Tactics;
using SAINServerMod.Models;
using SAINServerMod.Services;
using SAINServerMod.Web.Pages;
using SAINServerMod.Web.Services;
using SAINServerMod.Ws;

internal static class InstalledEditor
{
    internal static async Task Verify(string directory, bool fika)
    {
        var mod = new DirectoryInfo(directory);
        var plugins = Path.Combine(mod.Parent!.Parent!.Parent!.Parent!.FullName, "BepInEx", "plugins");
        var fikaCore = Path.Combine(plugins, "Fika", "Fika.Core.dll");
        if (File.Exists(fikaCore) != fika || (fika && AssemblyName.GetAssemblyName(fikaCore).Name != "Fika.Core"))
            throw new Exception("Unexpected installation layout");
        var client = Path.Combine(plugins, "SAIN");
        var sain = Assembly.Load(File.ReadAllBytes(Path.Combine(client, "SAIN.dll")));
        if (!sain.GetManifestResourceNames().Contains("SAIN.Fika.Integration.dll") ||
            Directory.EnumerateFiles(client, "SAIN.Fika*.dll").Any() ||
            !File.ReadAllText(Path.Combine(directory,"wwwroot","css","sain.css")).Contains("tactics-"))
            throw new Exception("Unexpected Fika package or missing page stylesheet");
        if (Path.GetFullPath(typeof(SainTacticsPage).Assembly.Location) != Path.Combine(mod.FullName.TrimEnd(Path.DirectorySeparatorChar),"SAINServerMod.dll"))
            throw new Exception("Page was not loaded from the installed mod");
        var config = (ConfigService)RuntimeHelpers.GetUninitializedObject(typeof(ConfigService));
        typeof(ConfigService).GetProperty(nameof(config.ModPath))!.SetValue(config,directory);
        var server = (SainServerConfigService)RuntimeHelpers.GetUninitializedObject(typeof(SainServerConfigService));
        typeof(SainServerConfigService).GetProperty("Config")!.SetValue(server,new SAINServerConfig { ForcedPresetName="Twitch Players" });
        var socket = new SAINPresetWebSocketHandler(null!);
        var service = new TacticalPresetService(config);
        var collection = new ServiceCollection().AddLogging().AddSingleton<IJSRuntime,StaticJsRuntime>()
            .AddSingleton<NavigationManager,TestNavigation>().AddSingleton(service)
            .AddSingleton(new SainPresetEditService(null!,null!,socket,server,config)).AddSingleton(socket);
        collection.AddMudServices();
        await using var di = collection.BuildServiceProvider();
        await using var renderer = new HtmlRenderer(di,di.GetRequiredService<ILoggerFactory>());
        Task<string> Render() => renderer.Dispatcher.InvokeAsync(async () =>
            (await renderer.RenderComponentAsync<SainTacticsPage>()).ToHtmlString());
        string before = await Render();
        if (!before.Contains("Combat tactics") || !before.Contains("Twitch Players") || !before.Contains("Hard"))
            throw new Exception("Fresh editor failed to render");
        await LibraryTabs.SaveInstalled(service);
        var reopened = new TacticalPresetService(config);
        if (reopened.Read().Profiles.Single().Values["General.GrenadeJudgmentChance"] != "47" ||
            !(await Render()).Contains("Package test")) throw new Exception("Saved setting missing after reopen");
        Console.WriteLine($"Installed Razor page opened, saved a custom setting and reopened. Fika={fika}.");
    }
    private sealed class TestNavigation : NavigationManager
    {
        public TestNavigation() => Initialize("http://localhost/","http://localhost/sain/tactics");
    }
}
