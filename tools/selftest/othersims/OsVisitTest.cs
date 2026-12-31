using System;
using System.Collections.Generic;
using Ts3Fixes;
using C = Ts3Fixes.OsVisitCore;

static class OsVisitTest
{
    static int bad;
    static void Eq<T>(string name, T got, T want) { if (!Equals(got, want)) { bad++; Console.WriteLine("FAIL " + name + ": " + got + " != " + want); } }

    // a visit that is stuck, idle and on another state than the test names
    static C.Visit V(int scope, int child)
    {
        C.Visit v = new C.Visit();
        v.Scope = scope; v.Child = child; v.Stuck = v.QueueEmpty = true;
        v.Repo = child >= C.kRepoRoute;
        return v;
    }
    static int Main()
    {
        Eq("scope own", C.Scope(true, true, true, false), C.kScopeOwn);
        Eq("scope other", C.Scope(true, true, false, false), C.kScopeOther);
        Eq("scope no lot household", C.Scope(false, true, false, false), C.kScopeUnknown);
        Eq("scope no active", C.Scope(true, false, false, false), C.kScopeUnknown);
        Eq("scope household Sim there", C.Scope(true, true, false, true), C.kScopeGuest);

        Ask("ask own", null, C.kScopeOwn, "live", "household lot");
        Ask("ask unknown", null, C.kScopeUnknown, "live", "unknown household");
        Ask("ask guest", null, C.kScopeGuest, "live", "household Sim there");
        Ask("ask other", null, C.kScopeOther, "hold", "other household");
        Ask("ask no handle", "T.x", C.kScopeOwn, "hold", "no handle T.x");

        C.Visit v;
        foreach (int s in new int[] { C.kScopeOwn, C.kScopeUnknown, C.kScopeGuest })
            for (int c = 0; c <= C.kRepoLeave; c++)
            {
                v = V(s, c); Eq("never touched " + s + "/" + c, C.Plan(v), C.kHold);
                v.Stuck = false; Eq("live " + s + "/" + c, C.Plan(v), C.kLive);
            }
        Eq("D", C.Plan(V(C.kScopeOther, C.kRepoLeave)), C.kNudgeD);
        v = V(C.kScopeOther, C.kRepoLeave); v.Stuck = false; Eq("child changed", C.Plan(v), C.kLive);
        v = V(C.kScopeOther, C.kRepoLeave); v.QueueEmpty = false; Eq("queue busy", C.Plan(v), C.kLive);
        v = V(C.kScopeOther, C.kRepoLeave); v.Nudged = true; Eq("one nudge", C.Plan(v), C.kHold);

        Eq("settle", C.Plan(V(C.kScopeOther, C.kStealing)), C.kSettle);
        v = V(C.kScopeOther, C.kStealing); v.Fought = true; Eq("settle fought", C.Plan(v), C.kHold);
        v = V(C.kScopeOther, C.kStealing); v.StealRunning = true; Eq("settle stealing", C.Plan(v), C.kHold);
        Eq("settle repo", C.Plan(V(C.kScopeOther, C.kRepoTeleport)), C.kSettleRepo);
        v = V(C.kScopeOther, C.kRepoRoute); v.Stuck = false; Eq("settle repo at once", C.Plan(v), C.kSettleRepo);
        v.StealRunning = true; Eq("repossession running", C.Plan(v), C.kHold);
        v.Stuck = true; Eq("repossession stuck", C.Plan(v), C.kSettleRepo);

        Eq("finish ok", C.Outcome(C.kLeaveOk, true, true, true), C.kFinishLeave);
        Eq("finish failed", C.Outcome(C.kLeaveFailed, true, true, true), C.kFinishLeave);
        Eq("occult", C.Outcome(C.kStealing, true, true, true), C.kOccultRoll);
        Eq("alarm", C.Outcome(C.kStealing, false, true, true), C.kAlarmKeeps);
        Eq("police", C.Outcome(C.kStealing, false, false, true), C.kPoliceRoll);
        Eq("theft", C.Outcome(C.kStealing, false, false, false), C.kTheftGoesOn);

        Eq("finish arrested", C.Outcome(C.kWaitByCar, true, true, true), C.kFinishLeave);
        Eq("finish defeated", C.Outcome(C.kWaitApprehended, false, false, false), C.kFinishLeave);
        Eq("child name", C.ChildOf("LeaveUnsuccessful"), C.kLeaveFailed);
        Eq("child name repo", C.ChildOf("Leave"), C.kRepoLeave);
        Eq("child name other", C.ChildOf("RouteToLot"), C.kOtherState);

        Verdict("left ok", C.kLeaveOk, true, true, C.kKeeps, 0, 0);
        Verdict("left failed", C.kLeaveFailed, true, true, C.kReturns, 0, 0);
        Verdict("arrested", C.kWaitByCar, true, true, C.kReturns, 0, 0);
        VerdictRoll("pet scares", C.kStealing, true, true, true, false, C.kReturns, 1, 0);
        VerdictRoll("pet fails, police win", C.kStealing, true, true, false, true, C.kReturns, 1, 1);
        VerdictRoll("police lose", C.kStealing, false, true, false, false, C.kKeeps, 0, 1);
        Verdict("alarm", C.kReactAlarm, false, true, C.kKeeps, 0, 0);
        Verdict("nobody", C.kStealing, false, false, C.kTheftThenKeeps, 0, 0);

        foreach (bool throws in new bool[] { false, true })
        {
            List<int> goods = new List<int> { 1, 2, 3, 4 }; List<int> got = new List<int>(); bool fail = true;
            C.Give<int> give = x => { if (x == 3 && fail) { if (throws) throw new Exception(); return false; } got.Add(x); return true; };
            Eq("refused holds", C.HandOver(goods, give), false);
            Eq("rest stays", string.Join(",", goods), "3,4");
            fail = false;
            Eq("next pass", C.HandOver(goods, give), true);
            Eq("none twice", string.Join(",", got), "1,2,3,4");
        }

        Eq("goods first", C.Step(false, true, 1, true, true, false, 0), C.kStepGoods);
        Eq("goods first, no officer", C.Step(false, true, 1, false, false, false, 0), C.kStepGoods);
        Eq("police before burglar", C.Step(false, true, 0, true, true, false, 0), C.kStepPoliceExit);
        Eq("burglar last", C.Step(false, true, 0, false, false, false, 0), C.kStepBurglarExit);
        Eq("other officer", C.Step(false, true, 0, true, false, false, 0), C.kStepHold);
        Eq("curfew", C.Step(false, true, 0, true, true, true, 0), C.kStepHold);
        Eq("teens", C.Step(false, true, 0, true, true, false, 1), C.kStepHold);
        Eq("no worker", C.Step(false, false, 0, false, false, false, 0), C.kStepHold);
        Eq("exited", C.Step(true, true, 1, true, true, false, 0), C.kStepDone);

        // fight: actor = officer
        Fight("bonehilda actor", x => { x[0].Bonehilda = true; x[1].Martial = true; }, true, -1);
        Fight("bonehilda target", x => { x[1].Bonehilda = true; x[0].Martial = true; }, false, -1);
        Fight("martial actor", x => { x[0].Martial = true; x[1].BodyBuilder = true; }, true, -1);
        Fight("martial target", x => { x[1].Martial = true; }, false, -1);
        Fight("clumsy actor", x => { x[0].Clumsy = true; x[0].BodyBuilder = true; }, false, -1);
        Fight("clumsy target", x => { x[1].Clumsy = true; }, true, -1);
        Fight("builder actor", x => { x[0].BodyBuilder = true; }, true, -1);
        Fight("builder target", x => { x[1].BodyBuilder = true; }, false, -1);
        Fight("base", x => { x[0].Martial = x[1].Martial = true; }, true, 0.5);
        Fight("athletic", x => { x[0].Athletic = 5; x[1].Athletic = -1; }, true, 1.0);
        Fight("traits", x => { x[0].FightTrait = true; x[0].PoliceTrait = true; x[1].PoliceTrait = true; }, true, 0.95);
        Fight("target trait", x => { x[1].FightTrait = true; }, true, 0.3);

        Console.WriteLine(bad == 0 ? "osvisit ok" : "osvisit: " + bad + " FAIL");
        return bad == 0 ? 0 : 1;
    }

