namespace Ts3Fixes
{
    // Game-independent rules of levelpin / levelpinhh (LevelPin.cs, docs/699). Checked offline by tools/selftest/levelpin.
    public static class LevelPinCore
    {
        public const int kNone = 0, kExempt = 2, kGo = 3;

        // The case: the engine's level of a Sim standing free on a lot is not the level of the floor under its position (same
        // lot, valid floor). Only the level is compared: the engine looks the room up at its stored level.
        public static bool Differs(bool free, bool sameLot, bool liveValid, int engineLevel, int liveLevel)
        {
            return free && sameLot && liveValid && engineLevel != liveLevel;
        }

        // Scope: levelpin = Sims the player does not control; levelpinhh adds household and selected Sims and works only with
        // levelpin on (the hook reads nothing while levelpin is off).
        public static int Scope(bool on, bool hhOn, bool player)
        {
            if (!on) return kNone;
            if (player) return hhOn ? kGo : kExempt;
            return kGo;
        }

        // One refresh per Sim in kCoolMs of real time: a floor the engine and the lot query read differently (no pin) asks once.
        public const int kCoolMs = 10000;

        public static bool Cooling(bool tried, int now, int last)
        {
            return tried && unchecked(now - last) >= 0 && unchecked(now - last) < kCoolMs;
        }

        // Native answer (LevelPinNative.Refresh, levelpin.cpp) and the engine level read back -> counter offset from 8870:
        // 3 fixed (now the floor's level), 4 refreshed but still differs, 5 not pinned (nothing touched), 6 not now / no record /
        // no native call.
        public static int Outcome(int code, bool nowMatches)
        {
            if (code >= 1) return nowMatches ? 3 : 4;
            if (code == 0) return 5;
            return 6;
        }
    }
}
// mutant: ["routing Sim refreshed","return free && sameLot && liveValid","return sameLot && liveValid"]
// mutant: ["household without the hh switch","if (player) return hhOn ? kGo : kExempt;","if (player) return kGo;"]
// mutant: ["hh switch alone acts","if (!on) return kNone;","if (!on && !hhOn) return kNone;"]
// mutant: ["no cool-down","return tried && unchecked(now - last) >= 0 && unchecked(now - last) < kCoolMs;","return false;"]
// mutant: ["still wrong reads as fixed","return nowMatches ? 3 : 4;","return 3;"]
