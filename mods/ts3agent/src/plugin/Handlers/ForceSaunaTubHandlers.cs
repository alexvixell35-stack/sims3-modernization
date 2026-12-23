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
    //   wait    an NPC asks the selected Sim (autonomous), whose waiting trips are the player's: the half stays last in both arms, KEPT
    //   free    the same, but the waiting trips are autonomous
    // tubboombox {case: stays|owner}: a new hot tub on a community lot with a boom box that isn't the family's; the selected Sim gets in and,
    //   as the last one, out again with EA's own orders. Read: where the box is. If it can be seen is not read (no script call tells it).
    //   stays  the box belongs to the lot, nobody lives there: BROKEN in his inventory, FIXED on the tub
    //   owner  the box belongs to a family in town: BROKEN in his inventory, FIXED with that family
    public static partial class Handlers
    {
        static void RegisterForceSaunaTub()
        {
            Dispatcher.Register("woohoopartnernext_force", delegate (Args a) { return FsntRun(a, 0); });
            Dispatcher.Register("tubboombox_force", delegate (Args a) { return FsntRun(a, 1); });
        }

        static readonly string[] kFsntSwitch = { "woohoopartnernext", "tubboombox" };
        static readonly int[] kFsntWould = { 116597, 116587 };  // fixed and errors follow
        static readonly string[][] kFsntCases = { new string[] { "player", "wait", "free" }, new string[] { "stays", "owner" } };  // the first is the default
        delegate void FsntVoid();
        delegate bool FsntTest();

        static int sFsntPart = -1, sFsntGen;
        static bool sFsntReady;
        static string sFsntErr, sFsntCase;
        static int[] sFsntBase;
        static Household sFsntHome;  // the played family of the setup: another object after a load, then nothing here is touched any more
        static Household sFsntPickHome;
        static Sim sFsntNpc;         // the same NPC in both arms
        static Sim sFsntA, sFsntB;   // asker, partner
        static GameObject sFsntPlace;
        static readonly List<GameObject> sFsntMade = new List<GameObject>();
        static readonly List<Sim> sFsntMoved = new List<Sim>();
        static readonly List<Vector3> sFsntFrom = new List<Vector3>();
        static readonly List<OutfitCategories> sFsntWear = new List<OutfitCategories>();
        static int sFsntAt, sFsntWaiting;
        static StereoCheap sFsntBox;

        static object FsntRun(Args a, int part)
        {
            RequireLive();
            string sw = kFsntSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "undo") { r["undone"] = sFsntPart >= 0; FsntUndo(); return r; }
            if (op == "setup")
            {
                FsntUndo();
                string which = a.Str("case", kFsntCases[part][0]);
                if (Array.IndexOf(kFsntCases[part], which) < 0) throw new McpException("case: " + string.Join("|", kFsntCases[part]));
                sFsntHome = Household.ActiveHousehold; sFsntPart = part; sFsntCase = which;
                FsntTask(part == 0 ? new FsntVoid(FsntNextSetup) : FsntTubSetup);
                return r;
            }
            if (sFsntPart != part) throw new McpException(sw + "_force: run op setup first");
            if (sFsntErr != null) throw new McpException("setup: " + sFsntErr);
            if (op == "state") { r["ready"] = sFsntReady; return r; }
            if (!sFsntReady) throw new McpException(sw + "_force: not ready yet (op state)");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 116602) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFsntBase = (int[])c.Clone(); FsntTask(part == 0 ? new FsntVoid(FsntNextTrigger) : FsntTubTrigger); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|state|read|undo");
            if (sFsntBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int w = kFsntWould[part], would = c[w] - sFsntBase[w], fixd = c[w + 1] - sFsntBase[w + 1], err = c[w + 2] - sFsntBase[w + 2];
            string verdict, what = part == 0 ? FsntNextRead(would, fixd, out verdict) : FsntTubRead(would, fixd, out verdict);
            if (err != 0) verdict = "NOBUG";
            r["line"] = sw + " force (switch " + (ModOn(sw) == true ? "on" : "off") + "): case " + sFsntCase + ", " + sFsntPlace.GetType().Name + ": " + what
                + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FsntTask(FsntVoid work)
        {
            int gen = ++sFsntGen;
            sFsntReady = false;
            Simulator.AddObject(new Sims3.Gameplay.OneShotFunctionTask(delegate
            {
                try { work(); if (gen == sFsntGen) sFsntReady = true; }
                catch (ResetException) { throw; }
                catch (Exception e) { if (gen == sFsntGen) sFsntErr = e is McpException ? e.Message : e.ToString(); }
            }));
        }

        static void FsntUntil(FsntTest ok, float simMin, string what)
        {
            int gen = sFsntGen;
            float end = SimClock.ElapsedTime(TimeUnit.Minutes) + simMin;
            while (!ok())
            {
                if (gen != sFsntGen) throw new McpException("stopped");
                if (SimClock.ElapsedTime(TimeUnit.Minutes) > end) throw new McpException(what);
                Simulator.Sleep(1u);
            }
        }

        static bool FsntFit(Sim s)
        {
            return s != null && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && s.SimDescription.YoungAdultOrAbove && !s.SimDescription.IsPregnant && !s.SimDescription.IsGhost && !s.SimDescription.IsRobot
                && !s.IsSleeping && s.Parent == null && s.Service == null && s.SimDescription.AssignedRole == null && s.LotCurrent != null && !s.LotCurrent.IsWorldLot;
        }

        static Sim FsntNpc()
        {
            if (sFsntPickHome == sFsntHome && FsntFit(sFsntNpc) && !sFsntNpc.IsSelectable) return sFsntNpc;
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (FsntFit(s) && !s.IsSelectable && s.Household != null) { sFsntPickHome = sFsntHome; return sFsntNpc = s; }
            throw new McpException("no idle adult NPC on a lot");
        }

        // One in town that nobody uses, else a new one out of the world from the catalogue: the class decides, the name only narrows the search. Null: neither.
        static T FsntObject<T>(params string[] names) where T : GameObject
        {
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed && !t.InUse) return t;
            return FsntNew<T>(names);
        }

        static T FsntNew<T>(params string[] names) where T : GameObject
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
                if (made != null) { sFsntMade.Add(made); return made; }
                if (g != null) g.Destroy();
            }
            return null;
        }

        static void FsntHold(Sim s)
        {
            sFsntMoved.Add(s); sFsntFrom.Add(s.Position); sFsntWear.Add(s.CurrentOutfitCategory);
            s.InteractionQueue.CancelAllInteractions();
        }

        static void FsntTrip(Lot to, bool auto)
        {
            InteractionPriority p = new InteractionPriority(auto ? InteractionPriorityLevel.Autonomous : InteractionPriorityLevel.UserDirected);
            if (!sFsntB.InteractionQueue.Add(GoToLot.Singleton.CreateInstance(to, sFsntB, p, auto, true))) throw new McpException("a trip was refused");
        }

        // ---- woohoopartnernext
        static void FsntNextSetup()
        {
            Sim me = Sim.ActiveActor;
            if (!FsntFit(me)) throw new McpException("the selected Sim must be an adult, awake and on a lot");
            Sim npc = FsntNpc();
            sFsntA = sFsntCase == "player" ? me : npc;
            sFsntB = sFsntCase == "player" ? npc : me;
            sFsntPlace = FsntObject<AllInOneBathroom>("bathroom", "allinone", "all-in-one");
            if (sFsntPlace == null)
                foreach (LeafPile l in Sims3.Gameplay.Queries.GetObjects<LeafPile>()) if (l != null && !l.HasBeenDestroyed && !l.InUse && l.CanWooHooIn()) { sFsntPlace = l; break; }
            if (sFsntPlace == null) throw new McpException("no all-in-one bathroom (none in town, none in the catalogue) and no large leaf pile");
            List<Lot> far = new List<Lot>();
            foreach (Lot l in LotManager.AllLots) if (!l.IsWorldLot && l.IsCommunityLot && l != sFsntB.LotCurrent && far.Count < 3) far.Add(l);
            if (far.Count < 3) throw new McpException("needs three other community lots");
            FsntHold(sFsntA); FsntHold(sFsntB);
            FsntUntil(delegate { return sFsntA.InteractionQueue.Count == 0 && sFsntB.InteractionQueue.Count == 0; }, 60f, "the two Sims do not get free");
            FsntTrip(far[0], false);
            InteractionQueue q = sFsntB.InteractionQueue;
            FsntUntil(delegate { return q.GetCurrentInteraction() is GoToLot && q.IsRunning(q.GetCurrentInteraction(), true); }, 30f, "the partner does not start his trip");
            FsntTrip(far[1], sFsntCase == "free"); FsntTrip(far[2], sFsntCase == "free");
        }

        static bool FsntFind()  // the place among the waiting orders
        {
            InteractionQueue q = sFsntB.InteractionQueue;
            sFsntAt = -1; sFsntWaiting = 0;
            foreach (InteractionInstance i in q.InteractionList)
            {
                if (q.IsRunning(i, true)) continue;
                if (i.LinkedInteractionInstance != null && i.LinkedInteractionInstance.InstanceActor == sFsntA) sFsntAt = sFsntWaiting;
                sFsntWaiting++;
            }
            return sFsntAt >= 0;
        }

        static void FsntNextTrigger()
        {
            if (FsntFind() || sFsntWaiting != 2) throw new McpException("two trips should wait, there are " + sFsntWaiting);
            bool auto = sFsntCase != "player";
            InteractionPriority p = new InteractionPriority(auto ? InteractionPriorityLevel.Autonomous : InteractionPriorityLevel.UserDirected);
            InteractionInstance ask;
            AllInOneBathroom bath = sFsntPlace as AllInOneBathroom;
            if (bath != null)
            {
                AllInOneBathroom.WoohooInAllInOneBathroom w = (AllInOneBathroom.WoohooInAllInOneBathroom)AllInOneBathroom.WoohooInAllInOneBathroom.Singleton.CreateInstance(sFsntB, sFsntA, p, auto, true);
                w.WoohooObject = bath; ask = w;
            }
            else
            {
                LeafPile.WoohooInPileOrStack w = (LeafPile.WoohooInPileOrStack)LeafPile.WoohooInPileOrStack.Singleton.CreateInstance(sFsntB, sFsntA, p, auto, true);
                w.WoohooObject = (LeafPile)sFsntPlace; ask = w;
            }
            if (!sFsntA.InteractionQueue.Add(ask)) throw new McpException("the WooHoo order was refused");
            FsntUntil(FsntFind, 10f, "the partner's half did not come");
            if (sFsntWaiting != 3) throw new McpException("three orders should wait, there are " + sFsntWaiting);
        }

        static string FsntNextRead(int would, int fixd, out string verdict)
        {
            bool first = sFsntAt == 0, last = sFsntAt == sFsntWaiting - 1;
            if (sFsntCase == "wait") verdict = last && would == 0 && fixd == 0 ? "KEPT" : "NOBUG";
            else verdict = would > 0 && fixd == 0 && last ? "BROKEN" : fixd > 0 && would == 0 && first ? "FIXED" : "NOBUG";
            return "the partner's half is number " + (sFsntAt + 1) + " of " + sFsntWaiting + " waiting orders";
        }

        // ---- tubboombox
        static Lot FsntPlace(GameObject o)  // on the first community lot with room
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

        static void FsntTubSetup()
        {
            Sim me = Sim.ActiveActor;
            if (!FsntFit(me)) throw new McpException("the selected Sim must be an adult, awake and on a lot");
            if (me.Inventory.Find<StereoCheap>() != null) throw new McpException("the selected Sim has a boom box of his own with him");
            HotTubBase tub = FsntNew<HotTubBase>("hot tub", "hottub");
            sFsntBox = FsntNew<StereoCheap>("boom", "stereo", "radio");
            if (tub == null || sFsntBox == null) throw new McpException("no " + (tub == null ? "hot tub" : "boom box") + " in the catalogue");
            sFsntPlace = tub;
            Lot at = FsntPlace(tub), owner = sFsntCase == "stays" ? at : null;
            if (owner == null)
                foreach (Lot l in LotManager.AllLots)
                {
                    if (l.Household == null || l.Household == me.Household || !l.IsResidentialLot) continue;
                    foreach (Sim s in l.Household.Sims) if (s.Inventory != null && s.Inventory.CanAdd(sFsntBox)) { owner = l; break; }
                    if (owner != null) break;
                }
            if (owner == null) throw new McpException("no other family in town that can take the box");
            sFsntBox.SetPosition(tub.Position); sFsntBox.AddToWorld();
            if (!sFsntBox.ParentToSlot(tub, tub.BoomboxSlot)) throw new McpException("the box does not fit on the tub");
            sFsntBox.SetOwnerLot(owner);
            FsntHold(me);
            sFsntA = me;
            FsntUntil(delegate { return me.InteractionQueue.Count == 0; }, 60f, "the selected Sim does not get free");
            Vector3 pos = tub.Position, fwd = Vector3.UnitZ;
            if (!GlobalFunctions.FindGoodLocation(me, new World.FindGoodLocationParams(tub.Position), out pos, out fwd)) throw new McpException("no room beside the tub");
            me.SetPosition(pos);
            if (sFsntBox.SimIsInOwnerHousehold(me)) throw new McpException("the box counts as his family's");
            if (!me.InteractionQueue.Add(HotTubBase.GetIn.Singleton.CreateInstance(tub, me, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true))) throw new McpException("getting in was refused");
            FsntUntil(delegate { return FsntInTub(); }, 90f, "he does not get into the tub");
        }

        static bool FsntInTub() { return sFsntA.Posture is HotTubPosture && sFsntA.Posture.Container == sFsntPlace; }

        static void FsntTubTrigger()
        {
            HotTubBase tub = (HotTubBase)sFsntPlace;
            InteractionQueue q = sFsntA.InteractionQueue;
            if (!FsntInTub() || tub.ActorsUsingMe.Count != 1) throw new McpException("he should be alone in the tub");
            if (tub.GetContainedObject(tub.BoomboxSlot) != sFsntBox) throw new McpException("the box is not on the tub");
            q.CancelAllInteractions();
            FsntUntil(delegate { return q.Count == 0 || !FsntInTub(); }, 30f, "he does not stop relaxing");
            if (FsntInTub() && !q.Add(HotTubBase.GetOut.Singleton.CreateInstance(tub, sFsntA, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true))) throw new McpException("getting out was refused");
            FsntUntil(delegate { return !FsntInTub() && tub.ActorsUsingMe.Count == 0 && !(q.GetCurrentInteraction() is HotTubBase.GetOut); }, 60f, "he does not get out of the tub");
            float end = SimClock.ElapsedTime(TimeUnit.Minutes) + 5f;  // our margin: the box fades out first
            FsntUntil(delegate { return SimClock.ElapsedTime(TimeUnit.Minutes) >= end; }, 10f, "the clock stands still");
        }

        static string FsntTubRead(int would, int fixd, out string verdict)
        {
            HotTubBase tub = (HotTubBase)sFsntPlace;
            Lot lot = sFsntBox.GetOwnerLot();
            bool his = sFsntA.Inventory.Contains(sFsntBox), there = tub.GetContainedObject(tub.BoomboxSlot) == sFsntBox, home = false;
            if (lot != null && lot.Household != null) foreach (Sim s in lot.Household.Sims) if (s != sFsntA && s.Inventory != null && s.Inventory.Contains(sFsntBox)) home = true;
            bool right = sFsntCase == "stays" ? there : home;
            verdict = his && would > 0 && fixd == 0 ? "BROKEN" : right && fixd > 0 && would == 0 ? "FIXED" : "NOBUG";
            return "the strange boom box is " + (his ? "in his inventory" : there ? "on the tub" : home ? "with its owners" : "somewhere else");
        }

        static void FsntPutBack()
        {
            for (int i = 0; i < sFsntMoved.Count; i++)
            {
                Sim s = sFsntMoved[i];
                if (s == null || s.HasBeenDestroyed) continue;
                s.InteractionQueue.CancelAllInteractions();
                if (s.Parent != null) s.UnParent();  // a tub or sauna of ours goes next
                s.SetObjectToReset();
                s.SetPosition(sFsntFrom[i]);
                if (s.CurrentOutfitCategory != sFsntWear[i]) s.SwitchToOutfitWithoutSpin(sFsntWear[i]);
            }
            if (sFsntBox != null && !sFsntBox.HasBeenDestroyed)
            {
                if (sFsntBox.InInventory && sFsntBox.ItemComp != null && sFsntBox.ItemComp.InventoryParent != null) sFsntBox.ItemComp.InventoryParent.TryToRemove(sFsntBox);
                else if (sFsntBox.Parent != null) sFsntBox.UnParent();
            }
            foreach (GameObject o in sFsntMade) if (!o.HasBeenDestroyed) o.Destroy();
        }

        static void FsntUndo()
        {
            sFsntGen++;
            if (sFsntHome != null && sFsntHome == Household.ActiveHousehold) FsntPutBack();
            sFsntHome = null; sFsntA = sFsntB = null; sFsntPlace = null; sFsntBox = null;
            sFsntMade.Clear(); sFsntMoved.Clear(); sFsntFrom.Clear(); sFsntWear.Clear();
            sFsntBase = null; sFsntErr = null; sFsntPart = -1; sFsntReady = false;
        }
    }
}
