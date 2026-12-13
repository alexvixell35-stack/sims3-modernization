using System;
using System.Collections.Generic;
using Ts3Fixes;

// Self-check of the frozen page-out's pure half (mods/ts3fixes/src/CloudedFrozenPageOutCore.cs, docs/399 S1).
// Lines starting "LINE " are the log lines the runner matches against the queue regexes.
static class FrozenTest
{
    static int sFail;
    static void Check(bool ok, string what) { if (!ok) { sFail++; Console.WriteLine("FAIL " + what); } }
    static List<ulong> Ids(int n, ulong b) { List<ulong> l = new List<ulong>(); for (int i = 0; i < n; i++) l.Add(b + (ulong)i); return l; }


    delegate void Adv(long c); delegate void Ans(string a);
    // the fake F body (a stand-in for RcOutIter): n steps of `cost` us, a log of the steps, the answer stored at the end
    static IEnumerator<bool> FakeF(int n, long cost, Adv adv, List<int> log, Ans ans)
    {
        for (int i = 0; i < n; i++) { adv(cost); log.Add(i); yield return true; }
        ans("answer");
    }
    static string Join(List<int> l) { string r = ""; foreach (int i in l) r += i + ","; return r; }

    // docs/399 sec. 10.3 EA Dispose cascade (Twinbrook Community Gardens): vector [DECOY, SOIL, PLANT]; DECOY owns SOIL (a decoy noted first),
    // SOIL owns PLANT (its child: the destroy of SOIL takes PLANT with it, so the loop never reaches PLANT), PLANT owns SOIL (Parent) and SEED.
    // Ring: ours DECOY, ours SOIL, ours PLANT (with its parent), then at the drain Plant.Dispose destroys SOIL and SEED as the game.
    const ulong kDecoy = 0x200, kSoil = 0x201, kPlant = 0x202, kSeed = 0x203;
    static string TypeOf(ulong id) { return id == kDecoy ? "Decoy" : id == kSoil ? "Soil" : id == kPlant ? "Plant" : "Seed"; }
    static ulong[] KidsOf(ulong id) { return id == kDecoy ? new ulong[] { kSoil } : id == kSoil ? new ulong[] { kPlant } : id == kPlant ? new ulong[] { kSoil, kSeed } : new ulong[0]; }
    static List<ulong> CascadeSim(bool prePass, out int firstNotes)
    {
        int ns; List<ulong> kill;
        return CascadeSim(prePass, 1, -1, out firstNotes, out ns, out kill);
    }
    // The pre-pass runs in slices of 1000 us on a fake clock (noteUs per noted object) like RcSliceTick: no destroy until it is done.
    // gameDropSoilAfter >= 0: after pre-pass slice gameDropSoilAfter the game destroys SOIL (with 1 note per slice and 1: DECOY and SOIL noted, PLANT
    // not yet): SOIL's destroy takes PLANT (Soil.Dispose on the stack), PLANT's Dispose takes SEED. kill = O3-b kill list.
    static List<ulong> CascadeSim(bool prePass, long noteUs, int gameDropSoilAfter, out int firstNotes, out int noteSlices, out List<ulong> kill)
    {
        Dictionary<ulong, List<string>> own = new Dictionary<ulong, List<string>>();
        int fn = 0; firstNotes = 0; noteSlices = 0;
        List<ulong> vector = new List<ulong> { kDecoy, kSoil, kPlant }, alive = new List<ulong> { kDecoy, kSoil, kPlant, kSeed };
        int next = 0, at = 0; long clock = 0;
        List<int> flag = new List<int>(); List<ulong> rid = new List<ulong>(); List<string> disposer = new List<string>();
        for (int slice = 0; slice < 20 && at < vector.Count; slice++)
        {
            long t0 = clock; bool noteOnly = false;
            if (prePass && FrozenPageOutCore.PreNote(true, next, vector.Count))
            {
                next = FrozenPageOutCore.NoteSlice(vector.Count, next, t0, 1000, delegate { return clock; }, delegate (int i)
                {
                    ulong o = vector[i];
                    if (!alive.Contains(o)) return;   // the game destroyed it between two slices
                    clock += noteUs;
                    foreach (ulong k in KidsOf(o)) if (FrozenPageOutCore.OwnAdd(own, k, TypeOf(o), FrozenPageOutCore.kOwnPerKid)) fn++;
                });
                noteSlices++;
                noteOnly = FrozenPageOutCore.NoteOnly(next >= vector.Count, clock - t0, 1000);
                if (noteSlices - 1 == gameDropSoilAfter && alive.Contains(kSoil))
                {
                    alive.Remove(kSoil); flag.Add(0); rid.Add(kSoil); disposer.Add(null);
                    if (alive.Remove(kPlant)) { flag.Add(0); rid.Add(kPlant); disposer.Add("Soil"); }
                    if (alive.Remove(kSeed)) { flag.Add(0); rid.Add(kSeed); disposer.Add("Plant"); }
                }
            }
            if (noteOnly) continue;
            int to = at == 0 ? 2 : vector.Count;   // two destroy slices
            for (; at < to; at++)
            {
                ulong o = vector[at];
                if (!alive.Contains(o)) continue;   // went with its parent
                foreach (ulong k in KidsOf(o)) if (FrozenPageOutCore.OwnAdd(own, k, TypeOf(o), FrozenPageOutCore.kOwnPerKid)) fn++;   // the per-destroy note
                alive.Remove(o); flag.Add(1); rid.Add(o); disposer.Add(null);
                if (o == kSoil && alive.Remove(kPlant)) { flag.Add(1); rid.Add(kPlant); disposer.Add(null); }
            }
        }
        if (gameDropSoilAfter < 0) { flag.Add(0); rid.Add(kSoil); disposer.Add("Plant"); flag.Add(0); rid.Add(kSeed); disposer.Add("Plant"); }
        Dictionary<ulong, bool> casc = new Dictionary<ulong, bool>();
        for (int q = 0; q < flag.Count; q++)
        {
            List<string> owners; string d = disposer[q];
            if (flag[q] == 0 && own.TryGetValue(rid[q], out owners) && FrozenPageOutCore.CascadeKid(true, FrozenPageOutCore.AnyOwner(owners, delegate (string t) { return t == d; }))) casc[rid[q]] = true;
        }
        List<ulong> found = new List<ulong>(); kill = gameDropSoilAfter < 0 ? null : new List<ulong>();
        FrozenPageOutCore.GameCensus(0, 0, flag.Count, delegate (int q) { return flag[q]; }, delegate (int q) { return rid[q]; }, new List<ulong> { kDecoy, kSoil, kPlant, kSeed }, delegate (ulong id) { return casc.ContainsKey(id); }, kill, found);
        firstNotes = fn;
        return found;
    }

