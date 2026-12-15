namespace Ts3Fixes
{
    // Game-independent rules of SeasonsFix1215.cs (docs/2064). Self-check: tools/selftest/ssnfix1215.
    public static class SeasonsFix1215Core
    {
        // soccerskillindex: SoccerGoal.kGreaterSkillSuccessChances[d] is read with d = the skill difference, but the tunable says the first
        // value is for a difference of 1. Returns the array EA's unchanged read needs: shifted[d] = orig[d - 1] (index 0 is never read,
        // it repeats orig[0]). One entry longer, so a difference of 10 no longer throws. The input is not changed.
        public static float[] ShiftChances(float[] orig)
        {
            if (orig == null || orig.Length == 0) return orig;
            float[] s = new float[orig.Length + 1];
            s[0] = orig[0];
            for (int i = 0; i < orig.Length; i++) s[i + 1] = orig[i];
            return s;
        }

        // springdancemail: EA calls FestivalTicket.GrantFestivalTickets only after Mailbox.AddMail delivered the sculpture. When the grant
        // fails (full inventory) EA's else-branch then puts the mailed sculpture into the inventory or destroys it and sends no win event.
        // Inside the judging, treat the failed grant as done so the sculpture stays in the mailbox and the win event goes out.
        public static bool GrantResult(bool grantOk, bool judging, bool on)
        {
            return grantOk || (judging && on);
        }
    }
}
