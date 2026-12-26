using System;
using Ts3Agent;
using Ts3Fixes;

// Offline self-check of AgeUpAbortCore (issue #166 build 32, docs/512): every exception kind x task field x deferred flag x switch.
static class AgeUpAbortTest
{
    static int sFails;
    static void Check(bool ok, string what) { if (!ok) { sFails++; Console.WriteLine("FAIL " + what); } }

    // Model of EA's PreInstantiateSim [EA 1.69 IL]: a deferred flag ages the Sim with no age check; the regular age-up leaves the flag.
    static int AgeAfterAbort(bool on)
    {
        int age = 0; bool deferred = true;
        int d = AgeUpAbortCore.Decide(new NullReferenceException(), true, deferred, on);
        if (AgeUpAbortCore.ClearDeferred(d)) deferred = false;
        age++;                  // regular age-up of the made Sim
        if (deferred) age++;    // next creation
        return age;
    }

    // Model of one instantiation with a repeating aging alarm left armed by a day pass, then the alarm firing.
    // Stages: 0 teen, 1 young adult, 2 adult, 3 elder, 4 dead. EA's alarm callback checks neither age nor days [EA 1.69 IL].
    static int StageAfterAlarm(int stage, bool deferred, bool aborted, bool on, bool cancelThrows, out string result)
    {
        bool before = deferred, armed = true;
        result = null;
        if (aborted) deferred = false;                  // ageupabort's catch: cleared, not aged, no cancel call on that path
        else
        {
            if (deferred) { stage++; deferred = false; }
            if (AgeUpAbortCore.CancelLeftover(before, deferred, on))
                result = AgeUpAbortCore.TryCancel(delegate { if (cancelThrows) throw new InvalidOperationException(); armed = false; });
        }
        if (armed) stage++;
        return stage;
    }

    static void Leftover()
    {
        string r;
        int[] from = { 0, 2, 3 };
        string[] names = { "teen", "adult", "elder" };
        for (int i = 0; i < from.Length; i++)
        {
            Check(StageAfterAlarm(from[i], true, false, true, false, out r) == from[i] + 1 && r == "cancelled", names[i] + ": deferred age-up, leftover alarm cancelled, ages once");
            Check(StageAfterAlarm(from[i], true, false, false, false, out r) == from[i] + 2 && r == null, names[i] + ": switch off, EA ages twice");
        }
        Check(StageAfterAlarm(2, true, true, true, false, out r) == 3 && r == null, "caught abort keeps the alarm: the regular age-up runs");
        Check(StageAfterAlarm(2, false, false, true, false, out r) == 3 && r == null, "no deferred flag: no cancel");
        Check(!AgeUpAbortCore.CancelLeftover(true, true, true), "still deferred: no cancel");
        Check(StageAfterAlarm(0, true, false, true, true, out r) == 2 && r == "not cancelled: InvalidOperationException", "a cancel that throws is swallowed and reported");
    }

    // "keep ages" outfit verdict: ages are CASAgeGenderFlags age bits (16 teen, 32 young adult), 0 = unreadable.
    static void Outfits()
    {
        Check(AgeUpCheckCore.OutfitVerdict(32, new int[] { 32, 32 }) == "ok", "outfits of the Sim's age");
        Check(AgeUpCheckCore.OutfitVerdict(32, new int[] { 32, 16 }) == "WRONG", "one outfit of the old age");
        Check(AgeUpCheckCore.OutfitVerdict(32, new int[] { 0, 16 }) == "WRONG", "wrong wins over unreadable");
        Check(AgeUpCheckCore.OutfitVerdict(32, new int[] { 32, 0 }) == "UNREADABLE", "one unreadable");
        Check(AgeUpCheckCore.OutfitVerdict(32, new int[0]) == "UNREADABLE", "no outfit");
    }

