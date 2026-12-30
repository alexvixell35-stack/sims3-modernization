using System;
using System.Collections.Generic;

namespace Ts3Fixes
{
    // The rules of the fixed Household.Cleanup (docs/588 B10 §13), free of game types so they can be tested offline.
    // A household with Sims in it is never disposed (Rodney 2026-12-29): damage is repaired and the household kept.
    // Disposed are only empty normal households and, without World Adventures, the tourist one if it is empty too
    // (EA disposes that one with its Sims; here it stays in the save until World Adventures is back).
    // No Sim ever leaves a normal household; only special and tourist ones lose a Sim another household lists too.
    // mutant: ["handover accepts a refused move-in","if (!movedIn()) throw","if (false) throw"]
    // mutant: ["handover never undoes","catch (Exception) { undo(); throw; }","catch (Exception) { throw; }"]
    // mutant: ["repair lines uncapped","lines++ < kRepairLines","lines++ >= 0"]
    // mutant: ["beats ignores special","if (bSpecial != aSpecial) return aSpecial;",""]
    // mutant: ["beats ignores played","if (bPlayed != aPlayed) return bPlayed;",""]
    // mutant: ["beats ignores member count","if (bCount != aCount) return bCount > aCount;",""]
    // mutant: ["beats ignores the home pointer","return bHome && !aHome;","return false;"]
    // mutant: ["unreadable home lists nothing","(broken.ContainsKey(home) || town.Members(home).Contains(s))","town.Members(home).Contains(s)"]
    // mutant: ["early step removes no nulls","int n = town.Members(h).RemoveAll(delegate (S s) { return s == null; });","int n = 0;"]
    // mutant: ["run keeps null members","if (m.RemoveAll(delegate (S s) { return s == null; }) > 0)","if (false)"]
    // mutant: ["run keeps duplicate members","{ seen[m[i]] = true; continue; }","{ seen[m[i]] = true; continue; } continue;"]
    // mutant: ["missing link not made","town.MakeLink(h);",""]
    // mutant: ["special household given a link","|| town.Special(h) || town.HasLink(h)","|| town.HasLink(h)"]
    // mutant: ["unreadable household counts as empty for the link","bool sims = true;","bool sims = false;"]
    // mutant: ["tourist household can keep a shared Sim","if (broken.ContainsKey(h) || h == tourist) continue;","if (broken.ContainsKey(h)) continue;"]
    // mutant: ["normal household loses a shared Sim","if (h != tourist && !town.Special(h))","if (false)"]
    // mutant: ["no heir recorded","heir[h] = k;",""]
    // mutant: ["listing home overwritten when special gives up","if (!Lists(town, town.HomeOf(s), s, known, broken)) town.SetHome(s, k);","town.SetHome(s, k);"]
    // mutant: ["re-home moves a listed pointer","if (Lists(town, town.HomeOf(s), s, known, broken)) continue;",""]
    // mutant: ["re-home ignores played","|| !town.Played(o) ||","||"]
    // mutant: ["household with Sims disposed","if (town.Members(h).Count > 0) continue;",""]
    // mutant: ["tourist household with Sims disposed","if (town.Members(h).Count > 0) continue;","if (!drop && town.Members(h).Count > 0) continue;"]
    // mutant: ["empty special household disposed","if (!drop && town.Special(h)) continue;",""]
    // mutant: ["tourist household never dropped","bool drop = h == tourist;","bool drop = false;"]
    // mutant: ["drop not reported","if (drop) dropped = true;",""]
    // mutant: ["failed dispose logged as disposed","town.Dispose(h, k);","try { town.Dispose(h, k); } catch (Exception) { }"]
    internal interface IHhTown<H, S> where H : class where S : class
    {
        bool Special(H h);
        List<S> Members(H h);                   // the live member list
        bool HasLink(H h);                      // the ScriptObject proxy
        void MakeLink(H h);
        bool Played(H h);                       // active or recorded as played
        H HomeOf(S s);                          // the household the Sim points to
        void SetHome(S s, H h);
        void Dispose(H h, H heir);              // heir: took the Sims of a household emptied here, else null
        void Note(H h, string what);
        void Error(H h, Exception e);
    }

    internal delegate void HhStep();
    internal delegate bool HhTest();

    internal static class HhCleanupCore
    {
        const int kRepairLines = 40;            // per load; disposals are never capped

        // The lot changes owner; a failed or silently refused move-in puts the old owner back and throws.
        internal static void HandOver(HhStep moveOut, HhStep moveIn, HhTest movedIn, HhStep undo)
        {
            moveOut();
            try
            {
                moveIn();
                if (!movedIn()) throw new InvalidOperationException("move-in refused");
            }
            catch (Exception) { undo(); throw; }
        }

        static void Repair<H, S>(IHhTown<H, S> town, ref int lines, H h, string what) where H : class where S : class
        {
            if (lines++ < kRepairLines) town.Note(h, what);
        }

        // Which of two households keeps a Sim listed in both: normal, then played, then more members, then the one the
        // Sim points to, then the first. Returns true when b beats a. Only a special household gives the Sim up.
        internal static bool Beats(bool bPlayed, bool bSpecial, int bCount, bool bHome, bool aPlayed, bool aSpecial, int aCount, bool aHome)
        {
            if (bSpecial != aSpecial) return aSpecial;
            if (bPlayed != aPlayed) return bPlayed;
            if (bCount != aCount) return bCount > aCount;
            return bHome && !aHome;
        }

        // A home outside this town lists nothing; one that could not be read counts as listing, so its pointer stays.
        static bool Lists<H, S>(IHhTown<H, S> town, H home, S s, Dictionary<H, bool> known, Dictionary<H, bool> broken) where H : class where S : class
        {
            return home != null && known.ContainsKey(home) && (broken.ContainsKey(home) || town.Members(home).Contains(s));
        }

