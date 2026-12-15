using System.Collections.Generic;

namespace Ts3Fixes
{
    // docs/370 §42 Sim-blocked unload, every unload path (born clouding, re-cloud, street cloud, Atlas tiles and paging;
    // kCloudedDesimStub, default off; Rodney 2026-12-05; far-Sims replace it). Pure rules, no game types, so
    // tools/selftest/unloaddesim runs them offline. UnloadDesim.cs applies them to live Sims (ClearArea / BeforeEnter).
    //   NPC homes cloud: a non-household Sim on the lot (or about to be, by its home) is de-instantiated through EA's own
    //   destroy path (SimDescription and household stay). Far-Sims replace this later.
    //   Household, selected and unknown-scope Sims are never touched, and any of them keeps the lot loaded.
    //   An unseen Sim is destroyed at once; a seen one has its queue cancelled, walks off screen (EA Go Here) and is destroyed
    //   once unseen; past the 2 s seen-NPC ceiling EA's own fade-out-and-destroy runs (never a pop in view).
    //   A Sim that heads to a clouded lot (queued target, go home, instantiation for it) pages the lot in first.
    public static class UnloadDesimCore
    {
        // the four rules one cause raises on an NPC home (docs/370 §23: Sim on lot, LotHome refers, occupied, household lives here)
        public static bool Lifts(int reason)
        {
            return reason == CloudedCore.kSimsOn || reason == CloudedCore.kSimRefers || reason == CloudedCore.kResidential || reason == CloudedCore.kOccupied;
        }

        // per-Sim answer for one lot
        public const int kIgnore = 0, kKeep = 1, kDestroy = 2, kWalkOff = 3, kPageIn = 4;
        static readonly string[] sNames = { "ignore", "keep", "destroy", "walkoff", "pagein" };
        public static string Name(int a) { return a >= 0 && a < sNames.Length ? sNames[a] : "action " + a; }

        // player: household (IsPlayerSim / IsPlayerDesc: active household, selectable, no active household, unknown) or selected.
        // scopeKnown false = unknown scope = household. onLot: stands on the lot; resident: its LotHome is the lot; heading: a
        // queued interaction targets the lot. clouded: the lot is already out (born / re-clouded), so heading pages it in;
        // before clouding a heading Sim is cleared like one on the lot.
        // ClearArea's player bit: household, selected or unknown scope, or an odd Sim (carried / carrying / in a vehicle) on or heading to the lot
        public static bool KeepScope(bool player, bool onLot, bool heading, bool odd) { return player || ((onLot || heading) && odd); }

        public static int Classify(bool player, bool scopeKnown, bool onLot, bool resident, bool heading, bool seen, bool clouded)
        {
            if (!onLot && !resident && !heading) return kIgnore;
            if (player || !scopeKnown) return kKeep;
            if (heading && clouded) return kPageIn;
            if (!onLot && !heading) return kIgnore;   // a resident elsewhere: its LotHome alone loads nothing; going home pages in
            return seen ? kWalkOff : kDestroy;
        }

        // the lot clouds (stays clouded) only when no Sim keeps it or needs it paged in
        public static bool LotClear(List<int> actions)
        {
            foreach (int a in actions) if (a == kKeep || a == kPageIn) return false;
            return true;
        }

        // walk-off step, polled once a frame: 2 s real-time ceiling (seen NPC rule), then EA's fade-out-and-destroy
        public const double kCeilingMs = 2000;
        public const int kWait = 0, kDoneDestroy = 1, kDoneFade = 2, kDoneGone = 3, kDoneHousehold = 4;
        static readonly string[] sStep = { "wait", "destroyed unseen", "faded at ceiling", "gone", "household now (left alone)" };
        public static string StepName(int s) { return s >= 0 && s < sStep.Length ? sStep[s] : "step " + s; }
        public static int WalkStep(double elapsedMs, bool alive, bool playerNow, bool unseenNow, bool walkFailed)
        {
            if (!alive) return kDoneGone;
            if (playerNow) return kDoneHousehold;   // selected or moved into the household mid-walk: hands off
            if (unseenNow) return kDoneDestroy;
            if (walkFailed || elapsedMs >= kCeilingMs) return kDoneFade;
            return kWait;
        }

