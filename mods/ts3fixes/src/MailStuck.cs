using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Misc;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.UI.CAS;

namespace Ts3Fixes
{
    // Mail that gets stuck (docs/12201). Three switches, all ON by default. No tuning value changes. [verified, decompiled].
    // Counters are would / fixed / errors.
    //
    //   mailgonesender  [109030-109032] a love letter or wedding gift of a Sim who is gone no longer blocks the mailbox
    //   mailleftover    [109033-109035] after a load: letters and gifts left in a Sim's pocket by such a stop are cleared or opened
    //   thankyoulist    [109036-109038] the givers of wedding gifts are listed for thank-you notes; one who is gone is taken off
    public static partial class Fixes
    {
        const int kMstGone = 109030, kMstLeft = 109033, kMstThank = 109036;
        const BindingFlags kMstAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). MstDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool MstTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void MstDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool MstHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        static List<ulong> sMstGivers;  // the givers of the gift that is being opened, before EA empties the list

        static void ApplyMailStuck()
        {
            // Not behind its switch: MstClear asks for it at each load.
            World.OnWorldLoadFinishedEventHandler -= MstLoaded;
            World.OnWorldLoadFinishedEventHandler += MstLoaded;
            if (ShortcutOn("mailgonesender"))
                Patch(typeof(LoveLetter), "OnRemovalFromMailbox", new Type[] { typeof(Sim) }, typeof(MstLetterHook), "TakeHook", "TakeOrig");
            if (ShortcutOn("thankyoulist"))
            {
                Patch(typeof(Gift), "OnRemovalFromMailbox", new Type[] { typeof(Sim) }, typeof(MstGiftHook), "OpenHook", "OpenOrig");
                Type notes = typeof(Mailbox).GetNestedType("WriteThankYouNotes", kMstAll);
                if (MstHave("thankyoulist", notes, "Mailbox.WriteThankYouNotes"))
                    Patch(notes, "AreThereCardsToWrite", new Type[] { typeof(Sim) }, typeof(MstCardHook), "CardsHook", "CardsOrig");
            }
            if (ShortcutOn("mailgonesender") || ShortcutOn("thankyoulist"))
                Patch(typeof(WeddingGift), "PostGiftTransferToSim", new Type[] { typeof(List<ulong>) }, typeof(MstCoupleHook), "PostHook", "PostOrig");
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // Does EA's method end in an error? A reply reads both Sims. A plain letter reads the first one, and the second only
        // through the first one's travel record.
        internal static bool MstFails(bool reply, bool first, bool second, bool firstHasRecord) { return !first || !second && (reply || firstHasRecord); }

        // The list to thank from: the givers still known, when EA's own list came shorter. simler90's core hands over the whole list
        // before it is emptied, so it is never shorter there and stays.
        internal static bool MstUseCopy(int copy, int given) { return copy > given; }

        // ---- mailgonesender ----------------------------------------------------------------------------------------------

        static bool MstLetterFails(LoveLetter l)
        {
            return MstFails(l.IsResponse, SimDescription.GetIMiniSimDescription(l.ActorSimID) != null, SimDescription.GetIMiniSimDescription(l.TargetSimID) != null, MiniSimDescription.Find(l.ActorSimID) != null);
        }

        public class MstLetterHook
        {
            public void TakeHook(Sim actor)
            {
                try
                {
                    if (MstLetterFails((LoveLetter)(object)this) && MstTry("mailgonesender", kMstGone))
                    {
                        MstDone(true, kMstGone);  // no message; the mailbox goes on and destroys the letter as usual
                        return;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kMstGone + 2]++; }
                TakeOrig(actor);
            }
            public void TakeOrig(Sim actor) { }
        }

        static bool MstKnown(ulong id)
        {
            SimDescription d = SimDescription.Find(id);
            return d != null && d.IsValidDescription;
        }

        public class MstCoupleHook
        {
            public void PostHook(List<ulong> giftGivers)
            {
                List<ulong> copy = sMstGivers;
                sMstGivers = null;
                WeddingGift g = (WeddingGift)(object)this;
                try
                {
                    if ((!MstKnown(g.SimADescID) || !MstKnown(g.SimBDescID)) && MstTry("mailgonesender", kMstGone))
                    {
                        MstDone(true, kMstGone);  // EA hands out the presents outside this method; there is no couple left to thank for
                        return;
                    }
                    if (copy != null && MstUseCopy(copy.Count, giftGivers.Count) && MstTry("thankyoulist", kMstThank))
                    {
                        giftGivers = copy;
                        MstDone(true, kMstThank);
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kMstGone + 2]++; }
                PostOrig(giftGivers);
            }
            public void PostOrig(List<ulong> giftGivers) { }
        }

        // ---- thankyoulist ------------------------------------------------------------------------------------------------

        public class MstGiftHook
        {
            public void OpenHook(Sim actor)
            {
                Gift g = (Gift)(object)this;
                sMstGivers = g is WeddingGift && g.GiftGiversList != null ? g.GiftGiversList.FindAll(MstKnown) : null;
                try { OpenOrig(actor); }
                finally { sMstGivers = null; }
            }
            public void OpenOrig(Sim actor) { }
        }

        // The note action writes to the first Sim of the list without a test. For one who is gone it ends in an error, and when he is
        // the last one the action has no end. Asked by the menu and at the start of the action.
        public class MstCardHook
        {
            public static bool CardsHook(Sim actor)
            {
                try
                {
                    Relationship r = actor.Partner == null ? null : actor.GetRelationship(actor.Partner, false);
                    List<ulong> list = r == null ? null : r.SimsNeedingThankyouLetters;
                    if (list != null && !list.TrueForAll(MstKnown) && MstTry("thankyoulist", kMstThank))
                    {
                        list.RemoveAll(delegate (ulong id) { return !MstKnown(id); });
                        MstDone(list.TrueForAll(MstKnown), kMstThank);
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kMstThank + 2]++; }
                return CardsOrig(actor);
            }
            public static bool CardsOrig(Sim actor) { return false; }
        }

        // ---- mailleftover ------------------------------------------------------------------------------------------------

        // One minute after the load: a gift that is opened shows its message over the selected Sim.
        static void MstLoaded(object sender, EventArgs e)
        {
            sMstGivers = null;
            try { if (AlarmManager.Global != null) AlarmManager.Global.AddAlarm(1f, TimeUnit.Minutes, MstSweep, "Ts3Fixes.MailLeftover", AlarmType.NeverPersisted, null); }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kMstLeft + 2]++; }
        }

        public static void MstSweep()
        {
            if (PlumbBob.SelectedActor == null) return;
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                try { MstClear(s); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kMstLeft + 2]++; }
            }
        }

        // Read back from the pocket: Destroy takes an item out of it at once, but HasBeenDestroyed turns true only after the call (docs/531).
        // Letters are never meant for a pocket. An opened gift has no givers left; one with givers came home from a trip unopened.
        public static void MstClear(Sim s)
        {
            if (s == null || s.HasBeenDestroyed || s.Inventory == null) return;
            foreach (LoveLetter l in s.Inventory.FindAll<LoveLetter>(false))
                if (MstTry("mailleftover", kMstLeft)) { l.Destroy(); MstDone(!s.Inventory.Contains(l), kMstLeft); }
            foreach (Gift g in s.Inventory.FindAll<Gift>(false))
            {
                if (!MstTry("mailleftover", kMstLeft)) continue;
                if (g.GiftGiversList != null && g.GiftGiversList.Count > 0) g.OnRemovalFromMailbox(s);
                g.Destroy();
                MstDone(!s.Inventory.Contains(g), kMstLeft);
            }
        }
    }
}
