using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.TombObjects.AdventureRewards;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.BuildBuy;
using Sims3.SimIFace.CAS;

namespace Ts3Agent
{
    // Forced repros uniqueobjectback-force, uniqueobjecthome-force, uniqueobjectfamily-force (docs/12402), SIMULATED. Each command:
    // {op: "trigger"} makes an axe (and a spawner, a test Sim or an empty household), calls EA's own code at our hook's place and
    // removes everything again; the household's marks are put back. {op: "read"} gives the verdict line; {op: "undo"} only cleans up.
    // Within one command the engine's object list does not know a new object, and a destroyed one still counts as there (r44-new01):
    // so the spawner is asked for its own axe, and "destroyed" is read from what EA's UniqueObject.Destroy does at once.
    public static partial class Handlers
    {
        static void RegisterForceUniqueObject()
        {
            Dispatcher.Register("uniqueobjectback_force", ForceUniqueObjectBack);
            Dispatcher.Register("uniqueobjecthome_force", ForceUniqueObjectHome);
            Dispatcher.Register("uniqueobjectfamily_force", ForceUniqueObjectFamily);
            Dispatcher.Register("uniqueobjectback_saved", UniqueObjectBackSaved);
        }

        static object ForceUniqueObjectBack(Args a) { RequireLive(); return UqfRun(a, "uniqueobjectback", 119641, UqfBack); }
        static object ForceUniqueObjectHome(Args a) { RequireLive(); return UqfRun(a, "uniqueobjecthome", 119651, UqfHome); }
        static object ForceUniqueObjectFamily(Args a) { RequireLive(); return UqfRun(a, "uniqueobjectfamily", 119656, UqfFamily); }

        const BindingFlags kUqfAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
        static readonly List<IGameObject> sUqfMade = new List<IGameObject>();
        static readonly Dictionary<string, string> sUqfLines = new Dictionary<string, string>();
        static Household sUqfHouse, sUqfTemp;
        static UniqueObjectKey sUqfMarks;
        static SimDescription sUqfSim;

        delegate string UqfBody(out bool control, out bool good, out bool bad);
        delegate void UqfVoidFn();

        static object UqfRun(Args a, string name, int slot, UqfBody body)
        {
            string op = a.Str("op", "read"), line;
            Dictionary<string, object> res = Util.Obj();
            if (op == "undo") { UqfUndo(); res["undone"] = true; return res; }
            if (op == "read") { res["line"] = sUqfLines.TryGetValue(name, out line) ? line : name + " force: setup: no trigger ran"; return res; }
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 119660) throw new McpException("setup: ts3fixes counters missing or too short");
            if (Household.ActiveHousehold == null || Sim.ActiveActor == null) throw new McpException("setup: no active household");
            if (UqfAxes() != 0) throw new McpException("setup: this world has an axe already");
            sUqfHouse = Household.ActiveHousehold;
            sUqfMarks = sUqfHouse.UniqueObjectsObtained;
            int w0 = c[slot], f0 = c[slot + 1], e0 = c[slot + 2];
            bool control, good, bad, on = (bool)UqfFix("ShortcutOn").Invoke(null, new object[] { name });
            string text;
            try { text = body(out control, out good, out bad); }
            finally { UqfUndo(); }
            int would = c[slot] - w0, done = c[slot + 1] - f0, errors = c[slot + 2] - e0;
            line = name + " force SIMULATED (switch " + (on ? "on" : "off") + "): " + text + "; control " + (control ? "ok" : "failed") + "; would " + would + ", fixed " + done + ", errors " + errors
                + "; verdict: " + (!control || errors > 0 ? "BAD" : bad && done == 0 ? "BROKEN" : good && done > 0 ? "FIXED" : "NOBUG");
            sUqfLines[name] = line;
            res["line"] = line;
            return res;
        }

