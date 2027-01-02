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
using Sims3.Gameplay.Objects.Pets;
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
        static bool sPplcBallReal, sPplcLeft;
        static Vector3 sPplcHit, sPplcFirst;
        static float sPplcClosest;
        static int sPplcRoams;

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
            return PplcAsk("petpuddle", kPplcPuddle, "rested/another than the first/plans without a way/offers refused", what, what == "make" ? PplcMakeCat : what == "force" ? PplcPuddleForce : what == "clean" ? (PplcWork)PplcClean : null);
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

        static void PplcPut(Sim s, Vector3 at)
        {
            s.InteractionQueue.CancelAllInteractions();
            for (float t = PplcNow(); s.InteractionQueue.Count > 0 && PplcNow() - t < 10f; ) Simulator.Sleep(0u);
            s.SetPosition(at);
            PplcTicks(5);
            s.ClearExitReasons();
        }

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
            if (!s.InteractionQueue.Add(sPplcOrder)) return false;
            return PplcWalk(s, kind, enough);
        }

        // The same for an order the game does not queue: a task of its own, as Autonomy.PerformInteraction starts it, with the reason the pet's last order left behind.
        static bool PplcFollowNow(Sim s, object singleton, Type kind, float enough)
        {
            sPplcHit = Vector3.Invalid; sPplcClosest = 999f;
            sPplcOrder = PplcOwnOrder(s, singleton);
            s.AddExitReason(ExitReason.Finished);
            sPplcLeft = s.HasExitReason(ExitReason.Finished) && s.InteractionQueue.Count == 0;
            Simulator.AddObject(new ImmediateInteractionTask(s, sPplcOrder));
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

        static int PplcLay(Sim s, Lot lot)
        {
            Vector3 mid = s.Position;
            for (int i = 0; i < 48 && sPplcWet.Count < 3; i++)
            {
                Vector3 v = PplcSpot(s, lot, mid + PplcTo(i * 30f) * (4f + 4f * (i / 12)));
                if (v == Vector3.Invalid || !Terrain.SplashInPuddle.IsPuddleValid(v, false, false) || !PplcPlan(s, v)) continue;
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
            s.TraitManager.RemoveAllElements();   // a neat or well-behaved pet is not offered a puddle
            foreach (Vector3 v in sPplcWet) PplcWet(v, false);
            sPplcWet.Clear();
            PplcAway(ref bad);
            PplcTicks(5);
            if (PplcSpot(s, lot, s.Position) == Vector3.Invalid || s.LotCurrent != lot)
            {
                Vector3 door = PplcSpot(s, lot, lot.EntryPoint());
                if (door == Vector3.Invalid) return "no free place at the entry of the home lot; verdict: SETUP";
                PplcPut(s, door);
            }
            if (PplcLay(s, lot) < 3) return "only " + sPplcWet.Count + " places for a puddle; verdict: SETUP";
            List<Vector3> list = PplcPuddles(lot);
            int before = list.Count;
            if (before < 3) return "the game lists " + before + " puddles; verdict: SETUP";
            sPplcFirst = list[0];
            PplcRing(sPplcFirst);
            PplcTicks(10);
            Vector3 stand = Vector3.Invalid;
            for (int i = 0; i < 24 && stand == Vector3.Invalid; i++)
            {
                stand = PplcSpot(s, lot, sPplcFirst + PplcTo(i * 15f) * 3.6f);
                if (stand != Vector3.Invalid && PplcFlat(stand, sPplcFirst) < 2.9f) stand = Vector3.Invalid;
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
            if (!PplcOffered(s, play)) return line + "; not offered before the test; verdict: SETUP";
            bool chose = PplcFollowNow(s, play, typeof(Terrain.PetPuddleInteraction), 1.2f), toShut = PplcFlat(sPplcHit, sPplcFirst) < 2f, got = sPplcClosest < 1.2f;
            line += "; a reason of the last order left " + sPplcLeft + "; the cat chose a puddle " + chose + ", the shut one " + (chose && toShut) + ", got there " + got;
            if (!sPplcLeft) return line + "; verdict: SETUP";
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
            return line + (toShut && !got && after ? "; verdict: BROKEN" : !toShut && got && !after ? "; verdict: FIXED" : on && after ? "; verdict: BROKEN" : "; verdict: UNCLEAR");
        }

        static object PplcSingleton(Type t)
        {
            FieldInfo f = t == null ? null : t.GetField("Singleton", kPplcAll);
            return f == null ? null : f.GetValue(null);
        }

        // ---- petrug: an own rug on the lawn, a chair on its middle in place of the table ----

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
            rug.SetPosition(at);
            rug.AddToWorld();
            sPplcRug = (IRug)rug;
            PplcTicks(5);
            return "an own cat and an own rug, half " + size.ToString("0.0") + " m; ready True";
        }

        // off: the game's own test of the offer; on: the same call goes through the hook
        static bool PplcOffered(Sim s, object singleton)
        {
            InteractionDefinition d = (InteractionDefinition)singleton;
            InteractionInstanceParameters p = new InteractionInstanceParameters(new InteractionObjectPair(d, s), s, new InteractionPriority(InteractionPriorityLevel.Autonomous), true, true);
            GreyedOutTooltipCallback c = null;
            return d.Test(ref p, ref c) == InteractionTestResult.Pass;
        }

        static string PplcRugForce(bool on)
        {
            Sim s = PplcPet();
            if (s == null || s.HasBeenDestroyed || sPplcRug == null || sPplcRug.HasBeenDestroyed) return "no cat or no rug, make first; verdict: SETUP";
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
            int open = 0;
            for (int i = 1; i < 9; i++) if (PplcPlan(s, PplcRugPlace(sPplcRug, i, side, front))) open++;
            string line = "rugs where the cat is " + (rugs == null ? 0 : rugs.Count) + ", the test's own " + mine + ", carpet " + carpet + ", no way to the middle " + taken + ", a way to the free part " + (open > 0);
            if (!mine || !taken || carpet || open == 0) return line + "; verdict: SETUP";
            bool chose = PplcFollow(s, Sim.PetPlayOnCarpet.Singleton, typeof(Terrain.PlayOnCarpetInternal), 0.5f), toMid = PplcFlat(sPplcHit, mid) < 0.1f;
            bool got = sPplcClosest < 0.5f, onRug = PplcFlat(sPplcHit, mid) < (float)Math.Sqrt(side * side + front * front);
            line += "; the cat chose a place on the rug " + (chose && onRug) + ", the middle " + (chose && toMid) + ", got there " + got;
            if (!chose) return line + "; verdict: UNCLEAR";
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
            line += "; rug fully covered " + (left == 0) + ", still offered " + offer;
            if (left > 0) return line + "; verdict: SETUP";
            return line + (toMid && !got && offer ? "; verdict: BROKEN" : !toMid && onRug && got && !offer ? "; verdict: FIXED" : "; verdict: UNCLEAR");
        }

        // ---- petcircle: a place on the home lot where one side is open and another leads off the lot or into the house ----

        static GameObject.RunAroundPathLengthTuning PplcDogCircle()
        {
            return (GameObject.RunAroundPathLengthTuning)typeof(Sim.RunAround).GetField("kPathLengthTuningCircularDog", kPplcAll).GetValue(null);
        }

        // Best and worst side at a place, and how many sides are bad (at most one point of the circle in the same room).
        static int PplcSides(Lot lot, Vector3 at, out int best)
        {
            int points, bad = 0;
            float step, radius = PplcRadius(PplcDogCircle(), out points, out step);
            LotLocation here = default(LotLocation);
            best = 0;
            if (World.GetLotLocation(at, ref here) != lot.LotId) return 0;
            for (int i = 0; i < 4; i++)
            {
                int n = PplcGood(lot, at, here.mRoom, i, radius, points, step);
                if (n > best) best = n;
                if (n <= 1) bad++;
            }
            return bad;
        }

        // The ends of the legs of a route that lie off the lot or in another room than the dog.
        static int PplcOutside(Sim s, Route r)
        {
            LotLocation here = default(LotLocation), l = default(LotLocation);
            World.GetLotLocation(s.Position, ref here);
            int n = 0;
            for (uint i = 0; i < r.GetNumPaths() && i < 6; i++)
            {
                Vector3 end = Vector3.Zero;
                r.GetPathEndPoint(i, ref end);
                if (World.GetLotLocation(end, ref l) != s.LotCurrent.LotId || l.mRoom != here.mRoom) n++;
            }
            return n;
        }

        static Route PplcCircle(Sim s)
        {
            return s.CreateCircularPath(PplcDogCircle(), null, 0uL, 0uL, s.PositionOnFloor, Vector3.Invalid, s.PositionOnFloor, Vector3.Invalid, 1, 0f, false);
        }

        // A place indoors where every side has fewer than 3 points.
        static Vector3 PplcSmallRoom(Sim s)
        {
            int asked = 0;
            foreach (GameObject o in s.LotHome.GetObjects<GameObject>())
            {
                if (asked > 80) break;
                if (o is Sim || o.RoomId <= 0 || o.InInventory || o.Level < 0) continue;
                Vector3 at, facing;
                int best;
                asked++;
                if (!GlobalFunctions.FindGoodLocation(s, new World.FindGoodLocationParams(o.PositionOnFloor), out at, out facing) || PplcFlat(at, o.Position) > 1.5f || Math.Abs(at.y - o.PositionOnFloor.y) > 0.5f) continue;
                LotLocation l = default(LotLocation);
                if (World.GetLotLocation(at, ref l) != s.LotHome.LotId || l.mRoom != o.RoomId || World.IsPositionOutside(at)) continue;
                PplcSides(s.LotHome, at, out best);
                if (best < kPplcGoodMin) return at;
            }
            return Vector3.Invalid;
        }

        static string PplcCircleForce(bool on)
        {
            Sim s = PplcPet();
            if (s == null || s.HasBeenDestroyed) return "no dog, make first; verdict: SETUP";
            Lot lot = s.LotHome;
            Vector3 mid = lot.GetCenterPosition(), place = Vector3.Invalid;
            int most = 0, best;
            for (int i = 0; i < 900 && most < 3; i++)
            {
                if (i % 30 == 29) Simulator.Sleep(0u);
                Vector3 v = mid + new Vector3((i % 30 - 15) * 2f, 0f, (i / 30 - 15) * 2f);
                v.y = World.GetTerrainHeight(v.x, v.z);
                if (!World.IsPositionOutside(v) || LotManager.GetLotAtPoint(v) != lot) continue;
                int bad = PplcSides(lot, v, out best);
                if (best < 5 || bad <= most) continue;
                Vector3 at = PplcSpot(s, lot, v);
                if (at == Vector3.Invalid || (bad = PplcSides(lot, at, out best)) <= most || best < 5) continue;
                most = bad; place = at;
            }
            if (place == Vector3.Invalid) return "no place on the home lot with an open and a shut side; verdict: SETUP";
            PplcPut(s, place);
            int wrong = 0, none = 0, fine = 0;
            for (int i = 0; i < 12; i++)
            {
                Route r = PplcCircle(s);
                if (r == null || !r.PlanResult.Succeeded()) none++;
                else if (PplcOutside(s, r) >= 2) wrong++;
                else fine++;
                Simulator.Sleep(0u);
            }
            string line = "sides that lead off " + most + " of 4; 12 circles: through walls or off the lot " + (wrong > 0 ? "some" : "none") + " (" + wrong + "), no way " + none + ", fine " + fine;
            Vector3 room = PplcSmallRoom(s);
            string small = "no small room";
            bool roamed = true;
            if (room != Vector3.Invalid)
            {
                PplcPut(s, room);
                int was = sPplcRoams, way = 0;
                for (int i = 0; i < 4; i++) { Route r = PplcCircle(s); if (r != null && r.PlanResult.Succeeded()) way++; Simulator.Sleep(0u); }
                roamed = sPplcRoams - was == 4;
                small = "small room at " + PplcSay(room) + ": roaming instead " + roamed + ", ways found " + way + " of 4";
                Vector3 door = PplcSpot(s, lot, lot.EntryPoint());
                if (door != Vector3.Invalid) PplcPut(s, door);
            }
            line += "; " + small;
            return line + (!on && wrong > 0 ? "; verdict: BROKEN" : on && wrong == 0 && fine >= 9 && roamed ? "; verdict: FIXED" : on && wrong > 1 ? "; verdict: BROKEN" : "; verdict: UNCLEAR");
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
            Vector3 door = PplcSpot(s, s.LotHome, s.LotHome.EntryPoint());
            if (door != Vector3.Invalid) PplcPut(s, door);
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
