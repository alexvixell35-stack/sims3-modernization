using System;
using System.Collections.Generic;

namespace Ts3Fixes
{
    // docs/370 §106 kCloudedSpawnGate, the pure half (self-test tools/selftest/cloudedspawngate): which spawned objects the gate
    // clears and blocks, and its log lines. No game types, so the self-test compiles it alone.
    public static class CloudedSpawnGateCore
    {
        // §105.4 class A = every ObjectSpawner set member (and every object a spawner placed, §104 R2b), so the rule is set
        // membership, no kind list. Class C objects that can sit near spawners are left out by exact class (the object's class or a
        // base): Spirit (SpiritMaker, wanders lots, ghost-hunter job link, I-370-105-2), ScenarioMoth / ScenarioRoach (the
        // InsectSwarms scenario's jigs), TreasureSpawnPoint (WA treasure, opportunities swap adventure items in,
        // OpportunityManager.cs:5026). Interaction, situation and rabbit-hole jigs and festival props are never spawner-placed,
        // so they are no candidates at all. Class B is kOneShot below.
        public static readonly string[] kExclude = { "Spirit", "ScenarioMoth", "ScenarioRoach", "TreasureSpawnPoint" };

        // §105 class B one-shot kinds (Rodney 2026-12-07; never newspapers), exact class names (the object's class or a base), each
        // verified in the decompiled scripts at its creator: TrashPile (TrashPile.cs:1242, Terrain.cs:1630, ResortManager.cs:3696),
        // VomitPile / LitterPile (PetTrashPile subclasses; Sim.cs:36660 "vomitPile"), ServoBotOilPuddle (Sim.cs:21654 "oilPuddle"),
        // AshPile (Fire.cs:906), FireRubblePile (FirefighterEmergencySituation.cs:74), LeafPile (LeafPile.cs:169 "pileLeaves"),
        // Snowman (Snowman.cs:462), HayPile (HayBale.cs:163, HayPileMedatorName), Weeds (Plant.cs:2860 "GardenWeeds", slotted on
        // the soil), Meteor (Meteor.cs:675 "MeteorImpactShadow"). The rocks a meteor leaves are RockGemMetalBase with an
        // RockGemMetal.SpaceRock* guid (Meteor.cs:517/:532/:569), see SpaceRock.
        public static readonly string[] kOneShot = { "TrashPile", "VomitPile", "LitterPile", "ServoBotOilPuddle", "AshPile", "FireRubblePile",
            "LeafPile", "Snowman", "HayPile", "Weeds", "Meteor" };
        // subclasses of a class B base that are not class B: TrashPileOpportunity (an opportunity's target), NewspaperShreds (a
        // newspaper), PetStoneBits (AshPile subclass: a petrified pet's remains)
        public static readonly string[] kOneShotNot = { "TrashPileOpportunity", "NewspaperShreds", "PetStoneBits" };
        // kinds a world or lot builder may also place as decoration [inferred I-370-106-2]: cleared only when made this session
        public static readonly string[] kMadeOnly = { "TrashPile", "HayPile" };

        static bool Any(IList<string> chain, string[] names)
        {
            if (chain != null) foreach (string c in chain) if (Array.IndexOf(names, c) >= 0) return true;
            return false;
        }

        public static bool OneShot(IList<string> classChain)
        {
            return !Excluded(classChain) && !Any(classChain, kOneShotNot) && Any(classChain, kOneShot);
        }

        // docs/389 S1a: the three chain verdicts of one class, computed once per Type by the caller (chains never change per Type)
        public sealed class Verdict { public bool Excluded, OneShot, MadeOnly; }
        public static Verdict Of(IList<string> classChain)
        {
            Verdict v = new Verdict();
            v.Excluded = Excluded(classChain); v.OneShot = OneShot(classChain); v.MadeOnly = MadeOnly(classChain);
            return v;
        }

        public static bool MadeOnly(IList<string> classChain) { return Any(classChain, kMadeOnly); }

