using System;
using System.Collections.Generic;
using Ts3Fixes;

// Offline check of the Sim-blocked unload rules (mods/ts3fixes/src/UnloadDesimCore.cs, docs/370 §42).
static class UnloadDesimTest
{
    static int fails;
    static void Eq(object want, object got, string what) { if (!Equals(want, got)) { fails++; Console.WriteLine("FAIL " + what + ": want " + want + " got " + got); } }
    static object Try(Func<object> f) { try { return f(); } catch (Exception x) { return "threw " + x.GetType().Name; } }

    static CloudedCore.LotFacts NpcHome()
    {
        CloudedCore.LotFacts f = new CloudedCore.LotFacts();
        f.WorldLot = f.ActiveLot = f.HouseholdHome = f.HouseholdProperty = f.Houseboat = f.HouseholdNear = f.CameraNear = CloudedCore.kNo;
        f.ScriptRefers = f.FutureWorld = f.PurchasableVenue = f.UntaggedVenue = f.TombOrShell = CloudedCore.kNo;
        f.HouseholdKnown = CloudedCore.kYes;
        f.SimsOn = f.SimRefers = f.Residential = f.Occupied = CloudedCore.kYes;   // NPC residents at home (docs/370 §23)
        f.Objects = 40; f.ObjectsScanned = CloudedCore.kYes;
        return f;
    }