        // docs/385 far hand-off (unloaddesimfar, default off). Far-Sim's answer to a take: scope first (household, selected,
        // unknown never), then the far exclusions (FsExcl), the T4 age / career rule (FS-16), and seen (the stub walks it off).
        public const int kTakeOk = 0, kRefScope = 1, kRefExcl = 2, kRefAgeCareer = 3, kRefSeen = 4, kRefBoth = 5;
        static readonly string[] sRef = { "ok", "scope", "excl", "age-career", "seen", "stub-owns" };
        public static string RefName(int r) { return r >= 0 && r < sRef.Length ? sRef[r] : "refuse " + r; }
        // near: inside R_far + gap of a viewer. FS-16's frame poll (FarSimT4Core.MustWake KNear) rebuilds a hold within R_far at
        // once, so a near take came straight back and the lot never paged out (bp-clouded-desimfar 1208n: 49 takes of one Sim,
        // inflight 1 at the end). Counted as seen: the stub fades it (unseen) or walks it off (seen).
        public static int TakeRule(bool scopeOther, bool stubOwns, int excl, bool ageOk, bool careerOk, bool seen, bool near)
        {
            if (!scopeOther) return kRefScope;
            if (stubOwns) return kRefBoth;   // one Sim is far-Sim's or the stub's, never both
            if (excl != 0) return kRefExcl;
            if (!ageOk || !careerOk) return kRefAgeCareer;
            if (seen) return kRefSeen;
            if (near) return kRefSeen;
            return kTakeOk;
        }

        // harness "farcensus": the first reason a Sim is not far without a body, in TakeRule's order. Seen splits into seen / near,
        // and near into homeNear when the home itself is inside R_far + gap (such a resident can never be held there).
        public static string CensusWhy(int excl, string exclName, bool ageOk, bool careerOk, bool seen, bool near, bool homeNear)
        {
            int r = TakeRule(true, false, excl, ageOk, careerOk, seen, near);
            return r == kRefExcl ? exclName : r == kRefAgeCareer ? (ageOk ? "career" : "age") : r == kRefSeen ? (homeNear ? "homeNear" : seen ? "seen" : "near") : homeNear ? "homeNear" : "eligible";
        }

        // harness "farnpc" (FarTake.cs UhPlaceNpc): FarSimT4Check "level-arm" needs a held NPC with a career, so pass 0 takes
        // career holders only and pass 1 anyone. Harness only: who may be taken at all is UhEligible, unchanged.
        // mutant: ["farnpc: anyone in the first pass","return pass > 0 || career;","return true;"]
        // mutant: ["farnpc: nobody without a career","return pass > 0 || career;","return career;"]
        public const int kPlacePasses = 2;
        public static bool PlaceTakes(int pass, bool career) { return pass > 0 || career; }
        // harness: the home "farnpc" put an NPC on is the home "recloud-npc" and the checks that ask for its pick get, while it is
        // still a loaded NPC home; else the ranked pick. Each step used to rank the homes itself: farsim-search-clouded 12-13 prepared
        // one home and re-clouded another, whose resident was refused (docs/handoff/far-sim-1212e.md 7).
        // mutant: ["farnpc: the prepared home is not the pick","return prepared != 0 && stillNpcHome ? prepared : ranked;","return ranked;"]
        // mutant: ["farnpc: a prepared home that went is the pick","return prepared != 0 && stillNpcHome ? prepared : ranked;","return prepared != 0 ? prepared : ranked;"]
        public static ulong NpcPick(ulong prepared, bool stillNpcHome, ulong ranked) { return prepared != 0 && stillNpcHome ? prepared : ranked; }

        // a far hold stays only past R_far + gap of every viewer (gap: the same hysteresis as the T4 demote rule, FarSimT4Core.Eligible)
        public static bool HoldStays(int distCm, int farCm, int gapCm) { return distCm > farCm + gapCm; }

