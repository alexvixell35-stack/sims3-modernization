using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // NRaas compat shims under far-Sim and clouding (docs/386 L2-L4, docs/891 F3). Our side only: hooks by name on the mod's
    // methods through CompatResolve (rows StuckReset / InspectPass, CompatResolveCore.cs); the mod's files are never changed.
    // Not loaded = no hook (no-op). Switches default off: overwatchshim (L2 + L3), storyprogressionshim (L4).
    // Household / selected / unknown scope: the mod's own body (HouseholdExempt / IsPlayerDesc). Counters 9232-9235
    // (docs/registry.md fixes-9232); the log lines are capped samples.
    public static partial class Fixes
    {
        // 9232 overwatch-stuck skips, 9233 household Sim our park holds at a StuckCheck (must be 0), 9234 sp-inspect clouded
        // passes, 9235 clouded inspections kept for a household / unknown-scope mover
        const int kNcStuck = 9232, kNcStuckHh = 9233, kNcInspect = 9234, kNcInspectHh = 9235;
        static int sNcLines;
        static void NcLog(string s) { if (sNcLines++ < 64) { ShortcutLog(s); CbDiag(s); } }

        // L3: true = skip Overwatch's reset of this Sim (StuckCheck.cs:145 ResetTask.Perform).
        static bool NcStuckSkip(Sim sim)
        {
            bool on = ShortcutOn("overwatchshim");
            if (!on) return false;
            bool player, parked;
            try
            {
                player = sim == null || HouseholdExempt(sim);
                Sim held;
                parked = !player && sim.SimDescription != null
                    && ((sFpSims.TryGetValue(sim.SimDescription.SimDescriptionId, out held) && held == sim) || FarIsSimHeld(sim.ObjectId.Value));
            }
            catch (Exception) { return false; }  // unreadable: the mod's reset
            if (player && sim != null)
            {
                Sim held;
                bool heldHh = sim.SimDescription != null && sFpSims.TryGetValue(sim.SimDescription.SimDescriptionId, out held) && held == sim;
                if (heldHh) NcLog("nraas-compat: overwatch-stuck household-parked sim=" + sim.FullName + " hh=" + (++PatchCounters()[kNcStuckHh]));  // must stay 0
            }
            if (!NraasCompatCore.StuckSkip(on, player, parked)) return false;
            NcLog("nraas-compat: overwatch-stuck skip sim=" + sim.FullName + " n=" + (++PatchCounters()[kNcStuck]));
            return true;
        }

        // L4: true = SP's PassesHomeInspection passes for this clouded target lot without the object walk.
        static bool NcInspectPass(Lot lot, ICollection<SimDescription> sims)
        {
            bool on = ShortcutOn("storyprogressionshim");
            if (!on || lot == null) return false;
            bool clouded, anyPlayer = sims == null;
            try
            {
                clouded = CbIndex(lot.LotId) >= 0;
                if (sims != null) foreach (SimDescription d in sims) if (IsPlayerDesc(d)) { anyPlayer = true; break; }
            }
            catch (Exception) { return false; }  // unreadable: the mod's body
            if (clouded && anyPlayer) { PatchCounters()[kNcInspectHh]++; return false; }  // counted only (household moves keep the mod's inspection)
            if (!NraasCompatCore.InspectPass(on, clouded, anyPlayer)) return false;
            NcLog("nraas-compat: sp-inspect clouded-pass lot=0x" + lot.LotId.ToString("X16") + " n=" + (++PatchCounters()[kNcInspect]) + " hh=" + PatchCounters()[kNcInspectHh]);
            return true;
        }

        // Harness check (repros nraas-compat-*, docs/386 §12.5), test tooling: reflect_call only. Acts only on NPCs (HouseholdExempt /
        // IsPlayerDesc refused). status: read-back; stuck: Overwatch's own StuckCheck+ResetTask.Perform on one Sim our T3 park
        // holds; parked: is that Sim still held where it was; inspect: SP's own ManagerLot.PassesHomeInspection on a clouded lot
        // for one NPC mover.
        static Sim sNcTestSim; static Vector3 sNcTestPos;
        public static string NraasCompatCheck(string op)
        {
            try
            {
                int[] k = PatchCounters();
                Type ow = NcType("NRaas.OverwatchSpace.Alarms.StuckCheck+ResetTask"), sp = NcType("NRaas.StoryProgression");
                if (op == "status")
                {
                    int held = 0, clouded = 0;
                    foreach (Sim s in sFpSims.Values) if (s != null && !HouseholdExempt(s)) held++;
                    foreach (Lot l in LotManager.AllLots) if (l != null && CbIndex(l.LotId) >= 0) clouded++;
                    return "nraas-compat: status ow=" + (ow != null) + " sp=" + (sp != null) + " owshim=" + ShortcutOn("overwatchshim") + " spshim="
                        + ShortcutOn("storyprogressionshim") + " held=" + held + " clouded=" + clouded + " actors=" + LotManager.Actors.Count
                        + " c=" + k[kNcStuck] + "/" + k[kNcStuckHh] + "/" + k[kNcInspect] + "/" + k[kNcInspectHh];
                }
                if (op == "stuck")
                {
                    if (ow == null) return "nraas-compat: stuck no-overwatch";
                    sNcTestSim = null;
                    foreach (Sim s in sFpSims.Values) if (s != null && !s.HasBeenDestroyed && !HouseholdExempt(s)) { sNcTestSim = s; break; }
                    if (sNcTestSim == null) return "nraas-compat: stuck none";
                    sNcTestPos = sNcTestSim.Position;
                    ow.GetMethod("Perform", new Type[] { typeof(Sim), typeof(Vector3), typeof(string) }).Invoke(null, new object[] { sNcTestSim, sNcTestPos, "Stationary" });
                    return "nraas-compat: stuck sim=" + sNcTestSim.FullName + " invoked=True c=" + k[kNcStuck];
                }
                if (op == "parked")
                {
                    Sim s = sNcTestSim, h;
                    if (s == null) return "nraas-compat: parked none";
                    bool held = s.SimDescription != null && sFpSims.TryGetValue(s.SimDescription.SimDescriptionId, out h) && h == s;
                    bool moved = s.HasBeenDestroyed || (s.Position - sNcTestPos).LengthSqr() > 1f;
                    return "nraas-compat: parked sim=" + s.FullName + " held=" + held + " moved=" + moved;
                }
                if (op == "inspect")
                {
                    if (sp == null) return "nraas-compat: inspect no-sp";
                    Lot lot = null; SimDescription mover = null;
                    foreach (Lot l in LotManager.AllLots) if (l != null && l.IsResidentialLot && CbIndex(l.LotId) >= 0) { lot = l; break; }
                    foreach (Sim s in sFpSims.Values) if (s != null && s.SimDescription != null && !IsPlayerDesc(s.SimDescription)) { mover = s.SimDescription; break; }
                    if (mover == null) foreach (Sim s in LotManager.Actors) if (s != null && s.SimDescription != null && !IsPlayerDesc(s.SimDescription)) { mover = s.SimDescription; break; }
                    if (lot == null || mover == null) return "nraas-compat: inspect none lot=" + (lot != null) + " mover=" + (mover != null);
                    object main = sp.GetProperty("Main").GetValue(null, null), lots = main.GetType().GetProperty("Lots").GetValue(main, null);
                    System.Reflection.MethodInfo pm = null;
                    foreach (System.Reflection.MethodInfo m in lots.GetType().GetMethods()) if (m.Name == "PassesHomeInspection" && m.GetParameters().Length == 4) pm = m;
                    int before = k[kNcInspect];
                    object r;
                    try { r = pm.Invoke(lots, new object[] { null, lot, new List<SimDescription> { mover }, Enum.ToObject(pm.GetParameters()[3].ParameterType, 0) }); }
                    catch (Exception e) { r = "threw:" + (e.InnerException ?? e).GetType().Name; }  // the mod's body with no stats object (off arm)
                    return "nraas-compat: inspect lot=0x" + lot.LotId.ToString("X16") + " result=" + r + " hooked=" + (k[kNcInspect] > before);
                }
                return "nraas-compat: unknown op " + op;
            }
            catch (Exception e) { return "nraas-compat: " + op + " error " + e.GetType().Name + ": " + e.Message; }
        }
        static Type NcType(string name)
        {
            foreach (System.Reflection.Assembly a in AppDomain.CurrentDomain.GetAssemblies()) { Type t = a.GetType(name, false); if (t != null) return t; }
            return null;
        }
    }
}
