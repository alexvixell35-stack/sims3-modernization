using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.SimIFace.Enums;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Seasons;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.SimIFace.RouteDestinations;
using GF = Sims3.Gameplay.GlobalFunctions;

namespace Ts3Fixes
{
    // docs/12776, four switches, all ON by default. No tuning change, nothing new in a save.
    // petstorm: thunder, a lightning strike and a meteor startle animals with the whole lot as the thing that startles. Its place is the middle of the lot, and a walk to it is
    //   refused. Here: a curious pet looks up twice without that walk, a frightened animal runs from where it stands on its own floor (a cat or dog under a roof when there is
    //   a way), an aggressive one barks where it stands. Real things stay with the game.
    // mountspot: the place for mounting is chosen without asking whether horse and rider can walk there; when dismounting, the same for the horse. Here: when the way to
    //   it fails, a few more places around the horse are tried and the first that works is kept.
    // followanswer: a person answers a pet's request for food, brushing or play even when the pet has stopped following long ago. Here: the answer is left out then.
    // horseplayno: a horse that refuses to play starts the romp at the same moment and gets the moodlet. Here: it waits for the answer first.
    public static partial class Fixes
    {
        const int kPmnStorm = 125570;  // startles by a whole lot the game's way (off) / here (on) / errors / runs to a roof
        const int kPmnSpot = 125580;   // mounts and dismounts whose one place failed (off) / given a better place (on) / errors / no better place found
        const int kPmnAnswer = 125590; // requests answered after the pet gave up (off) / dropped (on) / errors
        const int kPmnPlay = 125600;   // refusals with a romp (off) / without one (on) / errors
        const int kPmnPlans = 12;      // ways to other places asked for at most per mount (horse and rider together) or dismount; the kept mount place is then planned once more the game's way
        const int kPmnPlaces = 80;     // 40 places on the horse's own lot and side of the wall, then the same 40 for the others

        // What a check looks at: the one animal or mount place it asks about, and how often a hook took it up. Other animals in town do not count.
        static ulong sPmnWatch;
        static int sPmnWatched;
        static void PmnSeen(ulong id) { if (id == sPmnWatch) sPmnWatched++; }

        delegate void PmnBalloon(PetStartleReactionType type);

        static readonly FieldInfo sPmnRing = typeof(Sim.PetStartle).GetField("kRunAwayDistances", kStaticAll);
        static readonly MethodInfo sPmnBalloon = typeof(Sim.PetStartle).GetMethod("DoThoughtBalloon", kInstAll);
        static readonly Type sPmnReact = typeof(Sim).GetNestedType("ReactToPetFollow", BindingFlags.Public | BindingFlags.NonPublic);
        static readonly Type sPmnReactDef = sPmnReact == null ? null : sPmnReact.GetNestedType("Definition", BindingFlags.Public | BindingFlags.NonPublic);
        static readonly FieldInfo sPmnFollow = sPmnReactDef == null ? null : sPmnReactDef.GetField("FollowInstance", kInstAll);
        static readonly Type sPmnPlayB = typeof(Sim).GetNestedType("HorseplayB", BindingFlags.Public | BindingFlags.NonPublic);

        static void ApplyPetManners()
        {
            if (sPmnRing == null || sPmnBalloon == null) AppliedLog().Add("petstorm: not found: PetStartle members");
            else Patch(typeof(Sim.PetStartle), "Run", Type.EmptyTypes, typeof(PmnStartleHook), "RunHook", "RunOrig");
            if (Patch(typeof(SocialJigTwoPerson), "PlanRouteToJigA", new Type[] { typeof(Route), typeof(Sim), typeof(ObjectGuid), typeof(Vector3) }, typeof(PmnJigHook), "WayAHook", "WayAOrig"))
                Patch(typeof(SocialJigTwoPerson), "RouteToJigB", new Type[] { typeof(Sim), typeof(ObjectGuid), typeof(Vector3) }, typeof(PmnJigHook), "WayBHook", "WayBOrig");
            Patch(typeof(SocialJigTwoPersonLeftRight), "TryPlaceAtGoodLocationNearbyAndSetSide", new Type[] { typeof(Vector3).MakeByRefType(), typeof(Vector3).MakeByRefType(), typeof(GF.FindGoodLocationStrategies) }, typeof(PmnPlaceHook), "PlaceHook", "PlaceOrig");
            if (sPmnFollow == null) AppliedLog().Add("followanswer: not found: ReactToPetFollow.Definition.FollowInstance");
            else Patch(sPmnReact, "Run", Type.EmptyTypes, typeof(PmnAnswerHook), "RunHook", "RunOrig");
            if (sPmnPlayB == null) AppliedLog().Add("horseplayno: not found: HorseplayB");
            else Patch(sPmnPlayB, "Run", Type.EmptyTypes, typeof(PmnPlayHook), "RunHook", "RunOrig");
        }

