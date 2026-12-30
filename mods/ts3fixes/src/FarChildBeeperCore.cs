namespace Ts3Fixes
{
    // Game-independent rules of the far take of children and beeper careers (FarChildBeeper.cs, docs/1041 §3, §4, build 12-22).
    // Checked offline by tools/selftest/farchildbeeper. Switches farsimchild, farsimbeeper, farwakenosim: default OFF until the
    // game test passes. The fire-without-Sim match itself is FarCbCensusCore.NoSim (shared with the census).
    public static class FarChildBeeperCore
    {
        // ---- children (§4) ----
        // Why a child NPC is not taken. Order = the order the facts are asked (cheap first); each refusal is counted once per Sim.
        public const int COk = 0, CNo = 1, CGhost = 2, CNoHook = 3, CClassmate = 4, CDaycare = 5, CService = 6, CSchoolModded = 7;

        // The child term of the one age test (FarSimT4.cs Ft4AgeOk). child = description age Child, human = human and no plumbot.
        // hookA = FS-8 Hook A patched and its queue reader found: it wakes the held child before its description-owned age-up alarm
        // (docs/1041 §15 R4, as for elders in docs/1056); ghosts need the Sim (as the teen / elder rule).
        // mutant: ["child: switch ignored","if (!on || !child || !human) return CNo;","if (!child || !human) return CNo;"]
        // mutant: ["child: ghosts taken","if (ghost) return CGhost;",""]
        // mutant: ["child: taken without Hook A","if (!hookA) return CNoHook;",""]
        public static int ChildBase(bool on, bool child, bool human, bool ghost, bool hookA)
        {
            if (!on || !child || !human) return CNo;
            if (ghost) return CGhost;
            if (!hookA) return CNoHook;
            return COk;
        }

        // FchOk (§4 C4, C8, C9, §16.1): asked only when ChildBase passed (each fact costs a walk).
        // classmate: a household child's classmate and friend (C4 kept as a refusal: §17 found that a wake at home does not put the
        // classmate back in EA's same-lot pool; the wake-and-place answer waits for Rodney). daycare: an active-household Sim runs a
        // daycare (C8, pick not read). service: a service Sim is active on the child's home lot (C9). schoolModded: a School type
        // from another assembly (NRaas home school, §16.1: taken later once the census counts its daily wake).
        // mutant: ["child: classmate friend taken","if (classmate) return CClassmate;",""]
        // mutant: ["child: daycare ignored","if (daycare) return CDaycare;",""]
        // mutant: ["child: service on lot ignored","if (service) return CService;",""]
        // mutant: ["child: home school taken","return schoolModded ? CSchoolModded : COk;","return COk;"]
        public static int ChildTies(bool classmate, bool daycare, bool service, bool schoolModded)
        {
            if (classmate) return CClassmate;
            if (daycare) return CDaycare;
            if (service) return CService;
            return schoolModded ? CSchoolModded : COk;
        }

        // C10: is hour inside the child curfew [start, end), across midnight (EA tuning 22 -> 6). start == end: no curfew.
        // mutant: ["curfew: midnight wrap lost","return hour >= start || hour < end;","return hour >= start && hour < end;"]
        // mutant: ["curfew: end hour still inside","return start < end ? hour >= start && hour < end","return start < end ? hour >= start && hour <= end"]
        public static bool InCurfew(float hour, float start, float end)
        {
            if (start == end) return false;
            return start < end ? hour >= start && hour < end : CurfewWrap(hour, start, end);
        }
        static bool CurfewWrap(float hour, float start, float end) { return hour >= start || hour < end; }

        // C10: a far child rebuilt from its own spot (no placeholder) during curfew comes back at home, not at a venue.
        // mutant: ["curfew home: switch ignored","return on && child && curfew && !spotAtHome;","return child && curfew && !spotAtHome;"]
        // mutant: ["curfew home: spot at home moved","return on && child && curfew && !spotAtHome;","return on && child && curfew;"]
        public static bool CurfewHome(bool on, bool child, bool curfew, bool spotAtHome) { return on && child && curfew && !spotAtHome; }

        // ---- beeper careers (§3) ----
        public const int BOk = 0, BOff = 1, BFields = 2, BNoHook = 3, BPage = 4;

        // Ft4CareerOk for a Medical or LawEnforcement NPC. fields = every member B1 (and for Medical B6) writes resolved by reflection;
        // a miss refuses (reason beeperPage, docs/1041 B1). hookA as for children: with farcareer off, Hook A must wake the Sim before
        // its work-day-end alarm (LawEnforcement's handler has no null test, C-a). page = a page runs (mIsSpecialWorkTime or
        // mPunishForMissingWork set); only a take site closes it (B1), every other asker (hold at load, hold at save, census) refuses.
        // mutant: ["beeper: switch ignored","if (!on) return BOff;",""]
        // mutant: ["beeper: missing field taken","if (!fields) return BFields;",""]
        // mutant: ["beeper: taken without Hook A","if (!hookA) return BNoHook;",""]
        // mutant: ["beeper: page held outside a take","return page && !atTake ? BPage : BOk;","return BOk;"]
        public static int BeeperTake(bool on, bool fields, bool hookA, bool page, bool atTake)
        {
            if (!on) return BOff;
            if (!fields) return BFields;
            if (!hookA) return BNoHook;
            return page && !atTake ? BPage : BOk;
        }

        // What the take writes on a beeper career (B1 + B6). other = scope Other (not household, selected or unknown scope).
        public const int WFlags = 1, WListener = 2, WHandle = 4, WMust0 = 8;
        // mutant: ["at take: household written","if (!other) return WMust0;",""]
        // mutant: ["at take: punish flag alone left open","if (special || punish) w |= WFlags;","if (special) w |= WFlags;"]
        // mutant: ["at take: listener on a cop","if (medical && listener) w |= WListener;","if (listener) w |= WListener;"]
        // mutant: ["at take: valid handle left","if (medical && handleValid) w |= WHandle;",""]
        public static int AtTake(bool other, bool medical, bool special, bool punish, bool listener, bool handleValid)
        {
            if (!other) return WMust0;
            int w = 0;
            if (special || punish) w |= WFlags;
            if (medical && listener) w |= WListener;
            if (medical && handleValid) w |= WHandle;
            return w;
        }

        // B5 at a rebuild: the beeper object the career field names was destroyed while far (counted and logged; not remade in this
        // build: SetLevel's way of making it is not read yet). wasTaken = our take saw this description with a beeper career.
        // mutant: ["beeper lost: live object counted","return wasTaken && fieldSet && destroyed;","return wasTaken && fieldSet;"]
        public static bool BeeperLost(bool wasTaken, bool fieldSet, bool destroyed) { return wasTaken && fieldSet && destroyed; }

        // B4 / C1 in Hook A (FarSimT4.cs Ft4DueNote): a due alarm of a held record is left to EA (no wake) when the switch is on and
        // its callback is on the fire-without-Sim list (FarCbCensusCore.NoSim, exact names).
        // mutant: ["nosim: switch ignored","return on && listed;","return listed;"]
        public static bool LeaveToEa(bool on, bool listed) { return on && listed; }
    }
}