        // docs/410 S3 (unloaddesimfarwake): a clouding take (FS-16 hold with no placeholder) wakes on the clouding radius (kCldFarM,
        // where a household Sim or the camera pages a lot in), not R_far; its take keeps the same gap past that radius. Holds
        // with a placeholder (FS-16's own demotes) keep R_far.
        public static int WakeCm(bool noPh, bool cloudRule, int farCm, int cldCm) { return noPh && cloudRule ? cldCm : farCm; }

        // docs/410 S4 (unloaddesimfarblock): a taken visitor is held at its next far block, its home, instead of its spot on the
        // clouded lot, so a flush or story wake rebuilds it at home and the clouded lot stays out. Homeless, a resident of the lot
        // itself, or the switch off: the spot (as before).
        public static bool HoldAtHome(bool on, ulong homeId, ulong lotId) { return on && homeId != 0 && homeId != lotId; }

        // docs/370 §10.2 NPC homes on save load (cloudedsaveloadnpc, docs/410 S6): an occupied NPC home goes on the defer list only
        // with the far-first gate open, its household known and not the player's (home, property, active lot: never; unknown:
        // never), and no Sim on it or referring to it: a save cannot clear Sims, so only the residential and occupied rules are
        // lifted (through DesimClear); every other Decide rule still applies.
        public static bool NpcHomeLift(bool on, bool gateOpen, CloudedCore.LotFacts f)
        {
            const int Y = CloudedCore.kYes, N = CloudedCore.kNo;
            return on && gateOpen && f != null && f.Residential == Y && f.Occupied == Y && f.HouseholdKnown == Y && f.HouseholdHome == N
                && f.HouseholdProperty == N && f.ActiveLot == N && f.SimsOn == N && f.SimRefers == N;
        }

        // docs/370 §10.2 at load: a resident with no Sim of a home that is still out (deferred or clouded) is held far at its home
        // (FS-16 record, no placeholder) when the switch is on, the far-first gate is open, the resident would be made were the
        // home loaded (rsIfLoaded: Reinstate with homeClouded false, so scope, away, dead and odd keep their answers) and T4 takes
        // its age and career (else T4's scope wake would rebuild it at once). Else it stays de-simmed, as before.
        public static bool HoldAtLoad(bool homeOut, int rsIfLoaded, bool on, bool gateOpen, bool ageCareerOk)
        {
            return homeOut && rsIfLoaded == kRsYes && on && gateOpen && ageCareerOk;
        }

        // a pending take, polled once a frame: gone = far (held, no placeholder); past the take window = back to the stub
        public const double kTakeWindowMin = 3;   // sim-minutes (docs/385 §5); EA's fade alarm destroys after one
        public const int kPendWait = 0, kPendHeld = 1, kPendStub = 2;
        public static int PendStep(double simMin, bool alive)
        {
            if (!alive) return kPendHeld;
            return simMin >= kTakeWindowMin ? kPendStub : kPendWait;
        }

        // docs/370 §42.4 reinstate at load: a save made while the stub had NPC residents de-instantiated reloads them with no
        // Sim. Per resident of a household with a home lot: kRsYes = make it at home (EA's path). Order: has a Sim (nothing to
        // do), household / selected / unknown scope (EA's), home clouded (far / de-simmed by design), away (boarding school,
        // free vacation, passport, placeholder), dead or invalid, odd (role, genie, imaginary friend).
        public const int kRsYes = 0, kRsHasSim = 1, kRsScope = 2, kRsClouded = 3, kRsAway = 4, kRsDead = 5, kRsOdd = 6;
        static readonly string[] sRs = { "yes", "has-sim", "scope", "clouded", "away", "dead", "odd" };
        public static string RsName(int r) { return r >= 0 && r < sRs.Length ? sRs[r] : "rs " + r; }
        public static int Reinstate(bool hasSim, bool player, bool homeClouded, bool away, bool dead, bool odd)
        {
            if (hasSim) return kRsHasSim;
            if (player) return kRsScope;
            if (homeClouded) return kRsClouded;
            if (away) return kRsAway;
            if (dead) return kRsDead;
            if (odd) return kRsOdd;
            return kRsYes;
        }

