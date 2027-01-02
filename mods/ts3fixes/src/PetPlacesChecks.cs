using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.Pets;
using Sims3.Gameplay.PetSystems;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.SimIFace.RouteDestinations;

namespace Ts3Fixes
{
    // Harness checks of PetPlaces.cs (docs/12783). Each makes its own pet, one of the played family for the time of the test (the tuning refuses strangers), and its own
    // things. Every step runs in a task of its own, and the repro asks again until the answer is there. What is kept over a sleep lies in the static fields.
    // The orders are the game's own, autonomous, from the pet's queue; the pet's own choosing is off so that nothing comes between.
    public static partial class Fixes
    {
        delegate string PplcWork(bool on);

        static SimDescription sPplcPet;
        static readonly List<GameObject> sPplcThings = new List<GameObject>();
        static readonly List<Vector3> sPplcWet = new List<Vector3>();
        static string sPplcSaid = "", sPplcAsked = "";
        static bool sPplcBusy;
        static InteractionInstance sPplcOrder;
        static IRug sPplcRug;
        static DogBall sPplcBall;
        static ResourceKey sPplcBallKey;
        static bool sPplcBallReal, sPplcLeft, sPplcTaken;
        static Vector3 sPplcHit, sPplcFirst;
        static float sPplcClosest;
        static int sPplcRoams, sPplcSmall;

        static object PplcAsk(string sw, int slot, string extra, string what, PplcWork work)
        {
            bool on = ShortcutOn(sw);
            string head = sw + " " + what + " (switch " + (on ? "on" : "off") + "): ", key = sw + what + on;
            if (what == "result")
            {
                int[] c = PatchCounters();
                string sum = head + "would " + slot + "=" + c[slot] + ", done " + (slot + 1) + "=" + c[slot + 1] + ", errors " + (slot + 2) + "=" + c[slot + 2];
                string[] names = extra.Split('/');
                for (int i = 0; i < names.Length; i++) sum += ", " + names[i] + " " + c[slot + 3 + i];
                DiagLine(sum);
                return sum;
            }
            if (sPplcBusy) return head + "running";
            if (sPplcSaid.Length > 0 && sPplcAsked == key) return head + sPplcSaid;
            if (work == null) return head + "make, force, clean or result";
            sPplcBusy = true;
            Simulator.AddObject(new LoopTask(delegate { PplcRun(work, key, head, on); }));
            return head + "running";
        }

        static void PplcRun(PplcWork work, string key, string head, bool on)
        {
            string r = "stopped";
            try { r = work(on); }
            catch (ResetException) { throw; }
            catch (Exception e) { r = "failed: " + e.GetType().Name + " " + e.Message + " " + (e.StackTrace ?? "").Replace("\r", "").Replace("\n", " < "); }
            finally { sPplcSaid = r; sPplcAsked = key; sPplcBusy = false; }
            DiagLine(head + r);
        }

        public static object PetPuddleCheck(string what)
        {
            return PplcAsk("petpuddle", kPplcPuddle, "rested/another than the first/plans without a way/offers refused/searches that left shut rooms out", what,
                what == "roomsold" ? PplcRoomsOld : what == "roomsnew" ? PplcRoomsNew : what == "strayold" ? PplcStrayOld : what == "straynew" ? PplcStrayNew : what == "make" ? PplcMakeCat : what == "force" ? PplcPuddleForce : what == "clean" ? (PplcWork)PplcClean : null);
        }
        public static object PetRugCheck(string what)
        {
            return PplcAsk("petrug", kPplcRug, "not the middle/offers refused", what, what == "make" ? PplcRugMake : what == "force" ? PplcRugForce : what == "clean" ? (PplcWork)PplcClean : null);
        }
        public static object PetCircleCheck(string what)
        {
            return PplcAsk("petcircle", kPplcCircle, "roaming instead", what, what == "make" ? PplcMakeDog : what == "force" ? PplcCircleForce : what == "ball" ? PplcBallProbe : what == "clean" ? (PplcWork)PplcClean : null);
        }
        public static object PetPondCheck(string what)
        {
            return PplcAsk("petpond", kPplcPond, "plans without a way/more of the bank/nowhere/another than the first/offers rested", what,
                what == "make" ? PplcMakeDog : what == "force" ? PplcPondForce : what == "clean" ? (PplcWork)PplcClean : null);
        }

        // ---- shared ----

        static Sim PplcPet() { return sPplcPet == null ? null : sPplcPet.CreatedSim; }
        static float PplcNow() { return SimClock.ElapsedTime(TimeUnit.Minutes); }
        static void PplcTicks(int n) { for (int i = 0; i < n; i++) Simulator.Sleep(0u); }
        static float PplcFlat(Vector3 a, Vector3 b) { float x = a.x - b.x, z = a.z - b.z; return (float)Math.Sqrt(x * x + z * z); }
        static string PplcSay(Vector3 v) { return v.x.ToString("0.0") + " " + v.z.ToString("0.0"); }

        static string PplcMakeCat(bool on) { return PplcMake(CASAgeGenderFlags.Cat); }
        static string PplcMakeDog(bool on) { return PplcMake(CASAgeGenderFlags.Dog); }

        static string PplcMake(CASAgeGenderFlags kind)
        {
            string old = PplcClean(false);
            if (old.IndexOf("failed:", StringComparison.Ordinal) >= 0) return "earlier things " + old + "; ready False";
            if (!GameUtils.IsInstalled(ProductVersion.EP5)) return "needs Pets; ready False";
            Sim a = Sim.ActiveActor;
            if (a == null || a.LotHome == null) return "no played family with a home; ready False";
            sPplcPet = GeneticsPet.MakeRandomPet(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Female, kind);
            if (sPplcPet == null) return "no pet made; ready False";
            sPplcPet.FirstName = "Pola";
            sPplcPet.LastName = "Pplcplace";
            a.Household.Add(sPplcPet);
            Sim s = sPplcPet.Instantiate(a.LotHome.EntryPoint());
            if (s == null) return "no pet placed; ready False";
            s.Autonomy.IncrementAutonomyDisabled();
            PplcTicks(5);
            return "an own " + kind + ", one of the played family " + (s.LotHome == a.LotHome) + "; ready " + (s.LotHome == a.LotHome);
        }

        static string PplcClean(bool on)
        {
            string bad = "";
            int n = sPplcPet == null ? 0 : 1, things = 0;
            foreach (Vector3 v in sPplcWet)
                try { PplcWet(v, false); } catch (ResetException) { throw; } catch (Exception e) { bad += " puddle " + e.GetType().Name; }
            sPplcWet.Clear();
            sPplcNotes.Clear();
            sPplcOldWay = false; sPplcNudge = null; sPplcTask = null;
            try { PplcLetGo(); PplcLocks(); PplcStrayAway(); } catch (ResetException) { throw; } catch (Exception e) { bad += " stray or doors " + e.GetType().Name; }
            if (n == 1)
                try
                {
                    Sim s = sPplcPet.CreatedSim;
                    if (s != null && !s.HasBeenDestroyed) s.InteractionQueue.CancelAllInteractions();
                    if (sPplcPet.Household != null) sPplcPet.Household.Remove(sPplcPet);
                    MovedSims().Remove(sPplcPet.FullName);
                    if (s != null) s.Destroy();
                }
                catch (ResetException) { throw; }
                catch (Exception e) { bad += " pet " + e.GetType().Name; }
            things = PplcAway(ref bad);
            sPplcPet = null; sPplcOrder = null; sPplcRug = null; sPplcBall = null;
            return "cleaned " + n + " test pets and " + things + " things" + (bad == "" ? ", failed 0" : ", failed:" + bad);
        }

        static int PplcAway(ref string bad)
        {
            int n = 0;
            for (int i = sPplcThings.Count - 1; i >= 0; i--)
                try { if (sPplcThings[i] != null && !sPplcThings[i].HasBeenDestroyed) { sPplcThings[i].Destroy(); n++; } }
                catch (ResetException) { throw; }
                catch (Exception e) { bad += " thing " + e.GetType().Name; }
            sPplcThings.Clear();
            return n;
        }

        static bool PplcChair(Vector3 at)
        {
            GameObject o = GlobalFunctions.CreateObjectOutOfWorld("ChairDiningPatioPlastic") as GameObject;
            if (o == null) return false;
            sPplcThings.Add(o);
            o.SetPosition(at);
            o.AddToWorld();
            return true;
        }

        // A ring no cat slips through.
        static bool PplcRing(Vector3 mid)
        {
            bool ok = true;
            for (int i = 0; i < 24; i++) ok &= PplcChair(mid + PplcTo(i * 15f) * 2.2f);
            return ok;
        }

        // A free place outdoors on the lot near a point, no farther off than 1.5 m; Invalid = none.
        static Vector3 PplcSpot(IGameObject o, Lot lot, Vector3 near)
        {
            Vector3 at, facing;
            near.y = World.GetTerrainHeight(near.x, near.z);
            if (!GlobalFunctions.FindGoodLocation(o, new World.FindGoodLocationParams(near), out at, out facing)) return Vector3.Invalid;
            return PplcFlat(at, near) <= 1.5f && World.IsPositionOutside(at) && LotManager.GetLotAtPoint(at) == lot ? at : Vector3.Invalid;
        }

