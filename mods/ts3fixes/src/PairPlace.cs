using System;
using System.Collections.Generic;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.RouteDestinations;
using GF = Sims3.Gameplay.GlobalFunctions;

namespace Ts3Fixes
{
    // docs/12793: a social of a pair with an animal looks for another place when its first one cannot be reached. Switch pairplace, ON.
    // The game sets the place of the pair (SocialJigTwoPerson) near the partner and plans both walks to it once, in SocialInteraction.ReceiveSocialInteraction (the
    // partner's own task). It never asks before whether the one who starts can get to that place, and when he cannot, the social ends.
    // Here: after such a failure at most two other places, each planned for both before it is kept:
    //   1  at the end of the way the starter does have to the partner (a ring as wide as the place, as the game's own question in PlaceJig)
    //   2  near the starter, when the partner is at most kPrpNear away; also when the starter has no way to him, for he may have one out
    // The moved jig is the only change: the game plans the partner's walk to it by itself. When nothing works the jig goes back and the social ends as before.
    // Off: one line with the measurements. ReceiveSocialInteraction and our ReceiveHook have sleeping Sims in saves, so their bodies stay as they are: the call is
    // recognised by the partner's order (PrpPartner). PrsJigHook (WooHooSnap.cs) is on the same method; this hook goes over it and plans through it.
    public static partial class Fixes
    {
        const int kPrp = 126170;
        const float kPrpNear = 10f;     // metres: farther away the starter's place is no meeting point
        const float kPrpRing = 1f;      // metres the ring around the partner may be wider than the place
        const float kPrpShift = 6f;     // metres the game's search may move a place away from where it was asked for
        const float kPrpPause = 30f;    // game minutes a pair waits after no other place worked

        static readonly Dictionary<string, DateAndTime> sPrpTried = new Dictionary<string, DateAndTime>();
        static readonly List<SocialJigTwoPerson> sPrpBusyJigs = new List<SocialJigTwoPerson>();
        static readonly LineCapCore sPrpCap = new LineCapCore(20, 60000, 300);
        static string sPrpLast = "";

        static void ApplyPairPlace()
        {
            Patch(typeof(SocialJigTwoPerson), "PlanRouteToJigA", new Type[] { typeof(Route), typeof(Sim), typeof(ObjectGuid), typeof(Vector3) }, typeof(PrpJigHook), "PlaceHook", "PlaceOrig");
        }

        // `this` is the game's two-person jig.
        public abstract class PrpJigHook : SocialJigTwoPerson
        {
            public Route PlaceHook(Route r, Sim actorA, ObjectGuid simObjIdToIgnore, Vector3 routeFromPoint)
            {
                Route way = PlaceOrig(r, actorA, simObjIdToIgnore, routeFromPoint);
                if (way == null || way.PlanResult.Succeeded()) return way;
                return PrpOther((SocialJigTwoPerson)(object)this, actorA, simObjIdToIgnore, routeFromPoint, way);
            }
            public Route PlaceOrig(Route r, Sim actorA, ObjectGuid simObjIdToIgnore, Vector3 routeFromPoint) { return null; } // receives SocialJigTwoPerson.PlanRouteToJigA
        }

        // ---- who ----

        // The partner, when his task is now planning the two walks of their social to this jig; else null.
        static Sim PrpPartner(SocialJigTwoPerson jig, Sim starter)
        {
            if (starter == null || starter.HasBeenDestroyed || jig.HasBeenDestroyed || !jig.InWorld) return null;
            Sim partner = GameObject.GetObject(Simulator.CurrentTask) as Sim;
            if (partner == null || partner == starter || partner.HasBeenDestroyed) return null;
            SocialInteraction mine = partner.CurrentInteraction as SocialInteraction;
            if (mine == null || mine.SocialJig != jig || mine.LinkedInteractionInstance == null || mine.LinkedInteractionInstance.InstanceActor != starter) return null;
            return partner.SynchronizationRole == Sim.SyncRole.Receiver && partner.SynchronizationLevel == Sim.SyncLevel.Started && partner.SynchronizationTarget == starter ? partner : null;
        }

        // Neither ridden, led, tied, in a stall, carried nor in anything else.
        static bool PrpFree(Sim s) { return s.Posture != null && s.Posture.AllowsRouting() && s.Posture.Container == s; }

        // Jigs the game does not place by its plain search beside the partner.
        static bool PrpOwnPlace(SocialJigTwoPerson jig)
        {
            return jig is SocialJigTwoPersonMountHorse || jig is SocialJigTwoPersonLeftRight || jig is SocialJigTwoPersonHorseKick || jig is SocialJigTwoPersonNurseFoal || jig is SocialJigTwoPersonOnWorldLot;
        }