        // docs/handoff/desimsave-1211.md: before a save every NPC we made Sim-less gets its Sim (kRsYes); a clouded home is no reason
        // to leave it out of the file. SaveMake: far = far-Sim's records, gone = every other Sim we removed.
        public static int SaveDecide(bool hasSim, bool player, bool away, bool dead, bool odd) { return Reinstate(hasSim, player, false, away, dead, odd); }
        // G2 (docs/handoff/far-gap-fix-1213.md): the scope question of the save only. With no active household (the choose-a-household
        // screen; EA allows a save there) IsPlayerDesc answers household for every description, so every NPC we removed was skipped and
        // the file had no Sim for it. Every id asked here was an NPC when we took it and nobody is played now: only a description
        // with no household stays unknown. With an active household: IsPlayerDesc as before.
        public static bool SaveScope(bool activeNull, bool descNull, bool householdNull, bool playerDesc) { return activeNull ? descNull || householdNull : playerDesc; }

        // G1 (docs/handoff/far-gap-fix-1213.md): an FS-16 placeholder of ours on a lot that is about to page out. EA's Sim.Placeholder is
        // a lot object: the page takes it, the drop destroys it and the page-in makes a new one that no record owns. Before the lot
        // goes the record becomes a clouding take (placeholder destroyed, no placeholder by design). A description of household,
        // selected or unknown scope keeps the lot loaded; the T4 frame rebuilds it.
        public const int kPhNone = 0, kPhTake = 1, kPhKeep = 2;
        public static int PlaceholderOnUnload(bool live, bool onLot, bool player)
        {
            if (!live || !onLot) return kPhNone;
            return player ? kPhKeep : kPhTake;
        }
        // G1 belt: an EA Sim.Placeholder nobody owns is destroyed at a page-in and once after a load. Only the exact type (never
        // ChildPlaceholder), not the object a record of ours holds, not one whose description an AgeUpNpcSituation names (EA's only
        // maker of the exact type), and only when the description has a Sim or a far record: with neither, the placeholder is all
        // that marks the Sim and it stays EA's. Household, selected, unknown scope: left.
        public static bool PlaceholderOrphan(bool exactType, bool descKnown, bool oursLive, bool ageUpNamed, bool hasSim, bool hasRecord, bool player)
        {
            return exactType && descKnown && !oursLive && !ageUpNamed && (hasSim || hasRecord) && !player;
        }
        public const int kSaveTries = 3;
        public delegate int SaveRule(ulong id);
        public delegate bool SaveTry(ulong id, int attempt);
        public sealed class SaveCount { public int Held, Made, Refused, Left; public int[] Skip = new int[8]; }
        public static SaveCount SaveMake(IEnumerable<ulong> far, IEnumerable<ulong> gone, SaveRule rule, SaveTry make)
        {
            SaveCount n = new SaveCount();
            List<ulong> ids = new List<ulong>(far);
            foreach (ulong id in gone) if (!ids.Contains(id)) ids.Add(id);
            foreach (ulong id in ids)
            {
                int r = rule(id);
                if (r != kRsYes) { n.Skip[r]++; continue; }
                n.Held++;
                bool ok = false;
                for (int t = 1; t <= kSaveTries && !ok; t++) ok = make(id, t);
                if (ok) n.Made++; else n.Refused++;
            }
            foreach (ulong id in ids) if (rule(id) == kRsYes) n.Left++;   // read back, not assumed
            return n;
        }
        // EA's travel ignores the save's result and leaves the world: refusing there would lose the whole session
        public static bool SaveRefuses(bool travel, bool left) { return left && !travel; }
        // after a game save: ours, not a player's, unseen, and far before or its home still out
        public static bool SaveResume(bool ours, bool player, bool seen, bool wasFar, bool homeOut) { return ours && !player && !seen && (wasFar || homeOut); }

        // F5 (docs/handoff/far-household-1212.md): the stub takes the reserved vehicle off a Sim it fades when EA's dispose would park
        // or sell it (a Sim with a home; the sale pays the active household). A Sim with no home: EA destroys the car, left to EA.
        // mutant: ["car: a Sim with no car","return hasCar && hasHome;","return hasHome;"]
        // mutant: ["car: homeless Sim's car kept for nobody","return hasCar && hasHome;","return hasCar;"]
        public static bool CarOff(bool hasCar, bool hasHome) { return hasCar && hasHome; }

