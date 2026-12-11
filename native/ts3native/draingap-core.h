// docs/718 [RouteAsync] DrainGap: when the route worker leaves a gap before its next job so the sim thread's next poll can
// apply D's deferred footprint records with no wait. No Windows or game type here (startpark-test.h runs it as it is).
//
// DiscPoll (discourage.cpp) applies the records only when no job runs. The worker takes its next queued job at once, so in
// a burst of jobs no poll finds a gap; at kDiscMaxAgeMs the poll waits on the sim thread for the running job (site "disc":
// 9,121 waits, 233 s in the 300 logs since 12-05, docs/718 §1). A gap asked once the oldest record is half that old lets the
// next poll drain for free, before the wait is due.
#pragma once

struct DgIn {
    int mode, hh;       // [RouteAsync] DrainGap / DrainGapHh
    bool asyncOn;       // Mode 1 and installed
    bool npc;           // the job about to start is an unseen or seen-NPC route's (kdScope 2 / 3, or the UnseenFallback mark)
    unsigned count;     // deferred records queued
    unsigned ageMs;     // age of the oldest one
    unsigned minAgeMs;  // kDgAgeMs
};

// true = hold this job's start for one gap (the caller bounds it: kDgHoldMs, or the first sim drain or wait).
// A household, selected or unknown-scope Sim's job starts at once unless DrainGapHh=1.
static bool DgWants(const DgIn& s) {
    if (s.mode != 1 || !s.asyncOn) return false;
    if (!s.count || s.ageMs < s.minAgeMs) return false;  // nothing queued, or young: the forced wait is far off
    return s.hh == 1 || s.npc;
}
