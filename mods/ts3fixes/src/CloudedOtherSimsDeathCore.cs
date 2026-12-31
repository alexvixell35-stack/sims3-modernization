// docs/handoff/clouded-death-1228.md: how a death on a far, unseen lot is ended before the lot is clouded (pure; no game calls).
namespace Ts3Fixes
{
    public static class OsDeathCore
    {
        // the reads for one dying Sim
        public struct In
        {
            public bool Exempt;        // household, selected or unknown scope
            public bool Dying;         // Urnstone.KillSim runs
            public bool Ended;         // already dead by description: never end it twice
            public bool Special;       // scuba, mermaid, vehicle, diving lot
            public bool Pet;
            public bool Reaper;        // reaper body and its situation on the lot
            public bool Smc;           // the situation has its DeathSequence state machine
            public bool Reaping;       // ReapSoul runs on this Sim
            public bool ReaperBusy;    // ReapSoul runs on another Sim
            public bool Home;          // home lot of the active household
            public bool Unlucky, OldAge, Style19, Style19Trait, Flower, PetSaved;
            public int Progress;       // ReapSoul.mDeathProgress while Reaping; 3 and later: EA has decided
            public bool Grave;         // the running scene has its grave
            public int PassesSinceAct; // 0 = nothing done yet
        }
        public struct Out { public int Act; public string Why; public string[] Steps; }

        public const int kNone = 0, kReset = 1, kCleanup = 2, kDirect = 3, kLive = 4, kHold = 5;
        static readonly string[] sActs = { "none", "reset", "cleanup", "direct", "live", "hold" };
        public static string ActName(int act) { return act < 0 || act >= sActs.Length ? "hold" : sActs[act]; }

        // the game side runs these in order and knows no order of its own
        public const string kNoCancel = "nocancel", kResetReaper = "resetreaper", kPrepare = "prepare", kEaCleanup = "eacleanup", kDone = "done8",
                            kGrave = "grave", kPlace = "place", kSchool = "school", kFinalize = "finalize", kCounters = "counters", kPetPool = "petpool",
                            kGhost = "ghostcleanup", kDestroy = "destroy", kMausoleum = "mausoleum", kUseFlower = "useflower", kPetFlag = "petflag", kResetSim = "resetsim", kStyleLives = "style5";

        static Out Do(int act, string why, params string[] steps) { Out o = new Out(); o.Act = act; o.Why = why; o.Steps = steps; return o; }

        static bool UnluckyLives(In i) { return i.Unlucky && !i.OldAge; }
        static bool StyleLives(In i) { return i.Style19 && !i.Style19Trait; }

        // the pet's chance is a die roll: asked once, and only when no earlier rule saves the Sim
        public static bool AskPet(In i)
        {
            i.PetSaved = false;
            int act = Plan(i).Act;
            return (act == kCleanup || act == kDirect) && i.Reaper && !UnluckyLives(i) && !i.Flower;
        }

        public static Out Plan(In i)
        {
            if (i.Exempt) return Do(kNone, "household");
            if (!i.Dying) return Do(kNone, "not dying");
            if (i.Ended) return Do(kHold, "already dead");
            if (i.PassesSinceAct >= 2) return Do(kHold, "still dying after the action");
            if (i.PassesSinceAct > 0) return Do(kHold, "ending");
            if (i.Special) return Do(kHold, "special posture");
            // EA's Cleanup lacks the death style rule of Run: a cut scene would kill a Sim that EA lets live
            if (i.Reaping && StyleLives(i) && i.Progress <= 2)
            {
                if (!i.Grave) return Do(kHold, "scene has no grave yet");
                return Do(kReset, "death style", kNoCancel, kStyleLives, kResetReaper);
            }
            if (i.Reaping) return Do(kReset, "scene running", kNoCancel, kResetReaper);
            if (i.ReaperBusy) return Do(kHold, "reaper busy");
            bool ea = i.Reaper && i.Smc;
            if (!ea && i.Pet) return Do(kHold, "pet without reaper");
            // EA's Cleanup knows the Unlucky and the flower rule, not the other two
            if (!ea && UnluckyLives(i)) return Do(kLive, "unlucky", kResetSim);
            if (StyleLives(i)) return Do(kLive, "death style", kResetSim);
            if (!ea && i.Flower) return Do(kLive, "death flower", kUseFlower, kResetSim);
            if (i.PetSaved) return Do(kLive, "saved by pet", kPetFlag, kResetSim);
            if (ea) return Do(kCleanup, "reaper on the lot", kNoCancel, kPrepare, kEaCleanup, kDone);
            if (i.Home) return Do(kDirect, "no reaper, home lot", kNoCancel, kGrave, kPlace, kSchool, kFinalize, kCounters, kPetPool, kGhost, kDestroy);
            return Do(kDirect, "no reaper", kNoCancel, kGrave, kSchool, kFinalize, kCounters, kPetPool, kGhost, kDestroy, kMausoleum);
        }

        // a cut scene leaves the reaper's state at Reaping, which the idle reaper rule holds
        public static bool ReaperMayLeave(bool actedHere, bool anyDying, bool anyReaping, bool graveFading) { return actedHere && !anyDying && !anyReaping && !graveFading; }

        // the lot is not offered for clouding
        public static bool LotHolds(int dying, bool anyReaping, bool graveFading) { return dying > 0 || anyReaping || graveFading; }
    }
}
