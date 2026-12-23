using System;
using Ts3Fixes;

// Offline checks of ServiceFixCore (mods/ts3fixes/src/ServiceFix.cs, docs/2040). The mutant rows are EA's own behaviour:
// each one must give the broken result the fix is there to change.
static class ServiceFixTest
{
    static int sFail, sRun;

    static void Check(bool ok, string what)
    {
        sRun++;
        if (!ok) { sFail++; Console.WriteLine("FAIL " + what); }
    }

    // EA's RepoWithRegularRouting.CheckIfHouseholdIsPathetic as numbers (the notices left out)
    static void EaPathetic(ref int funds, ref int debt, bool active)
    {
        if (debt <= 0) return;
        if (active && funds - debt >= 0) funds -= debt;
        debt = 0;
    }

    // RepoWithRegularRouting leaving: the callback paths call EA's settle before SetStateToLeave, Init's path does not;
    // the hook runs inside SetStateToLeave
    static void RepoLeave(bool fixOn, bool initPath, ref int funds, ref int debt)
    {
        if (!initPath) EaPathetic(ref funds, ref debt, true);
        if (fixOn && ServiceFixCore.SettleDue(debt)) EaPathetic(ref funds, ref debt, true);
    }

    // How often FirefighterSituation.ChargeForService runs its callback: the base charge's call plus its own last line
    static int FireCalls(bool fixOn, bool handedToBase)
    {
        return (handedToBase ? 1 : 0) + (ServiceFixCore.FireTail(fixOn, handedToBase) ? 1 : 0);
    }

    // The maidactiveonly hook over Sim time (ServiceFix.cs SvfMaidWaits + NeedsHook): one other household's lot checked
    // every Sim hour, `hours` long, its first check at `startHour`; EA wants a maid from 9 to 11 each day until it sent one
    // that day (a model of EA's daily visit). Returns the Sim hours (from the first check) at which EA's method sent the
    // maid; `capped` counts the waits that reached the cap.
    const long TicksPerHour = 3600;
    static System.Collections.Generic.List<int> MaidVisits(float tunedCap, int startHour, int hours, out int capped)
    {
        var sent = new System.Collections.Generic.List<int>();
        capped = 0;
        bool known = false; long since = 0; int sentDay = -1;
        long cap = (long)(ServiceFixCore.MaidCapHours(tunedCap) * TicksPerHour);
        for (int t = 0; t < hours; t++)
        {
            int clock = startHour + t, day = clock / 24, hod = clock % 24;
            bool held = ServiceFixCore.MaidWaits(true, false, false) && ServiceFixCore.MaidApplies(true, false);
            bool wait = false;
            if (held)
            {
                long now = clock * TicksPerHour;
                switch (ServiceFixCore.MaidStep(known, since, now, cap))
                {
                    case ServiceFixCore.MaidStart: known = true; since = now; wait = true; break;
                    case ServiceFixCore.MaidHold: wait = true; break;
                    case ServiceFixCore.MaidCapped: since = ServiceFixCore.MaidReleased; capped++; break;
                }
            }
            if (wait) continue;
            bool eaNeeds = hod >= 9 && hod <= 11 && sentDay != day;
            if (eaNeeds) { sent.Add(t); sentDay = day; known = false; }
        }
        return sent;
    }

