using System;
using Ts3Fixes;

// Offline checks of GemCutRecordCore (mods/ts3fixes/src/GemCutRecordCore.cs, docs/2123). EA's doubled record as the mutant.
static class GemCutRecordTest
{
    static int sFail, sRun;
    static void Check(bool ok, string what) { sRun++; if (!ok) { sFail++; Console.WriteLine("FAIL " + what); } }

    static int Main()
    {
        // a 400 simoleon raw gem, cut with multiplier 1.5: CutGem stores 600, EA records 600 * 1.5 = 900 (the mutant)
        int cutValue = (int)(400f * 1.5f);
        float ea = (float)cutValue * 1.5f;
        Check(ea == 900f, "mutant: EA's record is 900");
        Check(GemCutRecordCore.Record(ea, 1.5f) == 600f, "fixed record: the cut gem's value 600");
        Check(GemCutRecordCore.Record((float)333 * 2.25f, 2.25f) == 333f, "rounds back to the int value");
        Check(GemCutRecordCore.Record(ea, 0f) == ea, "multiplier 0: EA's number stays");
        Check(GemCutRecordCore.Record(ea, -1f) == ea, "unknown multiplier: EA's number stays");
        // the multiplier lookup by cut name
        string[] names = { "Cuts:Emerald", "Cuts:Heart", "Cuts:Dust" };
        float[] mults = { 1.5f, 2f, 0.1f };
        Check(GemCutRecordCore.Multiplier(names, mults, "Cuts:Heart") == 2f, "name found");
        Check(GemCutRecordCore.Multiplier(names, mults, "Cuts:Star") < 0f, "unknown name: -1");
        Check(GemCutRecordCore.Multiplier(new string[] { "A", "A" }, new float[] { 1.5f, 2f }, "A") < 0f, "two cuts of one name that differ: -1");
        Check(GemCutRecordCore.Multiplier(new string[] { "A", "A" }, new float[] { 1.5f, 1.5f }, "A") == 1.5f, "two equal cuts of one name: that multiplier");
        Check(GemCutRecordCore.Multiplier(names, mults, null) < 0f, "null name: -1");
        Check(GemCutRecordCore.Multiplier(names, new float[] { 1f }, "Cuts:Heart") < 0f, "length mismatch: -1");
        Console.WriteLine("gemcutrecord: " + (sRun - sFail) + "/" + sRun + " pass");
        return sFail == 0 ? 0 : 1;
    }
}
