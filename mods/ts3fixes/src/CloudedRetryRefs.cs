using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using ScriptCore;
using Sims3.Gameplay.Interfaces;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // kCloudedRetryRefs (docs/handoff/lot-retry-refs-1224.md): a short lot's retry gets the first load's objects back, so live objects and
    // newly created ones keep pointing at each other. A guard that fails = a failed repair (SgNoScript: the save is refused once, then a
    // safety copy). A travel or town-move save is never refused (NoScriptRefuses) and gets the full copy.
    public static partial class Fixes
    {
        static FieldInfo sLrTablesF, sLrOffsetsF;
        static bool sLrHooked;
        static ulong sLrSettled;                             // lot whose load was seeded or already failed, until its page-in's verdict
        static Type sLrGroupT;                               // ScriptObjectGroup: its PostLoad restores the saved task stacks
        static FieldInfo sLrStacksF;
        static MethodInfo sLrLoadStackM, sLrRestoreM;
        static ulong sLrArm, sLrLot, sLrLastLot;             // lot in the native page-in now; lot of sLrReader / sLrLast
        static PersistReader sLrReader;                      // the armed load's reader until its EndLoadObjects
        static Dictionary<int, bool> sLrSeeded;              // its seeded indexes -> bound when captured
        static CloudedRetryRefsCore.Kept sLrLast;            // the table of the last load, until its verdict
        static int sLrBytes;                                 // stream length of sLrReader's load
        static bool sLrLost;                                 // EA disposed a script of this load: its table has a hole
        static readonly Dictionary<ulong, CloudedRetryRefsCore.Kept> sLrKept = new Dictionary<ulong, CloudedRetryRefsCore.Kept>();   // short lots; null = no table

        static object LrProxy(object o) { IScriptLogic s = o as IScriptLogic; return s == null ? null : (object)s.Proxy; }
        static bool LrDestroyed(object o) { IScriptObject s = o as IScriptObject; return s != null && s.HasBeenDestroyed; }
        static bool LrKeep(object o) { return !(o is TaskStateCollection); }

        internal static void LrArm(ulong id)
        {
            if (id != 0 && !Instantiator.kCloudedRetryRefs) { LrReset(); return; }
            sLrArm = id;
        }

        static void LrReset() { sLrArm = 0; sLrSettled = 0; sLrReader = null; sLrSeeded = null; sLrLast = null; sLrKept.Clear(); }

        static void LrLog(ulong lot, string what) { string l = "retry-refs: lot=0x" + lot.ToString("X16") + " " + what; ShortcutLog(l); DiagLine(l); }

        static void LrFail(ulong lot, string why)
        {
            LrLog(lot, "not repaired: " + why);
            sLrSettled = lot;
            if (sLrKept.ContainsKey(lot)) sLrKept[lot] = null;   // never seeded again
            SgNoScript(lot, "its retry could not keep the script references: " + why);
        }

        // ReadObjects hook, before the read (whole or sliced)
        static void LrRead(PersistReader r)
        {
            ulong lot = sLrArm;
            if (lot == 0 || !sLrHooked) return;
            try
            {
                if (!ReferenceEquals(sRsGroupF.GetValue(null), r)) return;
                int bytes = LrBytes(r);
                sLrArm = 0; sLrReader = r; sLrLot = lot; sLrSeeded = null; sLrLost = false; sLrBytes = bytes;
                CloudedRetryRefsCore.Kept k;
                if (!sLrKept.TryGetValue(lot, out k)) return;   // a first load
                int count = (int)sRsCountF.GetValue(r);
                string why = CloudedRetryRefsCore.Check(k, count, sLrBytes, LrProxy, LrDestroyed);
                if (why != null) { LrFail(lot, why); return; }
                sLrSeeded = CloudedRetryRefsCore.Seed(k, (object[][])sLrTablesF.GetValue(r), (int[][])sLrOffsetsF.GetValue(r));
                sLrSettled = lot;
                LrLog(lot, "seeded objects=" + sLrSeeded.Count + " of " + count);
            }
            catch (Exception x) { if (sLrKept.ContainsKey(lot)) LrFail(lot, "table unreadable, " + x.GetType().Name); }
        }

        // the native reader's own length: ToArray() would copy the whole stream
        static int LrBytes(PersistReader r)
        {
            object b = sRsBaseF.GetValue(sRsReaderF.GetValue(r));
            return (int)b.GetType().GetProperty("Length").GetValue(b, null);
        }

        // EndLoadObjects hook, before EA's body: every bind is done
        static void LrEnd()
        {
            PersistReader r = sLrReader;
            if (r == null) return;
            sLrReader = null;
            Dictionary<int, bool> seeded = sLrSeeded; sLrSeeded = null;
            try
            {
                if (!ReferenceEquals(sRsGroupF.GetValue(null), r)) return;
                object[][] tables = (object[][])sLrTablesF.GetValue(r);
                try
                {
                    CloudedRetryRefsCore.Kept k;
                    if (seeded != null && sLrKept.TryGetValue(sLrLot, out k) && k.Tasks && r.GetObjectByType(typeof(TaskStateCollection)) == null)
                        LrFail(sLrLot, "TaskStateCollection unreadable");
                    if (seeded != null) try { LrStacks(seeded, tables); }
                        catch (Exception x) { LrFail(sLrLot, "saved task stack not restored, " + x.GetType().Name); }
                    sLrLast = CloudedRetryRefsCore.Capture(tables, (int)sRsCountF.GetValue(r), sLrBytes, LrProxy, LrKeep);
                    sLrLast.Lost = sLrLost; sLrLastLot = sLrLot;
                }
                finally { if (seeded != null) CloudedRetryRefsCore.Unseed(seeded, tables); }
            }
            catch (Exception x)
            {
                if (seeded != null) LrFail(sLrLot, "end threw " + x.GetType().Name);   // the stacks may not be restored
                else LrLog(sLrLot, "end threw " + x.GetType().Name);
            }
        }

        // A seeded ScriptObjectGroup is not post-loaded again (live objects' stacks must not be restored twice), so what its PostLoad
        // does is done here for the scripts this retry bound for the first time. sTaskStates (the retry's own) lives until EA's body.
        static void LrStacks(Dictionary<int, bool> seeded, object[][] tables)
        {
            List<IDictionary> groups = new List<IDictionary>();
            List<ISaveScriptObjectStack> fresh = new List<ISaveScriptObjectStack>();
            foreach (KeyValuePair<int, bool> e in seeded)
            {
                object o = tables[e.Key >> 8][e.Key & 255];
                if (o == null) continue;
                if (o.GetType() == sLrGroupT) groups.Add((IDictionary)sLrStacksF.GetValue(o));
                else if (!e.Value && o is ISaveScriptObjectStack && LrProxy(o) != null) fresh.Add((ISaveScriptObjectStack)o);
            }
            foreach (ISaveScriptObjectStack s in fresh)
                foreach (IDictionary stacks in groups)
                {
                    if (!stacks.Contains(s)) continue;
                    ScriptProxy p = s.Proxy as ScriptProxy;
                    int num = (int)stacks[s];
                    if (p == null || num < 0) continue;
                    sLrLoadStackM.Invoke(null, new object[] { p, num });
                    sLrRestoreM.Invoke(null, new object[] { p.ObjectId.Value });
                }
        }

        // CbPageIn, after SgPageInEnd: whole = free; partial = keep this load's table (none = the retry fails); no second load = free the objects
        static void LrPageInEnd(ulong id, int rc, int objects)
        {
            CloudedRetryRefsCore.Kept last = sLrLastLot == id ? sLrLast : null;
            sLrLast = null;
            if (rc == 0 || rc == -21)
            {
                if (Instantiator.kCloudedRetryRefs && sLrKept.ContainsKey(id) && sLrSettled != id) LrFail(id, "the retry was not given the first load's objects");
                sLrSettled = 0;
                if (sLrKept.Remove(id)) LrLog(id, "whole, table freed");
                return;
            }
            // a held lot is never loaded again, whatever rc is; a given-up one still is, by a save, so its table stays
            if (SgHold(id)) { sLrSettled = 0; if (sLrKept.Remove(id)) LrLog(id, "held, table freed"); return; }
            if (!CloudedSaveGuardCore.Partial(rc, objects) || !Instantiator.kCloudedRetryRefs) return;
            sLrSettled = 0;
            sLrKept[id] = last;
            LrLog(id, last == null ? "partial, no table" : "partial, table kept objects=" + last.Objects + " lots=" + sLrKept.Count);
        }

        // the native stream reader gives up on a script (0x950418): never Dispose a seeded one, it can be a live object's script.
        // An unseeded one of an armed load is disposed as EA does, and marks the load: siblings may point at it
        static bool LrDisposeSeeded(uint index)
        {
            if (sLrReader == null || !ReferenceEquals(sRsGroupF.GetValue(null), sLrReader)) return false;
            if (sLrSeeded == null || !sLrSeeded.ContainsKey((int)index)) { if (sLrReader[(int)index] != null) sLrLost = true; return false; }
            sLrReader[(int)index] = null;
            LrFail(sLrLot, "EA dropped a kept script index=" + index);
            return true;
        }

        // a bind of a script that was live when captured would move it to a new proxy
        static void LrBind(uint index)
        {
            bool bound;
            if (sLrSeeded == null || !sLrSeeded.TryGetValue((int)index, out bound) || !bound || !ReferenceEquals(sRsGroupF.GetValue(null), sLrReader)) return;
            sLrReader[(int)index] = null;
            LrFail(sLrLot, "a live script was asked for again index=" + index);
        }
    }
}