        // Free places outdoors all over the lot, first where the pet is, then around the entry, then around the middle; at least 4 m apart.
        static List<Vector3> PplcLawn(Sim s, Lot lot)
        {
            List<Vector3> list = new List<Vector3>();
            Vector3 entry = lot.EntryPoint(), mid = lot.GetCenterPosition();
            for (int i = 0; i < 158 && list.Count < 24; i++)
            {
                if (i % 20 == 19) Simulator.Sleep(0u);
                Vector3 near = i == 0 ? s.Position : i == 1 ? entry : i < 50 ? entry + PplcTo((i - 2) * 30f) * (3f + 3f * ((i - 2) / 12)) : mid + PplcTo((i - 50) * 30f) * (4f * ((i - 50) / 12));
                Vector3 v = PplcSpot(s, lot, near);
                bool apart = v != Vector3.Invalid;
                for (int k = 0; k < list.Count && apart; k++) if (PplcFlat(v, list[k]) < 4f) apart = false;
                if (apart) list.Add(v);
            }
            return list;
        }

        static void PplcPut(Sim s, Vector3 at)
        {
            s.InteractionQueue.CancelAllInteractions();
            for (float t = PplcNow(); s.InteractionQueue.Count > 0 && PplcNow() - t < 10f; ) Simulator.Sleep(0u);
            // not always the same point: another mod in the test game (NRaas Overwatch) makes a Sim new after many failed plans from one exact point
            int k = sPplcPuts++ % 5;
            Vector3 near = at + new Vector3(k == 1 ? 0.25f : k == 2 ? -0.25f : 0f, 0f, k == 3 ? 0.25f : k == 4 ? -0.25f : 0f);
            s.SetPosition(near);
            PplcTicks(5);
            s.ClearExitReasons();
        }

        static int sPplcPuts;

        static InteractionInstance PplcOwnOrder(Sim s, object singleton)
        {
            return ((InteractionDefinition)singleton).CreateInstance(s, s, new InteractionPriority(InteractionPriorityLevel.High), true, true);
        }

        static bool PplcQueued(Sim s, Type kind)
        {
            foreach (InteractionInstance i in s.InteractionQueue.InteractionList)
                if (kind.IsInstanceOfType(i)) { PplcSee(i as TerrainInteraction); return true; }
            return s.InteractionQueue.HasInteraction(sPplcOrder);
        }

        // the goal of the walk, read from the order that stands in the queue
        static void PplcSee(TerrainInteraction i) { if (i != null && sPplcHit == Vector3.Invalid) sPplcHit = i.Hit.mPoint; }

        // Gives the order and follows it: sPplcHit is the place it chose, sPplcClosest how near the pet came to it. True = it chose a place.
        static bool PplcFollow(Sim s, object singleton, Type kind, float enough)
        {
            sPplcHit = Vector3.Invalid; sPplcClosest = 999f;
            sPplcOrder = PplcOwnOrder(s, singleton);
            sPplcTaken = s.InteractionQueue.Add(sPplcOrder);
            if (!sPplcTaken) return false;
            return PplcWalk(s, kind, enough);
        }

        // The same for an order the game does not queue: a task of its own, as Autonomy.PerformInteraction starts it, with the reason the pet's last order left behind.
        static bool PplcFollowNow(Sim s, object singleton, Type kind, float enough)
        {
            sPplcHit = Vector3.Invalid; sPplcClosest = 999f;
            sPplcOrder = PplcOwnOrder(s, singleton);
            s.AddExitReason(ExitReason.Finished);
            sPplcLeft = s.HasExitReason(ExitReason.Finished) && s.InteractionQueue.Count == 0;
            PplcStart(s, sPplcOrder);
            for (int i = 0; i < 90 && !PplcQueued(s, kind); i++) Simulator.Sleep(0u);   // up to three plans, a tick apart
            return PplcWalk(s, kind, enough);
        }

        static bool PplcWalk(Sim s, Type kind, float enough)
        {
            for (float t = PplcNow(); PplcNow() - t < 40f && PplcQueued(s, kind); )
            {
                if (sPplcHit != Vector3.Invalid) sPplcClosest = Math.Min(sPplcClosest, PplcFlat(s.Position, sPplcHit));
                if (sPplcClosest < enough) break;
                Simulator.Sleep(0u);
            }
            s.InteractionQueue.CancelAllInteractions();
            return sPplcHit != Vector3.Invalid;
        }

        static bool PplcPlan(Sim s, Vector3 at) { return s.CreateRoute().PlanToPoint(at).Succeeded(); }

        // ---- petpuddle: three puddles on the lawn; the first of the game's list is shut in by chairs, the cat stands before the ring ----

        static void PplcWet(Vector3 at, bool wet)
        {
            LotLocation l = default(LotLocation);
            ulong lot = World.GetLotLocation(at, ref l);
            if (lot != 0 && lot != ulong.MaxValue) World.SetPuddle(lot, l, wet);
        }

        static int sPplcNoSpot, sPplcNoPuddle, sPplcNoWay;

        static int PplcLay(Sim s, Lot lot)
        {
            Vector3 mid = s.Position;
            sPplcNoSpot = sPplcNoPuddle = sPplcNoWay = 0;
            for (int i = 0; i < 48 && sPplcWet.Count < 3; i++)
            {
                Vector3 v = PplcSpot(s, lot, mid + PplcTo(i * 30f) * (4f + 4f * (i / 12)));
                if (v == Vector3.Invalid) { sPplcNoSpot++; continue; }
                if (!Terrain.SplashInPuddle.IsPuddleValid(v, false, false)) { sPplcNoPuddle++; continue; }
                if (!PplcPlan(s, v)) { sPplcNoWay++; continue; }
                bool apart = true;
                foreach (Vector3 w in sPplcWet) if (PplcFlat(v, w) < 6f) apart = false;
                if (!apart) continue;
                PplcWet(v, true);
                sPplcWet.Add(v);
            }
            PplcTicks(5);
            return sPplcWet.Count;
        }

        static string PplcPuddleForce(bool on)
        {
            Sim s = PplcPet();
            if (s == null || s.HasBeenDestroyed) return "no pet, make first; verdict: SETUP";
            string bad = "";
            Lot lot = s.LotHome;
            if (PplcOutFires(lot) < 0) return "a fire on the home lot does not go out; verdict: SETUP";
            s.TraitManager.RemoveAllElements();   // a neat or well-behaved pet is not offered a puddle
            foreach (Vector3 v in sPplcWet) PplcWet(v, false);
            sPplcWet.Clear();
            PplcAway(ref bad);
            PplcTicks(5);
            List<Vector3> lawn = PplcLawn(s, lot);
            if (lawn.Count == 0) return "no free place outdoors on the home lot, entry " + PplcSay(lot.EntryPoint()) + ", middle " + PplcSay(lot.GetCenterPosition()) + "; verdict: SETUP";
            int most = 0;
            string why = "";
            for (int i = 0; i < lawn.Count && sPplcWet.Count < 3; i++)
            {
                foreach (Vector3 v in sPplcWet) PplcWet(v, false);
                sPplcWet.Clear();
                PplcPut(s, lawn[i]);
                if (PplcLay(s, lot) > most || why == "") { most = sPplcWet.Count; why = "not free " + sPplcNoSpot + ", no puddle allowed " + sPplcNoPuddle + ", no way " + sPplcNoWay; }
            }
            if (sPplcWet.Count < 3) return "only " + most + " places for a puddle from " + lawn.Count + " starts, at the best one " + why + "; verdict: SETUP";
            List<Vector3> list = PplcPuddles(lot);
            int before = list.Count;
            if (before < 3) return "the game lists " + before + " puddles; verdict: SETUP";
            sPplcFirst = list[0];
            PplcRing(sPplcFirst);
            PplcTicks(10);
            Vector3 stand = Vector3.Invalid;
            for (int i = 0; i < 48 && stand == Vector3.Invalid; i++)
            {
                stand = PplcSpot(s, lot, sPplcFirst + PplcTo(i * 15f) * (i < 24 ? 3.6f : 4.6f));
                if (stand == Vector3.Invalid) continue;
                float far = PplcFlat(stand, sPplcFirst);
                bool good = far >= 2.9f;
                foreach (Vector3 w in list) if (w != sPplcFirst && PplcFlat(stand, w) <= far) good = false;   // the shut one must be the nearest
                if (!good) stand = Vector3.Invalid;
            }
            if (stand == Vector3.Invalid) return "no place to stand before the ring; verdict: SETUP";
            PplcPut(s, stand);
            sPplcNotes.Clear();
            list = PplcPuddles(lot);
            bool still = list.Count > 1 && PplcFlat(list[0], sPplcFirst) < 0.1f, shut = !PplcWayToPuddle(s, sPplcFirst);
            int open = 0, nearer = 0;
            for (int i = 0; i < list.Count && i < 12; i++)
                if (PplcFlat(list[i], sPplcFirst) > 0.1f) { if (PplcWayToPuddle(s, list[i])) open++; if (PplcFlat(list[i], s.Position) < PplcFlat(sPplcFirst, s.Position)) nearer++; }
            string line = list.Count + " puddles, the game's first is shut in " + (still && shut) + ", others with a way " + open + ", nearer than it " + nearer;
            if (!still || !shut || open == 0 || nearer > 0) return line + "; verdict: SETUP";
            object play = PplcSingleton(typeof(Sim).GetNestedType("PlayInPuddle", kPplcAll));
            if (play == null) return line + "; order not found; verdict: SETUP";
            if (!PplcOffered(s, play)) return line + "; not offered before the test (" + PplcAnswer(s, play, InteractionPriorityLevel.Autonomous) + "); verdict: SETUP";
            bool chose = PplcFollowNow(s, play, typeof(Terrain.PetPuddleInteraction), 1.2f), toShut = PplcFlat(sPplcHit, sPplcFirst) < 2f, got = sPplcClosest < 1.2f;
            line += "; a reason of the last order left " + sPplcLeft + "; the cat chose a puddle " + chose + ", the shut one " + (chose && toShut) + ", got there " + got;
            if (!sPplcLeft) return line + "; verdict: SETUP";
            if (lot.IsFireOnLot()) return line + "; a fire broke out; verdict: SETUP";   // the queue refuses the walk near a fire
            if (!chose) return line + (on ? "; verdict: BROKEN" : "; verdict: UNCLEAR");
            // only the shut puddle is left: after one try of the game's own, is it still offered?
            PplcPut(s, stand);
            foreach (Vector3 v in sPplcWet) if (PplcFlat(v, sPplcFirst) > 0.1f) PplcWet(v, false);
            PplcTicks(5);
            sPplcNotes.Clear();
            list = PplcPuddles(lot);
            bool alone = list.Count == 1 && PplcFlat(list[0], sPplcFirst) < 0.1f, before1 = PplcOffered(s, play);
            PplcFollowNow(s, play, typeof(Terrain.PetPuddleInteraction), 1.2f);
            PplcPut(s, stand);
            bool after = PplcOffered(s, play);
            sPplcNotes.Clear();
            line += "; only the shut one left " + alone + ", offered " + before1 + ", after a try without a way still offered " + after;
            if (!alone || !before1) return line + "; verdict: SETUP";
            if (lot.IsFireOnLot()) return line + "; a fire broke out; verdict: SETUP";   // near a fire nothing is offered
            return line + (toShut && !got && after ? "; verdict: BROKEN" : !toShut && got && !after ? "; verdict: FIXED" : on && after ? "; verdict: BROKEN" : "; verdict: UNCLEAR");
        }

