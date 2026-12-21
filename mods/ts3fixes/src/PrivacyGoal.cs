using System;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Situations;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // privacygoal / privacygoalhh (default off, 2026-12-20). EA's PrivacySituation (a Sim on the toilet, in the shower or bath)
    // adds a handler to its lot's mOnPortalPathPlanHandler that locks every portal into SyncTarget's room for another Sim whose
    // current (or transition) interaction is autonomous at priority Privacy or below, or user-directed below UserDirected,
    // unless OtherSimCanIgnorePrivacy (PrivacySituation.OnPortalPathPlan). A plan whose goal is inside that room then searches
    // every way in and fails (NoPathToDestination or DestinationPortalLocked). Icopolis ico-1220r, household of 8 with two
    // bathrooms: 300+ such failed plans in 53 min (zoeoe WaterMod's CustomUseToilet 188, CleanUp of a clothing pile 32,
    // MopPuddle 15, TakeShowerEx 18), each a worker search under the route lock.
    // With the switch on, a plan whose approximate goal lies on a lot in the room of such a situation, for a Sim outside that
    // room whose interaction meets EA's own test, gets EA's answer without the search: FailedBecauseDestinationPortalLocked
    // (FailFast, as iafailmemo). Rooms are compared as EA does (World.GetRoomId of the goal, Default definition, against
    // SyncTarget.RoomId); any doubt plans as usual. Called from IaAnswer (RouteBackoff.cs), next to deadgoal.
    // privacygoal = Sims the player does not control, privacygoalhh = household and selected Sims (HhSharedCore.Scope).
    // Counters [4067] answered, [4068] errors, [16363] would (the Sim's switch off: the same lock test passed, counted, the Sim
    // plans as usual). First 20 lines logged.
    public static partial class Fixes
    {
        const int kPgAnswered = 4067, kPgErrors = 4068, kPgWould = 16363;
        static FieldInfo sPgHandlers;
        static int sPgLines;

        public partial class RouteBackoffHook
        {
            bool PgAnswer(int kind, Vector3 from, out RoutePlanResult res)
            {
                res = default(RoutePlanResult);
                try
                {
                    Vector3 start, goal;
                    Sim sim = IaSim(kind, from, out start, out goal);
                    if (sim == null || goal == Vector3.Invalid) return false;
                    Lot lot = LotManager.GetLotAtPoint(goal);
                    if (lot == null || lot.IsWorldLot) return false;
                    if (sPgHandlers == null) sPgHandlers = typeof(Lot).GetField("mOnPortalPathPlanHandler", BindingFlags.Instance | BindingFlags.NonPublic);
                    Delegate h = sPgHandlers != null ? sPgHandlers.GetValue(lot) as Delegate : null;
                    if (h == null || h.Target == null) return false;  // last handler static (EA's Sim.OnPortalPathPlan): no PrivacySituation added after it; skips the array copy per plan
                    Delegate[] list = h.GetInvocationList();
                    if (list.Length < 2) return false;  // only Sim.OnPortalPathPlan: no privacy situation on this lot
                    int room = World.GetRoomId(lot.LotId, goal, eRoomDefinition.Default);
                    if (room <= 0) return false;  // outdoors (an outdoor shower): a walk from the street needs no portal
                    foreach (Delegate d in list)
                    {
                        PrivacySituation p = d.Target as PrivacySituation;
                        if (p == null || p.SyncTarget == null || p.SyncTarget == sim || p.SyncTarget.LotCurrent != lot || p.SyncTarget.RoomId != room) continue;
                        if (sim.LotCurrent == lot && sim.RoomId == room) return false;  // already inside: no portal on the way
                        InteractionInstance ia = sim.InteractionQueue.GetCurrentInteraction() ?? sim.InteractionQueue.TransitionInteraction;
                        if (ia == null) return false;
                        InteractionPriorityLevel lv = ia.GetPriority().Level;
                        if (!((!ia.Autonomous || lv <= InteractionPriorityLevel.Privacy) && (ia.Autonomous || lv < InteractionPriorityLevel.UserDirected))) return false;
                        if (p.OtherSimCanIgnorePrivacy(sim)) return false;
                        bool player = IsPlayerSim(sim);
                        if (HhSharedCore.Scope(true, sim.IsHuman, player, ShortcutOn("privacygoal"), ShortcutOn("privacygoalhh")) != HhSharedCore.kGo)
                        {
                            if (HhSharedCore.Scope(true, sim.IsHuman, player, true, true) == HhSharedCore.kGo) PatchCounters()[kPgWould]++;  // off path: counted only
                            return false;
                        }
                        RoutePlanResult r = new RoutePlanResult();
                        r.mType = RoutePlanResultType.FailedBecauseDestinationPortalLocked;
                        res = FailFast(r);
                        PatchCounters()[kPgAnswered]++;
                        if (sPgLines < 20 && DiagLine("privacygoal: " + sim.FullName + (player ? " (household) " : " (npc) ") + IaName(sim) + " to room " + room
                            + " on " + lot.Name + ": " + p.SyncTarget.FullName + " has privacy there, answered locked without planning")) sPgLines++;
                        return true;
                    }
                    return false;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kPgErrors]++; return false; }  // on any doubt the Sim plans as usual
            }
        }
    }
}
