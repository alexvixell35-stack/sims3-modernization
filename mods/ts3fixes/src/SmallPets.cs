using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.Objects.Pets;
using Sims3.SimIFace;
using Sims3.SimIFace.Enums;
using Sims3.SimIFace.RouteDestinations;

namespace Ts3Fixes
{
    // Small pets that are carried, or live up a flight of steps (docs/12780). Two switches, both ON by default (EA bugs). No tuning change, nothing new in a save.
    //   petputdown  [125730-125732] Sim.PutDownPet.Run looks for one place near the carrier and does not ask for a way to it. When there is none, the order fails and the next
    //               order does the same again: the Sim carries the pet for hours. Here EA's method goes first; when it has failed, the next places are tried as EA does for toddlers (same room, front door, mailbox, lot
    //               corners), each with a planned way, and at last the pet is set down where the carrier stands. A place the player clicked stays as it is.
    //   puppypee    [125740-125743] stairs refuse puppies and kittens. Told to go outside, one that lives up the steps gives up with a gesture, until the accident. Here it goes to a
    //               litter box it can reach (kitten), or does it indoors at once: on a hard floor, away from bowls and doors.
    // Both hooks are always in and ask for their switch when they run. Another fix may hook the same methods (a better first place, the nearest outside door): every order works.
    public static partial class Fixes
    {
        const int kYptDown = 125730, kYptPee = 125740;  // would / done / errors; +3 of puppypee: sent to the litter box
        const BindingFlags kYptAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // At the end of ApplyTuned: our hooks are then the first to be asked.
        static void ApplySmallPets()
        {
            Patch(typeof(Sim.PutDownPet), "Run", Type.EmptyTypes, typeof(YptDownHook), "RunHook", "RunOrig");
            Patch(typeof(Sim.CatPee), "Run", Type.EmptyTypes, typeof(YptCatHook), "RunHook", "RunOrig");
            Patch(typeof(Sim.DogPee), "Run", Type.EmptyTypes, typeof(YptDogHook), "RunHook", "RunOrig");
        }

        static void YptError(string name, int slot, Exception e)
        {
            if (PatchCounters()[slot + 2]++ < 5) DiagLine(name + ": error " + e.GetType().Name + ": " + e.Message + " " + (e.StackTrace ?? "").Replace("\r", "").Replace("\n", " < "));
        }

        // ---- petputdown --------------------------------------------------------------------------------------------------

        // The carrier's side of the order, and not a place the player clicked.
        static bool YptMine(Sim.PutDownPet p)
        {
            return p.Actor != null && p.Actor.IsHuman && p.Target != null && YptCarries(p.Actor, p.Target)
                && (p.Destination == Vector3.Invalid || p.GetPriority().Level < InteractionPriorityLevel.UserDirected);
        }

        static bool YptCarries(Sim a, Sim pet)
        {
            CarryingPetPosture c = a.Posture as CarryingPetPosture;
            return c != null && c.CarriedPet == pet;
        }

        static void YptJig(Sim.PutDownPet p)
        {
            if (p.SocialJig != null && !p.SocialJig.HasBeenDestroyed) return;
            p.SocialJig = SocialJigTwoPerson.CreateJigForTwoPersonSocial(p.Actor, p.Target);
            p.SocialJig.RegisterParticipants(p.Actor, p.Target);
            p.SocialJig.SetHiddenFlags(HiddenFlags.Model);
            p.SocialJig.AddToWorld();
        }

        // The jig so that the carrier stands on its place already.
        static void YptJigAt(Sim.PutDownPet p, Vector3 stand, Vector3 fwd)
        {
            SocialJig j = p.SocialJig;
            j.SetPosition(stand);
            j.SetForward(fwd);
            j.SetPosition(stand + stand - j.GetPositionOfSlot(j.GetSlotForActor(p.Actor, true)));
        }

        static bool YptSucceeds(Route r) { return r != null && r.PlanResult.Succeeded(); }

        const int kYptPlaces = 8;

