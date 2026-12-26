using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.Serialization;
using Sims3.Gameplay.ActiveCareer.ActiveCareers;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Core;

namespace Ts3Fixes
{
    // steadygignull (tuning kSteadyGigNull, ON by default, crash guard; docs/2757).
    //
    // [verified, decompiled PerformanceCareer, Phone] PerformanceCareer.GetSteadyGigProprietors walks the Sim's steady gigs.
    // For a gig whose venue has no proprietor Sim right now it looks the proprietor up by id: SimDescription.Find, and
    // when that finds nothing, MiniSimDescription.Find(id).UnpackSim() with no null test (and gig.Venue itself is read
    // with no null test). Once a proprietor is gone for good (died, deleted in Edit Town) or the venue lot is gone, the
    // call throws. Its callers are the Test and the picker of the phone's steady-gig call (Phone.cs), so the Test throws
    // every time the phone menu is built and the gig can no longer be called off through it.
    // Guard: gigs that cannot resolve (no venue, or no proprietor Sim, description or MiniSim) are left out of the list
    // for this one call; EA's body runs unchanged on the rest. The gig list itself is not changed and nothing is saved.
    // A Showtime performer is a household Sim; the result is what EA returns once the bad gig is skipped (a null guard,
    // not a teleport, fake or save change). The hook goes in only when the switch is on at load.
    //
    // Counters: [28872] would (switch off: a call that had an unresolvable gig, left to EA), [28873] fixed (such a call
    // answered without the bad gigs), [28874] errors. Check: SteadyGigNullCheck (below).
    public static partial class Fixes
    {
        const int kSgnWould = 28872, kSgnFixed = 28873, kSgnErrors = 28874;
        static readonly FieldInfo sSgnGigs = typeof(PerformanceCareer).GetField("mSteadyGigs", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);

        static void ApplySteadyGigNull()
        {
            if (!ShortcutOn("steadygignull")) return;
            if (sSgnGigs == null) { AppliedLog().Add("steadygignull: not found: PerformanceCareer.mSteadyGigs"); return; }
            Patch(typeof(PerformanceCareer), "GetSteadyGigProprietors", Type.EmptyTypes, typeof(SgnHook), "ListHook", "ListOrig");
        }

        // Pure (also used by the check): would EA's loop body throw on this gig?
        internal static bool SgnThrows(bool gig, bool venue, bool proprietorSim, bool description, bool miniSim)
        {
            if (!gig || !venue) return true;
            return !proprietorSim && !description && !miniSim;
        }

        static bool SgnBad(SteadyGig g)
        {
            if (g == null || g.Venue == null) return true;
            if (g.Venue.mProprietor != null) return false;
            return SgnThrows(true, true, false, SimDescription.Find(g.ProprietorId) != null, MiniSimDescription.Find(g.ProprietorId) != null);
        }

        public class SgnHook
        {
            public List<Sim> ListHook()
            {
                List<SteadyGig> all = null, good = null;
                int[] c = PatchCounters();
                try
                {
                    all = sSgnGigs.GetValue(this) as List<SteadyGig>;
                    if (all != null)
                        for (int i = 0; i < all.Count; i++)
                        {
                            if (!SgnBad(all[i])) { if (good != null) good.Add(all[i]); continue; }
                            if (good == null) good = all.GetRange(0, i);
                        }
                    if (good != null && !ShortcutOn("steadygignull")) { c[kSgnWould]++; good = null; }
                }
                catch (Exception) { c[kSgnErrors]++; good = null; }
                if (good == null) return ListOrig();
                // EA's body on the gigs that resolve; the Sim's own list goes back whatever happens
                sSgnGigs.SetValue(this, good);
                try { List<Sim> r = ListOrig(); c[kSgnFixed]++; return r; }
                finally { sSgnGigs.SetValue(this, all); }
            }
            public List<Sim> ListOrig() { return null; } // receives PerformanceCareer.GetSteadyGigProprietors
        }

        // SteadyGigNullCheck (harness, docs/2757).
        //   force   forced repro, any world: a throw-away SingerCareer (no constructor run, no owner, never attached to a Sim)
        //           gets one steady gig whose venue is a lot of this world without a proprietor and whose proprietor id
        //           belongs to no Sim and no MiniSim; then EA's GetSteadyGigProprietors runs on it. One line
        //           "steadygignull force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG".
        //   result  one line "steadygignull result (switch on|off): would 28872=, fixed 28873=, errors 28874=" (also to
        //           ts3native.log for the queue's logRequire)
        public static object SteadyGigNullCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("steadygignull");
            string head = "steadygignull force (switch " + (on ? "on" : "off") + "): ";
            if (what == "result")
            {
                string line = "steadygignull result (switch " + (on ? "on" : "off") + "): would " + kSgnWould + "=" + c[kSgnWould] + ", fixed " + kSgnFixed + "="
                    + c[kSgnFixed] + ", errors " + kSgnErrors + "=" + c[kSgnErrors];
                DiagLine(line);
                return line;
            }
            if (what != "force") return "steadygignull <force|result>";
            bool rows = SgnThrows(false, false, false, false, false) && SgnThrows(true, false, true, true, true) && SgnThrows(true, true, false, false, false)
                && !SgnThrows(true, true, true, false, false) && !SgnThrows(true, true, false, true, false) && !SgnThrows(true, true, false, false, true);
            if (sSgnGigs == null) return head + "PerformanceCareer.mSteadyGigs not found; verdict: NOBUG";
            Lot venue = null;
            foreach (Lot l in LotManager.AllLots)
                if (l != null && l.mProprietor == null) { venue = l; break; }
            if (venue == null) return head + "no lot without a proprietor in this world; verdict: NOBUG";
            ulong id = 0x7353474E00000001UL;  // no Sim, no MiniSim
            while (SimDescription.Find(id) != null || MiniSimDescription.Find(id) != null) id++;
            SteadyGig gig = new SteadyGig();
            gig.Venue = venue;
            gig.ProprietorId = id;
            List<SteadyGig> gigs = new List<SteadyGig>();
            gigs.Add(gig);
            PerformanceCareer career = (PerformanceCareer)FormatterServices.GetUninitializedObject(typeof(SingerCareer));
            sSgnGigs.SetValue(career, gigs);
            int w0 = c[kSgnWould], f0 = c[kSgnFixed], e0 = c[kSgnErrors];
            string threw = "none";
            int count = -1;
            try { List<Sim> r = career.GetSteadyGigProprietors(); count = r == null ? -1 : r.Count; }
            catch (Exception e) { threw = e.GetType().Name; }
            int would = c[kSgnWould] - w0, fixd = c[kSgnFixed] - f0, err = c[kSgnErrors] - e0;
            bool kept = ReferenceEquals(sSgnGigs.GetValue(career), gigs) && gigs.Count == 1;
            string verdict = !rows || err > 0 || !kept ? "NOBUG" : would > 0 && fixd == 0 && threw == "NullReferenceException" ? "BROKEN"
                : fixd > 0 && would == 0 && threw == "none" && count == 0 ? "FIXED" : "NOBUG";
            return head + "rows=" + rows + ", one steady gig with no proprietor Sim, description or MiniSim: EA's GetSteadyGigProprietors threw=" + threw
                + ", listed=" + count + ", gig list kept=" + kept + ", would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
        }
    }
}
