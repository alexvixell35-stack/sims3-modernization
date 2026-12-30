// Model world for the ensure gate (docs/370 sec. 233). CbStarted and the gate block (CbEnsureState .. CbEnsureLate) are the real
// source of mods/ts3fixes/src/CloudedBorn.cs, cut out by run.ts; the script host, the lot query, EA's EnsureLotObjects and the
// frame around them are modelled. EA's step is modelled as EA wrote it: it counts with the lot query and makes what it cannot see.
using System;
using System.Collections.Generic;
using Sims3.SimIFace;

namespace Sims3.SimIFace
{
    public struct ResourceKey { public uint TypeId; }
    public static class Simulator
    {
        public static object GetProxy(Ts3Fixes.ObjectGuid g) { Ts3Fixes.Fixes.O o = Ts3Fixes.Fixes.Find(g.Value); return o != null && o.Script == 1 ? o : null; }
        public static object GetProxyPreInit(Ts3Fixes.ObjectGuid g) { Ts3Fixes.Fixes.O o = Ts3Fixes.Fixes.Find(g.Value); return o != null && o.Script == 2 ? o : null; }
    }
    public static class World
    {
        public static ResourceKey ObjectGetProductKey(Ts3Fixes.ObjectGuid g) { Ts3Fixes.Fixes.O o = Ts3Fixes.Fixes.Find(g.Value); if (o.KeyThrows) throw new InvalidOperationException(); return new ResourceKey { TypeId = o.Fx ? Ts3Fixes.CloudedCore.kFxType : 0x319E4F1Du }; }
    }
}

namespace Ts3Fixes
{
    public struct ObjectGuid { public ulong Value; public ObjectGuid(ulong v) { Value = v; } }
    public class GameObject { public ObjectGuid ObjectId; }
    public class Lot
    {
        public ulong Id; public int Refreshed;
        public T[] GetObjects<T>() { List<GameObject> l = new List<GameObject>(); foreach (Fixes.O o in Fixes.W[Id].List) if (o.Script == 1) l.Add(new GameObject { ObjectId = new ObjectGuid(o.Id) }); return l.ToArray() as T[]; }
        // EA's step: a class the lot query does not show is made (start-up queued, as every new object's)
        public void EnsureLotObjects()
        {
            Fixes.L m = Fixes.W[Id]; m.Ensures++;
            if (m.EnsureThrows) throw new InvalidOperationException();
            foreach (string c in new[] { "Mailbox", "TrashcanOutside" })
                if (!m.List.Exists(o => o.Script == 1 && o.Class == c)) m.List.Add(new Fixes.O { Id = Fixes.NextId++, Class = c, Script = 2 });
        }
        public void UpdateCachedValues(bool b) { Fixes.W[Id].Refreshed++; }
        public void MakeLotMetricsDirty() { }
        public void RefreshObjectCaches() { }
    }
    static class LotManager { public static Lot GetLot(ulong id) { return Fixes.W.ContainsKey(id) && !Fixes.W[id].Gone ? new Lot { Id = id } : null; } }

    public static partial class Fixes
    {
        // Script: 1 started (the lot query lists it), 2 start-up queued, 0 none (an effect, or a saved object whose script never bound)
        public class O { public ulong Id; public string Class; public int Script; public bool Fx, Transient, KeyThrows; }
        public class L { public List<O> List = new List<O>(); public int Ensures, Refreshed; public bool Gone, EnsureThrows; public int Count(string c) { return List.FindAll(o => o.Class == c).Count; } }
        public static readonly Dictionary<ulong, L> W = new Dictionary<ulong, L>();
        public static ulong NextId = 1000;
        static void ShortcutLog(string s) { Log.Add(s); }
        static uint Lo(ulong id) { return (uint)id; }
        static uint Hi(ulong id) { return (uint)(id >> 32); }
        // the row's ext word as native holds it (op 6 stages it, PagedExt writes it, Expect 5 reads it)
        static class CloudedIc
        {
            public static uint Ext; public static int Writes; public static bool Throws;
            public static int DeferStage(int op, uint lo, uint hi, uint a, uint b, uint c) { if (op == 6) { Ext = a; Writes++; } return 1; }
            public static uint Expect(uint lo, uint hi, int what) { return Ext; }
            public static int PagedExt(uint lo, uint hi, uint ext) { if (Throws) throw new InvalidOperationException(); Ext = ext; Writes++; return 1; }
        }
        static readonly List<string> Log = new List<string>();
        static bool Paused;

