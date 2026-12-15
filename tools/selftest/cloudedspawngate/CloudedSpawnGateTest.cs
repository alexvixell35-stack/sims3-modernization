using System;
using System.Collections.Generic;
using Ts3Fixes;

// Self-check of the clouded spawn gate's pure half (mods/ts3fixes/src/CloudedSpawnGateCore.cs, docs/370 §106).
static class CloudedSpawnGateTest
{
    static int sFail;
    static void Check(bool ok, string what) { if (!ok) { sFail++; Console.WriteLine("FAIL " + what); } }
    static List<string> L(params string[] s) { return new List<string>(s); }

    static int Main()
    {
        // §105: set membership is the rule; only the exact class C list is left out
        Check(!CloudedSpawnGateCore.Excluded(L("InsectJig", "GameObject")), "InsectJig is cleared");
        Check(!CloudedSpawnGateCore.Excluded(L("Gem", "RockGemMetalBase", "GameObject")) && !CloudedSpawnGateCore.Excluded(L("Soil", "GameObject")), "gems, crystal soil are cleared");
        Check(!CloudedSpawnGateCore.Excluded(L("Wildflower", "GameObject")) && !CloudedSpawnGateCore.Excluded(L("MinorPet", "GameObject")), "spawner side products (class A) are cleared");
        Check(CloudedSpawnGateCore.Excluded(L("Spirit", "GameObject")), "spirits: class C");
        Check(CloudedSpawnGateCore.Excluded(L("ScenarioMoth", "InsectJig", "GameObject")) && CloudedSpawnGateCore.Excluded(L("ScenarioRoach", "InsectJig")), "swarm scenario jigs: class C, even as InsectJig");
        Check(CloudedSpawnGateCore.Excluded(L("TreasureSpawnPoint", "SpawnerBase")), "WA treasure spawn point: class C");
        Check(!CloudedSpawnGateCore.Excluded(L("SpiritMaker")) && !CloudedSpawnGateCore.Excluded(null), "exact names only");
        Check(CloudedSpawnGateCore.Clearable(false, false, false, false), "plain on-ground spawn is clearable");
        Check(!CloudedSpawnGateCore.Clearable(true, false, false, false), "inventory: never");
        Check(!CloudedSpawnGateCore.Clearable(false, true, false, false), "held / carried / slotted: never");
        Check(!CloudedSpawnGateCore.Clearable(false, false, true, false), "InUse: never (EA's test)");
        Check(!CloudedSpawnGateCore.Clearable(false, false, false, true), "household Sim on the reference list: never");
        // §105 class B (Rodney 2026-12-07): exact list, newspapers never
        foreach (string k in new[] { "TrashPile", "VomitPile", "LitterPile", "ServoBotOilPuddle", "AshPile", "FireRubblePile", "LeafPile", "Snowman", "HayPile", "Weeds", "Meteor" })
            Check(CloudedSpawnGateCore.OneShot(L(k, "GameObject")), k + " is class B");
        Check(CloudedSpawnGateCore.OneShot(L("HarvestableShreds", "TrashPile", "GameObject")) && CloudedSpawnGateCore.OneShot(L("HayPileSmallFull", "HayPile")), "class B subclasses by base");
        Check(!CloudedSpawnGateCore.OneShot(L("Newspaper", "GameObject")) && !CloudedSpawnGateCore.OneShot(L("NewspaperShreds", "TrashPile")), "newspapers: never");
        Check(!CloudedSpawnGateCore.OneShot(L("TrashPileOpportunity", "TrashPile")) && !CloudedSpawnGateCore.OneShot(L("PetStoneBits", "AshPile")), "B subclasses that are not B");
        Check(!CloudedSpawnGateCore.OneShot(L("FoodScrap", "PetTrashPile")) && !CloudedSpawnGateCore.OneShot(L("MeteorShower", "GameObject")) && !CloudedSpawnGateCore.OneShot(L("HayBale")) && !CloudedSpawnGateCore.OneShot(null), "exact names only");
        Check(!CloudedSpawnGateCore.OneShot(L("Spirit", "Snowman")), "class C wins");
        Check(CloudedSpawnGateCore.MadeOnly(L("HarvestableShreds", "TrashPile")) && CloudedSpawnGateCore.MadeOnly(L("HayPileLargeFull", "HayPile")) && !CloudedSpawnGateCore.MadeOnly(L("VomitPile", "PetTrashPile")), "made-this-session kinds");
        Check(CloudedSpawnGateCore.SpaceRock("SpaceRockSmall", false) && CloudedSpawnGateCore.SpaceRock("SpaceRockLarge", false), "meteor rocks");
        Check(!CloudedSpawnGateCore.SpaceRock("SpaceRockMedium", true) && !CloudedSpawnGateCore.SpaceRock("Diamond", false) && !CloudedSpawnGateCore.SpaceRock(null, false), "collected rock or a gem: never");
        // docs/389 S1a: the cached per-class verdict equals the three direct calls, for every chain used above (equal results)
        var chains = new List<List<string>> { L("InsectJig", "GameObject"), L("Spirit", "GameObject"), L("ScenarioMoth", "InsectJig"), L("TreasureSpawnPoint", "SpawnerBase"),
            L("Spirit", "Snowman"), L("HarvestableShreds", "TrashPile", "GameObject"), L("HayPileSmallFull", "HayPile"), L("Newspaper"), L("NewspaperShreds", "TrashPile"),
            L("TrashPileOpportunity", "TrashPile"), L("PetStoneBits", "AshPile"), L("VomitPile", "PetTrashPile"), L("Weeds"), L("Meteor"), L("HayBale"), L() };
        foreach (string k in CloudedSpawnGateCore.kOneShot) chains.Add(L(k, "GameObject"));
        chains.Add(null);
        foreach (List<string> ch in chains)
        {
            var v = CloudedSpawnGateCore.Of(ch);
            Check(v.Excluded == CloudedSpawnGateCore.Excluded(ch) && v.OneShot == CloudedSpawnGateCore.OneShot(ch) && v.MadeOnly == CloudedSpawnGateCore.MadeOnly(ch), "Of() equals direct verdicts: " + (ch == null ? "null" : string.Join(">", ch.ToArray())));
        }
        string c = CloudedSpawnGateCore.ClearedLine(0x5DE5005541097CC0UL, 2, 1, "born", 1, 0, 3);
        Check(c == "cloudedborn: spawngate cleared 2 oneshot 1 native-drop=3 lot=0x5DE5005541097CC0 via=born kept=1 hh=0 sum=3", "cleared line shape");
        string b = CloudedSpawnGateCore.BlockedLine(0x5DE5005541097CC0UL, 3, 2);
        Check(b == "cloudedborn: spawngate blocked 3 oneshot 2 while clouded lot=0x5DE5005541097CC0", "blocked line shape");
        string u = CloudedSpawnGateCore.UnspawnLine(0xF5900029A6EC4130UL, 2, 0);
        Check(u == "cloudedborn: spawngate unspawned 2 err 0 lot=0xF5900029A6EC4130", "unspawned line shape (docs/370 182)");
        Check(!System.Text.RegularExpressions.Regex.IsMatch(u, @"spawngate cleared \d+"), "unspawned line is not a cleared line");
        Console.WriteLine("LINE " + c);
        Console.WriteLine("LINE " + CloudedSpawnGateCore.ClearedLine(0x29BC005A3FCA96D0UL, 0, 0, "recloud", 0, 0, 0));
        Console.WriteLine("LINE " + CloudedSpawnGateCore.ClearedLine(0x29BC005A3FCA96D0UL, 4, 0, "recloud", 2, 1, 4));
        Console.WriteLine("LINE " + b);
        if (sFail > 0) return 1;
        Console.WriteLine("cloudedspawngate ok");
        return 0;
    }
}
