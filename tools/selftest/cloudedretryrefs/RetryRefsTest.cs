// Offline self-check of kCloudedRetryRefs: the real CloudedRetryRefs.cs + Core against stubs, with a reader that loads as EA's does.
using System;
using System.Collections.Generic;
using System.Reflection;

namespace ScriptCore
{
    public class BaseReader { public int Length { get; set; } }
    public class FastStreamReader { public BaseReader mBaseReader; }
    public class TaskStateCollection : Ts3Fixes.Obj { }
    public class ScriptProxy { public Sims3.SimIFace.ObjectGuid ObjectId; }
    public class ScriptObjectGroup : Ts3Fixes.Obj { public System.Collections.Hashtable mStackIndices = new System.Collections.Hashtable(); }
    public static class LoadSaveManager
    {
        public static int Loads, Restores, LastStack; public static bool Throws;
        static void LoadObjectStack(ScriptProxy p, int i) { if (Throws) throw new InvalidOperationException(); Loads++; LastStack = i; }
        static void RestoreObjectStack(ulong id) { Restores++; }
    }
    public class PersistReader
    {
        public int mObjectCount; public object[][] mObjectTables; public int[][] mObjectOffsetTables; public FastStreamReader mReader;
        public object this[int i] { get { return mObjectTables[i >> 8][i & 255]; } set { mObjectTables[i >> 8][i & 255] = value; } }
        public static bool TypeThrows; public object GetObjectByType(Type t) { if (TypeThrows) throw new InvalidOperationException(); foreach (object o in mObjectTables[0]) if (o != null && o.GetType() == t) return o; return null; }
    }
}
namespace Sims3.SimIFace { public interface IScriptLogic { object Proxy { get; } }
    public interface ISaveScriptObjectStack { object Proxy { get; } }
    public struct ObjectGuid { public ulong Value; } }
namespace Sims3.Gameplay.Interfaces { public interface IScriptObject { bool HasBeenDestroyed { get; } } }

namespace Ts3Fixes
{
    using ScriptCore;

    public class Obj : Sims3.SimIFace.IScriptLogic, Sims3.Gameplay.Interfaces.IScriptObject
    {
        public object Proxy { get; set; }
        public bool Gone; public bool HasBeenDestroyed { get { return Gone; } }
        public List<Obj> Refs = new List<Obj>(); public int PostLoads;
    }
    public static class Instantiator { public static bool kCloudedRetryRefs = true; }
    public class Shot : Obj, Sims3.SimIFace.ISaveScriptObjectStack { }
    public static partial class CloudedSaveGuardCore
    {
        public const int kRcShort = -30, kShortLoads = 4;
        public static bool Partial(int rc, int objects) { return (rc == -20 || rc == -99 || rc == kRcShort) && objects > 0; }
    }

    public static partial class Fixes
    {
        static FieldInfo sRsGroupF, sRsCountF, sRsReaderF, sRsBaseF;
        static int sSgSave, sSgAskNoScript;
        static readonly Dictionary<ulong, int> sSgNoScriptAsked = new Dictionary<ulong, int>(), sSgNoScriptKept = new Dictionary<ulong, int>();
        static readonly List<ulong> sSgKeepNoScript = new List<ulong>();
        static PersistReader sGroup;
        static bool sHold;
        static bool SgHold(ulong id) { return sHold || sSgNoScript.ContainsKey(id); }
        static readonly Dictionary<ulong, int> sSgPartial = new Dictionary<ulong, int>();
        static readonly Dictionary<ulong, string> sSgNoScript = new Dictionary<ulong, string>();
        static void SgNoScript(ulong id, string why) { sSgNoScript[id] = why; }
        static void ShortcutLog(string s) { }
        static void DiagLine(string s) { }

        const ulong kLot = 7;
        const int A = 1, B = 2, C = 3, T = 4, G = 5, F = 6, L = 7, N = 8;
        static int sBad;
        static void Expect(bool ok, string what) { if (!ok) { Console.WriteLine("FAIL " + what); sBad++; } }

