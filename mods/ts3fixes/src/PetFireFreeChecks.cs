using System;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.UI;

namespace Ts3Fixes
{
    // Harness check of PetFireFree.cs (docs/12796), on the frame of PetsAndFireChecks.cs: own dogs and a quiet test flame on a lot where nobody is, put out at the start of "make" and in "clean".
    public static partial class Fixes
    {
        // What a dog chooses by itself to relieve itself outdoors. Sim.DogPeeStart is the other way in: the order of the player and of a dog in distress, which the game's tuning
        // never lets a dog choose by itself. Both, and the place indoors, exist only with the bladder at -40 or lower.
        static InteractionDefinition PffPee() { return Sim.DogPee.PeeOutdoorSingleton; }

        // The game's own test of an order: "yes", "fire" or the other reason. byItself: the dog chooses it; else it is told to, like a dog in distress.
        static string PffAsk(InteractionDefinition d, Sim dog, IGameObject target, bool byItself)
        {
            InteractionObjectPair pair = new InteractionObjectPair(d, target);
            InteractionInstanceParameters p = byItself ? new InteractionInstanceParameters(pair, dog, new InteractionPriority(InteractionPriorityLevel.Autonomous),
                AutonomySearchType.Generic, InteractionFlags.Autonomous, new GameObjectHit(GameObjectHitType.Object), null, false)
                : new InteractionInstanceParameters(pair, dog, new InteractionPriority(InteractionPriorityLevel.High), false, false);
            GreyedOutTooltipCallback cb = null;
            InteractionTestResult r = d.Test(ref p, ref cb);
            return r == InteractionTestResult.Common_OnFire ? "fire" : r == InteractionTestResult.Pass || r == InteractionTestResult.PassWithoutCustomTest ? "yes" : r.ToString();
        }

        // The priority the game gives to a follow-up order that must run.
        static InteractionPriorityLevel PffNext(Sim dog)
        {
            InteractionInstance i = PffPee().CreateInstance(dog, dog, new InteractionPriority(InteractionPriorityLevel.Autonomous), true, true);
            i.SetAsContinuation(null, null, true, false);
            return i.GetPriority().Level;
        }

        // Relieve itself by choice and when told to, company, a place indoors. Asked with a full bladder and without a pause, so the answer is about the fire.
        static string[] PffAskAll(Sim dog, Sim mate)
        {
            dog.Motives.SetValue(CommodityKind.Bladder, -60f);
            return new string[] { PffAsk(PffPee(), dog, dog, true), PffAsk((InteractionDefinition)Sim.DogPeeStart.Singleton, dog, dog, false),
                PffAsk(Sim.SocializeWith.Singleton, dog, mate, true), PffAsk(Sim.DogPee.PeeIndoorSingleton, dog, dog, true) };
        }

        static void PffIdle(Sim dog)
        {
            dog.InteractionQueue.CancelAllInteractions();
            for (int i = 0; i < 60 && !sPafStop && dog.InteractionQueue.Count > 0; i++) Simulator.Sleep(10);
        }

        // The game moves the needs of a Sim it counts as out of sight only when that Sim chooses by itself (SimUpdate.Simulate), which a test Sim never does: its bladder stood still
        // whatever it did (second game run). A pet of the player's family always counts as seen; so does the test dog from here on.
        static bool PffSeen(Sim dog)
        {
            System.Reflection.FieldInfo asked = typeof(Autonomy).GetField("mLODCheckTick", kInstAll);
            if (asked == null) return false;
            asked.SetValue(dog.Autonomy, long.MaxValue / 2);  // the game does not work it out again
            dog.Autonomy.SetIsHighAutonomyLOD(true);
            return dog.Autonomy.IsRunningHighLODSimulation;
        }

        // A full bladder and a real order, until it is over; the bladder afterwards. said: how it went. whole: the dog relieved itself to the end.
        // The order takes 10 sim-minutes and fills 16 points in each. The needs move in steps of a good minute, so a whole order can stop a little short of 100: 60 is asked, and the time.
        // The exit reason does not count: it is read every 10 ticks only and can be gone by then.
        static float PffDo(Sim dog, InteractionInstance order, out bool whole, out string said)
        {
            dog.Motives.SetValue(CommodityKind.Bladder, -60f);
            Vector3 was = dog.Position;
            long from = SimClock.CurrentTicks;
            ExitReason why = ExitReason.None;
            bool ran = false, taken = dog.InteractionQueue.AddNext(order);
            for (int i = 0; i < 120 && taken && !sPafStop && dog.InteractionQueue.Count > 0; i++)
            {
                Simulator.Sleep(10);
                ran |= dog.CurrentInteraction is Sim.DogPee;
                if (dog.ExitReason != ExitReason.None) why = dog.ExitReason;
            }
            float now = dog.Motives.GetValue(CommodityKind.Bladder), took = SimClock.ConvertFromTicks(SimClock.CurrentTicks - from, TimeUnit.Minutes);
            bool over = dog.InteractionQueue.Count == 0;
            whole = ran && over && took >= 3f && now >= 60f;
            said = "bladder -60 to " + now.ToString("0") + (!taken ? " (refused)" : " (" + (ran ? "ran" : "did not run") + ", " + (over ? "over" : "not over") + " after "
                + took.ToString("0") + " min, exit " + why + ", " + PafFlat(was, dog.Position).ToString("0") + " m)");
            PffIdle(dog);
            return now;
        }

