namespace Ts3Fixes
{
    // Rules of flagwait / flagwaithh (docs/939 §5), pure so tools/selftest/kids checks them offline.
    // A Sim's interaction sleeps until a field flips that something else flips: a partner Sim's interaction, an alarm or an
    // animation event. The watcher reads the field while the interaction runs and acts only when EA would wait forever:
    //   owner gone  the site has an owner test and the owner stopped for the whole grace (as penwait, PenWaitCore.Step);
    //   cap         the field held for the site's hard cap since it was first seen held (a long ceiling; 0 = none).
    // While the field does not hold (EA's loop would end or never start) nothing is counted and nothing happens.
    public static class FlagWaitCore
    {
        public const int kWait = 0, kDone = 1, kOwnerGone = 2, kCap = 3;

        public static int Step(bool held, bool ownerKnown, bool ownerRuns, long now, long graceTicks, long capTicks, ref long missingSince, ref long heldSince)
        {
            if (!held) { missingSince = -1; heldSince = -1; return kDone; }
            if (heldSince < 0) heldSince = now;
            if (ownerKnown && PenWaitCore.Step(true, ownerRuns, now, graceTicks, ref missingSince) == PenWaitCore.kOwnerGone) return kOwnerGone;
            if (capTicks > 0 && now - heldSince >= capTicks) return kCap;
            return kWait;
        }

        // PlayPingPong: only person B waits on mSimYCanExit; B knows its master (mSimX) and is not it
        // The one watcher task's start flag. A world quit kills the task without running its finally, so a flag only the task
        // clears stays set into the next world and no watcher starts again (Duet, PR #3): Quit clears it and bumps the generation,
        // and an old task that does still wake ends at once and cannot clear the new task's flag.
        public sealed class Watcher
        {
            public bool Running; public int Gen;
            public bool Start(out int gen) { gen = Gen; if (Running) return false; Running = true; return true; }
            public bool Live(int gen) { return gen == Gen; }
            public void End(int gen) { if (gen == Gen) Running = false; }
            public void Quit() { Gen++; Running = false; }
        }

        public static bool PingPongWaiter(bool hasMaster, bool masterIsSelf) { return hasMaster && !masterIsSelf; }
        // mutant: ["watcher starts twice","if (Running) return false;",""]
        // mutant: ["old task still live","return gen == Gen;","return true;"]
        // mutant: ["old task clears the new flag","if (gen == Gen) Running = false;","Running = false;"]
        // mutant: ["quit keeps the flag","Gen++; Running = false; }","Gen++; }"]
        // mutant: ["quit keeps the generation","Gen++; Running = false; }","Running = false; }"]
        // mutant: ["ping-pong waiter is the master","hasMaster && !masterIsSelf","hasMaster"]
    }
}
