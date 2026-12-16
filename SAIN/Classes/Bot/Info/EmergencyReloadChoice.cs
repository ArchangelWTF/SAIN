namespace SAIN.SAINComponent.Classes.Info;

internal static class EmergencyReloadChoice
{
    internal static bool HasPressure(bool incoming, bool visible, bool seen, float distance, float lastSeen)
    {
        return incoming || distance >= 0f && distance < 35f && (visible || seen && lastSeen < 3f);
    }

    internal static bool NeedsReplacement(bool pressure, int loaded, int capacity, int usableReplacement)
    {
        return pressure && capacity > 0 && loaded >= 0 && loaded <= .3f * capacity && usableReplacement > loaded;
    }
}
