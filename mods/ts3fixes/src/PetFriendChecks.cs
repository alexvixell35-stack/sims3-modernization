using System;
using System.Collections.Generic;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Fixes
{
    // Harness checks of PetFriend.cs (docs/12797), in the frame of PetCareChecks.cs: LptCheck runs every step in a task of its own, the repro asks again until the answer is there.
    public static partial class Fixes
    {
        public static object PetFriendCheck(string what) { PfrFiresOut(what); return LptCheck("petfriend", what, kPfrFriend, PfrFriendStep); }
        public static object PetWarnedCheck(string what) { PfrFiresOut(what); return LptCheck("petwarned", what, kPwnWarned, PwnWarnedStep); }

        // A fire at home would stop every look: put out at the start and at the end.
        static void PfrFiresOut(string what)
        {
            if (what == "result" || sLptBusy || Household.ActiveHousehold == null || Household.ActiveHousehold.LotHome == null) return;
            int n = 0;
            foreach (Fire f in Household.ActiveHousehold.LotHome.GetObjects<Fire>()) if (f != null && !f.HasBeenDestroyed) { f.Destroy(); n++; }
            if (n > 0) DiagLine("petfriend: " + n + " fires put out for the check");
        }

        // Only the test Sims 0 to n-1 are looked at, all with full needs and nothing to do.
        static string PfrReady(Sim me, int n)
        {
            string no = LptThere(me, n);
            if (no != null) return no;
            if (me.LotHome.IsFireOnLot()) return "a fire burns at home; verdict: SETUP";
            sLptOnly = new List<Sim>();
            for (int i = 0; i < n; i++) sLptOnly.Add(LptSimAt(i));
            LptForget();
            for (int k = 0; k < 900; k++)
            {
                int busy = 0;
                for (int i = 0; i < n; i++)
                {
                    Sim s = LptSimAt(i);
                    if (s == null) return "test Sim " + i + " is gone; verdict: SETUP";
                    if (s.InteractionQueue.Count == 0) continue;
                    busy++;
                    if (k % 150 != 20) continue;
                    s.InteractionQueue.CancelAllInteractions();
                    if (k > 300) s.AddExitReason(ExitReason.CanceledByScript);
                }
                if (busy == 0) return null;
                Simulator.Sleep(1u);
            }
            return "the test Sims are still busy after 900 rounds; verdict: SETUP";
        }

        static void PfrFriends(int n) { for (int i = 0; i < n; i++) for (int k = i + 1; k < n; k++) Relationship.Get(LptSimAt(i), LptSimAt(k), true).LTR.SetLiking(50f); }

        // Until the Social of this pet has risen by 15, for so long.
        static bool PfrRose(int who, float from, int limit)
        {
            int start = System.Environment.TickCount;
            while (System.Environment.TickCount - start < limit)
            {
                if (LptSimAt(who) == null) return false;
                if (LptNeed(LptSimAt(who), CommodityKind.Social) >= from + 15f) return true;
                Simulator.Sleep(5u);
            }
            return false;
        }

        // SIMULATED: an endless wait of its own stands for an order or a sleep.
        static InteractionInstance PfrWait(Sim s, Sim at, bool player)
        {
            InteractionInstance i = Sim.WaitToBeTalkedTo.Singleton.CreateInstance(at, s, new InteractionPriority(player ? InteractionPriorityLevel.UserDirected : InteractionPriorityLevel.Autonomous), !player, true);
            return i != null && s.InteractionQueue.Add(i) ? i : null;
        }

        // ---- petfriend -------------------------------------------------------------------------------------------------------

        static string PfrFriendStep(string what, Sim me)
        {
            if (what == "make")
            {
                string w = LptMake(me, CASAgeGenderFlags.Dog) ?? LptMake(me, CASAgeGenderFlags.Dog);
                if (w != null) return w;
                PfrFriends(2);
                return "two dogs ready True";
            }
            string no = PfrReady(me, 2);
            if (no != null) return no;
            Sim a = LptSimAt(0), b = LptSimAt(1);
            a.Motives.SetValue(CommodityKind.Social, -50f);
            InteractionInstance order;
            if (PfrPartner(a, false, out order) == null) return "the other dog is no company at the start (" + (LptPetWhy(b, null) ?? "free, so the game's own test refused") + "); verdict: SETUP";
            bool asleep, hungry, busy, early;
            try { sLptSleeping.SetValue(b, true); asleep = PfrPartner(a, false, out order) != null; }
            finally { sLptSleeping.SetValue(b, false); }
            b.Motives.SetValue(CommodityKind.Hunger, -70f);
            hungry = PfrPartner(a, false, out order) != null;
            b.Motives.MaxEverything();
            if (PfrWait(b, a, true) == null) return "the other dog did not take the order; verdict: SETUP";
            busy = PfrPartner(a, false, out order) != null;
            b.InteractionQueue.CancelAllInteractions();
            b.AddExitReason(ExitReason.CanceledByScript);
            no = PfrReady(me, 2);
            if (no != null) return no;
            a.Motives.SetValue(CommodityKind.Social, -40f);
            early = PfrLonely(a.Household).Count > 0;
            a.Motives.SetValue(CommodityKind.Social, -50f);
            LptTick();
            PfrLook();
            bool sent = sPfrTalk != null, rose = PfrRose(0, -50f, sent ? 90000 : 15000);
            if (sent) { PfrSettle(); DiagLine("petfriend: afterwards " + LptDoing(a, b) + "; " + LptDoing(b, a)); }
            bool right = !asleep && !hungry && !busy && !early;
            return "the other dog taken while asleep " + asleep + ", hungry " + hungry + ", on an order of the player " + busy + "; a dog at -40 looked at " + early
                + "; Social at -50 and a free dog beside it: sent " + sent + ", Social rose by 15 or more " + rose + LptVerdict(right && !sent && !rose, right && sent && rose);
        }

        // ---- petwarned -------------------------------------------------------------------------------------------------------

        static string PwnWarnedStep(string what, Sim me)
        {
            if (what == "make")
            {
                string w = LptMake(me, CASAgeGenderFlags.Human) ?? LptMake(me, CASAgeGenderFlags.Human) ?? LptMake(me, CASAgeGenderFlags.Cat) ?? LptMake(me, CASAgeGenderFlags.Dog);
                if (w != null) return w;
                PfrFriends(4);
                return "two women, a cat and a dog ready True";
            }
            if (!ShortcutOn("petlonely")) return "petlonely is off, petwarned only makes it urgent; verdict: SETUP";
            if (ShortcutOn("petfriend")) return "petfriend is on, the cat and the dog could keep each other company; verdict: SETUP";
            string no = PfrReady(me, 4);
            if (no != null) return no;
            Sim cat = LptSimAt(2), dog = LptSimAt(3);
            sLptLastSaid = "";
            PwnTired();
            cat.Motives.SetValue(CommodityKind.Social, -85f);
            dog.Motives.SetValue(CommodityKind.Social, -85f);
            LptTick();
            LptLook();
            int sent = (sLptTalk != null ? 1 : 0) + (sPwnSecond != null ? 1 : 0), wait = sent > 0 ? 90000 : 10000;
            string said = sLptLastSaid;
            bool catRose = PfrRose(2, -85f, wait), dogRose = PfrRose(3, -85f, wait);
            LptCalm();

            string main = "cat and dog at Social -85, two women at Energy and Fun -70: sent at once " + sent + ", the cat's Social rose " + catRose + ", the dog's " + dogRose;
            sPwnHold = true;  // from here on only the looks of this check, LptRun takes it back
            no = PfrReady(me, 4) ?? PwnSleeper(cat, dog, false);
            if (no != null) return main + "; before the waking: " + no;
            bool woken, came = false;
            no = PwnLook(cat, out woken);
            if (no != null) return main + "; at the waking: " + no;
            string after = "";
            if (woken)
            {
                cat.AddExitReason(ExitReason.CanceledByScript);  // the wait that stands for the sleep knows only this reason, a real sleep ends by the one of a click
                for (int i = 0; i < 600 && cat.InteractionQueue.Count > 0; i++) Simulator.Sleep(1u);
                sLptSleeping.SetValue(cat, false);
                came = PfrRose(2, -85f, 90000);
                if (!came) after = " (" + LptDoing(LptSimAt(0), cat) + "; " + LptDoing(LptSimAt(1), cat) + "; " + LptDoing(cat, cat) + ")";
                LptCalm();
            }
            main += "; cat asleep by its own choice woken " + woken + ", its Social rose " + came + after;
            no = PwnSleepEndsKept(me) ?? PwnSleeper(cat, dog, false);
            if (no != null) return main + "; before its second sleep: " + no;
            bool again = false;
            if (woken) no = PwnLook(cat, out again);
            if (no != null) return main + "; at its second sleep: " + no;

            // The cases in which nobody may be woken come last: a fault in their set-up does not hide the answers above.
            no = PwnSleepEnds(me) ?? PwnSleeper(cat, dog, true);
            if (no != null) return main + "; before its sleep on an order: " + no;
            bool ordered, snuggled, busy;
            no = PwnLook(cat, out ordered);
            if (no != null) return main + "; at its sleep on an order: " + no;
            no = PwnSleepEnds(me) ?? PwnSleeper(cat, dog, false);
            if (no != null) return main + "; before the snuggling: " + no;
            InteractionInstance sleep = cat.InteractionQueue.GetCurrentInteraction();
            // SIMULATED: the link that two snuggling pets have, to an order that nobody was given
            sleep.LinkedInteractionInstance = Sim.WaitToBeTalkedTo.Singleton.CreateInstance(cat, dog, new InteractionPriority(InteractionPriorityLevel.Autonomous), true, true);
            try { no = PwnLook(cat, out snuggled); }
            finally { sleep.LinkedInteractionInstance = null; }
            if (no != null) return main + "; at the snuggling: " + no;
            no = PwnBusyWomen(cat, out busy);
            if (no != null) return main + "; " + no;
            for (int i = 0; i < 2; i++) LptSimAt(i).Motives.SetValue(CommodityKind.Energy, -90f);
            bool alone = PwnLookWakes();  // nobody is free
            no = PwnSleepEnds(me);
            if (no != null) return main + "; at the end: " + no;
            bool right = !ordered && !snuggled && !busy && !alone && !again;
            return main + "; woken on an order of the player " + ordered + ", with nobody free " + alone + ", with busy people only " + busy + ", snuggled up with another pet " + snuggled + ", twice in six hours " + again
                + "; log line: " + (said.Length == 0 ? "none" : said.Length > 160 ? said.Substring(0, 160) : said)
                + LptVerdict(right && sent == 0 && !catRose && !dogRose && !woken, right && sent == 2 && catRose && dogRose && woken && came);
        }

        // Below the old limit of -60, above the urgent one of -80.
        static void PwnTired()
        {
            for (int i = 0; i < 2; i++) { LptSimAt(i).Motives.SetValue(CommodityKind.Energy, -70f); LptSimAt(i).Motives.SetValue(CommodityKind.Fun, -70f); }
        }

        // SIMULATED: the game's own mark of a sleep, and a wait in the queue that ends as a sleep does when it is broken off. null: the cat sleeps.
        static string PwnSleeper(Sim cat, Sim dog, bool player)
        {
            PwnTired();
            cat.Motives.MaxEverything();
            InteractionInstance sleep = PfrWait(cat, dog, player);
            for (int i = 0; sleep != null && i < 300 && !object.ReferenceEquals(cat.InteractionQueue.GetCurrentInteraction(), sleep); i++) Simulator.Sleep(1u);
            if (sleep == null || !object.ReferenceEquals(cat.InteractionQueue.GetCurrentInteraction(), sleep)) return "the cat did not take its sleep (" + LptDoing(cat, cat) + "); verdict: SETUP";
            sLptSleeping.SetValue(cat, true);
            cat.Motives.SetValue(CommodityKind.Social, -85f);
            LptTick();
            return null;
        }

        // Both women have one thing of their own to do: nobody is woken for them. Afterwards they are free again. Their needs are full here: with the switch off somebody at -70 is refused for
        // the need, which says nothing about the thing she does (run multi-29i). Orders, count and look follow each other without a wait, so no talk can come in between.
        static string PwnBusyWomen(Sim cat, out bool woken)
        {
            woken = false;
            Sim a = LptSimAt(0), b = LptSimAt(1);
            string no = PwnWomenFree(a, b, cat);
            if (no != null) return no;
            if (PfrWait(a, b, false) == null || PfrWait(b, a, false) == null || LptPersonRank(a, cat) != 1 || LptPersonRank(b, cat) != 1)
                return "the women are not busy with one thing each (" + LptDoing(a, cat) + "; " + LptDoing(b, cat) + "); verdict: SETUP";
            woken = PwnLookWakes();
            return PwnWomenFree(a, b, cat);
        }

        static string PwnWomenFree(Sim a, Sim b, Sim cat)
        {
            a.Motives.MaxEverything();
            b.Motives.MaxEverything();
            for (int k = 0; k < 900; k++)
            {
                if (LptPersonRank(a, cat) == 0 && LptPersonRank(b, cat) == 0) return null;
                if (k % 150 == 0)
                    foreach (Sim s in new Sim[] { a, b })
                    {
                        if (s.InteractionQueue.Count == 0) continue;
                        s.InteractionQueue.CancelAllInteractions();
                        s.AddExitReason(ExitReason.CanceledByScript);  // the only reason our own wait ends by
                    }
                Simulator.Sleep(1u);
            }
            return "the women are not free (" + LptDoing(a, cat) + "; " + LptDoing(b, cat) + "); verdict: SETUP";
        }

        static bool PwnLookWakes()
        {
            int was = PatchCounters()[kPwnWarned + 3];
            LptLook();
            return PatchCounters()[kPwnWarned + 3] > was;
        }

        // For the looks at which somebody has to be free for the cat. When nobody was woken because the women had got something to do, or because the cat slept no longer, the look says
        // nothing about its guard: SETUP. With the switch off no look is an urgent one (sPwnNow), and nobody is woken whatever the women do.
        static string PwnLook(Sim cat, out bool woken)
        {
            woken = PwnLookWakes();
            if (woken || !sPwnNow || cat.IsSleeping && cat.InteractionQueue.Count > 0 && PwnCompanyFree(cat)) return null;
            return "nobody was free for the cat, or it slept no longer (" + LptDoing(LptSimAt(0), cat) + "; " + LptDoing(LptSimAt(1), cat) + "; " + LptDoing(cat, cat) + "); verdict: SETUP";
        }

        static string PwnSleepEnds(Sim me)
        {
            Sim cat = LptSimAt(2);
            if (cat == null) return "the cat is gone; verdict: SETUP";
            sLptSleeping.SetValue(cat, false);
            return PfrReady(me, 4);
        }

        // As PfrReady, but the memory of who was woken stays.
        static string PwnSleepEndsKept(Sim me)
        {
            Dictionary<ulong, long> woken = new Dictionary<ulong, long>(sPwnWokenUntil);
            string no = PwnSleepEnds(me);
            foreach (KeyValuePair<ulong, long> w in woken) sPwnWokenUntil[w.Key] = w.Value;
            return no;
        }
    }
}
