using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Vehicles;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // broompickusable_force (repro broompickusable-force, docs/2526): test set-up only.
    //   {op: "setup"}: out of the world, EA's hidden adult broom ("magicBroomHidden", EP7, as GrantWitchTraitBroom makes it)
    //     and EA's Motive Mobile ("CarMotiveMobile") owned by an instantiated NPC adult's home lot (GameObject.mOwnerLot, as a
    //     bought car has); the counters are noted.
    //   {op: "trigger"}: EA's private Sim.GetBroomOrMostExpensiveUsableVehicle([broom, van], bAllowBikes: false (EA's no-bikes
    //     ask: carrying a child, a group trip), bAddPending: false, bIgnoreCanDrive: true, bAllowUFO: true, bAllowBoats: false)
    //     on that NPC (the fix's hook when on at load); then both objects are destroyed.
    //   {op: "read"}: the line: what the pick answered, counter deltas.
    public static partial class Handlers
    {
        static void RegisterForceBroomPickUsable() { Dispatcher.Register("broompickusable_force", ForceBroomPickUsable); }

        static Sim sBpfSim;
        static GameObject sBpfBroom, sBpfVan;
        static int[] sBpfBase;
        static string sBpfPick = "";
        static bool sBpfRan;
        static readonly int[] kBpfSlots = { 14100, 13330, 13332, 13331 };
        static readonly string[] kBpfNames = { "would", "fixed", "errors", "none" };
        const BindingFlags kBpfAll = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        delegate IOwnableVehicle BpfPickFn(List<IOwnableVehicle> vehicles, bool bAllowBikes, bool bAddPending, bool bIgnoreCanDrive, bool bAllowUFO, bool bAllowBoats);
        static object ForceBroomPickUsable(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup")
            {
                BpfUndo();
                sBpfSim = null;
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                {
                    if (s == null || s.HasBeenDestroyed || s.SimDescription == null || s.IsPet || s.Household == null) continue;
                    if (s.Household == Household.ActiveHousehold || s.Household.IsServiceNpcHousehold || s.LotHome == null || !s.SimDescription.YoungAdultOrAdult) continue;
                    sBpfSim = s;
                    break;
                }
                if (sBpfSim == null) throw new McpException("broompickusable_force setup: no instantiated NPC adult with a home lot");
                sBpfBroom = GlobalFunctions.CreateObjectOutOfWorld("magicBroomHidden", ProductVersion.EP7, null, null) as GameObject;
                if (!(sBpfBroom is MagicBroom)) { BpfUndo(); throw new McpException("broompickusable_force setup: EA's broom could not be made (Supernatural not loaded)"); }
                foreach (ProductVersion v in Enum.GetValues(typeof(ProductVersion)))
                {
                    try { sBpfVan = GlobalFunctions.CreateObject("CarMotiveMobile", v, Vector3.OutOfWorld, 0, Vector3.UnitZ, null, null) as GameObject; }
                    catch (Exception) { sBpfVan = null; }
                    if (sBpfVan is IOwnableVehicle) break;
                    if (sBpfVan != null) { sBpfVan.Destroy(); sBpfVan = null; }
                }
                if (sBpfVan == null) { BpfUndo(); throw new McpException("broompickusable_force setup: no ownable car could be made"); }
                FieldInfo owner = typeof(GameObject).GetField("mOwnerLot", kBpfAll);
                if (owner == null) { BpfUndo(); throw new McpException("broompickusable_force setup: GameObject.mOwnerLot not found"); }
                owner.SetValue(sBpfVan, sBpfSim.LotHome);
                owner.SetValue(sBpfBroom, sBpfSim.LotHome);
                int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
                if (c == null || c.Length <= 14100) { BpfUndo(); throw new McpException("broompickusable_force setup: ts3fixes counters missing or too short"); }
                sBpfBase = new int[kBpfSlots.Length];
                for (int i = 0; i < kBpfSlots.Length; i++) sBpfBase[i] = c[kBpfSlots[i]];
                sBpfRan = false;
                r["sim"] = sBpfSim.FullName;
                if (!sBpfSim.CanUseVehicleRightNow((IOwnableVehicle)sBpfVan, true, true)) { BpfUndo(); throw new McpException("broompickusable_force setup: the van is not usable by " + sBpfSim.FullName + " (EA's CanUseVehicleRightNow): no case to show"); }
                return r;
            }
            if (op == "trigger")
            {
                if (sBpfSim == null || sBpfBroom == null || sBpfVan == null) throw new McpException("broompickusable_force trigger: no setup");
                MethodInfo pick = typeof(Sim).GetMethod("GetBroomOrMostExpensiveUsableVehicle", kBpfAll);
                if (pick == null) throw new McpException("broompickusable_force trigger: GetBroomOrMostExpensiveUsableVehicle not found");
                List<IOwnableVehicle> list = new List<IOwnableVehicle>();
                list.Add((IOwnableVehicle)sBpfBroom);
                list.Add((IOwnableVehicle)sBpfVan);
                try
                {
                    object got = ((BpfPickFn)Delegate.CreateDelegate(typeof(BpfPickFn), sBpfSim, pick))(list, false, false, true, true, false);  // bind-ok: the hooked EA method; MethodInfo.Invoke on a swapped body throws TargetException
                    sBpfPick = got == null ? "none (taxi)" : got == (object)sBpfVan ? "the van" : got == (object)sBpfBroom ? "the broom" : got.GetType().Name;
                }
                finally { BpfUndo(); }
                sBpfRan = true;
                r["pick"] = sBpfPick;
                return r;
            }
            if (op != "read") throw new McpException("broompickusable_force: op must be setup, trigger or read");
            if (!sBpfRan || sBpfBase == null) throw new McpException("broompickusable_force read: no trigger since setup");
            bool? on = ModOn("broompickusable");
            int[] cc = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            string deltas = "";
            for (int i = 0; i < kBpfSlots.Length; i++)
            {
                int d = cc[kBpfSlots[i]] - sBpfBase[i];
                r[kBpfNames[i]] = d;
                deltas += ", " + kBpfNames[i] + " +" + d;
            }
            string verdict = sBpfPick == "none (taxi)" ? "BROKEN" : sBpfPick == "the van" ? "FIXED" : "NOBUG";
            r["line"] = "broompickusable force (switch " + (on == true ? "on" : "off") + "): an unusable broom and a usable van, the pick answered " + sBpfPick + deltas + "; verdict: " + verdict;
            return r;
        }

        static void BpfUndo()
        {
            if (sBpfBroom != null) { sBpfBroom.Destroy(); sBpfBroom = null; }
            if (sBpfVan != null) { sBpfVan.Destroy(); sBpfVan = null; }
        }
    }
}
