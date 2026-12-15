using FM = Ts3Fixes.FarSimModel;

namespace Ts3Fixes
{
    // Pure decisions of FarSimShadow.cs (test audit docs/393 part B, gap 9): the exclusion order of FsExcl (scope first: household,
    // selected and unknown scope never go far), the drift pair rule, the parked / safe-point inputs of a pass and small helpers.
    // No game types: compiled offline by tools/selftest/farsimshells.
    public static class FarSimShadowCore
    {
        // FsExcl facts, asked in this order; the first true one names the exclusion. Each probe may assume every earlier fact
        // was false (null guards). Gone, no scope data, an IsPlayerSim answer not named above and no autonomy: unknown scope.
        public const int FGone = 0, FNoScopeData = 1, FInActive = 2, FSelected = 3, FPlayer = 4, FNotHuman = 5, FNoHome = 6,
            FService = 7, FNoAutonomy = 8, FSituation = 9, FPregnant = 10, FAgeUp = 11, FDying = 12, FTimedBuff = 13, FTie = 14, kFacts = 15;
        static readonly int[] kExcl = { FM.XUnknownScope, FM.XUnknownScope, FM.XHousehold, FM.XSelected, FM.XUnknownScope, FM.XPet,
            FM.XNoHome, FM.XService, FM.XUnknownScope, FM.XSituation, FM.XPregnant, FM.XAgeUp, FM.XDying, FM.XTimedBuff, FM.XTie };
        public delegate bool Probe(int fact);   // no Func<> in the game's .NET 2.0 profile

        public static int Excl(Probe p)
        {
            for (int f = 0; f < kFacts; f++) if (p(f)) return kExcl[f];
            return FM.XNone;
        }

        // The stand-down lines (docs/handoff/far-standdown-1213.md). Texts a queue's logForbid / logRequire and liveness-ratio.ts read.
        public static readonly string[] kFactName = { "gone", "noScopeData", "activeHousehold", "selected", "playerSim", "notHuman", "noHome",
            "service", "noAutonomy", "situation", "pregnant", "ageUp", "dying", "timedBuff", "tie" };
        public static string DownHead(string reason, long tick, long[] n, int sims, long cut)
        {
            return "farsim: stood down reason=" + reason + " tick=" + tick + " householdInFar=" + n[FM.CHouseholdInFar] + " hhCaught=" + n[FM.CHhCaughtInFar]
                + " drift=" + n[FM.CDriftHousehold] + " ownerConflict=" + n[FM.COwnerConflict] + " sims=" + sims + " more=" + cut;
        }
        static readonly string[] kHitName = { "householdInFar", "hhCaught", "drift", "ownerConflict" };
        public static string DownSim(FM.Hit h)
        {
            int c = h.Counter == FM.CHouseholdInFar ? 0 : h.Counter == FM.CHhCaughtInFar ? 1 : h.Counter == FM.CDriftHousehold ? 2 : 3;
            return "farsim: stood down sim: counted=" + kHitName[c] + " id=" + h.Id + " state=" + (h.State >= 0 && h.State < FM.kStates ? FM.kStateName[h.State] : "noRecord")
                + " scope=" + (h.Excl >= 0 && h.Excl < FM.kExcl ? FM.kExclName[h.Excl] : "excl" + h.Excl) + " via=" + h.Via + " tick=" + h.Tick + " " + (h.Note ?? "name=?");
        }
        // once a sim hour while the far machine runs: a queue requires a far Sim (taken or held) from it
        public static bool HourDue(bool hour, long taken, bool said) { return hour || (taken > 0 && !said); }
        public static string HourLine(long far, int held, long goFar, int demotes, int takes, bool stood)
        {
            return "farsim: hour far=" + far + " held=" + held + " goFar=" + goFar + " demotes=" + demotes + " takes=" + takes + " stood=" + (stood ? 1 : 0);
        }

        // drift compare (EP7 at the apply point): a pair with a player side, or a side the pass no longer holds, is skipped
        public static bool DriftSkip(bool selfPlayer, bool otherKnown, bool otherPlayer) { return selfPlayer || !otherKnown || otherPlayer; }
        public static int DriftDay0(int day0, int day1, int maxDays) { return day1 - day0 >= maxDays ? day1 - maxDays + 1 : day0; }

        // far band of the machine (FarHome .. VisitProposed)
        public static bool Far(int state) { return state >= FM.FarHome && state <= FM.VisitProposed; }
        // EP6 promote on a scope change: a record not live or excluded whose Sim is now household, selected or unknown scope
        public static bool Promote(int state, int excl) { return state != FM.Live && state != FM.Excluded && FM.ScopeExcl(excl); }

