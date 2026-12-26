using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CustomContent;

namespace Ts3Agent
{
    // Forced repros for docs/12538. One command does set-up, call, reading and clean-up without a yield, so nothing of the
    // selected Sim's own memories changes. The line: "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG".
    // memorywaitflush_force: a scratch memory whose 3 minutes are over (the minute pass), then one with a long delay in EA's own
    //   ExportContent; the writer below notes whether that memory is written as visible.
    // memoryonceback_force: a hidden record of a "once" memory made now; the tick is reported as a refused one (what the hook does
    //   outside live mode; the hook itself is not shown), then the minute pass.
    public static partial class Handlers
    {
        const BindingFlags kMwfAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        const int kMwfFlush = 120485, kMwfOnce = 120488;
        const uint kMwfVisibleKey = 3763122877u;  // LifeEvent.ExportContent: mIsVisible
        static readonly Type sMwfT = typeof(LifeEventManager), sMwfE = sMwfT.GetNestedType("LifeEvent", kMwfAll);

        static void RegisterForceMemoryWait()
        {
            Dispatcher.Register("memorywaitflush_force", delegate (Args a) { return MwfRun("memorywaitflush", kMwfFlush); });
            Dispatcher.Register("memoryonceback_force", delegate (Args a) { return MwfRun("memoryonceback", kMwfOnce); });
        }

        static object MwfGet(object o, string f) { return sMwfT.GetField(f, kMwfAll).GetValue(o); }
        static void MwfSet(object o, string f, object v) { sMwfT.GetField(f, kMwfAll).SetValue(o, v); }
        static object MwfNew(string f) { return Activator.CreateInstance(sMwfT.GetField(f, kMwfAll).FieldType); }
        static object MwfMemory(uint id)
        {
            object e = Activator.CreateInstance(sMwfE);  // hidden, no picture; id 0 has no notice
            sMwfE.GetField("mId", kMwfAll).SetValue(e, id);
            sMwfE.GetField("mTimestamp", kMwfAll).SetValue(e, SimClock.CurrentTime());
            return e;
        }
        static bool MwfShown(object e) { return (bool)sMwfE.GetField("mIsVisible", kMwfAll).GetValue(e); }
        static void MwfAddPair(string f, object list, object e, int second)
        {
            Type pair = sMwfT.GetField(f, kMwfAll).FieldType.GetGenericArguments()[0];
            ((IList)list).Add(Activator.CreateInstance(pair, new object[] { e, second }));
        }
        static MethodInfo MwfFix(string name)
        {
            foreach (Assembly asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = asm.GetType("Ts3Fixes.Fixes", false);
                MethodInfo m = t != null ? t.GetMethod(name, BindingFlags.Public | BindingFlags.Static) : null;
                if (m != null) return m;
            }
            throw new McpException("Fixes." + name + " not found (older ts3fixes)");
        }

        static object MwfRun(string sw, int would)
        {
            RequireLive();
            Sim s = PlumbBob.SelectedActor;
            LifeEventManager m = s != null ? s.LifeEventManager : null;
            if (m == null) throw new McpException(sw + "_force: no selected Sim with memories");
            if (m.HasReachedMaximumLimit()) throw new McpException(sw + "_force: the Sim is at the limit of memories");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kMwfOnce + 2) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            int w = c[would], f = c[would + 1], x = c[would + 2], want;
            string[] keep = { "mLifeEvents", "mActiveNodes", "mLifeEventsBeingProcessed", "mLifeEventsBeingDelayed", "mTimeOfLastProcess", "mCurrentNumberOfVisibleLifeEvents", "sDelayedEventQueue", "sNumberOfVisibleMemoriesReceieved" };
            object[] was = new object[keep.Length];
            for (int i = 0; i < keep.Length; i++) was[i] = MwfGet(m, keep[i]);
            bool bug, right;
            string detail;
            try
            {
                for (int i = 0; i < keep.Length; i++) if (i != 4 && i != 5 && i != 7) MwfSet(m, keep[i], MwfNew(keep[i]));  // empty lists for the test
                if (would == kMwfFlush) { want = 2; detail = MwfFlush(m, out bug, out right); }
                else { want = 1; detail = MwfOnce(m, out bug, out right); }
            }
            finally { for (int i = 0; i < keep.Length; i++) MwfSet(m, keep[i], was[i]); }
            w = c[would] - w; f = c[would + 1] - f; x = c[would + 2] - x;
            bool? on = ModOn(sw);
            string verdict = x > 0 ? "NOBUG" : on != true && w == want && f == 0 && bug ? "BROKEN" : on == true && f == want && w == 0 && right ? "FIXED" : "NOBUG";
            Dictionary<string, object> r = Util.Obj();
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + w + ", fixed " + f + ", errors " + x + "; verdict: " + verdict;
            r["would"] = w; r["fixed"] = f; r["errors"] = x;
            return r;
        }

