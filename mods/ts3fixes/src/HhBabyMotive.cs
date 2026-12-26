using System;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Autonomy;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // hhbabymotive (tuning kHhBabyMotive, ON by default, EA intent; docs/3808). Teens and adults keep the "look after baby or
    // toddler" motive after the household's last baby or toddler leaves it.
    //
    // [verified, decompiled Household] Household.Add ends with UpdateMotivesToLookAfterBabiesAndToddlers() and
    // UpdateMotivesToLookAfterPets(); the private Household.Remove(SimDescription, bool) (Remove, RemoveSimKeepHousehold,
    // RemoveSim, the social worker taking a child, moves out, deaths that leave the household) ends with
    // UpdateMotivesToLookAfterPets() only. So when the last baby or toddler leaves, the LookAfterBabyOrToddler motive
    // stays on every teen and adult until something else calls the update (a Sim made again, aging, a load).
    // Fix: after EA's Remove, EA's UpdateMotivesToLookAfterBabiesAndToddlers runs when it would change something (no baby
    // or toddler left and a member still has the motive), the same call EA's Add makes.
    //
    // Counters: [36480] would (motive left after the last baby or toddler left, switch off), [36481] fixed, [36482] errors.
    public static partial class Fixes
    {
        const int kHbmWould = 36480, kHbmFixed = 36481, kHbmErrors = 36482;

        static void ApplyHhBabyMotive()
        {
            if (!ShortcutOn("hhbabymotive")) return;
            Patch(typeof(Household), "Remove", new Type[] { typeof(SimDescription), typeof(bool) }, typeof(HbmHook), "RemoveHook", "RemoveOrig");
        }

        // Pure: does the update have something to remove?
        internal static bool HbmStale(bool babyOrToddlerLeft, bool someoneHasMotive) { return !babyOrToddlerLeft && someoneHasMotive; }

        static bool HbmAnyMotive(Household h)
        {
            foreach (Sim s in h.Sims)
                if (s != null && s.Motives != null && s.Motives.HasMotive(CommodityKind.LookAfterBabyOrToddler)) return true;
            return false;
        }

        public static object HhBabyMotiveResult(string what)
        {
            int[] c = PatchCounters();
            string line = "hhbabymotive result (switch " + (ShortcutOn("hhbabymotive") ? "on" : "off") + "): would " + kHbmWould + "=" + c[kHbmWould]
                + ", fixed " + kHbmFixed + "=" + c[kHbmFixed] + ", errors " + kHbmErrors + "=" + c[kHbmErrors];
            if (what == "result") { DiagLine(line); return line; }
            bool rows = HbmStale(false, true) && !HbmStale(true, true) && !HbmStale(false, false);
            return "hhbabymotive check: rows=" + rows + "; " + line;
        }

        public class HbmHook
        {
            public void RemoveHook(SimDescription simDescription, bool deleteHouseholdIfEmpty)
            {
                RemoveOrig(simDescription, deleteHouseholdIfEmpty);
                Household h = (Household)(object)this;
                int[] c = PatchCounters();
                try
                {
                    if (h.IsSpecialHousehold && !h.IsFutureDescendantHousehold) return;  // EA's update skips these
                    if (!HbmStale(h.IsThereABabyOrToddlerOnLot(), HbmAnyMotive(h))) return;
                    if (!ShortcutOn("hhbabymotive")) { c[kHbmWould]++; return; }
                    h.UpdateMotivesToLookAfterBabiesAndToddlers();
                    c[kHbmFixed]++;
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kHbmErrors]++; }
            }
            public void RemoveOrig(SimDescription simDescription, bool deleteHouseholdIfEmpty) { }
        }
    }
}
