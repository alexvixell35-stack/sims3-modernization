using System;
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
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.Gameplay.Objects.FoodObjects;
using Sims3.Gameplay.Objects.Gardening;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.Objects.Insect;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.Objects.Pets;
using Sims3.Gameplay.Objects.Plumbing;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.TuningValues;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.Store.Objects;

namespace Ts3Agent
{
    // Forced repros for docs/12344, one agent step per switch: ops start, step, read, undo. "start" prepares the run, every "step" carries
    // it on until it has to wait (done = true at the end), "read" prints "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG".
    // Every run also makes its controls, in which no counter may move: a control that goes wrong ends the run with "error"; an error that
    // begins with "setup:" says nothing about the fix. Never save afterwards.
    public static partial class Handlers
    {
        static void RegisterForceSiblings2()
        {
            Dispatcher.Register("wallworkout_force", SbtfWall);
            Dispatcher.Register("fertilizehelped_force", SbtfFeed);
            Dispatcher.Register("nightowlfun_force", SbtfOwlFun);
            Dispatcher.Register("cleanwish_force", SbtfClean);
            Dispatcher.Register("sonicbathwish_force", SbtfBath);
            Dispatcher.Register("piggyeats_force", SbtfPiggy);
            Dispatcher.Register("nightowlcost_force", SbtfOwlCost);
        }

        const BindingFlags kSbtfAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        delegate bool SbtfCond();
        delegate bool SbtfWant(Sim s);
        delegate void SbtfBack();

        static IEnumerator<string> sSbtfRun;
        static string sSbtfSwitch, sSbtfState, sSbtfError, sSbtfWhat;
        static bool sSbtfDone, sSbtfBug, sSbtfGood;
        static int[] sSbtfBase;
        static int sSbtfWould, sSbtfFixed;
        static readonly List<SbtfBack> sSbtfBack = new List<SbtfBack>();  // what undo has to take back, the newest first
        static readonly List<Sim> sSbtfPicked = new List<Sim>();

        // Each command asks for live mode itself: tools/harness/realism.ts reads the gate from the registered method.
        static object SbtfWall(Args a)
        {
            RequireLive();
            return SbtfOp(a, "wallworkout");
        }

        static object SbtfFeed(Args a)
        {
            RequireLive();
            return SbtfOp(a, "fertilizehelped");
        }

        static object SbtfOwlFun(Args a)
        {
            RequireLive();
            return SbtfOp(a, "nightowlfun");
        }

        static object SbtfClean(Args a)
        {
            RequireLive();
            return SbtfOp(a, "cleanwish");
        }

        static object SbtfBath(Args a)
        {
            RequireLive();
            return SbtfOp(a, "sonicbathwish");
        }

        static object SbtfPiggy(Args a)
        {
            RequireLive();
            return SbtfOp(a, "piggyeats");
        }

        static object SbtfOwlCost(Args a)
        {
            RequireLive();
            return SbtfOp(a, "nightowlcost");
        }

        static object SbtfOp(Args a, string sw)
        {
            string op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "undo") { r["undone"] = SbtfUndo(); return r; }
            if (op == "start")
            {
                SbtfUndo();
                sSbtfBack.Add(FrspBack);  // the last thing undo does: moved Sims go back
                sSbtfSwitch = sw;
                sSbtfRun = SbtfRunOf(sw).GetEnumerator();
                op = "step";
            }
            if (sSbtfSwitch != sw) throw new McpException(sw + "_force: run op start first");
            if (op == "step")
            {
                if (sSbtfRun != null)
                {
                    try
                    {
                        if (sSbtfRun.MoveNext()) sSbtfState = sSbtfRun.Current;
                        else { sSbtfRun = null; sSbtfDone = true; sSbtfState = "done"; }
                    }
                    catch (Exception e) { sSbtfRun = null; sSbtfError = sSbtfState + ": " + e.Message; }
                }
                r["done"] = sSbtfDone; r["state"] = sSbtfState;
                if (sSbtfError != null) r["error"] = sSbtfError;
                return r;
            }
            if (op != "read") throw new McpException(sw + "_force: op start|step|read|undo");
            if (!sSbtfDone) throw new McpException(sw + "_force: the run is not finished: " + (sSbtfError ?? sSbtfState));
            string verdict = sSbtfBug && !sSbtfGood && sSbtfWould > 0 && sSbtfFixed == 0 ? "BROKEN" : sSbtfGood && !sSbtfBug && sSbtfFixed > 0 && sSbtfWould == 0 ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (ModOn(sw) == true ? "on" : "off") + "): " + sSbtfWhat + "; controls ok; would " + sSbtfWould + ", fixed " + sSbtfFixed + "; verdict: " + verdict;
            return r;
        }