        static string MwfFlush(LifeEventManager m, out bool bug, out bool right)
        {
            object late = MwfMemory(0u), trip = MwfMemory(0u);
            MwfAddPair("mLifeEventsBeingProcessed", MwfGet(m, "mLifeEventsBeingProcessed"), late, 1);
            MwfSet(m, "mTimeOfLastProcess", SimClock.Subtract(SimClock.CurrentTime(), TimeUnit.Minutes, 10f));
            MwfFix("MemoryWaitPass").Invoke(null, new object[] { m });
            bool page = MwfShown(late);
            MwfSet(m, "mLifeEventsBeingProcessed", MwfNew("mLifeEventsBeingProcessed"));
            MwfAddPair("mLifeEventsBeingDelayed", MwfGet(m, "mLifeEventsBeingDelayed"), trip, 1000);
            IDictionary all = (IDictionary)MwfGet(m, "mLifeEvents");
            IList list = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(sMwfE));
            list.Add(trip);
            all[0u] = list;
            MwfWriter writer = new MwfWriter();
            m.ExportContent(new ResKeyTable(), new ObjectIdTable(), writer);
            bug = !page && writer.Hidden == 1 && writer.Visible == 0;
            right = page && writer.Hidden == 0 && writer.Visible == 1;
            return "page shown 10 min after its 3 min wait " + page + ", waiting memory written for a trip as visible " + writer.Visible + ", hidden " + writer.Hidden;
        }

        static string MwfOnce(LifeEventManager m, out bool bug, out bool right)
        {
            uint id = 0u;
            foreach (DictionaryEntry kv in (IDictionary)MwfGet(null, "sLookup"))
                if ((int)kv.Value.GetType().GetField("mTimeout", kMwfAll).GetValue(kv.Value) == -1) { id = (uint)kv.Key; break; }
            if (id == 0u) throw new McpException("memoryonceback_force: no memory of the once kind");
            object e = MwfMemory(id);
            IDictionary all = (IDictionary)MwfGet(m, "mLifeEvents");
            IList list = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(sMwfE));
            list.Add(e);
            all[id] = list;
            MwfFix("MemoryWaitRefused").Invoke(null, null);
            MwfFix("MemoryWaitPass").Invoke(null, new object[] { m });
            bug = list.Count == 1; right = list.Count == 0;
            return "hidden record blocks the once memory " + bug;
        }

        // Notes the visible flag of each written memory; keeps nothing else.
        sealed class MwfWriter : IPropertyStreamWriter
        {
            public int Visible, Hidden;
            public int Count { get { return 0; } }
            public IPropertyStreamWriter CreateChild(uint key) { return this; }
            public IPropertyStreamWriter AdoptChild(uint key, IPropertyStreamWriter customWriter) { return customWriter; }
            public void CommitChild() { }
            public bool CancelChild(uint key) { return true; }
            public bool WriteBool(uint key, bool value) { if (key == kMwfVisibleKey) { if (value) Visible++; else Hidden++; } return true; }
            public bool WriteInt16(uint key, short value) { return true; }
            public bool WriteInt32(uint key, int value) { return true; }
            public bool WriteInt64(uint key, long value) { return true; }
            public bool WriteUint16(uint key, ushort value) { return true; }
            public bool WriteUint32(uint key, uint value) { return true; }
            public bool WriteUint64(uint key, ulong value) { return true; }
            public bool WriteFloat(uint key, float value) { return true; }
            public bool WriteByte(uint key, byte value) { return true; }
            public bool WriteBool(uint key, bool[] values) { return true; }
            public bool WriteInt16(uint key, short[] values) { return true; }
            public bool WriteInt32(uint key, int[] values) { return true; }
            public bool WriteInt64(uint key, long[] values) { return true; }
            public bool WriteUint16(uint key, ushort[] values) { return true; }
            public bool WriteUint32(uint key, uint[] values) { return true; }
            public bool WriteUint64(uint key, ulong[] values) { return true; }
            public bool WriteFloat(uint key, float[] values) { return true; }
            public bool WriteByte(uint key, byte[] values) { return true; }
            public bool WriteString(uint key, string value) { return true; }
            public bool WriteString(uint key, string[] value) { return true; }
        }
    }
}
