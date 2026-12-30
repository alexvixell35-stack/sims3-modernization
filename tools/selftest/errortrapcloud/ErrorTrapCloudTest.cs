using System;
using System.Collections;
using System.Collections.Generic;
using C = Ts3Fixes.ErrorTrapCloudCore;

static class ErrorTrapCloudTest
{
    static int sBad;
    static void Chk(bool ok, string what) { if (!ok) { sBad++; Console.WriteLine("FAIL " + what); } }

    // the game's mscorlib: reading a missing key through IDictionary throws
    class GameDict : Hashtable
    {
        public override object this[object key]
        {
            get { if (!ContainsKey(key)) throw new KeyNotFoundException(); return base[key]; }
            set { base[key] = value; }
        }
    }

    static int Main()
    {
        Chk(C.Refuse(false, -1, false) == "not loaded", "mod missing: nothing guarded, named");
        Chk(C.Refuse(true, 101, true) == null && C.Refuse(true, -1, true) == null, "other version, same members: guarded");
        Chk(C.ListsOk(typeof(Dictionary<Type, List<string>>)), "type to list: taken");
        Chk(!C.ListsOk(typeof(Dictionary<string, List<string>>)) && !C.ListsOk(typeof(Dictionary<Type, string>)) && !C.ListsOk(typeof(Dictionary<Type, Dictionary<int, int>>)) && !C.ListsOk(typeof(ArrayList)), "other lists: refused");
        Chk(C.Refuse(true, 100, false) == "version 100 has other members", "known version, other members: nothing guarded");
        Chk(C.Refuse(true, 100, true) == null, "known version: guarded");

        Chk(C.Veto(false, true, true, true) == null, "clouding off: ErrorTrap as always");
        Chk(C.Veto(true, true, true, true) == "lot-out" && C.Veto(true, true, false, false) == "lot-out", "a lot is out: kept");
        Chk(C.Veto(true, false, false, true) == "lot-paged-in-since-load", "a lot paged in during the scan: kept");
        Chk(C.Veto(true, false, true, false) == "lot-out-at-load", "lots out at load: kept");
        Chk(C.Veto(true, false, false, false) == null, "all lots in all the time: no veto");

        Chk(!C.Keep(null, false, false), "no holder and all lots in: still deleted");
        Chk(C.Keep("lot-out", false, false), "live object while a lot is out: kept");
        Chk(!C.Keep("lot-out", true, false), "destroyed object: ErrorTrap's clean-up goes on");
        Chk(C.Keep("lot-out", true, true), "object our page-out destroyed: references stay");

        Chk(C.Summary(9, 2, 3, "lot-out") == "errortrapcloud: load scan done, kept=9 objects=4 sims=2 listeners=3 reason=lot-out", "summary splits what was kept");
        Chk(C.Summary(0, 0, 0, null).EndsWith(" kept=0 objects=0 sims=0 listeners=0 reason=none"), "summary with nothing kept");

        // a page-in read in the middle of a walk over the same list
        Dictionary<Type, List<string>> lists = new Dictionary<Type, List<string>>(), fresh = new Dictionary<Type, List<string>>();
        lists[typeof(int)] = new List<string>(new string[] { "a", "b" });
        fresh[typeof(int)] = new List<string>(new string[] { "c" });
        fresh[typeof(long)] = new List<string>(new string[] { "d" });
        List<string> walked = lists[typeof(int)];
        int seen = 0, added = 0; bool threw = false;
        try { foreach (string s in walked) { if (seen++ == 0) added = C.Merge(lists, fresh); } }
        catch (InvalidOperationException) { threw = true; }
        Chk(!threw && seen == 2, "a page-in does not break the walk");
        Chk(added == 2 && string.Join("", lists[typeof(int)].ToArray()) == "abc" && lists[typeof(long)][0] == "d", "the next question sees old and new holders");

        GameDict game = new GameDict();
        game[typeof(int)] = new List<string>(new string[] { "a" });
        try { added = C.Merge(game, fresh); } catch (KeyNotFoundException) { added = -1; }
        Chk(added == 2 && ((IList)game[typeof(int)]).Count == 2 && ((IList)game[typeof(long)]).Count == 1, "game dictionary: a type not in the lists yet gets its holders");

        if (sBad == 0) Console.WriteLine("errortrapcloud: ok");
        return sBad == 0 ? 0 : 1;
    }
}
