namespace Ts3Fixes
{
    // Game-independent rules of DesignerCookMetric.cs (docs/2226). Self-check: tools/selftest/designercookmetric.
    public static class DesignerCookMetricCore
    {
        // The points one non-cheap cooking appliance (stove, microwave, grill) is worth to a Natural Cook client.
        // EA passes the food-prep tunable for both object kinds; the fix passes the cooking-appliance tunable that EA's
        // XML sets for it (kMetricNaturalCookPointsAwardedPerNonCheapCookingAppliance).
        public static float PointsPerCookingAppliance(bool fixedOn, float prepPoints, float cookPoints)
        {
            return fixedOn ? cookPoints : prepPoints;
        }

        // The Natural Cook metric: food-prep objects at their points plus cooking appliances at theirs, each times EA's
        // multiplier for objects that were already on the lot (existed = objects the renovation did not add).
        public static float Metric(bool fixedOn, float prepPoints, float cookPoints, int newPrep, int existedPrep, int newCook, int existedCook, float existedMult)
        {
            float perCook = PointsPerCookingAppliance(fixedOn, prepPoints, cookPoints);
            return newPrep * prepPoints + existedPrep * prepPoints * existedMult + newCook * perCook + existedCook * perCook * existedMult;
        }
    }
}
