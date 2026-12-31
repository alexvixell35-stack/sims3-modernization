// docs/handoff/clouded-burglar-1228.md: burglar and repo man on a lot that clouds. Pure decisions, no game types.
// Own or unknown lot, or a household Sim there: EA runs the visit, we only watch and log.
// Another household's lot: settle (goods, police, burglar).
using System;
using System.Collections.Generic;

namespace Ts3Fixes
{
    public static class OsVisitCore
    {
        public delegate bool Give<T>(T one);          // the game's mscorlib has no Func
        public delegate bool Roll(double p);
        public const int kScopeOther = 0, kScopeOwn = 1, kScopeUnknown = 2, kScopeGuest = 3;
        // lotHousehold: the lot's EffectiveHousehold is set; anything not known counts as unknown, never as another household
        public static int Scope(bool lotHousehold, bool activeKnown, bool isActive, bool householdSimThere)
        {
            if (householdSimThere) return kScopeGuest;     // a household Sim is involved: as the own lot
            if (!lotHousehold || !activeKnown) return kScopeUnknown;
            return isActive ? kScopeOwn : kScopeOther;
        }

        // the read-only ask: the log's why, act = live (EA runs the visit) or hold
        public static string Ask(string missing, int scope, out string act)
        {
            act = "hold";
            if (missing != null) return "no handle " + missing;
            if (scope == kScopeOther) return "other household";
            act = "live";
            if (scope == kScopeGuest) return "household Sim there";
            return scope == kScopeOwn ? "household lot" : "unknown household";
        }

        // the visit's child state
        public const int kOtherState = 0, kStealing = 1, kWaitApprehended = 2, kWaitByCar = 3, kWaitFought = 4, kLeaveOk = 5, kLeaveFailed = 6,
                         kRepoRoute = 7, kRepoWhileRouting = 8, kRepoTeleport = 9, kRepoLeave = 10, kReactAlarm = 11;
        // the child state's type name; "Leave" is only the repo man's
        public static int ChildOf(string name)
        {
            switch (name)
            {
                case "Stealing": return kStealing;
                case "WaitToBeApprehended": return kWaitApprehended;
                case "WaitByCar": return kWaitByCar;
                case "WaitToBeFought": return kWaitFought;
                case "LeaveSuccessful": return kLeaveOk;
                case "LeaveUnsuccessful": return kLeaveFailed;
                case "ReactToAlarm": return kReactAlarm;
                case "Leave": return kRepoLeave;
                default: return kOtherState;
            }
        }

        public const int kLive = 0, kHold = 1, kNudgeD = 2, kSettle = 3, kSettleRepo = 4;

        public struct Visit
        {
            public int Scope, Child;
            public bool Repo, Stuck, QueueEmpty, Fought, StealRunning;     // Stuck: child unchanged for the limit
            public bool Nudged;                                            // this state had its nudge already: no second one
        }

        // not another household's: never touched, kHold only says it is stuck (the log line)
        public static int Plan(Visit v)
        {
            if (v.Scope != kScopeOther) return v.Stuck ? kHold : kLive;
            if (!v.Repo) return v.Fought || v.StealRunning ? kHold : kSettle;
            if (v.Child != kRepoLeave) return v.StealRunning && !v.Stuck ? kHold : kSettleRepo;
            if (!v.Stuck || !v.QueueEmpty) return kLive;                   // with or without a mailbox
            return v.Nudged ? kHold : kNudgeD;
        }

        // how another household's burglary ends, first match (after the goods, police and burglar leave in that order)
        public const int kFinishLeave = 0, kOccultRoll = 1, kAlarmKeeps = 2, kPoliceRoll = 3, kTheftGoesOn = 4;
        public static int Outcome(int child, bool occultOrPet, bool alarmReacting, bool officerOnLot)
        {
            // result exists (a waiting burglar lost his fight): no new roll
            if (child == kLeaveOk || child == kLeaveFailed || child == kWaitApprehended || child == kWaitByCar) return kFinishLeave;
            if (occultOrPet) return kOccultRoll;
            if (alarmReacting) return kAlarmKeeps;
            return officerOnLot ? kPoliceRoll : kTheftGoesOn;
        }

        // what the burglary comes to; each roll at most once, the caller remembers the answer
        public const int kKeeps = 1, kReturns = 2, kTheftThenKeeps = 3;
        public delegate bool Yes();
        public static int Verdict(int child, bool occultOrPet, bool officerOnLot, Yes ranAway, Yes officerWins)
        {
            int outcome = Outcome(child, occultOrPet, child == kReactAlarm, officerOnLot);
            if (outcome == kFinishLeave) return child == kLeaveOk ? kKeeps : kReturns;
            if (outcome == kOccultRoll) return ranAway() ? kReturns : Verdict(child, false, officerOnLot, ranAway, officerWins);
            if (outcome == kAlarmKeeps) return kKeeps;
            if (outcome == kPoliceRoll) return officerWins() ? kReturns : kKeeps;
            return kTheftThenKeeps;
        }

        // one object at a time, off the list only after the hand-over. false = hold, the rest stays for the next pass
        public static bool HandOver<T>(IList<T> goods, Give<T> give)
        {
            while (goods.Count > 0)
            {
                try { if (!give(goods[0])) return false; }
                catch (Exception) { return false; }
                goods.RemoveAt(0);
            }
            return true;
        }

        public const int kStepGoods = 0, kStepPoliceExit = 1, kStepBurglarExit = 2, kStepDone = 3, kStepHold = 4;
        // never the burglar first: the officer's Leave then meets a null. A full list is lost by Exit()
        public static int Step(bool exited, bool worker, int goodsLeft, bool officer, bool officerIsThis, bool curfew, int teens)
        {
            if (exited) return kStepDone;
            if (!worker) return kStepHold;
            if (goodsLeft > 0) return kStepGoods;
            if (!officer) return kStepBurglarExit;
            return officerIsThis && !curfew && teens == 0 ? kStepPoliceExit : kStepHold;
        }

        // one side of EA's fight
        public struct Fighter { public bool Bonehilda, Martial, Clumsy, BodyBuilder, FightTrait, PoliceTrait; public int Athletic; }

        // does the actor (officer) win; EA's order, one roll at most, no clamp
        public static bool ActorWins(Fighter a, Fighter t, double athleticMod, double traitMod, double policeMod, Roll roll)
        {
            if (a.Bonehilda) return true;
            if (t.Bonehilda) return false;
            if (a.Martial != t.Martial) return a.Martial;
            if (a.Clumsy != t.Clumsy) return t.Clumsy;
            if (a.BodyBuilder != t.BodyBuilder) return a.BodyBuilder;
            double p = 0.5 + (Math.Max(0, a.Athletic) - Math.Max(0, t.Athletic)) * athleticMod;
            if (a.FightTrait) p += traitMod;
            if (t.FightTrait) p -= traitMod;
            if (a.PoliceTrait) p += policeMod;
            return roll(p);
        }
    }
}
