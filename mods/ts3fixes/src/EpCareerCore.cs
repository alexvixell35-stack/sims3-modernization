namespace Ts3Fixes
{
    // Game-independent rules of showstagerelease and npcshowautonomy (ShowStageRelease.cs, ShowtimeLogic.cs, docs/973).
    // Self-check: tools/selftest/epcareer.
    public static class EpCareerCore
    {
        // ---- showstagerelease: a show interaction's Cleanup that finds the stage still held by its own performer ----
        public const int kStageNone = 0, kStageRelease = 1, kStageWould = 2, kStageHousehold = 3;

        // heldByActor: the stage's performer is still this interaction's Sim when its Cleanup runs. EA's Run releases the
        //   stage on every path it finishes (end of show, failed route to the stage), so a stage still held here means Run
        //   never ran or was cut short (Sim reset, script error, the queued show cancelled).
        // otherShowRunning: the Sim's running interaction is another show interaction (this Cleanup belongs to a spare
        //   instance, the live show keeps the stage).
        // household: the performer is household / selected / of unknown scope (needs the hh switch).
        public static int StageDecide(bool on, bool onHh, bool heldByActor, bool otherShowRunning, bool household)
        {
            if (!heldByActor || otherShowRunning) return kStageNone;
            if (household) return onHh ? kStageRelease : (on ? kStageHousehold : kStageWould);
            return on ? kStageRelease : kStageWould;
        }

        // The stage's "kill this Sim after the show" reference (Box of Danger death) once a show interaction has cleaned up.
        public const int kKillNone = 0, kKillClear = 1, kKillThenClear = 2;

        // release: StageDecide said kStageRelease (the show was cut short before EA's kill step).
        // normalEnd: the stage was not held any more (EA's Run reached its end, its kill step has run).
        // marked: the reference is set. alive: that Sim still exists and has a death type.
        // A reference EA already used is only cleared (EA never clears it: every later show on the stage would kill the
        // Sim again). A cut-short show still owes the death EA had already played: kill, then clear.
        // #929 review: EA's end ran when nobody holds the stage and this Sim runs no other show on it. "Held" is by ANY
        // performer: a stage another performer holds is not at a normal end, its pending kill is theirs.
        public static bool NormalEnd(bool heldByAnyone, bool other) { return !heldByAnyone && !other; }

        public static int KillDecide(bool allowed, bool release, bool normalEnd, bool marked, bool alive)
        {
            if (!marked) return kKillNone;
            // v0.3.6 regression: a household, selected or unknown-scope marked Sim is never killed here, but a released stage must not keep
            // the reference (the next show's normal end would kill that Sim); clear it without killing
            // mutant: ["released stage keeps a household reference","if (!allowed) return release ? kKillClear : kKillNone;","if (!allowed) return kKillNone;"]
            if (!allowed) return release ? kKillClear : kKillNone;
            if (normalEnd) return kKillClear;
            if (release) return alive ? kKillThenClear : kKillClear;
            return kKillNone;
        }

        // ---- npcshowautonomy: the NPC performer whose autonomy CreateNPCShow switched off ----
        public const int kNpcWait = 0, kNpcEaReleased = 1, kNpcRelease = 2, kNpcWould = 3, kNpcHousehold = 4, kNpcGone = 5;

        public const float kNpcGraceHours = 2f;  // EA's ForceStartGig runs minutes after the show's start

        // recorded: an NPC was booked by CreateNPCShow this session (or found again from its gig).
        // hoursSinceStart: sim hours since the show's start time.
        // flagStillSet: NPCShowManager.isNPCShowScheduled. Only EA's ForceStartGig NPC branch clears it, and that branch
        //   is the one place that switches the NPC's autonomy back on; still set after the start = that branch never ran.
        // simAlive / autonomyOff: the booked Sim exists and its autonomy is still switched off.
        public static int NpcDecide(bool on, bool onHh, bool recorded, float hoursSinceStart, bool flagStillSet, bool simAlive, bool autonomyOff, bool household)
        {
            if (!recorded || hoursSinceStart <= kNpcGraceHours) return kNpcWait;
            if (!flagStillSet) return kNpcEaReleased;
            if (!simAlive || !autonomyOff) return kNpcGone;
            if (household) return onHh ? kNpcRelease : (on ? kNpcHousehold : kNpcWould);
            return on ? kNpcRelease : kNpcWould;
        }
    }
}
