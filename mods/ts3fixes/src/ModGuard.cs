using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interfaces;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // docs/402 frozen-lot mod guard (rules and truth table: ModGuardCore.cs). Memory only, never saved.
    // M  kCloudedModGuardLog (default on, log only): one `recloud: frozen dirty-why` line per frozen page-out that reaches the path
    //    decision; creators come from createdetect's CdSaw (no extra stack walk). Counters 6465-6470.
    // G1 kCloudedModGuardG1 (default ON from fold 1208z): hooks ScriptCore.Objects.SetPosition / SetTransform (E2), GameObject.ParentToSlot (both
    //    terminal overloads) / UnParent() (E3), Inventory.TryToAdd(obj, testPurge) / TryToMove / RemoveInternal(5 args) for a lot
    //    object's inventory (E6), plus guard calls in CbLotHook MoveIn / MoveOut (E10) and the S6 lot type / bulldoze hooks (E11).
    // G2 kCloudedModGuardG2 (default off): the DrPlDestroyHook guard (E5) and the tombstone replay after page-in. Counters 6471-6476.
    // Sims are never E2/E3 targets (their arrival has its own hooks). A household, selected or unknown-scope actor (IsPlayerSim of the
    // current task's Sim) never gets a tombstone; nobody is refused. Off: the hooks are not patched, the call sites read one bool.
    public static partial class Fixes
    {
        const int kMg = 6465;   // 6465 dirty-why lines, 6466 why=mark/both, 6467 census changed, 6468 census equal (would-be clean),
                                // 6469 every add mod-made, 6470 adds made by a mod (ids), 6471 G1/G2 F cancels, 6472 D-flushes,
                                // 6473 tombstones placed, 6474 tombstones destroyed after page-in, 6475 end-check ids forgiven as
                                // guard-destroyed, 6476 guard hits left vanilla (own write / W / switch off)
        static readonly Dictionary<ulong, byte> sMgCreator = new Dictionary<ulong, byte>();   // id -> ModGuardCore.kWho*, M only
        static readonly Dictionary<ulong, int> sMgMoved = new Dictionary<ulong, int>();       // lot -> census-moved refusals
        static readonly Dictionary<ulong, int> sMgMark = new Dictionary<ulong, int>();        // lot -> first dirty mark counter (32-34)
        static readonly Dictionary<ulong, List<ulong>> sMgTomb = new Dictionary<ulong, List<ulong>>();   // lot -> ids to destroy after page-in
        static readonly Dictionary<ulong, bool> sMgTombIds = new Dictionary<ulong, bool>();   // this freeze's tombstones (end-check forgiveness)
        static int sMgOwn, sMgWalks, sMgLines;
        static ulong sMgDying;   // the object a tombstoned destroy is destroying now (DrPlDestroyHook), 0 = none
        const int kMgMax = 32768;

        static bool MgLogOn() { return Instantiator.kCloudedModGuardLog && Instantiator.kCloudedFrozenPageOut; }

        // ---- M ----
        static void MgCreatorNote(ObjectGuid g, string creator)
        {
            if (!MgLogOn()) return;
            if (sMgCreator.Count >= kMgMax) { TkpSeenFull(); return; }   // shortcut: cap 32768 ids a session; raise if unknown= grows in late play. docs/370 §242: counted, pruned of dead ids (cloudedtokenprune)
            sMgCreator[g.Value] = (byte)ModGuardCore.WhoCreator(creator);
        }
        static void MgMovedNote(ulong lot) { if (!MgLogOn()) return; int n; sMgMoved.TryGetValue(lot, out n); sMgMoved[lot] = n + 1; }
        static void MgMarkNote(ulong lot, int counter) { if (!sMgMark.ContainsKey(lot)) sMgMark[lot] = counter; }

        // RcOutIter, at the path decision of a frozen lot: why it is dirty. Its inputs are copied there; the census diff runs in
        // a later re-cloud step (RcStepBegin / RcStageDone), out of the commit step
        static object[] sMgPend;
        static void MgDirtyLater(ulong id, List<string> before, List<string> born)
        {
            MgDirtyFlush();
            if (!MgLogOn() || !FpoFrozen(id)) return;
            int mk, mv; sMgMark.TryGetValue(id, out mk); sMgMoved.TryGetValue(id, out mv);
            sMgPend = new object[] { id, new List<string>(before), born == null ? null : new List<string>(born), sFpoDirty.ContainsKey(id), mk, mv };
        }
        static void MgDirtyFlush()
        {
            object[] p = sMgPend;
            if (p == null) return;
            sMgPend = null;
            ulong id = (ulong)p[0]; List<string> before = (List<string>)p[1], born = (List<string>)p[2];
            try
            {
                ModGuardCore.Diff d = ModGuardCore.CensusDiff(before, born);
                foreach (ulong a in d.Added)
                {
                    byte w;
                    if (!sMgCreator.TryGetValue(a, out w)) d.AddUnknown++;
                    else if (w == ModGuardCore.kWhoMod) d.AddMod++;
                    else if (w == ModGuardCore.kWhoEa) d.AddEa++;
                    else d.AddUnknown++;
                }
                d.AddUnknown += d.Add - d.Added.Count;   // lines without an id (never today: CensusLine always has one)
                bool marked = (bool)p[3];
                int mk = (int)p[4], mv = (int)p[5];
                int[] c = PatchCounters();
                c[kMg]++;
                if (marked) c[kMg + 1]++;
                if (!d.Base || d.Add + d.Gone > 0) c[kMg + 2]++; else c[kMg + 3]++;
                if (ModGuardCore.AllMod(d)) c[kMg + 4]++;
                c[kMg + 5] += d.AddMod;
                DiagLine(ModGuardCore.DirtyWhyLine(id, marked, mk, d, mv));
            }
            catch (Exception x) { DiagLine("recloud: frozen dirty-why lot=0x" + id.ToString("X16") + " threw " + x.GetType().Name); }
        }

        // FpoBegin: a new freeze
        static void MgBegin() { sMgTombIds.Clear(); sMgWalks = 0; }
        static void MgReset() { sMgTest = 0; sMgTestOuter = false; sMgCreator.Clear(); sMgMoved.Clear(); sMgMark.Clear(); sMgTomb.Clear(); sMgTombIds.Clear(); sMgOwn = 0; sMgDying = 0; sMgWalks = 0; }

        // ---- G1 / G2 ----
        static int MgPhase(ulong lot) { return ModGuardCore.Phase(FpoFrozen(lot), FpoInF(lot), RcSlicing(lot)); }

        // the Sim whose task runs this call (null: an alarm, a script object or a one-shot task)
        static Sim MgActor()
        {
            try { IScriptProxy p = Simulator.GetProxy(Simulator.CurrentTask); return p != null ? p.Target as Sim : null; }
            catch (Exception) { return null; }
        }

        // attribution for the log only: a bounded walk of single frames, at most kWalkMax per freeze
        static string MgWho()
        {
            if (sMgWalks >= ModGuardCore.kWalkMax) return "unsampled";
            sMgWalks++;
            List<string> asms = new List<string>();
            for (int k = 3; k <= 14; k++)
            {
                System.Diagnostics.StackFrame f = new System.Diagnostics.StackFrame(k, false);
                MethodBase m = f.GetMethod();
                if (m == null) break;
                Type t = m.DeclaringType;
                asms.Add(t != null ? t.Assembly.GetName().Name : null);
            }
            return ModGuardCore.WhoName(ModGuardCore.WhoWalk(asms));
        }

        // log only, at most one per guard line: who asked for a tombstoned destroy
        static string MgCaller()
        {
            List<string> f = new List<string>();
            for (int k = 2; k <= 14; k++)
            {
                MethodBase m = new System.Diagnostics.StackFrame(k, false).GetMethod();
                if (m == null) break;
                f.Add((m.DeclaringType != null ? m.DeclaringType.FullName : "?") + "." + m.Name);
            }
            return ModGuardCore.Caller(f);
        }

        static Lot MgLotOf(IGameObject o)
        {
            GameObject g = o as GameObject;
            if (g == null || g is Sim || g.HasBeenDestroyed) return null;
            return g.LotCurrent;
        }
        static bool MgIsFrozen(Lot l) { return l != null && FpoFrozen(l.LotId); }

        // one guarded call aimed at the frozen lot: the action taken (ModGuardCore.k*); kFlush = stale instances must be re-read
        static int MgGuard(int entry, ulong lotId)
        {
            int phase = MgPhase(lotId);
            Sim actor = MgActor();
            bool player = actor != null && IsPlayerSim(actor);
            int act = ModGuardCore.Act(Instantiator.kCloudedModGuardG1, Instantiator.kCloudedModGuardG2, entry, phase, (sFpoRunning && !sMgTestOuter) || sMgOwn > 0, player);
            int[] c = PatchCounters();
            if (act == ModGuardCore.kVanilla) { c[kMg + 11]++; return act; }
            string by = player ? "hh" : MgWho();
            if (sMgLines++ < 64) DiagLine(ModGuardCore.GuardLine(act, entry, by, phase, lotId));
            string why = "guard-E" + entry;
            if (act == ModGuardCore.kCancel) { c[kMg + 6]++; FpoFCancel(lotId, why); }
            else if (act == ModGuardCore.kFlush)
            {
                c[kMg + 7]++;
                Lot lot = LotManager.GetLot(lotId);
                bool deferred = lot != null && NevDefers();   // inside a native event: the flush waits (docs/405), no sync page-in here
                RcSliceFlushLot(lot, why);
                if (lot != null && !deferred) CbFirst(lot, why);
            }
            return act;
        }

        // after a D-flush the caller's object may be the dropped instance: the paged-in one has the same id (kCloudedStableIds)
        static GameObject MgLive(GameObject g, ulong id)
        {
            if (g == null || !g.HasBeenDestroyed || id == 0) return g;
            GameObject n = RcObj(id);
            return n ?? g;
        }

        // E2: a position / transform write by id
        static void MgPlace(ulong obj, Vector3 to)
        {
            try
            {
                GameObject g = RcObj(obj);
                if (g is Sim) return;
                Lot from = g != null && !g.HasBeenDestroyed ? g.LotCurrent : null;
                Lot dest = MgIsFrozen(from) ? from : LotManager.GetLotAtPoint(to);
                if (MgIsFrozen(dest)) MgGuard(ModGuardCore.kE2, dest.LotId);
            }
            catch (Exception) { }
        }

        // E3 / E6 / E10 / E11: the lot of one of the objects, when frozen
        static ulong MgTarget(IGameObject a, IGameObject b)
        {
            Lot l = MgLotOf(a);
            if (MgIsFrozen(l)) return l.LotId;
            l = MgLotOf(b);
            return MgIsFrozen(l) ? l.LotId : 0;
        }
        static int MgObjects(int entry, IGameObject a, IGameObject b)
        {
            if (sFpoId == 0) return ModGuardCore.kVanilla;
            try
            {
                if (ModGuardCore.Dying(sMgDying, a != null ? a.ObjectId.Value : 0, b != null ? b.ObjectId.Value : 0)) return ModGuardCore.kVanilla;
                ulong lot = MgTarget(a, b);
                if (lot == 0) return ModGuardCore.kVanilla;
                // an owner's Dispose our own drop caused (e.g. a harvest plant unparenting its fruit at the next ScriptTick) is part of the drop,
                // like the E5 own-cascade (9578): no flush, else every re-cloud of a lot with such an owner cancels (gapb2-generic-decay, guard-E3)
                if (MgOwnCascade(a) || MgOwnCascade(b)) { PatchCounters()[9579]++; return ModGuardCore.kVanilla; }
                int act = MgGuard(entry, lot);
                if (act != ModGuardCore.kVanilla && sMgLines < 64)
                    DiagLine("recloud: guard obj entry=E" + entry + " a=" + (a != null ? a.GetType().Name : "-") + " b=" + (b != null ? b.GetType().Name : "-")
                        + " noted=" + (MgNoted(a) ? 1 : 0) + (MgNoted(b) ? 1 : 0) + " caller=" + MgCaller());
                return act;
            }
            catch (Exception) { return ModGuardCore.kVanilla; }
        }
        static bool MgNoted(IGameObject o) { return o != null && sFpoOwn.ContainsKey(o.ObjectId.Value); }
        static bool MgOwnCascade(IGameObject o)
        {
            List<Type> own;
            return o != null && sFpoOwn.TryGetValue(o.ObjectId.Value, out own) && ModGuardCore.OwnCascade(true, FpoDisposeOnStack(own));
        }
        static void MgLot(int entry, Lot lot)
        {
            if (sFpoId == 0 || !MgIsFrozen(lot)) return;
            try { MgGuard(entry, lot.LotId); } catch (Exception) { }
        }
        static IGameObject MgInvOwner(Inventory inv)
        {
            IGameObject o = inv != null ? inv.Owner : null;
            return o is Sim ? null : o;   // Sim inventories are not lot state
        }

        // E5 (DrPlDestroyHook, before the original): true = the caller's instance was the dropped one and its paged-in twin was destroyed
        static bool MgDestroy(GameObject g, ulong id)
        {
            if (sFpoId == 0 || id == 0 || g is Sim) return false;
            try
            {
                List<Type> own;
                if (sFpoOwn.TryGetValue(id, out own) && ModGuardCore.OwnCascade(true, FpoDisposeOnStack(own))) { PatchCounters()[9578]++; return false; }   // 9578: cascade of our own drop, vanilla destroy, no tombstone
                Lot l = MgLotOf(g);
                if (!MgIsFrozen(l)) return false;
                ulong lotId = l.LotId;
                int act = MgGuard(ModGuardCore.kE5, lotId);
                if (act == ModGuardCore.kTombstone)
                {
                    List<ulong> t;
                    if (!sMgTomb.TryGetValue(lotId, out t)) { t = new List<ulong>(); sMgTomb[lotId] = t; }
                    if (t.Count < 4096) t.Add(id);
                    sMgTombIds[id] = true;
                    PatchCounters()[kMg + 8]++;
                    if (sMgLines <= 64) DiagLine(ModGuardCore.TargetLine(lotId, id, g.GetType().Name, MgCaller()));
                    return false;   // vanilla destroy now; the stored copy goes after the page-in
                }
                if (act != ModGuardCore.kFlush || !g.HasBeenDestroyed) return false;
                GameObject live = MgLive(g, id);
                if (live == g) return false;
                live.Destroy();   // through this hook again: the lot is live now
                return true;
            }
            catch (Exception) { return false; }
        }

        // CbFinish and, for a re-cloud, FpoKillAfterPageIn (CbFinish is not reached there): the tombstoned ids of this lot are destroyed again
        static void MgTombPageIn(ulong lotId)
        {
            List<ulong> t;
            if (sMgTomb.Count == 0 || !sMgTomb.TryGetValue(lotId, out t)) return;
            sMgTomb.Remove(lotId);
            sFpoKilled.AddRange(t);   // AcApply expects no alarm back for them
            int n = 0;
            foreach (ulong id in t)
            {
                try { GameObject g = RcObj(id); if (g != null && !g.HasBeenDestroyed) { g.Destroy(); n++; } }
                catch (Exception x) { DiagLine("recloud: guard tombstone " + id.ToString("X16") + " Destroy threw " + x.GetType().Name); }
            }
            PatchCounters()[kMg + 9] += n;
            DiagLine(ModGuardCore.TombLine(lotId, t.Count, n));
        }

        // FpoForgive: a game destroy of a tombstoned id is the guard's, not a FAIL
        static bool MgForgive(ulong id)
        {
            if (sMgTombIds.Count == 0 || !sMgTombIds.ContainsKey(id)) return false;
            PatchCounters()[kMg + 10]++;
            return true;
        }

        // harness op recloud-guard:<move|destroy>:<F|D>[:<lot>|*] (test code only): re-clouds the lot like recloud:<lot> and, between two
        // F steps (F) or before the first drop slice (D), moves one plain lot object by 1 cm (GameObject.SetPosition -> E2) or destroys it (E5),
        // as an outside writer would. It picks an object, never a Sim; it changes no Sim and exempts none. Needs G1 (move) / G2 (destroy) to act.
        static int sMgTest; static bool sMgTestF, sMgTestOuter;
        static string MgTestOp(string arg)
        {
            string[] p = arg.Split(':');
            int k = p[0] == "move" ? 1 : p[0] == "destroy" ? 2 : 0;
            if (k == 0 || p.Length < 2 || (p[1] != "F" && p[1] != "D")) return "recloud: REFUSED guard test (move|destroy):(F|D)[:lot]";
            if (!FpoOn()) return "recloud: REFUSED guard test needs kCloudedFrozenPageOut and kCloudedRecloud";
            string r = RcHarnessOp("recloud:" + (p.Length > 2 && p[2].Length > 0 ? p[2] : "*"));
            if (r != null && r.StartsWith("recloud: begun")) { sMgTest = k; sMgTestF = p[1] == "F"; }
            return r;
        }
        static void MgTestRun(bool inF)
        {
            if (sMgTest == 0 || inF != sMgTestF) return;
            int k = sMgTest; sMgTest = 0;
            ulong id = inF ? sFpoItId : sRcSlice != null ? sRcSlice.Id : 0;
            GameObject g = null;
            int n = id == 0 ? 0 : CloudedIc.LotCount(Lo(id), Hi(id));
            for (int i = 0; i < n && g == null; i++)
            {
                GameObject o = RcObj(CloudedIc.LotObject(Lo(id), Hi(id), i));
                if (o != null && !(o is Sim) && !o.HasBeenDestroyed && o.Parent == null && !o.InUse && o.LotCurrent != null && o.LotCurrent.LotId == id) g = o;
            }
            if (g == null) { DiagLine("recloud: guard-test REFUSED no plain object lot=0x" + id.ToString("X16")); return; }
            sMgTestOuter = true;
            try { if (k == 1) g.SetPosition(g.Position + new Vector3(0.01f, 0f, 0f)); else g.Destroy(); }
            catch (Exception x) { DiagLine("recloud: guard-test threw " + x.GetType().Name); }
            finally { sMgTestOuter = false; }
            DiagLine("recloud: guard-test kind=" + (k == 1 ? "move" : "destroy") + " phase=" + (inF ? "F" : "D") + " lot=0x" + id.ToString("X16") + " obj=" + g.GetType().Name);
        }

        static void ApplyModGuard()
        {
            if (!Instantiator.kCloudedModGuardG1) return;
            TunedLog("cloudedmodguard", Patch(typeof(ScriptCore.Objects), "SetPosition", new Type[] { typeof(ObjectGuid), typeof(Vector3) }, typeof(MgObjHook), "PosHook", "PosOrig"), "Objects.SetPosition");
            TunedLog("cloudedmodguard", Patch(typeof(ScriptCore.Objects), "SetTransform", new Type[] { typeof(ObjectGuid), typeof(Matrix44) }, typeof(MgObjHook), "XfHook", "XfOrig"), "Objects.SetTransform");
            Type tr = typeof(TransformParentingReturnCode).MakeByRefType();
            TunedLog("cloudedmodguard", Patch(typeof(GameObject), "ParentToSlot", new Type[] { typeof(IGameObject), typeof(uint), tr }, typeof(MgSlotHook), "SlotHook", "SlotOrig"), "ParentToSlot(ref)");
            TunedLog("cloudedmodguard", Patch(typeof(GameObject), "ParentToSlot", new Type[] { typeof(IGameObject), typeof(uint), typeof(float), typeof(bool) }, typeof(MgSlotHook), "SlotAHook", "SlotAOrig"), "ParentToSlot(angle)");
            TunedLog("cloudedmodguard", Patch(typeof(GameObject), "UnParent", Type.EmptyTypes, typeof(MgSlotHook), "UnHook", "UnOrig"), "UnParent");
            TunedLog("cloudedmodguard", Patch(typeof(Inventory), "TryToAdd", new Type[] { typeof(IGameObject), typeof(bool) }, typeof(MgInvHook), "AddHook", "AddOrig"), "Inventory.TryToAdd");
            TunedLog("cloudedmodguard", Patch(typeof(Inventory), "TryToMove", new Type[] { typeof(IGameObject) }, typeof(MgInvHook), "MoveHook", "MoveOrig"), "Inventory.TryToMove");
            TunedLog("cloudedmodguard", Patch(typeof(Inventory), "RemoveInternal", new Type[] { typeof(IGameObject), typeof(bool), typeof(bool), typeof(InventoryStack), typeof(bool) }, typeof(MgInvHook), "RemHook", "RemOrig"), "Inventory.RemoveInternal");
        }

        public class MgObjHook
        {
            public void PosHook(ObjectGuid id, Vector3 p) { if (sFpoId != 0) MgPlace(id.Value, p); PosOrig(id, p); }
            public void PosOrig(ObjectGuid id, Vector3 p) { } // receives ScriptCore.Objects.SetPosition's original body
            public void XfHook(ObjectGuid id, Matrix44 m) { if (sFpoId != 0) MgPlace(id.Value, new Vector3(m.pos.x, m.pos.y, m.pos.z)); XfOrig(id, m); }
            public void XfOrig(ObjectGuid id, Matrix44 m) { } // receives ScriptCore.Objects.SetTransform's original body
        }

        public class MgSlotHook : GameObject
        {
            public bool SlotHook(IGameObject objectWithSlot, uint slotName, ref TransformParentingReturnCode returnCode)
            {
                if (sFpoId != 0)
                {
                    ulong me = ObjectId.Value, par = objectWithSlot != null ? objectWithSlot.ObjectId.Value : 0;
                    if (MgObjects(ModGuardCore.kE3, this, objectWithSlot) == ModGuardCore.kFlush && HasBeenDestroyed)
                    {
                        GameObject live = MgLive(this, me), p = MgLive(objectWithSlot as GameObject, par);
                        if (live != null && live != (GameObject)this) return live.ParentToSlot(p ?? objectWithSlot, slotName, ref returnCode);
                    }
                }
                return SlotOrig(objectWithSlot, slotName, ref returnCode);
            }
            public bool SlotOrig(IGameObject objectWithSlot, uint slotName, ref TransformParentingReturnCode returnCode) { return false; } // GameObject.ParentToSlot(IGameObject, uint, ref ..)
            public bool SlotAHook(IGameObject objectWithSlot, uint slotName, float angleInRadians, bool bForceBindPose)
            {
                if (sFpoId != 0)
                {
                    ulong me = ObjectId.Value, par = objectWithSlot != null ? objectWithSlot.ObjectId.Value : 0;
                    if (MgObjects(ModGuardCore.kE3, this, objectWithSlot) == ModGuardCore.kFlush && HasBeenDestroyed)
                    {
                        GameObject live = MgLive(this, me), p = MgLive(objectWithSlot as GameObject, par);
                        if (live != null && live != (GameObject)this) return live.ParentToSlot(p ?? objectWithSlot, slotName, angleInRadians, bForceBindPose);
                    }
                }
                return SlotAOrig(objectWithSlot, slotName, angleInRadians, bForceBindPose);
            }
            public bool SlotAOrig(IGameObject objectWithSlot, uint slotName, float angleInRadians, bool bForceBindPose) { return false; } // GameObject.ParentToSlot(IGameObject, uint, float, bool)
            public bool UnHook()
            {
                if (sFpoId != 0)
                {
                    ulong me = ObjectId.Value;
                    if (MgObjects(ModGuardCore.kE3, this, Parent) == ModGuardCore.kFlush && HasBeenDestroyed)
                    {
                        GameObject live = MgLive(this, me);
                        if (live != null && live != (GameObject)this) return live.UnParent();
                    }
                }
                return UnOrig();
            }
            public bool UnOrig() { return false; } // GameObject.UnParent()
        }

        public class MgInvHook
        {
            // a lot object's inventory: the owner and the item; after a D-flush the owner's paged-in inventory takes the call
            Inventory MgInvLive(IGameObject item, out IGameObject liveItem)
            {
                liveItem = item;
                IGameObject owner = MgInvOwner((Inventory)(object)this);
                ulong oid = owner != null ? owner.ObjectId.Value : 0, iid = item != null ? item.ObjectId.Value : 0;
                if (MgObjects(ModGuardCore.kE6, owner, item) != ModGuardCore.kFlush) return null;
                GameObject lo = MgLive(owner as GameObject, oid), li = MgLive(item as GameObject, iid);
                if (li != null) liveItem = li;
                if (lo == null || lo == (object)owner || lo.Inventory == null) return null;
                return lo.Inventory;
            }
            public bool AddHook(IGameObject obj, bool testPurge)
            {
                if (sFpoId != 0 && MgInvOwner((Inventory)(object)this) != null)
                {
                    IGameObject li; Inventory inv = MgInvLive(obj, out li);
                    if (inv != null) return testPurge ? inv.TryToAdd(li) : inv.TryToAddTemporary(li);
                }
                return AddOrig(obj, testPurge);
            }
            public bool AddOrig(IGameObject obj, bool testPurge) { return false; } // Inventory.TryToAdd(IGameObject, bool) (private)
            public bool MoveHook(IGameObject obj)
            {
                if (sFpoId != 0 && MgInvOwner((Inventory)(object)this) != null)
                {
                    IGameObject li; Inventory inv = MgInvLive(obj, out li);
                    if (inv != null) return inv.TryToMove(li);
                }
                return MoveOrig(obj);
            }
            public bool MoveOrig(IGameObject obj) { return false; } // Inventory.TryToMove(IGameObject)
            public bool RemHook(IGameObject obj, bool fromDispose, bool checkInUse, InventoryStack stack, bool addToScene)
            {
                if (sFpoId != 0 && !fromDispose && MgInvOwner((Inventory)(object)this) != null)   // a dispose is the destroy (E5)
                {
                    IGameObject li; Inventory inv = MgInvLive(obj, out li);
                    if (inv != null) { if (checkInUse) return inv.TryToRemove(li, addToScene); inv.RemoveByForce(li); return true; }
                }
                IGameObject from = ((Inventory)(object)this).Owner;
                bool ok = RemOrig(obj, fromDispose, checkInUse, stack, addToScene);
                if (ok && !fromDispose) HmTaken(from, obj);   // docs/2016
                return ok;
            }
            public bool RemOrig(IGameObject obj, bool fromDispose, bool checkInUse, InventoryStack stack, bool addToScene) { return false; } // Inventory.RemoveInternal (5 args, private)
        }
    }
}