        // ---- petpuddle, puddles behind a shut door (roomsold, roomsnew: a cat of the family, a locked room; strayold, straynew: a stray nobody let in) ----
        // "old" runs the first version of the fix (sPplcOldWay): every puddle planned for itself, no mark while a search runs, a note that ends with any puddle.

        sealed class PplcLock { public CommonDoor Door; public CommonDoor.tLock Type; public SimDescription Owner; public int OneWay; }
        static readonly List<PplcLock> sPplcLocks = new List<PplcLock>();
        static SimDescription sPplcStray;
        static Lot sPplcGreeted;
        static bool sPplcWasGreeted;
        static int sPplcTries;                      // failed plans of the test's own pet
        static InteractionInstance sPplcNudge;      // given to the pet right after its next failed plan
        static bool sPplcNudged;                    // the queue took it
        static ImmediateInteractionTask sPplcTask;  // killed right after the next failed plan

        // PplcGoToPuddle calls it after each plan without a way.
        static void PplcTried(Sim s)
        {
            SimDescription d = s.SimDescription;
            if (d == null || (d != sPplcPet && d != sPplcStray)) return;
            sPplcTries++;
            InteractionInstance nudge = sPplcNudge;
            ImmediateInteractionTask task = sPplcTask;
            sPplcNudge = null; sPplcTask = null;
            if (nudge != null) sPplcNudged = s.InteractionQueue.Add(nudge);
            if (task != null) Simulator.DestroyObject(task.ObjectId);
        }

        // The game's tuning may refuse the order to a pet made by hand, so the stray's order runs without the test before it; Run is the same.
        static ImmediateInteractionTask PplcStart(Sim s, InteractionInstance order)
        {
            if (s.SimDescription == sPplcStray) { Simulator.AddObject(new LoopTask(delegate { try { order.RunInteractionWithoutCleanup(); } finally { order.Cleanup(); } })); return null; }
            ImmediateInteractionTask t = new ImmediateInteractionTask(s, order);
            Simulator.AddObject(t);
            return t;
        }

        static void PplcLocks()
        {
            foreach (PplcLock l in sPplcLocks) if (!l.Door.HasBeenDestroyed) l.Door.SetLockTypeAndOwner(l.Type, l.Owner, l.OneWay);
            sPplcLocks.Clear();
        }

        static void PplcLockRoom(Lot lot, int room)
        {
            foreach (CommonDoor d in lot.GetObjects<CommonDoor>())
            {
                int[] sides = d.GetRoomConnections();
                if (sides == null || sides.Length < 2 || (sides[0] != room && sides[1] != room)) continue;
                PplcLock l = new PplcLock();
                l.Door = d; l.Type = d.LockType; l.Owner = d.LockOwner; l.OneWay = d.OneWayRoomDestinationId;
                sPplcLocks.Add(l);
                d.SetLockType(CommonDoor.tLock.Nobody);
            }
        }

        static void PplcStrayAway()
        {
            SimDescription d = sPplcStray;
            sPplcStray = null;
            if (d == null) return;
            Sim s = d.CreatedSim;
            if (Household.PetHousehold != null && sPplcGreeted != null)
            {
                Household.PetHousehold.RemoveGreetedLotForHousehold(sPplcGreeted, s == null ? ObjectGuid.InvalidObjectGuid : s.ObjectId);
                if (sPplcWasGreeted) Household.PetHousehold.AddGreetedLotToHousehold(sPplcGreeted, ObjectGuid.InvalidObjectGuid);
            }
            sPplcGreeted = null;
            if (s != null && !s.HasBeenDestroyed) s.InteractionQueue.CancelAllInteractions();
            PetPoolManager.RemovePet(PetPoolType.StrayCat, d);
            if (d.Household != null) d.Household.Remove(d);
            MovedSims().Remove(d.FullName);
            if (s != null) s.Destroy();
        }

        static void PplcDry()
        {
            foreach (Vector3 v in sPplcWet) PplcWet(v, false);
            sPplcWet.Clear();
        }

        // Everybody else on the lot stays where he is during these two checks. A puddle whose tile holds a thing is none for the game (IsPuddleValid), and a family that
        // talks and plays puts things down, such as the invisible jig of a social; it mops, too. In the run multi-29t one puddle did not count at the end.
        // Sims themselves do not seem to count there: a pet that plays in a puddle stands on it, and the game asks the same question all the time it plays.
        static readonly List<Sim> sPplcHeld = new List<Sim>();
        static string sPplcLost = "", sPplcMoved = "";   // puddles that were gone or taken after a part; what was put right before one

        // Cancels the orders of everybody held, also those who got a new one since, and waits up to so many minutes until they are idle.
        static void PplcHold(Lot lot, float wait)
        {
            foreach (Sim o in lot.GetObjects<Sim>())
            {
                if (o.HasBeenDestroyed || o.SimDescription == null || o.SimDescription == sPplcPet || o.SimDescription == sPplcStray || o.Autonomy == null || o.InteractionQueue == null || sPplcHeld.Contains(o)) continue;
                o.Autonomy.IncrementAutonomyDisabled();
                sPplcHeld.Add(o);
            }
            foreach (Sim o in sPplcHeld) if (PplcBusy(o)) o.InteractionQueue.CancelAllInteractions();
            for (float t = PplcNow(); PplcNow() - t < wait && sPplcHeld.Exists(PplcBusy); ) Simulator.Sleep(0u);
        }

        static bool PplcBusy(Sim o) { return !o.HasBeenDestroyed && o.InteractionQueue != null && o.InteractionQueue.Count > 0; }

        static void PplcLetGo()
        {
            foreach (Sim o in sPplcHeld) if (!o.HasBeenDestroyed && o.Autonomy != null) o.Autonomy.DecrementAutonomyDisabled();
            sPplcHeld.Clear();
        }

        static LotLocation PplcTile(Vector3 at)
        {
            LotLocation l = default(LotLocation);
            World.GetLotLocation(at, ref l);
            return l;
        }

        static string PplcWho(Sim w)
        {
            InteractionInstance does = w.InteractionQueue == null ? null : w.InteractionQueue.GetHeadInteraction();
            return w.FullName + (does == null ? " (idle" : " (" + does.GetType().Name) + (sPplcHeld.Contains(w) ? ", held)" : ")");
        }

        static bool PplcMops(Sim w)
        {
            InteractionInstance does = w.InteractionQueue == null ? null : w.InteractionQueue.GetHeadInteraction();
            return does is Terrain.MopPuddle || does is Sim.MopPuddles;
        }

        static string PplcCut(string r, int most) { return r.Length <= most ? r : r.Substring(0, most) + "..."; }

        // Dries every puddle on the lot that is not one of these; what is left then is rain.
        static void PplcDryOthers(Lot lot, List<Vector3> spots, int[] want)
        {
            foreach (LotLocation l in Terrain.SplashInPuddle.GetNonRainPuddlesOnLot(lot.LotId))
            {
                bool wanted = false, ours = false;
                for (int i = 0; spots != null && i < spots.Count; i++)
                    if (PplcTile(spots[i]) == l) { ours = true; if (Array.IndexOf(want, i) >= 0) wanted = true; }
                if (wanted) continue;
                Sims3.Gameplay.Controllers.PuddleManager.RemovePuddle(lot.LotId, l);
                if (!ours && sPplcMoved.Length < 300) sPplcMoved += " a puddle at " + l.mX + " " + l.mZ + " dried,";
            }
        }

