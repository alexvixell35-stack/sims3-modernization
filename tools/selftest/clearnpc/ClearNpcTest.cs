using System;
using System.Collections.Generic;
using C = Ts3Fixes.ClearNpcCore;

static class ClearNpcTest
{
    static int sBad;
    static void Is(string what, object got, object want) { if (!Equals(got, want)) { sBad++; Console.WriteLine("FAIL " + what + ": got " + (got ?? "null") + ", want " + (want ?? "null")); } }
    static readonly C.ScopeFn Npc = i => C.kNpc, Player = i => C.kPlayer, Unknown = i => { throw new NullReferenceException(); };
    static readonly C.BlockFn Free = i => null;
    static readonly ulong[] One = { 7 }, None = { };
    static C Failed(int n) { C c = new C(); for (int a = 1; a <= n; a++) Save(c, a, One); return c; }
    // one save: all real tries of these ids fail
    static void Save(C c, int attempt, ulong[] lost) { Save(c, attempt, lost, C.kMakeFailed, C.kTries); }
    static void Save(C c, int attempt, ulong[] lost, int why, int tries)
    {
        Dictionary<ulong, int> w = new Dictionary<ulong, int>();
        c.Begin();
        foreach (ulong id in lost) { w[id] = why; for (int t = 0; t < tries; t++) c.Tried(id, why, true); }
        c.Note(attempt, lost, w);
        if (sTell) c.Tell();
    }
    // one household Sim kept incomplete: its items and car through the saves of ShortRepair, with the real StashBook and copy rules
    sealed class Bags : Ts3Fixes.IStashOps
    {
        public readonly List<object> Fam = new List<object>(), Body = new List<object>(), NewBody = new List<object>();
        public bool Gone(object o) { return false; }
        public object Entry(object inv, object o) { return ((List<object>)inv).Contains(o) ? o : null; }
        public bool Take(object inv, object o) { return ((List<object>)inv).Remove(o); }
        public bool Put(object inv, object o) { ((List<object>)inv).Add(o); return true; }
        public object Family(object who) { return Fam; }
        public object Spare() { return null; }
        public bool Valid(object who) { return true; }
        public void Lost(object who, object o, string why) { Is("item lost: " + why, true, false); }
    }
    static void Stale()
    {
        Is("short: what stayed is named", C.ShortText("ann", "ann: book, their car", true).Contains("Could not be set aside first: ann: book, their car. "), true);
        Is("short: nothing stayed, nothing said", C.ShortText("ann", "", true).Contains("set aside"), false);
        Is("short: never-saved town writes", C.ShortWrites(true, false, () => false), true);
        Is("short: old native writes", C.ShortWrites(true, true, () => true), true);
        Is("short: copy still to come refuses", C.ShortWrites(true, true, () => false), false);
        Is("short: travel save is not ours", C.ShortWrites(false, false, () => true), false);
        Is("short: unreadable refuses", C.ShortWrites(true, true, () => { throw new NullReferenceException(); }), false);
        Is("short: still there", C.ShortStale(() => false, false, () => true), false);
        Is("short: Sim left", C.ShortStale(() => true, false, () => true), true);
        Is("short: body gone or replaced", C.ShortStale(() => false, false, () => false), true);
        Is("short: we dropped it", C.ShortStale(() => false, true, () => false), false);
        Is("short: dropped, then Sim left", C.ShortStale(() => true, true, () => false), true);
        Is("short: a throwing read of a broken body holds nothing", C.Holds(() => { throw new NullReferenceException(); }, "posture", (s, x) => { }), false);
        int r = C.ShortRepair(() => false, () => true, () => true, () => false, () => { throw new NullReferenceException(); }, () => { }, () => true, (s, x) => { });
        Is("short: a throwing undo stays inside", r, C.kShKept);
        int keeps = 0;
        r = C.ShortRepair(() => false, () => true, () => false, () => { keeps++; return true; }, () => { }, () => { }, () => true, (s, x) => { });
        Is("short: a busy body is left alone", r == C.kShBusy && keeps == 0, true);
        Is("short: unreadable stays", C.ShortStale(() => { throw new NullReferenceException(); }, false, () => true), false);
    }
    static void ShortBody()
    {
        foreach (string mode in new string[] { "good", "stash fails", "keep throws", "no copy", "busy", "rebuild fails", "new body short" })
        {
            Bags b = new Bags(); b.Body.Add("book"); b.Body.Add("fish");
            Ts3Fixes.StashBook stash = new Ts3Fixes.StashBook();
            C c = new C();
            C.Carry carry = (op, lo, hi) => 1;
            bool body = true, complete = false, bodyCar = true, recCar = false, newCar = false;
            int refused = 0, saved = 0, dropped = 0;
            for (int save = 0; save < 3; save++)
            {
                int r = C.ShortRepair(() => body && complete, () => c.CopyThere("A", carry), () => mode != "busy", () =>
                    {
                        foreach (object o in new List<object>(b.Body))
                        {
                            if (mode != "good" && mode != "rebuild fails" && mode != "new body short" && (string)o == "fish") { if (mode == "keep throws") throw new NullReferenceException(); continue; }
                            b.Body.Remove(o); b.Fam.Add(o); stash.Note(7, "ann", b.Fam, o, b);
                        }
                        recCar |= bodyCar; bodyCar = false;
                        return b.Body.Count == 0;
                    },
                    () => { stash.Back(7, b.Body, b, null); bodyCar |= recCar; recCar = false; },
                    () => { dropped++; Is(mode + ": nothing on the dropped body", b.Body.Count == 0 && !bodyCar, true); body = false; },
                    () =>
                    {
                        if (mode == "rebuild fails") return false;
                        body = true; complete = mode != "new body short";
                        if (complete) { stash.Back(7, b.NewBody, b, null); newCar = recCar; recCar = false; }   // DsAccept
                        return true;
                    }, (step, x) => { });
                if (r == C.kShDone) saved++;
                else
                {
                    refused++;
                    if (r == C.kShWait && mode != "no copy") c.Copied("A", true, 1, 11);   // the refused save wrote the copy
                }
                if (saved > 0) break;
            }
            int items = b.Body.Count + b.NewBody.Count + b.Fam.Count, cars = (bodyCar ? 1 : 0) + (recCar ? 1 : 0) + (newCar ? 1 : 0);
            Is(mode + ": items once", items, 2); Is(mode + ": car once", cars, 1);
            Is(mode + ": saved", saved, mode == "good" ? 1 : 0); Is(mode + ": refused", refused, mode == "good" ? 1 : 3);
            if (mode == "good") { Is("items on the new body", b.NewBody.Count, 2); Is("car on the new body", newCar, true); Is("dropped once", dropped, 1); }
            if (mode == "stash fails" || mode == "keep throws") { Is(mode + ": body kept", body && dropped == 0, true); Is(mode + ": items back on it", b.Body.Count, 2); Is(mode + ": car back on it", bodyCar, true); }
            if (mode == "no copy" || mode == "busy") Is(mode + ": body untouched", dropped == 0 && b.Body.Count == 2 && bodyCar, true);
        }
    }

