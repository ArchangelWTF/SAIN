namespace SAIN.SAINComponent.Classes.WeaponFunction;

internal static class RecoilImpulse
{
    // Sample the whole signed range. The old one-third minimum on both axes
    // made small corrections impossible once negative recoil decayed correctly.
    internal static float Sample(float peak, float unitRoll) => peak * (2f * unitRoll - 1f);
}
