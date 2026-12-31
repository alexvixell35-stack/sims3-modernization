// Model world for the save's page-in of re-clouded lots. RcSaveBegin .. RcSaveFinish (CloudedRecloud.cs) and CbStarted (CloudedBorn.cs)
// are the real source, cut out by run.ts; CbPageIn, CbFinish and the settle pass around them are modelled. docs/370 sec. 231.
using System;
using System.Collections.Generic;
using Sims3.SimIFace;

namespace Sims3.SimIFace
{
    public class ResetException : Exception { }
    public static class Simulator
    {
        // the script host's answers: a started script, a queued start-up, neither (an effect, an object type without a script)
        public static object GetProxy(Ts3Fixes.ObjectGuid g) { return Ts3Fixes.Fixes.Kind(g.Value) == 1 ? g : (object)null; }
        public static object GetProxyPreInit(Ts3Fixes.ObjectGuid g) { return Ts3Fixes.Fixes.Kind(g.Value) == 2 ? g : (object)null; }
        public static Action OnFrame; public static bool InTask = true; public static void Sleep(uint n) { if (!InTask) throw new InvalidOperationException(); OnFrame(); }
    }
}

namespace Ts3Fixes
{
    public struct ObjectGuid { public ulong Value; public ObjectGuid(ulong v) { Value = v; } }
    public class GameObject { public ObjectGuid ObjectId; }
    public class Lot { public ulong Id; public T[] GetObjects<T>() { return Fixes.Query(Id) as T[]; } }
    static class LoadSaveManager { public static ulong GetCurrentGameGuid() { return 1; } }
    static class LotManager { public static Lot GetLot(ulong id) { return Fixes.W[id].Gone ? null : new Lot { Id = id }; } }
    static class CloudedIc
    {
        public static int PagedState(uint lo, uint hi) { return Fixes.W[lo].State; }
        public static int LotCount(uint lo, uint hi) { return Fixes.W[lo].Native + Fixes.W[lo].Effects; }
    }

    public static partial class Fixes
    {
        public class M { public int State = -1, Native = 3, Visible = 3, Effects, Sims, SeenAtFinish, Twins, TwinFrames, InitFrames, Finishes, Loads, ModsTold; public bool Refuses, Kill, Gone, Throws, Linked, ReplayedFirst, TwinAtFinish; }
        internal class CbCheck { public ulong Id; public int Passes; public bool Replayed, PreStart, Replaying; public int ReplayFail; public uint Flags; public List<ObjectGuid> Dropped; }
        internal class RcLot { public List<string> Census = new List<string> { "page" }, Pose; public bool Same; }

        public static readonly Dictionary<ulong, M> W = new Dictionary<ulong, M>();
        static readonly Dictionary<ulong, RcLot> sRcLots = new Dictionary<ulong, RcLot>();
        static readonly List<CbCheck> sCbChecks = new List<CbCheck>();
        static readonly Dictionary<ulong, List<string>> sRcSaved = new Dictionary<ulong, List<string>>(), sRcSavedPose = new Dictionary<ulong, List<string>>();
        static readonly List<string> Log = new List<string>();
        static int Frames, Threw;
        static bool TaskFinishes;   // the task's own CbRunChecks ends the check in a yield (a normal save)

        static int sCdOwn;
        static void SaveSleep(uint ticks) { Simulator.Sleep(ticks); }
        // the world-start steps the save finish runs itself for a lot no frame replayed yet
        static List<ObjectGuid> CbDropArchTwins(Lot lot, ulong id) { return new List<ObjectGuid>(); }
        static int CbWorldStartReplay(Lot lot, uint flags) { return 0; }
        static void CwtReplay(Lot lot) { }
        static bool RcNative() { return true; }
        static ulong sRcSavedGuid;
        static uint Lo(ulong id) { return (uint)id; }
        static uint Hi(ulong id) { return 0; }
        // a lot's list: scripts 1.., effects 50..; a Sim on the lot (70..) answers the lot query and is not in the list
        public static int Kind(ulong o) { M m = W[o / 100]; ulong i = o % 100; return i > 49 && i < 70 ? 0 : i >= 70 || i <= (ulong)m.Visible ? 1 : 2; }
        static ulong[] CbLotIds(ulong id, out int n)
        {
            List<ulong> l = new List<ulong>(); M m = W[id];
            for (int i = 1; i <= m.Native; i++) l.Add(id * 100 + (ulong)i);
            for (int i = 0; i < m.Effects; i++) l.Add(id * 100 + 50 + (ulong)i);
            n = l.Count; return l.ToArray();
        }
        public static GameObject[] Query(ulong id)
        {
            List<GameObject> l = new List<GameObject>(); M m = W[id];
            for (int i = 1; i <= m.Visible; i++) l.Add(new GameObject { ObjectId = new ObjectGuid(id * 100 + (ulong)i) });
            for (int i = 0; i < m.Sims; i++) l.Add(new GameObject { ObjectId = new ObjectGuid(id * 100 + 70 + (ulong)i) });
            return l.ToArray();
        }
        static long CbNowUs() { return 0; }
        static void DiagLine(string s) { Log.Add(s); }
        static bool FpoKillPending(ulong id) { return W[id].Kill; }
        static List<string> RcPose(ulong id) { return new List<string>(); }
        static List<string> RcCensus(ulong id, List<ulong> v) { return new List<string> { "live" }; }
        static void SmLateRun(ulong id, string why) { }
        static void MpQueue(ulong id, Lot lot) { W[id].ModsTold++; }
        static void SgFinishThrew(CbCheck k, Exception x) { Threw++; }
        static int CbStillOnLot(Lot lot, List<ObjectGuid> ids) { return ids == null ? 0 : W[lot.Id].Twins; }
        static bool CbPageIn(ulong id, string why)
        {
            M m = W[id];
            if (m.State == -1) return true;   // already whole
            if (m.Refuses) return false;      // the row and its page stay, no check
            m.State = -1; m.Loads++; sCbChecks.Add(new CbCheck { Id = id });
            return true;
        }
        static void MuDue() { }   // the mummy rows are not under test here
        static void CbFinish(CbCheck k, Lot lot)
        {
            M m = W[k.Id];
            m.Finishes++; m.ReplayedFirst = k.Replayed; m.TwinAtFinish = m.Twins > 0; m.SeenAtFinish = m.Visible;
            if (m.Throws) throw new InvalidOperationException();
            sRcLots.Remove(k.Id); m.Linked = true;   // RcFinish: RcReattach, CiLotIn, AcApply
        }

