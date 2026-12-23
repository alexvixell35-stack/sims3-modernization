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
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.Seating;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.BuildBuy;
using Sims3.SimIFace.CAS;

namespace Ts3Agent
{
    // Forced repros for docs/12376 (ops setup | trigger | read | undo; read prints "<switch> force (switch off|on): ...; control ...;
    // would N, fixed N, errors N; verdict: BROKEN|FIXED|NOBUG"). Townies stand in for the player's Sims; an order is a FokWait that is
    // not autonomous and has the rank of a click (UserDirected).
    public static partial class Handlers
    {
        const BindingFlags kFokAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static readonly List<Sim> sFokSims = new List<Sim>(), sFokStill = new List<Sim>();
        static readonly List<GameObject> sFokMade = new List<GameObject>();
        static SimDescription sFokDog;
        static Sim sFokGhost;
        static List<Sim> sFokReacted;
        static bool sFokWasGhost, sFokBug, sFokCtl, sFokRead;
        static ReactionBroadcaster sFokCast;
        static InteractionInstance sFokWatch, sFokOrdered, sFokClick, sFokClick2;
        static int[] sFokBase;
        static string sFokWhat, sFokKind;

        // An order without an end of its own.
        public class FokWait : Interaction<Sim, Sim>
        {
            public class Definition : InteractionDefinition<Sim, Sim, FokWait>
            {
                protected override string GetInteractionName(Sim a, Sim target, InteractionObjectPair iop) { return "Wait (test)"; }
                protected override bool Test(Sim a, Sim target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return true; }
            }
            public static readonly InteractionDefinition Singleton = new Definition();
            protected override bool Run() { return DoLoop(ExitReason.Default); }
        }

        static void RegisterForceOrdersKept()
        {
            Dispatcher.Register("dogshakequeue_force", delegate (Args a) { return FokRun(a, "dogshakequeue", 118791); });
            Dispatcher.Register("petwatchyield_force", delegate (Args a) { return FokRun(a, "petwatchyield", 118794); });
            Dispatcher.Register("videowatchnext_force", delegate (Args a) { return FokRun(a, "videowatchnext", 118797); });
            Dispatcher.Register("rockyield_force", delegate (Args a) { return FokRun(a, "rockyield", 118800); });
        }

        static object FokRun(Args a, string sw, int w)
        {
            RequireLive();
            string op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "undo") { FokUndo(); r["undone"] = true; return r; }
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= w + 2) throw new McpException("setup: ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "setup")
            {
                FokUndo();
                sFokKind = sw == "dogshakequeue" ? a.Str("kind", "dog") : sw;
                try { FokSetup(); }
                catch (Exception) { FokUndo(); throw; }
                r["setup"] = sFokKind; r["sims"] = sFokSims.Count;
                return r;
            }
            if (sFokSims.Count == 0) throw new McpException("setup: run op setup first");
            if (op == "trigger") { sFokBase = (int[])c.Clone(); FokTrigger(); r["done"] = true; return r; }
            if (sFokBase == null) throw new McpException("setup: run op trigger before read");
            if (!sFokRead) FokRead();
            int would = c[w] - sFokBase[w], fix = c[w + 1] - sFokBase[w + 1], err = c[w + 2] - sFokBase[w + 2];
            string v = err > 0 || !sFokCtl ? "NOBUG" : would > 0 && fix == 0 && sFokBug ? "BROKEN" : fix > 0 && would == 0 && !sFokBug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (ModOn(sw) == true ? "on" : "off") + "): " + sFokWhat + "; control " + (sFokCtl ? "ok" : "failed") + "; would " + would + ", fixed " + fix + ", errors " + err + "; verdict: " + v;
            return r;
        }

        static InteractionInstance FokOrder(Sim s, bool own)
        {
            InteractionInstance i = FokWait.Singleton.CreateInstance(s, s, new InteractionPriority(own ? InteractionPriorityLevel.Autonomous : InteractionPriorityLevel.UserDirected), own, true);
            if (!s.InteractionQueue.Add(i)) throw new McpException("setup: a test order was refused");
            return i;
        }

        static int FokWaits(Sim s)
        {
            int n = 0;
            foreach (InteractionInstance i in s.InteractionQueue.InteractionList) if (i is FokWait) n++;
            return n;
        }