        // The planned way to a place for the two: 0 in this room, 1 near here as EA looks, 2 front door, 3 mailbox, 4-7 lot corners. Null: no such place.
        static Route YptWay(Sim.PutDownPet p, int where)
        {
            Sim a = p.Actor;
            Lot lot = a.LotCurrent;
            Vector3 at = a.Position, fwd = a.ForwardVector;
            if (where >= 2)
            {
                if (lot == null || lot.IsWorldLot) return null;
                GameObject near = where == 2 ? lot.FindFrontDoor() : where == 3 ? (GameObject)lot.FindMailbox() : null;
                if (where < 4 && near == null || where >= 4 && lot.Corners == null) return null;
                at = near != null ? near.Position : lot.Corners[where - 4];
                if (near != null) fwd = near.ForwardVector;
            }
            bool found = where == 0
                ? GlobalFunctions.FindGoodLocationNearby(p.SocialJig, ref at, ref fwd, 0f, GlobalFunctions.FindGoodLocationStrategies.SamePosition | GlobalFunctions.FindGoodLocationStrategies.SameRoom,
                    FindGoodLocationBooleans.PreferEmptyTiles | FindGoodLocationBooleans.Routable | FindGoodLocationBooleans.StayInRoom)
                : GlobalFunctions.FindGoodLocationNearby(p.SocialJig, ref at, ref fwd);
            if (!found) return null;
            p.SocialJig.SetPosition(at);
            p.SocialJig.SetForward(fwd);
            return p.SocialJig.RouteToJigA(a);
        }

        // EA found no place at all: its jig still stands where the search began, and there is no room there.
        static bool YptNoPlace(Sim.PutDownPet p)
        {
            SocialJig j = p.SocialJig;
            if (j == null || j.HasBeenDestroyed) return false;
            Vector3 from = p.Destination != Vector3.Invalid ? p.Destination : p.Actor.Position;
            return YptNear(j.GetPositionOfSlot(j.GetSlotForActor(p.Actor, true)), from, 0.1f) && !World.TestObjectPlacement(j.ObjectId, TestObjectPlacementBooleans.Routable, from);
        }

        // The walk began and ended on the way (the new plan found none, a doorway was not given): EA's DoRoute then leaves no exit reason. The carrier is not on its place of EA's jig,
        // and both halves of the order are still wanted. After a finished walk it stands there, so a refused or called-off meeting of the two is not taken for a walk.
        static bool YptCutShort(Sim.PutDownPet p)
        {
            SocialJig j = p.SocialJig;
            InteractionInstance other = p.LinkedInteractionInstance;
            if (j == null || j.HasBeenDestroyed || other == null || other.Cancelled || !p.Target.InteractionQueue.HasInteraction(other) || !p.SafeToSync()) return false;
            Vector3 to = j.GetPositionOfSlot(j.GetSlotForActor(p.Actor, true)), at = p.Actor.Position;
            return !YptNear(to, at, 0.3f) || Math.Abs(to.y - at.y) > 1f;
        }

        // After EA's method has failed: was it the place or the walk, and is the pet still in the arms? An order that was cancelled stays over. With the switch off it is counted only.
        static bool YptStill(Sim.PutDownPet p)
        {
            try
            {
                Sim a = p.Actor;
                if (a == null || a.HasBeenDestroyed || p.Target == null || p.Target.HasBeenDestroyed || !YptCarries(a, p.Target)) return false;
                if (p.Cancelled || a.HasExitReason(ExitReason.Default & ~ExitReason.RouteFailed)) return false;
                if (!a.HasExitReason(ExitReason.RouteFailed) && !YptNoPlace(p) && !YptCutShort(p)) return false;
                if (ShortcutOn("petputdown")) return true;
                PatchCounters()[kYptDown]++;
                return false;
            }
            catch (ResetException) { throw; }
            catch (Exception e) { YptError("petputdown", kYptDown, e); return false; }
        }

        // May the walk go on? The mark of the failed walk is taken off; every other reason to stop counts.
        static bool YptGoOn(Sim a)
        {
            a.RemoveExitReason(ExitReason.RouteFailed);
            return !a.HasExitReason(ExitReason.Default);
        }

        // The set-down itself is not guarded: an error there is the game's to handle, as in EA's method, or the two would keep half a posture.
        static bool YptDown(Sim.PutDownPet p)
        {
            if (!YptArrive(p) || !YptCarries(p.Actor, p.Target) || !p.SafeToSync() || !p.StartSync(true)) return false;
            YptSetDown(p);
            PatchCounters()[kYptDown + 1]++;
            return true;
        }

        // The carrier stands where the pet can be set down.
        static bool YptArrive(Sim.PutDownPet p)
        {
            try
            {
                Sim a = p.Actor, pet = p.Target;
                if (!YptGoOn(a)) return false;
                if (p.LinkedInteractionInstance == null)
                {
                    p.LinkedInteractionInstance = Sim.PutDownPet.Singleton.CreateInstance(a, pet, p.GetPriority(), false, p.CancellableByPlayer);
                    if (!pet.InteractionQueue.AddNext(p.LinkedInteractionInstance)) return false;
                }
                YptJig(p);
                return YptWalk(p) || YptGoOn(a) && YptAtFeet(p);
            }
            catch (ResetException) { throw; }
            catch (Exception e) { YptError("petputdown", kYptDown, e); return false; }
        }