        static IEnumerable<string> SbtfRunOf(string sw)
        {
            switch (sw)
            {
                case "wallworkout": return SbtfWallRun();
                case "fertilizehelped": return SbtfFeedRun();
                case "nightowlfun": return SbtfOwlFunRun();
                case "cleanwish": return SbtfCleanRun();
                case "sonicbathwish": return SbtfBathRun();
                case "piggyeats": return SbtfPiggyRun();
                default: return SbtfOwlCostRun();
            }
        }

        static int SbtfUndo()
        {
            int n = sSbtfBack.Count;
            sSbtfRun = null; sSbtfSwitch = null; sSbtfState = null; sSbtfError = null; sSbtfWhat = null; sSbtfBase = null;
            sSbtfDone = sSbtfBug = sSbtfGood = false; sSbtfWould = sSbtfFixed = 0;
            for (int i = n - 1; i >= 0; i--)
                try { sSbtfBack[i](); }
                catch (Exception e) { sAsyncLog.Add("siblings 2 undo: " + e.Message); }
            sSbtfBack.Clear();
            return n;
        }

        // ---- counters: would, fixed, errors ------------------------------------------------------------------------------

        static int[] SbtfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 117811) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static void SbtfMark() { sSbtfBase = (int[])SbtfCounters().Clone(); }

        static int SbtfMoved(int which)
        {
            string sw = sSbtfSwitch;
            int slot = (sw == "wallworkout" ? 117791 : sw == "fertilizehelped" ? 117794 : sw == "nightowlfun" ? 117797 : sw == "cleanwish" ? 117800 : sw == "sonicbathwish" ? 117803 : sw == "piggyeats" ? 117806 : 117809) + which;
            return SbtfCounters()[slot] - sSbtfBase[slot];
        }

        // The end of the case under test: its counters, and no errors.
        static void SbtfTake()
        {
            sSbtfWould = SbtfMoved(0); sSbtfFixed = SbtfMoved(1);
            if (SbtfMoved(2) != 0) throw new McpException("errors counted: " + SbtfMoved(2));
        }

        static void SbtfControl(string name, bool ok)
        {
            if (!ok) throw new McpException("control failed: " + name);
            if (SbtfMoved(0) != 0 || SbtfMoved(1) != 0 || SbtfMoved(2) != 0) throw new McpException("control failed, a counter moved: " + name);
        }

        // ---- waiting, orders, Sims, objects --------------------------------------------------------------------------------

        static object SbtfGet(object o, Type t, string f) { return t.GetField(f, kSbtfAll).GetValue(o); }

        static IEnumerable<string> SbtfUntil(string what, float minutes, SbtfCond ready)
        {
            DateAndTime from = SimClock.CurrentTime();
            while (!ready())
            {
                if (SimClock.ElapsedTime(TimeUnit.Minutes, from) > minutes) throw new McpException("not within " + minutes + " Sim minutes");
                yield return what;
            }
        }

        static InteractionInstance SbtfOrder(InteractionDefinition def, GameObject target, Sim s)
        {
            InteractionInstance i = def.CreateInstance(target, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            if (i == null || !s.InteractionQueue.Add(i)) throw new McpException("the queue refused EA's order");
            return i;
        }

        // An idle grown-up resident nobody plays, from another family than those picked before. Undo puts him back.
        static Sim SbtfPick(SbtfWant want)
        {
            if (sSbtfPicked.Count == 0) sSbtfBack.Add(delegate { sSbtfPicked.Clear(); });
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (s == null || s.HasBeenDestroyed || !s.InWorld || !s.IsHuman || s.IsSelectable || s.Household == null || s.Household.IsSpecialHousehold || s.LotHome == null || s.Parent != null || s.IsSleeping
                    || !s.SimDescription.YoungAdultOrAbove || s.SimDescription.Elder || s.SimDescription.IsPregnant || s.SimDescription.IsGhost || s.SimDescription.IsRobot || s.SimDescription.IsMummy
                    || s.SimDescription.IsVampire || s.Service != null || s.SimDescription.AssignedRole != null || want != null && !want(s)) continue;
                if (sSbtfPicked.Exists(delegate (Sim x) { return x.Household == s.Household; })) continue;
                Sim me = s;
                sSbtfPicked.Add(me);
                me.InteractionQueue.CancelAllInteractions();
                me.Autonomy.IncrementAutonomyDisabled();
                sSbtfBack.Add(delegate
                {
                    if (me.HasBeenDestroyed) return;
                    me.InteractionQueue.CancelAllInteractions();
                    me.Autonomy.DecrementAutonomyDisabled();
                });
                return me;
            }
            throw new McpException("no idle grown-up resident left");
        }

        static void SbtfDestroy(GameObject o) { if (o != null && !o.HasBeenDestroyed) o.Destroy(); }

        static bool SbtfQueued(Sim s, InteractionInstance i) { return new List<InteractionInstance>(s.InteractionQueue.InteractionList).Contains(i); }

        // Makes a thing by its key in the packs.
        static GameObject SbtfMake(ulong id, uint group, Type cls) { return SbtfMake(id, group, cls, false); }

        // force: EA's class on the body of another object, for Store content, which is not on every machine.
        static GameObject SbtfMake(ulong id, uint group, Type cls, bool force)
        {
            GameObject o = GlobalFunctions.CreateObjectOutOfWorld(new ResourceKey(id, 0x319E4F1Du, group), force ? cls.FullName : null, null) as GameObject;
            if (o == null || o is FailureObject) throw new McpException("setup: the game does not make object " + id.ToString("x") + " (pack missing?)");
            sSbtfBack.Add(delegate { SbtfDestroy(o); });
            if (!cls.IsInstanceOfType(o)) throw new McpException("setup: object " + id.ToString("x") + " is a " + o.GetType().Name + ", not a " + cls.Name);
            return o;
        }

        // Out of doors near the Sim, who is brought to it.
        static GameObject SbtfPut(GameObject o, Sim s)
        {
            Vector3 near = s.LotHome.EntryPoint();
            FrspPlace(o, near, true);
            o.AddToWorld();
            FrspStand(s, o.Position);
            return o;
        }

        static InteractionDefinition SbtfDef(Type owner, string order, string field)
        {
            Type t = owner.GetNestedType(order, kSbtfAll);
            InteractionDefinition d = t == null ? null : SbtfGet(null, t, field) as InteractionDefinition;
            if (d == null) throw new McpException("setup: " + owner.Name + "." + order + "." + field + " not found");
            return d;
        }

        // Runs one of EA's orders to its end.
        static IEnumerable<string> SbtfDo(string what, InteractionDefinition def, GameObject target, Sim s, float minutes)
        {
            InteractionInstance i = SbtfOrder(def, target, s);
            foreach (string w in SbtfUntil(what, minutes, delegate { return !SbtfQueued(s, i); })) yield return w;
        }

        static IEnumerable<string> SbtfStop(Sim s)
        {
            s.InteractionQueue.CancelAllInteractions();
            foreach (string w in SbtfUntil("the order ends", 60f, delegate { return s.InteractionQueue.Count == 0; })) yield return w;
        }

        // Counts one of EA's events of one Sim until undo.
        sealed class SbtfEar
        {
            public int Heard;
            public SbtfEar(EventTypeId id, Sim s)
            {
                EventListener l = EventTracker.AddListener(id, delegate (Event e) { Heard++; return ListenerAction.Keep; }, s);
                sSbtfBack.Add(delegate { EventTracker.RemoveListener(l); });
            }
        }

        // A visible trait. EA refuses one that another trait excludes, and any when a person has all of his: those make room, undo gives them back.
        static void SbtfTrait(Sim s, TraitNames t)
        {
            TraitManager m = s.TraitManager;
            if (m.HasElement(t)) return;
            Trait x;
            while (m.IsConflictingTrait(t, out x) && SbtfTraitOut(s, x)) { }
            while (s.IsHuman && m.TraitsMaxed())
            {
                x = null;
                foreach (Trait y in m.List) if (y.IsVisible && !y.IsReward) x = y;
                if (x == null || !SbtfTraitOut(s, x)) break;
            }
            if (!m.AddElement(t, false)) throw new McpException("setup: the Sim does not take the trait " + t + " (excluded by another trait " + m.IsConflictingTrait(t, out x) + ", all places taken " + m.TraitsMaxed() + ")");
            sSbtfBack.Add(delegate { if (!s.HasBeenDestroyed) s.TraitManager.RemoveElement(t); });
        }

        static bool SbtfTraitOut(Sim s, Trait x)
        {
            TraitNames n = x.Guid;
            if (!x.IsVisible || x.IsReward) return false;
            s.TraitManager.RemoveElement(n);
            if (s.TraitManager.HasElement(n)) return false;
            sSbtfBack.Add(delegate { if (!s.HasBeenDestroyed) s.TraitManager.AddElement(n, false); });
            return true;
        }

        // The step our hook makes behind EA's body, bound by its name in ts3fixes.
        static Delegate SbtfStep(Type d, string name)
        {
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = a.GetType("Ts3Fixes.Fixes", false);
                MethodInfo m = t == null ? null : t.GetMethod(name, kSbtfAll);
                if (m != null) return Delegate.CreateDelegate(d, m);  // bind-ok: our own static method
            }
            throw new McpException("setup: ts3fixes has no " + name);
        }

        static void SbtfVerdict(bool bug, bool good, string what)
        {
            SbtfTake();
            sSbtfBug = bug; sSbtfGood = good; sSbtfWhat = what;
        }

        // ---- wallworkout

        delegate void SbtfFitness(Sim s);

        static IEnumerable<string> SbtfWallRun()
        {
            Sim s = SbtfPick(null);
            SbtfEar worked = new SbtfEar(EventTypeId.kWorkedOut, s), cardio = new SbtfEar(EventTypeId.kCardioTimeAdded, s);

            // control: a real workout on the treadmill, EA counts it
            GameObject mill = SbtfPut(SbtfMake(0x6B0UL, 0u, typeof(Treadmill)), s);
            SbtfMark();
            InteractionInstance run = SbtfOrder(AthleticGameObject.WorkOut.CardioSingleton, mill, s);
            foreach (string w in SbtfUntil("a workout on the treadmill", 180f, delegate { return worked.Heard > 0 && cardio.Heard > 0 || !SbtfQueued(s, run); })) yield return w;
            foreach (string w in SbtfStop(s)) yield return w;
            if (worked.Heard == 0) throw new McpException("setup: the treadmill order ended without a workout" + FrspWhy(run, s));
            int millWorked = worked.Heard, millCardio = cardio.Heard;
            SbtfControl("treadmill: worked out " + millWorked + ", cardio " + millCardio, millCardio > 0);

            // The wall is Store content: EA's class on the body of the base game's xylophone. The climb itself needs the Store's animations; the
            // two calls EA's orders make at its begin and its end are made here.
            RockClimbingWall wall = SbtfMake(0x593UL, 0u, typeof(RockClimbingWall), true) as RockClimbingWall;
            SbtfFitness begin = (SbtfFitness)Delegate.CreateDelegate(typeof(SbtfFitness), wall, typeof(RockClimbingWall).GetMethod("StartFitness", kSbtfAll));  // bind-ok
            SbtfFitness end = (SbtfFitness)Delegate.CreateDelegate(typeof(SbtfFitness), wall, typeof(RockClimbingWall).GetMethod("StopFitness", kSbtfAll));  // bind-ok
            worked.Heard = cardio.Heard = 0;
            SbtfMark();
            begin(s);
            DateAndTime from = SimClock.CurrentTime();
            foreach (string w in SbtfUntil("30 minutes on the wall", 60f, delegate { return SimClock.ElapsedTime(TimeUnit.Minutes, from) >= 30f; })) yield return w;
            end(s);
            SbtfVerdict(worked.Heard == 0 && cardio.Heard == 0, worked.Heard == 1 && cardio.Heard == 1, "30 minutes on the climbing wall: worked out " + worked.Heard + ", cardio " + cardio.Heard + "; treadmill: " + millWorked + ", " + millCardio + " (EA's class on another object's body)");
        }

        // ---- fertilizehelped

        static bool SbtfHelped(Plant p, Sim s) { return ((List<SimDescription>)SbtfGet(p, typeof(Plant), "mSimsWhoHelpedGrow")).Contains(s.SimDescription); }

        delegate void SbtfFed(object order);

        // An apple plant of the planter near the helper's home.
        static Plant SbtfPlant(Sim planter, Sim helper)
        {
            IngredientData apple;
            if (!IngredientData.NameToDataMap.TryGetValue("Apple", out apple)) throw new McpException("setup: no apple in EA's list");
            Soil soil = SbtfMake(0x387UL, 0u, typeof(Soil)) as Soil;
            FrspPlace(soil, helper.LotHome.EntryPoint(), true);
            soil.AddToWorld();
            Ingredient seed = Ingredient.Create(apple);
            sSbtfBack.Add(delegate { SbtfDestroy(seed); });
            Plant p = Plant.CreatePlantFromSeed(seed, soil, planter);
            if (p == null) throw new McpException("setup: EA makes no plant from the apple");
            sSbtfBack.Add(delegate { SbtfDestroy(p); });
            return p;
        }

        // SIMULATED, one command: EA's order is made but not queued. The test makes the line of EA's DoFertilize.Run that puts the fertiliser on
        // the plant, sets EA's mark for it and calls the step our hook makes behind Run. EA's own Run adds no helper anywhere.
        static IEnumerable<string> SbtfFeedRun()
        {
            Sim planter = SbtfPick(null), s = SbtfPick(null);
            SbtfFed after = (SbtfFed)SbtfStep(typeof(SbtfFed), "SbqvFed");
            Plant p = SbtfPlant(planter, s);
            IngredientData manure;
            if (!IngredientData.NameToDataMap.TryGetValue("horseFertilizer", out manure)) throw new McpException("setup: no horse fertiliser in EA's list (Pets missing?)");
            GameObject dung = Ingredient.Create(manure);  // as EA's stall does; the bare object has no ingredient data and so no fertiliser part
            if (dung == null) throw new McpException("setup: EA makes no horse fertiliser");
            sSbtfBack.Add(delegate { SbtfDestroy(dung); });
            if (dung.FertilizerComp == null) throw new McpException("setup: the fertiliser is none for EA");
            if (SbtfHelped(p, s)) throw new McpException("setup: he has a share already");
            InteractionInstance feed = SbtfDef(typeof(Plant), "DoFertilize", "SingletonFertilizeAll").CreateInstance(p, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);

            // control: EA gives a share to who planted, and the order that put nothing on the plant gives none
            SbtfMark();
            after(feed);
            SbtfControl("a share for the planter, none before the fertiliser", SbtfHelped(p, planter) && !SbtfHelped(p, s));

            p.ApplyFertilizer(dung.FertilizerComp.FertilizerValue, Math.Max(1, dung.FertilizerComp.FertilizerDays));
            if (Plant.FertilizePlant.CanBeFertilized(p)) throw new McpException("setup: the plant got no fertiliser");
            feed.GetType().GetField("mDestroyFertilizer", kSbtfAll).SetValue(feed, true);
            SbtfMark();
            after(feed);
            bool share = SbtfHelped(p, s);
            SbtfVerdict(!share, share, "a share in the plant (simulated): after planting True, after fertilising " + share);
            yield break;
        }

        // ---- the two Night Owl switches

        static float SbtfFunFactor(InteractionInstance i)
        {
            foreach (MotiveDelta d in i.MotiveDeltas) if (d.Motive == CommodityKind.Fun) return d.Multiplier;
            throw new McpException("setup: " + i.GetType().Name + " changes no fun in this game's tuning");
        }

        static bool SbtfIs(float a, float b) { return Math.Abs(a - b) < 0.001f; }

        static Sim SbtfOwl()
        {
            Sim s = SbtfPick(delegate (Sim x) { return !x.TraitManager.HasElement(TraitNames.NightOwlTrait) && !x.TraitManager.HasElement(TraitNames.ComputerWhiz); });
            foreach (SkillNames k in new SkillNames[] { SkillNames.Logic, SkillNames.Writing, SkillNames.ArcadeMachine })
            {
                SkillNames skill = k;
                if (s.SkillManager.GetElement(skill) == null) sSbtfBack.Add(delegate { if (!s.HasBeenDestroyed) s.SkillManager.RemoveElement(skill); });
            }
            sSbtfBack.Add(delegate { if (!s.HasBeenDestroyed) s.BuffManager.RemoveElement(BuffNames.PastBedTime); });
            return s;
        }

        // The moodlet of the late hours. EA takes it away by day, so it is given again before every look.
        static void SbtfLate(Sim s)
        {
            if (!s.BuffManager.HasElement(BuffNames.PastBedTime)) s.BuffManager.AddElement(BuffNames.PastBedTime, Origin.FromNightOwlTrait);
            if (!s.BuffManager.HasElement(BuffNames.PastBedTime)) throw new McpException("setup: the Sim does not take the moodlet Past Bedtime");
        }

        // An order of EA that is never run: it begins its changes of motives, `add` is added to the factor on fun as EA's Run does it, and it ends them.
        static float SbtfTryOrder(InteractionDefinition def, GameObject target, Sim s, float add)
        {
            InteractionInstance i = def.CreateInstance(target, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            if (i == null) throw new McpException("setup: EA makes no order for the " + target.GetType().Name);
            i.BeginCommodityUpdates();
            try
            {
                if (add != 0f) i.AlterMotiveMultiplier(CommodityKind.Fun, add);
                return SbtfFunFactor(i);
            }
            finally { i.EndCommodityUpdates(false); }
        }

        // control for both: the telescope, where EA adds the bonus to a gain of fun. The order is not run, the test adds the bonus as EA's Run does.
        static void SbtfGaze(Sim s, float bonus)
        {
            GameObject scope = SbtfMake(0x63AUL, 0u, typeof(Telescope));
            InteractionDefinition look = SbtfDef(typeof(Telescope), "LookThroughOrStargaze", "Singleton");
            SbtfLate(s);
            SbtfMark();
            float bare = SbtfTryOrder(look, scope, s, 0f), seen = SbtfTryOrder(look, scope, s, bonus);
            SbtfControl("telescope: fun x " + bare + ", with EA's bonus x " + seen, SbtfIs(bare, 1f) && SbtfIs(seen, 1f + bonus));
        }

        static InteractionDefinition SbtfNewDef(Type order)
        {
            Type d = order.GetNestedType("Definition", kSbtfAll);
            return (InteractionDefinition)Activator.CreateInstance(d, true);
        }

        static IEnumerable<string> SbtfOwlFunRun()
        {
            Sim s = SbtfOwl();
            SbtfTrait(s, TraitNames.NightOwlTrait);
            float bonus = TraitTuning.NightOwlFunModifier;
            if (bonus <= 0f) throw new McpException("setup: the Night Owl bonus in this game is " + bonus);
            SbtfGaze(s, bonus);

            GameObject tv = SbtfMake(0x3E9UL, 0u, typeof(TV));
            // the tablet is Store content: EA's class on the body of the base game's xylophone
            GameObject pad = SbtfMake(0x593UL, 0u, typeof(Sims3.Store.Objects.Tablet), true);
            string[] name = { "console on the TV", "tablet game", "tablet homework" };
            Type[] order = { typeof(TV.PlayVideoGameSystemOnTV), typeof(Sims3.Store.Objects.Tablet.PlayGameOnTablet), typeof(Sims3.Store.Objects.Tablet.DoHomeworkOnTablet) };

            // control: without the moodlet nobody gets a bonus
            s.BuffManager.RemoveElement(BuffNames.PastBedTime);
            SbtfMark();
            for (int k = 0; k < 3; k++)
            {
                float f = SbtfTryOrder(SbtfNewDef(order[k]), k == 0 ? tv : pad, s, 0f);
                SbtfControl(name[k] + " without the moodlet: fun x " + f, SbtfIs(f, 1f));
            }

            SbtfLate(s);
            SbtfMark();
            int plain = 0, more = 0;
            string what = "";
            for (int k = 0; k < 3; k++)
            {
                float f = SbtfTryOrder(SbtfNewDef(order[k]), k == 0 ? tv : pad, s, 0f);
                if (SbtfIs(f, 1f)) plain++;
                if (SbtfIs(f, 1f + bonus)) more++;
                what += name[k] + " x " + f + ", ";
            }
            SbtfVerdict(plain == 3, more == 3, "factor on the fun of a late Night Owl: " + what + "telescope x " + (1f + bonus));
            yield break;
        }

        static IEnumerable<string> SbtfOwlCostRun()
        {
            Sim s = SbtfOwl();
            float bonus = TraitTuning.NightOwlFunModifier;
            if (bonus <= 0f) throw new McpException("setup: the Night Owl bonus in this game is " + bonus);
            GameObject pc = SbtfMake(0x40FUL, 0u, typeof(ComputerLaptop)), work = SbtfMake(0x570UL, 0u, typeof(Homework));
            InteractionDefinition novel = SbtfNewDef(typeof(Computer.WriteNovel)), sums = SbtfDef(typeof(Homework), "DoHomework", "Singleton");

            // control: the same factor on a Sim without the trait is not ours
            SbtfMark();
            float other = SbtfTryOrder(novel, pc, s, bonus);
            SbtfControl("another Sim's novel: fun x " + other, SbtfIs(other, 1f + bonus));

            // control: where the order gives fun EA's bonus stays
            SbtfTrait(s, TraitNames.NightOwlTrait);
            SbtfGaze(s, bonus);

            // control: another change of the factor (the chess table adds 1) is not EA's bonus
            SbtfLate(s);
            SbtfMark();
            other = SbtfTryOrder(novel, pc, s, 1f);
            SbtfControl("a novel, 1 added: fun x " + other, SbtfIs(other, 2f));

            SbtfMark();
            float atNovel = SbtfTryOrder(novel, pc, s, bonus), atSums = SbtfTryOrder(sums, work, s, bonus);
            SbtfVerdict(SbtfIs(atNovel, 1f + bonus) && SbtfIs(atSums, 1f + bonus), SbtfIs(atNovel, 1f) && SbtfIs(atSums, 1f), "factor on the fun a late Night Owl loses: novel x " + atNovel + ", homework x " + atSums + "; others x 1");
            yield break;
        }

        // ---- cleanwish

        // A shower in a home that nobody uses.
        static Shower SbtfShower()
        {
            foreach (Shower x in Sims3.Gameplay.Queries.GetObjects<Shower>())
                if (!x.InUse && !x.InInventory && x.Cleanable != null && x.LotCurrent != null && x.LotCurrent.IsResidentialLot && (x.Repairable == null || !x.Repairable.Broken)) return x;
            throw new McpException("setup: no free shower in this world");
        }

        static IEnumerable<string> SbtfCleanRun()
        {
            Sim s = SbtfPick(null);
            SbtfEar cleaned = new SbtfEar(EventTypeId.kCleanedObject, s);

            // control: he scrubs a shower, EA counts it
            Shower shower = SbtfShower();
            shower.Cleanable.ForceDirty();
            sSbtfBack.Add(delegate { if (!shower.HasBeenDestroyed) shower.Cleanable.ForceClean(); });
            FrspStand(s, shower.Position);
            SbtfMark();
            InteractionInstance scrub = SbtfOrder(Shower.CleanShower.Singleton, shower, s);
            foreach (string w in SbtfUntil("he scrubs a shower", 180f, delegate { return cleaned.Heard > 0 || !SbtfQueued(s, scrub); })) yield return w;
            if (cleaned.Heard == 0) throw new McpException("setup: the shower was not cleaned" + FrspWhy(scrub, s));
            foreach (string w in SbtfStop(s)) yield return w;
            SbtfControl("a clean shower counts", true);

            BoxStall stall = SbtfPut(SbtfMake(0x98A9B3UL, 0x48000000u, typeof(BoxStall)), s) as BoxStall;
            typeof(BoxStall).GetField("mPeeCountNormal", kSbtfAll).SetValue(stall, 4);

            // control: he gives up before the stall is clean
            cleaned.Heard = 0;
            SbtfMark();
            InteractionDefinition muck = SbtfDef(typeof(BoxStall), "Clean", "Singleton");
            InteractionInstance half = SbtfOrder(muck, stall, s);
            foreach (string w in SbtfUntil("he sets out for the stall", 30f, delegate { return s.CurrentInteraction == half || !SbtfQueued(s, half); })) yield return w;
            foreach (string w in SbtfStop(s)) yield return w;
            if (stall.DirtyPoints == 0) throw new McpException("setup: the stall was clean before the cancel");
            SbtfControl("a stall left dirty, counted " + cleaned.Heard, cleaned.Heard == 0);

            // One dirty point: four take 12 of EA's 15 minutes, animations at three spots included, and one can be left over (r42-big01).
            foreach (string f in new string[] { "mPeeCountTrait", "mPeeCountUnicorn" }) typeof(BoxStall).GetField(f, kSbtfAll).SetValue(stall, 0);
            typeof(BoxStall).GetField("mPeeCountNormal", kSbtfAll).SetValue(stall, 1);
            SbtfMark();
            foreach (string w in SbtfDo("he mucks out the stall", muck, stall, s, 400f)) yield return w;
            if (stall.DirtyPoints != 0) throw new McpException("setup: the stall is still dirty: " + stall.DirtyPoints);
            int atStall = cleaned.Heard;

            cleaned.Heard = 0;
            BeekeepingBox bees = SbtfPut(SbtfMake(0x98D728UL, 0x70000000u, typeof(BeekeepingBox)), s) as BeekeepingBox;
            FieldInfo level = typeof(BeekeepingBox).GetField("mCleanlinessLevel", kSbtfAll);
            for (int go = 0; go < 6; go++)  // our number: the bees may attack instead
            {
                level.SetValue(bees, 10f);
                foreach (string w in SbtfDo("he cleans the bee box", SbtfDef(typeof(BeekeepingBox), "Clean", "Singleton"), bees, s, 120f)) yield return w;
                foreach (string w in SbtfUntil("the bees are quiet", 180f, delegate { return s.InteractionQueue.Count == 0; })) yield return w;
                if ((float)level.GetValue(bees) > 90f) break;
            }
            if ((float)level.GetValue(bees) <= 90f) throw new McpException("setup: the bee box did not get clean");
            int atBees = cleaned.Heard;
            SbtfVerdict(atStall == 0 && atBees == 0, atStall == 1 && atBees == 1, "counted as cleaned: shower 1 or more, stall " + atStall + ", bee box " + atBees);
        }

        // ---- sonicbathwish

        static IEnumerable<string> SbtfBathRun()
        {
            Sim s = SbtfPick(null);
            SbtfEar bath = new SbtfEar(EventTypeId.kEventTakeBath, s), under = new SbtfEar(EventTypeId.kEventTakeShower, s);

            // control: an ordinary shower, EA counts it
            Shower shower = SbtfShower();
            FrspStand(s, shower.Position);
            SbtfMark();
            InteractionInstance wash = SbtfOrder(Shower.TakeShower.Singleton, shower, s);
            foreach (string w in SbtfUntil("an ordinary shower", 180f, delegate { return bath.Heard > 0 && under.Heard > 0 || !SbtfQueued(s, wash); })) yield return w;
            foreach (string w in SbtfUntil("he dries himself", 60f, delegate { return s.InteractionQueue.Count == 0; })) yield return w;
            if (bath.Heard == 0) throw new McpException("setup: he took no shower" + FrspWhy(wash, s));
            SbtfControl("an ordinary shower counts", true);

            if (s.SkillManager.GetElement(SkillNames.Future) == null) sSbtfBack.Add(delegate { if (!s.HasBeenDestroyed) s.SkillManager.RemoveElement(SkillNames.Future); });
            SonicShower sonic = SbtfPut(SbtfMake(0x98DEEEUL, 0xA0000000u, typeof(SonicShower)), s) as SonicShower;
            typeof(SonicShower).GetField("mPowerCleanseUpgrade", kSbtfAll).SetValue(sonic, true);

            // control: cancelled on the way or in the first minutes
            bath.Heard = under.Heard = 0;
            SbtfMark();
            InteractionInstance half = SbtfOrder(SonicShower.QuickieCleanse.Singleton, sonic, s);
            foreach (string w in SbtfUntil("a sonic shower begins", 60f, delegate { return sonic.InUse || !SbtfQueued(s, half); })) yield return w;
            foreach (string w in SbtfStop(s)) yield return w;
            SbtfControl("a cancelled sonic shower, counted " + bath.Heard, bath.Heard == 0 && under.Heard == 0);

            SbtfMark();
            foreach (string w in SbtfDo("a quick sonic shower", SonicShower.QuickieCleanse.Singleton, sonic, s, 180f)) yield return w;
            int quick = bath.Heard, quickS = under.Heard;
            foreach (string w in SbtfUntil("he is idle", 60f, delegate { return s.InteractionQueue.Count == 0; })) yield return w;
            bath.Heard = under.Heard = 0;
            foreach (string w in SbtfDo("a strong sonic shower", SonicShower.PowerCleanse.Singleton, sonic, s, 180f)) yield return w;
            bool none = quick == 0 && quickS == 0 && bath.Heard == 0 && under.Heard == 0, both = quick == 1 && quickS == 1 && bath.Heard == 1 && under.Heard == 1;
            SbtfVerdict(none, both, "counted as a bath / a shower: quick " + quick + " / " + quickS + ", strong " + bath.Heard + " / " + under.Heard);
        }

        // ---- piggyeats

        // A grown cat or dog nobody plays; where the world has none EA makes a cat, and undo takes it away.
        static Sim SbtfPet(Sim near)
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (s == null || s.HasBeenDestroyed || !s.InWorld || s.IsSelectable || s.IsSleeping || s.Parent != null || s.Household == null || s.LotHome == null || s.SimDescription.Child || !s.IsCat && !s.IsADogSpecies || s.SimDescription.IsGhost || s.HasTrait(TraitNames.PiggyPet)) continue;
                return SbtfHold(s, false);
            }
            Sim made = Sim.MakePet(near.Position, CASAgeGenderFlags.Adult, CASAgeGenderFlags.Female, CASAgeGenderFlags.Cat);
            if (made == null) throw new McpException("setup: no cat or dog in this world, and EA makes none (Pets missing?)");
            return SbtfHold(made, true);
        }

        static Sim SbtfHold(Sim s, bool made)
        {
            s.InteractionQueue.CancelAllInteractions();
            s.Autonomy.IncrementAutonomyDisabled();
            sSbtfBack.Add(delegate
            {
                if (s.HasBeenDestroyed) return;
                s.InteractionQueue.CancelAllInteractions();
                s.Autonomy.DecrementAutonomyDisabled();
                if (!made) return;
                SimDescription d = s.SimDescription;
                Household h = s.Household;
                s.Destroy();
                if (h != null) h.Remove(d);
            });
            return s;
        }

        delegate void SbtfAte(object order, bool eaten);

        // SIMULATED, one command: EA's order is made but not queued. EA's EatOffFloor.Run sends no event for the wish and returns true when the
        // animal has eaten; the test calls the step our hook makes behind Run with that answer.
        static IEnumerable<string> SbtfPiggyRun()
        {
            Sim host = SbtfPick(null), pet = SbtfPet(host);
            SbtfAte after = (SbtfAte)SbtfStep(typeof(SbtfAte), "SbqvAte");
            SbtfEar ate = new SbtfEar(EventTypeId.kPiggyPetAteSomething, pet);
            GameObject scrap = SbtfMake(0x98A9FEUL, 0x48000000u, typeof(FoodScrap));
            InteractionInstance eat = FoodScrap.EatOffFloor.Singleton.CreateInstance(scrap, pet, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);

            // control: a pet without the trait has eaten the scraps
            SbtfMark();
            after(eat, true);
            SbtfControl("without the trait, counted " + ate.Heard, ate.Heard == 0);

            // control: the Piggy pet has finished at the bowl, EA's own method counts it
            SbtfTrait(pet, TraitNames.PiggyPet);
            PetBowl bowl = (PetBowl)SbtfMake(0x98AA3BUL, 0x48000000u, typeof(PetBowlBottomless));
            SbtfMark();
            bowl.FinishedEatingFood(pet);
            int atBowl = ate.Heard;
            SbtfControl("the bowl, counted " + atBowl, atBowl == 1);

            // control: it was called away before it had eaten
            after(eat, false);
            SbtfControl("a meal broken off, counted " + (ate.Heard - atBowl), ate.Heard == atBowl);

            ate.Heard = 0;
            SbtfMark();
            after(eat, true);
            SbtfVerdict(ate.Heard == 0, ate.Heard == 1, "counted for the Piggy pet's wish (simulated): bowl " + atBowl + ", scraps off the floor " + ate.Heard);
            yield break;
        }
    }
}
