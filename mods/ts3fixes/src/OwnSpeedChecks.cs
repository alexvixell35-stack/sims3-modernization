using System;
using System.Collections.Generic;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Fixes
{
    // Harness check of OwnSpeed.cs (docs/12707). Nothing is set up or changed: every word only asks and measures.
    //   force     every lot of the town through the hooked method, as Lot.Simulate calls it, against EA's own rule
    //   later     what the game itself asked since force
    //   names / moodlets / bathroom / uselists   old way against new way in a loop, both orders (old new new old)
    public static partial class Fixes
    {
        // The switch cache's table with a name's identity as its hash: a trial, to be compared with SwitchCache.Hash in game.
        sealed class OspTable
        {
            sealed class Entry { public string Key; public int State; }
            readonly Entry[] mSlots;
            readonly int mMask;
            public OspTable(int size) { mSlots = new Entry[size]; mMask = size - 1; }

            public int Get(string name)
            {
                if (name == null) return -1;
                int i = System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(name) & mMask;
                for (int probe = 0; probe <= mMask; probe++)
                {
                    Entry e = mSlots[i];
                    if (e == null) return -1;
                    if ((object)e.Key == (object)name) return e.State;
                    i = (i + 1) & mMask;
                }
                return -1;
            }

            // The number of slots looked at (1 = its own slot was free); the callers stay below half full.
            public int Put(string name, int state)
            {
                int i = System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(name) & mMask, probes = 1;
                while (mSlots[i] != null) { i = (i + 1) & mMask; probes++; }
                Entry e = new Entry(); e.Key = name; e.State = state;
                mSlots[i] = e;
                return probes;
            }
        }

        static int sOspAsks0, sOspWould0, sOspWalks0, sOspDone0;

        static uint OspNs(uint us, long calls) { return (uint)(us * 1000L / Math.Max(1, calls)); }

        static string OspLots()
        {
            Household hh = Household.ActiveHousehold;
            List<Lot> lots = new List<Lot>();
            foreach (Lot l in LotManager.AllLots) if (l != null && (hh == null || l != hh.LotHome)) lots.Add(l);
            bool exact = ShortcutOn("detailprioexact"), other = ShortcutOn("detailprio"), on = ShortcutOn("detailpriotick");
            if (hh == null || lots.Count < 10 || !sDetailPrioReady || !exact || other)
                return "household " + (hh != null) + ", lots " + lots.Count + ", hook " + sDetailPrioReady + ", detailprioexact " + exact + ", detailprio " + other + "; verdict: SETUP";
            int[] c = PatchCounters();
            LotDetailPriority[] ea = new LotDetailPriority[lots.Count];
            for (int i = 0; i < ea.Length; i++) ea[i] = DpEaReference(lots[i]);
            int asks = c[2793], would = c[kOspWould], walks = c[kOspWalks], errors = c[kOspErrors], diff = 0;
            for (int i = 0; i < ea.Length; i++) if (DpHooked(lots[i]) != ea[i]) diff++;
            asks = c[2793] - asks;
            int looks = on ? c[kOspWalks] - walks : c[kOspWould] - would + 1;
            errors = c[kOspErrors] - errors;
            // the home lot never gets as far as the household in the game: here it is the lot with somebody on it
            List<SimDescription> humans = hh.SimDescriptions, pets = hh.PetSimDescriptions;
            int somebody = 0;
            List<Lot> all = new List<Lot>(lots);
            if (hh.LotHome != null) all.Add(hh.LotHome);
            foreach (Lot l in all)
            {
                int w = DpWalk(humans, pets, l);
                if (w == (int)LotDetailPriority.PlayerSim) somebody++;
                if (DpTick(hh, humans, pets, l) != w) diff++;
            }
            uint walkUs = 0, tickUs = 0;
            const int rounds = 10;
            for (int pass = 0; pass < 4; pass++)
            {
                bool old = pass == 0 || pass == 3;
                uint t0 = SrcNowUs();
                if (old) for (int r = 0; r < rounds; r++) for (int i = 0; i < lots.Count; i++) DpWalk(humans, pets, lots[i]);
                else for (int r = 0; r < rounds; r++) for (int i = 0; i < lots.Count; i++) DpTick(hh, humans, pets, lots[i]);
                uint us = unchecked(SrcNowUs() - t0);
                if (old) walkUs += us; else tickUs += us;
            }
            long n = 2L * rounds * lots.Count;
            sOspAsks0 = c[2793]; sOspWould0 = c[kOspWould]; sOspWalks0 = c[kOspWalks]; sOspDone0 = c[kOspDone];
            bool premise = asks == lots.Count && somebody > 0 && errors == 0;
            string verdict = !premise ? "SETUP" : diff > 0 ? "WRONG" : looks <= 2 ? "FIXED" : looks >= lots.Count - 2 ? "BROKEN" : "WRONG";
            return "household looked through " + (looks <= 2 ? "once for all lots" : "again for every lot") + ", wrong answers " + diff + "; verdict: " + verdict
                + "; lots " + lots.Count + ", asks " + asks + ", looks " + looks + ", errors " + errors + ", lots with a member " + somebody + ", members " + hh.AllSimDescriptions.Count
                + "; one lot " + OspNs(walkUs, n) + " ns by going through them, " + OspNs(tickUs, n) + " ns from the list";
        }

        static string OspLater()
        {
            int[] c = PatchCounters();
            int asks = c[2793] - sOspAsks0, would = c[kOspWould] - sOspWould0, walks = c[kOspWalks] - sOspWalks0, done = c[kOspDone] - sOspDone0;
            if (asks <= 0) return "no lot asked since force; verdict: SETUP";
            return "the game's own asks looked through the household again within a tick " + (would > 0 ? "True" : "False") + "; verdict: " + (would > 0 ? "BROKEN" : done > 0 && walks > 0 ? "FIXED" : "WRONG")
                + "; asks " + asks + ", again " + would + ", looks " + walks + ", from the list " + done + (walks > 0 ? ", asks per look " + ((done + walks) / (float)walks).ToString("0.0") : "");
        }

        static string OspNames()
        {
            string[] names = SwNames();
            const int rounds = 50;
            SwitchCache letters = new SwitchCache(0, 0);
            OspTable id = new OspTable(4096), big = new OspTable(16384);
            int n = Math.Min(names.Length, SwitchCache.Size / 2), idProbe = 0, bigProbe = 0, bad = 0;
            for (int i = 0; i < n; i++)
            {
                int state = ShortcutOnSlow(names[i]) ? 1 : 0;
                letters.Put(names[i], state);
                idProbe = Math.Max(idProbe, id.Put(names[i], state));
                bigProbe = Math.Max(bigProbe, big.Put(names[i], state));
            }
            for (int i = 0; i < n; i++) if (letters.Get(names[i]) != id.Get(names[i]) || id.Get(names[i]) != big.Get(names[i]) || id.Get(names[i]) < 0) bad++;
            uint a = 0, b = 0, d = 0;
            for (int pass = 0; pass < 6; pass++)
            {
                int k = pass < 3 ? pass : 5 - pass;  // letters, identity, bigger, bigger, identity, letters
                uint t0 = SrcNowUs();
                for (int r = 0; r < rounds; r++)
                    if (k == 0) for (int i = 0; i < n; i++) letters.Get(names[i]);
                    else if (k == 1) for (int i = 0; i < n; i++) id.Get(names[i]);
                    else for (int i = 0; i < n; i++) big.Get(names[i]);
                uint us = unchecked(SrcNowUs() - t0);
                if (k == 0) a += us; else if (k == 1) b += us; else d += us;
            }
            SwitchCache live = SwCurrent();
            long calls = 2L * rounds * n;
            return "same answers " + (n > 0 && bad == 0) + "; names " + n + " (in the live table " + (live == null ? -1 : live.Used) + " of at most " + SwitchCache.Size / 2 + "); by letters " + OspNs(a, calls) + " ns, longest way " + letters.MaxProbe()
                + "; by identity " + OspNs(b, calls) + " ns, " + idProbe + "; by identity in 16384 " + OspNs(d, calls) + " ns, " + bigProbe;
        }

        static string OspMoodlets()
        {
            const int rounds = 20000;
            bool same = ShortcutOn("permamemo") == SwOn(kSwPermaMemo) && ShortcutOn("bridgeguard") == SwOn(kSwBridgeGuard) && ShortcutOn("venueintensity") == SwOn(kSwVenueIntensity)
                && ShortcutOn("alarmzeroperiod") == SwOn(kSwAlarmZero) && ShortcutOn("alarmtime") == SwOn(kSwAlarmTime) && ShortcutOn("unseenhouseboatview") == SwOn(kSwHbView)
                && ShortcutOn("bathroomwait") == SwOn(kSwBathroomWait) && ShortcutOn("facilityplan") == SwOn(kSwFacPlan) && ShortcutOn("facilityplanhh") == SwOn(kSwFacPlanHh);
            uint name = 0, slot = 0;
            for (int pass = 0; pass < 4; pass++)
            {
                bool old = pass == 0 || pass == 3;
                uint t0 = SrcNowUs();
                if (old) for (int r = 0; r < rounds; r++) ShortcutOn("permamemo");
                else for (int r = 0; r < rounds; r++) SwOn(kSwPermaMemo);
                uint us = unchecked(SrcNowUs() - t0);
                if (old) name += us; else slot += us;
            }
            int[] c = PatchCounters();
            return "same answers " + same + "; the switch by name " + OspNs(name, 2L * rounds) + " ns, by slot " + OspNs(slot, 2L * rounds) + " ns; moodlets asked so far: kept answer " + c[1014] + ", worked out " + c[1015];
        }

        static string OspBathroom()
        {
            Household h = Household.ActiveHousehold;
            if (h == null || h.LotHome == null) return "no household with a home; verdict: SETUP";
            List<Sim> sims = h.AllActors;
            bool plan = ShortcutOn("facilityplan") && ShortcutOn("facilityplanhh"), same = sims.Count > 0;
            int need = 0;
            foreach (Sim s in sims)
            {
                if (s == null || s.HasBeenDestroyed || s.InteractionQueue == null || s.Motives == null) continue;
                bool old = BwSkip(s, h.LotHome) == null && !(s.Motives.GetMotiveValue(CommodityKind.Bladder) > kBwNeed && !(plan && FpBwSoon(s)));
                bool now = BwNeeds(s, plan) && BwSkip(s, h.LotHome) == null;
                if (old != now) same = false;
                if (now) need++;
            }
            const int rounds = 100;
            uint reasons = 0, bladder = 0;
            for (int pass = 0; pass < 4; pass++)
            {
                bool old = pass == 0 || pass == 3;
                uint t0 = SrcNowUs();
                for (int r = 0; r < rounds; r++)
                    for (int i = 0; i < sims.Count; i++)
                        if (old) BwSkip(sims[i], h.LotHome); else BwNeeds(sims[i], plan);
                uint us = unchecked(SrcNowUs() - t0);
                if (old) reasons += us; else bladder += us;
            }
            int[] c = PatchCounters();
            long n = 2L * rounds * sims.Count;
            return "same answers " + same + "; members " + sims.Count + ", may be sent now " + need + "; the reasons " + OspNs(reasons, n) + " ns, the bladder " + OspNs(bladder, n) + " ns per Sim; passes so far " + c[kOspBwPass]
                + ", ended at the bladder " + c[kOspBwQuick] + ", Sims asked for reasons " + c[kOspBwAsked];
        }

        // UseListGone with each list taken once and walked by index only when it holds somebody: a trial, compared with the live one.
        static int OspUseListGone(GameObject o)
        {
            int n = 0;
            List<Sim> l = o.ActorsUsingMe;
            if (l.Count != 0) for (int i = 0; i < l.Count; i++) if (SimGone(l[i])) n++;
            l = o.ReferenceList;
            if (l.Count != 0) for (int i = 0; i < l.Count; i++) if (SimGone(l[i])) n++;
            l = o.RoutingReferenceList;
            if (l != null) for (int i = 0; i < l.Count; i++) if (SimGone(l[i])) n++;
            return n;
        }

        static string OspUseLists()
        {
            GameObject[] all = Sims3.Gameplay.Queries.GetObjects<GameObject>();
            int use = 0, reference = 0, routing = 0, bad = 0, n = 0;
            foreach (GameObject o in all)
            {
                if (o == null || o.HasBeenDestroyed) continue;
                all[n++] = o;
                if (o.ActorsUsingMe.Count != 0) use++;
                if (o.ReferenceList.Count != 0) reference++;
                if (o.RoutingReferenceList != null && o.RoutingReferenceList.Count != 0) routing++;
                if (UseListGone(o) != OspUseListGone(o)) bad++;
            }
            uint each = 0, index = 0;
            for (int pass = 0; pass < 4; pass++)
            {
                bool old = pass == 0 || pass == 3;
                uint t0 = SrcNowUs();
                if (old) for (int i = 0; i < n; i++) UseListGone(all[i]);
                else for (int i = 0; i < n; i++) OspUseListGone(all[i]);
                uint us = unchecked(SrcNowUs() - t0);
                if (old) each += us; else index += us;
            }
            return "same answers " + (n > 0 && bad == 0) + "; objects " + n + ", with somebody in the use list " + use + ", reference list " + reference + ", routing list " + routing
                + "; as now " + OspNs(each, 2L * n) + " ns, empty lists skipped " + OspNs(index, 2L * n) + " ns per object";
        }

        public static object DetailPrioTickCheck(string what)
        {
            string line = "detailpriotick " + what + " (switch " + (ShortcutOn("detailpriotick") ? "on" : "off") + "): ";
            try
            {
                int[] c = PatchCounters();
                switch (what)
                {
                    case "result": return line + "would " + kOspWould + "=" + c[kOspWould] + ", done " + kOspDone + "=" + c[kOspDone] + ", errors " + kOspErrors + "=" + c[kOspErrors];
                    case "force": return line + OspLots();
                    case "later": return line + OspLater();
                    case "names": return line + OspNames();
                    case "moodlets": return line + OspMoodlets();
                    case "bathroom": return line + OspBathroom();
                    case "uselists": return line + OspUseLists();
                }
                return "detailpriotick <force|later|names|moodlets|bathroom|uselists|result>";
            }
            catch (ResetException) { throw; }
            catch (Exception e) { return line + "threw " + e.GetType().Name + ": " + e.Message + "; verdict: SETUP"; }
        }
    }
}