        // F9 (docs/handoff/far-household-1212.md): the player switched to the family of an NPC we removed. EA's
        // Household.PrepareToBecomeActiveHousehold makes only members that are not in the household's actor list, and a Sim that still
        // fades is in it [verified, EA 1.69 and Steam 1.67 IL]: EA makes no new Sim, then the fade's alarm destroys a household Sim.
        // The return and the save leave household scope alone, so nobody made it again.
        // active: the description is in the active household or its Sim is the selected one. Known scope only: with no active
        // household the caller does not ask, nothing is destroyed and nothing is made. kHhEnd: the fading Sim goes now, as before a
        // save (DsBeforeSave); kHhMake: no Sim, made at the home's entry point as EA makes a missing member; kHhWait: destroyed and
        // not disposed yet, or no make in this game state. skip: away (boarding school, a trip), dead, deleted, no home: EA's.
        // mutant: ["switch: an NPC's fade ended","if (!active) return kHhNone;",""]
        // mutant: ["switch: destroyed twice","if (doomed) return kHhWait;",""]
        // mutant: ["switch: the fade still destroys the household Sim","if (fading) return kHhEnd;",""]
        // mutant: ["switch: a second body","if (hasSim || skip) return kHhNone;","if (skip) return kHhNone;"]
        // mutant: ["switch: boarding school child made","if (hasSim || skip) return kHhNone;","if (hasSim) return kHhNone;"]
        // mutant: ["switch: made in Edit Town","return held ? kHhWait : kHhMake;","return kHhMake;"]
        // mutant: ["switch: never made","return held ? kHhWait : kHhMake;","return kHhWait;"]
        public const int kHhNone = 0, kHhEnd = 1, kHhWait = 2, kHhMake = 3;
        public static int HouseholdClaim(bool active, bool fading, bool doomed, bool hasSim, bool skip, bool held)
        {
            if (!active) return kHhNone;
            if (doomed) return kHhWait;
            if (fading) return kHhEnd;
            if (hasSim || skip) return kHhNone;
            return held ? kHhWait : kHhMake;
        }

        // a later make waits for the whole page-in: live native answer, home in, not in the sliced pipeline, its checks done
        public static bool LaterReady(bool live, bool pipeline, bool checking) { return live && !pipeline && !checking; }

        // a resident skipped at load for a clouded home waits while that holds; away (boarding school, a passport trip) waits too
        public static bool LaterEnds(int r) { return r != kRsClouded && r != kRsAway; }