        // a meteor's rock: RockGemMetal.SpaceRockSmall / Medium / Large, not yet collected (a collected one is someone's)
        public static bool SpaceRock(string rgmGuid, bool collected)
        {
            return !collected && rgmGuid != null && rgmGuid.StartsWith("SpaceRock", StringComparison.Ordinal);
        }

        // classChain = the object's class and its bases, most derived first
        public static bool Excluded(IList<string> classChain)
        {
            if (classChain != null)
                foreach (string c in classChain) if (Array.IndexOf(kExclude, c) >= 0) return true;
            return false;
        }

        // EA's own test before it deletes a spawn (ObjectSpawner.DeleteOldestUntakenObject :533, CauseEffectSpawner
        // .ClearSpawnedObjects): not InUse, no selectable (here: household-exempt) Sim on its reference list; and ours: never in an
        // inventory, never with a parent (held, carried, slotted)
        public static bool Clearable(bool inInventory, bool hasParent, bool inUse, bool householdRef)
        {
            return !inInventory && !hasParent && !inUse && !householdRef;
        }

        // ---- the shell's (CloudedSpawnGate.cs) decisions, pure (test audit 12-08 gap 7) ----
        // a spawner's set goes through EA's ClearSpawnedObjects only when every member passes (an excluded or kept member keeps
        // the spawner whole: EA's clear would reset its users) and the spawner has the method
        public static bool MemberKeeps(bool excluded, bool clearable) { return excluded || !clearable; }
        public static bool ClearWhole(bool allPass, bool hasClear) { return allPass && hasClear; }
        // a spawned object (R2b list) is kept when it, or the crystal plant on its spawned soil, may not be cleared
        public static bool SpawnKept(bool clearable, bool hasPlant, bool plantClearable) { return !clearable || (hasPlant && !plantClearable); }
        // class B on a lot: a kMadeOnly class only when made this session (a builder may have placed the others)
        public static bool OneShotPick(bool oneShot, bool madeOnly, bool madeThisSession) { return oneShot && (!madeOnly || madeThisSession); }
        // class B clear test (rubble of a live fire is checked first by the caller): weeds sit slotted on their soil, so their
        // parent does not keep them; the rest is the A test, household reference included
        public static bool OneShotClearable(bool inInventory, bool hasParent, bool isWeeds, bool inUse, bool householdRef)
        {
            return Clearable(inInventory, hasParent && !isWeeds, inUse, householdRef);
        }
        // a placement / spawn / one-shot into a lot: blocked only inside a clouded non-world lot and never during our own page-in
        // ops (sCdOwn: those spawns belong to the paging lot)
        public static bool Blocks(bool ownOp, ulong lot, bool clouded) { return !ownOp && lot != 0 && clouded; }
        // SgStep: an object not yet in the world (and not in an inventory) is waited for, at most maxAge frames (age after this frame)
        public static bool StepWait(bool inWorld, bool inInventory, int age, int maxAge) { return !inWorld && !inInventory && age < maxAge; }

        // n = class A spawns, m = class B one-shots; sum = n + m, so a queue regex can check native-drop == sum exactly (backreference)
        public static string ClearedLine(ulong lot, int n, int m, string via, int kept, int keptHousehold, int nativeDrop)
        {
            return "cloudedborn: spawngate cleared " + n + " oneshot " + m + " native-drop=" + nativeDrop + " lot=0x" + lot.ToString("X16") + " via=" + via
                + " kept=" + kept + " hh=" + keptHousehold + " sum=" + (n + m);
        }

        // docs/370 §186: spawns taken out of their spawner's set after the clear; err = invoke failures (-1: EA's method not found)
        public static string UnspawnLine(ulong lot, int n, int err)
        {
            return "cloudedborn: spawngate unspawned " + n + " err " + err + " lot=0x" + lot.ToString("X16");
        }

        public static string BlockedLine(ulong lot, int n, int m)
        {
            return "cloudedborn: spawngate blocked " + n + " oneshot " + m + " while clouded lot=0x" + lot.ToString("X16");
        }
    }
}
