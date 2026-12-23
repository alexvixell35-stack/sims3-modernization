namespace Ts3Fixes
{
    // Game-independent rule of svcleavealarm (SvcLeaveAlarm.cs, docs/12100). Self-check: tools/selftest/svcleavealarm.
    public static class SvcLeaveAlarmCore
    {
        // What a work-alarm callback (MaidSituation.TimeToFinish, BabysitterSituationBase.Babysitting.CheckForChild) does.
        // kEa = EA's callback, kSkip = nothing (the worker is already leaving or being fired), kDrop = the situation has ended:
        // remove the repeating alarm the way EA's EndService does.
        public const int kEa = 0, kSkip = 1, kDrop = 2;

        // The states a service situation enters once its leave is decided: ServiceSituation.LeaveLot<T> (dismissed, job
        // done, quit) and the service's own NPCIsFired (the fired worker's last social, then LeaveLot and FireSim).
        // mutant: ["leave missed","== \"LeaveLot`1\"","== \"LeaveLot\""]
        public static bool Leaving(string stateName)
        {
            return stateName == "LeaveLot`1" || stateName == "NPCIsFired";
        }

        // on: svcleavealarm. An EA bug fix for every lot (no household gate: nothing is teleported, faked or saved
        // differently; the callback EA meant for the work phase just does not run after it).
        // mutant: ["off acts","!on) return kEa","false) return kEa"]
        // mutant: ["working cut","!Leaving(stateName) && !exited) return kEa","false) return kEa"]
        public static int Decide(bool on, string stateName, bool exited)
        {
            if (!on) return kEa;
            if (!Leaving(stateName) && !exited) return kEa;
            return exited ? kDrop : kSkip;
        }
    }
}
