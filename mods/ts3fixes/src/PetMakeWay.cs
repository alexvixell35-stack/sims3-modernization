using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Routing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Fixes
{
    // docs/12784, four switches, all ON by default. No tuning change, nothing new in a save. [verified, decompiled; simler90's core has the same bodies]
    // bigbodypush: a Sim who waits for a place that is taken looks for the one to ask aside within 0.5 or 0.6 m of it, measured to the middle of the body. A horse reaches
    //   1.1 m forward and 1.4 m back, so nobody is found and nobody is asked. Here: horses and deer whose body covers the place are asked too, with the game's own push and its
    //   own filters. Not the target of the Sim's order, not a ridden or led horse. The answer to the caller stays the game's.
    // bigstep: BePushed.Run raises the distance for horses, foals, deer and large dogs. A push in mid walk and the last step out of someone's way do not. Here: the same least
    //   distances for every push. When there is no such place in the room, the shorter step is planned as before.
    // smallways: a galloping unicorn counts as a galloping horse for the two rules that name the gaits; an animal that follows gives up after the third failure in a row.
    // petstairstart: stairflow and stairchain leave out the start animation after a flight of steps, for animals too. Without it the engine puts back the walk state saved before
    //   the steps. Here: animals get the game's own answer. A precaution: NOT shown to be the cause of the dog that stands for hours (docs/12775).
    public static partial class Fixes
    {
        const int kMwyBody = 125880;   // places under a horse whom nobody asks (off) / who was asked (on) / errors
        const int kMwyStep = 125885;   // pushes with a short step (off) / with the animal's own distance (on) / errors / no such place, short step planned
        const int kMwySmall = 125890;  // a galloping unicorn stopped or pushed (off) / passes (on) / errors / third failure, the order goes on (off) / ends (on)
        const int kMwyStair = 125910;  // animals without the start animation after steps (off) / with it (on) / errors
        const float kMwyReach = 2f;    // m beyond the game's own radius in which the middle of a horse is looked for

        // What a check looks at: its own animal only. mwyPlanned: how far away the last step planned for it ends.
        static ulong sMwyWatch;
        static float sMwyPlanned = -1f;
        static float sMwyMin, sMwyMax;  // and the distances it was planned with
        static Vector3 sMwyFrom;      // and where the animal stood then

        static readonly FieldInfo sMwyFails = typeof(Sim.PetFollow).GetField("mRouteFailures", kInstAll);
        static readonly FieldInfo sMwyMaxFails = typeof(Sim.PetFollow).GetField("kMaxRouteFailures", kStaticAll);

        static void ApplyPetMakeWay()
        {
            Patch(typeof(RoutingComponent), "PushSims", new Type[] { typeof(Vector3), typeof(float), typeof(bool) }, typeof(MwyPushHook), "PushHook", "PushOrig");
            Patch(typeof(SimRoutingComponent), "PlanRouteForPush", new Type[] { typeof(Sim), typeof(Sim), typeof(float), typeof(float) }, typeof(MwyStepHook), "PlanHook", "PlanOrig");
            Patch(typeof(SimRoutingComponent), "get_CanBePushedShared", Type.EmptyTypes, typeof(MwyGaitHook), "SharedHook", "SharedOrig");
            if (sSpsSim == null) AppliedLog().Add("smallways: not found: SimSteeringAdaptor.mRoutingSim");
            else Patch(typeof(SimSteeringAdaptor), "HandleEventEncounteredObstacles", null, typeof(MwySteerHook), "MeetHook", "MeetOrig");  // over SpsSteerHook
            if (sMwyFails == null || sMwyMaxFails == null) AppliedLog().Add("smallways: not found: PetFollow.mRouteFailures / kMaxRouteFailures");
            else Patch(typeof(Sim.PetFollow), "LoopDelegate", new Type[] { typeof(StateMachineClient), typeof(InteractionInstance.LoopData) }, typeof(MwyFollowHook), "LoopHook", "LoopOrig");
            Patch(typeof(PortalAnimateThroughAction), "get_UseStartAnimWhenExitingPortal", Type.EmptyTypes, typeof(MwyStairHook), "StartHook", "StartOrig");  // over SflExitHook
        }

        // ---- bigbodypush ----

        // The same rectangle as DynamicSimFootprint: metres forward (TopLeft.y), back (BottomRight.y), to the side (TopLeft.x) and the other side (BottomRight.x).
        static bool MwyCovers(Sim animal, Vector3 pos, float more)
        {
            Rect r = Route.GetDynamicAvoidanceFootprintRectForAgeSpecies(animal.SimDescription.Age | animal.SimDescription.Species);
            Vector3 d = pos - animal.PositionOnFloor;
            if (Math.Abs(d.y) > 1f) return false;  // another floor
            d.y = 0f;
            float along = d * animal.ForwardVector, side = d * animal.SideVector;
            return along <= r.TopLeft.y + more && along >= -(r.BottomRight.y + more) && side <= r.TopLeft.x + more && side >= -(r.BottomRight.x + more);
        }

        static bool MwyMayAsk(Sim walker, Sim animal)
        {
            if (animal == null || animal == walker || animal.HasBeenDestroyed || animal.SimDescription == null || animal.SimRoutingComponent == null || animal.InteractionQueue == null) return false;
            if (!animal.IsHorse && !animal.IsDeer) return false;
            if (animal.IsInBeingRiddenPosture || animal.Posture is HorseBeingLedPosture || animal.RoutingComponent.RoutingParent != null) return false;
            if (animal.Posture is TiedToPost || animal.Posture is IInBoxStallPosture) return false;  // it cannot step aside from there
            InteractionInstance order = walker.InteractionQueue == null ? null : walker.InteractionQueue.RunningInteraction;
            return order == null || order.Target != animal;
        }

        // Is it being asked aside already?
        static bool MwyAsked(Sim animal) { return animal.InteractionQueue.HasInteractionOfType(SimRoutingComponent.BePushed.Singleton) || animal.SimRoutingComponent.IsInvolvedInPush; }

        // The horses and deer over the place whom the game's own search (the middle within the radius) leaves out. null = none.
        static List<Sim> MwyOver(Sim walker, Vector3 pos, float radius)
        {
            List<Sim> found = null;
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>(pos, radius + kMwyReach))
            {
                if (!MwyMayAsk(walker, s)) continue;
                if ((s.Position - pos).LengthSqr() <= radius * radius || !MwyCovers(s, pos, radius)) continue;
                if (MwyAsked(s) || !RoutingComponent.IsSimPushable(walker, s)) continue;
                if (found == null) found = new List<Sim>();
                found.Add(s);
            }
            return found;
        }

        static void MwyAskOver(Sim walker, Vector3 pos, float radius)
        {
            try
            {
                if (walker == null || radius > 1f || walker.SimDescription == null) return;
                List<Sim> over = MwyOver(walker, pos, radius);
                if (over == null) return;
                if (!ShortcutOn("bigbodypush")) { PatchCounters()[kMwyBody]++; return; }
                // Its answer says more than "asked": it is false as well when the walker still has the exit reason of a cancelled order. So count who was asked.
                RoutingComponent.PushSimsStatic(walker, over, SimRoutingComponent.PushSimsAwayDistanceMin, SimRoutingComponent.PushSimsAwayDistanceMax, false, false);
                for (int i = 0; i < over.Count; i++) if (MwyAsked(over[i])) PatchCounters()[kMwyBody + 1]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kMwyBody + 2]++; }
        }

        public abstract class MwyPushHook : RoutingComponent
        {
            public bool PushHook(Vector3 pos, float radius, bool waitForPushes)
            {
                if (!waitForPushes) MwyAskOver(Owner as Sim, pos, radius);  // the two callers that only ask; the others wait for the pushed ones themselves
                return PushOrig(pos, radius, waitForPushes);
            }
            public bool PushOrig(Vector3 pos, float radius, bool waitForPushes) { return false; } // receives RoutingComponent.PushSims(Vector3, float, bool)
        }

        // ---- bigstep ----

        // The least distances of BePushed.Run for this animal. false = a person or a small animal, or far enough already.
        static bool MwyRaise(Sim s, ref float min, ref float max)
        {
            float a, b;
            if (s == null || s.SimDescription == null) return false;
            if ((s.IsHorse && s.SimDescription.AdultOrAbove) || s.IsDeer) { a = SimRoutingComponent.PushHorsesAwayDistanceMin; b = SimRoutingComponent.PushHorsesAwayDistanceMax; }
            else if (s.IsFoal) { a = SimRoutingComponent.PushFoalsAwayDistanceMin; b = SimRoutingComponent.PushFoalsAwayDistanceMax; }
            else if (s.IsFullSizeDog && s.SimDescription.AdultOrAbove) { a = SimRoutingComponent.PushDogsAwayDistanceMin; b = SimRoutingComponent.PushDogsAwayDistanceMax; }
            else return false;
            if (min >= a && max >= b) return false;
            min = Math.Max(min, a);
            max = Math.Max(max, b);
            return true;
        }

        static bool MwyStep(Sim pushee, ref float min, ref float max)
        {
            try
            {
                float a = min, b = max;
                if (!MwyRaise(pushee, ref a, ref b)) return false;
                if (!ShortcutOn("bigstep")) { PatchCounters()[kMwyStep]++; return false; }
                min = a;
                max = b;
                return true;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kMwyStep + 2]++; return false; }
        }

        static void MwyNote(Sim pushee, Route r, float min, float max)
        {
            if (pushee == null || pushee.ObjectId.Value != sMwyWatch || r == null) return;
            sMwyFrom = pushee.Position;
            sMwyMin = min;
            sMwyMax = max;
            Vector3 d = r.PlanResult.mDestination - pushee.Position;
            d.y = 0f;
            sMwyPlanned = r.PlanResult.Succeeded() ? d.Length() : -2f;
        }

        public class MwyStepHook
        {
            public static Route PlanHook(Sim pushee, Sim pusher, float fMinRadius, float fMaxRadius)
            {
                float min = fMinRadius, max = fMaxRadius;
                bool more = MwyStep(pushee, ref min, ref max);
                Route r = PlanOrig(pushee, pusher, min, max);
                if (more)
                {
                    bool got = r != null && r.PlanResult.Succeeded();
                    PatchCounters()[got ? kMwyStep + 1 : kMwyStep + 3]++;
                    if (!got)
                    {
                        min = fMinRadius;  // a small room: the short step is better than none
                        max = fMaxRadius;
                        r = PlanOrig(pushee, pusher, min, max);
                    }
                }
                MwyNote(pushee, r, min, max);
                return r;
            }
            public static Route PlanOrig(Sim pushee, Sim pusher, float fMinRadius, float fMaxRadius) { return null; } // receives SimRoutingComponent.PlanRouteForPush
        }

        // ---- smallways ----

        static bool MwyUnicornGait(Sim.WalkStyle w) { return w == Sim.WalkStyle.UnicornRun || w == Sim.WalkStyle.UnicornGallopFaster || w == Sim.WalkStyle.UnicornGallopFastest; }

        // May this one be pushed off its way? The game says yes; a galloping unicorn may not, like a horse.
        static bool MwyPushable(SimRoutingComponent rc)
        {
            try
            {
                if (!MwyUnicornGait(rc.CurrentWalkStyle)) return true;
                bool on = ShortcutOn("smallways");
                PatchCounters()[on ? kMwySmall + 1 : kMwySmall]++;
                return !on;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kMwySmall + 2]++; return true; }
        }

        public abstract class MwyGaitHook : SimRoutingComponent
        {
            public bool SharedHook() { return SharedOrig() && MwyPushable((SimRoutingComponent)(object)this); }
            public bool SharedOrig() { return false; } // receives SimRoutingComponent.get_CanBePushedShared
        }

        // The things in the way without the Sims a galloping horse would pass. The same list when nothing changes.
        static List<ObjectGuid> MwyPass(object steering, List<ObjectGuid> met)
        {
            try
            {
                Sim s = met == null || met.Count == 0 ? null : sSpsSim.GetValue(steering) as Sim;
                if (s == null || !s.IsUnicorn || s.SimRoutingComponent == null || !MwyUnicornGait(s.SimRoutingComponent.CurrentWalkStyle)) return met;
                List<ObjectGuid> rest = new List<ObjectGuid>(met.Count);
                foreach (ObjectGuid id in met)
                {
                    Sim o = id.ObjectFromId<Sim>();
                    if (o == null || o.SimDescription == null || !o.SimDescription.ToddlerOrAbove) rest.Add(id);
                }
                if (rest.Count == met.Count) return met;
                bool on = ShortcutOn("smallways");
                PatchCounters()[on ? kMwySmall + 1 : kMwySmall]++;
                return on ? rest : met;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kMwySmall + 2]++; return met; }
        }

        public class MwySteerHook
        {
            public bool MeetHook(RouteContext context, ref List<ObjectGuid> obstacles, bool bForceReplan)
            {
                List<ObjectGuid> left = MwyPass(this, obstacles);  // the caller's own list stays as it is
                return MeetOrig(context, ref left, bForceReplan);
            }
            public bool MeetOrig(RouteContext context, ref List<ObjectGuid> obstacles, bool bForceReplan) { return false; } // receives HandleEventEncounteredObstacles (with SpsSteerHook)
        }

        static void MwyGiveUp(Sim.PetFollow f)
        {
            try
            {
                if (f.Actor == null || (int)sMwyFails.GetValue(f) < (int)sMwyMaxFails.GetValue(null) || f.Actor.HasExitReason(ExitReason.RouteFailed)) return;
                bool on = ShortcutOn("smallways");
                PatchCounters()[on ? kMwySmall + 4 : kMwySmall + 3]++;
                if (on) f.Actor.AddExitReason(ExitReason.RouteFailed);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kMwySmall + 2]++; }
        }

        public class MwyFollowHook : Sim.PetFollow
        {
            public void LoopHook(StateMachineClient smc, LoopData loopData)
            {
                LoopOrig(smc, loopData);
                MwyGiveUp((Sim.PetFollow)(object)this);
            }
            public void LoopOrig(StateMachineClient smc, LoopData loopData) { } // receives Sim.PetFollow.LoopDelegate
        }

        // ---- petstairstart ----

        // Our stair fixes said "no start animation". For an animal: the game's own answer.
        static bool MwyStart(Sim s, GameObject portal)
        {
            try
            {
                if (s == null || s.SimDescription == null || s.IsHuman || portal == null || portal.PortalComponent == null || !portal.PortalComponent.UseStartAnimWhenExitingPortal) return false;
                bool on = ShortcutOn("petstairstart");
                PatchCounters()[on ? kMwyStair + 1 : kMwyStair]++;
                return on;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kMwyStair + 2]++; return false; }
        }

        public class MwyStairHook : PortalAnimateThroughAction
        {
            public bool StartHook() { return StartOrig() || MwyStart(mRoutingSim, mPortalObject); }
            public bool StartOrig() { return true; } // receives the getter UseStartAnimWhenExitingPortal (with SflExitHook)
        }
    }
}