        // To the first place with a way. A walk that is stopped underway: the next place, at most three walks.
        static bool YptWalk(Sim.PutDownPet p)
        {
            int walks = 0;
            for (int i = 0; i < kYptPlaces && walks < 3; i++)
            {
                Route r = YptWay(p, i);
                if (!YptSucceeds(r)) continue;
                walks++;
                r.DoRouteFail = false;
                if (p.Actor.DoRoute(r)) return true;
                if (!YptGoOn(p.Actor)) return false;
            }
            return false;
        }

        // How well can the pet stand there? 0 not (another room, a step down, water), 1 cramped or behind something, 2 it can walk there from the carrier without a way round.
        static int YptStand(Sim.PutDownPet p)
        {
            Vector3 from = p.Actor.Position, to = YptPetPlace(p), floor = World.SnapToFloor(to);
            if (World.GetRoomId(to) != World.GetRoomId(from) || Math.Abs(floor.y - from.y) > 0.35f || World.IsInPool(to)) return 0;
            TerrainType t = World.GetTerrainType(to);
            if (t == TerrainType.WorldSea || t == TerrainType.WorldPond || t == TerrainType.LotPool || t == TerrainType.LotPond) return 0;
            // the jig lies there and is locked: with its key and ignored, as EA's own ways to it
            Route r = p.Target.CreateRoute();
            r.SetOption(Route.RouteOption.UseAutoSlotFootprintLocking, false);
            r.SetLockKeys(p.SocialJig.ObjectId.mValue);
            r.AddObjectToIgnoreForRoute(p.SocialJig.ObjectId);
            r.AddObjectToIgnoreForRoute(p.Actor.ObjectId);
            return r.PlanToPointFromPoint(from, to).Succeeded() && r.GetDistanceRemaining() <= 2f * (to - from).Length() + 1f ? 2 : 1;
        }

        static Slot YptPetSlot(Sim.PutDownPet p) { return p.Target.SimDescription.ChildOrBelow ? SocialJigTwoPerson.RoutingSlots.SimBPuppyKitten : SocialJigTwoPerson.RoutingSlots.SimBSmallPet; }
        static Vector3 YptPetPlace(Sim.PutDownPet p) { return p.SocialJig.GetPositionOfSlot(YptPetSlot(p)); }

        static Vector3 YptTurn(Vector3 f, double a)
        {
            float c = (float)Math.Cos(a), s = (float)Math.Sin(a);
            return new Vector3(f.x * c + f.z * s, 0f, f.z * c - f.x * s);
        }

        // The best of eight sides of the carrier, straight ahead first; answers how well the pet can stand there.
        static int YptSide(Sim.PutDownPet p, Vector3 ahead, ref Vector3 side)
        {
            int best = 0, which = 0;
            for (int i = 0; i < 8 && best < 2; i++)
            {
                Vector3 f = YptTurn(ahead, (i + 1) / 2 * (i % 2 == 0 ? 1 : -1) * Math.PI / 4.0);
                YptJigAt(p, p.Actor.Position, f);
                int n = YptStand(p);
                if (n > best) { best = n; side = f; which = i; }
            }
            if (PatchCounters()[kYptDown + 1] < 20) DiagLine("petputdown: at the feet of " + p.Actor.FullName + ": side " + which + " of 8, " + (best == 2 ? "the pet can walk on" : best == 1 ? "cramped" : "none will do"));
            return best;
        }

        // No place at all: the pet is set down where the carrier stands.
        static bool YptAtFeet(Sim.PutDownPet p)
        {
            Sim a = p.Actor;
            Vector3 ahead = a.ForwardVector, side = ahead;
            if (YptSide(p, ahead, ref side) == 0) return false;
            YptJigAt(p, a.Position, side);
            if (side.x * ahead.x + side.z * ahead.z < 0.99f)
            {
                Route r = a.RoutingComponent.CreateRouteTurnToFace(YptPetPlace(p));
                r.AddObjectToIgnoreForRoute(p.SocialJig.ObjectId);
                r.DoRouteFail = false;
                a.DoRoute(r);
                if (!YptGoOn(a)) return false;
                YptJigAt(p, a.Position, a.ForwardVector);
            }
            return YptStand(p) > 0;
        }

