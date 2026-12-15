using System;
using System.Collections.Generic;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    public delegate SimDescription FarFindMiss(ulong simDescriptionId);

    // FX-1 version 2 (docs/385 §3): far-Sim's answer to an unload take.
    public enum FarTake { NotAvailable = 0, Taken = 1, Pending = 2, Refused = 3 }

    // FX-1 far call surface, version 2 (docs/900; v2 adds the unload take of docs/385 §3, decisions §15, review changes §15.1). One public class for callers
    // outside ts3fixes (Atlas, the clouded-load lane); every call forwards to code that exists and adds no rule.
    // Off unless ts3native.ini has [Far] Surface=1. No call throws; "not available" is 0, false or FarScope.Unknown, and a
    // caller treats Unknown as household: such an item is never far.
    // Threads: Version, TraceFormat, ReportVersionMismatch and EvalSim (recorded inputs only) on any thread; every other
    // call on the sim thread.
    public static class FarSurface
    {
        public static int Version(out int fs, out int fo) { return Fixes.FxVersion(out fs, out fo); }
        public static FarScope ScopeOfSim(ulong simId) { return Fixes.FxScopeOfSim(simId); }
        // For a caller that holds the description (a stored or store-evicted Sim no household lists): getters only.
        public static FarScope ScopeOfDesc(SimDescription desc) { return Fixes.FxScopeOfDesc(desc); }
        public static FarScope ScopeOfLot(ulong lotId) { return Fixes.FxScopeOfLot(lotId); }
        public static FarScope ScopeOfObject(ulong objectId) { return Fixes.FxScopeOfObject(objectId); }
        public static ulong ScopeGeneration() { return Fixes.FxScopeGeneration(); }
        public static bool EvalSim(ref FarSimSnap snap, ulong worldSeed, long fromTick, long toTick, FarSimModel.IInputs inputs, FarSimModel.Cfg cfg, out FarSimAnswer answer)
        {
            return Fixes.FxEvalSim(ref snap, worldSeed, fromTick, toTick, inputs, cfg, out answer);
        }
        public static bool AdvanceObject(string classKey, int phase, long t0, long now, ulong seed, FarObjEvent[] history, out int newPhase, List<FarObjEvent> events)
        {
            newPhase = phase;
            return Fixes.FxNotBuilt(true);  // no object model with phases exists (Q7)
        }
        // Version 1 parks and releases nothing: a park under FO's owner tag without FO's state would freeze far timers
        // instead of computing them (review 2026-12-03). FO-4 owns the first real park.
        public static bool FarParkLot(ulong lotId) { return Fixes.FxNotBuilt(true); }
        public static bool FarReleaseLot(ulong lotId) { return Fixes.FxNotBuilt(true); }
        public static bool FarIsLotParked(ulong lotId) { return Fixes.FxRead(FarSurfaceCore.RowLotParked, lotId); }
        public static bool FarIsSimHeld(ulong simId) { return Fixes.FxRead(FarSurfaceCore.RowSimHeld, simId); }
        public static ulong WorldSeed() { Fixes.FxNotBuilt(true); return 0; }  // no sidecar yet (Q10)
        public static int SaveOrderRegister(int order, FarSavePre pre, FarSavePost post) { Fixes.FxNotBuilt(true); return 0; }  // no FarSave hub (Q11)
        public static bool FindMissRegister(FarFindMiss fn) { return Fixes.FxNotBuilt(true); }  // Q12: SimDescription.Find stays the game's
        public static int TraceFormat() { return FarSimRecord.kFormat; }  // DT-1 farrec line / trace hash format (Q13)
        public static bool Unregister(int handle) { return Fixes.FxNotBuilt(true); }  // nothing can be registered in version 1
        public static void ReportVersionMismatch(int surface, int fs, int fo) { Fixes.FxMismatch(surface, fs, fo); }
        // Version 2 (docs/385 §3, unloaddesimfar): far-Sim takes a non-household Sim off a lot before that lot unloads.
        // reason: 1 born, 2 recloud, 3 street, 4 tile. Pending = EA fade-and-destroy started, the Sim becomes a far T4 record
        // with no placeholder once gone; Refused: refuse = UnloadDesimCore.kRef* (scope, excl, age-career, seen, stub-owns).
        public static FarTake TakeForUnload(Sim s, ulong areaLotId, int reason, out int refuse) { return Fixes.FxTakeForUnload(s, areaLotId, reason, out refuse); }
        // True when no Sim taken for areaLotId is still pending. pending = Sims still in flight.
        public static bool UnloadConfirmed(ulong areaLotId, out int pending) { return Fixes.FxUnloadConfirmed(areaLotId, out pending); }
        // The unload was dropped: the lot no longer waits on its takes; Sims already fading still end far.
        public static void UnloadCancelled(ulong areaLotId) { Fixes.FxUnloadCancelled(areaLotId); }
    }

    // The bodies. Counters [5142-5149] (docs/900 §10): calls answered, calls "not available", park refusals by scope
    // (0 in version 1: no park), callbacks registered (0), callbacks dropped (0), wrong-thread calls, version mismatches
    // reported by a caller, errors (must be 0).
    public static partial class Fixes
    {
        const int kFx = 5142, kFxOp = 56;
        static int sFxOn = -1;  // [Far] Surface, asked once a session on the sim thread (question 16); an older ts3native answers false
        static bool sFxWorld;
        static int sFxLines;
        static uint sFxPausedCalls;
        static readonly FarSurfaceCore.Mirror sFxMirror = new FarSurfaceCore.Mirror();
        static readonly FarSurfaceCore.Send sFxSend = delegate(int code, uint value, int arg) { return DiagSend(kFxOp, value, (ushort)(code | arg << 8)); };

        static bool FxSurface(bool onSim)
        {
            if (sFxOn < 0)
            {
                if (!onSim) return false;  // not asked yet and this thread may not ask
                try { sFxOn = HcWould(sYieldProbe, 16) ? 1 : 0; } catch (Exception) { sFxOn = 0; }
            }
            return sFxOn == 1;
        }

        // docs/900 §4. sim: the call needs the sim thread and a loaded world; sw: its owning switch or null.
        static bool FxGate(bool sim, string sw)
        {
            bool onSim = OnSimThread();
            return FarSurfaceCore.Gate(FxSurface(onSim), sim, onSim, !sim || !onSim || (sFxWorld && !GameStates.IsWorldShuttingDown), sw == null || (onSim && ShortcutOn(sw))) == FarSurfaceCore.Ok;
        }

        static void FxCounters()
        {
            int[] c = PatchCounters();
            for (int i = 0; i < FarSurfaceCore.kCounters; i++) c[kFx + i] = FarSurfaceCore.N[i];
        }

        static void FxError(string call, Exception e)
        {
            FarSurfaceCore.Count(FarSurfaceCore.CErrors);
            try { if (OnSimThread() && sFxLines++ < 8) DiagLine("far surface: error " + e.GetType().Name + " in " + call); } catch (Exception) { }
        }

        static bool FxStale() { return PlumbBob.SelectedActor == null || Household.ActiveHousehold == null; }

        static FarSurfaceCore.Key FxKey()
        {
            FarSurfaceCore.Key k = new FarSurfaceCore.Key();
            k.Tick = SimClock.CurrentTicks; k.LotGen = LotHubCore.LotEvents; k.WorldGen = LotHubCore.WorldGen; k.SwGen = FarSwGen();
            Sim sel = PlumbBob.SelectedActor;
            SimDescription sd = sel == null ? null : sel.SimDescription;
            Household hh = Household.ActiveHousehold;
            k.Sel = sd == null ? 0 : sd.SimDescriptionId;
            k.Hh = hh == null ? 0 : hh.HouseholdId;
            return k;
        }

        // One answer into the native mirror (docs/900 §9): keyed, never pushed while paused, a failure only leaves native at 0.
        static void FxMirror(int kind, ulong id, int value)
        {
            if (sFxMirror.Dead) return;
            try { FarSurfaceCore.Key k = FxKey(); sFxMirror.Push(FarHubPaused(), ref k, kind, id, value, sFxSend); } catch (Exception) { }
        }

        static FarScope FxAnswer(int kind, ulong id, FarScope s)
        {
            FarSurfaceCore.Count(FarSurfaceCore.CAnswered);
            FxMirror(kind, id, (int)s);
            FxCounters();
            return s;
        }

        // docs/900 §6 rows 2-8: IsPlayerDesc and IsPlayerSim split by reason. Getters only, so nothing is looked up,
        // instantiated or loaded. The last line keeps the §6 invariant: Other only when both predicates say NPC.
        static FarScope FxDescScope(SimDescription d)
        {
            bool stale = FxStale();
            if (d == null) return FarSurfaceCore.SimScope(stale, false, false, false, false, false);
            Household h = d.Household;
            Sim c = d.CreatedSim;
            bool gone = c != null && c.HasBeenDestroyed;
            FarScope s = FarSurfaceCore.SimScope(stale, true, h != null, c != null && c == PlumbBob.SelectedActor,
                (h != null && h == Household.ActiveHousehold) || (c != null && !gone && c.IsSelectable), gone);
            return s == FarScope.Other && (IsPlayerDesc(d) || (c != null && IsPlayerSim(c))) ? FarScope.Unknown : s;
        }

        // The description with this id among the households in memory. Our own walk, never SimDescription.Find: that
        // call may be answered by another owner (docs/359, Atlas MH-5) and could load a stored Sim back in.
        // shortcut: walks every household's member list per call; an index needs an owner for Find first (docs/900 §14 Q12).
        static SimDescription FxLoadedDesc(ulong id)
        {
            if (Household.sHouseholdList == null) return null;
            foreach (Household h in Household.sHouseholdList)
            {
                if (h == null) continue;
                List<SimDescription> l = h.AllSimDescriptions;
                if (l == null) continue;
                foreach (SimDescription d in l) if (d != null && d.SimDescriptionId == id) return d;
            }
            return null;
        }

        static FarScope FxLot(Lot lot)
        {
            bool known = lot != null && !lot.HasBeenDestroyed;
            return FarSurfaceCore.LotScope(known, FxStale(), known && FarLotExempt(lot));
        }

        internal static int FxVersion(out int fs, out int fo)
        {
            fs = fo = 0;
            if (!FxGate(false, null)) return 0;
            fs = FarSimModel.kModelVersion;  // fo stays 0 until the object model has a version constant (Q8)
            FarSurfaceCore.Count(FarSurfaceCore.CAnswered);
            return FarSurfaceCore.kSurfaceVersion;
        }

        internal static FarScope FxScopeOfSim(ulong simId)
        {
            if (!FxGate(true, null)) return FarScope.Unknown;
            try { return FxAnswer(FarSurfaceCore.RowSim, simId, simId == 0 ? FarScope.Unknown : FxDescScope(FxLoadedDesc(simId))); }
            catch (Exception e) { FxError("ScopeOfSim", e); return FarScope.Unknown; }
        }

        internal static FarScope FxScopeOfDesc(SimDescription d)
        {
            if (!FxGate(true, null)) return FarScope.Unknown;
            try
            {
                FarScope s = FxDescScope(d);
                ulong id = d == null ? 0 : d.SimDescriptionId;
                if (id != 0) return FxAnswer(FarSurfaceCore.RowSim, id, s);
                FarSurfaceCore.Count(FarSurfaceCore.CAnswered);
                return s;
            }
            catch (Exception e) { FxError("ScopeOfDesc", e); return FarScope.Unknown; }
        }

        internal static FarScope FxScopeOfLot(ulong lotId)
        {
            if (!FxGate(true, null)) return FarScope.Unknown;
            try { return FxAnswer(FarSurfaceCore.RowLot, lotId, lotId == 0 ? FarScope.Unknown : FxLot(LotManager.GetLot(lotId))); }
            catch (Exception e) { FxError("ScopeOfLot", e); return FarScope.Unknown; }
        }

        internal static FarScope FxScopeOfObject(ulong objectId)
        {
            if (!FxGate(true, null)) return FarScope.Unknown;
            try
            {
                GameObject o = objectId == 0 ? null : GameObject.GetObject<GameObject>(new ObjectGuid(objectId));
                return FxAnswer(FarSurfaceCore.RowObject, objectId, FarSurfaceCore.ObjectScope(o == null || o.HasBeenDestroyed ? FarScope.Unknown : FxLot(o.LotCurrent)));
            }
            catch (Exception e) { FxError("ScopeOfObject", e); return FarScope.Unknown; }
        }

        internal static ulong FxScopeGeneration()
        {
            if (!FxGate(true, null)) return 0;
            try
            {
                FarSurfaceCore.Key k = FxKey();
                FarSurfaceCore.Count(FarSurfaceCore.CAnswered);
                return FarSurfaceCore.Generation(ref k, FarHubPaused() ? ++sFxPausedCalls : 0);
            }
            catch (Exception e) { FxError("ScopeGeneration", e); return 0; }
        }

        internal static bool FxEvalSim(ref FarSimSnap snap, ulong worldSeed, long fromTick, long toTick, FarSimModel.IInputs inputs, FarSimModel.Cfg cfg, out FarSimAnswer answer)
        {
            answer = new FarSimAnswer();
            try
            {
                if (!FxGate(false, null)) return false;
                int r = FarSurfaceCore.EvalSim(ref snap, worldSeed, fromTick, toTick, inputs, cfg, OnSimThread(), out answer);
                FarSurfaceCore.Count(r == FarSurfaceCore.EvOk ? FarSurfaceCore.CAnswered : r == FarSurfaceCore.EvLiveOffThread ? FarSurfaceCore.CWrongThread : FarSurfaceCore.CNotAvail);
                return r == FarSurfaceCore.EvOk;
            }
            catch (Exception e) { answer = new FarSimAnswer(); FxError("EvalSim", e); return false; }  // a throw of the caller's IInputs lands here too (§5)
        }

        // The read-only FarHold calls (10, 11), owned by farhold.
        internal static bool FxRead(int kind, ulong id)
        {
            if (!FxGate(true, "farhold")) return false;
            try
            {
                bool r = kind == FarSurfaceCore.RowLotParked ? FarIsLotParked(id) : FarIsSimHeld(id);
                FarSurfaceCore.Count(FarSurfaceCore.CAnswered);
                FxMirror(kind, id, r ? 1 : 0);
                FxCounters();
                return r;
            }
            catch (Exception e) { FxError("FarHold read", e); return false; }
        }

        // A call whose target is not built: "not available", counted when the surface is on.
        internal static bool FxNotBuilt(bool sim)
        {
            if (FxGate(sim, null)) FarSurfaceCore.Count(FarSurfaceCore.CNotAvail);
            return false;
        }

        internal static void FxMismatch(int surface, int fs, int fo)
        {
            try
            {
                if (!FxGate(false, null)) return;
                FarSurfaceCore.Count(FarSurfaceCore.CMismatch);
                if (OnSimThread() && sFxLines++ < 8) DiagLine("far surface: caller reports version mismatch, caller surface " + surface + " fs " + fs + " fo " + fo + ", ours " + FarSurfaceCore.kSurfaceVersion + " / " + FarSimModel.kModelVersion + " / 0");
            }
            catch (Exception) { FarSurfaceCore.Count(FarSurfaceCore.CErrors); }
        }

        // World load / quit, from DiagWorldLoad / DiagWorldQuit (sim thread). Surface=0: one question per session, no line.
        public static void FarSurfaceWorld(bool load)
        {
            try
            {
                sFxWorld = load;
                if (!FxSurface(true)) return;
                if (load) DiagLine("far surface v" + FarSurfaceCore.kSurfaceVersion + " on, models fs=" + FarSimModel.kModelVersion + " fo=0");
                else { sFxMirror.Drop(sFxSend); DiagLine("far surface: quit callbacks=" + FarSurfaceCore.Registrations); }
                FxCounters();
            }
            catch (Exception) { }
        }

        // Harness entry (reflect_call), diagnostics only, never called by the game: every call once, one read-back line.
        public static string FarSurfaceDiag(string what)
        {
            string r;
            try
            {
                int fs, fo, v = FarSurface.Version(out fs, out fo);
                Sim sel = PlumbBob.SelectedActor;
                Household hh = Household.ActiveHousehold;
                SimDescription sd = sel == null ? null : sel.SimDescription;
                ulong selId = sd == null ? 0 : sd.SimDescriptionId, home = hh == null || hh.LotHome == null ? 0 : hh.LotHome.LotId;
                FarScope hhSim = FarSurface.ScopeOfDesc(sd), other = FarScope.Unknown;  // a one-Sim household: the selected Sim by its description
                int npcs = 0, npcOther = 0, lots = 0, lotOther = 0;
                if (hh != null) foreach (SimDescription d in hh.AllSimDescriptions) if (d != sd) { hhSim = FarSurface.ScopeOfSim(d.SimDescriptionId); break; }
                foreach (Sim s in LotManager.Actors)
                {
                    if (s == null || s.SimDescription == null || IsPlayerSim(s) || npcs >= 8) continue;
                    npcs++;
                    other = FarSurface.ScopeOfDesc(s.SimDescription);
                    if (other == FarScope.Other && FarSurface.ScopeOfSim(s.SimDescription.SimDescriptionId) == FarScope.Other) npcOther++;
                }
                foreach (Lot lot in LotManager.AllLots) { lots++; FarScope ls = FarSurface.ScopeOfLot(lot.LotId); if (ls != FarScope.Household && ls != FarScope.Unknown) lotOther++; }
                FarSimSnap snap = new FarSimSnap(); snap.Id = selId; snap.Home = home; snap.Seed = 1;
                FarSimAnswer a;
                int np; ulong g1 = FarSurface.ScopeGeneration();
                r = "v " + v + " fs " + fs + " fo " + fo + ", selected " + FarSurface.ScopeOfSim(selId) + ", household " + hhSim + ", gone id " + FarSurface.ScopeOfSim(ulong.MaxValue)
                    + ", npc " + npcOther + "/" + npcs + " Other, lots " + lots + " not-household-or-unknown " + lotOther + ", home lot " + FarSurface.ScopeOfLot(home) + ", object " + FarSurface.ScopeOfObject(sel == null ? 0 : sel.ObjectId.Value)
                    + ", generation " + (g1 != 0 ? "set" : "0") + ", eval no inputs " +FarSurface.EvalSim(ref snap, 0, 0, 0, null, null, out a) + ", advance " + FarSurface.AdvanceObject("", 0, 0, 0, 0, null, out np, null)
                    + ", park home " + FarSurface.FarParkLot(home) + ", release " + FarSurface.FarReleaseLot(home) + ", parked " + FarSurface.FarIsLotParked(home) + ", held " + FarSurface.FarIsSimHeld(selId)
                    + ", seed " + FarSurface.WorldSeed() + ", save " + FarSurface.SaveOrderRegister(0, null, null) + ", miss " + FarSurface.FindMissRegister(null) + ", trace " + FarSurface.TraceFormat() + ", unregister " + FarSurface.Unregister(1);
                if (what == "mismatch") FarSurface.ReportVersionMismatch(0, 0, 0);
            }
            catch (Exception e) { FarSurfaceCore.Count(FarSurfaceCore.CErrors); r = "error " + e.GetType().Name; }
            FxCounters();
            int[] n = FarSurfaceCore.N;
            // two lines: one DiagLine carries at most 470 characters
            r = "far surface: check " + what + ": on " + sFxOn + ", " + r;
            string counts = "far surface: counts " + what + ": mirror generations " + sFxMirror.Generations + " rows " + sFxMirror.Rows + " drops " + sFxMirror.Drops + " dead " + sFxMirror.Dead
                + "; answered " + n[0] + ", not available " + n[1] + ", park refused " + n[2] + ", callbacks " + n[3] + ", dropped " + n[4] + ", wrong thread " + n[5] + ", mismatches " + n[6] + ", errors " + n[7];
            DiagLine(r);
            DiagLine(counts);
            return r + "; " + counts;
        }
    }
}
