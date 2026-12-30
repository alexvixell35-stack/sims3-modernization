using System;

namespace Ts3Agent
{
    // docs/1036: the pure rules of the test-only meteor_lot command (MeteorLotHandlers.cs), offline-testable. Plain C# 2.
    // REA 1.67 correction: the blast spread is NOT bounded (placement radius 10,000,000, lightning/rock/fire spots re-draw with no
    // distance check), so the tool never lets an impact or lightning happen: the meteor is destroyed in the same call that made it.
    public static class MeteorTargetCore
    {
        public const float LightningMinMinutes = 3f;  // StartAlarm: first lightning at least 3 sim min after creation [V MeteorShower.cs:295]
        public const float DestroyDeadlineMin = 1f;   // our destroy must be done within this, leaving 2 sim min of margin
        public const int DecoysDefault = 8;
        public const int DecoysMax = 20;
        public const int ProbeDraws = 50;             // draws with no predicate: agent-side check, NOT the proof for the hook's call
        public const int OffArmFiresMax = 5;

        // the candidate filter of the narrowed draw: armed = only the set; disarmed = EA's own (any lot)
        public static bool FilterPass(bool armed, bool inSet) { return !armed || inSet; }

        // destroyed before the first lightning could fire, with margin
        public static bool DestroyedEarly(int remaining, float elapsedMin) { return remaining == 0 && elapsedMin >= 0f && elapsedMin < DestroyDeadlineMin; }

        // impact is refused: the blast spread is unbounded
        public static string ImpactRefusal(bool impactAsked) { return impactAsked ? "blast spread unbounded" : ""; }

        // a spawned meteor that survived our destroy (left != 0; -1 = unreadable counts as left) or a method / switch restore that failed
        // is a FAIL: the game must end without saving. "" = clean. restoreFail: "" or what failed to restore
        public static string FailReason(int left, string restoreFail)
        {
            string r = left > 0 ? "meteor survived destroy (" + left + " left)" : left < 0 ? "meteor count unreadable after destroy" : "";
            if (restoreFail != null && restoreFail != "") r = (r == "" ? "" : r + "; ") + "restore failed: " + restoreFail;
            return r;
        }

        // PASS/HOLLOW/FAIL. drawn: lot returned by the narrowed draw at the hook's own call: "target", "decoy" or "none"; hookCalls: narrowed
        // draws seen during the spawn call (0 = the hook's call never reached our draw)
        public static string Verdict(bool pickOk, bool probeLive, int hookCalls, string drawn, bool switchOn, int counterRise, bool destroyedEarly, string failReason)
        {
            if (failReason != null && failReason != "") return "FAIL " + failReason;
            if (!pickOk) return "HOLLOW pick";
            if (!probeLive) return "HOLLOW filter not live";
            if (!destroyedEarly) return "FAIL meteor not destroyed early";
            if (hookCalls < 1) return "HOLLOW narrowed draw not reached by the spawn call";
            if (!switchOn) return drawn == "decoy" ? "PASS off arm drew a decoy" : "NOTE off arm drew " + drawn;
            if (drawn == "decoy") return "FAIL decoy drawn with the switch on";
            if (counterRise != 1) return "HOLLOW no counter rise";
            if (drawn != "target") return "HOLLOW no lot drawn";
            return "PASS";
        }
    }
}