        // Why this pair is left alone; null: it is not.
        static string PrpLeft(SocialJigTwoPerson jig, Sim starter, Sim partner)
        {
            if (PrpOwnPlace(jig)) return "a place of a special kind";
            if (!PrpFree(starter)) return "the starter is ridden, led, tied or in something";
            if (!PrpFree(partner)) return "the partner is ridden, led, tied or in something";
            return partner.LotCurrent == null || starter.LotCurrent != partner.LotCurrent ? "on two lots" : null;
        }

        static string PrpPair(Sim a, Sim b) { return a.ObjectId.Value + " " + b.ObjectId.Value; }

        // True when no other place worked for this pair a short while ago. An order of the player never waits.
        static bool PrpPaused(Sim starter, Sim partner)
        {
            InteractionInstance order = ((SocialInteraction)partner.CurrentInteraction).LinkedInteractionInstance;  // there: PrpPartner asked
            if (!order.Autonomous && order.GetPriority().Level == InteractionPriorityLevel.UserDirected) return false;
            DateAndTime t;
            if (!sPrpTried.TryGetValue(PrpPair(starter, partner), out t)) return false;
            float gone = SimClock.ElapsedTime(TimeUnit.Minutes, t);
            return gone >= 0f && gone < kPrpPause;  // below 0: a note of another save
        }

        static void PrpNote(Sim starter, Sim partner)
        {
            if (sPrpTried.Count > 200) sPrpTried.Clear();
            sPrpTried[PrpPair(starter, partner)] = SimClock.CurrentTime();
        }

        // ---- where ----

        static float PrpFlat(Vector3 a, Vector3 b) { float x = a.x - b.x, z = a.z - b.z; return (float)Math.Sqrt(x * x + z * z); }

        static string PrpAt(Vector3 v) { return v.x.ToString("0.0") + "," + v.y.ToString("0.0") + "," + v.z.ToString("0.0") + " room " + World.GetRoomId(v); }

        static Vector3 PrpSlot(SocialJigTwoPerson jig, Sim s, bool starter) { return jig.GetPositionOfSlot(jig.GetSlotForActor(s, starter)); }

        // The starter's way to a ring around the partner, from where his present walk ends if he is walking.
        static Route PrpWay(SocialJigTwoPerson jig, Sim starter, Sim partner, Vector3 from)
        {
            float wide = PrpFlat(PrpSlot(jig, starter, true), PrpSlot(jig, partner, false));
            Route r = starter.CreateRoute();
            r.SetValidRooms(partner.LotCurrent.LotId, new int[] { partner.RoomId });  // as SocialRouteA does: else the ring may be met on the wrong side of a fence
            RadialRangeDestination ring = new RadialRangeDestination();
            ring.mCenterPoint = partner.Position;
            ring.mfMinRadius = wide;
            ring.mfMaxRadius = wide + kPrpRing;
            ring.mConeVector = Vector3.UnitZ;
            ring.mfConeAngle = (float)Math.PI * 2f;
            ring.mfPreferredSpacing = 0.5f;
            ring.mFacingPreference = RouteOrientationPreference.TowardsObject;
            r.SetLockKeys(jig.ObjectId.Value);
            r.AddObjectToIgnoreForRoute(jig.ObjectId);
            r.AddDestination(ring);
            if (from != Vector3.Invalid) r.PlanFromPoint(from); else r.Plan();
            return r;
        }

        // Puts the jig near this point, the starter's side towards the partner, with the search the game uses for it. null: done, else why not.
        static string PrpPut(SocialJigTwoPerson jig, Vector3 at, Sim starter, Sim partner)
        {
            Vector3 pos = World.SnapToFloor(at), face = partner.Position - at;
            face.y = 0f;
            if (face.LengthSqr() < 0.01f) return "stands in the partner";
            face = face.Normalize();
            if (!GF.FindGoodLocationNearby(jig, ref pos, ref face, 0f, GF.FindGoodLocationStrategies.All, FindGoodLocationBooleans.PreferEmptyTiles | FindGoodLocationBooleans.Routable | FindGoodLocationBooleans.TemporaryPlacement)) return "no room";
            if (PrpFlat(pos, at) > kPrpShift) return "room only " + PrpFlat(pos, at).ToString("0.0") + " m away";
            jig.SetPosition(pos);
            jig.SetForward(face);
            return World.GetRoomId(PrpSlot(jig, starter, true)) == World.GetRoomId(PrpSlot(jig, partner, false)) ? null : "on both sides of a wall or fence";
        }

        // ---- the second and third place ----

