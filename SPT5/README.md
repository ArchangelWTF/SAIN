# SAIN on SPT 5

This source branch ports SAIN 4.5.1 to SPT 5.0 BE on EFT 1.3.5.1.48982. It targets the .NET 10 IL2CPP client and the corresponding .NET 10 server. Build it with the matching BigBrain and Waypoints plugins, the client's generated interop assemblies, and the game and server assemblies from your own SPT installation.

Set the PowerShell environment variable `SPT_ROOT` to the absolute path of that installation. From the repository root, run:

```powershell
dotnet build SPT5/SAIN.SPT5.csproj -c Release "-p:Spt5GameDir=$env:SPT_ROOT" -p:SptVersion=5.0.0
dotnet build SAINServerMod/SAINServerMod.csproj -c Release "-p:Spt5ServerRuntime=$env:SPT_ROOT/SPT_Runtime" -p:SptVersion=5.0.0
```

The client build defaults to the BigBrain and Waypoints plugin subdirectories under `BepInEx/plugins`. Set the MSBuild properties `Spt5BigBrainDll` and `Spt5WaypointsDll` to override the paths. The client DLL and shared preset assembly are in `SPT5/bin/Release/net10.0/`. The server build stages the mod under `Build/SPT_Runtime/user/mods/`.

An earlier localized development build registered SAIN and spawned bots during a Ground Zero raid. This branch was compiled separately with the upstream text and bot engagement settings. Full in-game coverage of this exact build, every map, and every preset remains pending.
