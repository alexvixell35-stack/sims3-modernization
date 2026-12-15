using System;
using System.Collections.Generic;
using System.Reflection;
using Ts3Fixes;

// Behaviour tests of the household / selected-Sim / unknown-scope exemptions of the clouding and far-Sim shells (docs/392 gaps
// 1 and 2). Every case names the exemption it guards; run.ts mutates each decision (drop / invert) and needs a FAIL here.
static class HhTest
{
    static int sFail;
    static void Eq(object want, object got, string what) { if (!Equals(want, got)) { sFail++; Console.WriteLine("FAIL " + what + ": want " + want + " got " + got); } }

    static string Join(List<int> l) { string s = ""; foreach (int i in l) s += (s.Length > 0 ? "," : "") + i; return s; }

    static int Main()
    {
        // ---- PlayerSims.IsPlayerSim / IsPlayerDesc (PlayerScopeCore): the shared predicates every site below calls ----
        Eq(false, PlayerScopeCore.PlayerSim(false, false, false, false, false), "sim: a known NPC is not exempt");
        Eq(true, PlayerScopeCore.PlayerSim(true, false, false, false, false), "sim: null / destroyed = unknown scope");
        Eq(true, PlayerScopeCore.PlayerSim(false, true, false, false, false), "sim: no description = unknown scope");
        Eq(true, PlayerScopeCore.PlayerSim(false, false, true, false, false), "sim: the selected Sim");
        Eq(true, PlayerScopeCore.PlayerSim(false, false, false, true, false), "sim: household / unknown description");
        Eq(true, PlayerScopeCore.PlayerSim(false, false, false, false, true), "sim: selectable");
        Eq(false, PlayerScopeCore.PlayerDesc(false, false, false, false, false), "desc: a known NPC is not exempt");
        Eq(true, PlayerScopeCore.PlayerDesc(true, false, false, false, false), "desc: null = unknown scope");
        Eq(true, PlayerScopeCore.PlayerDesc(false, true, false, false, false), "desc: no household = unknown scope");
        Eq(true, PlayerScopeCore.PlayerDesc(false, false, true, false, false), "desc: no active household (no selected Sim) = unknown scope");
        Eq(true, PlayerScopeCore.PlayerDesc(false, false, false, true, false), "desc: the active household");
        Eq(true, PlayerScopeCore.PlayerDesc(false, false, false, false, true), "desc: its Sim is selected / selectable");

        // ---- CloudedRabbitHoleLive.RhScope (CloudedRhLiveCore.Scope): player = IsPlayerDesc ----
        Eq(CloudedRhLiveCore.kHousehold, CloudedRhLiveCore.Scope(true, true), "rh scope: player with a Sim = household");
        Eq(CloudedRhLiveCore.kHousehold, CloudedRhLiveCore.Scope(true, false), "rh scope: player without a Sim (unknown scope) = household");
        Eq(CloudedRhLiveCore.kInstantiated, CloudedRhLiveCore.Scope(false, true), "rh scope: NPC with a Sim");
        Eq(CloudedRhLiveCore.kUnseen, CloudedRhLiveCore.Scope(false, false), "rh scope: NPC without a Sim");

        // ---- CloudedHousehold.HpNpcCars (CloudedHouseholdCore.NpcCarDrop) ----
        Eq(true, CloudedHouseholdCore.NpcCarDrop(false, true, false, true, false, false), "npc car: unseen NPC of a clouded home");
        Eq(false, CloudedHouseholdCore.NpcCarDrop(true, true, false, true, false, false), "npc car: household / selected / unknown never");
        Eq(false, CloudedHouseholdCore.NpcCarDrop(false, false, false, true, false, false), "npc car: home not clouded");
        Eq(false, CloudedHouseholdCore.NpcCarDrop(false, true, true, true, false, false), "npc car: carried / carrying / role Sim");
        Eq(false, CloudedHouseholdCore.NpcCarDrop(false, true, false, false, false, false), "npc car: seen never");
        Eq(false, CloudedHouseholdCore.NpcCarDrop(false, true, false, true, true, false), "npc car: on the active lot");
        Eq(false, CloudedHouseholdCore.NpcCarDrop(false, true, false, true, false, true), "npc car: near the selected Sim");
        // route-around and car pins (existing cores the shell feeds with IsPlayerSim / IsPlayerDesc)
        Eq(false, CloudedHouseholdCore.RouteAroundApplies(true, true), "route-around: household scope with the plan on is exempt");
        Eq(true, CloudedHouseholdCore.RouteAroundApplies(false, true), "route-around: an NPC with the plan on still routes around");
        Eq(true, CloudedHouseholdCore.CarPins(true, true, false), "car pins: player owner pins");
        Eq(false, CloudedHouseholdCore.CarPins(true, false, false), "car pins: NPC owner does not");

        // ---- CloudedRabbitHoleHousehold.RhHhTick (CloudedRhHouseholdCore.WaitStarts) ----
        Eq(true, CloudedRhHouseholdCore.WaitStarts(true, true, 8.0, 7.5, false), "rhhh wait: parked, window open, leave hour passed");
        Eq(false, CloudedRhHouseholdCore.WaitStarts(false, true, 8.0, 7.5, false), "rhhh wait: not parked");
        Eq(false, CloudedRhHouseholdCore.WaitStarts(true, false, 8.0, 7.5, false), "rhhh wait: window closed");
        Eq(false, CloudedRhHouseholdCore.WaitStarts(true, true, 7.0, 7.5, false), "rhhh wait: before the leave hour");
        Eq(true, CloudedRhHouseholdCore.WaitStarts(true, true, 7.5, 7.5, false), "rhhh wait: at the leave hour");
        Eq(false, CloudedRhHouseholdCore.WaitStarts(true, true, 8.0, 7.5, true), "rhhh wait: already waiting");

        // ---- houseboats (CloudedHouseboatsCore.HullHousehold, Candidate) ----
        Eq(true, CloudedHouseboatsCore.HullHousehold(true, true, false), "hull: no active household = unknown = household");
        Eq(true, CloudedHouseboatsCore.HullHousehold(false, false, true), "hull: the player's houseboat");
        Eq(false, CloudedHouseboatsCore.HullHousehold(false, false, false), "hull: an NPC's houseboat");
        Eq(false, CloudedHouseboatsCore.HullHousehold(false, true, true), "hull: no owner");
        Eq(CloudedHouseboatsCore.kHouseholdSails, CloudedHouseboatsCore.Candidate(true, true, true, false, true, true, true, false, 0), "houseboat: household sails refuses");
        Eq(CloudedHouseboatsCore.kHouseholdBoat, CloudedHouseboatsCore.Candidate(false, true, true, true, true, true, true, false, 0), "houseboat: household hull refuses");

        // ---- UnloadDesim.ClearArea (UnloadDesimCore.KeepScope, Classify, WalkStep) ----
        Eq(true, UnloadDesimCore.KeepScope(true, false, false, false), "desim keep: player anywhere");
        Eq(true, UnloadDesimCore.KeepScope(false, true, false, true), "desim keep: odd Sim on the lot");
        Eq(true, UnloadDesimCore.KeepScope(false, false, true, true), "desim keep: odd Sim heading to the lot");
        Eq(false, UnloadDesimCore.KeepScope(false, false, false, true), "desim keep: odd Sim elsewhere is not kept");
        Eq(false, UnloadDesimCore.KeepScope(false, true, false, false), "desim keep: plain NPC on the lot");
        Eq(UnloadDesimCore.kKeep, UnloadDesimCore.Classify(true, true, true, false, false, false, false), "desim: player on the lot kept");
        Eq(UnloadDesimCore.kKeep, UnloadDesimCore.Classify(false, false, true, false, false, false, false), "desim: unknown scope kept");
        Eq(UnloadDesimCore.kDoneHousehold, UnloadDesimCore.WalkStep(100, true, true, false, false), "desim walk: turned household stops");

        // ---- CloudedCore.Decide / AllReasons (CloudedCore.cs:422): household unknown or none is a must-load reason ----
        CloudedCore.LotFacts f = Clean();
        Eq(CloudedCore.kCloudable, CloudedCore.Decide(f), "lot: clean NPC lot cloudable");
        Eq("", Join(CloudedCore.AllReasons(f, false)), "lot: clean NPC lot no reasons");
        f = Clean(); f.HouseholdKnown = CloudedCore.kUnknown;
        Eq(CloudedCore.kUnknownFact, CloudedCore.Decide(f), "lot: household unknown refuses");
        Eq("" + CloudedCore.kUnknownFact, Join(CloudedCore.AllReasons(f, false)), "lot: household unknown is the only reason");
        f = Clean(); f.HouseholdKnown = CloudedCore.kNo;
        Eq(CloudedCore.kNoHousehold, CloudedCore.Decide(f), "lot: no active household refuses");
        Eq("" + CloudedCore.kNoHousehold, Join(CloudedCore.AllReasons(f, false)), "lot: no active household is the only reason");
        f = Clean(); f.ActiveLot = CloudedCore.kYes;
        Eq("" + CloudedCore.kActive, Join(CloudedCore.AllReasons(f, false)), "lot: active lot");
        f = Clean(); f.HouseholdHome = CloudedCore.kUnknown;
        Eq(CloudedCore.kUnknownFact, CloudedCore.Decide(f), "lot: household home unknown refuses");

        f = Clean(); f.HouseholdKnown = CloudedCore.kUnknown;
        Eq(CloudedCore.kUnknownFact, CloudedCore.RecloudDecide(f), "re-cloud: household unknown refuses");
        f = Clean(); f.HouseholdKnown = CloudedCore.kNo;
        Eq(CloudedCore.kNoHousehold, CloudedCore.RecloudDecide(f), "re-cloud: no active household refuses");
        Eq(CloudedCore.kCloudable, CloudedCore.RecloudDecide(Clean()), "re-cloud: clean NPC lot cloudable");
        // VacantRow: an occupied residential row pages in with the vacant ones only when every household fact is known and no
        f = Clean(); f.Residential = CloudedCore.kYes; f.Occupied = CloudedCore.kYes; f.DesimClear = CloudedCore.kYes;
        Eq(true, CloudedCore.VacantRow(f, false), "vacant row: cleared NPC home");
        f.HouseholdKnown = CloudedCore.kUnknown; Eq(false, CloudedCore.VacantRow(f, false), "vacant row: household unknown never");
        f.HouseholdKnown = CloudedCore.kYes; f.HouseholdHome = CloudedCore.kYes; Eq(false, CloudedCore.VacantRow(f, false), "vacant row: household home never");
        f.HouseholdHome = CloudedCore.kNo; f.HouseholdProperty = CloudedCore.kYes; Eq(false, CloudedCore.VacantRow(f, false), "vacant row: household property never");
        f.HouseholdProperty = CloudedCore.kNo; f.ActiveLot = CloudedCore.kYes; Eq(false, CloudedCore.VacantRow(f, false), "vacant row: active lot never");

        // ---- docs/370 §167 household rule at the mark (CloudedCore.MarkHomeGate / Held / HeldGate) ----
        int C = CloudedCore.kCloudable, D = CloudedCore.kHomeUnknownHh;
        Eq(D, CloudedCore.MarkHomeGate(C, false, true, false, false), "mark: home-capable lot, household unknown: deferred");
        Eq(C, CloudedCore.MarkHomeGate(C, false, false, false, false), "mark: community lot, household unknown: cloudable");
        Eq(D, CloudedCore.MarkHomeGate(C, false, true, true, false), "mark: base camp, household unknown: deferred");
        Eq(D, CloudedCore.MarkHomeGate(C, true, true, true, false), "mark: base camp / dorm / travel home, household known: still deferred");
        Eq(C, CloudedCore.MarkHomeGate(C, true, true, false, false), "mark: other household's home, household known: cloudable");
        Eq(CloudedCore.kHome, CloudedCore.MarkHomeGate(C, true, true, false, true), "mark: household home, household known: refused");
        Eq(CloudedCore.kHome, CloudedCore.MarkHomeGate(C, true, false, false, true), "mark: household property (venue), household known: refused");
        Eq(CloudedCore.kPinned, CloudedCore.MarkHomeGate(CloudedCore.kPinned, false, true, true, true), "mark: an earlier refusal stays");
        Eq(CloudedCore.kYes, CloudedCore.Held(true, false, false), "held: household Sim on the lot");
        Eq(CloudedCore.kYes, CloudedCore.Held(false, true, false), "held: suitcase (owned luggage) on the lot");
        Eq(CloudedCore.kYes, CloudedCore.Held(false, false, true), "held: household-owned car on the lot");
        Eq(CloudedCore.kNo, CloudedCore.Held(false, false, false), "held: nothing of the household");
        Eq(CloudedCore.kHouseholdHeld, CloudedCore.HeldGate(C, CloudedCore.kYes), "held gate: held refuses the cloud");
        Eq(CloudedCore.kUnknownFact, CloudedCore.HeldGate(C, CloudedCore.kUnknown), "held gate: unknown refuses");
        Eq(C, CloudedCore.HeldGate(C, CloudedCore.kNo), "held gate: not held stays cloudable");
        Eq(CloudedCore.kActive, CloudedCore.HeldGate(CloudedCore.kActive, CloudedCore.kNo), "held gate: an earlier refusal stays");
        // travel-transition save (CloudedBorn SaveGameHook): a normal save on a travel world is not one
        Eq(false, CloudedCore.TransitionSave(true, false, false), "save: normal save on a travel world is a game save");
        Eq(true, CloudedCore.TransitionSave(true, true, false), "save: world change is a travel save");
        Eq(true, CloudedCore.TransitionSave(true, false, true), "save: world move is a travel save");
        Eq(false, CloudedCore.TransitionSave(false, true, false), "save: EA says no travel data: game save");
        // docs/370 �10.2 save barrier (CloudedBorn SaveGameHook): a normal save with a deferred lot still out is refused, travel never
        Eq(false, CloudedCore.SaveRefuse(0, false), "save barrier: all in: saved");
        Eq(true, CloudedCore.SaveRefuse(1, false), "save barrier: one out: normal save refused (no empty home written)");
        Eq(true, CloudedCore.SaveRefuse(-1, false), "save barrier: unknown count: refused");
        Eq(false, CloudedCore.SaveRefuse(1, true), "save barrier: travel save is never refused");
        // Rodney 12-11 retry, then refuse: normal save with a lot out retries; the retry brings it in (left 0) -> saved
        Eq(true, CloudedCore.SaveRetry(1, false, 0), "save retry: lot out: retried");
        Eq(true, CloudedCore.SaveRetry(2, false, CloudedCore.kSaveRetryMs - 1), "save retry: just under the ceiling: retried");
        Eq(false, CloudedCore.SaveRetry(0, false, 50), "save retry: retry paged it in: loop ends");
        Eq(false, CloudedCore.SaveRefuse(0, false), "save retry succeeded: save goes ahead");
        Eq(false, CloudedCore.SaveRetry(1, false, CloudedCore.kSaveRetryMs), "save retry: ceiling reached: stops");
        Eq(true, CloudedCore.SaveRefuse(1, false), "save retry failed: save refused");
        Eq(false, CloudedCore.SaveRetry(-1, false, 0), "save retry: unknown count: no retry (refused)");
        Eq(true, CloudedCore.SaveRetry(1, true, CloudedCore.kSaveRetryTravelMs - 1), "save retry: travel retries, longer");
        Eq(false, CloudedCore.SaveRetry(1, true, CloudedCore.kSaveRetryTravelMs), "save retry: travel ceiling");
        Eq(false, CloudedCore.SaveRefuse(1, true), "save retry: travel save goes through");
        // ---- docs/370 §187 second mark pass (CloudedCore.SecondHomeGate / SecondRowGate / SameRead / SecondPassDue) ----
        int N = CloudedCore.kNo, Y = CloudedCore.kYes, U = CloudedCore.kUnknown;
        Eq(C, CloudedCore.SecondHomeGate(C, true, false, false, N), "second: NPC / vacant home, household known, nothing held: marked");
        Eq(CloudedCore.kHome, CloudedCore.SecondHomeGate(C, true, false, true, N), "second: household home or property: refused");
        Eq(D, CloudedCore.SecondHomeGate(C, false, false, false, N), "second: household still unknown: stays deferred");
        Eq(D, CloudedCore.SecondHomeGate(C, true, true, false, N), "second: travel-home kind: never born");
        Eq(CloudedCore.kHouseholdHeld, CloudedCore.SecondHomeGate(C, true, false, false, Y), "second: lot holds household Sims / owned objects: refused");
        Eq(CloudedCore.kUnknownFact, CloudedCore.SecondHomeGate(C, true, false, false, U), "second: held unknown: refused");
        Eq(CloudedCore.kPinned, CloudedCore.SecondHomeGate(CloudedCore.kPinned, true, false, false, N), "second: an earlier refusal stays");
        Eq(C, CloudedCore.SecondRowGate(2, 2, true, true), "second row: read in this pass, loaded, unchanged: written");
        Eq(CloudedCore.kUnknownFact, CloudedCore.SecondRowGate(1, 2, true, true), "second row: a read of the first mark: refused");
        Eq(CloudedCore.kUnknownFact, CloudedCore.SecondRowGate(2, 2, false, true), "second row: lot born / re-clouded now: refused");
        Eq(CloudedCore.kChangedSinceMark, CloudedCore.SecondRowGate(2, 2, true, false), "second row: lot changed since the first mark: refused");
        Eq(false, CloudedCore.RowHonouredAtLoad(2, false), "second persist: pass-2 row at a load with the household unknown: not honoured");
        Eq(true, CloudedCore.RowHonouredAtLoad(1, false), "second persist: pass-1 row (cleared with the household unknown): honoured");
        Eq(true, CloudedCore.RowHonouredAtLoad(2, true), "second persist: pass-2 row only with the household known at load");
        Eq(true, CloudedCore.SameRead(5, 7, 9, 5, 7, 9), "second read: equal");
        Eq(false, CloudedCore.SameRead(5, 7, 9, 6, 7, 9), "second read: count differs");
        Eq(false, CloudedCore.SameRead(5, 7, 9, 5, 8, 9), "second read: census differs");
        Eq(false, CloudedCore.SameRead(5, 7, 9, 5, 7, 10), "second read: worth differs");
        Eq(true, CloudedCore.SecondPassDue(true, true, true, true, true, true, false), "second due: all set");
        Eq(false, CloudedCore.SecondPassDue(false, true, true, true, true, true, false), "second due: switch off");
        Eq(false, CloudedCore.SecondPassDue(true, false, true, true, true, true, false), "second due: nothing deferred / already ran");
        Eq(false, CloudedCore.SecondPassDue(true, true, false, true, true, true, false), "second due: another world epoch (travel / quit)");
        Eq(false, CloudedCore.SecondPassDue(true, true, true, false, true, true, false), "second due: household unknown");
        Eq(false, CloudedCore.SecondPassDue(true, true, true, true, false, true, false), "second due: household not at home yet (arrival)");
        Eq(false, CloudedCore.SecondPassDue(true, true, true, true, true, false, false), "second due: not live (CAS / Edit Town / play flow)");
        Eq(false, CloudedCore.SecondPassDue(true, true, true, true, true, true, true), "second due: a save runs");
        Eq(true, CloudedCore.SecondFeedDue(true, true, false, true, true, false), "second feed: re-cloud on, candidate, idle, household known, live: due");
        Eq(false, CloudedCore.SecondFeedDue(false, true, false, true, true, false), "second feed: re-cloud off");
        Eq(false, CloudedCore.SecondFeedDue(true, false, false, true, true, false), "second feed: no candidate left");
        Eq(false, CloudedCore.SecondFeedDue(true, true, true, true, true, false), "second feed: a re-cloud op runs (harness / save-complete)");
        Eq(false, CloudedCore.SecondFeedDue(true, true, false, false, true, false), "second feed: household unknown (counts as household)");
        Eq(false, CloudedCore.SecondFeedDue(true, true, false, true, false, false), "second feed: not live");
        Eq(false, CloudedCore.SecondFeedDue(true, true, false, true, true, true), "second feed: a save runs");

        Console.WriteLine(sFail == 0 ? "householdexempt ok" : "householdexempt FAILED " + sFail);
        // ---- docs/370 §216 homes at load (CloudedHomesCore, kCloudedHomesAtLoad) ----
        {
            int hY = CloudedCore.kYes, hN = CloudedCore.kNo, Uk = CloudedCore.kUnknown, H = CloudedCore.kHome;
            // gate, switch off = MarkHomeGate unchanged
            Eq(D, CloudedHomesCore.MarkGate(C, false, false, true, false, false, hN), "homes off: empty home, household unknown: deferred (§167)");
            Eq(D, CloudedHomesCore.MarkGate(C, false, true, true, true, false, hN), "homes off: empty base camp, household known: deferred (§167)");
            // switch on
            Eq(C, CloudedHomesCore.MarkGate(C, true, false, true, false, false, hN), "homes on: empty home, household unknown: born");
            Eq(D, CloudedHomesCore.MarkGate(C, true, false, true, false, false, hY), "homes on: inhabited home, household unknown: stays loaded");
            Eq(D, CloudedHomesCore.MarkGate(C, true, false, true, false, false, Uk), "homes on: unknown inhabitant counts as inhabited");
            Eq(C, CloudedHomesCore.MarkGate(C, true, false, true, true, false, hN), "homes on: empty travel home (base camp / dorm / travel world), household unknown: born");
            Eq(D, CloudedHomesCore.MarkGate(C, true, false, true, true, false, hY), "homes on: inhabited travel home: stays loaded");
            Eq(H, CloudedHomesCore.MarkGate(C, true, true, true, false, true, hN), "homes on: known household's home: kHome");
            Eq(H, CloudedHomesCore.MarkGate(C, true, true, false, false, true, hN), "homes on: known household's property: kHome");
            Eq(C, CloudedHomesCore.MarkGate(C, true, false, false, false, false, hY), "homes on: not home-capable: cloudable");
            Eq(CloudedCore.kPinned, CloudedHomesCore.MarkGate(CloudedCore.kPinned, true, false, true, false, false, hN), "homes on: earlier refusal stays");
            // held check after the gate (shell order MarkGate -> HeldGate): household Sim / suitcase / car / unknown refuse
            Eq(CloudedCore.kHouseholdHeld, CloudedCore.HeldGate(CloudedHomesCore.MarkGate(C, true, false, true, true, false, hN), CloudedCore.Held(true, false, false)), "homes on: empty base camp holding a household Sim: held");
            Eq(CloudedCore.kHouseholdHeld, CloudedCore.HeldGate(CloudedHomesCore.MarkGate(C, true, false, true, true, false, hN), CloudedCore.Held(false, true, false)), "homes on: SU suitcase: held");
            Eq(CloudedCore.kUnknownFact, CloudedCore.HeldGate(CloudedHomesCore.MarkGate(C, true, false, true, false, false, hN), U), "homes on: held unknown: refused");
            // arrival candidates
            Eq(true, CloudedHomesCore.ArrivalCandidate(false, false, false, true, false, false, false, false, false, false), "arrival: WA base camp");
            Eq(true, CloudedHomesCore.ArrivalCandidate(false, false, false, false, true, false, false, false, true, false), "arrival: WA player-ownable vacation home");
            Eq(true, CloudedHomesCore.ArrivalCandidate(false, false, false, false, false, true, false, false, true, false), "arrival: owned vacation home");
            Eq(true, CloudedHomesCore.ArrivalCandidate(false, false, true, false, false, false, false, false, true, true), "arrival: the household's current home");
            Eq(false, CloudedHomesCore.ArrivalCandidate(false, false, false, false, false, false, false, false, true, false), "arrival: WA plain residential: not a pick");
            Eq(true, CloudedHomesCore.ArrivalCandidate(true, false, false, false, false, false, true, false, false, true), "arrival: SU dorm");
            Eq(true, CloudedHomesCore.ArrivalCandidate(true, false, false, false, false, false, false, true, true, false), "arrival: SU apartment");
            Eq(true, CloudedHomesCore.ArrivalCandidate(true, false, false, false, false, false, false, false, true, false), "arrival: SU empty house");
            Eq(false, CloudedHomesCore.ArrivalCandidate(true, false, false, false, false, false, false, false, true, true), "arrival: SU house with a household: not a pick");
            Eq(false, CloudedHomesCore.ArrivalCandidate(false, true, true, true, true, true, true, true, true, false), "arrival: world lot never");
            // scope: unknown / exempt / player scope = required; HouseholdToo-lifted exempt still required through player scope
            Eq(true, CloudedHomesCore.Required(0, 0, 0), "scope: no actor known = household");
            Eq(true, CloudedHomesCore.Required(2, 1, 0), "scope: a household-exempt actor");
            Eq(true, CloudedHomesCore.Required(2, 0, 2), "scope: player scope with HouseholdToo lifting the exemption");
            Eq(false, CloudedHomesCore.Required(2, 0, 0), "scope: known NPC household");
            // ordering glue: the original sees every candidate whole; off = no page-in
            Eq("orig:0,0;left=", Glue(true, 1, 3), "glue: arrival pre-hook pages both candidates in before the orig");
            Eq("orig:0,0;left=", Glue(true, 2, 3), "glue: a page-in lagging once is retried before the orig");
            Eq("orig:0,1;left=2", Glue(true, 5, 3), "glue: a lot still born after the tries is reported, the orig still runs once");
            Eq("orig:1,1;left=", Glue(false, 1, 3), "glue: switch off: no page-in, orig as before");
        }
        // ---- docs/2016 census (CloudedOwnedHoldCheck "census"): the reason a household thing holds its lot, a case per reason ----
        {
            Eq(CloudedCore.kOwnNoOwner, CloudedCore.OwnedReason(false, false, false, true, false, false, false), "own reason: no owner lot = unknown = household: no owner");
            Eq(CloudedCore.kOwnHouseholdOwner, CloudedCore.OwnedReason(true, false, true, true, true, true, false), "own reason: the active household's guitar on a park: household owner");
            Eq(CloudedCore.kOwnHouseholdOwner, CloudedCore.OwnedReason(true, false, true, false, false, true, false), "own reason: active household unknown, any household's thing: household owner");
            Eq(CloudedCore.kOwnEmptyOrBought, CloudedCore.OwnedReason(true, false, false, true, false, true, false), "own reason: owner home empty (moved out): empty or bought home");
            Eq(CloudedCore.kOwnEmptyOrBought, CloudedCore.OwnedReason(true, false, false, true, false, false, true), "own reason: owner lot bought by the household: empty or bought home");
            Eq(CloudedCore.kOwnNone, CloudedCore.OwnedReason(true, false, true, true, false, true, false), "own reason: another family's thing does not hold");
            Eq(CloudedCore.kOwnNone, CloudedCore.OwnedReason(true, false, false, true, false, false, false), "own reason: a community lot's own thing elsewhere does not hold");
            Eq(CloudedCore.kOwnNone, CloudedCore.OwnedReason(true, true, true, false, false, true, true), "own reason: a thing on its own owner lot does not hold");
            Eq(CloudedCore.kOwnUnknownOrigin, CloudedCore.OwnLotReason(true), "own reason: on its owner lot, unknown origin holds: unknown origin");
            Eq(CloudedCore.kOwnNone, CloudedCore.OwnLotReason(false), "own reason: on its owner lot, known origin does not hold");
            // no relaxing: a reason exactly when OwnedHold holds, for every input
            int differ = 0;
            for (int m = 0; m < 128; m++)
            {
                bool[] b = new bool[7];
                for (int k = 0; k < 7; k++) b[k] = (m & (1 << k)) != 0;
                bool hold = CloudedCore.OwnedHold(b[0], b[1], b[2], b[3], b[4], b[5], b[6]);
                if (hold != (CloudedCore.OwnedReason(b[0], b[1], b[2], b[3], b[4], b[5], b[6]) != CloudedCore.kOwnNone)) differ++;
            }
            Eq(0, differ, "own reason: held exactly when OwnedHold holds (128 inputs)");
            // each reason its own name; none is 0 (the census counts by index)
            string[] names = { "none", "grave", "recorded", "unknown-origin", "no-owner", "household-owner", "empty-or-bought-home" };
            Eq(names.Length, CloudedCore.kOwnReasons, "own reason: seven names");
            Eq(0, CloudedCore.kOwnNone, "own reason: none is 0");
            int[] codes = { CloudedCore.kOwnNone, CloudedCore.kOwnGrave, CloudedCore.kOwnRecorded, CloudedCore.kOwnUnknownOrigin, CloudedCore.kOwnNoOwner, CloudedCore.kOwnHouseholdOwner, CloudedCore.kOwnEmptyOrBought };
            for (int i = 0; i < codes.Length; i++) { Eq(i, codes[i], "own reason: code " + names[i]); Eq(names[i], CloudedCore.OwnReasonName(codes[i]), "own reason: name of " + names[i]); }
            // the census lines: one each, per reason, no object ids
            List<string> cl = CloudedCore.OwnCensusLines("SunsetValley", 40, 24, 10, 12, 9, 18, new int[] { 0, 1, 2, 3, 4, 5, 6 });
            string[] want = { "lots=40", "community lots=24", "lots out=10", "lots held=12 community=9", "lots whole=18", "reason grave lots=1", "reason recorded lots=2",
                "reason unknown-origin lots=3", "reason no-owner lots=4", "reason household-owner lots=5", "reason empty-or-bought-home lots=6" };
            Eq(want.Length, cl.Count, "census: one line each");
            for (int i = 0; i < want.Length && i < cl.Count; i++) Eq("ownedhold census world=SunsetValley " + want[i], cl[i], "census: line " + i);
            Eq("ownedhold census world=X reason grave lots=0", CloudedCore.OwnCensusLines("X", 0, 0, 0, 0, 0, 0, null)[5], "census: no counts read as 0");
        }
        return sFail == 0 ? 0 : 1;
    }

