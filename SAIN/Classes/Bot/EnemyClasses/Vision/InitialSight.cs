namespace SAIN.SAINComponent.Classes.EnemyClasses;

internal static class InitialSight
{
    // At 60 FPS the old clock credited roughly 35% of a clear first contact.
    // Keep a little more (40%) for unaware PMCs because the first clear sample
    // now starts the clock. Scale the rate, never the elapsed time or the gun.
    private const float PmcRate = 0.4f;

    internal static float AdjustDelay(float delay, bool isPmc, bool seen, bool alerted)
    {
        return isPmc && !seen && !alerted ? delay / PmcRate : delay;
    }
}
