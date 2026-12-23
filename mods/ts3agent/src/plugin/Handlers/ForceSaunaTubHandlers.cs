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
using Sims3.Gameplay.Objects.Environment;
using Sims3.Gameplay.Objects.Plumbing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.BuildBuy;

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
    public static partial class Handlers
    {
        static void RegisterForceSaunaTub()
        {
            Dispatcher.Register("woohoopartnernext_force", delegate (Args a) { return FsntRun(a, 0); });
        }

        static readonly string[] kFsntSwitch = { "woohoopartnernext" };
        static readonly int[] kFsntWould = { 116597 };  // fixed and errors follow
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
        static int sFsntAt, sFsntWaiting;

        static object FsntRun(Args a, int part)
        {
            RequireLive();
            string sw = kFsntSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "undo") { r["undone"] = sFsntPart >= 0; FsntUndo(); return r; }
            if (op == "setup")
            {
                FsntUndo();
                string which = a.Str("case", "player");
                if (Array.IndexOf(new string[] { "player", "wait", "free" }, which) < 0) throw new McpException("case: player|wait|free");
                sFsntHome = Household.ActiveHousehold; sFsntPart = part; sFsntCase = which;
                FsntTask(FsntNextSetup);
                return r;
            }
            if (sFsntPart != part) throw new McpException(sw + "_force: run op setup first");
            if (sFsntErr != null) throw new McpException("setup: " + sFsntErr);
            if (op == "state") { r["ready"] = sFsntReady; return r; }
            if (!sFsntReady) throw new McpException(sw + "_force: not ready yet (op state)");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 116602) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFsntBase = (int[])c.Clone(); FsntTask(FsntNextTrigger); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|state|read|undo");
            if (sFsntBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int w = kFsntWould[part], would = c[w] - sFsntBase[w], fixd = c[w + 1] - sFsntBase[w + 1], err = c[w + 2] - sFsntBase[w + 2];
            bool first = sFsntAt == 0, last = sFsntAt == sFsntWaiting - 1;
            string verdict = "NOBUG";
            if (err == 0 && sFsntCase == "wait") { if (last && would == 0 && fixd == 0) verdict = "KEPT"; }
            else if (err == 0) verdict = would > 0 && fixd == 0 && last ? "BROKEN" : fixd > 0 && would == 0 && first ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (ModOn(sw) == true ? "on" : "off") + "): case " + sFsntCase + ", " + sFsntPlace.GetType().Name + ": the partner's half is number " + (sFsntAt + 1) + " of " + sFsntWaiting
                + " waiting orders; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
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
            sFsntMoved.Add(s); sFsntFrom.Add(s.Position);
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

        static void FsntPutBack()
        {
            for (int i = 0; i < sFsntMoved.Count; i++)
            {
                Sim s = sFsntMoved[i];
                if (s == null || s.HasBeenDestroyed) continue;
                s.InteractionQueue.CancelAllInteractions();
                s.SetObjectToReset();
                s.SetPosition(sFsntFrom[i]);
            }
            foreach (GameObject o in sFsntMade) if (!o.HasBeenDestroyed) o.Destroy();
        }

        static void FsntUndo()
        {
            sFsntGen++;
            if (sFsntHome != null && sFsntHome == Household.ActiveHousehold) FsntPutBack();
            sFsntHome = null; sFsntA = sFsntB = null; sFsntPlace = null;
            sFsntMade.Clear(); sFsntMoved.Clear(); sFsntFrom.Clear();
            sFsntBase = null; sFsntErr = null; sFsntPart = -1; sFsntReady = false;
        }
    }
}