    // two born lots (1, 2); lot 2 needs `need` page-in calls to land. Returns which were still born when the orig ran and the left list.
    static string Glue(bool on, int need, int tries)
    {
        Dictionary<ulong, int> born = new Dictionary<ulong, int>();
        born[1] = 1; born[2] = need;
        string seen = null; int origRuns = 0;
        List<ulong> left = new List<ulong>();
        CloudedHomesCore.PageBefore(on, new List<ulong>(new ulong[] { 1, 2 }), delegate (ulong id) { return born[id] > 0; },
            delegate (ulong id) { born[id]--; return true; }, tries,
            delegate { origRuns++; seen = "orig:" + (born[1] > 0 ? 1 : 0) + "," + (born[2] > 0 ? 1 : 0); }, left);
        if (origRuns != 1) return "orig ran " + origRuns;
        return seen + ";left=" + Join(left.ConvertAll<int>(delegate (ulong x) { return (int)x; }));
    }

    // a lot every fact says no to (a clean NPC lot with objects): only the fact a case sets makes it refuse
    static CloudedCore.LotFacts Clean()
    {
        CloudedCore.LotFacts f = new CloudedCore.LotFacts();
        foreach (FieldInfo fi in typeof(CloudedCore.LotFacts).GetFields())
            if (fi.FieldType == typeof(int)) fi.SetValue(f, CloudedCore.kNo);
        f.HouseholdKnown = CloudedCore.kYes;
        f.ObjectsScanned = CloudedCore.kYes;
        f.Objects = 5;
        return f;
    }
}
