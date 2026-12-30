// Offline self-check of mods/ts3fixes/src/CloudedCarryCore.cs (docs/1001 [Clouded] CarrySave). Built by run.ts.
using System;
using Ts3Fixes;

static class CloudedCarryTest
{
    static int bad;
    static void Eq(long got, long want, string what) { if (got != want) { Console.WriteLine("FAIL " + what + ": " + got + " != " + want); bad++; } }

    // a good two-object record (entry 0 not asleep, entry 1 asleep); each case changes one thing
    static int[] objs = { 256, 257 }, stacks = { 0, 0 };
    static int grp = 3, sim = 0;
    static string cls = "A.Chair";
    static object[] entries = { null, "asleep" };
    static int HeldAs(int old, out string c) { c = cls; return old != 256 && old != 257 ? CloudedCarryCore.kNotHeld : old == sim ? CloudedCarryCore.kHeldSim : CloudedCarryCore.kHeld; }
    static int At(int what, int i)
    {
        if (what == CloudedCarryCore.kAtGroup) return grp;
        if (what == CloudedCarryCore.kAtClass) return CloudedCarryCore.Hash("A.Chair");
        if (i >= objs.Length) return int.MinValue;
        return what == CloudedCarryCore.kAtOld ? objs[i] : what == CloudedCarryCore.kAtStack ? stacks[i] : 12345;
    }
    static int Rec() { return CloudedCarryCore.Record(delegate(int k) { return k == 3; }, At, HeldAs, entries); }

