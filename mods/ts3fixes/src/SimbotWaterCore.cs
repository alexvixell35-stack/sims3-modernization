using System.Collections.Generic;

namespace Ts3Fixes
{
    // Game-independent rules of the SimBot, water and forced-trait fixes (SimbotWater.cs, docs/2025).
    // Self-check: tools/selftest/simbotwater.
    public static class SimbotWaterCore
    {
        // Household rule: the base switch acts on non-household Sims only; the hh switch widens it to household, selected
        // and unknown-scope Sims. The hh switch alone does nothing.
        // mutant: ["simbotwater: base switch takes household Sims", "return on && (hhOn || !player);", "return on;"]
        // mutant: ["simbotwater: hh switch alone acts", "return on && (hhOn || !player);", "return (on || hhOn) && (hhOn || !player);"]
        public static bool Applies(bool on, bool hhOn, bool player) { return on && (hhOn || !player); }

        public const int kVisible = 1;    // Trait.IsVisible: a personality trait (not hidden, not a reward, pack installed)
        public const int kConflicts = 2;  // TraitManager.DoTraitsConflict with the forced trait

        // forcedtraitroom: "a forced trait lands, deterministically". The traits to remove so that EA's
        // TraitManager.AddElement of the forced trait succeeds, in removal order. Empty = nothing to remove (also when
        // the Sim has the trait). null = the trait cannot land and nothing is removed.
        //   1. has: nothing.
        //   2. Every conflicting trait goes. A conflicting hidden or reward trait is kept: null.
        //   3. capApplies (EA's test: human Sim, the forced trait has ages and is not a reward) and the visible count is
        //      still at the cap: ONE more visible trait goes. First match of `prefer` (the site's own names, in order),
        //      else the lowest guid; never one of `keep`. No candidate, or still at the cap after one (a Sim over its
        //      cap): null.
        // No random number is used. TraitManager keeps its traits in a Dictionary, whose order after a removal is not
        // the order of adding, so "the newest trait" is not known; the guid order is fixed for every Sim and save.
        public static List<ulong> Room(ulong[] guids, int[] flags, bool has, bool capApplies, int cap, ulong[] prefer, ulong[] keep)
        {
            // mutant: ["forcedtraitroom: removes when the Sim has the trait", "if (has || guids == null) return r;", "if (guids == null) return r;"]
            // mutant: ["forcedtraitroom: a conflicting hidden trait ignored", "if ((flags[i] & kVisible) == 0) return null;", "if ((flags[i] & kVisible) == 0) continue;"]
            // mutant: ["forcedtraitroom: a removed conflict does not free a slot", "visible--;", ";"]
            // mutant: ["forcedtraitroom: cap applied where EA has none", "if (!capApplies || visible < cap) return r;", "if (visible < cap) return r;"]
            // mutant: ["forcedtraitroom: one removed below the cap", "if (!capApplies || visible < cap) return r;", "if (!capApplies || visible <= cap) return r;"]
            // mutant: ["forcedtraitroom: a Sim over its cap loses one", "if (visible > cap) return null;", "if (false) return null;"]
            // mutant: ["forcedtraitroom: a preferred hidden trait picked", "if (guids[i] == p && (flags[i] & kVisible) != 0 && !r.Contains(p) && !In(keep, p))", "if (guids[i] == p && !r.Contains(p) && !In(keep, p))"]
            // mutant: ["forcedtraitroom: a preferred conflict removed twice", "if (guids[i] == p && (flags[i] & kVisible) != 0 && !r.Contains(p) && !In(keep, p))", "if (guids[i] == p && (flags[i] & kVisible) != 0 && !In(keep, p))"]
            // mutant: ["forcedtraitroom: a kept trait preferred", "if (guids[i] == p && (flags[i] & kVisible) != 0 && !r.Contains(p) && !In(keep, p))", "if (guids[i] == p && (flags[i] & kVisible) != 0 && !r.Contains(p))"]
            // mutant: ["forcedtraitroom: a hidden trait is the fallback pick", "if ((flags[i] & kVisible) == 0 || r.Contains(guids[i]) || In(keep, guids[i])) continue;", "if (r.Contains(guids[i]) || In(keep, guids[i])) continue;"]
            // mutant: ["forcedtraitroom: a removed conflict is the fallback pick", "if ((flags[i] & kVisible) == 0 || r.Contains(guids[i]) || In(keep, guids[i])) continue;", "if ((flags[i] & kVisible) == 0 || In(keep, guids[i])) continue;"]
            // mutant: ["forcedtraitroom: a kept trait is the fallback pick", "if ((flags[i] & kVisible) == 0 || r.Contains(guids[i]) || In(keep, guids[i])) continue;", "if ((flags[i] & kVisible) == 0 || r.Contains(guids[i])) continue;"]
            // mutant: ["forcedtraitroom: the highest guid goes", "if (!found || guids[i] < pick)", "if (!found || guids[i] > pick)"]
            // mutant: ["forcedtraitroom: lands with no candidate", "if (!found) return null;", "if (!found) return r;"]
            List<ulong> r = new List<ulong>();
            if (has || guids == null) return r;
            int visible = 0;
            for (int i = 0; i < guids.Length; i++) if ((flags[i] & kVisible) != 0) visible++;
            for (int i = 0; i < guids.Length; i++)
            {
                if ((flags[i] & kConflicts) == 0) continue;
                if ((flags[i] & kVisible) == 0) return null;
                r.Add(guids[i]);
                visible--;
            }
            if (!capApplies || visible < cap) return r;
            if (visible > cap) return null;
            bool found = false;
            ulong pick = 0;
            if (prefer != null)
                foreach (ulong p in prefer)
                {
                    if (found) break;
                    for (int i = 0; i < guids.Length; i++)
                        if (guids[i] == p && (flags[i] & kVisible) != 0 && !r.Contains(p) && !In(keep, p)) { pick = p; found = true; break; }
                }
            if (!found)
                for (int i = 0; i < guids.Length; i++)
                {
                    if ((flags[i] & kVisible) == 0 || r.Contains(guids[i]) || In(keep, guids[i])) continue;
                    if (!found || guids[i] < pick) { pick = guids[i]; found = true; }
                }
            if (!found) return null;
            r.Add(pick);
            return r;
        }