        public static O Find(ulong id) { foreach (L l in W.Values) foreach (O o in l.List) if (o.Id == id) return o; return null; }
        static ulong[] CbLotIds(ulong id, out int n) { List<ulong> l = new List<ulong>(); foreach (O o in W[id].List) l.Add(o.Id); n = l.Count; return l.ToArray(); }
        static bool CbTransientNative(ulong id) { return Find(id).Transient; }
        static void DiagLine(string s) { Log.Add(s); }
        static void SgCeilingLate(ulong id) { }   // the save guard: tools/selftest/saveguard

        // one frame: the script tick starts every queued start-up unless the model says the tick does not come; our step runs either way
        static void Frame(bool tick) { if (tick) foreach (L l in W.Values) foreach (O o in l.List) if (o.Script == 2) o.Script = 1; CbEnsureLate("step", false); }

        static int Fails;
        static void Ok(bool c, string what) { if (!c) { Fails++; Console.WriteLine("FAIL: " + what); } }
        static L Mk(ulong id, int script, params string[] cls) { L l = new L(); foreach (string c in cls) l.List.Add(new O { Id = NextId++, Class = c, Script = script }); W[id] = l; return l; }
        static void Reset() { W.Clear(); sCbMarkGate.Clear(); CloudedIc.Ext = 0; CloudedIc.Writes = 0; CloudedIc.Throws = false; sCbEnsureBase.Clear(); sCbEnsureList.Clear(); sCbEnsureHeld.Clear(); sCbEnsureTick = 0; Log.Clear(); }
        static bool Pair(L l) { return l.Count("Mailbox") == 1 && l.Count("TrashcanOutside") == 1; }

