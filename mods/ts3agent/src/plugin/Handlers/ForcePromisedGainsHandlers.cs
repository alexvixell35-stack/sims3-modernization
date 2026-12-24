using System;
using System.Collections.Generic;
using System.Globalization;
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
using Sims3.Gameplay.Objects.Electronics;
using Sims3.Gameplay.Objects.FoodObjects;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.Objects.HobbiesSkills.Science;
using Sims3.Gameplay.Objects.RabbitHoles;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.BuildBuy;
using GF = Sims3.Gameplay.Gameflow;

namespace Ts3Agent
{
    // Forced repros for docs/12327: promisedgains_force op setup|trigger|read|undo, sw = one of the 13 switches. The active Sim gets the
    // real order (Definition.CreateInstance) and skill points or motives are read before and after. Five orders belong to university
    // buildings: the building is made and only EA's InRabbitHole runs, in the Sim's own queue, without the walk; no building = VOID, never a pass.
    // Hourly gains are compared with the same Sim's idle rate, measured just before. undo puts everything back.
    public static partial class Handlers
    {
        static void RegisterForcePromisedGains()
        {
            Dispatcher.Register("promisedgains_force", PgfRun);
        }

        static readonly string[] kPgfSwitch = { "selfiegains", "cheergains", "streettipgain", "candyfeeds", "whackwatchfun", "skeletonwatchfun",
            "advisorgains", "gigglesfun", "blogphotoskill", "bioboostcost", "plasmacost", "salivacost", "furnituredirt" };
        const int kPgfFirst = 117086;
        const BindingFlags kPgfAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        const float kPgfWait = 90f;    // Sim minutes one step may take before the run is void (our number)
        const float kPgfIdle = 10f;    // Sim minutes the idle rate, and the time after an order, is measured (our number)
        const float kPgfStep = 0.25f;  // hours EA's motive update is asked for at once (our number; EA's limit is 1)
        static readonly List<GameObject> sPgfMade = new List<GameObject>();
        static readonly List<Action0> sPgfUndo = new List<Action0>();
        static int[] sPgfBase;
        static int sPgfPart, sPgfRunNo;
        static bool sPgfDone, sPgfGain, sPgfClean;  // the gain came; the control gave nothing
        static string sPgfWhat, sPgfVoid;
        static Sim sPgfSim;

        public delegate void Action0();
        delegate bool PgfTest();
        delegate bool PgfInside();
        sealed class PgfVoid : Exception { public PgfVoid(string m) : base(m) { } }

        static string PgfN(float v) { return v.ToString("0.0", CultureInfo.InvariantCulture); }

        static object PgfRun(Args a)
        {
            RequireLive();
            string sw = a.Str("sw", ""), op = a.Str("op", "read");
            int part = Array.IndexOf(kPgfSwitch, sw);
            if (part < 0) throw new McpException("promisedgains_force: sw = one of " + string.Join(" ", kPgfSwitch));
            Dictionary<string, object> r = Util.Obj();
            if (op == "undo") { PgfPutBack(); r["undone"] = true; return r; }
            if (op == "setup")
            {
                PgfPutBack();
                Sim s = Sim.ActiveActor;
                if (s == null || !s.IsHuman || s.SimDescription.ChildOrBelow) throw new McpException("setup: the active Sim must be a human teen or older");
                sPgfSim = s; sPgfPart = part;
                // the case needs a Sim with nothing else to do: no order of his own, no walk, no nap in between
                TstgHold(s, true);
                if (s.LotCurrent == null || s.LotCurrent.IsWorldLot) TstgPlace(s, s.LotHome);
                r["sim"] = s.SimDescription.SimDescriptionId.ToString();
                return r;
            }
            if (op == "afterload")
            {
                // the session is the same, the world is new: nothing of the old one may be touched
                sPgfRunNo++; sPgfUndo.Clear(); sPgfMade.Clear(); sTstg.Clear();
                sPgfSim = Sim.ActiveActor; sPgfPart = part; sPgfBase = null; sPgfDone = false; sPgfVoid = null; sPgfWhat = null; sPgfAfterLoad = true;
                if (sPgfSim == null) throw new McpException("no active Sim after the load");
                r["orderStillThere"] = PgfCheers();
                return r;
            }
            if (sPgfSim == null || part != sPgfPart) throw new McpException("promisedgains_force: run op setup for " + sw + " first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kPgfFirst + 38) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger")
            {
                if (sPgfBase != null) throw new McpException("promisedgains_force: run op setup before the next trigger");
                sPgfBase = (int[])c.Clone();
                int run = sPgfRunNo;
                Simulator.AddObject(new OneShotFunctionTask(delegate
                {
                    try { if (sPgfAfterLoad) PgfAfterLoad(run); else if (a.Str("until", "") == "running") PgfBeforeSave(run); else PgfDrive(run, part); }
                    catch (ResetException) { throw; }
                    catch (Exception e) { if (run == sPgfRunNo) sPgfVoid = e is PgfVoid ? e.Message : e.ToString(); }
                    if (run == sPgfRunNo) sPgfDone = true;
                }));
                r["started"] = true;
                return r;
            }
            if (op != "read") throw new McpException("promisedgains_force: op setup|trigger|read|undo");
            if (sPgfBase == null) throw new McpException("promisedgains_force: run op trigger before read");
            r["done"] = sPgfDone;
            if (!sPgfDone) return r;
            int w = kPgfFirst + 3 * part;
            int would = c[w] - sPgfBase[w], fixd = c[w + 1] - sPgfBase[w + 1], err = c[w + 2] - sPgfBase[w + 2];
            string verdict = sPgfVoid != null ? "VOID" : err > 0 || !sPgfClean ? "UNEXPECTED" : sPgfAfterLoad ? "CONTROL" : !sPgfGain && would > 0 && fixd == 0 ? "BROKEN" : sPgfGain && fixd > 0 && would == 0 ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (ModOn(sw) == true ? "on" : "off") + "): " + (sPgfVoid != null ? "setup: " + sPgfVoid : sPgfWhat) + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            return r;
        }

