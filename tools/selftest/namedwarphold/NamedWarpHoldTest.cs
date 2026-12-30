// Runs the shipped text of the named-warp hold (CloudedSpecial.cs, cut out by run.ts into NamedWarpGlue.cs) on a small fake world.
using System;
using System.Collections.Generic;
using System.Reflection;

public interface IUnderwaterCaveDestination { string Name { get; } }
public class GameObject { public Lot LotCurrent; }
public class DiveWell : GameObject { public string mLinkedDiveWellName, mDiveWellName; }
public class UnderwaterCave : GameObject, IUnderwaterCaveDestination { public string mLinkedDestinationName, N; public string Name { get { return N; } } }
public class Exit : GameObject, IUnderwaterCaveDestination { public string N; public string Name { get { if (N == "throw") throw new InvalidOperationException(); return N; } } }
public class Household { public static Household ActiveHousehold; }
public class Lot
{
    public ulong LotId; public bool IsWorldLot; public Household Household; public bool Out;
    public List<GameObject> Objs = new List<GameObject>();
    public T[] GetObjects<T>() where T : class { List<T> r = new List<T>(); if (!Out) foreach (GameObject g in Objs) if (g is T) r.Add(g as T); return r.ToArray(); }
}
public static class LotManager { public static List<Lot> AllLots = new List<Lot>(); }
namespace Sims3.Gameplay { public static class Queries { public static T[] GetObjects<T>() where T : class { List<T> r = new List<T>(); foreach (Lot l in LotManager.AllLots) r.AddRange(l.GetObjects<T>()); return r.ToArray(); } } }

public static partial class Fixes
{
    public class Check { public ulong Id; }
    static readonly List<Check> sCbChecks = new List<Check>();
    static readonly int[] sC = new int[10000];
    static readonly List<string> sLog = new List<string>();
    static bool sNarrow = true, sRecloudedOut;
    static int[] PatchCounters() { return sC; }
    static void DiagLine(string s) { sLog.Add(s); }
    static bool CbWarpNarrowOn() { return sNarrow; }
    static bool Gone(ulong id) { foreach (Lot l in LotManager.AllLots) if (l.LotId == id) return l.Out; return false; }
    static int CbIndex(ulong id) { return !sRecloudedOut && Gone(id) ? 0 : -1; }
    static bool RcIsOut(ulong id) { return sRecloudedOut && Gone(id); }

    static int sFails;
    static void Eq(object want, object got, string what) { if (!object.Equals(want, got)) { sFails++; Console.WriteLine("FAIL " + what + ": want " + (want ?? "null") + " got " + (got ?? "null")); } }
    static Lot L(ulong id, params GameObject[] o) { Lot l = new Lot(); l.LotId = id; foreach (GameObject g in o) { g.LotCurrent = l; l.Objs.Add(g); } LotManager.AllLots.Add(l); return l; }
    static void World() { LotManager.AllLots.Clear(); sCbChecks.Clear(); sLog.Clear(); Array.Clear(sC, 0, sC.Length); sNarrow = true; sRecloudedOut = false; Household.ActiveHousehold = new Household(); CbWarpWorldReset(); }
    static DiveWell Well(string name, string link) { DiveWell w = new DiveWell(); w.mDiveWellName = name; w.mLinkedDiveWellName = link; return w; }
    static UnderwaterCave Cave(string name, string link) { UnderwaterCave c = new UnderwaterCave(); c.N = name; c.mLinkedDestinationName = link; return c; }
    static Exit Way(string name) { Exit e = new Exit(); e.N = name; return e; }
    const string Named = "named warp", Unread = "named warp (links not read yet)";

