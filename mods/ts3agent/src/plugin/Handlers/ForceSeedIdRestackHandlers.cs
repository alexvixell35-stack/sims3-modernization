using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.FoodObjects;
using Sims3.Gameplay.Objects.Gardening;
using Sims3.Store.Objects;

namespace Ts3Agent
{
    // seedidrestack_force (repro seedidrestack-force, docs/2174): the Garden Station's Identify Seeds exposes every seed in
    // the Sim's inventory in place, so a stack of unknown seeds of different plants becomes a stack whose top item no longer
    // "stacks with" the others, and EA's Inventory.FindItem cannot find those any more.
    //   {op: "setup"}   a household Sim gets two concealed seeds of different plants and the same rarity (EA's
    //                   Ingredient.Create + Inventory.TryToAdd); they must land in one stack. Undoes an earlier setup first.
    //   {op: "trigger"} EA's own GardenStation.IdentifySeeds.DoIdentifySeeds on a bare interaction instance whose actor is
    //                   that Sim (Actor field set by hand; no Garden Station object is needed: the method only reads Actor.Inventory). Counters are
    //                   taken right before and after this one synchronous call.
    //   {op: "read"}    line "seedidrestack force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" + the call's counter
    //                   deltas. BROKEN = a seed can no longer be found by EA's GetStackNumber and the would counter went up;
    //                   FIXED = both seeds are found, in two stacks, and the fixed counter went up.
    //   {op: "undo"}    takes the two seeds out again (stack walk) and destroys them.
    // Note: DoIdentifySeeds also exposes the Sim's own unknown seeds, as the real interaction does.
    public static partial class Handlers
    {
        static void RegisterForceSeedIdRestack() { Dispatcher.Register("seedidrestack_force", ForceSeedIdRestack); }

        static Sim sSirfSim;
        static Ingredient sSirfA, sSirfB;
        static int[] sSirfBase, sSirfAfter;
        static uint sSirfStackA, sSirfStackB;
        const int kSirfWould = 28784, kSirfStacks = 28785, kSirfItems = 28786, kSirfErr = 28787;