        // records: A <-> B, C -> A (A nested in another object's list), tasks T -> A, group G of a new one-shot F and a live one L
        static readonly int[][] kRefs = { new int[0], new[] { B }, new[] { A }, new[] { A }, new[] { A }, new[] { F, L }, new int[0], new int[0] };

        static Obj Load(PersistReader r, int i)
        {
            if (r.mObjectOffsetTables[0][i] < 0) return (Obj)r[i];
            r.mObjectOffsetTables[0][i] = -1;
            Obj o = i == T ? new TaskStateCollection() : i == G ? new ScriptObjectGroup() : i == F || i == L ? new Shot() : new Obj();
            r[i] = o;
            foreach (int x in kRefs[i]) o.Refs.Add(Load(r, x));
            if (i == G) { ((ScriptObjectGroup)o).mStackIndices.Add(o.Refs[0], 3); ((ScriptObjectGroup)o).mStackIndices.Add(o.Refs[1], 4); }
            return o;
        }

        static PersistReader NewReader(int len)
        {
            PersistReader r = new PersistReader();
            r.mObjectCount = N; r.mReader = new FastStreamReader { mBaseReader = new BaseReader { Length = len } };
            r.mObjectTables = new[] { new object[256] }; r.mObjectOffsetTables = new[] { new int[256] };
            return r;
        }

        // one page-in: ReadObjects hook, EA's read, the binds of `bind`, EndLoadObjects (post-loads what is left in the table), verdict
        static Obj[] PageIn(int rc, int[] bind, Action<PersistReader> mid, int len, bool noTasks)
        {
            PersistReader r = sGroup = NewReader(len);
            LrArm(kLot);
            LrRead(r);
            for (int i = 1; i < N; i++) if (!(noTasks && i == T)) Load(r, i);
            Obj[] got = new Obj[N];
            for (int i = 1; i < N; i++) got[i] = (Obj)r[i];
            foreach (int i in bind) { LrBind((uint)i); if (r[i] != null) ((Obj)r[i]).Proxy = new ScriptProxy(); }
            if (mid != null) mid(r);
            LrEnd();
            foreach (object o in r.mObjectTables[0]) if (o != null) ((Obj)o).PostLoads++;
            LrPageInEnd(kLot, rc, 1);
            LrArm(0);
            return got;
        }

        static Obj[] First() { LrReset(); sSgNoScript.Clear(); sSgPartial.Clear(); sHold = false; LoadSaveManager.Loads = LoadSaveManager.Restores = 0; LoadSaveManager.Throws = false; Instantiator.kCloudedRetryRefs = true; return PageIn(CloudedSaveGuardCore.kRcShort, new[] { B, L }, null, 100, false); }
        static Obj[] Retry(int rc, int[] bind, Action<PersistReader> mid) { return PageIn(rc, bind, mid, 100, false); }
        static bool Freed() { return sLrKept.Count == 0 && sLrLast == null; }

        static void Guard(string what, Action<Obj[]> spoil, int len, bool noTasks)
        {
            Obj[] a = First(); spoil(a);
            Obj[] b = PageIn(0, new[] { A }, null, len, noTasks);
            Expect(sSgNoScript.ContainsKey(kLot), what + ": failed repair");
            Expect(noTasks || b[A] != a[A], what + ": nothing seeded");
            Expect(Freed(), what + ": freed");
        }

