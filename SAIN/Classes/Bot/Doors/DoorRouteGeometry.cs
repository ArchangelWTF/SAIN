using System;

namespace SAIN.SAINComponent.Classes.Mover;

internal static class DoorRouteGeometry
{
    // Test the corners against the hypothetical shut panel without moving the scene collider.
    internal static bool Blocks(float ax, float az, float bx, float bz, float cx, float cz, float dx, float dz)
    {
        float c1 = Cross(bx - ax, bz - az, cx - ax, cz - az);
        float c2 = Cross(bx - ax, bz - az, dx - ax, dz - az);
        float c3 = Cross(dx - cx, dz - cz, ax - cx, az - cz);
        float c4 = Cross(dx - cx, dz - cz, bx - cx, bz - cz);
        if (!float.IsFinite(c1 + c2 + c3 + c4) || (c1 * c2 < 0 && c3 * c4 < 0))
        {
            return true;
        }

        return Math.Min(
                Math.Min(Distance(ax, az, cx, cz, dx, dz), Distance(bx, bz, cx, cz, dx, dz)),
                Math.Min(Distance(cx, cz, ax, az, bx, bz), Distance(dx, dz, ax, az, bx, bz))
            ) <= .09f;
    }

    private static float Cross(float x, float z, float u, float v)
    {
        return x * v - z * u;
    }

    private static float Distance(float x, float z, float ax, float az, float bx, float bz)
    {
        float dx = bx - ax;
        float dz = bz - az;
        float lengthSquared = dx * dx + dz * dz;
        float fraction = lengthSquared == 0 ? 0 : Math.Clamp(((x - ax) * dx + (z - az) * dz) / lengthSquared, 0, 1);
        float ex = x - ax - fraction * dx;
        float ez = z - az - fraction * dz;
        return ex * ex + ez * ez;
    }
}
