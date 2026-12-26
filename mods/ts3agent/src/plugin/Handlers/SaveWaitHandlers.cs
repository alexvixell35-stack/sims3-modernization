using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.CookingObjects;
using Sims3.Gameplay.Objects.FoodObjects;
using Sims3.Gameplay.Objects.Toys;
using Sims3.SimIFace;
using Sims3.SimIFace.BuildBuy;
using Sims3.SimIFace.CAS;
using GF = Sims3.Gameplay.Gameflow;

namespace Ts3Agent
{
    // Repro savewait-saveload (docs/12530): two test Sims are inside a wrapped game action when the game is saved, and must still be in it
    // after the load. An adult walks to a group meal (Grab a Serving, OjsServeHook), a child bakes in the toy oven (FwOvenHook).
    //   setup    the meal, the oven and two new Sims of the active household, in the open on its home lot
    //   trigger  gives both orders; a task pauses the game once each hook has its Sim on record and the adult walks
    //   held     what each hook has on record, before the save ("ready" for the until)
    //   loaded   first call after the load: is each Sim in the same action at the same object; then the clock runs. Later calls only look on.
    //   read     the verdict. FIXED = every action caught before the save went on and ended by itself, and no number of these hooks is left.
    //   undo     Sims and objects go
    // Everything is read by reflection and works on the released v0.3.7 too, whose hooks keep the same lists. The Sims are found again by
    // their last name, the objects by type and place.
    public static partial class Handlers
    {
        static void RegisterSaveWait() { Dispatcher.Register("savewait_saveload", SwsRun); }

        const string kSwsLast = "Savewaittest";
        const BindingFlags kSwsAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        const int kSwsServe = 0, kSwsOven = 1;
        static readonly string[] kSwsWhat = { "serving food", "toy oven" };
        static readonly string[] kSwsRecord = { "OjsServe", "FwEntry" };  // what each hook holds
        static readonly int[] kSwsErr = { 4478, 6859 };
        const int kSwsLimitMs = 200000, kSwsHoldMs = 90000;  // our numbers

        static readonly bool[] sSwsHeld = new bool[2], sSwsSame = new bool[2], sSwsEnded = new bool[2], sSwsResult = new bool[2];
        static readonly Vector3[] sSwsAt = new Vector3[2];
        static readonly int[] sSwsErrBase = new int[2];
        static readonly string[] sSwsNow = { "", "" };
        static string sSwsNote = "";
        static bool sSwsReady, sSwsLooked, sSwsDone;
        static int sSwsServings, sSwsStart;

        static Type SwsType(string name)
        {
            foreach (Assembly asm in AppDomain.CurrentDomain.GetAssemblies()) { Type t = asm.GetType(name, false); if (t != null) return t; }
            return null;
        }

        static object SwsStatic(string type, string field)
        {
            Type t = SwsType(type);
            FieldInfo f = t == null ? null : t.GetField(field, kSwsAll);
            return f == null ? null : f.GetValue(null);
        }

        static Sim SwsSim(int part)
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (s != null && !s.HasBeenDestroyed && s.SimDescription != null && s.SimDescription.LastName == kSwsLast && s.SimDescription.Child == (part == kSwsOven)) return s;
            return null;
        }

        static GameObject SwsObject(int part)
        {
            GameObject best = null;
            float near = 1.5f;
            foreach (GameObject o in part == kSwsServe ? (IEnumerable)Sims3.Gameplay.Queries.GetObjects<ServingContainerGroup>() : Sims3.Gameplay.Queries.GetObjects<ToyOven>())
            {
                float d = o == null || o.HasBeenDestroyed ? float.MaxValue : (o.Position - sSwsAt[part]).Length();
                if (d < near) { near = d; best = o; }
            }
            return best;
        }