        // pass inputs: parked = in a rabbit hole or on a real lot no household Sim / viewer is on
        public static bool Parked(bool inRabbitHole, bool lotReal, bool hhLot) { return inRabbitHole || (lotReal && !hhLot); }
        // the cheap gates of a safe point, before the getters (FsSafe) and the on-screen test: driver not live, the record waits to
        // go far, no near trigger, the Sim on a lot
        public static bool SafeGate(bool ownLive, int before, bool trigger, bool hasLot) { return !ownLive && before == FM.GoFarPending && !trigger && hasLot; }
        // §5.4 the getter part of a safe point
        public static bool SafePoint(bool queueEmpty, bool running, bool standing, bool carried, bool routing, bool inRabbitHole)
        {
            return queueEmpty && !running && standing && !carried && !routing && !inRabbitHole;
        }
        // near trigger, the lot part: a real lot holding a household Sim (not just the camera's lot), or the household home
        public static bool TriggerLot(bool lotReal, bool camLot, bool hhLot, bool hhHome) { return (lotReal && !camLot && hhLot) || hhHome; }

        // visit calibration (FS-3): 1 = an arrival on the household home is counted, -1 = the mark is dropped, 0 = nothing.
        // A household, selected or unknown-scope Sim is never counted and loses its mark.
        public static int HomeArrival(bool scope, bool pass, bool onHome, bool marked)
        {
            if (scope) return marked ? -1 : 0;
            if (!pass) return 0;
            if (onHome) return marked ? 0 : 1;
            return marked ? -1 : 0;
        }

        public static int WakeMin(bool hasOcc, float wakeHours)
        {
            int m = (int)((hasOcc ? wakeHours : 6f) * 60f);   // docs/345 §6.2: Occupation.WakeupTime, else 6:00
            return m < 0 || m > 1439 ? 360 : m;
        }
        public static int DistCm(double bestSq)
        {
            double cm = System.Math.Sqrt(bestSq) * 100.0;
            return cm > 2000000000.0 ? 2000000000 : (int)cm;
        }
    }
}
// mutants for gate-check --run-mutants (check: node tools/selftest/farsimshells/run.ts)
// mutant: ["shadow: household asked as no scope data","FM.XUnknownScope, FM.XUnknownScope, FM.XHousehold","FM.XUnknownScope, FM.XUnknownScope, FM.XNone"]
// mutant: ["shadow: last fact not asked","f < kFacts; f++","f < kFacts - 1; f++"]
// mutant: ["shadow: stand-down names the wrong counter","h.Counter == FM.CDriftHousehold ? 2 : 3","h.Counter == FM.CDriftHousehold ? 3 : 2"]
// mutant: ["shadow: no record state unguarded","h.State >= 0 && h.State < FM.kStates","h.State < FM.kStates"]
// mutant: ["shadow: first far take not said","hour || (taken > 0 && !said)","hour"]
// mutant: ["shadow: drift judged for a player Sim","return selfPlayer || !otherKnown || otherPlayer;","return !otherKnown || otherPlayer;"]
// mutant: ["shadow: drift judged with an unknown side","return selfPlayer || !otherKnown || otherPlayer;","return selfPlayer || otherPlayer;"]
// mutant: ["shadow: drift window not cut","day1 - maxDays + 1 : day0","day0 : day0"]
// mutant: ["shadow: live Sim is far","return state >= FM.FarHome && state","return state"]
// mutant: ["shadow: household Sim not promoted","&& FM.ScopeExcl(excl); }","&& false; }"]
// mutant: ["shadow: parked on a household lot","inRabbitHole || (lotReal && !hhLot)","inRabbitHole || lotReal"]
// mutant: ["shadow: safe point with a near trigger","&& !trigger && hasLot","&& hasLot"]
// mutant: ["shadow: safe point in our own drive","return !ownLive && before","return before"]
// mutant: ["shadow: safe point while carried","&& !carried && !routing","&& !routing"]
// mutant: ["shadow: safe point while routing","&& !carried && !routing","&& !carried"]
// mutant: ["shadow: camera lot triggers","lotReal && !camLot && hhLot","lotReal && hhLot"]
// mutant: ["shadow: household home does not trigger","&& hhLot) || hhHome;","&& hhLot);"]
// mutant: ["shadow: household arrival counted","if (scope) return marked ? -1 : 0;",""]
// mutant: ["shadow: arrival counted twice","if (onHome) return marked ? 0 : 1;","if (onHome) return 1;"]
// mutant: ["shadow: bad wake time kept","m < 0 || m > 1439 ? 360 : m","m"]
// mutant: ["shadow: distance overflows","cm > 2000000000.0 ? 2000000000 : (int)cm","(int)cm"]