    static int Main()
    {
        const int C = CloudedCarryCore.kCarry, P = CloudedCarryCore.kPageIn;
        // Why order: off beats everything, exempt (household / unknown scope) beats travel and cache, travel beats a missing cache
        Eq(CloudedCarryCore.Why(false, true, false, true, CloudedCarryCore.kWhySleeper, true), CloudedCarryCore.kWhyOff, "off first");
        Eq(CloudedCarryCore.Why(true, true, true, false, 0, true), CloudedCarryCore.kWhyExempt, "exempt before travel");
        Eq(CloudedCarryCore.Why(true, true, true, false, 0, false), CloudedCarryCore.kWhyExempt, "exempt with a cache");
        Eq(CloudedCarryCore.Why(true, false, false, false, 0, true), CloudedCarryCore.kWhyTravel, "travel before no-cache");
        Eq(CloudedCarryCore.Why(true, false, false, true, CloudedCarryCore.kWhySleeper, false), CloudedCarryCore.kWhyNoCache, "no-cache before touched");
        Eq(CloudedCarryCore.Why(true, false, true, true, CloudedCarryCore.kWhySleeper, false), CloudedCarryCore.kWhyTouched, "touched before the record");
        Eq(CloudedCarryCore.Why(true, false, true, false, CloudedCarryCore.kWhySleeper, false), CloudedCarryCore.kWhySleeper, "record reason");
        Eq(CloudedCarryCore.Why(true, false, true, false, 0, false), 0, "carry");
        Eq(CloudedCarryCore.Plan(0), C, "plan carry");
        for (int w = 1; w <= 14; w++) Eq(CloudedCarryCore.Plan(w), P, "plan page-in " + w);
        // retry-then-refuse
        Eq(CloudedCarryCore.Refuse(CloudedCarryCore.kRetries, true) ? 1 : 0, 1, "refuse at kRetries");
        Eq(CloudedCarryCore.Refuse(CloudedCarryCore.kRetries - 1, true) ? 1 : 0, 0, "no refuse below kRetries");
        Eq(CloudedCarryCore.Refuse(9, false) ? 1 : 0, 0, "no refuse once in");
        // docs/1001 §10 (lane U3): redone only when native says OUR carry write broke (op 18 answers 1); EA's own failure (0) and an
        // older native (-1, unknown op) are not redone. The first two cases FAIL under the old rule (any failure with carried lots).
        Eq(CloudedCarryCore.Redo(false, 1, 12, 0) ? 1 : 0, 0, "EA's own failure (its copy) with a carried lot is not redone");
        Eq(CloudedCarryCore.Redo(false, 1, 12, -1) ? 1 : 0, 0, "an older native (unknown answer) is not redone");
        Eq(CloudedCarryCore.Redo(false, 1, 12, 2) ? 1 : 0, 0, "an answer other than 0 or 1 is not redone");
        Eq(CloudedCarryCore.Redo(false, 1, 12, 1) ? 1 : 0, 1, "failed save, our carry write broke: redone");
        Eq(CloudedCarryCore.Redo(true, 1, 12, 1) ? 1 : 0, 0, "travel not redone");
        Eq(CloudedCarryCore.Redo(false, 0, 12, 1) ? 1 : 0, 0, "nothing carried: not redone");
        Eq(CloudedCarryCore.Redo(false, 1, 0, 1) ? 1 : 0, 0, "a good save is not redone");
        Eq(CloudedCarryCore.RedoAllowed(1, true, true) ? 1 : 0, 1, "RedoAllowed: carried, broke, known");
        Eq(CloudedCarryCore.RedoAllowed(1, false, true) ? 1 : 0, 0, "RedoAllowed: EA's own failure");
        Eq(CloudedCarryCore.RedoAllowed(1, true, false) ? 1 : 0, 0, "RedoAllowed: unknown answer never trusted");
        Eq(CloudedCarryCore.RedoAllowed(0, true, true) ? 1 : 0, 0, "RedoAllowed: nothing carried");
        Eq(CloudedCarryCore.BrokeKnown(1) && CloudedCarryCore.BrokeKnown(0) ? 1 : 0, 1, "0 and 1 are known answers");
        Eq(CloudedCarryCore.BrokeKnown(-1) || CloudedCarryCore.BrokeKnown(2) ? 1 : 0, 0, "-1 and 2 are not");
        Eq(CloudedCarryCore.kBrokeOp, 18, "native op 18");
        Eq(CloudedCarryCore.RedoRefused(false, 1, 12, 0) ? 1 : 0, 1, "refused redo counted: EA's own failure");
        Eq(CloudedCarryCore.RedoRefused(false, 1, 12, -1) ? 1 : 0, 1, "refused redo counted: older native");
        Eq(CloudedCarryCore.RedoRefused(false, 1, 12, 1) ? 1 : 0, 0, "a redo is not a refusal");
        Eq(CloudedCarryCore.RedoRefused(false, 0, 12, 0) ? 1 : 0, 0, "nothing carried: no refusal counted");
        Eq(CloudedCarryCore.RedoRefused(false, 1, 0, 0) ? 1 : 0, 0, "a good save: no refusal counted");
        Eq(CloudedCarryCore.RedoRefused(true, 1, 12, 0) ? 1 : 0, 0, "travel: no refusal counted");
        Eq(CloudedCarryCore.SlotReal(CloudedCarryCore.kSlotRedoRefused) ? 1 : 0, 0, "placeholder slot is never written");
        Eq(CloudedCarryCore.SlotReal(6290) ? 1 : 0, 1, "a real slot is written");
        Eq(CloudedCarryCore.RedoRefusedLine(12, 3, 0, 1) == "clouded carry: save failed r=12 carried=3 native=ea, not written again (not our carry write: EA keeps the old save and .backup) refused-redos=1" ? 1 : 0, 1, "refused line (EA)");
        Eq(CloudedCarryCore.RedoRefusedLine(12, 3, -1, 2).Contains(" native=unknown,") ? 1 : 0, 1, "refused line (older native)");
        Eq(CloudedCarryCore.BrokeName(1) == "carry" ? 1 : 0, 1, "name of 1");
        Eq(CloudedCarryCore.RedoWrite(0) ? 1 : 0, 1, "second write with every lot in");
        Eq(CloudedCarryCore.RedoWrite(1) ? 1 : 0, 0, "no second write with a lot still out");
        // LotT0: carried row t0 kept when > 0 and not after the save clock; else the save clock
        Eq(CloudedCarryCore.LotT0(100, 500), 100, "row t0 kept");
        Eq(CloudedCarryCore.LotT0(500, 500), 500, "row t0 equal clock kept");
        Eq(CloudedCarryCore.LotT0(501, 500), 500, "row t0 after clock clamped");
        Eq(CloudedCarryCore.LotT0(0, 500), 500, "no row t0");
        Eq(CloudedCarryCore.LotT0(100, -1), 100, "unknown clock keeps row t0");
        // RowT0
        Eq(CloudedCarryCore.RowT0(true, 77), 77, "carried row t0");
        Eq(CloudedCarryCore.RowT0(false, 77), 0, "not carried");
        Eq(CloudedCarryCore.RowT0(true, 0), 0, "carried, no t0");
        // Days: the N of "save, wait N days, page in, N catch-up steps"
        Eq(CloudedCarryCore.Days(0, 3 * 24 * 10, 10), 3, "3 days");
        Eq(CloudedCarryCore.Days(0, 3 * 24 * 10 - 1, 10), 2, "just under 3 days");
        Eq(CloudedCarryCore.Days(50, 50, 10), 0, "no time");
        // Record: one case per reason, and the first object past the good ones is checked too
        Eq(CloudedCarryCore.Hash("a"), unchecked((int)0xE40C292C), "FNV-1a as native");
        Eq(Rec(), 0, "record ok");
        grp = 2; Eq(Rec(), CloudedCarryCore.kWhyNoMap, "group not held");
        grp = -1; Eq(Rec(), CloudedCarryCore.kWhyNoMap, "no group"); grp = 3;
        objs = new int[] { 256, 258 }; Eq(Rec(), CloudedCarryCore.kWhyNoMap, "object not held");
        objs = new int[] { 256, -1 }; Eq(Rec(), CloudedCarryCore.kWhyNoMap, "index below 0");
        objs = new int[0]; Eq(Rec(), CloudedCarryCore.kWhyNoMap, "no objects");
        objs = new int[CloudedCarryCore.kMaxObjects]; stacks = new int[objs.Length];
        for (int i = 0; i < objs.Length; i++) objs[i] = 256;
        Eq(Rec(), 0, "kMaxObjects objects");
        objs = new int[CloudedCarryCore.kMaxObjects + 1]; stacks = new int[objs.Length];
        for (int i = 0; i < objs.Length; i++) objs[i] = 256;
        Eq(Rec(), CloudedCarryCore.kWhyNoMap, "over kMaxObjects");
        objs = new int[] { 256, 257 }; stacks = new int[] { 0, 0 };
        cls = "A.Couch"; Eq(Rec(), CloudedCarryCore.kWhyClass, "another class"); 
        cls = null; Eq(Rec(), CloudedCarryCore.kWhyClass, "no class name"); cls = "A.Chair";
        sim = 257; Eq(Rec(), CloudedCarryCore.kWhySims, "a Sim"); sim = 0;
        stacks[1] = 1; Eq(Rec(), CloudedCarryCore.kWhySleeper, "a sleeper");
        stacks[1] = 2; Eq(Rec(), CloudedCarryCore.kWhyStack, "stack past the end");
        stacks[1] = -1; Eq(Rec(), CloudedCarryCore.kWhyStack, "stack below 0");
        stacks[1] = int.MinValue; Eq(Rec(), CloudedCarryCore.kWhyStack, "native has no stack"); stacks[1] = 0;
        entries = null; Eq(Rec(), CloudedCarryCore.kWhyStack, "entries unreadable"); entries = new object[] { null, "asleep" };
        // the shared entry: alive, not a Sim, task read, not asleep
        Eq(CloudedCarryCore.AwakeOk(false, false, true, false) ? 1 : 0, 1, "awake object");
        Eq(CloudedCarryCore.AwakeOk(true, false, true, false) ? 1 : 0, 0, "dead object");
        Eq(CloudedCarryCore.AwakeOk(false, true, true, false) ? 1 : 0, 0, "Sim");
        Eq(CloudedCarryCore.AwakeOk(false, false, false, false) ? 1 : 0, 0, "no task (a held object)");
        Eq(CloudedCarryCore.AwakeOk(false, false, true, true) ? 1 : 0, 0, "asleep object");
        Eq(CloudedCarryCore.IcOk(14) ? 1 : 0, 0, "ic 14 refused");
        Eq(CloudedCarryCore.IcOk(15) ? 1 : 0, 1, "ic 15");
        for (int w = 1; w <= 14; w++) if (w != 5 && CloudedCarryCore.Name(w) == "why" + w) { Console.WriteLine("FAIL no name for reason " + w); bad++; }
        if (CloudedCarryCore.Name(CloudedCarryCore.kWhyExempt) != "household" || CloudedCarryCore.Name(0) != "carry") { Console.WriteLine("FAIL names"); bad++; }
        // Near (queue d touch check): inside, on the edge, outside on each axis, negative tolerance never near
        Eq(CloudedCarryCore.Near(3f, 0f, 4f, 5f) ? 1 : 0, 1, "near on the edge");
        Eq(CloudedCarryCore.Near(3f, 0f, 4.01f, 5f) ? 1 : 0, 0, "just outside");
        Eq(CloudedCarryCore.Near(0f, 6f, 0f, 5f) ? 1 : 0, 0, "outside on y");
        Eq(CloudedCarryCore.Near(-6f, 0f, 0f, 5f) ? 1 : 0, 0, "outside on -x");
        Eq(CloudedCarryCore.Near(0f, 0f, 0f, -1f) ? 1 : 0, 0, "negative tolerance");
        // RowT0Bad (queue c t0 read-back): no row never bad, row after the clock bad, equal ok, unknown clock never bad
        Eq(CloudedCarryCore.RowT0Bad(0, 500) ? 1 : 0, 0, "no row");
        Eq(CloudedCarryCore.RowT0Bad(501, 500) ? 1 : 0, 1, "row after clock");
        Eq(CloudedCarryCore.RowT0Bad(500, 500) ? 1 : 0, 0, "row at clock");
        Eq(CloudedCarryCore.RowT0Bad(501, -1) ? 1 : 0, 0, "unknown clock");
        Console.WriteLine(bad == 0 ? "cloudedcarry: PASS" : "cloudedcarry: " + bad + " FAIL");
        return bad == 0 ? 0 : 1;
    }
}
