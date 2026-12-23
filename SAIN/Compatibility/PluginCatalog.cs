#if SPT5_IL2CPP
using BepInEx.Unity.IL2CPP;
#else
using BepInEx.Bootstrap;
#endif

namespace SAIN.Compatibility;

internal static class PluginCatalog
{
    internal static bool Contains(string guid)
    {
#if SPT5_IL2CPP
        return IL2CPPChainloader.Instance?.Plugins.ContainsKey(guid) == true;
#else
        return Chainloader.PluginInfos.ContainsKey(guid);
#endif
    }
}
