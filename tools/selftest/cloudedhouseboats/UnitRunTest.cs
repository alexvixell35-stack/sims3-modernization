// The unit op (RcUnitRun + RcUnitHalfBack, sliced out of CloudedRecloudUnit.cs by run.ts) against stubs: which lots are
// still out after success, refusal, half out either way and a throw.
#pragma warning disable 649, 414
using System;
using System.Collections.Generic;

namespace Ts3Fixes
{
    public struct ObjectGuid { public ulong Value; }
    public class Household { }
    public class Lot { public ulong LotId; public Household Household; }
    public class Gangway { public ObjectGuid ObjectId; }
    public class Houseboat { public ObjectGuid ObjectId; public object Position; }
    public class HsKeep { public ulong Hull, Gangway; public object Position, Pos; }
    static class CloudedIc
    {
        public static int Mark(int op, uint a, uint b, uint c, uint d, int e, int f) { return 1; }
        public static uint Expect(uint lo, uint hi, int what) { return 0; } public static int PagedExt(uint lo, uint hi, uint bits) { Fixes.Exts++; if (Fixes.Exts == Fixes.ExtThrowAt) throw new InvalidOperationException(); return Fixes.Exts == Fixes.ExtFailAt ? 0 : 1; }
    }

    public static partial class Fixes
    {
        const ulong kHb = 1, kPort = 2;
        const int kRcUnitOuts = 0, kRcUnitRefused = 1;
        static ulong sRcUnitHb, sRcUnitPort, sHlOp;
        static long sRcNpcT0;
        static bool sRcDamaged, ours, throwPortAfter, throwLate;
        static string portAnswer;
        public static int Exts, ExtFailAt, ExtThrowAt;
        static readonly HashSet<ulong> gone = new HashSet<ulong>();
        static readonly List<ulong> ins = new List<ulong>();
        static readonly Dictionary<ObjectGuid, bool> sHbObj = new Dictionary<ObjectGuid, bool>();
        static readonly Dictionary<ulong, HsKeep> sHsKeepPort = new Dictionary<ulong, HsKeep>();
        static readonly Dictionary<ulong, ulong> sRcHullPort = new Dictionary<ulong, ulong>();

        static int[] PatchCounters() { return new int[4]; }
        static bool RcUnitsOn() { return true; }
        static Lot RcUnitPick(string op, out string why) { why = null; return new Lot { LotId = kPort }; }
        static string RcUnitGate(Lot dock, out Gangway g, out Houseboat hull, out Lot hb) { g = new Gangway(); hull = new Houseboat(); hb = new Lot { LotId = kHb, Household = new Household() }; return null; }
        static bool RcIsOut(ulong id) { return gone.Contains(id); }
        static int HbUnitBorn(ulong id) { return 1; }
        static int RcUnitFree() { return 1; }
        static void DiagLine(string s) { if (throwLate && s.StartsWith("recloud unit out")) throw new InvalidOperationException(); }
        static void HbLog(string s) { }
        static bool HsLiveOn() { return false; }
        static void HsH0Check() { }
        static void HlNoteDeparture(Houseboat h, ulong port) { }
        static ulong RcHullLotId(Houseboat h) { return kHb; }
        static uint Lo(ulong v) { return (uint)v; }
        static uint Hi(ulong v) { return (uint)(v >> 32); }
        static bool RtOurs(ulong id) { return ours; }
        static long CbNowUs() { return 0; }
        static string RcOut(ulong id)
        {
            if (id == kHb) { gone.Add(id); return "recloud out lot=1"; }
            if (portAnswer != null) return portAnswer;
            gone.Add(id);
            if (throwPortAfter) throw new InvalidOperationException();
            return "recloud out lot=2";
        }
        static bool CbPageIn(ulong id, string why) { ins.Add(id); gone.Remove(id); return true; }

        static int fails;
        static string Run(string name, string expectOut, Action arrange)
        {
            gone.Clear(); ins.Clear(); sHsKeepPort.Clear(); sRcUnitHalf = 0; Exts = ExtFailAt = ExtThrowAt = 0; portAnswer = null; ours = true; throwPortAfter = throwLate = false;
            arrange();
            string r;
            try { r = RcUnitRun("recloud-unit"); } catch (InvalidOperationException) { r = "threw"; }
            string got = (RcIsOut(kHb) ? "hb " : "") + (RcIsOut(kPort) ? "port" : "");
            if (got != expectOut) { fails++; Console.WriteLine("FAIL " + name + ": out [" + got + "] expected [" + expectOut + "] " + r); }
            return r;
        }

        public static int Main()
        {
            Run("success: the unit stays out", "hb port", delegate { });
            if (ins.Count != 0) { fails++; Console.WriteLine("FAIL success paged in"); }
            string a = Run("port refused: houseboat lot back", "", delegate { portAnswer = "desim in flight (retry)"; });
            if (a.Contains("(retry)") || a.Contains(" in flight")) { fails++; Console.WriteLine("FAIL undone answer retries: " + a); }
            Run("harness op holds half for its retry", "hb ", delegate { portAnswer = "desim in flight (retry)"; ours = false; });
            Run("houseboat lot unmarked: back", "", delegate { ExtFailAt = 1; });
            Run("port unmarked: both back", "", delegate { ExtFailAt = 2; });
            Run("throw before the port went out", "", delegate { ExtThrowAt = 1; });
            Run("throw in the port page-out", "", delegate { throwPortAfter = true; });
            Run("throw marking the port", "", delegate { ExtThrowAt = 2; });
            if (ins.Count < 1 || ins[0] != kPort) { fails++; Console.WriteLine("FAIL port not first"); }
            Run("throw after the unit is whole: stays out", "hb port", delegate { throwLate = true; });
            gone.Clear(); gone.Add(kPort); ins.Clear(); RcUnitHalfBack(kHb, kPort, "t");
            if (gone.Count != 0) { fails++; Console.WriteLine("FAIL port-only half not undone"); }
            gone.Clear(); gone.Add(kHb); RcUnitHalfBack(kHb, 0, "t");
            if (gone.Count != 0) { fails++; Console.WriteLine("FAIL held half not undone"); }
            return fails == 0 ? 0 : 1;
        }
    }
}
