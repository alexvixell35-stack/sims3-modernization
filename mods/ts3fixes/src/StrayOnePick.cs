using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // strayonepick (docs/12583, on): with simler90's core, StrayPets.StrayPetHelper asks Other.StrayPetInactiveLotCheck for every lot in town, and each of those
    // calls builds the list of all lots again; then one of the lots that passed is taken at random. Here the lots are tried in a random order and the first one
    // that passes is the only one the helper gets to see: every lot that passes has the same chance as before. Without simler90's core nothing is installed.
    // Counters [120711] would (off) / [120712] passes with one pick / [120713] errors / [120714] lots checked / [120715] lots answered without a check / [120716] no lot fits.
    public static partial class Fixes
    {
        const int kSoSlot = 120711;
        static MethodInfo sSoCheck;      // simler90Extras.Other.StrayPetInactiveLotCheck
        static long sSoTick = long.MinValue;
        static ulong sSoTask;
        static Lot sSoFirst, sSoPick;    // the pass now: its first lot and the lot picked
        static bool sSoPassOn;

        static void ApplyStrayOnePick()
        {
            Type other = null;
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies()) { other = a.GetType("simler90Extras.Other", false); if (other != null) break; }
            sSoCheck = other == null ? null : other.GetMethod("StrayPetInactiveLotCheck", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic, null, new Type[] { typeof(Lot) }, null);
            if (sSoCheck == null || sSoCheck.ReturnType != typeof(bool)) { sSoCheck = null; AppliedLog().Add("strayonepick: simler90's stray lot check not there, nothing to do"); return; }
            Patch(other, "StrayPetInactiveLotCheck", new Type[] { typeof(Lot) }, typeof(SoCheckHook), "CheckHook", "CheckOrig");
            World.OnWorldLoadStartedEventHandler += SoForget;
            World.OnWorldQuitEventHandler += SoForget;
        }
        static void SoForget(object sender, EventArgs e) { sSoFirst = sSoPick = null; sSoTick = long.MinValue; }

        // the first lot that passes, in a random order; null = none
        static Lot SoChoose(ICollection all)
        {
            List<Lot> l = new List<Lot>(all.Count);
            Lot home = Household.ActiveHouseholdLot;
            foreach (Lot x in all) if (x != null && x != home) l.Add(x);
            int[] c = PatchCounters();
            while (l.Count > 0)
            {
                int i = RandomUtil.GetInt(l.Count - 1), last = l.Count - 1;
                Lot x = l[i];
                l[i] = l[last];
                l.RemoveAt(last);
                c[kSoSlot + 3]++;
                if (SoCheckHook.CheckOrig(x)) return x;
            }
            c[kSoSlot + 5]++;
            return null;
        }

        public static class SoCheckHook
        {
            // The helper walks all lots in one step of one task without a pause: a new tick, another task or the first lot again starts a new pass.
            public static bool CheckHook(Lot lot)
            {
                if (lot == null) return CheckOrig(lot);
                int[] c = PatchCounters();
                try
                {
                    ulong task = Simulator.CurrentTask.Value;
                    long now = SimClock.CurrentTicks;
                    if (now != sSoTick || task != sSoTask || ReferenceEquals(lot, sSoFirst))
                    {
                        sSoTick = now; sSoTask = task; sSoFirst = lot; sSoPick = null;
                        sSoPassOn = ShortcutOn("strayonepick");
                        if (!sSoPassOn) c[kSoSlot]++;
                        else { sSoPick = SoChoose(LotManager.AllLotsWithoutCommonExceptions); c[kSoSlot + 1]++; }
                    }
                    if (sSoPassOn) { c[kSoSlot + 4]++; return ReferenceEquals(lot, sSoPick); }
                }
                catch (Exception) { c[kSoSlot + 2]++; sSoPassOn = false; }
                return CheckOrig(lot);
            }
            public static bool CheckOrig(Lot lot) { return false; } // receives simler90's StrayPetInactiveLotCheck
        }
    }
}
