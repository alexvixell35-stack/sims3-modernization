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
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.UI;

namespace Ts3Fixes
{
    // Harness check of PetFireFree.cs (docs/12796), on the frame of PetsAndFireChecks.cs: own dogs and a quiet test flame on a lot where nobody is, put out at the start of "make" and in "clean".
    public static partial class Fixes
    {
        // The game's own test of an order the dog would take by itself: "yes", "fire" or the other reason.
        static string PffAsk(InteractionDefinition d, Sim dog, IGameObject target)
        {
            InteractionInstanceParameters p = new InteractionInstanceParameters(new InteractionObjectPair(d, target), dog, new InteractionPriority(InteractionPriorityLevel.Autonomous),
                AutonomySearchType.Generic, InteractionFlags.Autonomous, new GameObjectHit(GameObjectHitType.Object), null, false);
            GreyedOutTooltipCallback cb = null;
            InteractionTestResult r = d.Test(ref p, ref cb);
            return r == InteractionTestResult.Common_OnFire ? "fire" : r == InteractionTestResult.Pass || r == InteractionTestResult.PassWithoutCustomTest ? "yes" : r.ToString();
        }

        // The priority the game gives to a follow-up order that must run.
        static InteractionPriorityLevel PffNext(Sim dog)
        {
            InteractionInstance i = Sim.DogPeeStart.Singleton.CreateInstance(dog, dog, new InteractionPriority(InteractionPriorityLevel.Autonomous), true, true);
            i.SetAsContinuation(null, null, true, false);
            return i.GetPriority().Level;
        }

        static Vector3 sPffOther;  // a place for the second dog on the far side of the flame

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

        // Both 16 m from the flame and about 12 m from each other, with a free way between them, and a place for the second one from where its way leads past the flame.
        static string PffApart(Sim a, Sim b)
        {
            for (int n = 0; n < 16 && !sPafStop; n++)
            {
                int k = n / 2, side = n % 2 == 0 ? 1 : -1;
                Vector3 f = sPafFlame.Position, p = PafAround(f, 16f, k), q = PafAround(f, 16f, k + side);
                sPffOther = PafAround(f, 16f, k + 3 * side);
                if (!PffHere(p) || !PffHere(q) || !PffHere(sPffOther) || !PafPut(a, p, 1.5f) || !PafPut(b, q, 1.5f)) continue;
                Simulator.Sleep(10);
                sPffFlames.Clear(); sPffWays.Clear();
                if (PffStands(a, 16f) && PffStands(b, 16f) && a.GetDistanceToObject(b) > 8f && PffWalk(a, b) == kPffSafe) return a.GetDistanceToObject(b).ToString("0");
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
            string stand = PffAsk(company, dog, mate);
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
            string lying = PffAsk(company, dog, mate);
            int way = c[kPff + 3] - way0, none = c[kPff + 7] - none0, rest = c[kPff + 6] - rest0;
            if (!atHome || !PafPut(mate, sPffOther, 1.5f)) return "";
            Simulator.Sleep(10);
            sPffWays.Clear();
            int past = PffWalk(dog, mate);
            string over = PffAsk(company, dog, mate);
            slept = stand == "yes" && lying != "fire" && put && moved < 4f && rest == 1 && way == 0 && none == 0 && past == kPffDanger && over == "fire";
            refused = stand == "fire" && lying == "fire" && !put && past == kPffDanger && over == "fire";
            return "; company " + apart + " m away: standing " + stand + ", lying " + lying + ", bad ways " + way + "+" + none + ", past the flame " + over + " (way " + past + "); favourite spot beside the flame: lay down " + put
                + ", moved " + moved.ToString("0") + " m";
        }

        static string PffStep(string what)
        {
            if (what == "make")
            {
                foreach (Lot l in PafLots(false))
                {
                    if (sPafStop) return "stopped, ready False";
                    if (!PafEmpty(l)) continue;
                    while (sPafMade.Count < 2) if (PafBorn(CASAgeGenderFlags.Dog, l.GetCenterPosition()) == null) return "no test dog, ready False";
                    string at = PffMakeFire(l);
                    if (at != null) return "ready True, two dogs " + at + " m apart on " + l.Name;
                }
                return "no free ground for a fire with two dogs 5 and 16 m beside it on the same lot, ready False";
            }
            Sim dog = PafSim(0), mate = PafSim(1);
            if (dog == null || mate == null || sPafFlame == null || sPafFlame.HasBeenDestroyed) return "dogs or fire gone; verdict: SETUP";
            string near = PffPlace(dog, mate, 5f);
            if (near == null) return "the dogs could not be put beside the fire; verdict: SETUP";
            string pee0 = PffAsk((InteractionDefinition)Sim.DogPeeStart.Singleton, dog, dog), company0 = PffAsk(Sim.SocializeWith.Singleton, dog, mate);
            InteractionPriorityLevel next0 = PffNext(dog);
            string far = PffPlace(dog, mate, 16f);
            if (far == null) return "the dogs could not be put 16 m away; verdict: SETUP";
            string pee = PffAsk((InteractionDefinition)Sim.DogPeeStart.Singleton, dog, dog), company = PffAsk(Sim.SocializeWith.Singleton, dog, mate), indoors = PffAsk(Sim.DogPee.PeeIndoorSingleton, dog, dog);
            bool seen = dog.Autonomy.IsFireOnLot;  // the game itself sees the fire from here
            InteractionPriorityLevel next = PffNext(dog);
            // and now for real: a full bladder and the order the dog would give itself
            dog.Motives.SetValue(CommodityKind.Bladder, -60f);
            Sim.DogPeeStart go = (Sim.DogPeeStart)Sim.DogPeeStart.Singleton.CreateInstance(dog, dog, new InteractionPriority(InteractionPriorityLevel.Autonomous), true, true);
            go.DoNotRoute = true;  // a dog outside stays outside; else the game sends it in at a chance of 5 percent
            dog.InteractionQueue.AddNext(go);
            float now = -60f;
            for (int i = 0; i < 120 && !sPafStop && now < 0f; i++) { Simulator.Sleep(10); now = dog.Motives.GetValue(CommodityKind.Bladder); }
            bool did = now >= 0f, outside = dog.IsOutside;
            dog.InteractionQueue.CancelAllInteractions();
            bool slept, refused;
            string bed = PffBedStep(dog, mate, out slept, out refused);
            string line = "16 m away: relieve itself " + pee + ", company " + company + ", a place indoors " + indoors + ", follow-up " + next + "; beside the fire: " + pee0 + " " + company0 + " " + next0
                + "; order given: bladder -60 to " + now.ToString("0") + ", outside " + outside + "; distances " + far + " m, " + near + " m" + bed;
            bool frame = pee0 == "fire" && company0 == "fire" && indoors == "fire" && next0 == InteractionPriorityLevel.MaxDeath && outside && seen && bed.Length > 0;
            return line + PafVerdict("petfirefree", kPff, frame && pee == "fire" && company == "fire" && next == InteractionPriorityLevel.MaxDeath && !did && refused,
                frame && pee == "yes" && company == "yes" && next == InteractionPriorityLevel.Autonomous && did && slept);
        }

        public static object PetFireFreeCheck(string what) { return PafCheck("petfirefree", what, kPff, PffStep); }
    }
}