        // docs/handoff/desim-return-1212.md (clouddesimreturn): a claim goes on the return list once its Sim is gone (the caller asked),
        // when it is not far-Sim's, not listed yet, did not use up its tries and the return may make it at all (DrReturnable: scope, dead, odd).
        public const int kRetMaxTries = 3, kRetRetryS = 10, kRetPageGapS = 10;   // [assumed values]
        public static bool RetClaim(bool far, bool listed, int tries, bool returnable) { return !far && !listed && tries < kRetMaxTries && returnable; }
        // Reinstate's rules with the clouded home last: a dead, odd or household Sim never pages a home in. Away is asked before an act.
        public static int RetDecide(bool hasSim, bool player, bool homeClouded, bool dead, bool odd)
        {
            int r = Reinstate(hasSim, player, false, false, dead, odd);
            return r == kRsYes && homeClouded ? kRsClouded : r;
        }
        // a home pages in only for a Sim we removed (a claim): one the file holds without a Sim has none in vanilla either
        // farrebuildunseen: a rebuild that may wait does so while every spot is seen, up to the limit. clouddesimwake: which claims a hook wakes.
        // mutant: ["rebuild: an unseen spot waits","return !unseenSpot && waitedUs <","return waitedUs <"]
        // mutant: ["rebuild: waits for ever","return !unseenSpot && waitedUs < kFrbWaitS * 1000000L;","return !unseenSpot;"]
        // mutant: ["rebuild: limit off by one","waitedUs < kFrbWaitS","waitedUs <= kFrbWaitS"]
        // mutant: ["claim wake: has a Sim already","return !hasSim && !worldEnds && returnable && !away;","return !worldEnds && returnable && !away;"]
        // mutant: ["claim wake: world ends","return !hasSim && !worldEnds && returnable && !away;","return !hasSim && returnable && !away;"]
        // mutant: ["claim wake: scope, dead, odd","return !hasSim && !worldEnds && returnable && !away;","return !hasSim && !worldEnds && !away;"]
        // mutant: ["claim wake: away","return !hasSim && !worldEnds && returnable && !away;","return !hasSim && !worldEnds && returnable;"]
        public const int kFrbWaitS = 20;   // [assumed]
        // farrebuildunseen, a far record: its own spot is asked before the home footpath when it has a placeholder, or when the spot is
        // known and not on a lot that is out (a build there would page the lot in). far-review-1212 M2.
        // mutant: ["own first: unknown spot","return placeholder || (known && !spotOut);","return placeholder || !spotOut;"]
        // mutant: ["own first: spot on a lot that is out","return placeholder || (known && !spotOut);","return placeholder || known;"]
        // mutant: ["own first: never without a placeholder","return placeholder || (known && !spotOut);","return placeholder;"]
        public static bool TakeOwnFirst(bool placeholder, bool known, bool spotOut) { return placeholder || (known && !spotOut); }
        public const int kSrcOwn = 0, kSrcFootpath = 1, kSrcEntry = 2, kSrcLeast = 3, kSrcs = 4;
        public static string SrcName(int s) { return s == kSrcOwn ? "own" : s == kSrcFootpath ? "footpath" : s == kSrcEntry ? "entry" : "least-visible"; }
        public static bool RebuildWaits(bool unseenSpot, long waitedUs) { return !unseenSpot && waitedUs < kFrbWaitS * 1000000L; }
        public static bool ClaimWakes(bool hasSim, bool worldEnds, bool returnable, bool away) { return !hasSim && !worldEnds && returnable && !away; }
        // clouddesimtied: why an NPC must not lose its body (0 = nothing). KeptWhy: the same for a Sim ClearArea kept, for the counters;
        // a household Sim standing on the lot and the older odd Sims (role, genie ...) are no tie.
        // mutant: ["tie: pregnant","if (pregnant) return kTiePregnant;",""]
        // mutant: ["tie: romance","if (romance) return kTieRomance;",""]
        // mutant: ["tie: guest","if (guest) return kTieGuest;",""]
        // mutant: ["tie: phone","return phone ? kTiePhone : 0;","return 0;"]
        // mutant: ["kept: household on the lot counted","return onLot ? 0 : kTieHeading;","return kTieHeading;"]
        // mutant: ["kept: household heading there","return onLot ? 0 : kTieHeading;","return 0;"]
        // mutant: ["kept: carried","return carried ? kTieCarried : tie;","return tie;"]
        public const int kTiePregnant = 1, kTieCarried = 2, kTiePhone = 3, kTieRomance = 4, kTieGuest = 5, kTieHeading = 6, kTieUnknown = 7, kTies = 8;
        static readonly string[] sTie = { "none", "pregnant", "carried", "phone", "romance", "guest", "household-heading", "unknown" };
        public static string TieName(int t) { return t >= 0 && t < kTies ? sTie[t] : "tie " + t; }
        public static int TieWhy(bool pregnant, bool romance, bool guest, bool phone)
        {
            if (pregnant) return kTiePregnant;
            if (romance) return kTieRomance;
            if (guest) return kTieGuest;
            return phone ? kTiePhone : 0;
        }
        public static int KeptWhy(bool player, bool onLot, bool carried, int tie)
        {
            if (player) return onLot ? 0 : kTieHeading;
            return carried ? kTieCarried : tie;
        }
        public static bool RetLoadsHome(bool keep, bool claim) { return keep && claim; }
        // one list entry per pass. rs = RetDecide's answer now (scope first: household, selected, unknown = drop). busy: the home is
        // being clouded or queued for it; ready = LaterReady; rate: no make yet this pass and its retry time has come; keep =
        // RetLoadsHome (a waiting resident pages its home in); pageOk: the page-in gap is over and the home is not loading already.
        public const int kRetDrop = 0, kRetMake = 1, kRetPageIn = 2, kRetAway = 3, kRetHome = 4, kRetBusy = 5, kRetSeen = 6, kRetRate = 7, kRetSteps = 8;
        static readonly string[] sRet = { "drop", "make", "pagein", "wait-away", "wait-home", "wait-busy", "wait-seen", "wait-rate" };
        public static string RetName(int s) { return s >= 0 && s < sRet.Length ? sRet[s] : "step " + s; }
        public static int RetStep(int rs, bool busy, bool ready, bool unseen, bool rate, bool keep, bool pageOk)
        {
            if (rs != kRsYes && rs != kRsClouded) return kRetDrop;   // somebody made it, or it is not ours any more
            if (busy) return kRetBusy;
            if (rs == kRsClouded) return keep && pageOk ? kRetPageIn : kRetHome;
            if (!ready) return kRetBusy;
            if (!rate) return kRetRate;   // before unseen: the caller asks the camera only for the one it may make
            return unseen ? kRetMake : kRetSeen;
        }