        static void PgfDrive(int run, int part)
        {
            Sim s = sPgfSim;
            PgfMinutes(run, 2f);
            switch (part)
            {
                case 0: PgfSelfie(run); break;
                case 1:
                    PgfInfluence(SkillNames.InfluenceSocialite, 1);
                    PgfPoints(run, SkillNames.InfluenceSocialite, 38f, delegate { return PgfOrder(typeof(Sim.PracticeSchoolCheer), s); });
                    break;
                case 2: PgfTip(run); break;
                case 3: PgfAtOnce(run, CommodityKind.Hunger, 5f, delegate
                    {
                        GameObject o = PgfMake(typeof(Candy), "candy");
                        PgfPlace(o, s.Position); o.AddToWorld();
                        return PgfOrder(typeof(Candy).GetNestedType("EatCandy", kPgfAll), o);
                    }); break;
                case 4: PgfWatch(run, PgfMake(typeof(WhackASupernatural), "whack", "supernatural"), typeof(WhackASupernatural.Watch)); break;
                case 5: PgfWatch(run, PgfMake(typeof(AnatomySkeleton), "skeleton"), typeof(AnatomySkeleton.WatchSkeleton)); break;
                case 6: PgfHole(run, typeof(AdminstrationCenter), "TalkToAcademicAdvisor", CommodityKind.Social, 50f, 10f, "admin"); break;
                case 7: PgfHole(run, typeof(CollegeOfScience), "DonateGiggles", CommodityKind.Fun, 100f, 10f, "science"); break;
                case 8: PgfBlog(run); break;
                case 9: PgfBoost(run); break;
                case 10: PgfHole(run, typeof(CollegeOfScience), "DonatePlasma", CommodityKind.Energy, -25f, 20f, "science"); break;
                case 11: PgfHole(run, typeof(CollegeOfScience), "DonateSaliva", CommodityKind.Hunger, -20f, 5f, "science"); break;
                default: PgfHole(run, typeof(CollegeOfArts), "FindMakeShiftFurniture", CommodityKind.Hygiene, -20f, 10f, "arts", "collegeofart"); break;
            }
        }

        // ---- small helpers -------------------------------------------------------------------------------------------------

        delegate string PgfTell();

        static void PgfUntil(int run, string what, PgfTest there) { PgfUntil(run, what, there, null); }

        static void PgfUntil(int run, string what, PgfTest there, PgfTell more)
        {
            DateAndTime from = SimClock.CurrentTime();
            while (!there())
            {
                if (SimClock.ElapsedTime(TimeUnit.Minutes, from) > kPgfWait) throw new PgfVoid("this did not happen: " + what + (more == null ? "" : " (" + more() + ")"));
                Simulator.Sleep(0u);
                if (run != sPgfRunNo) throw new PgfVoid("a newer run took over");
            }
        }

        static float PgfMinutes(int run, float minutes)
        {
            DateAndTime from = SimClock.CurrentTime();
            PgfUntil(run, "time goes on", delegate { return SimClock.ElapsedTime(TimeUnit.Minutes, from) >= minutes; });
            return SimClock.ElapsedTime(TimeUnit.Minutes, from);
        }

        static InteractionInstance PgfOrder(Type t, GameObject target)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kPgfAll | BindingFlags.DeclaredOnly).GetValue(null);
            InteractionInstance i = d.CreateInstance(target, sPgfSim, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            if (i == null || !sPgfSim.InteractionQueue.Add(i)) throw new PgfVoid("the order was not taken: " + t.Name);
            return i;
        }

        static void PgfRuns(int run, InteractionInstance i)
        {
            PgfUntil(run, "the order starts: " + i.GetType().Name, delegate { return sPgfSim.CurrentInteraction == i || !sPgfSim.InteractionQueue.HasInteraction(i); }, delegate
            {
                InteractionInstance now = sPgfSim.CurrentInteraction;
                return "the Sim does " + (now == null ? "nothing" : now.GetType().Name) + ", posture " + (sPgfSim.Posture == null ? "none" : sPgfSim.Posture.GetType().Name) + ", asleep " + sPgfSim.IsSleeping;
            });
            if (sPgfSim.CurrentInteraction != i) throw new PgfVoid("the game dropped the order: " + i.GetType().Name);
        }

        static void PgfEnds(int run, InteractionInstance i)
        {
            PgfUntil(run, "the order ends: " + i.GetType().Name, delegate { return !sPgfSim.InteractionQueue.HasInteraction(i); });
        }

