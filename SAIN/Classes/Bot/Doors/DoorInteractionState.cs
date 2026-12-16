using System.Reflection;
using EFT.GlobalEvents;
using EFT.Interactive;
using HarmonyLib;

namespace SAIN.SAINComponent.Classes.Mover;

internal static class DoorInteractionState
{
    private static readonly FieldInfo _interaction = AccessTools.Field(typeof(WorldInteractiveObject), "_interaction");
    private static readonly FieldInfo _previous = AccessTools.Field(typeof(WorldInteractiveObject), "_previousInteraction");

    internal static WorldInteractiveObject.InteractionState Current(Door door)
    {
        return (WorldInteractiveObject.InteractionState)_interaction.GetValue(door);
    }

    internal static bool TryFinish(Door door, EDoorState target, float angle)
    {
        var current = Current(door);
        // Break a stalled interpolation before changing the physical leaf, or it overwrites the correction next frame.
        current.Break = true;
        current.ResultState = target;
        current.ResultAngle = angle;
        door.DoorState = target;
        if (!current.Break || current.ResultState != target || !ReferenceEquals(current, Current(door)))
        {
            return false;
        }

        door.CurrentAngle = angle;
        var previous = (WorldInteractiveObject.InteractionState)_previous.GetValue(door);
        previous.SetEndData(current);
        GlobalEventsController.CreateEvent<InteractiveObjectInteractionResultEvent>().Invoke(door, door.DoorState);
        return true;
    }
}
