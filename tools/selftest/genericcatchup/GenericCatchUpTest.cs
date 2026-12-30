using System;
using System.Collections.Generic;
using Ts3Fixes;

static class GenericCatchUpTest
{
    static int fails;
    static void Eq(object want, object got, string what)
    {
        if (!object.Equals(want, got)) { fails++; Console.WriteLine("FAIL " + what + ": want " + want + ", got " + got); }
    }
    static int C(bool exempt, params string[] chain) { return GenericCatchUpCore.Classify(new List<string>(chain), exempt); }

    static int Npc(bool a, bool r, bool o, bool p, bool l, bool s, bool sp, int m, int pm) { return GenericCatchUpCore.NpcHome(a, r, o, p, l, s, sp, m, pm) ? 1 : 0; }
    static int Main()
    {
        const int P = GenericCatchUpCore.kPlant, R = GenericCatchUpCore.kProducer, D = GenericCatchUpCore.kDecay, T = GenericCatchUpCore.kProcess,
            H = GenericCatchUpCore.kHazard, NONE = GenericCatchUpCore.kNone, NEVER = GenericCatchUpCore.kNever, HH = GenericCatchUpCore.kHousehold;
        // families by type chain, most derived first
        Eq(P, C(false, "AppleTree", "HarvestPlant", "Plant", "GameObject"), "plant subclass by base type");
        Eq(P, C(false, "Plant", "GameObject"), "plant");
        Eq(R, C(false, "ChickenCoopClassic", "GameObject"), "coop = producer (R before D and T)");
        Eq(R, C(false, "ModCoop", "ChickenCoopClassic", "GameObject"), "mod subclass of the coop");
        Eq(D, C(false, "IceCreamMaker", "GameObject"), "ice cream maker = decay (D before T)");
        Eq(T, C(false, "Dishwasher", "GameObject"), "dishwasher = process");
        Eq(H, C(false, "Fire", "GameObject"), "fire = hazard");
        Eq(NONE, C(false, "Chair", "GameObject"), "chair = none");
        Eq(NONE, C(false), "empty chain");
        Eq(NONE, C(false, null, "Chair"), "null names skipped");
        // never: CSV never rows and the I-792-3 seed, anywhere on the chain
        Eq(NEVER, C(false, "FishTank", "GameObject"), "fish tank never");
        Eq(NEVER, C(false, "FishBowl", "FishBowlBase", "GameObject"), "fish bowl never (base)");
        Eq(NEVER, C(false, "CowPlant", "Plant", "GameObject"), "cow plant never over plant");
        Eq(NEVER, C(false, "DeepFryerVegas", "GameObject"), "deep fryer never over process");
        Eq(NEVER, C(false, "Stove", "GameObject"), "stove never");
        Eq(NEVER, C(false, "ModTank", "FishTank"), "subclass of a never type");
        Eq(NEVER, C(false, "ChickenCoopClassic", "FishTank"), "never base under a family type");
        Eq(R, C(false, "ChickenCoopClassic", "Plant"), "most derived family wins");
        // household / selected / unknown scope first
        Eq(HH, C(true, "Plant"), "exempt plant");
        Eq(HH, C(true, "Chair"), "exempt none");
        Eq(HH, C(true, "FishTank"), "exempt never");
        // once-fire skip: never skips (also under household scope), others still fire
        Eq(true, GenericCatchUpCore.OnceSkipped(new List<string> { "FishTank", "GameObject" }), "never skips the once-fire");
        Eq(true, GenericCatchUpCore.OnceSkipped(new List<string> { "CowPlant", "Plant" }), "cow plant skips");
        Eq(false, GenericCatchUpCore.OnceSkipped(new List<string> { "Chair", "GameObject" }), "none still fires");
        Eq(false, GenericCatchUpCore.OnceSkipped(new List<string> { "Plant", "GameObject" }), "family non-never still fires");
        Eq(false, GenericCatchUpCore.OnceSkipped(new List<string>()), "empty chain fires");
        Eq(HH, C(true, "FishTank"), "never-hh classifies household, the skip is scope-free");
        // the seed holds without the CSV rows
        int seeded = 0;
        foreach (string s in GenericCatchUpCore.kNeverSeed) if (C(false, s) == NEVER) seeded++;
        Eq(3, seeded, "never seed");
        // policies by key
        Eq("steps", GenericCatchUpCore.Policy("ChickenCoopClassic.AddEggs"), "coop eggs policy");
        Eq("finish-once", GenericCatchUpCore.Policy("ChickenCoopClassic.RemoveChicks"), "chicks policy");
        Eq("fire-damp", GenericCatchUpCore.Policy("Fire.TestSpread"), "fire policy");
        Eq("never", GenericCatchUpCore.Policy("Stove.Cook"), "stove cook policy");
        Eq("end-steps", GenericCatchUpCore.Policy("FishTank.OnIncreaseDirtiness"), "tank dirt policy");
        Eq("", GenericCatchUpCore.Policy("Chair.Sit"), "no row");
        Eq("", GenericCatchUpCore.Policy("Spread"), "suffix only");
        // closed forms
        Eq(0, GenericCatchUpCore.Missed(10, 11, 1), "not due");
        Eq(0, GenericCatchUpCore.Missed(10, 40, 24), "not due, far");
        Eq(0, GenericCatchUpCore.Missed(10, 11, 0), "one-shot not due");
        Eq(1, GenericCatchUpCore.Missed(10, 0, 0), "one-shot due");
        Eq(1, GenericCatchUpCore.Missed(10, 10, 5), "due at the edge");
        Eq(1, GenericCatchUpCore.Missed(10, 0, 24), "daily, one");
        Eq(3, GenericCatchUpCore.Missed(48.5, 0.5, 24), "daily, three");
        Eq(1, GenericCatchUpCore.Calls("steps", 5, 1, 0.5), "coop steps 1");
        Eq(3, GenericCatchUpCore.Calls("steps", 3, 4, 0.5), "steps below cap");
        Eq(0, GenericCatchUpCore.Calls("steps", -2, 4, 0.5), "steps, negative missed");
        Eq(2, GenericCatchUpCore.Calls("end-steps-damped", 5, 4, 0.5), "damped floor");
        Eq(4, GenericCatchUpCore.Calls("end-steps-damped", 100, 4, 0.5), "damped cap");
        Eq(1, GenericCatchUpCore.Calls("finish-once", 3, 4, 0.5), "finish once");
        Eq(0, GenericCatchUpCore.Calls("finish-once", 0, 4, 0.5), "finish not due");
        Eq(0, GenericCatchUpCore.Calls("never", 9, 4, 0.5), "never");
        Eq(-1, GenericCatchUpCore.Calls("once", 9, 4, 0.5), "once = today's path");
        Eq(-1, GenericCatchUpCore.Calls("", 9, 4, 0.5), "no row = today's path");
        Eq(1, Npc(true, true, true, false, false, false, false, 2, 0), "npc home");
        Eq(0, Npc(false, true, true, false, false, false, false, 2, 0), "unknown scope");
        Eq(0, Npc(true, false, true, false, false, false, false, 2, 0), "not residential");
        Eq(0, Npc(true, true, false, false, false, false, false, 0, 0), "vacant");
        Eq(0, Npc(true, true, true, true, false, false, false, 2, 0), "household home");
        Eq(0, Npc(true, true, true, false, true, false, false, 2, 0), "active lot");
        Eq(0, Npc(true, true, true, false, false, true, false, 2, 0), "selected Sim there");
        Eq(0, Npc(true, true, true, false, false, false, true, 2, 0), "special household");
        Eq(0, Npc(true, true, true, false, false, false, false, 0, 0), "no members");
        Eq(0, Npc(true, true, true, false, false, false, false, 2, 1), "a player member");
        Console.WriteLine(fails == 0 ? "genericcatchup: PASS" : "genericcatchup: " + fails + " FAIL");
        return fails == 0 ? 0 : 1;
    }
}
