using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // docs/399 S1 (Rodney 12-09 22:40 PHT, every recommended option): the lot of a re-cloud page-out is FROZEN from the start of the
    // op (before the census) to the end of the sliced drop.
    //   Switch kCloudedFrozenPageOut (default off, needs kCloudedRecloud; off = today's path, byte for byte).
    //   - Alarm hold: the lot's AlarmManager is not simulated (Hook A, FhAlarmHook.SimHook, before the farhold switch gate; the
    //     household exemption FarLotExempt is re-read on every call). Nothing is removed. At the end (cancel or drop done) each timer
    //     of the manager moves by the frozen time (UpdateAlarmTime), so the time left equals the one at the freeze. The carried
    //     alarms count from the freeze clock (RcLot.OutT = freeze ticks, docs/399 sec. 4 tFreeze).
    //   - New interactions: an NPC insert / run on an object of the frozen lot is refused (VnQueue.InsertHook / VnInst.RunHook, as a
    //     Loading lot's, docs/384 sec. 2.3); a household, selected or unknown-scope Sim keeps the vanilla insert: the drop flushes first
    //     (today's sec. 114 rule) and the lot waits. IsPlayerSim is the exemption (a refusal is a cut: never lifted by HouseholdToo).
    //   - Census after the freeze: RcOut is wrapped, the freeze starts before its first census read.
    //   - End check: the census id set must be gone from the lot after the drop and nothing else may be left on it (FrozenPageOutCore.EndCheck).
    //   - Freeze cap 30 s (drop slices only in S1: the F steps are one sim step until S2), checked by RcSliceStep: flush.
    // S2 (docs/399 sec. 12): the F steps run in RcStep slices of 10 ms (RcOutIter yields between F steps; one body, the one-call op drives
    // it to its end), so the freeze covers them. The freeze is cancelled (lot stays live, vanilla path) when a household, selected or
    // unknown-scope Sim arrives (FarLotExempt re-read before every step, or its insert / run on a lot object), a save starts, the
    // switch goes off or the 30 s cap runs out. Global timers of the lot's objects are held (pushed out by one sim day, brought back by
    // the hold or by the hold plus the frozen time on a cancel), Lot.UpdateReactions is skipped through FoLotHook (kFarObjLight patches
    // it), HpCloudedNpc answers yes for the spawn gate from the freeze. A census that moved while F waited refuses the op (retry).
    // S3 (docs/399 sec. 13): F step 6 resets the transient lot objects (users cancelled first; a household / selected / unknown-scope user refuses
    // the pass; a seen NPC is never reset; CowPlant / BabyDragon / MarineLifeBase / MinorPet never), the Global hold goes on to the end of the drop,
    // CaState / TgState see a frozen lot as Unloading and a household-scope Sim ends F. Counters [6533-6540] (fixes-6533).
    // Limits (docs/399 sec. 10): dirty / clean path (S5, sec. 8); no native write split (S7). One lot at a time (sRcSlice / sRcJob are single).
    // Counters [6513-6524] S1, [6525-6532] S2 (fixes-6513): started, done, cancelled in F (refused / error), flushed in D by a household-scope reader or a
    // page-in, flushed by save / quit / travel, flushed by the cap, NPC inserts refused, NPC runs refused, alarm managers skipped
    // (Hook A), timers shifted, end-check FAIL, end-check ok. S2 [6525-6532]: F steps run, F cancelled by an arrival / save / cap,
    // F refused by a moved census, Global timers held, Global timers brought back, reactions skipped, spawn-gate answers yes only for
    // the freeze (HpCloudedNpc), sliced F ops started.
    public static partial class Fixes
    {
        const int kFpo = 6513;
        // docs/399 sec. 10.2 gap fixes, counters [6201-6205] (fixes-6201): +0 refused by the household facts before the freeze acts (O1-a), +1 household-linked
        // NPC sent to the household path (O1-b), +2 blocked spawns replayed after an F cancel (O1-c), +3 F cancelled by a CbFirst reader (O3-a), +4 day-period
        // timer handles kept on their phase (O4)
        const int kFpoGap = 6201;
        // docs/399 sec. 10.3, counters [6485-6489] (fixes-6485): +0 kill-after-page-in ids noted at a drop end (O3-b), +1 of those destroyed again after
        // the page-in, +2 lot timer handles shifted from their own start (O4 snapshot), +3 threaded objects that refused the reset pass (O2), +4 cascade pre-pass runs
        const int kFpoGap2 = 6485;
        static readonly List<ObjectSpawner> sFpoSpawnRe = new List<ObjectSpawner>(), sFpoSpawnDue = new List<ObjectSpawner>();   // O1-c: blocked during this F / to replay next tick
        static ulong sFpoId;
        static long sFpoTicks, sFpoUs;
        static int sFpoLines;

        // ---- S5: dirty mark (docs/399 sec. 8.1), memory only, never saved, sticky until a world reset ----
        static readonly Dictionary<ulong, bool> sFpoDirty = new Dictionary<ulong, bool>();   // no HashSet: System.Core is not in the game runtime
        static void FpoMarkDirty(Lot lot, int counter)
        {
            if (lot == null || !Instantiator.kCloudedFrozenPageOut) return;
            if (!sFpoDirty.ContainsKey(lot.LotId)) { sFpoDirty[lot.LotId] = true; PatchCounters()[kFpo + counter]++; MgMarkNote(lot.LotId, counter); }
        }
        // Sim.InternalOnSetLotCurrent (VnSim.SetLotHook): a household / selected / unknown-scope Sim now on this lot
        static void FpoDirtyArrive(Sim sim, Lot lot) { if (Instantiator.kCloudedFrozenPageOut && sim != null && FrozenPageOutCore.MarksDirty(IsPlayerSim(sim))) FpoMarkDirty(lot, 32); }
        // InteractionInstance.RunInteractionWithoutCleanup (VnInst.RunHook): a household-scope actor runs an interaction on a lot object
        static void FpoDirtyRun(Lot lot, Sim actor) { if (Instantiator.kCloudedFrozenPageOut && FrozenPageOutCore.MarksDirty(IsPlayerSim(actor))) FpoMarkDirty(lot, 33); }
        // CbStep, every tick: Build/Buy open = the active lot is being edited (conservative: the whole lot). Edit Town does not mark by being open (S6: its changes mark the lots they change, FpoEt* below).
        static void FpoDirtyPoll()
        {
            if (!FrozenPageOutCore.BuildMarks(Instantiator.kCloudedFrozenPageOut, GameStates.IsBuildBuyLikeState)) return;
            FpoMarkDirty(LotManager.ActiveLot, 34);
        }
        // S6 Edit Town (docs/399 sec. 8.1): the lot the player actually changed. Hooks EditTownModel.EndPlaceLotContents (place; mPlacementLot), EndMoveRotateLotContents (move / rotate:
        // the target mPlacementLot and the source lot of mPlacementInfo.LotId), ChangeLotType(ulong ..) (lot type, marked when it returned true) and the static BinCommon.BulldozeLot(Lot, ..); the types are internal, found by name
        // (bulldoze, and the clear of a move source; over-marking only makes a lot exact). Counter 34 (6547) as Build/Buy. Never changes a Sim or the call.
        static void FpoEtMark(Lot lot) { if (FrozenPageOutCore.EditTownMarks(Instantiator.kCloudedFrozenPageOut, lot != null, true)) FpoMarkDirty(lot, 34); }
        // EditTownModel / BinCommon / UIBinInfo are internal: looked up by name in the assembly that holds Lot
        static readonly Type sFpoEtModel = typeof(Lot).Assembly.GetType("Sims3.Gameplay.EditTownModel"), sFpoBinCommon = typeof(Lot).Assembly.GetType("Sims3.Gameplay.BinCommon");
        static object FpoEtGet(object o, string field)
        {
            FieldInfo f = sFpoEtModel != null ? sFpoEtModel.GetField(field, BindingFlags.Instance | BindingFlags.NonPublic) : null;
            return f != null ? f.GetValue(o) : null;
        }
        static void FpoEtMarkPlacement(object model, bool source)
        {
            FpoEtMark(FpoEtGet(model, "mPlacementLot") as Lot);
            object info = source ? FpoEtGet(model, "mPlacementInfo") : null;
            if (info == null) return;
            PropertyInfo p = info.GetType().GetProperty("LotId", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);   // swapped-ok: placement info, not MapTag/ShellMapTag
            FieldInfo fl = p == null ? info.GetType().GetField("LotId", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic) : null;
            object id = p != null ? p.GetValue(info, null) : fl != null ? fl.GetValue(info) : null;
            if (id is ulong) FpoEtMark(LotManager.GetLot((ulong)id));
        }
        static void ApplyFrozenEditTown()
        {
            Patch(sFpoEtModel, "EndPlaceLotContents", typeof(FpoEtHook), "EndPlaceHook", "EndPlaceOrig");
            Patch(sFpoEtModel, "EndMoveRotateLotContents", typeof(FpoEtHook), "EndMoveHook", "EndMoveOrig");
            Patch(sFpoEtModel, "ChangeLotType", new Type[] { typeof(ulong), typeof(bool), typeof(LotType), typeof(CommercialLotSubType), typeof(ResidentialLotSubType) }, typeof(FpoEtHook), "TypeHook", "TypeOrig");
            Patch(sFpoBinCommon, "BulldozeLot", new Type[] { typeof(Lot), typeof(bool), typeof(bool) }, typeof(FpoEtBin), "BulldozeHook", "BulldozeOrig");
        }
        public class FpoEtHook
        {
            public void EndPlaceHook() { try { FpoEtMarkPlacement(this, false); } catch (Exception) { } EndPlaceOrig(); }
            public void EndPlaceOrig() { }
            public void EndMoveHook() { try { FpoEtMarkPlacement(this, true); } catch (Exception) { } EndMoveOrig(); }
            public void EndMoveOrig() { }
            public bool TypeHook(ulong lotId, bool deleteInvalidObjects, LotType newType, CommercialLotSubType c, ResidentialLotSubType r)
            {
                MgLot(ModGuardCore.kE11, LotManager.GetLot(lotId));   // docs/402 G1: F cancel / D flush before the change
                bool ok = TypeOrig(lotId, deleteInvalidObjects, newType, c, r);
                if (ok) { try { FpoEtMark(LotManager.GetLot(lotId)); } catch (Exception) { } }
                return ok;
            }
            public bool TypeOrig(ulong lotId, bool deleteInvalidObjects, LotType newType, CommercialLotSubType c, ResidentialLotSubType r) { return false; }
        }
        public class FpoEtBin
        {
            public static void BulldozeHook(Lot lot, bool bAllowDestruction, bool bRestartLotRenderer)
            {
                try { FpoEtMark(lot); } catch (Exception) { }
                MgLot(ModGuardCore.kE11, lot);   // docs/402 G1
                BulldozeOrig(lot, bAllowDestruction, bRestartLotRenderer);
            }
            public static void BulldozeOrig(Lot lot, bool bAllowDestruction, bool bRestartLotRenderer) { }
        }
        // the write stage: the path this frozen lot takes (clean = census equals the born baseline and no household touch; OutWrite same = 1)
        static bool FpoSame(ulong id, bool unchanged)
        {
            bool frozen = FpoFrozen(id);
            if (!frozen) return unchanged;
            bool marked = sFpoDirty.ContainsKey(id);
            bool same = FrozenPageOutCore.SameFlag(true, marked, unchanged);
            int[] c = PatchCounters();
            if (same) c[kFpo + 35]++; else if (unchanged) c[kFpo + 36]++;
            DiagLine(FrozenPageOutCore.PathLine(id, same));
            return same;
        }
        static bool FpoOn() { return Instantiator.kCloudedFrozenPageOut && RecloudOn(); }
        static bool FpoFrozen(ulong id) { return sFpoId != 0 && sFpoId == id; }
        static void FpoReset() { sFpoDirty.Clear(); sFpoRing0 = -1; sFpoArriveWho = 0; sFpoId = 0; sFpoIt = null; sFpoRunning = false; sFpoCancelWhy = null; sFpoHeld.Clear(); sFpoHeldState = 0; sFpoOwn.Clear(); sFpoCasc.Clear(); sFpoSpawnRe.Clear(); sFpoSpawnDue.Clear(); sFpoKill.Clear(); sFpoLotH.Clear(); MgReset(); }   // world reset / quit: the world ends, no shift needed

        // S4 addendum (docs/399 sec. 14.4): the game's Dispose of an object our drop destroyed destroys its kids (Plant.Dispose: soil, seed) at
        // the ScriptTick drain, after the drop window; the ring then holds those as the game's. Kids are noted before our Destroy of the owner
        // (fields / collections of GameObjects, the Parent) and a game destroy of one with that owner's Dispose on the stack is the drop's.
        const int kFpoCasc = 6174;   // 6174 kids noted, 6175 game destroys forgiven as a cascade (registry fixes-6174)
        const int kFpoOwnMax = 50000, kFpoCollMax = 64;   // shortcut: a full table or a longer collection notes no more; a miss only keeps the FAIL
        static readonly Dictionary<ulong, List<Type>> sFpoOwn = new Dictionary<ulong, List<Type>>();   // kid id -> runtime types of the owners our drop destroys (sec. 10.3: up to kOwnPerKid)
        static readonly Dictionary<ulong, bool> sFpoCasc = new Dictionary<ulong, bool>();   // kid ids the game destroyed inside the owner's Dispose
        static readonly Dictionary<Type, FieldInfo[]> sFpoFields = new Dictionary<Type, FieldInfo[]>();

        static FieldInfo[] FpoOwnFields(Type t)
        {
            List<FieldInfo> r = new List<FieldInfo>();
            for (Type b = t; b != null && b != typeof(object); b = b.BaseType)
                foreach (FieldInfo f in b.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                    if (!f.FieldType.IsValueType && f.FieldType != typeof(string) && !typeof(Delegate).IsAssignableFrom(f.FieldType)) r.Add(f);
            return r.ToArray();
        }

        // RcSliceTick, frozen drop only, before g.Destroy(): who this object owns
        static void FpoOwnNote(GameObject g)
        {
            try
            {
                Type t = g.GetType(); FieldInfo[] fs;
                if (!sFpoFields.TryGetValue(t, out fs)) { fs = FpoOwnFields(t); sFpoFields[t] = fs; }
                for (int i = 0; i < fs.Length; i++) FpoOwnAdd(g, fs[i].GetValue(g), t);
                FpoOwnAdd(g, g.Parent, t);   // Plant.Dispose reaches its soil through the parent
            }
            catch (Exception) { }
        }

        static void FpoOwnAdd(GameObject owner, object v, Type ownerType)
        {
            if (v == null || v is string) return;
            GameObject k = v as GameObject;
            if (k != null) { FpoOwnKid(owner, k, ownerType); return; }
            IEnumerable e = v as IEnumerable;
            IDictionary d = v as IDictionary;
            if (d != null) e = d.Values;
            if (e == null) return;
            int n = 0;
            foreach (object x in e) { if (n++ >= kFpoCollMax) break; k = x as GameObject; if (k != null) FpoOwnKid(owner, k, ownerType); }
        }

        static void FpoOwnKid(GameObject owner, GameObject kid, Type ownerType)
        {
            if (kid == owner) return;
            ulong id = kid.ObjectId.Value;
            if (id == 0 || (sFpoOwn.Count >= kFpoOwnMax && !sFpoOwn.ContainsKey(id))) return;
            if (FrozenPageOutCore.OwnAdd(sFpoOwn, id, ownerType, FrozenPageOutCore.kOwnPerKid)) PatchCounters()[kFpoCasc]++;
        }

        // GameObject.Destroy hook (DeadRefsPerLot.cs): a noted kid destroyed with the Dispose of any of its owners on the stack is the cascade
        static void FpoCascadeSeen(ulong id)
        {
            List<Type> owners;
            if (!sFpoOwn.TryGetValue(id, out owners) || sFpoCasc.ContainsKey(id)) return;
            if (FrozenPageOutCore.CascadeKid(true, FpoDisposeOnStack(owners))) sFpoCasc[id] = true;
        }

        // one walk of the stack, every frame checked against every owner type
        static bool FpoDisposeOnStack(List<Type> owners)
        {
            try
            {
                System.Diagnostics.StackTrace st = new System.Diagnostics.StackTrace(false);
                for (int i = 0; i < st.FrameCount && i < 24; i++)
                {
                    MethodBase m = st.GetFrame(i).GetMethod();
                    Type dt = m == null ? null : m.DeclaringType;
                    if (dt == null || m.Name != "Dispose" || dt == typeof(GameObject) || dt.Name == "ScriptObject") continue;   // the base chain frames are not the owner's own
                    if (FrozenPageOutCore.AnyOwner(owners, delegate (Type o) { return dt.IsAssignableFrom(o); })) return true;
                }
            }
            catch (Exception) { }
            return false;
        }

        // sec. 10.3 cascade pre-pass (RcSliceTick, frozen drop, before any destroy): the kids of every census object still alive, in slices
        // (s.OwnNext resumes; an object the game destroyed between two slices is skipped). The per-destroy note stays (it sees fields set
        // since). Logged once at its end with its cost (~564 objects on a community lot). True = this slice destroys nothing.
        static bool FpoOwnNoteSlice(RcSlice s, long t0, long budgetUs)
        {
            long a = CbNowUs(); int k0 = sFpoOwn.Count;
            s.OwnNext = FrozenPageOutCore.NoteSlice(s.Vector.Count, s.OwnNext, t0, budgetUs, CbNowUs, delegate (int i) { GameObject g = RcObj(s.Vector[i]); if (g == null || g.HasBeenDestroyed) return; FpoOwnNote(g); s.OwnObjs++; });
            long us = CbNowUs() - a; s.OwnUs += us; s.OwnSlices++; if (us > s.OwnMaxUs) s.OwnMaxUs = us; s.OwnKids += sFpoOwn.Count - k0;
            bool done = s.OwnNext >= s.Vector.Count;
            if (done)
            {
                System.Globalization.CultureInfo ci = System.Globalization.CultureInfo.InvariantCulture;
                PatchCounters()[kFpoGap2 + 4]++;
                DiagLine("recloud: frozen own-note lot=0x" + s.Id.ToString("X16") + " objects=" + s.OwnObjs + " kids=" + s.OwnKids + " ms=" + (s.OwnUs / 1000.0).ToString("F1", ci) + " slices=" + s.OwnSlices + " max-slice-ms=" + (s.OwnMaxUs / 1000.0).ToString("F1", ci));
            }
            return FrozenPageOutCore.NoteOnly(done, CbNowUs() - t0, budgetUs);
        }

        // ---- sec. 10.3 O3-b: the game destroyed a census object during the drop (not a cascade). The page-in brings it back (census, page or
        // born row), so it is destroyed again right after the page-in checks: the game's own destroy, kept. Memory only (no mod data in saves):
        // a save before the page-in pages the lot in first (RcSaveLoad), so the kill runs before EA writes. Never a Sim. ----
        static readonly Dictionary<ulong, List<ulong>> sFpoKill = new Dictionary<ulong, List<ulong>>();
        static bool FpoKillPending(ulong lot) { return sFpoKill.ContainsKey(lot) || sMgTomb.ContainsKey(lot); }

        // RcFinish, after the census and the identity diff, before AcApply
        static readonly List<ulong> sFpoKilled = new List<ulong>();   // the last page-in's: AcApply runs right after and expects no alarm back for them
        static void FpoKillAfterPageIn(ulong lot)
        {
            List<ulong> ids;
            sFpoKilled.Clear();
            MgTombPageIn(lot);   // docs/402 G2: FpoForgive keeps a tombstoned id out of sFpoKill, so it goes here
            if (!sFpoKill.TryGetValue(lot, out ids)) return;
            sFpoKill.Remove(lot);
            sFpoKilled.AddRange(ids);
            int done = 0, absent = 0;
            foreach (ulong id in ids)
            {
                GameObject g = RcObj(id);
                if (g == null || g.HasBeenDestroyed || g is Sim) { absent++; continue; }
                try { g.Destroy(); done++; PatchCounters()[kFpoGap2 + 1]++; }
                catch (Exception x) { DiagLine("recloud: frozen kill lot=0x" + lot.ToString("X16") + " id=" + id.ToString("X16") + " threw " + x.GetType().Name); }
            }
            DiagLine("recloud: frozen kill lot=0x" + lot.ToString("X16") + " destroyed=" + done + " absent=" + absent);
        }

        // ---- sec. 10.3 O4 handle snapshot: lot timer handle -> the tick it was first seen frozen (FpoBegin, then after each F drive and frozen slice) ----
        static readonly Dictionary<object, long> sFpoLotH = new Dictionary<object, long>();
        static void FpoLotSnap(ulong id, long tick)
        {
            try
            {
                Lot lot = LotManager.GetLot(id);
                if (lot == null || lot.HasBeenDestroyed || lot.AlarmManager == null || !AcReflect()) return;
                IDictionary timers = sCxTimers.GetValue(lot.AlarmManager) as IDictionary;
                if (timers == null) return;
                foreach (object h in timers.Keys) if (!sFpoLotH.ContainsKey(h)) sFpoLotH[h] = tick;
            }
            catch (Exception) { }
        }

        // S4 state: the destroy-ring head at the freeze (-1 = ring off), the pending arrive-during-F harness arrival (0 none) and the F steps seen since
        static int sFpoRing0 = -1, sFpoArriveWho, sFpoArriveSteps;
        // diag (triage 1208t allon-compare, docs/399 sec. 14.5): class of every managed Destroy while a lot is frozen, so a FAIL game-destroyed line names
        // what the game destroyed. Cleared at FpoBegin; capped. shortcut: diag only, remove once the cascade check is proven green in game
        static readonly Dictionary<ulong, string> sFpoDestroyCls = new Dictionary<ulong, string>();
        static void FpoDestroyNote(object o, ulong id) { if (sFpoId != 0 && id != 0 && sFpoDestroyCls.Count < 4096) sFpoDestroyCls[id] = o.GetType().Name; }
        static string FpoDestroyClasses(List<ulong> ids)
        {
            System.Text.StringBuilder b = new System.Text.StringBuilder();
            for (int i = 0; i < ids.Count && i < 16; i++) { string n; b.Append(i == 0 ? "" : ",").Append(ids[i].ToString("X16")).Append('=').Append(sFpoDestroyCls.TryGetValue(ids[i], out n) ? n : "?"); }
            return b.ToString();
        }
        // S2 state: the F iterator of the one frozen op in F (RcOutIter), its answer cell, the hold of the Global timers
        static IEnumerator<bool> sFpoIt; static string[] sFpoAns; static ulong sFpoItId; static bool sFpoRunning; static string sFpoCancelWhy;
        static readonly List<object> sFpoHeld = new List<object>(); static int sFpoHeldState;   // 0 none, 1 held (+kGlobalHoldTicks), 2 released for the drop
        // the NPC readers (spawn gate): clouded, or frozen (F and D); household readers keep HpClouded
        static bool HpCloudedNpc(ulong id)
        {
            if (!Instantiator.kCloudedFrozenPageOut) return HpClouded(id);   // switch OFF: exactly the old reader
            bool cl = HpClouded(id), fr = FpoFrozen(id);
            if (fr && !cl) PatchCounters()[kFpo + 18]++;
            return FrozenPageOutCore.NpcClouded(cl, fr);
        }
        // FoLotHook.ReactHook: true = skip this lot's broadcasters now
        static bool FpoReactSkip(Lot lot)
        {
            if (sFpoId == 0 || lot == null || sFpoId != lot.LotId || FarLotExempt(lot)) return false;
            PatchCounters()[kFpo + 17]++;
            return true;
        }

        // O1-c (docs/399 sec. 10.2): SgPreBlock / SgGate blocked a spawn into this lot. Noted only when the freeze alone blocked it (a clouded lot's
        // spawns are the page-in catch-up's). A null spawner (a placement without one) cannot be replayed.
        static void FpoSpawnNote(ulong lot, ObjectSpawner sp)
        {
            if (sp == null || !FrozenPageOutCore.ReplayNote(FpoFrozen(lot), HpClouded(lot)) || sFpoSpawnRe.Contains(sp) || sFpoSpawnRe.Count >= 256) return;
            sFpoSpawnRe.Add(sp);
        }

        // CbStep, every tick (sim thread, outside any hook): the spawners an F cancel left are asked once more (EA's own unscheduled spawn attempt:
        // the same chance draw the blocked alarm had, random-equal). The spawn gate no longer blocks: the freeze is off.
        static void FpoSpawnReplay()
        {
            if (sFpoSpawnDue.Count == 0 || !GameStates.IsLiveState || RcPaused()) return;   // no sim-state work while paused, in CAS, build or menus
            List<ObjectSpawner> due = new List<ObjectSpawner>(sFpoSpawnDue); sFpoSpawnDue.Clear();
            foreach (ObjectSpawner sp in due)
            {
                try { if (sp == null || sp.HasBeenDestroyed || !sp.InWorld || (sp.LotCurrent != null && FpoFrozen(sp.LotCurrent.LotId))) continue; sp.ForceAnUnscheduledSpawnAttempt(); PatchCounters()[kFpoGap + 2]++; }
                catch (Exception x) { DiagLine("recloud: frozen spawn replay threw " + x.GetType().Name); }
            }
        }

        // O3-a (docs/399 sec. 10.2): CbFirst (move-in, move-out, real estate, NPC move-in pick, venue, lot type, desim, arrive) reads the lot whole:
        // a lot in F is given back live first (a step in flight finishes first, S2), so the drop never runs on facts from before the change
        static void FpoFirst(Lot lot, string why)
        {
            if (lot == null || !FpoInF(lot.LotId)) return;
            PatchCounters()[kFpoGap + 3]++;
            FpoFCancel(lot.LotId, FrozenPageOutCore.FirstWhy(why));
        }

        // RcOut's wrapper: the freeze starts here, before the first census read (docs/399 sec. 5 step 1)
        static string RcOut(ulong id, bool sliced)
        {
            CxDrain(id, "recloud");   // docs/370 §54.10: an open catch-up run ends before the page-out reads the alarms
            bool frozen = FpoBegin(id);
            if (frozen && sliced)   // S2: RcOutIter drives in RcStep slices; null = F goes on or the drop was started (as RcOutBody's sliced answer)
            {
                sFpoAns = new string[1]; sFpoIt = RcOutTry(id, true, sFpoAns, true); sFpoItId = id; sFpoCancelWhy = null;
                PatchCounters()[kFpo + 19]++;
                return FpoFDrive();
            }
            string r;
            try { r = RcOutBody(id, sliced); }
            catch (Exception) { if (frozen) FpoCancel(id, "error"); throw; }
            finally { CiOutEnd(id); }
            // sliced and written: the freeze goes on to the end of the drop. Anything else that returns with the freeze still on
            // (a refusal, a native fault, an abort) never started the drop: cancel (the lot stays live)
            if (frozen && FpoFrozen(id) && sRcSlice == null) FpoCancel(id, r == null ? "none" : r.Length > 90 ? r.Substring(0, 90) : r);
            return r;
        }

        static bool FpoBegin(ulong id)
        {
            if (!FpoOn() || sFpoId != 0) return false;
            int[] c = PatchCounters();
            if (!sFhIn) { if (sFpoLines++ < 4) DiagLine("recloud: frozen lot=0x" + id.ToString("X16") + " not frozen: alarm Hook A is not patched"); return false; }
            Lot lot = LotManager.GetLot(id);
            if (lot == null || FarLotExempt(lot)) return false;   // household / selected / unknown scope or no lot: RcOut's own gates answer
            sFpoOwn.Clear(); sFpoCasc.Clear(); sFpoSpawnRe.Clear(); sFpoId = id; sFpoTicks = SimClock.CurrentTicks; sFpoUs = CbNowUs();
            sFpoLotH.Clear(); FpoLotSnap(id, sFpoTicks);   // sec. 10.3 O4: every handle there at the freeze starts at the freeze
            sFpoRing0 = CloudedIc.DestroyRec(0, 0);   // S4: the game's destroys of census ids count from here
            sFpoDestroyCls.Clear(); MgBegin();   // docs/402: a new freeze, no tombstones yet
            c[kFpo]++;
            return true;
        }

        // the lot goes back to the game: timers moved by the frozen time, freeze off
        static void FpoRelease(ulong id) { FpoRelease(id, false); }
        static void FpoRelease(ulong id, bool dropped)
        {
            if (!FpoFrozen(id)) return;
            if (sFpoArriveWho != 0) { DiagLine("recloud: farrive lot=0x" + id.ToString("X16") + " not fired (the op ended first)"); sFpoArriveWho = 0; }
            long now = SimClock.CurrentTicks, dt = FrozenPageOutCore.ShiftTicks(now, sFpoTicks);
            sFpoId = 0; sFpoOwn.Clear(); sFpoCasc.Clear();
            Dictionary<object, long> starts = new Dictionary<object, long>(sFpoLotH); sFpoLotH.Clear();
            DiagLine("recloud: frozen dt lot=0x" + id.ToString("X16") + " sim-min=" + SimClock.ConvertFromTicks(dt, TimeUnit.Minutes).ToString("F1") + (dropped ? " drop" : " cancel"));   // docs/399 sec. 10.2: dt measured at the first run
            FpoGlobalEnd(dt, dropped);
            if (dt <= 0) return;
            try
            {
                Lot lot = LotManager.GetLot(id);
                if (lot == null || lot.HasBeenDestroyed || lot.AlarmManager == null || !AcReflect()) return;
                IDictionary timers = sCxTimers.GetValue(lot.AlarmManager) as IDictionary;
                if (timers == null) return;
                List<object> handles = new List<object>();
                foreach (DictionaryEntry e in timers)
                {
                    IList ts = e.Value as IList;
                    if (ts == null) continue;
                    if (FpoDayHandle(ts)) { PatchCounters()[kFpoGap + 4]++; continue; }   // O4: a daily / weekly timer keeps its phase (no drift per re-cloud)
                    foreach (object t in ts) if (((byte)sCxData.GetValue(t) & 0x20) == 0) { handles.Add(e.Key); break; }   // 0x20 = cleared
                }
                int shifted = 0;
                foreach (object h in handles)
                {
                    long st; bool known = starts.TryGetValue(h, out st);
                    long hd = FrozenPageOutCore.HandleDt(now, sFpoTicks, known, st);   // sec. 10.3 O4: from its own start (unseen = added after the last snapshot: 0)
                    if (known && st > sFpoTicks) PatchCounters()[kFpoGap2 + 2]++;
                    if (hd <= 0) continue;
                    lot.AlarmManager.UpdateAlarmTime((AlarmHandle)h, SimClock.ConvertFromTicks(hd, TimeUnit.Minutes), TimeUnit.Minutes);
                    shifted++;
                }
                PatchCounters()[kFpo + 9] += shifted;
            }
            catch (Exception x) { DiagLine("recloud: frozen lot=0x" + id.ToString("X16") + " timer shift threw " + x.GetType().Name); }
        }

        // F cancel (before the row is written): the lot stays live
        static void FpoCancel(ulong id, string why)
        {
            if (!FpoFrozen(id)) return;
            double ms = (CbNowUs() - sFpoUs) / 1000.0;
            FpoRelease(id);
            sFpoSpawnDue.AddRange(sFpoSpawnRe); sFpoSpawnRe.Clear();   // O1-c: the lot stays live, so no page-in catch-up replays them: next tick
            PatchCounters()[kFpo + 2]++;
            DiagLine(FrozenPageOutCore.EndLine(true, id, "pre-write", ms, 0, why));
        }

        // RcSliceEnd: the drop is over (last slice or a flush): the end check, the end line, the release. True = the end check failed
        static bool FpoEnd(RcSlice s, int left)
        {
            ulong id = s.Id;
            if (!FpoFrozen(id)) return false;
            int[] c = PatchCounters();
            List<ulong> census = new List<ulong>(s.Vector); census.AddRange(s.NativeOnly);
            List<ulong> remain = new List<ulong>();
            uint lo = Lo(id), hi = Hi(id);
            // docs/1003: kept objects stay on the lot (no extras); walk the whole list, `left` is a count and not the leftovers' positions
            Dictionary<ulong, bool> keep = CloudedRhCloudCore.Join(s.RkKept, s.RhIds);
            for (int i = 0, n = CloudedIc.LotCount(lo, hi); i < n; i++) remain.Add(CloudedIc.LotObject(lo, hi, i));
            if (keep != null) CloudedRhCloudCore.Spare(remain, o => o, keep.ContainsKey);
            List<ulong> kill = new List<ulong>();
            List<ulong> game = FpoGameDestroyed(id, census, s.RingOn ? s.Seq0 : int.MaxValue, kill);   // S4: null = ring off or overran (said in the log), not checked
            if (game != null && kill.Count > 0)   // sec. 10.3 O3-b: destroyed again after the page-in, not a FAIL
            {
                sFpoKill[id] = kill; c[kFpoGap2] += kill.Count;
                foreach (string kl in FrozenPageOutCore.KillLines(id, kill)) DiagLine(kl);
            }
            FrozenPageOutCore.EndResult er = FrozenPageOutCore.EndCheck(id, census, remain, game);
            if (game != null) c[kFpo + 28] += game.Count;
            foreach (string l in er.Lines) DiagLine(l);
            if (er.Game.Count > 0) DiagLine("recloud: frozen-check lot=0x" + id.ToString("X16") + " game-destroyed classes=[" + FpoDestroyClasses(er.Game) + "] (?=no managed Destroy seen)");
            c[kFpo + (er.Ok ? 11 : 10)]++;
            double ms = (CbNowUs() - sFpoUs) / 1000.0;
            string why = s.Cancel == null ? null : s.Cancel == "run" || s.Cancel == "queue" ? "household" : s.Cancel;
            FpoRelease(id, true);
            sFpoSpawnRe.Clear();   // O1-c: the lot is clouded now; its page-in catch-up replays its own spawners
            if (why == null) c[kFpo + 1]++;
            else c[kFpo + (why == "household" || why.StartsWith("pagein") ? 3 : why == "frozen-timeout" ? 5 : 4)]++;
            DiagLine(FrozenPageOutCore.EndLine(why != null, id, "drop", ms, s.MaxSliceUs / 1000.0, why));
            return !er.Ok;
        }

        // S4 (docs/399 sec. 5): census ids the GAME destroyed (destroy-ring flag 0) since the freeze. null = not checked: ring off (older ts3native) or
        // the records since the freeze are gone (counted 6542, one line)
        static List<ulong> FpoGameDestroyed(ulong id, List<ulong> census, int seq0, List<ulong> kill)
        {
            if (sFpoRing0 < 0) return null;
            int head = CloudedIc.DestroyRec(0, 0);
            List<ulong> found = new List<ulong>();
            if (head >= 0 && RecloudCore.RingIntact(sFpoRing0, head, CloudedIc.DestroyRec(3, 0)) && FrozenPageOutCore.GameCensus(sFpoRing0, seq0, head, sRcRecFlag, sRcRecId, census, FpoForgive, kill, found)) return found;
            kill.Clear();
            PatchCounters()[kFpo + 29]++;
            DiagLine("recloud: frozen-check lot=0x" + id.ToString("X16") + " ring overran from=" + sFpoRing0 + " head=" + head + " (game destroys not checked)");
            return null;
        }

        // S4 addendum: after the drop start (seq0) a game record of a Dispose-cascade kid is the drop's (counted 6175)
        static bool FpoForgive(ulong id)
        {
            if (MgForgive(id)) return true;   // docs/402 G2: a tombstoned destroy is guard-destroyed, not a FAIL
            if (!sFpoCasc.ContainsKey(id)) return false;
            PatchCounters()[kFpoCasc + 1]++;
            return true;
        }

        // RcSliceStep, before a slice: flush the rest of the drop when the cap ran out or the lot became household scope
        static string FpoDropGate(RcSlice s)
        {
            if (!FpoFrozen(s.Id)) return null;
            if (FrozenPageOutCore.TimedOut(sFpoUs, CbNowUs())) return "frozen-timeout";
            if (FarLotExempt(s.Lot)) return "household";
            return null;
        }

        // VnQueue.InsertHook / VnInst.RunHook: true = refuse (an NPC on a frozen lot). The household-scope reader falls through to the flush.
        // docs/399 sec. 10.2 O1-b: an NPC linked to a household plan (HhLinkedNpc: linked interaction, shared situation; unknown = household) takes the household path.
        static bool FpoGate(Lot vl, Sim actor, InteractionInstance ii, bool run)
        {
            if (vl == null || !FpoFrozen(vl.LotId)) return false;
            bool hh = IsPlayerSim(actor);
            if (!hh && FpoOn() && HhLinkedNpc(actor, ii))
            {
                hh = true; PatchCounters()[kFpoGap + 1]++;
                if (sFpoLines++ < 16) DiagLine("recloud: frozen linked lot=0x" + vl.LotId.ToString("X16") + " " + (run ? "run" : "queue") + " sim=" + RcSimName(actor) + " (household plan: household path)");
            }
            if (FrozenPageOutCore.InsertAct(FpoOn(), true, hh) != FrozenPageOutCore.kActRefuse) return false;
            PatchCounters()[kFpo + (run ? 7 : 6)]++;
            if (sFpoLines++ < 16) DiagLine("recloud: frozen refuse lot=0x" + vl.LotId.ToString("X16") + " " + (run ? "run" : "queue"));
            return true;
        }

        // FhAlarmHook.SimHook: true = do not simulate this manager now (the frozen lot's)
        static bool FpoSkip(object am)
        {
            try
            {
                ulong id = (ulong)sFhLotId.GetValue(am);
                if (!FpoFrozen(id)) return false;
                bool skip = FrozenPageOutCore.SkipManager(true, true, FarLotExempt(LotManager.GetLot(id)));
                if (skip) PatchCounters()[kFpo + 8]++;
                return skip;
            }
            catch (Exception) { return false; }
        }

        // ---- S2: F stepping, cancel, Global timers ----

        // one RcStep call of the F steps: null = F goes on (or the drop was started), else the op's answer
        static string FpoFDrive()
        {
            ulong id = sFpoItId; int[] c = PatchCounters(); string why; int steps, run;
            sFpoRunning = true;
            try { run = FrozenPageOutCore.Drive(sFpoIt, RtBudget(id, FrozenPageOutCore.kFBudgetUs), delegate { return CbNowUs(); }, FpoFCancelWhy, out why, out steps); }
            catch (Exception) { sFpoRunning = false; FpoFClear(); FpoCancel(id, "error"); throw; }
            finally { CiOutEnd(id); }
            sFpoRunning = false;
            FpoLotSnap(id, SimClock.CurrentTicks);   // sec. 10.3 O4: handles the steps added start now
            c[kFpo + 12] += steps;
            string late = sFpoCancelWhy; sFpoCancelWhy = null;   // a reader asked for the cancel while a step ran: the step finished first
            if (run == FrozenPageOutCore.kRunMore) return null;
            if (run == FrozenPageOutCore.kRunCancel || (late != null && sRcSlice == null))
            {
                why = why ?? late;
                FpoFClear(); FpoCancel(id, why); c[kFpo + 13]++;
                string gone = "recloud: REFUSED frozen lot cancelled (" + why + ")";
                UhRefused(id, gone, false);   // Drive stopped short of RcOutTry's own call; a "(retry)" why releases nothing
                return gone;
            }
            string r = sFpoAns[0];
            FpoFClear();
            if (late != null && sRcSlice != null) { c[kFpo + 13]++; RcSliceFlush(id, late); return null; }   // the row was written in that step: today's flush path
            if (sRcSlice == null) FpoCancel(id, r == null ? "none" : r.Length > 90 ? r.Substring(0, 90) : r);   // refused before the row: the lot stays live
            return r;
        }

        static void FpoFClear() { sFpoIt = null; sFpoAns = null; sFpoItId = 0; }

        // read before every F step: why the freeze must end now (null = go on)
        static string FpoFCancelWhy()
        {
            if (sFpoArriveWho != 0 && FrozenPageOutCore.ArriveDue(true, sFpoArriveSteps++)) FpoArriveRun(true);   // S4 harness: the arrival happens between two F steps
            if (sMgTest != 0) MgTestRun(true);   // docs/402 harness: an outside write between two F steps
            if (sFpoCancelWhy != null) return sFpoCancelWhy;
            Lot lot = LotManager.GetLot(sFpoItId);
            if (lot == null || lot.HasBeenDestroyed) return "lot-gone";
            if (FarLotExempt(lot)) return "household";   // household, selected or unknown scope arrived: the vanilla path, the lot waits
            if (sSaveBarrier || SaveInProgress()) return "save";   // decision 3: cancel, restart after the save
            if (!RecloudOn() || !FpoOn()) return "off";
            if (FrozenPageOutCore.TimedOut(sFpoUs, CbNowUs())) return "frozen-timeout";
            return null;
        }

        // a reader of the lot (a household Sim's insert / run, save, quit, travel) while F waits: the freeze ends, the lot stays live
        static void FpoFCancel(ulong id, string why)
        {
            if (sFpoIt == null || sFpoItId != id) return;
            if (sFpoRunning) { sFpoCancelWhy = why == "run" || why == "queue" ? "household" : why; return; }
            string w = why == "run" || why == "queue" ? "household" : why;
            FpoFClear(); FpoCancel(id, w); PatchCounters()[kFpo + 13]++;
            UhRefused(id, "recloud: REFUSED frozen lot cancelled (" + w + ")", false);
            RcAnswer(sRcJob, "recloud: REFUSED frozen lot cancelled (" + w + ")"); sRcJob = null; sRcRouteCancel.Clear(); sRcRouteFaded.Clear();
            RcStageDone();
        }

        // F step 3: the Global timers of the lot's objects are pushed out by kGlobalHoldTicks (UpdateAlarmTime adds to the due, verified in
        // AlarmManager.UpdateAlarmTime) so none fires while the lot waits; owner-less timers and Sims' stay
        static void FpoGlobalHold(List<ulong> vector)
        {
            if (!FpoFrozen(sFpoItId) || sFpoHeldState == 2 || AlarmManager.Global == null || !AcReflect()) return;
            try
            {
                Dictionary<ulong, bool> set = new Dictionary<ulong, bool>();
                foreach (ulong o in vector) set[o] = true;
                IDictionary timers = sCxTimers.GetValue(AlarmManager.Global) as IDictionary;
                if (timers == null) return;
                List<object> add = new List<object>();   // S3: called again after the reset step; a handle already held is not pushed twice
                foreach (DictionaryEntry e in timers)
                {
                    IList ts = e.Value as IList;
                    if (ts == null || sFpoHeld.Contains(e.Key)) continue;
                    foreach (object t in ts)
                    {
                        GameObject owner = sCxOwner.GetValue(t) as GameObject;
                        if (owner == null || owner is Sim || ((byte)sCxData.GetValue(t) & 0x20) != 0 || !set.ContainsKey(owner.ObjectId.Value)) continue;
                        add.Add(e.Key); break;
                    }
                }
                if (add.Count == 0) return;
                float minutes = SimClock.ConvertFromTicks(FrozenPageOutCore.kGlobalHoldTicks, TimeUnit.Minutes);
                foreach (object h in add) AlarmManager.Global.UpdateAlarmTime((AlarmHandle)h, minutes, TimeUnit.Minutes);
                sFpoHeld.AddRange(add);
                sFpoHeldState = 1;
                PatchCounters()[kFpo + 15] += add.Count;
            }
            catch (Exception x) { DiagLine("recloud: frozen lot=0x" + sFpoItId.ToString("X16") + " global hold threw " + x.GetType().Name); }
        }

        static void FpoGlobalShift(long ticks) { FpoGlobalShift(ticks, 0); }

        // dtPart = the frozen-time part of ticks: a day-period handle (O4) gets ticks - dtPart (the hold only, net 0 over hold and release)
        static void FpoGlobalShift(long ticks, long dtPart)
        {
            if (ticks == 0 || AlarmManager.Global == null) return;
            IDictionary timers = dtPart != 0 ? sCxTimers.GetValue(AlarmManager.Global) as IDictionary : null;
            foreach (object h in sFpoHeld)
            {
                IList ts = timers != null && timers.Contains(h) ? timers[h] as IList : null;
                bool day = ts != null && FpoDayHandle(ts);
                if (day) PatchCounters()[kFpoGap + 4]++;
                long t = FrozenPageOutCore.HandleShift(ticks, dtPart, day);
                if (t != 0) AlarmManager.Global.UpdateAlarmTime((AlarmHandle)h, SimClock.ConvertFromTicks(t, TimeUnit.Minutes), TimeUnit.Minutes);   // a handle the drop destroyed is a no-op
            }
        }

        // O4 (docs/399 sec. 10.2): every live timer under the handle repeats with a whole number of sim days (AddAlarmDay, weekly day masks)
        static bool FpoDayHandle(IList ts)
        {
            long day = SimClock.ConvertToTicks(1f, TimeUnit.Days); int live = 0;
            foreach (object t in ts)
            {
                if (((byte)sCxData.GetValue(t) & 0x20) != 0) continue;   // cleared
                live++;
                bool rep = (bool)sCxRepeating.GetValue(t, null);
                long per = rep ? SimClock.ConvertToTicks((float)sCxRepLen.GetValue(t), (TimeUnit)sCxUnit.GetValue(t, null)) : 0L;
                if (!FrozenPageOutCore.DayPeriod(rep, per, day)) return false;
            }
            return live > 0;
        }

        // end of F going on to the drop: the hold is lifted before AcCapture (it counts the time left from the freeze clock, not the pushed due)
        static void FpoGlobalRelease(ulong id, bool toDrop)
        {
            if (sFpoHeldState != 1 || !FpoFrozen(id)) return;
            try { FpoGlobalShift(FrozenPageOutCore.GlobalRelease(0, FrozenPageOutCore.kGlobalHoldTicks, toDrop)); sFpoHeldState = 2; PatchCounters()[kFpo + 16] += sFpoHeld.Count; }
            catch (Exception x) { DiagLine("recloud: frozen lot=0x" + id.ToString("X16") + " global release threw " + x.GetType().Name); sFpoHeldState = 2; }
        }

        // S3: after AcCapture the hold goes on to the end of the drop (the drop destroys the objects with their timers; a kept object resumes at FpoGlobalEnd)
        static void FpoGlobalRehold(ulong id)
        {
            if (sFpoHeldState != 2 || !FpoFrozen(id)) return;
            try { FpoGlobalShift(FrozenPageOutCore.kGlobalHoldTicks); sFpoHeldState = 1; PatchCounters()[kFpo + 24] += sFpoHeld.Count; }
            catch (Exception x) { DiagLine("recloud: frozen lot=0x" + id.ToString("X16") + " global rehold threw " + x.GetType().Name); }
        }

        // FpoRelease: a cancel gives the Global timers hold-plus-frozen-time back (state 1) or the frozen time (state 2); the end of the drop only forgets them
        static void FpoGlobalEnd(long dt, bool dropped)
        {
            try
            {
                long dtPart = dt > 0 ? dt : 0;   // O4: the frozen-time part, never added to a day-period handle
                if (sFpoHeldState == 1 && !dropped) { FpoGlobalShift(FrozenPageOutCore.GlobalRelease(dt, FrozenPageOutCore.kGlobalHoldTicks, false), dtPart); PatchCounters()[kFpo + 16] += sFpoHeld.Count; }
                else if (sFpoHeldState == 1) FpoGlobalShift(FrozenPageOutCore.GlobalRelease(dt, FrozenPageOutCore.kGlobalHoldTicks, false), dtPart);   // S3: the hold ran to the drop end: a survivor resumes with the time left it had at the freeze
                else if (sFpoHeldState == 2 && !dropped) FpoGlobalShift(dt, dtPart);
            }
            catch (Exception x) { DiagLine("recloud: frozen global end threw " + x.GetType().Name); }
            sFpoHeld.Clear(); sFpoHeldState = 0;
        }

        // ---- S3: the reset step (docs/399 sec. 3 and 13) ----

        static bool FpoInF(ulong id) { return sFpoIt != null && sFpoItId == id; }

        static List<string> FpoTypeNames(object o)
        {
            List<string> n = new List<string>();
            for (Type t = o.GetType(); t != null; t = t.BaseType) n.Add(t.Name);
            return n;
        }

        // the Sims a lot object lists: using it, referencing it, routing to it (a null or destroyed entry is no user)
        static List<Sim> FpoUsers(GameObject g)
        {
            List<Sim> u = new List<Sim>();
            foreach (Sim s in g.ActorsUsingMe) if (s != null && !s.HasBeenDestroyed && !u.Contains(s)) u.Add(s);
            foreach (Sim s in g.ReferenceList) if (s != null && !s.HasBeenDestroyed && !u.Contains(s)) u.Add(s);
            if (g.RoutingReferenceList != null) foreach (Sim s in g.RoutingReferenceList) if (s != null && !s.HasBeenDestroyed && !u.Contains(s)) u.Add(s);
            return u;
        }

        // sec. 10.3 O2: the object runs its own script task (GameObject.GetScriptExecuteType, public virtual); a throw counts as threaded (refuse)
        static bool FpoThreaded(GameObject g)
        {
            try { return g.GetScriptExecuteType() == ScriptExecuteType.Threaded; } catch (Exception) { return true; }
        }

        static bool FpoBusy(GameObject g)
        {
            return FrozenPageOutCore.Transient(g.InUse, g.ActorsUsingMe.Count, g.ReferenceList.Count, g.RoutingReferenceList == null ? 0 : g.RoutingReferenceList.Count);
        }

        static string FpoNoReturnUser(GameObject g, Sim u) { return "a role Sim, genie or imaginary friend uses " + g.GetType().Name + ": " + RcSimName(u) + " (retry)"; }

        // one scan of the census: null = the objects to reset are in todo; else the refusal. Household, selected and unknown-scope users refuse
        // the whole pass before anything is cancelled; NPC users are cancelled, waited for, faded (seen) or kicked by the reset (unseen)
        static string FpoResetScan(Lot lot, List<ulong> vector, List<GameObject> todo)
        {
            int[] c = PatchCounters();
            List<GameObject> busy = new List<GameObject>();
            foreach (ulong id in vector)
            {
                IScriptProxy p = Simulator.GetProxy(new ObjectGuid(id));
                GameObject g = p == null ? null : p.Target as GameObject;
                if (g == null || g is Sim || g.HasBeenDestroyed || !FpoBusy(g)) continue;
                foreach (Sim u in FpoUsers(g)) if (IsPlayerSim(u)) { c[kFpo + 22]++; return FrozenPageOutCore.HouseholdUser(g.GetType().Name); }   // household / selected / unknown scope: no reset, no cancel
                busy.Add(g);
            }
            // docs/416 sec. 1: a job of the in-play trigger never cancels an NPC user, it gives the lot up
            if (RtOurs(lot.LotId)) foreach (GameObject g in busy) foreach (Sim u in FpoUsers(g)) return "a Sim uses " + g.GetType().Name + ": " + RcSimName(u) + " (retry)";
            foreach (GameObject g in busy) foreach (Sim u in FpoUsers(g)) if (RcCancelKept(u) && !TownieUnseen(u, null)) return FpoNoReturnUser(g, u);   // before any cancel: a rerun that still refuses disturbs nobody
            int wait = 0;
            List<GameObject> go = new List<GameObject>();
            foreach (GameObject g in busy)
            {
                bool ready = true;
                foreach (Sim u in FpoUsers(g))
                {
                    if (UdTied(u)) return "a tied Sim uses " + g.GetType().Name + ": " + RcSimName(u) + " (retry)";   // clouddesimtied
                    if (DhKeeps(u)) return "a Sim a running situation names uses " + g.GetType().Name + ": " + RcSimName(u) + " (retry)";   // desimsitkeep (K2): no cancel, no fade
                    long t; bool cancelled = sRcRouteCancel.TryGetValue(u, out t);
                    int st = FrozenPageOutCore.UserStep(false, !TownieUnseen(u, null), cancelled, cancelled ? CbNowUs() - t : 0);
                    if (st == FrozenPageOutCore.kUsReset) { c[kFpo + 23]++; continue; }
                    if (st == FrozenPageOutCore.kUsFade && UdNoReturn(u)) { RcKeepCancel(u, t); return FpoNoReturnUser(g, u); }   // cancelled, still seen on it: never faded, the lot stays
                    ready = false; wait++;
                    if (st == FrozenPageOutCore.kUsCancel)
                    {
                        bool ok = false;
                        try { if (u.InteractionQueue != null) { u.InteractionQueue.CancelAllInteractions(); ok = true; } } catch (Exception) { }
                        sRcRouteCancel[u] = CbNowUs(); c[kFpo + 21]++;
                        DiagLine("recloud frozen user-cancel lot=0x" + lot.LotId.ToString("X16") + " sim=" + RcSimName(u) + " scope=npc cancel=" + (ok ? "ea" : "none"));
                    }
                    else if (st == FrozenPageOutCore.kUsFade && !sRcRouteFaded.ContainsKey(u))
                    {
                        sRcRouteFaded[u] = true;
                        DiagLine("recloud frozen user-fade lot=0x" + lot.LotId.ToString("X16") + " sim=" + RcSimName(u) + " scope=npc (2 s ceiling)");
                        UdFade(u);
                    }
                }
                if (ready) go.Add(g);
            }
            if (wait > 0) return FrozenPageOutCore.UsersWait(wait);
            foreach (GameObject g in go)
            {
                bool thr = FpoThreaded(g);
                if (FrozenPageOutCore.ResetExcluded(FpoTypeNames(g), thr)) { c[kFpo + 22]++; if (thr) c[kFpoGap2 + 3]++; return FrozenPageOutCore.ExcludedObj(g.GetType().Name); }
                todo.Add(g);
            }
            return null;
        }

        // F step 6: one yield after the scan (its own yield point), one per reset object; why[0] = a refusal, nReset[0] = objects reset
        static IEnumerator<bool> FpoResetIter(Lot lot, List<ulong> vector, string[] why, int[] nReset)
        {
            int[] c = PatchCounters();
            c[kFpo + 27]++;
            List<GameObject> todo = new List<GameObject>();
            string refuse;
            try { refuse = FpoResetScan(lot, vector, todo); }
            catch (Exception x) { refuse = "frozen: reset scan threw " + x.GetType().Name + " (unknown scope)"; }
            yield return true;
            if (refuse != null) { why[0] = refuse; yield break; }
            ulong id = lot.LotId;
            int before = CloudedIc.LotCount(Lo(id), Hi(id));
            foreach (GameObject g in todo)
            {
                if (g.HasBeenDestroyed) continue;
                try { g.SetObjectToReset(); nReset[0]++; c[kFpo + 20]++; }   // synchronous (GameObject.DoRootReset); its Sims reset at their next tick
                catch (Exception x) { why[0] = "frozen: reset threw " + x.GetType().Name + " on " + g.GetType().Name; yield break; }
                yield return true;
            }
            foreach (GameObject g in todo) if (!g.HasBeenDestroyed && FpoBusy(g)) { why[0] = FrozenPageOutCore.StillBusy(g.GetType().Name); c[kFpo + 22]++; yield break; }
            int after = CloudedIc.LotCount(Lo(id), Hi(id));
            if (!FrozenPageOutCore.PostCount(before, after)) { why[0] = FrozenPageOutCore.Grew(before, after); c[kFpo + 22]++; }
            if (nReset[0] > 0) DiagLine("recloud frozen reset lot=0x" + id.ToString("X16") + " objects=" + nReset[0] + " count " + before + " -> " + after);
        }

        // CaArrive / TgHold: a household, selected or unknown-scope Sim comes to a lot that is still in F: the freeze ends, the lot stays live
        // (an NPC is held as for any lot being clouded: Unloading). True = F was cancelled.
        static bool FpoArriveCancel(Lot lot, Sim sim)
        {
            if (lot == null || !FpoInF(lot.LotId)) return false;
            bool player = IsPlayerSim(sim);
            if (!player && !RtOurs(lot.LotId)) return false;   // docs/416 sec. 1: a job of the in-play trigger also ends for an NPC
            PatchCounters()[kFpo + 26]++;
            FpoFCancel(lot.LotId, player ? "household" : "npc arrives (retry)");
            return true;
        }

        // S4 harness op recloud-farrive:<npc|household>[:<lot>|*] (CloudedBornCheck): re-clouds the lot like recloud:<lot> and, between two F steps
        // (or, when F ended in one step, before the first drop slice), sends one Sim to it: a Sim of that kind is asked to visit the lot (queue
        // insert) and the arrival gate is asked directly (TgHold: a household, selected or unknown-scope Sim ends F, an NPC is held as Unloading).
        // Test code only: it picks the Sim by kind on purpose, it never exempts or changes a Sim. Off unless the op is called. Counters 6543 (F), 6544 (D).
        static string FpoArriveOp(string arg)
        {
            string[] p = arg.Split(':');
            int who = FrozenPageOutCore.ArriveWho(p[0]);
            if (who == FrozenPageOutCore.kArriveNone) return "recloud: REFUSED farrive sim kind " + p[0] + " (npc | household)";
            if (!FpoOn()) return "recloud: REFUSED farrive needs kCloudedFrozenPageOut and kCloudedRecloud";
            string r = RcHarnessOp("recloud:" + (p.Length > 1 && p[1].Length > 0 ? p[1] : "*"));
            if (r != null && r.StartsWith("recloud: begun")) { sFpoArriveWho = who; sFpoArriveSteps = 0; }
            return r;
        }

        // S5 harness op recloud-dirty:<lot|*> (* = every born lot): the lot is household-touched for the page-out decision (the repro of the dirty path; the mark of a real touch is FpoDirtyArrive / Run / Poll).
        // Test code only: it changes no Sim and exempts none. Needs the switch.
        static string FpoDirtyOp(string arg)
        {
            ulong id;
            if (!FpoOn()) return "recloud: REFUSED dirty needs kCloudedFrozenPageOut and kCloudedRecloud";
            if (arg == "*")   // every born lot of this session
            {
                foreach (ulong b in new List<ulong>(sRcBorn.Keys)) sFpoDirty[b] = true;
                return "recloud: dirty marked all born lots dirty=" + sFpoDirty.Count;
            }
            if (!RcParse(arg, out id)) return "recloud: REFUSED bad lot id";
            Lot lot = LotManager.GetLot(id);
            if (lot == null) return "recloud: REFUSED dirty lot=0x" + id.ToString("X16") + " not found";
            if (sFpoDirty.ContainsKey(id)) return "recloud: dirty already lot=0x" + id.ToString("X16"); sFpoDirty[id] = true;
            return "recloud: dirty marked lot=0x" + id.ToString("X16") + " dirty=" + sFpoDirty.Count;
        }

        // S6 harness (docs/399 sec. 16): edittown-lottype:<hex|venue>:<CommercialLotSubType> and edittown-lottype-back. The Edit Town UI's own entry: IEditTownModel.ChangeLotType(ulong, ..)
        // (Responder.Instance.EditTownModel, built on first use, also in live mode), the method FpoEtHook.TypeHook swaps, so a mark here proves the hook. Commercial community lots only
        // (the type stays Commercial: no object is removed, deleteInvalidObjects=false), never a household / selected / unknown-scope lot (Household set, active household unknown,
        // the active lot, a household-scope Sim on it, a clouded lot). Test code: it changes no Sim and exempts none. Needs the switch. -back restores the last lot's sub type.
        static ulong sFpoEtLot; static CommercialLotSubType sFpoEtWas = CommercialLotSubType.kCommercialUndefined;
        static string FpoEtOp(string op)
        {
            if (!FpoOn()) return "edittown: REFUSED needs kCloudedFrozenPageOut and kCloudedRecloud";
            bool back = op == "edittown-lottype-back";
            ulong id = 0; CommercialLotSubType to = sFpoEtWas;
            if (back) id = sFpoEtLot;
            else
            {
                string[] p = op.StartsWith("edittown-lottype:") ? op.Substring(17).Split(':') : new string[0];
                if (p.Length != 2) return "edittown: REFUSED want edittown-lottype:<hex|venue>:<CommercialLotSubType> or edittown-lottype-back";
                if (p[0] == "venue") id = RcPickKind("venue"); else if (!RcParse(p[0], out id)) return "edittown: REFUSED bad lot id";
                try { to = (CommercialLotSubType)Enum.Parse(typeof(CommercialLotSubType), p[1], true); } catch (Exception) { return "edittown: REFUSED bad sub type " + p[1]; }
            }
            Lot lot = id != 0 ? LotManager.GetLot(id) : null;
            if (lot == null) return "edittown: REFUSED no lot " + (back ? "to restore" : "found");
            if (Sims3.Gameplay.CAS.Household.ActiveHousehold == null || lot.Household != null || lot == LotManager.ActiveLot || lot.IsWorldLot) return "edittown: REFUSED household, active, world or unknown-scope lot";
            if (lot.LotType != LotType.Commercial || !lot.IsCommunityLot) return "edittown: REFUSED not a commercial community lot";
            if (CbIndex(lot.LotId) >= 0) return "edittown: REFUSED lot is clouded";
            foreach (Sim s in lot.GetObjects<Sim>()) if (IsPlayerSim(s)) return "edittown: REFUSED household-scope Sim on the lot";
            CommercialLotSubType was = lot.CommercialLotSubType;
            bool ok = Sims3.Gameplay.UI.Responder.Instance.EditTownModel.ChangeLotType(lot.LotId, false, LotType.Commercial, to, ResidentialLotSubType.kResidentialUndefined);
            if (!back) { sFpoEtLot = lot.LotId; sFpoEtWas = was; }
            string r = "edittown: lottype lot=0x" + lot.LotId.ToString("X16") + " was=" + was + " to=" + lot.CommercialLotSubType + " ok=" + (ok ? 1 : 0) + " dirty=" + (sFpoDirty.ContainsKey(lot.LotId) ? 1 : 0) + " back=" + (back ? 1 : 0);
            DiagLine(r);
            return r;
        }

        static void FpoArriveRun(bool inF)
        {
            int who = sFpoArriveWho; sFpoArriveWho = 0;
            ulong id = inF ? sFpoItId : sRcSlice != null ? sRcSlice.Id : 0;
            Lot lot = id == 0 ? null : LotManager.GetLot(id);
            Sim sim = lot == null ? null : who == FrozenPageOutCore.kArriveHousehold ? Sim.ActiveActor : TgPickNpc(id);
            if (sim == null) { DiagLine("recloud: farrive REFUSED no " + (who == FrozenPageOutCore.kArriveHousehold ? "household" : "npc") + " sim or lot (id 0x" + id.ToString("X16") + ")"); return; }
            bool queued = false;
            try { queued = sim.InteractionQueue.Add(VisitCommunityLot.Singleton.CreateInstance(lot, sim, new InteractionPriority(InteractionPriorityLevel.High), true, true)); }
            catch (Exception x) { DiagLine("recloud: farrive queue threw " + x.GetType().Name); }
            string gate = TpGateCore.Name(TgHold(sim, lot, "farrive"));
            PatchCounters()[kFpo + (inF ? 30 : 31)]++;
            DiagLine(FrozenPageOutCore.ArriveLine(who, inF, id, queued, gate));
        }
    }
}