    static void Verdict(string name, int child, bool pet, bool officer, int want, int petRolls, int fights)
    {
        VerdictRoll(name, child, pet, officer, false, false, want, petRolls, fights);
    }

    static void VerdictRoll(string name, int child, bool pet, bool officer, bool ran, bool won, int want, int petRolls, int fights)
    {
        int a = 0, b = 0;
        Eq(name, C.Verdict(child, pet, officer, () => { a++; return ran; }, () => { b++; return won; }), want);
        Eq(name + " pet rolls", a, petRolls);
        Eq(name + " fights", b, fights);
    }

    static void Ask(string name, string missing, int scope, string act, string why)
    {
        string got;
        Eq(name + " why", C.Ask(missing, scope, out got), why);
        Eq(name + " act", got, act);
    }

    // p < 0: decided without a roll; else exactly one roll with that p
    static void Fight(string name, Action<C.Fighter[]> set, bool wins, double p)
    {
        C.Fighter[] x = new C.Fighter[2]; set(x);
        int rolls = 0; double seen = -1;
        bool got = C.ActorWins(x[0], x[1], 0.1, 0.2, 0.25, q => { rolls++; seen = q; return true; });
        Eq(name, got, wins);
        Eq(name + " rolls", rolls, p < 0 ? 0 : 1);
        if (p >= 0) Eq(name + " p", Math.Round(seen, 6), p);
    }
}