        // What keeps the game from counting one of these puddles; "" = nothing. Names the thing on it and the nearest Sim, or for a dry one who is near or mops.
        static string PplcMissing(Lot lot, List<Vector3> spots, int[] want)
        {
            string r = "";
            foreach (int i in want)
            {
                GameObject blocker;
                if (Terrain.SplashInPuddle.IsPuddleValid(spots[i], true, false, out blocker)) continue;
                r += (r == "" ? "" : ", ") + "puddle " + (i + 1) + " at " + PplcSay(spots[i]);
                r += blocker == null ? " gone" : " taken by " + blocker.GetType().FullName.Replace("Sims3.Gameplay.", "") + " at " + PplcSay(blocker.Position);
                Sim nearest = null;
                foreach (Sim o in lot.GetObjects<Sim>())
                {
                    if (o.HasBeenDestroyed) continue;
                    if (blocker == null && (PplcMops(o) || PplcFlat(o.Position, spots[i]) < 2.5f)) r += ", " + PplcWho(o) + " at " + PplcSay(o.Position);
                    if (nearest == null || PplcFlat(o.Position, spots[i]) < PplcFlat(nearest.Position, spots[i])) nearest = o;
                }
                if (blocker != null && nearest != null) r += ", nearest " + PplcWho(nearest) + " at " + PplcSay(nearest.Position);
            }
            return r;
        }

        // Before a part: the pet stands at its place, exactly these puddles lie on the lot and nothing is on them. "" = ready, else what is wrong.
        static string PplcReady(Sim s, Vector3 stand, Lot lot, List<Vector3> spots, params int[] want)
        {
            string r = "";
            for (int round = 0; round < 8; round++)
            {
                if (lot.IsFireOnLot() && PplcOutFires(lot) < 0) return "a fire does not go out";
                PplcHold(lot, round == 0 ? 1f : 3f);   // the first look stays short, a note of the fix holds only 10 minutes
                PplcPut(s, stand);
                PplcDryOthers(lot, spots, want);
                foreach (int i in want) { PplcWet(spots[i], true); if (!sPplcWet.Contains(spots[i])) sPplcWet.Add(spots[i]); }
                PplcTicks(5);
                r = PplcMissing(lot, spots, want);
                int n = PplcPuddles(lot).Count;
                if (r == "" && n == want.Length) return "";
                if (r == "") r = n + " puddles instead of " + want.Length + ", of rain " + World.GetRainPuddles(lot.LotId).Count;
                PplcTicks(20);
            }
            DiagLine("petpuddle not ready: " + r);
            return PplcCut(r, 600);
        }

        // After a part: notes what is no puddle any more.
        static void PplcAfter(Lot lot, string part, List<Vector3> spots, params int[] want)
        {
            string r = PplcMissing(lot, spots, want);
            if (lot.IsFireOnLot()) r += (r == "" ? "" : ", ") + "a fire";
            if (r == "") return;
            DiagLine("petpuddle after " + part + ": " + r);
            sPplcLost += " after " + part + ": " + r + ";";
        }

        // The end of the answer. Something that went wrong on the lot only counts when the arm did not show what it has to show.
        static string PplcEnd(bool shown, string yes, string no)
        {
            string r = (sPplcMoved == "" ? "" : "; put right:" + sPplcMoved.TrimEnd(',')) + (sPplcLost == "" ? "" : "; missing" + PplcCut(sPplcLost.TrimEnd(';'), 600));   // the log has it in full
            return r + "; verdict: " + (shown ? yes : sPplcLost == "" ? no : "SETUP");
        }

        // Three places for a puddle in one room indoors that answers "door shut" from where the pet stands outdoors; lockIt: the doors of the room are locked first.
        static List<Vector3> PplcIndoor(Sim s, Lot lot, bool lockIt, out Vector3 stand, out string why)
        {
            Dictionary<long, List<Vector3>> rooms = new Dictionary<long, List<Vector3>>();
            int looked = 0;
            stand = Vector3.Invalid;
            foreach (GameObject o in lot.GetObjects<GameObject>())
            {
                if (o is Sim || o.HasBeenDestroyed || o.RoomId <= 0 || looked >= 300) continue;
                if (++looked % 10 == 0) Simulator.Sleep(0u);
                for (int k = 0; k < 4; k++)
                {
                    Vector3 at, facing;
                    if (!GlobalFunctions.FindGoodLocation(s, new World.FindGoodLocationParams(o.Position + PplcTo(k * 90f)), out at, out facing) || World.IsPositionOutside(at)) continue;
                    LotLocation l = PplcPlace(at);
                    if (l.mRoom == 0 || l.mLevel < 0 || LotManager.GetLotAtPoint(at) != lot || !Terrain.SplashInPuddle.IsPuddleValid(at, false, false)) continue;
                    List<Vector3> there;
                    if (!rooms.TryGetValue(PplcRoom(l), out there)) rooms[PplcRoom(l)] = there = new List<Vector3>();
                    bool apart = there.Count < 3;
                    foreach (Vector3 v in there) if (PplcFlat(v, at) < 1.5f) apart = false;
                    if (apart) there.Add(at);
                }
            }
            int big = 0, noStand = 0;
            string other = "";
            foreach (List<Vector3> there in rooms.Values)
            {
                if (there.Count < 3) continue;
                big++;
                stand = Vector3.Invalid;
                for (int i = 0; i < 60 && stand == Vector3.Invalid; i++)
                {
                    stand = PplcSpot(s, lot, there[0] + PplcTo(i * 30f) * (3f + 2f * (i / 12)));
                    if (stand != Vector3.Invalid && PplcPlace(stand).mRoom != 0) stand = Vector3.Invalid;
                }
                if (stand == Vector3.Invalid) { noStand++; continue; }
                if (lockIt) PplcLockRoom(lot, PplcPlace(there[0]).mRoom);
                PplcPut(s, stand);
                int shut = 0;
                foreach (Vector3 v in there)
                {
                    RoutePlanResultType got = PplcPuddlePlan(s, v);
                    if (got == RoutePlanResultType.FailedBecauseDestinationPortalLocked) shut++; else other += " " + got;
                    Simulator.Sleep(0u);
                }
                if (shut == 3) { why = "a room of " + rooms.Count; return there; }
                PplcLocks();
            }
            why = looked + " things indoors, " + rooms.Count + " rooms, with three places " + big + ", no place to stand " + noStand + ", other answers" + other;
            return null;
        }

        // A puddle place on the lawn with a way, farther from the pet than every one of the others, the nearest such; Invalid = none.
        static Vector3 PplcFarLawn(Sim s, Lot lot, List<Vector3> inside)
        {
            float least = 0f, best = 999f;
            Vector3 found = Vector3.Invalid;
            foreach (Vector3 v in inside) least = Math.Max(least, (v - s.Position).Length());
            foreach (Vector3 v in PplcLawn(s, lot))
            {
                float far = (v - s.Position).Length();
                if (far < least + 1f || far >= best || PplcPlace(v).mRoom != 0 || !Terrain.SplashInPuddle.IsPuddleValid(v, false, false) || !PplcWayToPuddle(s, v)) continue;
                best = far; found = v;
            }
            return found;
        }

        // One order from the same place; adds "tries t, went to the lawn g" to the line.
        static bool PplcOnce(Sim s, object play, Vector3 stand, Vector3 lawn, out int tries)
        {
            PplcPut(s, stand);
            sPplcTries = 0;
            bool chose = PplcFollowNow(s, play, typeof(Terrain.PetPuddleInteraction), 1.2f);
            tries = sPplcTries;
            return chose && PplcFlat(sPplcHit, lawn) < 1.5f && sPplcClosest < 1.2f;
        }

        // Two orders in the same tick, as when the game gives a second one while the first still searches.
        static int PplcTwice(Sim s, object play, Vector3 stand)
        {
            PplcPut(s, stand);
            sPplcTries = 0;
            InteractionInstance a = PplcOwnOrder(s, play), b = PplcOwnOrder(s, play);
            PplcStart(s, a);
            PplcStart(s, b);
            // six plans at most, a tick apart; not longer, the note of the first call must still hold in the calls after it, also when the game runs slowly
            float t = PplcNow();
            for (int i = 0; i < 60 && (sPplcOldWay || i < 15 || PplcNow() - t < 2f); i++) Simulator.Sleep(0u);
            s.InteractionQueue.CancelAllInteractions();
            return sPplcTries;
        }

        static InteractionInstance PplcGoHere(Sim s, Vector3 at)
        {
            Terrain.GoHere go = Terrain.GoHere.SameLotSingleton.CreateInstance(Terrain.Singleton, s, new InteractionPriority(InteractionPriorityLevel.High), true, true) as Terrain.GoHere;
            go.Hit = new GameObjectHit(GameObjectHitType.LotTerrain);
            go.Hit.mPoint = at;
            go.SetDestination(at, false);
            return go;
        }

        static string PplcRoomsOld(bool on) { return PplcShutArm(on, true, PplcRoomsForce); }
        static string PplcRoomsNew(bool on) { return PplcShutArm(on, false, PplcRoomsForce); }
        static string PplcStrayOld(bool on) { return PplcShutArm(on, true, PplcStrayForce); }
        static string PplcStrayNew(bool on) { return PplcShutArm(on, false, PplcStrayForce); }

        static string PplcShutArm(bool on, bool old, PplcWork work)
        {
            if (!on) return "needs petpuddle on; verdict: SETUP";
            string bad = "";
            PplcDry();
            PplcAway(ref bad);
            sPplcNotes.Clear();
            sPplcLost = ""; sPplcMoved = "";
            sPplcOldWay = old;
            string again = "";
            try
            {
                for (int i = 0; ; i++)
                {
                    Sim pet = PplcPet();
                    try { return (old ? "first version: " : "now: ") + again + work(old); }
                    catch (NullReferenceException) { if (pet == null || !pet.HasBeenDestroyed) throw; }
                    if (i == 1) return "the pet was made new twice in the middle of the check; verdict: SETUP";
                    again = "(second try, the pet was made new) ";
                    PplcTicks(30);
                    PplcDry();
                    sPplcNotes.Clear();
                    sPplcNudge = null; sPplcTask = null;
                }
            }
            finally { PplcLetGo(); sPplcOldWay = false; sPplcNudge = null; sPplcTask = null; PplcDry(); PplcLocks(); PplcStrayAway(); sPplcNotes.Clear(); }
        }

