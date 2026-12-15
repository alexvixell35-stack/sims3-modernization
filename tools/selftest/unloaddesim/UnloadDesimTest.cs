using System;
using System.Collections.Generic;
using Ts3Fixes;

// Offline check of the Sim-blocked unload rules (mods/ts3fixes/src/UnloadDesimCore.cs, docs/370 §42).
static class UnloadDesimTest
{
    static int fails;
    static void Eq(object want, object got, string what) { if (!Equals(want, got)) { fails++; Console.WriteLine("FAIL " + what + ": want " + want + " got " + got); } }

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

    static int Main()
    {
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
        Eq("rs 9", UnloadDesimCore.RsName(9), "reinstate unknown name");
        Eq(2, UnloadDesimCore.ReasonCode("recloud"), "reason code recloud");
        Eq(0, UnloadDesimCore.ReasonCode("x"), "unknown reason 0");

        // rerun-open-1209: NRaas RecoverMissingSimTask.Allowed refused only for a de-simmed NPC whose home is clouded or far-held
        Eq(true, UnloadDesimCore.RecoverRefused(true, false, false, true, false), "recover: clouded home refused");
        Eq(true, UnloadDesimCore.RecoverRefused(true, false, false, false, true), "recover: far-held refused");
        Eq(false, UnloadDesimCore.RecoverRefused(true, false, false, false, false), "recover: loaded home, NRaas decides");
        Eq(false, UnloadDesimCore.RecoverRefused(false, false, false, true, true), "recover: stub off, NRaas decides");
        Eq(false, UnloadDesimCore.RecoverRefused(true, true, false, true, true), "recover: has a Sim, NRaas decides");
        Eq(false, UnloadDesimCore.RecoverRefused(true, false, true, true, true), "recover: household / unknown scope, NRaas decides");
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
        Eq(true, UnloadDesimCore.SaveRefuses(false, true), "save: game save refused"); Eq(false, UnloadDesimCore.SaveRefuses(false, false), "save: fine"); Eq(false, UnloadDesimCore.SaveRefuses(true, true), "save: travel never refused");
        Eq(true, UnloadDesimCore.SaveResume(true, false, false, true, false), "resume: far"); Eq(true, UnloadDesimCore.SaveResume(true, false, false, false, true), "resume: home out");
        Eq(false, UnloadDesimCore.SaveResume(true, false, false, false, false), "resume: home in"); Eq(false, UnloadDesimCore.SaveResume(true, true, false, true, true), "resume: household");
        Eq(false, UnloadDesimCore.SaveResume(true, false, true, true, true), "resume: seen"); Eq(false, UnloadDesimCore.SaveResume(false, false, false, true, true), "resume: not our Sim");
        Eq("tie", UnloadDesimCore.CensusWhy(4, "tie", false, true, true, true, true), "census: exclusion first"); Eq("age", UnloadDesimCore.CensusWhy(0, "none", false, false, true, true, true), "census: age");
        Eq("career", UnloadDesimCore.CensusWhy(0, "none", true, false, true, true, true), "census: career"); Eq("homeNear", UnloadDesimCore.CensusWhy(0, "none", true, true, false, true, true), "census: home near");
        Eq("seen", UnloadDesimCore.CensusWhy(0, "none", true, true, true, true, false), "census: seen"); Eq("near", UnloadDesimCore.CensusWhy(0, "none", true, true, false, true, false), "census: near");
        Eq("homeNear", UnloadDesimCore.CensusWhy(0, "none", true, true, false, false, true), "census: out, home near"); Eq("eligible", UnloadDesimCore.CensusWhy(0, "none", true, true, false, false, false), "census: eligible");
        Eq(7UL, UnloadDesimCore.NpcPick(7, true, 9), "farnpc: the prepared home is the pick"); Eq(9UL, UnloadDesimCore.NpcPick(7, false, 9), "farnpc: a prepared home that went, the ranked pick");
        Eq(9UL, UnloadDesimCore.NpcPick(0, true, 9), "farnpc: nothing prepared, the ranked pick"); Eq(0UL, UnloadDesimCore.NpcPick(0, false, 0), "farnpc: no home at all");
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
        Eq(UnloadDesimCore.kHhNone, UnloadDesimCore.HouseholdClaim(false, false, false, false, false, false), "switch: an NPC with no Sim is the return's");
        Eq(UnloadDesimCore.kHhEnd, UnloadDesimCore.HouseholdClaim(true, true, false, true, false, false), "switch: the fade of a household Sim ends");
        Eq(UnloadDesimCore.kHhEnd, UnloadDesimCore.HouseholdClaim(true, true, false, true, true, true), "switch: ends in Edit Town too, whatever the Sim");
        Eq(UnloadDesimCore.kHhWait, UnloadDesimCore.HouseholdClaim(true, true, true, true, false, false), "switch: destroyed, not disposed: waits");
        Eq(UnloadDesimCore.kHhWait, UnloadDesimCore.HouseholdClaim(true, false, true, true, false, false), "switch: doomed Sim of another path: waits");
        Eq(UnloadDesimCore.kHhMake, UnloadDesimCore.HouseholdClaim(true, false, false, false, false, false), "switch: no Sim: made at home");
        Eq(UnloadDesimCore.kHhWait, UnloadDesimCore.HouseholdClaim(true, false, false, false, false, true), "switch: no make in Edit Town / within the second");
        Eq(UnloadDesimCore.kHhNone, UnloadDesimCore.HouseholdClaim(true, false, false, false, true, false), "switch: away, dead, no home: EA's");
        Eq(UnloadDesimCore.kHhNone, UnloadDesimCore.HouseholdClaim(true, false, false, true, false, false), "switch: has a Sim that does not fade");

        Console.WriteLine(fails == 0 ? "unloaddesim: all cases pass" : "unloaddesim: " + fails + " FAIL");
        return fails == 0 ? 0 : 1;
    }
}
