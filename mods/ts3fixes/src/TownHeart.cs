using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Controllers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Socializing;
using Sims3.SimIFace;
using Sims3.SimIFace.Enums;
using Sims3.UI.CAS;

namespace Ts3Fixes
{
    // Townspeople who act in character (docs/12398). All ON by default, no tuning value changes. [verified, decompiled].
    //   loveletterbars [119531-119533] an admirer whom EA's own row "Write Love Letter" bars from writing of his own accord sends none
    //   datecallvenue  [119534-119536] an admirer's date call names one of the caller's own preferred venues when the town has one
    //   weddinggiftdead [119537-119539] a dead friend sends no wedding gift
    // Counters: would (switch off) / fixed / errors. Main thread only; nothing is kept between calls, so nothing survives a load.
    public static partial class Fixes
    {
        const int kThrLetter = 119531, kThrVenue = 119534, kThrGift = 119537;
        const BindingFlags kThrAll = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        static readonly FieldInfo sThrRel = typeof(AttractionNPCBehaviorController).GetField("mParentRelationship", kThrAll),
            sThrText = typeof(AttractionDateCall).GetField("mDialogText", kThrAll), sThrLot = typeof(AttractionDateCall).GetField("mDateLot", kThrAll), sThrCaller = typeof(AttractionDateCall).GetField("mCallingSimDesc", kThrAll),
            sThrTarget = typeof(BuffJustMarried.BuffInstanceJustMarried).GetField("mTargetSimID", kThrAll), sThrGiven = typeof(BuffJustMarried.BuffInstanceJustMarried).GetField("mSimsWhoHaveGivenGifts", kThrAll);
        static readonly MethodInfo sThrValid = typeof(AttractionNPCBehaviorController).GetMethod("IsValidRelationship", kThrAll, null, Type.EmptyTypes, null),
            sThrNext = typeof(AttractionNPCBehaviorController).GetMethod("SetLoveLetterAlarm", kThrAll, null, Type.EmptyTypes, null);
        delegate bool ThrBoolFn();
        delegate void ThrVoidFn();

        static void ApplyTownHeart()
        {
            if (sThrRel == null || sThrValid == null || sThrNext == null) AppliedLog().Add("loveletterbars: a member of AttractionNPCBehaviorController was not found, not patched");
            else Patch(typeof(AttractionNPCBehaviorController), "AttractionLoveLetterAlarm", Type.EmptyTypes, typeof(ThrLetterHook), "LetterHook", "LetterOrig");
            Patch(typeof(LoveLetter), "TryPickLoveLetterSender", new Type[] { typeof(Sim) }, typeof(ThrSenderHook), "SenderHook", "SenderOrig");
            if (sThrText == null || sThrLot == null || sThrCaller == null) AppliedLog().Add("datecallvenue: a member of AttractionDateCall was not found, not patched");
            else Patch(typeof(AttractionDateCall), "GetQueryResponse", new Type[] { typeof(Sim) }, typeof(ThrCallHook), "CallHook", "CallOrig");
            if (sThrTarget == null || sThrGiven == null) AppliedLog().Add("weddinggiftdead: a member of BuffInstanceJustMarried was not found, not patched");
            else Patch(typeof(BuffJustMarried.BuffInstanceJustMarried), "PickSimsToGiveGifts", Type.EmptyTypes, typeof(ThrGiftHook), "GiftHook", "GiftOrig");
        }

        // ---- loveletterbars ----
        // EA's row names the traits that keep a Sim from this social of his own accord (shipped: Coward, Unflirty). Read from the loaded data.
        static bool ThrBarred(SimDescription writer)
        {
            ActionData row = ActionData.Get("Write Love Letter");
            if (row == null || row.ActorTraitsRestrictWhenAutonomous == null || writer == null || writer.TraitManager == null) return false;
            foreach (TraitNames t in row.ActorTraitsRestrictWhenAutonomous)
                if (t != TraitNames.Unknown && writer.TraitManager.HasElement(t)) return true;
            return false;
        }

        public class ThrLetterHook
        {
            public void LetterHook()
            {
                int[] c = PatchCounters();
                bool stop = false;
                try
                {
                    // an ended relationship goes to EA's body, which disposes of the controller
                    if (GameUtils.IsInstalled(ProductVersion.EP8) && ((ThrBoolFn)Bind(typeof(ThrBoolFn), this, sThrValid))())
                    {
                        Relationship r = (Relationship)sThrRel.GetValue(this);
                        Sim played = r.GetASelectableSimIfAny();
                        if (played != null && ThrBarred(r.GetOtherSimDescription(played.SimDescription)))
                        {
                            stop = ShortcutOn("loveletterbars");
                            if (!stop) c[kThrLetter]++;
                        }
                    }
                    if (stop)
                    {
                        // as after a day without luck: EA asks again tomorrow, so a Sim who loses the trait writes again
                        ((ThrVoidFn)Bind(typeof(ThrVoidFn), this, sThrNext))();
                        c[kThrLetter + 1]++;
                        return;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kThrLetter + 2]++; }
                LetterOrig();
            }

            public void LetterOrig() { } // receives AttractionNPCBehaviorController.AttractionLoveLetterAlarm's original body
        }

