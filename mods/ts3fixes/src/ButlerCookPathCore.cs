namespace Ts3Fixes
{
    // Game-independent rules of butlercookpath (ButlerCookPath.cs, docs/2493). Self-check: tools/selftest/butlercookpath.
    public static class ButlerCookPathCore
    {
        // The states of a butler's situation once its leave is decided (ServiceSituation.LeaveLot<T>, NPCIsFired): EA's
        // static path stays there (svcleavealarm decides about those callbacks).
        public static bool Leaving(string stateName)
        {
            return stateName == "LeaveLot`1" || stateName == "NPCIsFired";
        }

        // Does this CheckForChild run with the butler's own rules?
        // mutant: ["leaving butler uses the fix","&& !Leaving(stateName)",""]
        public static bool UseButlerRules(bool on, bool isButler, bool exited, string stateName)
        {
            return on && isButler && !exited && !Leaving(stateName);
        }

        // Babysitter.CanAttendToSim inside a butler's check: EA's answer, or the butler's own ButlerSituation.CanAttendToSim
        // (at home), never a pet.
        // mutant: ["pets attended","&& !pet",""]
        public static bool CanAttend(bool ea, bool pet, bool butlerAttends)
        {
            return ea || (!pet && butlerAttends);
        }

        public const int kNone = 0, kCook = 1, kEaLonely = 2;
        // Babysitter.AttendToNeedsOfSim inside a butler's check. Cooking: the butler's ShouldStartPreparingFoodFor (shouldStart)
        // for a non-toddler when not already cooking, and fewer servings on the lot than Sims the butler would cook for ->
        // try the butler's PrepareFood(true) (kCook). Otherwise, for a Sim EA's static path attends (a child), EA's static
        // body for its lonely branch (kEaLonely), unless EA's static hunger branch would cook (eaWouldCook): that decision
        // belongs to the butler's rule above. An adult the butler adds is only cooked for.
        // mutant: ["static cooking kept","if (eaWouldCook) return kNone;",""]
        // mutant: ["adults chatted","if (!eaAttends) return kNone;",""]
        public static int Attend(bool preparingFood, bool toddlerOrBelow, bool shouldStart, int food, int wanting, bool eaAttends, bool eaWouldCook, bool cookFailed)
        {
            if (!cookFailed && !preparingFood && !toddlerOrBelow && shouldStart && food < wanting) return kCook;
            if (!eaAttends) return kNone;
            if (eaWouldCook) return kNone;
            return kEaLonely;
        }
    }
}
