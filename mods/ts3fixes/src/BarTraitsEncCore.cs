using System;

namespace Ts3Fixes
{
    // bartraitsenc (docs/2215): the game-independent part. The Bars XML's Moods table spells the column of traits that
    // make a drink mood likelier "TraitsEnouraged"; Bartending.MoodData reads "TraitsEncouraged", so every mood's
    // encouraged list is empty. The fixed read takes EA's column when it has text (a later pack or a tuning mod that
    // spells it right wins) and the misspelled one otherwise.
    public static class BarTraitsEncCore
    {
        public const string kColumn = "TraitsEncouraged";      // the name Bartending.MoodData reads
        public const string kDataColumn = "TraitsEnouraged";   // the name the shipped Bars XML uses

        public static string PickText(string eaColumnText, string dataColumnText)
        {
            if (!string.IsNullOrEmpty(eaColumnText)) return eaColumnText;
            return dataColumnText ?? string.Empty;
        }

        // EA's GetBestMoodFor weight: the mood's rarity or popularity, +1 per encouraged trait the Sim has, -1 per
        // discouraged one, never below 0.
        public static float Weight(float baseWeight, int encouragedHeld, int discouragedHeld)
        {
            return Math.Max(0f, baseWeight + encouragedHeld - discouragedHeld);
        }
    }
}
