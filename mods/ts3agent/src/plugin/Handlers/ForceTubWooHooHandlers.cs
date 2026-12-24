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
using Sims3.Gameplay.Objects.Electronics;
using Sims3.Gameplay.Objects.Environment;
using Sims3.Gameplay.Objects.Plumbing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.BuildBuy;
using Sims3.SimIFace.CAS;

namespace Ts3Agent
{
    // Forced repros for docs/12306, one agent step per switch: ops setup | trigger | state | read | undo.
    //   state  {"ready": true} when setup or trigger is through (a task does the work: EA's steps sleep); throws what went wrong
    //   read   "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|KEPT|NOBUG", counters since trigger
    // woohoopartnernext {case: player|wait|free}: the partner is on a trip and two more trips wait; the asker runs EA's real order and the
    //   place of the partner's half is read as soon as it is in the queue. No walk and no WooHoo: undo ends all orders.
    //   player  the selected Sim asks an NPC (ordered)
    //   wait    an NPC asks the selected Sim (autonomous), whose waiting trips are the player's: the half stays last in both arms, KEPT.
    //           SIMULATED: the test itself adds the half to the partner's queue, with EA's own class, as EA's order does
    //   free    the same, but the waiting orders are the Sim's own (stand-ins of the test)
    // tubboombox {case: stays|owner}: a new hot tub on a community lot with a boom box that isn't the family's; the selected Sim gets in and,
    //   as the last one, out again with EA's own orders. Read: where the box is. If it can be seen is not read (no script call tells it).
    //   stays  the box belongs to the lot, nobody lives there: BROKEN in his inventory, FIXED on the tub
    //   owner  the box belongs to a family in town: BROKEN in his inventory, FIXED with that family
    public static partial class Handlers
    {
        static void RegisterForceTubWooHoo()
        {
            Dispatcher.Register("woohoopartnernext_force", delegate (Args a) { return FtwhRun(a, 0); });
            Dispatcher.Register("tubboombox_force", delegate (Args a) { return FtwhRun(a, 1); });
        }

        static readonly string[] kFtwhSwitch = { "woohoopartnernext", "tubboombox" };
        static readonly int[] kFtwhWould = { 116597, 116587 };  // fixed and errors follow
        static readonly string[][] kFtwhCases = { new string[] { "player", "wait", "free" }, new string[] { "stays", "owner" } };  // the first is the default
        delegate void FtwhVoid();
        delegate bool FtwhTest();

        static int sFtwhPart = -1, sFtwhGen;
        static bool sFtwhReady;
        static string sFtwhErr, sFtwhCase;
        static int[] sFtwhBase;
        static Household sFtwhHome;  // the played family of the setup: another object after a load, then nothing here is touched any more
        static Household sFtwhPickHome;
        static Sim sFtwhNpc;         // the same NPC in both arms
        static Sim sFtwhA, sFtwhB;   // asker, partner
        static GameObject sFtwhPlace;
        static readonly List<GameObject> sFtwhMade = new List<GameObject>();
        static readonly List<Sim> sFtwhMoved = new List<Sim>();
        static readonly List<Vector3> sFtwhFrom = new List<Vector3>();
        static readonly List<OutfitCategories> sFtwhWear = new List<OutfitCategories>();
        static int sFtwhAt, sFtwhWaiting;
        static StereoCheap sFtwhBox;