    static bool sTell = true;   // false = the dialog of that save did not announce the clear

    delegate bool Passes(string o, string j);
    static void Recreate(string what, bool on, bool copy, string outfit, string job, Passes passes, string want)
    {
        var rec = new System.Collections.Generic.Dictionary<string, string> { { "outfit", outfit }, { "job", job } };
        int builds = 0, undone = 0;
        var parts = new System.Collections.Generic.List<C.RePart>();
        foreach (string n in new string[] { "outfit", "job" })
        {
            string name = n, held = null;
            parts.Add(new C.RePart
            {
                Name = name,
                Read = delegate { if (rec[name] == "bad") throw new System.Exception(); return rec[name] != "nomatch"; },
                Aside = delegate { if (rec[name] == "nomatch") return false; held = rec[name]; rec[name] = "default"; return true; },
                Back = delegate { if (held != null) rec[name] = held; held = null; }
            });
        }
        var lost = new System.Collections.Generic.List<string>();
        int r = new C().Recreate(on, delegate { return copy; }, parts.ToArray(), delegate (C.RepairFn aside, C.RepairFn keep)
        {
            if (!aside()) { keep(); return false; }
            builds++;
            string nowOutfit = rec["outfit"], nowJob = rec["job"];
            bool kept = keep();
            return kept && passes(nowOutfit, nowJob);
        }, delegate { undone++; }, delegate { }, lost);
        Is(what, r + " outfit=" + rec["outfit"] + " job=" + rec["job"] + " lost=" + string.Join(",", lost.ToArray()) + " builds=" + builds + " undone=" + undone, want);
    }