        // The game's own movement of the two (state "PutDown" of their common state machine), then both stand.
        static void YptSetDown(Sim.PutDownPet p)
        {
            Sim a = p.Actor, pet = p.Target;
            p.StandardEntry(false);
            p.BeginCommodityUpdates();
            StateMachineClient smc = a.Posture.CurrentStateMachine;
            pet.UnParent(YptPetPlace(p), p.SocialJig.GetForwardOfSlot(YptPetSlot(p)));
            smc.SetActor("socialJig", p.SocialJig);
            smc.RequestState(false, "x", "PutDown");
            smc.RequestState(true, "y", "PutDown");
            smc.RequestState(false, "x", "Exit");
            smc.RequestState(true, "y", "Exit");
            YptStandUp(a);
            YptStandUp(pet);
            p.EndCommodityUpdates(true);
            p.FinishLinkedInteraction(true);
            p.WaitForSyncComplete();
            p.StandardExit(false);
        }

        static void YptStandUp(Sim s)
        {
            s.Posture = s.Standing;
            s.SimRoutingComponent.EnableDynamicFootprint();
            s.SimRoutingComponent.ForceUpdateDynamicFootprint();
        }

        public class YptDownHook
        {
            public bool RunHook()
            {
                Sim.PutDownPet p = (Sim.PutDownPet)(object)this;
                bool mine = YptMine(p);
                return RunOrig() || mine && YptStill(p) && YptDown(p);
            }
            public bool RunOrig() { return false; } // receives Sim.PutDownPet.Run
        }

        // ---- puppypee ----------------------------------------------------------------------------------------------------

        // The lot corners and the middle of its sides, as EA's own question "can one leave from here".
        static bool YptLeaves(Route r, Lot lot)
        {
            if (lot.Corners == null) return true;
            r.SetOption(Route.RouteOption.EnableWaterPlanning, false);
            for (int i = 0; i < 8; i++)
            {
                RadialRangeDestination d = new RadialRangeDestination();
                d.mCenterPoint = i < 4 ? lot.Corners[i] : (lot.Corners[i - 4] + lot.Corners[(i - 3) % 4]) * 0.5f;
                d.mfMinRadius = 0f;
                d.mfMaxRadius = lot.IsHouseboatLot() ? 2f : 1f;
                r.AddDestination(d);
            }
            return r.Plan().Succeeded();
        }

        // A puppy or kitten indoors with no way out, where a grown pet has one: the steps hold it, not a door the player has locked.
        static bool YptBehindSteps(Sim a)
        {
            Lot lot = a == null || a.SimDescription == null || !(a.IsPuppy || a.IsKitten) ? null : a.LotCurrent;
            if (lot == null || lot.IsWorldLot || a.IsOutside) return false;
            Door used = null;
            Route r = null;
            if (lot.RouteToDoor(lot.FindFrontDoor(), a, Sim.MinDistanceFromDoorWhenGoingIntoYard, Sim.MaxDistanceFromDoorWhenGoingIntoYard, ref used, true, ref r, false, true, null, float.MaxValue)) return false;
            return !YptLeaves(a.CreateRoute(), lot) && YptLeaves(a.SimRoutingComponent.CreateRouteAsAdult(), lot);
        }

        static readonly Type sYptUseBox = typeof(LitterBox).GetNestedType("UseLitterBox", kYptAll);
        static readonly FieldInfo sYptBoxOrder = sYptUseBox == null ? null : sYptUseBox.GetField("Singleton", kYptAll), sYptBoxSlots = typeof(LitterBox).GetField("mRouteSlotsPet", kYptAll);

        // The nearest litter box a kitten can reach, clean enough; three are asked at most.
        static LitterBox YptBox(Sim a)
        {
            if (sYptBoxOrder == null || sYptBoxSlots == null) return null;
            List<LitterBox> boxes = new List<LitterBox>(a.LotCurrent.GetObjects<LitterBox>());
            for (int asked = 0; asked < 3; asked++)
            {
                LitterBox next = null;
                float far = float.MaxValue;
                foreach (LitterBox b in boxes)
                {
                    if (b.InUse || b.Cleanable != null && b.Cleanable.VisualDirtyState == CleanableComponent.DirtyState.VeryDirty) continue;
                    float q = (b.Position - a.Position).LengthSqr();
                    if (q < far) { far = q; next = b; }
                }
                if (next == null) return null;
                if (a.CreateRoute().PlanToSlot(next, (Slot[])sYptBoxSlots.GetValue(null)).Succeeded()) return next;
                boxes.Remove(next);
            }
            return null;
        }