        // Keys of the objects as shipped (Seasons' group for candy, Supernatural's for the whack game, University Life's for the rest).
        static ResourceKey[] PgfKeys(Type t)
        {
            uint ep9 = 0x88000000u, ep8 = 0x78000000u, ep7 = 0x70000000u;
            if (t == typeof(WhackASupernatural)) return PgfKey(ep7, 0x98D8E5uL);
            if (t == typeof(Candy)) return PgfKey(ep8, 0x98B056uL);
            if (t == typeof(AnatomySkeleton)) return PgfKey(ep9, 0x98DC81uL);
            if (t == typeof(AdminstrationCenter)) return PgfKey(ep9, 0x98DB93uL);
            if (t == typeof(CollegeOfScience)) return PgfKey(ep9, 0x98DB45uL);
            if (t == typeof(CollegeOfArts)) return PgfKey(ep9, 0x98DB42uL);
            if (t == typeof(GraffitiSurface)) return PgfKey(ep9, 0x98DB1CuL, 0x98DB25uL, 0x98DB27uL, 0x98DB28uL, 0x98DC6FuL, 0x98DC70uL, 0x98DC71uL, 0x98DC88uL);
            return new ResourceKey[0];
        }

        static ResourceKey[] PgfKey(uint group, params ulong[] ids)
        {
            ResourceKey[] k = new ResourceKey[ids.Length];
            for (int i = 0; i < ids.Length; i++) k[i] = new ResourceKey(ids[i], 0x319E4F1Du, group);
            return k;
        }