        static int Main()
        {
            sRsGroupF = typeof(Fixes).GetField("sGroup", BindingFlags.Static | BindingFlags.NonPublic);
            sRsCountF = typeof(PersistReader).GetField("mObjectCount"); sRsReaderF = typeof(PersistReader).GetField("mReader");
            sRsBaseF = typeof(FastStreamReader).GetField("mBaseReader");
            sLrTablesF = typeof(PersistReader).GetField("mObjectTables"); sLrOffsetsF = typeof(PersistReader).GetField("mObjectOffsetTables");
            sLrHooked = true;
            BindingFlags np = BindingFlags.Static | BindingFlags.NonPublic;
            sLrGroupT = typeof(ScriptObjectGroup); sLrStacksF = sLrGroupT.GetField("mStackIndices");
            sLrLoadStackM = typeof(LoadSaveManager).GetMethod("LoadObjectStack", np); sLrRestoreM = typeof(LoadSaveManager).GetMethod("RestoreObjectStack", np);

            Obj[] a = First();
            Expect(sLrKept.Count == 1 && sLrKept[kLot] != null && sLrKept[kLot].Objects == 6, "short lot keeps 6 objects, not the task states");
            Obj[] b = Retry(0, new[] { A, F }, null);
            Expect(LoadSaveManager.Loads == 1 && LoadSaveManager.Restores == 1 && LoadSaveManager.LastStack == 3, "stack restored for the newly bound one-shot only");
            Expect(b[A] == a[A] && b[B] == a[B] && b[C] == a[C], "the retry gets the first objects");
            Expect(b[A].Proxy != null && b[A].Refs[0] == a[B], "new object points to the live neighbour");
            Expect(a[B].Refs[0] == b[A], "live neighbour points to the new object");
            Expect(b[C].Refs[0] == b[A], "nested reference in a list");
            Expect(b[T] != a[T] && b[T].Refs[0] == a[A], "task states are fresh and point at the kept object");
            Expect(a[A].PostLoads == 1 && a[B].PostLoads == 1 && a[C].PostLoads == 1 && b[T].PostLoads == 1, "post-load once");
            Expect(sSgNoScript.Count == 0 && Freed(), "whole: no failure, freed");

            a = First();
            bool ignored = false, other = true;
            Retry(0, new int[0], r => { ignored = LrDisposeSeeded(B); other = LrDisposeSeeded(T); });
            Expect(ignored && !a[B].Gone && !other, "dispose of a seeded entry ignored, of an unseeded one not");
            Expect(sSgNoScript.ContainsKey(kLot) && Freed(), "dropped script: failed repair, freed");

            // EA disposes A during the first load: B keeps pointing at the dead one, so the retry must fail
            First(); LrReset(); bool mine = true;
            PageIn(CloudedSaveGuardCore.kRcShort, new[] { B }, r => { mine = LrDisposeSeeded(A); r[A] = null; }, 100, false);
            Retry(0, new[] { A }, null);
            Expect(!mine && sSgNoScript.ContainsKey(kLot) && Freed(), "disposed in the first load: EA disposes, the retry fails");

            // a travel or town-move save: never refused, the lot stays marked and the copy is queued; the next player save is refused once
            a = First(); Retry(0, new int[0], r => LrDisposeSeeded(B));
            sSgSave = 1; sSgKeepNoScript.Clear();
            Expect(sSgNoScript.ContainsKey(kLot) && !SgNoScriptRefuse(kLot, true, CloudedSaveGuardCore.kGame) && !SgNoScriptRefuse(kLot, false, CloudedSaveGuardCore.kMove), "travel and move save written");
            Expect(sSgKeepNoScript.Contains(kLot), "travel save gets the copy");
            Expect(SgNoScriptRefuse(kLot, false, CloudedSaveGuardCore.kGame), "player save refused");
            sSgSave = 2; Expect(!SgNoScriptRefuse(kLot, false, CloudedSaveGuardCore.kGame), "refused once");

            a = First(); object live = a[B].Proxy;
            Retry(0, new[] { B }, null);
            Expect(a[B].Proxy == live && sSgNoScript.ContainsKey(kLot), "a live script is not bound again");

            Guard("disposed since", x => x[B].Gone = true, 100, false);
            Guard("proxy gone since", x => x[B].Proxy = null, 100, false);
            Guard("bound since", x => x[A].Proxy = new object(), 100, false);
            Guard("another load", x => { }, 101, false);
            Guard("table missing", x => sLrKept[kLot] = null, 100, false);
            Guard("task states unreadable", x => { }, 100, true);

            First(); LoadSaveManager.Throws = true; Retry(0, new[] { A, F }, null);
            Expect(sSgNoScript.ContainsKey(kLot), "stack restore threw: failed repair");

            First(); PersistReader.TypeThrows = true; Retry(0, new[] { A }, null); PersistReader.TypeThrows = false;
            Expect(sSgNoScript.ContainsKey(kLot), "end threw on a seeded retry: failed repair");

            First(); sLrHooked = false; Retry(0, new[] { A }, null); sLrHooked = true;
            Expect(sSgNoScript.ContainsKey(kLot) && Freed(), "nothing seeded, whole: failed repair");
            First(); PageIn(0, new[] { A }, null, 100, false);
            Expect(sSgNoScript.Count == 0, "seeded retry: not failed");
            First(); sLrHooked = false; Instantiator.kCloudedRetryRefs = false; LrPageInEnd(kLot, -21, 1); sLrHooked = true;
            Expect(sSgNoScript.Count == 0 && Freed(), "switch off: whole is not a failure");

            foreach (int rc in new[] { -99, -20 })
            {
                a = First(); Retry(rc, new int[0], null);
                Expect(sLrKept.ContainsKey(kLot) && sLrKept[kLot] != null, "partial " + rc + " after a seeded retry keeps the table");
                LrReset(); LrPageInEnd(kLot, rc, 1);
                Expect(sLrKept.ContainsKey(kLot) && sLrKept[kLot] == null, "partial " + rc + " without a load: entry without table");
                Retry(0, new[] { A }, null);
                Expect(sSgNoScript.ContainsKey(kLot) && Freed(), "its retry is a failed repair " + rc);
            }
            LrReset(); LrPageInEnd(kLot, -99, 0);
            Expect(Freed(), "no objects: nothing to keep");

            First(); sLrKept[kLot] = null; sHold = false; sSgNoScript.Clear(); LrReset(); sHold = true; LrPageInEnd(kLot, -99, 1);
            Expect(Freed(), "held");
            foreach (int rc in new[] { -22, -24 }) { First(); sHold = true; LrPageInEnd(kLot, rc, 1); sHold = false; Expect(Freed(), "held frees at any rc " + rc); }
            sHold = false; a = First(); sHold = true; Retry(CloudedSaveGuardCore.kRcShort, new int[0], null);
            Expect(Freed(), "held lot: objects freed");

            a = First(); Retry(CloudedSaveGuardCore.kRcShort, new int[0], null);
            Expect(sLrKept[kLot] != null && sLrKept[kLot].Objects == 6 && a[A].PostLoads == 1, "short again: kept for the next try");
            Retry(-22, new int[0], null); Expect(sLrKept.ContainsKey(kLot), "not-yet keeps the table");
            sSgPartial[kLot] = CloudedSaveGuardCore.kShortLoads; Retry(CloudedSaveGuardCore.kRcShort, new int[0], null);
            Expect(sLrKept[kLot] != null, "given up: a save still loads it, table kept");
            First(); LrReset(); Expect(Freed(), "world quit frees");
            First(); Instantiator.kCloudedRetryRefs = false; LrArm(kLot); Expect(Freed(), "switch off frees");
            a = PageIn(CloudedSaveGuardCore.kRcShort, new[] { B }, null, 100, false); b = Retry(0, new[] { A }, null);
            Expect(b[A] != a[A] && sSgNoScript.Count == 0 && Freed(), "switch off: today's retry");

            Console.WriteLine(sBad == 0 ? "retry-refs: all checks PASS" : "retry-refs: " + sBad + " FAIL");
            return sBad == 0 ? 0 : 1;
        }
    }
}
