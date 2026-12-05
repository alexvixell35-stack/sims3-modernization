namespace Ts3Fixes
{
    // Rules of ceventstale and schooloppkeep (docs/969, docs/972), pure so tools/selftest/cevent checks them offline.
    public static class CEventStaleCore
    {
        public const int kRun = 0, kDrop = 1, kWould = 2;

        // A career event alarm (CareerEventManager.RunEventDelegate / SureShotEventDelegate) fires. EA's
        // IsValidToTriggerCareerEvent reads Career.CareerLoc.Owner whenever Career.IsAtWork is true; Career.LeaveJobNow sets
        // CareerLoc to null and removes neither event alarm. held: the career is still the Sim's occupation or school.
        // A stale alarm is dropped (with the manager's other event alarm); anything else runs EA's body unchanged.
        public static int Fire(bool on, bool hasCareer, bool hasOwner, bool held, bool hasLoc, bool hasLocOwner)
        {
            if (hasCareer && hasOwner && held && hasLoc && hasLocOwner) return kRun;
            return on ? kDrop : kWould;
        }
    }

    public static class SchoolOppKeepCore
    {
        public const int kEa = 0, kKeep = 1, kWould = 2;

        // OpportunityManager.CancelOpportunityByCategory(Career). A teen holds two careers (School and a part-time job) that
        // share the one Career opportunity slot. Career.LeaveJobNow cancels that slot for whichever of the two is left. The
        // career being left is the one still assigned whose CareerLoc LeaveJobNow has just set to null; the other is kept.
        //   schoolLocNull / jobLocNull: that career's CareerLoc is null (exactly one: the cancel comes from its LeaveJobNow).
        //   inKeeper / inLeaver: the active opportunity is one of that career's event opportunities (or in its chain).
        // Kept only when the opportunity provably belongs to the career that stays and not to the one being left.
        public static int Cancel(bool on, bool careerCategory, bool hasSchool, bool hasJob, bool schoolLocNull, bool jobLocNull, bool hasActive, bool inKeeper, bool inLeaver)
        {
            if (!careerCategory || !hasSchool || !hasJob || !hasActive) return kEa;
            if (schoolLocNull == jobLocNull) return kEa;  // no leave in progress (an age-up cancel), or both broken
            if (!inKeeper || inLeaver) return kEa;
            return on ? kKeep : kWould;
        }

        // True when any id of chain (the opportunity, its parents, the opportunities that lead to it) is in eventOpps.
        public static bool InChain(ulong[] chain, int chainCount, ulong[] eventOpps, int eventCount)
        {
            if (chain == null || eventOpps == null) return false;
            for (int i = 0; i < chainCount && i < chain.Length; i++)
            {
                if (chain[i] == 0) continue;
                for (int j = 0; j < eventCount && j < eventOpps.Length; j++) if (eventOpps[j] == chain[i]) return true;
            }
            return false;
        }
    }
}
