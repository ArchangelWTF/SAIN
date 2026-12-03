using EFT.Interactive;

namespace SAIN.SAINComponent.Classes.Mover;

public partial class DoorOpener
{
    private static bool Movable(Door door) => door != null && door.GetType() == typeof(Door) &&
        door.enabled && door.Operatable && door.gameObject.activeInHierarchy && !door.NoInteractionsAllowed &&
        door.DoorState is EDoorState.Open or EDoorState.Shut or EDoorState.Interacting && door.FallbackState != EDoorState.Locked;

    // EFT starts carving the open leaf into the NavMesh after actors move away. The real leaf
    // can still obstruct another route and be closed after checking that route and its sweep.
    internal static bool CanClosePhysicalLeaf(Door door, NavMeshDoorLink link) =>
        Movable(door) && door.DoorState == EDoorState.Open && link != null && link.Door == door;
}
