namespace Ts3Fixes
{
    // Game-independent rules of GemCutRecord.cs (docs/2123). Self-check: tools/selftest/gemcutrecord.
    public static class GemCutRecordCore
    {
        // The cut's multiplier for the cut name EA passes to UpdateGemRecords (CutData.Name): the one multiplier every cut of
        // that name has, -1 when none has it or two cuts of that name differ.
        public static float Multiplier(string[] names, float[] multipliers, string name)
        {
            if (names == null || multipliers == null || name == null || names.Length != multipliers.Length) return -1f;
            float found = -1f;
            for (int i = 0; i < names.Length; i++)
            {
                if (names[i] != name) continue;
                if (found >= 0f && found != multipliers[i]) return -1f;
                found = multipliers[i];
            }
            return found;
        }

        // EA records gem.Value * multiplier, and gem.Value already holds the cut (CutGem stores Cost * multiplier first): the
        // record of a cut gem is its value, EA's number divided by the multiplier once (rounded: Value is an int). A multiplier
        // that is unknown or not above 0 keeps EA's number.
        public static float Record(float eaValue, float multiplier)
        {
            if (!(multiplier > 0f)) return eaValue;
            return (float)System.Math.Round((double)eaValue / (double)multiplier);
        }
    }
}