        static string PplcRoomsForce(bool old)
        {
            Sim s = PplcPet();
            if (s == null || s.HasBeenDestroyed) return "no pet, make first; verdict: SETUP";
            Lot lot = s.LotHome;
            if (PplcOutFires(lot) < 0) return "a fire on the home lot does not go out; verdict: SETUP";
            s.TraitManager.RemoveAllElements();
            PplcHold(lot, 20f);
            PplcDryOthers(lot, null, null);
            PplcTicks(5);
            int had = PplcPuddles(lot).Count;
            if (had > 0) return had + " puddles lie on the lot and do not dry, of rain " + World.GetRainPuddles(lot.LotId).Count + "; verdict: SETUP";
            Vector3 stand;
            string why;
            List<Vector3> spots = PplcIndoor(s, lot, true, out stand, out why);
            if (spots == null) return "no room for it: " + why + "; verdict: SETUP";
            Vector3 lawn = PplcFarLawn(s, lot, spots);
            if (lawn == Vector3.Invalid) return "no place on the lawn farther off than the room; verdict: SETUP";
            spots.Add(lawn);
            object play = PplcSingleton(typeof(Sim).GetNestedType("PlayInPuddle", kPplcAll));
            string bad = PplcReady(s, stand, lot, spots, 0, 1, 2, 3);
            string line = PplcPuddles(lot).Count + " puddles, three in a locked room, one farther off on the lawn";
            if (bad != "") return line + "; " + bad + "; verdict: SETUP";
            if (play == null || !PplcOffered(s, play)) return line + "; order not found or not offered; verdict: SETUP";
            int t1, t4, t5, t6, t7;
            sPplcNotes.Clear();
            bool got1 = PplcOnce(s, play, stand, lawn, out t1);
            PplcAfter(lot, "one order", spots, 0, 1, 2, 3);
            line += "; one order: plans without a way " + t1 + ", went to the lawn " + got1;
            // only two puddles, both in the locked room; then a third one there; then one on the lawn
            bad = PplcReady(s, stand, lot, spots, 0, 1);
            if (bad != "") return line + "; before two orders: " + bad + "; verdict: SETUP";
            sPplcNotes.Clear();
            float began = PplcNow();
            int t2 = PplcTwice(s, play, stand);
            PplcAfter(lot, "two orders", spots, 0, 1);
            bad = PplcReady(s, stand, lot, spots, 0, 1, 2);
            if (bad != "") return line + "; before the new puddle indoors: " + bad + "; verdict: SETUP";
            int t3 = PplcTwice(s, play, stand);
            PplcAfter(lot, "the new puddle indoors", spots, 0, 1, 2);
            bad = PplcReady(s, stand, lot, spots, 0, 1, 2, 3);
            if (bad != "") return line + "; before the new one on the lawn: " + bad + "; verdict: SETUP";
            float took = PplcNow() - began;   // what the first of these orders learned holds for 10 minutes
            bool got4 = PplcOnce(s, play, stand, lawn, out t4);
            PplcAfter(lot, "the new one on the lawn", spots, 0, 1, 2, 3);
            line += "; only the locked room, two orders at once: " + t2 + "; a new puddle in that room, two orders: " + t3 + "; a new one on the lawn: " + t4 + ", went there " + got4;
            if (!old && took > 9f) return line + "; these parts took " + took.ToString("0.0") + " minutes, longer than a note holds; verdict: SETUP";
            // another order between two plans: what was learned stays
            bad = PplcReady(s, stand, lot, spots, 0, 1, 2, 3);
            if (bad != "") return line + "; before the order in between: " + bad + "; verdict: SETUP";
            sPplcNotes.Clear();
            sPplcTries = 0;
            sPplcNudged = false;
            sPplcNudge = PplcGoHere(s, lawn);   // some metres away, so that it is still the head of the queue when the search looks
            string key = PplcPuddleKey(s);
            int sent = PatchCounters()[kPplcPuddle + 1];
            PplcStart(s, PplcOwnOrder(s, play));
            PplcTicks(60);
            bool nudged = sPplcNudged && PatchCounters()[kPplcPuddle + 1] == sent;   // in the queue, and the search ended without a walk of its own
            int first = sPplcTries;
            PplcNote mark = PplcNoteOf(key, lot);
            bool learned = mark != null && mark.Shut != null && !mark.All;
            bool got5 = PplcOnce(s, play, stand, lawn, out t5);
            PplcAfter(lot, "the order in between", spots, 0, 1, 2, 3);
            line += "; another order between two plans " + nudged + " after " + first + ", shut room noted " + learned + ", the next search " + t5 + ", went to the lawn " + got5;
            // an older "no way to any of 2 puddles", then a way to the only one there is, then a second one: the old note must not hold the cat off
            bad = PplcReady(s, stand, lot, spots, 3);
            if (bad != "") return line + "; before the old note: " + bad + "; verdict: SETUP";
            sPplcNotes.Clear();
            mark = PplcNoteDown(PplcPuddleKey(s), lot, false, 120f);   // long enough for the walk
            mark.All = true; mark.Count = 2;
            bool got7 = PplcOnce(s, play, stand, lawn, out t7);
            PplcAfter(lot, "the old note", spots, 3);
            bad = PplcReady(s, stand, lot, spots, 0, 3);   // the note counts two puddles: both must be free
            if (bad != "") return line + "; an old note, went to the lawn " + got7 + "; before the look at it: " + bad + "; verdict: SETUP";
            bool stale = PplcPuddleRests(s);
            line += "; an old note, went to the lawn " + got7 + ", held off by it afterwards " + stale;
            if (old) return line + PplcEnd(!got1 && t1 >= 3 && t2 > 2 && t3 > 0 && !got4 && got7 && stale, "BROKEN", "UNCLEAR");
            bool good = got1 && t1 == 1 && t2 == 1 && t3 == 0 && got4 && t4 == 0 && got7 && t7 == 0 && !stale;
            if (!good) return line + PplcEnd(false, "", "BROKEN");
            if (!nudged) return line + "; the other order was not taken (queue " + sPplcNudged + "); verdict: SETUP";
            if (first != 1 || !learned || !got5 || t5 != 0) return line + PplcEnd(false, "", "BROKEN");
            // a "busy" note that nobody takes back runs out by itself
            PplcPut(s, stand);
            sPplcNotes.Clear();
            PplcNoteDown(PplcBusyKey(s), lot, false, kPplcShort);
            bool rest = PplcPuddleRests(s);
            for (float t = PplcNow(); PplcNow() - t < 11f; ) Simulator.Sleep(0u);
            bool over = !PplcPuddleRests(s);
            line += "; a busy note nobody takes back holds " + rest + ", over after 11 minutes " + over;
            if (!rest || !over) return line + "; verdict: BROKEN";
            // the task is killed while it searches: the pet is free again after 10 minutes at the latest
            bad = PplcReady(s, stand, lot, spots, 0, 1, 2, 3);
            if (bad != "") return line + "; before the kill: " + bad + "; verdict: SETUP";
            sPplcNotes.Clear();
            sPplcTries = 0;
            sent = PatchCounters()[kPplcPuddle + 1];
            sPplcTask = PplcStart(s, PplcOwnOrder(s, play));
            PplcTicks(30);
            if (sPplcTask != null || sPplcTries != 1) return line + "; plans without a way before the kill " + sPplcTries + " instead of 1; verdict: SETUP";
            if (PatchCounters()[kPplcPuddle + 1] != sent || PplcQueued(s, typeof(Terrain.PetPuddleInteraction))) return line + "; kill had no effect; verdict: SETUP";
            bool held = PplcPuddleRests(s);
            for (float t = PplcNow(); PplcNow() - t < 11f; ) Simulator.Sleep(0u);
            bool free = !PplcPuddleRests(s);
            bad = PplcReady(s, stand, lot, spots, 0, 1, 2, 3);
            if (bad != "") return line + "; after the kill: " + bad + "; verdict: SETUP";
            bool got6 = PplcOnce(s, play, stand, lawn, out t6);
            PplcAfter(lot, "the kill", spots, 0, 1, 2, 3);
            line += "; search killed True, held off right after " + held + ", free after 11 minutes " + free + ", went to the lawn " + got6;
            return line + PplcEnd(free && got6, "FIXED", "BROKEN");
        }

