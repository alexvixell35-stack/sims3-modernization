using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Objects.Vehicles;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // motivemobilerefill_force (repro motivemobilerefill-force, docs/2525): test set-up only.
    //   {op: "setup"}: EA's Motive Mobile out of the world (GlobalFunctions.CreateObject("CarMotiveMobile"), as EA's reward does)
    //     and an instantiated NPC adult (not the active household, not a service Sim) whose listed motives
    //     (CarMotiveMobile.kCommoditiesToUpdate) are set to -50; the counters are noted.
    //   {op: "trigger"}: EA's protected CarMotiveMobile.OnCarEntered(npc) (the fix's hook when on at load), the listed motives
    //     read, then undone: EA's FreezeSelectedMotives(npc, false) and RemoveMotiveUpdateAlarm, the van destroyed, the NPC's
    //     motives set back to what they were before setup.
    //   {op: "read"}: the line: how many listed motives jumped to their maximum, how many kept -50, counter deltas.
    public static partial class Handlers
    {
        delegate void MmfEnterFn(Sim s);
        delegate void MmfFreezeFn(Sim s, bool freeze);
        static void RegisterForceMotiveMobileRefill() { Dispatcher.Register("motivemobilerefill_force", ForceMotiveMobileRefill); }

        static Sim sMmfSim;
        static CarMotiveMobile sMmfVan;
        static CommodityKind[] sMmfKinds;
        static float[] sMmfBefore;
        static int[] sMmfBase;
        static int sMmfMaxed, sMmfKept;
        static bool sMmfRan;
        static readonly int[] kMmfSlots = { 14090, 13320, 13322 };
        static readonly string[] kMmfNames = { "would", "fixed", "errors" };
        const BindingFlags kMmfAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        static object ForceMotiveMobileRefill(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup")
            {
                MmfUndo();
                FieldInfo kf = typeof(CarMotiveMobile).GetField("kCommoditiesToUpdate", kMmfAll);
                sMmfKinds = kf == null ? null : kf.GetValue(null) as CommodityKind[];
                if (sMmfKinds == null || sMmfKinds.Length == 0) throw new McpException("motivemobilerefill_force setup: CarMotiveMobile.kCommoditiesToUpdate not found");
                sMmfSim = null;
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                {
                    if (s == null || s.HasBeenDestroyed || s.SimDescription == null || s.Household == Household.ActiveHousehold || s.IsPet) continue;
                    if (!s.SimDescription.YoungAdultOrAdult || s.Household == null || s.Household.IsServiceNpcHousehold || s.Motives == null || s.CarryingChildPosture != null) continue;
                    sMmfSim = s;
                    break;
                }
                if (sMmfSim == null) throw new McpException("motivemobilerefill_force setup: no instantiated NPC adult in the world");
                foreach (ProductVersion v in Enum.GetValues(typeof(ProductVersion)))
                {
                    try { sMmfVan = GlobalFunctions.CreateObject("CarMotiveMobile", v, Vector3.OutOfWorld, 0, Vector3.UnitZ, null, null) as CarMotiveMobile; }
                    catch (Exception) { sMmfVan = null; }
                    if (sMmfVan != null) break;
                }
                if (sMmfVan == null) throw new McpException("motivemobilerefill_force setup: CarMotiveMobile could not be created (its pack not loaded)");
                sMmfBefore = new float[sMmfKinds.Length];
                for (int i = 0; i < sMmfKinds.Length; i++)
                {
                    Motive m = sMmfSim.Motives.GetMotive(sMmfKinds[i]);
                    sMmfBefore[i] = m == null ? float.NaN : m.Value;
                    if (m != null) m.Value = -50f;
                }
                int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
                if (c == null || c.Length <= 14090) throw new McpException("motivemobilerefill_force setup: ts3fixes counters missing or too short");
                sMmfBase = new int[kMmfSlots.Length];
                for (int i = 0; i < kMmfSlots.Length; i++) sMmfBase[i] = c[kMmfSlots[i]];
                sMmfRan = false;
                r["sim"] = sMmfSim.FullName;
                r["motives"] = sMmfKinds.Length;
                return r;
            }
            if (op == "trigger")
            {
                if (sMmfSim == null || sMmfVan == null) throw new McpException("motivemobilerefill_force trigger: no setup");
                MethodInfo enter = typeof(CarMotiveMobile).GetMethod("OnCarEntered", kMmfAll, null, new Type[] { typeof(Sim) }, null);
                if (enter == null) throw new McpException("motivemobilerefill_force trigger: OnCarEntered not found");
                try { ((MmfEnterFn)Delegate.CreateDelegate(typeof(MmfEnterFn), sMmfVan, enter))(sMmfSim); }  // bind-ok: concrete; hooked, so Invoke would throw
                finally
                {
                    sMmfMaxed = sMmfKept = 0;
                    for (int i = 0; i < sMmfKinds.Length; i++)
                    {
                        Motive m = sMmfSim.Motives.GetMotive(sMmfKinds[i]);
                        if (m == null || m.Tuning == null) continue;
                        if (m.Value >= m.Tuning.Max - 0.01f) sMmfMaxed++;
                        else if (Math.Abs(m.Value + 50f) < 1f) sMmfKept++;
                    }
                    MmfUndo();
                }
                sMmfRan = true;
                r["maxed"] = sMmfMaxed;
                r["kept"] = sMmfKept;
                return r;
            }
            if (op != "read") throw new McpException("motivemobilerefill_force: op must be setup, trigger or read");
            if (!sMmfRan || sMmfBase == null) throw new McpException("motivemobilerefill_force read: no trigger since setup");
            bool? on = ModOn("motivemobilerefill");
            int[] cc = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            string deltas = "";
            for (int i = 0; i < kMmfSlots.Length; i++)
            {
                int d = cc[kMmfSlots[i]] - sMmfBase[i];
                r[kMmfNames[i]] = d;
                deltas += ", " + kMmfNames[i] + " +" + d;
            }
            string verdict = sMmfMaxed > 0 ? "BROKEN" : sMmfKept > 0 && on == true ? "FIXED" : "NOBUG";
            r["line"] = "motivemobilerefill force (switch " + (on == true ? "on" : "off") + "): on entering, " + sMmfMaxed + " listed motives jumped to max, "
                + sMmfKept + " kept -50" + deltas + "; verdict: " + verdict;
            return r;
        }

        // Undo of setup/trigger: EA's unfreeze and alarm removal, the van destroyed, the NPC's listed motives as before setup.
        static void MmfUndo()
        {
            if (sMmfVan != null)
            {
                try
                {
                    MethodInfo fr = typeof(CarMotiveMobile).GetMethod("FreezeSelectedMotives", kMmfAll);
                    if (fr != null && sMmfSim != null) ((MmfFreezeFn)Delegate.CreateDelegate(typeof(MmfFreezeFn), sMmfVan, fr))(sMmfSim, false);  // bind-ok: concrete; occultmotivelock (#1680) hooks it
                    MethodInfo ra = typeof(CarMotiveMobile).GetMethod("RemoveMotiveUpdateAlarm", kMmfAll);
                    if (ra != null) ra.Invoke(sMmfVan, null);
                }
                finally { sMmfVan.Destroy(); sMmfVan = null; }
            }
            if (sMmfSim != null && sMmfBefore != null && sMmfKinds != null && !sMmfSim.HasBeenDestroyed)
            {
                for (int i = 0; i < sMmfKinds.Length && i < sMmfBefore.Length; i++)
                {
                    Motive m = sMmfSim.Motives.GetMotive(sMmfKinds[i]);
                    if (m != null && !float.IsNaN(sMmfBefore[i])) m.Value = sMmfBefore[i];
                }
            }
            sMmfBefore = null;
        }
    }
}