        static bool YptNear(Vector3 a, Vector3 b, float r) { float x = a.x - b.x, z = a.z - b.z; return x * x + z * z < r * r; }

        // By the sound of the steps, as the game tells sand from other ground. Its name for carpet is "cpet" (SurfaceTypes; answered in the run of 2 January 2027).
        static bool YptCarpet(Lot lot, Vector3 at) { return (World.GetFloorSurfaceType(lot.LotId, at) ?? "").ToLowerInvariant().IndexOf("cpet", StringComparison.Ordinal) >= 0; }

        // Not at a bowl, not in a doorway; with "hard" no carpet or rug either.
        static bool YptFits(Lot lot, int room, Vector3 at, bool hard)
        {
            if (hard && YptCarpet(lot, at) || ShlNearPortal(lot, at)) return false;
            if (hard) foreach (IRug o in lot.GetObjectsInRoom<IRug>(room)) if (YptNear(o.Position, at, 1.7f)) return false;
            foreach (PetBowl o in lot.GetObjectsInRoom<PetBowl>(room)) if (YptNear(o.Position, at, 1.3f)) return false;
            return true;
        }

        // Hard floor if there is some near, else any place away from bowls and doorways. None: where it is.
        static void YptToHardFloor(Sim a) { if (!YptToPlace(a, true)) YptToPlace(a, false); }

        // Walks to the nearest fitting place of this room: 0.7 to 3.5 m away, three ways are planned at most. False: none found.
        static bool YptToPlace(Sim a, bool hard)
        {
            Lot lot = a.LotCurrent;
            Vector3 from = a.Position;
            int room = World.GetRoomId(from), plans = 0;
            if (YptFits(lot, a.RoomId, from, hard)) return true;
            for (int i = 0; i < 40 && plans < 3; i++)
            {
                double t = i % 8 * Math.PI / 4.0;
                float far = 0.7f * (i / 8 + 1);
                Vector3 at = World.SnapToFloor(new Vector3(from.x + far * (float)Math.Cos(t), from.y, from.z + far * (float)Math.Sin(t)));
                if (Math.Abs(at.y - from.y) > 0.2f || World.GetRoomId(at) != room || !YptFits(lot, a.RoomId, at, hard) || !World.TestObjectPlacement(a.ObjectId, TestObjectPlacementBooleans.Routable, at)) continue;
                Route r = a.CreateRoute();
                plans++;
                if (!r.PlanToPoint(at).Succeeded()) continue;
                r.DoRouteFail = false;
                a.DoRoute(r);
                return true;
            }
            return false;
        }

        // 0: on with EA's method. 1: the litter box comes next, this order is done. 2: cancelled on the way.
        static int YptPee(InteractionInstance i, InteractionDefinition indoors, bool box)
        {
            try
            {
                Sim a = i.InstanceActor;
                if (object.ReferenceEquals(i.InteractionDefinition, indoors) || !YptBehindSteps(a)) return 0;
                int[] c = PatchCounters();
                if (!ShortcutOn("puppypee")) { c[kYptPee]++; return 0; }
                LitterBox to = box ? YptBox(a) : null;
                if (to != null && i.TryPushAsContinuation((InteractionDefinition)sYptBoxOrder.GetValue(null), to)) { c[kYptPee + 1]++; c[kYptPee + 3]++; return 1; }
                YptToHardFloor(a);
                if (!YptGoOn(a)) return 2;
                i.InteractionObjectPair = new InteractionObjectPair(indoors, a);  // EA's own indoor order: no walk, the rest is the same
                c[kYptPee + 1]++;
                return 0;
            }
            catch (ResetException) { throw; }
            catch (Exception e) { YptError("puppypee", kYptPee, e); return 0; }
        }

        public class YptCatHook
        {
            public bool RunHook()
            {
                Sim.CatPee p = (Sim.CatPee)(object)this;
                int n = p.FromLitterBox ? 0 : YptPee(p, Sim.CatPee.PeeIndoorSingleton, true);
                return n == 0 ? RunOrig() : n == 1;
            }
            public bool RunOrig() { return false; } // receives Sim.CatPee.Run
        }

        public class YptDogHook
        {
            public bool RunHook()
            {
                int n = YptPee((InteractionInstance)(object)this, Sim.DogPee.PeeIndoorSingleton, false);
                return n == 0 ? RunOrig() : n == 1;
            }
            public bool RunOrig() { return false; } // receives Sim.DogPee.Run
        }
    }
}