        static Route PrpOther(SocialJigTwoPerson jig, Sim starter, ObjectGuid ignore, Vector3 from, Route failed)
        {
            if (sPrpBusyJigs.Contains(jig)) return failed;  // one of the plans made below
            int[] c = PatchCounters();
            bool moved = false, kept = false, off = false;
            Vector3 pos = Vector3.Zero, face = Vector3.Zero;
            sPrpBusyJigs.Add(jig);
            try
            {
                Sim partner = PrpPartner(jig, starter);
                if (partner == null || (starter.SimDescription.IsHuman && partner.SimDescription.IsHuman)) return failed;
                c[kPrp + 3]++;
                string line = "pairplace: " + starter.SimDescription.Species + " to " + partner.SimDescription.Species + ", " + jig.GetType().Name + ": no way to the place (" + failed.PlanResult.mType + ")";
                string left = PrpLeft(jig, starter, partner);
                if (left != null)
                {
                    c[kPrp + 8]++;
                    PrpLine(line + "; left alone: " + left);
                    return failed;
                }
                if (PrpPaused(starter, partner))
                {
                    c[kPrp + 9]++;
                    PrpLine(line + "; no other place worked a short while ago, the social ends");
                    return failed;
                }
                pos = jig.Position;
                face = jig.ForwardVector;
                Vector3 begin = from != Vector3.Invalid ? from : starter.Position;
                float apart = PrpFlat(begin, partner.Position);
                line += "; starter " + PrpAt(begin) + (from != Vector3.Invalid ? " (end of a walk)" : "") + ", partner " + PrpAt(partner.Position) + ", place " + PrpAt(PrpSlot(jig, starter, true))
                    + ", apart " + apart.ToString("0.0") + " m; way to the partner: ";
                Route way = PrpWay(jig, starter, partner, from);
                Vector3 end = way.PlanResult.Succeeded() ? way.GetDestPoint() : Vector3.Invalid;
                bool reach = end != Vector3.Invalid && World.GetRoomId(end) == World.GetRoomId(partner.Position), near = apart <= kPrpNear;
                line += end == Vector3.Invalid ? "none (" + way.PlanResult.mType + ")" : "to " + PrpAt(end);
                if (!reach && !near)  // near: the partner may be able to come out where the starter cannot get in
                {
                    c[kPrp + 6]++;
                    PrpLine(line + "; partner too far to come, the social ends");
                    return failed;
                }
                if (!ShortcutOn("pairplace"))
                {
                    c[kPrp]++;
                    PrpLine(line + "; switch off, the social ends");
                    return failed;
                }
                for (int i = reach ? 1 : 2; i <= 2; i++)
                {
                    if (i == 2 && !near) { line += "; 2: partner too far"; break; }
                    if (PrpPartner(jig, starter) != partner || starter.HasExitReason(ExitReason.Default) || partner.HasExitReason(ExitReason.Default)) { line += "; called off"; off = true; break; }
                    moved = true;
                    string why = PrpPut(jig, i == 1 ? end : begin, starter, partner);
                    if (why == null)
                    {
                        Route a = jig.RouteToJigA(starter, ignore, from);
                        if (!a.PlanResult.Succeeded()) why = "no way for the starter (" + a.PlanResult.mType + ")";
                        else
                        {
                            Route b = jig.RouteToJigB(partner, starter.ObjectId);
                            if (!b.PlanResult.Succeeded()) why = "no way for the partner (" + b.PlanResult.mType + ")";
                            else if (PrpPartner(jig, starter) != partner) { why = "called off"; off = true; }
                            else
                            {
                                kept = true;
                                c[kPrp + 1]++;
                                c[kPrp + 3 + i]++;
                                PrpLine(line + "; " + i + ": both have a way, place now " + PrpAt(PrpSlot(jig, starter, true)));
                                return a;
                            }
                        }
                    }
                    line += "; " + i + ": " + why;
                }
                c[kPrp + 7]++;
                if (moved && !off) PrpNote(starter, partner);
                PrpLine(line + "; the social ends");
            }
            catch (ResetException) { throw; }
            catch (Exception e)
            {
                if (c[kPrp + 2]++ < 5) DiagLine("pairplace: error " + e.GetType().Name + ": " + e.Message);
            }
            finally
            {
                sPrpBusyJigs.Remove(jig);
                if (moved && !kept && !jig.HasBeenDestroyed)
                {
                    jig.SetPosition(pos);
                    jig.SetForward(face);
                }
            }
            return failed;
        }

        static void PrpLine(string text)
        {
            sPrpLast = text;
            if (sPrpCap.Take(System.Environment.TickCount)) DiagLine(text);
        }
    }
}
