using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Interfaces;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // docs/376 §11.12 GC-11 kCloudedModPlaced (default off, needs cloudedborn): mods see a paged-in lot's objects, spread over ticks.
    // RE (docs/51 §705): NRaas (every assembly's own Common) adds its interactions to world objects once, in its world-load walk
    // (Common.AddAllInteractions(0, full), all objects of its injector types), and later only to objects that reach it through
    // World.OnObjectPlacedInLot (Common.OnObjectPlacedInLot -> InteractionInjectorList.Perform) or kBoughtObject. A born lot is out
    // during that walk, and page-in raises neither event: the native raises world event 0x12 only from the build/buy hand tool
    // [verified, 0xD04C08 is the one World_FireEvent 0x78F2B0 call with 0x12]. So without this, a paged-in lot's objects never get
    // the mods' interactions (a gap against vanilla, not a hitch). After a page-in check finished (CbRunChecks -> CbFinish), the
    // lot's objects (Sims left out; container inventories in) are handed to the mod subscribers of World.OnObjectPlacedInLot, as
    // if just placed: kPerTick objects or kBudgetUs per tick. EA's subscribers are skipped (vanilla never shows them a world-file
    // object), ours and the harness agent's too. NRaas's injector is idempotent (IWasHereDefinition), so an object its world-load
    // walk already saw is unchanged.
    // Household: the active household's home, the active lot, a lot with a household or selected Sim on it, or no active household
    // (unknown scope) gets every object at once, the tick it qualifies (no delay). Nothing here touches a Sim.
    // Lines: "cloudedmodplaced: queued|done lot= objects= handlers= mode=spread|at-once:<why> [ticks= ms-max= throws=] [cut=]" and
    // once a session "cloudedmodplaced: handlers n= [...]". Counters 6048 lots queued, 6049 objects delivered, 6050 lots at once,
    // 6051 subscriber throws.
    public static partial class Fixes
    {
        sealed class MpLot { public ulong Id; public List<ObjectGuid> Objs; public int At, Ticks, Throws, Cut; public double MsMax; public string Mode; }
        static readonly List<MpLot> sMpLots = new List<MpLot>();
        static bool sMpNamed;
        static FieldInfo sMpField;

        static bool MpOn() { return Instantiator.kCloudedModPlaced && ShortcutOn("cloudedborn"); }

        static readonly Dictionary<ulong, string> sMpDone = new Dictionary<ulong, string>();   // lots delivered this session -> mode (first 64, for the check)

        static void MpReset() { sMpLots.Clear(); sMpDone.Clear(); sMpNamed = false; }

        // objects on a lot (Sims left out) that carry an interaction defined in a mod assembly
        static int MpWithMod(Lot lot, out int total)
        {
            total = 0;
            int n = 0;
            string ours = typeof(Fixes).Assembly.GetName().Name;
            foreach (GameObject g in lot.GetObjects<GameObject>())
            {
                if (g == null || g is Sim || g.HasBeenDestroyed || g.Interactions == null) continue;
                total++;
                foreach (InteractionObjectPair p in g.Interactions)
                    if (p != null && p.InteractionDefinition != null && CloudedModPlacedCore.IsModSubscriber(p.InteractionDefinition.GetType().Assembly.GetName().Name, ours)) { n++; break; }
            }
            return n;
        }

        // test-only (queue clouded-modplaced-1207): reflect_call Ts3Fixes.Fixes.CloudedModPlacedCheck(op), one line
        // "cloudedmodplaced: check <op> ok|FAIL ...". Never changes anything.
        //   hh      the active household's home lot has objects with a mod interaction (the mod set injects at all)
        //   verify  every lot delivered this session (first 64): how many carry a mod interaction; ok when at least one delivered lot
        //           does, none is queued any more, and the active household's home never went "spread"
        public static string CloudedModPlacedCheck(string op)
        {
            string line;
            try
            {
                Household ah = Household.ActiveHousehold;
                if (!MpOn()) line = "check " + op + " FAIL off";
                else if (ah == null || ah.LotHome == null) line = "check " + op + " FAIL no active household";
                else if (op == "hh")
                {
                    int total, n = MpWithMod(ah.LotHome, out total);
                    line = "check hh " + (n > 0 ? "ok" : "FAIL") + " lot=0x" + ah.LotHome.LotId.ToString("X16") + " objects=" + total + " with-mod=" + n;
                }
                else if (op == "verify")
                {
                    int lots = 0, lotsMod = 0, objs = 0, objsMod = 0, hhSpread = 0;
                    foreach (KeyValuePair<ulong, string> e in sMpDone)
                    {
                        Lot lot = LotManager.GetLot(e.Key);
                        if (lot == null) continue;
                        if (lot == ah.LotHome && e.Value == "spread") hhSpread++;
                        int total, n = MpWithMod(lot, out total);
                        lots++; objs += total; objsMod += n; if (n > 0) lotsMod++;
                    }
                    bool ok = lotsMod > 0 && sMpLots.Count == 0 && hhSpread == 0;
                    line = "check verify " + (ok ? "ok" : "FAIL") + " lots=" + lots + " lots-with-mod=" + lotsMod + " objects=" + objs + " with-mod=" + objsMod
                        + " queued=" + sMpLots.Count + " hh-spread=" + hhSpread;
                }
                else line = "check " + op + " FAIL unknown op";
            }
            catch (Exception x) { line = "check " + op + " FAIL threw " + x.GetType().Name; }
            line = "cloudedmodplaced: " + line;
            DiagLine(line);
            return line;
        }

        // the mod subscribers of World.OnObjectPlacedInLot now (null when none)
        static List<EventHandler> MpHandlers()
        {
            if (sMpField == null) sMpField = typeof(World).GetField("sOnObjectPlacedInLotEventHandler", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
            EventHandler all = sMpField == null ? null : sMpField.GetValue(null) as EventHandler;
            if (all == null) return null;
            string ours = typeof(Fixes).Assembly.GetName().Name;
            List<EventHandler> mods = null;
            foreach (Delegate d in all.GetInvocationList())
            {
                MethodInfo m = d.Method;
                string asm = m == null || m.DeclaringType == null ? null : m.DeclaringType.Assembly.GetName().Name;
                if (!CloudedModPlacedCore.IsModSubscriber(asm, ours)) continue;
                if (mods == null) mods = new List<EventHandler>();
                mods.Add((EventHandler)d);
            }
            if (mods != null && !sMpNamed)
            {
                sMpNamed = true;
                List<string> names = new List<string>();
                foreach (EventHandler h in mods) names.Add(h.Method.DeclaringType.Assembly.GetName().Name + ":" + h.Method.DeclaringType.Name + "." + h.Method.Name);
                CbDiag("cloudedmodplaced: handlers n=" + mods.Count + " [" + string.Join("; ", names.ToArray()) + "]");
            }
            return mods;
        }

        // CbRunChecks, right after CbFinish: the lot's objects as EA left them after init and the post-load step
        static void MpQueue(ulong id, Lot lot)
        {
            if (!MpOn() || lot == null) return;
            try
            {
                MpLot q = new MpLot(); q.Id = id; q.Objs = new List<ObjectGuid>();
                foreach (GameObject g in lot.GetObjects<GameObject>())
                {
                    if (g == null || g is Sim || g.HasBeenDestroyed) continue;
                    MpAdd(q, g.ObjectId);
                    if (g.Inventory != null)
                        foreach (IGameObject it in g.Inventory.FindAllOfType(typeof(IGameObject)))
                            if (it != null && !(it is Sim)) MpAdd(q, it.ObjectId);
                }
                if (q.Objs.Count == 0) return;
                PatchCounters()[6048]++;
                sMpLots.Add(q);
                List<EventHandler> h = MpHandlers();
                DiagLine(CloudedModPlacedCore.Queued(id, q.Objs.Count, h == null ? 0 : h.Count, q.Cut));
            }
            catch (Exception x) { DiagLine("cloudedmodplaced: queue lot=0x" + id.ToString("X16") + " threw " + x.GetType().Name); }
        }

        static void MpAdd(MpLot q, ObjectGuid g)
        {
            if (q.Objs.Count >= CloudedModPlacedCore.kMaxObjects) { q.Cut++; return; }   // shortcut: per-lot cap, raise if a census lot hits it
            q.Objs.Add(g);
        }

        // household rule for one lot (CloudedModPlacedCore.AtOnce); null = may be spread
        static string MpAtOnce(Lot lot)
        {
            if (!GameStates.IsLiveState) return "not-live";
            Household ah = Household.ActiveHousehold;
            bool simOn = false;
            if (lot != null)
                foreach (Sim s in lot.GetSims()) if (s != null && IsPlayerSim(s)) { simOn = true; break; }
            return CloudedModPlacedCore.AtOnce(ah != null, lot != null && ah != null && lot.Household == ah, lot != null && lot == LotManager.ActiveLot, simOn);
        }

        // CbStep, once a tick: the head lot's next objects (all of them for a household-rule lot)
        static void MpStep()
        {
            if (sMpLots.Count == 0) return;
            if (!MpOn()) { sMpLots.Clear(); return; }
            List<EventHandler> h = MpHandlers();
            if (h == null) { sMpLots.Clear(); return; }   // no mod subscriber (yet): nothing to show them
            long t0 = CbNowUs();
            int done = 0;
            while (sMpLots.Count > 0)
            {
                MpLot q = sMpLots[0];
                Lot lot = LotManager.GetLot(q.Id);
                string why = MpAtOnce(lot);
                if (why != null && q.Mode == null) { q.Mode = "at-once:" + why; PatchCounters()[6050]++; }
                bool atOnce = why != null;
                long l0 = CbNowUs();
                while (q.At < q.Objs.Count && CloudedModPlacedCore.Take(atOnce, done, CbNowUs() - t0))
                {
                    ObjectGuid g = q.Objs[q.At++];
                    GameObject o = GameObject.GetObject(g);
                    if (o == null || o.HasBeenDestroyed) continue;
                    World.OnObjectPlacedInLotEventArgs a = new World.OnObjectPlacedInLotEventArgs(g.Value, q.Id);
                    foreach (EventHandler e in h)
                        try { e(typeof(World), a); }
                        catch (Exception) { q.Throws++; PatchCounters()[6051]++; }
                    PatchCounters()[6049]++;
                    done++;
                }
                q.Ticks++;
                double ms = (CbNowUs() - l0) / 1000.0;
                if (ms > q.MsMax) q.MsMax = ms;
                if (q.At < q.Objs.Count) return;   // budget spent: this lot goes on next tick
                sMpLots.RemoveAt(0);
                if (sMpDone.Count < 64) sMpDone[q.Id] = q.Mode ?? "spread";
                DiagLine(CloudedModPlacedCore.Done(q.Id, q.Objs.Count, h.Count, q.Mode ?? "spread", q.Ticks, q.MsMax, q.Throws, q.Cut));
                if (!atOnce) return;   // a spread lot ends its tick; an at-once lot lets the next lot start
            }
        }
    }
}