        // What the dog's own search finds for a full bladder on this lot, through the game's real branch for free will. For the report only. It pushes no order.
        static string PffChoice(Sim dog)
        {
            try
            {
                dog.Motives.SetValue(CommodityKind.Bladder, -60f);
                long tick = SimClock.CurrentTicks;
                for (int i = 0; i < 30 && !sPafStop && SimClock.CurrentTicks == tick; i++) Simulator.Sleep(5);  // needs are kept for one tick of the game clock
                InteractionInstance i2 = dog.Autonomy.FindBestActionForCommodityOnLot(CommodityKind.Bladder, dog.LotCurrent, AutonomySearchType.Generic);
                return i2 == null ? "nothing" : i2.InteractionDefinition.GetType().Name;
            }
            catch (ResetException) { throw; }
            catch (Exception e) { return "failed " + e.GetType().Name; }
            finally { dog.Motives.SetValue(CommodityKind.Bladder, 100f); }  // or the distress of a full bladder could disturb what comes after
        }

        static Vector3 sPffOther;  // a place for the second dog, where the planned way leads past the flame
        static string sPffPast = "";  // the last such way looked at

        // How close to the flame does the planned way from one dog to the other come? Measured here, not by the fix; like there, the dog and its bed are no obstacle. -1 = no way, or it does not end there.
        static float PffNearest(Sim a, Sim b)
        {
            Route r = a.CreateRoute();
            try
            {
                IGameObject bed = PffBed(a);
                r.AddObjectToIgnoreForRoute(a.ObjectId);
                if (bed != null) r.AddObjectToIgnoreForRoute(bed.ObjectId);
                float len = 0f, best = float.MaxValue;
                Vector3 p = a.Position, dir = Vector3.Zero;
                int node = 0;
                if (r.PlanToPointRadius(b.Position, 2f).Succeeded())
                {
                    len = r.GetRouteLength();
                    for (float d = 0f; d < len && d < 150f; d += 1f)
                    {
                        p = r.GetPointAtDistanceOnRoute(d, ref dir, ref node);
                        best = Math.Min(best, PafFlat(p, sPafFlame.Position));
                    }
                }
                if (len <= 0f || PafFlat(p, b.Position) > 5f) best = -1f;
                sPffPast = "way " + len.ToString("0") + " m for " + PafFlat(a.Position, b.Position).ToString("0") + " m, " + best.ToString("0.0") + " m from the flame";
                return best;
            }
            finally { r.Dispose(); }
        }

        static bool PffHere(Vector3 p)
        {
            LotLocation loc = LotLocation.Invalid;
            p.y = World.GetTerrainHeight(p.x, p.z);
            return World.GetLotLocation(p, ref loc) == sPafFlame.LotCurrent.LotId && World.IsPositionOutside(p);
        }

        static bool PffStands(Sim s, float r) { return s.IsOutside && s.LotCurrent == sPafFlame.LotCurrent && Math.Abs(s.GetDistanceToObject(sPafFlame) - r) < 3.5f; }

        // Both dogs this far from the flame on its own lot, side by side.
        static string PffPlace(Sim a, Sim b, float r)
        {
            for (int k = 0; k < 8 && !sPafStop; k++)
            {
                Vector3 p = PafAround(sPafFlame.Position, r, k);
                if (!PffHere(p) || !PafPut(a, p, 1.5f) || !PafPut(b, a.Position, 3f)) continue;
                Simulator.Sleep(10);
                sPffFlames.Clear(); sPffWays.Clear();
                if (PffStands(a, r) && PffStands(b, r)) return a.GetDistanceToObject(sPafFlame).ToString("0") + " and " + b.GetDistanceToObject(sPafFlame).ToString("0");
            }
            return null;
        }