        static string PplcStrayForce(bool old)
        {
            Sim a = Sim.ActiveActor;
            if (a == null || a.LotHome == null || Household.PetHousehold == null) return "no played family with a home, or no strays in this game; verdict: SETUP";
            Lot lot = a.LotHome;
            if (PplcOutFires(lot) < 0) return "a fire on the home lot does not go out; verdict: SETUP";
            PplcHold(lot, 20f);
            PplcDryOthers(lot, null, null);
            PplcTicks(5);
            int had = PplcPuddles(lot).Count;
            if (had > 0) return had + " puddles lie on the lot and do not dry, of rain " + World.GetRainPuddles(lot.LotId).Count + "; verdict: SETUP";
            SimDescription d = GeneticsPet.MakeRandomPet(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Female, CASAgeGenderFlags.Cat);
            if (d == null) return "no pet made; verdict: SETUP";
            d.FirstName = "Strella";
            d.LastName = "Pplcplace";
            sPplcStray = d;
            if (!PetPoolManager.AddPet(PetPoolType.StrayCat, d)) return "the town has all its stray cats; verdict: SETUP";
            Sim s = d.Instantiate(lot.EntryPoint());
            if (s == null) return "no stray placed; verdict: SETUP";
            s.Autonomy.IncrementAutonomyDisabled();
            s.TraitManager.RemoveAllElements();
            sPplcWasGreeted = s.IsGreetedOnLot(lot);
            sPplcGreeted = lot;
            if (sPplcWasGreeted) s.RemoveSimGreetedOnLot(lot);
            PplcTicks(5);
            Vector3 stand;
            string why;
            List<Vector3> spots = PplcIndoor(s, lot, false, out stand, out why);
            string line = "a stray " + d.IsStray + ", let in " + s.IsGreetedOnLot(lot);
            if (spots == null || !d.IsStray || s.IsGreetedOnLot(lot)) return line + ", no room for it: " + why + "; verdict: SETUP";
            Vector3 lawn = PplcFarLawn(s, lot, spots);
            if (lawn == Vector3.Invalid) return line + ", no place on the lawn farther off than the room; verdict: SETUP";
            spots.Add(lawn);
            object play = PplcSingleton(typeof(Sim).GetNestedType("PlayInPuddle", kPplcAll));
            if (play == null) return line + "; order not found; verdict: SETUP";
            string bad = PplcReady(s, stand, lot, spots, 0, 1, 2);
            if (bad != "") return line + "; " + bad + "; verdict: SETUP";
            sPplcNotes.Clear();
            bool rest1 = PplcPuddleRests(s), offered = PplcOffered(s, play);
            int t1 = PplcTwice(s, play, stand), t2, t3;
            line += "; three puddles indoors, held off " + rest1 + ", offered " + offered + ", two orders at once: plans without a way " + t1;
            PplcAfter(lot, "two orders", spots, 0, 1, 2);
            bad = PplcReady(s, stand, lot, spots, 0, 1, 2, 3);
            if (bad != "") return line + "; before the one on the lawn: " + bad + "; verdict: SETUP";
            bool rest2 = PplcPuddleRests(s), offered2 = PplcOffered(s, play);
            // our own rule is asked directly, because the tuning may refuse a stray made by hand everywhere
            string offer = (old ? offered : offered2) ? "" : ", offer not tested";
            bool got = PplcOnce(s, play, stand, lawn, out t2);
            PplcAfter(lot, "the one on the lawn", spots, 0, 1, 2, 3);
            line += "; one more on the lawn: held off " + rest2 + ", offered " + offered2 + offer + ", plans " + t2 + ", went there " + got;
            // let in: the puddles indoors count again at once
            bad = PplcReady(s, stand, lot, spots, 0, 1, 2);
            if (bad != "") return line + "; before it is let in: " + bad + "; verdict: SETUP";
            s.GreetSimOnLot(lot);
            PplcTicks(5);
            bool rest3 = PplcPuddleRests(s);
            sPplcTries = 0;
            bool chose = PplcFollowNow(s, play, typeof(Terrain.PetPuddleInteraction), 1.2f);
            t3 = sPplcTries;
            line += "; let in " + s.IsGreetedOnLot(lot) + ": held off " + rest3 + ", chose a puddle " + chose + ", plans without a way " + t3;
            PplcAfter(lot, "it was let in", spots, 0, 1, 2);
            if (old) return line + PplcEnd(!rest1 && t1 > 3 && !got && t2 > 0, "BROKEN", "UNCLEAR");
            return line + PplcEnd(rest1 && !offered && t1 == 0 && !rest2 && got && t2 == 0 && !rest3 && (chose || t3 > 0), "FIXED", "BROKEN");
        }

        static object PplcSingleton(Type t)
        {
            FieldInfo f = t == null ? null : t.GetField("Singleton", kPplcAll);
            return f == null ? null : f.GetValue(null);
        }

        // ---- petrug: an own rug on the lawn, a chair on its middle in place of the table ----

        static float sPplcShare;     // carpet in the cat's room before the rug lay there
        static int sPplcShareRoom;
        static bool sPplcRugCounts;  // seen once in this game: a rug made carpet out of none

        static float PplcCarpetShare(Sim s) { return World.GetInformationAboutRoom(s.LotCurrent.LotId, s.RoomId, eRoomDefinition.PlacementBlocking).roomData.percentageOfCarpetedFloorTiles; }

        static string PplcRugMake(bool on)
        {
            string r = PplcMake(CASAgeGenderFlags.Cat);
            Sim s = PplcPet();
            if (s == null || r.IndexOf("ready True", StringComparison.Ordinal) < 0) return r;
            IRug like = null;
            float size = 0f, side, front;
            foreach (IRug g in Sims3.Gameplay.Queries.GetObjects<IRug>())
            {
                PplcHalf(g, out side, out front);
                float small = Math.Min(side, front);
                if (small > size && small < 2.6f && Math.Max(side, front) < 3.1f) { size = small; like = g; }
            }
            if (like == null || size < 1.2f) return "no rug of 2.4 m or more in the town to take the model from; ready False";
            GameObject rug = GlobalFunctions.CreateObjectOutOfWorld(like.GetResourceKey()) as GameObject;
            if (!(rug is IRug)) { if (rug != null) rug.Destroy(); return "no rug made; ready False"; }
            sPplcThings.Add(rug);
            Vector3 at = Vector3.Invalid;
            for (int i = 0; i < 60 && at == Vector3.Invalid; i++) at = PplcSpot(rug, s.LotHome, s.LotHome.EntryPoint() + PplcTo(i * 30f) * (3f + 3f * (i / 12)));
            if (at == Vector3.Invalid) return "no place for the rug; ready False";
            // the room's share of carpet before the rug, read through the cat standing there, as the fix and the force step read it
            Vector3 from = s.Position;
            PplcPut(s, at);
            sPplcShareRoom = s.RoomId;
            sPplcShare = PplcCarpetShare(s);
            PplcPut(s, from);
            rug.SetPosition(at);
            rug.AddToWorld();
            sPplcRug = (IRug)rug;
            PplcTicks(5);
            return "an own cat and an own rug, half " + size.ToString("0.0") + " m; ready True";
        }

        // Near a fire the game refuses every order below the priority of a fire (InteractionDefinitionUtilities.SpecialCaseTests), so the fires of the pet's lot are put out first.
        // How many were put out; -1 = it still burns after half an hour.
        static int PplcOutFires(Lot lot)
        {
            int n = 0;
            for (float t = PplcNow(); lot.IsFireOnLot(); )
            {
                if (PplcNow() - t > 30f) return -1;
                foreach (Fire f in new List<Fire>(lot.GetObjects<Fire>()))
                    if (!f.HasBeenDestroyed) { f.ExtinguishFire(); n++; }
                PplcTicks(30);
            }
            return n;
        }

        // off: the game's own test of the offer; on: the same call goes through the hook
        static bool PplcOffered(Sim s, object singleton) { return PplcAnswer(s, singleton, InteractionPriorityLevel.Autonomous) == InteractionTestResult.Pass; }

        static InteractionTestResult PplcAnswer(Sim s, object singleton, InteractionPriorityLevel level)
        {
            InteractionDefinition d = (InteractionDefinition)singleton;
            InteractionInstanceParameters p = new InteractionInstanceParameters(new InteractionObjectPair(d, s), s, new InteractionPriority(level), true, true);
            GreyedOutTooltipCallback c = null;
            return d.Test(ref p, ref c);
        }

