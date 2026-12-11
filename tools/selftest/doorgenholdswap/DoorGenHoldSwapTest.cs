using System;
using Ts3Fixes;

// Offline self-check of DoorGenSwapCore (docs/899) on a model of DoorGenHold's read of a lot's portal handler list.
// The fix and five hand mutants run the same scenarios; each mutant must fail at least one check the fix passes.
static class DoorGenHoldSwapTest
{
    static int sFails;
    static bool sQuiet;
    static void Check(bool ok, string what) { if (!ok) { sFails++; if (!sQuiet) Console.WriteLine("FAIL " + what); } }

    delegate int Rule(bool swapOn, bool hasTarget, bool simMethod, bool privacyMethod, bool unswapped, bool ownSwap, bool namedSim, bool namedPrivacy);
    const int SIM = DoorGenSwapCore.kEaSim, PRIV = DoorGenSwapCore.kEaPrivacy, OTHER = DoorGenSwapCore.kOther;

    // one handler entry as the game holds it. who: 0 = Sim.OnPortalPathPlan, 1 = PrivacySituation.OnPortalPathPlan, 2 = a mod's method.
    // swap: 0 = none, 1 = ours (Fixes.Patch), 2 = somebody else's. A swapped method reads as the swapper's class (docs/576 §1).
    struct H
    {
        public int who, swap; public bool target;
        public H(int who, int swap, bool target) { this.who = who; this.swap = swap; this.target = target; }
    }
    static int Kind(Rule r, bool on, H h)
    {
        return r(on, h.target, h.who == 0, h.who == 1, h.who != 2 && h.swap == 0, h.who != 2 && h.swap == 1, h.who == 0 && h.swap == 0, h.who == 1 && h.swap == 0);
    }
    // DoorGenHold's loop with room lists on: "free", "rooms N" or "whole"
    static string Hold(Rule r, bool on, params H[] list)
    {
        int n = 0;
        foreach (H h in list)
        {
            int k = Kind(r, on, h);
            if (k == SIM) continue;
            if (k != PRIV || !h.target) return "whole";
            n++;
        }
        return n == 0 ? "free" : "rooms " + n;
    }

    static readonly H EaSim = new H(0, 0, false), OurSim = new H(0, 1, false), ModSim = new H(0, 2, false), SimWithTarget = new H(0, 1, true);
    static readonly H Priv = new H(1, 0, true), OurPriv = new H(1, 1, true), ModPriv = new H(1, 2, true), PrivNoTarget = new H(1, 0, false);
    static readonly H Mod = new H(2, 0, true), ModStatic = new H(2, 0, false);

    static void Scenarios(Rule r)
    {
        // the bug: v0.3.4's read with portalask's swap in
        Check(Hold(r, false, OurSim) == "whole", "switch off, our swap: held whole as in v0.3.4 (unchanged)");
        Check(Hold(r, false, EaSim) == "free", "switch off, no swap: free");
        Check(Hold(r, false, EaSim, Priv) == "rooms 1", "switch off, no swap, a privacy situation: its room");
        Check(Hold(r, false, EaSim, Mod) == "whole", "switch off, a mod handler: whole");
        Check(Hold(r, false, ModSim) == "whole", "switch off, a mod's swap: whole");
        // the fix
        Check(Hold(r, true, OurSim) == "free", "switch on, our swap of the Sim handler: free");
        Check(Hold(r, true, EaSim) == "free", "switch on, no swap: free");
        Check(Hold(r, true, OurSim, OurSim) == "free", "the game registers the handler twice: free");
        Check(Hold(r, true, OurSim, Priv) == "rooms 1", "our swap + a privacy situation: its room only");
        Check(Hold(r, true, OurSim, Priv, Priv) == "rooms 2", "two privacy situations: two rooms");
        // what must still hold the lot whole
        Check(Hold(r, true, OurSim, Mod) == "whole", "a mod's handler: whole");
        Check(Hold(r, true, OurSim, ModStatic) == "whole", "a mod's static handler: whole");
        Check(Hold(r, true, ModSim) == "whole", "the Sim handler swapped by a mod: whole");
        Check(Hold(r, true, SimWithTarget) == "whole", "the Sim method bound to an object: whole");
        Check(Hold(r, true, OurSim, ModPriv) == "whole", "the privacy handler swapped by a mod: whole");
        Check(Hold(r, true, OurSim, OurPriv) == "whole", "the privacy handler swapped by us (room rule not reviewed): whole");
        Check(Hold(r, true, OurSim, PrivNoTarget) == "whole", "a privacy method with no situation: whole");
        Check(Hold(r, true, Priv, Mod) == "whole", "a privacy situation and a mod handler: whole");
        Check(Hold(r, true) == "free", "an empty list: free");
    }

    static void Main()
    {
        Scenarios(DoorGenSwapCore.Entry);
        int own = sFails;
        // counters
        Check(DoorGenSwapCore.Slot(SIM, true) == 9250 && DoorGenSwapCore.Slot(SIM, false) == 9251 && DoorGenSwapCore.Slot(PRIV, false) == 9252 && DoorGenSwapCore.Slot(OTHER, false) == 9253, "counter slots");
        Check(DoorGenSwapCore.Foreign(OTHER, true, false) && DoorGenSwapCore.Foreign(OTHER, false, true) && !DoorGenSwapCore.Foreign(OTHER, false, false) && !DoorGenSwapCore.Foreign(SIM, true, false), "foreign-swap count");
        Check(DoorGenSwapCore.kCntErrors == 9256 && DoorGenSwapCore.kCntChanged == 9255 && DoorGenSwapCore.kCntForeign == 9254, "counter block 9250-9256");
        int fixFails = sFails;

        Rule[] mutants = {
            // 1: any swap of the Sim method passes (a mod's swap would free the lot)
            (on, t, s, p, u, o, ns, np) => !on ? (ns ? SIM : np ? PRIV : OTHER) : s ? (!t ? SIM : OTHER) : p ? (t && u ? PRIV : OTHER) : OTHER,
            // 2: our own swap of the privacy handler passes
            (on, t, s, p, u, o, ns, np) => !on ? (ns ? SIM : np ? PRIV : OTHER) : s ? (!t && (u || o) ? SIM : OTHER) : p ? (t && (u || o) ? PRIV : OTHER) : OTHER,
            // 3: the target is not read
            (on, t, s, p, u, o, ns, np) => !on ? (ns ? SIM : np ? PRIV : OTHER) : s ? (u || o ? SIM : OTHER) : p ? (u ? PRIV : OTHER) : OTHER,
            // 4: the switch on still reads class and name (the bug)
            (on, t, s, p, u, o, ns, np) => ns ? SIM : np ? PRIV : OTHER,
            // 5: the switch off already uses the new rule (not default-off)
            (on, t, s, p, u, o, ns, np) => s ? (!t && (u || o) ? SIM : OTHER) : p ? (t && u ? PRIV : OTHER) : OTHER,
        };
        sQuiet = true;
        for (int i = 0; i < mutants.Length; i++)
        {
            int before = sFails;
            Scenarios(mutants[i]);
            int caught = sFails - before;
            sFails = before;
            if (caught == 0) { sFails++; Console.WriteLine("FAIL mutant " + (i + 1) + " is not caught"); }
            else Console.WriteLine("mutant " + (i + 1) + ": caught by " + caught + " check(s)");
        }
        Console.WriteLine(sFails == 0 ? "doorgenholdswap selftest: ok" : "doorgenholdswap selftest: " + sFails + " FAIL (" + own + " scenario, " + (fixFails - own) + " counter)");
        if (sFails != 0) Environment.Exit(1);
    }
}
