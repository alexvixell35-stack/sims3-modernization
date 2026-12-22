using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Objects.Vehicles;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // alienufo_force (repro alienufoonce-force, docs/2661): test set-up only. Needs Seasons (EA's grant tests EP8).
    //   {op: "setup"}: an instantiated NPC of teen age or above (CarOwnable.CanAddToInventory) that holds no UFO; its
    //     SimDescription.mAlienDNAPercentage is raised so SimDescription.IsAlien is true (put back at read), and EA's
    //     Sim.GrantUFOsToAliens runs once: the NPC's first UFO.
    //   {op: "trigger"}: EA's Sim.GrantUFOsToAliens again, the last call of SeedNPCInventory at every NPC age-up (the fix's
    //     hook when on at load).
    //   {op: "read"}: the line: UFOs held, counter deltas; then the UFOs made here are destroyed and the DNA value put back.
    public static partial class Handlers
    {
        static void RegisterForceAlienUfo() { Dispatcher.Register("alienufo_force", ForceAlienUfo); }

        static readonly FieldInfo sFauDna = typeof(SimDescription).GetField("mAlienDNAPercentage", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        static readonly MethodInfo sFauGrant = typeof(Sim).GetMethod("GrantUFOsToAliens", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        delegate void FauVoidFn();
        static Sim sFauSim;
        static float sFauOld;
        static int sFauHeld;
        static int[] sFauBase;
        static bool sFauRan;
        static readonly int[] kFauSlots = { 29541, 29540, 29544 };
        static readonly string[] kFauNames = { "would", "fixed", "errors" };

        static object ForceAlienUfo(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup")
            {
                FauUndo();
                if (sFauDna == null || sFauGrant == null) throw new McpException("alienufo_force setup: SimDescription.mAlienDNAPercentage or Sim.GrantUFOsToAliens not found");
                if (!GameUtils.IsInstalled(ProductVersion.EP8)) throw new McpException("alienufo_force setup: Seasons is not installed (EA's grant tests EP8)");
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                {
                    if (s == null || s.HasBeenDestroyed || s.SimDescription == null || s.IsPet || s.IsSelectable || s.Household == Household.ActiveHousehold || s.Inventory == null) continue;
                    if (!s.SimDescription.TeenOrAbove || s.SimDescription.IsAlien || s.Inventory.AmountIn<CarUFO>() != 0) continue;
                    sFauSim = s;
                    break;
                }
                if (sFauSim == null) throw new McpException("alienufo_force setup: no instantiated NPC of teen age or above without a UFO");
                sFauOld = (float)sFauDna.GetValue(sFauSim.SimDescription);
                sFauDna.SetValue(sFauSim.SimDescription, 1f);
                if (!sFauSim.SimDescription.IsAlien) { FauUndo(); throw new McpException("alienufo_force setup: the NPC did not read as an alien"); }
                ((FauVoidFn)Delegate.CreateDelegate(typeof(FauVoidFn), sFauSim, sFauGrant))();  // bind-ok: the hooked EA method; MethodInfo.Invoke on a swapped body throws TargetException
                if (sFauSim.Inventory.AmountIn<CarUFO>() != 1) { FauUndo(); throw new McpException("alienufo_force setup: EA's first grant did not leave one UFO in the inventory"); }
                int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
                if (c == null || c.Length <= 29545) { FauUndo(); throw new McpException("alienufo_force setup: ts3fixes counters missing or too short"); }
                sFauBase = new int[kFauSlots.Length];
                for (int i = 0; i < kFauSlots.Length; i++) sFauBase[i] = c[kFauSlots[i]];
                sFauRan = false;
                r["sim"] = sFauSim.FullName;
                return r;
            }
            if (op == "trigger")
            {
                if (sFauSim == null) throw new McpException("alienufo_force trigger: no setup");
                ((FauVoidFn)Delegate.CreateDelegate(typeof(FauVoidFn), sFauSim, sFauGrant))();  // bind-ok: the hooked EA method; MethodInfo.Invoke on a swapped body throws TargetException
                sFauHeld = sFauSim.Inventory.AmountIn<CarUFO>();
                sFauRan = true;
                r["ufos"] = sFauHeld;
                return r;
            }
            if (op != "read") throw new McpException("alienufo_force: op must be setup, trigger or read");
            if (!sFauRan || sFauBase == null) throw new McpException("alienufo_force read: no trigger since setup");
            bool? on = ModOn("alienufoonce");
            int[] cc = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            string deltas = "";
            for (int i = 0; i < kFauSlots.Length; i++)
            {
                int d = cc[kFauSlots[i]] - sFauBase[i];
                r[kFauNames[i]] = d;
                deltas += ", " + kFauNames[i] + " +" + d;
            }
            string verdict = sFauHeld > 1 ? "BROKEN" : sFauHeld == 1 ? "FIXED" : "NOBUG";
            r["line"] = "alienufoonce force (switch " + (on == true ? "on" : "off") + "): an alien NPC holding one UFO after EA's grant ran again: " + sFauHeld + " UFOs" + deltas + "; verdict: " + verdict;
            FauUndo();
            return r;
        }

        static void FauUndo()
        {
            if (sFauSim != null && !sFauSim.HasBeenDestroyed && sFauSim.SimDescription != null)
            {
                if (sFauSim.Inventory != null)
                {
                    foreach (CarUFO u in sFauSim.Inventory.FindAll<CarUFO>(false))
                    {
                        if (u == null || u.HasBeenDestroyed) continue;
                        sFauSim.Inventory.TryToRemove(u);
                        u.Destroy();
                    }
                }
                sFauDna.SetValue(sFauSim.SimDescription, sFauOld);
            }
            sFauSim = null;
            sFauRan = false;
        }
    }
}