        // Both 16 m from the flame and about 12 m from each other, with a free way between them, and a place for the second one from where the way leads past the flame.
        // A house beside the flame can turn the way around it (first game run), so the way is planned and measured, not taken for a straight line.
        static string PffApart(Sim a, Sim b)
        {
            for (int n = 0; n < 16 && !sPafStop; n++)
            {
                int k = n / 2, side = n % 2 == 0 ? 1 : -1;
                Vector3 f = sPafFlame.Position, p = PafAround(f, 16f, k), q = PafAround(f, 16f, k + side);
                if (!PffHere(p) || !PffHere(q) || !PafPut(a, p, 1.5f) || !PafPut(b, q, 1.5f)) continue;
                Simulator.Sleep(10);
                sPffFlames.Clear(); sPffWays.Clear();
                if (!PffStands(a, 16f) || !PffStands(b, 16f) || a.GetDistanceToObject(b) <= 8f || PffWalk(a, b) != kPffSafe) continue;
                for (int m = 3; m < 6 && !sPafStop; m++)
                {
                    Vector3 o = PafAround(f, 16f, k + m * side);
                    if (!PffHere(o) || !PafPut(b, o, 1.5f)) continue;
                    Simulator.Sleep(10);
                    float near = PffNearest(a, b);
                    if (!PffStands(a, 16f) || !PffStands(b, 16f) || near < 0f || near > 8f) continue;
                    sPffOther = b.Position;
                    if (!PafPut(b, q, 1.5f)) break;
                    Simulator.Sleep(10);
                    sPffFlames.Clear(); sPffWays.Clear();
                    if (PffStands(a, 16f) && PffStands(b, 16f) && PffWalk(a, b) == kPffSafe) return a.GetDistanceToObject(b).ToString("0");
                    break;
                }
            }
            return null;
        }

        static string PffMakeFire(Lot l)
        {
            for (int k = 0; k < 9; k++)
            {
                Vector3 p = PafAround(l.GetCenterPosition(), k == 0 ? 0f : 6f, k);
                p.y = World.GetTerrainHeight(p.x, p.z);
                if (!World.IsPositionOutside(p)) continue;
                sPafFlame = PafLight(l, p, 0);
                if (sPafFlame == null) continue;
                Simulator.Sleep(10);
                string near = PffPlace(PafSim(0), PafSim(1), 5f), far = near == null ? null : PffPlace(PafSim(0), PafSim(1), 16f);
                string apart = far == null ? null : PffApart(PafSim(0), PafSim(1));
                if (apart != null) { sPafLot = l; return far + " m from a fire, then " + apart; }
                sPafFlame.ExtinguishFireNow(true);
                sPafThings.Remove(sPafFlame);
                sPafFlame = null;
                Simulator.Sleep(10);
                return null;
            }
            return null;
        }

        // The way to the other dog from standing and from lying, a way past the flame, and a tired dog whose favourite spot is beside the flame.
        // slept: all as it should be with the switch on. refused: the game refused all of it. "" = not set up.
        static string PffBedStep(Sim dog, Sim mate, out bool slept, out bool refused)
        {
            slept = refused = false;
            string apart = PffApart(dog, mate);
            System.Reflection.FieldInfo home = typeof(Household).GetField("mLotHome", kInstAll);
            if (apart == null || home == null) return "";
            int[] c = PatchCounters();
            InteractionDefinition company = Sim.SocializeWith.Singleton;
            int way0 = c[kPff + 3], none0 = c[kPff + 7], rest0 = c[kPff + 6];
            string stand = PffAsk(company, dog, mate, true);
            Vector3 was = dog.Position;
            PetManager pm = dog.SimDescription.PetManager;
            object lot = home.GetValue(sPafFamily);
            bool put = false, atHome;
            try
            {
                home.SetValue(sPafFamily, sPafFlame.LotCurrent);  // the favourite spot counts at home only
                pm.FavoriteSleepingSpotPosition = sPafFlame.Position + new Vector3(2f, 0f, 0f);
                atHome = dog.LotHome == dog.LotCurrent;
                dog.InteractionQueue.AddNext(PetSurfacePosture.LayDownHere.Singleton.CreateInstance(dog, dog, new InteractionPriority(InteractionPriorityLevel.Autonomous), true, true));
                for (int i = 0; i < 90 && !sPafStop && !put; i++) { Simulator.Sleep(10); put = dog.Posture is PetSurfacePosture; }
            }
            finally { home.SetValue(sPafFamily, lot); pm.FavoriteSleepingSpotPosition = Vector3.Invalid; }
            float moved = (dog.Position - was).Length();
            sPffWays.Clear();
            string lying = PffAsk(company, dog, mate, true);
            int way = c[kPff + 3] - way0, none = c[kPff + 7] - none0, rest = c[kPff + 6] - rest0;
            if (!atHome || !PafPut(mate, sPffOther, 1.5f)) return "";
            Simulator.Sleep(10);
            sPffWays.Clear();
            PffNearest(dog, mate);
            int past = PffWalk(dog, mate);
            string over = PffAsk(company, dog, mate, true);
            slept = stand == "yes" && lying != "fire" && put && moved < 4f && rest == 1 && way == 0 && none == 0 && past == kPffDanger && over == "fire";
            refused = stand == "fire" && lying == "fire" && !put && past == kPffDanger && over == "fire";
            return "; company " + apart + " m away: standing " + stand + ", lying " + lying + ", bad ways " + way + "+" + none + ", past the flame " + over + " (way " + past + ", " + sPffPast + "); favourite spot beside the flame: lay down " + put
                + ", moved " + moved.ToString("0") + " m";
        }