        static object FtwhRun(Args a, int part)
        {
            RequireLive();
            string sw = kFtwhSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "undo") { r["undone"] = sFtwhPart >= 0; FtwhUndo(); return r; }
            if (op == "setup")
            {
                FtwhUndo();
                string which = a.Str("case", kFtwhCases[part][0]);
                if (Array.IndexOf(kFtwhCases[part], which) < 0) throw new McpException("case: " + string.Join("|", kFtwhCases[part]));
                sFtwhHome = Household.ActiveHousehold; sFtwhPart = part; sFtwhCase = which;
                FtwhTask(part == 0 ? new FtwhVoid(FtwhNextSetup) : FtwhTubSetup);
                return r;
            }
            if (sFtwhPart != part) throw new McpException(sw + "_force: run op setup first");
            if (sFtwhErr != null) throw new McpException("setup: " + sFtwhErr);
            if (op == "state") { r["ready"] = sFtwhReady; return r; }
            if (!sFtwhReady) throw new McpException(sw + "_force: not ready yet (op state)");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 116602) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFtwhBase = (int[])c.Clone(); FtwhTask(part == 0 ? new FtwhVoid(FtwhNextTrigger) : FtwhTubTrigger); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|state|read|undo");
            if (sFtwhBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int w = kFtwhWould[part], would = c[w] - sFtwhBase[w], fixd = c[w + 1] - sFtwhBase[w + 1], err = c[w + 2] - sFtwhBase[w + 2];
            string verdict, what = part == 0 ? FtwhNextRead(would, fixd, out verdict) : FtwhTubRead(would, fixd, out verdict);
            if (err != 0) verdict = "NOBUG";
            r["line"] = sw + " force (switch " + (ModOn(sw) == true ? "on" : "off") + "): case " + sFtwhCase + ", " + sFtwhPlace.GetType().Name + ": " + what
                + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FtwhTask(FtwhVoid work)
        {
            int gen = ++sFtwhGen;
            sFtwhReady = false;
            Simulator.AddObject(new Sims3.Gameplay.OneShotFunctionTask(delegate
            {
                try { work(); if (gen == sFtwhGen) sFtwhReady = true; }
                catch (ResetException) { throw; }
                catch (Exception e) { if (gen == sFtwhGen) sFtwhErr = e is McpException ? e.Message : e.ToString(); }
            }));
        }

        static void FtwhUntil(FtwhTest ok, float simMin, string what)
        {
            int gen = sFtwhGen;
            float end = SimClock.ElapsedTime(TimeUnit.Minutes) + simMin;
            while (!ok())
            {
                if (gen != sFtwhGen) throw new McpException("stopped");
                if (SimClock.ElapsedTime(TimeUnit.Minutes) > end) throw new McpException(what);
                Simulator.Sleep(1u);
            }
        }

        static bool FtwhFit(Sim s)
        {
            return s != null && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && s.SimDescription.YoungAdultOrAbove && !s.SimDescription.IsPregnant && !s.SimDescription.IsGhost && !s.SimDescription.IsRobot
                && !s.IsSleeping && s.Parent == null && s.Service == null && s.SimDescription.AssignedRole == null && s.LotCurrent != null && !s.LotCurrent.IsWorldLot;
        }

        static Sim FtwhNpc()
        {
            if (sFtwhPickHome == sFtwhHome && FtwhFit(sFtwhNpc) && !sFtwhNpc.IsSelectable) return sFtwhNpc;
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (FtwhFit(s) && !s.IsSelectable && s.Household != null) { sFtwhPickHome = sFtwhHome; return sFtwhNpc = s; }
            throw new McpException("no idle adult NPC on a lot");
        }

        // One in town that nobody uses, else a new one out of the world from the catalogue: the class decides, the name only narrows the search. Null: neither.
        static T FtwhObject<T>(params string[] names) where T : GameObject
        {
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed && !t.InUse) return t;
            return FtwhNew<T>(names);
        }

        static T FtwhNew<T>(params string[] names) where T : GameObject
        {
            foreach (BuildBuyProduct p in Catalog())
            {
                string n = ((p.CatalogName ?? "") + " " + (p.ObjectInstanceName ?? "")).ToLowerInvariant();
                bool named = false;
                foreach (string part in names) if (n.IndexOf(part) >= 0) named = true;
                if (!named) continue;
                GameObject g;
                try { g = GlobalFunctions.CreateObjectOutOfWorld(p.ProductResourceKey) as GameObject; }
                catch (NullReferenceException) { continue; }  // a product without its script
                T made = g as T;
                if (made != null) { sFtwhMade.Add(made); return made; }
                if (g != null) g.Destroy();
            }
            return null;
        }

        static void FtwhHold(Sim s)
        {
            sFtwhMoved.Add(s); sFtwhFrom.Add(s.Position); sFtwhWear.Add(s.CurrentOutfitCategory);
            s.InteractionQueue.CancelAllInteractions();
        }

        // Case free: an order of the Sim's own that only waits. EA refuses a trip of his own to the selected Sim below the highest free will.
        sealed class FtwhWaiter : Interaction<Sim, Sim>
        {
            [DoesntRequireTuning]
            public sealed class Definition : InteractionDefinition<Sim, Sim, FtwhWaiter>
            {
                protected override bool Test(Sim a, Sim target, bool isAutonomous, ref GreyedOutTooltipCallback tip) { return true; }
                protected override string GetInteractionName(Sim a, Sim target, InteractionObjectPair iop) { return "waits"; }
            }
            public static readonly InteractionDefinition Singleton = new Definition();
            protected override bool Run() { return true; }
        }