    static IEnumerator<bool> YieldsF(bool[] ys) { foreach (bool y in ys) yield return y; }
    static int Main()
    {
        // InsertAct: the whole truth table
        Check(FrozenPageOutCore.InsertAct(false, false, false) == FrozenPageOutCore.kActNone, "off + not frozen: none");
        Check(FrozenPageOutCore.InsertAct(false, true, false) == FrozenPageOutCore.kActNone, "switch off: none even when frozen");
        Check(FrozenPageOutCore.InsertAct(true, false, false) == FrozenPageOutCore.kActNone && FrozenPageOutCore.InsertAct(true, false, true) == FrozenPageOutCore.kActNone, "not frozen: none for NPC and household");
        Check(FrozenPageOutCore.InsertAct(true, true, false) == FrozenPageOutCore.kActRefuse, "frozen + NPC: refuse");
        Check(FrozenPageOutCore.InsertAct(true, true, true) == FrozenPageOutCore.kActFlush, "frozen + household / selected / unknown scope: vanilla insert (flush)");
        // cap: 30 s, strictly over
        Check(!FrozenPageOutCore.TimedOut(1000, 1000 + 30000000L) && FrozenPageOutCore.TimedOut(1000, 1001 + 30000000L) && !FrozenPageOutCore.TimedOut(5, 6), "cap: over 30 s only");
        Check(FrozenPageOutCore.kCapUs == 30000000L, "decision 4: 30 s");
        // shift / time left / out clock
        Check(FrozenPageOutCore.ShiftTicks(900, 400) == 500 && FrozenPageOutCore.ShiftTicks(400, 400) == 0 && FrozenPageOutCore.ShiftTicks(100, 400) == 0, "shift = frozen time, never negative");
        Check(FrozenPageOutCore.TimeLeft(1000, 400, 900, true) == 600 && FrozenPageOutCore.TimeLeft(1000, 400, 900, false) == 100, "time left counts from the freeze, not from now");
        Check(FrozenPageOutCore.OutClock(true, 400, 900) == 400 && FrozenPageOutCore.OutClock(false, 400, 900) == 900, "out clock = freeze ticks when frozen");
        // Hook A decision
        Check(FrozenPageOutCore.SkipManager(true, true, false), "frozen lot, not exempt: skip");
        Check(!FrozenPageOutCore.SkipManager(true, true, true), "household scope on the lot: the manager runs");
        Check(!FrozenPageOutCore.SkipManager(true, false, false) && !FrozenPageOutCore.SkipManager(false, true, false), "other lot / nothing frozen: runs");
        // end check
        FrozenPageOutCore.EndResult ok = FrozenPageOutCore.EndCheck(0x7D6F001A00D62480UL, Ids(5, 0x100), new List<ulong>());
        Check(ok.Ok && ok.Census == 5 && ok.Dropped == 5 && ok.Lines.Count == 1, "end check ok");
        Check(ok.Lines[0] == "recloud: frozen-check lot=0x7D6F001A00D62480 census=5 dropped=5 ok", "ok line text: " + ok.Lines[0]);
        Console.WriteLine("LINE " + ok.Lines[0]);
        FrozenPageOutCore.EndResult miss = FrozenPageOutCore.EndCheck(0x7D6F001A00D62480UL, Ids(5, 0x100), new List<ulong> { 0x102 });
        Check(!miss.Ok && miss.Missing.Count == 1 && miss.Extra.Count == 0 && miss.Dropped == 4, "a census id still on the lot = missing");
        Check(miss.Lines[0] == "recloud: FAIL frozen-check lot=0x7D6F001A00D62480 census=5 dropped=4 missing=[0000000000000102]", "missing line text: " + miss.Lines[0]);
        Console.WriteLine("LINE " + miss.Lines[0]);
        FrozenPageOutCore.EndResult extra = FrozenPageOutCore.EndCheck(0x7D6F001A00D62480UL, Ids(5, 0x100), new List<ulong> { 0x999 });
        Check(!extra.Ok && extra.Missing.Count == 0 && extra.Extra.Count == 1 && extra.Dropped == 5 && extra.Lines[0].Contains("extra=[0000000000000999]"), "an object not in the census = extra");
        Console.WriteLine("LINE " + extra.Lines[0]);
        FrozenPageOutCore.EndResult both = FrozenPageOutCore.EndCheck(0x7D6F001A00D62480UL, Ids(3, 0x100), new List<ulong> { 0x100, 0x999 });
        Check(!both.Ok && both.Lines.Count == 2 && both.Lines[0].Contains("missing=[") && both.Lines[1].StartsWith("recloud: FAIL frozen-check+ ") && both.Lines[1].Contains("extra=["), "missing and extra: two lines, the second a continuation");
        Console.WriteLine("LINE " + both.Lines[1]);
        Check(FrozenPageOutCore.EndCheck(1, new List<ulong>(), new List<ulong>()).Ok, "empty census, empty lot: ok");
        // duplicate ids in the census count once
        Check(FrozenPageOutCore.EndCheck(1, new List<ulong> { 5, 5, 6 }, new List<ulong>()).Census == 2, "census is a set");
        // splitting: a long id list stays under the cap, no id is cut, every id appears once
        FrozenPageOutCore.EndResult big = FrozenPageOutCore.EndCheck(0x7D6F001A00D62480UL, Ids(200, 0x1000), Ids(400, 0x1000 + 0x0));
        Check(big.Lines.Count > 3, "200 missing ids need several lines (" + big.Lines.Count + ")");
        int found = 0; bool under = true;
        foreach (string l in big.Lines)
        {
            if (l.Length > FrozenPageOutCore.kLineMax) under = false;
            if (!l.StartsWith("recloud: FAIL frozen-check")) under = false;
            int p = l.IndexOf("=[");
            if (p < 0 || !l.EndsWith("]")) { under = false; continue; }
            foreach (string id in l.Substring(p + 2, l.Length - p - 3).Split(',')) { if (id.Length == 16) found++; else under = false; }
        }
        Check(under, "every line under 480 characters, ids whole");
        Check(found == 400, "all 200 missing + 200 extra ids named once (found " + found + ")");
        Check(big.Lines[1].Contains("missing+=["), "a continuation names missing+");
        // line formats
        string done = FrozenPageOutCore.EndLine(false, 0x7D6F001A00D62480UL, "drop", 123.456, 9.94, null);
        string canc = FrozenPageOutCore.EndLine(true, 0x7D6F001A00D62480UL, "pre-write", 0.04, 0, "household");
        Console.WriteLine("LINE " + done); Console.WriteLine("LINE " + canc);
        Console.WriteLine("LINE " + FrozenPageOutCore.PathLine(0x7D6F001A00D62480UL, false));
        Check(done == "recloud: frozen done lot=0x7D6F001A00D62480 step=drop ms=123.5 max-slice-ms=9.9", "done line: " + done);
        Check(canc == "recloud: frozen cancel lot=0x7D6F001A00D62480 step=pre-write ms=0.0 max-slice-ms=0.0 why=household", "cancel line: " + canc);
        Check(FrozenPageOutCore.PathLine(0xABUL, false) == "recloud: frozen path=dirty lot=0x00000000000000AB" && FrozenPageOutCore.PathLine(0xABUL, true) == "recloud: frozen path=clean lot=0x00000000000000AB", "path line");
        // ---- S2: the F steps in slices ----
        // a fake F body: n steps, each costs stepUs on the fake clock and appends its number to the log; the answer is stored at the end
        // (the real one is RcOutIter: one MoveNext = one F step). Driven in one call (RcOutBody) and in slices (RcStep): same log, same answer.
        foreach (long budget in new long[] { 1, 3000, 10000, 25000, 1000000000L })
        {
            long clock = 0; List<int> one = new List<int>(), sl = new List<int>(); string a1 = null, a2 = null;
            int n = 7; long cost = 4000;
            // one call: the iterator to its end
            IEnumerator<bool> it1 = FakeF(n, cost, delegate (long c) { clock += c; }, one, delegate (string a) { a1 = a; });
            while (it1.MoveNext()) { }
            // sliced: RcStep calls Drive until it ends, the game ticks (clock += 16000) between two calls
            clock = 0;
            IEnumerator<bool> it2 = FakeF(n, cost, delegate (long c) { clock += c; }, sl, delegate (string a) { a2 = a; });
            int calls = 0, steps, tot = 0, run; string why; long worst = 0;
            do
            {
                long t0 = clock;
                run = FrozenPageOutCore.Drive(it2, budget, delegate () { return clock; }, null, out why, out steps);
                long used = clock - t0; if (used > worst) worst = used;
                tot += steps; calls++; clock += 16000;
            } while (run == FrozenPageOutCore.kRunMore && calls < 100);
            Check(run == FrozenPageOutCore.kRunDone && a1 == "answer" && a2 == a1, "sliced F answers as one call (budget " + budget + ")");
            Check(Join(one) == Join(sl) && one.Count == n, "sliced F runs the same steps in the same order (budget " + budget + "): " + Join(sl));
            Check(tot == n + 1, "steps counted incl. the ending MoveNext (" + tot + ", budget " + budget + ")");
            // the first step always runs; a step is never cut: a call uses the budget plus at most one step
            Check(worst <= (budget < cost ? cost : budget + cost), "a call stays within budget + one step (budget " + budget + ", worst " + worst + ")");
            if (budget == 10000) Check(calls == 3, "10 ms budget over 4 ms steps: 3 steps a call, 8 steps (7 + the end) in 3 calls (" + calls + ")");
            if (budget == 1) Check(calls == n + 1, "tiny budget: one step per call (" + calls + ")");
            if (budget == 1000000000L) Check(calls == 1, "big budget: one call");
        }
        // cancel (household arrives) is read before every step: nothing runs after it, the first step is not run once cancelled
        {
            long clock = 0; List<int> log = new List<int>(); string ans = null; int reads = 0;
            IEnumerator<bool> it = FakeF(7, 4000, delegate (long c) { clock += c; }, log, delegate (string a) { ans = a; });
            string why; int steps;
            int run = FrozenPageOutCore.Drive(it, 1000000, delegate () { return clock; }, delegate () { return ++reads == 3 ? "household" : null; }, out why, out steps);
            Check(run == FrozenPageOutCore.kRunCancel && why == "household" && steps == 2 && log.Count == 2 && ans == null, "cancel read before step 3 stops the run (steps " + steps + ", log " + Join(log) + ")");
            run = FrozenPageOutCore.Drive(FakeF(3, 1, delegate (long c) { }, new List<int>(), delegate (string a) { }), 1000, delegate () { return 0; }, delegate () { return "save"; }, out why, out steps);
            Check(run == FrozenPageOutCore.kRunCancel && steps == 0 && why == "save", "a cancel before the very first step runs nothing");
        }
        // docs/416 §5: a step that yields false used its own slice: the sim step ends there with budget left; true goes on
        {
            string why; int steps;
            int run = FrozenPageOutCore.Drive(YieldsF(new bool[] { true, false, true }), 1000000, delegate () { return 0; }, null, out why, out steps);
            Check(run == FrozenPageOutCore.kRunMore && steps == 2, "yield false ends the sim step (steps " + steps + ")");
            run = FrozenPageOutCore.Drive(YieldsF(new bool[] { true, true, true }), 1000000, delegate () { return 0; }, null, out why, out steps);
            Check(run == FrozenPageOutCore.kRunDone && steps == 4, "yield true runs on to the end (steps " + steps + ")");
        }
        Check(FrozenPageOutCore.FMore(0, 10000, 0) && FrozenPageOutCore.FMore(99999, 10000, 0), "the first step always runs");
        Check(FrozenPageOutCore.FMore(9999, 10000, 3) && !FrozenPageOutCore.FMore(10000, 10000, 3) && !FrozenPageOutCore.FMore(20000, 10000, 1), "budget boundary: elapsed < budget runs on");
        Check(FrozenPageOutCore.kFBudgetUs == 10000L, "F budget 10 ms");
        // the census guard
        Check(FrozenPageOutCore.SameIds(Ids(4, 0x10), Ids(4, 0x10)) && FrozenPageOutCore.SameIds(new List<ulong>(), new List<ulong>()), "same ids pass");
        Check(!FrozenPageOutCore.SameIds(Ids(4, 0x10), Ids(5, 0x10)) && !FrozenPageOutCore.SameIds(Ids(5, 0x10), Ids(4, 0x10)), "a count change fails");
        List<ulong> swapped = Ids(4, 0x10); swapped[2] = 0x999;
        Check(!FrozenPageOutCore.SameIds(Ids(4, 0x10), swapped) && !FrozenPageOutCore.SameIds(swapped, Ids(4, 0x10)), "a replaced id fails");
        List<ulong> reord = Ids(3, 0x10); ulong tmp = reord[0]; reord[0] = reord[2]; reord[2] = tmp;
        Check(!FrozenPageOutCore.SameIds(Ids(3, 0x10), reord), "a reordered list fails (the native list is the census order)");
        // Global timers: hold + frozen time on a cancel, the hold alone when the drop goes on; never a negative frozen time
        long H = FrozenPageOutCore.kGlobalHoldTicks;
        Check(FrozenPageOutCore.GlobalRelease(500, H, false) == 500 - H, "cancel: hold plus the frozen time back");
        Check(FrozenPageOutCore.GlobalRelease(500, H, true) == -H, "to the drop: the hold alone back (AcCapture counts from the freeze clock)");
        Check(FrozenPageOutCore.GlobalRelease(-30, H, false) == -H && FrozenPageOutCore.GlobalRelease(0, H, false) == -H, "a clock that went back adds nothing");
        Check(H > 0 && H == 86400000L, "hold = one sim day in ticks");
        // HpCloudedNpc: the frozen lot counts for the NPC readers, household readers keep the native row
        Check(FrozenPageOutCore.NpcClouded(false, true) && FrozenPageOutCore.NpcClouded(true, false) && FrozenPageOutCore.NpcClouded(true, true) && !FrozenPageOutCore.NpcClouded(false, false), "NpcClouded = clouded or frozen");
        // S3: the reset step's per-user verdict (docs/399 sec. 3.2)
        Check(FrozenPageOutCore.UserStep(true, false, false, 0) == FrozenPageOutCore.kUsRefuse && FrozenPageOutCore.UserStep(true, true, true, 99999999) == FrozenPageOutCore.kUsRefuse, "a household / selected / unknown-scope user always refuses");
        Check(FrozenPageOutCore.UserStep(false, false, false, 0) == FrozenPageOutCore.kUsCancel && FrozenPageOutCore.UserStep(false, true, false, 0) == FrozenPageOutCore.kUsCancel, "an NPC user is cancelled first, seen or not");
        Check(FrozenPageOutCore.UserStep(false, false, true, 999999) == FrozenPageOutCore.kUsWait && FrozenPageOutCore.UserStep(false, false, true, 1000000) == FrozenPageOutCore.kUsReset, "unseen NPC: waits 1 s after the cancel, then the reset kicks it");
        Check(FrozenPageOutCore.UserStep(false, true, true, 1999999) == FrozenPageOutCore.kUsWait && FrozenPageOutCore.UserStep(false, true, true, 2000000) == FrozenPageOutCore.kUsFade && FrozenPageOutCore.UserStep(false, true, true, 99000000) == FrozenPageOutCore.kUsFade, "seen NPC: waits to the 2 s ceiling, then EA's fade, never the reset");
        Check(FrozenPageOutCore.Transient(true, 0, 0, 0) && FrozenPageOutCore.Transient(false, 1, 0, 0) && FrozenPageOutCore.Transient(false, 0, 1, 0) && FrozenPageOutCore.Transient(false, 0, 0, 1) && !FrozenPageOutCore.Transient(false, 0, 0, 0), "transient = in use or any user list not empty");
        Check(FrozenPageOutCore.ResetExcluded(new string[] { "Stove", "CowPlant", "GameObject" }) && FrozenPageOutCore.ResetExcluded(new string[] { "BabyDragon" }) && FrozenPageOutCore.ResetExcluded(new string[] { "X", "MarineLifeBase" }) && FrozenPageOutCore.ResetExcluded(new string[] { "MinorPet" }), "CowPlant, BabyDragon, MarineLifeBase, MinorPet (or a subclass) are never reset");
        Check(!FrozenPageOutCore.ResetExcluded(new string[] { "Stove", "GameObject" }) && !FrozenPageOutCore.ResetExcluded(new string[0]), "an ordinary class is not excluded");
        Check(FrozenPageOutCore.PostCount(10, 10) && FrozenPageOutCore.PostCount(10, 7) && !FrozenPageOutCore.PostCount(10, 11), "the lot may not grow in a reset");
        Check(FrozenPageOutCore.UsersWait(3) == "frozen: 3 user Sims in flight (retry)" && FrozenPageOutCore.UsersWait(1).Contains(" in flight"), "user wait line retries through ' in flight'");
        Check(!FrozenPageOutCore.HouseholdUser("Stove").Contains(" in flight") && FrozenPageOutCore.HouseholdUser("Stove") == "frozen: household user on Stove", "a household user is a plain refusal (the lot waits for the next pass)");
        Check(FrozenPageOutCore.ExcludedObj("CowPlant") == "frozen: reset excluded CowPlant (in use)" && FrozenPageOutCore.StillBusy("Stove") == "frozen: reset left Stove in use" && FrozenPageOutCore.Grew(5, 6) == "frozen: reset grew the lot 5 -> 6", "reset refusal lines name the object / counts");
        // ---- S4: game-destroyed census ids, continuation lines, the arrive-during-F op ----
        {
            ulong lot = 0x7D6F001A00D62480UL;
            // ring: records 10..16, flag 0 = the game's, 1 = ours; ids 0x100.. are the census
            int[] fl = { 1, 0, 1, 0, 0, 1 }; ulong[] rid = { 0x100, 0x101, 0x102, 0x777, 0x101, 0x103 };
            List<ulong> got = new List<ulong>();
            bool okRing = FrozenPageOutCore.GameCensus(10, 16, delegate (int q) { return fl[q - 10]; }, delegate (int q) { return rid[q - 10]; }, Ids(5, 0x100), got);
            Check(okRing && got.Count == 1 && got[0] == 0x101, "game destroy of a census id found once (a repeat, ours and non-census records skipped)");
            got.Clear();
            FrozenPageOutCore.GameCensus(10, 12, delegate (int q) { return 0; }, delegate (int q) { return 0x100UL + (ulong)(q - 10); }, Ids(5, 0x100), got);
            Check(got.Count == 2 && got[0] == 0x100 && got[1] == 0x101, "the first record of the window counts (both ends of [from, head))");
            got.Clear();
            Check(FrozenPageOutCore.GameCensus(10, 10, delegate (int q) { return 0; }, delegate (int q) { return 0x100UL; }, Ids(5, 0x100), got) && got.Count == 0, "an empty window finds nothing");
            Check(!FrozenPageOutCore.GameCensus(10, 16, delegate (int q) { return q == 12 ? -1 : 0; }, delegate (int q) { return 0x100UL; }, Ids(5, 0x100), got), "a gone record = false (ring overran)");
            Check(!FrozenPageOutCore.GameCensus(10, 16, delegate (int q) { return 0; }, delegate (int q) { return q == 14 ? 0UL : 0x100UL; }, Ids(5, 0x100), new List<ulong>()), "a record with id 0 = false");
            got.Clear();
            FrozenPageOutCore.GameCensus(10, 16, delegate (int q) { return 1; }, delegate (int q) { return 0x100UL + (ulong)(q - 10); }, Ids(5, 0x100), got);
            Check(got.Count == 0, "our own records of census ids are never the game's");
            // S4 addendum (docs/399 sec. 14.4): Dispose cascade after the drop start. Ring q10.., seq0 = 10, ids 0x100.. census (0x100 soil, 0x101 seed)
            {
                Predicate<ulong> casc = delegate (ulong x) { return x == 0x100 || x == 0x101; };
                List<ulong> r = new List<ulong>();
                int[] f2 = { 1, 0 }; ulong[] i2 = { 0x100, 0x100 };
                bool ok2 = FrozenPageOutCore.GameCensus(10, 10, 12, delegate (int q) { return f2[q - 10]; }, delegate (int q) { return i2[q - 10]; }, Ids(5, 0x100), casc, r);
                Check(ok2 && r.Count == 0, "our census id then the game's cascade record after the drop start = nothing found");
                Check(FrozenPageOutCore.EndCheck(lot, Ids(5, 0x100), new List<ulong>(), r).Ok, "that end check passes");
                r.Clear();
                f2 = new int[] { 0 }; i2 = new ulong[] { 0x101 };
                FrozenPageOutCore.GameCensus(10, 10, 11, delegate (int q) { return f2[q - 10]; }, delegate (int q) { return i2[q - 10]; }, Ids(5, 0x100), casc, r);
                Check(r.Count == 0 && FrozenPageOutCore.EndCheck(lot, Ids(5, 0x100), new List<ulong>(), r).Ok, "a seed recorded only as the game's after the drop start, a cascade kid = pass");
                r.Clear();
                f2 = new int[] { 1, 0 }; i2 = new ulong[] { 0x100, 0x102 };
                FrozenPageOutCore.GameCensus(10, 10, 12, delegate (int q) { return f2[q - 10]; }, delegate (int q) { return i2[q - 10]; }, Ids(5, 0x100), casc, r);
                Check(r.Count == 1 && r[0] == 0x102 && !FrozenPageOutCore.EndCheck(lot, Ids(5, 0x100), new List<ulong>(), r).Ok, "a game destroy after the drop start that is no cascade kid = FAIL");
                r.Clear();
                f2 = new int[] { 0, 1 }; i2 = new ulong[] { 0x100, 0x100 };
                FrozenPageOutCore.GameCensus(10, 11, 12, delegate (int q) { return f2[q - 10]; }, delegate (int q) { return i2[q - 10]; }, Ids(5, 0x100), casc, r);
                Check(r.Count == 1 && r[0] == 0x100 && !FrozenPageOutCore.EndCheck(lot, Ids(5, 0x100), new List<ulong>(), r).Ok, "a game record before the drop start = FAIL, even for a cascade-noted id");
                r.Clear();
                f2 = new int[] { 0, 0, 0 }; i2 = new ulong[] { 0x101, 0x103, 0x101 };
                FrozenPageOutCore.GameCensus(10, 10, 13, delegate (int q) { return f2[q - 10]; }, delegate (int q) { return i2[q - 10]; }, Ids(5, 0x100), casc, r);
                Check(r.Count == 1 && r[0] == 0x103, "a cascade kid does not hide another id's game destroy");
                r.Clear();
                FrozenPageOutCore.GameCensus(10, 10, 11, delegate (int q) { return 0; }, delegate (int q) { return 0x101UL; }, Ids(5, 0x100), null, r);
                Check(r.Count == 1, "no cascade predicate = the plain S4 rule");
                r.Clear();
                FrozenPageOutCore.GameCensus(10, int.MaxValue, 11, delegate (int q) { return 0; }, delegate (int q) { return 0x101UL; }, Ids(5, 0x100), casc, r);
                Check(r.Count == 1, "ring off (seq0 = max): nothing is forgiven");
                Check(!FrozenPageOutCore.GameCensus(10, 10, 12, delegate (int q) { return q == 11 ? -1 : 0; }, delegate (int q) { return 0x100UL; }, Ids(5, 0x100), casc, new List<ulong>()), "a gone record is still false with a cascade predicate");
                Check(FrozenPageOutCore.CascadeKid(true, true) && !FrozenPageOutCore.CascadeKid(true, false) && !FrozenPageOutCore.CascadeKid(false, true) && !FrozenPageOutCore.CascadeKid(false, false), "a cascade kid needs the owner link and the owner's Dispose on the stack");
            }
            // end check with game destroys
            FrozenPageOutCore.EndResult g1 = FrozenPageOutCore.EndCheck(lot, Ids(5, 0x100), new List<ulong>(), new List<ulong> { 0x101 });
            Check(!g1.Ok && g1.Game.Count == 1 && g1.Missing.Count == 0 && g1.Extra.Count == 0 && g1.Dropped == 5 && g1.Lines.Count == 1, "a game-destroyed census id alone is a FAIL");
            Check(g1.Lines[0] == "recloud: FAIL frozen-check lot=0x7D6F001A00D62480 census=5 dropped=5 game-destroyed=[0000000000000101]", "game-destroyed line text: " + g1.Lines[0]);
            Console.WriteLine("LINE " + g1.Lines[0]);
            Check(FrozenPageOutCore.EndCheck(lot, Ids(5, 0x100), new List<ulong>(), new List<ulong>()).Ok && FrozenPageOutCore.EndCheck(lot, Ids(5, 0x100), new List<ulong>(), null).Ok, "no game destroys / not checked: ok");
            Check(FrozenPageOutCore.EndCheck(lot, Ids(5, 0x100), new List<ulong>(), new List<ulong> { 0x999 }).Ok, "a game destroy of a non-census id (a reset cascade, a vanished outside object) is not this check's");
            FrozenPageOutCore.EndResult g2 = FrozenPageOutCore.EndCheck(lot, Ids(3, 0x100), new List<ulong> { 0x100, 0x999 }, new List<ulong> { 0x101, 0x101 });
            Check(g2.Lines.Count == 3 && g2.Game.Count == 1 && g2.Lines[0].Contains("missing=[") && g2.Lines[1].StartsWith("recloud: FAIL frozen-check+ ") && g2.Lines[1].Contains("extra=[") && g2.Lines[2].StartsWith("recloud: FAIL frozen-check+ ") && g2.Lines[2].Contains("game-destroyed=["), "missing, extra and game: three lines, two continuations (a repeated id once)");
            Console.WriteLine("LINE " + g2.Lines[2]);
            FrozenPageOutCore.EndResult g3 = FrozenPageOutCore.EndCheck(lot, Ids(200, 0x1000), new List<ulong>(), Ids(200, 0x1000));
            int gFound = 0; bool gUnder = g3.Lines.Count > 3;
            foreach (string l in g3.Lines)
            {
                int p = l.IndexOf("=[");
                if (l.Length > FrozenPageOutCore.kLineMax || p < 0 || !l.EndsWith("]") || !l.StartsWith("recloud: FAIL frozen-check")) { gUnder = false; continue; }
                foreach (string id in l.Substring(p + 2, l.Length - p - 3).Split(',')) { if (id.Length == 16) gFound++; else gUnder = false; }
            }
            Check(gUnder && gFound == 200 && g3.Lines[1].Contains("game-destroyed+=["), "200 game-destroyed ids: several lines under 480, ids whole, continuations name game-destroyed+");
            Check(g3.Lines[0].StartsWith("recloud: FAIL frozen-check lot=") && !g3.Lines[0].StartsWith("recloud: FAIL frozen-check+"), "the first line is not a continuation");
            // the arrive-during-F op
            Check(FrozenPageOutCore.ArriveWho("npc") == FrozenPageOutCore.kArriveNpc && FrozenPageOutCore.ArriveWho("household") == FrozenPageOutCore.kArriveHousehold && FrozenPageOutCore.ArriveWho("sim") == FrozenPageOutCore.kArriveNone && FrozenPageOutCore.ArriveWho("") == FrozenPageOutCore.kArriveNone, "arrive kinds");
            Check(!FrozenPageOutCore.ArriveDue(true, 0) && FrozenPageOutCore.ArriveDue(true, 1) && FrozenPageOutCore.ArriveDue(true, 5) && !FrozenPageOutCore.ArriveDue(false, 5), "the arrival fires once F has run a step, never when nothing is pending");
            string al = FrozenPageOutCore.ArriveLine(FrozenPageOutCore.kArriveHousehold, true, lot, true, "unloading");
            Check(al == "recloud: farrive who=household phase=F lot=0x7D6F001A00D62480 queued=1 gate=unloading", "arrive line (household, F): " + al);
            Check(FrozenPageOutCore.ArriveLine(FrozenPageOutCore.kArriveNpc, false, lot, false, "loaded") == "recloud: farrive who=npc phase=D lot=0x7D6F001A00D62480 queued=0 gate=loaded", "arrive line (npc, D)");
            Console.WriteLine("LINE " + FrozenPageOutCore.ArriveLine(FrozenPageOutCore.kArriveNpc, true, lot, true, "unloading"));
            Console.WriteLine("LINE " + al);
        }
            // ---- S5: dirty mark and clean path (docs/399 sec. 8) ----
            // OutWrite same: census equals the born baseline AND not household-touched (frozen); not frozen = today's value
            for (int fz = 0; fz < 2; fz++)
                for (int mk = 0; mk < 2; mk++)
                    for (int un = 0; un < 2; un++)
                    {
                        bool exp = un == 1 && !(fz == 1 && mk == 1);
                        Check(FrozenPageOutCore.SameFlag(fz == 1, mk == 1, un == 1) == exp, "SameFlag frozen=" + fz + " marked=" + mk + " unchanged=" + un);
                    }
            Check(FrozenPageOutCore.SameFlag(true, false, true), "frozen, untouched, census equal: clean (same=1)");
            Check(!FrozenPageOutCore.SameFlag(true, true, true), "frozen, household touched, census equal: dirty (exact path)");
            Check(!FrozenPageOutCore.SameFlag(true, false, false), "frozen, census moved: dirty");
            Check(FrozenPageOutCore.SameFlag(false, true, true), "not frozen (switch off): today's value, the mark is ignored");
            // unknown means dirty: no born baseline this session
            Check(FrozenPageOutCore.DirtyBase(false, false) && FrozenPageOutCore.DirtyBase(true, true) && FrozenPageOutCore.DirtyBase(true, false) && !FrozenPageOutCore.DirtyBase(false, true), "dirty base: marked or no born baseline");
            // who marks: household / selected / unknown scope only; an NPC never
            Check(FrozenPageOutCore.MarksDirty(true) && !FrozenPageOutCore.MarksDirty(false), "household-scope Sim marks, an NPC does not");
            Check(FrozenPageOutCore.BuildMarks(true, true) && !FrozenPageOutCore.BuildMarks(false, true) && !FrozenPageOutCore.BuildMarks(true, false), "Build/Buy marks, only with the switch");
            // S6: Edit Town marks the lot it changed (truth table: switch x lot known x changed)
            for (int on = 0; on < 2; on++) for (int lk = 0; lk < 2; lk++) for (int ch = 0; ch < 2; ch++)
                Check(FrozenPageOutCore.EditTownMarks(on == 1, lk == 1, ch == 1) == (on == 1 && lk == 1 && ch == 1), "EditTownMarks on=" + on + " lot=" + lk + " changed=" + ch);
            Check(FrozenPageOutCore.PathWord(true) == "clean" && FrozenPageOutCore.PathWord(false) == "dirty", "path word");
            // ---- docs/399 sec. 10.2 gap fixes ----
            // O1-a: household facts before the freeze acts; first non-no refuses; unknown = household
            int[] rs = { 2, 3, 4 };
            Check(FrozenPageOutCore.PreDecide(new int[] { 0, 0, 0 }, rs, 1) == -1, "O1-a all no: go on");
            Check(FrozenPageOutCore.PreDecide(new int[] { 0, 1, 0 }, rs, 1) == 3, "O1-a yes: its reason");
            Check(FrozenPageOutCore.PreDecide(new int[] { 0, 0, 1 }, rs, 1) == 4, "O1-a last fact yes: its reason");
            Check(FrozenPageOutCore.PreDecide(new int[] { 1, 1, 0 }, rs, 1) == 2, "O1-a first refusing fact wins");
            Check(FrozenPageOutCore.PreDecide(new int[] { 0, -1, 1 }, rs, 1) == 1, "O1-a unknown refuses as unknown (household scope)");
            Check(FrozenPageOutCore.PreDecide(new int[] { 7, 0, 0 }, rs, 1) == 1, "O1-a any other value is unknown");
            Check(FrozenPageOutCore.PreDecide(new int[0], new int[0], 1) == -1, "O1-a no facts: go on");
            // O1-b: linked interaction, shared situation or unknown = household path
            for (int a = 0; a < 2; a++) for (int b = 0; b < 2; b++) for (int u = 0; u < 2; u++)
                Check(FrozenPageOutCore.Linked(a == 1, b == 1, u == 1) == (a + b + u > 0), "Linked " + a + b + u);
            // O1-b end to end: a linked NPC on a frozen lot is flushed, never refused
            Check(FrozenPageOutCore.InsertAct(true, true, false || FrozenPageOutCore.Linked(false, true, false)) == FrozenPageOutCore.kActFlush, "O1-b linked NPC takes the household path");
            // O1-c: only a spawn the freeze alone blocked is noted
            Check(FrozenPageOutCore.ReplayNote(true, false) && !FrozenPageOutCore.ReplayNote(true, true) && !FrozenPageOutCore.ReplayNote(false, false) && !FrozenPageOutCore.ReplayNote(false, true), "O1-c replay note truth table");
            // O3-a: the cancel reason is one token for the end line
            Check(FrozenPageOutCore.FirstWhy("move-in") == "first-move-in", "O3-a why move-in");
            Check(FrozenPageOutCore.FirstWhy("lot type change") == "first-lot-type-change", "O3-a spaces become dashes");
            Check(FrozenPageOutCore.FirstWhy(null) == "first", "O3-a null why");
            Check(FrozenPageOutCore.FirstWhy("a_b:c") == "first-a_b-c", "O3-a underscore kept, colon dashed");
            Check(FrozenPageOutCore.FirstWhy(new string('x', 100)).Length == 60, "O3-a capped at 60");
            System.Text.RegularExpressions.Regex tok = new System.Text.RegularExpressions.Regex(@"^[\w-]+$");
            Check(tok.IsMatch(FrozenPageOutCore.FirstWhy("venue open Bar")) && tok.IsMatch(FrozenPageOutCore.FirstWhy("arrive deferred")), "O3-a why matches the end-line token");
            // O4: a whole-day repeating period keeps its phase
            long day = 1440;
            Check(FrozenPageOutCore.DayPeriod(true, day, day) && FrozenPageOutCore.DayPeriod(true, 7 * day, day), "O4 daily and weekly");
            Check(!FrozenPageOutCore.DayPeriod(true, day / 2, day) && !FrozenPageOutCore.DayPeriod(true, day + 1, day), "O4 not a whole day");
            Check(!FrozenPageOutCore.DayPeriod(false, day, day), "O4 non-repeating keeps the shift");
            Check(!FrozenPageOutCore.DayPeriod(true, 0, day) && !FrozenPageOutCore.DayPeriod(true, day, 0), "O4 zero period / day: shifted");
            Check(FrozenPageOutCore.HandleShift(500, 300, true) == 200 && FrozenPageOutCore.HandleShift(500, 300, false) == 500, "O4 day handle loses only the frozen-time part");
            // O4 net over hold and cancel: +hold then (dt - hold) => a day handle nets 0, others net dt
            long hold = FrozenPageOutCore.kGlobalHoldTicks, dtx = 90;
            long rel = FrozenPageOutCore.GlobalRelease(dtx, hold, false);
            Check(hold + FrozenPageOutCore.HandleShift(rel, dtx, true) == 0 && hold + FrozenPageOutCore.HandleShift(rel, dtx, false) == dtx, "O4 net shift: day handle 0, other dt");
            // ---- docs/399 sec. 10.3 ----
            // cascade pre-pass + multi-owner (the Twinbrook soil / plant / seed)
            int fn;
            List<ulong> withPre = CascadeSim(true, out fn);
            Check(withPre.Count == 0, "cascade: with the pre-pass and every owner type the soil and seed are the drop's (found " + withPre.Count + ")");
            Check(fn == 3, "cascade: each kid counted once on its first note (soil, plant, seed), got " + fn);
            List<ulong> noPre = CascadeSim(false, out fn);
            Check(noPre.Count == 2 && noPre.Contains(kSoil) && noPre.Contains(kSeed), "cascade: without the pre-pass the plant is never noted: soil and seed read as the game's");
            Check(FrozenPageOutCore.PreNote(true, 0, 3) && FrozenPageOutCore.PreNote(true, 2, 3) && !FrozenPageOutCore.PreNote(true, 3, 3) && !FrozenPageOutCore.PreNote(false, 0, 3) && !FrozenPageOutCore.PreNote(true, 0, 0), "PreNote: frozen and the cursor not at the end only");
            // sliced pre-pass: resumes across slices with the same notes as one slice, destroys only after it
            int ns, ns1, fnS; List<ulong> kl0, klS;
            CascadeSim(true, 1, -1, out fn, out ns1, out kl0);
            List<ulong> sliced = CascadeSim(true, 1000, -1, out fnS, out ns, out klS);
            Check(ns1 == 1 && ns == 3 && sliced.Count == 0 && fnS == fn, "cascade sliced: 1 object per slice = 3 note slices, same notes as one slice (" + ns1 + "/" + ns + ", found " + sliced.Count + ")");
            List<ulong> mid = CascadeSim(true, 1000, 1, out fnS, out ns, out klS);
            Check(mid.Count == 0 && klS.Count == 2 && klS.Contains(kSoil) && klS.Contains(kSeed) && ns == 3, "cascade sliced: SOIL dropped by the game mid-scan: PLANT (its noted kid) is SOIL's cascade, SOIL and SEED (PLANT never noted) killed after the page-in, no FAIL");
            {
                long clk = 0; List<int> seen = new List<int>();
                int c = FrozenPageOutCore.NoteSlice(5, 1, 0, 300, delegate { return clk; }, delegate (int i) { seen.Add(i); clk += 100; });
                Check(c == 4 && Join(seen) == "1,2,3,", "NoteSlice: from the cursor, in order, until the budget is used (" + c + ")");
                c = FrozenPageOutCore.NoteSlice(5, c, 0, 300, delegate { return clk; }, delegate (int i) { seen.Add(i); clk += 100; });
                Check(c == 5 && Join(seen) == "1,2,3,4,", "NoteSlice: an over-budget start still notes one (progress), ends at the count");
                Check(FrozenPageOutCore.NoteSlice(5, 5, 0, 300, delegate { return clk; }, delegate (int i) { seen.Add(i); }) == 5 && seen.Count == 4, "NoteSlice: a done cursor notes nothing");
                Check(FrozenPageOutCore.NoteSlice(3, 0, 0, long.MaxValue, delegate { return clk; }, delegate (int i) { clk += 1000000; }) == 3, "NoteSlice: a flush notes everything in one call");
            }
            Check(FrozenPageOutCore.NoteOnly(false, 0, 1000) && FrozenPageOutCore.NoteOnly(true, 1000, 1000) && !FrozenPageOutCore.NoteOnly(true, 999, 1000) && !FrozenPageOutCore.NoteOnly(true, 5000000, long.MaxValue), "NoteOnly: unfinished or over budget only; a flush destroys");
            Dictionary<ulong, List<string>> ow = new Dictionary<ulong, List<string>>();
            Check(FrozenPageOutCore.OwnAdd(ow, 7, "A", 4) && !FrozenPageOutCore.OwnAdd(ow, 7, "A", 4) && ow[7].Count == 1, "OwnAdd: first note true, same type once");
            foreach (string t in new string[] { "B", "C", "D", "E" }) FrozenPageOutCore.OwnAdd(ow, 7, t, 4);
            Check(ow[7].Count == 4 && ow[7][0] == "A" && !ow[7].Contains("E"), "OwnAdd: at most 4 owner types per kid, the first kept");
            Check(FrozenPageOutCore.kOwnPerKid == 4, "4 owner types per kid");
            Check(FrozenPageOutCore.AnyOwner(new List<string> { "A", "B" }, delegate (string t) { return t == "B"; }) && !FrozenPageOutCore.AnyOwner(new List<string> { "A" }, delegate (string t) { return t == "B"; }) && !FrozenPageOutCore.AnyOwner<string>(null, delegate (string t) { return true; }), "AnyOwner: any owner type, null none");
            // O2: a threaded object refuses the reset pass whatever its name; a named class still refuses unthreaded
            Check(FrozenPageOutCore.ResetExcluded(new string[] { "ModBirdThing", "GameObject" }, true), "O2: a threaded mod class is excluded");
            Check(!FrozenPageOutCore.ResetExcluded(new string[] { "Chair", "GameObject" }, false) && FrozenPageOutCore.ResetExcluded(new string[] { "CowPlant", "GameObject" }, false), "O2: unthreaded = the named list");
            // O3-b: a game destroy after the drop start that is no cascade goes to the kill list, not found; before the drop start still found
            {
                List<ulong> kd = new List<ulong>(), fd = new List<ulong>();
                int[] fl = { 0, 0, 0, 0, 0 }; ulong[] ix = { 0x100, 0x101, 0x102, 0x102, 0x101 };
                bool ok3 = FrozenPageOutCore.GameCensus(0, 1, 5, delegate (int q) { return fl[q]; }, delegate (int q) { return ix[q]; }, Ids(5, 0x100), delegate (ulong id) { return id == 0x101; }, kd, fd);
                Check(ok3 && fd.Count == 1 && fd[0] == 0x100, "O3-b: a game destroy before the drop start stays a FAIL");
                Check(kd.Count == 1 && kd[0] == 0x102, "O3-b: a non-cascade game destroy after the drop start is killed after the page-in, once");
                Check(FrozenPageOutCore.EndCheck(0x7D6F001A00D62480, Ids(5, 0x100), new List<ulong>(), new List<ulong>()).Ok, "O3-b: a kill-list id alone does not FAIL the end check");
                List<ulong> fd2 = new List<ulong>();
                FrozenPageOutCore.GameCensus(0, 1, 5, delegate (int q) { return fl[q]; }, delegate (int q) { return ix[q]; }, Ids(5, 0x100), null, null, fd2);
                Check(fd2.Count == 3, "O3-b: no kill list = the plain S4 rule (every game destroy found)");
                List<string> kl = FrozenPageOutCore.KillLines(0x7D6F001A00D62480, new List<ulong> { 0x102, 0x103 });
                Check(kl.Count == 1 && kl[0] == "recloud: frozen-check lot=0x7D6F001A00D62480 kill-after-pagein=[0000000000000102,0000000000000103]", "O3-b kill line: " + kl[0]);
                Check(new System.Text.RegularExpressions.Regex(@"^recloud: frozen-check lot=0x[0-9A-F]{16} kill-after-pagein\+?=\[[0-9A-F]{16}(,[0-9A-F]{16})*\]$").IsMatch(kl[0]) && !kl[0].Contains("FAIL"), "O3-b kill line is no FAIL line");
                List<ulong> many = Ids(60, 0x1000);
                List<string> kl2 = FrozenPageOutCore.KillLines(1, many);
                bool kUnder = true; foreach (string l in kl2) if (l.Length > FrozenPageOutCore.kLineMax) kUnder = false;
                Check(kl2.Count > 1 && kUnder && kl2[1].Contains("kill-after-pagein+=["), "O3-b kill line split under the cap");
            }
            // O4 handle snapshot: from its own start, the freeze at the earliest, unseen = 0
            Check(FrozenPageOutCore.HandleDt(900, 400, true, 400) == 500 && FrozenPageOutCore.HandleDt(900, 400, true, 700) == 200, "O4: from the freeze or its own later start");
            Check(FrozenPageOutCore.HandleDt(900, 400, true, 100) == 500, "O4: a start before the freeze counts from the freeze");
            Check(FrozenPageOutCore.HandleDt(900, 400, false, 0) == 0 && FrozenPageOutCore.HandleDt(300, 400, true, 400) == 0, "O4: unseen handle 0, no negative shift");
        if (sFail == 0) Console.WriteLine("frozenpageout core ok");
        return sFail == 0 ? 0 : 1;
    }
}