        // the Sim runs the action this part is about, at the test's own object
        static bool SwsInAction(int part, Sim s)
        {
            InteractionInstance ia = s == null ? null : s.CurrentInteraction;
            if (ia == null || ia.Target == null || ia.Target != SwsObject(part)) return false;
            return part == kSwsServe ? ia is ServingContainerGroup.ServingContainerGroup_GrabAServing : ia is ToyOven.Bake;
        }

        // the hook has this Sim on record (its own list: the same one in v0.3.7)
        static bool SwsOnRecord(int part, Sim s)
        {
            if (s == null) return false;
            if (part == kSwsServe)
            {
                IDictionary d = SwsStatic("Ts3Fixes.Fixes", "sOjsServe") as IDictionary;
                return d != null && d.Contains(s.ObjectId.Value);
            }
            IEnumerable l = SwsStatic("Ts3Fixes.Fixes", "sFwList") as IEnumerable;
            if (l != null) foreach (object e in l) if (SwsWho(e) == s) return true;
            return false;
        }

        static Sim SwsWho(object record)
        {
            FieldInfo f = record.GetType().GetField("Sim", kSwsAll) ?? record.GetType().GetField("Waiter", kSwsAll);
            return f == null ? null : f.GetValue(record) as Sim;
        }

        // SaveHold numbers of this part's hook for a test Sim or a Sim that is gone; -1 = no such table in this build
        static int SwsNumbers(int part)
        {
            IDictionary d = SwsStatic("Ts3Fixes.SaveHold", "sHeld") as IDictionary;
            if (d == null) return -1;
            int n = 0;
            foreach (object o in new ArrayList(d.Values))
            {
                if (o == null || o.GetType().Name != kSwsRecord[part]) continue;
                Sim s = SwsWho(o);
                if (s == null || s.HasBeenDestroyed || s.SimDescription == null || s.SimDescription.LastName == kSwsLast) n++;
            }
            return n;
        }

        static int SwsAllNumbers()
        {
            IDictionary d = SwsStatic("Ts3Fixes.SaveHold", "sHeld") as IDictionary;
            return d == null ? -1 : d.Count;
        }

