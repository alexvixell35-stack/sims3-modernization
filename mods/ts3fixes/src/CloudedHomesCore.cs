using System;
using System.Collections.Generic;

namespace Ts3Fixes
{
    // docs/370 §216 (kCloudedHomesAtLoad, default off): an EMPTY home-capable lot (no household lives there) may be born at the
    // mark while the household is unknown, travel worlds and travel-home kinds included; every reader that can put a household
    // on such a lot pages it in first (Lot.MoveIn, the WA arrival deeds pick, the SU arrival pick). Pure, offline-tested
    // (tools/selftest/householdexempt: HhTest + mutants).
    public static class CloudedHomesCore
    {
        public delegate void Run();

        // Mark home gate. Off: CloudedCore.MarkHomeGate (§167) unchanged. On: a known household's home / property refuses (kHome);
        // a home-capable lot is born only when nobody lives there (inhabited kNo); inhabited or unknown stays loaded
        // (kHomeUnknownHh, so §187 can still offer it). The shell runs CloudedCore.HeldGate after this (household / selected /
        // unknown-scope Sims, suitcase, household car), as before.
        public static int MarkGate(int r, bool on, bool householdKnown, bool homeCapable, bool travelHome, bool householdLot, int inhabited)
        {
            if (!on) return CloudedCore.MarkHomeGate(r, householdKnown, homeCapable, travelHome, householdLot);
            if (r != CloudedCore.kCloudable) return r;
            if (householdLot) return householdKnown ? CloudedCore.kHome : CloudedCore.kHomeUnknownHh;   // unknown: a lot any household holds a deed on (CbHomeGate)
            // 1219 household rule: travel homes (base camp, vacation home, dorm, apartment, travel-world house) are where a travelling
            // household lands, so they count as household and never get born (page-in at arrival can be refused: gapb2-homesatload -7)
            if (travelHome) return CloudedCore.kHomeUnknownHh;
            if (!homeCapable) return CloudedCore.kCloudable;
            return inhabited == CloudedCore.kNo ? CloudedCore.kCloudable : CloudedCore.kHomeUnknownHh;
        }

        // A lot EA's arrival can put the travelling household on (decompiled TravelUtil, docs/51 §990): its current home; WA /
        // future: base camp, owned vacation homes in this world, any kEP1_PlayerOwnable lot; SU: coed dorm, dorm, apartment, or
        // any residential lot without a household (EA's MoveIntoUniversityHousehold filters on IsLotEmptyFromObjects, which a
        // born lot answers wrongly, so every one pages in before the pick).
        public static bool ArrivalCandidate(bool university, bool worldLot, bool home, bool baseCamp, bool playerOwnable, bool owned,
            bool dorm, bool apartment, bool residential, bool hasHousehold)
        {
            if (worldLot) return false;
            if (home) return true;
            if (university) return dorm || apartment || (residential && !hasHousehold);
            return baseCamp || playerOwnable || owned;
        }

        // The pre-hook body: every candidate still born pages in (up to tries times, each a whole synchronous page-in) BEFORE
        // the original runs once; lots still born when it runs go to left (the shell logs them). Off: the original only.
        public static void PageBefore(bool on, List<ulong> candidates, Predicate<ulong> born, Predicate<ulong> pageIn, int tries, Run orig, List<ulong> left)
        {
            if (on && candidates != null)
                foreach (ulong id in candidates)
                {
                    for (int t = 0; t < tries && born(id); t++) pageIn(id);
                    if (born(id) && left != null) left.Add(id);
                }
            orig();
        }

        // Scope of the household EA is about to place: no actor known (unknown scope) counts as household; any household-exempt
        // (Fixes.HouseholdExempt) or player-scope (IsPlayerSim) actor makes the page-in required. [Experimental] HouseholdToo
        // never lifts it: this is a destroy + recreate path, so the player-scope count is read next to HouseholdExempt.
        public static bool Required(int actors, int exempt, int playerScope) { return actors == 0 || exempt > 0 || playerScope > 0; }

        public static string UnfinishedLine(ulong id, string why, bool required)
        {
            return "cloudedborn: homes-at-load unfinished lot=0x" + id.ToString("X16") + " why=" + why + " scope=" + (required ? "household" : "npc");
        }

        public static string ArrivalLine(string why, int candidates, int born, int left)
        {
            return "cloudedborn: homes-at-load arrival why=" + why + " candidates=" + candidates + " born=" + born + " left=" + left;
        }
    }
}