        // EA's other way to a letter: once a day, by season, one attracted or romantic Sim of a member of the played household. When EA's
        // draw falls on a barred one, another of the same candidates writes; none left = no letter. Sims of other worlds have no traits here.
        public class ThrSenderHook
        {
            public static IMiniSimDescription SenderHook(Sim actor)
            {
                IMiniSimDescription got = SenderOrig(actor);
                int[] c = PatchCounters();
                try
                {
                    if (!ThrBarred(got as SimDescription)) return got;
                    if (!ShortcutOn("loveletterbars")) { c[kThrLetter]++; return got; }
                    List<IMiniSimDescription> left = new List<IMiniSimDescription>();
                    foreach (IMiniRelationship r in Relationship.GetAllInAndOutOfWorld(actor.SimDescription))
                    {
                        IMiniSimDescription o = SimDescription.GetIMiniSimDescription(r.GetOtherSimDescriptionId(actor.SimDescription));
                        if (o != null && Mailbox.WriteLoveLetterMailboxInteraction.Definition.CanWriteLetterTo(actor.SimDescription, o) && (r.AreAttracted || r.AreRomantic()) && !ThrBarred(o as SimDescription)) left.Add(o);
                    }
                    c[kThrLetter + 1]++;
                    return left.Count == 0 ? null : RandomUtil.GetRandomObjectFromList(left);
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kThrLetter + 2]++; return got; }
            }

            public static IMiniSimDescription SenderOrig(Sim actor) { return null; } // receives LoveLetter.TryPickLoveLetterSender's original body
        }

        // ---- datecallvenue ----
        // EA's own draw stands when the place is already one the caller likes, when he likes none here, or when he is not in the world
        // (his list lives on the Sim). Diving lots are left to EA's draw: the played Sim may not be able to dive.
        // Called on the answer, just before EA shows the question; public for the forced test.
        public static bool ThrVenue(AttractionDateCall call)
        {
            int[] c = PatchCounters();
            try
            {
                SimDescription caller = (SimDescription)sThrCaller.GetValue(call);
                Sim played = call.TargetSim, who = caller == null ? null : caller.CreatedSim;
                if (played == null || who == null || who.Autonomy == null || who.Autonomy.PreferredVenues == null) return false;
                Dictionary<IMetaObject, bool> likes = who.Autonomy.PreferredVenues;
                Lot now = (Lot)sThrLot.GetValue(call);
                if (now != null && likes.ContainsKey(now)) return false;
                List<Lot> lots = new List<Lot>();
                foreach (Lot l in LotManager.AllLotsWithoutCommonExceptions)
                    if (l.LotType == LotType.Commercial && !l.IsDivingLot && likes.ContainsKey(l)) lots.Add(l);
                if (lots.Count == 0) return false;
                if (!ShortcutOn("datecallvenue")) { c[kThrVenue]++; return false; }
                Lot lot = RandomUtil.GetRandomObjectFromList(lots);
                string text = Sims3.Gameplay.Utilities.Localization.LocalizeString(played.IsFemale, "Gameplay/Controllers/AttractionDateManager:AcceptCancelText", played, caller, lot.Name);
                sThrText.SetValue(call, text);
                sThrLot.SetValue(call, lot);
                c[kThrVenue + 1]++;
                return true;
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kThrVenue + 2]++; return false; }
        }

        public class ThrCallHook
        {
            public PhoneCall.QueryResponse CallHook(Sim actor)
            {
                ThrVenue((AttractionDateCall)(object)this);
                return CallOrig(actor);
            }

            public PhoneCall.QueryResponse CallOrig(Sim actor) { return default(PhoneCall.QueryResponse); } // receives AttractionDateCall.GetQueryResponse's original body
        }

        // ---- weddinggiftdead ----
        // Dead and in no household that lives: a ghost who is a member of a family may give.
        static bool ThrGone(SimDescription d)
        {
            return d != null && d.IsDead && !(d.IsGhost && d.Household != null && !d.Household.IsServiceNpcHousehold);
        }

        static void ThrDead(SimDescription d, List<ulong> given, List<ulong> dead)
        {
            if (d == null) return;
            foreach (Relationship r in Relationship.Get(d))
            {
                SimDescription o = r == null ? null : r.GetOtherSimDescription(d);
                if (ThrGone(o) && r.CurrentLTRLiking >= Sims3.Gameplay.Objects.Misc.WeddingGift.kMinLTRToGiveGift && o.YoungAdultOrAbove && o.IsHuman && !given.Contains(o.SimDescriptionId) && !dead.Contains(o.SimDescriptionId)) dead.Add(o.SimDescriptionId);
            }
        }

        public class ThrGiftHook
        {
            public List<ulong> GiftHook()
            {
                int[] c = PatchCounters();
                List<ulong> dead = new List<ulong>(), given = null;
                bool on = false;
                try
                {
                    SimDescription one = SimDescription.Find((ulong)sThrTarget.GetValue(this));
                    if (one != null)
                    {
                        given = (List<ulong>)sThrGiven.GetValue(this);
                        if (given == null) sThrGiven.SetValue(this, given = new List<ulong>());
                        ThrDead(one, given, dead);
                        ThrDead(one.Partner, given, dead);
                        on = ShortcutOn("weddinggiftdead");
                        // EA passes over everybody on its list of those who have given, so the living move up and the day's number is kept
                        if (on) given.AddRange(dead);
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kThrGift + 2]++; }
                try
                {
                    List<ulong> r = GiftOrig();
                    if (dead.Count > 0) c[on ? kThrGift + 1 : kThrGift]++;
                    return r;
                }
                finally
                {
                    if (on && given != null) foreach (ulong id in dead) given.Remove(id);  // who comes back to life may still give
                }
            }

            public List<ulong> GiftOrig() { return null; } // receives BuffInstanceJustMarried.PickSimsToGiveGifts's original body
        }
    }
}