        static void FtwhStandIn()
        {
            if (!sFtwhB.InteractionQueue.Add(FtwhWaiter.Singleton.CreateInstance(sFtwhB, sFtwhB, new InteractionPriority(InteractionPriorityLevel.Autonomous), true, true))) throw new McpException("a waiting order was refused");
        }

        static void FtwhTrip(Lot to)
        {
            if (!sFtwhB.InteractionQueue.Add(GoToLot.Singleton.CreateInstance(to, sFtwhB, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true))) throw new McpException("a trip was refused");
        }

        // ---- woohoopartnernext
        static void FtwhNextSetup()
        {
            Sim me = Sim.ActiveActor;
            if (!FtwhFit(me)) throw new McpException("the selected Sim must be an adult, awake and on a lot");
            Sim npc = FtwhNpc();
            sFtwhA = sFtwhCase == "player" ? me : npc;
            sFtwhB = sFtwhCase == "player" ? npc : me;
            sFtwhPlace = FtwhObject<AllInOneBathroom>("bathroom", "allinone", "all-in-one");
            if (sFtwhPlace == null)
                foreach (LeafPile l in Sims3.Gameplay.Queries.GetObjects<LeafPile>()) if (l != null && !l.HasBeenDestroyed && !l.InUse && l.CanWooHooIn()) { sFtwhPlace = l; break; }
            if (sFtwhPlace == null) throw new McpException("no all-in-one bathroom (none in town, none in the catalogue) and no large leaf pile");
            List<Lot> far = new List<Lot>();
            foreach (Lot l in LotManager.AllLots) if (!l.IsWorldLot && l.IsCommunityLot && l != sFtwhB.LotCurrent && far.Count < 3) far.Add(l);
            if (far.Count < 3) throw new McpException("needs three other community lots");
            FtwhHold(sFtwhA); FtwhHold(sFtwhB);
            FtwhUntil(delegate { return sFtwhA.InteractionQueue.Count == 0 && sFtwhB.InteractionQueue.Count == 0; }, 60f, "the two Sims do not get free");
            FtwhTrip(far[0]);
            InteractionQueue q = sFtwhB.InteractionQueue;
            FtwhUntil(delegate { return q.GetCurrentInteraction() is GoToLot && q.IsRunning(q.GetCurrentInteraction(), true); }, 30f, "the partner does not start his trip");
            if (sFtwhCase == "free") { FtwhStandIn(); FtwhStandIn(); }
            else { FtwhTrip(far[1]); FtwhTrip(far[2]); }
        }

        static bool FtwhFind()  // the place among the waiting orders
        {
            InteractionQueue q = sFtwhB.InteractionQueue;
            sFtwhAt = -1; sFtwhWaiting = 0;
            foreach (InteractionInstance i in q.InteractionList)
            {
                if (q.IsRunning(i, true)) continue;
                if (i.LinkedInteractionInstance != null && i.LinkedInteractionInstance.InstanceActor == sFtwhA) sFtwhAt = sFtwhWaiting;
                sFtwhWaiting++;
            }
            return sFtwhAt >= 0;
        }

