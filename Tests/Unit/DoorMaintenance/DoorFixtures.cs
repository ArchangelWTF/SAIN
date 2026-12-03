using EFT.Interactive;

public sealed class NavMeshDoorLink
{
    public Door Door;
    public bool OpenLeafCarvesNavMesh;
    public bool ShallInteract() => !OpenLeafCarvesNavMesh;
}

namespace EFT.Interactive
{
    public enum EDoorState { Open, Shut, Interacting, Locked, Breached }
    public sealed class SceneObject { public bool activeInHierarchy = true; }
    public class Door
    {
        public readonly SceneObject gameObject = new();
        public bool enabled = true, Operatable = true, NoInteractionsAllowed;
        public EDoorState DoorState = EDoorState.Open, FallbackState = EDoorState.Open;
    }
}
