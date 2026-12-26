using System;
using System.Collections.Generic;
using Ts3Fixes;

// jazzparamremap rule check (docs/2211): table shape, the FNV-32 hashes checked against the JAZZ resources, and Pick
// swaps only a listed name on its own state machine.
static class JazzParamRemapTest
{
    static int sFail;
    static void Check(bool ok, string what) { if (!ok) { sFail++; Console.WriteLine("FAIL " + what); } }

    // ResourceUtils.HashString32 (FNV-1 32, lower-cased), as StateMachineClient hashes parameter names.
    static uint Fnv32(string s)
    {
        uint h = 2166136261u;
        foreach (char c in s.ToLowerInvariant()) h = (h * 16777619u) ^ c;
        return h;
    }

    static int Main()
    {
        string[,] p = JazzParamRemapCore.kPairs;
        Check(p.GetLength(0) == 2, "two pairs");
        HashSet<string> seen = new HashSet<string>();
        for (int i = 0; i < p.GetLength(0); i++)
        {
            Check(!string.Equals(p[i, 1], p[i, 2], StringComparison.OrdinalIgnoreCase), "pair " + i + " maps to itself");
            Check(seen.Add(p[i, 0].ToLowerInvariant() + "|" + p[i, 1].ToLowerInvariant()), "pair " + i + " listed twice");
            for (int j = 0; j < p.GetLength(0); j++)
                Check(!(string.Equals(p[j, 0], p[i, 0], StringComparison.OrdinalIgnoreCase) && string.Equals(p[j, 1], p[i, 2], StringComparison.OrdinalIgnoreCase)), "pair " + i + " target is itself an asked name (chain)");
        }
        // The defined names as read from the S_PD chunks of PoolTableTricks and PetStone (docs/2211 §2).
        Check(Fnv32("trick shot success") == 0x705E06B3u, "trick shot success hash");
        Check(Fnv32("PetStoneHeight") == 0xC68B51A2u, "PetStoneHeight hash");
        Check(Fnv32("yes") == 979470758u, "hash matches StateMachineClient's yes");

        Check(JazzParamRemapCore.Pick(false, "PoolTableTricks", "TrickSuccess") == "TrickSuccess", "off: EA's name");
        Check(JazzParamRemapCore.Pick(true, "PoolTableTricks", "TrickSuccess") == "trick shot success", "on: pool trick name");
        Check(JazzParamRemapCore.Pick(true, "pooltabletricks", "tricksuccess") == "trick shot success", "on: case-insensitive like the hash");
        Check(JazzParamRemapCore.Pick(true, "PetStone", "SurfaceHeight") == "PetStoneHeight", "on: pet rock height");
        Check(JazzParamRemapCore.Pick(true, "MusicBox", "SurfaceHeight") == "SurfaceHeight", "on: other machine keeps the name");
        Check(JazzParamRemapCore.Pick(true, "PoolTableTricks", "trick shot success") == "trick shot success", "on: right name unchanged");
        Check(JazzParamRemapCore.Pick(true, null, "TrickSuccess") == "TrickSuccess", "on, no machine name: unchanged");
        Check(JazzParamRemapCore.Pick(true, "PetStone", null) == null, "on, null name: null");
        string asked = "x:Age";
        Check((object)JazzParamRemapCore.Pick(true, "PetStone", asked) == (object)asked, "unlisted: same instance (hook fast path)");

        Console.WriteLine(sFail == 0 ? "jazzparamremap self-check ok (" + p.GetLength(0) + " pairs)" : "jazzparamremap self-check FAILED: " + sFail);
        return sFail == 0 ? 0 : 1;
    }
}
