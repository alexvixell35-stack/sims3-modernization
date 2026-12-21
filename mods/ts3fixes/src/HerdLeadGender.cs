using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.PetSystems;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Fixes
{
    // herdleadgender (tuning kHerdLeadGender, ON by default, restores EA intent and guards a throw; docs/2623).
    //
    // [verified, decompiled WildHorsePool.GetLeadHorse] With no lead yet (mLeadHorseId 0) EA walks the pool ids and replaces
    // the pick when `pick.Age < candidate.Age && pick.IsFemale`: the CURRENT pick's gender is tested, not the candidate's.
    // The first horse in the list wins whenever it is male (a stallion or a colt is never replaced), and an older stallion
    // replaces a mare. EA's other code wants an adult mare as lead: WildHorseCreator.DecideGender makes new wild horses
    // Female while the lead is null or not female, DecideAge makes them Adult while it is not adult. mLeadHorseId is kept
    // until RemovePet drops that horse, so a colt can lead the herd (WildHorsePool's herd alarm routes everyone after the
    // lead) and every new wild horse spawns female and adult for good.
    // Second defect: a pool id with no SimDescription in PetHousehold (the stale ids petpoolghost also meets) makes
    // `candidate.Age` throw once a pick exists (the herd alarm dies for the session), and a stale id picked or kept as lead
    // makes GetLeadHorse return null forever, so the herd alarm returns at once.
    // Fix: before EA's method, when there is no lead or the stored lead id no longer resolves, the lead is picked the way EA's
    // creators expect: the oldest female (EA's Age order), else the oldest horse; ids without a description are skipped;
    // ties keep the first, as EA does. EA's method then returns that lead. A live lead is never changed.
    //
    // Counters: [13830] lead picked other than EA's pick, [13831] stale pool ids skipped (or stale lead re-picked), [13832] errors,
    // [14470] would: switch off, EA picks another lead than the fix would (or throws / keeps a stale lead); EA's method runs.
    public static partial class Fixes
    {
        const int kHlgDiffers = 13830, kHlgStale = 13831, kHlgErrors = 13832, kHlgWould = 14470;
        static readonly FieldInfo sHlgLead = typeof(WildHorsePool).GetField("mLeadHorseId", kInstAll);

        static void ApplyHerdLeadGender()
        {
            if (!ShortcutOn("herdleadgender")) return;
            if (sHlgLead == null) { AppliedLog().Add("herdleadgender: not found: WildHorsePool.mLeadHorseId (EA's pick stays)"); return; }
            Patch(typeof(WildHorsePool), "GetLeadHorse", Type.EmptyTypes, typeof(HlgHook), "LeadHook", "LeadOrig");
        }

        // Pure (also used by the check). present[i]: the id has a description. Returns the index of the lead, -1 for none.
        internal static int HlgPick(bool[] present, bool[] female, int[] age)
        {
            int pick = -1;
            for (int i = 0; i < present.Length; i++)
            {
                if (!present[i]) continue;
                if (pick < 0 || (female[i] && !female[pick]) || (female[i] == female[pick] && age[i] > age[pick])) pick = i;
            }
            return pick;
        }

        // EA's loop as written (the mutant), for the check and the "differs" count. -2: EA would throw (a null candidate).
        internal static int HlgEaPick(bool[] present, bool[] female, int[] age)
        {
            int pick = -1;
            for (int i = 0; i < present.Length; i++)
            {
                if (pick >= 0 && present[pick] && !present[i]) return -2;
                if (pick < 0 || !present[pick] || (age[pick] < age[i] && female[pick])) pick = i;
            }
            return pick;
        }

        // Read-only up to the SetValue; with the switch off (the forced repro's off arm) it only counts would.
        static void HlgRepick(WildHorsePool pool, bool on)
        {
            List<ulong> ids = pool.SimDescriptionIds;
            if (ids == null || ids.Count == 0 || Household.PetHousehold == null) return;
            Household.Members members = Household.PetHousehold.CurrentMembers;
            ulong lead = (ulong)sHlgLead.GetValue(pool);
            int[] c = PatchCounters();
            if (lead != 0)
            {
                if (members.GetSimDescriptionFromId(lead) != null) return;  // a live lead: EA keeps it
                if (!on) { c[kHlgWould]++; return; }
                c[kHlgStale]++;
            }
            int n = ids.Count;
            bool[] present = new bool[n], female = new bool[n];
            int[] age = new int[n];
            for (int i = 0; i < n; i++)
            {
                SimDescription sd = members.GetSimDescriptionFromId(ids[i]);
                present[i] = sd != null;
                if (sd == null) { if (on) c[kHlgStale]++; continue; }
                female[i] = sd.IsFemale;
                age[i] = (int)sd.Age;
            }
            int pick = HlgPick(present, female, age);
            bool differs = lead == 0 && pick != HlgEaPick(present, female, age);
            if (!on) { if (differs) c[kHlgWould]++; return; }
            if (differs) c[kHlgDiffers]++;
            sHlgLead.SetValue(pool, pick < 0 ? 0UL : ids[pick]);  // 0 with no live horse: EA's loop then meets only nulls (no throw)
        }

        public class HlgHook
        {
            public SimDescription LeadHook()
            {
                try { HlgRepick((WildHorsePool)(object)this, ShortcutOn("herdleadgender")); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kHlgErrors]++; }
                return LeadOrig();
            }
            public SimDescription LeadOrig() { return null; } // receives WildHorsePool.GetLeadHorse's original body
        }

        // HerdLeadGenderCheck run|result (read-only). Rows: [colt, adult mare] -> EA the colt, fix the mare; [mare foal,
        // stallion] -> EA the stallion, fix the filly; [mare, missing] -> EA throws, fix the mare. live: the wild herd's lead.
        public static object HerdLeadGenderCheck(string what)
        {
            int[] c = PatchCounters();
            string counters = "herdleadgender: differs 13830=" + c[13830] + ", stale 13831=" + c[13831] + ", errors 13832=" + c[13832] + ", would 14470=" + c[kHlgWould];
            if (what == "result")
            {
                string line = "herdleadgender result (switch " + (ShortcutOn("herdleadgender") ? "on" : "off") + "): would 14470=" + c[kHlgWould]
                    + ", fixed 13830=" + c[kHlgDiffers] + ", errors 13832=" + c[kHlgErrors] + ", stale 13831=" + c[kHlgStale];
                DiagLine(line);
                return line;
            }
            if (what != "run") return "herdleadgender <run|result>";
            bool on = ShortcutOn("herdleadgender");
            int child = (int)CASAgeGenderFlags.Child, adult = (int)CASAgeGenderFlags.Adult;
            bool[] t2 = { true, true }, tm = { true, false };
            bool rows = HlgEaPick(t2, new bool[] { false, true }, new int[] { child, adult }) == 0 && HlgPick(t2, new bool[] { false, true }, new int[] { child, adult }) == 1
                && HlgEaPick(t2, new bool[] { true, false }, new int[] { child, adult }) == 1 && HlgPick(t2, new bool[] { true, false }, new int[] { child, adult }) == 0
                && HlgEaPick(tm, new bool[] { true, false }, new int[] { adult, adult }) == -2 && HlgPick(tm, new bool[] { true, false }, new int[] { adult, adult }) == 0
                && HlgPick(new bool[] { false }, new bool[] { false }, new int[] { 0 }) == -1;
            string live = "no wild herd";
            try
            {
                PetPool pool;
                WildHorsePool wp = PetPoolManager.TryGetPetPool(PetPoolType.WildHorse, out pool) ? pool as WildHorsePool : null;
                if (wp != null && sHlgLead != null)
                {
                    ulong id = (ulong)sHlgLead.GetValue(wp);
                    SimDescription sd = id == 0 || Household.PetHousehold == null ? null : Household.PetHousehold.CurrentMembers.GetSimDescriptionFromId(id);
                    live = (wp.SimDescriptionIds == null ? 0 : wp.SimDescriptionIds.Count) + " wild horses, lead "
                        + (id == 0 ? "none" : sd == null ? "stale id" : (sd.IsFemale ? "female " : "male ") + sd.Age);
                }
            }
            catch (ResetException) { throw; }
            catch (Exception e) { c[kHlgErrors]++; live = "error " + e.GetType().Name; }
            string verdict = !rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN";
            return "herdleadgender check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; live: " + live + "; hooks=" + EpSwapCount(typeof(HlgHook))
                + "/1; verdict: " + verdict + "; " + counters;
        }
    }
}
