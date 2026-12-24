using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Controllers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Pets;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.BuildBuy;
using Sims3.SimIFace.CAS;
using Sims3.Store.Objects;

namespace Ts3Agent
{
    // Forced repros for docs/12363, one agent step per switch: ops start, step, read, undo. "start" prepares the run, every "step" carries
    // it on until it has to wait (done = true at the end), "read" prints "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG".
    // Every run also makes its controls, in which no counter may move: a control that goes wrong ends the run with "error"; an error that
    // begins with "setup:" says nothing about the fix. Never save afterwards.
    public static partial class Handlers
    {
        static void RegisterForceLeftovers1223()
        {
            Dispatcher.Register("cowplantvictim_force", VdnfCow);
            Dispatcher.Register("dancerchild_force", VdnfDancer);
        }

        const BindingFlags kVdnfAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        delegate void VdnfBack();

        static IEnumerator<string> sVdnfRun;
        static string sVdnfSwitch, sVdnfState, sVdnfError, sVdnfWhat;
        static bool sVdnfDone, sVdnfBug, sVdnfGood;
        static int[] sVdnfBase;
        static int sVdnfWould, sVdnfFixed;
        static readonly List<VdnfBack> sVdnfBack = new List<VdnfBack>();  // what undo has to take back, the newest first
        static readonly List<Sim> sVdnfPicked = new List<Sim>();

        // Each command asks for live mode itself: tools/harness/realism.ts reads the gate from the registered method.
        static object VdnfCow(Args a)
        {
            RequireLive();
            return VdnfOp(a, "cowplantvictim");
        }

        static object VdnfDancer(Args a)
        {
            RequireLive();
            return VdnfOp(a, "dancerchild");
        }

        static object VdnfOp(Args a, string sw)
        {
            string op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "undo") { r["undone"] = VdnfUndo(); return r; }
            if (op == "start")
            {
                VdnfUndo();
                sVdnfSwitch = sw;
                sVdnfRun = (sw == "cowplantvictim" ? VdnfCowRun() : VdnfDancerRun()).GetEnumerator();
                op = "step";
            }
            if (sVdnfSwitch != sw) throw new McpException(sw + "_force: run op start first");
            if (op == "step")
            {
                if (sVdnfRun != null)
                {
                    try
                    {
                        if (sVdnfRun.MoveNext()) sVdnfState = sVdnfRun.Current;
                        else { sVdnfRun = null; sVdnfDone = true; sVdnfState = "done"; }
                    }
                    catch (Exception e) { sVdnfRun = null; sVdnfError = sVdnfState + ": " + e.Message; }
                }
                r["done"] = sVdnfDone; r["state"] = sVdnfState;
                if (sVdnfError != null) r["error"] = sVdnfError;
                return r;
            }
            if (op != "read") throw new McpException(sw + "_force: op start|step|read|undo");
            if (!sVdnfDone) throw new McpException(sw + "_force: the run is not finished: " + (sVdnfError ?? sVdnfState));
            string verdict = sVdnfBug && !sVdnfGood && sVdnfWould > 0 && sVdnfFixed == 0 ? "BROKEN" : sVdnfGood && !sVdnfBug && sVdnfFixed > 0 && sVdnfWould == 0 ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (ModOn(sw) == true ? "on" : "off") + "): " + sVdnfWhat + "; controls ok; would " + sVdnfWould + ", fixed " + sVdnfFixed + "; verdict: " + verdict;
            return r;
        }

        static int VdnfUndo()
        {
            int n = sVdnfBack.Count;
            sVdnfRun = null; sVdnfSwitch = null; sVdnfState = null; sVdnfError = null; sVdnfWhat = null; sVdnfBase = null;
            sVdnfDone = sVdnfBug = sVdnfGood = false; sVdnfWould = sVdnfFixed = 0;
            for (int i = n - 1; i >= 0; i--)
                try { sVdnfBack[i](); }
                catch (Exception e) { sAsyncLog.Add("leftovers1223 undo: " + e.Message); }
            sVdnfBack.Clear();
            sVdnfPicked.Clear();
            return n;
        }

