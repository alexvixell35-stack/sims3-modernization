// docs/717 [RouteAsync] StartPark: when a START / READY poll may leave an overdue footprint drain for a later poll instead of
// waiting on the sim thread for the running route job. No Windows or game type here (startpark-test.h runs it as it is).
//
// DiscPoll (discourage.cpp) applies D's deferred footprint records at our GetOptionHook points; with a record older than
// kDiscMaxAgeMs it waits for the running job first (WaitAsyncDone at site "disc"). At START that wait is the sim thread
// standing still for the rest of another route's plan (docs/717 §1: 109 hitches, up to 4.1 s). The caller's task sits at
// its root there and sleeps anyway while its own job runs, so the poll leaves the drain, the START parks (J_PEND, as
// RemovalFirst and M1Retry park) and the task's READY polls drain at the first one that meets no running job.
#pragma once

struct StpIn {
    int mode, hh;     // [RouteAsync] StartPark / StartParkHh
    bool start;       // a START point (parks its route); else READY (answers "not yet" or collects, drain or not)
    bool asyncOn;     // Mode 1 and installed
    bool owner;       // the caller is the jobs' owner thread (the sim thread)
    bool draining;    // inside a drain (an event handler's nested poll)
    bool inInvoke;    // inside a managed call the running job posted: the job waits for us, DiscPoll's rule stays
    bool jobRuns;     // a route job runs now
    bool canYield;    // the caller's task is at its root interpreter state (CanYield)
    bool unseen;      // the route is known unseen (ts3fixes scope 2, or the UnseenFallback mark)
    unsigned count;   // deferred records queued
    unsigned ageMs;   // age of the oldest one
    unsigned maxAgeMs;  // kDiscMaxAgeMs
};

// true = DiscPoll would wait for the running job here and the caller can sleep instead: leave the drain.
// A START parks only for a route known unseen unless StartParkHh=1 (household, selected, seen-NPC and unknown-scope Sims
// keep the wait). READY has no scope rule: its answer does not depend on the drain.
static bool StpWants(const StpIn& s) {
    if (s.mode != 1 || !s.asyncOn || !s.owner) return false;
    if (!s.count || s.draining || !s.jobRuns || s.ageMs < s.maxAgeMs) return false;  // DiscPoll does not wait: nothing to leave
    if (s.inInvoke || !s.canYield) return false;                                     // the caller cannot sleep
    return !s.start || s.hh == 1 || s.unseen;
}

// The worker-start hold a left drain sets: live for maxMs after the poll that set or renewed it (tick), wrap-safe.
static bool StpHoldLive(long hold, unsigned now, unsigned tick, unsigned maxMs) { return hold && (unsigned)(now - tick) < maxMs; }