        static bool In(ulong[] a, ulong v)
        {
            if (a != null) foreach (ulong x in a) if (x == v) return true;
            return false;
        }

        // The hidden flag EA's AddElement accepts for a trait: hidden exactly when its CAS group is None.
        // mutant: ["forcedtraitroom: hidden flag ignores the CAS group", "return casGroupNone;", "return false;"]
        public static bool HiddenFlag(bool casGroupNone) { return casGroupNone; }

        // Cursed sarcophagus sleep (the forcing code is in the middle of EA's method): did EA's "give Evil" branch run?
        // The Sim had no Evil before, and after it either has Evil or lost a trait it had.
        // mutant: ["cursedsleep: a Sim with Evil counts as EA's give-Evil branch", "return !evilBefore && (evilNow || lostTrait);", "return evilNow || lostTrait;"]
        // mutant: ["cursedsleep: a lost trait alone not counted", "return !evilBefore && (evilNow || lostTrait);", "return !evilBefore && evilNow;"]
        public static bool EvilBranchRan(bool evilBefore, bool evilNow, bool lostTrait) { return !evilBefore && (evilNow || lostTrait); }

        // simbotwatergate / hydrophobicwaterplay: 0 = EA's answer stays, 1 = refused for a SimBot, 2 = refused for a
        // Hydrophobic Sim. Only an autonomous test is refused. hydrophobic is asked only at the water play sites.
        public static int Gate(bool autonomous, bool simBot, bool hydrophobic, bool botOn, bool hydroOn)
        {
            // mutant: ["simbotwatergate: a player's order refused", "if (!autonomous) return 0;", "if (false) return 0;"]
            // mutant: ["simbotwatergate: SimBot refused with its gate off", "if (simBot && botOn) return 1;", "if (simBot) return 1;"]
            // mutant: ["hydrophobicwaterplay: refused with its gate off", "if (hydrophobic && hydroOn) return 2;", "if (hydrophobic) return 2;"]
            if (!autonomous) return 0;
            if (simBot && botOn) return 1;
            if (hydrophobic && hydroOn) return 2;
            return 0;
        }

        // mermaidhydrophobic: a Sim that becomes a mermaid now (not a restore, no mermaid trait before EA's method) and has
        // Hydrophobic loses it.
        // mutant: ["mermaidhydrophobic: drops on a restore", "return !fromRestore && !mermaidBefore && hydrophobic;", "return !mermaidBefore && hydrophobic;"]
        // mutant: ["mermaidhydrophobic: drops for a mermaid already", "return !fromRestore && !mermaidBefore && hydrophobic;", "return !fromRestore && hydrophobic;"]
        public static bool MermaidDrops(bool fromRestore, bool mermaidBefore, bool hydrophobic) { return !fromRestore && !mermaidBefore && hydrophobic; }
    }
}