        static void FokPick(int n)
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (sFokSims.Count == n) break;
                if (s == null || s.HasBeenDestroyed || !s.InWorld || !s.IsHuman || s.IsSelectable || !s.SimDescription.YoungAdultOrAbove || s.SimDescription.IsGhost || s.Service != null || s.SimDescription.AssignedRole != null
                    || s.IsSleeping || !(s.Posture is Sim.StandingPosture) || s.LotCurrent == null || s.Household == null || s.Household.IsServiceNpcHousehold || s.HasTrait(TraitNames.Coward)) continue;
                sFokSims.Add(s);
            }
            if (sFokSims.Count < n) throw new McpException("setup: only " + sFokSims.Count + " of " + n + " townies stand about");
            foreach (Sim s in sFokSims) { s.Autonomy.IncrementAutonomyDisabled(); sFokStill.Add(s); s.InteractionQueue.CancelAllInteractions(); }
        }

        static void FokBeside(GameObject o, Sim s)
        {
            Vector3 p = s.Position + new Vector3(1.5f, 0f, 0f), f = Vector3.UnitZ;
            if (!GlobalFunctions.FindGoodLocationNearby(o, ref p, ref f)) throw new McpException("setup: no free place beside the first Sim");
            o.SetPosition(p);
        }

        static GameObject FokMake(string name)
        {
            foreach (BuildBuyProduct p in Catalog())
            {
                if ((p.ObjectInstanceName ?? "").IndexOf(name) < 0) continue;
                GameObject g = null;
                try { g = GlobalFunctions.CreateObjectOutOfWorld(p.ProductResourceKey) as GameObject; } catch (Exception) { }
                if (g != null) { sFokMade.Add(g); return g; }
            }
            throw new McpException("setup: no " + name + " in the catalog");
        }

        static void FokSetup()
        {
            sFokCtl = sFokBug = sFokRead = false;
            switch (sFokKind)
            {
                case "dog":
                case "ghost":
                {
                    FokPick(sFokKind == "dog" ? 2 : 3);
                    Sim a = sFokSims[0], b = sFokSims[1];
                    if (sFokKind == "dog")
                    {
                        FokBeside(b, a);
                        SimDescription d = GeneticsPet.MakeRandomPet(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Female, CASAgeGenderFlags.Dog);
                        if (d == null) throw new McpException("setup: the game made no dog (Pets needed)");
                        sFokDog = d;
                        GeneticsPet.AssignRandomTraits(d);
                        foreach (Household h in TownieHomes()) if (h.CanAddSpeciesToHousehold(CASAgeGenderFlags.Dog)) { h.Add(d); break; }
                        Sim dog = d.Household == null ? null : d.Instantiate(a.Position);
                        if (dog == null) throw new McpException("setup: the dog did not come");
                        FokBeside(dog, a);
                        dog.Autonomy.IncrementAutonomyDisabled();
                    }
                    for (int i = 0; i < 3; i++) FokOrder(a, false);
                    FokOrder(b, true);
                    break;
                }
                case "petwatchyield":
                {
                    FokPick(2);
                    Sim a = sFokSims[0], b = sFokSims[1];
                    // EA's watch as the four callers push it, without an end of its own; the second one is the rest of an order
                    sFokWatch = Sim.PointLaughCheer.Singleton.CreateInstance(b, a, new InteractionPriority(InteractionPriorityLevel.UserDirected), true, true);
                    sFokOrdered = Sim.PointLaughCheer.Singleton.CreateInstance(a, b, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                    sFokOrdered.GroupId = sFokOrdered.Id + 1000000000UL;
                    if (!a.InteractionQueue.Add(sFokWatch) || !b.InteractionQueue.Add(sFokOrdered)) throw new McpException("setup: the watch was refused");
                    break;
                }
                case "videowatchnext":
                {
                    FokPick(3);
                    Sim c = sFokSims[2];
                    if (c.Inventory.Find<IPhoneSmart>() == null)
                    {
                        GameObject g = FokMake("PhoneSmart");
                        if (!(g is IPhoneSmart) || !c.Inventory.TryToAdd(g)) throw new McpException("setup: no smart phone (University Life)");
                    }
                    FokOrder(sFokSims[0], false); FokOrder(sFokSims[0], false);
                    FokOrder(sFokSims[1], false); FokOrder(sFokSims[1], true);
                    FokOrder(c, false);
                    break;
                }
                case "rockyield":
                    FokPick(1);
                    break;
                default: throw new McpException("setup: kind dog or ghost");
            }
        }

        static bool FokRuns(InteractionInstance i) { return i != null && i.InstanceActor.InteractionQueue.GetHeadInteraction() == i && i.InstanceActor.InteractionQueue.IsRunning(i, false); }

        static void FokTrigger()
        {
            Sim a = sFokSims[0], b = sFokSims.Count > 1 ? sFokSims[1] : null;
            switch (sFokKind)
            {
                case "dog":
                {
                    Sim dog = sFokDog.CreatedSim;
                    if (FokWaits(a) != 3 || FokWaits(b) != 1) throw new McpException("setup: the test orders are not there");
                    if (dog == null || dog.RoomId != a.RoomId || b.RoomId != a.RoomId || dog.Level != a.Level || b.Level != a.Level || (dog.Position - a.Position).Length() > 5f || (dog.Position - b.Position).Length() > 5f)
                        throw new McpException("setup: dog and Sims are not close together in one room");
                    Type t = typeof(BuffSoakedPet).GetNestedType("ShakeWaterOff", kFokAll);
                    InteractionInstance i = ((InteractionDefinition)t.GetField("Singleton", kFokAll).GetValue(null)).CreateInstance(dog, dog, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, false);
                    t.GetField("AddPuddle", kFokAll).SetValue(i, false);
                    dog.InteractionQueue.CancelAllInteractions();
                    dog.InteractionQueue.AddNext(i);
                    break;
                }
                case "ghost":
                {
                    if (FokWaits(a) != 3 || FokWaits(b) != 1) throw new McpException("setup: the test orders are not there");
                    // the third townie is a ghost for these seconds; EA's own callback is called, as its broadcaster does
                    sFokGhost = sFokSims[2]; sFokWasGhost = sFokGhost.SimDescription.IsGhost; sFokReacted = sFokGhost.SimsReactedToGhost;
                    sFokGhost.SimDescription.IsGhost = true; sFokGhost.SimsReactedToGhost = new List<Sim>();
                    FokCast(sFokGhost);
                    ReactionBroadcaster.BroadcastCallback cb = (ReactionBroadcaster.BroadcastCallback)Delegate.CreateDelegate(typeof(ReactionBroadcaster.BroadcastCallback), typeof(Urnstone).GetMethod("OnReactToGhost", kFokAll));
                    cb(a, sFokCast); cb(b, sFokCast);
                    break;
                }
                case "petwatchyield":
                    if (!FokRuns(sFokWatch) || !FokRuns(sFokOrdered)) throw new McpException("setup: the watches don't run");
                    // counted when the watch starts, that is before the trigger: count from there
                    sFokBase = (int[])sFokBaseAtSetup.Clone();
                    sFokClick = FokOrder(a, false); sFokClick2 = FokOrder(b, false);
                    break;
                case "videowatchnext":
                {
                    Sim c = sFokSims[2];
                    if (FokWaits(a) != 2 || FokWaits(b) != 2 || c.InteractionQueue.RunningInteraction == null) throw new McpException("setup: the test orders are not there");
                    FokCast(c);
                    FokVideo v = (FokVideo)Delegate.CreateDelegate(typeof(FokVideo), c, typeof(Sim).GetMethod("ReactToSmartPhoneVideo", kFokAll));  // bind-ok: Sim.ReactToSmartPhoneVideo is concrete
                    v(a, sFokCast, WatchReactions.WatchAndFeelPositive); v(b, sFokCast, WatchReactions.WatchAndFeelPositive);
                    bool front = a.InteractionQueue.GetNextInteraction() is Sim.GenericWatch, other = b.InteractionQueue.GetNextInteraction() is Sim.GenericWatch;
                    sFokBug = front; sFokCtl = other; sFokRead = true;
                    sFokWhat = "the video stands before the waiting order " + front + ", a Sim with only an own idea waiting watches " + other;
                    break;
                }
                case "rockyield": FokRock(a); break;
            }
        }
        delegate void FokVideo(Sim s, ReactionBroadcaster b, WatchReactions r);
        static int[] sFokBaseAtSetup;

        static void FokCast(Sim s)
        {
            ReactionBroadcasterParams p = (ReactionBroadcasterParams)typeof(UrnstoneHuman).GetField("kReactToGhostBroadcasterParams", kFokAll).GetValue(null);
            sFokCast = new ReactionBroadcaster(s, p, delegate (Sim x, ReactionBroadcaster y) { });
        }

        // The posture's own step for an empty queue, on a posture that nobody sits in; the queue is read in the same moment, nothing runs.
        static void FokRock(Sim a)
        {
            if (!a.InteractionQueue.IsInteractionQueueEmpty()) throw new McpException("setup: the Sim still has something to do");
            RockingChair chair = GlobalFunctions.CreateObjectOutOfWorld(new ResourceKey(0x98D7C2, 0x319E4F1D, 0x70000000)) as RockingChair;
            if (chair != null) sFokMade.Add(chair);
            if (chair == null) throw new McpException("setup: no rocking chair");
            RockingChair.RockingPosture p = (RockingChair.RockingPosture)typeof(RockingChair.RockingPosture).GetConstructor(kFokAll, null, Type.EmptyTypes, null).Invoke(null);
            p.mChair = chair;
            typeof(RockingChair.RockingPosture).GetField("mSim", kFokAll).SetValue(p, a);
            for (int i = 0; i < 60 && a.InteractionQueue.IsInteractionQueueEmpty(); i++)
            {
                try { p.OnInteractionQueueEmpty(); } catch (NullReferenceException) { }  // EA's other half of the coin: getting up, which a standing Sim has no way to
            }
            RockingChair.Rock own = a.InteractionQueue.GetHeadInteraction() as RockingChair.Rock;
            if (own == null) throw new McpException("setup: EA pushed no rocking in 60 tries");
            FokOrder(a, false);
            bool stays = a.InteractionQueue.HasInteraction(own);
            a.InteractionQueue.CancelAllInteractions();
            InteractionInstance ordered = RockingChair.Rock.Singleton.CreateInstance(chair, a, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            a.InteractionQueue.Add(ordered);
            FokOrder(a, false);
            sFokCtl = a.InteractionQueue.HasInteraction(ordered);
            a.InteractionQueue.CancelAllInteractions();
            sFokBug = stays; sFokRead = true;
            sFokWhat = "his own rocking stays before a click " + stays + ", ordered rocking stays " + sFokCtl;
        }

        static void FokRead()
        {
            Sim a = sFokSims[0], b = sFokSims[1];
            if (sFokKind == "petwatchyield")
            {
                bool still = a.InteractionQueue.HasInteraction(sFokWatch), ordered = FokRuns(sFokOrdered) && b.InteractionQueue.HasInteraction(sFokClick2);
                sFokBug = still; sFokCtl = ordered && a.InteractionQueue.HasInteraction(sFokClick) && (still || FokRuns(sFokClick));
                sFokWhat = "the click waits for the watch " + still + ", ordered watching stays " + ordered;
            }
            else
            {
                int kept = FokWaits(a), own = FokWaits(b);
                sFokBug = kept == 0; sFokCtl = own == 0 && (kept == 0 || kept == 3);
                sFokWhat = "(" + sFokKind + ") orders left " + kept + " of 3, own ideas left with the other Sim " + own + " of 1";
            }
            sFokRead = true;
        }

        static void FokUndo()
        {
            if (sFokCast != null) sFokCast.Dispose();
            if (sFokGhost != null && !sFokGhost.HasBeenDestroyed) { sFokGhost.SimDescription.IsGhost = sFokWasGhost; sFokGhost.SimsReactedToGhost = sFokReacted; }
            foreach (Sim s in sFokSims) if (s != null && !s.HasBeenDestroyed) s.InteractionQueue.CancelAllInteractions();
            foreach (Sim s in sFokStill) if (s != null && !s.HasBeenDestroyed) s.Autonomy.DecrementAutonomyDisabled();
            if (sFokDog != null)
            {
                Sim dog = sFokDog.CreatedSim;
                if (dog != null && !dog.HasBeenDestroyed) dog.Destroy();
                if (sFokDog.Household != null) sFokDog.Household.Remove(sFokDog);
                sFokDog.Dispose();
            }
            foreach (GameObject g in sFokMade) if (g != null && !g.HasBeenDestroyed) g.Destroy();
            sFokSims.Clear(); sFokStill.Clear(); sFokMade.Clear();
            sFokDog = null; sFokGhost = null; sFokReacted = null; sFokCast = null; sFokWatch = sFokOrdered = sFokClick = sFokClick2 = null; sFokBase = null; sFokWhat = null;
            sFokBug = sFokCtl = sFokRead = sFokWasGhost = false;
            sFokBaseAtSetup = (AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[] ?? new int[0]).Clone() as int[];
        }
    }
}
