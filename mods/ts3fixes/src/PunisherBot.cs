using System;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.ChildAndTeenUpdates;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // punisherbot (tuning kPunisherBot, ON by default, restores EA intent; docs/2145). A household Plumbot without the
    // RoboNanny chip is no longer picked as the Sim who scolds a misbehaving child or teen.
    //
    // [verified, decompiled Punishment, SocialInteractionA, ActionData, shipped social tuning] Punishment.GetValidPunisher
    // takes the Sims on the child's lot that pass IsSimValidPunisher (selectable, young adult or above, awake), same room
    // first, then nearest. A household Plumbot passes: it is selectable and EA creates bots as Adult (OccultRobot.MakeRobot).
    // TryToScold then adds the trouble points (ApplyPendingDeviantBehaviors) and pushes the social "Punishment Scold" with
    // Sim.ForceSocial. That social's tuning requires the RoboNannyChip trait of a robot actor (ATREQ; ActionData.Test returns
    // Social_AD_MissingTrait for a Sim with RobotHiddenTrait and none of the listed bot traits), so the queue refuses it.
    // TryToScold ignores the result and clears its retry alarm and lot listener: the points rise, but there is no scold,
    // no grounding or time-out, and no retry until the next misbehaviour. A human parent on the same lot is never asked.
    // (Pets cannot be picked: Lot.GetSims() holds humans only, pets are in Lot.mAnimals.)
    // Fix: after EA's GetValidPunisher, a bot that cannot run the scold is replaced by the best other Sim EA's own filter
    // accepts (same order: same room first, then nearest), or by null, which TryToScold already handles by keeping its
    // retry. The same method feeds the snitch, the forgive social and the time-out break check; all push socials the bot
    // cannot run. No EA tuning value changes, no player order is touched. The hook goes in only when the switch is on at load.
    //
    // Counters: [28410] bots refused as punisher, [28411] of those, no other punisher on the lot (EA's retry kept),
    // [28412] would (a bot picked with the runtime switch off: EA's pick kept), [28413] errors. Check: PunisherBotChecks.cs.
    public static partial class Fixes
    {
        const int kPnbFixed = 28410, kPnbNone = 28411, kPnbWould = 28412, kPnbErrors = 28413;
        static readonly FieldInfo sPnbOwner = typeof(Punishment).GetField("mOwner", kInstAll);

        static void ApplyPunisherBot()
        {
            if (!ShortcutOn("punisherbot")) return;
            if (sPnbOwner == null) { AppliedLog().Add("punisherbot: not found: Punishment.mOwner"); return; }
            Patch(typeof(Punishment), "GetValidPunisher", Type.EmptyTypes, typeof(PnbHook), "PunisherHook", "PunisherOrig");
        }

        // Pure: can this Sim not run EA's "Punishment Scold"? (a robot actor needs the RoboNanny chip)
        internal static bool PnbCannotScold(bool isBot, bool hasNannyChip)
        {
            return isBot && !hasNannyChip;
        }

        // Pure: EA's CandidatePunisherSort order, a before b? Same room as the child first, then nearest.
        internal static bool PnbBefore(bool sameRoomA, float distSqA, bool sameRoomB, float distSqB)
        {
            return sameRoomA != sameRoomB ? sameRoomA : distSqA < distSqB;
        }

        static bool PnbCannotScold(Sim s)
        {
            return s.SimDescription != null && PnbCannotScold(s.SimDescription.IsEP11Bot, s.TraitManager != null && s.TraitManager.HasElement(TraitNames.RoboNannyChip));
        }

        // The best Sim on the owner's lot that EA's filter accepts and that can run the scold, or null.
        static Sim PnbPick(Sim owner)
        {
            if (owner.LotCurrent == null) return null;
            Sim best = null;
            bool bestRoom = false;
            float bestDist = 0f;
            Vector3 at = owner.Position;
            foreach (Sim s in owner.LotCurrent.GetSims())
            {
                if (s == null || s.HasBeenDestroyed || !Punishment.IsSimValidPunisher(s) || PnbCannotScold(s)) continue;
                bool room = s.RoomId == owner.RoomId;
                float d = (at - s.Position).LengthSqr();
                if (best == null || PnbBefore(room, d, bestRoom, bestDist)) { best = s; bestRoom = room; bestDist = d; }
            }
            return best;
        }

        public class PnbHook
        {
            public Sim PunisherHook()
            {
                Sim r = PunisherOrig();
                if (r == null) return r;
                int[] c = PatchCounters();
                try
                {
                    if (!PnbCannotScold(r)) return r;
                    if (!ShortcutOn("punisherbot")) { c[kPnbWould]++; return r; }   // EA: the bot is pushed a social it cannot run
                    Sim owner = sPnbOwner.GetValue(this) as Sim;
                    Sim best = owner == null ? null : PnbPick(owner);
                    c[kPnbFixed]++;
                    if (best == null) c[kPnbNone]++;
                    return best;
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kPnbErrors]++; }
                return r;
            }
            public Sim PunisherOrig() { return null; } // receives Punishment.GetValidPunisher's original body
        }
    }
}