        // The null-entry step on its own, run before any mod's world-loaded handler walks the lists (docs/588 B10 §13).
        // Returns the entries removed.
        internal static int DropNulls<H, S>(List<H> all, IHhTown<H, S> town) where H : class where S : class
        {
            int removed = 0, lines = 0;
            foreach (H h in all)
            {
                if (h == null) continue;
                try
                {
                    int n = town.Members(h).RemoveAll(delegate (S s) { return s == null; });
                    if (n == 0) continue;
                    removed += n;
                    Repair(town, ref lines, h, "removed null member entries (" + n + ", at post-load)");
                }
                catch (Exception e) { town.Error(h, e); }
            }
            return removed;
        }

        // tourist: the household to drop (no World Adventures), else null. True when it was dropped.
        internal static bool Run<H, S>(List<H> all, H tourist, IHhTown<H, S> town) where H : class where S : class
        {
            List<H> hh = new List<H>();
            Dictionary<H, bool> broken = new Dictionary<H, bool>();   // threw once: never disposed
            Dictionary<H, int> size = new Dictionary<H, int>();
            Dictionary<S, H> keeper = new Dictionary<S, H>();
            Dictionary<H, H> heir = new Dictionary<H, H>();
            int lines = 0;
            bool dropped = false;
            foreach (H h in all)
            {
                if (h == null) continue;
                hh.Add(h);
                try
                {
                    List<S> m = town.Members(h);
                    if (m.RemoveAll(delegate (S s) { return s == null; }) > 0) Repair(town, ref lines, h, "removed null member entries");
                    Dictionary<S, bool> seen = new Dictionary<S, bool>();
                    for (int i = 0; i < m.Count; i++)
                    {
                        if (!seen.ContainsKey(m[i])) { seen[m[i]] = true; continue; }
                        m.RemoveAt(i--);
                        Repair(town, ref lines, h, "removed a duplicate member entry");
                    }
                    size[h] = m.Count;
                }
                catch (Exception e) { broken[h] = true; town.Error(h, e); }
            }
            // The missing link comes first: a later step that throws must not leave a household with Sims without it.
            foreach (H h in hh)
            {
                try
                {
                    if (h == tourist || town.Special(h) || town.HasLink(h)) continue;
                    bool sims = true;           // unreadable counts as having Sims
                    try { sims = town.Members(h).Count > 0; }
                    catch (Exception) { }
                    if (!sims) continue;
                    town.MakeLink(h);
                    Repair(town, ref lines, h, "made its missing link object again");
                }
                catch (Exception e) { broken[h] = true; town.Error(h, e); }
            }
            Dictionary<H, bool> known = new Dictionary<H, bool>();
            foreach (H h in hh) known[h] = true;
            // one household per Sim: who keeps each. The tourist household never does.
            foreach (H h in hh)
            {
                if (broken.ContainsKey(h) || h == tourist) continue;
                try
                {
                    foreach (S s in town.Members(h))
                    {
                        H a;
                        if (!keeper.TryGetValue(s, out a)) { keeper[s] = h; continue; }
                        H home = town.HomeOf(s);
                        if (Beats(town.Played(h), town.Special(h), size[h], home == h, town.Played(a), town.Special(a), size[a], home == a)) keeper[s] = h;
                    }
                }
                catch (Exception e) { broken[h] = true; town.Error(h, e); }
            }
            foreach (H h in hh)
            {
                if (broken.ContainsKey(h)) continue;
                try
                {
                    List<S> m = town.Members(h);
                    for (int i = 0; i < m.Count; i++)
                    {
                        S s = m[i];
                        H k;
                        if (!keeper.TryGetValue(s, out k) || k == h) continue;
                        if (h != tourist && !town.Special(h))
                        {
                            Repair(town, ref lines, h, "left a member listed here and in another household");
                            continue;
                        }
                        m.RemoveAt(i--);
                        heir[h] = k;
                        Repair(town, ref lines, h, "removed a member also listed in another household, which keeps it");
                        if (!Lists(town, town.HomeOf(s), s, known, broken)) town.SetHome(s, k);
                    }
                }
                catch (Exception e) { broken[h] = true; town.Error(h, e); }
            }
            // EA's re-home pass, only for a stray pointer (the home does not list the Sim): the first household recorded
            // as played that lists the Sim, else the first that lists it
            foreach (H h in hh)
            {
                if (broken.ContainsKey(h)) continue;
                try
                {
                    if (town.Special(h)) continue;
                    foreach (S s in town.Members(h))
                    {
                        if (Lists(town, town.HomeOf(s), s, known, broken)) continue;
                        H best = h;
                        foreach (H o in hh)
                        {
                            if (broken.ContainsKey(o) || town.Special(o) || !town.Played(o) || !town.Members(o).Contains(s)) continue;
                            best = o;
                            break;
                        }
                        town.SetHome(s, best);
                    }
                }
                catch (Exception e) { broken[h] = true; town.Error(h, e); }
            }
            foreach (H h in hh)
            {
                if (broken.ContainsKey(h)) continue;
                try
                {
                    bool drop = h == tourist;
                    if (!drop && town.Special(h)) continue;
                    if (town.Members(h).Count > 0) continue;   // the last guard: never dispose a household with Sims
                    H k;
                    heir.TryGetValue(h, out k);
                    town.Dispose(h, k);      // a throw is logged as "kept" only
                    town.Note(h, drop ? "disposed: tourist household without World Adventures" : "disposed: no members");
                    if (drop) dropped = true;
                }
                catch (Exception e) { town.Error(h, e); }
            }
            return dropped;
        }
    }
}
