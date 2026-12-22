using System;
using System.Collections.Generic;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Objects;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // ghostgravecache (tuning kGhostGraveCache, docs/5802, default ON): Urnstone.FindGhostsGrave(ulong) walks every urnstone in
    // the world (Queries.GetObjects<Urnstone>) on each call. Callers include the Eat Test of a ghost on Ambrosia (autonomy
    // scoring and pie menus), OccultGenie's wish list (once per friend), AgingManager, Sim.Destroy and SocialCallback.
    // Fix: the urn EA's own scan returned for an id is kept. A kept urn is served only after the same test EA's scan applies
    // (the urn still exists and its DeadSimsDescription has that id); anything else clears the map and EA's scan runs.
    // Misses are never kept (EA's scan answers them). The map is also cleared after EA's Urnstone.OnCreation, Dispose and
    // SetDeadSimDescription, so a new or reassigned urn is always found by EA's scan, in EA's order.
    // Counters (fixes-48440): [48440] lookups served from the map, [48441] would (switch off), [48442] map cleared,
    // [48443] errors.
    public static partial class Fixes
    {
        const int kGgHit = 48440, kGgWould = 48441, kGgClear = 48442, kGgErr = 48443;
        static readonly Dictionary<ulong, Urnstone> sGgMap = new Dictionary<ulong, Urnstone>();

        static void ApplyGhostGraveCache()
        {
            if (!ShortcutOn("ghostgravecache")) return;
            Patch(typeof(Urnstone), "FindGhostsGrave", new Type[] { typeof(ulong) }, typeof(GgFindHook), "FindHook", "FindOrig");
            Patch(typeof(Urnstone), "OnCreation", Type.EmptyTypes, typeof(GgLifeHook), "CreateHook", "CreateOrig");
            Patch(typeof(Urnstone), "Dispose", Type.EmptyTypes, typeof(GgLifeHook), "DisposeHook", "DisposeOrig");
            Patch(typeof(Urnstone), "SetDeadSimDescription", new Type[] { typeof(SimDescription) }, typeof(GgLifeHook), "SetHook", "SetOrig");
        }

        static void GgClear()
        {
            if (sGgMap.Count == 0) return;
            sGgMap.Clear();
            PatchCounters()[kGgClear]++;
        }

        // EA's own match: the urn exists (GetObjects would list it) and holds the dead Sim with that id.
        static bool GgStillMatches(Urnstone u, ulong id)
        {
            return u != null && !u.HasBeenDestroyed && u.DeadSimsDescription != null && u.DeadSimsDescription.SimDescriptionId == id;
        }

        public class GgFindHook
        {
            public static Urnstone FindHook(ulong simDescriptionID)
            {
                int[] c = PatchCounters();
                if (!ShortcutOn("ghostgravecache")) { c[kGgWould]++; return FindOrig(simDescriptionID); }
                try
                {
                    Urnstone u;
                    if (sGgMap.TryGetValue(simDescriptionID, out u))
                    {
                        if (GgStillMatches(u, simDescriptionID)) { c[kGgHit]++; return u; }
                        GgClear();
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kGgErr]++; sGgMap.Clear(); }
                Urnstone r = FindOrig(simDescriptionID);
                if (r != null) sGgMap[simDescriptionID] = r;
                return r;
            }
            public static Urnstone FindOrig(ulong simDescriptionID) { return null; } // receives Urnstone.FindGhostsGrave(ulong)'s original body
        }

        public class GgLifeHook
        {
            public void CreateHook() { CreateOrig(); GgClear(); }
            public void CreateOrig() { } // receives Urnstone.OnCreation's original body
            public void DisposeHook() { GgClear(); DisposeOrig(); }
            public void DisposeOrig() { } // receives Urnstone.Dispose's original body
            public void SetHook(SimDescription deadSimDescription) { SetOrig(deadSimDescription); GgClear(); }
            public void SetOrig(SimDescription deadSimDescription) { } // receives Urnstone.SetDeadSimDescription's original body
        }

        // GhostGraveCheck lookup: every urnstone's id is looked up through EA's FindGhostsGrave twice and compared with EA's own
        //   first-match rule over Queries.GetObjects<Urnstone>; line "ghostperf lookup (switch on|off): urns=<n> mismatches=<m>".
        // GhostGraveCheck invalidate: one urn's DeadSimsDescription is blanked the way GameStates does it (a direct field write,
        //   no hook sees it), looked up, and put back; line "ghostperf invalidate: blanked=<null|urn> restored=<same|other|null>".
        // GhostGraveCheck result: counters line (also to ts3native.log).
        public static string GhostGraveCheck(string what)
        {
            int[] c = PatchCounters();
            if (what == "lookup" || what == "invalidate")
            {
                Urnstone[] all = Sims3.Gameplay.Queries.GetObjects<Urnstone>();
                if (what == "lookup")
                {
                    int n = 0, bad = 0;
                    foreach (Urnstone u in all)
                    {
                        if (u == null || u.DeadSimsDescription == null) continue;
                        ulong id = u.DeadSimsDescription.SimDescriptionId;
                        Urnstone want = null;
                        foreach (Urnstone v in all) if (v != null && v.DeadSimsDescription != null && v.DeadSimsDescription.SimDescriptionId == id) { want = v; break; }
                        n++;
                        if (Urnstone.FindGhostsGrave(id) != want) bad++;
                        if (Urnstone.FindGhostsGrave(id) != want) bad++;
                    }
                    if (Urnstone.FindGhostsGrave(0xFFFFFFFFFFFFFFF1UL) != null) bad++;
                    return "ghostperf lookup (switch " + (ShortcutOn("ghostgravecache") ? "on" : "off") + "): urns=" + n + " mismatches=" + bad;
                }
                foreach (Urnstone u in all)
                {
                    if (u == null || u.DeadSimsDescription == null) continue;
                    SimDescription d = u.DeadSimsDescription;
                    ulong id = d.SimDescriptionId;
                    Urnstone.FindGhostsGrave(id);  // kept in the map when on
                    Urnstone blanked;
                    try { u.DeadSimsDescription = null; blanked = Urnstone.FindGhostsGrave(id); }
                    finally { u.DeadSimsDescription = d; }
                    Urnstone back = Urnstone.FindGhostsGrave(id);
                    return "ghostperf invalidate: blanked=" + (blanked == null ? "null" : "urn") + " restored=" + (back == u ? "same" : back == null ? "null" : "other");
                }
                return "ghostperf invalidate: no urnstone with a dead Sim (kill_sim first)";
            }
            if (what != "result") return "ghostperf <lookup|invalidate|result>";
            string line = "ghostperf result (switch " + ShortcutOn("ghostgravecache") + "): served 48440=" + c[kGgHit] + ", would 48441=" + c[kGgWould]
                + ", cleared 48442=" + c[kGgClear] + ", err 48443=" + c[kGgErr];
            DiagLine(line);
            return line;
        }
    }
}
