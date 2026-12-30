namespace Ts3Fixes
{
    // Game-independent rules of clouded lever 2 (docs/370 §44, switch kCloudedHouseboats, default off): a port (dock) lot, the
    // houseboat hull moored at its Gangway and that hull's houseboat lot are clouded and paged in as one unit. Self-check:
    // tools/selftest/cloudedhouseboats.
    public static class CloudedHouseboatsCore
    {
        // the unit number rides in the skip-list / manifest row ext word, bits 0-3 (docs/370 §55; native stores ext as given,
        // clouded.cpp CL_EXT_UNIT): at most 15 units per world (Isla Paradiso needs 12), a port past the cap stays loaded (kUnitsFull)
        // native CL_MAX: Mark(1) refuses a row past it, so room is asked before anything is destroyed
        public const int kMarkRows = 512;
        public static bool RowsFit(int rows, int more) { return rows + more <= kMarkRows; }
        public const uint kUnitMask = 0x0000000Fu;
        public const int kUnitShift = 0, kMaxUnits = 15;
        public static uint UnitBits(int unit) { return unit < 1 || unit > kMaxUnits ? 0u : (uint)unit << kUnitShift; }
        public static int UnitOf(uint ext) { return ext == ~0u ? 0 : (int)((ext & kUnitMask) >> kUnitShift); }   // ~0 = no row

        // why a port lot is no unit candidate (0 = candidate). Household first: a houseboat of the household, of unknown scope, or
        // driven by a player Sim never clouds; while the household owns or stands on any houseboat every port stays loaded (its port
        // pickers list loaded gangways only, so a clouded port would change what the player sees).
        public const int kCandidate = 0, kHouseholdBoat = 1, kHouseholdSails = 2, kNoGangway = 3, kHullNotDocked = 4, kHullOffDock = 5,
            kHullNoLot = 6, kHullBusy = 7, kUnitsFull = 8, kTwoHulls = 9, kPortHousehold = 10, kDepartSoon = 11;
        static readonly string[] sWhy = { "candidate", "household houseboat", "household sails", "no gangway", "hull not docked",
            "hull not on the dock lot", "hull has no houseboat lot", "hull in use or driven", "unit numbers full", "two hulls claim the gangway",
            "household port lot", "departure due within the page-in lead" };

        // ---- departure gate (docs/370 §174, behind kCloudedHouseboats) ----
        // EA's only NPC departure is Houseboat.NpcMovePortCallback, a NeverPersisted alarm the hull arms at OnStartup (daily, 8-20 h);
        // it moves only a boat whose houseboat lot has a non-active household [verified, decompiled]. A boat whose alarm is due
        // within one page-in lead, or whose helm (or hull) has an interaction queued, or whose alarm time cannot be read, never clouds.
        public const double kDepartLeadMinutes = 150;   // = CloudedCore.kRoleLeadMinutes: one page-in + script init
        public static bool DepartSoon(bool helmQueued, bool alarmKnown, bool alarmArmed, double alarmMinutes, bool npcHousehold)
        {
            if (helmQueued || !alarmKnown) return true;   // unreadable counts as departing (never clouds)
            return npcHousehold && alarmArmed && alarmMinutes <= kDepartLeadMinutes;
        }

        // ---- hull <-> dock pairing (docs/394 I-749-12, behind kCloudedHouseboats) ----
        // The live hull's own port (mPortGangwayId, the save state; EA's MoveToPort sets it) names its dock, not the gangway's
        // back-reference, which a world-builder replay can leave at the world-file dock after a vanilla port move.
        // claims = live hulls whose port gangway is this gangway; backRefLive = the gangway's mHouseboatId resolves to a live hull;
        // backRefClaimsOther = that hull's own port is another gangway.
        public const int kPairNone = 0, kPairLive = 1, kPairBackRef = 2, kPairConflict = 3;
        public static int PairHull(int claims, bool backRefLive, bool backRefClaimsOther)
        {
            if (claims > 1) return kPairConflict;          // vanilla double booking (docs/394 §3.2): stays loaded
            if (claims == 1) return kPairLive;
            // no live hull claims it: the back-reference only when its hull names no other port (fallback, the pre-394 rule)
            return backRefLive && !backRefClaimsOther ? kPairBackRef : kPairNone;
        }
        // docs/370 §217.7 r2: a moving boat matters to a port only when it is heading here (a queued MoveToPort names this lot) or when
        // that cannot be read (queue unreadable, a queued port move without a named lot, a hull driven or in use with no port bound).
        // A hull bound to this port is the separate hull input of EmptyPort.
        public static bool PortHeading(bool queueUnreadable, bool destUnknown, bool destIsThisPort, bool movingUnbound)
        {
            return queueUnreadable || destUnknown || destIsThisPort || movingUnbound;
        }
        // docs/370 §217.7: an empty port re-clouds as a keep row (its gangway stays live, so no unit word is lost). Never with a boat
        // bound, two claims, a boat heading here or of unknown destination (PortHeading), a household claim, or the gangway outside the keep set
        public static bool EmptyPort(bool gangwayKept, bool hull, bool twoHulls, bool boatUnderway, bool householdSails, bool portHousehold)
        {
            return gangwayKept && !hull && !twoHulls && !boatUnderway && !householdSails && !portHousehold;
        }
        public static string Why(int w) { return w >= 0 && w < sWhy.Length ? sWhy[w] : "why " + w; }

        // the houseboat lot's household is the player's: no active household (unknown scope), the active one, or an IsActive one
        public static bool HullHousehold(bool activeNull, bool ownerNull, bool ownerIsActive)
        {
            return activeNull || (!ownerNull && ownerIsActive);
        }

        // hull = a Houseboat is bound to the gangway; hullHousehold = its houseboat lot's household is the player's or unknown
        public static int Candidate(bool householdSails, bool gangway, bool hull, bool hullHousehold, bool docked, bool hullOnDock,
            bool hullLot, bool busy, int unitsSoFar)
        {
            return Candidate(householdSails, gangway, hull, hullHousehold, docked, hullOnDock, hullLot, busy, unitsSoFar, false);
        }

        // twoHulls = PairHull said kPairConflict (any claimer may be the household's: household rules still come first)
        public static int Candidate(bool householdSails, bool gangway, bool hull, bool hullHousehold, bool docked, bool hullOnDock,
            bool hullLot, bool busy, int unitsSoFar, bool twoHulls)
        {
            return Candidate(householdSails, gangway, hull, hullHousehold, docked, hullOnDock, hullLot, busy, unitsSoFar, twoHulls, false, false);
        }

        // portHousehold = the dock lot's own household is the player's or unknown; departSoon = DepartSoon(...) for the hull
        public static int Candidate(bool householdSails, bool gangway, bool hull, bool hullHousehold, bool docked, bool hullOnDock,
            bool hullLot, bool busy, int unitsSoFar, bool twoHulls, bool portHousehold, bool departSoon)
        {
            if (householdSails) return kHouseholdSails;
            if (hull && hullHousehold) return kHouseholdBoat;
            if (portHousehold) return kPortHousehold;
            if (twoHulls) return kTwoHulls;
            if (!gangway) return kNoGangway;
            if (hull && !docked) return kHullNotDocked;
            if (hull && !hullOnDock) return kHullOffDock;
            if (hull && !hullLot) return kHullNoLot;
            if (hull && busy) return kHullBusy;
            if (hull && departSoon) return kDepartSoon;
            if (unitsSoFar >= kMaxUnits) return kUnitsFull;
            return kCandidate;
        }

        // a unit is marked only whole: every member cloudable and markable
        public static bool Whole(int members, int markable) { return members > 0 && markable == members; }

        // after a load: some members born, some not (native refused one at load) -> page the born ones in
        public static bool Split(int listed, int born) { return born > 0 && born < listed; }

        // page-in order: port lots first (the hull and gangway come with the dock's layer, the houseboat lot is parented to the hull),
        // then the rest in list order. Returns indices into isPort.
        public static int[] PageOrder(bool[] isPort)
        {
            int[] o = new int[isPort.Length];
            int k = 0;
            for (int i = 0; i < isPort.Length; i++) if (isPort[i]) o[k++] = i;
            for (int i = 0; i < isPort.Length; i++) if (!isPort[i]) o[k++] = i;
            return o;
        }

        // ---- live feed (CloudedHouseboatsLive.cs) ----
        public const double kFeedRescanMinutes = 120;
        public static bool FeedDue(bool householdKnown, bool homeSet, bool live, bool jobBusy, bool secondPassBusy)
        {
            return householdKnown && homeSet && live && !jobBusy && !secondPassBusy;
        }
        // near = the live scan's page-in distance: a lot fed inside it would page straight back in
        public static bool FeedLot(bool dockNear, bool deckNear) { return !dockNear && !deckNear; }
        // a clouded boat pages in one lead before its sail alarm was due
        public static bool DepartPageIn(double dueMinute, double nowMinute) { return dueMinute - nowMinute <= kDepartLeadMinutes; }
        // an early page-in re-arms EA's sail alarm at OnStartup with a fresh roll: put the original due time back (memory only, never the save).
        // minutes to re-arm with, 0 = leave it (due passed or within the 1-minute floor: the fresh roll is no later than vanilla would be)
        public static float RearmMinutes(double dueMinute, double nowMinute) { double left = dueMinute - nowMinute; return left > 1.0 ? (float)left : 0f; }
        // a deck's tokens: a dock object bound but not yet through PostLoad answers null to GetProxy, EA's own load path asks GetProxyPreInit
        public static T Fallback<T>(T proxy, T preInit) where T : class { return proxy != null ? proxy : preInit; }

        // ---- unit re-cloud (docs/370 §78.2, switch cloudedrecloudunits, default off) ----

        // lowest unit number no live row holds (born and re-clouded units share 1..15); 0 = full
        public static int FreeUnit(int[] used)
        {
            for (int u = 1; u <= kMaxUnits; u++)
            {
                bool taken = false;
                foreach (int x in used) if (x == u) taken = true;
                if (!taken) return u;
            }
            return 0;
        }

        // which unit member the re-cloud unit refusal lets through: the op's houseboat lot first, its port lot only once the
        // houseboat lot is out (the hull rides in the port layer; its Dispose would delete a houseboat lot that is still live)
        public static bool UnitLift(ulong lot, ulong opHb, ulong opPort, bool hbOut)
        {
            if (lot == 0) return false;
            if (lot == opHb) return true;
            return lot == opPort && hbOut;
        }

        // the port lot refused after the houseboat lot went out: true = page the houseboat lot back in now (a unit is out
        // whole or not at all); false = a retry (desim in flight) keeps it out until kUnitRetryUs
        public const long kUnitRetryUs = 55000000L;
        // only a harness op waits with half a unit out; the trigger (ours) brings it back at once, so no save or boat move meets it
        public static bool UnitKeepsHalf(bool retry, bool ours, long waitedUs) { return !UnitUndo(retry && !ours, waitedUs); }
        // the port answer once the houseboat lot's page-in is queued: final, or a retry finds it still out and takes the unit back.
        // No "(retry)" either: the trigger's 30 s cooldown with a cap on successful outs only would page out and in without end
        public static string UndoneAnswer(string portAnswer) { return portAnswer.Replace(" in flight", "").Replace("(retry)", "(undone)"); }
        public static bool UnitUndo(bool retry, long waitedUs) { return !retry || waitedUs >= kUnitRetryUs; }
    }
}
// mutant: ["half: trigger waits like a harness op","!UnitUndo(retry && !ours, waitedUs)","!UnitUndo(retry, waitedUs)"]
// mutant: ["household boat allowed","if (hull && hullHousehold) return kHouseholdBoat;",""]
// mutant: ["household sails ignored","if (householdSails) return kHouseholdSails;",""]
// mutant: ["part unit marks","members > 0 && markable == members","members > 0 && markable > 0"]
// mutant: ["split misses one-of-two","born > 0 && born < listed","born > 0 && born < listed - 1"]
// mutant: ["ports not first","if (isPort[i]) o[k++] = i;","if (!isPort[i]) o[k++] = i;"]
// mutant: ["no-row reads as unit","ext == ~0u ? 0 :",""]
// mutant: ["unit port lifted before the houseboat lot is out","return lot == opPort && hbOut;","return lot == opPort;"]
// mutant: ["free unit reuses a held number","if (x == u) taken = true;",""]
// mutant: ["lone houseboat lot never paged back","return !retry || waitedUs >= kUnitRetryUs;","return waitedUs >= kUnitRetryUs;"]
// mutant: ["two claims pair","if (claims > 1) return kPairConflict;",""]
// mutant: ["live claim ignored","if (claims == 1) return kPairLive;",""]
// mutant: ["stale back-ref used","return backRefLive && !backRefClaimsOther ? kPairBackRef : kPairNone;","return backRefLive ? kPairBackRef : kPairNone;"]
// mutant: ["conflict clouds","if (twoHulls) return kTwoHulls;",""]
// mutant: ["unit op lifts any lot","if (lot == 0) return false;","if (lot != 0) return true;"]
// mutant: ["household port clouds","if (portHousehold) return kPortHousehold;",""]
// mutant: ["departure ignored","if (hull && departSoon) return kDepartSoon;",""]
// mutant: ["departure on an empty dock","if (hull && departSoon) return kDepartSoon;","if (departSoon) return kDepartSoon;"]
// mutant: ["port rule after the conflict","if (portHousehold) return kPortHousehold;","if (twoHulls) return kTwoHulls; if (portHousehold) return kPortHousehold;"]
// mutant: ["paged-back answer still retries","return portAnswer.Replace(\" in flight\", \"\").Replace(\"(retry)\", \"(undone)\");","return portAnswer;"]
// mutant: ["undone unit cools 30 s",".Replace(\"(retry)\", \"(undone)\")",""]
// mutant: ["departure before busy","if (hull && busy) return kHullBusy;","if (hull && departSoon) return kDepartSoon; if (hull && busy) return kHullBusy;"]
// mutant: ["10-arg overload passes departing","unitsSoFar, twoHulls, false, false);","unitsSoFar, twoHulls, false, true);"]
// mutant: ["queued helm ignored","if (helmQueued || !alarmKnown) return true;","if (!alarmKnown) return true;"]
// mutant: ["unreadable alarm clouds","if (helmQueued || !alarmKnown) return true;","if (helmQueued) return true;"]
// mutant: ["lead off by one","alarmMinutes <= kDepartLeadMinutes","alarmMinutes < kDepartLeadMinutes"]
// mutant: ["vacant boat departs","return npcHousehold && alarmArmed","return alarmArmed"]
// mutant: ["unarmed alarm departs","return npcHousehold && alarmArmed && alarmMinutes","return npcHousehold && alarmMinutes"]
// mutant: ["feed: unknown household","return householdKnown && homeSet && live","return homeSet && live"]
// mutant: ["feed: no home","householdKnown && homeSet && live","householdKnown && live"]
// mutant: ["feed: not live","homeSet && live && !jobBusy","homeSet && !jobBusy"]
// mutant: ["feed: job busy","!jobBusy && !secondPassBusy","!secondPassBusy"]
// mutant: ["feed: second pass busy","!jobBusy && !secondPassBusy","!jobBusy"]
// mutant: ["feed: dock near","!dockNear && !deckNear","!deckNear"]
// mutant: ["feed: deck near","!dockNear && !deckNear","!dockNear"]
// mutant: ["departure page-in late","dueMinute - nowMinute <= kDepart","dueMinute - nowMinute < kDepart"]
// mutant: ["empty port: kept gangway ignored","gangwayKept && ",""]
// mutant: ["empty port: hull ignored"," && !hull && !twoHulls"," && !twoHulls"]
// mutant: ["empty port: two hulls ignored"," && !twoHulls && !boatUnderway"," && !boatUnderway"]
// mutant: ["empty port: boat underway ignored"," && !boatUnderway && !householdSails"," && !householdSails"]
// mutant: ["empty port: household sails ignored"," && !householdSails && !portHousehold"," && !portHousehold"]
// mutant: ["empty port: household port ignored"," && !portHousehold;",";"]
// mutant: ["heading: unreadable queue ignored","return queueUnreadable || ","return "]
// mutant: ["heading: unknown destination ignored"," || destUnknown || "," || "]
// mutant: ["heading: this port ignored"," || destIsThisPort || "," || "]
// mutant: ["heading: moving unbound ignored"," || movingUnbound;",";"]
// mutant: ["lead shortened","kDepartLeadMinutes = 150;","kDepartLeadMinutes = 60;"]
// mutant: ["rearm floor dropped","return left > 1.0 ? (float)left : 0f;","return (float)left;"]
// mutant: ["rearm floor off by one","left > 1.0 ?","left > 2.0 ?"]
// mutant: ["rearm wrong sign","double left = dueMinute - nowMinute; return left","double left = nowMinute - dueMinute; return left"]
// mutant: ["fallback ignores pre-init","return proxy != null ? proxy : preInit;","return proxy;"]
// mutant: ["fallback pre-init only","return proxy != null ? proxy : preInit;","return preInit;"]
// mutant: ["fallback wrong winner","return proxy != null ? proxy : preInit;","return preInit != null ? preInit : proxy;"]