    static int Main()
    {
        // household gate
        Check(ServiceFixCore.Applies(true, false, false) && ServiceFixCore.Applies(true, true, false), "base switch: non-household Sims");
        Check(!ServiceFixCore.Applies(true, false, true), "base switch alone: not a household Sim");
        Check(ServiceFixCore.Applies(true, true, true), "both switches: household Sims too");
        Check(!ServiceFixCore.Applies(false, true, true) && !ServiceFixCore.Applies(false, true, false), "hh switch alone does nothing");
        Check(!ServiceFixCore.PlayerHousehold(true, true, false), "another household: not the player's");
        Check(ServiceFixCore.PlayerHousehold(true, true, true), "the active household: the player's");
        Check(ServiceFixCore.PlayerHousehold(false, true, false) && ServiceFixCore.PlayerHousehold(true, false, false), "no household, or no active household: unknown, counts as the player's");

        // 1. policeprank: which request is a prank
        Check(ServiceFixCore.PrankRequest(true, true, false, true), "prank site (bImmediate) with a live prankster of another home: prank");
        Check(!ServiceFixCore.PrankRequest(false, true, false, true), "curfew check or phone call (no bImmediate): EA's path");
        Check(!ServiceFixCore.PrankRequest(true, false, false, true), "requester gone: EA's path (roundupgone sends the officer away)");
        Check(!ServiceFixCore.PrankRequest(true, true, true, true), "requester of the lot's own household: EA's path");
        Check(!ServiceFixCore.PrankRequest(true, true, false, false), "requester with no home (BringTeensHome needs LotHome): EA's path");

        // 6. butlerweeklyactive
        Check(ServiceFixCore.ButlerNotice(false, false), "switch off (EA): the notice shows for any household");
        Check(!ServiceFixCore.ButlerNotice(true, false), "fix: no notice for a household not played");
        Check(ServiceFixCore.ButlerNotice(true, true), "the player's household: notice");

        // 9. firefightercharge1
        Check(FireCalls(false, true) == 2, "mutant (EA): a false alarm's last firefighter runs the callback twice");
        Check(FireCalls(true, true) == 1, "fix: once, from the base charge");
        Check(FireCalls(true, false) == 1 && FireCalls(false, false) == 1, "no base charge: once, from EA's last line");

        // 5. policeprankcurfew: EA's curfew loop at night
        Check(!ServiceFixCore.CurfewTakes(false, true, false), "mutant (EA): at curfew hours an NPC teen prankster is not taken");
        Check(!ServiceFixCore.CurfewTakes(true, false, true), "mutant (EA): at curfew hours a young adult prankster is not taken");
        Check(ServiceFixCore.CurfewTakes(true, true, false), "an unsupervised teen of the active household: EA's curfew loop takes them");
        Check(!ServiceFixCore.CurfewTakes(true, true, true), "a supervised teen of the active household: not taken");
        Check(ServiceFixCore.NightPrank(true, true, false), "fix: at curfew hours a prankster the loop leaves gets EA's day branch");
        Check(!ServiceFixCore.NightPrank(true, true, true), "a prankster the loop takes: EA's curfew handling");
        Check(!ServiceFixCore.NightPrank(false, true, false), "outside curfew hours: EA's own prankster branch");
        Check(!ServiceFixCore.NightPrank(true, false, false), "no prank request: EA's curfew loop");

        // 3. maidactiveonly
        Check(ServiceFixCore.MaidWaits(true, false, false), "a request on another household's home: the visit waits");
        Check(!ServiceFixCore.MaidWaits(true, false, true), "the active household's home: EA");
        Check(!ServiceFixCore.MaidWaits(false, false, false), "no request: EA (returns false anyway)");
        Check(!ServiceFixCore.MaidWaits(true, true, false), "a move-in scenario (rodents): EA");
        Check(!(ServiceFixCore.MaidWaits(true, false, true) && ServiceFixCore.Applies(true, true, true)), "the active household's home with both switches on: EA");
        Check(!ServiceFixCore.Applies(true, false, ServiceFixCore.PlayerHousehold(false, true, false)), "a lot with no household, hh switch off: EA");
        Check(!ServiceFixCore.Applies(true, false, ServiceFixCore.PlayerHousehold(true, false, false)), "no active household, hh switch off: EA");
        Check(ServiceFixCore.MaidApplies(true, ServiceFixCore.PlayerHousehold(true, true, false)), "maid gate: another household's known home waits");
        Check(!ServiceFixCore.MaidApplies(false, ServiceFixCore.PlayerHousehold(true, true, false)), "maid gate: switch off, EA");
        Check(!ServiceFixCore.MaidApplies(true, ServiceFixCore.PlayerHousehold(false, true, false)), "maid gate: a lot with no household never waits, hh switch on or off (mutant: waits)");
        Check(!ServiceFixCore.MaidApplies(true, ServiceFixCore.PlayerHousehold(true, false, false)), "maid gate: no active household never waits, hh switch on or off (mutant: waits)");
        Check(!ServiceFixCore.MaidApplies(true, ServiceFixCore.PlayerHousehold(true, true, true)), "maid gate: the active household's home never waits");

        // 3. maidactiveonly: the cap on the wait (Sim time)
        long capT = 72 * TicksPerHour;
        Check(ServiceFixCore.MaidCapHours(0f) == 72f && ServiceFixCore.MaidCapHours(-5f) == 72f, "untuned or <= 0: 72 Sim hours");
        Check(ServiceFixCore.MaidCapHours(48f) == 48f, "tuned: as tuned");
        Check(ServiceFixCore.MaidStep(false, 0, 500, capT) == ServiceFixCore.MaidStart, "first held check: a new wait");
        Check(ServiceFixCore.MaidStep(true, 100, 100 + capT - 1, capT) == ServiceFixCore.MaidHold, "under the cap: held");
        Check(ServiceFixCore.MaidStep(true, 100, 100 + capT, capT) == ServiceFixCore.MaidCapped, "at the cap: EA's method, counted");
        Check(ServiceFixCore.MaidStep(true, ServiceFixCore.MaidReleased, 100 + 10 * capT, capT) == ServiceFixCore.MaidEa, "after the cap: EA's method until it sends the maid");
        Check(ServiceFixCore.MaidStep(true, 5000, 10, capT) == ServiceFixCore.MaidStart, "clock behind the wait (another save): a new wait");
        int capped;
        var v = MaidVisits(0f, 9, 24 * 10, out capped);
        Check(v.Count > 0 && v[0] == 72, "held from 9:00 on day 0: EA sends the maid at the cap, 72 Sim hours later (mutant: never)");
        bool gaps = v.Count >= 2;
        for (int i = 1; i < v.Count; i++) gaps &= v[i] - v[i - 1] <= 72 + 24;
        Check(gaps && capped == v.Count, "every wait ends within the cap plus one EA window; one cap count per wait");
        v = MaidVisits(0f, 12, 24 * 5, out capped);
        Check(v.Count == 1 && v[0] == 24 * 4 + 9 - 12 && capped == 1, "cap reached outside EA's hours: EA decides until its next window (day 4 9:00), not another 72 h");
        v = MaidVisits(24f, 9, 24 * 2, out capped);
        Check(v.Count == 1 && v[0] == 24, "tuned 24 Sim hours: the next day's window");

        // 4. repoarrivesettle
        int funds = 1000, debt = 300;
        RepoLeave(false, true, ref funds, ref debt);
        Check(funds == 1000 && debt == 300, "mutant (EA): Init's nothing-to-take path leaves the debt of 300");
        funds = 1000; debt = 300;
        RepoLeave(false, false, ref funds, ref debt);
        Check(funds == 700 && debt == 0, "EA's callback paths settle: 300 from 1000");
        funds = 1000; debt = 300;
        RepoLeave(true, true, ref funds, ref debt);
        Check(funds == 700 && debt == 0, "fix: Init's path settles the same way");
        funds = 1000; debt = 300;
        RepoLeave(true, false, ref funds, ref debt);
        Check(funds == 700 && debt == 0, "fix on a callback path: settled once (EA's call first, the hook finds no debt)");
        funds = 100; debt = 300;
        RepoLeave(true, true, ref funds, ref debt);
        Check(funds == 100 && debt == 0, "funds short: EA clears the debt, funds stay");
        Check(!ServiceFixCore.SettleDue(0) && !ServiceFixCore.SettleDue(-5), "no debt: nothing to do");

        // 7. carpoolreset
        Check(!ServiceFixCore.KeepTimer(0f), "first start (no alarm, time left 0): EA arms it");
        Check(ServiceFixCore.KeepTimer(30f), "alarm still running: kept");
        Check(!ServiceFixCore.KeepTimer(-1f), "alarm fired: EA arms it");

        Console.WriteLine((sFail == 0 ? "ok " : "FAILED ") + (sRun - sFail) + "/" + sRun);
        return sFail == 0 ? 0 : 1;
    }
}
