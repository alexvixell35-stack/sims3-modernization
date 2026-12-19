namespace Ts3Fixes
{
    // Game-independent rule of svcuniformworld (SvcUniformWorld.cs, docs/2161), free of game types so the offline self-test
    // (tools/selftest/svcuniformworld) compiles it alone.
    public static class SuwCore
    {
        // WorldName values (Sims3.SimIFace.WorldName): the three worlds ServiceNPCSpecifications.SetLocaleSpecificOutfitMap
        // special-cases, and Undefined, the key of the default outfits.
        public const int kDefault = -1, kEgypt = 140106568, kChina = 140106572, kFrance = 140106576;

        // True when a parsed Uniforms entry is EA's "no outfit for this world" row: one of the three vacation worlds with both
        // outfit names empty. EA's XOR check keeps it, so TryGetUniform finds the world key, reads an empty name and returns
        // false instead of falling back to the default outfits. The Bartender is EA's own special case (vacation product
        // version) and is left alone.
        public static bool Drop(string npc, int world, string male, string female)
        {
            if (npc == null || npc == "Bartender") return false;
            if (world != kEgypt && world != kChina && world != kFrance) return false;
            return string.IsNullOrEmpty(male) && string.IsNullOrEmpty(female);
        }

        // The default outfits EA falls back to: present, with both names set. A spec without them is left alone.
        public static bool HasDefault(bool present, int length, string male, string female)
        {
            return present && length == 2 && !string.IsNullOrEmpty(male) && !string.IsNullOrEmpty(female);
        }
    }
}