    static int Main()
    {
        foreach (bool save in new bool[] { false, true })
        {
            string p = save ? "save list: " : "re-cloud: ";
            int own = save ? 9371 : 9370, other = save ? 9370 : 9371;

            World(); Lot t = L(1, Cave("grotto", null)); Lot s = L(2, Cave(null, "grotto")); Lot plain = L(3, new GameObject());
            Eq(Named, CbWarpRefusal(t, save), p + "named cave target, link loaded");
            Eq(null, CbWarpRefusal(s, save), p + "source without a name leaves");
            Eq(null, CbWarpRefusal(plain, save), p + "lot without warp objects leaves");
            Eq(1, sC[own], p + "counted once"); Eq(0, sC[other], p + "other path not counted"); Eq(0, sC[9372], p + "known link is not unknown");
            CbWarpRefusal(t, save); Eq(2, sC[own], p + "each refusal counted"); Eq(1, sLog.Count, p + "one log line"); Eq(true, sLog.Count > 0 && sLog[0].EndsWith("reason=" + Named), p + "reason logged");   // no line: a FAIL, not a crash

            World(); t = L(1, Way("exit")); L(2, Cave(null, "exit")); Eq(Named, CbWarpRefusal(t, save), p + "cave destination that is no cave");
            World(); t = L(1, Well("w", null)); L(2, Well(null, "w")); Eq(Named, CbWarpRefusal(t, save), p + "named well target");
            World(); t = L(1, Well("w", null)); L(2, Cave(null, "c")); Eq(null, CbWarpRefusal(t, save), p + "a cave link does not hold a well");
            World(); t = L(1, Cave("c", null)); L(2, Well(null, "w")); Eq(null, CbWarpRefusal(t, save), p + "a well link does not hold a cave");
            World(); t = L(1, Way("throw")); Eq(true, CbWarpRefusal(t, save) != null, p + "unreadable name holds"); Eq(1, sC[9372], p + "unreadable counts as unknown");

            // right after a save load: the source's lot is on the defer list, no mark ran, nothing is known
            World(); t = L(1, Cave("grotto", null)); s = L(2, Cave(null, "grotto")); s.Out = true;
            Eq(Unread, CbWarpRefusal(t, save), p + "after a save load: unknown links hold"); Eq(1, sC[9372], p + "unknown counted");
            Eq(true, CbWarpPageIn(2), p + "the next save pages the unread lot in"); Eq(1, sC[9373], p + "page-in counted");
            s.Out = false; Eq(Named, CbWarpRefusal(t, save), p + "resolved: the link is there");
            // same, the world has no link: the lot is let go
            World(); t = L(1, Well("w", null)); s = L(2, new GameObject()); s.Out = true; Lot s2 = L(3, new GameObject()); s2.Out = true;
            Eq(Unread, CbWarpRefusal(t, save), p + "no link seen yet, two lots unread"); s.Out = false;
            Eq(true, CbWarpPageIn(3), p + "second unread lot pages in too"); s2.Out = false;
            Eq(null, CbWarpRefusal(t, save), p + "resolved: no link, the lot is not kept for good");
            Eq(false, CbWarpPageIn(3), p + "nothing asked any more");
            // a lot still paging in is unread
            World(); t = L(1, Well("w", null)); L(2, new GameObject()); Check ck = new Check(); ck.Id = 2; sCbChecks.Add(ck);
            Eq(Unread, CbWarpRefusal(t, save), p + "page-in check in flight = unknown"); sCbChecks.Clear(); Eq(null, CbWarpRefusal(t, save), p + "check done");
            // household scope
            World(); t = L(1, Cave(null, null)); L(2, Cave(null, "x")); t.Household = Household.ActiveHousehold; Eq(Named, CbWarpRefusal(t, save), p + "household lot: unnamed holds too");
            World(); t = L(1, Cave(null, null)); L(2, Cave(null, "x")); t.Household = new Household(); Eq(null, CbWarpRefusal(t, save), p + "other household, unnamed: leaves"); Household.ActiveHousehold = null; Eq(Named, CbWarpRefusal(t, save), p + "unknown household holds");
            World(); t = L(1, Cave(null, null)); L(2, Cave(null, "x")); sNarrow = false; Eq(Named, CbWarpRefusal(t, save), p + "narrowing off: every warp object holds");
        }
        // a re-clouded source is remembered; the memory ends with the world
        World(); Lot a = L(1, Cave("grotto", null)), b = L(2, Cave(null, "grotto")), c = L(3, new GameObject());
        Eq(null, CbWarpRefusal(b, false), "source re-clouds"); b.Out = true; sRecloudedOut = true;
        Eq(Named, CbWarpRefusal(a, false), "link of a re-clouded lot still holds the target");
        b.Out = false; ((UnderwaterCave)b.Objs[0]).mLinkedDestinationName = null; Eq(null, CbWarpRefusal(a, false), "link removed: target free");
        Eq(null, CbWarpRefusal(b, false), "source without link re-clouds"); b.Out = true; Eq(null, CbWarpRefusal(a, false), "re-clouded lot read before: known to have no link");
        Eq(false, CbWarpPageIn(2), "a read lot is never paged in for its links");
        CbWarpWorldReset(); Eq(Unread, CbWarpRefusal(a, false), "a new load forgets what was read");
        Eq(true, CbWarpPageIn(2), "asked again"); CbWarpWorldReset(); Eq(false, CbWarpPageIn(2), "a new load asks nothing");
        World(); a = L(1, Cave("grotto", null)); b = L(2, Well(null, "w")); c = L(3, new GameObject());
        Eq(null, CbWarpRefusal(b, false), "well source re-clouds"); b.Out = true; Eq(null, CbWarpRefusal(a, false), "well link of a lot that is out does not hold a cave");
        c.Out = true; Eq(Unread, CbWarpRefusal(a, false), "one read, one unread lot out"); Eq(false, CbWarpPageIn(2), "the read one is carried"); Eq(true, CbWarpPageIn(3), "the unread one pages in");
        // first link found: the other unread lots may be carried
        World(); a = L(1, Cave("grotto", null)); b = L(2, Cave(null, "grotto")); c = L(3, new GameObject()); b.Out = c.Out = true;
        Eq(Unread, CbWarpRefusal(a, true), "two unread lots"); Eq(true, CbWarpPageIn(2), "first pages in"); b.Out = false; Eq(false, CbWarpPageIn(3), "link found: the rest is carried");
        Console.WriteLine(sFails == 0 ? "namedwarphold: cases OK" : "namedwarphold: " + sFails + " FAIL");
        return sFails == 0 ? 0 : 1;
    }
}
