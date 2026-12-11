using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Roles;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // paparazziradius (docs/960 §4.6, off; tuning kPaparazziRadius). Found by hotcallcensus: FollowCelebrity.RouteCloseToSim
    // ran single FindGoodLocation calls of up to 241 ms (s1400). [verified, decompiled] Its search starts at the celebrity
    // (or a random enter slot of the celebrity's rabbit hole), keeps to the celebrity's room and has no radius, so a crowded
    // room makes it test every tile of the room. But the follow loop (PaparazziLoopCallback) routes again as soon as the
    // paparazzo is farther than kRefollowCelebrityRange (10 m) from the celebrity: a spot found farther out only buys a walk
    // there and a new search at the next check. With the switch on, the search stops at kRefollowCelebrityRange from its
    // start: the same spot when EA's lies within it (the native spiral tests the radius per tile, docs/671), else no spot and
    // EA's own no-spot path (wander, idle, or end the follow). The body below is EA's step order with that one field added.
    // Paparazzi are NPCs; a household or selected actor (unknown scope counts as household) keeps EA's search.
    // Counts (no counter slots left in 5720-5739): HotCallCheck("fixes") reads sPrSearches / sPrNone / sPrErrors.
    // The hook also carries papaoutside's step before the search (PapaOutside.cs, docs/385 §3).
    public static partial class Fixes
    {
        static readonly FieldInfo sPrJig = typeof(RolePaparazzi.FollowCelebrity).GetField("mJig", BindingFlags.Instance | BindingFlags.NonPublic);
        static readonly MethodInfo sPrValid = typeof(RolePaparazzi.FollowCelebrity).GetMethod("IsValidPaparazziPosition", BindingFlags.Instance | BindingFlags.NonPublic);
        static int sPrSearches, sPrNone, sPrErrors;

        static void ApplyPaparazziRadius()
        {
            if (sPrJig == null || sPrValid == null) return;
            Patch(typeof(RolePaparazzi.FollowCelebrity), "RouteCloseToSim", Type.EmptyTypes, typeof(PrHook), "RouteHook", "RouteOrig");
        }

        internal static string PaparazziRadiusLine()
        {
            return "paparazziradius " + (ShortcutOn("paparazziradius") ? "on" : "off") + " searches " + sPrSearches + " none within " + RolePaparazzi.FollowCelebrity.kRefollowCelebrityRange + " m " + sPrNone + " errors " + sPrErrors;
        }

        public class PrHook
        {
            public bool RouteHook()
            {
                RolePaparazzi.FollowCelebrity fc = (RolePaparazzi.FollowCelebrity)(object)this;
                if (PoFollowAnswered(fc.Actor, fc.Target)) return false;  // papaoutside (PapaOutside.cs): a closed house, EA's failed-walk branch
                if (!ShortcutOn("paparazziradius") || fc.Actor == null || fc.Target == null || HouseholdExempt(fc.Actor)) return RouteOrig();
                SocialJigOnePerson jig = sPrJig.GetValue(fc) as SocialJigOnePerson;
                if (jig == null) return RouteOrig();
                ValidatePlacementDelegate valid;
                try { valid = (ValidatePlacementDelegate)Bind(typeof(ValidatePlacementDelegate), fc, sPrValid); }
                catch (Exception) { sPrErrors++; return RouteOrig(); }
                Sim actor = fc.Actor, target = fc.Target;
                jig.AddToWorld();
                Vector3 pos = target.Position;
                if (target.RabbitHoleCurrent != null)
                {
                    List<Slot> enter = target.RabbitHoleCurrent.EnterSlots;
                    pos = target.RabbitHoleCurrent.GetPositionOfSlot(RandomUtil.GetRandomObjectFromList(enter));
                }
                Vector3 fwd = target.ForwardVector;
                World.FindGoodLocationParams p = new World.FindGoodLocationParams(pos);
                p.StartPosition = pos;
                p.RequiredRoomID = target.RoomId;
                p.PlacementCheckFunc = valid;
                p.MaximumSearchRadius = RolePaparazzi.FollowCelebrity.kRefollowCelebrityRange;
                sPrSearches++;
                bool ok = false;
                if (GlobalFunctions.FindGoodLocation(jig, p, out pos, out fwd))
                {
                    Route route = actor.CreateRoute();
                    route.PlanToPoint(pos);
                    route.DoRouteFail = false;
                    ok = actor.DoRoute(route);
                }
                else sPrNone++;
                if (ok) actor.RouteTurnToFace(pos);
                jig.RemoveFromWorld();
                return ok;
            }
            public bool RouteOrig() { return false; } // receives RolePaparazzi.FollowCelebrity.RouteCloseToSim's original header
        }
    }
}