        static string PffStep(string what)
        {
            if (what == "make")
            {
                DateTime from = DateTime.Now;
                int tried = 0;
                foreach (Lot l in PafLots(false))
                {
                    if (sPafStop) return "stopped, ready False";
                    if ((DateTime.Now - from).TotalSeconds > 300) break;  // the repro waits 420 s: the reason below must reach it
                    if (!PafEmpty(l)) continue;
                    tried++;
                    while (sPafMade.Count < 2) if (PafBorn(CASAgeGenderFlags.Dog, l.GetCenterPosition()) == null) return "no test dog, ready False";
                    string at = PffMakeFire(l);
                    if (at != null) return "ready True, two dogs " + at + " m apart on " + l.Name;
                }
                return "no free ground for a fire with two dogs 5 and 16 m beside it on the same lot and a way past it (lots tried " + tried + ", last: " + sPffPast + "), ready False";
            }
            Sim dog = PafSim(0), mate = PafSim(1);
            if (dog == null || mate == null || sPafFlame == null || sPafFlame.HasBeenDestroyed) return "dogs or fire gone; verdict: SETUP";
            if (!PffSeen(dog)) return "the game does not count the dog as seen, so its needs stand still; verdict: SETUP";
            string near = PffPlace(dog, mate, 5f);
            if (near == null) return "the dogs could not be put beside the fire; verdict: SETUP";
            string[] by = PffAskAll(dog, mate);
            InteractionPriorityLevel next0 = PffNext(dog);
            string far = PffPlace(dog, mate, 16f);
            if (far == null) return "the dogs could not be put 16 m away; verdict: SETUP";
            string[] yard = PffAskAll(dog, mate);
            bool seen = dog.Autonomy.IsFireOnLot;  // the game itself sees the fire from here
            InteractionPriorityLevel next = PffNext(dog);
            // and now for real: what the dog chooses by itself, then what the game gives a dog in distress (Motive.MotiveDistress), which hands on to the first one as a follow-up
            string ownSaid, toldSaid;
            bool ownWhole, toldWhole;
            float own = PffDo(dog, PffPee().CreateInstance(dog, dog, new InteractionPriority(InteractionPriorityLevel.Autonomous), true, true), out ownWhole, out ownSaid);
            bool outside = dog.IsOutside;
            Sim.DogPeeStart go = (Sim.DogPeeStart)Sim.DogPeeStart.Singleton.CreateInstance(dog, dog, new InteractionPriority(InteractionPriorityLevel.High), false, false);
            go.DoNotRoute = true;  // as the game does: a dog outside stays outside
            float told = PffDo(dog, go, out toldWhole, out toldSaid);
            outside &= dog.IsOutside;
            string choice = PffChoice(dog);  // while it stands in both arms; later it lies in one of them
            bool slept, refused;
            string bed = PffBedStep(dog, mate, out slept, out refused);
            PffIdle(dog);
            int[] c = PatchCounters();  // the verdict looks at these three too
            string line = "16 m away: relieve itself " + yard[0] + ", told to " + yard[1] + ", company " + yard[2] + ", a place indoors " + yard[3] + ", follow-up " + next
                + "; beside the fire: " + by[0] + " " + by[1] + " " + by[2] + " " + by[3] + " " + next0 + "; fire seen " + seen
                + "; order given: " + ownSaid + ", in distress: " + toldSaid + ", outside " + outside + "; distances " + far + " m, " + near + " m" + bed
                + "; its own search finds " + choice + "; counters would " + c[kPff] + ", done " + c[kPff + 1] + ", errors " + c[kPff + 2];
            bool frame = by[0] == "fire" && by[1] == "fire" && by[2] == "fire" && by[3] == "fire" && yard[3] == "fire" && next0 == InteractionPriorityLevel.MaxDeath && outside && seen && bed.Length > 0;
            return line + PafVerdict("petfirefree", kPff, frame && yard[0] == "fire" && yard[1] == "fire" && yard[2] == "fire" && next == InteractionPriorityLevel.MaxDeath && own < 0f && told < 0f && refused,
                frame && yard[0] == "yes" && yard[1] == "yes" && yard[2] == "yes" && next == InteractionPriorityLevel.Autonomous && ownWhole && toldWhole && slept);
        }

        public static object PetFireFreeCheck(string what) { return PafCheck("petfirefree", what, kPff, PffStep); }
    }
}
