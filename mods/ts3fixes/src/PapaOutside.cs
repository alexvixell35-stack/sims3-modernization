using System;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Roles;
using Sims3.Gameplay.Situations;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // papaoutside (tuning kPapaOutside, off by default; docs/385 §3). Rules: PapaOutsideCore.
    // [verified, decompiled SimRoutingComponent.AboutToPlanRouteCallback / Sim.RoomChanged / RolePaparazzi.FollowCelebrity /
    // CallOverPaparazzi] A paparazzo nobody greeted is kept out of a residential house only by EA's door ban, and its
    // FollowCelebrity waits outside when the walk to the celebrity fails (EA's tuning comment). An arch is no portal, so
    // the walk goes in; RoomChanged then greets it (household-wide, for as long as it stays on the lot), and every later
    // plan in the house is free. A greet that EA means (CallOverPaparazzi, the Greet social, a visit) is not touched.
    // Fix, for a paparazzo NPC (role Paparazzi; household / selected / unknown scope never, so no hh variant):
    //   - FollowCelebrity.RouteCloseToSim (rides paparazziradius's PrHook, PaparazziRadius.cs): with the celebrity indoors in a
    //     house the paparazzo may not enter (residential, not owned, not greeted, not a public room, no visit), no plan into
    //     the house: EA's own failed-walk branch (wander, idle, sleep). If the paparazzo already stands inside, it first
    //     walks out to the front door with EA's Lot.RouteToFrontDoorOrMailbox(wantToBeOutside) at GoToLot's visitor
    //     distances. Never a teleport; a walk out that fails is EA's failed walk too (the next follow tries again after EA's
    //     sleep).
    //   - Sim.GreetSimOnLot (installed only with kPapaOutside on at load): EA's RoomChanged auto-greet of such a paparazzo
    //     (the room-change context is aptleave's per-Sim sAlRooms, AptLeave.cs) is withheld, so the door ban still holds.
    // Off: counted (would). Counters [9469] waits outside (no plan into the house), [9470] walked out, [9471] walks out
    // that failed, [9472] RoomChanged greets withheld, [9473] would (off), [9474] errors.
    public static partial class Fixes
    {
        const int kPoWait = 9469, kPoOut = 9470, kPoOutFailed = 9471, kPoWithheld = 9472, kPoWould = 9473, kPoErrors = 9474;
        static string sPoLast = "";
        static readonly LineCapCore sPoCap = new LineCapCore(10, 60000, 100);

        static void ApplyPapaOutside()
        {
            if (!ShortcutOn("papaoutside")) return;
            TunedLog("kPapaOutside", Patch(typeof(Sim), "GreetSimOnLot", new Type[] { typeof(Lot) }, typeof(PoGreetHook), "GreetHook", "GreetOrig"), "papaoutside Sim.GreetSimOnLot");
        }

        static bool PoScope(Sim s)
        {
            Role r = s != null && s.SimDescription != null ? s.SimDescription.AssignedRole : null;
            return r != null && r.Type == Role.RoleType.Paparazzi && !IsPlayerSim(s);
        }

        static bool PoVisiting(Sim s) { return VisitSituation.FindVisitSituationInvolvingGuest(s) != null; }

        static bool PoIndoors(Sim s)
        {
            Vector3 p = s.Position;
            return GlobalFunctions.IsInside(p.x, p.y, p.z, 0f) && !s.IsInPublicResidentialRoom;
        }

        static void PoLine(string text)
        {
            sPoLast = text;
            if (sPoCap.Take(System.Environment.TickCount)) DiagLine("papaoutside: " + text);
        }

        // From PrHook.RouteHook, before RouteCloseToSim's body: true = answered (the caller returns false, EA's failed walk).
        internal static bool PoFollowAnswered(Sim actor, Sim target)
        {
            int[] c = PatchCounters();
            try
            {
                if (actor == null || target == null || !PoScope(actor)) return false;
                Lot lot = target.LotCurrent;
                bool closed = lot != null && !lot.IsWorldLot && lot.IsResidentialLot && !lot.IsResidentialOwnedBy(actor) && !actor.IsGreetedOnLot(lot)
                    && target.RabbitHoleCurrent == null && PoIndoors(target);
                bool selfIn = closed && actor.LotCurrent == lot && PoIndoors(actor);
                bool on = ShortcutOn("papaoutside");
                int step = PapaOutsideCore.Follow(on, true, closed && PoVisiting(actor), closed, selfIn);
                if (step == PapaOutsideCore.kEa) return false;
                string head = actor.FullName + " following " + target.FullName + " into " + lot.Name + " (room " + target.RoomId + ")";
                if (step == PapaOutsideCore.kWould) { c[kPoWould]++; PoLine("off: would wait outside: " + head); return false; }
                if (step == PapaOutsideCore.kRouteOut)
                {
                    Door door = null;
                    bool out1 = lot.RouteToFrontDoorOrMailbox(actor, Sim.MinDistanceFromDoorWhenVisiting, Sim.MaxDistanceFromDoorWhenVisiting, ref door, true);
                    c[out1 ? kPoOut : kPoOutFailed]++;
                    PoLine((out1 ? "walked out to the front door: " : "walk out failed: ") + head);
                    return true;
                }
                c[kPoWait]++;
                PoLine("waits outside: " + head);
                return true;
            }
            catch (ResetException) { throw; }
            catch (Exception e) { c[kPoErrors]++; sPoLast = "error " + e.GetType().Name; return false; }
        }

        internal static string PapaOutsideLine()
        {
            int[] c = PatchCounters();
            return "papaoutside (switch " + (ShortcutOn("papaoutside") ? "on" : "off") + "): waits outside " + c[kPoWait] + ", walked out " + c[kPoOut] + " (failed " + c[kPoOutFailed]
                + "), greets withheld " + c[kPoWithheld] + ", would " + c[kPoWould] + ", errors " + c[kPoErrors] + (sPoLast.Length > 0 ? "; last: " + sPoLast : "");
        }

        // PapaOutsideCheck: result = the counters and the last case (read-only).
        public static object PapaOutsideCheck(string what)
        {
            if (what == "result" || what == "run") return PapaOutsideLine();
            return "papaoutside <result>";
        }

        public class PoGreetHook
        {
            public void GreetHook(Lot lotToBeGreetedOn)
            {
                Sim s = (Sim)(object)this;
                int step = PapaOutsideCore.kEa;
                try
                {
                    AlRoomCtx ctx;
                    bool fromRoom = s != null && lotToBeGreetedOn != null && lotToBeGreetedOn == s.LotCurrent && sAlRooms.TryGetValue(s.ObjectId.Value, out ctx) && s.RoomId == ctx.To;
                    if (fromRoom && PoScope(s))
                    {
                        step = PapaOutsideCore.Greet(ShortcutOn("papaoutside"), true, PoVisiting(s), true);
                        if (step != PapaOutsideCore.kEa)
                        {
                            PatchCounters()[step == PapaOutsideCore.kWithhold ? kPoWithheld : kPoWould]++;
                            PoLine((step == PapaOutsideCore.kWithhold ? "greet withheld: " : "off: would withhold the greet: ") + s.FullName + " indoors on " + lotToBeGreetedOn.Name + " (room " + s.RoomId + ")");
                        }
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception e) { PatchCounters()[kPoErrors]++; sPoLast = "error " + e.GetType().Name; step = PapaOutsideCore.kEa; }
                if (step == PapaOutsideCore.kWithhold) return;
                GreetOrig(lotToBeGreetedOn);
            }
            public void GreetOrig(Lot lotToBeGreetedOn) { } // receives Sim.GreetSimOnLot's original body
        }
    }
}