        // ---- petstorm ------------------------------------------------------------------------------------------------------

        // 0 = the game's own startle, 1 = a curious or aggressive cat or dog startled by a whole lot, 2 = another animal that runs from a whole lot.
        static int PmnStormCase(Sim.PetStartle p)
        {
            try
            {
                Sim.PetStartle.Definition d = p.InteractionDefinition as Sim.PetStartle.Definition;
                Sim a = p.Actor;
                if (d == null || a == null || !(p.Target is Lot)) return 0;
                if (d.ShouldRunAwayAfter && a.Posture is TiedToPost) return 0;  // untied first, then the same order starts again
                bool own = !a.IsHorse && !a.IsDeer && (d.StartleReactionType == PetStartleReactionType.CatDogCurious || d.StartleReactionType == PetStartleReactionType.CatDogAggressive);
                if (!own && !d.ShouldRunAwayAfter) return 0;
                bool on = ShortcutOn("petstorm");
                PatchCounters()[on ? kPmnStorm + 1 : kPmnStorm]++;
                PmnSeen(a.ObjectId.Value);
                return !on ? 0 : own ? 1 : 2;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kPmnStorm + 2]++; return 0; }
        }

        static void PmnThink(Sim.PetStartle p, PetStartleReactionType t) { ((PmnBalloon)Bind(typeof(PmnBalloon), p, sPmnBalloon))(t); }

        // The startle without the middle of the lot: no walk to it and no turn towards it.
        static void PmnLook(Sim.PetStartle p, PetStartleReactionType t)
        {
            p.StandardEntry(false);
            p.BeginCommodityUpdates();
            PmnThink(p, t);
            if (t == PetStartleReactionType.CatDogAggressive) p.Actor.PlayReaction(p.Actor.IsCat ? ReactionTypes.HissPet : ReactionTypes.BarkPet, ReactionSpeed.ImmediateWithoutOverlay);
            else
            {
                p.EnterStateMachine("StartlePet", "EnterCatDog", "x");
                p.SetParameter("PetStartleReactionType", t);
                p.AnimateSim("ExitCatDog");
                PmnThink(p, t);
                p.AnimateSim("EnterCatDog");
                p.AnimateSim("ExitCatDog");
            }
            p.EndCommodityUpdates(true);
            p.StandardExit(false);
        }

        // May this pet look for a roof here? At home and on community lots, not in a stranger's house.
        static bool PmnMayEnter(Sim a)
        {
            Lot lot = a.LotCurrent;
            return lot != null && !lot.IsWorldLot && !a.IsHorse && !a.IsDeer && !a.IsRaccoon && a.BeingRiddenPosture == null && (lot == a.LotHome || lot.IsCommunityLot);
        }

        // A way to a dry place on the animal's own floor and lot, 5 to 15 m away: eight directions, the near ones first, at most three ways asked for. Null = none.
        static Route PmnToRoof(Sim a, float near, float far)
        {
            if (!PmnMayEnter(a)) return null;
            Vector3 me = a.Position;
            int level = a.Level, asked = 0;
            double turn = RandomUtil.GetFloat(0f, 6.28f);
            for (int i = 0; i < 24 && asked < 3; i++)
            {
                float r = near + (far - near) * (i / 8) / 2f;
                double w = turn + (i % 8) * Math.PI / 4.0;
                float x = me.x + r * (float)Math.Cos(w), z = me.z + r * (float)Math.Sin(w);
                Vector3 at = new Vector3(x, World.GetLevelHeight(x, z, level), z);
                if (LotManager.GetLotAtPoint(at) != a.LotCurrent || !SeasonsManager.IsShelteredFromPrecipitation(at)) continue;
                asked++;
                Route way = a.CreateRoute();
                if (way.PlanToPointRadius(at, 1f).Succeeded() && way.GetRouteLength() <= 3f * far) return way;
            }
            return null;
        }

