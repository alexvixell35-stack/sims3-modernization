using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // petlonely (PetCare.cs, docs/12790): a person who was sent to a pet and never got there. Her two hours of rest began when she was sent and ran on for every pet of the family, although she had
    // talked to none; and an order that had not begun held the one place for a whole hour. In one long run the same person was the last one left twice, and was refused for that rest.
    public static partial class Fixes
    {
        const int kLpaSooner = 126108;  // orders that came to nothing, after which the person may be asked again sooner
        const float kLpaWaitMinutes = 30f, kLpaLateMinutes = 20f, kLpaEndedMinutes = 30f;

        static bool sLpaOld;  // check only: as it was before
        static readonly List<Sim> sLpaQuiet = new List<Sim>();  // check only: whose free will is paused

        static float LpaWait() { return sLpaOld ? kLptWaitMinutes : kLpaWaitMinutes; }

        // late: she never began. Then the pet was not visited either and may be looked at again at once, by somebody else. A talk the player took away keeps the whole rest: he does not want it.
        static void LpaSooner(LptTalk t, bool late)
        {
            if (sLpaOld || !late && t.Order.Cancelled && (t.Order.CancelledReason & ExitReason.UserCanceled) != 0) return;
            if (late) sLptPetUntil.Remove(t.Pet.SimDescription.SimDescriptionId);
            ulong id = t.Person.SimDescription.SimDescriptionId;
            long until, sooner = LptIn((late ? kLpaLateMinutes : kLpaEndedMinutes) / 60f);
            if (!sLptPersonUntil.TryGetValue(id, out until) || until <= sooner) return;  // only ever shorter
            sLptPersonUntil[id] = sooner;
            PatchCounters()[kLpaSooner]++;
        }

        // ---- check -----------------------------------------------------------------------------------------------------------

        // "old" runs the rules as they were, "force" the ones of now; the switch is on in both. One woman and the cat; the other three of petlonely-force stand by.
        public static object PetLonelyAgainCheck(string what) { return LptCheck("petlonely", what, kLptLonely, LpaStep); }

        static string LpaStep(string what, Sim me)
        {
            if (what == "make") return LptLonelyStep(what, me);
            string no = LptThere(me, 4);
            if (no != null) return no;
            if (me.LotHome.IsFireOnLot()) return "a fire burns at home; verdict: SETUP";
            if (!ShortcutOn("petlonely")) return "petlonely is off; verdict: SETUP";
            for (int i = 0; i < 10; i++) PatchCounters()[kLptLonely + i] = 0;
            sLptOnly = new List<Sim>();
            sLptOnly.Add(LptSimAt(0));
            sLptOnly.Add(LptSimAt(2));
            string place = LpaPlace(me), r;
            CbDiag("petlonely " + what + ": " + place);
            try { sLpaOld = what == "old"; LpaHush(me.LotHome); r = LpaScene(LptSimAt(0), LptSimAt(1), LptSimAt(2)); }
            finally { sLpaOld = false; LpaUnhush(); }
            if (r.EndsWith("BROKEN", StringComparison.Ordinal) || r.EndsWith("FIXED", StringComparison.Ordinal)) return r;
            int v = r.LastIndexOf("; verdict: ", StringComparison.Ordinal);  // the reason first, then the place, the verdict at the end
            return v < 0 ? r + "; " + place : r.Substring(0, v) + "; " + place + r.Substring(v);
        }

        static string LpaPlace(Sim me)
        {
            string r = "family " + me.Household.Name + ", " + me.Household.Sims.Count + " people and " + me.Household.Pets.Count + " animals, lot " + me.LotHome.Name + " / " + me.LotHome.Address + " 0x" + me.LotHome.LotId.ToString("X");
            for (int i = 0; i < 3; i++) r += ", " + LptSimAt(i).FirstName + " at " + LptSimAt(i).Position + " room " + LptSimAt(i).RoomId;
            return r;
        }

        // SIMULATED: everybody else on the lot has no free will while the scene runs. A talk somebody begins with her keeps her from being free, and takes the order out of her queue
        // (SocialInteraction.CancelNonBSocialInteractionsFromQueue). In run multi-30a the lot was full of the played family; probably one of them or a guest talked to her, the answer did not name who. Also for who comes later.
        static void LpaHush(Lot lot)
        {
            foreach (Sim s in lot.GetAllActors())
            {
                if (s == null || s.HasBeenDestroyed || s.Autonomy == null || s.SimDescription == null || sLptMade.Contains(s.SimDescription) || sLpaQuiet.Contains(s)) continue;
                s.Autonomy.IncrementAutonomyDisabled();
                sLpaQuiet.Add(s);
            }
        }

        static void LpaUnhush()
        {
            foreach (Sim s in sLpaQuiet) if (!s.HasBeenDestroyed && s.Autonomy != null) s.Autonomy.DecrementAutonomyDisabled();
            sLpaQuiet.Clear();
        }

        const string kLpaDisturbed = "she was disturbed";

        // SIMULATED: an endless wait of her own stands for the long thing she does, and the needs are held. The clock is the game's own.
        // Until the order has been out for 31 minutes, or for 61 when it is still held then.
        static string LpaBusy(Sim her, Sim other, Sim cat, out LptTalk t, out int sent, out bool held)
        {
            t = null;
            sent = 0;
            held = false;
            string no = LpaFresh(her, cat);
            if (no != null) return no;
            InteractionInstance own = Sim.WaitToBeTalkedTo.Singleton.CreateInstance(other, her, new InteractionPriority(InteractionPriorityLevel.Autonomous), true, true);
            if (own == null || !her.InteractionQueue.Add(own) || LptPersonRank(her, cat) != 1) return "she is not busy with one thing of her own (" + LptDoing(her, cat) + "); verdict: SETUP";
            t = LpaSend(cat);
            if (t == null) return "nobody was sent the first time (" + LptDoing(her, cat) + "; " + LptDoing(cat, cat) + "); verdict: SETUP";
            sent = PatchCounters()[kLptLonely + 1];
            no = LpaUntil(t.At, 31f, her, cat, own, t);
            if (no != null) return no;
            if (!her.InteractionQueue.HasInteraction(own)) return kLpaDisturbed + " at the first look (" + LptDoing(her, cat) + "); verdict: SETUP";
            LptLook();
            held = object.ReferenceEquals(sLptTalk, t);
            if (held && (no = LpaUntil(t.At, 61f, her, cat, own, t)) != null) return no;
            return her.InteractionQueue.HasInteraction(own) ? null : kLpaDisturbed + " after an hour (" + LptDoing(her, cat) + "); verdict: SETUP";
        }

        static string LpaScene(Sim her, Sim other, Sim cat)
        {
            LptTalk t;
            int sent;
            bool held;
            string no = LpaBusy(her, other, cat, out t, out sent, out held);
            for (int i = 0; i < 2 && no != null && no.StartsWith(kLpaDisturbed, StringComparison.Ordinal); i++)  // the same situation once more from the start: says nothing about the rules
            {
                CbDiag("petlonely: once more, " + no);
                no = LpaBusy(her, other, cat, out t, out sent, out held);
            }
            if (no != null) return no;
            LptLook();
            if (object.ReferenceEquals(sLptTalk, t)) return "the order was held after an hour too; verdict: WRONG";
            bool catFree = !LptResting(sLptPetUntil, cat);
            long gaveUp = LptNow();
            DiagLine("petlonely: given up " + (int)LptMinutes(t.At) + " minutes after the order, her rest " + LptN(LpaRest(her)) + " minutes, the cat free " + catFree);
            LpaLet(her);
            no = LpaUntil(gaveUp, 21f, her, cat, null, null);
            if (no != null) return no;
            if (PatchCounters()[kLptLonely + 1] == sent)  // else the game's own look of every 10 minutes has sent her
            {
                string still = LptStill("before the second look");
                cat.Motives.SetValue(CommodityKind.Social, -65f);
                LptTick();
                if (LptMinutes(t.At) > 115f) return "the two hours are nearly over; verdict: SETUP";
                LptLook();
                if (PatchCounters()[kLptLonely + 1] == sent && (LptPersonRank(her, cat) < 0 || !LptPetFree(cat, null)))
                    return "she or the cat is not free for the second look (" + LptDoing(her, cat) + "; " + LptDoing(cat, cat) + "); " + still + "; verdict: SETUP";
            }
            bool again = PatchCounters()[kLptLonely + 1] > sent;

            float ended, players;
            bool kept, helped;
            if ((no = LpaEnded(her, cat, false, out ended)) != null || (no = LpaEnded(her, cat, true, out players)) != null || (no = LpaTalks(her, cat, out kept, out helped)) != null) return no;
            string r = "busy for 31 minutes, the order still held " + held + "; given up, the cat may be looked at again " + catFree + "; 21 minutes later she is sent again " + again + "; a talk that ended early, her rest "
                + LptN(ended) + " minutes; taken away by the player " + LptN(players) + "; a running talk kept after 40 minutes " + kept + "; a talk that helped leaves the two hours " + helped;
            bool right = players > 100f && kept && helped;
            return r + LptVerdict(right && held && !again && ended > 100f, right && !held && catFree && again && ended > 20f && ended <= 30.5f);
        }

        static float LpaRest(Sim s)
        {
            long until;
            return sLptPersonUntil.TryGetValue(s.SimDescription.SimDescriptionId, out until) && until > LptNow() ? SimClock.ConvertFromTicks(until - LptNow(), TimeUnit.Minutes) : 0f;
        }

        static void LpaLet(Sim s) { s.InteractionQueue.CancelAllInteractions(); s.AddExitReason(ExitReason.CanceledByScript); }

        // No order out, no rests, everybody free and content. null: so it is.
        static string LpaFresh(Sim her, Sim cat)
        {
            cat.Motives.SetValue(CommodityKind.Social, 50f);
            if (her.InteractionQueue.Count > 0) LpaLet(her);
            string still = LptStill("before a part");
            Simulator.Sleep(60u);  // the talk before winds down
            still += LptStill("; after a pause");
            her.Motives.MaxEverything();
            LptForget();
            return LptPersonRank(her, cat) == 0 && LptPetFree(cat, null) ? null : "she or the cat is not free (" + LptDoing(her, cat) + "; " + LptDoing(cat, cat) + "); " + still + "; verdict: SETUP";
        }

        // The look sends her, or the game's own look has just done so.
        static LptTalk LpaSend(Sim cat)
        {
            cat.Motives.SetValue(CommodityKind.Social, -65f);
            LptTick();
            if (sLptTalk == null) LptLook();
            return sLptTalk;
        }

        // Until so many minutes of the game have passed. The needs are held: the cat lonely but above the urgent -75, the woman content.
        // own, t: her own thing must go on and the order stay in her queue behind it, until the time at which the rules of this arm may give it up.
        static string LpaUntil(long from, float minutes, Sim her, Sim cat, InteractionInstance own, LptTalk t)
        {
            int start = System.Environment.TickCount;
            while (LptMinutes(from) < minutes)
            {
                if (System.Environment.TickCount - start > 200000) return "the clock of the game went on only " + (int)LptMinutes(from) + " of " + (int)minutes + " minutes; verdict: SETUP";
                if (her.HasBeenDestroyed || cat.HasBeenDestroyed) return "a test Sim is gone; verdict: SETUP";
                if (own != null && (!her.InteractionQueue.HasInteraction(own) || her.InteractionQueue.IsRunning(t.Order, true) || LptMinutes(t.At) < LpaWait() - 1f && !her.InteractionQueue.HasInteraction(t.Order)))
                    return kLpaDisturbed + " " + (int)LptMinutes(t.At) + " minutes after the order: her own thing in the queue " + her.InteractionQueue.HasInteraction(own) + ", the order " + her.InteractionQueue.HasInteraction(t.Order)
                        + " (" + LptDoing(her, cat) + "); verdict: SETUP";
                LpaHush(her.LotHome);
                her.Motives.MaxEverything();
                cat.Motives.MaxEverything();
                cat.Motives.SetValue(CommodityKind.Social, -65f);
                Simulator.Sleep(10u);
            }
            return null;
        }

        // The talk is taken away right after the order: by a script, as when a walk or a talk comes to nothing, or as by a click of the player.
        static string LpaEnded(Sim her, Sim cat, bool player, out float rest)
        {
            rest = 0f;
            string no = LpaFresh(her, cat);
            if (no != null) return no;
            LptTalk t = LpaSend(cat);
            if (t == null) return "nobody was sent for the talk that ends early (" + LptDoing(her, cat) + "); verdict: SETUP";
            if (player) her.InteractionQueue.CancelInteraction(t.Order.Id);  // what the click calls
            else her.InteractionQueue.CancelInteraction(t.Order, false);
            for (int i = 0; i < 1500 && her.InteractionQueue.HasInteraction(t.Order); i++) Simulator.Sleep(1u);
            if (her.InteractionQueue.HasInteraction(t.Order)) return "the talk did not end (" + LptDoing(her, cat) + "); verdict: SETUP";
            if (LptNeed(cat, CommodityKind.Social) >= t.Social + 10f) return "the talk had helped before it ended; verdict: SETUP";
            LptSettle();
            rest = LpaRest(her);
            return null;
        }

        // SIMULATED: 40 minutes are taken off the time of the order while the talk runs. Then it goes on to its end.
        static string LpaTalks(Sim her, Sim cat, out bool kept, out bool whole)
        {
            kept = whole = false;
            string no = LpaFresh(her, cat);
            if (no != null) return no;
            PatchCounters()[kLptLonely + 4] = 0;
            LptTalk t = LpaSend(cat);
            if (t == null) return "nobody was sent for the whole talk (" + LptDoing(her, cat) + "); verdict: SETUP";
            for (int i = 0; i < 1500 && !her.InteractionQueue.IsRunning(t.Order, false); i++) Simulator.Sleep(1u);
            if (!her.InteractionQueue.IsRunning(t.Order, false)) return "the talk did not begin (" + LptDoing(her, cat) + "); verdict: SETUP";
            ulong id = her.SimDescription.SimDescriptionId;
            long until = sLptPersonUntil[id];
            t.At -= SimClock.ConvertToTicks(40f, TimeUnit.Minutes);
            LptSettle();
            kept = object.ReferenceEquals(sLptTalk, t) && !t.Order.Cancelled;
            if (!kept) return null;
            if (!LptRose(2, t.Social)) return "the whole talk did not raise the cat's Social; verdict: SETUP";
            whole = sLptPersonUntil[id] == until;
            return null;
        }
    }
}
