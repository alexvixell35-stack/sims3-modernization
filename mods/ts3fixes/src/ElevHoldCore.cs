namespace Ts3Fixes
{
    // Game-independent rules of elevhold / elevholdhh (ElevHold.cs, docs/952). Offline selftest: tools/selftest/elevhold.
    //
    // EA holds a boarded car for kMinutesToHoldElevator (5 sim-min, renewed by each rider) so more riders can step in, and
    // just as long at a floor that called the car on its way. The hold never asks whether anybody can still come: 23,040
    // logged launches (elevtriplog, run logs to 2026-12-04) carried 1.05 riders each and waited 6.1 sim-min in the car,
    // 92 % of them for the whole hold, while every other floor of the column waited too (the doors refuse their lane while
    // the car is in use). This decides, per check of a held car, whether to launch now, keep EA's hold, or stretch it a
    // little for a rider about to step in.
    public static class ElevHoldCore
    {
        public const int kNone = 0, kKeep = 1, kLaunch = 2, kWould = 3, kExempt = 4, kExtend = 5;
        public static readonly string[] kNames = { "none", "keep", "launch", "would", "exempt", "extend" };

        public const float kInfinite = 1e9f;
        public const float kStepMinutes = 0.5f;        // one check per half sim-minute while the car is held
        public const float kMinHoldMinutes = 1f;       // the last rider has sat at least this long (the doors' own animation)
        public const float kJoinMarginMinutes = 0.5f;  // a joiner's slack after its walk
        public const float kExtendMaxMinutes = 2f;     // at most this much longer than EA's hold, per held car
        public const float kWalkMetersPerMinute = 1.5f;  // FacilityPlanCore's walk (1 sim-min = 1 s at speed 1)

        // Straight-line walk to the doors: never longer than the real route, so the estimate errs toward EA's hold.
        public static float JoinEta(float meters) { return meters < 0f ? kInfinite : meters / kWalkMetersPerMinute; }

        // on / inScope: the switch, and every rider is in its scope (NPCs: elevhold; household or selected: elevholdhh too).
        // ready: every rider sits in the car (EA's IsElevatorReadyForLaunch); eaDue: EA's own hold has run out (its launch
        // flag is set, or it has no alarm). heldMin: since the last rider sat down. joinEta: the soonest Sim on this floor
        // whose route boards these doors in the car's direction (kInfinite: none). eaLeftMin: EA's hold left.
        // extendedMin: what this car's hold was already stretched by. extendTo: the new hold left for kExtend.
        public static int Decide(bool on, bool inScope, bool ready, bool eaDue, float heldMin, float joinEta, float eaLeftMin, float extendedMin, out float extendTo)
        {
            extendTo = 0f;
            if (eaDue) return kNone;                    // EA launches now anyway
            if (!ready) return kKeep;                   // a rider is still stepping in: EA's code
            if (joinEta < kInfinite)
            {
                if (joinEta <= eaLeftMin) return kKeep;  // EA's hold catches the joiner: one ride for both
                float need = joinEta + kJoinMarginMinutes - eaLeftMin;
                if (extendedMin + need <= kExtendMaxMinutes)
                {
                    extendTo = joinEta + kJoinMarginMinutes;
                    return !on ? kWould : !inScope ? kExempt : kExtend;
                }
                // too far to wait for: the same as nobody coming
            }
            if (heldMin < kMinHoldMinutes) return kKeep;
            if (eaLeftMin <= kStepMinutes) return kNone;  // EA launches within this step: nothing to win
            return !on ? kWould : !inScope ? kExempt : kLaunch;
        }

        // Riders' scope: every rider an NPC, or the household switch on as well.
        public static bool InScope(int riders, int playerRiders, bool hhOn) { return riders > 0 && (playerRiders == 0 || hhOn); }
    }
}