        // ---- counters: would, fixed, errors ------------------------------------------------------------------------------

        static int[] VdnfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 118416) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static void VdnfMark() { sVdnfBase = (int[])VdnfCounters().Clone(); }

        static int VdnfMoved(int which)
        {
            int slot = (sVdnfSwitch == "cowplantvictim" ? 118411 : 118414) + which;
            return VdnfCounters()[slot] - sVdnfBase[slot];
        }

        // The end of the case under test: its counters, and no errors.
        static void VdnfTake()
        {
            sVdnfWould = VdnfMoved(0); sVdnfFixed = VdnfMoved(1);
            if (VdnfMoved(2) != 0) throw new McpException("errors counted: " + VdnfMoved(2));
        }

        static void VdnfControl(string name, bool ok)
        {
            if (!ok) throw new McpException("control failed: " + name);
            if (VdnfMoved(0) != 0 || VdnfMoved(1) != 0 || VdnfMoved(2) != 0) throw new McpException("control failed, a counter moved: " + name);
        }

        // ---- Sims ----------------------------------------------------------------------------------------------------------

        static void VdnfHold(Sim s)  // no orders of its own while the test runs
        {
            s.InteractionQueue.CancelAllInteractions();
            s.Autonomy.IncrementAutonomyDisabled();
            sVdnfBack.Add(delegate { if (!s.HasBeenDestroyed) { s.InteractionQueue.CancelAllInteractions(); s.Autonomy.DecrementAutonomyDisabled(); } });
        }

        // An idle grown-up resident nobody plays, from another family than those picked before, whom EA's plant may lure.
        static Sim VdnfPick()
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (s == null || s.HasBeenDestroyed || !s.InWorld || !s.IsHuman || s.IsSelectable || s.Household == null || s.Household.IsSpecialHousehold || s.LotHome == null || s.Parent != null || s.IsSleeping
                    || !s.SimDescription.YoungAdultOrAbove || s.SimDescription.Elder || s.SimDescription.IsPregnant || s.SimDescription.IsGhost || s.OccultManager.HasAnyOccultType()
                    || s.Service != null || s.SimDescription.AssignedRole != null || sVdnfPicked.Exists(delegate (Sim x) { return x.Household == s.Household; })) continue;
                sVdnfPicked.Add(s);
                VdnfHold(s);
                return s;
            }
            throw new McpException("setup: no idle grown-up resident left");
        }

        // A Sim or cat made for the test, in the family of the owner. Undo takes it away.
        static Sim VdnfAdd(SimDescription d, Sim owner, string what)
        {
            if (d == null) throw new McpException("setup: the game made no " + what);
            owner.Household.Add(d);
            Sim made = d.Instantiate(owner.Position);
            sVdnfBack.Add(delegate { if (made != null && !made.HasBeenDestroyed) made.Destroy(); if (d.Household != null) d.Household.Remove(d); d.Dispose(); });
            if (made == null) throw new McpException("setup: the " + what + " did not appear");
            VdnfHold(made);
            return made;
        }

        // ---- cowplantvictim: EA's class on a toy's body; without the Store item there is no animation of the plant

        static readonly FieldInfo sVdnfCake = typeof(CowPlant).GetField("mLureShowing", kVdnfAll);

        static bool VdnfOrdered(CowPlant p, Sim s)
        {
            foreach (InteractionInstance i in s.InteractionQueue.InteractionList) if (i.Target == p) return true;
            return false;
        }

        // EA's own answer to a Sim who comes near. The reaction lives only for this call, so that no passer-by is lured.
        static void VdnfComes(CowPlant p, Sim s)
        {
            ReactionBroadcaster.BroadcastCallback enter = (ReactionBroadcaster.BroadcastCallback)Delegate.CreateDelegate(typeof(ReactionBroadcaster.BroadcastCallback), typeof(CowPlant).GetMethod("EnterLureCallback", kVdnfAll));  // bind-ok
            ReactionBroadcaster b = new ReactionBroadcaster(p, CowPlant.kLureBroadcastParams, enter, null);
            try { enter(s, b); }
            finally { b.Dispose(); }
        }

        // The player cancels: the order has to be gone before the test goes on.
        static IEnumerable<string> VdnfCancel(CowPlant p, Sim s)
        {
            s.InteractionQueue.CancelAllInteractions();
            for (int i = 0; i < 20 && VdnfOrdered(p, s); i++) yield return "an order is being cancelled";
            if (VdnfOrdered(p, s)) throw new McpException("setup: the cancelled order stays in the queue");
        }

        static IEnumerable<string> VdnfCowRun()
        {
            if (sVdnfCake == null) throw new McpException("setup: CowPlant.mLureShowing not found");
            Sim first = VdnfPick(), next = VdnfPick();
            // the base game's xylophone (its key in the pack)
            GameObject o = GlobalFunctions.CreateObjectOutOfWorld(new ResourceKey(0x593UL, 0x319E4F1Du, 0u), typeof(CowPlant).FullName, null) as GameObject;
            if (o != null) sVdnfBack.Add(delegate { if (!o.HasBeenDestroyed) o.Destroy(); });
            CowPlant p = o as CowPlant;
            if (p == null) throw new McpException("setup: the game makes no object with the class CowPlant");
            FrspPlace(p, first.Position, false);
            yield return "the plant is there";
            // hungry, as OnLureAlarm leaves it, without the plant's animation
            p.RemoveAlarm(p.mLureAlarmHandle);
            p.mLureAlarmHandle = AlarmHandle.kInvalidHandle;
            sVdnfCake.SetValue(p, true);
            p.mLureTargetSimDesc = null;

            VdnfMark();
            VdnfComes(p, first);
            VdnfControl("a plant that waits for nobody lures the first Sim", p.mLureTargetSimDesc == first.SimDescription && VdnfOrdered(p, first));
            VdnfComes(p, next);
            VdnfControl("the lured Sim still has his order: nobody else is lured", p.mLureTargetSimDesc == first.SimDescription && !VdnfOrdered(p, next));
            foreach (string w in VdnfCancel(p, first)) yield return w;
            if (!(bool)sVdnfCake.GetValue(p) || p.InUse || p.mLureTargetSimDesc != first.SimDescription) throw new McpException("setup: the plant changed while the order was cancelled");
            VdnfComes(p, first);
            VdnfControl("the one who cancelled is not asked again while he is noted", p.mLureTargetSimDesc == first.SimDescription && !VdnfOrdered(p, first));
            // the state EA's meal leaves the plant in: cake in, the victim at the plant. Without his order, so that only the plant's state speaks for him
            sVdnfCake.SetValue(p, false);
            p.AddToUseList(first);
            VdnfComes(p, next);
            bool eaten = p.mLureTargetSimDesc == first.SimDescription && !VdnfOrdered(p, next);
            p.RemoveFromUseList(first);
            VdnfControl("a Sim who is being eaten stays the victim", eaten);
            VdnfComes(p, next);
            VdnfControl("the cake is in: nobody is lured", p.mLureTargetSimDesc == first.SimDescription && !VdnfOrdered(p, next));
            sVdnfCake.SetValue(p, true);
            p.AddToUseList(first);
            VdnfComes(p, next);
            bool used = p.mLureTargetSimDesc == first.SimDescription && !VdnfOrdered(p, next);
            p.RemoveFromUseList(first);
            VdnfControl("somebody is at the plant: nobody is lured", used);

            // the case: he cancelled, the cake is out, another Sim comes
            VdnfMark();
            VdnfComes(p, next);
            bool noted = p.mLureTargetSimDesc == next.SimDescription, ordered = VdnfOrdered(p, next);
            VdnfTake();
            foreach (string w in VdnfCancel(p, next)) yield return w;
            p.Destroy();
            sVdnfBug = !noted && !ordered;
            sVdnfGood = noted && ordered;
            sVdnfWhat = "after the lured Sim cancelled the plant lures another one " + (noted && ordered) + "; a Sim being eaten stays the victim " + eaten;
        }

        // ---- dancerchild: EA's wall toy with EA's own test of the order; real furniture is not played

        static readonly FieldInfo sVdnfAdult = typeof(CatToyWallDancer).GetField("mAdultSlots", kVdnfAll), sVdnfChild = typeof(CatToyWallDancer).GetField("mChildSlots", kVdnfAll);

        static CatToyWallDancer VdnfToy()
        {
            // the names that sound like it first; at most 80 cat things are made (our number)
            List<BuildBuyProduct> named = new List<BuildBuyProduct>(), others = new List<BuildBuyProduct>();
            foreach (BuildBuyProduct p in SortedCatalog())
            {
                string n = (p.ObjectInstanceName ?? "").ToLowerInvariant();
                if (n.IndexOf("dancer") >= 0 || n.IndexOf("cattoy") >= 0) named.Add(p);
                else if (n.IndexOf("cat") >= 0 || n.IndexOf("pet") >= 0) others.Add(p);
            }
            named.AddRange(others);
            for (int i = 0; i < named.Count && i < 80; i++)
            {
                GameObject o = null;
                try { o = GlobalFunctions.CreateObjectOutOfWorld(named[i].ProductResourceKey) as GameObject; }
                catch (ResetException) { throw; }
                catch (Exception) { }
                if (o == null) continue;
                CatToyWallDancer toy = o as CatToyWallDancer;
                if (toy == null) { o.Destroy(); continue; }
                sVdnfBack.Add(delegate { if (!toy.HasBeenDestroyed) toy.Destroy(); });
                return toy;
            }
            throw new McpException("setup: no wall cat dancer among " + named.Count + " catalogue names (Pets)");
        }

        static bool VdnfStand(Sim s, Lot lot)
        {
            for (int i = 0; i < 40; i++)  // our number
                if (FrspTry(s, lot.GetRandomPosition(false, true), lot, false)) return true;
            return false;
        }

        // Which of the four human places is blocked and which is free where the toy hangs now? False: not one of each.
        static bool VdnfPlaces(CatToyWallDancer toy, out Slot blocked, out Slot free)
        {
            bool b = false, f = false;
            blocked = free = Slot.RoutingSlot_1;
            foreach (Slot s in new Slot[] { Slot.RoutingSlot_1, Slot.RoutingSlot_2, Slot.RoutingSlot_3, Slot.RoutingSlot_4 })
                if (toy.IsRoutingSlotObstructed(null, s)) { b = true; blocked = s; } else { f = true; free = s; }
            return b && f;
        }

        static void VdnfPut(Slot adults, Slot children)
        {
            Slot[] a = (Slot[])sVdnfAdult.GetValue(null), c = (Slot[])sVdnfChild.GetValue(null);
            a[0] = a[1] = adults; c[0] = c[1] = children;
        }

        // The menu's question. True: offered, false: greyed out.
        static bool VdnfAsk(CatToyWallDancer toy, Sim s)
        {
            InteractionDefinition d = (InteractionDefinition)typeof(CatToyWallDancer).GetNestedType("PlayWith", kVdnfAll).GetField("Singleton", kVdnfAll).GetValue(null);
            InteractionInstanceParameters ps = new InteractionInstanceParameters(new InteractionObjectPair(d, toy), s, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            GreyedOutTooltipCallback tip = null;
            InteractionTestResult r = d.Test(ref ps, ref tip);
            if (r == InteractionTestResult.Pass) return true;
            if (tip == null) throw new McpException("setup: the order is hidden for " + (s.IsHuman ? s.SimDescription.ChildOrBelow ? "the child" : "the grown-up" : "the cat") + ": " + r);
            return false;
        }

        static IEnumerable<string> VdnfDancerRun()
        {
            if (sVdnfAdult == null || sVdnfChild == null) throw new McpException("setup: the places of CatToyWallDancer not found");
            Slot[] eaAdult = (Slot[])((Slot[])sVdnfAdult.GetValue(null)).Clone(), eaChild = (Slot[])((Slot[])sVdnfChild.GetValue(null)).Clone();
            sVdnfBack.Add(delegate { eaAdult.CopyTo((Slot[])sVdnfAdult.GetValue(null), 0); eaChild.CopyTo((Slot[])sVdnfChild.GetValue(null), 0); });
            CatToyWallDancer toy = VdnfToy();
            Sim adult = VdnfPick();
            Vector3 was = adult.Position;
            sVdnfBack.Add(delegate { if (!adult.HasBeenDestroyed) adult.SetPosition(was); });
            Sim child = VdnfAdd(Genetics.MakeSim(CASAgeGenderFlags.Child, CASAgeGenderFlags.Female, GameUtils.GetCurrentWorld(), uint.MaxValue), adult, "child");
            Sim cat = VdnfAdd(GeneticsPet.MakeRandomPet(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Female, CASAgeGenderFlags.Cat), adult, "cat (Pets)");
            Relationship.Get(cat, adult, true).LTR.SetLiking(40f);
            Relationship.Get(cat, child, true).LTR.SetLiking(40f);
            Lot lot = adult.LotHome;
            if (!VdnfStand(adult, lot) || !VdnfStand(child, lot) || !VdnfStand(cat, lot)) throw new McpException("setup: no room for the test Sims on the home lot");
            yield return "everybody is on the lot";

            // a place on the lot where one of EA's four human places is blocked and one is free, still so a step later
            Slot blocked = Slot.RoutingSlot_1, free = Slot.RoutingSlot_1;
            bool found = false;
            for (int i = 0; i < 60 && !found; i++)  // 60 times 20 places: our numbers
            {
                for (int k = 0; k < 20 && !found; k++)
                {
                    toy.SetPosition(lot.GetRandomPosition(true, true));
                    toy.SetForward(k % 2 == 0 ? Vector3.UnitX : Vector3.UnitZ);
                    found = !TombRoomManager.IsPointInAFoggedRoom(toy.Position) && VdnfPlaces(toy, out blocked, out free);  // in a fogged room EA hides every order
                }
                yield return "looking for a place for the toy";
                found = found && toy.LotCurrent == lot && VdnfPlaces(toy, out blocked, out free);
            }
            if (!found) throw new McpException("setup: no place on the lot with one human place blocked and one free");
            if (adult.LotCurrent != lot || child.LotCurrent != lot || cat.LotCurrent != lot) throw new McpException("setup: a test Sim left the lot");

            // from here on in one step: nobody walks in between
            VdnfMark();
            VdnfPut(blocked, free);
            VdnfControl("a grown-up without a place is refused, as in EA's game", !VdnfAsk(toy, adult));
            VdnfPut(free, blocked);
            VdnfControl("a grown-up with a place is offered the order, as in EA's game", VdnfAsk(toy, adult));
            VdnfControl("a cat with room for a grown-up is offered the order, as in EA's game", VdnfAsk(toy, cat));
            VdnfPut(free, free);
            VdnfControl("room for everybody: the child is offered the order", VdnfAsk(toy, child));
            VdnfPut(blocked, blocked);
            VdnfControl("no room at all: the child is refused", !VdnfAsk(toy, child));
            VdnfControl("no room at all: the cat is refused, as in EA's game", !VdnfAsk(toy, cat));

            VdnfMark();
            VdnfPut(blocked, free);
            bool room = VdnfAsk(toy, child), catRoom = VdnfAsk(toy, cat);
            VdnfPut(free, blocked);
            bool noRoom = VdnfAsk(toy, child);
            VdnfTake();
            sVdnfBug = !room && !catRoom && noRoom;
            sVdnfGood = room && catRoom && !noRoom;
            sVdnfWhat = "only the children's places free: offered to a child " + room + ", to a cat " + catRoom + "; only the grown-ups' places free: offered to a child " + noRoom;
        }
    }
}
