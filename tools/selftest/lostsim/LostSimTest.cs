using System;
using Ts3Fixes;
using C = Ts3Fixes.LostSimCore;
class T
{
    static int fails, checks, makes;
    static void Eq(object want, object got, string what) { checks++; if (!Equals(want, got)) { fails++; Console.WriteLine("FAIL " + what + ": want " + want + " got " + got); } }
    static int Step(bool has, bool gone, bool away, bool works, bool held = false) { return C.Step(has, gone, away, held, delegate { makes++; return works; }); }
    static ulong[] Ids(string s) { return Array.ConvertAll(s.Split(new char[] { ',' }, StringSplitOptions.RemoveEmptyEntries), delegate (string x) { return ulong.Parse(x); }); }
    static string AtRisk(bool storeReady, params ulong[] lost)
    {
        var r = new System.Collections.Generic.List<string>();
        foreach (ulong id in lost)
            if (ClearNpcCore.NeedsCopy(delegate (ulong i) { return i == 1 ? ClearNpcCore.kPlayer : ClearNpcCore.kNpc; }, id,
                delegate { return ClearNpcCore.History(storeReady, storeReady, id == 2, false); })) r.Add(id.ToString());
        return string.Join(",", r.ToArray());
    }
    static int Main()
    {
        Eq(C.kFailed, Step(false, false, false, false), "rebuild fails: entry stays");
        Eq(C.kBuilt, Step(false, false, false, true), "rebuild works");
        makes = 0;
        Eq(C.kDrop, Step(true, false, false, true), "Sim already has a body");
        Eq(C.kDrop, Step(false, true, false, true), "Sim died");
        Eq(C.kKept, Step(false, false, true, true), "away or not in this world: stays");
        Eq(C.kKept, Step(false, false, false, true, true), "home clouded or de-sim hold: stays");
        Eq(C.kDrop, Step(true, false, false, true, true), "held but already has a body");
        Eq(0, makes, "no make for body / died / away / held");
        Eq(true, C.Refuses(true, false, 1), "list not written, household Sim at risk: refused");
        Eq(false, C.Refuses(true, false, 0), "list not written, no household Sim: saves");
        Eq(false, C.Refuses(true, true, 1), "list written: saves");
        Eq(false, C.Refuses(false, false, 1), "travel save cannot be refused");
        Eq(true, C.RefuseText("Bob").Contains("Bob"), "refusal names the Sim");
        Eq(false, C.Ready(true, true, true, false), "travelling: not rebuilt");
        Eq(false, C.Ready(false, false, true, false), "not live");
        Eq(false, C.Ready(true, false, false, false), "no active household");
        Eq(false, C.Ready(true, false, true, true), "UdReinstate first");
        Eq(true, C.Ready(true, false, true, false), "ready");
        Eq("lostload 1 k", C.LoadLine(false, true, "k"), "town move keeps the list");
        Eq("lostload 1 k", C.LoadLine(true, false, "k"), "travel keeps the list");
        Eq("lostload 0 k", C.LoadLine(false, false, "k"), "normal load replaces it");
        Eq(true, (C.Notice("Bob", false, true) ?? "").Contains("Bob"), "write fails: told with the name");
        Eq(true, C.Notice("Bob", true, false) != null, "written but never readable: told");
        Eq(null, C.Notice("Bob", true, true), "written: quiet");
        Eq(null, C.Notice("", false, false), "nobody lost: quiet");
        Eq("2,3", string.Join(",", C.Bodiless(new ulong[] { 1, 2, 3 }, delegate (ulong id) { if (id == 3) throw new Exception(); return id == 1; }).ConvertAll(delegate (ulong i) { return i.ToString(); }).ToArray()), "half-done save: bodiless and unreadable noted, one with a body not");
        var w = new System.Collections.Generic.Dictionary<ulong, bool>();
        Eq(false, C.GoesOn(w, new ulong[] { 1 }), "not told yet: refused");
        w[1] = true;
        Eq(true, C.GoesOn(w, new ulong[] { 1 }), "told: saved");
        Eq(false, C.GoesOn(w, new ulong[] { 1, 2 }), "another Sim: warned again");
        Eq(false, C.GoesOn(w, new ulong[0]), "nobody lost");
        w[2] = true;
        C.Prune(w, new ulong[] { 2 });
        Eq(false, C.GoesOn(w, new ulong[] { 1 }), "had a body again: warned again");
        Eq(true, C.GoesOn(w, new ulong[] { 2 }), "still lost: stays told");
        Eq(true, C.WarnText("Bob").Contains("Bob") && C.WarnText("Bob").Contains("next save"), "warning names the Sim and the risk");
        C.Has none = delegate (ulong id) { return false; };
        Eq(true, C.NpcGoesOn(true, true, false, new ulong[] { 1 }, none), "no native, NPC only: written");
        Eq(false, C.NpcGoesOn(false, true, false, new ulong[] { 1 }, none), "native loaded: the repair path decides");
        Eq(false, C.NpcGoesOn(true, false, false, new ulong[] { 1 }, none), "travel save: not this path");
        Eq(false, C.NpcGoesOn(true, true, true, new ulong[] { 1 }, none), "a household Sim is lost too");
        Eq(false, C.NpcGoesOn(true, true, false, new ulong[0], none), "nobody lost");
        Eq(false, C.NpcGoesOn(true, true, false, new ulong[] { 1, 2 }, delegate (ulong id) { return id == 2; }), "one of them is household");
        Eq(false, C.NpcGoesOn(true, true, false, new ulong[] { 1 }, delegate (ulong id) { throw new Exception(); }), "unreadable scope counts as household");
        // LsRecord's at-risk list: household ids, plus each NPC the real household test keeps. Sim 1 household, 2 past household, 3 and 4 NPC
        Eq("2", AtRisk(true, 2), "past household only: at risk");
        var told = new System.Collections.Generic.Dictionary<ulong, bool>();
        Eq(false, C.GoesOn(told, Ids(AtRisk(true, 2))), "past household only: refused once");
        told[2] = true;
        Eq(true, C.GoesOn(told, Ids(AtRisk(true, 2))), "past household only: then written");
        told.Clear(); told[1] = true;
        Eq(true, C.GoesOn(told, Ids(AtRisk(true, 1, 3))), "household warned, new NPC, store ready: written");
        Eq(false, C.GoesOn(told, Ids(AtRisk(false, 1, 3))), "household warned, new NPC, store not ready: refused");
        told[3] = true;
        Eq(true, C.GoesOn(told, Ids(AtRisk(false, 1, 3))), "store not ready: once per Sim");
        Eq(false, C.GoesOn(told, Ids(AtRisk(false, 1, 3, 4))), "store not ready: the next new NPC is refused once too");
        Eq(false, C.NpcGoesOn(true, true, false, new ulong[] { 3 }, delegate (ulong id) { return AtRisk(false, id) != ""; }), "store not ready: NPC-only go-on cannot fire");
        // a throwing record: the text names all of the risk list, once each
        Eq("n1, n3", C.Names(new ulong[] { 1, 3, 1 }, delegate (ulong id) { return "n" + id; }), "every risk Sim named once");
        // our check throws on every save: one refusal per world load, told only after the warning
        SaveCheckFault f = new SaveCheckFault();
        Eq(true, f.Refuses(false), "first throw: refused");
        Eq(true, f.Refuses(false), "not told yet (travel, no dialog): still refused");
        f.Told();
        Eq(false, f.Refuses(false), "told: written");
        Eq(false, f.Refuses(false), "and the one after");
        Eq(true, f.Refuses(true), "a half done clear stays refused");
        f.Load();
        Eq(true, f.Refuses(false), "world load: warned again");
        // a throw in the household pass: its claims reach the list on a refused and on an allowed save, then nothing is kept
        int noted = 0;
        SaveCheckFault.Act note = delegate { noted++; };
        SaveCheckFault g = new SaveCheckFault();
        g.Begin(); Eq(true, g.Threw(false, true), "household pass throw: refused"); g.NoteHousehold(note);
        Eq(1, noted, "refused save: claims noted");
        Eq(C.kCheckWritten, g.WrittenNotice(), "a travel save on the first throw is not silent");
        g.Told(); g.Begin(); Eq(false, g.Threw(false, true), "warned: written"); g.NoteHousehold(note);
        Eq(2, noted, "allowed save: claims noted");
        Eq(null, g.WrittenNotice(), "warned before: no notice");
        g.Begin(); g.NoteHousehold(note);
        Eq(2, noted, "next save without a throw: nothing");
        g.Load(); g.Begin(); g.Threw(false, false); g.NoteHousehold(note);
        Eq(2, noted, "a throw outside the household pass has its own record");
        g.Begin(); g.Threw(true, false);
        Eq(null, g.WrittenNotice(), "half done clear: not our text");
        Eq(true, C.Lists(true, false), "switch on");
        Eq(false, C.Lists(false, false), "switch off with the native: no list");
        Eq(true, C.Lists(false, true), "switch off without the native: still warns once");
        Console.WriteLine("lostsim: " + checks + " checks, " + fails + " FAIL");
        return fails == 0 ? 0 : 1;
    }
}
