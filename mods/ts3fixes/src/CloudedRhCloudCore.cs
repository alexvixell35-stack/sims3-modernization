using System;
using System.Collections.Generic;

namespace Ts3Fixes
{
    // docs/1003 RabbitHoleCloud ([Clouded] RabbitHoleCloud=1 in ts3native.ini, default 0): partial re-cloud of a rabbit-hole lot.
    // The rabbit holes and their door jigs (by type, closed over parent links: CloudedCore.KeepPlan) stay live; every other lot
    // object pages out. Careers and schools stay intact because the rabbit hole never dies (docs/370 sec. 201 G1-G5 never run).
    // NPCs inside stay inside the kept rabbit hole as EA keeps them: no cancel, no far step, so no shift is paid twice
    // [verified WorkInRabbitHole.cs:268-281: only a cancel ends DoLoop early; FinishWorking pays the hours worked once at the end].
    // Pure rules, no game types (selftest: tools/selftest/rhcloud).
    public static class CloudedRhCloudCore
    {
        public const int kOff = 0, kKeep = 1, kCloud = 2;

        // off: the docs/370 sec. 201 refusal stays. A household / selected / unknown-scope Sim inside any rabbit hole of the lot, a
        // carry blocker (map tag), an empty keep set, a Sim at the door (on the users list but not hidden: entering or leaving) or any
        // unknown fact keeps the whole lot. NPCs inside never block.
        public static int Decide(bool on, bool known, int playerInside, int carryBlockers, int kept, int atDoor)
        {
            if (!on) return kOff;
            if (!known || playerInside > 0 || carryBlockers > 0 || kept <= 0 || atDoor > 0) return kKeep;
            return kCloud;
        }

        // Live scan and page-out: may this Sim be left out of "a Sim is on the lot / refers to the lot"? Only an NPC on a rabbit hole's
        // users list that stands at the hide position: EA lists it before the walk-in and unlists it after the walk-out, so a listed
        // Sim on a door slot is visible and counts [verified RabbitHole.cs AnimateEnterRabbitHole / AnimateExitRabbitHole].
        // player = household, selected or unknown scope: always counts.
        public const float kHideM = 0.5f;
        public static bool Hidden(bool on, bool player, bool listed, float distSq) { return on && !player && listed && distSq < kHideM * kHideM; }

        // EA counts a Sim on the lot: does one count for the rules? listed / kept = its hidden NPCs in the caller's Sim list / left inside
        // by the armed keep set (no longer in that list); other = any other Sim on the lot. None of the three: EA's count stands.
        public static bool SimsOn(int listed, int kept, bool other) { return other || listed + kept == 0; }

        // The in-play trigger (docs/416): may a Sim on the lot be passed over because it stays inside? hidden = Hidden, read now. Once the
        // page-out holds its keep set (armed), only the NPCs that set counted: one that went in later waits for the next round.
        public static bool StaysInside(bool hidden, bool armed, bool counted) { return hidden && (!armed || counted); }

        // A Sim about to walk out of a kept rabbit hole on a paged-out lot: the lot pages in before the walk-out when it is seen. Unseen,
        // the Sim counts as outside from the walk-out on (Hidden false) and the scan's rules answer. Player scope never waits for the scan.
        public static bool ExitPagesIn(bool rowOut, bool player, bool seen) { return rowOut && (player || seen); }

        // churn: was this page-in for a Sim on the lot or on its way? why names the rule that paged the lot in
        public static bool InForSim(string why, string simsOn, string simRefers) { return why != null && (why.Contains(simsOn) || why.Contains(simRefers)); }

        // the page-out vector without the kept ids (kept objects are never reset, judged, detached or destroyed); returns how many left it
        public static int Trim(List<ulong> vector, Dictionary<ulong, bool> keep)
        {
            if (vector == null || keep == null || keep.Count == 0) return 0;
            return vector.RemoveAll(delegate (ulong v) { return keep.ContainsKey(v); });
        }

        // objects left on the lot after the drop that the drop did not explain: kept objects still live are expected
        public static int Left(int onLot, int keptLive) { return keptLive > 0 && onLot >= keptLive ? onLot - keptLive : onLot; }
    }
}
// mutant: ["unlisted hidden","!player && listed && distSq","!player && distSq"]
// mutant: ["hide radius not squared","kHideM * kHideM","kHideM"]
// mutant: ["another Sim on the lot ignored","other || listed + kept == 0","listed + kept == 0"]
// mutant: ["exit of a live lot pages in","rowOut && (player || seen)","(player || seen)"]
// mutant: ["household exit waits","(player || seen)","(seen)"]
// mutant: ["left can go negative","keptLive > 0 && onLot >= keptLive ?","keptLive > 0 ?"]
