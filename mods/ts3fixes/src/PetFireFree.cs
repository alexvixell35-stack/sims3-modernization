using System;
using System.Collections.Generic;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // docs/12796, petfirefree, ON by default. No tuning change, nothing new in a save.
    // While a fire burns on a lot the game refuses nearly every order there to everybody within 65 m (InteractionDefinitionUtilities.CommonTests, Common_OnFire). A pet safe in the
    // yard stands for hours and can neither eat nor sleep. Here: when that is the answer, the test is asked once more without the fire, if pet and target are both outdoors, both at
    // least 10 m from every flame and nothing burning lies between them. Nothing is lifted for people, unicorns, a ridden or led horse, or a target indoors.
    // The free choice may only take what fills a need: food, water, the toilet, rest, company. What belongs to such an order may follow it.
    // Rest: the game sends a tired pet to its favourite spot or beside a sleeping friend, both may be in the burning house. Near a fire it rests where it stands.
    // The way: the first time a pet is about to go to a target its way is planned once and looked at; a way through a room or past a flame is refused, and the target with it for a while.
    public static partial class Fixes
    {
        const int kPff = 126200;  // refusals of a safe pet (off) / lifted (on) / errors / ways refused / follow-up orders left at their priority / searches handed back by the worker / rest kept on the spot / no way found

        class PffFlames
        {
            public readonly List<Vector3> At = new List<Vector3>();
            public readonly List<ObjectGuid> Sims = new List<ObjectGuid>();  // burning Sims move, so they are looked at each time
        }
        class PffWay { public Vector3 From, To; public long Until; public int Found; }

        static readonly Dictionary<ulong, PffFlames> sPffFlames = new Dictionary<ulong, PffFlames>();  // lot -> its flames, for one sim-minute
        static readonly Dictionary<ulong, PffWay> sPffWays = new Dictionary<ulong, PffWay>();  // pet and target -> the way between them
        static long sPffMinute = -1;

        static void ApplyPetFireFree()
        {
            Patch(typeof(InteractionDefinitionUtilities), "CommonTests", new Type[] { typeof(InteractionDefinition), typeof(Sim), typeof(IGameObject), typeof(InteractionInstanceParameters) },
                typeof(PffTestHook), "CommonHook", "CommonOrig");
            Patch(typeof(InteractionInstance), "SetAsContinuation", new Type[] { typeof(InteractionInstance), typeof(InteractionInstance), typeof(bool), typeof(bool) }, typeof(PffNextHook), "NextHook", "NextOrig");
            Patch(typeof(PetSurfacePosture.LayDownHere), "CreateAndRouteToJig", new Type[] { typeof(Vector3) }, typeof(PffLieHook), "LieHook", "LieOrig");
            Patch(typeof(Sim), "CreateJigAndRoute", new Type[] { typeof(Sim), typeof(SocialJigOnePerson).MakeByRefType(), typeof(string), typeof(ProductVersion), typeof(Vector3) }, typeof(PffNapHook), "NapHook", "NapOrig");
        }

        static long PffNow() { return (long)SimClock.ElapsedTime(TimeUnit.Minutes); }

        static PffFlames PffOn(Lot lot)
        {
            long now = PffNow();
            if (now != sPffMinute) { sPffFlames.Clear(); sPffMinute = now; }
            PffFlames f;
            if (sPffFlames.TryGetValue(lot.LotId, out f)) return f;
            f = new PffFlames();
            if (!lot.IsWorldLot)
            {
                foreach (Fire o in lot.GetObjects<Fire>()) if (o != null && !o.HasBeenDestroyed) f.At.Add(o.Position);
                foreach (Sim s in lot.GetSims()) if (FirefighterSituation.IsSimOnFire(s)) f.Sims.Add(s.ObjectId);
            }
            sPffFlames[lot.LotId] = f;
            return f;
        }

        // Squared distance on the map from p to the line a-b.
        internal static float PffLine(Vector3 a, Vector3 b, Vector3 p)
        {
            float x = b.x - a.x, z = b.z - a.z, len = x * x + z * z;
            float t = len < 0.0001f ? 0f : ((p.x - a.x) * x + (p.z - a.z) * z) / len;
            t = t < 0f ? 0f : t > 1f ? 1f : t;
            float dx = a.x + t * x - p.x, dz = a.z + t * z - p.z;
            return dx * dx + dz * dz;
        }

        static bool PffClear(Lot lot, Vector3 a, Vector3 b)
        {
            if (lot == null) return true;
            float safe = PafSafe() * PafSafe();
            PffFlames f = PffOn(lot);
            foreach (Vector3 p in f.At) if (PffLine(a, b, p) < safe) return false;
            foreach (ObjectGuid id in f.Sims)
            {
                Sim s = GameObject.GetObject<Sim>(id);
                if (s != null && !s.HasBeenDestroyed && FirefighterSituation.IsSimOnFire(s) && PffLine(a, b, s.Position) < safe) return false;
            }
            return true;
        }

        const int kPffSafe = 0, kPffNoWay = 1, kPffDanger = 2;

        // What the pet lies in or on (pet house, its place on the ground), or null.
        static IGameObject PffBed(Sim pet)
        {
            IGameObject o = pet.Posture == null ? null : pet.Posture.Container;
            return o == null || object.ReferenceEquals(o, pet) || o.HasBeenDestroyed ? null : o;
        }

        // Plans the pet's way once. It leaves its bed before it walks, so the bed is no obstacle.
        static int PffWalk(Sim pet, IGameObject target)
        {
            Route r = pet.CreateRoute();
            try
            {
                IGameObject bed = PffBed(pet);
                r.AddObjectToIgnoreForRoute(pet.ObjectId);
                if (bed != null) r.AddObjectToIgnoreForRoute(bed.ObjectId);
                if (!r.PlanToPointRadius(target.Position, 2f).Succeeded()) return kPffNoWay;
                float len = r.GetRouteLength();
                if (len > 150f) return kPffNoWay;
                Vector3 last = pet.Position, dir = Vector3.Zero;
                int node = 0;
                for (float d = 0f; d < len; d += 1f)
                {
                    Vector3 p = r.GetPointAtDistanceOnRoute(d, ref dir, ref node);
                    if (!World.IsPositionOutside(p) || !PffClear(pet.LotCurrent, last, p) || target.LotCurrent != pet.LotCurrent && !PffClear(target.LotCurrent, last, p)) return kPffDanger;
                    last = p;
                }
                return kPffSafe;
            }
            finally { r.Dispose(); }
        }

        // plan: may a way be planned now? Inside a search only what is known already counts, so a refused target is not picked again and again.
        static bool PffWayOk(Sim pet, IGameObject target, bool plan)
        {
            Vector3 a = pet.Position, b = target.Position;
            if (object.ReferenceEquals(pet, target) || (a - b).LengthSqr() < 9f) return true;
            ulong key = pet.ObjectId.Value * 31 + target.ObjectId.Value;
            long now = PffNow();
            PffWay w;
            if (sPffWays.TryGetValue(key, out w) && now <= w.Until && w.Until - now <= 30 && (w.From - a).LengthSqr() < 9f && (w.To - b).LengthSqr() < 1f) return w.Found == kPffSafe;
            if (!plan) return true;
            if (sPffWays.Count >= 128) sPffWays.Clear();
            w = new PffWay();
            w.From = a; w.To = b;
            w.Found = PffWalk(pet, target);
            w.Until = now + (w.Found == kPffSafe ? 5 : w.Found == kPffNoWay && PffBed(pet) != null ? 1 : 30);  // no way out of its bed: soon tried again
            sPffWays[key] = w;
            if (w.Found != kPffSafe) PatchCounters()[w.Found == kPffDanger ? kPff + 3 : kPff + 7]++;
            return w.Found == kPffSafe;
        }

        static bool PffPet(Sim s) { return s != null && !s.HasBeenDestroyed && s.InWorld && FfrPet(s) && s.IsOutside && !(s.Posture is BeingRiddenPosture) && !(s.Posture is HorseBeingLedPosture) && !FirefighterSituation.IsSimOnFire(s); }

        static bool PffNeed(InteractionTuning t)
        {
            if (t == null || t.mTradeoff == null || t.mTradeoff.mOutputs == null) return false;
            foreach (CommodityChange c in t.mTradeoff.mOutputs)
                if (c.Commodity == CommodityKind.Hunger || c.Commodity == CommodityKind.HorseThirst || c.Commodity == CommodityKind.Bladder || c.Commodity == CommodityKind.Energy || c.Commodity == CommodityKind.Social) return true;
            return false;
        }

        static bool PffIndoors(InteractionDefinition d) { return d == Sim.DogPee.PeeIndoorSingleton || d == Sim.CatPee.PeeIndoorSingleton; }  // they look for a place indoors

        // Is this an order a safe pet may have? search: it is choosing by itself now.
        static bool PffKind(InteractionDefinition d, Sim pet, IGameObject target, InteractionTuning tuning, bool search)
        {
            if (object.ReferenceEquals(pet, target))
            {
                // by name: other orders to itself lead away (a pond, a run around the lot)
                if (PffIndoors(d)) return false;
                if (d is PetSurfacePosture.LayDownHere.Definition) return true;
                Type own = d.GetType().DeclaringType;
                return own == typeof(Sim.DogPee) || own == typeof(Sim.DogPeeStart) || own == typeof(Sim.CatPee) || own == typeof(Sim.CatPeeStart) || own == typeof(Sim.HorsePee)
                    || own == typeof(Sim.HorseNap) || own == typeof(Sim.HorseGrazeAutonomy);
            }
            if (target is Sim) return d is Sim.SocializeWith.InteractionTuningDefinition || d is SocialInteractionA.Definition || d is SocialInteractionB.Definition;
            if (target is Lot || target is Terrain || target is RabbitHole || target is CommonDoor || target is Fire) return false;
            return !search || PffNeed(tuning);
        }

        static bool PffMay(InteractionDefinition d, Sim pet, IGameObject target, InteractionTuning tuning, bool search, bool plan)
        {
            if (!PffPet(pet) || d == null || target == null || target.HasBeenDestroyed || !target.InWorld || !PffKind(d, pet, target, tuning, search)) return false;
            if (!object.ReferenceEquals(pet, target))
            {
                Sim other = target as Sim;
                if (other != null ? !PffPet(other) : !World.IsPositionOutside(target.Position)) return false;
            }
            Vector3 a = pet.Position, b = target.Position;
            return PffClear(pet.LotCurrent, a, b) && (target.LotCurrent == pet.LotCurrent || PffClear(target.LotCurrent, a, b)) && PffWayOk(pet, target, plan);
        }

        // After a refusal because of a fire. True = ask once more without the fire.
        static bool PffLift(InteractionDefinition d, Sim pet, IGameObject target, ref InteractionInstanceParameters p)
        {
            try
            {
                if (pet == null || !FfrPet(pet) || !pet.Autonomy.IsFireOnLot || pet.Autonomy.IsOnFire) return false;
                bool on = ShortcutOn("petfirefree");
                if (OnWorker())  // the lists here belong to the game's own thread: it does this search itself
                {
                    if (on) { AutShadowNative.Abort(kReasonOther); PatchCounters()[kPff + 5]++; }
                    return false;
                }
                bool search = pet.Autonomy.IsCacheActive();
                if (!PffMay(d, pet, target, p.InteractionObjectPair == null ? null : p.InteractionObjectPair.Tuning, search, on && !search)) return false;
                if (!on) PatchCounters()[kPff]++;
                return on;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kPff + 2]++; return false; }
        }

        public class PffTestHook
        {
            public static InteractionTestResult CommonHook(InteractionDefinition interactionDefinition, Sim actor, IGameObject target, InteractionInstanceParameters parameters)
            {
                InteractionTestResult r = CommonOrig(interactionDefinition, actor, target, parameters);
                if (r != InteractionTestResult.Common_OnFire || !PffLift(interactionDefinition, actor, target, ref parameters)) return r;
                actor.Autonomy.IsFireOnLot = false;  // for this one test; nothing waits in it
                try { r = CommonOrig(interactionDefinition, actor, target, parameters); }
                finally { actor.Autonomy.IsFireOnLot = true; }
                if (r == InteractionTestResult.Pass) PatchCounters()[kPff + 1]++;
                return r;
            }
            public static InteractionTestResult CommonOrig(InteractionDefinition interactionDefinition, Sim actor, IGameObject target, InteractionInstanceParameters parameters) { return InteractionTestResult.Pass; } // receives InteractionDefinitionUtilities.CommonTests
        }

        // The game gives a follow-up order that must run the highest priority while a fire burns, or it would be refused. One that is allowed here keeps its own, so that flames
        // coming near can still break it off. The one that looks for a place indoors gets its own back too, and is refused then: a pet outdoors is not sent into the house.
        static void PffKeep(InteractionInstance i, InteractionPriority before)
        {
            try
            {
                Sim pet = i.InstanceActor;
                if (pet == null || !FfrPet(pet) || before.Level >= InteractionPriorityLevel.Fire || i.GetPriority().Level != InteractionPriorityLevel.MaxDeath || !ShortcutOn("petfirefree")) return;
                if (!pet.Autonomy.IsFireOnLot || pet.Autonomy.IsOnFire || pet.Autonomy.BabyIsComing) return;
                if (PffIndoors(i.InteractionDefinition) ? !PffPet(pet) : !PffMay(i.InteractionDefinition, pet, i.Target, i.InteractionObjectPair == null ? null : i.InteractionObjectPair.Tuning, false, false)) return;
                i.SetPriority(before.Level, before.Value);
                PatchCounters()[kPff + 4]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kPff + 2]++; }
        }

        public class PffNextHook
        {
            public void NextHook(InteractionInstance triggeringInteraction, InteractionInstance runningInteraction, bool mustRun, bool assertOnFail)
            {
                InteractionInstance self = (InteractionInstance)(object)this;
                InteractionPriority before = self.GetPriority();
                NextOrig(triggeringInteraction, runningInteraction, mustRun, assertOnFail);
                if (mustRun) PffKeep(self, before);
            }
            public void NextOrig(InteractionInstance triggeringInteraction, InteractionInstance runningInteraction, bool mustRun, bool assertOnFail) { } // receives InteractionInstance.SetAsContinuation
        }

        // Is this pet outdoors on a lot that burns? Then it rests where it stands.
        static bool PffStay(Sim pet)
        {
            try
            {
                if (!PffPet(pet) || pet.LotCurrent == null || !pet.LotCurrent.IsFireOnLot() || !ShortcutOn("petfirefree")) return false;
                PatchCounters()[kPff + 6]++;
                return true;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kPff + 2]++; return false; }
        }

        // `this` is the game's PetSurfacePosture.LayDownHere.
        public class PffLieHook
        {
            public PetSurfacePosture.PetSurfaceFloorJig LieHook(Vector3 layDownPosition)
            {
                InteractionInstance i = (InteractionInstance)(object)this;
                if (i.Autonomous && PffStay(i.InstanceActor)) layDownPosition = i.InstanceActor.Position;  // a place the player clicked stays
                return LieOrig(layDownPosition);
            }
            public PetSurfacePosture.PetSurfaceFloorJig LieOrig(Vector3 layDownPosition) { return null; } // receives LayDownHere.CreateAndRouteToJig
        }

        // Only HorseNap calls it in the game.
        public class PffNapHook
        {
            public static bool NapHook(Sim actor, ref SocialJigOnePerson jig, string modelName, ProductVersion version, Vector3 preferredPosition)
            {
                if (preferredPosition != Vector3.Invalid && PffStay(actor)) preferredPosition = Vector3.Invalid;  // = where it stands
                return NapOrig(actor, ref jig, modelName, version, preferredPosition);
            }
            public static bool NapOrig(Sim actor, ref SocialJigOnePerson jig, string modelName, ProductVersion version, Vector3 preferredPosition) { return false; } // receives Sim.CreateJigAndRoute
        }
    }
}
