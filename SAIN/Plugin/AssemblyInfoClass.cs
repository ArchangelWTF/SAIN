using System.Reflection;
using SAIN.Preset.Shared;

[assembly: AssemblyTitle(SAIN.AssemblyInfoClass.Description)]
[assembly: AssemblyDescription(SAIN.AssemblyInfoClass.Description)]
[assembly: AssemblyCopyright(SAIN.AssemblyInfoClass.Copyright)]
[assembly: AssemblyFileVersion(SAINVersionInfo.SAINVersion)]

namespace SAIN;

public static class AssemblyInfoClass
{
    public const string Title = SAINName;
    public const string Description = "Full Revamp of Escape from Tarkov's AI System.";
    public const string Configuration = SPTVersion;
    public const string Company = "";
    public const string Product = SAINName;
    public const string Copyright = "Copyright © 2026 Solarint";
    public const string Trademark = "";
    public const string Culture = "";

#if SPT5_IL2CPP
    public const int TarkovVersion = 48982;
#else
    public const int TarkovVersion = 40743;
#endif

    public const string EscapeFromTarkov = "EscapeFromTarkov.exe";

    public const string SAINGUID = "me.sol.sain";
    public const string SAINName = "SAIN";

    public const string SPTVersion = SAINVersionInfo.SptVersion;

    public const string RealismModKey = "RealismMod";

    public const string SPTGUID = "com.SPT.core";
    public const string QuestingBotsGUID = "com.DanW.QuestingBots";
    public const string FikaGUID = "com.fika.core";
    public const string FikaHeadlessGUID = "com.fika.headless";
    public const string LootingBotsGUID = "me.skwizzy.lootingbots";

    public const string BigBrainGUID = "xyz.drakia.bigbrain";
#if SPT5_IL2CPP
    public const string BigBrainVersion = "2.0.0";
#else
    public const string BigBrainVersion = "1.5.0";
#endif
}