        static void Frame()
        {
            Frames++;
            foreach (M m in W.Values) { if (m.TwinFrames > 0 && --m.TwinFrames == 0) m.Twins = 0; if (m.InitFrames > 0 && --m.InitFrames == 0) m.Visible = m.Native; }
            if (TaskFinishes) foreach (CbCheck k in new List<CbCheck>(sCbChecks)) if (k.Replayed) { sCbChecks.Remove(k); CbFinish(k, null); }
        }
        // SbPass in a travel save: the re-cloud page-ins, then CbSaveFlush, which only forces the missing replays; at most 4 passes (SaveBarrierCore)
        static int Settle()
        {
            int n = 0, work;
            do
            {
                if (++n == 1) RcSaveBegin();
                work = RecloudSavePageInCount();
                foreach (CbCheck k in sCbChecks) if (!k.Replayed) { k.Replayed = true; k.Dropped = new List<ObjectGuid>(); work++; }
            } while (work > 0 && n < 4);
            return n;
        }

        static void Reset() { W.Clear(); sRcLots.Clear(); sCbChecks.Clear(); sRcSaved.Clear(); sRcSavedPose.Clear(); Log.Clear(); Frames = Threw = 0; TaskFinishes = false; Simulator.InTask = true; Simulator.OnFrame = Frame; }
        static M Add(ulong id, bool check, bool replayed)
        {
            M m = new M(); W[id] = m; sRcLots[id] = new RcLot();
            if (check) sCbChecks.Add(new CbCheck { Id = id, Replayed = replayed, Dropped = replayed ? new List<ObjectGuid>() : null });
            return m;
        }
        static int sN, sBad;
        static void Ok(bool ok, string what) { sN++; if (!ok) { sBad++; Console.WriteLine("FAIL " + what); } }