    class ResetException : Exception { }
    static int Main()
    {
        // a destroyed save task goes through the household make passes, not counted as a lost Sim
        for (int k = 0; k < 3; k++)
        {
            bool passed = false;
            UnloadDesimCore.SaveAct die = delegate { throw new ResetException(); };
            try
            {
                if (k == 0) UnloadDesimCore.HouseholdMake(new ulong[] { 1 }, delegate { return UnloadDesimCore.kHhMake; }, die);
                else UnloadDesimCore.HouseholdFix(1, delegate { return UnloadDesimCore.kHhMake; }, k == 1 ? die : delegate { }, k == 2 ? die : delegate { }, delegate { return true; });
            }
            catch (ResetException) { passed = true; }
            if (!passed) { Console.WriteLine("FAIL reset swallowed " + k); return 1; }
        }
        // mark / live rules: the four NPC-home rules lift only with DesimClear = yes
        CloudedCore.LotFacts f = NpcHome();
        Eq(CloudedCore.kSimsOn, CloudedCore.Decide(f, true), "stub off: Sim on lot refuses");
        f.DesimClear = CloudedCore.kYes;
        Eq(CloudedCore.kCloudable, CloudedCore.Decide(f, true), "stub clear: NPC home cloudable");
        Eq(0, CloudedCore.AllReasons(f, true).Count, "AllReasons agrees");
        f.CameraNear = CloudedCore.kYes;
        Eq(CloudedCore.kCameraNear, CloudedCore.Decide(f, true), "other rules still hold");
        f = NpcHome(); f.DesimClear = CloudedCore.kYes; f.HouseholdHome = CloudedCore.kYes;
        Eq(CloudedCore.kHome, CloudedCore.Decide(f, true), "household home never lifted");
        f = NpcHome(); f.DesimClear = CloudedCore.kYes; f.ScriptRefers = CloudedCore.kYes;
        Eq(CloudedCore.kScriptRefers, CloudedCore.Decide(f, true), "role/situation not lifted");
        f = NpcHome(); f.DesimClear = CloudedCore.kUnknown;
        Eq(CloudedCore.kSimsOn, CloudedCore.Decide(f, true), "unknown clear = not lifted");
        // re-cloud (D10): the same lift in RecloudDecide, also only with DesimClear = yes
        f = NpcHome(); f.SelectedNear = f.ObjectsInUse = f.OpenInteractions = f.PendingRoutes = CloudedCore.kNo;
        Eq(CloudedCore.kOccupied, CloudedCore.RecloudDecide(f), "re-cloud: stub off: occupied NPC home refused");
        f.DesimClear = CloudedCore.kYes;
        Eq(CloudedCore.kCloudable, CloudedCore.RecloudDecide(f), "re-cloud: stub clear: NPC home cloudable");

        // per-Sim: household / selected never touched, unknown scope = household
        Eq(UnloadDesimCore.kKeep, UnloadDesimCore.Classify(true, true, true, false, false, false, false), "household Sim on lot keeps the lot");
        Eq(UnloadDesimCore.kKeep, UnloadDesimCore.Classify(false, false, true, false, false, false, false), "unknown scope counts as household");
        Eq(UnloadDesimCore.kKeep, UnloadDesimCore.Classify(true, true, false, true, false, false, false), "household resident elsewhere keeps the lot");
        Eq(UnloadDesimCore.kDestroy, UnloadDesimCore.Classify(false, true, true, true, false, false, false), "unseen NPC on lot: destroy");
        Eq(UnloadDesimCore.kWalkOff, UnloadDesimCore.Classify(false, true, true, true, false, true, false), "seen NPC on lot: walk off (no wait)");
        Eq(UnloadDesimCore.kWalkOff, UnloadDesimCore.Classify(false, true, false, false, true, true, false), "seen NPC heading, before clouding: walk off");
        Eq(UnloadDesimCore.kPageIn, UnloadDesimCore.Classify(false, true, false, false, true, false, true), "heading to a clouded lot: page in");
        Eq(UnloadDesimCore.kIgnore, UnloadDesimCore.Classify(false, true, false, true, false, false, true), "NPC resident away: LotHome alone loads nothing");
        Eq(UnloadDesimCore.kIgnore, UnloadDesimCore.Classify(false, true, false, false, false, true, true), "unrelated Sim");

        List<int> a = new List<int>(new int[] { UnloadDesimCore.kDestroy, UnloadDesimCore.kWalkOff });
        Eq(true, UnloadDesimCore.LotClear(a), "walk-offs do not hold the lot");
        a.Add(UnloadDesimCore.kKeep);
        Eq(false, UnloadDesimCore.LotClear(a), "a kept Sim holds the lot");
        Eq(false, UnloadDesimCore.LotClear(new List<int>(new int[] { UnloadDesimCore.kPageIn })), "a page-in holds the lot");

        // cancel -> walk off -> de-instantiate, with the 2 s ceiling
        Eq(UnloadDesimCore.kWait, UnloadDesimCore.WalkStep(500, true, false, false, false), "seen, under ceiling: wait");
        Eq(UnloadDesimCore.kDoneDestroy, UnloadDesimCore.WalkStep(800, true, false, true, false), "unseen: destroy");
        Eq(UnloadDesimCore.kDoneFade, UnloadDesimCore.WalkStep(2000, true, false, false, false), "ceiling: EA fade");
        Eq(UnloadDesimCore.kDoneFade, UnloadDesimCore.WalkStep(10, true, false, false, true), "walk failed: EA fade");
        Eq(UnloadDesimCore.kDoneHousehold, UnloadDesimCore.WalkStep(3000, true, true, true, false), "became household: hands off");
        Eq(UnloadDesimCore.kDoneGone, UnloadDesimCore.WalkStep(100, false, false, false, false), "already gone");

        // docs/385 far hand-off: scope first, never both, exclusions, T4 age / career, seen -> stub
        Eq(UnloadDesimCore.kRefScope, UnloadDesimCore.TakeRule(false, false, 0, true, true, false, false), "household / selected / unknown scope never taken");
        Eq(UnloadDesimCore.kRefScope, UnloadDesimCore.TakeRule(false, true, 3, false, false, true, false), "scope wins over every other reason");
        Eq(UnloadDesimCore.kRefBoth, UnloadDesimCore.TakeRule(true, true, 0, true, true, false, false), "stub owns it: never both");
        Eq(UnloadDesimCore.kRefExcl, UnloadDesimCore.TakeRule(true, false, 8, true, true, false, false), "far exclusion (pregnant): stub");
        Eq(UnloadDesimCore.kRefAgeCareer, UnloadDesimCore.TakeRule(true, false, 0, false, true, false, false), "elder / teen: stub");
        Eq(UnloadDesimCore.kRefAgeCareer, UnloadDesimCore.TakeRule(true, false, 0, true, false, false, false), "Medical / LawEnforcement: stub");
        Eq(UnloadDesimCore.kRefSeen, UnloadDesimCore.TakeRule(true, false, 0, true, true, true, false), "seen: stub walks it off");
        Eq(UnloadDesimCore.kTakeOk, UnloadDesimCore.TakeRule(true, false, 0, true, true, false, false), "unseen eligible NPC: far takes it");
        // 1208n loop: an unseen NPC inside R_far + gap is FS-16's at once again (MustWake KNear) -> the stub takes it
        Eq(UnloadDesimCore.kRefSeen, UnloadDesimCore.TakeRule(true, false, 0, true, true, false, true), "unseen but near (inside R_far + gap): stub");
        Eq(UnloadDesimCore.kRefScope, UnloadDesimCore.TakeRule(false, false, 0, true, true, false, true), "near never lifts scope");
        Eq(UnloadDesimCore.kRefExcl, UnloadDesimCore.TakeRule(true, false, 8, true, true, false, true), "near after the exclusions");
        Eq(true, UnloadDesimCore.HoldStays(50001, 45000, 5000), "hold stays past R_far + gap");
        Eq(false, UnloadDesimCore.HoldStays(50000, 45000, 5000), "exactly R_far + gap: near");
        Eq(false, UnloadDesimCore.HoldStays(45000, 45000, 5000), "at R_far (MustWake wakes): near");
        Eq(false, UnloadDesimCore.HoldStays(47000, 45000, 5000), "inside the gap: near");
        Eq(UnloadDesimCore.kPendWait, UnloadDesimCore.PendStep(1, true), "fading: wait");
        Eq(UnloadDesimCore.kPendHeld, UnloadDesimCore.PendStep(0.5, false), "gone: held far");
        Eq(UnloadDesimCore.kPendHeld, UnloadDesimCore.PendStep(9, false), "gone late: still held far");
        Eq(UnloadDesimCore.kPendStub, UnloadDesimCore.PendStep(3, true), "take window over: stub");
        // docs/370 §42.4 reinstate at load
        Eq(UnloadDesimCore.kRsYes, UnloadDesimCore.Reinstate(false, false, false, false, false, false), "NPC resident, loaded home, no Sim: reinstate");
        Eq(UnloadDesimCore.kRsHasSim, UnloadDesimCore.Reinstate(true, true, true, true, true, true), "has a Sim: nothing to do");
        for (int lr = UnloadDesimCore.kRsYes; lr <= UnloadDesimCore.kRsOdd; lr++)
            Eq(lr == 3 || lr == 4 ? 0 : 1, UnloadDesimCore.LaterEnds(lr) ? 1 : 0, "later reinstate waits only for a clouded home or an away resident: " + lr);
        Eq(UnloadDesimCore.kRsScope, UnloadDesimCore.Reinstate(false, true, false, false, false, false), "household / selected / unknown scope: EA's");
        Eq(UnloadDesimCore.kRsScope, UnloadDesimCore.Reinstate(false, true, true, true, true, true), "scope wins over every other reason");
        Eq(UnloadDesimCore.kRsClouded, UnloadDesimCore.Reinstate(false, false, true, false, false, false), "clouded home: stays de-simmed");
        Eq(UnloadDesimCore.kRsAway, UnloadDesimCore.Reinstate(false, false, false, true, false, false), "away (boarding school / vacation / passport / placeholder)");
        Eq(UnloadDesimCore.kRsDead, UnloadDesimCore.Reinstate(false, false, false, false, true, false), "dead or invalid");
        Eq(UnloadDesimCore.kRsOdd, UnloadDesimCore.Reinstate(false, false, false, false, false, true), "role / genie / imaginary friend");
        Eq("clouded", UnloadDesimCore.RsName(UnloadDesimCore.kRsClouded), "reinstate reason name");
        Eq(true, UnloadDesimCore.ArmOn(true, false, false), "arm: save load in the home world (travel return included)");
        Eq(false, UnloadDesimCore.ArmOn(false, false, false), "arm: stub off");
        Eq(false, UnloadDesimCore.ArmOn(true, true, false), "arm: new game has no de-sims");
        Eq(false, UnloadDesimCore.ArmOn(true, false, true), "arm: never in a vacation / university / future world");
        Eq(UnloadDesimCore.kRtDone, UnloadDesimCore.AfterTry(true, 1), "made at the pass: done");
        Eq(UnloadDesimCore.kRtRetry, UnloadDesimCore.AfterTry(false, 1), "failed at the pass: retry next frame");
        Eq(UnloadDesimCore.kRtGiveUp, UnloadDesimCore.AfterTry(false, 2), "failed at the retry: give up (bounded)");
        Eq(UnloadDesimCore.kRtDone, UnloadDesimCore.AfterTry(true, 2), "made at the retry: done");
        Eq(" failed (retry next frame)", UnloadDesimCore.TryTail(UnloadDesimCore.kRtRetry), "retry tail");
        Eq(" failed (after retry)", UnloadDesimCore.TryTail(UnloadDesimCore.kRtGiveUp), "give-up tail");
        Eq("", UnloadDesimCore.TryTail(UnloadDesimCore.kRtDone), "done tail");
        Eq("rs 9", Try(delegate { return UnloadDesimCore.RsName(9); }), "reinstate unknown name");   // a throw: a FAIL line, not a crash
        Eq(2, UnloadDesimCore.ReasonCode("recloud"), "reason code recloud");
        Eq(0, UnloadDesimCore.ReasonCode("x"), "unknown reason 0");

        // rerun-open-1209: NRaas RecoverMissingSimTask.Allowed refused only for a de-simmed NPC whose home is clouded or far-held
        Eq(true, UnloadDesimCore.RecoverRefused(true, false, false, true, false), "recover: clouded home refused");
        Eq(true, UnloadDesimCore.RecoverRefused(true, false, false, false, true), "recover: far-held refused");
        Eq(false, UnloadDesimCore.RecoverRefused(true, false, false, false, false), "recover: loaded home, NRaas decides");
        Eq(false, UnloadDesimCore.RecoverRefused(false, false, false, true, true), "recover: stub off, NRaas decides");
        Eq(false, UnloadDesimCore.RecoverRefused(true, true, false, true, true), "recover: has a Sim, NRaas decides");
        Eq(false, UnloadDesimCore.RecoverRefused(true, false, true, true, true), "recover: household / unknown scope, NRaas decides");
        Eq(true, UnloadDesimCore.RecoverReturnRefused(true, true, false, false, false, 100, 101), "recover-return: waiting NPC refused");
        Eq(false, UnloadDesimCore.RecoverReturnRefused(true, true, false, false, false, 101, 101), "recover-return: deadline passed (returned or waiting), allowed");
        Eq(false, UnloadDesimCore.RecoverReturnRefused(true, true, false, false, false, 100, 0), "recover-return: no entry (never removed, or gave up), allowed");
        Eq(false, UnloadDesimCore.RecoverReturnRefused(true, true, true, false, false, 100, 101), "recover-return: household / unknown scope allowed");
        Eq(false, UnloadDesimCore.RecoverReturnRefused(true, false, false, false, false, 100, 101), "recover-return: desim-return off, old behaviour");
        Eq(false, UnloadDesimCore.RecoverReturnRefused(false, true, false, false, false, 100, 101), "recover-return: stub off, old behaviour");
        Eq(false, UnloadDesimCore.RecoverReturnRefused(true, true, false, true, true, 100, 101), "recover-return: Overwatch, Sim has a body, allowed (a refusal destroys it)");
        Eq(true, UnloadDesimCore.RecoverReturnRefused(true, true, false, true, false, 100, 101), "recover-return: Overwatch, no body, refused");
        Eq(true, UnloadDesimCore.RecoverReturnRefused(true, true, false, false, true, 100, 101), "recover-return: ErrorTrap, body built since it queued, refused");
        // desimhome forcing: re-cloud a gone NPC's loaded home
        Eq(UnloadDesimCore.kHfYes, UnloadDesimCore.HomeForce(false, false, true, false, false), "homeforce: yes");
        Eq(UnloadDesimCore.kHfHasSim, UnloadDesimCore.HomeForce(true, true, false, true, true), "homeforce: has Sim first");
        Eq(UnloadDesimCore.kHfScope, UnloadDesimCore.HomeForce(false, true, true, false, false), "homeforce: scope");
        Eq(UnloadDesimCore.kHfNoHome, UnloadDesimCore.HomeForce(false, false, false, false, false), "homeforce: no home");
        Eq(UnloadDesimCore.kHfOut, UnloadDesimCore.HomeForce(false, false, true, true, false), "homeforce: home already out");
        Eq(UnloadDesimCore.kHfTried, UnloadDesimCore.HomeForce(false, false, true, false, true), "homeforce: tried once");

        // docs/410 S3: clouding takes wake on the clouding radius (250 m), others on R_far (300 / 450 m)
        Eq(25000, UnloadDesimCore.WakeCm(true, true, 30000, 25000), "S3: no-placeholder hold, switch on: clouding radius");
        Eq(45000, UnloadDesimCore.WakeCm(false, true, 45000, 25000), "S3: placeholder hold keeps R_far");
        Eq(45000, UnloadDesimCore.WakeCm(true, false, 45000, 25000), "S3: switch off keeps R_far");
        Eq(false, UnloadDesimCore.HoldStays(24900, UnloadDesimCore.WakeCm(true, true, 30000, 25000), 0), "S3: 249 m near");
        Eq(true, UnloadDesimCore.HoldStays(25100, UnloadDesimCore.WakeCm(true, true, 30000, 25000), 0), "S3: 251 m far");
        Eq(false, UnloadDesimCore.HoldStays(44900, UnloadDesimCore.WakeCm(true, false, 45000, 25000), 0), "S3 off: 449 m near (R_far 450)");
        Eq(true, UnloadDesimCore.HoldStays(45100, UnloadDesimCore.WakeCm(true, false, 45000, 25000), 0), "S3 off: 451 m far");
        // docs/410 S4: visitor held at home
        Eq(true, UnloadDesimCore.HoldAtHome(true, 7, 9), "S4: home elsewhere: at home");
        Eq(false, UnloadDesimCore.HoldAtHome(true, 0, 9), "S4: homeless: spot");
        Eq(false, UnloadDesimCore.HoldAtHome(true, 9, 9), "S4: resident of the lot: spot");
        Eq(false, UnloadDesimCore.HoldAtHome(false, 7, 9), "S4: off: spot");
        // docs/370 §10.2 + docs/410 S6: NPC homes on the save defer list
        CloudedCore.LotFacts n = NpcHome(); n.SimsOn = n.SimRefers = CloudedCore.kNo;
        Eq(true, UnloadDesimCore.NpcHomeLift(true, true, n), "npc lift: empty NPC home, gate open");
        Eq(false, UnloadDesimCore.NpcHomeLift(true, false, n), "npc lift: gate closed");
        Eq(false, UnloadDesimCore.NpcHomeLift(false, true, n), "npc lift: switch off");
        Eq(false, UnloadDesimCore.NpcHomeLift(true, true, null), "npc lift: no facts");
        string[] facts = { "Residential", "Occupied", "HouseholdKnown", "HouseholdHome", "HouseholdProperty", "ActiveLot", "SimsOn", "SimRefers" };
        foreach (string fn in facts)
        {
            System.Reflection.FieldInfo fi = typeof(CloudedCore.LotFacts).GetField(fn);
            int keep = (int)fi.GetValue(n);
            fi.SetValue(n, CloudedCore.kUnknown); Eq(false, UnloadDesimCore.NpcHomeLift(true, true, n), "npc lift: " + fn + " unknown refuses");
            fi.SetValue(n, keep == CloudedCore.kYes ? CloudedCore.kNo : CloudedCore.kYes); Eq(false, UnloadDesimCore.NpcHomeLift(true, true, n), "npc lift: " + fn + " flipped refuses");
            fi.SetValue(n, keep);
        }
        Eq(true, UnloadDesimCore.HoldAtLoad(true, UnloadDesimCore.kRsYes, true, true, true), "hold at load: all yes");
        Eq(false, UnloadDesimCore.HoldAtLoad(false, UnloadDesimCore.kRsYes, true, true, true), "hold at load: home loaded");
        Eq(false, UnloadDesimCore.HoldAtLoad(true, UnloadDesimCore.kRsScope, true, true, true), "hold at load: household / unknown scope never");
        Eq(false, UnloadDesimCore.HoldAtLoad(true, UnloadDesimCore.kRsAway, true, true, true), "hold at load: away keeps its answer");
        Eq(false, UnloadDesimCore.HoldAtLoad(true, UnloadDesimCore.kRsYes, false, true, true), "hold at load: switch off");
        Eq(false, UnloadDesimCore.HoldAtLoad(true, UnloadDesimCore.kRsYes, true, false, true), "hold at load: gate closed");
        Eq(false, UnloadDesimCore.HoldAtLoad(true, UnloadDesimCore.kRsYes, true, true, false), "hold at load: age / career refused");
        {
        // pre-save make (docs/handoff/desimsave-1211.md): 1 far, 2 stub-faded, 3 household, 4 both lists, 5 both lists and cannot be made
        System.Collections.Generic.Dictionary<ulong, bool> has = new System.Collections.Generic.Dictionary<ulong, bool>();
        List<ulong> tried = new List<ulong>(); int tries5 = 0;
        UnloadDesimCore.SaveCount sc = UnloadDesimCore.SaveMake(new ulong[] { 1, 3, 4, 5 }, new ulong[] { 2, 4, 5 },
            delegate (ulong id) { return UnloadDesimCore.SaveDecide(has.ContainsKey(id), id == 3, false, false, false); },
            delegate (ulong id, int t) { tried.Add(id); if (id == 5) { tries5++; return false; } if (id == 2 && t == 1) return false; has[id] = true; return true; });
        Eq(4, sc.Held, "save: held (4 once, household not)"); Eq(3, sc.Made, "save: made"); Eq(1, sc.Refused, "save: refused"); Eq(1, sc.Left, "save: read back");
        Eq(true, has.ContainsKey(2), "save: second group made, on the retry"); Eq(false, tried.Contains(3), "save: household never touched"); Eq(3, tries5, "save: three tries");
        Eq(1, sc.Skip[UnloadDesimCore.kRsScope], "save: household counted as scope");
        foreach (bool sleeps in new[] { true, false })
        {
            // one description, as in the game: link 0 = none, n = body n. A failed body is disposed at the next tick and clears the link, whatever it is by then
            string w = sleeps ? "" : " (no wait possible)";
            int link = 0, body = 0, waits = 0, watched = 0, newest = 0; bool breaks = false, waiting = false, alive = true;
            Action tick = delegate { if (waiting) { waiting = false; link = 0; } };
            UnloadDesimCore.SaveBuilds b = new UnloadDesimCore.SaveBuilds();
            Func<bool> build = delegate
            {
                return b.Build(delegate { body++; if (breaks) { waiting = true; return false; } link = newest = body; return true; }, delegate { waits++; if (sleeps) tick(); },
                    delegate { return link != 0; }, delegate { if (!alive) return false; link = newest; return true; }, delegate { watched = newest; });
            };
            Eq(true, build(), "save build: good" + w); Eq(0, waits + watched, "save build: a good one costs no wait" + w);
            link = 0; breaks = true;
            Eq(false, build(), "save build: failed" + w); Eq(1, waits, "save build: a failed one is waited for" + w); Eq(!sleeps, waiting, "save build: its Dispose" + w);
            breaks = false;
            Eq(true, build(), "save build: the next one" + w); Eq(3, link, "save build: linked to the good body" + w); Eq(3, watched, "save build: and watched" + w); Eq(2, waits, "save build: waited again" + w);
            // the Dispose of an earlier build comes during the wait
            link = 0; waiting = true;
            Eq(true, build(), "save build: late cleanup" + w); Eq(4, link, "save build: linked again" + w); Eq(4, watched, "save build: the watch has the new body" + w);
            link = 0; waiting = true; alive = false;
            Eq(!sleeps, build(), "save build: the good body died too" + w);
        }
        {
        // travel save rounds: a frame before every round, only the still-missing ones tried, stops when all are built or no yield
        int waits = 0; List<ulong> triedR = new List<ulong>(), lost = new List<ulong> { 1, 2 };
        List<ulong> madeR = UnloadDesimCore.SaveRounds(lost, delegate { waits++; return true; },
            delegate (ulong id, int t) { triedR.Add(id); return id == 1 && waits == 2; });
        Eq(1, madeR.Count, "save rounds: built in a later round"); Eq(1, lost.Count, "save rounds: the other stays lost");
        Eq(UnloadDesimCore.kSaveRounds, waits, "save rounds: a frame each, bounded"); Eq(5, triedR.Count, "save rounds: a built one is not tried again");
        waits = 0; triedR.Clear();
        Eq(0, UnloadDesimCore.SaveRounds(lost, delegate { return false; }, delegate (ulong id, int t) { triedR.Add(id); return true; }).Count, "save rounds: no yield, nothing");
        Eq(0, triedR.Count, "save rounds: no yield, no build");
        }
        {
        // S2: a removed Sim that cannot be read is never made and never skipped; one that reads again on the read-back is judged by that
        int reads = 0; bool madeIt = false;
        UnloadDesimCore.SaveCount su = UnloadDesimCore.SaveMake(new ulong[] { 1 }, new ulong[] { 2, 3 },
            delegate (ulong id) { return id == 1 ? UnloadDesimCore.kRsUnsure : id == 2 ? UnloadDesimCore.kRsScope : reads++ == 0 ? UnloadDesimCore.kRsUnsure : UnloadDesimCore.kRsHasSim; },
            delegate (ulong id, int t) { madeIt = true; return true; });
        Eq(false, madeIt, "save unsure: not made"); Eq(1, su.Left, "save unsure: left over"); Eq(1ul, su.Lost.Count > 0 ? su.Lost[0] : 0ul, "save unsure: named"); Eq(2, su.Skip[UnloadDesimCore.kRsUnsure], "save unsure: counted");
        }
        {
        // A1: 1 made, 2 make gives no Sim, 3 make throws, 4 still doomed, 5 still fades, 6 NPC, 7 away, 8 the claim throws, 9 has its Sim
        System.Collections.Generic.Dictionary<ulong, bool> hs = new System.Collections.Generic.Dictionary<ulong, bool>(); hs[9] = true;
        List<ulong> mk = new List<ulong>();
        UnloadDesimCore.SaveRule claim = delegate (ulong id) { if (id == 8) throw new Exception(); return UnloadDesimCore.HouseholdClaim(id != 6, id == 5, id == 4, id == 5 || hs.ContainsKey(id), id == 7, false); };
        UnloadDesimCore.SaveAct act = delegate (ulong id) { mk.Add(id); if (id == 3) throw new Exception(); if (id != 2) hs[id] = true; };
        List<ulong> lost = UnloadDesimCore.HouseholdMake(new ulong[] { 1, 2, 3, 4, 5, 6, 7, 8, 9 }, claim, act);
        Eq("2,3,4,5,8", string.Join(",", lost.ConvertAll(x => x.ToString()).ToArray()), "household save: who the file would miss");
        Eq("1,2,3", string.Join(",", mk.ConvertAll(x => x.ToString()).ToArray()), "household save: only a missing member is made, once");
        Eq(0, UnloadDesimCore.HouseholdMake(new ulong[] { 1, 6, 7, 9 }, claim, act).Count, "household save: all fine, nothing refused");
        }
        {
        // hhbodiless: hasSim is the claim's only state here, so a step "works" by setting it
        foreach (bool home in new[] { true, false })
        {
            bool body = false; List<string> ran = new List<string>();
            UnloadDesimCore.SaveRule claim = delegate (ulong id) { return UnloadDesimCore.HouseholdClaim(true, false, false, body, false, false); };
            UnloadDesimCore.SaveAct ok = delegate (ulong id) { ran.Add("ok"); body = true; };
            UnloadDesimCore.SaveAct bad = delegate (ulong id) { ran.Add("bad"); throw new Exception(); };
            UnloadDesimCore.SaveAct reset = home ? ok : null;
            int asked = 0;
            UnloadDesimCore.SaveAsk no = delegate { asked++; return false; }, yes = delegate { asked++; return true; };
            string w = home ? " (home)" : " (no home)";
            Eq(UnloadDesimCore.kHbRepaired, UnloadDesimCore.HouseholdFix(1, claim, ok, reset, no), "hhbodiless: repair works" + w);
            Eq(UnloadDesimCore.kHbFine, UnloadDesimCore.HouseholdFix(1, claim, ok, reset, yes), "hhbodiless: body its Sim" + w);
            Eq("ok", string.Join(",", ran.ToArray()), "hhbodiless: no second body" + w);
            Eq(0, asked, "hhbodiless: the copy is not asked for a Sim that has or gets its body" + w);
            body = false; ran.Clear();
            Eq(home ? UnloadDesimCore.kHbNeedCopy : UnloadDesimCore.kHbLost, UnloadDesimCore.HouseholdFix(1, claim, bad, reset, no), "hhbodiless: repair fails, no copy" + w);
            Eq("bad", string.Join(",", ran.ToArray()), "hhbodiless: no reset before the copy" + w);
            ran.Clear();
            Eq(home ? UnloadDesimCore.kHbReset : UnloadDesimCore.kHbLost, UnloadDesimCore.HouseholdFix(1, claim, bad, reset, yes), "hhbodiless: repair fails, copy there" + w);
            Eq(home ? "bad,ok" : "bad", string.Join(",", ran.ToArray()), "hhbodiless: each step once" + w);
            Eq(home ? 2 : 0, asked, "hhbodiless: the copy is asked once a failed repair, only with a reset" + w);
        }
        Eq(UnloadDesimCore.kHbLost, UnloadDesimCore.HouseholdFix(1, id => UnloadDesimCore.kHhMake, id => { }, id => { }, () => true), "hhbodiless: both fail");
        const int F = UnloadDesimCore.kHbFine, P = UnloadDesimCore.kHbRepaired, R = UnloadDesimCore.kHbReset, N = UnloadDesimCore.kHbNeedCopy, L = UnloadDesimCore.kHbLost;
        Eq(false, UnloadDesimCore.HbCopy(new int[0]) || UnloadDesimCore.HbCopy(new[] { F, P, R }), "hhbodiless: no copy when nobody waits");
        Eq(true, UnloadDesimCore.HbCopy(new[] { N }) && UnloadDesimCore.HbCopy(new[] { F, N, P, N, R }), "hhbodiless: a copy when every Sim left waits for it");
        Eq(false, UnloadDesimCore.HbCopy(new[] { N, L }) || UnloadDesimCore.HbCopy(new[] { L, N }) || UnloadDesimCore.HbCopy(new[] { L }), "hhbodiless: no copy when one is lost for good");
        foreach (bool hb in new[] { false, true })
            foreach (bool noHome in new[] { false, true })
                foreach (bool dead in new[] { false, true })
                {
                    int read = 0;
                    string w = " hb=" + hb + " noHome=" + noHome + " gone=" + dead;
                    Eq(noHome && !hb || dead, UnloadDesimCore.HhSkip(hb, noHome, delegate { read++; return dead; }), "household skip" + w);
                    Eq(noHome && !hb ? 0 : 1, read, "household skip: switch off and no home reads nothing else" + w);
                }
        // a trip or town move is written anyway, with the warning
        Eq(true, UnloadDesimCore.HbWarnText("Ann").Contains("Ann") && UnloadDesimCore.HbWarnText("Ann").Contains("saving anyway"), "hhbodiless: the warning names the Sim");
        Eq(true, UnloadDesimCore.HbRefuseText("Ann", true).Contains("previous save is intact"), "hhbodiless: intact is said");
        Eq(false, UnloadDesimCore.HbRefuseText("Ann", false).Contains("intact"), "hhbodiless: intact is not said without the file");
        }
        // G2 (docs/handoff/far-gap-fix-1213.md): the save's scope with no active household
        Eq(false, UnloadDesimCore.SaveScope(true, false, false, true), "save scope: no active household, an NPC with a household is ours to make");
        Eq(true, UnloadDesimCore.SaveScope(true, true, false, false), "save scope: no active household, no description = unknown");
        Eq(true, UnloadDesimCore.SaveScope(true, false, true, false), "save scope: no active household, no household = unknown");
        Eq(true, UnloadDesimCore.SaveScope(false, false, false, true), "save scope: active household, IsPlayerDesc decides (household)");
        Eq(false, UnloadDesimCore.SaveScope(false, false, false, false), "save scope: active household, IsPlayerDesc decides (NPC)");
        Eq(false, UnloadDesimCore.SaveScope(false, false, true, false), "save scope: active household, only IsPlayerDesc is asked");
        {
        // the whole G2 case: 3 NPCs we removed, nobody played. Before the fix all three answered scope and the save was written without them
        System.Collections.Generic.Dictionary<ulong, bool> has2 = new System.Collections.Generic.Dictionary<ulong, bool>();
        UnloadDesimCore.SaveCount s2 = UnloadDesimCore.SaveMake(new ulong[] { 1 }, new ulong[] { 2, 3 },
            delegate (ulong id) { return UnloadDesimCore.SaveDecide(has2.ContainsKey(id), UnloadDesimCore.SaveScope(true, false, id == 3, true), false, false, false); },
            delegate (ulong id, int t) { has2[id] = true; return true; });
        Eq(2, s2.Made, "save scope: both NPCs with a household made on the choose-a-household screen"); Eq(1, s2.Skip[UnloadDesimCore.kRsScope], "save scope: the one with no household stays unknown"); Eq(0, s2.Left, "save scope: none left");
        }
        // G1: our placeholder on a lot that pages out
        Eq(UnloadDesimCore.kPhTake, UnloadDesimCore.PlaceholderOnUnload(true, true, false), "placeholder unload: live on the lot, NPC = take");
        Eq(UnloadDesimCore.kPhKeep, UnloadDesimCore.PlaceholderOnUnload(true, true, true), "placeholder unload: household or unknown scope keeps the lot");
        Eq(UnloadDesimCore.kPhNone, UnloadDesimCore.PlaceholderOnUnload(true, false, false), "placeholder unload: on another lot");
        Eq(UnloadDesimCore.kPhNone, UnloadDesimCore.PlaceholderOnUnload(false, true, false), "placeholder unload: already destroyed");
        Eq(UnloadDesimCore.kPhNone, UnloadDesimCore.PlaceholderOnUnload(true, false, true), "placeholder unload: a household record elsewhere does not keep this lot");
        // G1 belt: exactType, descKnown, oursLive, ageUpNamed, hasSim, hasRecord, player
        Eq(true, UnloadDesimCore.PlaceholderOrphan(true, true, false, false, true, false, false), "orphan: beside a live Sim");
        Eq(true, UnloadDesimCore.PlaceholderOrphan(true, true, false, false, false, true, false), "orphan: came back at a page-in, a record of ours holds the description");
        Eq(false, UnloadDesimCore.PlaceholderOrphan(false, true, false, false, true, false, false), "orphan: ChildPlaceholder is EA's");
        Eq(false, UnloadDesimCore.PlaceholderOrphan(true, false, false, false, true, true, false), "orphan: no description = unknown");
        Eq(false, UnloadDesimCore.PlaceholderOrphan(true, true, true, false, false, true, false), "orphan: the object our record holds");
        Eq(false, UnloadDesimCore.PlaceholderOrphan(true, true, false, true, true, false, false), "orphan: EA's age-up names it");
        Eq(false, UnloadDesimCore.PlaceholderOrphan(true, true, false, false, false, false, false), "orphan: no Sim and no record, the placeholder is all there is");
        Eq(false, UnloadDesimCore.PlaceholderOrphan(true, true, false, false, true, true, true), "orphan: household, selected, unknown scope left");
        Eq(UnloadDesimCore.kRsAway, UnloadDesimCore.SaveDecide(false, false, true, false, false), "save: boarding school is EA's");
        Eq(UnloadDesimCore.kRsDead, UnloadDesimCore.SaveDecide(false, false, false, true, false), "save: dead is EA's");
        Eq(UnloadDesimCore.kRsOdd, UnloadDesimCore.SaveDecide(false, false, false, false, true), "save: pool / role is EA's");
        Eq(true, UnloadDesimCore.SaveStepGoesOn(0, 0, 0, 0), "save step threw, nothing of ours: goes on");
        for (int i = 0; i < 4; i++) Eq(false, UnloadDesimCore.SaveStepGoesOn(i == 0 ? 1 : 0, i == 1 ? 1 : 0, i == 2 ? 1 : 0, i == 3 ? 1 : 0), "save step threw with claim kind " + i + ": refused");
        Eq(true, UnloadDesimCore.SaveResume(true, false, false, true, false), "resume: far"); Eq(true, UnloadDesimCore.SaveResume(true, false, false, false, true), "resume: home out");
        Eq(false, UnloadDesimCore.SaveResume(true, false, false, false, false), "resume: home in"); Eq(false, UnloadDesimCore.SaveResume(true, true, false, true, true), "resume: household");
        Eq(false, UnloadDesimCore.SaveResume(true, false, true, true, true), "resume: seen"); Eq(false, UnloadDesimCore.SaveResume(false, false, false, true, true), "resume: not our Sim");
        Eq("tie", UnloadDesimCore.CensusWhy(4, "tie", false, true, true, true, true), "census: exclusion first"); Eq("age", UnloadDesimCore.CensusWhy(0, "none", false, false, true, true, true), "census: age");
        Eq("career", UnloadDesimCore.CensusWhy(0, "none", true, false, true, true, true), "census: career"); Eq("homeNear", UnloadDesimCore.CensusWhy(0, "none", true, true, false, true, true), "census: home near");
        Eq("seen", UnloadDesimCore.CensusWhy(0, "none", true, true, true, true, false), "census: seen"); Eq("near", UnloadDesimCore.CensusWhy(0, "none", true, true, false, true, false), "census: near");
        Eq("homeNear", UnloadDesimCore.CensusWhy(0, "none", true, true, false, false, true), "census: out, home near"); Eq("eligible", UnloadDesimCore.CensusWhy(0, "none", true, true, false, false, false), "census: eligible");
        Eq(7UL, UnloadDesimCore.NpcPick(7, true, 9), "farnpc: the prepared home is the pick"); Eq(9UL, UnloadDesimCore.NpcPick(7, false, 9), "farnpc: a prepared home that went, the ranked pick");
        Eq(9UL, UnloadDesimCore.NpcPick(0, true, 9), "farnpc: nothing prepared, the ranked pick"); Eq(0UL, UnloadDesimCore.NpcPick(0, false, 0), "farnpc: no home at all");
        Eq(true, UnloadDesimCore.PlaceHomeOk(true, false, false, true), "farnpc: an accepted NPC home is taken"); Eq(false, UnloadDesimCore.PlaceHomeOk(true, false, false, false), "farnpc: a refused home is never taken (no fallback)");
        Eq(false, UnloadDesimCore.PlaceHomeOk(true, true, false, true), "farnpc: the household home never"); Eq(false, UnloadDesimCore.PlaceHomeOk(true, false, true, true), "farnpc: unknown scope counts as household"); Eq(false, UnloadDesimCore.PlaceHomeOk(false, false, false, true), "farnpc: no NPC home");
        Eq(2, UnloadDesimCore.kPlacePasses, "farnpc: two passes"); Eq(true, UnloadDesimCore.PlaceTakes(0, true), "farnpc: career first"); Eq(false, UnloadDesimCore.PlaceTakes(0, false), "farnpc: no career waits for pass 1"); Eq(true, UnloadDesimCore.PlaceTakes(1, false), "farnpc: then anyone");
        Eq(true, UnloadDesimCore.LaterReady(true, false, false), "later: ready"); Eq(false, UnloadDesimCore.LaterReady(false, false, false), "later: no native answer");
        Eq(false, UnloadDesimCore.LaterReady(true, true, false), "later: sliced page-in"); Eq(false, UnloadDesimCore.LaterReady(true, false, true), "later: checks pending");

        }

        // docs/handoff/desim-return-1212.md: the return of the NPCs the stub removed
        Eq(true, UnloadDesimCore.RetClaim(false, false, 0, true), "ret claim: listed"); Eq(true, UnloadDesimCore.RetClaim(false, false, 2, true), "ret claim: two failed tries, one left");
        Eq(false, UnloadDesimCore.RetClaim(true, false, 0, true), "ret claim: far-Sim's"); Eq(false, UnloadDesimCore.RetClaim(false, true, 0, true), "ret claim: listed once");
        Eq(false, UnloadDesimCore.RetClaim(false, false, 3, true), "ret claim: three tries used"); Eq(false, UnloadDesimCore.RetClaim(false, false, 0, false), "ret claim: household / dead / odd");
        Eq(UnloadDesimCore.kRsYes, UnloadDesimCore.RetDecide(false, false, false, false, false), "ret decide: yes");
        Eq(UnloadDesimCore.kRsClouded, UnloadDesimCore.RetDecide(false, false, true, false, false), "ret decide: home out");
        Eq(UnloadDesimCore.kRsHasSim, UnloadDesimCore.RetDecide(true, false, true, false, false), "ret decide: already remade");
        Eq(UnloadDesimCore.kRsScope, UnloadDesimCore.RetDecide(false, true, true, false, false), "ret decide: household, home out");
        Eq(UnloadDesimCore.kRsDead, UnloadDesimCore.RetDecide(false, false, true, true, false), "ret decide: dead pages no home in");
        Eq(UnloadDesimCore.kRsOdd, UnloadDesimCore.RetDecide(false, false, true, false, true), "ret decide: role pages no home in");
        foreach (int rs in new int[] { UnloadDesimCore.kRsHasSim, UnloadDesimCore.kRsScope, UnloadDesimCore.kRsAway, UnloadDesimCore.kRsDead, UnloadDesimCore.kRsOdd })
            Eq(UnloadDesimCore.kRetDrop, UnloadDesimCore.RetStep(rs, false, true, true, true, true, true), "ret step: never made: " + rs);
        int Y = UnloadDesimCore.kRsYes, C = UnloadDesimCore.kRsClouded;
        Eq(UnloadDesimCore.kRetMake, UnloadDesimCore.RetStep(Y, false, true, true, true, false, false), "ret step: make");
        Eq(UnloadDesimCore.kRetBusy, UnloadDesimCore.RetStep(Y, true, true, true, true, true, true), "ret step: home being clouded");
        Eq(UnloadDesimCore.kRetBusy, UnloadDesimCore.RetStep(C, true, true, true, true, true, true), "ret step: no page-in of a home being clouded");
        Eq(UnloadDesimCore.kRetBusy, UnloadDesimCore.RetStep(Y, false, false, true, true, true, true), "ret step: page-in not finished");
        Eq(UnloadDesimCore.kRetSeen, UnloadDesimCore.RetStep(Y, false, true, false, true, true, true), "ret step: seen");
        Eq(UnloadDesimCore.kRetRate, UnloadDesimCore.RetStep(Y, false, true, true, false, true, true), "ret step: one per pass");
        Eq(UnloadDesimCore.kRetPageIn, UnloadDesimCore.RetStep(C, false, false, false, false, true, true), "ret step: home pages in");
        foreach (bool on in new[] { false, true }) foreach (bool au in new[] { false, true }) foreach (bool pl in new[] { false, true }) foreach (bool w in new[] { false, true })
            Eq(on && !au && pl && w, UnloadDesimCore.VisitWants(on, au, pl, w), "visit wants " + on + au + pl + w);
        Eq(true, UnloadDesimCore.VisitRecord(7, 0, true), "visit record, clouded home");
        Eq(false, UnloadDesimCore.VisitRecord(7, 0, false), "visit record, home in and never wanted");
        Eq(true, UnloadDesimCore.VisitRecord(7, 7, false), "visit record, last wanted lot renews with the home in");
        Eq(false, UnloadDesimCore.VisitRecord(7, 6, false), "visit record, other lot in");
        Eq(false, UnloadDesimCore.VisitAway(false, false, false), "visit away: at home");
        Eq(true, UnloadDesimCore.VisitAway(false, true, false), "visit away: a placeholder that is not far-Sim's");
        Eq(false, UnloadDesimCore.VisitAway(false, true, true), "visit away: far-Sim's own placeholder does not count");
        Eq(true, UnloadDesimCore.VisitAway(true, true, true), "visit away: school, vacation or passport still counts");
        Eq(true, UnloadDesimCore.VisitLive(1, 2), "visit live");
        Eq(false, UnloadDesimCore.VisitLive(2, 2), "visit expired");
        Eq(true, UnloadDesimCore.VisitHome(7, 7, 0), "visit home");
        Eq(true, UnloadDesimCore.VisitHome(7, 6, 7), "visit virtual home");
        Eq(false, UnloadDesimCore.VisitHome(7, 6, 0), "visit other home");
        Eq(false, UnloadDesimCore.VisitHome(0, 0, 0), "visit nothing wanted");
        // a far-held resident: wanted pages the home in, then wakes; without a want nothing
        Eq(UnloadDesimCore.kVfPageIn, UnloadDesimCore.VisitFar(true, true, false, false, false, false), "visit far pages in");
        Eq(UnloadDesimCore.kVfWake, UnloadDesimCore.VisitFar(true, true, false, false, true, true), "visit far wakes");
        Eq(UnloadDesimCore.kVfNone, UnloadDesimCore.VisitFar(false, true, false, false, false, false), "visit far, no want: no page-in");
        Eq(UnloadDesimCore.kVfNone, UnloadDesimCore.VisitFar(false, true, false, false, true, true), "visit far, no want: no wake");
        Eq(UnloadDesimCore.kVfNone, UnloadDesimCore.VisitFar(true, false, false, false, false, false), "visit far, household or unknown");
        Eq(UnloadDesimCore.kVfNone, UnloadDesimCore.VisitFar(true, true, true, false, true, true), "visit far, has a Sim");
        Eq(UnloadDesimCore.kVfNone, UnloadDesimCore.VisitFar(true, true, false, true, false, false), "visit far, home busy");
        Eq(UnloadDesimCore.kVfNone, UnloadDesimCore.VisitFar(true, true, false, false, true, false), "visit far, not ready");
        Eq(UnloadDesimCore.kRetHome, UnloadDesimCore.RetStep(C, false, false, false, true, false, true), "ret step: keep off, waits for the home");
        Eq(UnloadDesimCore.kRetHome, UnloadDesimCore.RetStep(C, false, false, false, true, true, false), "ret step: page-in gap");
        Eq(true, UnloadDesimCore.RetLoadsHome(true, true), "ret home: a Sim we removed"); Eq(false, UnloadDesimCore.RetLoadsHome(true, false), "ret home: no Sim in the file = none in vanilla");
        Eq(false, UnloadDesimCore.RetLoadsHome(false, true), "ret home: keep off");
        Eq("wait-seen", UnloadDesimCore.RetName(UnloadDesimCore.kRetSeen), "ret name"); Eq("step 8", UnloadDesimCore.RetName(8), "ret name: unknown");

        Eq(true, UnloadDesimCore.RebuildWaits(false, 19999999), "rebuild: seen, waits"); Eq(false, UnloadDesimCore.RebuildWaits(false, 20000000), "rebuild: limit over"); Eq(false, UnloadDesimCore.RebuildWaits(true, 0), "rebuild: unseen spot");
        Eq(true, UnloadDesimCore.TakeOwnFirst(true, false, true), "own first: placeholder"); Eq(true, UnloadDesimCore.TakeOwnFirst(false, true, false), "own first: known spot on a loaded lot (venue, festival spot)");
        Eq(false, UnloadDesimCore.TakeOwnFirst(false, false, false), "own first: unknown spot"); Eq(false, UnloadDesimCore.TakeOwnFirst(false, true, true), "own first: spot on a lot that is out");
        Eq("own", UnloadDesimCore.SrcName(UnloadDesimCore.kSrcOwn), "spot source name"); Eq("footpath", UnloadDesimCore.SrcName(UnloadDesimCore.kSrcFootpath), "spot source name"); Eq("entry", UnloadDesimCore.SrcName(UnloadDesimCore.kSrcEntry), "spot source name"); Eq("least-visible", UnloadDesimCore.SrcName(UnloadDesimCore.kSrcLeast), "spot source name");
        Eq(true, UnloadDesimCore.ClaimWakes(false, false, true, false), "claim wake"); Eq(false, UnloadDesimCore.ClaimWakes(true, false, true, false), "claim wake: has a Sim"); Eq(false, UnloadDesimCore.ClaimWakes(false, true, true, false), "claim wake: world ends");
        Eq(false, UnloadDesimCore.ClaimWakes(false, false, false, false), "claim wake: scope, dead, odd"); Eq(false, UnloadDesimCore.ClaimWakes(false, false, true, true), "claim wake: away");

        Eq(0, UnloadDesimCore.TieWhy(false, false, false, false), "tie: none"); Eq(UnloadDesimCore.kTiePregnant, UnloadDesimCore.TieWhy(true, true, true, true), "tie: pregnant");
        Eq(UnloadDesimCore.kTieRomance, UnloadDesimCore.TieWhy(false, true, true, true), "tie: romance"); Eq(UnloadDesimCore.kTieGuest, UnloadDesimCore.TieWhy(false, false, true, true), "tie: guest");
        Eq(UnloadDesimCore.kTiePhone, UnloadDesimCore.TieWhy(false, false, false, true), "tie: phone");
        Eq(0, UnloadDesimCore.KeptWhy(true, true, true, 1), "kept: household on the lot"); Eq(UnloadDesimCore.kTieHeading, UnloadDesimCore.KeptWhy(true, false, false, 0), "kept: household heading there");
        Eq(UnloadDesimCore.kTieCarried, UnloadDesimCore.KeptWhy(false, true, true, 5), "kept: carried"); Eq(5, UnloadDesimCore.KeptWhy(false, true, false, 5), "kept: the tie"); Eq(0, UnloadDesimCore.KeptWhy(false, true, false, 0), "kept: older odd Sim");
        Eq("unknown", UnloadDesimCore.TieName(UnloadDesimCore.kTieUnknown), "tie names line up");

        // F5: the reserved vehicle leaves a faded Sim only when EA's dispose would park or sell it
        Eq(true, UnloadDesimCore.CarOff(true, true), "car: resident with a reserved car"); Eq(false, UnloadDesimCore.CarOff(false, true), "car: none reserved");
        Eq(false, UnloadDesimCore.CarOff(true, false), "car: no home, EA destroys it and pays nobody");

        // F9: a claim whose description the player plays now (active, fading, doomed, hasSim, skip, held)
        Eq(UnloadDesimCore.kHhNone, UnloadDesimCore.HouseholdClaim(false, true, false, true, false, false), "switch: an NPC's fade runs on");
        Eq(1000000L, UnloadDesimCore.HhRetryUs(1), "switch retry: first after 1 s");
        Eq(4000000L, UnloadDesimCore.HhRetryUs(3), "switch retry: doubles");
        Eq(60000000L, UnloadDesimCore.HhRetryUs(1000), "switch retry: ceiling 60 s, never dropped");
        Eq(false, UnloadDesimCore.HhNext(11, 10, long.MaxValue), "switch retry: waits");
        Eq(true, UnloadDesimCore.HhNext(0, 10, 5), "switch retry: a never failed claim goes before a failed one");
        Eq(false, UnloadDesimCore.HhNext(5, 10, 0), "switch retry: a failed one goes behind");
        Eq(UnloadDesimCore.kHhNone, UnloadDesimCore.HouseholdClaim(false, false, false, false, false, false), "switch: an NPC with no Sim is the return's");
        Eq(UnloadDesimCore.kHhEnd, UnloadDesimCore.HouseholdClaim(true, true, false, true, false, false), "switch: the fade of a household Sim ends");
        Eq(UnloadDesimCore.kHhEnd, UnloadDesimCore.HouseholdClaim(true, true, false, true, true, true), "switch: ends in Edit Town too, whatever the Sim");
        Eq(UnloadDesimCore.kHhWait, UnloadDesimCore.HouseholdClaim(true, true, true, true, false, false), "switch: destroyed, not disposed: waits");
        Eq(UnloadDesimCore.kHhWait, UnloadDesimCore.HouseholdClaim(true, false, true, true, false, false), "switch: doomed Sim of another path: waits");
        Eq(UnloadDesimCore.kHhMake, UnloadDesimCore.HouseholdClaim(true, false, false, false, false, false), "switch: no Sim: made at home");
        Eq(UnloadDesimCore.kHhWait, UnloadDesimCore.HouseholdClaim(true, false, false, false, false, true), "switch: no make in Edit Town / within the second");
        Eq(UnloadDesimCore.kHhNone, UnloadDesimCore.HouseholdClaim(true, false, false, false, true, false), "switch: away, dead, no home: EA's");
        Eq(UnloadDesimCore.kHhNone, UnloadDesimCore.HouseholdClaim(true, false, false, true, false, false), "switch: has a Sim that does not fade");

        // gap2-rerun4: the NPC home pick and recloud-would share one answer; household, festival and tie refusals stay
        Eq(null, UnloadDesimCore.HomeRefusal(true, false, false, true, null, null, false, ""), "home: NPC home accepted");
        Eq("active household", UnloadDesimCore.HomeRefusal(true, true, false, true, null, null, false, ""), "home: active household refused");
        Eq("not an NPC home", UnloadDesimCore.HomeRefusal(false, false, false, true, null, null, false, ""), "home: world lot / no household");
        Eq("already out", UnloadDesimCore.HomeRefusal(true, false, true, true, null, null, false, ""), "home: already clouded");
        Eq("festival", UnloadDesimCore.HomeRefusal(true, false, false, false, "festival", null, false, ""), "home: pick refusal (festival) kept");
        Eq("refused", UnloadDesimCore.HomeRefusal(true, false, false, false, null, null, false, ""), "home: pick refusal without a reason");
        Eq("a household lives here (desim kept: keep Justine Keaton; )", UnloadDesimCore.HomeRefusal(true, false, false, true, null, null, true, "keep Justine Keaton; "), "home: pregnant / unknown-scope keeper refused");
        // far-claims-tied rerun14 (12-22): a home under the refusal-release hold is not picked; it answers the hold, before any keeper
        Eq("its Sims were released after a final refusal, asked again later", UnloadDesimCore.HomeRefusal(true, false, false, true, null, "its Sims were released after a final refusal, asked again later", true, "keep Connor Frio; "), "home: released (held) home refused, before the keepers (rerun14 Connor Frio)");
        Eq("its Sims were released after a final refusal, asked again later", UnloadDesimCore.HomeRefusal(true, false, false, true, null, "its Sims were released after a final refusal, asked again later", false, ""), "home: released (held) home refused, no keepers");
        Eq("active household", UnloadDesimCore.HomeRefusal(true, true, false, true, null, "its Sims were released after a final refusal, asked again later", false, ""), "home: the household refusal comes before the hold");

        Eq(true, UnloadDesimCore.HomeInWake(true, true, 5UL, false, true), "home wake: held take, home in");
        Eq(false, UnloadDesimCore.HomeInWake(true, false, 5UL, false, true), "home wake: switch off");
        Eq(false, UnloadDesimCore.HomeInWake(true, true, 5UL, true, true), "home wake: home still out");
        Eq(false, UnloadDesimCore.HomeInWake(false, true, 5UL, false, true), "home wake: placeholder take is T4's");
        Eq(false, UnloadDesimCore.HomeInWake(true, true, 0UL, false, true), "home wake: no home");
        Eq(false, UnloadDesimCore.HomeInWake(true, true, 5UL, false, false), "home never out (refused re-cloud): no wake");
        Eq(true, UnloadDesimCore.HomeNotIn(false, true), "home wake: a paging-in home is not in");
        Eq(true, UnloadDesimCore.HomeNotIn(true, false), "home wake: a born home is not in");
        Eq(false, UnloadDesimCore.HomeNotIn(false, false), "home wake: a loaded home is in");
        // the wait ends in every case; the wake is asked again every frame, "was out" stays set. born / loading per frame:
        // page-in ok, cancelled while queued (row stays), failed (row stays), a later retry, a save flush (all activated)
        foreach (bool[] fr in new bool[][] { new bool[] { true, false, false }, new bool[] { false, true, false }, new bool[] { false, false, true } })
            Eq(fr[2], UnloadDesimCore.HomeInWake(true, true, 5UL, UnloadDesimCore.HomeNotIn(fr[0], fr[1]), true), "home wake: born / loading wait, loaded (end or flush) wakes");
        Eq(true, UnloadDesimCore.HomeNotIn(true, false), "cancelled or failed page-in: the row stays, the home is still out, the next page-in retries");
        Eq(true, UnloadDesimCore.VisitorTake(5UL, 7UL), "visitor take (other lot): counts as out");
        Eq(false, UnloadDesimCore.VisitorTake(5UL, 5UL), "take from its own home: waits for a real out");
        Eq(false, UnloadDesimCore.VisitorTake(0UL, 7UL), "homeless: no home wake");
        Eq(false, UnloadDesimCore.VisitorOut(true, false, false), "visitor take, take lot still in (re-cloud in flight): no wake (rerun11 Gus Hart)");
        Eq(true, UnloadDesimCore.VisitorOut(true, true, false), "visitor take, take lot out and its drop ended: counts as out");
        Eq(false, UnloadDesimCore.VisitorOut(false, true, false), "not a visitor take: never out by the take lot");
        Eq(false, UnloadDesimCore.VisitorOut(true, true, true), "visitor take, row written but the sliced drop still runs: no wake yet (rerun13 Molly French)");

        // recloudrefusalrelease (rerun12: home 6C11001D6BAE29A0)
        const string fin = "recloud: recloud refused lot=0x05: object 01: its current lot is another lot", rty = "recloud: recloud refused lot=0x05: a Sim walks (retry)", fly = "recloud: recloud refused lot=0x05: occupied (desim kept: desim in flight 2)";
        Eq(true, UnloadDesimCore.FinalRefusal(fin, false), "refusal: final");
        Eq(false, UnloadDesimCore.FinalRefusal(rty, false), "refusal: (retry)");
        Eq(false, UnloadDesimCore.FinalRefusal(fly, false), "refusal: in flight");
        Eq(true, UnloadDesimCore.FinalRefusal(fly, true), "refusal: in flight past the limit is final");
        Eq(false, UnloadDesimCore.FinalRefusal(null, true) || UnloadDesimCore.FinalRefusal("recloud: recloud out lot=0x05", false), "refusal: out is none");
        RefusalRelease rr = new RefusalRelease();
        rr.Taken(1, 5, 0); rr.Taken(2, 5, 0); rr.Taken(3, 6, 0);
        Eq(0, rr.Refused(5, true, rty, false, 0) + rr.Refused(5, true, fly, false, 0), "release: a retry gives nothing back");
        Eq(false, rr.Wakes(1, true, false) || rr.Holds(5, 0), "release: a retry wakes nobody, holds nothing");
        Eq(0, rr.Refused(5, false, fin, false, 0), "release: not a lot that is out");
        Eq(2, rr.Refused(5, true, fin, false, 0), "release: final gives both back");
        Eq(0, rr.Refused(5, true, fin, false, 1), "release: a second final refusal gives nothing back");
        Eq(true, rr.Wakes(1, true, false) && rr.Wakes(2, true, false) && !rr.Wakes(3, true, false), "release: only that lot's Sims");
        Eq(false, rr.Wakes(1, true, true) || rr.Wakes(1, false, false), "release: not while the home is out, not a placeholder");
        rr.Gone(1); Eq(false, rr.Wakes(1, true, false), "release: wakes once");
        rr.Taken(2, 7, 0); Eq(false, rr.Wakes(2, true, false), "release: a new take drops the old mark");
        Eq(true, rr.Holds(5, RefusalRelease.kHoldUs - 1) && !rr.Holds(5, RefusalRelease.kHoldUs) && !rr.Holds(6, 0), "release: the lot is held");
        rr.Reset(); Eq(false, rr.Holds(5, 0), "release: a world reset clears it");
        int wakes = 0;   // one hour, asked every 30 s, refused after the takes each time
        for (long t = 0; t < 3600000000L; t += 30000000L)
        {
            if (rr.Holds(5, t)) continue;
            rr.Taken(1, 5, t); rr.Refused(5, true, fin, false, t);
            if (rr.Wakes(1, true, false)) { wakes++; rr.Gone(1); }
        }
        Eq(6, wakes, "release: no wake loop (once per 10 min at most)");
        // a job that ended in "(retry)" and is not asked again
        const long st = RefusalRelease.kStaleUs;
        rr.Reset(); rr.Taken(1, 5, 0); rr.Taken(2, 5, 100); rr.Taken(3, 6, 100); rr.Refused(5, true, rty, false, 200);
        Eq(0, rr.Stale(5, true, st - 1), "stale: not before the limit");
        Eq(2, rr.Stale(5, true, st), "stale: both back, counted from the first take");
        Eq(true, rr.Wakes(1, true, false) && rr.Wakes(2, true, false) && !rr.Wakes(3, true, false) && rr.Holds(5, st), "stale: that lot's Sims, the lot is held");
        Eq(0, rr.Stale(5, true, 2 * st), "stale: once");
        Eq(1, rr.Lots().Length, "stale: only the other lot is left");
        Eq(0, rr.Stale(6, false, st + 100) + rr.Lots().Length, "stale: a lot that went out is not asked again");
        Eq(0, rr.Stale(6, true, 3 * st) + rr.Refused(6, true, fin, false, 3 * st), "stale: a lot that went out keeps its takes, also after a later page-in");
        Eq(true, !rr.Wakes(3, true, false) && rr.Lots().Length == 0, "stale: nothing left to ask");
        rr.Taken(4, 6, 4 * st); Eq(0, rr.Stale(6, true, 4 * st + 1), "stale: a new take starts a new clock");
        rr.Reset(); Eq(0, rr.Lots().Length, "stale: a world reset clears it");

        // R2: a fade that throws at any stage gives items, car and claim back; one undo step that throws does not stop the others,
        // but with the destroy alarm still on (step 0 threw) the Sim is shown again and gets nothing back
        for (int stage = 0; stage <= 5; stage++)
            for (int bad = -1; bad < 5; bad++)
            {
                bool claim = false, items = true, car = true, alarm = false, shown = false, ended = true; string failed = "";
                bool claimWas = false, itemsWas = true, carWas = true;
                Action<int> at = delegate(int step) { if (step == stage) throw new InvalidOperationException("stage " + step); };
                try { at(0); claim = true; at(1); items = false; at(2); car = false; at(3); at(4); alarm = true; at(5); }
                catch (InvalidOperationException)
                {
                    claimWas = claim; itemsWas = items; carWas = car;
                    UnloadDesimCore.UndoStep[] undo = { delegate { alarm = false; }, delegate { shown = true; }, delegate { items = true; }, delegate { car = true; }, delegate { claim = false; } };
                    if (bad >= 0) undo[bad] = delegate { throw new InvalidOperationException(); };
                    ended = UnloadDesimCore.UndoAll(new[] { "0", "1", "2", "3", "4" }, undo, 2, delegate(string step, Exception x) { failed += step; });
                }
                string w = "fade undo: stage " + stage + " bad step " + bad;
                Eq(bad < 0 ? "" : bad.ToString(), failed, w + ": the throwing step is told");
                Eq(bad != 0, ended, w + ": answers whether the alarm is off");
                if (bad != 1) Eq(true, shown, w + ": opacity back");
                if (bad == 0)
                {
                    Eq(itemsWas, items, w + ": alarm on, items stay in the family inventory");
                    Eq(carWas, car, w + ": alarm on, car not handed back");
                    Eq(claimWas, claim, w + ": alarm on, claim kept");
                    continue;
                }
                Eq(false, alarm, w + ": alarm ended");
                if (bad != 2) Eq(true, items, w + ": items back");
                if (bad != 3) Eq(true, car, w + ": car back");
                if (bad != 4) Eq(false, claim, w + ": claim ended");
            }
        Dictionary<string, double> fading = new Dictionary<string, double>();
        fading["normal"] = 100; fading["stuck"] = 100; fading["late"] = 105;
        string undone = ""; bool gone = false;
        UnloadDesimCore.FadeAlive<string> isAlive = delegate(string who) { return who != "normal" || !gone; };
        UnloadDesimCore.FadeUndo<string> undoIt = delegate(string who) { undone += who + ";"; };
        UnloadDesimCore.FadePass<string>(fading, 101, isAlive, undoIt);
        Eq(3, fading.Count, "fade: all wait for EA's alarm");
        gone = true;
        UnloadDesimCore.FadePass<string>(fading, 101.5, isAlive, undoIt);
        Eq(2, fading.Count, "fade: a destroyed Sim leaves the list");
        UnloadDesimCore.FadePass<string>(fading, 109.9, isAlive, undoIt);
        Eq("", undone, "fade: a normal fade is never undone, nor one under the ceiling");
        UnloadDesimCore.FadePass<string>(fading, 110, isAlive, undoIt);
        UnloadDesimCore.FadePass<string>(fading, 110, isAlive, undoIt);
        Eq("stuck;", undone, "fade: undone once at the ceiling, the later one waits");
        Eq(true, UnloadDesimCore.FadeHolds(true, true, 1e9), "fade: a running fade holds the area");
        Eq(true, UnloadDesimCore.FadeHolds(true, false, 9999), "fade: a failed fade holds the area until its next try");
        Eq(false, UnloadDesimCore.FadeHolds(true, false, 10000), "fade: undone = walker dropped");
        Eq(false, UnloadDesimCore.FadeHolds(false, true, 0), "fade: destroyed = walker dropped");

        // R3: one entry that throws never costs another resident its return, and is itself tried a bounded number of times
        List<KeyValuePair<string, int>> later = new List<KeyValuePair<string, int>>();
        foreach (string name in new[] { "a", "bad", "c", "waits" }) later.Add(new KeyValuePair<string, int>(name, 0));
        string made = ""; int tries = 0;
        UnloadDesimCore.LaterStep<string, int> one = delegate(string d, int h)
        {
            if (d == "bad") throw new InvalidOperationException();
            if (d == "waits") return UnloadDesimCore.kRetHome;
            made += d; return UnloadDesimCore.kRetMake;
        };
        UnloadDesimCore.LaterFail<string> fail = delegate(string d, Exception x) { return ++tries >= UnloadDesimCore.kRetMaxTries ? UnloadDesimCore.kRetDrop : UnloadDesimCore.kRetRate; };
        UnloadDesimCore.LaterPass<string, int>(later, one, fail);
        Eq("ca", made, "later: the entries beside a throwing one are made");
        Eq(2, later.Count, "later: the throwing and the waiting entry stay");
        for (int i = 0; i < 5; i++) UnloadDesimCore.LaterPass<string, int>(later, one, fail);
        Eq(UnloadDesimCore.kRetMaxTries, tries, "later: a throwing entry is retried, then bounded");
        Eq("ca", made, "later: nobody made twice");
        Eq(1, later.Count, "later: only the waiting entry is left");
        later.Add(new KeyValuePair<string, int>("quit", 0));
        UnloadDesimCore.LaterPass<string, int>(later, delegate(string d, int h) { later.Clear(); return UnloadDesimCore.kRetMake; }, fail);
        Eq(0, later.Count, "later: the list cleared during a make (world quit) ends the pass");

        // the next-frame retry list: a throw costs no other entry its retry, and is itself handed to the later list, bounded by fail
        for (int mode = 0; mode < 3; mode++)   // 0 = tries left, 1 = tries used up, 2 = fail itself throws
        {
            List<KeyValuePair<string, int>> retry = new List<KeyValuePair<string, int>>(), next = new List<KeyValuePair<string, int>>();
            foreach (string name in new[] { "a", "bad", "c" }) retry.Add(new KeyValuePair<string, int>(name, name.Length));
            int home = 0, asked = 0; made = "";
            UnloadDesimCore.LaterFail<string> told = delegate(string d, Exception x)
            {
                asked++;
                if (mode == 2) throw new InvalidOperationException();
                return mode == 1 ? UnloadDesimCore.kRetDrop : UnloadDesimCore.kRetRate;
            };
            for (int frame = 0; frame < 3; frame++)
                UnloadDesimCore.LaterPass<string, int>(retry, delegate(string d, int h) { home = h; if (d == "bad") throw new InvalidOperationException(); made += d; return UnloadDesimCore.kRetMake; },
                    delegate(string d, Exception x) { return UnloadDesimCore.RetryFail<string, int>(retry, next, d, home, x, told); });
            string w = "retry: mode " + mode;
            Eq("ca", made, w + ": the entries beside a throwing one are made, once");
            Eq(0, retry.Count, w + ": nothing stays for the next frame");
            Eq(1, asked, w + ": the throwing entry is tried once here");
            Eq(mode == 1 ? "" : "bad3", next.Count == 1 ? next[0].Key + next[0].Value : next.Count == 0 ? "" : "?", w + ": on the later list with its own home, unless its tries are used up");
        }
        List<KeyValuePair<string, int>> quit = new List<KeyValuePair<string, int>>(), carried = new List<KeyValuePair<string, int>>();
        quit.Add(new KeyValuePair<string, int>("a", 0)); quit.Add(new KeyValuePair<string, int>("b", 0));
        UnloadDesimCore.LaterPass<string, int>(quit, delegate(string d, int h) { quit.Clear(); throw new InvalidOperationException(); },
            delegate(string d, Exception x) { return UnloadDesimCore.RetryFail<string, int>(quit, carried, d, 0, x, fail); });
        Eq(0, carried.Count, "retry: a throw during a world quit carries nobody into the next world");

        Console.WriteLine(fails == 0 ? "unloaddesim: all cases pass" : "unloaddesim: " + fails + " FAIL");
        return fails == 0 ? 0 : 1;
    }
}