        static MethodInfo UqfFix(string name)
        {
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = a.GetType("Ts3Fixes.Fixes", false);
                MethodInfo m = t == null ? null : t.GetMethod(name, kUqfAll);
                if (m != null) return m;
            }
            throw new McpException("setup: Ts3Fixes.Fixes." + name + " not found (older ts3fixes package)");
        }

        static void UqfUndo()
        {
            foreach (IGameObject o in sUqfMade)
                try { if (o != null && !o.HasBeenDestroyed) o.Destroy(); } catch (Exception) { }
            sUqfMade.Clear();
            if (sUqfSim != null)
            {
                try { if (sUqfSim.CreatedSim != null) sUqfSim.CreatedSim.Destroy(); } catch (Exception) { }
                try { if (sUqfSim.Household != null) sUqfSim.Household.Remove(sUqfSim); } catch (Exception) { }
                try { sUqfSim.Dispose(); } catch (Exception) { }
                sUqfSim = null;
            }
            if (sUqfTemp != null) { try { sUqfTemp.Destroy(); } catch (Exception) { } sUqfTemp = null; }
            if (sUqfHouse != null) sUqfHouse.UniqueObjectsObtained = sUqfMarks;
            sUqfHouse = null;
        }

        static UniqueObject UqfAxe()
        {
            IGameObject o = GlobalFunctions.CreateObjectOutOfWorld("PanguAxe");
            if (o != null) sUqfMade.Add(o);
            UniqueObject axe = o as UniqueObject;
            if (axe == null) throw new McpException("setup: the game made no axe (World Adventures needed)");
            return axe;
        }

        static int UqfAxes()
        {
            int n = 0;
            foreach (UniqueObject o in Sims3.Gameplay.Queries.GetObjects<UniqueObject>())
                if (o.SpawnedObjectKey == UniqueObjectKey.PanguAxe && !o.HasBeenDestroyed) n++;
            return n;
        }

        static bool UqfMark() { return (sUqfHouse.UniqueObjectsObtained & UniqueObjectKey.PanguAxe) != 0; }

        // What EA does on leaving buy mode: our hook's place, then EA's question to the spawner.
        static int UqfLeaveBuyMode(IBuildBuyListener spawner)
        {
            Route.OnExitBuildBuy();
            if (spawner == null) return -1;
            spawner.OnExitBuildBuyMode();
            UniqueObject shown = typeof(UniqueObjectSpawner<PanguAxe>).GetField("mSpawnedObject", kUqfAll).GetValue(spawner) as UniqueObject;
            if (shown == null) return 0;
            sUqfMade.Add(shown);
            return 1;
        }

        static string UqfBack(out bool control, out bool good, out bool bad)
        {
            Sim player = Sim.ActiveActor;
            IGameObject made = GlobalFunctions.CreateObjectOutOfWorld("PanguAxeSpawner");
            IBuildBuyListener spawner = made as PanguAxeSpawner;
            if (made != null) sUqfMade.Insert(0, made);
            if (spawner != null) { made.SetPosition(player.Position); made.AddToWorld(); }
            // control: the family has its axe, so the mark stays and the spawner stays empty
            UniqueObject axe = UqfAxe();
            if (!player.Inventory.TryToAdd(axe) || !UqfMark()) throw new McpException("setup: the active Sim did not get the axe");
            int shown = UqfLeaveBuyMode(spawner);
            bool kept = UqfMark();
            control = kept && shown <= 0 && player.Inventory.Contains(axe);
            // the axe is gone, the mark is still there
            axe.Destroy();
            sUqfHouse.UniqueObjectsObtained |= UniqueObjectKey.PanguAxe;
            if (UqfAxes() != 0) throw new McpException("setup: an axe is left");
            int after = UqfLeaveBuyMode(spawner);
            bool mark = UqfMark();
            good = !mark && after != 0; bad = mark && after <= 0;
            return "family with its axe: mark kept " + kept + ", axes shown " + shown + "; axe lost: mark " + mark + ", axes shown " + after + (spawner == null ? " (no spawner made: only the mark was tested)" : "");
        }

        // An axe listens to GameStates.PreReturnHome from its start-up until EA's UniqueObject.Destroy.
        static bool UqfListens(UniqueObject axe)
        {
            Delegate all = typeof(GameStates).GetField("PreReturnHome", kUqfAll).GetValue(null) as Delegate;
            if (all != null) foreach (Delegate d in all.GetInvocationList()) if (object.ReferenceEquals(d.Target, axe)) return true;
            return false;
        }

        // EA's MoveToInventory. earlyrelic (#1191, docs/12308) saves the axe of an early leaver too: off for the call, or neither arm gets here.
        static string UqfMove(UniqueObject axe)
        {
            Dictionary<string, bool> sw = AppDomain.CurrentDomain.GetData("ts3fixes.switches") as Dictionary<string, bool>;
            if (sw == null) throw new McpException("setup: no switch table (the patches step makes it)");
            if (!UqfListens(axe)) throw new McpException("setup: the axe is not started up");
            MethodInfo m = typeof(UniqueObject).GetMethod("MoveToInventory", kUqfAll);
            bool was, had = sw.TryGetValue("earlyrelic", out was);
            sw["earlyrelic"] = false;
            Util.SwitchesChanged();
            try { ((UqfVoidFn)Delegate.CreateDelegate(typeof(UqfVoidFn), axe, m))(); } // bind-ok: protected instance method, with its target (hooked, so no Invoke)
            catch (NullReferenceException) { return "error"; }
            finally
            {
                if (had) sw["earlyrelic"] = was; else sw.Remove("earlyrelic");
                Util.SwitchesChanged();
            }
            if (!UqfListens(axe)) { sUqfMade.Remove(axe); return "destroyed"; }
            Sim s = axe.InInventory ? axe.ItemComp.InventoryParent.Owner as Sim : null;
            return s != null && s.Household == sUqfHouse ? "kept" : "elsewhere";
        }

        static string UqfHome(out bool control, out bool good, out bool bad)
        {
            Sim player = Sim.ActiveActor;
            FieldInfo id = typeof(UniqueObject).GetField("mClaimantId", kUqfAll), sim = typeof(UniqueObject).GetField("mClaimant", kUqfAll);
            // control: the owner is there
            UniqueObject axe = UqfAxe();
            id.SetValue(axe, player.SimDescription.SimDescriptionId);
            sUqfHouse.UniqueObjectsObtained |= UniqueObjectKey.PanguAxe;
            string here = UqfMove(axe);
            control = here == "kept";
            axe.Destroy();
            // the owner left early: a Sim who is there, without a household (as EA's ReturnHome leaves him)
            SimUtils.SimCreationSpec spec = new SimUtils.SimCreationSpec();
            spec.Age = CASAgeGenderFlags.Adult; spec.Gender = CASAgeGenderFlags.Female; spec.GivenName = "Made"; spec.FamilyName = "Uqf";
            sUqfSim = spec.Instantiate(GameUtils.GetCurrentWorld(), (uint)OutfitCategories.Everyday);
            if (sUqfSim == null) throw new McpException("setup: the game made no Sim");
            sUqfTemp = Household.Create();
            sUqfTemp.Name = "Uqf";
            sUqfTemp.Add(sUqfSim);
            Sim gone = sUqfSim.Instantiate(Vector3.OutOfWorld);
            sUqfTemp.RemoveSim(gone, false, false);
            if (gone == null || sUqfSim.CreatedSim != gone || gone.Household != null) throw new McpException("setup: the test Sim is not as made");
            axe = UqfAxe();
            id.SetValue(axe, sUqfSim.SimDescriptionId); sim.SetValue(axe, gone);
            sUqfHouse.UniqueObjectsObtained |= UniqueObjectKey.PanguAxe;
            string early = UqfMove(axe);
            bool mark = UqfMark();
            if (early != "destroyed") axe.Destroy();
            // the owner does not exist any more
            axe = UqfAxe();
            id.SetValue(axe, 1uL); sim.SetValue(axe, null);
            sUqfHouse.UniqueObjectsObtained |= UniqueObjectKey.PanguAxe;
            string none = UqfMove(axe);
            good = early == "kept" && none == "kept"; bad = early == "destroyed" && mark && none == "error";
            return "owner there: axe " + here + "; owner left early: axe " + early + ", mark " + mark + "; no owner: " + none;
        }

        // Does EA pack it for a trip? ExportContent says no in its first line when there is no owner; with one it goes on to the (missing) writer.
        static bool UqfPacked(UniqueObject axe)
        {
            try { return axe.ExportContent(null, null, null); }
            catch (NullReferenceException) { return true; }
        }

        static string UqfFamily(out bool control, out bool good, out bool bad)
        {
            FieldInfo id = typeof(UniqueObject).GetField("mClaimantId", kUqfAll), travel = typeof(GameStates).GetField("sIsChangingWorlds", kUqfAll);
            ulong owner = Sim.ActiveActor.SimDescription.SimDescriptionId;
            sUqfTemp = Household.Create();
            SharedFamilyInventory empty = sUqfTemp.SharedFamilyInventory;
            if (empty == null || sUqfHouse.SharedFamilyInventory == null || sUqfTemp.Sims.Count != 0) throw new McpException("setup: no empty household with a family inventory");
            UniqueObject first = UqfAxe(), second = UqfAxe();
            id.SetValue(first, owner); id.SetValue(second, owner);
            bool was = (bool)travel.GetValue(null), added;
            try
            {
                travel.SetValue(null, true);  // only while the two objects are added, as during EA's unpacking
                added = sUqfHouse.SharedFamilyInventory.Inventory.TryToAddTemporary(first) & empty.Inventory.TryToAddTemporary(second);
            }
            finally { travel.SetValue(null, was); }
            if (!added) throw new McpException("setup: a family inventory refused the axe");
            bool full = UqfPacked(first), none = UqfPacked(second);
            control = full; good = none; bad = !none;
            return "unpacked for a household with Sims: packed again " + full + "; for one whose Sims are not back yet: packed again " + none;
        }

        // ---- uniqueobjectback-save: the check after loading, on a scratch save (docs/12402) ----
        // Ops: setup (mark without an axe, spawner in the world; SIMULATED), loaded (what the load made of it, read only),
        // take (the axe into the active Sim's inventory with EA's own ForceAdd, no walk; SIMULATED), kept (read only, second save).
        // Nothing is put back: it all belongs to the scratch save. The static numbers are only the start values of the counters.
        static int sUqsWould, sUqsFixed, sUqsErrors, sUqsFixedAtTake;
        static DateAndTime sUqsTaken;

        static object UniqueObjectBackSaved(Args a)
        {
            RequireLive();
            string op = a.Str("op", "loaded");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 119660) throw new McpException("setup: ts3fixes counters missing or too short");
            Household h = Household.ActiveHousehold;
            Sim player = Sim.ActiveActor;
            if (h == null || player == null) throw new McpException("setup: no active household");
            Dictionary<string, object> res = Util.Obj();
            if (op == "setup") res["line"] = UqsSetup(h, player, c);
            else if (op == "take") res["line"] = UqsTake(h, player, c);
            else if (op == "loaded" || op == "kept") UqsRead(h, c, op, res);
            else throw new McpException("op: setup, loaded, take or kept");
            return res;
        }

        static string UqsSetup(Household h, Sim player, int[] c)
        {
            if (UqfAxes() != 0) throw new McpException("setup: this world has an axe already");
            if (h.LotHome == null) throw new McpException("setup: the active household has no home lot");
            foreach (SimDescription d in h.AllSimDescriptions)
                if (d.CreatedSim == null || d.CreatedSim.Inventory == null) throw new McpException("setup: a household member is not in town");
            string how;
            GameObject spawner = UqsSpawner(out how);
            Vector3 pos = player.Position, fwd = Vector3.UnitZ;
            if (!GlobalFunctions.FindGoodLocationNearby(spawner, ref pos, ref fwd)) pos = player.Position;
            spawner.SetPosition(pos);
            spawner.AddToWorld();
            h.UniqueObjectsObtained |= UniqueObjectKey.PanguAxe;  // the state of a lost axe
            ((IBuildBuyListener)spawner).OnExitBuildBuyMode();
            if (UqfAxes() != 0) throw new McpException("setup: the spawner shows an axe although the mark is set");
            sUqsWould = c[119641]; sUqsFixed = c[119642]; sUqsErrors = c[119643];
            return "uniqueobjectback saved setup SIMULATED: spawner made by " + how + ", mark True, axes 0; ready";
        }

        // The name is in World Adventures' name map; the search covers a game where it is not. The catalogue list of buy mode leaves
        // buydebug out, so this asks for all products and looks only at those with "spawner" or "pangu" in their names.
        static GameObject UqsSpawner(out string how)
        {
            how = "name PanguAxeSpawner";
            IGameObject o = GlobalFunctions.CreateObjectOutOfWorld("PanguAxeSpawner");
            if (o is PanguAxeSpawner) return (GameObject)o;
            string wrong = o == null ? "nothing" : o.GetType().Name;
            if (o != null) o.Destroy();
            int tried = 0;
            foreach (object x in UserToolUtils.GetObjectProductListFiltered(uint.MaxValue, uint.MaxValue, ulong.MaxValue, ulong.MaxValue, ulong.MaxValue, 0, uint.MaxValue, 0, 0))
            {
                BuildBuyProduct p = x as BuildBuyProduct;
                if (p == null) continue;
                string name = ((p.ObjectInstanceName ?? "") + "|" + (p.CatalogName ?? "")).ToLowerInvariant();
                if (name.IndexOf("spawner", StringComparison.Ordinal) < 0 && name.IndexOf("pangu", StringComparison.Ordinal) < 0) continue;
                tried++;
                try { o = GlobalFunctions.CreateObjectOutOfWorld(p.ProductResourceKey); } catch (Exception) { continue; }
                if (o is PanguAxeSpawner) { how = "search by type (the name made " + wrong + ", products tried " + tried + ")"; return (GameObject)o; }
                if (o != null) o.Destroy();
            }
            throw new McpException("setup: no spawner: the name made " + wrong + ", the search by type tried " + tried + " products (World Adventures needed)");
        }

        static string UqsTake(Household h, Sim player, int[] c)
        {
            UniqueObject axe = UqsShown();
            if (axe == null) throw new McpException("setup: no spawner shows an axe to take");
            player.Inventory.ForceAdd(axe);  // the add of EA's PanguAxe.Take.Run
            if (axe.HasBeenDestroyed || !axe.InInventory || !axe.Claimed || (h.UniqueObjectsObtained & UniqueObjectKey.PanguAxe) == 0)
                throw new McpException("setup: the active Sim did not get the axe");
            sUqsFixedAtTake = c[119642];
            sUqsTaken = SimClock.CurrentTime();
            return "uniqueobjectback saved take SIMULATED: axe in the active Sim's inventory, mark True; ready";
        }

        static UniqueObject UqsShown()
        {
            foreach (UniqueObject o in Sims3.Gameplay.Queries.GetObjects<UniqueObject>())
                if (o.SpawnedObjectKey == UniqueObjectKey.PanguAxe && o.Unclaimed && !o.HasBeenDestroyed) return o;
            return null;
        }

        static void UqsRead(Household h, int[] c, string op, Dictionary<string, object> res)
        {
            bool on = (bool)UqfFix("ShortcutOn").Invoke(null, new object[] { "uniqueobjectback" }), mark = (h.UniqueObjectsObtained & UniqueObjectKey.PanguAxe) != 0;
            int axes = UqfAxes(), shown = 0, held = 0;
            foreach (UniqueObject o in Sims3.Gameplay.Queries.GetObjects<UniqueObject>())
            {
                if (o.SpawnedObjectKey != UniqueObjectKey.PanguAxe || o.HasBeenDestroyed) continue;
                if (o.Unclaimed) shown++;
                Sim s = o.InInventory && o.ItemComp.InventoryParent != null ? o.ItemComp.InventoryParent.Owner as Sim : null;
                if (o.Claimed && s != null && s.Household == h) held++;
            }
            // the fix asks for its spawners by interface; the class is the cross-check
            int byClass = Sims3.Gameplay.Queries.GetObjects<PanguAxeSpawner>().Length, byInterface = 0;
            foreach (IUniqueObjectSpawner s in Sims3.Gameplay.Queries.GetObjects<IUniqueObjectSpawner>()) if (s is PanguAxeSpawner) byInterface++;
            int would = c[119641] - sUqsWould, done = c[119642] - sUqsFixed, errors = c[119643] - sUqsErrors;
            string state = "mark " + mark + ", axes " + axes + ", shown by a spawner " + shown + ", in a member's inventory " + held + ", spawners by class " + byClass + ", by interface " + byInterface, verdict;
            bool bad = errors != 0 || byClass == 0 || byInterface != byClass;
            if (op == "loaded")
            {
                res["checked"] = on ? done >= 1 : would >= 1;  // the check after loading came to this household
                verdict = bad ? "BAD" : !on && mark && axes == 0 && would >= 1 && done == 0 ? "BROKEN" : on && !mark && axes == 1 && shown == 1 && done >= 1 ? "FIXED" : "NOBUG";
            }
            else
            {
                float min = SimClock.ElapsedTime(TimeUnit.Minutes, sUqsTaken);
                res["checked"] = min >= 5f;  // the check runs one game minute after loading; keeping a mark has no counter
                state += ", game minutes since the take " + (int)min;
                verdict = !bad && mark && axes == 1 && held == 1 && shown == 0 && c[119642] == sUqsFixedAtTake ? "KEPT" : "BAD";
            }
            res["line"] = "uniqueobjectback saved " + op + " (switch " + (on ? "on" : "off") + "): " + state + "; would " + would + ", fixed " + done + ", errors " + errors + "; verdict: " + verdict;
        }
    }
}
