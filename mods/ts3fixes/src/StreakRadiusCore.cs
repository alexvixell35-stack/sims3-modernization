namespace Ts3Fixes
{
    // Game-independent rule of streakradius (StreakRadius.cs, docs/2121). Self-check: tools/selftest/streakradius.
    public static class StreakRadiusCore
    {
        // A radial range whose max is a real radius below its min. (max <= 0 is EA's "no max" form: RouteToObjectRadius passes -1.)
        public static bool Swapped(float minRadius, float maxRadius)
        {
            return maxRadius > 0f && minRadius > maxRadius;
        }

        // Is this Streak's own call, RouteToObjectRadialRange(stereo, kMaxRadiusToDance, kMinRadiusToDance)? The two tuned
        // values arrive in each other's slot (which also means the tuning itself is a real band, max above min).
        public static bool IsStreakCall(float minRadius, float maxRadius, float tunedMin, float tunedMax)
        {
            return Swapped(minRadius, maxRadius) && minRadius == tunedMax && maxRadius == tunedMin;
        }
    }
}
