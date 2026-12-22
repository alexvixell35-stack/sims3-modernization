using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.Gardening;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // crystalrearm_force (repro crystalrearm-force, docs/2114): EA's CrystalPlant.DoReset clears the lose-charge alarm and never
    // starts it again, so a reset charged plant keeps its charge for good.
    //   {op: "setup"}   builds a crystal plant the way EA's CrystalPlantSpawner does (GardenSoil, a "Crystal Flower" seed,
    //                   Plant.CreatePlantFromSeed) next to a household Sim. Removed again by "undo".
    //   {op: "trigger"} EA's SetToFullCharge(Love) (this starts the alarm), then EA's own reset, GameObject.SetObjectToReset
    //                   (synchronous: DoRootReset calls DoReset). The counters are taken right around the reset call.
    //   {op: "read"}    line "crystalrearm force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" + the reset's counter deltas.
    //                   BROKEN = the plant is still charged and its alarm handle is invalid after the reset (would counter up);
    //                   FIXED = the alarm is armed again after the reset (fixed counter up).
    //   {op: "undo"}    destroys the plant setup made (EA's Plant.Dispose takes the soil and the seed with it).
    public static partial class Handlers
    {
        static void RegisterForceCrystalRearm() { Dispatcher.Register("crystalrearm_force", ForceCrystalRearm); }

        static CrystalPlant sCrfPlant;
        static int[] sCrfBase, sCrfAfter;
        static bool sCrfArmedBefore, sCrfArmedAfter, sCrfChargedAfter;
        static float sCrfLevelAfter;
        const int kCrfWould = 27408, kCrfReset = 27409, kCrfLoad = 27410, kCrfErr = 27411;
        const BindingFlags kCrfInst = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        static int[] CrfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kCrfErr) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static object CrfField(string name)
        {
            FieldInfo f = typeof(CrystalPlant).GetField(name, kCrfInst);
            if (f == null) throw new McpException("crystalrearm_force: CrystalPlant." + name + " not found");
            return f.GetValue(sCrfPlant);
        }
        static bool CrfArmed() { return (AlarmHandle)CrfField("mReduceChargeAlarmHandle") != AlarmHandle.kInvalidHandle; }

        static object ForceCrystalRearm(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "undo") { bool had = sCrfPlant != null; CrfUndo(); Dictionary<string, object> u = Util.Obj(); u["undone"] = had; return u; }
            if (op == "setup")
            {
                CrfUndo();
                Sim near = Sim.ActiveActor;
                if (near == null && Household.ActiveHousehold != null)
                    foreach (Sim s in Household.ActiveHousehold.Sims) { if (s != null && !s.HasBeenDestroyed && s.InWorld) { near = s; break; } }
                if (near == null) throw new McpException("crystalrearm_force: no household Sim in the world to place the plant next to");
                PlantableNonIngredientData data;
                if (!PlantableNonIngredientData.NameToDataMap.TryGetValue("Crystal Flower", out data) || data == null)
                    throw new McpException("crystalrearm_force: no 'Crystal Flower' plantable (Into the Future not installed)");
                Soil soil = GlobalFunctions.CreateObjectOutOfWorld("GardenSoil") as Soil;
                if (soil == null) throw new McpException("crystalrearm_force: GardenSoil not created");
                Vector3 pos = near.Position; pos.x += 1.5f;
                soil.SetPosition(pos);
                soil.AddToWorld();
                soil.SetOwnerLot(near.LotCurrent);
                IGameObject seed = PlantableNonIngredient.Create(data, Quality.Neutral, true, PlayerDisclosure.Exposed);
                if (seed == null) { soil.Destroy(); throw new McpException("crystalrearm_force: seed not created"); }
                seed.RemoveFromWorld();
                Plant plant = Plant.CreatePlantFromSeed(seed, soil, null);
                CrystalPlant cp = plant as CrystalPlant;
                if (cp == null)
                {
                    if (plant != null) plant.Destroy(); else { seed.Destroy(); soil.Destroy(); }
                    throw new McpException("crystalrearm_force: the seed did not make a CrystalPlant");
                }
                soil.SetPlantDef(cp.PlantDef);
                sCrfPlant = cp; sCrfBase = sCrfAfter = null;
                Dictionary<string, object> r = Util.Obj();
                r["plant"] = cp.ObjectId.ToString(); r["near"] = near.FullName;
                return r;
            }
            if (sCrfPlant == null || sCrfPlant.HasBeenDestroyed) throw new McpException("crystalrearm_force: run op setup first");
            if (op == "trigger")
            {
                sCrfPlant.SetToFullCharge(CrystalPlant.ChargeTypes.Love);
                sCrfArmedBefore = CrfArmed();
                sCrfBase = (int[])CrfCounters().Clone();
                sCrfPlant.SetObjectToReset();
                sCrfAfter = (int[])CrfCounters().Clone();
                sCrfArmedAfter = CrfArmed();
                sCrfLevelAfter = (float)CrfField("mCurrentEPULevel");
                sCrfChargedAfter = sCrfLevelAfter > 0f && (CrystalPlant.ChargeTypes)CrfField("mCurrentChargeType") != CrystalPlant.ChargeTypes.Neutral;
                Dictionary<string, object> t = Util.Obj();
                t["armed_before_reset"] = sCrfArmedBefore; t["armed_after_reset"] = sCrfArmedAfter; t["charged_after_reset"] = sCrfChargedAfter;
                return t;
            }
            if (op != "read") throw new McpException("crystalrearm_force: op setup|trigger|read|undo");
            if (sCrfAfter == null) throw new McpException("crystalrearm_force: run op trigger before read");
            int would = sCrfAfter[kCrfWould] - sCrfBase[kCrfWould], fix = sCrfAfter[kCrfReset] - sCrfBase[kCrfReset], err = sCrfAfter[kCrfErr] - sCrfBase[kCrfErr];
            bool? on = ModOn("crystalrearm");
            string verdict = err > 0 || !sCrfArmedBefore || !sCrfChargedAfter ? "NOBUG"
                : !sCrfArmedAfter && would > 0 && fix == 0 ? "BROKEN"
                : sCrfArmedAfter && fix > 0 && would == 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "crystalrearm force (switch " + (on == true ? "on" : "off") + "): crystal plant charged Love, level after reset " + sCrfLevelAfter
                + ", lose-charge alarm armed before reset " + sCrfArmedBefore + ", after reset " + sCrfArmedAfter + "; left without alarm " + would
                + ", alarm started again " + fix + ", errors " + err + "; verdict: " + verdict;
            res["would_27408"] = would; res["fixed_reset_27409"] = fix; res["errors_27411"] = err;
            return res;
        }

        static void CrfUndo()
        {
            if (sCrfPlant != null && !sCrfPlant.HasBeenDestroyed) sCrfPlant.Destroy();
            sCrfPlant = null;
        }
    }
}
