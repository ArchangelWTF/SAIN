using BepInEx;

namespace SAIN.FikaInterop;

[BepInPlugin("me.sol.sain.fika.doors", "SAIN Fika door sync", "1.0.0")]
[BepInDependency("com.fika.core")]
[BepInDependency("me.sol.sain")]
public sealed class DoorPlugin : BaseUnityPlugin
{
    private readonly DoorBridge bridge = new();
    private void Awake() => bridge.Initialize(Logger);
    private void Update() => bridge.Update();
    private void OnDestroy() => bridge.Dispose();
}
