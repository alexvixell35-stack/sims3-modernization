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
            Dispatcher.Register("wallworkout_force", Sb2fWall);
            Dispatcher.Register("fertilizehelped_force", Sb2fFeed);
            Dispatcher.Register("nightowlfun_force", Sb2fOwlFun);
            Dispatcher.Register("cleanwish_force", Sb2fClean);
            Dispatcher.Register("sonicbathwish_force", Sb2fBath);
            Dispatcher.Register("piggyeats_force", Sb2fPiggy);
            Dispatcher.Register("nightowlcost_force", Sb2fOwlCost);
        }

        const BindingFlags kSb2fAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        delegate bool Sb2fCond();
        delegate bool Sb2fWant(Sim s);
        delegate void Sb2fBack();

        static IEnumerator<string> sSb2fRun;
        static string sSb2fSwitch, sSb2fState, sSb2fError, sSb2fWhat;
        static bool sSb2fDone, sSb2fBug, sSb2fGood;
        static int[] sSb2fBase;
        static int sSb2fWould, sSb2fFixed;
        static readonly List<Sb2fBack> sSb2fBack = new List<Sb2fBack>();  // what undo has to take back, the newest first
        static readonly List<Sim> sSb2fPicked = new List<Sim>();

        // Each command asks for live mode itself: tools/harness/realism.ts reads the gate from the registered method.
        static object Sb2fWall(Args a)
        {
            RequireLive();
            return Sb2fOp(a, "wallworkout");
        }

        static object Sb2fFeed(Args a)
        {
            RequireLive();
            return Sb2fOp(a, "fertilizehelped");
        }

        static object Sb2fOwlFun(Args a)
        {
            RequireLive();
            return Sb2fOp(a, "nightowlfun");
        }

        static object Sb2fClean(Args a)
        {
            RequireLive();
            return Sb2fOp(a, "cleanwish");
        }

        static object Sb2fBath(Args a)
        {
            RequireLive();
            return Sb2fOp(a, "sonicbathwish");
        }

        static object Sb2fPiggy(Args a)
        {
            RequireLive();
            return Sb2fOp(a, "piggyeats");
        }

        static object Sb2fOwlCost(Args a)
        {
            RequireLive();
            return Sb2fOp(a, "nightowlcost");
        }

        static object Sb2fOp(Args a, string sw)
        {
            string op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "undo") { r["undone"] = Sb2fUndo(); return r; }
            if (op == "start")
            {
                Sb2fUndo();
                sSb2fBack.Add(FrspBack);  // the last thing undo does: moved Sims go back
                sSb2fSwitch = sw;
                sSb2fRun = Sb2fRunOf(sw).GetEnumerator();
                op = "step";
            }
            if (sSb2fSwitch != sw) throw new McpException(sw + "_force: run op start first");
            if (op == "step")
            {
                if (sSb2fRun != null)
                {
                    try
                    {
                        if (sSb2fRun.MoveNext()) sSb2fState = sSb2fRun.Current;
                        else { sSb2fRun = null; sSb2fDone = true; sSb2fState = "done"; }
                    }
                    catch (Exception e) { sSb2fRun = null; sSb2fError = sSb2fState + ": " + e.Message; }
                }
                r["done"] = sSb2fDone; r["state"] = sSb2fState;
                if (sSb2fError != null) r["error"] = sSb2fError;
                return r;
            }
            if (op != "read") throw new McpException(sw + "_force: op start|step|read|undo");
            if (!sSb2fDone) throw new McpException(sw + "_force: the run is not finished: " + (sSb2fError ?? sSb2fState));
            string verdict = sSb2fBug && !sSb2fGood && sSb2fWould > 0 && sSb2fFixed == 0 ? "BROKEN" : sSb2fGood && !sSb2fBug && sSb2fFixed > 0 && sSb2fWould == 0 ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (ModOn(sw) == true ? "on" : "off") + "): " + sSb2fWhat + "; controls ok; would " + sSb2fWould + ", fixed " + sSb2fFixed + "; verdict: " + verdict;
            return r;
        }

        static IEnumerable<string> Sb2fRunOf(string sw)
        {
            switch (sw)
            {
                case "wallworkout": return Sb2fWallRun();
                case "fertilizehelped": return Sb2fFeedRun();
                case "nightowlfun": return Sb2fOwlFunRun();
                case "cleanwish": return Sb2fCleanRun();
                case "sonicbathwish": return Sb2fBathRun();
                case "piggyeats": return Sb2fPiggyRun();
                default: return Sb2fOwlCostRun();
            }
        }

        static int Sb2fUndo()
        {
            int n = sSb2fBack.Count;
            sSb2fRun = null; sSb2fSwitch = null; sSb2fState = null; sSb2fError = null; sSb2fWhat = null; sSb2fBase = null;
            sSb2fDone = sSb2fBug = sSb2fGood = false; sSb2fWould = sSb2fFixed = 0;
            for (int i = n - 1; i >= 0; i--)
                try { sSb2fBack[i](); }
                catch (Exception e) { sAsyncLog.Add("siblings 2 undo: " + e.Message); }
            sSb2fBack.Clear();
            return n;
        }

        // ---- counters: would, fixed, errors ------------------------------------------------------------------------------

        static int[] Sb2fCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 117811) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static void Sb2fMark() { sSb2fBase = (int[])Sb2fCounters().Clone(); }

        static int Sb2fMoved(int which)
        {
            string sw = sSb2fSwitch;
            int slot = (sw == "wallworkout" ? 117791 : sw == "fertilizehelped" ? 117794 : sw == "nightowlfun" ? 117797 : sw == "cleanwish" ? 117800 : sw == "sonicbathwish" ? 117803 : sw == "piggyeats" ? 117806 : 117809) + which;
            return Sb2fCounters()[slot] - sSb2fBase[slot];
        }

        // The end of the case under test: its counters, and no errors.
        static void Sb2fTake()
        {
            sSb2fWould = Sb2fMoved(0); sSb2fFixed = Sb2fMoved(1);
            if (Sb2fMoved(2) != 0) throw new McpException("errors counted: " + Sb2fMoved(2));
        }

        static void Sb2fControl(string name, bool ok)
        {
            if (!ok) throw new McpException("control failed: " + name);
            if (Sb2fMoved(0) != 0 || Sb2fMoved(1) != 0 || Sb2fMoved(2) != 0) throw new McpException("control failed, a counter moved: " + name);
        }

        // ---- waiting, orders, Sims, objects --------------------------------------------------------------------------------

        static IEnumerable<string> Sb2fRest(string what, int steps) { for (int i = 0; i < steps; i++) yield return what; }

        static object Sb2fGet(object o, Type t, string f) { return t.GetField(f, kSb2fAll).GetValue(o); }

        static IEnumerable<string> Sb2fUntil(string what, float minutes, Sb2fCond ready)
        {
            DateAndTime from = SimClock.CurrentTime();
            while (!ready())
            {
                if (SimClock.ElapsedTime(TimeUnit.Minutes, from) > minutes) throw new McpException("not within " + minutes + " Sim minutes");
                yield return what;
            }
        }

        static InteractionInstance Sb2fOrder(InteractionDefinition def, GameObject target, Sim s)
        {
            InteractionInstance i = def.CreateInstance(target, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            if (i == null || !s.InteractionQueue.Add(i)) throw new McpException("the queue refused EA's order");
            return i;
        }

        // An idle grown-up resident nobody plays, from another family than those picked before. Undo puts him back.
        static Sim Sb2fPick(Sb2fWant want)
        {
            if (sSb2fPicked.Count == 0) sSb2fBack.Add(delegate { sSb2fPicked.Clear(); });
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (s == null || s.HasBeenDestroyed || !s.InWorld || !s.IsHuman || s.IsSelectable || s.Household == null || s.Household.IsSpecialHousehold || s.LotHome == null || s.Parent != null || s.IsSleeping
                    || !s.SimDescription.YoungAdultOrAbove || s.SimDescription.Elder || s.SimDescription.IsPregnant || s.SimDescription.IsGhost || s.SimDescription.IsRobot || s.SimDescription.IsMummy
                    || s.SimDescription.IsVampire || s.Service != null || s.SimDescription.AssignedRole != null || want != null && !want(s)) continue;
                if (sSb2fPicked.Exists(delegate (Sim x) { return x.Household == s.Household; })) continue;
                Sim me = s;
                sSb2fPicked.Add(me);
                me.InteractionQueue.CancelAllInteractions();
                me.Autonomy.IncrementAutonomyDisabled();
                sSb2fBack.Add(delegate
                {
                    if (me.HasBeenDestroyed) return;
                    me.InteractionQueue.CancelAllInteractions();
                    me.Autonomy.DecrementAutonomyDisabled();
                });
                return me;
            }
            throw new McpException("no idle grown-up resident left");
        }

        static void Sb2fDestroy(GameObject o) { if (o != null && !o.HasBeenDestroyed) o.Destroy(); }

        static bool Sb2fQueued(Sim s, InteractionInstance i) { return new List<InteractionInstance>(s.InteractionQueue.InteractionList).Contains(i); }

        // Makes a thing by its key in the packs.
        static GameObject Sb2fMake(ulong id, uint group, Type cls) { return Sb2fMake(id, group, cls, false); }

        // force: EA's class on the body of another object, for Store content, which is not on every machine.
        static GameObject Sb2fMake(ulong id, uint group, Type cls, bool force)
        {
            GameObject o = GlobalFunctions.CreateObjectOutOfWorld(new ResourceKey(id, 0x319E4F1Du, group), force ? cls.FullName : null, null) as GameObject;
            if (o == null || o is FailureObject) throw new McpException("setup: the game does not make object " + id.ToString("x") + " (pack missing?)");
            sSb2fBack.Add(delegate { Sb2fDestroy(o); });
            if (!cls.IsInstanceOfType(o)) throw new McpException("setup: object " + id.ToString("x") + " is a " + o.GetType().Name + ", not a " + cls.Name);
            return o;
        }

        // Out of doors near the Sim, who is brought to it.
        static GameObject Sb2fPut(GameObject o, Sim s)
        {
            Vector3 near = s.LotHome.EntryPoint();
            FrspPlace(o, near, true);
            o.AddToWorld();
            FrspStand(s, o.Position);
            return o;
        }

        static InteractionDefinition Sb2fDef(Type owner, string order, string field)
        {
            Type t = owner.GetNestedType(order, kSb2fAll);
            InteractionDefinition d = t == null ? null : Sb2fGet(null, t, field) as InteractionDefinition;
            if (d == null) throw new McpException("setup: " + owner.Name + "." + order + "." + field + " not found");
            return d;
        }

        // Runs one of EA's orders to its end.
        static IEnumerable<string> Sb2fDo(string what, InteractionDefinition def, GameObject target, Sim s, float minutes)
        {
            InteractionInstance i = Sb2fOrder(def, target, s);
            foreach (string w in Sb2fUntil(what, minutes, delegate { return !Sb2fQueued(s, i); })) yield return w;
        }

        static IEnumerable<string> Sb2fStop(Sim s)
        {
            s.InteractionQueue.CancelAllInteractions();
            foreach (string w in Sb2fUntil("the order ends", 60f, delegate { return s.InteractionQueue.Count == 0; })) yield return w;
        }

        // Counts one of EA's events of one Sim until undo.
        sealed class Sb2fEar
        {
            public int Heard;
            public Sb2fEar(EventTypeId id, Sim s)
            {
                EventListener l = EventTracker.AddListener(id, delegate (Event e) { Heard++; return ListenerAction.Keep; }, s);
                sSb2fBack.Add(delegate { EventTracker.RemoveListener(l); });
            }
        }

        static void Sb2fTrait(Sim s, TraitNames t)
        {
            if (s.TraitManager.HasElement(t)) return;
            s.TraitManager.AddElement(t, true);
            if (!s.TraitManager.HasElement(t)) throw new McpException("setup: the Sim does not take the trait " + t);
            sSb2fBack.Add(delegate { if (!s.HasBeenDestroyed) s.TraitManager.RemoveElement(t); });
        }

        // A skill the Sim did not have; undo takes it away.
        static void Sb2fSkill(Sim s, SkillNames k, int level)
        {
            if (s.SkillManager.GetElement(k) == null) sSb2fBack.Add(delegate { if (!s.HasBeenDestroyed) s.SkillManager.RemoveElement(k); });
            Skill skill = s.SkillManager.AddElement(k);
            if (skill == null) throw new McpException("setup: no skill " + k);
            if (skill.SkillLevel < level) skill.ForceSkillLevelUp(level);
        }

        static void Sb2fVerdict(bool bug, bool good, string what)
        {
            Sb2fTake();
            sSb2fBug = bug; sSb2fGood = good; sSb2fWhat = what;
        }

        // ---- wallworkout

        delegate void Sb2fFitness(Sim s);

        static IEnumerable<string> Sb2fWallRun()
        {
            Sim s = Sb2fPick(null);
            Sb2fEar worked = new Sb2fEar(EventTypeId.kWorkedOut, s), cardio = new Sb2fEar(EventTypeId.kCardioTimeAdded, s);

            // control: a real workout on the treadmill, EA counts it
            GameObject mill = Sb2fPut(Sb2fMake(0x6B0UL, 0u, typeof(Treadmill)), s);
            Sb2fMark();
            InteractionInstance run = Sb2fOrder(AthleticGameObject.WorkOut.CardioSingleton, mill, s);
            foreach (string w in Sb2fUntil("a workout on the treadmill", 180f, delegate { return worked.Heard > 0 && cardio.Heard > 0 || !Sb2fQueued(s, run); })) yield return w;
            foreach (string w in Sb2fStop(s)) yield return w;
            if (worked.Heard == 0) throw new McpException("setup: the treadmill order ended without a workout" + FrspWhy(run, s));
            int millWorked = worked.Heard, millCardio = cardio.Heard;
            Sb2fControl("treadmill: worked out " + millWorked + ", cardio " + millCardio, millCardio > 0);

            // The wall is Store content: EA's class on the body of the base game's xylophone. The climb itself needs the Store's animations; the
            // two calls EA's orders make at its begin and its end are made here.
            RockClimbingWall wall = Sb2fMake(0x593UL, 0u, typeof(RockClimbingWall), true) as RockClimbingWall;
            Sb2fFitness begin = (Sb2fFitness)Delegate.CreateDelegate(typeof(Sb2fFitness), wall, typeof(RockClimbingWall).GetMethod("StartFitness", kSb2fAll));  // bind-ok
            Sb2fFitness end = (Sb2fFitness)Delegate.CreateDelegate(typeof(Sb2fFitness), wall, typeof(RockClimbingWall).GetMethod("StopFitness", kSb2fAll));  // bind-ok
            worked.Heard = cardio.Heard = 0;
            Sb2fMark();
            begin(s);
            DateAndTime from = SimClock.CurrentTime();
            foreach (string w in Sb2fUntil("30 minutes on the wall", 60f, delegate { return SimClock.ElapsedTime(TimeUnit.Minutes, from) >= 30f; })) yield return w;
            end(s);
            Sb2fVerdict(worked.Heard == 0 && cardio.Heard == 0, worked.Heard == 1 && cardio.Heard == 1, "30 minutes on the climbing wall: worked out " + worked.Heard + ", cardio " + cardio.Heard + "; treadmill: " + millWorked + ", " + millCardio + " (EA's class on another object's body)");
        }

        // ---- fertilizehelped

        static bool Sb2fHelped(Plant p, Sim s) { return ((List<SimDescription>)Sb2fGet(p, typeof(Plant), "mSimsWhoHelpedGrow")).Contains(s.SimDescription); }

        // An apple plant of the planter on the helper's home lot: EA lets a Sim garden only where he is at home.
        static Plant Sb2fPlant(Sim planter, Sim helper)
        {
            IngredientData apple;
            if (!IngredientData.NameToDataMap.TryGetValue("Apple", out apple)) throw new McpException("setup: no apple in EA's list");
            Soil soil = Sb2fPut(Sb2fMake(0x387UL, 0u, typeof(Soil)), helper) as Soil;
            Ingredient seed = Ingredient.Create(apple);
            sSb2fBack.Add(delegate { Sb2fDestroy(seed); });
            Plant p = Plant.CreatePlantFromSeed(seed, soil, planter);
            if (p == null) throw new McpException("setup: EA makes no plant from the apple");
            sSb2fBack.Add(delegate { Sb2fDestroy(p); });
            if (soil.LotCurrent != helper.LotHome) throw new McpException("setup: no room for the plant at the helper's home");
            return p;
        }

        static IEnumerable<string> Sb2fFeedRun()
        {
            Sim planter = Sb2fPick(null), s = Sb2fPick(delegate (Sim x) { return x.SkillManager.GetElement(SkillNames.Gardening) == null; });
            Sb2fSkill(s, SkillNames.Gardening, 5);

            // control: he waters, EA gives him a share
            Plant wet = Sb2fPlant(planter, s);
            wet.WaterLevel = 0f;
            yield return "a dry plant";
            Sb2fMark();
            InteractionInstance pour = Sb2fOrder(Plant.WaterPlant.Singleton, wet, s);
            foreach (string w in Sb2fUntil("he waters", 120f, delegate { return Sb2fHelped(wet, s) || !Sb2fQueued(s, pour); })) yield return w;
            if (!Sb2fHelped(wet, s)) throw new McpException("setup: he did not water the plant" + FrspWhy(pour, s));
            foreach (string w in Sb2fStop(s)) yield return w;
            Sb2fControl("a share after watering", true);
            Sb2fDestroy(wet);

            Plant p = Sb2fPlant(planter, s);
            GameObject dung = Sb2fMake(0x98A9FAUL, 0x48000000u, typeof(HorseFertilizer));
            if (!s.Inventory.TryToAddTemporary(dung) || !s.Inventory.Contains(dung)) throw new McpException("setup: the inventory does not take the fertiliser");
            yield return "the fertiliser is in the inventory";
            if (Sb2fHelped(p, s)) throw new McpException("setup: he has a share already");
            Sb2fMark();
            InteractionInstance feed = Sb2fOrder(Sb2fDef(typeof(Plant), "DoFertilize", "SingletonFertilizeAll"), p, s);
            foreach (string w in Sb2fUntil("he fertilises", 120f, delegate { return !Sb2fQueued(s, feed); })) yield return w;
            foreach (string w in Sb2fStop(s)) yield return w;  // EA goes on to the next plant of the lot
            if (Plant.FertilizePlant.CanBeFertilized(p)) throw new McpException("setup: the plant got no fertiliser" + FrspWhy(feed, s));
            bool share = Sb2fHelped(p, s);
            Sb2fVerdict(!share, share, "a share in the plant: after watering True, after fertilising " + share);
        }

        // ---- the two Night Owl switches

        static float Sb2fFunFactor(InteractionInstance i)
        {
            foreach (MotiveDelta d in i.MotiveDeltas) if (d.Motive == CommodityKind.Fun) return d.Multiplier;
            throw new McpException("setup: " + i.GetType().Name + " changes no fun in this game's tuning");
        }

        static bool Sb2fIs(float a, float b) { return Math.Abs(a - b) < 0.001f; }

        static Sim Sb2fOwl()
        {
            Sim s = Sb2fPick(delegate (Sim x) { return !x.TraitManager.HasElement(TraitNames.NightOwlTrait) && !x.TraitManager.HasElement(TraitNames.ComputerWhiz); });
            foreach (SkillNames k in new SkillNames[] { SkillNames.Logic, SkillNames.Writing, SkillNames.ArcadeMachine })
            {
                SkillNames skill = k;
                if (s.SkillManager.GetElement(skill) == null) sSb2fBack.Add(delegate { if (!s.HasBeenDestroyed) s.SkillManager.RemoveElement(skill); });
            }
            sSb2fBack.Add(delegate { if (!s.HasBeenDestroyed) s.BuffManager.RemoveElement(BuffNames.PastBedTime); });
            return s;
        }

        // The moodlet of the late hours. EA takes it away by day, so it is given again before every look.
        static void Sb2fLate(Sim s)
        {
            if (!s.BuffManager.HasElement(BuffNames.PastBedTime)) s.BuffManager.AddElement(BuffNames.PastBedTime, Origin.FromNightOwlTrait);
            if (!s.BuffManager.HasElement(BuffNames.PastBedTime)) throw new McpException("setup: the Sim does not take the moodlet Past Bedtime");
        }

        // An order of EA that is never run: it begins its changes of motives, `add` is added to the factor on fun as EA's Run does it, and it ends them.
        static float Sb2fTryOrder(InteractionDefinition def, GameObject target, Sim s, float add)
        {
            InteractionInstance i = def.CreateInstance(target, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            if (i == null) throw new McpException("setup: EA makes no order for the " + target.GetType().Name);
            i.BeginCommodityUpdates();
            try
            {
                if (add != 0f) i.AlterMotiveMultiplier(CommodityKind.Fun, add);
                return Sb2fFunFactor(i);
            }
            finally { i.EndCommodityUpdates(false); }
        }

        // control for both: a real look through the telescope, where EA gives the bonus on a gain of fun
        static IEnumerable<string> Sb2fGaze(Sim s, float bonus)
        {
            GameObject scope = Sb2fPut(Sb2fMake(0x63AUL, 0u, typeof(Telescope)), s);
            float seen = 0f;
            Sb2fMark();
            InteractionInstance look = Sb2fOrder(Sb2fDef(typeof(Telescope), "LookThroughOrStargaze", "Singleton"), scope, s);
            foreach (string w in Sb2fUntil("a look through the telescope", 120f, delegate
            {
                Sb2fLate(s);
                foreach (MotiveDelta d in look.MotiveDeltas) if (d.Motive == CommodityKind.Fun) seen = d.Multiplier;
                return seen != 0f || !Sb2fQueued(s, look);
            })) yield return w;
            if (seen == 0f) throw new McpException("setup: he did not get to the telescope" + FrspWhy(look, s));
            foreach (string w in Sb2fStop(s)) yield return w;
            Sb2fControl("telescope: fun x " + seen, Sb2fIs(seen, 1f + bonus));
        }

        static InteractionDefinition Sb2fNewDef(Type order)
        {
            Type d = order.GetNestedType("Definition", kSb2fAll);
            return (InteractionDefinition)Activator.CreateInstance(d, true);
        }

        static IEnumerable<string> Sb2fOwlFunRun()
        {
            Sim s = Sb2fOwl();
            Sb2fTrait(s, TraitNames.NightOwlTrait);
            float bonus = TraitTuning.NightOwlFunModifier;
            if (bonus <= 0f) throw new McpException("setup: the Night Owl bonus in this game is " + bonus);
            foreach (string w in Sb2fGaze(s, bonus)) yield return w;

            GameObject tv = Sb2fMake(0x3E9UL, 0u, typeof(TV));
            // the tablet is Store content: EA's class on the body of the base game's xylophone
            GameObject pad = Sb2fMake(0x593UL, 0u, typeof(Sims3.Store.Objects.Tablet), true);
            string[] name = { "console on the TV", "tablet game", "tablet homework" };
            Type[] order = { typeof(TV.PlayVideoGameSystemOnTV), typeof(Sims3.Store.Objects.Tablet.PlayGameOnTablet), typeof(Sims3.Store.Objects.Tablet.DoHomeworkOnTablet) };

            // control: without the moodlet nobody gets a bonus
            s.BuffManager.RemoveElement(BuffNames.PastBedTime);
            Sb2fMark();
            for (int k = 0; k < 3; k++)
            {
                float f = Sb2fTryOrder(Sb2fNewDef(order[k]), k == 0 ? tv : pad, s, 0f);
                Sb2fControl(name[k] + " without the moodlet: fun x " + f, Sb2fIs(f, 1f));
            }

            Sb2fLate(s);
            Sb2fMark();
            int plain = 0, more = 0;
            string what = "";
            for (int k = 0; k < 3; k++)
            {
                float f = Sb2fTryOrder(Sb2fNewDef(order[k]), k == 0 ? tv : pad, s, 0f);
                if (Sb2fIs(f, 1f)) plain++;
                if (Sb2fIs(f, 1f + bonus)) more++;
                what += name[k] + " x " + f + ", ";
            }
            Sb2fVerdict(plain == 3, more == 3, "factor on the fun of a late Night Owl: " + what + "telescope x " + (1f + bonus));
        }

        static IEnumerable<string> Sb2fOwlCostRun()
        {
            Sim s = Sb2fOwl();
            float bonus = TraitTuning.NightOwlFunModifier;
            if (bonus <= 0f) throw new McpException("setup: the Night Owl bonus in this game is " + bonus);
            GameObject pc = Sb2fMake(0x40FUL, 0u, typeof(ComputerLaptop)), work = Sb2fMake(0x570UL, 0u, typeof(Homework));
            InteractionDefinition novel = Sb2fNewDef(typeof(Computer.WriteNovel)), sums = Sb2fDef(typeof(Homework), "DoHomework", "Singleton");

            // control: the same factor on a Sim without the trait is not ours
            Sb2fMark();
            float other = Sb2fTryOrder(novel, pc, s, bonus);
            Sb2fControl("another Sim's novel: fun x " + other, Sb2fIs(other, 1f + bonus));

            // control: where the order gives fun EA's bonus stays
            Sb2fTrait(s, TraitNames.NightOwlTrait);
            foreach (string w in Sb2fGaze(s, bonus)) yield return w;

            // control: another change of the factor (the chess table adds 1) is not EA's bonus
            Sb2fLate(s);
            Sb2fMark();
            other = Sb2fTryOrder(novel, pc, s, 1f);
            Sb2fControl("a novel, 1 added: fun x " + other, Sb2fIs(other, 2f));

            Sb2fMark();
            float atNovel = Sb2fTryOrder(novel, pc, s, bonus), atSums = Sb2fTryOrder(sums, work, s, bonus);
            Sb2fVerdict(Sb2fIs(atNovel, 1f + bonus) && Sb2fIs(atSums, 1f + bonus), Sb2fIs(atNovel, 1f) && Sb2fIs(atSums, 1f), "factor on the fun a late Night Owl loses: novel x " + atNovel + ", homework x " + atSums + "; others x 1");
        }

        // ---- cleanwish

        // A shower in a home that nobody uses.
        static Shower Sb2fShower()
        {
            foreach (Shower x in Sims3.Gameplay.Queries.GetObjects<Shower>())
                if (!x.InUse && !x.InInventory && x.Cleanable != null && x.LotCurrent != null && x.LotCurrent.IsResidentialLot && (x.Repairable == null || !x.Repairable.Broken)) return x;
            throw new McpException("setup: no free shower in this world");
        }

        static IEnumerable<string> Sb2fCleanRun()
        {
            Sim s = Sb2fPick(null);
            Sb2fEar cleaned = new Sb2fEar(EventTypeId.kCleanedObject, s);

            // control: he scrubs a shower, EA counts it
            Shower shower = Sb2fShower();
            shower.Cleanable.ForceDirty();
            sSb2fBack.Add(delegate { if (!shower.HasBeenDestroyed) shower.Cleanable.ForceClean(); });
            FrspStand(s, shower.Position);
            Sb2fMark();
            InteractionInstance scrub = Sb2fOrder(Shower.CleanShower.Singleton, shower, s);
            foreach (string w in Sb2fUntil("he scrubs a shower", 180f, delegate { return cleaned.Heard > 0 || !Sb2fQueued(s, scrub); })) yield return w;
            if (cleaned.Heard == 0) throw new McpException("setup: the shower was not cleaned" + FrspWhy(scrub, s));
            foreach (string w in Sb2fStop(s)) yield return w;
            Sb2fControl("a clean shower counts", true);

            BoxStall stall = Sb2fPut(Sb2fMake(0x98A9B3UL, 0x48000000u, typeof(BoxStall)), s) as BoxStall;
            typeof(BoxStall).GetField("mPeeCountNormal", kSb2fAll).SetValue(stall, 4);

            // control: he gives up before the stall is clean
            cleaned.Heard = 0;
            Sb2fMark();
            InteractionDefinition muck = Sb2fDef(typeof(BoxStall), "Clean", "Singleton");
            InteractionInstance half = Sb2fOrder(muck, stall, s);
            foreach (string w in Sb2fUntil("he sets out for the stall", 30f, delegate { return s.CurrentInteraction == half || !Sb2fQueued(s, half); })) yield return w;
            foreach (string w in Sb2fStop(s)) yield return w;
            if (stall.DirtyPoints == 0) throw new McpException("setup: the stall was clean before the cancel");
            Sb2fControl("a stall left dirty, counted " + cleaned.Heard, cleaned.Heard == 0);

            Sb2fMark();
            foreach (string w in Sb2fDo("he mucks out the stall", muck, stall, s, 400f)) yield return w;
            if (stall.DirtyPoints != 0) throw new McpException("setup: the stall is still dirty: " + stall.DirtyPoints);
            int atStall = cleaned.Heard;

            cleaned.Heard = 0;
            BeekeepingBox bees = Sb2fPut(Sb2fMake(0x98D728UL, 0x70000000u, typeof(BeekeepingBox)), s) as BeekeepingBox;
            FieldInfo level = typeof(BeekeepingBox).GetField("mCleanlinessLevel", kSb2fAll);
            for (int go = 0; go < 6; go++)  // our number: the bees may attack instead
            {
                level.SetValue(bees, 10f);
                foreach (string w in Sb2fDo("he cleans the bee box", Sb2fDef(typeof(BeekeepingBox), "Clean", "Singleton"), bees, s, 120f)) yield return w;
                foreach (string w in Sb2fUntil("the bees are quiet", 180f, delegate { return s.InteractionQueue.Count == 0; })) yield return w;
                if ((float)level.GetValue(bees) > 90f) break;
            }
            if ((float)level.GetValue(bees) <= 90f) throw new McpException("setup: the bee box did not get clean");
            int atBees = cleaned.Heard;
            Sb2fVerdict(atStall == 0 && atBees == 0, atStall == 1 && atBees == 1, "counted as cleaned: shower 1 or more, stall " + atStall + ", bee box " + atBees);
        }

        // ---- sonicbathwish

        static IEnumerable<string> Sb2fBathRun()
        {
            Sim s = Sb2fPick(null);
            Sb2fEar bath = new Sb2fEar(EventTypeId.kEventTakeBath, s), under = new Sb2fEar(EventTypeId.kEventTakeShower, s);

            // control: an ordinary shower, EA counts it
            Shower shower = Sb2fShower();
            FrspStand(s, shower.Position);
            Sb2fMark();
            InteractionInstance wash = Sb2fOrder(Shower.TakeShower.Singleton, shower, s);
            foreach (string w in Sb2fUntil("an ordinary shower", 180f, delegate { return bath.Heard > 0 && under.Heard > 0 || !Sb2fQueued(s, wash); })) yield return w;
            foreach (string w in Sb2fUntil("he dries himself", 60f, delegate { return s.InteractionQueue.Count == 0; })) yield return w;
            if (bath.Heard == 0) throw new McpException("setup: he took no shower" + FrspWhy(wash, s));
            Sb2fControl("an ordinary shower counts", true);

            if (s.SkillManager.GetElement(SkillNames.Future) == null) sSb2fBack.Add(delegate { if (!s.HasBeenDestroyed) s.SkillManager.RemoveElement(SkillNames.Future); });
            SonicShower sonic = Sb2fPut(Sb2fMake(0x98DEEEUL, 0xA0000000u, typeof(SonicShower)), s) as SonicShower;
            typeof(SonicShower).GetField("mPowerCleanseUpgrade", kSb2fAll).SetValue(sonic, true);

            // control: cancelled on the way or in the first minutes
            bath.Heard = under.Heard = 0;
            Sb2fMark();
            InteractionInstance half = Sb2fOrder(SonicShower.QuickieCleanse.Singleton, sonic, s);
            foreach (string w in Sb2fUntil("a sonic shower begins", 60f, delegate { return sonic.InUse || !Sb2fQueued(s, half); })) yield return w;
            foreach (string w in Sb2fStop(s)) yield return w;
            Sb2fControl("a cancelled sonic shower, counted " + bath.Heard, bath.Heard == 0 && under.Heard == 0);

            Sb2fMark();
            foreach (string w in Sb2fDo("a quick sonic shower", SonicShower.QuickieCleanse.Singleton, sonic, s, 180f)) yield return w;
            int quick = bath.Heard, quickS = under.Heard;
            foreach (string w in Sb2fUntil("he is idle", 60f, delegate { return s.InteractionQueue.Count == 0; })) yield return w;
            bath.Heard = under.Heard = 0;
            foreach (string w in Sb2fDo("a strong sonic shower", SonicShower.PowerCleanse.Singleton, sonic, s, 180f)) yield return w;
            bool none = quick == 0 && quickS == 0 && bath.Heard == 0 && under.Heard == 0, both = quick == 1 && quickS == 1 && bath.Heard == 1 && under.Heard == 1;
            Sb2fVerdict(none, both, "counted as a bath / a shower: quick " + quick + " / " + quickS + ", strong " + bath.Heard + " / " + under.Heard);
        }

        // ---- piggyeats

        // A grown cat or dog nobody plays; where the world has none EA makes a cat, and undo takes it away.
        static Sim Sb2fPet(Sim near)
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (s == null || s.HasBeenDestroyed || !s.InWorld || s.IsSelectable || s.IsSleeping || s.Parent != null || s.Household == null || s.LotHome == null || s.SimDescription.Child || !s.IsCat && !s.IsADogSpecies || s.SimDescription.IsGhost || s.HasTrait(TraitNames.PiggyPet)) continue;
                return Sb2fHold(s, false);
            }
            Sim made = Sim.MakePet(near.Position, CASAgeGenderFlags.Adult, CASAgeGenderFlags.Female, CASAgeGenderFlags.Cat);
            if (made == null) throw new McpException("setup: no cat or dog in this world, and EA makes none (Pets missing?)");
            return Sb2fHold(made, true);
        }

        static Sim Sb2fHold(Sim s, bool made)
        {
            s.InteractionQueue.CancelAllInteractions();
            s.Autonomy.IncrementAutonomyDisabled();
            sSb2fBack.Add(delegate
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

        static GameObject Sb2fFood(ulong id, Type cls, Sim host, Sim pet)
        {
            GameObject o = Sb2fMake(id, 0x48000000u, cls);
            FrspPlace(o, host.LotHome.EntryPoint(), true);
            o.AddToWorld();
            FrspStand(pet, o.Position);
            pet.Motives.SetValue(CommodityKind.Hunger, 0f);
            return o;
        }

        static IEnumerable<string> Sb2fPiggyRun()
        {
            Sim host = Sb2fPick(null), pet = Sb2fPet(host);
            Sb2fEar ate = new Sb2fEar(EventTypeId.kPiggyPetAteSomething, pet);

            // control: a pet without the trait eats the scraps
            GameObject scrap = Sb2fFood(0x98A9FEUL, typeof(FoodScrap), host, pet);
            Sb2fMark();
            foreach (string w in Sb2fDo("a pet without the trait eats scraps", FoodScrap.EatOffFloor.Singleton, scrap, pet, 120f)) yield return w;
            foreach (string w in Sb2fUntil("the eaten scraps go", 10f, delegate { return scrap.HasBeenDestroyed; })) yield return w;
            Sb2fControl("without the trait, counted " + ate.Heard, ate.Heard == 0);

            // control: the Piggy pet eats from the bowl, EA counts it
            Sb2fTrait(pet, TraitNames.PiggyPet);
            GameObject bowl = Sb2fFood(0x98AA3BUL, typeof(PetBowlBottomless), host, pet);
            Sb2fMark();
            InteractionInstance meal = Sb2fOrder(PetBowl.EatFood.Singleton, bowl, pet);
            foreach (string w in Sb2fUntil("the Piggy pet is at the bowl", 60f, delegate { return bowl.InUse || !Sb2fQueued(pet, meal); })) yield return w;
            foreach (string w in Sb2fRest("it eats from the bowl", 5)) yield return w;
            foreach (string w in Sb2fStop(pet)) yield return w;
            if (ate.Heard == 0) throw new McpException("setup: it did not eat from the bowl" + FrspWhy(meal, pet));
            Sb2fControl("the bowl counts", true);

            ate.Heard = 0;
            scrap = Sb2fFood(0x98A9FEUL, typeof(FoodScrap), host, pet);
            Sb2fMark();
            InteractionInstance eat = Sb2fOrder(FoodScrap.EatOffFloor.Singleton, scrap, pet);
            foreach (string w in Sb2fUntil("the Piggy pet eats scraps", 120f, delegate { return !Sb2fQueued(pet, eat); })) yield return w;
            foreach (string w in Sb2fUntil("the eaten scraps go", 10f, delegate { return scrap.HasBeenDestroyed; })) yield return w;
            Sb2fVerdict(ate.Heard == 0, ate.Heard == 1, "counted for the Piggy pet's wish: bowl 1 or more, scraps off the floor " + ate.Heard);
        }
    }
}
