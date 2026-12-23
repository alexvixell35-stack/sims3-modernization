using System.Collections.Generic;

namespace Ts3Fixes
{
    // lockeyremap (docs/2202): the game-independent part. EA code asks for these localization keys, no English string
    // table in the base game or any EP/SP holds them (hashed and looked up in every installed pack, 2026-12-19), and the
    // same text EA wrote for the same message sits under a sibling key the code once used or copied from. The lookup gets
    // the sibling key, but only when the asked key is still missing (a strings mod that adds it wins).
    public static class LocKeyRemapCore
    {
        // the paths EA's class helpers put in front of the name
        public const string kBffPrefix = "Gameplay/Socializing/LongTermRelationship:";
        public const string kGamePrefix = "Gameplay/Objects/Electronics/VideoGameSystem/PlayVideoGameSystem:";

        // asked key -> existing key with the text EA meant (docs/2202 section 2 has the call sites, and nine more keys no
        // running EA code shows).
        public static readonly string[,] kPairs = new string[,]
        {
            // LongTermRelationship.FindAndRemoveBFF (a Sim gives up a BFF) notice: text is still under SocialCallback, where the code was.
            { kBffPrefix + "GaveUpBFF", "Gameplay/Socializing/SocialCallback:GaveUpBFF" },
            // VideoGameSystemBase greyed-out tooltip (FIFA or SSX without Nerd influence): text is under the TV's console game.
            { kGamePrefix + "NotNerdyEnough", "Gameplay/Objects/Electronics/TV/PlayVideoGameSystemOnTV:NotNerdyEnough" },
        };

        static Dictionary<string, string> sMap;

        public static Dictionary<string, string> Map()
        {
            if (sMap != null) return sMap;
            Dictionary<string, string> m = new Dictionary<string, string>();
            for (int i = 0; i < kPairs.GetLength(0); i++) m[kPairs[i, 0]] = kPairs[i, 1];
            sMap = m;
            return m;
        }

        // The key to look up: the sibling when the switch is on, the key is in the table, the asked key has no text and
        // the sibling has; else the asked key. has(key) answers "does a string table hold this key".
        public delegate bool Has(string key);
        public static string Pick(bool on, string key, Has has)
        {
            if (!on || key == null) return key;
            string to;
            if (!Map().TryGetValue(key, out to)) return key;
            if (has(key) || !has(to)) return key;
            return to;
        }
    }
}
