using System;
using Ts3Fixes;

// Offline checks of BuffFixCore (mods/ts3fixes/src/BuffFix.cs, docs/2041). The mutant rows are EA's own code paths:
// each one must give the broken number the fix is there to change.
static class BuffFixTest
{
    static int sFail, sRun;

    static void Check(bool ok, string what)
    {
        sRun++;
        if (!ok) { sFail++; Console.WriteLine("FAIL " + what); }
    }

    const int None = BuffFixCore.kAxisNone, Happy = BuffFixCore.kAxisHappy, Stressed = 2, Angry = 4, Fulfilled = BuffFixCore.kAxisFulfilled;

    // EA's BuffManager.AddBuff + MoodManager.AddEffect: the instance's axis is the caller's, else the data's
    static int EaMoodAfterAdd(int passed, int data, int value)
    {
        int[] target = new int[6];
        target[BuffFixCore.EffectiveAxis(passed, data)] += value;
        return BuffFixCore.MoodValue(target);
    }

    // the same add with the axis the fix hands to EA's method
    static int FixMoodAfterAdd(int passed, int data, int value) { return EaMoodAfterAdd(BuffFixCore.AddAxis(passed, data), data, value); }

    // EA's BuffSinged.OnAddition witness test
    static bool EaSinged(bool self, bool sameRoom, bool childOrAbove, bool service) { return !self && sameRoom && childOrAbove && service; }

    static int Main()
    {
        // household gate
        Check(BuffFixCore.Applies(true, false, false) && BuffFixCore.Applies(true, true, false), "base switch: non-household Sims");
        Check(!BuffFixCore.Applies(true, false, true), "base switch alone: not a household Sim");
        Check(BuffFixCore.Applies(true, true, true), "both switches: household Sims too");
        Check(!BuffFixCore.Applies(false, true, true) && !BuffFixCore.Applies(false, true, false), "hh switch alone does nothing");

        // 1. fulfilledaxis
        Check(EaMoodAfterAdd(None, Fulfilled, 30) == 0, "mutant (EA): Rare Delicacy +30 on Fulfilled leaves the mood at 0");
        Check(EaMoodAfterAdd(None, Fulfilled, -5) == 0, "mutant (EA): Wasted Great Idea -5 leaves the mood at 0");
        Check(FixMoodAfterAdd(None, Fulfilled, 30) == 30, "fix: +30 moves the mood by 30");
        Check(FixMoodAfterAdd(None, Fulfilled, -5) == -5, "fix: -5 moves the mood by -5 (sign kept)");
        Check(FixMoodAfterAdd(None, Fulfilled, 30) == EaMoodAfterAdd(None, Happy, 30), "fix: the same as a Happy buff of the same value");
        Check(BuffFixCore.AddAxis(None, Fulfilled) == Happy && BuffFixCore.AddAxis(Fulfilled, Happy) == Happy, "Fulfilled from the data or from the caller: Happy");
        Check(BuffFixCore.AddAxis(None, Happy) == None && BuffFixCore.AddAxis(None, Stressed) == None, "other data axes: the caller's None stays (EA reads the data)");
        Check(BuffFixCore.AddAxis(Stressed, Fulfilled) == Stressed && BuffFixCore.AddAxis(Angry, Fulfilled) == Angry, "a caller's own axis wins over Fulfilled data, as in EA");
        Check(BuffFixCore.AddAxis(None, None) == None, "no axis at all: untouched");
        Check(BuffFixCore.MoodValue(new int[] { 1, 2, 3, 4, 5, 100 }) == 15, "EA's sum: axes 0 to 4, axis 5 left out");
        Check(BuffFixCore.MoodValue(new int[] { 7 }) == 7, "short array: what is there");

        // 2. zeromoodbuffs (data default asked = int.MaxValue)
        int max = int.MaxValue;
        Check(BuffFixCore.ZeroMood(max, 0, 10) == 10, "Jukebox Enjoying Music with the data default: EA's 10");
        Check(BuffFixCore.ZeroMood(max, 0, 30) == 30, "pet bed Comfy: PetHouse's 30");
        Check(BuffFixCore.ZeroMood(15, 0, 10) == 15, "a caller's own value (Stereo 15): kept");
        Check(BuffFixCore.ZeroMood(0, 0, 10) == 0, "a caller's explicit 0: kept");
        Check(BuffFixCore.ZeroMood(max, 25, 10) == max, "data with a value (EA uses it): untouched");
        Check(BuffFixCore.ZeroMood(max, 0, 0) == max && BuffFixCore.ZeroMood(max, 0, -5) == max, "no EA value (tunable 0 or negative): EA's 0");

        // 3. meditatementalcat
        Check(BuffFixCore.MentalPick(false, true, true), "listed, negative, not perma: picked");
        Check(!BuffFixCore.MentalPick(true, true, true), "perma moodlet: never (EA's filter)");
        Check(!BuffFixCore.MentalPick(false, false, true), "positive: never");
        Check(!BuffFixCore.MentalPick(false, true, false), "not listed: never");

        // 4. cozyfirerestore
        Check(BuffFixCore.CozyMode(false, 1, false, 1) == BuffFixCore.kCozyEa, "switch off: EA's method");
        Check(BuffFixCore.CozyMode(true, 0, false, 0) == BuffFixCore.kCozyEa, "no source left: EA's method (it does nothing)");
        Check(BuffFixCore.CozyMode(true, 1, false, 1) == BuffFixCore.kCozyReAdd, "a fireplace source: EA's re-add from the list");
        Check(BuffFixCore.CozyMode(true, 2, false, 0) == BuffFixCore.kCozyReAddPaused, "paused sources only: EA's paused re-add");
        Check(BuffFixCore.CozyMode(true, 1, true, 1) == BuffFixCore.kCozyDrop, "stored for travel: the entry is dropped, no re-add");

        // 5. singedreact
        Check(EaSinged(false, true, true, true) && !EaSinged(false, true, true, false), "mutant (EA): only service Sims react");
        Check(BuffFixCore.SingedWitness(false, true, true, true, false), "fix: a non-service human in the room reacts");
        Check(!BuffFixCore.SingedWitness(false, true, true, true, true), "a service Sim: left to EA's own call (no second reaction)");
        Check(!BuffFixCore.SingedWitness(true, true, true, true, false), "the singed Sim itself: no");
        Check(!BuffFixCore.SingedWitness(false, false, true, true, false), "another room: no (EA's test)");
        Check(!BuffFixCore.SingedWitness(false, true, false, true, false), "toddler or baby: no (EA's test)");
        Check(!BuffFixCore.SingedWitness(false, true, true, false, false), "a pet: no");
        int both = 0;
        for (int sv = 0; sv < 2; sv++) if (EaSinged(false, true, true, sv == 1) || BuffFixCore.SingedWitness(false, true, true, true, sv == 1)) both++;
        Check(both == 2, "EA's call plus the fix: every human witness in the room, once");

        // 6. travelbuffsideeffects
        Check(BuffFixCore.TravelSkip(true, true), "stored for travel, switch on: skipped");
        Check(!BuffFixCore.TravelSkip(false, true), "a normal removal (timeout, cure): EA's side effect");
        Check(!BuffFixCore.TravelSkip(true, false), "switch off: EA's side effect");

        Console.WriteLine((sFail == 0 ? "ok " : "FAILED ") + (sRun - sFail) + "/" + sRun);
        return sFail == 0 ? 0 : 1;
    }
}