        static GameObject PgfMake(Type t, params string[] names)
        {
            foreach (BuildBuyProduct p in Catalog())
            {
                if (p.ObjectInstanceName == null) continue;
                bool hit = false;
                foreach (string n in names) if (p.ObjectInstanceName.IndexOf(n, StringComparison.OrdinalIgnoreCase) >= 0) hit = true;
                if (!hit) continue;
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(p.ProductResourceKey) as GameObject;
                if (g != null && t.IsInstanceOfType(g)) { sPgfMade.Add(g); return g; }
                if (g != null) g.Destroy();
            }
            // not in the buy catalog: EA's own object by its key in the pack
            string tried = "";
            foreach (ResourceKey key in PgfKeys(t))
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(key) as GameObject;
                if (g != null && t.IsInstanceOfType(g)) { sPgfMade.Add(g); return g; }
                tried += " 0x" + key.InstanceId.ToString("X") + "=" + (g == null ? "nothing" : g.GetType().Name);
                if (g != null) g.Destroy();
            }
            throw new PgfVoid("the game makes no " + t.Name + ", not from the catalog and not by its key:" + tried);
        }

        static void PgfPlace(GameObject o, Vector3 near)
        {
            Vector3 pos, fwd;
            World.FindGoodLocationParams fp = new World.FindGoodLocationParams(near);
            if (!GlobalFunctions.FindGoodLocation(o, fp, out pos, out fwd)) throw new PgfVoid("no free place near the active Sim");
            o.SetPosition(pos); o.SetForward(fwd);
        }

        static Skill PgfSkill(Sim s, SkillNames n)
        {
            Skill k = s.SkillManager.GetElement(n);
            if (k != null) return k;
            sPgfUndo.Add(delegate { if (!s.HasBeenDestroyed) s.SkillManager.RemoveElement(n); });
            return s.SkillManager.AddElement(n);
        }

        static float PgfOf(SkillNames n) { Skill k = sPgfSim.SkillManager.GetElement(n); return k == null ? 0f : k.SkillPoints; }

        static void PgfInfluence(SkillNames n, uint level)
        {
            Skill k = PgfSkill(sPgfSim, n);
            FieldInfo f = typeof(InfluenceSkill).GetField("mCurrentUnlockLevel", kPgfAll);
            uint was = (uint)f.GetValue(k);
            if (was >= level) return;
            f.SetValue(k, level);
            sPgfUndo.Add(delegate { f.SetValue(k, was); });
        }

        delegate InteractionInstance PgfGive();

        // Points at the end: one order to its end, then the same order called off after a Sim minute (control: nothing).
        static void PgfPoints(int run, SkillNames n, float want, PgfGive give)
        {
            float p0 = PgfOf(n);
            InteractionInstance i = give();
            PgfRuns(run, i); PgfEnds(run, i);
            float got = PgfOf(n) - p0;
            PgfMinutes(run, 1f);
            float p1 = PgfOf(n);
            i = give();
            PgfRuns(run, i);
            PgfMinutes(run, 1f);
            if (sPgfSim.CurrentInteraction != i) throw new PgfVoid("the second order was over before it could be called off");
            sPgfSim.InteractionQueue.CancelInteraction(i, false);
            PgfEnds(run, i);
            float off = PgfOf(n) - p1;
            sPgfGain = got >= want * 0.9f; sPgfClean = Math.Abs(off) < 0.5f && (sPgfGain || got < 0.5f);
            sPgfWhat = "points at the end " + PgfN(got) + " (EA's tuning " + PgfN(want) + "), called off " + PgfN(off);
        }

        // ---- motives: 0 at the start, against the Sim's own idle rate --------------------------------------------------------

        static float PgfDrift(int run, CommodityKind k)
        {
            sPgfSim.Motives.SetValue(k, 0f);
            float t = PgfMinutes(run, kPgfIdle);
            return sPgfSim.Motives.GetValue(k) / t;
        }

        // SIMULATED time: EA's own motive update (Motive.Update) for a quarter of an hour, at this moment, with the order the Sim has now.
        // Exact at every game speed: in the test game the Sim's own updates come many Sim minutes apart, and what an order gains after its
        // last update is lost. Per hour; the motive is put back.
        static float PgfRate(CommodityKind k, float from)
        {
            if (!sPgfSim.Autonomy.IsRunningHighLODSimulation) throw new PgfVoid("the game simulates the active Sim only roughly");
            float was = sPgfSim.Motives.GetValue(k);
            sPgfSim.Motives.SetValue(k, from);
            sPgfSim.Motives.GetMotive(k).Update(kPgfStep, SimClock.HoursPassedOfDay, sPgfSim);
            float rate = (sPgfSim.Motives.GetValue(k) - from) / kPgfStep;
            sPgfSim.Motives.SetValue(k, was);
            return rate;
        }

        // Nothing to do and in no building: a job that began in the meantime is broken off.
        static void PgfFree(int run)
        {
            for (int n = 0; n < 4; n++)
            {
                if (sPgfSim.CurrentInteraction == null && sPgfSim.RabbitHoleCurrent == null) return;
                sPgfSim.InteractionQueue.CancelAllInteractions();
                sPgfSim.SetObjectToReset();
                PgfMinutes(run, 2f);
            }
            throw new PgfVoid("the active Sim does not get free of " + (sPgfSim.CurrentInteraction == null ? "a building" : sPgfSim.CurrentInteraction.GetType().Name));
        }

        // SIMULATED: a Sim without this motive at all (some occults, r38-big01: hunger read 0.0 whatever happened) gets it for the test.
        static void PgfMotiveBack(CommodityKind k)
        {
            Sim s = sPgfSim;
            if (!s.Motives.HasMotive(k))
            {
                s.Motives.CreateMotive(k);
                if (!s.Motives.HasMotive(k)) throw new PgfVoid("the active Sim has no motive " + k + " and EA has no tuning of it for him");
                sPgfUndo.Add(delegate { if (!s.HasBeenDestroyed) s.Motives.RemoveMotive(k); });
            }
            float was = s.Motives.GetValue(k);
            sPgfUndo.Add(delegate { if (!s.HasBeenDestroyed) s.Motives.SetValue(k, was); });
        }

        // raw = change of the motive in all; expected = the same by EA's tuning; without = the same for the idle Sim. EA's hourly output takes the
        // PLACE of the motive's own decay while it runs (Motive.UpdateMotiveWithDecay: decay only when nothing else changes the motive), it is
        // not added to it. after = ten minutes later against idle (a gain that was left running shows here).
        static void PgfMotive(int run, CommodityKind k, float raw, float expected, float without, float idle, float minutes)
        {
            float after = PgfDrift(run, k) * kPgfIdle - idle * kPgfIdle, apart = Math.Abs(expected - without);
            if (apart < 1f) throw new PgfVoid(k + ": EA's tuning and the idle Sim are too close to tell apart (" + PgfN(expected) + " and " + PgfN(without) + ")");
            sPgfGain = Math.Abs(raw - expected) < apart / 2f;
            sPgfClean = Math.Abs(after) < 1f && (sPgfGain || Math.Abs(raw - without) < apart / 4f);
            sPgfWhat = k + " " + PgfN(raw) + " in " + PgfN(minutes) + " min (by EA's tuning " + PgfN(expected) + ", idle Sim " + PgfN(without) + "), still running afterwards " + PgfN(after);
        }

        static void PgfAtOnce(int run, CommodityKind k, float want, PgfGive give)
        {
            PgfMotiveBack(k);
            float idle = PgfDrift(run, k);
            sPgfSim.Motives.SetValue(k, 0f);
            DateAndTime from = SimClock.CurrentTime();
            InteractionInstance i = give();
            PgfRuns(run, i); PgfEnds(run, i);
            float t = SimClock.ElapsedTime(TimeUnit.Minutes, from);
            PgfMotive(run, k, sPgfSim.Motives.GetValue(k), want + idle * t, idle * t, idle, t);
        }

        static void PgfHole(int run, Type building, string order, CommodityKind k, float perHour, float minutes, params string[] names)
        {
            GameObject o = PgfMake(building, names);
            PgfMotiveBack(k);
            PgfFree(run);
            float idle = PgfDrift(run, k);
            PgfFree(run);  // his work may have begun while the idle rate was measured
            // ten minutes and less are too short for the Sim's own motive updates in the test game: these two are asked by the hour
            bool byHour = k == CommodityKind.Hunger || k == CommodityKind.Hygiene;
            float idleHour = byHour ? PgfRate(k, 0f) : 0f, hour = 0f;
            Type t = building.GetNestedType(order, kPgfAll);
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kPgfAll | BindingFlags.DeclaredOnly).GetValue(null);
            InteractionInstance i = d.CreateInstance(o, sPgfSim, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            if (i.InteractionObjectPair.Tuning == null) throw new PgfVoid("the game has no tuning for " + order);
            PgfInside inside = (PgfInside)Delegate.CreateDelegate(typeof(PgfInside), i, t.GetMethod("InRabbitHole", kPgfAll | BindingFlags.DeclaredOnly)); // bind-ok
            float got = 0f, took = 0f;
            bool begun = false, ended = false, left = false;
            string how = "";
            PgfStay stay = (PgfStay)PgfStay.Singleton.CreateInstance(sPgfSim, sPgfSim, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            stay.Order = i;
            stay.Inside = delegate
            {
                sPgfSim.Motives.SetValue(k, 0f);
                DateAndTime from = SimClock.CurrentTime();
                try
                {
                    begun = true;
                    inside();
                    took = SimClock.ElapsedTime(TimeUnit.Minutes, from);
                    got = sPgfSim.Motives.GetValue(k);
                    how = sPgfSim.ExitReason.ToString();
                    left = i.HasMotiveDelta;
                    ended = true;
                }
                finally { i.Cleanup(); }
            };
            if (!sPgfSim.InteractionQueue.Add(stay)) throw new PgfVoid("the order was not taken: " + order);
            PgfRuns(run, stay);
            if (byHour)
            {
                // EA's InRabbitHole waits at once in its loop: the first moment this task sees "begun", the order is inside
                PgfUntil(run, "EA's order is inside", delegate { return begun; });
                if (ended || sPgfSim.CurrentInteraction != stay) throw new PgfVoid("EA's order was over before its gain could be read");
                hour = PgfRate(k, 0f);
            }
            PgfEnds(run, stay);
            if (!ended) throw new PgfVoid("EA's order was thrown out before its end");
            if (took < minutes * 0.8f) throw new PgfVoid("EA's order ended after " + PgfN(took) + " of " + PgfN(minutes) + " min (" + how + ")");
            if (byHour) PgfMotive(run, k, hour, perHour, idleHour, idle, 60f);
            else PgfMotive(run, k, got, perHour * took / 60f, idle * took, idle, took);
            if (byHour) sPgfWhat = "SIMULATED hour of EA's motive update inside: " + sPgfWhat;
            if (left) { sPgfClean = false; sPgfWhat += ", the gain was not ended with the order"; }
        }

        // The time inside a building without the walk. EA applies an order's hourly gains only while it is the Sim's current order
        // (Motive.UpdateMotiveWithDecay reads CurrentInteraction.MotiveDeltas), so this order stands in the queue for EA's and shows its gains.
        public sealed class PgfStay : Interaction<Sim, Sim>
        {
            [DoesntRequireTuning]
            public sealed class Definition : InteractionDefinition<Sim, Sim, PgfStay>
            {
                protected override string GetInteractionName(Sim a, Sim target, InteractionObjectPair i) { return "inside"; }
                protected override bool Test(Sim a, Sim target, bool isAutonomous, ref GreyedOutTooltipCallback why) { return a == target; }
            }
            public static readonly InteractionDefinition Singleton = new Definition();
            internal InteractionInstance Order;
            internal Action0 Inside;
            public override List<MotiveDelta> MotiveDeltas { get { return Order == null ? base.MotiveDeltas : Order.MotiveDeltas; } }
            protected override bool Run() { Inside(); return true; }
        }

        static Sim PgfOther(bool otherFamily) { return PgfOther(otherFamily, false); }

        static Sim PgfOther(bool otherFamily, bool hold)
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (s == null || s.HasBeenDestroyed || !s.InWorld || !s.IsHuman || s.IsSelectable || !s.SimDescription.YoungAdultOrAbove || s.SimDescription.IsGhost || s.SimDescription.IsRobot || s.SimDescription.IsMummy || s.SimDescription.IsAlien
                    || s.Service != null || s.SimDescription.AssignedRole != null || s.IsSleeping || s.Household == null || s.Parent != null || s.RabbitHoleCurrent != null || !(s.Posture is Sim.StandingPosture)) continue;
                if (otherFamily && s.Household == sPgfSim.Household) continue;
                Vector3 was = s.Position;
                Sim it = s;
                sPgfUndo.Add(delegate { if (!it.HasBeenDestroyed) { it.InteractionQueue.CancelAllInteractions(); it.SetPosition(was); } });
                if (hold) TstgHold(it, false);
                it.InteractionQueue.CancelAllInteractions();
                PgfPlace(it, sPgfSim.Position);
                return it;
            }
            throw new PgfVoid("no standing adult townie");
        }

        static void PgfWatch(int run, GameObject o, Type order)
        {
            Sim owner = PgfOther(true, true);
            PgfPlace(o, sPgfSim.Position); o.AddToWorld();
            PgfMotiveBack(CommodityKind.Fun);
            PgfFree(run);
            float idle = PgfDrift(run, CommodityKind.Fun);
            FieldInfo id = o.GetType().GetField("mSimDescId", kPgfAll), who = o.GetType().GetField("mOwner", kPgfAll);
            if (id == null || who == null) throw new PgfVoid("the owner fields are not there: " + o.GetType().Name);
            PgfFree(run);
            float idleHour = PgfRate(CommodityKind.Fun, 0f);
            InteractionDefinition d = (InteractionDefinition)order.GetField("Singleton", kPgfAll | BindingFlags.DeclaredOnly).GetValue(null);
            MethodInfo m = order.GetMethod("Run", kPgfAll | BindingFlags.DeclaredOnly, null, Type.EmptyTypes, null);
            // EA's Run is called directly, inside a stand-in order beside the object: EA's queue tests (which ask about the place) are not
            // part of the case. The gain belongs to the whole Run, so it is read at the first moment Run waits.
            for (int n = 0; n < 4; n++)
            {
                // EA's watcher stops when the owner has any reason to leave
                owner.InteractionQueue.CancelAllInteractions();
                owner.ClearExitReasons();
                id.SetValue(o, owner.SimDescription.SimDescriptionId);
                InteractionInstance i = d.CreateInstance(o, sPgfSim, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                if (i.InteractionObjectPair.Tuning == null) throw new PgfVoid("the game has no tuning for " + order.Name);
                PgfInside watch = (PgfInside)Delegate.CreateDelegate(typeof(PgfInside), i, m); // bind-ok
                bool begun = false, ended = false, left = false;
                PgfStay stay = (PgfStay)PgfStay.Singleton.CreateInstance(sPgfSim, sPgfSim, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                stay.Order = i;
                stay.Inside = delegate
                {
                    begun = true;
                    try { watch(); left = i.HasMotiveDelta; ended = true; }
                    finally { i.Cleanup(); }
                };
                if (!sPgfSim.InteractionQueue.Add(stay)) throw new PgfVoid("the stand-in order was not taken");
                PgfUntil(run, "EA's watching begins", delegate { return begun || !sPgfSim.InteractionQueue.HasInteraction(stay); });
                bool inside = begun && !ended && sPgfSim.CurrentInteraction == stay;
                float hour = inside ? PgfRate(CommodityKind.Fun, 0f) : 0f;
                who.SetValue(o, null); id.SetValue(o, 0uL);  // no owner: EA's loop ends by itself
                PgfEnds(run, stay);
                if (!inside) { PgfFree(run); continue; }
                if (!ended) throw new PgfVoid("EA's watching was thrown out before its end");
                PgfMotive(run, CommodityKind.Fun, hour, 10f, idleHour, idle, 60f);
                sPgfWhat = "SIMULATED, EA's Run called directly, an hour of EA's motive update while he watches: " + sPgfWhat;
                if (left) { sPgfClean = false; sPgfWhat += ", the gain was not ended with the order"; }
                return;
            }
            throw new PgfVoid("EA's watching was over before its gain could be read, in 4 tries");
        }

        // ---- the others --------------------------------------------------------------------------------------------------------

        static PhoneSmart PgfPhone()
        {
            PhoneSmart p = sPgfSim.Inventory.Find<PhoneSmart>();
            if (p != null) return p;
            p = PgfMake(typeof(PhoneSmart), "phonesmart", "smartphone") as PhoneSmart;
            if (!sPgfSim.Inventory.TryToAddTemporary(p) || !sPgfSim.Inventory.Contains(p)) throw new PgfVoid("the phone does not go into the pocket");
            return p;
        }

        static void PgfSelfie(int run)
        {
            PhoneSmart p = PgfPhone();
            PgfInfluence(SkillNames.InfluenceSocialite, 2);
            PgfPoints(run, SkillNames.InfluenceSocialite, 50f, delegate { return PgfOrder(typeof(Phone.TakeSelfPhoto), p); });
            foreach (Photograph f in PgfPhotos(p)) sPgfMade.Add(f);
        }

        static List<Photograph> PgfPhotos(PhoneSmart p)
        {
            List<Photograph> all = new List<Photograph>(sPgfSim.Inventory.FindAll<Photograph>(false));
            if (p.HasInventory) all.AddRange(p.Inventory.FindAll<Photograph>(false));
            return all;
        }

        // A real selfie, then the real post. Prints the Sim minutes of both: they decide how fast endless photos would be.
        static float PgfPost(int run, PhoneSmart p, ref float minutes)
        {
            List<Photograph> before = PgfPhotos(p);
            DateAndTime from = SimClock.CurrentTime();
            Photograph fresh = null;
            for (int n = 0; n < 4 && fresh == null; n++)
            {
                InteractionInstance i = PgfOrder(typeof(Phone.TakeSelfPhoto), p);
                PgfRuns(run, i); PgfEnds(run, i);
                foreach (Photograph f in PgfPhotos(p)) if (!before.Contains(f)) { fresh = f; sPgfMade.Add(f); }
            }
            if (fresh == null) throw new PgfVoid("the selfie order made no photo");
            float p0 = PgfOf(SkillNames.SocialNetworking);
            SocialNetworkingSkill k = (SocialNetworkingSkill)sPgfSim.SkillManager.GetElement(SkillNames.SocialNetworking);
            InteractionInstance post = PgfOrder(typeof(Photograph).GetNestedType("AddPhotoToBlog", kPgfAll), fresh);
            PgfRuns(run, post); PgfEnds(run, post);
            if (!k.PhotoAlreadyUploaded(fresh.ObjectId)) throw new PgfVoid("the photo is not on the blog");
            minutes = SimClock.ElapsedTime(TimeUnit.Minutes, from);
            return PgfOf(SkillNames.SocialNetworking) - p0;
        }

        static void PgfBlog(int run)
        {
            PhoneSmart p = PgfPhone();
            PgfInfluence(SkillNames.InfluenceSocialite, 2);
            Skill k = PgfSkill(sPgfSim, SkillNames.SocialNetworking);
            FieldInfo type = typeof(SocialNetworkingSkill).GetField("mCurrentBlogType", kPgfAll);
            object was = type.GetValue(k);
            List<Sims3.UI.BlogPhotoInfo> list = ((SocialNetworkingSkill)k).GetPhotosForBlog();
            List<Sims3.UI.BlogPhotoInfo> kept = new List<Sims3.UI.BlogPhotoInfo>(list);
            sPgfUndo.Add(delegate { type.SetValue(k, was); list.Clear(); list.AddRange(kept); });
            if (!((SocialNetworkingSkill)k).HasABlogApp()) type.SetValue(k, BlogAppTypes.Personal);
            // a new day first: an earlier arm or the player may have posted today; and before noon, so that both photos fall on one day
            PgfNextMorning(run);
            float m = 0f, m2 = 0f, m3 = 0f;
            int day = SimClock.ElapsedCalendarDays();
            float a = PgfPost(run, p, ref m), b = PgfPost(run, p, ref m2);
            if (SimClock.ElapsedCalendarDays() != day) throw new PgfVoid("midnight passed between the two photos");
            PgfNextMorning(run);
            float c = PgfPost(run, p, ref m3);
            sPgfGain = a >= 378f && c >= 378f; sPgfClean = Math.Abs(b) < 0.5f && (sPgfGain || a < 0.5f && c < 0.5f);
            sPgfWhat = "first photo of the day " + PgfN(a) + " (EA's tuning 420.0), second photo that day " + PgfN(b) + ", next day " + PgfN(c) + "; selfie and post took " + PgfN(m) + " min";
        }

        static void PgfNextMorning(int run)
        {
            int day = SimClock.ElapsedCalendarDays(), n = 0;
            while ((SimClock.ElapsedCalendarDays() == day || SimClock.Hours24 != 9) && n++ < 48) SimClock.AddOneHour();
            if (SimClock.ElapsedCalendarDays() == day) throw new PgfVoid("the clock did not go to the next day");
            PgfMinutes(run, 2f);
        }

        static void PgfTip(int run)
        {
            Sim me = sPgfSim, painter = PgfOther(true);
            if (painter.Household == me.Household) throw new PgfVoid("the painter lives with the giver");
            PgfSkill(painter, SkillNames.StreetArt);
            GraffitiSurface g = PgfMake(typeof(GraffitiSurface), "graffiti", "mural", "streetart") as GraffitiSurface;
            GameObject jar = GlobalFunctions.CreateObject("TipJar", me.Position, me.Level, me.ForwardVector) as GameObject;
            if (jar == null) throw new PgfVoid("no tip jar");
            sPgfMade.Add(jar);
            PgfPlace(jar, me.Position);
            g.SetPosition(jar.Position); g.AddToWorld();
            typeof(GraffitiSurface).GetField("mPainter", kPgfAll).SetValue(g, painter);
            typeof(GraffitiSurface).GetField("mPainterSkillLevel", kPgfAll).SetValue(g, 4);
            typeof(GraffitiSurface).GetField("mTipJar", kPgfAll).SetValue(g, jar);
            g.AddToUseList(painter);
            sPgfUndo.Add(delegate { if (!g.HasBeenDestroyed) g.RemoveFromUseList(painter); });
            int mine = me.FamilyFunds, his = painter.FamilyFunds;
            sPgfUndo.Add(delegate { me.Household.SetFamilyFunds(mine); painter.Household.SetFamilyFunds(his); });
            Type t = typeof(GraffitiSurface).GetNestedType("Tip", kPgfAll);
            // control first: a giver without money pays nothing and gets nothing
            me.Household.SetFamilyFunds(0);
            float p0 = PgfOf(SkillNames.InfluenceRebel);
            bool had = me.SkillManager.GetElement(SkillNames.InfluenceRebel) != null;
            if (!had) sPgfUndo.Add(delegate { me.SkillManager.RemoveElement(SkillNames.InfluenceRebel); });
            InteractionInstance i = PgfOrder(t, g);
            PgfRuns(run, i); PgfEnds(run, i);
            float poor = PgfOf(SkillNames.InfluenceRebel) - p0;
            me.Household.SetFamilyFunds(5000);
            p0 = PgfOf(SkillNames.InfluenceRebel);
            i = PgfOrder(t, g);
            PgfRuns(run, i); PgfEnds(run, i);
            int paid = 5000 - me.FamilyFunds;
            float got = PgfOf(SkillNames.InfluenceRebel) - p0;
            if (paid <= 0) throw new PgfVoid("the tip was not paid");
            sPgfGain = got >= 36f; sPgfClean = Math.Abs(poor) < 0.5f && (sPgfGain || got < 0.5f);
            sPgfWhat = "points for a paid tip " + PgfN(got) + " (EA's tuning 40.0), giver without money " + PgfN(poor);
        }

        static void PgfBoost(int run)
        {
            Sim me = sPgfSim;
            FieldInfo dna = typeof(SimDescription).GetField("mAlienDNAPercentage", kPgfAll);
            if (dna == null) throw new PgfVoid("no alien field");
            object was = dna.GetValue(me.SimDescription);
            bool alien = me.SimDescription.IsAlien;
            if (!alien)
            {
                dna.SetValue(me.SimDescription, 1f);
                me.Motives.CreateMotive(CommodityKind.AlienBrainPower);
                sPgfUndo.Add(delegate { dna.SetValue(me.SimDescription, was); me.Motives.RemoveMotive(CommodityKind.AlienBrainPower); });
            }
            if (!me.SimDescription.IsAlienEvolved) throw new PgfVoid("the active Sim cannot be made an alien (Seasons missing, or too young)");
            Sim other = PgfOther(false, true);
            sPgfUndo.Add(delegate
            {
                me.BuffManager.RemoveElement(BuffNames.BioBoostAnother); me.BuffManager.RemoveElement(BuffNames.BioDrainAnother);
                if (!other.HasBeenDestroyed) { other.BuffManager.RemoveElement(BuffNames.BeingBioBoosted); other.BuffManager.RemoveElement(BuffNames.BeingBioDrained); }
            });
            CommodityKind k = CommodityKind.AlienBrainPower;
            PgfMotiveBack(k);
            float idle = PgfDrift(run, k);
            // The power works only when EA's order comes to its end; one that was broken off on the way costs nothing, with or without the
            // fix. The buff EA gives the alien at the end tells the two apart. The other Sim stands inside EA's range (4 to 8 m).
            for (int n = 0; n < 6; n++)
            {
                PgfFree(run);
                double at = n * Math.PI / 3;
                PgfPlace(other, me.Position + new Vector3(6f * (float)Math.Cos(at), 0f, 6f * (float)Math.Sin(at)));
                me.Motives.SetValue(k, 50f);
                DateAndTime from = SimClock.CurrentTime();
                InteractionInstance i = PgfOrder(typeof(AlienUtils.BioBoost), other);
                PgfRuns(run, i); PgfEnds(run, i);
                float t = SimClock.ElapsedTime(TimeUnit.Minutes, from), got = me.Motives.GetValue(k) - 50f;
                if (!me.BuffManager.HasAnyElement(BuffNames.BioBoostAnother, BuffNames.BioDrainAnother)) continue;
                PgfMotive(run, k, got, -25f + idle * t, idle * t, idle, t);
                sPgfWhat += ", try " + (n + 1);
                return;
            }
            throw new PgfVoid("EA's order never came to its end in 6 tries (no buff on the alien)");
        }

        // ---- save test: the school cheer is saved in the middle, with our frame on the Sim's stack -----------------------------

        static bool sPgfAfterLoad;
        static float sPgfIdleSaved, sPgfPointsSaved;

        static bool PgfCheers()
        {
            foreach (InteractionInstance i in sPgfSim.InteractionQueue.InteractionList) if (i is Sim.PracticeSchoolCheer) return true;
            return false;
        }

        static void PgfBeforeSave(int run)
        {
            TstgWake(sPgfSim);  // nothing of the stage goes into the save
            PgfMinutes(run, 2f);
            PgfInfluence(SkillNames.InfluenceSocialite, 1);
            sPgfIdleSaved = PgfDrift(run, CommodityKind.Fun);
            sPgfPointsSaved = PgfOf(SkillNames.InfluenceSocialite);
            InteractionInstance i = PgfOrder(typeof(Sim.PracticeSchoolCheer), sPgfSim);
            PgfRuns(run, i);
            FieldInfo f = typeof(InteractionInstance).GetField("mActiveCommodityUpdates", kPgfAll);
            PgfUntil(run, "the gains run", delegate { return ((List<CommodityKind>)f.GetValue(i)).Count > 0 || !sPgfSim.InteractionQueue.HasInteraction(i); });
            if (!sPgfSim.InteractionQueue.HasInteraction(i)) throw new PgfVoid("the order was over before the save");
            // the clock stops in this tick: the harness would come seconds later, when the cheer may be over and paid
            ApCfg()["speed"] = "none";
            GF.SetGameSpeed(Sims3.SimIFace.Gameflow.GameSpeed.Pause, GF.SetGameSpeedContext.User);
            sPgfWhat = "the gains run"; sPgfClean = true;
        }

        // Kept or dropped by the game: both are fine. Not fine: the points twice, or fun that goes on after the order.
        static void PgfAfterLoad(int run)
        {
            bool kept = PgfCheers();
            float before = PgfOf(SkillNames.InfluenceSocialite) - sPgfPointsSaved;  // 0: nothing was paid before the save or by the load itself
            float once = 38f * PgfSkill(sPgfSim, SkillNames.InfluenceSocialite).ComputeSkillGainMod();  // EA's tuning with this Sim's own learning rate
            PgfUntil(run, "the cheer ends", delegate { return !PgfCheers(); });
            float got = PgfOf(SkillNames.InfluenceSocialite) - sPgfPointsSaved;
            float after = (PgfDrift(run, CommodityKind.Fun) - sPgfIdleSaved) * kPgfIdle;
            sPgfClean = (Math.Abs(got) < 0.5f || Math.Abs(got - once) < 4f) && Math.Abs(before) < 0.5f && Math.Abs(after) < 1f;
            sPgfWhat = "after the load: order still there " + kept + ", points at once " + PgfN(before) + ", at the end " + PgfN(got) + " (0 or " + PgfN(once) + "), fun still running " + PgfN(after);
        }

        static void PgfPutBack()
        {
            sPgfAfterLoad = false;
            sPgfRunNo++;
            if (sPgfSim != null && !sPgfSim.HasBeenDestroyed) sPgfSim.InteractionQueue.CancelAllInteractions();
            for (int n = sPgfUndo.Count - 1; n >= 0; n--) { try { sPgfUndo[n](); } catch (ResetException) { throw; } catch (Exception) { } }
            sPgfUndo.Clear();
            foreach (GameObject g in sPgfMade) if (g != null && !g.HasBeenDestroyed) g.Destroy();
            sPgfMade.Clear();
            TstgBack();
            sPgfSim = null; sPgfBase = null; sPgfWhat = null; sPgfVoid = null;
            sPgfDone = false; sPgfGain = false; sPgfClean = false;
        }
    }
}