        static string PplcRugForce(bool on)
        {
            Sim s = PplcPet();
            if (s == null || s.HasBeenDestroyed || sPplcRug == null || sPplcRug.HasBeenDestroyed) return "no cat or no rug, make first; verdict: SETUP";
            int fires = PplcOutFires(s.LotHome);
            if (fires < 0) return "a fire on the home lot does not go out; verdict: SETUP";
            Vector3 mid = sPplcRug.Position;
            float side, front;
            PplcHalf(sPplcRug, out side, out front);
            for (int i = sPplcThings.Count - 1; i >= 0; i--) if (sPplcThings[i] != sPplcRug) { sPplcThings[i].Destroy(); sPplcThings.RemoveAt(i); }
            PplcTicks(5);
            PplcChair(mid);
            PplcTicks(10);
            Vector3 stand = Vector3.Invalid;
            for (int i = 0; i < 24 && stand == Vector3.Invalid; i++)
            {
                stand = PplcSpot(s, s.LotHome, mid + PplcTo(i * 15f) * (Math.Max(side, front) * 1.5f + 1.5f));
                if (stand != Vector3.Invalid && PplcFlat(stand, mid) < Math.Max(side, front)) stand = Vector3.Invalid;
            }
            if (stand == Vector3.Invalid) return "no place to stand by the rug; verdict: SETUP";
            PplcPut(s, stand);
            sPplcNotes.Clear();
            List<IRug> rugs = PplcRugs(s);
            bool mine = rugs != null && rugs.Count == 1 && rugs[0] == sPplcRug, taken = !PplcPlan(s, mid), carpet = PplcCarpet(s);
            bool sameRoom = s.RoomId == sPplcShareRoom;
            if (sameRoom && carpet && sPplcShare <= 0f) sPplcRugCounts = true;
            bool rugCounts = carpet && sPplcRugCounts;   // then the share says nothing about the floor, also when the rug of the last arm still counts
            // The fix and its off counter ask the quick point test, this check asks for a way. Only printed: whether the two say the same.
            Route point = s.CreateRoute();
            bool midFree = point.IsPointRoutable(mid);
            int open = 0, free = 0, both = 0;
            for (int i = 1; i < 9; i++)
            {
                Vector3 at = PplcRugPlace(sPplcRug, i, side, front);
                bool quick = point.IsPointRoutable(at), way = PplcPlan(s, at);
                if (way) open++;
                if (quick) free++;
                if (quick && way) both++;
            }
            string line = "rugs where the cat is " + (rugs == null ? 0 : rugs.Count) + ", the test's own " + mine + ", carpet " + carpet + " (" + PplcCarpetShare(s).ToString("0.###") + ", before the rug " + sPplcShare.ToString("0.###") + ", same room " + sameRoom + "), no way to the middle " + taken + ", a way to the free part " + (open > 0) + "; the quick point test: middle free " + midFree + ", other places free " + free + " of 8, with a way " + open + ", both " + both;
            if (!mine || !sameRoom || !taken || open == 0 || sPplcRugChance == null) return line + "; verdict: SETUP";
            int late = PplcOutFires(s.LotHome);   // one that broke out meanwhile; the pet may have run from it
            if (late != 0) return line + "; a fire broke out, put out " + late + "; verdict: SETUP";
            InteractionTestResult allowed = PplcAnswer(s, Sim.PetPlayOnCarpet.Singleton, InteractionPriorityLevel.High);   // what the queue asks before it takes the order
            sPplcNotes.Clear();
            line += "; fires put out " + fires + ", the game's test of the order " + allowed;
            int ran = PatchCounters()[kPplcRug] + PatchCounters()[kPplcRug + 1];
            // Where there is carpet too the game throws dice between the two (kRugChance). For this one order the rug is sure, in both arms.
            float chance = (float)sPplcRugChance.GetValue(null);
            bool chose;
            try { sPplcRugChance.SetValue(null, 101f); chose = PplcFollow(s, Sim.PetPlayOnCarpet.Singleton, typeof(Terrain.PlayOnCarpetInternal), 0.5f); }
            finally { sPplcRugChance.SetValue(null, chance); }
            bool toMid = PplcFlat(sPplcHit, mid) < 0.1f;
            bool got = sPplcClosest < 0.5f, onRug = PplcFlat(sPplcHit, mid) < (float)Math.Sqrt(side * side + front * front);
            line += "; the cat chose a place on the rug " + (chose && onRug) + ", the middle " + (chose && toMid) + ", got there " + got;
            ran = PatchCounters()[kPplcRug] + PatchCounters()[kPplcRug + 1] - ran;
            if (!chose) return line + "; taken into the queue " + sPplcTaken + ", the order ran " + (ran > 0) + ", the cat is at " + PplcSay(s.Position) + ", the rug at " + PplcSay(mid) + ", fire now " + s.LotHome.IsFireOnLot() + (allowed == InteractionTestResult.Common_OnFire ? "; verdict: SETUP" : "; verdict: UNCLEAR");
            // now the whole rug is covered: is it still offered?
            PplcPut(s, stand);
            for (int i = 1; i < 9; i++) PplcChair(PplcRugPlace(sPplcRug, i, side, front));
            PplcTicks(10);
            int left = 0;
            Route r = s.CreateRoute();
            for (int i = 0; i < 9; i++) if (r.IsPointRoutable(PplcRugPlace(sPplcRug, i, side, front))) left++;
            sPplcNotes.Clear();
            bool offer = PplcOffered(s, Sim.PetPlayOnCarpet.Singleton);
            sPplcNotes.Clear();
            Vector3 soft;
            bool finds = carpet && PplcCarpetPoint(s, out soft);   // only printed: whether the game's search tells a covered rug from carpet
            line += "; rug fully covered " + (left == 0) + ", still offered " + offer + (rugCounts ? " (the rug itself counts as carpet)" : carpet ? " (rightly, for the carpet: the offer is not judged here)" : "") + (carpet ? ", the game's search finds a free place on carpet " + finds : "");
            if (left > 0) return line + "; verdict: SETUP";
            if (s.LotHome.IsFireOnLot()) return line + "; a fire broke out; verdict: SETUP";   // near a fire nothing is offered
            return line + (toMid && !got && offer ? "; verdict: BROKEN" : !toMid && onRug && got && !rugCounts && offer == carpet ? "; verdict: FIXED" : "; verdict: UNCLEAR");
        }

        // ---- petcircle: a dog inside a ring of chairs, in place of a shut room: every point of the game's circle lies beyond it ----

        static GameObject.RunAroundPathLengthTuning PplcSize(string kind)
        {
            return (GameObject.RunAroundPathLengthTuning)typeof(Sim.RunAround).GetField("kPathLengthTuningCircular" + kind, kPplcAll).GetValue(null);
        }

        // How many of the circles asked for have a way, and of the last one: how far its legs reach from the dog, and their length in a straight line.
        static int PplcCircles(Sim s, GameObject.RunAroundPathLengthTuning size, int times, out float reach, out float length)
        {
            int ways = 0;
            reach = length = 0f;
            for (int i = 0; i < times; i++)
            {
                Route r = PplcCircle(s, size);
                Simulator.Sleep(0u);
                if (!PplcHasWay(r)) continue;
                ways++;
                Vector3 last = s.Position;
                float l = 0f;
                for (uint k = 0; k < r.GetNumPaths(); k++)
                {
                    Vector3 end = last;
                    r.GetPathEndPoint(k, ref end);
                    reach = Math.Max(reach, PplcFlat(end, s.Position));
                    l += PplcFlat(end, last);
                    last = end;
                }
                length = ways == 1 ? l : Math.Min(length, l);
            }
            return ways;
        }

        // How many of eight places around the dog, beyond the ring, it has a way to.
        static int PplcOut(Sim s)
        {
            int n = 0;
            for (int i = 0; i < 8; i++) if (PplcPlan(s, s.Position + PplcTo(i * 45f) * 4.3f)) n++;
            return n;
        }

        static Route PplcCircle(Sim s, GameObject.RunAroundPathLengthTuning size)
        {
            return s.CreateCircularPath(size, null, 0uL, 0uL, s.PositionOnFloor, Vector3.Invalid, s.PositionOnFloor, Vector3.Invalid, 1, 0f, false);
        }

        static string PplcCircleForce(bool on)
        {
            Sim s = PplcPet();
            if (s == null || s.HasBeenDestroyed) return "no dog, make first; verdict: SETUP";
            string bad = "";
            List<Vector3> lawn = PplcLawn(s, s.LotHome);
            if (lawn.Count == 0) return "no free place outdoors on the home lot; verdict: SETUP";
            int open = 0, before = 0, outside = 8, tried = 0;
            float reach = 0f, length = 0f;
            for (int i = 0; i < lawn.Count && (before < 4 || outside > 0); i++)
            {
                PplcAway(ref bad);
                PplcTicks(5);
                PplcPut(s, lawn[i]);
                tried++;
                open = PplcOut(s);
                before = open < 4 ? 0 : PplcCircles(s, PplcSize("Dog"), 4, out reach, out length);
                if (before < 4) continue;
                PplcRing(s.Position);
                PplcTicks(10);
                outside = PplcOut(s);
            }
            string line = "place " + tried + " of " + lawn.Count + ": ways out before the ring " + open + " of 8, circles with a way " + before + " of 4; in the ring ways out " + outside;
            if (before < 4 || outside > 0) return line + "; verdict: SETUP";
            bool stands = PplcPlan(s, s.Position);
            int small = sPplcSmall, roams = sPplcRoams, ways = PplcCircles(s, PplcSize("Dog"), 8, out reach, out length);
            small = sPplcSmall - small; roams = sPplcRoams - roams;
            // the same dog with the size of a cat's circle (three points): printed, not judged
            float catReach, catLength;
            int catRoams = sPplcRoams, catWays = PplcCircles(s, PplcSize("Cat"), 4, out catReach, out catLength);
            catRoams = sPplcRoams - catRoams;
            PplcAway(ref bad);
            line += ", a way to its own place " + stands + "; 8 circles there: with a way " + ways + ", half the size " + small + ", roaming " + roams + ", reach " + reach.ToString("0.0") + " m, shortest " + length.ToString("0.0") + " m; of 4 circles of a cat's size (not judged) with a way " + catWays + ", roaming " + catRoams + ", reach " + catReach.ToString("0.0") + " m, shortest " + catLength.ToString("0.0") + " m";
            return line + (ways == 0 ? "; verdict: BROKEN" : on && ways == 8 && small + roams == 8 && reach < 2.3f && length >= 1f ? "; verdict: FIXED" : "; verdict: UNCLEAR");
        }

        // ---- a question, not a check (bodies-1): the walk to the ball as DogBall.Chase plans it, at eight places; after a failure once with the ball ignored, once to the same point ----

        static string PplcBallMake()
        {
            if (sPplcBall != null && !sPplcBall.HasBeenDestroyed) return "";
            if (!sPplcBallReal)
                foreach (DogBall b in Sims3.Gameplay.Queries.GetObjects<DogBall>()) { sPplcBallKey = b.GetResourceKey(); sPplcBallReal = true; break; }
            sPplcBall = (sPplcBallReal ? GlobalFunctions.CreateObjectOutOfWorld(sPplcBallKey) : GlobalFunctions.CreateObjectOutOfWorld("petToyBallPlastic", ProductVersion.EP5, typeof(DogBall).FullName, null)) as DogBall;
            if (sPplcBall == null) return "no ball made";
            sPplcThings.Add(sPplcBall);
            return "";
        }

