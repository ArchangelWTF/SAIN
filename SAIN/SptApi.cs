#if SPT5_IL2CPP
global using SPTushonka.Common.Http;
global using SPTushonka.Common.Utils;
global using SPTushonka.Reflection.Patching;
global using SAIN.Compatibility;
global using SptJson = SAIN.Compatibility.Spt5Json;
#else
global using SPT.Common.Http;
global using SPT.Common.Utils;
global using SPT.Reflection.Patching;
global using SptJson = SPT.Common.Utils.Json;
#endif
