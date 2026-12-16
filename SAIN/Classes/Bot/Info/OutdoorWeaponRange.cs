namespace SAIN.SAINComponent.Classes.Info;

internal static class OutdoorWeaponRange
{
    internal static bool PreferLong(float sightAge, float distance, bool closePressure, bool betterLongWeapon)
    {
        return sightAge >= 0 && sightAge < 2f && distance >= 80f && !closePressure && betterLongWeapon;
    }

    internal static bool PreferMain(float knownAge, float distance, bool otherDistantContact, bool longWeaponHasAmmo)
    {
        if (!longWeaponHasAmmo)
        {
            return true;
        }

        if (knownAge >= 0 && knownAge <= 20f)
        {
            return distance >= 0 && distance < 45f;
        }

        return !otherDistantContact;
    }
}
