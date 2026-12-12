namespace Ts3Fixes
{
    // Game-independent rule of npcstallend (NpcStallEnd.cs, docs/649). Self-check: tools/selftest/npcstallend.
    public static class NpcStallEndCore
    {
        public const int kWait = 0, kEnd = 1, kExempt = 2, kSkipKind = 3, kSkipOutfit = 4, kTried = 5;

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

        // One verdict per stalled head interaction. exempt: household, selected, selectable or unknown scope (always wins);
        // busy: routing, in a rabbit hole posture, parented (vehicle, boat, carried), a role Sim, a baby or toddler.
        // outfitWait: the Sim's task sits in SwitchOutfitHelper.Wait (left to outfitwaitend, docs/601 §1); tried: this head
        // was already cancelled once by us (never twice; the watchdog's sim-day reset stays the backstop).
        public static int Decide(bool exempt, double stillHours, double limitHours, string kind, bool busy, bool outfitWait, bool tried)
        {
            if (exempt) return stillHours > Limit(limitHours) ? kExempt : kWait;
            if (stillHours <= Limit(limitHours)) return kWait;
            if (tried) return kTried;
            if (busy || kind != null) return kSkipKind;
            if (outfitWait) return kSkipOutfit;
            return kEnd;
        }

        // The stalled NPC's head instance is someone else's business too: its target, its linked instance or a co-user of
        // its object is a household / selected Sim, or it runs above Autonomous priority. Counts as exempt.
        public static bool Joint(bool targetExempt, bool linkedExempt, bool userExempt, int priority, int autonomous)
        {
            return targetExempt || linkedExempt || userExempt || priority > autonomous;
        }

        // Why a stall past the limit was exempt (docs/745 §3, counted always: slots 9612-9615). kExHousehold: the Sim is a
        // household / selected Sim (or of unknown scope); kExPlayerJoint: its head instance involves one (or could not be
        // read); kExPushed: the instance runs above Autonomous priority and the Sim is in a situation (the situation's own
        // behaviour); kExOrphan: above Autonomous priority with no situation left on the Sim (nothing will end it).
        public const int kExHousehold = 0, kExPlayerJoint = 1, kExPushed = 2, kExOrphan = 3;
        public static int ExemptKind(bool household, bool playerJoint, bool aboveAutonomous, bool hasSituation)
        {
            if (household) return kExHousehold;
            if (playerJoint || !aboveAutonomous) return kExPlayerJoint;
            return hasSituation ? kExPushed : kExOrphan;
        }

        // npcstallendorphan (docs/745 §3, default off): an orphaned pushed instance (kExOrphan) of an NPC is judged like an
        // autonomous one: past the limit, not tried before, not an allowed kind, not busy, not in an outfit wait. Answers
        // kEnd (the same EA cancel), kWait, or the Decide verdict that keeps it.
        public static int DecideOrphan(bool on, int exemptKind, double stillHours, double limitHours, string kind, bool busy, bool outfitWait, bool tried)
        {
            if (!on || exemptKind != kExOrphan) return kExempt;
            return Decide(false, stillHours, limitHours, kind, busy, outfitWait, tried);
        }

        // npcstallfinished (docs/719 §11), a sub-switch of npcstallend: EA's ExitReason.Finished (0x40) on the Sim means EA itself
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
                case kExempt: return "exempt";
                case kSkipKind: return "allowed kind";
                case kSkipOutfit: return "outfit wait";
                case kTried: return "cancel did not take";
                default: return "wait";
            }
        }
    }
}
