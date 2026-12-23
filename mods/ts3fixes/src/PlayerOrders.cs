using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Situations;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Fixes
{
    // docs/12238: repairs of released switches, so that a player's order is never cut short, refused or dropped by us, and the
    // visit shortcut doesn't take a rule of EA's away. No swap of its own: ShuffleboardNpcCap.cs, SlotRetry.cs,
    // TrashOutsideFallback.cs, FacilityPlan.cs and VisitCommunityLotHook (Fixes.cs) call in here.
    // The six names below are no player settings: always on, a forced repro turns one off to show what v0.3.6 did.
    // Counters, would (off) / done (on) / errors each: 114860 shuffleorder, 114863 slotretryend, 114866 visitfamily,
    // 114869 trashorder, 114872 toiletorder, 114875 facilityhhwait; 114878-114889 spare.
    public static partial class Fixes
    {
        const int kPordShuffle = 114860, kPordSeat = 114863, kPordVisit = 114866, kPordTrash = 114869, kPordToilet = 114872, kPordWait = 114875;

        static void PordError(int would, string what, Exception e)
        {
            if (PatchCounters()[would + 2]++ < 5) DiagLine("playerorders: error in " + what + ": " + e.GetType().Name);
        }

        // true: the repair acts; false: counted only, v0.3.6's behaviour
        static bool PordOn(string name, int would)
        {
            bool on = ShortcutOn(name);
            PatchCounters()[on ? would + 1 : would]++;
            return on;
        }

        // EA hands the priority level on to every continuation (the next throw, the bag after the can), the user flag not always.
        static bool PordOrdered(InteractionInstance ii)
        {
            if (ii == null) return false;
            bool ordered;
            NseOrdered(ii, out ordered);
            return ordered;
        }

        // ---- shuffleboardnpccap ----

        static bool PordPlaysByOrder(Sim s, Shuffleboard board)
        {
            if (s == null || s.HasBeenDestroyed || s.InteractionQueue == null) return false;
            foreach (InteractionInstance ii in s.InteractionQueue.InteractionList)
                if (ii != null && ii.Target == board && PordOrdered(ii)) return true;
            return false;
        }

        // The Sim who plays here, or is about to, because the player said so. The household is asked too: a guest invited with
        // "Play With" can stand at the board before the Sim who invited him.
        static Sim PordBoardOrder(Sim actor, Shuffleboard board)
        {
            try
            {
                Sim who = PordPlaysByOrder(actor, board) ? actor : null;
                List<Sim> users = board.ActorsUsingMe;
                for (int i = 0; who == null && users != null && i < users.Count; i++) if (PordPlaysByOrder(users[i], board)) who = users[i];
                if (who == null && Household.ActiveHousehold != null)
                    foreach (Sim s in Household.ActiveHousehold.Sims) if (PordPlaysByOrder(s, board)) { who = s; break; }
                return who != null && PordOn("shuffleorder", kPordShuffle) ? who : null;
            }
            catch (Exception e) { PordError(kPordShuffle, "shuffleorder", e); return actor; }  // not known: the game goes on
        }

        // ---- slotretry ----

        // No seat free before the walk: nothing to retry, so EA's own call runs with its own balloon and shrug.
        static bool PordAllTaken(List<PartData> parts)
        {
            foreach (PartData p in parts) if (p == null || !p.InUse) return false;
            return ShortcutOn("slotretry") && PordOn("slotretryend", kPordSeat);
        }

        // Before a retry: stop when something besides the failed walk ended the action. ExitReason.Default holds RouteFailed, so
        // v0.3.6 stopped after the first retry, and the second one, the one with EA's behaviour, never ran.
        static bool PordSeatStop(Sim s)
        {
            bool failed = s.HasExitReason(ExitReason.RouteFailed);
            if (failed && ShortcutOn("slotretryend")) s.RemoveExitReason(ExitReason.RouteFailed);
            bool stop = s.HasExitReason(ExitReason.Default);
            if (stop && failed) s.AddExitReason(ExitReason.RouteFailed);  // the walk did fail: the caller reads it
            if (!stop && failed) PatchCounters()[kPordSeat + 1]++;  // the last retry, which v0.3.6 never made
            return stop;
        }

        // The seat was removed before a retry: that is a failed walk too, and the caller and PordSeatFail read it from the exit reason.
        static bool PordSeatGone(Sim s, IGameObject seat)
        {
            if (seat == null || !seat.HasBeenDestroyed) return false;
            if (ShortcutOn("slotretryend")) s.AddExitReason(ExitReason.RouteFailed);
            return true;
        }

        // The failed walk was quiet (PlayRouteFailFrequency off) and no loud try follows: EA's end of SimRoutingComponent.DoRoute.
        // EA's own tests decide: not after an outside cancel, not off screen, not when the Sim's own setting is off. After a cancel by the
        // player nothing plays. Runs in the Sim's task, may sleep.
        static void PordSeatFail(Sim s)
        {
            if (s == null || s.HasBeenDestroyed || s.SimRoutingComponent == null) return;
            bool changed = s.HasExitReason(ExitReason.ObjectStateChanged), failed = s.HasExitReason(ExitReason.RouteFailed);
            if (!changed && !failed || s.HasExitReason(ExitReason.CancelExternal | ExitReason.UserCanceled)) return;
            if (!PordOn("slotretryend", kPordSeat)) return;
            if (failed) s.RemoveExitReason(ExitReason.RouteFailed);  // EA plays it before it notes the failed walk
            try
            {
                InteractionInstance ii = s.CurrentInteraction;
                s.SimRoutingComponent.PlayRouteFailureIfAppropriate(changed && ii != null ? ii.Target as GameObject : null);
            }
            catch (ResetException) { throw; }
            catch (Exception e) { PordError(kPordSeat, "slotretryend", e); }  // only the balloon is lost: the walk has failed either way
            finally { if (failed && !s.HasBeenDestroyed) s.AddExitReason(ExitReason.RouteFailed); }
        }

        // ---- trashoutsidefallback ----

        static bool PordTrashOrder(InteractionInstance ii) { return PordOrdered(ii) && PordOn("trashorder", kPordTrash); }

        // ---- facilityplan / facilityplanhh ----

        // A shower instead of a toilet: only for a Sim who chose to use the toilet himself. `use`: the action is a normal use of the
        // toilet (a nauseous Sim's Vomit waits in the same line and is none).
        static bool PordNoShower(bool ordered, bool use) { return (ordered || !use) && PordOn("toiletorder", kPordToilet); }

        // The minutes a player's order counts as waited. v0.3.6 took the predicted rest of the other Sim's use (cur) for it.
        static float PordWaited(bool ordered, float waited, float cur, float bestEta, bool bestFree)
        {
            bool early = ordered && bestFree && waited < FacilityPlanCore.kPlayerLongMinutes && cur >= FacilityPlanCore.kPlayerLongMinutes && FacilityPlanCore.Better(bestEta, cur);
            return early && !PordOn("facilityhhwait", kPordWait) ? cur : waited;
        }

        // ---- visit / visitonlot ----

        delegate List<Sim> PordFollowersFn(Sim leader);
        static readonly MethodInfo sPordFollowers = typeof(VisitCommunityLot).GetMethod("GetFollowers", kInstAll, null, new Type[] { typeof(Sim) }, null);

        // EA's VisitCommunityLot.GetFollowers: the chance (80 % in the shipped tuning), who is free, who may go there.
        static List<Sim> PordAsk(VisitCommunityLot v)
        {
            if (sPordFollowers == null || v.InteractionDefinition != null && v.InteractionDefinition.GetType().Name == "DateDefinition") return new List<Sim>();
            List<Sim> l = ((PordFollowersFn)Bind(typeof(PordFollowersFn), v, sPordFollowers))(v.Actor);
            if (l == null || l.Count == 0) return new List<Sim>();
            return PordOn("visitfamily", kPordVisit) ? l : new List<Sim>();
        }

        // EA's Run does this for an NPC right after the pick
        static void PordGroup(Sim leader, List<Sim> followers)
        {
            try { foreach (Sim f in followers) GroupingSituation.StartGroupingSituation(leader, f, false); }
            catch (ResetException) { throw; }
            catch (Exception e) { PordError(kPordVisit, "visitfamily group", e); }  // the trip goes on without a group
        }

        // visitonlot: the leader stands on the lot already, and EA's pick takes only Sims on the leader's lot, so nobody is moved
        static List<Sim> PordCompany(VisitCommunityLot v, List<Sim> preset)
        {
            if (preset != null) return preset;
            try
            {
                List<Sim> l = PordAsk(v);
                PordGroup(v.Actor, l);
                return l;
            }
            catch (Exception e) { PordError(kPordVisit, "visitonlot", e); return new List<Sim>(); }
        }

        // The tests of ShortcutToLot that cost little: EA's chance is rolled once, and only for a trip the shortcut will take.
        static bool PordTripShort(Sim sim, Lot lot)
        {
            return ShortcutOn("visit") && sim != null && lot != null && !lot.IsWorldLot && sim.LotCurrent != lot && HouseboatOk(lot) && lot.BuildableShells.Length == 0
                && lot != Household.ActiveHouseholdLot && lot.CommercialLotSubType != CommercialLotSubType.kEP10_Resort && lot.CommercialLotSubType != CommercialLotSubType.kEP10_Diving
                && (sim.Household == null || sim.Household.Pets.Count == 0) && TownieUnseen(sim, null)
                && (sim.Position - lot.Position).Length() > kShortcutMinDistance && FarFromViewers(lot.Position);
        }

        // ShortcutToLot for a community visit, with EA's family. true: the Sim was placed (with everybody in `followers`).
        // false: EA's Run makes the trip; `followers` is set when EA's pick was made here, so that it isn't rolled twice.
        static bool PordVisit(VisitCommunityLot v, Sim sim, Lot lot, ref List<Sim> followers)
        {
            List<Sim> family = null;
            try
            {
                if (followers == null && PordTripShort(sim, lot)) family = PordAsk(v);
            }
            catch (Exception e) { PordError(kPordVisit, "visit", e); }
            if (family == null || family.Count == 0)
            {
                bool alone = ShortcutToLot(sim, lot, "visit", 7);
                if (alone || family != null) followers = new List<Sim>();
                return alone;
            }
            followers = family;
            bool all = true;
            foreach (Sim f in family) if (f.SimDescription.ToddlerOrBelow || !TownieUnseen(f, null)) all = false;
            if (!all || !ShortcutToLot(sim, lot, "visit", 7)) { PordGroup(sim, family); return false; }  // EA's walk, together
            bool formal = Sim.ShouldSwitchToFormalOutfitIfCocktail(sim, lot);
            for (int i = family.Count - 1; i >= 0; i--)
            {
                Sim f = family[i];
                Vector3 pos, fwd;
                // SafeSpot can wait for a plan: is he still free? No spot = he stays at home, as when EA's walk loses a follower.
                if (!SafeSpot(f, lot, lot.EntryPoint(), out pos, out fwd, "visit", true) || !UfGoalUnseen(pos) || f.HasBeenDestroyed || f.CurrentInteraction != null || !TownieUnseen(f, null))
                { family.RemoveAt(i); continue; }
                PlaceSim(f, pos, fwd, "visit " + lot.Name);
                if (formal) f.SwitchToOutfitWithoutSpin(OutfitCategories.Formalwear);
            }
            PordGroup(sim, family);
            return true;
        }

        // After Arrive(), which does EA's last step for the leader: the same step for the family.
        static bool PordArrived(VisitCommunityLot v, List<Sim> followers)
        {
            if (followers == null || followers.Count == 0 || !v.Autonomous) return true;
            VisitCommunityLot.Definition def = v.InteractionDefinition as VisitCommunityLot.Definition;
            if (def != null && !def.mLookForAutonomousActionsUponArrival) return true;
            try
            {
                foreach (Sim f in followers.ToArray())
                    if (f != null && !f.HasBeenDestroyed && f.LotCurrent == v.Target) v.Target.MakeSimDoSomethingAfterArrivingAtVenue(v.Target.GetMetaAutonomyVenueType(), f);
            }
            catch (ResetException) { throw; }
            catch (Exception e) { PordError(kPordVisit, "visitfamily arrival", e); }  // the leader has arrived all the same
            return true;
        }
    }
}