    static void Main()
    {
        Outfits();
        Exception[] es = { new NullReferenceException(), new InvalidOperationException(), new OperationCanceledException(), null };
        bool[] tf = { false, true };
        foreach (Exception e in es)
            foreach (bool taskNull in tf)
                foreach (bool deferred in tf)
                    foreach (bool on in tf)
                    {
                        bool ours = e is NullReferenceException && taskNull && deferred;
                        int want = !ours ? AgeUpAbortCore.kPass : on ? AgeUpAbortCore.kCaught : AgeUpAbortCore.kSeen;
                        Check(AgeUpAbortCore.Decide(e, taskNull, deferred, on) == want,
                            (e != null ? e.GetType().Name : "null") + " taskNull=" + taskNull + " deferred=" + deferred + " on=" + on);
                    }
        Check(AgeUpAbortCore.Decide(new NullReferenceException(), false, true, true) == AgeUpAbortCore.kPass, "a null reference with the builder still there is not ours");
        Check(AgeUpAbortCore.Decide(new NullReferenceException(), true, false, true) == AgeUpAbortCore.kPass, "after the wait (deferred already cleared) it is not ours");
        // 2026-11-12 report (paparazzo role NPC, InstantiateOffScreen, rc1111c): NRE on the Done read after Simulator.Sleep(0),
        // task field null. Decide takes no scope, so an off-screen role NPC decides like any Sim.
        Check(AgeUpAbortCore.Decide(new NullReferenceException(), true, true, true) == AgeUpAbortCore.kCaught, "11-12 paparazzo: aborted during the wait, still deferred, switch on: caught");
        Check(AgeUpAbortCore.Decide(new NullReferenceException(), true, false, true) == AgeUpAbortCore.kPass, "11-12 paparazzo: a second instantiation finished the age-up (deferred cleared): rethrown, else Instantiate makes a duplicate Sim");
        Check(AgeAfterAbort(true) == 1, "a caught Sim ages once");
        Check(AgeAfterAbort(false) == 2, "switch off: the flag stays (EA throws there in game)");
        Check(!AgeUpAbortCore.ClearDeferred(AgeUpAbortCore.kPass) && !AgeUpAbortCore.ClearDeferred(AgeUpAbortCore.kSeen), "flag untouched when not caught");
        foreach (bool failed in tf) foreach (bool sim in tf)
            Check(AgeUpAbortCore.DropPartial(failed, sim) == (failed && !sim), "DropPartial " + failed + sim);
        // docs/1024 �4: both faults are fixed in every scope; the scope only picks the counter. PlayerDesc args: descNull,
        // householdNull, activeNull, sameHousehold, selectedOrSelectable.
        string[] names = { "household", "selected", "unknown scope", "NPC" };
        bool[] scopes = { PlayerScopeCore.PlayerDesc(false, false, false, true, false), PlayerScopeCore.PlayerDesc(false, false, false, false, true),
            PlayerScopeCore.PlayerDesc(false, true, false, false, false), PlayerScopeCore.PlayerDesc(false, false, false, false, false) };
        for (int i = 0; i < 4; i++)
        {
            bool player = scopes[i];
            Check(player == (i < 3), names[i] + " scope");
            Check(AgeAfterAbort(true) == 1, names[i] + ": second age-up fixed");
            Check(AgeUpAbortCore.DropPartial(true, false), names[i] + ": late failed build, partial outfits dropped");
            Check(!AgeUpAbortCore.DropPartial(false, false) && !AgeUpAbortCore.DropPartial(false, true), names[i] + ": healthy age-up untouched");
            Check(!AgeUpAbortCore.ClearDeferred(AgeUpAbortCore.kPass), names[i] + ": no abort, flag untouched");
            Check(AgeUpAbortCore.ActedSlot(AgeUpAbortCore.kAbortSlots, player) == (i < 3 ? 9846 : 9847), names[i] + ": abort counter");
            Check(AgeUpAbortCore.ActedSlot(AgeUpAbortCore.kDropSlots, player) == (i < 3 ? 9849 : 9850), names[i] + ": drop counter");
        }
        Leftover();
        Console.WriteLine(sFails == 0 ? "ageupabort selftest: ok" : "ageupabort selftest: " + sFails + " FAIL");
        Environment.Exit(sFails == 0 ? 0 : 1);
    }
}