        // docs/386 G2 (rerun-open-1209): NRaas RecoverMissingSimTask.Allowed (Overwatch's RecoverMissingSims alarm, ErrorTrap's
        // CheckRecovery 1 sim-minute after a load) rebuilds a resident with no Sim ON its home lot; on a clouded home that is a
        // Sim on a terrain-only lot. Refused only while the stub is on, for an NPC (scope Other; unknown = household) with no Sim
        // whose home is clouded or whom far-Sim holds (FS-16 record). Anything else: the mod's own answer.
        public static bool RecoverRefused(bool stubOn, bool hasSim, bool player, bool homeClouded, bool farHeld)
        {
            if (!stubOn || hasSim || player) return false;
            return homeClouded || farHeld;
        }

        // harness desimhome forcing (rerun-open-1209, sv-clouded-proxy 1209 "gohome-check none (gone 4)"): no de-instantiated
        // resident's home was still out, so the check is forced: that resident's loaded home is re-clouded first. kHfYes only for an
        // NPC with no Sim whose home exists, is loaded, and was not tried this world.
        public const int kHfYes = 0, kHfHasSim = 1, kHfScope = 2, kHfNoHome = 3, kHfOut = 4, kHfTried = 5;
        public static int HomeForce(bool hasSim, bool player, bool hasHome, bool homeOut, bool tried)
        {
            if (hasSim) return kHfHasSim;
            if (player) return kHfScope;
            if (!hasHome) return kHfNoHome;
            if (homeOut) return kHfOut;
            if (tried) return kHfTried;
            return kHfYes;
        }

        // armed: the stub on, a save load (a new game has no de-sims) in the home world (a travel load back home counts; a
        // vacation / university / future world never)
        public static bool ArmOn(bool stubOn, bool newGame, bool awayWorld) { return stubOn && !newGame && !awayWorld; }

        // after one make (tries = 1 at the pass, 2 at the retry): made = done; failed = retry once on the next frame, then give up
        public const int kRtDone = 0, kRtRetry = 1, kRtGiveUp = 2;
        public const int kRsMaxTries = 2;
        public static int AfterTry(bool made, int tries)
        {
            if (made) return kRtDone;
            return tries < kRsMaxTries ? kRtRetry : kRtGiveUp;
        }
        public static string TryTail(int next) { return next == kRtRetry ? " failed (retry next frame)" : next == kRtGiveUp ? " failed (after retry)" : ""; }

        // reason code for FarSurface.TakeForUnload (1 born, 2 recloud, 3 street, 4 tile)
        public static int ReasonCode(string reason)
        {
            return reason == "born" ? 1 : reason == "recloud" ? 2 : reason == "street" ? 3 : reason == "tile" ? 4 : 0;
        }
    }
}