        // The game's ring, around the animal instead of the middle of the lot, all directions.
        static Route PmnAway(Sim a, float near, float far)
        {
            RadialRangeDestination d = new RadialRangeDestination();
            d.mCenterPoint = a.Position;
            d.mFacingPreference = RouteOrientationPreference.AwayFromObject;
            d.mfMinRadius = near;
            d.mfMaxRadius = far;
            d.ScoreFunctionWeights[1] = 1f;
            Route r = a.CreateRoute();
            r.AddDestination(d);
            r.Plan();
            return r;
        }

        static void PmnFlee(Sim.PetStartle p)
        {
            try
            {
                Sim a = p.Actor;
                float[] ring = (float[])sPmnRing.GetValue(null);
                p.RequestWalkStyle(a.IsDeer ? Sim.WalkStyle.StartleRun : Sim.WalkStyle.PetRun);
                Route r = PmnToRoof(a, ring[0], ring[1]);
                if (r != null) PatchCounters()[kPmnStorm + 3]++;
                else r = PmnAway(a, ring[0], ring[1]);
                if (r.PlanResult.Succeeded()) a.DoRoute(r);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kPmnStorm + 2]++; }
        }

        public class PmnStartleHook
        {
            public bool RunHook()
            {
                int kind = PmnStormCase((Sim.PetStartle)(object)this);
                if (kind == 0) return RunOrig();
                Sim.PetStartle.Definition d = (Sim.PetStartle.Definition)((Sim.PetStartle)(object)this).InteractionDefinition;
                bool run = d.ShouldRunAwayAfter, ok = true;
                if (kind == 1) PmnLook((Sim.PetStartle)(object)this, d.StartleReactionType);
                else
                {
                    d.ShouldRunAwayAfter = false;  // the game's part without its flight; each startle has a definition of its own
                    try { ok = RunOrig(); }
                    finally { d.ShouldRunAwayAfter = true; }
                }
                if (run) PmnFlee((Sim.PetStartle)(object)this);
                return ok;
            }
            public bool RunOrig() { return false; } // receives Sim.PetStartle.Run
        }

        // ---- mountspot -----------------------------------------------------------------------------------------------------

        // The rider's half of a mount, kept from its plan to the horse's plan that follows at once. Taken out there.
        static readonly Dictionary<ulong, Route> sPmnWay = new Dictionary<ulong, Route>();
        static readonly Dictionary<ulong, Sim> sPmnRider = new Dictionary<ulong, Sim>();
        static readonly Dictionary<ulong, Vector3> sPmnFrom = new Dictionary<ulong, Vector3>();

        static void PmnForget(ulong jig) { sPmnWay.Remove(jig); sPmnRider.Remove(jig); sPmnFrom.Remove(jig); }

        static void PmnKeepWay(SocialJigTwoPerson jig, Route r, Sim rider, Vector3 from)
        {
            if (!(jig is SocialJigTwoPersonMountHorse) || r == null) return;
            if (sPmnWay.Count > 16) { sPmnWay.Clear(); sPmnRider.Clear(); sPmnFrom.Clear(); }
            ulong id = jig.ObjectId.Value;
            sPmnWay[id] = r;
            sPmnRider[id] = rider;
            sPmnFrom[id] = from;
        }

        // May the pair go there? First round: the lot the horse stands on and its side of the wall. Second round: other places outdoors, also the street and the home yard of
        // horse or rider, but no stranger's yard and never into a house.
        static bool PmnMay(Sim horse, Sim rider, Vector3 at, bool first)
        {
            Lot own = LotManager.GetLotAtPoint(horse.Position), lot = LotManager.GetLotAtPoint(at);
            bool outside = World.IsPositionOutside(at);
            bool near = lot == own && outside == World.IsPositionOutside(horse.Position);
            if (first) return near;
            if (near || !outside || lot == null) return false;
            return lot == own || lot.IsWorldLot || !lot.IsResidentialLot || lot == horse.LotHome || (rider != null && lot == rider.LotHome);  // the world lot counts as residential
        }

        // Puts the jig on place number i around the horse (five rings of eight, 2 to 8 m, in two rounds) when it may go and fits there.
        static bool PmnLay(SocialJigTwoPersonLeftRight jig, Sim horse, Sim rider, int i)
        {
            Vector3 me = horse.Position, facing = horse.ForwardVector;
            double w = (i % 8) * Math.PI / 4.0;
            float r = 2f + 1.5f * (i % 40 / 8);
            Vector3 at = new Vector3(me.x + r * (float)Math.Cos(w), me.y, me.z + r * (float)Math.Sin(w));
            at = World.SnapToFloor(at);
            if (Math.Abs(at.y - me.y) > 1.5f || !PmnMay(horse, rider, at, i < 40)) return false;  // another floor, house or yard
            return jig.TryPlaceAtGoodLocationNearbyAndSetSide(ref at, ref facing, GF.FindGoodLocationStrategies.SamePosition);
        }

        static void PmnPutBack(SocialJigTwoPersonLeftRight jig, Vector3 at, Vector3 facing)
        {
            if (jig.TryPlaceJigAndSetSide(at, facing)) return;  // with its side and footprints
            jig.SetPosition(at);
            jig.SetForward(facing);
        }

        // One plan: can this Sim walk to its side of the jig, the other one of the pair not in the way? The game plans twice when the first plan fails.
        static bool PmnGoes(SocialJigTwoPersonLeftRight jig, Sim s, ObjectGuid leaveOut, Vector3 from)
        {
            Route r = s.CreateRoute();
            r.SetOption(Route.RouteOption.UseAutoSlotFootprintLocking, false);
            r.SetLockKeys(jig.ObjectId.Value);
            r.AddObjectToIgnoreForRoute(jig.ObjectId);
            if (leaveOut != ObjectGuid.InvalidObjectGuid) r.AddObjectToIgnoreForRoute(leaveOut);
            Slot slot = jig.GetSlotForActor(s);
            return (from != Vector3.Invalid ? r.PlanToSlotFromPoint(from, jig, slot) : r.PlanToSlot(jig, slot)).Succeeded();
        }

        // Called with the horse's way to the one place the game chose. Good ways are left alone. Else the first place around the horse that both can walk to; none = as now.
        static Route PmnMount(SocialJigTwoPersonMountHorse jig, Sim horse, ObjectGuid leaveOut, Route r)
        {
            try
            {
                ulong id = jig.ObjectId.Value;
                Route way;
                if (!sPmnWay.TryGetValue(id, out way)) return r;
                Sim rider = sPmnRider[id];
                Vector3 from = sPmnFrom[id];
                PmnForget(id);
                if (r == null || horse == null || rider == null || (way.PlanResult.Succeeded() && r.PlanResult.Succeeded())) return r;
                PmnSeen(id);
                if (!ShortcutOn("mountspot")) { PatchCounters()[kPmnSpot]++; return r; }
                Vector3 at = jig.Position, facing = jig.ForwardVector;
                for (int i = 0, asked = 0; i < kPmnPlaces && asked + 1 < kPmnPlans; i++)
                {
                    if (!PmnLay(jig, horse, rider, i)) continue;
                    asked++;
                    if (!PmnGoes(jig, horse, leaveOut, Vector3.Invalid)) continue;
                    asked++;
                    if (!PmnGoes(jig, rider, horse.ObjectId, from)) continue;
                    // found: now the game's own two ways, for this place only
                    Route r2 = jig.RouteToJigB(horse, leaveOut);
                    if (r2 == null || !r2.PlanResult.Succeeded()) break;
                    jig.PlanRouteToJigA(way, rider, horse.ObjectId, from);  // the same route object: the caller holds it already
                    PmnForget(id);
                    if (!way.PlanResult.Succeeded()) break;
                    PatchCounters()[kPmnSpot + 1]++;
                    return r2;
                }
                PmnPutBack(jig, at, facing);
                PatchCounters()[kPmnSpot + 3]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kPmnSpot + 2]++; }
            return r;
        }

        public abstract class PmnJigHook : SocialJigTwoPerson
        {
            public Route WayAHook(Route r, Sim actorA, ObjectGuid simObjIdToIgnore, Vector3 routeFromPoint)
            {
                Route way = WayAOrig(r, actorA, simObjIdToIgnore, routeFromPoint);
                PmnKeepWay((SocialJigTwoPerson)(object)this, way, actorA, routeFromPoint);
                return way;
            }
            public Route WayAOrig(Route r, Sim actorA, ObjectGuid simObjIdToIgnore, Vector3 routeFromPoint) { return null; } // receives SocialJigTwoPerson.PlanRouteToJigA
            public Route WayBHook(Sim actorB, ObjectGuid simObjIdToIgnore, Vector3 routeFromPoint)
            {
                Route r = WayBOrig(actorB, simObjIdToIgnore, routeFromPoint);
                SocialJigTwoPersonMountHorse jig = (object)this as SocialJigTwoPersonMountHorse;
                return jig == null ? r : PmnMount(jig, actorB, simObjIdToIgnore, r);
            }
            public Route WayBOrig(Sim actorB, ObjectGuid simObjIdToIgnore, Vector3 routeFromPoint) { return null; } // receives SocialJigTwoPerson.RouteToJigB
        }

        static float PmnFlat(Vector3 a, Vector3 b) { float x = a.x - b.x, z = a.z - b.z; return (float)Math.Sqrt(x * x + z * z); }

        static bool PmnHorseGoes(SocialJigTwoPersonLeftRight jig, Sim horse)
        {
            Route r = horse.CreateRoute();
            r.AddObjectToIgnoreForRoute(jig.ObjectId);
            return r.PlanToSlot(jig, jig.GetSlotForActor(horse)).Succeeded();
        }

        // Is this the game's search for a place to get off where the horse stands, and was the place found somewhere else?
        static bool PmnOff(Sim horse, Vector3 asked, Vector3 got, GF.FindGoodLocationStrategies how)
        {
            return horse != null && how == GF.FindGoodLocationStrategies.All && horse.CurrentInteraction is Sim.BeingDismounted && PmnFlat(asked, horse.Position) < 0.1f && PmnFlat(got, horse.Position) > 0.25f;
        }

        // The last search for a place to get off. The game searches twice with the same jig, mostly from the same spot: the second time the answer of the first is used.
        static ulong sPmnOffJig;
        static Vector3 sPmnOffFrom, sPmnOffAt, sPmnOffFacing;
        static bool sPmnOffFound;

        // Getting off: the rider is set down at the place itself, so only the horse has to walk.
        static void PmnDismount(SocialJigTwoPersonLeftRight jig, Sim horse, Sim rider, ref Vector3 position, ref Vector3 forward)
        {
            try
            {
                if (sPmnOffJig == jig.ObjectId.Value && PmnFlat(sPmnOffFrom, horse.Position) < 0.1f)
                {
                    if (!sPmnOffFound) return;
                    if (!jig.TryPlaceJigAndSetSide(sPmnOffAt, sPmnOffFacing)) { PmnPutBack(jig, position, forward); return; }
                    position = sPmnOffAt;
                    forward = sPmnOffFacing;
                    return;
                }
                if (PmnHorseGoes(jig, horse)) return;
                sPmnOffJig = jig.ObjectId.Value;
                sPmnOffFrom = horse.Position;
                sPmnOffFound = false;
                if (!ShortcutOn("mountspot")) { PatchCounters()[kPmnSpot]++; return; }
                for (int i = 0, asked = 0; i < kPmnPlaces && asked < kPmnPlans; i++)
                {
                    if (!PmnLay(jig, horse, rider, i)) continue;
                    asked++;
                    if (!PmnHorseGoes(jig, horse)) continue;
                    position = sPmnOffAt = jig.Position;
                    forward = sPmnOffFacing = jig.ForwardVector;
                    sPmnOffFound = true;
                    PatchCounters()[kPmnSpot + 1]++;
                    return;
                }
                PmnPutBack(jig, position, forward);
                PatchCounters()[kPmnSpot + 3]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kPmnSpot + 2]++; }
        }

        public abstract class PmnPlaceHook : SocialJigTwoPersonLeftRight
        {
            public bool PlaceHook(ref Vector3 position, ref Vector3 forward, GF.FindGoodLocationStrategies searchStrategies)
            {
                Vector3 asked = position;
                if (!PlaceOrig(ref position, ref forward, searchStrategies)) return false;
                if (PmnOff(SimB, asked, position, searchStrategies)) PmnDismount((SocialJigTwoPersonLeftRight)(object)this, SimB, SimA, ref position, ref forward);
                return true;
            }
            public bool PlaceOrig(ref Vector3 position, ref Vector3 forward, GF.FindGoodLocationStrategies searchStrategies) { return false; } // receives SocialJigTwoPersonLeftRight.TryPlaceAtGoodLocationNearbyAndSetSide
        }

        // ---- followanswer --------------------------------------------------------------------------------------------------

        // Has the pet that asked stopped following? Then its follow order is no longer in its queue.
        static bool PmnGaveUp(InteractionInstance request)
        {
            try
            {
                if (request.InteractionDefinition == null || request.InteractionDefinition.GetType() != sPmnReactDef) return false;
                InteractionInstance follow = sPmnFollow.GetValue(request.InteractionDefinition) as InteractionInstance;
                if (follow == null) return false;
                Sim pet = follow.InstanceActor;
                if (pet != null && !pet.HasBeenDestroyed && pet.InteractionQueue != null && (pet.InteractionQueue.HasInteraction(follow) || pet.InteractionQueue.TransitionInteraction == follow)) return false;
                bool on = ShortcutOn("followanswer");
                PatchCounters()[on ? kPmnAnswer + 1 : kPmnAnswer]++;
                return on;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kPmnAnswer + 2]++; return false; }
        }

        public class PmnAnswerHook
        {
            public bool RunHook() { return PmnGaveUp((InteractionInstance)(object)this) ? true : RunOrig(); }
            public bool RunOrig() { return false; } // receives Sim.ReactToPetFollow.Run
        }

        // ---- horseplayno ---------------------------------------------------------------------------------------------------

        // The first horse's order is refused, or starts its romp, as soon as the game has looked up the rule.
        static bool PmnAnswered(SocialInteraction first) { return first.IsRejected || first.mCurrentStateMachine != null; }

        static void PmnCountNo(InteractionInstance first)
        {
            if (first != null && first.IsRejected) PatchCounters()[kPmnPlay]++;
        }

        public abstract class PmnPlayHook : SocialInteractionB
        {
            public bool RunHook()
            {
                SocialInteraction first = LinkedInteractionInstance as SocialInteraction;
                if (first == null || !ShortcutOn("horseplayno"))
                {
                    bool r = RunOrig();
                    PmnCountNo(first);
                    return r;
                }
                // the game's half of the asked horse; new is only the wait for the answer and what a refusal leaves out
                Actor.OnSocializedWith();
                if (!Target.InteractionQueue.HasInteraction(first) && Target.InteractionQueue.TransitionInteraction != first) return false;
                if (!ReceiveSocialInteraction()) return false;
                while (!PmnAnswered(first) && !Actor.HasExitReason(ExitReason.Default) && Target.InteractionQueue.IsRunning(first, true)) Simulator.Sleep(0u);
                BeginCommodityUpdates();
                if (first.IsRejected)
                {
                    Rejected = true;
                    PatchCounters()[kPmnPlay + 1]++;
                }
                else if (first.mCurrentStateMachine != null)  // accepted; an order called off before the answer gets no romp and no moodlet either
                {
                    EnterStateMachine("Horseplay", "Enter", "x");
                    AnimateSim("Loop");
                    DoLoop(ExitReason.Default);
                    AnimateSim("Exit");
                    if (Actor.IsHorse) Actor.BuffManager.AddElement(BuffNames.AmusedWithTimeout, Origin.None);
                }
                if (!first.IsRejected) CopyExitReasonToLinkedInteraction();
                WaitForMasterInteractionToFinish();
                EndCommodityUpdates(true);
                WaitForSyncComplete();
                return true;
            }
            public bool RunOrig() { return false; } // receives Sim.HorseplayB.Run
        }
    }
}
