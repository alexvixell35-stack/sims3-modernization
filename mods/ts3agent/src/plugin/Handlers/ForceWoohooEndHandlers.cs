using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.Objects.RabbitHoles;
using Sims3.Gameplay.Objects.TombObjects;
using Sims3.Gameplay.Scuba;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Agent
{
    // Forced repros for docs/12299, one agent step per switch: op setup | trigger | read | undo {all?: true}.
    // Two test Sims of our own join the active household; the same two are used with the switch off and on, and undo {all: true} takes
    // them out again with all that happened to them (clothes, moodlets, relationship, pregnancy).
    // trigger starts a watcher that gives EA's own orders and clicks at the right moment; read has no verdict before both orders are over.
    // The click is the one of the queue on screen (HudModel.CancelInteraction), so the Sim whose order goes is the active one.
    // The caravan is bought by the repro. The cave must be in the world, on a dive lot: nothing stands in for it.
    public static partial class Handlers
    {
        static void RegisterForceWoohooEnd()
        {
            World.OnWorldLoadFinishedEventHandler += delegate { sWefOther = null; sWefA = sWefB = sWefWas = null; };  // of the old world
            Dispatcher.Register("caravancancel_force", delegate (Args a) { return WefRun(a, 0); });
            Dispatcher.Register("cavecancel_force", delegate (Args a) { return WefRun(a, 1); });
            Dispatcher.Register("cavebusy_force", delegate (Args a) { return WefRun(a, 2); });
            Dispatcher.Register("trailersting_force", delegate (Args a) { return WefRun(a, 3); });
            Dispatcher.Register("caravanfxreset_force", delegate (Args a) { return WefRun(a, 4); });
        }

        static readonly string[] kWefSwitch = { "caravancancel", "cavecancel", "cavebusy", "trailersting", "caravanfxreset" };
        static readonly int[] kWefWould = { 116463, 116466, 116469, 116472, 116475 };
        const BindingFlags kWefAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        const string kWefLast = "Endtest";
        const float kWefLong = 240f;  // our own limit in sim minutes for one step; the watcher gives up after it
        static readonly Type sWefCave = typeof(UnderwaterCave).GetNestedType("WoohooInCave", kWefAll);
        static int[] sWefBase;
        static Sim sWefA, sWefB, sWefWas;  // A asks, B is the partner
        static Vector3 sWefSpot;
        static Household sWefOther;  // where the asking Sim lives
        static bool sWefRuns, sWefStop;
        static string sWefWhy, sWefWhat;
        static int sWefCases, sWefBad;
        delegate bool WefCond();

        static object WefField(object o, string name) { return o.GetType().GetField(name, kWefAll).GetValue(o); }

        static bool WefHas(InteractionInstance i) { Sim s = i.InstanceActor; return s != null && !s.HasBeenDestroyed && new List<InteractionInstance>(s.InteractionQueue.InteractionList).Contains(i); }

        static bool WefNow(InteractionInstance i) { Sim s = i.InstanceActor; return s != null && !s.HasBeenDestroyed && s.InteractionQueue.GetCurrentInteraction() == i; }

        // Watcher only. True when it happened, false when the time is up.
        static bool WefUntil(WefCond c, float minutes)
        {
            DateAndTime from = SimClock.CurrentTime();
            while (!c())
            {
                if (sWefStop) throw new McpException("stopped by undo");
                if (SimClock.ElapsedTime(TimeUnit.Minutes, from) > minutes) return false;
                Simulator.Sleep(1u);
            }
            return true;
        }

        static T WefPlace<T>() where T : GameObject
        {
            foreach (T o in Sims3.Gameplay.Queries.GetObjects<T>()) if (o != null && !o.HasBeenDestroyed && o.InWorld && !o.InUse) return o;
            throw new McpException("setup: no free " + typeof(T).Name + " in this world");
        }

        static SimDescription WefFind(string first)
        {
            foreach (Household h in Household.sHouseholdList)
                if (h != null && (h == Household.ActiveHousehold || h == sWefOther)) foreach (SimDescription d in h.AllSimDescriptions) if (d.FirstName == first && d.LastName == kWefLast) return d;
            return null;
        }

        // At the cave and for a conception the asking Sim lives with neighbours: the played household needs one free place only.
        static Household WefNeighbours()
        {
            foreach (Household h in Household.sHouseholdList)
                if (h != null && h != Household.ActiveHousehold && !h.IsSpecialHousehold && h.LotHome != null && h.LotHome.IsResidentialLot && h.CanAddSpeciesToHousehold(CASAgeGenderFlags.Human, 2, true)) return h;
            throw new McpException("setup: no neighbours with room for a test Sim and a baby");
        }

        static Sim WefMake(string first, CASAgeGenderFlags gender, Household home)
        {
            SimDescription d = WefFind(first);
            if (d != null && d.CreatedSim != null) return d.CreatedSim;
            d = Genetics.MakeSim(CASAgeGenderFlags.YoungAdult, gender, GameUtils.GetCurrentWorld(), uint.MaxValue);
            if (d == null) throw new McpException("setup: no test Sim");
            d.FirstName = first;
            d.LastName = kWefLast;
            home.Add(d);
            SpawnedSims().Add(d.SimDescriptionId);  // remove_sims gets them even when undo is not reached
            Sim s = d.Instantiate(sWefSpot);
            if (s == null) throw new McpException("setup: the test Sim got no body");
            WefPut(s, sWefSpot, false);
            return s;
        }

        static void WefPut(Sim s, Vector3 pos, bool sea)
        {
            Vector3 f = Vector3.UnitZ;
            bool ok = sea ? GlobalFunctions.FindGoodLocationNearbyOnLevel(s, 0, ref pos, ref f, FindGoodLocationBooleans.AllowOnSlopes | FindGoodLocationBooleans.AllowInSea) : GlobalFunctions.FindGoodLocationNearby(s, ref pos, ref f);
            if (!ok) throw new McpException("setup: no free spot for a test Sim");
            s.SetPosition(pos);
            s.SetForward(f);
        }

        static void WefSetup(int part)
        {
            Household h = Household.ActiveHousehold;
            if (h == null || h.LotHome == null || Sim.ActiveActor == null) throw new McpException("setup: no active household with a home");
            if (WefFind("Asker") == null)
            {
                int humans = 0;
                foreach (SimDescription d in h.AllSimDescriptions) if (d.IsHuman) humans++;
                // At the caravan the partner is the target of EA's order, and EA takes that order on a home lot from who lives there only (Tuning_LotAvailability):
                // both live in the played household then.
                bool both = part != 1 && part != 2 && part != 3;
                if (humans > (both ? 6 : 7)) throw new McpException("setup: the household has no room for the test Sims (" + humans + " people)");
                sWefOther = both ? h : WefNeighbours();
                sWefWas = Sim.ActiveActor;
                sWefSpot = sWefWas.Position;
            }
            if (part == 1 || part == 2) WefCavePlace();
            // the two stand beside the place of the act: EA's list of lovers and its walk take only Sims on the same lot
            else if (part != 3) { GypsyCaravan g = WefCaravanPlace(); sWefSpot = g.Position + g.ForwardVector * 5f; }
            sWefA = WefMake("Asker", CASAgeGenderFlags.Female, sWefOther);
            sWefB = WefMake("Partner", CASAgeGenderFlags.Male, h);
            TstgHold(sWefA, false);  // nobody plays her: no orders of her own
            TstgHold(sWefB, false);  // the one the player has: the clicks of the test only
            foreach (Sim s in new Sim[] { sWefA, sWefB })
                if (part == 0 || part > 2) { WefPut(s, sWefSpot, false); TstgGreet(s, LotManager.GetLotAtPoint(sWefSpot)); }
            TstgCouple(sWefA, sWefB);
        }

        // The caravan of the test stands at home; one in the town only when there is none.
        static GypsyCaravan WefCaravanPlace()
        {
            Lot home = Household.ActiveHousehold == null ? null : Household.ActiveHousehold.LotHome;
            foreach (GypsyCaravan o in Sims3.Gameplay.Queries.GetObjects<GypsyCaravan>()) if (o != null && !o.HasBeenDestroyed && o.InWorld && !o.InUse && o.LotCurrent == home) return o;
            return WefPlace<GypsyCaravan>();
        }

        // One of EA's two orders of the caravan, as WooHooSocialInteraction.PushWooHoo makes it.
        static InteractionInstance WefHalf(string name, Sim actor, Sim target, GypsyCaravan g)
        {
            Type t = typeof(GypsyCaravan).GetNestedType(name, kWefAll);
            if (t == null) throw new McpException("EA's order " + name + " not found");
            InteractionInstance i = ((InteractionDefinition)t.GetField("Singleton", kWefAll).GetValue(null)).CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            t.GetField("mGypsyCaravan", kWefAll).SetValue(i, g);
            return i;
        }

        static string WefWhy(InteractionInstance i)
        {
            InteractionInstanceParameters p = i.GetInteractionParameters();
            GreyedOutTooltipCallback tip = null;
            Sim s = i.InstanceActor;
            GameObject o = i.Target as GameObject;
            return " (EA's test: " + i.InteractionDefinition.Test(ref p, ref tip) + (tip == null ? "" : ", " + tip()) + "; room of the Sim " + s.RoomId + ", of the other " + (o == null ? -1 : o.RoomId) + ", same lot " + (o != null && o.LotCurrent == s.LotCurrent)
                + ", current order " + (s.CurrentInteraction == null ? "none" : s.CurrentInteraction.GetType().Name) + ", exit reason " + s.ExitReason + ")";
        }

        // Both Sims idle and as before the act.
        static void WefClean()
        {
            foreach (Sim s in new Sim[] { sWefA, sWefB })
            {
                if (s == null || s.HasBeenDestroyed) continue;
                s.InteractionQueue.CancelAllInteractions();
                if (s.SimDescription.IsPregnant) s.SimDescription.ClearPregnancyData();
                s.SetObjectToReset();
                s.SetOpacity(1f, 0f);
                foreach (BuffNames b in new BuffNames[] { BuffNames.MileLowClub, BuffNames.PublicWooHoo, BuffNames.Singed }) s.BuffManager.RemoveElement(b);
                if (s.CurrentOutfitCategory != OutfitCategories.Everyday) s.SwitchToOutfitWithoutSpin(OutfitCategories.Everyday, 0);
                WefPut(s, sWefSpot, false);
            }
        }

        static void WefUndo(bool all)
        {
            if (sWefRuns) { sWefStop = true; throw new McpException("the watcher still runs and has been told to stop: call undo again"); }
            WefClean();
            sWefBase = null;
            if (!all) return;
            if (sWefWas != null && !sWefWas.HasBeenDestroyed) { Util.SelectGuard(sWefWas, new Args(Util.Obj())); PlumbBob.SelectActor(sWefWas); }
            TstgBack();
            foreach (string first in new string[] { "Asker", "Partner" })
            {
                SimDescription d = WefFind(first);
                if (d == null) continue;
                SpawnedSims().Remove(d.SimDescriptionId);
                d.Household.Remove(d);
                d.Dispose();
            }
            sWefOther = null;
            sWefA = null; sWefB = null; sWefWas = null;
        }

        static object WefRun(Args a, int part)
        {
            RequireLive();
            string sw = kWefSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "undo") { WefUndo(a.Bool("all", false)); r["undone"] = true; return r; }
            if (op == "setup")
            {
                if (sWefRuns) throw new McpException(sw + "_force: a watcher still runs");
                WefSetup(part);
                r["setup"] = sw;
                return r;
            }
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 116477) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger")
            {
                if (sWefA == null || sWefB == null || sWefRuns) throw new McpException(sw + "_force: run op setup first");
                sWefBase = (int[])c.Clone();
                sWefWhy = null; sWefWhat = ""; sWefCases = 0; sWefBad = 0; sWefStop = false; sWefRuns = true;
                Simulator.AddObject(new OneShotFunctionTask(delegate { WefWatch(part); }));
                r["started"] = true;
                return r;
            }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sWefBase == null) throw new McpException(sw + "_force: run op trigger before read");
            r["done"] = !sWefRuns;
            string head = sw + " force (switch " + (ModOn(sw) == true ? "on" : "off") + "): ";
            if (sWefRuns) { r["line"] = head + "not finished"; return r; }
            if (sWefWhy != null) { r["line"] = head + "not reached: " + sWefWhy + "; so far" + sWefWhat; return r; }
            int w = kWefWould[part], would = c[w] - sWefBase[w], fixd = c[w + 1] - sWefBase[w + 1], err = c[w + 2] - sWefBase[w + 2];
            // Every case is measured by the test itself; the counters say that the hook was there, not in how many of the cases: at the caravan it
            // counts only when a Sim is still inside at the end of the order.
            string verdict = err > 0 || sWefCases == 0 ? "NOBUG" : would > 0 && fixd == 0 && sWefBad == sWefCases ? "BROKEN" : fixd > 0 && would == 0 && sWefBad == 0 ? "FIXED" : "NOBUG";
            r["line"] = head + "cases " + sWefCases + ", wrong " + sWefBad + sWefWhat + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void WefWatch(int part)
        {
            try
            {
                switch (part)
                {
                    case 0: WefCaravan(0); WefClean(); Simulator.Sleep(60u); WefCaravan(1); break;
                    case 1: WefDive(); WefCaveAct(false); break;
                    case 2: WefDive(); WefCaveAct(true); break;
                    case 3:
                        WefBaby();
                        break;
                    default: WefCaravan(2); break;
                }
            }
            catch (ResetException) { sWefWhy = "the watcher was reset"; throw; }
            catch (Exception e) { sWefWhy = e.Message; }
            finally { sWefRuns = false; }
        }

        static void WefNote(string what, bool wrong) { sWefCases++; if (wrong) sWefBad++; sWefWhat += "; " + what; }

        // The player clicks away an order of the partner on the queue on screen.
        static void WefClick(InteractionInstance i)
        {
            if (Sim.ActiveActor != i.InstanceActor) throw new McpException("the partner is not the active Sim");
            if (!Sims3.UI.Responder.Instance.HudModel.CancelInteraction(i.Id)) throw new McpException("the game refused the click");
        }

        // ---- caravan: 0 the partner is clicked away in the act, 1 before it (the asking Sim is on his way in), 2 the partner is reset in the act

        static void WefCaravan(int how)
        {
            GypsyCaravan g = WefCaravanPlace();
            FieldInfo fx = typeof(GypsyCaravan).GetField("mWooHooEffect", kWefAll);
            if (fx.GetValue(g) != null) throw new McpException("the caravan's effect is on before the test");
            Util.SelectGuard(sWefB, new Args(Util.Obj()));
            PlumbBob.SelectActor(sWefB);
            foreach (Sim s in new Sim[] { sWefA, sWefB }) { s.InteractionQueue.CancelAllInteractions(); if (!WefUntil(delegate { return s.InteractionQueue.Count == 0; }, 30f)) throw new McpException((s == sWefA ? "the asking Sim" : "the partner") + " does not get free (" + (s.CurrentInteraction == null ? "no order" : s.CurrentInteraction.GetType().Name) + ")"); }
            // SIMULATED: no social before it. EA's PushWooHoo gives both orders out of a social that ends for both at once; the asking Sim's order gives up
            // when the partner's is not running yet, so the partner's goes first here.
            InteractionInstance a = WefHalf("WooHooCaravanA", sWefA, sWefB, g), b = WefHalf("WooHooCaravanB", sWefB, sWefA, g);
            a.GetType().GetField("mOtherWooHoo", kWefAll).SetValue(a, b);
            b.GetType().GetField("mOtherWooHoo", kWefAll).SetValue(b, a);
            if (!sWefB.InteractionQueue.PushAsContinuation(b, true)) throw new McpException("the partner's queue refused EA's order" + WefWhy(b));
            if (!WefUntil(delegate { return WefNow(b); }, 10f)) throw new McpException("the partner's order did not start" + WefWhy(b));
            if (!sWefA.InteractionQueue.PushAsContinuation(a, true)) throw new McpException("the asking Sim's queue refused EA's order" + WefWhy(a));
            WefCond over = delegate { return !WefHas(a) && !WefHas(b); };
            bool act = how != 1;
            WefUntil(delegate { return over() || (act ? fx.GetValue(g) != null : (bool)WefField(b, "mIsInCaravan")); }, kWefLong);
            if (!WefNow(a) || !WefNow(b) || !(bool)WefField(b, "mIsInCaravan") || (bool)WefField(a, "mIsInCaravan") != act) throw new McpException((act ? "the act did not begin" : "the moment before the act did not come") + ": asking Sim" + WefWhy(a) + ", partner" + WefWhy(b));
            if (act) Simulator.Sleep(30u);
            if (act && fx.GetValue(g) == null) throw new McpException("the act was over at once");
            if (how == 2)
            {
                sWefB.SetObjectToReset();
                if (!WefUntil(delegate { return !WefHas(b); }, kWefLong)) throw new McpException("the partner's order did not end with the reset");
                Simulator.Sleep(60u);
                bool left = fx.GetValue(g) != null;
                if (left) g.TurnOffWooHooEffect();
                WefNote("partner reset in the act: the caravan's effect stays on " + left, left);
                WefUntil(over, kWefLong);
                return;
            }
            WefClick(b);
            if (!act) { WefBefore(g, fx, a, b); return; }
            bool early = false;
            if (!WefUntil(delegate { early |= fx.GetValue(g) != null && !WefHas(a) && WefNow(b); return over(); }, kWefLong)) throw new McpException("the orders did not end");
            Simulator.Sleep(10u);
            WefNote("cancel in the act: the asking Sim's order ended before the act did " + early + ", a Sim still counts as inside " + WefInside(), early);
        }

        static bool WefInside() { return sWefA.Posture is InRabbitHolePosture || sWefB.Posture is InRabbitHolePosture; }

        // The partner's order has just been clicked away while the asking Sim is on his way in. EA looks for that at one spot only: the asking Sim's order, in the
        // tick he gets in. SIMULATED: when the reason is gone from the partner before that, it is noted and given back, so that EA's look always finds one.
        static void WefBefore(GypsyCaravan g, FieldInfo fx, InteractionInstance a, InteractionInstance b)
        {
            DateAndTime from = SimClock.CurrentTime();
            string trace = "partner's exit reason after the click " + sWefB.ExitReason, began = "the act did not begin";
            int lost = 0;
            bool on = false, alone = false, wasIn = false;
            if (!WefUntil(delegate
            {
                bool aIn = (bool)WefField(a, "mIsInCaravan"), bIn = (bool)WefField(b, "mIsInCaravan"), aNow = WefNow(a), bNow = WefNow(b), seen = sWefB.HasExitReason(ExitReason.Canceled);
                string at = " after " + SimClock.ElapsedTime(TimeUnit.Minutes, from).ToString("0.0") + " min";
                if (!aIn && aNow && bNow && bIn && !seen)
                {
                    if (lost++ == 0) trace += ", gone" + at + " (now " + sWefB.ExitReason + ")";
                    sWefB.AddExitReason(ExitReason.UserCanceled);
                }
                if (aIn && !wasIn) { wasIn = true; trace += ", asking Sim got in" + at + " (his order runs " + aNow + ", her own reason " + sWefA.ExitReason + ", posture " + (sWefA.Posture == null ? "none" : sWefA.Posture.GetType().Name) + ", partner's reason " + sWefB.ExitReason + ")"; }
                bool lit = fx.GetValue(g) != null && bNow && bIn;
                if (lit && !on) { on = true; began = "the act began" + at + " (asking Sim: in " + aIn + ", his order runs " + aNow + "; partner: in " + bIn + ", reason " + sWefB.ExitReason + ")"; }
                alone |= lit && !aNow;
                return !WefHas(a) && !WefHas(b);
            }, kWefLong)) throw new McpException("the orders did not end: " + trace + ", " + began);
            Simulator.Sleep(10u);
            trace += ", reason given back by the test " + lost + " times, " + began;
            if (on && !alone) throw new McpException("cancel before the act: both played it, EA did not see the cancel: " + trace);
            bool kept = WefInside();
            WefNote("cancel before the act: " + trace + "; the partner played it alone " + alone + ", a Sim still counts as inside " + kept, alone || kept);
        }

        // ---- cave ------------------------------------------------------------------------------------------------------------

        static UnderwaterCave WefCavePlace()
        {
            foreach (UnderwaterCave o in Sims3.Gameplay.Queries.GetObjects<UnderwaterCave>()) if (o != null && o.InWorld && !o.InUse && o.LotCurrent != null && o.LotCurrent.IsDivingLot) return o;
            throw new McpException("setup: no free underwater cave on a dive lot in this world");
        }

        // The test Sims are put into the sea beside the cave; the dive itself is EA's order.
        static void WefDive()
        {
            UnderwaterCave g = WefCavePlace();
            foreach (Sim s in new Sim[] { sWefA, sWefB })
            {
                WefPut(s, g.Position, true);
                if (!s.InteractionQueue.Add(Sims3.Gameplay.Scuba.ScubaDive.Singleton.CreateInstance(s, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true))) throw new McpException("setup: the game refused the dive");
            }
            if (!WefUntil(delegate { return sWefA.Posture is ScubaDiving && sWefB.Posture is ScubaDiving; }, kWefLong)) throw new McpException("setup: the two did not dive");
        }

        static InteractionInstance WefSwim(Sim s, Vector3 to)
        {
            Dictionary<string, object> v = Util.Obj();
            v["sim"] = s.FullName; v["x"] = (double)to.x; v["y"] = (double)to.y; v["z"] = (double)to.z; v["exact"] = true;
            GoHere(new Args(v));
            List<InteractionInstance> q = new List<InteractionInstance>(s.InteractionQueue.InteractionList);
            return q[q.Count - 1];
        }

        static void WefCaveAct(bool busy)
        {
            UnderwaterCave g = WefCavePlace();
            Util.SelectGuard(sWefB, new Args(Util.Obj()));
            PlumbBob.SelectActor(sWefB);
            InteractionInstance swim = null;
            if (busy)
            {
                // the partner's first order: a swim from one side of the cave to the other (25 m is our own number)
                InteractionInstance first = WefSwim(sWefB, g.Position + g.ForwardVector * 25f);
                WefUntil(delegate { return !WefHas(first); }, kWefLong);
                swim = WefSwim(sWefB, g.Position - g.ForwardVector * 25f);
                if (!WefUntil(delegate { return WefNow(swim); }, 30f)) throw new McpException("the partner's first order did not begin");
            }
            InteractionDefinition def = (InteractionDefinition)sWefCave.GetField("Singleton", kWefAll).GetValue(null);
            InteractionInstance a = def.CreateInstance(g, sWefA, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            a.SelectedObjects = new List<object>(new object[] { sWefB });
            if (!sWefA.InteractionQueue.Add(a)) throw new McpException("the game refused the cave order");
            FieldInfo fx = sWefCave.GetField("mVfxone", kWefAll);
            if (busy)
            {
                if (!WefUntil(delegate { return !WefHas(a) || g.IsActorUsingMe(sWefA); }, kWefLong) || !WefHas(a)) throw new McpException("the asking Sim did not get to the cave");
                if (!WefHas(swim)) throw new McpException("the partner's first order was over too soon");
            }
            bool seen = false;
            WefUntil(delegate { seen |= fx.GetValue(a) != null; return seen || !WefHas(a); }, kWefLong);
            if (busy)
            {
                WefNote("partner with another order first: the two got to the act " + seen, !seen);
                WefUntil(delegate { return !WefHas(a); }, kWefLong);
                return;
            }
            InteractionInstance b = sWefB.InteractionQueue.GetCurrentInteraction();
            if (!seen || b == null || !sWefCave.IsInstanceOfType(b)) throw new McpException("the act in the cave did not begin");
            WefClick(b);
            bool off = false;
            WefUntil(delegate
            {
                bool on = fx.GetValue(a) != null;
                off |= on && (sWefB.IsRouting || !WefHas(b));
                return !on || !WefHas(a);
            }, kWefLong);
            WefNote("partner clicked away in the act: he left before it was over " + off, off);
            WefUntil(delegate { return !WefHas(a) && !WefHas(b); }, kWefLong);
        }

        // ---- conception. SIMULATED: no visit is played. The seven places all call Pregnancy.Start from their own order, on the Sim's own task, and add no
        // sound; this order is one of them (a visit to a rabbit hole) whose Run is that one call. The sound is told by the fix's own counter.

        sealed class WefVisit : RabbitHole.VisitRabbitHoleBase<WefVisit>
        {
            public sealed class Definition : InteractionDefinition<Sim, RabbitHole, WefVisit>
            {
                protected override bool Test(Sim a, RabbitHole target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return true; }
                protected override string GetInteractionName(Sim a, RabbitHole target, Sims3.Gameplay.Autonomy.InteractionObjectPair iop) { return "Test"; }
            }
            public override string GetInteractionName() { return "Test"; }
            public override void ConfigureInteraction() { }  // EA's makes the stages of a visit
            protected override bool Run() { return Pregnancy.Start(sWefA, sWefB); }
        }

        static void WefBaby()
        {
            int[] c = (int[])AppDomain.CurrentDomain.GetData("ts3fixes.counters");
            int before = c[kWefWould[3] + 1];
            bool was = sWefA.SimDescription.Pregnancy != null;
            InteractionInstance a = new WefVisit.Definition().CreateInstance(WefPlace<RabbitHole>(), sWefA, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            if (!sWefA.InteractionQueue.Add(a)) throw new McpException("the game refused the order" + WefWhy(a));
            if (!WefUntil(delegate { return !WefHas(a); }, 30f)) throw new McpException("the order did not end" + WefWhy(a));
            if (!sWefA.SimDescription.IsPregnant) 
                throw new McpException("EA's Pregnancy.Start gave no pregnancy (pregnant before " + was + ", home " + (sWefA.LotHome != null) + ", room for a baby " + sWefA.Household.CanAddSpeciesToHousehold(CASAgeGenderFlags.Human, 1, true)
                    + ", aging now " + (sWefA.SimDescription.AgingState != null && sWefA.SimDescription.AgingState.IsAgingInProgress()) + ", PlantSim " + (sWefA.SimDescription.IsPlantSim || sWefB.SimDescription.IsPlantSim) + ")");
            bool sound = c[kWefWould[3] + 1] > before;
            WefNote("conceived in a visit, sound given " + sound, !sound);
        }
    }
}