        static int SwsError(int part)
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            return c == null || c.Length <= kSwsErr[part] ? 0 : c[kSwsErr[part]];
        }

        static object SwsRun(Args a)
        {
            RequireLive();
            Dictionary<string, object> r = Util.Obj();
            switch (a.Str("op", "read"))
            {
                case "setup": SwsUndo(); SwsSetup(r); break;
                case "trigger": SwsTrigger(); r["ordered"] = true; break;
                case "held": SwsHeldLine(r); break;
                case "loaded": SwsLoaded(r); break;
                case "read": r["line"] = SwsVerdict(); break;
                case "undo": SwsUndo(); r["undone"] = true; break;
                default: throw new McpException("savewait_saveload: op setup|trigger|held|loaded|read|undo");
            }
            return r;
        }

        static Sim SwsMake(CASAgeGenderFlags age, Vector3 at)
        {
            SimDescription d = Genetics.MakeSim(age, CASAgeGenderFlags.Female, GameUtils.GetCurrentWorld(), uint.MaxValue);
            if (d == null) throw new McpException("setup: the game made no Sim");
            d.FirstName = "Test"; d.LastName = kSwsLast;
            Household.ActiveHousehold.Add(d);
            Sim s = d.Instantiate(at);
            if (s == null) throw new McpException("setup: a test Sim was not placed");
            TstgHold(s, false);
            return s;
        }

        static void SwsSetup(Dictionary<string, object> r)
        {
            Household hh = Household.ActiveHousehold;
            Lot lot = hh == null ? null : hh.LotHome;
            if (lot == null) throw new McpException("setup: the active household has no home lot");
            Recipe recipe = null;
            foreach (Recipe c in Recipe.Recipes)
                if (c != null && !string.IsNullOrEmpty(c.GroupServingContainer) && c.SingleServingContainer != "PlateChild" && !Recipe.Snacks.Contains(c)) { recipe = c; break; }
            ServingContainerGroup meal = recipe == null ? null : recipe.CreateFinishedFood(Recipe.MealQuantity.Group, Quality.Nice) as ServingContainerGroup;
            if (meal == null) throw new McpException("setup: no group meal");
            TstgPlace(meal, lot);
            meal.AddToWorld();
            meal.BeingUsedAsServingContainer = true;
            sSwsAt[kSwsServe] = meal.Position;
            Sim adult = SwsMake(CASAgeGenderFlags.YoungAdult, meal.Position);
            // a start far enough away that the walk is still going when the game is saved
            bool far = false;
            for (int i = 0; i < 200 && !far; i++)
            {
                if (!TstgTry(adult, lot.GetRandomPosition(false, true), lot, float.MaxValue) || (adult.Position - meal.Position).Length() < 7f || (adult.Position - meal.Position).Length() > 20f) continue;
                Route way = adult.CreateRoute();
                far = way.PlanToPointRadialRange(meal.Position, 1f, 2f, Vector3.UnitZ, 360f, RouteDistancePreference.PreferNearestToRouteOrigin, RouteOrientationPreference.TowardsObject).Succeeded();
            }
            if (!far) throw new McpException("setup: no start 7 to 20 m from the meal with a way to it");
            r["walk_m"] = (adult.Position - meal.Position).Length();

            ToyOven oven = null;
            foreach (BuildBuyProduct p in Catalog())
            {
                if (((p.ObjectInstanceName ?? "") + "|" + (p.CatalogName ?? "")).ToLowerInvariant().IndexOf("oven") < 0) continue;
                GameObject o = GlobalFunctions.CreateObjectOutOfWorld(p.ProductResourceKey) as GameObject;
                oven = o as ToyOven;
                if (oven != null) break;
                if (o != null) o.Destroy();
            }
            r["oven"] = oven != null;
            if (oven == null) { sSwsNote = "no toy oven in the catalogue"; return; }
            TstgPlace(oven, lot);
            oven.AddToWorld();
            sSwsAt[kSwsOven] = oven.Position;
            Sim child = SwsMake(CASAgeGenderFlags.Child, oven.Position);
            bool way2 = false;
            for (int i = 0; i < 40 && !way2; i++)
            {
                if (!TstgTry(child, lot.GetRandomPosition(false, true), lot, float.MaxValue)) continue;
                Route way = child.CreateRoute();
                way2 = way.PlanToSlot(oven, Slot.RoutingSlot_0).Succeeded();  // the slot EA's Bake walks to
            }
            r["oven_way"] = way2;
        }

        static void SwsOrder(int part, Sim s, GameObject target)
        {
            InteractionDefinition def;
            if (part == kSwsServe) def = new ServingContainerGroup.ServingContainerGroup_GrabAServing.Definition(true);
            else
            {
                // EA's own menu entry for one serving of a recipe the child knows
                List<Recipe> known = ToyOven.Bake.GetKnownRecipes(s);
                def = (InteractionDefinition)typeof(ToyOven.Bake).GetNestedType("Definition", kSwsAll).GetConstructor(kSwsAll, null,
                    new Type[] { typeof(Recipe), typeof(Recipe.MealQuantity), typeof(string), typeof(string[]) }, null).Invoke(new object[] { known[0], Recipe.MealQuantity.Single, "Bake", new string[0] });
            }
            s.InteractionQueue.Add(def.CreateInstance(target, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true));
        }

        static void SwsTrigger()
        {
            sSwsReady = false; sSwsLooked = false; sSwsDone = false;
            for (int i = 0; i < 2; i++) { sSwsHeld[i] = sSwsSame[i] = sSwsEnded[i] = sSwsResult[i] = false; sSwsErrBase[i] = SwsError(i); }
            if (SwsSim(kSwsServe) == null || SwsObject(kSwsServe) == null) throw new McpException("savewait_saveload: run op setup first");
            Simulator.AddObject(new SwsTask());
            GF.SetGameSpeed(Sims3.SimIFace.Gameflow.GameSpeed.Normal, GF.SetGameSpeedContext.User);
        }

        sealed class SwsTask : Task
        {
            public override void Simulate()
            {
                try { SwsCatch(); }
                finally { Simulator.DestroyObject(ObjectId); }
            }
        }

        // Gone before the save: it ends as soon as the game is paused.
        static void SwsCatch()
        {
            int from = System.Environment.TickCount;
            try
            {
                Sim child = SwsSim(kSwsOven), adult = SwsSim(kSwsServe);
                GameObject oven = SwsObject(kSwsOven);
                if (child != null && oven != null)
                {
                    SwsOrder(kSwsOven, child, oven);
                    while (!(SwsInAction(kSwsOven, child) && SwsOnRecord(kSwsOven, child)) && System.Environment.TickCount - from < kSwsHoldMs / 3) Simulator.Sleep(0u);
                }
                Vector3 start = adult.Position;
                SwsOrder(kSwsServe, adult, SwsObject(kSwsServe));
                int again = 0;
                while (!(SwsInAction(kSwsServe, adult) && SwsOnRecord(kSwsServe, adult) && (adult.Position - start).Length() > 1f) && System.Environment.TickCount - from < kSwsHoldMs)
                {
                    if (adult.InteractionQueue.Count == 0 && again < 3) { again++; SwsOrder(kSwsServe, adult, SwsObject(kSwsServe)); }
                    Simulator.Sleep(0u);
                }
            }
            catch (ResetException) { throw; }
            catch (Exception e) { sSwsNote = "orders: " + e.GetType().Name; }
            GF.SetGameSpeed(Sims3.SimIFace.Gameflow.GameSpeed.Pause, GF.SetGameSpeedContext.User);
            for (int i = 0; i < 2; i++) { Sim s = SwsSim(i); sSwsHeld[i] = SwsInAction(i, s) && SwsOnRecord(i, s); }
            if (!sSwsHeld[kSwsServe] && sSwsNote.Length == 0)
            {
                Sim a = SwsSim(kSwsServe);
                sSwsNote = "the adult: " + SwsDoing(a) + (a == null ? "" : ", in the queue " + a.InteractionQueue.Count + ", " + (a.Position - sSwsAt[kSwsServe]).Length().ToString("0.0") + " m from the meal, on record " + SwsOnRecord(kSwsServe, a));
            }
            ServingContainerGroup meal = SwsObject(kSwsServe) as ServingContainerGroup;
            sSwsServings = meal == null ? 0 : meal.NumServingsLeft;
            sSwsReady = true;
        }

        static void SwsHeldLine(Dictionary<string, object> r)
        {
            r["ready"] = sSwsReady;
            string line = "before the save:";
            int n = 0;
            for (int i = 0; i < 2; i++)
            {
                if (sSwsHeld[i]) n++;
                line += " " + kSwsWhat[i] + " in the hook " + (sSwsHeld[i] ? "yes" : "no") + ", numbers held " + SwsNumbers(i) + ";";
            }
            r["line"] = line + " actions caught " + n + (sSwsNote.Length > 0 ? " (" + sSwsNote + ")" : "");
        }

        static string SwsDoing(Sim s) { return s == null ? "Sim gone" : s.CurrentInteraction == null ? "nothing" : s.CurrentInteraction.GetType().Name; }

        // the action did its work: a serving left the meal; the child has a plate that is out of the oven
        static bool SwsWorked(int part, Sim s)
        {
            if (part == kSwsServe) { ServingContainerGroup meal = SwsObject(kSwsServe) as ServingContainerGroup; return meal != null && meal.NumServingsLeft < sSwsServings; }
            GameObject oven = SwsObject(kSwsOven);
            foreach (PlateChild p in Sims3.Gameplay.Queries.GetObjects<PlateChild>())
                if (p != null && !p.HasBeenDestroyed && p.Parent != oven && s != null && (p.Parent == s || (p.Position - s.Position).Length() < 3f)) return true;
            return false;
        }

        static void SwsLoaded(Dictionary<string, object> r)
        {
            if (!sSwsLooked)
            {
                for (int i = 0; i < 2; i++) { Sim s = SwsSim(i); sSwsSame[i] = SwsInAction(i, s); sSwsNow[i] = SwsDoing(s); }
                sSwsLooked = true;
                sSwsStart = System.Environment.TickCount;
                r["speed_at_first_look"] = GF.CurrentGameSpeed.ToString();
                GF.SetGameSpeed(Sims3.SimIFace.Gameflow.GameSpeed.Normal, GF.SetGameSpeedContext.User);
            }
            bool open = false;
            for (int i = 0; i < 2; i++)
            {
                if (!sSwsHeld[i] || !sSwsSame[i] || sSwsEnded[i]) continue;
                Sim s = SwsSim(i);
                if (SwsInAction(i, s)) { open = true; continue; }
                sSwsEnded[i] = true;
                sSwsResult[i] = SwsWorked(i, s);
            }
            sSwsDone = !open || System.Environment.TickCount - sSwsStart > kSwsLimitMs;
            r["done"] = sSwsDone;
            r["line"] = SwsVerdict();
        }

        static string SwsVerdict()
        {
            if (!sSwsLooked) return "savewait after the load: not looked at yet; verdict: not triggered";
            string line = "savewait after the load:";
            int caught = 0, good = 0, left = 0, errors = 0;
            for (int i = 0; i < 2; i++)
            {
                int n = SwsNumbers(i), e = SwsError(i) - sSwsErrBase[i];
                if (n > 0) left += n;
                if (e > 0) errors += e;
                line += " " + kSwsWhat[i] + ": ";
                if (!sSwsHeld[i]) { line += "not caught before the save;"; continue; }
                caught++;
                bool ok = sSwsSame[i] && sSwsEnded[i] && sSwsResult[i];
                if (ok) good++;
                line += !sSwsSame[i] ? "LOST (now " + sSwsNow[i] + ");" : !sSwsEnded[i] ? "same action, still going;" : ok ? "KEPT, ended with its result;" : "same action, ended without its result;";
            }
            string verdict = caught == 0 ? "not triggered" : !sSwsDone ? "not triggered (still running)" : good == caught && left == 0 && errors == 0 ? "FIXED" : "BUG";
            return line + " kept " + good + " of " + caught + "; numbers of these hooks left " + left + " (all hooks in town " + SwsAllNumbers() + "); errors " + errors
                + (sSwsNote.Length > 0 ? "; " + sSwsNote : "") + "; verdict: " + verdict;
        }

        static void SwsUndo()
        {
            for (int i = 0; i < 2; i++)
            {
                Sim s;
                while ((s = SwsSim(i)) != null)
                {
                    SimDescription d = s.SimDescription;
                    foreach (ServingContainerSingle p in Sims3.Gameplay.Queries.GetObjects<ServingContainerSingle>())
                        if (p != null && !p.HasBeenDestroyed && p.Parent == s) p.Destroy();
                    s.Destroy();
                    if (d.Household != null) d.Household.RemoveSimKeepHousehold(d);
                    d.Dispose();
                    if (!s.HasBeenDestroyed) break;
                }
                GameObject o = SwsObject(i);
                if (o != null) o.Destroy();
            }
            sTstg.RemoveAll(delegate (TstgSim t) { return t.Who == null || t.Who.HasBeenDestroyed; });
            sSwsReady = false; sSwsLooked = false; sSwsDone = false; sSwsNote = "";
        }
    }
}
