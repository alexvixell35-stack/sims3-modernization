using System;
using Ts3Fixes;

// Offline checks of SlotSealMemoCore (slotsealmemo, docs/2010 §2).
static class SlotSealMemoTest
{
    static int sFail, sRun;

    static void Check(bool ok, string what)
    {
        sRun++;
        if (!ok) { sFail++; Console.WriteLine("FAIL " + what); }
    }

    static int Main()
    {
        // Record: the Sparkling Sands cases (0.3-2.1 m from the slot, 159-263 ms, no path, blocker None)
        Check(SlotSealMemoCore.Record(true, false, true, 0.3f, 0f, 262) == SlotSealMemoCore.kRecYes, "0.3 m, 262 ms recorded");
        Check(SlotSealMemoCore.Record(true, false, true, 1.9f, 0f, 159) == SlotSealMemoCore.kRecYes, "1.9 m, 159 ms recorded");
        Check(SlotSealMemoCore.Record(true, false, true, 3f, 1f, 20) == SlotSealMemoCore.kRecYes, "edges (3 m, 1 m up, 20 ms) recorded");
        Check(SlotSealMemoCore.Record(true, false, true, 3f, -1f, 20) == SlotSealMemoCore.kRecYes, "1 m down recorded");
        Check(SlotSealMemoCore.Record(false, false, true, 0.3f, 0f, 262) == SlotSealMemoCore.kRecNo, "another failure type not recorded");
        Check(SlotSealMemoCore.Record(true, true, true, 0.3f, 0f, 262) == SlotSealMemoCore.kRecNo, "a Sim or vehicle blocker not recorded");
        Check(SlotSealMemoCore.Record(true, false, false, 0.3f, 0f, 262) == SlotSealMemoCore.kRecNo, "no slot route not recorded");
        Check(SlotSealMemoCore.Record(true, false, true, 0.3f, 0f, 19) == SlotSealMemoCore.kRecFast, "an echoed answer (19 ms) not recorded");
        Check(SlotSealMemoCore.Record(true, false, true, 0.3f, 0f, 0) == SlotSealMemoCore.kRecFast, "0 ms not recorded");
        Check(SlotSealMemoCore.Record(true, false, true, 3.01f, 0f, 262) == SlotSealMemoCore.kRecFar, "43 m start (3.01) not recorded");
        Check(SlotSealMemoCore.Record(true, false, true, float.MaxValue, 0f, 262) == SlotSealMemoCore.kRecFar, "no slot distance not recorded");
        Check(SlotSealMemoCore.Record(true, false, true, float.NaN, 0f, 262) == SlotSealMemoCore.kRecFar, "NaN distance not recorded");
        Check(SlotSealMemoCore.Record(true, false, true, 0.3f, 1.01f, 262) == SlotSealMemoCore.kRecFar, "other level up not recorded");
        Check(SlotSealMemoCore.Record(true, false, true, 0.3f, -1.01f, 262) == SlotSealMemoCore.kRecFar, "other level down not recorded");

        // Answer
        Check(SlotSealMemoCore.Answer(true, true, true, 0f, 43f, 0) == SlotSealMemoCore.kAnswer, "NPC 43 m away answered");
        Check(SlotSealMemoCore.Answer(true, true, true, 0.05f, 0.11f, 6) == SlotSealMemoCore.kAnswer, "edges answered (moved 0.05, 0.11 m, 7th use)");
        Check(SlotSealMemoCore.Answer(true, false, true, 0f, 43f, 0) == SlotSealMemoCore.kNotSealed, "a slot not sealed plans");
        Check(SlotSealMemoCore.Answer(true, true, false, 0f, 43f, 0) == SlotSealMemoCore.kStale, "an old stamp is stale");
        Check(SlotSealMemoCore.Answer(true, true, true, 0.06f, 43f, 0) == SlotSealMemoCore.kStale, "a moved object is stale");
        Check(SlotSealMemoCore.Answer(true, true, true, float.NaN, 43f, 0) == SlotSealMemoCore.kStale, "NaN move is stale");
        Check(SlotSealMemoCore.Answer(false, true, true, 0f, 43f, 0) == SlotSealMemoCore.kHousehold, "household plans");
        Check(SlotSealMemoCore.Answer(false, true, false, 0f, 43f, 0) == SlotSealMemoCore.kStale, "household with a stale entry drops it");
        Check(SlotSealMemoCore.Answer(true, true, true, 0f, 0.1f, 0) == SlotSealMemoCore.kOnSlot, "a Sim on the slot plans");
        Check(SlotSealMemoCore.Answer(true, true, true, 0f, 43f, 7) == SlotSealMemoCore.kVerify, "8th use verifies");
        Check(SlotSealMemoCore.Answer(true, true, true, 0f, 43f, 20) == SlotSealMemoCore.kVerify, "past 8 uses verifies");
        // a full cycle: 7 answers, then a real plan
        int uses = 0, answers = 0, verifies = 0;
        for (int i = 0; i < 16; i++)
        {
            int a = SlotSealMemoCore.Answer(true, true, true, 0f, 43f, uses);
            if (a == SlotSealMemoCore.kAnswer) { answers++; uses++; }
            else if (a == SlotSealMemoCore.kVerify) { verifies++; uses = 0; }
        }
        Check(answers == 14 && verifies == 2, "16 plans: 14 answered, 2 verified (" + answers + "/" + verifies + ")");

        Console.WriteLine((sFail == 0 ? "OK" : "FAIL") + " slotsealmemo selftest: " + (sRun - sFail) + "/" + sRun);
        return sFail == 0 ? 0 : 1;
    }
}