        static int Main()
        {
            string via;
            // pure states
            Ok(CloudedCore.EnsureState(2, 2, 0, -1) == CloudedCore.kEnsureReady, "all started: ready");
            Ok(CloudedCore.EnsureState(0, 2, 0, -1) == CloudedCore.kEnsurePending, "start-ups queued: pending");
            Ok(CloudedCore.EnsureState(0, 0, 2, -1) == CloudedCore.kEnsureUnbound, "script-less objects, no mark: unbound");
            Ok(CloudedCore.EnsureState(3, 3, 1, 1) == CloudedCore.kEnsureReady, "as many script-less objects as the mark: ready");
            Ok(CloudedCore.EnsureState(3, 3, 2, 1) == CloudedCore.kEnsureUnbound, "one more than the mark: unbound");
            Ok(CloudedCore.EnsureState(1, 2, 2, -1) == CloudedCore.kEnsurePending, "pending is told first");

            // 1. the failure (sv-int1212e-matrix): the check ends at its ceiling with the world file's pair not started
            Reset(); L a = Mk(1, 2, "Mailbox", "TrashcanOutside");
            Ok(!CbEnsure(new Lot { Id = 1 }, 1, "check") && a.Ensures == 0 && a.List.Count == 2, "ceiling with queued start-ups: EA's step does not run, no second pair");
            Ok(CbEnsureHeld(1) && Log.Exists(s => s.StartsWith("cloudedborn: ensure-held lot=0x0000000000000001 at=check state=pending noscript=0")), "the lot is held and named");
            // 3. paused game, no simulate tick: asked again and again, still nothing made, one line
            for (int i = 0; i < 5 * CloudedCore.kEnsureLateEvery; i++) Frame(false);
            Ok(a.Ensures == 0 && a.List.Count == 2 && CbEnsureHeld(1) && Log.Count == 1, "no ticks: held, nothing made, logged once");
            // save path while not ready: written as it is
            CbEnsureLate("save", true);
            Ok(a.Ensures == 0 && a.List.Count == 2 && CbEnsureHeld(1), "save while not ready: no pair made for the write");
            // the tick comes: judged later, EA's step runs and finds the lot's own pair
            Frame(true); for (int i = 0; i < CloudedCore.kEnsureLateEvery; i++) Frame(true);
            Ok(a.Ensures == 1 && Pair(a) && a.List.Count == 2 && !CbEnsureHeld(1) && a.Refreshed == 1, "after start-up: EA's step ran once, still one pair, caches refreshed");
            Ok(Log.Exists(s => s.StartsWith("cloudedborn: ensure-late lot=0x0000000000000001 at=step was=pending")), "the late step is logged");

            // a save right after start-up finishes the held lot without waiting for the step counter
            Reset(); a = Mk(1, 2, "Mailbox", "TrashcanOutside"); CbEnsure(new Lot { Id = 1 }, 1, "check");
            foreach (O o in a.List) o.Script = 1;
            CbEnsureLate("save", true);
            Ok(a.Ensures == 1 && a.List.Count == 2 && !CbEnsureHeld(1), "save path: a lot ready by now is finished before the write");

            // 1b. unbound (docs/370 sec. 189 signature): saved pair with no script at all
            Reset(); a = Mk(1, 0, "Mailbox", "TrashcanOutside");
            Ok(!CbEnsure(new Lot { Id = 1 }, 1, "check") && a.Ensures == 0 && a.List.Count == 2, "saved pair without scripts: no twins");
            Ok(Log.Exists(s => s.Contains("state=unbound noscript=2")), "unbound is named with its count");
            // 2. retry path: asked again any number of times, never a second copy
            for (int i = 0; i < 3; i++) CbEnsure(new Lot { Id = 1 }, 1, "retry");
            CbEnsureLate("save", true);
            Ok(a.Ensures == 0 && a.List.Count == 2 && CbEnsureHeld(1) && Log.Count == 1, "retries and a save: still two objects, one line");

            // 4. a lot that truly lacks its pair gets one, at once, as vanilla
            Reset(); a = Mk(1, 1, "Bed");
            Ok(CbEnsure(new Lot { Id = 1 }, 1, "check") && a.Ensures == 1 && Pair(a) && !CbEnsureHeld(1) && Log.Count == 0, "missing pair on a started lot: made, no hold, no line");
            // only the trash can is missing
            Reset(); a = Mk(1, 1, "Mailbox");
            Ok(CbEnsure(new Lot { Id = 1 }, 1, "check") && Pair(a) && a.List.Count == 2, "one of the two missing: only that one is made");
            // an empty lot is ready
            Reset(); a = Mk(1, 1);
            Ok(CbEnsure(new Lot { Id = 1 }, 1, "check") && Pair(a), "empty lot: pair made");

            // effects and recorded transients are no reason to hold; the mark's own script-less objects neither
            Reset(); a = Mk(1, 1, "Mailbox", "TrashcanOutside"); a.List.Add(new O { Id = NextId++, Class = "fx", Fx = true }); a.List.Add(new O { Id = NextId++, Class = "spirit", Transient = true });
            Ok(CbEnsure(new Lot { Id = 1 }, 1, "check") && a.Ensures == 1, "an effect and a transient do not hold the lot");
            Reset(); a = Mk(1, 1, "Mailbox", "TrashcanOutside"); a.List.Add(new O { Id = NextId++, Class = "plain" });
            sCbMarkGate[1] = 1;
            Ok(CbEnsure(new Lot { Id = 1 }, 1, "check"), "a script-less object the mark also had: ready");
            sCbMarkGate.Clear(); a.Ensures = 0;
            Ok(!CbEnsure(new Lot { Id = 1 }, 1, "check") && a.Ensures == 0, "the same object with no mark in this session: held (unknown counts as not ready)");
            Ok(Log.Exists(s => s.Contains("state=unbound noscript=1 base=-1 via=none")), "a hold with no base says so");

            // docs/handoff/ensure-unbound-1214 (AW27, sv-mbx-guid 0x6C11001ADE9027C0 noscript=5): an inhabited NPC home has no born mark and
            // leaves by the live re-cloud; its world-file objects without a script page out and come back without one
            Reset(); a = Mk(1, 1, "Mailbox", "TrashcanOutside", "Car");
            for (int i = 0; i < 5; i++) a.List.Add(new O { Id = NextId++, Class = "plain" });
            O fx = new O { Id = NextId++, Class = "fx", Fx = true }, sp = new O { Id = NextId++, Class = "spirit", Transient = true }; a.List.Add(fx); a.List.Add(sp);
            List<ulong> outIds = new List<ulong>(); foreach (O o in a.List) outIds.Add(o.Id);
            Ok(CbEnsureCount(outIds) == 5 && CbEnsureCount(null) == 0, "page-out count: the gate's rule (no scripted object, effect or transient)");
            sCbEnsureBase[1] = CbEnsureCount(outIds);
            Ok(CbEnsure(new Lot { Id = 1 }, 1, "check") && a.Ensures == 1 && Pair(a) && Log.Count == 0, "re-cloud row back with the script-less objects it left with: ready, no line");
            // the same lot with one script-less object more than it left with (a saved script that did not bind) is still held
            Reset(); a = Mk(1, 1, "Mailbox", "TrashcanOutside"); a.List.Add(new O { Id = NextId++, Class = "plain" }); a.List.Add(new O { Id = NextId++, Class = "plain" });
            sCbEnsureBase[1] = 1;
            Ok(!CbEnsure(new Lot { Id = 1 }, 1, "check") && a.Ensures == 0, "one more than its page-out: held");
            Ok(Log.Exists(s => s.Contains("state=unbound noscript=2 base=1 via=recloud")), "the hold names the re-cloud base");
            // the re-cloud base is newer than the mark and wins either way
            Reset(); a = Mk(1, 1, "Mailbox", "TrashcanOutside"); a.List.Add(new O { Id = NextId++, Class = "plain" }); a.List.Add(new O { Id = NextId++, Class = "plain" });
            sCbMarkGate[1] = 0; sCbEnsureBase[1] = 2;
            Ok(CbEnsure(new Lot { Id = 1 }, 1, "check"), "mark 0, re-cloud page-out 2, back with 2: ready");
            Reset(); a = Mk(1, 1, "Mailbox", "TrashcanOutside"); a.List.Add(new O { Id = NextId++, Class = "plain" }); a.List.Add(new O { Id = NextId++, Class = "plain" });
            sCbMarkGate[1] = 2; sCbEnsureBase[1] = 1;
            Ok(!CbEnsure(new Lot { Id = 1 }, 1, "check"), "mark 2, re-cloud page-out 1, back with 2: held");
            // a page-in that is pending stays pending whatever the base
            Reset(); a = Mk(1, 2, "Mailbox", "TrashcanOutside"); sCbEnsureBase[1] = 9;
            Ok(!CbEnsure(new Lot { Id = 1 }, 1, "check") && Log.Exists(s => s.Contains("state=pending")), "queued start-ups: pending, the base does not help");

            // born-lists-restart-1230: after a restart (no mark, no re-cloud base) the count stored in the lot's row decides
            Func<int, L> back = n => { Reset(); L l = Mk(1, 1, "Mailbox", "TrashcanOutside"); for (int i = 0; i < n; i++) l.List.Add(new O { Id = NextId++, Class = "plain" }); return l; };
            a = back(5); CbEnsureFromRow(1, CloudedCore.EnsurePack(0x80000100u, 5));
            Ok(CbEnsure(new Lot { Id = 1 }, 1, "check") && a.Ensures == 1 && Log.Count == 0, "restart with a stored count: ready");
            a = back(6); CbEnsureFromRow(1, CloudedCore.EnsurePack(0, 5));
            Ok(!CbEnsure(new Lot { Id = 1 }, 1, "check") && Log.Exists(s => s.Contains("noscript=6 base=5 via=list")), "one object lost its script: held");
            a = back(1); CbEnsureFromRow(1, 0u);
            Ok(!CbEnsure(new Lot { Id = 1 }, 1, "check") && Log.Exists(s => s.Contains("via=none")), "a row of an older build: unknown, held");
            a = back(254); CbEnsureFromRow(1, CloudedCore.EnsurePack(0, 254));
            Ok(!CbEnsure(new Lot { Id = 1 }, 1, "check") && CloudedCore.EnsurePack(0, 254) == 0 && CloudedCore.EnsureRead(CloudedCore.EnsurePack(0, 253)) == 253, "over 253: unknown; 253 stored");
            uint cwt = 0x10u | 32768u << 8;
            a = back(1); CbEnsureFromRow(1, CloudedCore.EnsurePack(cwt, 5));
            Ok(CloudedCore.EnsurePack(cwt, 5) == cwt && CloudedCore.EnsureRead(cwt) == -1 && !CbEnsure(new Lot { Id = 1 }, 1, "check"), "a kRowCwt row keeps its cost and reads unknown");
            Ok(CloudedCore.EnsureRead(~0u) == -1 && CloudedCore.EnsureRead(CloudedCore.EnsurePack(CloudedCore.EnsurePack(0, 9), 2)) == 2, "no row: unknown; a newer count replaces the old");
            // a lot deferred at a save load: the staged row gets the count of the loaded lot (clouded-test.h covers stage, file, admit)
            a = back(5); CslStageEnsure(1); CbEnsureFromRow(1, CloudedIc.Ext);
            Ok(CloudedIc.Writes == 1 && CloudedCore.EnsureRead(CloudedIc.Ext) == 5 && CbEnsure(new Lot { Id = 1 }, 1, "check") && a.Ensures == 1 && Log.Count == 0, "a deferred row's count from the loaded lot: ready");
            a = back(5); sCbEnsureHeld[1] = CloudedCore.kEnsureUnbound; CslStageEnsure(1); CbEnsureFromRow(1, CloudedIc.Ext);
            Ok(CloudedIc.Writes == 0 && CbEnsureBase(1, out via) == -1, "a held lot stays unknown in its deferred row");
            // staged while the check still waits (a save that did not settle): 5 script-less and 1 lost script must not become the base
            a = back(6); sCbChecks.Add(new CbCheck { Id = 1 }); CslStageEnsure(1);
            Ok(CloudedIc.Writes == 0, "a pending check with no base: the deferred row stays unknown");
            a = back(6); sCbChecks.Add(new CbCheck { Id = 1 }); CbEnsureFromRow(1, CloudedCore.EnsurePack(0, 5)); CslStageEnsure(1);
            Ok(CloudedIc.Writes == 1 && CloudedCore.EnsureRead(CloudedIc.Ext) == 5, "a pending check: the deferred row keeps the base it judges against");
            sCbChecks.Clear();
            // a re-cloud page-out whose PagedExt throws: the caller goes on to the drop, so no row stays beside a loaded lot
            a = back(5); CloudedIc.Throws = true; bool threw = false;
            try { CbEnsureStore(1, 5); } catch (Exception) { threw = true; }
            Ok(!threw && CbEnsureBase(1, out via) == 5 && via == "recloud" && Log.Count == 1, "PagedExt throws: logged, not rethrown, this session keeps the count");
            a = back(5); CbEnsureStore(1, 5); sCbEnsureBase.Clear(); CbEnsureFromRow(1, CloudedIc.Ext);
            Ok(CbEnsureBase(1, out via) == 5 && via == "list", "re-cloud page-out: the row keeps the count");
            a = back(1); CbEnsureFromRow(1, CloudedCore.EnsurePack(0, 5)); CbEnsureFromRow(1, 0u);
            Ok(!CbEnsure(new Lot { Id = 1 }, 1, "check"), "a later unknown row drops the earlier count");

            // an object whose key cannot be read counts as script-less
            Reset(); a = Mk(1, 1, "Mailbox", "TrashcanOutside"); a.List.Add(new O { Id = NextId++, Class = "odd", Fx = true, KeyThrows = true });
            Ok(!CbEnsure(new Lot { Id = 1 }, 1, "check") && a.Ensures == 0, "unreadable key: held");

            // pending turns unbound: logged again, once
            Reset(); a = Mk(1, 2, "Mailbox", "TrashcanOutside"); CbEnsure(new Lot { Id = 1 }, 1, "check");
            foreach (O o in a.List) o.Script = 0;
            CbEnsureLate("save", true); CbEnsureLate("save", true);
            Ok(Log.Count == 2 && Log[1].Contains("state=unbound"), "a state change is logged once");

            // a held lot that left the world is forgotten; EA's step throwing leaves the hold and the other lots alone
            Reset(); a = Mk(1, 2, "Mailbox"); L b = Mk(2, 2, "Mailbox", "TrashcanOutside");
            CbEnsure(new Lot { Id = 1 }, 1, "check"); CbEnsure(new Lot { Id = 2 }, 2, "check");
            a.Gone = true; foreach (O o in b.List) o.Script = 1;
            CbEnsureLate("save", true);
            Ok(!CbEnsureHeld(1) && !CbEnsureHeld(2) && b.Ensures == 1, "gone lot dropped, the other finished");
            Reset(); a = Mk(1, 2, "Mailbox"); b = Mk(2, 2, "Mailbox", "TrashcanOutside");
            CbEnsure(new Lot { Id = 1 }, 1, "check"); CbEnsure(new Lot { Id = 2 }, 2, "check");
            foreach (O o in a.List) o.Script = 1; foreach (O o in b.List) o.Script = 1; a.EnsureThrows = true;
            CbEnsureLate("save", true);
            Ok(CbEnsureHeld(1) && Log.Exists(s => s.Contains("ensure-late lot=0x0000000000000001 threw")) && b.Ensures + a.Ensures == 2 && !CbEnsureHeld(2), "a throw is logged and does not stop the other lots");

            // the step counter: not every frame
            Reset(); a = Mk(1, 2, "Mailbox", "TrashcanOutside"); CbEnsure(new Lot { Id = 1 }, 1, "check");
            foreach (O o in a.List) o.Script = 1;
            for (int i = 0; i < CloudedCore.kEnsureLateEvery - 1; i++) CbEnsureLate("step", false);
            Ok(a.Ensures == 0, "between two looks nothing is asked");
            CbEnsureLate("step", false);
            Ok(a.Ensures == 1, "the look comes at the step count");

            if (Fails == 0) Console.WriteLine("bornensure: all checks passed");
            return Fails == 0 ? 0 : 1;
        }
    }
}