        static string PplcBallProbe(bool on)
        {
            Sim s = PplcPet();
            if (s == null || s.HasBeenDestroyed) return "no dog, make first; probe not done";
            string no = PplcBallMake();
            if (no != "") return no + "; probe not done";
            List<Vector3> lawn = PplcLawn(s, s.LotHome);
            if (lawn.Count > 0) PplcPut(s, lawn[0]);
            GameObject jig = GlobalFunctions.CreateObjectOutOfWorld("dogBallLargeDogJig", ProductVersion.EP5) as GameObject;
            if (jig == null) return "no jig; probe not done";
            sPplcThings.Add(jig);
            int asked = 0, failed = 0, ignored = 0, point = 0, loud = 0;
            string first = "";
            for (int i = 0; i < 24 && asked < 8; i++)
            {
                Vector3 at = PplcSpot(sPplcBall, s.LotHome, s.Position + PplcTo(i * 45f + i / 8 * 15f) * (6f + 2f * (i / 8))), facing = PplcTo(i * 70f);
                if (at == Vector3.Invalid) continue;
                sPplcBall.SetPosition(at);
                sPplcBall.AddToWorld();
                sPplcBall.SetHiddenFlags(HiddenFlags.Footprint);   // as Chase.Run does before the first walk
                jig.SetPosition(at);
                jig.AddToWorld();
                PplcTicks(2);
                if (!GlobalFunctions.FindGoodLocationNearby(jig, ref at, ref facing, 0f, GlobalFunctions.FindGoodLocationStrategies.SamePosition, FindGoodLocationBooleans.None)) continue;
                jig.SetPosition(at); jig.SetForward(facing);
                sPplcBall.SetPosition(at); sPplcBall.SetForward(facing);
                PplcTicks(2);
                asked++;
                Route a = PplcToBall(s, jig, false);
                if (!a.PlanResult.Succeeded())
                {
                    failed++;
                    bool b = PplcToBall(s, jig, true).PlanResult.Succeeded(), d = PplcPlan(s, jig.GetPositionOfSlot(Slot.RoutingSlot_0));
                    if (b) ignored++;
                    if (d) point++;
                    if (first == "") first = " first failure at " + PplcSay(at) + ": " + a.PlanResult.mType + ", blocker is the ball " + (a.PlanResult.mBlockerObjectId == sPplcBall.ObjectId.Value) + ", the jig " + (a.PlanResult.mBlockerObjectId == jig.ObjectId.Value);
                }
                sPplcBall.SetHiddenFlags(HiddenFlags.Nothing);     // as ChaseBallLoop does before the next walks
                PplcTicks(2);
                if (!PplcToBall(s, jig, false).PlanResult.Succeeded()) loud++;
            }
            string bad = "";
            PplcAway(ref bad);
            sPplcBall = null;
            return "ball " + (sPplcBallReal ? "of the game's model" : "on a toy's model") + ", places " + asked + ", no way " + failed + ", of these a way with the ball ignored " + ignored + ", to the same point " + point
                + "; with the ball's footprint on no way " + loud + ";" + first + " probe done";
        }

        static Route PplcToBall(Sim s, GameObject jig, bool ignoreBall)
        {
            Route r = s.CreateRoute();
            r.AddObjectToIgnoreForRoute(jig.ObjectId);
            if (ignoreBall) r.AddObjectToIgnoreForRoute(sPplcBall.ObjectId);
            r.PlanToSlot(jig, Slot.RoutingSlot_0);
            return r;
        }

        // ---- petpond: a dog by the water of a community lot, the six places the game tries all taken by chairs ----

        // The community lot with water and, if there is one, more than one spot. said: how many spots the call gives.
        static Lot PplcPondLot(out Vector3[] spots, out string said)
        {
            Lot found = null;
            spots = null;
            int lots = 0;
            string counts = "";
            foreach (Lot l in LotManager.AllLots)
            {
                Vector3[] at;
                if (l == null || l.IsWorldLot || !World.FindPondRepresentativePositions(l.LotId, out at) || at == null || at.Length == 0) continue;
                GameObjectHitType kind = InteractionInstance.CreateFakeGameObjectHit(at[0]).mType;
                lots++;
                if (lots <= 8) counts += (counts == "" ? "" : ", ") + at.Length + (kind == GameObjectHitType.WaterPond ? " pond" : kind == GameObjectHitType.WaterSea ? " sea" : " dry");
                if (!l.IsCommunityLot || kind != GameObjectHitType.WaterPond && kind != GameObjectHitType.WaterSea) continue;
                if (found == null || at.Length > spots.Length) { found = l; spots = at; }
            }
            said = "lots with water " + lots + ", spots per lot: " + counts;
            return found;
        }

        // Chairs on the places the game would try; again until its list no longer changes.
        static int PplcTakeBank(Sim s, Vector3 spot)
        {
            int n = 0;
            for (int round = 0; round < 4; round++)
            {
                Vector3[] at;
                Quaternion[] facing;
                if (!World.FindPlacesOnShoreline(s.Proxy, spot, 6u, false, out at, out facing) || at == null) break;
                int added = 0;
                foreach (Vector3 v in at)
                {
                    bool have = false;
                    foreach (GameObject o in sPplcThings) if (PplcFlat(o.Position, v) < 0.2f) have = true;
                    if (!have && PplcChair(v)) added++;
                }
                n += added;
                PplcTicks(10);
                if (added == 0) break;
            }
            return n;
        }

        static string PplcPondForce(bool on)
        {
            Sim s = PplcPet();
            if (s == null || s.HasBeenDestroyed) return "no dog, make first; verdict: SETUP";
            string bad = "", said;
            PplcAway(ref bad);
            Vector3[] spots;
            Lot lot = PplcPondLot(out spots, out said);
            if (lot == null) return said + "; no community lot with water; verdict: SETUP";
            Vector3[] bank;
            Quaternion[] facing;
            GameObjectHitType kind = InteractionInstance.CreateFakeGameObjectHit(spots[0]).mType;
            if (kind == GameObjectHitType.WaterPond && !Sims3.Gameplay.Pools.PondManager.ArePondsLiquid()) return said + "; the ponds are frozen; verdict: SETUP";
            if (!World.FindPlacesOnShoreline(s.Proxy, spots[0], 6u, false, out bank, out facing) || bank == null || bank.Length == 0) return said + "; no bank at the first spot; verdict: SETUP";
            Vector3 stand = Vector3.Invalid;
            for (int i = 0; i < 48 && stand == Vector3.Invalid; i++)
            {
                stand = PplcSpot(s, lot, bank[0] + PplcTo(i * 15f) * (i < 24 ? 5f : 8f));
                if (stand != Vector3.Invalid && World.IsSimNearShoreline(s.Proxy, stand)) stand = Vector3.Invalid;
            }
            if (stand == Vector3.Invalid) return said + "; no place to stand by the water; verdict: SETUP";
            PplcPut(s, stand);
            for (float t = PplcNow(); s.LotCurrent != lot && PplcNow() - t < 5f; ) Simulator.Sleep(0u);
            if (s.LotCurrent != lot) return said + "; the dog is not on the lot; verdict: SETUP";
            int chairs = PplcTakeBank(s, spots[0]);
            sPplcNotes.Clear();
            Route game = PplcBank(s, spots[0], 6u), more = PplcBank(s, spots[0], 24u);
            bool shut = game == null || !game.Plan().Succeeded(), wide = more != null && more.Plan().Succeeded(), other = false;
            for (int i = 1; i < spots.Length && i < 6 && !other; i++) { Route r = PplcBank(s, spots[i], 6u); other = r != null && r.Plan().Succeeded(); }
            object drink = Sim.DrinkFromPondAutonomously.Singleton;
            bool offer = PplcOffered(s, drink), nearAlready = World.IsSimNearShoreline(s.Proxy, spots[0]);
            string line = said + "; this lot " + spots.Length + ", chairs " + chairs + ", the game's six places shut " + shut + ", a way to more of the bank " + wide + ", to another spot " + other + ", offered " + offer;
            if (!shut || !wide && !other || !offer || nearAlready) return line + (nearAlready ? ", already at the water" : "") + "; verdict: SETUP";
            int[] c = PatchCounters();
            int was = c[kPplcPond + 1], failedBefore = c[kPplcPond];
            bool drinks = false;
            Vector3 from = s.Position;
            sPplcHit = Vector3.Invalid;
            sPplcOrder = PplcOwnOrder(s, drink);
            bool added = s.InteractionQueue.Add(sPplcOrder);
            for (float t = PplcNow(); added && PplcNow() - t < 60f && PplcQueued(s, typeof(Terrain.DrinkFromPond)); )
            {
                // at the water: the drinking itself has begun (its stage is set after the walk)
                InteractionInstance now = s.CurrentInteraction;
                if (now is Terrain.DrinkFromPond && now.GetStages() != null && now.GetStages().Count > 0) { drinks = true; break; }
                Simulator.Sleep(0u);
            }
            float went = PplcFlat(from, s.Position);
            PplcPut(s, stand);
            line += "; the dog drinks " + drinks + " (walked " + went.ToString("0.0") + " m)";
            // a lot where this dog found nothing is not offered to it again; the note is made here by hand, the offer is the game's own test
            PplcNoteDown(PplcPondKey(s), lot, false, kPplcLong);
            bool rests = !PplcOffered(s, drink);
            sPplcNotes.Clear();
            bool again = PplcOffered(s, drink);
            line += ", after a day without a way not offered " + rests + ", offered again later " + again;
            PplcAway(ref bad);
            Vector3 door = PplcSpot(s, s.LotHome, s.LotHome.EntryPoint());
            if (door != Vector3.Invalid) PplcPut(s, door);
            if (!again) return line + "; verdict: UNCLEAR";
            return line + (!drinks && !rests && c[kPplcPond] > failedBefore ? "; verdict: BROKEN" : drinks && rests && c[kPplcPond + 1] > was ? "; verdict: FIXED" : "; verdict: UNCLEAR");
        }
    }
}
