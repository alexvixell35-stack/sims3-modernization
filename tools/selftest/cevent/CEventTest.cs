using System;
using Ts3Fixes;

// Offline self-check of the docs/969 and docs/972 rules (CEventStaleCore.Fire, SchoolOppKeepCore.Cancel / InChain).
static class CEventTest
{
    static int sFails;
    static void Check(bool ok, string what) { if (!ok) { sFails++; Console.WriteLine("FAIL " + what); } }

    static void Main()
    {
        // ceventstale. Fire(on, hasCareer, hasOwner, held, hasLoc, hasLocOwner)
        Check(CEventStaleCore.Fire(true, true, true, false, false, false) == CEventStaleCore.kDrop, "left career (LeaveJobNow nulled CareerLoc): dropped");
        Check(CEventStaleCore.Fire(true, true, true, true, false, false) == CEventStaleCore.kDrop, "mid-leave (still assigned, CareerLoc null): dropped");
        Check(CEventStaleCore.Fire(true, true, true, true, true, false) == CEventStaleCore.kDrop, "place of work without its rabbit hole: dropped");
        Check(CEventStaleCore.Fire(false, true, true, false, false, false) == CEventStaleCore.kWould, "switch off: counted, EA's body runs");
        for (int m = 0; m < 32; m++)
        {
            bool c = (m & 1) != 0, o = (m & 2) != 0, h = (m & 4) != 0, l = (m & 8) != 0, r = (m & 16) != 0;
            bool healthy = c && o && h && l && r;
            // a held career with a place of work is never touched, switch on or off
            Check((CEventStaleCore.Fire(true, c, o, h, l, r) == CEventStaleCore.kRun) == healthy, "on: EA's body runs only for a healthy held career (" + m + ")");
            Check((CEventStaleCore.Fire(false, c, o, h, l, r) == CEventStaleCore.kRun) == healthy, "off: same split (" + m + ")");
            Check(CEventStaleCore.Fire(false, c, o, h, l, r) != CEventStaleCore.kDrop, "off: never drops (" + m + ")");
        }

        // schooloppkeep. Cancel(on, careerCategory, hasSchool, hasJob, schoolLocNull, jobLocNull, hasActive, inKeeper, inLeaver)
        Check(SchoolOppKeepCore.Cancel(true, true, true, true, false, true, true, true, false) == SchoolOppKeepCore.kKeep, "job left, school's opportunity: kept");
        Check(SchoolOppKeepCore.Cancel(true, true, true, true, true, false, true, true, false) == SchoolOppKeepCore.kKeep, "school left, job's opportunity: kept");
        Check(SchoolOppKeepCore.Cancel(false, true, true, true, false, true, true, true, false) == SchoolOppKeepCore.kWould, "switch off: counted, EA cancels");
        for (int m = 0; m < 256; m++)
        {
            bool cat = (m & 1) != 0, sc = (m & 2) != 0, jb = (m & 4) != 0, sn = (m & 8) != 0, jn = (m & 16) != 0, act = (m & 32) != 0, k = (m & 64) != 0, l = (m & 128) != 0;
            bool keep = cat && sc && jb && act && sn != jn && k && !l;
            Check((SchoolOppKeepCore.Cancel(true, cat, sc, jb, sn, jn, act, k, l) == SchoolOppKeepCore.kKeep) == keep, "on: kept only in the proven case (" + m + ")");
            Check(SchoolOppKeepCore.Cancel(false, cat, sc, jb, sn, jn, act, k, l) != SchoolOppKeepCore.kKeep, "off: never kept (" + m + ")");
        }
        // EA's explicit age-up cancels (no leave in progress: both careers still have their place of work) are untouched
        Check(SchoolOppKeepCore.Cancel(true, true, true, true, false, false, true, true, false) == SchoolOppKeepCore.kEa, "age-up cancel: EA");
        // the leaving career's own opportunity, or one whose owner is unknown, is cancelled as EA does
        Check(SchoolOppKeepCore.Cancel(true, true, true, true, false, true, true, false, true) == SchoolOppKeepCore.kEa, "leaver's own: EA");
        Check(SchoolOppKeepCore.Cancel(true, true, true, true, false, true, true, true, true) == SchoolOppKeepCore.kEa, "offered by both: EA");
        Check(SchoolOppKeepCore.Cancel(true, true, true, true, false, true, true, false, false) == SchoolOppKeepCore.kEa, "owner unknown: EA");

        ulong[] chain = { 7, 5, 0, 0 }, events = { 1, 5, 9 };
        Check(SchoolOppKeepCore.InChain(chain, 2, events, 3), "parent in the event table");
        Check(!SchoolOppKeepCore.InChain(chain, 1, events, 3), "count limits the chain");
        Check(!SchoolOppKeepCore.InChain(chain, 4, new ulong[] { 0, 2 }, 2), "id 0 (Undefined) never matches");
        Check(!SchoolOppKeepCore.InChain(null, 2, events, 3) && !SchoolOppKeepCore.InChain(chain, 2, null, 3), "null tables");
        Check(SchoolOppKeepCore.InChain(chain, 99, events, 99), "counts past the arrays are clamped");

        Console.WriteLine(sFails == 0 ? "cevent selftest: ok" : "cevent selftest: " + sFails + " FAILED");
        Environment.Exit(sFails == 0 ? 0 : 1);
    }
}