        public static int Main()
        {
            Reset(); M a = Add(1, true, false); int p = Settle();
            Ok(a.Linked && sCbChecks.Count == 0, "a lot that came in right before a travel save is finished before the write");
            Ok(a.ReplayedFirst && a.Finishes == 1 && a.Loads == 0, "its replay ran first, it is finished once and not loaded again");
            Ok(p < 4, "the settle ends by itself, not at the pass cap");
            Ok(sRcSaved[1][0] == "live", "the save's census is the lot as it is, not its page");

            Reset(); a = Add(1, true, true); Settle();
            Ok(a.Linked && a.Finishes == 1, "a lot whose replay already ran is finished");
            Ok(a.ModsTold == 1, "mods see its objects once, as after a check in play");

            Reset(); a = Add(1, true, true); M b = Add(2, true, false); Settle();
            Ok(a.Linked && b.Linked && sCbChecks.Count == 0, "two waiting lots are both finished");

            Reset(); a = Add(1, true, true); a.Twins = 1; a.TwinFrames = 7; Settle();
            Ok(a.Linked && !a.TwinAtFinish, "a dropped twin leaves the lot before the census");
            Reset(); a = Add(1, true, true); a.Twins = 1; Settle();
            Ok(a.Linked && Frames <= CloudedCore.kCheckMaxPasses, "a twin that never leaves does not hold the save");
            Reset(); a = Add(1, true, true); a.Visible = 0; a.InitFrames = 9; Settle();
            Ok(a.Linked && Frames >= 9 && Frames < 20, "objects still in script init are waited for");
            Reset(); Simulator.InTask = false; a = Add(1, true, true); Settle();
            Ok(a.Linked, "a save outside a task finishes the lot without frames");
            Reset(); a = Add(1, true, true); a.Gone = true; Settle();
            Ok(a.Finishes == 1 && Frames == 0, "a lot that left the world ends its check, no wait");

            Reset(); TaskFinishes = true; a = Add(1, true, true); a.Visible = 0; a.InitFrames = 3; Settle();
            Ok(a.Finishes == 1, "a check the task ended in a yield is not ended twice");
            Reset(); a = Add(1, true, true); a.Throws = true; b = Add(2, true, true); Settle();
            Ok(Threw == 1 && b.Linked && sCbChecks.Count == 0, "a throw in one lot is named and the next lot is finished");

            // the wait: only for what the script host still starts, all lots in the same frames, one cap for the save
            Reset(); a = Add(1, true, true); a.Effects = 2; Settle();
            Ok(a.Finishes == 1 && Frames <= 2, "objects that can never get a script are not waited for (" + Frames + " frames)");
            Reset(); a = Add(1, true, true); a.Effects = 2; a.Visible = 2; a.InitFrames = 9; Settle();
            Ok(a.SeenAtFinish == 3 && Frames >= 8 && Frames <= 10, "a queued start-up beside them is waited for");
            Reset(); a = Add(1, true, true); a.Visible = 2; a.Sims = 2; a.InitFrames = 9; Settle();
            Ok(a.SeenAtFinish == 3, "a Sim on the lot does not stand in for an object that has not started");
            Reset(); a = Add(1, true, true); a.Visible = 0; a.InitFrames = 9; b = Add(2, true, true); b.Visible = 0; b.InitFrames = 12; M c = Add(3, true, true); Settle();
            Ok(a.Linked && b.Linked && c.Linked && a.SeenAtFinish == 3 && b.SeenAtFinish == 3 && Frames >= 11 && Frames <= 13, "three lots wait in the same frames (" + Frames + ")");
            Reset(); for (ulong i = 1; i < 6; i++) Add(i, true, i % 2 == 0).Visible = 0; Settle();
            Ok(sCbChecks.Count == 0 && Frames <= CloudedCore.kCheckMaxPasses + 4, "five stuck lots over two passes cost one cap (" + Frames + ")");
            Ok(Log.Exists(l => l.StartsWith("recloud save wait lots=") && l.Contains(" frames=" + (CloudedCore.kCheckMaxPasses - 1) + " ") && l.Contains(" ms=") && l.Contains(" unready=2 ")), "the wait is in the log with its frames and time");
            RcSaveBegin(); a = Add(9, true, true); a.Visible = 0; a.InitFrames = 20; RecloudSavePageInCount();
            Ok(a.SeenAtFinish == 3, "the next save has its own cap");
            Reset(); a = Add(1, false, false); a.State = 16; Settle();
            Ok(!Log.Exists(l => l.StartsWith("recloud save wait")), "no wait line when nothing waited");
            Reset(); RcSaveBegin(); a = Add(1, true, true); a.Visible = 0; RecloudSavePageInCount(); int f0 = Frames; b = Add(2, false, false); b.State = 0x00800000; b.Visible = 0; b.InitFrames = 2; RecloudSavePageInCount();
            Ok(b.SeenAtFinish == 3 && Frames - f0 <= 2, "a lot loaded after the cap was used still gets its two passes");
            Reset(); RcSaveBegin(); a = Add(1, true, true); a.Visible = 0; RecloudSavePageInCount(); b = Add(2, false, false); b.State = 0x00800000; b.Visible = 0; b.InitFrames = 20; RcSavePageInLot(2);
            Ok(b.SeenAtFinish == 3, "a late retry of one lot has its own cap");

            // lots that are out: as before
            Reset(); a = Add(1, false, false); a.State = 16; Settle();
            Ok(a.State == 16 && a.Finishes == 0 && a.Loads == 0 && sRcLots.ContainsKey(1) && sRcSaved[1][0] == "page", "an unchanged lot stays clouded with its page census");
            Reset(); a = Add(1, false, false); a.State = 0x00800000; Settle();
            Ok(a.Loads == 1 && a.Linked, "a page row is paged in and finished");
            Reset(); a = Add(1, false, false); a.State = 0x00800000; a.Refuses = true; Settle();
            Ok(a.State == 0x00800000 && a.Finishes == 0 && sRcLots.ContainsKey(1), "a refused page-in leaves the lot out and untouched");
            Reset(); a = Add(1, false, false); a.State = 16; b = Add(2, true, true); Settle();
            Ok(a.State == 16 && a.Finishes == 0 && a.Loads == 0 && b.Linked, "another lot's waiting check does not touch a lot that is out");
            Reset(); a = Add(1, false, false); a.State = 16; a.Kill = true; Settle();
            Ok(a.Loads == 1 && a.Finishes == 1, "a lot with a kill list still pages in");

            Console.WriteLine("savekept: " + (sN - sBad) + " of " + sN + " ok");
            return sBad == 0 ? 0 : 1;
        }
    }
}
