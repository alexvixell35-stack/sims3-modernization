namespace Ts3Fixes
{
    // Game-independent rule of npcstallend (NpcStallEnd.cs, docs/649). Self-check: tools/selftest/npcstallend.
    public static class NpcStallEndCore
    {
        public const int kWait = 0, kEnd = 1, kExempt = 2, kSkipKind = 3, kSkipOutfit = 4, kTried = 5;

        // docs/998: a cancelled interaction still has its exit to play (a strength workout finishes its repetition, then
        // the exit clip, 10-25 sim-minutes). "The cancel did not take" is said only after this long with the same head.
        public const float kTriedGraceMinutes = 30f, kSlowExitMinutes = 10f;

        // Interaction kinds that legitimately run for hours in one spot; matched against the definition's (or the
        // interaction's) full type name. Order matters only for the name reported.
        static readonly string[][] kKinds = {
            new string[] { "sleep", "Sleep", "TakeNap", "Coffin" },
            new string[] { "work or school", "WorkInRabbitHole", "SchoolInRabbitHole", "Careers.", "ActiveCareer", "RabbitHole", "Daycare", "HomeWork", "Homework" },
            new string[] { "performing", "Perform", "Concert", "Busk", "Stage" },
            new string[] { "service role", "Tending", "TendBar", "Bartend", "Barista", "WaitTables", "WatchDoor", "VelvetRopes", "Bouncer", "Register", "Proprietor", "Butler", "Maid", "Service" },
            new string[] { "fishing", "Fish" },
            new string[] { "reading", "Read", "Newspaper", "Magazine" },
            new string[] { "watching", "Watch", "AttendShow", "ShowVenue", "Audience", "Applaud", "Cheer", "ThrowRice", "Wedding" },
        };

        // The allowed kind a definition name falls under, null when none (an empty or unknown name is no kind).
        public static string Kind(string defName)
        {
            if (string.IsNullOrEmpty(defName)) return null;
            for (int i = 0; i < kKinds.Length; i++)
                for (int j = 1; j < kKinds[i].Length; j++)
                    if (defName.IndexOf(kKinds[i][j], System.StringComparison.Ordinal) >= 0) return kKinds[i][0];
            return null;
        }

        // Progress: the head interaction changed (another instance or none) or the Sim moved more than 1 m.
        public static bool Progress(bool sameHead, float movedMeters)
        {
            return !sameHead || movedMeters > 1f;
        }

        // Rodney 2026-12-19: a household, selected or unknown-scope Sim's autonomous interaction ends after this, an ordered one never.
        public const double kHouseholdHours = 12;

        public static double LimitFor(bool household, double limitHours)
        {
            double npc = Limit(limitHours);
            return household && npc < kHouseholdHours ? kHouseholdHours : npc;
        }

        // Player-ordered [verified, decompiled, docs/1024 §3]: priority level UserDirected or above, or EA's UserDirected flag (set by
        // the pie menu, copied to continuations). EA's fun exit lowers only the priority's value, never its level. Not the Autonomous
        // flag: an autonomous PlayCatch pushes its social with isAutonomous false. Not "above Autonomous": the partner of an
        // autonomous social gets NonCriticalNPCBehavior. Unreadable counts as ordered.
        public static bool Ordered(bool readable, int level, int userDirectedLevel, bool userDirectedFlag)
        {
            return !readable || level >= userDirectedLevel || userDirectedFlag;
        }

        // The head's linked interaction (EA copies the exit reason to it, so a cancel ends the partner's half too): kLinkNone no link,
        // kLinkNpc the partner is not a player Sim, kLinkPlayer a household, selected or unknown-scope partner, kLinkUnreadable the link or its Sim could not be read.
        public const int kLinkNone = 0, kLinkNpc = 1, kLinkPlayer = 2, kLinkUnreadable = 3;

        // A player partner makes the case household; the partner's order keeps it (the Sim's own order too when it is household itself).
        // An unreadable link counts as household and ordered.
        public static void WithLink(int link, bool linkOrdered, ref bool household, ref bool ordered)
        {
            if (link == kLinkUnreadable) { household = true; ordered = true; }
            else if (link == kLinkPlayer) { ordered = (household && ordered) || linkOrdered; household = true; }
        }

        // One verdict per stalled head interaction. household: household, selected, selectable or unknown scope; ordered: Ordered
        // (only read for a household Sim, where it always wins);
        // busy: routing, in a rabbit hole posture, parented (vehicle, boat, carried), a role Sim, a baby or toddler.
        // outfitWait: the Sim's task sits in SwitchOutfitHelper.Wait (left to outfitwaitend, docs/601 §1); tried: this head
        // was already cancelled once by us (never twice; the watchdog's sim-day reset stays the backstop);
        // sinceCancelMinutes: sim-minutes since that cancel (the exit may still be playing, kTriedGraceMinutes).
        public static int Decide(bool household, bool ordered, double stillHours, double limitHours, string kind, bool busy, bool outfitWait, bool tried, double sinceCancelMinutes)
        {
            if (stillHours <= LimitFor(household, limitHours)) return kWait;
            if (household && ordered) return kExempt;
            if (tried) return sinceCancelMinutes >= kTriedGraceMinutes ? kTried : kWait;
            if (busy || kind != null) return kSkipKind;
            if (outfitWait) return kSkipOutfit;
            return kEnd;
        }

        // npcstallfinished (docs/2004), a sub-switch of npcstallend: EA's ExitReason.Finished (0x40) on the Sim means EA itself
        // ended the loop (UpdateLoop's 3 h exit, a performance's end) and the Sim is in the steps EA runs after it (the Jam's
        // StopPlaying wait, the watcher wait of up to 120 sim-minutes, WorkOut's exit animation). A cut that falls due there is
        // held until limitHours after the first pass that saw the flag. Verdicts for a stall npcstallend would cut now:
        public const int kFinNone = 0, kFinHold = 1, kFinCutAfter = 2, kFinWould = 3;
        public const int kExitFinished = 0x40;

        public static bool FinishedSet(int simExitReason) { return (simExitReason & kExitFinished) != 0; }

        // kFinNone: no Finished flag seen on this head, cut as before. kFinWould: seen, sub-switch off (counted, cut as before).
        // kFinHold: on, under the limit since the flag (no cut this pass). kFinCutAfter: on, the limit since the flag ran out too.
        public static int FinishedVerdict(bool on, bool finishedSeen, double hoursSinceFinished, double limitHours)
        {
            if (!finishedSeen) return kFinNone;
            if (!on) return kFinWould;
            return hoursSinceFinished <= Limit(limitHours) ? kFinHold : kFinCutAfter;
        }

        // A head that left after our cancel: slow when the exit took longer than one pass (counted apart, not a failure).
        public static bool SlowExit(bool tried, bool sameHead, double sinceCancelMinutes)
        {
            return tried && !sameHead && sinceCancelMinutes > kSlowExitMinutes;
        }

        // a zero, negative or absurd tuning falls back to 3 sim-hours; never below 1 sim-hour
        public static double Limit(double limitHours)
        {
            if (!(limitHours > 0) || limitHours > 1000) return 3;
            return limitHours < 1 ? 1 : limitHours;
        }

        // outfitwaitend extension (docs/649 §3): with npcstallend on, a "cleared" outfit wait (the Sim's pending outfit is
        // none: its delayed swap finished or was cancelled and the helper's ready callback never came) of a live off-screen
        // NPC past the end mark, not inside the helper's ChangeOutfit, ends the same way outfitwaitend ends an own-cause wait.
        public static bool EndClearedWait(bool on, long waited, long endAfter, bool liveNpc, bool onScreen, int cause, int causeCleared, bool inChangeOutfit)
        {
            return on && waited >= endAfter && liveNpc && !onScreen && cause == causeCleared && !inChangeOutfit;
        }

        public static string Name(int verdict)
        {
            switch (verdict)
            {
                case kEnd: return "ended";
                case kExempt: return "ordered, kept";
                case kSkipKind: return "allowed kind";
                case kSkipOutfit: return "outfit wait";
                case kTried: return "cancel did not take";
                default: return "wait";
            }
        }
    }
}
