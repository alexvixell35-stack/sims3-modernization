namespace Ts3Fixes
{
    // Pure decisions of FieldTripAdult.cs (docs/565; test audit docs/393 part B, gap 9). Only NPC chaperones: EA's adult and
    // educator tests both need IsNPC, so a household Sim is never picked. No game types: compiled offline by tools/selftest/farsimshells.
    public static class FieldTripAdultCore
    {
        // FieldTripAdult.cs decisions (also used by FieldTripAdultChecks.cs)
        // (b) a Sim EA's adult test let through that cannot chaperone: a pet / horse, or a service NPC on the job
        public static bool Unfit(bool on, bool isHuman, bool performingService)
        {
            return on && (!isHuman || performingService);
        }
        // EA's FindRandomAdultTest plus (b), as a pure decision
        public static bool AdultOk(bool on, bool isNpc, bool teenOrBelow, bool atWork, bool failedBefore, bool isHuman, bool performingService)
        {
            return isNpc && !teenOrBelow && !atWork && !failedBefore && !Unfit(on, isHuman, performingService);
        }
        // EA's FindRandomEducatorTest
        public static bool EducatorOk(bool isNpc, bool teenOrBelow, bool failedBefore, bool atWork, bool isEducator)
        {
            return isNpc && !teenOrBelow && !failedBefore && atWork && isEducator;
        }
        // (a) EA's search would spin forever: no educator and no adult can pass
        public static bool NoChaperone(bool on, int educators, int adults)
        {
            return on && educators == 0 && adults == 0;
        }

        // (d) carpool home: 0 = EA's code, 1 = wait for a selected Sim (next tick), 2 = skip the bus (nobody to take home / no home)
        public static int Carpool(bool on, bool hasSelected, bool selectedHasHome, bool selectableParticipantWithHome)
        {
            if (!on || (hasSelected && selectedHasHome)) return 0;
            return !hasSelected && selectableParticipantWithHome ? 1 : 2;
        }

        // FieldTripAdultCheck verdict: a control case that moved is UNEXPECTED; off = all three broken, on = all three fixed
        public static string Verdict(bool control, bool on, bool hang, bool unfit, bool carpool)
        {
            return control ? "UNEXPECTED" : !on ? (hang || unfit || carpool ? "UNEXPECTED" : "BROKEN") : (hang && unfit && carpool ? "FIXED" : "UNEXPECTED");
        }
    }
}
