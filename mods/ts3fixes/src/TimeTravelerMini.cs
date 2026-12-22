using System;
using System.Reflection;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.TimeTravel;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // timetravelermini (tuning kTimeTravelerMini, ON by default, crash guard + EA intent; docs/2754).
    //
    // [verified, decompiled CauseEffectService, MiniSimDescription, TimePortal, TimeTravelerRole, TimeTraveler]
    // CauseEffectService.RequestTimeTravelerSimDesc resolves the stored time traveller id: SimDescription.Find, and when
    // that finds nothing, MiniSimDescription.Find(id).UnpackSimAndUpdateRel(false) with no null test. The id lives in
    // [PersistableStatic(true)] data, so it is the same in every world, but the Sim is first made in the home world as a
    // plain SimDescription (the portal's arrival scene, an opportunity). MiniSimDescription.AddMiniSims, run on departure,
    // only makes a MiniSim for a world Sim that already has one or has a relationship with a traveller. A traveller who
    // never met him arrives in the Future world with the id set, no description there and no MiniSim: the request throws
    // for every caller (the time traveller role fill, the service, the portal scene, the opportunity), so the role is
    // never filled. The same happens after anything removes his MiniSim.
    // Fix, two parts:
    //  1. Root: whenever the time traveller's description is in the loaded world (at world load, and after each request
    //     that returns it) and no MiniSim has his id, EA's own MiniSimDescription.AddMiniSim makes one, marked
    //     Instantiated as EA's request marks it. EA's two other creation paths already add one
    //     (Dispose(..., addMiniSim: true)).
    //  2. Guard: a request whose id resolves to no description and no MiniSim returns null (every caller that can get here
    //     tests for null) instead of throwing. No new time traveller is made: that would orphan the first one and change
    //     the stored id.
    // The time traveller is an NPC; nothing is teleported or faked. Part 1 adds the one MiniSim EA's travel code needs.
    // The hook goes in only when the switch is on at load.
    //
    // Counters: [47020] would (switch off: a request that cannot resolve, left to EA), [47021] fixed (such a request
    // answered null), [47022] errors, [47023] MiniSims added, [47024] MiniSim seen missing with the switch off.
    // Check: TimeTravelerMiniCheck (below).
    public static partial class Fixes
    {
        const int kTtmWould = 47020, kTtmFixed = 47021, kTtmErrors = 47022, kTtmAdded = 47023, kTtmWouldAdd = 47024;
        static readonly MethodInfo sTtmSetId = typeof(CauseEffectService).GetMethod("SetTimeTravelerSimID", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public, null, new Type[] { typeof(ulong) }, null);
        static bool sTtmHooked;

        static void ApplyTimeTravelerMini()
        {
            if (!ShortcutOn("timetravelermini")) return;
            Patch(typeof(CauseEffectService), "RequestTimeTravelerSimDesc", new Type[] { typeof(Household) }, typeof(TtmHook), "RequestHook", "RequestOrig");
            if (sTtmHooked) return;
            sTtmHooked = true;
            World.OnWorldLoadFinishedEventHandler += delegate { TtmWorldLoaded(); };
            TtmWorldLoaded();  // ApplyTuned at the first world load runs inside that event: this load's handlers are already taken
        }

        // Pure (also used by the check): does EA's request throw? An id is stored, and it names no description and no MiniSim.
        internal static bool TtmUnresolvable(bool idSet, bool description, bool miniSim)
        {
            return idSet && !description && !miniSim;
        }

        // Pure: does the time traveller need a MiniSim made here? His description is in this world and no MiniSim has his id.
        internal static bool TtmNeedsMini(bool idSet, bool description, bool miniSim)
        {
            return idSet && description && !miniSim;
        }

        // Part 1 for one description (null = look the stored id up in this world). Never throws.
        static void TtmEnsureMini(CauseEffectService s, SimDescription d)
        {
            int[] c = PatchCounters();
            try
            {
                if (s == null) return;
                ulong id = s.GetTimeTravelerSimID();
                if (id == 0) return;
                if (d == null) d = SimDescription.Find(id);
                if (d != null && d.SimDescriptionId != id) return;
                if (!TtmNeedsMini(true, d != null, MiniSimDescription.Find(id) != null)) return;
                if (!ShortcutOn("timetravelermini")) { c[kTtmWouldAdd]++; return; }
                MiniSimDescription.AddMiniSim(d);
                MiniSimDescription m = MiniSimDescription.Find(id);
                if (m != null) { m.Instantiated = true; c[kTtmAdded]++; }
            }
            catch (Exception) { c[kTtmErrors]++; }
        }

        static void TtmWorldLoaded()
        {
            try { if (GameUtils.IsInstalled(ProductVersion.EP11)) TtmEnsureMini(CauseEffectService.GetInstance(), null); }
            catch (Exception) { PatchCounters()[kTtmErrors]++; }
        }

        public class TtmHook
        {
            public SimDescription RequestHook(Household timeTravelerHousehold)
            {
                CauseEffectService s = (CauseEffectService)(object)this;
                int[] c = PatchCounters();
                bool answerNull = false;
                try
                {
                    ulong id = s.GetTimeTravelerSimID();
                    if (id != 0 && TtmUnresolvable(true, SimDescription.Find(id) != null, MiniSimDescription.Find(id) != null))
                    {
                        if (ShortcutOn("timetravelermini")) answerNull = true; else c[kTtmWould]++;
                    }
                }
                catch (Exception) { c[kTtmErrors]++; answerNull = false; }
                if (answerNull) { c[kTtmFixed]++; return null; }
                SimDescription r = RequestOrig(timeTravelerHousehold);
                TtmEnsureMini(s, r);
                return r;
            }
            public SimDescription RequestOrig(Household timeTravelerHousehold) { return null; } // receives CauseEffectService.RequestTimeTravelerSimDesc
        }

        // TimeTravelerMiniCheck (harness, docs/2754).
        //   force   forced repro, any world with Into the Future installed: the stored time traveller id is set to an id that
        //           names no description and no MiniSim (the state of a Future-world arrival without his MiniSim), EA's
        //           RequestTimeTravelerSimDesc(null) runs once, and the stored id is put back, all inside this one call.
        //           One line "timetravelermini force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG".
        //   result  one line "timetravelermini result (switch on|off): would 47020=, fixed 47021=, errors 47022=" (also to
        //           ts3native.log for the queue's logRequire)
        public static object TimeTravelerMiniCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("timetravelermini");
            string head = "timetravelermini force (switch " + (on ? "on" : "off") + "): ";
            if (what == "result")
            {
                string line = "timetravelermini result (switch " + (on ? "on" : "off") + "): would " + kTtmWould + "=" + c[kTtmWould] + ", fixed " + kTtmFixed + "="
                    + c[kTtmFixed] + ", errors " + kTtmErrors + "=" + c[kTtmErrors] + ", minis added " + kTtmAdded + "=" + c[kTtmAdded] + ", mini missing (off) "
                    + kTtmWouldAdd + "=" + c[kTtmWouldAdd];
                DiagLine(line);
                return line;
            }
            if (what != "force") return "timetravelermini <force|result>";
            bool rows = TtmUnresolvable(true, false, false) && !TtmUnresolvable(false, false, false) && !TtmUnresolvable(true, true, false)
                && !TtmUnresolvable(true, false, true) && TtmNeedsMini(true, true, false) && !TtmNeedsMini(true, true, true)
                && !TtmNeedsMini(true, false, false) && !TtmNeedsMini(false, true, false);
            if (!GameUtils.IsInstalled(ProductVersion.EP11)) return head + "Into the Future is not installed; verdict: NOBUG";
            CauseEffectService s = CauseEffectService.GetInstance();
            if (s == null || sTtmSetId == null) return head + "no CauseEffectService (or SetTimeTravelerSimID not found); verdict: NOBUG";
            ulong real = s.GetTimeTravelerSimID(), id = 0x7454544D00000001UL;  // no Sim, no MiniSim
            while (SimDescription.Find(id) != null || MiniSimDescription.Find(id) != null) id++;
            int w0 = c[kTtmWould], f0 = c[kTtmFixed], e0 = c[kTtmErrors];
            string threw = "none";
            bool gotNull = false;
            try
            {
                sTtmSetId.Invoke(s, new object[] { id });
                try { gotNull = s.RequestTimeTravelerSimDesc(null) == null; }
                catch (Exception e) { threw = e.GetType().Name; }
            }
            finally { sTtmSetId.Invoke(s, new object[] { real }); }
            int would = c[kTtmWould] - w0, fixd = c[kTtmFixed] - f0, err = c[kTtmErrors] - e0;
            bool back = s.GetTimeTravelerSimID() == real;
            string verdict = !rows || err > 0 || !back ? "NOBUG" : would > 0 && fixd == 0 && threw == "NullReferenceException" ? "BROKEN"
                : fixd > 0 && would == 0 && threw == "none" && gotNull ? "FIXED" : "NOBUG";
            return head + "rows=" + rows + ", stored id with no description and no MiniSim: EA's RequestTimeTravelerSimDesc threw=" + threw + ", returned null=" + gotNull
                + ", stored id put back=" + back + ", would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
        }
    }
}