        // EA's order for the partner; its class is private.
        static InteractionDefinition FtwhHalf(InteractionInstance ask)
        {
            Type t = ask.GetType().DeclaringType.GetNestedType(ask.GetType().Name + "B", BindingFlags.Public | BindingFlags.NonPublic);
            FieldInfo f = t == null ? null : t.GetField("Singleton", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
            if (f == null) throw new McpException("EA's order for the partner was not found");
            return (InteractionDefinition)f.GetValue(null);
        }

        static void FtwhNextTrigger()
        {
            if (FtwhFind() || sFtwhWaiting != 2) throw new McpException("two trips should wait, there are " + sFtwhWaiting);
            bool auto = sFtwhCase != "player";
            InteractionPriority p = new InteractionPriority(auto ? InteractionPriorityLevel.Autonomous : InteractionPriorityLevel.UserDirected);
            InteractionInstance ask;
            AllInOneBathroom bath = sFtwhPlace as AllInOneBathroom;
            if (bath != null)
            {
                AllInOneBathroom.WoohooInAllInOneBathroom w = (AllInOneBathroom.WoohooInAllInOneBathroom)AllInOneBathroom.WoohooInAllInOneBathroom.Singleton.CreateInstance(sFtwhB, sFtwhA, p, auto, true);
                w.WoohooObject = bath; ask = w;
            }
            else
            {
                LeafPile.WoohooInPileOrStack w = (LeafPile.WoohooInPileOrStack)LeafPile.WoohooInPileOrStack.Singleton.CreateInstance(sFtwhB, sFtwhA, p, auto, true);
                w.WoohooObject = (LeafPile)sFtwhPlace; ask = w;
            }
            if (auto)
            {
                // SIMULATED: the asker's order does not run (in r34 it brought no half within 10 sim-minutes). The half is made and added to
                // the partner's queue as EA's order does it at its start.
                InteractionInstance half = FtwhHalf(ask).CreateInstance(sFtwhA, sFtwhB, p, true, true);
                half.LinkedInteractionInstance = ask;
                if (!sFtwhB.InteractionQueue.Add(half) || !FtwhFind()) throw new McpException("the partner's half was refused");
                if (sFtwhWaiting != 3) throw new McpException("three orders should wait, there are " + sFtwhWaiting);
                return;
            }
            if (!sFtwhA.InteractionQueue.Add(ask)) throw new McpException("the WooHoo order was refused");
            FtwhUntil(FtwhFind, 10f, "the partner's half did not come");
            if (sFtwhWaiting != 3) throw new McpException("three orders should wait, there are " + sFtwhWaiting);
        }

        static string FtwhNextRead(int would, int fixd, out string verdict)
        {
            bool first = sFtwhAt == 0, last = sFtwhAt == sFtwhWaiting - 1;
            if (sFtwhCase == "wait") verdict = last && would == 0 && fixd == 0 ? "KEPT" : "NOBUG";
            else verdict = would > 0 && fixd == 0 && last ? "BROKEN" : fixd > 0 && would == 0 && first ? "FIXED" : "NOBUG";
            return "the partner's half is number " + (sFtwhAt + 1) + " of " + sFtwhWaiting + " waiting orders" + (sFtwhCase == "player" ? "" : " (half added by the test: SIMULATED)");
        }

        // ---- tubboombox
        static Lot FtwhPlace(GameObject o)  // on the first community lot with room
        {
            foreach (Lot l in LotManager.AllLots)
            {
                if (l.IsWorldLot || !l.IsCommunityLot) continue;
                Vector3 pos = l.GetCenterPosition(), fwd = Vector3.UnitZ;
                if (!GlobalFunctions.FindGoodLocationNearby(o, ref pos, ref fwd) || LotManager.GetLotAtPoint(pos) != l) continue;
                o.SetPosition(pos); o.SetForward(fwd); o.AddToWorld();
                return l;
            }
            throw new McpException("no room for the " + o.GetType().Name + " on a community lot");
        }

        static void FtwhTubSetup()
        {
            Sim me = Sim.ActiveActor;
            if (!FtwhFit(me)) throw new McpException("the selected Sim must be an adult, awake and on a lot");
            if (me.Inventory.Find<StereoCheap>() != null) throw new McpException("the selected Sim has a boom box of his own with him");
            HotTubBase tub = FtwhNew<HotTubBase>("hot tub", "hottub");
            sFtwhBox = FtwhNew<StereoCheap>("boom", "stereo", "radio");
            if (tub == null || sFtwhBox == null) throw new McpException("no " + (tub == null ? "hot tub" : "boom box") + " in the catalogue");
            sFtwhPlace = tub;
            Lot at = FtwhPlace(tub), owner = sFtwhCase == "stays" ? at : null;
            if (owner == null)
                foreach (Lot l in LotManager.AllLots)
                {
                    if (l.Household == null || l.Household == me.Household || !l.IsResidentialLot) continue;
                    foreach (Sim s in l.Household.Sims) if (s.Inventory != null && s.Inventory.CanAdd(sFtwhBox)) { owner = l; break; }
                    if (owner != null) break;
                }
            if (owner == null) throw new McpException("no other family in town that can take the box");
            sFtwhBox.SetPosition(tub.Position); sFtwhBox.AddToWorld();
            if (!sFtwhBox.ParentToSlot(tub, tub.BoomboxSlot)) throw new McpException("the box does not fit on the tub");
            sFtwhBox.SetOwnerLot(owner);
            FtwhHold(me);
            sFtwhA = me;
            FtwhUntil(delegate { return me.InteractionQueue.Count == 0; }, 60f, "the selected Sim does not get free");
            Vector3 pos = tub.Position, fwd = Vector3.UnitZ;
            if (!GlobalFunctions.FindGoodLocation(me, new World.FindGoodLocationParams(tub.Position), out pos, out fwd)) throw new McpException("no room beside the tub");
            me.SetPosition(pos);
            if (sFtwhBox.SimIsInOwnerHousehold(me)) throw new McpException("the box counts as his family's");
            if (!me.InteractionQueue.Add(HotTubBase.GetIn.Singleton.CreateInstance(tub, me, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true))) throw new McpException("getting in was refused");
            FtwhUntil(delegate { return FtwhInTub(); }, 90f, "he does not get into the tub");
        }

        static bool FtwhInTub() { return sFtwhA.Posture is HotTubPosture && sFtwhA.Posture.Container == sFtwhPlace; }

        static void FtwhTubTrigger()
        {
            HotTubBase tub = (HotTubBase)sFtwhPlace;
            InteractionQueue q = sFtwhA.InteractionQueue;
            if (!FtwhInTub() || tub.ActorsUsingMe.Count != 1) throw new McpException("he should be alone in the tub");
            if (tub.GetContainedObject(tub.BoomboxSlot) != sFtwhBox) throw new McpException("the box is not on the tub");
            q.CancelAllInteractions();
            FtwhUntil(delegate { return q.Count == 0 || !FtwhInTub(); }, 30f, "he does not stop relaxing");
            if (FtwhInTub() && !q.Add(HotTubBase.GetOut.Singleton.CreateInstance(tub, sFtwhA, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true))) throw new McpException("getting out was refused");
            FtwhUntil(delegate { return !FtwhInTub() && tub.ActorsUsingMe.Count == 0 && !(q.GetCurrentInteraction() is HotTubBase.GetOut); }, 60f, "he does not get out of the tub");
            float end = SimClock.ElapsedTime(TimeUnit.Minutes) + 5f;  // our margin: the box fades out first
            FtwhUntil(delegate { return SimClock.ElapsedTime(TimeUnit.Minutes) >= end; }, 10f, "the clock stands still");
        }

        static string FtwhTubRead(int would, int fixd, out string verdict)
        {
            HotTubBase tub = (HotTubBase)sFtwhPlace;
            Lot lot = sFtwhBox.GetOwnerLot();
            bool his = sFtwhA.Inventory.Contains(sFtwhBox), there = tub.GetContainedObject(tub.BoomboxSlot) == sFtwhBox, home = false;
            if (lot != null && lot.Household != null) foreach (Sim s in lot.Household.Sims) if (s != sFtwhA && s.Inventory != null && s.Inventory.Contains(sFtwhBox)) home = true;
            bool right = sFtwhCase == "stays" ? there : home;
            verdict = his && would > 0 && fixd == 0 ? "BROKEN" : right && fixd > 0 && would == 0 ? "FIXED" : "NOBUG";
            return "the strange boom box is " + (his ? "in his inventory" : there ? "on the tub" : home ? "with its owners" : "somewhere else");
        }

        static void FtwhPutBack()
        {
            for (int i = 0; i < sFtwhMoved.Count; i++)
            {
                Sim s = sFtwhMoved[i];
                if (s == null || s.HasBeenDestroyed) continue;
                s.InteractionQueue.CancelAllInteractions();
                if (s.Parent != null) s.UnParent();  // a tub of ours goes next
                s.SetObjectToReset();
                s.SetPosition(sFtwhFrom[i]);
                if (s.CurrentOutfitCategory != sFtwhWear[i]) s.SwitchToOutfitWithoutSpin(sFtwhWear[i]);
            }
            if (sFtwhBox != null && !sFtwhBox.HasBeenDestroyed)
            {
                if (sFtwhBox.InInventory && sFtwhBox.ItemComp != null && sFtwhBox.ItemComp.InventoryParent != null) sFtwhBox.ItemComp.InventoryParent.TryToRemove(sFtwhBox);
                else if (sFtwhBox.Parent != null) sFtwhBox.UnParent();
            }
            foreach (GameObject o in sFtwhMade) if (!o.HasBeenDestroyed) o.Destroy();
        }

        static void FtwhUndo()
        {
            sFtwhGen++;
            if (sFtwhHome != null && sFtwhHome == Household.ActiveHousehold) FtwhPutBack();
            sFtwhHome = null; sFtwhA = sFtwhB = null; sFtwhPlace = null; sFtwhBox = null;
            sFtwhMade.Clear(); sFtwhMoved.Clear(); sFtwhFrom.Clear(); sFtwhWear.Clear();
            sFtwhBase = null; sFtwhErr = null; sFtwhPart = -1; sFtwhReady = false;
        }
    }
}
