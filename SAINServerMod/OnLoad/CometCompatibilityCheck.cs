using SPTarkov.Common.Models.Logging;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.DI;
using SPTarkov.Server.Core.Models.Spt.Mod;

namespace SAINServerMod.OnLoad;

[Injectable(TypePriority = OnLoadOrder.Preload - 1)]
public sealed class CometCompatibilityCheck(IReadOnlyList<SptMod> mods, ISptLogger<CometCompatibilityCheck> logger) : IOnLoad
{
    public Task OnLoadAsync(CancellationToken cancellationToken)
    {
        var detected =
            mods.FirstOrDefault(mod => mod.ModMetadata.ModGuid.Equals("com.chazut.comet", StringComparison.OrdinalIgnoreCase))?.Directory
            ?? FindLocalClientPlugin();
        if (detected is null)
        {
            return Task.CompletedTask;
        }

        var message =
            $"[SAIN] Server startup blocked: standalone COMET detected at '{detected}'. "
            + "COMET's combat tactics are included in SAIN. Remove standalone COMET from SPT_Runtime/user/mods and BepInEx/plugins, then restart SPT.";
        logger.Error(message);
        throw new InvalidOperationException(message);
    }

    private static string? FindLocalClientPlugin()
    {
        var plugins = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "BepInEx", "plugins"));
        if (!Directory.Exists(plugins))
        {
            return null;
        }

        var packagedPath = Path.Combine(plugins, "COMET", "COMET.dll");
        if (File.Exists(packagedPath))
        {
            return packagedPath;
        }

        // BepInEx also discovers plugins in custom subfolders. Ignore disabled DLL extensions and avoid following directory loops.
        return Directory
            .EnumerateFiles(
                plugins,
                "COMET.dll",
                new EnumerationOptions
                {
                    RecurseSubdirectories = true,
                    MatchCasing = MatchCasing.CaseInsensitive,
                    AttributesToSkip = FileAttributes.ReparsePoint,
                }
            )
            .FirstOrDefault();
    }
}
