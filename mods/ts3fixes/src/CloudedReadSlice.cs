using System;
using System.Reflection;
using ScriptCore;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // docs/370 §155 read slicing. The lot page-in's "begin" (script context slot +8: the native stream read, then the managed
    // LoadSaveManager.BeginLoadObjects -> PersistReader.Load) ran whole in one frame; Load's last step, ReadObjects (every record,
    // two passes), is most of it. For a preload / fill / floor lot of the sliced page-in (docs/384 P2), our ReadObjects hook keeps
    // the reader (with a copy of its stream: BeginLoadObjects disposes the original right after Load) and returns; CbStep then reads
    // records in slices, one slice a frame, in EA's order, before the next native slice. Sim thread only, main stack only (managed
    // code never runs on the page-in fiber). Records are EA's own LoadObject calls (each in its own try / catch, as ReadObjects),
    // so the objects equal the one-call read; only time passes between them, and the native create runs after the read.
    // Nets: BindLoadedObject and EndLoadObjects (the drain, also from any native flush) finish a pending read whole first.
    // Gates: as the sliced page-in (clouding switches, native [Clouded] SlicedPageIn=1); armed only for a lot without a Sim reason
    // (SpiWant.Preload), so household, selected and unknown-scope readers keep the whole read. Nothing is written to the save.
    public static partial class Fixes
    {
        const BindingFlags kRsInst = BindingFlags.Instance | BindingFlags.NonPublic;
        static FieldInfo sRsReaderF, sRsCountF, sRsGroupF, sRsTasksF, sRsBaseF;
        static MethodInfo sRsLoad;
        static object sRsPre, sRsCreate;
        static bool sRsTried, sRsHooked;
        static string sRsTuned;           // the tuned line again for ts3native.log (AppliedLog never reaches it), emitted at world load
        static ulong sRsSeen;             // the armed lot whose ReadObjects ran (RsTake reached), for the read-whole line

        static ulong sRsArm;              // the lot whose begin may defer (set around a native slice of a preload lot)
        static PersistReader sRsReader;   // pending read
        static FastStreamReader sRsCopy;
        static CloudedSlicedCore.ReadCursor sRsCur;
        static ulong sRsLot; static int sRsSlices; static long sRsMaxUs; static bool sRsBusy;

        static void ApplyReadSlice()
        {
            if (sRsTried) return;
            sRsTried = true;
            try
            {
                Type pr = typeof(PersistReader), lsm = typeof(ScriptCore.LoadSaveManager);
                const BindingFlags st = BindingFlags.Static | BindingFlags.NonPublic;
                sRsReaderF = pr.GetField("mReader", kRsInst); sRsCountF = pr.GetField("mObjectCount", kRsInst);
                sRsGroupF = lsm.GetField("mObjectGroupReader", st); sRsTasksF = lsm.GetField("sTaskStates", st);
                sRsBaseF = typeof(FastStreamReader).GetField("mBaseReader", kRsInst);
                Type mode = pr.GetNestedType("ObjectLoadMode", BindingFlags.NonPublic);
                sRsLoad = mode == null ? null : pr.GetMethod("LoadObject", kRsInst, null, new Type[] { typeof(int), mode }, null);
                if (mode != null) { sRsPre = Enum.Parse(mode, "Precreate"); sRsCreate = Enum.Parse(mode, "Create"); }
                if (sRsReaderF == null || sRsCountF == null || sRsGroupF == null || sRsTasksF == null || sRsBaseF == null || sRsLoad == null)
                { TunedLog("cloudedborn", false, "readslice (EA reader members not found)"); sRsTuned = "tuned: cloudedborn on: readslice (EA reader members not found) MISSING"; return; }
                bool a = Patch(typeof(PersistReader), "ReadObjects", Type.EmptyTypes, typeof(RsReaderHook), "ReadObjectsHook", "ReadObjectsOrig");
                bool b = Patch(typeof(ScriptCore.LoadSaveManager), "BindLoadedObject", null, typeof(RsLsmHook), "BindHook", "BindOrig");
                bool c = Patch(typeof(ScriptCore.LoadSaveManager), "EndLoadObjects", null, typeof(RsLsmHook), "EndHook", "EndOrig");
                sRsHooked = a && b && c;   // a lone ReadObjects swap never defers (sRsHooked false), its nets pass through
                sLrTablesF = pr.GetField("mObjectTables", kRsInst); sLrOffsetsF = pr.GetField("mObjectOffsetTables", kRsInst);
                Type lrM = typeof(ScriptCore.LoadSaveManager);
                sLrGroupT = lrM.Assembly.GetType("ScriptCore.ScriptObjectGroup");
                sLrStacksF = sLrGroupT == null ? null : sLrGroupT.GetField("mStackIndices", kRsInst);
                sLrLoadStackM = lrM.GetMethod("LoadObjectStack", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
                sLrRestoreM = lrM.GetMethod("RestoreObjectStack", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
                // no table is ever seeded without the dispose guard and the stack restore
                sLrHooked = sRsHooked && sLrTablesF != null && sLrOffsetsF != null && sLrStacksF != null && sLrLoadStackM != null && sLrRestoreM != null && Patch(typeof(ScriptCore.LoadSaveManager), "DisposeLoadedObject", null, typeof(RsLsmHook), "DisposeHook", "DisposeOrig");
                TunedLog("cloudedborn", sLrHooked, "retry-refs LoadSaveManager.DisposeLoadedObject");
                TunedLog("cloudedborn", sRsHooked, "readslice PersistReader.ReadObjects + LoadSaveManager.BindLoadedObject/EndLoadObjects");
                sRsTuned = "tuned: cloudedborn on: readslice PersistReader.ReadObjects + LoadSaveManager.BindLoadedObject/EndLoadObjects" + (sRsHooked ? " patched" : " MISSING (read=" + a + " bind=" + b + " end=" + c + ")");
            }
            catch (Exception x) { AppliedLog().Add("readslice: " + x.GetType().Name + ", read stays whole"); sRsTuned = "readslice: threw " + x.GetType().Name + ", read stays whole"; }
        }

        static bool RsPending() { return sRsReader != null; }
        // diagnostics only: an armed lot whose stream read stayed whole, and why (not-reached = its ReadObjects never ran while armed)
        static void RsWhole(ulong lot, string why) { string l = "sliced-pagein: read-whole lot=0x" + lot.ToString("X16") + " why=" + why; DiagLine(l); RcFillReadLine(lot, l); }

        // ReadObjects hook: true = deferred (EA's body skipped). Only the armed lot's BeginLoadObjects reader, none pending.
        static bool RsTake(PersistReader r)
        {
            ulong lot = sRsArm;
            if (lot == 0 || !sRsHooked || sRsReader != null || sRsBusy) return false;
            sRsArm = 0;   // one begin per arm
            sRsSeen = lot;
            try
            {
                if (!ReferenceEquals(sRsGroupF.GetValue(null), r)) { RsWhole(lot, "not-group-reader"); return false; }
                FastStreamReader orig = (FastStreamReader)sRsReaderF.GetValue(r);
                int pos = orig.Position;
                byte[] bytes = orig.ToArray();
                object ob = sRsBaseF.GetValue(orig);
                PropertyInfo lp = ob == null ? null : ob.GetType().GetProperty("Length");
                int len = lp == null ? -1 : (int)lp.GetValue(ob, null);
                if (bytes == null || bytes.Length != len || pos < 0 || pos > len) { RsWhole(lot, "copy bytes=" + (bytes == null ? -1 : bytes.Length) + " len=" + len + " pos=" + pos); return false; }   // copy not provably the whole stream: whole read
                FastStreamReader copy = new FastStreamReader(bytes);
                copy.Seek(pos, System.IO.SeekOrigin.Begin);
                if (copy.Position != pos) { copy.Dispose(); RsWhole(lot, "seek"); return false; }
                sRsReaderF.SetValue(r, copy);
                sRsReader = r; sRsCopy = copy; sRsCur = new CloudedSlicedCore.ReadCursor((int)sRsCountF.GetValue(r));
                sRsLot = lot; sRsSlices = 0; sRsMaxUs = 0;
                return true;
            }
            catch (Exception x) { DiagLine("readslice: take threw " + x.GetType().Name + ", whole read"); return false; }
        }

        // one read slice (budgetUs < 0: the rest now). EA's ReadObjects body, resumed: one LoadObject per record, exceptions
        // swallowed per record. True = records left.
        static bool RsStep(long budgetUs, string how)
        {
            if (sRsReader == null || sRsBusy) return sRsReader != null;
            sRsBusy = true; sCdOwn++;
            long t0 = CbNowUs(); int n = 0, i, pass;
            bool etc = EtcReadBegin();   // docs/370 sec. 229
            try
            {
                while ((budgetUs < 0 || CloudedSlicedCore.ReadSliceMore(n, CbNowUs() - t0, budgetUs)) && CloudedSlicedCore.ReadNext(sRsCur, out i, out pass))
                {
                    n++;
                    try { sRsLoad.Invoke(sRsReader, new object[] { i, pass == 0 ? sRsPre : sRsCreate }); }
                    catch (Exception) { }
                }
            }
            finally { EtcReadEnd(etc, CloudedSlicedCore.ReadDone(sRsCur)); sCdOwn--; sRsBusy = false; }
            long us = CbNowUs() - t0;
            sRsSlices++; if (us > sRsMaxUs) sRsMaxUs = us;
            if (!CloudedSlicedCore.ReadDone(sRsCur)) return true;
            RsEnd(how);
            return false;
        }

        // done: BeginLoadObjects' tail (sTaskStates from the reader) when the reader is still the load's, then our copy goes
        static void RsEnd(string how)
        {
            PersistReader r = sRsReader;
            try
            {
                if (ReferenceEquals(sRsGroupF.GetValue(null), r))
                {
                    object tsc = r.GetObjectByType(typeof(TaskStateCollection));
                    if (tsc != null) sRsTasksF.SetValue(null, tsc);
                }
            }
            catch (Exception x) { DiagLine("readslice: task states threw " + x.GetType().Name); }
            string done = CloudedSlicedCore.ReadDoneLine(sRsLot, sRsCur.Count, sRsSlices, sRsMaxUs, how);
            DiagLine(done); RcFillReadLine(sRsLot, done);
            try { sRsCopy.Dispose(); } catch (Exception) { }
            sRsReader = null; sRsCopy = null; sRsCur = null; sRsLot = 0;
        }

        // the drain or a flush reached the reader: finish it whole now
        static void RsFinish(string how) { if (sRsReader != null && !sRsBusy) RsStep(-1, how); }
        static void RsReset() { if (sRsCopy != null) { try { sRsCopy.Dispose(); } catch (Exception) { } } sRsReader = null; sRsCopy = null; sRsCur = null; sRsLot = 0; sRsArm = 0; }

        public class RsReaderHook : PersistReader
        {
            public void ReadObjectsHook()
            {
                LrRead(this);
                if (RsTake(this)) return;
                bool etc = EtcReadBegin();
                try { ReadObjectsOrig(); } finally { EtcReadEnd(etc, true); }
            }
            public void ReadObjectsOrig() { }   // receives PersistReader.ReadObjects's body
        }

        public class RsLsmHook
        {
            public static bool BindHook(ScriptProxy proxy, uint index) { RsFinish("bind"); LrBind(index); return BindOrig(proxy, index); }
            public static bool BindOrig(ScriptProxy proxy, uint index) { return false; }   // receives LoadSaveManager.BindLoadedObject's body
            public static void EndHook() { RsFinish("end"); LrEnd(); EndOrig(); }
            public static void DisposeHook(uint index) { if (!LrDisposeSeeded(index)) DisposeOrig(index); }
            public static void DisposeOrig(uint index) { }   // receives LoadSaveManager.DisposeLoadedObject's body
            public static void EndOrig() { }   // receives LoadSaveManager.EndLoadObjects's body
        }
    }
}
