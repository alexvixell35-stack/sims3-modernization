using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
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
    // Repro savewait-saveload (docs/12530, 12531): test Sims are inside a wrapped game action when the game is saved. An adult walks to a
    // group meal (Grab a Serving, OjsServeHook), a child bakes in the toy oven (FwOvenHook), a man walks to a rabbit hole (RheEnterHook).
    //   setup    the meal, the oven and new Sims of the active household; without a rabbit hole that part is left out
    //   trigger  gives the orders; a task pauses the game once each hook has its Sim
    //   held     who is caught, and what the game reads as the stack of each Sim's task; notes the savefail counters ("ready" for the until)
    //   saved    after the save, before the load: how far those counters went up
    //   loaded   what each Sim does after the load, for information; then the clock runs. Later calls only look on.
    //   read     the verdict, from the game's own report at the save: a task of ours it could not write = BUG, none = FIXED
    //   undo     Sims and objects go
    // Everything is read by reflection and works on the released v0.3.7 too, which counts failed tasks the same way. The Sims are found
    // again by their last name, age and gender, the objects by type and place.
    public static partial class Handlers
    {
        static void RegisterSaveWait() { Dispatcher.Register("savewait_saveload", SwsRun); }

        const string kSwsLast = "Savewaittest";
        const BindingFlags kSwsAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        const int kSwsServe = 0, kSwsOven = 1, kSwsHole = 2, kSwsParts = 3;
        static readonly string[] kSwsWhat = { "serving food", "toy oven", "rabbit hole" };
        static readonly string[] kSwsRecord = { "OjsServe", "FwEntry", "" };  // what each hook holds; the rabbit hole hook holds no number
        static readonly int[] kSwsErr = { 4478, 6859, 3587 };
        const int kSwsLimitMs = 200000, kSwsHoldMs = 90000;  // our numbers

        static readonly bool[] sSwsHeld = new bool[kSwsParts], sSwsSame = new bool[kSwsParts], sSwsEnded = new bool[kSwsParts], sSwsResult = new bool[kSwsParts];
        static readonly Vector3[] sSwsAt = new Vector3[kSwsParts];
        static readonly int[] sSwsErrBase = new int[kSwsParts];
        static readonly string[] sSwsNow = { "", "", "" }, sSwsAtLoad = { "", "", "" }, sSwsStack = { "", "", "" };
        static readonly string[] kSwsCount = { "sSfOursAll", "sSfGameAll", "sSfUnkAll" };  // tasks the game could not write, this session (SaveStackHooks.cs)
        static readonly int[] sSwsCountBase = { -1, -1, -1 }, sSwsUp = new int[3];
        static string sSwsNote = "", sSwsLeftOut = "";
        static Vector3 sSwsFrom;
        static bool sSwsReady, sSwsSaved, sSwsLooked, sSwsDone;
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
                if (s != null && !s.HasBeenDestroyed && s.SimDescription != null && s.SimDescription.LastName == kSwsLast
                    && s.SimDescription.Child == (part == kSwsOven) && s.IsMale == (part == kSwsHole)) return s;
            return null;
        }

        static GameObject SwsObject(int part)
        {
            GameObject best = null;
            float near = 1.5f;
            foreach (GameObject o in part == kSwsServe ? (IEnumerable)Sims3.Gameplay.Queries.GetObjects<ServingContainerGroup>()
                : part == kSwsHole ? (IEnumerable)Sims3.Gameplay.Queries.GetObjects<RabbitHole>() : Sims3.Gameplay.Queries.GetObjects<ToyOven>())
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
            return part == kSwsServe ? ia is ServingContainerGroup.ServingContainerGroup_GrabAServing : part == kSwsHole ? ia is RabbitHole.VisitRabbitHole : ia is ToyOven.Bake;
        }

        // the hook has this Sim on record (its own list: the same one in v0.3.7)
        static bool SwsOnRecord(int part, Sim s)
        {
            if (s == null) return false;
            // v0.3.7 keeps no list for this hook. The walk to the door happens inside it: on the way = in the hook.
            if (part == kSwsHole) return !(s.Posture is InRabbitHolePosture) && (s.Position - sSwsFrom).Length() > 1f && (s.Position - SwsDoor(SwsObject(part) as RabbitHole)).Length() > 4f;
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

        static Vector3 SwsDoor(RabbitHole hole)
        {
            return hole == null ? Vector3.OutOfWorld : hole.RabbitHoleProxy.GetPositionOfSlot(hole.RabbitHoleProxy.EnterSlots[0]);
        }

        static int SwsCount(int i) { object o = SwsStatic("Ts3Fixes.Fixes", kSwsCount[i]); return o is int ? (int)o : -1; }

        // The stack the game would write for this Sim. "none" = its task is not asleep: the game saves the Sim without a stack and reports no failure.
        static string SwsStackOf(Sim s)
        {
            if (s == null) return "Sim gone";
            try
            {
                MethodInfo get = typeof(ScriptCore.ScriptProxy).Assembly.GetType("ScriptCore.TaskControl").GetMethod("GetTaskContext", kSwsAll);
                object[] args = { s.ObjectId.Value, true, null };
                if (!(bool)get.Invoke(null, args)) return "not readable";
                Array frames = args[2].GetType().GetField("mFrames").GetValue(args[2]) as Array;
                if (frames == null) return "none";
                string hook = "no hook of ours", last = "?";
                foreach (object f in frames)
                {
                    MethodBase m = MethodBase.GetMethodFromHandle((RuntimeMethodHandle)f.GetType().GetField("mMethodHandle").GetValue(f));
                    if (m == null || m.DeclaringType == null) continue;
                    last = m.DeclaringType.Name + "." + m.Name;
                    if (m.DeclaringType.FullName.StartsWith("Ts3Fixes.")) hook = last;
                }
                return frames.Length + " frames, " + hook + ", waits in " + last;
            }
            catch (Exception e) { return "not readable (" + e.GetType().Name + ")"; }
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
                case "saved": SwsSavedNow(r); break;
                case "loaded": SwsLoaded(r); break;
                case "read": r["line"] = SwsVerdict(); break;
                case "undo": SwsUndo(); r["undone"] = true; break;
                default: throw new McpException("savewait_saveload: op setup|trigger|held|saved|loaded|read|undo");
            }
            return r;
        }

        static Sim SwsMake(CASAgeGenderFlags age, CASAgeGenderFlags gender, Vector3 at)
        {
            SimDescription d = Genetics.MakeSim(age, gender, GameUtils.GetCurrentWorld(), uint.MaxValue);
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
            Sim adult = SwsMake(CASAgeGenderFlags.YoungAdult, CASAgeGenderFlags.Female, meal.Position);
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
            SwsSetupHole(r);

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
            Sim child = SwsMake(CASAgeGenderFlags.Child, CASAgeGenderFlags.Female, oven.Position);
            bool way2 = false;
            for (int i = 0; i < 40 && !way2; i++)
            {
                if (!TstgTry(child, lot.GetRandomPosition(false, true), lot, float.MaxValue)) continue;
                Route way = child.CreateRoute();
                way2 = way.PlanToSlot(oven, Slot.RoutingSlot_0).Succeeded();  // the slot EA's Bake walks to
            }
            r["oven_way"] = way2;
        }

        // EA's own Visit entry at this building, if this Sim may take it now
        static InteractionDefinition SwsVisit(RabbitHole hole, Sim s)
        {
            if (hole == null || hole.Interactions == null) return null;
            foreach (InteractionObjectPair iop in hole.Interactions)
            {
                if (iop == null || !(iop.InteractionDefinition is RabbitHole.VisitRabbitHole.Definition)) continue;
                InteractionInstanceParameters p = new InteractionInstanceParameters(iop, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                GreyedOutTooltipCallback why = null;
                if (IUtil.IsPass(iop.InteractionDefinition.Test(ref p, ref why))) return iop.InteractionDefinition;
            }
            return null;
        }

        // A man 25 to 45 m from the door of a building he can visit and walk to. None = this part is left out.
        static void SwsSetupHole(Dictionary<string, object> r)
        {
            sSwsLeftOut = "no rabbit hole he can visit and walk to";
            Sim man = null;
            int tried = 0;
            foreach (RabbitHole hole in Sims3.Gameplay.Queries.GetObjects<RabbitHole>())
            {
                if (hole == null || hole.HasBeenDestroyed || hole.LotCurrent == null || hole.LotCurrent.IsWorldLot || hole.RabbitHoleProxy == null || hole.RabbitHoleProxy.EnterSlots.Count == 0) continue;
                if (man == null) man = SwsMake(CASAgeGenderFlags.YoungAdult, CASAgeGenderFlags.Male, sSwsAt[kSwsServe]);
                if (SwsVisit(hole, man) == null) continue;
                if (++tried > 10) break;
                Vector3 door = SwsDoor(hole);
                for (int i = 0; i < 12; i++)
                {
                    float turn = i * 0.5236f;  // twelve directions
                    Vector3 pos, fwd;
                    World.FindGoodLocationParams f = new World.FindGoodLocationParams(door + new Vector3((float)Math.Sin(turn), 0f, (float)Math.Cos(turn)) * 32f);
                    if (!GlobalFunctions.FindGoodLocation(man, f, out pos, out fwd) || !World.IsPositionOutside(pos) || (pos - door).Length() < 25f || (pos - door).Length() > 45f) continue;
                    man.SetPosition(pos);
                    man.SetForward(fwd);
                    Route way = man.CreateRoute();
                    // the markers in the doors, as the game's own walk to the entrance does it
                    foreach (Slot slot in hole.RabbitHoleProxy.EnterSlots)
                        if (hole.RabbitHoleProxy.SlotToSlotInfo.ContainsKey(slot) && hole.RabbitHoleProxy.SlotToSlotInfo[slot].Footprint != null)
                            way.AddObjectToIgnoreForRoute(hole.RabbitHoleProxy.SlotToSlotInfo[slot].Footprint.ObjectId);
                    if (!way.PlanToSlot(hole.RabbitHoleProxy, hole.RabbitHoleProxy.EnterSlots.ToArray()).Succeeded()) continue;
                    sSwsAt[kSwsHole] = hole.Position;
                    sSwsLeftOut = "";
                    r["hole"] = hole.GetType().Name;
                    r["hole_walk_m"] = (pos - door).Length();
                    return;
                }
            }
            if (man != null) SwsDrop(man);
        }

        static void SwsOrder(int part, Sim s, GameObject target)
        {
            InteractionDefinition def;
            if (part == kSwsServe) def = new ServingContainerGroup.ServingContainerGroup_GrabAServing.Definition(true);
            else if (part == kSwsHole)
            {
                def = SwsVisit(target as RabbitHole, s);
                if (def == null) return;
            }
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
            sSwsReady = false; sSwsSaved = false; sSwsLooked = false; sSwsDone = false;
            for (int i = 0; i < kSwsParts; i++) { sSwsHeld[i] = sSwsSame[i] = sSwsEnded[i] = sSwsResult[i] = false; sSwsErrBase[i] = SwsError(i); sSwsAtLoad[i] = sSwsStack[i] = ""; }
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
                // the longer walk first: it is still going when the adult is on his way
                Sim man = SwsSim(kSwsHole);
                GameObject hole = SwsObject(kSwsHole);
                if (sSwsLeftOut.Length == 0 && man != null && hole != null)
                {
                    sSwsFrom = man.Position;
                    int since = System.Environment.TickCount;
                    SwsOrder(kSwsHole, man, hole);
                    while (!(SwsInAction(kSwsHole, man) && SwsOnRecord(kSwsHole, man)) && man.InteractionQueue.Count > 0 && System.Environment.TickCount - since < kSwsHoldMs / 3) Simulator.Sleep(0u);
                }
                from = System.Environment.TickCount;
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
            for (int i = 0; i < kSwsParts; i++) { Sim s = SwsSim(i); sSwsHeld[i] = SwsInAction(i, s) && SwsOnRecord(i, s); }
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
            for (int i = 0; i < kSwsParts; i++)
            {
                if (sSwsHeld[i]) n++;
                if (sSwsReady) sSwsStack[i] = SwsStackOf(SwsSim(i));
                line += " " + kSwsWhat[i] + (i == kSwsHole && sSwsLeftOut.Length > 0 ? " left out: " + sSwsLeftOut + ";"
                    : " in the hook " + (sSwsHeld[i] ? "yes" : "no") + ", numbers held " + SwsNumbers(i) + ", stack: " + sSwsStack[i] + ";");
            }
            for (int i = 0; i < kSwsCount.Length; i++) sSwsCountBase[i] = SwsCount(i);  // the last call before the save counts
            r["line"] = line + " actions caught " + n + (sSwsNote.Length > 0 ? " (" + sSwsNote + ")" : "");
        }

        // The save is written, the load has not begun.
        static void SwsSavedNow(Dictionary<string, object> r)
        {
            for (int i = 0; i < kSwsCount.Length; i++) sSwsUp[i] = SwsCount(i) - sSwsCountBase[i];
            sSwsSaved = sSwsReady && sSwsCountBase[0] >= 0;
            World.OnWorldLoadFinishedEventHandler -= SwsAtLoad;
            World.OnWorldLoadFinishedEventHandler += SwsAtLoad;
            r["line"] = SwsReport();
            for (int i = 0; i < kSwsParts; i++) if (sSwsHeld[i]) r["stack_" + kSwsWhat[i].Replace(' ', '_')] = sSwsStack[i];
            if (sSwsLeftOut.Length > 0) r["left_out"] = sSwsLeftOut;
        }

        // the first moment after the load, before the clock runs
        static void SwsAtLoad(object sender, EventArgs e)
        {
            World.OnWorldLoadFinishedEventHandler -= SwsAtLoad;
            try { for (int i = 0; i < kSwsParts; i++) { Sim s = SwsSim(i); sSwsAtLoad[i] = SwsDoing(s) + (s == null ? "" : ", in the queue " + s.InteractionQueue.Count); } }
            catch (Exception x) { sSwsAtLoad[0] = "not readable (" + x.GetType().Name + ")"; }
        }

        // what the game reported at the save, and the verdict from it
        static string SwsReport()
        {
            int caught = 0;
            foreach (bool h in sSwsHeld) if (h) caught++;
            // short: the runner cuts long lines in the middle; the stacks are in the answer of "saved"
            string line = "at the save: caught";
            for (int i = 0; i < kSwsParts; i++) if (sSwsHeld[i]) line += " " + kSwsWhat[i] + ",";
            if (sSwsLeftOut.Length > 0) line += " rabbit hole left out,";
            if (!sSwsSaved) return line + " no report of the save; verdict: not triggered";
            return line + " not written: ours +" + sSwsUp[0] + ", game +" + sSwsUp[1] + ", unknown +" + sSwsUp[2]
                + "; verdict: " + (caught == 0 ? "not triggered" : sSwsUp[0] > 0 ? "BUG" : "FIXED");
        }

        static string SwsDoing(Sim s) { return s == null ? "Sim gone" : s.CurrentInteraction == null ? "nothing" : s.CurrentInteraction.GetType().Name; }

        // the action did its work: a serving left the meal; the child has a plate that is out of the oven
        static bool SwsWorked(int part, Sim s)
        {
            if (part == kSwsServe) { ServingContainerGroup meal = SwsObject(kSwsServe) as ServingContainerGroup; return meal != null && meal.NumServingsLeft < sSwsServings; }
            if (part == kSwsHole) return s != null && s.Posture is InRabbitHolePosture;
            GameObject oven = SwsObject(kSwsOven);
            foreach (PlateChild p in Sims3.Gameplay.Queries.GetObjects<PlateChild>())
                if (p != null && !p.HasBeenDestroyed && p.Parent != oven && s != null && (p.Parent == s || (p.Position - s.Position).Length() < 3f)) return true;
            return false;
        }

        static void SwsLoaded(Dictionary<string, object> r)
        {
            if (!sSwsLooked)
            {
                for (int i = 0; i < kSwsParts; i++) { Sim s = SwsSim(i); sSwsSame[i] = SwsInAction(i, s); sSwsNow[i] = SwsDoing(s); }
                sSwsLooked = true;
                sSwsStart = System.Environment.TickCount;
                r["speed_at_first_look"] = GF.CurrentGameSpeed.ToString();
                GF.SetGameSpeed(Sims3.SimIFace.Gameflow.GameSpeed.Normal, GF.SetGameSpeedContext.User);
            }
            bool open = false;
            for (int i = 0; i < kSwsParts; i++)
            {
                if (!sSwsHeld[i] || !sSwsSame[i] || sSwsEnded[i]) continue;
                Sim s = SwsSim(i);
                if (SwsInAction(i, s) && !(i == kSwsHole && SwsWorked(i, s))) { open = true; continue; }  // a visit lasts hours: inside is enough
                sSwsEnded[i] = true;
                sSwsResult[i] = SwsWorked(i, s);
            }
            sSwsDone = !open || System.Environment.TickCount - sSwsStart > kSwsLimitMs;
            r["done"] = sSwsDone;
            r["line"] = SwsVerdict();
        }

        static string SwsVerdict()
        {
            string line = "";
            if (sSwsLooked)
            {
                line = "after the load (information):";
                int left = 0, errors = 0;
                for (int i = 0; i < kSwsParts; i++)
                {
                    int n = SwsNumbers(i), e = SwsError(i) - sSwsErrBase[i];
                    if (n > 0) left += n;
                    if (e > 0) errors += e;
                    if (!sSwsHeld[i]) continue;
                    line += " " + kSwsWhat[i] + ": at load " + sSwsAtLoad[i] + ", then " + (!sSwsSame[i] ? "another action (" + sSwsNow[i] + ");" : !sSwsEnded[i] ? "same action, still going;"
                        : sSwsResult[i] ? "same action, ended with its result;" : "same action, ended without its result;");
                }
                line += " numbers of these hooks left " + left + " (all hooks in town " + SwsAllNumbers() + "); errors " + errors + "; ";
            }
            return line + (sSwsNote.Length > 0 ? sSwsNote + "; " : "") + SwsReport();
        }

        static void SwsDrop(Sim s)
        {
            SimDescription d = s.SimDescription;
            foreach (ServingContainerSingle p in Sims3.Gameplay.Queries.GetObjects<ServingContainerSingle>())
                if (p != null && !p.HasBeenDestroyed && p.Parent == s) p.Destroy();
            s.Destroy();
            if (d.Household != null) d.Household.RemoveSimKeepHousehold(d);
            d.Dispose();
        }

        static void SwsUndo()
        {
            for (int i = 0; i < kSwsParts; i++)
            {
                Sim s;
                while ((s = SwsSim(i)) != null)
                {
                    SwsDrop(s);
                    if (!s.HasBeenDestroyed) break;
                }
                GameObject o = i == kSwsHole ? null : SwsObject(i);  // the building is the town's
                if (o != null) o.Destroy();
            }
            sTstg.RemoveAll(delegate (TstgSim t) { return t.Who == null || t.Who.HasBeenDestroyed; });
            World.OnWorldLoadFinishedEventHandler -= SwsAtLoad;
            sSwsReady = false; sSwsSaved = false; sSwsLooked = false; sSwsDone = false; sSwsNote = ""; sSwsLeftOut = "";
        }
    }
}