        static int[] SirfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kSirfErr) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        delegate void SirfVoidFn();
        static object ForceSeedIdRestack(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "undo") { bool had = sSirfA != null || sSirfB != null; SirfUndo(); Dictionary<string, object> u = Util.Obj(); u["undone"] = had; return u; }
            if (op == "setup")
            {
                SirfUndo();
                Sim sim = Sim.ActiveActor;
                if (sim == null && Household.ActiveHousehold != null)
                    foreach (Sim s in Household.ActiveHousehold.Sims) if (s != null && !s.HasBeenDestroyed && s.Inventory != null) { sim = s; break; }
                if (sim == null || sim.Inventory == null || sim.IsNPC) throw new McpException("seedidrestack_force: no household Sim with an inventory");
                Dictionary<PlantRarity, Ingredient> first = new Dictionary<PlantRarity, Ingredient>();
                Ingredient sa = null, sb = null;
                foreach (IngredientData d in new List<IngredientData>(IngredientData.NameToDataMap.Values))
                {
                    if (d == null || string.IsNullOrEmpty(d.PlantName) || PlantDefinition.GetPlantDefinition(d.PlantName) == null) continue;
                    Ingredient seed = Ingredient.Create(d, Quality.Neutral, true, PlayerDisclosure.Concealed);
                    PlantRarity r;
                    if (seed == null || !PlantHelper.IsSeed(seed, out r)) { if (seed != null) seed.Destroy(); continue; }
                    Ingredient other;
                    if (first.TryGetValue(r, out other) && other.IngredientKey != seed.IngredientKey) { sa = other; sb = seed; first.Remove(r); break; }
                    if (other == null) first[r] = seed; else seed.Destroy();
                }
                foreach (Ingredient spare in first.Values) spare.Destroy();
                if (sa == null || sb == null) throw new McpException("seedidrestack_force: no two plants of one rarity to make seeds of");
                sSirfSim = sim; sSirfA = sa; sSirfB = sb;
                if (!sim.Inventory.TryToAdd(sa) || !sim.Inventory.TryToAdd(sb)) { SirfUndo(); throw new McpException("seedidrestack_force: the Sim's inventory refused a seed"); }
                uint na = sim.Inventory.GetStackNumber(sa), nb = sim.Inventory.GetStackNumber(sb);
                if (na == 0 || na != nb) { SirfUndo(); throw new McpException("seedidrestack_force: the two concealed seeds did not land in one stack (" + na + ", " + nb + ")"); }
                sSirfBase = null; sSirfAfter = null;
                Dictionary<string, object> r0 = Util.Obj();
                r0["sim"] = sim.FullName; r0["seed_a"] = sa.IngredientKey; r0["seed_b"] = sb.IngredientKey; r0["stack"] = na;
                return r0;
            }
            if (sSirfSim == null || sSirfA == null || sSirfB == null) throw new McpException("seedidrestack_force: run op setup first");
            if (op == "trigger")
            {
                Type t = typeof(GardenStation).GetNestedType("IdentifySeeds", BindingFlags.Public | BindingFlags.NonPublic);
                MethodInfo m = t == null ? null : t.GetMethod("DoIdentifySeeds", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                if (m == null) throw new McpException("seedidrestack_force: GardenStation.IdentifySeeds.DoIdentifySeeds not found");
                InteractionInstance inst = (InteractionInstance)Activator.CreateInstance(t, true);
                inst.InstanceActor = sSirfSim;
                ((InteractionInstance<Sim, GardenStation>)inst).Actor = sSirfSim;
                sSirfBase = (int[])SirfCounters().Clone();
                try { ((SirfVoidFn)Delegate.CreateDelegate(typeof(SirfVoidFn), inst, m))(); }  // bind-ok: the hooked EA method; MethodInfo.Invoke on a swapped body throws TargetException
                catch (McpException) { throw; }
                catch (Exception e) { throw new McpException("seedidrestack_force: DoIdentifySeeds threw " + e); }
                sSirfAfter = (int[])SirfCounters().Clone();
                sSirfStackA = sSirfSim.Inventory.GetStackNumber(sSirfA);
                sSirfStackB = sSirfSim.Inventory.GetStackNumber(sSirfB);
                Dictionary<string, object> tr = Util.Obj();
                tr["stack_a"] = sSirfStackA; tr["stack_b"] = sSirfStackB;
                return tr;
            }
            if (op != "read") throw new McpException("seedidrestack_force: op setup|trigger|read|undo");
            if (sSirfAfter == null) throw new McpException("seedidrestack_force: run op trigger before read");
            int would = sSirfAfter[kSirfWould] - sSirfBase[kSirfWould], stacks = sSirfAfter[kSirfStacks] - sSirfBase[kSirfStacks],
                items = sSirfAfter[kSirfItems] - sSirfBase[kSirfItems], err = sSirfAfter[kSirfErr] - sSirfBase[kSirfErr];
            bool? on = ModOn("seedidrestack");
            bool lost = sSirfStackA == 0 || sSirfStackB == 0, apart = !lost && sSirfStackA != sSirfStackB;
            bool exposed = PlantHelper.GetPlayerKnowledgeOfPlantableObject(sSirfA) == PlayerDisclosure.Exposed && PlantHelper.GetPlayerKnowledgeOfPlantableObject(sSirfB) == PlayerDisclosure.Exposed;
            string verdict = err > 0 || !exposed ? "NOBUG" : lost && would > 0 && stacks == 0 ? "BROKEN" : apart && stacks > 0 && would == 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "seedidrestack force (switch " + (on == true ? "on" : "off") + "): " + sSirfSim.FullName + ", concealed seeds " + sSirfA.IngredientKey + " + "
                + sSirfB.IngredientKey + " in one stack; after Identify Seeds: exposed " + exposed + ", stack of a " + sSirfStackA + ", stack of b " + sSirfStackB
                + " (0 = cannot be found); mixed stacks left " + would + ", stacks restacked " + stacks + ", items added again " + items + ", errors " + err
                + "; verdict: " + verdict;
            res["would_28784"] = would; res["fixed_28785"] = stacks; res["items_28786"] = items; res["errors_28787"] = err;
            return res;
        }

        // Takes the two seeds out by a walk over the stacks (EA's by-object remove cannot find them in the broken state).
        static void SirfUndo()
        {
            Sim sim = sSirfSim; Ingredient sa = sSirfA, sb = sSirfB;
            sSirfSim = null; sSirfA = null; sSirfB = null; sSirfBase = null; sSirfAfter = null;
            if (sim != null && !sim.HasBeenDestroyed && sim.Inventory != null && sim.Inventory.InventoryItems != null)
            {
                Inventory inv = sim.Inventory;
                List<uint> keys = new List<uint>();
                foreach (KeyValuePair<uint, InventoryStack> e in inv.InventoryItems)
                    if (e.Value != null && e.Value.List != null)
                        foreach (InventoryItem it in e.Value.List) if (it != null && (it.Object == sa || it.Object == sb)) { keys.Add(e.Key); break; }
                foreach (uint key in keys)
                {
                    InventoryStack s;
                    if (!inv.InventoryItems.TryGetValue(key, out s)) continue;
                    List<IGameObject> objs = new List<IGameObject>();
                    foreach (InventoryItem it in s.List) if (it != null && it.Object != null) { inv.SetNotInUse(it.Object); objs.Add(it.Object); }
                    foreach (InventoryItem it in s.List) if (it != null) it.InUse = false;
                    if (!inv.TryToRemoveStack(key)) continue;
                    foreach (IGameObject o in objs) if (o != sa && o != sb) inv.TryToAddTemporary(o);
                }
            }
            if (sa != null && !sa.HasBeenDestroyed) sa.Destroy();
            if (sb != null && !sb.HasBeenDestroyed) sb.Destroy();
        }
    }
}