    class ResetException : Exception { }
    static int Main()
    {
        // a destroyed save task: threw rethrows, and the undo still runs
        bool rtUndone = false, rtThrown = false;
        try { Ts3Fixes.ClearNpcCore.Repair(delegate { throw new ResetException(); }, delegate { rtUndone = true; }, delegate(string s, Exception x) { throw x; }); }
        catch (ResetException) { rtThrown = true; }
        // a reset from the rebuild or from a recreate build goes on up through Rethrowing, and the undo still runs
        C.ThrewFn re = C.Rethrowing(delegate(string s, Exception x) { });
        bool srThrown = false;
        try { C.ShortRepair(() => false, () => true, () => true, () => true, () => { }, () => { }, () => { throw new ResetException(); }, re); }
        catch (ResetException) { srThrown = true; }
        if (!srThrown) { Console.WriteLine("FAIL " + "short repair: a reset in the rebuild goes on up"); return 1; }
        bool skUndone = false, skThrown = false;
        try { C.ShortRepair(() => false, () => true, () => true, () => { throw new ResetException(); }, () => { skUndone = true; }, () => { }, () => true, re); }
        catch (ResetException) { skThrown = true; }
        if (!skThrown || !skUndone) { Console.WriteLine("FAIL short repair: a reset in keep goes on up after the undo"); return 1; }
        bool rcUndone = false, rcThrown = false;
        try { new C().Recreate(true, () => true, new C.RePart[] { new C.RePart { Name = "p", Read = () => false, Aside = () => true, Back = () => { } } }, delegate { throw new ResetException(); }, () => { rcUndone = true; }, re, new System.Collections.Generic.List<string>()); }
        catch (ResetException) { rcThrown = true; }
        if (!rcThrown || !rcUndone) { Console.WriteLine("FAIL " + "recreate: a reset goes on up after the undo"); return 1; }
        foreach (string at in new string[] { "kill", "finish" })
        {
            C cl = new C();
            bool thrown = false;
            try { cl.Clear(1, i => C.kNpc, i => null, i => { if (at == "kill") throw new ResetException(); }, i => true, i => { throw new ResetException(); }, i => true); }
            catch (ResetException) { thrown = true; }
            if (!thrown || (cl.Broken != null) != (at == "kill")) { Console.WriteLine("FAIL " + "clear: a reset in " + at + " goes on up, broken only for a half kill"); return 1; }
        }
        if (!rtThrown || !rtUndone) { Console.WriteLine("FAIL repair rethrow keeps undo"); return 1; }
        if (Ts3Fixes.ClearNpcCore.RecreatedText("A", false, false, false) != null || !Ts3Fixes.ClearNpcCore.RecreatedText("A", false, true, false).Contains("job was lost")
            || !Ts3Fixes.ClearNpcCore.RecreatedText("A", true, false, false).Contains("clothes changed")) { Console.WriteLine("FAIL recreated text"); return 1; }
        // the cap: 3 lost NPCs may be cleared, 4 refuse the save and none is
        foreach (ulong[] ids in new[] { new ulong[] { 1, 2, 3 }, new ulong[] { 1, 2, 3, 4 } })
        {
            C k = new C(); Save(k, 1, ids); Save(k, 2, ids); k.Copied("A", true, 1, 11);
            Is(ids.Length + " lost", k.Plan(true, true, "A", new string[ids.Length]), ids.Length == 3 ? C.kClear : C.kRefuse);
        }
        // passing error: a good read starts the count again
        C c = Failed(2); Save(c, 3, None); Save(c, 4, One); Is("passing error", c.Fails(7), 1);
        c = Failed(2); c.Good(7); Is("made again between two saves", c.Fails(7), 0);
        c = new C(); Save(c, 1, One); Save(c, 1, One); Is("written again in one attempt", c.Fails(7), 1);

        // permanent NPC failure
        c = Failed(3);
        Is("make failed", c.Blocked(7, C.kMakeFailed, Npc, Free), null);
        Is("fade stuck", c.Blocked(7, C.kFadeStuck, Npc, Free), "its body cannot be ended");
        // household and selected are one answer of the scope; unknown scope is a throw or its own reason
        Is("household, selected", c.Blocked(7, C.kMakeFailed, Player, Free), "household");
        Is("scope throws", c.Blocked(7, C.kReadThrew, Unknown, Free), "household");
        Is("scope unreadable", c.Blocked(7, C.kScopeUnreadable, Npc, Free), "scope unreadable");
        Is("pregnant", c.Blocked(7, C.kMakeFailed, Npc, i => "pregnant"), "pregnant");
        Is("check throws", c.Blocked(7, C.kMakeFailed, Npc, i => { throw new InvalidOperationException(); }), "check threw InvalidOperationException");

        // only failed real tries count, all of them, at both saves
        c = new C(); for (int t = 0; t < 9; t++) c.Tried(7, C.kMakeFailed, false);
        Is("lot out at every try", c.Blocked(7, C.kMakeFailed, Npc, Free), "only 0 real tries");
        c.Tried(7, C.kMakeFailed, true); c.Tried(7, C.kMakeFailed, true); Is("lot out at one try", c.Blocked(7, C.kMakeFailed, Npc, Free), "only 2 real tries");
        c.Tried(7, C.kMakeFailed, true); Is("lot in, then three tries", c.Blocked(7, C.kMakeFailed, Npc, Free), null);
        Is("lot out again since", c.Blocked(7, C.kMakeFailed, Npc, i => "home or last spot is out"), "home or last spot is out");
        c.Begin(); Is("tries of the save before", c.Blocked(7, C.kMakeFailed, Npc, Free), "only 0 real tries");
        c = Failed(1); Save(c, 2, One, C.kMakeFailed, 2); Is("second save short of a try", c.Fails(7), 0); Save(c, 3, One); Is("starts again", c.Fails(7), 1);
        // a giver, thief or father, or a scan that broke off, at the decision and right before the kill
        Is("not needed", C.Needed(true, false), null); Is("needed", C.Needed(true, true), "still needed");
        Is("scan broke off", C.Needed(false, false), "scan of the needed Sims incomplete"); Is("scan broke off, already found", C.Needed(false, true) != null, true);
        c = Failed(3); Is("needed: refused", c.Blocked(7, C.kMakeFailed, Npc, i => C.Needed(true, true)), "still needed");
        int kills = 0; Is("scan incomplete: not killed", c.Clear(7, Npc, i => C.Needed(false, false), i => kills++, i => false, i => { }, i => true) != null && kills == 0, true);
        // unreadable data: one throw is not enough
        c = new C(); Save(c, 1, One, C.kReadThrew, 1); Is("read threw once", c.Blocked(7, C.kReadThrew, Npc, Free), "only 1 real tries"); Is("read threw once: no count", c.Fails(7), 0);
        Save(c, 1, One, C.kReadThrew, 3); Is("read threw each time", c.Blocked(7, C.kReadThrew, Npc, Free), null); Is("read threw: first save copies", c.Plan(true, true, "A", new string[] { null }), C.kCopy);
        Save(c, 2, One, C.kReadThrew, 3); Is("read threw at both saves, no copy", c.Plan(true, true, "A", new string[] { null }), C.kCopy);
        c.Copied("A", true, 1, 11); Is("read threw at both saves, copy there", c.Plan(true, true, "A", new string[] { null }), C.kClear);
        c = new C(); Save(c, 1, One, C.kReadThrew, 3); c.Copied("A", true, 1, 11); Save(c, 2, One); Is("another failure at the second save", c.Plan(true, true, "A", new string[] { null }), C.kCopy);
        c = new C(); for (int t = 0; t < 3; t++) c.Tried(7, C.kMakeFailed, true); c.Tried(7, C.kReadThrew, true); Is("make tries are no read tries", c.Blocked(7, C.kReadThrew, Npc, Free), "only 1 real tries");

        // a failed make is real only when EA built: no leftover body, no other build of the Sim, home and spot in
        Is("real make", C.RealMake(false, false, null, false), true); Is("leftover body", C.RealMake(true, false, null, false), false);
        Is("another build runs", C.RealMake(false, true, null, false), false); Is("home out", C.RealMake(false, false, "home or last spot is out", false), false); Is("spot out", C.RealMake(false, false, null, true), false);

        // who EA would dispose with a homeless household (member: pet, teen or older, alive, lost)
        C.Member child = new C.Member(false, false, true, false), dog = new C.Member(true, true, true, false), lostDog = new C.Member(true, true, true, true);
        C.Member adult = new C.Member(false, true, true, false), lostAdult = new C.Member(false, true, true, true), dead = new C.Member(false, true, false, false);
        Func<C.Member[], bool> free = m => C.Abandons(true, false, m) == null;
        Is("lost adult, child, adult dog", free(new[] { child, dog }), false);
        Is("lost adult, lost adult dog: the adult", free(new[] { lostDog }), false); Is("lost adult, lost adult dog: the dog", free(new[] { lostAdult }), true);
        int pairKills = 0;   // the pair through the check of all, in both orders: no half clear
        foreach (ulong[] pair in new[] { new ulong[] { 1, 2 }, new ulong[] { 2, 1 } })
            Is("lost adult and dog: blocked", C.ClearAll(pair, Npc, i => C.Abandons(true, false, new[] { i == 1 ? lostDog : lostAdult }), i => { pairKills++; return true; }) != null, true);
        Is("lost adult and dog: none killed", pairKills, 0);
        Is("two lost adults, adult dog", free(new[] { lostAdult, dog }), false);
        Is("two lost adults: first", free(new[] { lostAdult }), true); Is("two lost adults: second", free(new C.Member[0]), true);
        Is("lost adult or child, dog alone", free(new[] { dog }), false); Is("two lost adults, child", free(new[] { lostAdult, child }), false);
        Is("an adult stays", free(new[] { child, dog, adult }), true); Is("only a dead adult stays with the child", free(new[] { dead, child }), false);
        int undone = 0; string steps = ""; C.ThrewFn handed = delegate (string step, System.Exception x) { steps += step + " "; };
        Is("repair made it", "" + C.Repair(delegate { return true; }, delegate { undone++; }, handed) + undone, "True0");
        Is("repair failed", "" + C.Repair(delegate { return false; }, delegate { undone++; }, handed) + undone, "False1");
        Is("repair threw", "" + C.Repair(delegate { throw new System.Exception(); }, delegate { undone++; }, handed) + undone, "False2"); Is("the throw is handed on", steps, "repair ");
        Is("undo threw", "" + C.Repair(delegate { return false; }, delegate { throw new System.Exception(); }, handed) + steps, "Falserepair undo ");
        Is("new town", "" + C.Complete(true, true, false, false), "True");
        Is("stamped save", "" + C.Complete(true, false, false, true), "True");
        Is("stale set", "" + C.Complete(true, false, false, false), "False");
        Is("no mark", "" + C.Complete(false, true, false, true), "False");
        Is("first visit to a travel world, old set", "" + C.Complete(true, true, true, false), "False");
        Is("travel world with the stamp", "" + C.Complete(true, true, true, true), "True");
        Is("stamp: this clock only", "" + C.Stamped(true, false), "True");
        Is("stamp: an older ts3native says yes to every clock", "" + C.Stamped(true, true), "False");
        Is("stamp: a no", "" + C.Stamped(false, false), "False");
        Is("never played", C.History(true, true, false, false), null);
        Is("no played set", C.History(false, true, false, false), "history unreadable");
        Is("set not from the start", C.History(true, false, false, false), "history unreadable");
        Is("played household", C.History(true, true, true, false), "played household");
        Is("a member was selectable", C.History(true, true, false, true), "played household");
        Is("has a home", C.Abandons(false, false, new[] { child }), null); Is("EA's strays", C.Abandons(true, true, new[] { dog }), null);

        // copy first
        c = Failed(3);
        string[] ok = { null }, mixed = { null, "household" };
        Is("no copy yet", c.Plan(true, true, "A", ok), C.kCopy);
        Is("copy failed", c.Copied("A", true, -1, 11), false); Is("after a failed copy", c.Plan(true, true, "A", ok), C.kCopy);
        Is("copy not reached", c.Copied("A", true, 0, 11), false);
        Is("not armed", c.Copied("A", false, 1, 11), false);
        Is("the game wrote", c.Copied("A", true, 1, 0), false);
        Is("copied", c.Copied("A", true, 1, 11), true); Is("clear", c.Plan(true, true, "A", ok), C.kClear);
        Is("other save name", c.Plan(true, true, "B", ok), C.kCopy);
        Is("one household Sim too", c.Plan(true, true, "A", mixed), C.kRefuse);
        Is("off", c.Plan(false, true, "A", ok), C.kRefuse); Is("trip", c.Plan(true, false, "A", ok), C.kRefuse); Is("no name", c.Plan(true, true, null, ok), C.kRefuse);
        c.Written(); Is("copy is old after a write", c.Plan(true, true, "A", ok), C.kCopy);
        Is("first save, no old file", c.Copied("A", true, 2, 11), false); c.Sure("A", true); Is("native finds no file, but the list had one", c.Copied("A", true, 2, 11), false);
        c.Sure("N", false); Is("missing for the first time", c.Copied("N", true, 2, 11), false); c.Sure("N", false); Is("missing at two saves", c.Copied("N", true, 2, 11), true); Is("no old save: clear", c.Plan(true, true, "N", ok), C.kClear);

        // refusal 1 copies, save 2 clears
        c = Failed(1); Is("first refusal copies", c.Plan(true, true, "A", ok), C.kCopy); c.Copied("A", true, 1, 11);
        Is("same save again", c.Plan(true, true, "A", ok), C.kCopy);
        Save(c, 2, new ulong[] { 7, 8 }); Is("a second Sim lost for the first time", c.Plan(true, true, "A", ok), C.kCopy);
        Save(c, 3, One); Is("next save clears", c.Plan(true, true, "A", ok), C.kClear);
        c = Failed(1); c.Copied("A", true, 1, 11); Save(c, 2, None); Save(c, 3, One); Is("read well in between", c.Plan(true, true, "A", ok), C.kCopy);
        c = Failed(2); Is("second save, no copy proven", c.Plan(true, true, "A", ok), C.kCopy);

        // the copy-only save: 12, EA, 13, in that order; anything but 2 never reaches EA
        bool done; List<string> seq = new List<string>();
        Func<int, int, C.Carry> nat = (arm, res) => (op, lo, hi) => { seq.Add(op + ":" + lo); return op == 12 ? arm : res; };
        C.Write refuse = () => { seq.Add("ea"); return 11u; }, wrote = () => 0u, bad = () => { throw new InvalidOperationException(); };
        c = Failed(3); Is("copy run", c.CopyRun("A", nat(2, 1), refuse, out done), 11u); Is("copy run done", done, true); Is("order", string.Join(",", seq.ToArray()), "12:2,ea,13:0"); Is("then clear", c.Plan(true, true, "A", ok), C.kClear); c.Written();
        foreach (int arm in new[] { -1, 0, 1 }) { seq.Clear(); Is("not 2", c.CopyRun("A", nat(arm, 1), refuse, out done), 11u); Is("not 2: EA not called", string.Join(",", seq.ToArray()), "12:2"); Is("not 2: no clear", done || c.Plan(true, true, "A", ok) == C.kClear, false); }
        seq.Clear(); Is("arm throws", c.CopyRun("A", (op, lo, hi) => { throw new MissingMethodException(); }, refuse, out done), 11u); Is("arm throws: EA not called", seq.Count, 0);
        foreach (int res in new[] { -1, 0 }) { c.CopyRun("A", nat(2, res), refuse, out done); Is("no copy " + res, done || c.Plan(true, true, "A", ok) == C.kClear, false); }
        Is("the game wrote anyway", c.CopyRun("A", nat(2, 1), wrote, out done), 0u); Is("written: no clear", done, false);
        seq.Clear(); bool threw = false; try { c.CopyRun("A", nat(2, 1), bad, out done); } catch (InvalidOperationException) { threw = true; }
        Is("EA throws: passed on", threw, true); Is("EA throws: request ended", seq[seq.Count - 1], "13:0"); Is("EA throws: no clear", c.Plan(true, true, "A", ok), C.kCopy);

        // an unchanged old save is copied once: no native call, no EA call, still refused
        c = Failed(3); c.CopyRun("A", nat(2, 1), refuse, out done); seq.Clear(); Is("reuse", c.CopyRun("A", nat(2, 1), refuse, out done), 11u); Is("reuse: done, only asked", done && string.Join(",", seq.ToArray()) == "17:0", true);
        c.Written(); c.CopyRun("A", nat(2, 1), refuse, out done); Is("written: copied again", string.Join(",", seq.ToArray()), "17:0,12:2,ea,13:0");

        // the player deleted or moved the copy (2): no reuse, no clear. An older native (-1) cannot say: copied again, or armed on the clearing write
        Func<int, int, C.Carry> kept = (there, arm) => (op, lo, hi) => { seq.Add(op + ":" + lo); return op == C.kKeptOp ? there : arm; };
        foreach (int there in new[] { 2, -1 }) { c = Failed(3); c.CopyRun("A", nat(2, 1), refuse, out done); seq.Clear(); c.CopyRun("A", kept(there, 2), refuse, out done); Is("copy " + there + ": made again", string.Join(",", seq.ToArray()).Contains("12:2,ea"), true); }
        c = Failed(3); c.CopyRun("A", nat(2, 1), refuse, out done);
        Is("copy there: clear", c.Recheck(C.kClear, kept(1, 0)), C.kClear); Is("a refusal stays", c.Recheck(C.kRefuse, kept(2, 0)), C.kRefuse);
        Is("copy gone: copy again", c.Recheck(C.kClear, kept(2, 1)), C.kCopy); Is("copy gone: not proven", c.CopyIs("A") || c.Plan(true, true, "A", ok) == C.kClear, false);
        c = Failed(3); c.CopyRun("A", nat(2, 1), refuse, out done); seq.Clear();
        Is("older native: clear", c.Recheck(C.kClear, kept(-1, 1)), C.kClear); Is("older native: strict copy armed", string.Join(",", seq.ToArray()), "17:0,12:1");
        Is("older native, arm failed", c.Recheck(C.kClear, kept(-1, 0)), C.kCopy); Is("throws", c.Recheck(C.kClear, (op, lo, hi) => { throw new MissingMethodException(); }), C.kCopy);
        c = Failed(1); c.Sure("N", false); c.Sure("N", false); c.Copied("N", true, 2, 11); Is("no old save: nothing to ask", c.Recheck(C.kClear, kept(2, 0)), C.kClear);

        // Save As over an old name: its file is deleted before our hook
        c = Failed(3); Is("old save there", c.Sure("A", true), true); Is("just deleted", c.Sure("A", false), false); Is("missing twice", c.Sure("A", false), true);
        Is("another name", c.Sure("B", false), false); c.Written(); Is("written between", c.Sure("B", false), false);
        c.CopyRun("A", nat(2, 1), refuse, out done); Is("deleted, but copied", c.Sure("A", false), true);

        // no copy made, no copy promised
        c = Failed(1); Is("lost now", c.Lost, 1); c.Copied("A", true, 1, 11); Is("has a copy", c.HasCopy, true); c.Sure("N", false); c.Sure("N", false); c.Copied("N", true, 2, 11); Is("no old save, no copy", c.HasCopy, false);
        Is("text: name", C.AskText(1, "Ann Lee", true).Contains("one neighborhood Sim (Ann Lee)"), true); Is("text: name unreadable", C.AskText(2, "Ann Lee, ?", true).Contains("Ann"), false);
        Is("text: copy", C.AskText(1, "", true).Contains("backup copy"), true); Is("text: no copy", C.AskText(1, "", false).Contains("backup"), false);

        Is("text: over the cap", C.OverText(4, "Ann, Bo, Cy, Di").StartsWith("4 neighborhood Sims (Ann, Bo, Cy, Di) could") && C.OverText(4, "Ann").Contains("load your previous save") && !C.OverText(4, "Ann").Contains("save again"), true);
        Is("text: over the cap, name unreadable", C.OverText(4, "Ann, ?").Contains("Ann"), false);

        // the number is the number of the names, also when none of them used up its tries
        ulong[] four = { 1, 2, 3, 4 };
        C o = new C(); Save(o, 1, four, C.kMakeFailed, 1);
        string[] fourTries = { "only 1 real tries", "only 1 real tries", "only 1 real tries", "only 1 real tries" };
        Is("four, a passing reason: not over the cap", o.Over, false); Is("four, a passing reason: refused", o.Plan(true, true, "A", fourTries), C.kRefuse);
        Is("four that can never be cleared: a way out", o.RefuseText(o.Over, 4, "Ann, Bo, Cy, Di", false, true), C.StayText("Ann, Bo, Cy, Di", true));
        Save(o, 2, four, C.kFadeStuck, 0); Is("four stuck bodies: not over the cap, refused", o.Over || o.Plan(true, true, "A", new string[4]) != C.kRefuse, false);
        Save(o, 3, new ulong[] { 1, 2, 3 }); Is("three used up their tries: not over the cap", o.Over, false);
        Save(o, 4, four); Is("four used up their tries: over the cap", o.Over, true); Is("four used up their tries: refused", o.Plan(true, true, "A", new string[4]), C.kRefuse);
        Is("four used up their tries: the text", o.RefuseText(o.Over, 4, "Ann, Bo, Cy, Di", false, true), C.OverText(4, "Ann, Bo, Cy, Di"));
        Is("text: as many as are named", o.RefuseText(true, 4, "Ann, Bo, Cy, Di", false, true), C.OverText(4, "Ann, Bo, Cy, Di"));

        // copied but no dialog: the words promise no removal, and the next save still does not clear
        sTell = false; o = new C(); Save(o, 1, One); o.Copied("A", true, 1, 11);
        Is("text: dialog", o.RefuseText(o.Over, 1, "Ann", true, true), C.AskText(1, "Ann", true));
        Is("text: notice promises no removal", o.RefuseText(o.Over, 1, "Ann", false, true), C.StayText("Ann", true));
        Save(o, 2, One); Is("only a notice: not cleared", o.Plan(true, true, "A", new string[] { null }), C.kCopy); sTell = true;

        Is("text: switch off, as it was", C.StayText("Ann", false), "These Sims could not be put back in the world: Ann. Saving now would lose them, so your last save was left as it is. Play on for a moment and save again.");
        Is("text: a way out", C.StayText("Ann", true), C.StayText("Ann", false) + " If this keeps happening, quit without saving and load your previous save.");

        Is("text: written anyway", C.WroteText("Ann Lee").Contains("without Ann Lee,") && C.WroteText("Ann Lee").Contains("load your previous save"), true);
        Is("text: written anyway, name unreadable", C.WroteText("Ann, ?").Contains("without one or more Sims,"), true);

        // the clear
        List<string> did = new List<string>();
        C.Step kill = i => did.Add("kill"), finish = i => did.Add("finish"), boom = i => { did.Add("kill"); throw new NullReferenceException(); };
        Is("changed to household", c.Clear(7, Player, Free, kill, i => false, finish, i => true), "household");
        Is("scope throws now", c.Clear(7, Unknown, Free, kill, i => false, finish, i => true), "household");
        Is("pregnant now", c.Clear(7, Npc, i => "pregnant", kill, i => false, finish, i => true), "pregnant");
        // the scope changes between the decision (Blocked) and the call: household or selected is the same answer
        int scope = C.kNpc; C.ScopeFn now = i => scope;
        Is("decision", c.Blocked(7, C.kMakeFailed, now, Free), null); scope = C.kPlayer; Is("household since the decision", c.Clear(7, now, Free, kill, i => false, finish, i => true), "household");
        Is("kill not found", c.Clear(7, Npc, Free, null, i => false, finish, i => true), "kill not found");
        Is("nothing touched", did.Count, 0); Is("not broken", c.Broken, null);
        Is("cleared", c.Clear(7, Npc, Free, kill, i => false, finish, i => true), null); Is("kill only", string.Join(",", did.ToArray()), "kill"); Is("count gone", c.Fails(7), 0);
        did.Clear(); Is("early return", c.Clear(7, Npc, Free, kill, i => true, finish, i => true), null); Is("finished", string.Join(",", did.ToArray()), "kill,finish");

        // several: all are checked before the first kill
        ulong[] two = { 7, 8 }; List<ulong> gone = new List<ulong>(); C.Check one = i => { gone.Add(i); return true; };
        Is("second blocked", C.ClearAll(two, Npc, i => i == 8 ? "home or last spot is out" : null, one), "home or last spot is out"); Is("second household", C.ClearAll(two, i => i == 8 ? C.kPlayer : C.kNpc, Free, one), "household");
        Is("second check throws", C.ClearAll(two, Npc, i => { if (i == 8) throw new NullReferenceException(); return null; }, one), "check threw NullReferenceException"); Is("first not killed", gone.Count, 0);
        Is("both free", C.ClearAll(two, Npc, Free, one), null); Is("both killed", gone.Count, 2);
        gone.Clear(); Is("first kill fails", C.ClearAll(two, Npc, Free, i => { gone.Add(i); return false; }), "stopped"); Is("no second kill", gone.Count, 1);

        c = Failed(3); c.Copied("A", true, 1, 11);
        Is("throw midway", c.Clear(7, Npc, Free, boom, i => false, finish, i => true), "kill threw NullReferenceException");
        Is("later saves refused", c.Plan(true, true, "A", ok), C.kRefuse);
        did.Clear(); c.Clear(8, Npc, Free, kill, i => false, finish, i => true); Is("no second clear", did.Count, 0);
        c.Reset(true); Is("a trip keeps it", c.Broken != null, true); c.Reset(false); Is("a load ends it", c.Broken, null);
        c = Failed(3); Is("still there", c.Clear(7, Npc, Free, kill, i => false, finish, i => false), "still there after the clear"); Is("still there = broken", c.Broken != null, true);
        c = Failed(3); Is("finish throws", c.Clear(7, Npc, Free, kill, i => true, boom, i => true), "finish threw NullReferenceException");
        c = Failed(3); c.Copied("A", true, 1, 11); c.Reset(false); Is("world reset: count", c.Fails(7), 0); Is("world reset: copy", c.Plan(true, true, "A", ok), C.kCopy);

        // the copy of the save before was made for a household Sim: its dialog never said that the NPC goes
        sTell = false; c = new C(); Save(c, 1, One); Is("household Sim lost too", c.Plan(true, true, "A", mixed), C.kRefuse); c.Copied("A", true, 1, 11);
        Save(c, 2, One); Is("NPC never announced: not cleared", c.Plan(true, true, "A", ok), C.kCopy);
        c.Copied("A", true, 1, 11); c.Tell(); Save(c, 3, One); Is("announced: cleared", c.Plan(true, true, "A", ok), C.kClear);
        Save(c, 4, None); Save(c, 5, One); Save(c, 6, One); Is("read well in between: announced again", c.Plan(true, true, "A", ok), C.kCopy);
        c.Tell(); c.Reset(false); c.Copied("A", true, 1, 11); Save(c, 1, One); Save(c, 2, One); Is("another game: announced again", c.Plan(true, true, "A", ok), C.kCopy);
        sTell = true;

        Stale(); ShortBody();

        // part C: who waits for a copy, and what counts as one
        Is("never played NPC: no copy", C.NeedsCopy(Npc, 7, () => null), false);
        Is("household: copy", C.NeedsCopy(Player, 7, () => null), true);
        Is("played NPC: copy", C.NeedsCopy(Npc, 7, () => "played"), true);
        Is("scope throws: copy", C.NeedsCopy(Unknown, 7, () => null), true);
        Is("past throws: copy", C.NeedsCopy(Npc, 7, () => { throw new NullReferenceException(); }), true);
        List<string> bodyLog = new List<string>(); C.ThrewFn log = (step, x) => bodyLog.Add(step);
        Is("no body", C.NoBody(() => false, log), true); Is("working body", C.NoBody(() => true, log), false);
        Is("unreadable body: left alone", C.NoBody(() => { throw new NullReferenceException(); }, log), false); Is("and logged", string.Join(",", bodyLog.ToArray()), "body check");
        C.Carry copyOk = (op, lo, hi) => 1;
        c = new C(); c.Copied("A", true, 1, 11);
        Is("copy there", c.CopyThere("A", copyOk), true); Is("copy of another save", c.CopyThere("B", copyOk), false); Is("no save name", c.CopyThere(null, copyOk), false);
        Is("copy gone", c.CopyThere("A", (op, lo, hi) => 2), false); Is("native cannot say", c.CopyThere("A", (op, lo, hi) => 0), false);
        Is("cannot confirm", c.CannotConfirm("A", (op, lo, hi) => 0), true); Is("copy there, confirmable", c.CannotConfirm("A", copyOk), false);
        Is("copy gone, confirmable", c.CannotConfirm("A", (op, lo, hi) => 2), false); Is("no copy to confirm", c.CannotConfirm("B", (op, lo, hi) => 0), false);
        Is("carry throws", c.CopyThere("A", (op, lo, hi) => { throw new NullReferenceException(); }), false);
        c.Written(); Is("written since", c.CopyThere("A", copyOk), false);
        c = new C(); c.Copied("A", true, 2, 11); Is("no old save", c.CopyThere("A", copyOk), false);
        // proven "no old save" (missing twice): the copy-only save is kept for the clear, but it is not a copy
        c = new C(); c.Sure("A", false); c.Sure("A", false); c.Copied("A", true, 2, 11); Is("no old save, proven: kept", c.CopyIs("A"), true); Is("no old save, proven: not a copy", c.CopyThere("A", copyOk), false);
        string both = C.RepairText("Ann", true, true, true), other = C.RepairText("Ann", true, false, true), none = C.RepairText("Ann", false, true, true);
        Is("copied, only these: save again", both.Contains("Save again"), true);
        Is("copied, others lost: no promise", other.Contains("Save again:"), false);
        Is("not copied: no copy sentence, no promise", none.Contains("was made first") || none.Contains("Save again"), false);
        Is("intact", none.Contains("is intact"), true);
        Is("not known intact", C.RepairText("Ann", false, true, false).Contains("is intact"), false);

        // refuse once, then go on with a safety copy (Rodney 2026-12-23)
        c = new C();
        ulong[] w1 = { 7 }, w2 = { 7, 8 }, w0 = { };
        Is("first: refused", c.AllWarned(w1), false); Is("nobody lost: nothing to go on with", c.AllWarned(w0), false);
        c.Warn(w1); Is("second: goes on", c.AllWarned(w1), true); Is("a newly broken one warns again", c.AllWarned(w2), false);
        c.Keep(w1); Is("still lost: stays warned", c.AllWarned(w1), true);
        c.Keep(w0); Is("repaired: forgotten", c.AllWarned(w1), false);
        c.Warn(w1); c.Reset(true); Is("travel forgets", c.AllWarned(w1), false);
        c.Warn(w1); c.Reset(false); Is("quit or load forgets", c.AllWarned(w1), false);
        List<string> calls = new List<string>(); int got;
        C.Write put = () => { calls.Add("write"); return 0; };
        Func<int, int, int, C.Carry> fake = (there, arm, k) => (op, lo, hi) => { calls.Add(op + ":" + lo); return op == 17 ? there : op == 12 ? arm : k; };
        c = new C(); c.Copied("A", true, 1, 11);
        c = new C(); c.Copied("A", true, 1, 11);
        Is("copy still there: written", c.GoRun(w1, "A", fake(1, 0, 0), put, out got), 0u); Is("its res", got, 1); Is("no second copy", string.Join(",", calls.ToArray()), "17:0,write");
        c = new C(); c.Copied("A", true, 1, 11); calls.Clear(); c.Written();
        Is("written since: copied on this write", c.GoRun(w1, "A", fake(1, 1, 1), put, out got), 0u); Is("res", got, 1); Is("strict arm", string.Join(",", calls.ToArray()), "12:1,write,13:0");
        c = new C(); c.Copied("A", true, 1, 11);
        calls.Clear(); Is("not armed: EA not called", c.GoRun(w1, "A", fake(2, 0, 0), put, out got), C.kRefused); Is("got no copy", got, -1); Is("no write", calls.Contains("write"), false);
        c = new C(); c.Copied("A", true, 1, 11);
        Is("copy failed natively", c.GoRun(w1, "A", fake(2, 1, -1), () => 5, out got), 5u); Is("got failed", got, -1);
        c = new C(); c.Copied("A", true, 1, 11);
        c.GoRun(w1, "A", fake(2, 1, 2), put, out got); Is("no old save", got, 2);
        c = new C(); c.Copied("A", true, 1, 11);
        c.GoRun(w1, "A", fake(2, 1, 0), () => 3, out got); Is("EA failed, copy failed or not reached", got, -1);
        c = new C(); c.Copied("A", true, 1, 11);
        c.GoRun(w1, "A", fake(2, 1, 0), put, out got); Is("written, copy unknown", got, 0);
        calls.Clear(); c = new C(); c.Copied("A", true, 1, 11); c.GoRun(w1, "A", fake(2, 1, 1), put, out got); Is("deleted copy: made again", calls.Contains("12:1"), true);
        // one copy per lost Sim: three saves, one copy
        c = new C(); calls.Clear(); c.Copied("A", true, 1, 11); c.Warn(w1); Is("warned, not yet covered", c.AllCovered(w1), false);
        c.GoRun(w1, "A", fake(1, 1, 1), put, out got); c.Written(); Is("covered after the write", c.AllCovered(w1), true);
        c.Warn(w1); Is("warned again stays covered", c.AllCovered(w1), true);
        calls.Clear(); Is("third save", c.GoRun(w1, "A", fake(2, 0, 0), put, out got), 0u); Is("no new copy", string.Join(",", calls.ToArray()), "write"); Is("covered res", got, 3);
        Is("nobody lost is not covered", c.AllCovered(w0), false);
        Is("covered, copy there", c.CoveredStill(7, (op, lo, hi) => 1), true);
        Is("covered, native cannot say", c.CoveredStill(7, (op, lo, hi) => 0), false);
        c.GoRun(w1, "A", fake(2, 1, 1), put, out got); c.Warn(w1); c.GoRun(w1, "A", fake(1, 1, 1), put, out got);
        Is("covered, copy deleted", c.CoveredStill(7, (op, lo, hi) => 2), false); Is("no longer warned: refused first", c.AllWarned(w1), false);
        c.Warn(w1); c.GoRun(w1, "A", fake(1, 1, 1), put, out got); c.Written();
        Is("second lost Sim: refused", c.AllWarned(w2), false); c.Warn(w2); calls.Clear(); c.GoRun(w2, "A", fake(2, 1, 1), put, out got); Is("and copied", string.Join(",", calls.ToArray()), "12:1,write,13:0");
        // a failed copy covers nobody: the next save tries the copy again
        c = new C(); c.Warn(w1); c.GoRun(w1, "A", fake(2, 1, -1), () => 5, out got); Is("failed: not covered", c.AllCovered(w1), false);
        calls.Clear(); c.GoRun(w1, "A", fake(2, 1, 1), put, out got); Is("retried", calls.Contains("12:1"), true);
        c.Keep(w0); Is("repaired: cover forgotten", c.Covered(7), false);
        string once = C.OnceText("Ann", true, true, true), fail = C.OnceText("Ann", false, false, true);
        Is("warning: says save again", once.Contains("Save again") && once.Contains("even if") && once.Contains("safety copy of your previous save was made"), true);
        Is("no old save: no copy claimed", C.OnceText("Ann", true, false, false).Contains("was made"), false);
        Is("failed copy: no promise", fail.Contains("Save again") || fail.Contains("was made"), false);
        Is("failed copy, intact", fail.Contains("is intact"), true); Is("failed copy, not known intact", C.OnceText("Ann", false, false, false).Contains("is intact"), false);
        Is("unreadable name", C.OnceText("?", true, true, true).StartsWith("A neighborhood Sim"), true);
        Is("written notice", C.GoText("Ann", true).Contains("safety copy"), true); Is("written, no copy claimed", C.GoText("Ann", false).Contains("safety copy"), false);

        string[] pn = { "a", "b" }; C.PartFn yes = delegate { return true; }, no = delegate { return false; }, boomPart = delegate { throw new System.Exception(); };
        Is("complete body", C.Missing(pn, new C.PartFn[] { yes, yes }), null);
        Is("missing part", C.Missing(pn, new C.PartFn[] { yes, no }), "b");
        Is("part that throws", C.Missing(pn, new C.PartFn[] { boomPart, yes }), "a");
        const string err = "Missing object resource instance Game Sim";
        Is("our FailureObject", C.OurFailure(false, 0.5f, err), true);
        Is("an older one", C.OurFailure(true, 0.5f, err), false);
        Is("a far one", C.OurFailure(false, 1.5f, err), false);
        Is("another error", C.OurFailure(false, 0f, "x"), false); Is("no error text", C.OurFailure(false, 0f, null), false);

        // a strict drop: save 1 refused, save 2 still has the claim and refuses again; items and car survive the drop and a retry
        C gate = new C(); object sim = new object(); bool claim = true; int stash = 3, onBody = 0; bool car = true;
        C.UndoFn hooks = delegate { if (gate.Holds(sim)) return; claim = false; onBody += stash; stash = 0; car = false; };
        C.UndoFn drop = delegate { onBody = 0; }, accept = delegate { hooks(); };
        for (int save = 1; save <= 2; save++)
        {
            bool made = claim && gate.Strict(sim, true, delegate { hooks(); return false; }, drop, accept);
            Is("save " + save + " refused, claim kept", "" + made + claim, "FalseTrue");
            Is("save " + save + " items and car kept", "" + stash + car, "3True");
        }
        Is("retry passes", gate.Strict(sim, true, delegate { hooks(); return true; }, drop, accept), true);
        Is("held work done once", "" + claim + stash + onBody + car + gate.Holds(sim), "False03FalseFalse");
        claim = true;
        Is("not strict keeps the body", gate.Strict(sim, false, delegate { hooks(); return false; }, delegate { throw new System.Exception(); }, accept), true);
        Is("not strict: hooks act at once", claim, false);
        try { gate.Strict(sim, true, delegate { throw new System.Exception(); }, drop, accept); } catch (System.Exception) { }
        Is("a throw ends the hold", gate.Holds(sim), false);

        // recreatelostsim: a record with an outfit and a job; passes = the body is complete with what is in the record at build time
        Recreate("switch off changes nothing", false, true, "good", "job1", delegate (string wo, string wj) { return true; }, "0 outfit=good job=job1 lost= builds=0 undone=0");
        Recreate("no copy changes nothing", true, false, "bad", "job1", delegate (string wo, string wj) { return true; }, "1 outfit=bad job=job1 lost= builds=0 undone=0");
        Recreate("unreadable job = no job", true, true, "good", "bad", delegate (string wo, string wj) { return wj != "bad"; }, "3 outfit=good job=default lost=job builds=1 undone=0");
        Recreate("readable part is put back", true, true, "good", "job1", delegate (string wo, string wj) { return wj == "default"; }, "3 outfit=good job=job1 lost= builds=2 undone=0");
        Recreate("both unreadable", true, true, "bad", "bad", delegate (string wo, string wj) { return wo != "bad" && wj != "bad"; }, "3 outfit=default job=default lost=outfit,job builds=3 undone=0");
        Recreate("never complete = refused", true, true, "bad", "bad", delegate (string wo, string wj) { return false; }, "2 outfit=bad job=bad lost= builds=3 undone=1");
        Recreate("no outfit match = refused", true, true, "nomatch", "job1", delegate (string wo, string wj) { return wo != "nomatch"; }, "2 outfit=nomatch job=job1 lost= builds=1 undone=1");
        {
            C core = new C();
            int r = core.Recreate(true, delegate { return true; }, new C.RePart[0], delegate { return true; }, delegate { throw new System.Exception(); }, delegate { }, new System.Collections.Generic.List<string>());
            Is("no parts, no try, failed undo remembered", r + " " + core.Broken, "2 recreate undo threw Exception");
        }

        Console.WriteLine(sBad == 0 ? "clearnpc ok" : "clearnpc: " + sBad + " failed");
        return sBad == 0 ? 0 : 1;
    }
}
