using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.Situations;
using Sims3.SimIFace;
using Sims3.UI;

namespace Ts3Fixes
{
    // The igloo helper, guests who bring a friend, and the order of gifts (docs/12242). All ON by default. No tuning value of our own.
    // [verified, decompiled]. Counters are would / fixed / errors.
    //
    //   igloohelper      [114980-114982] a finished igloo also counts for the Sims who helped
    //   partyfriendodds  [114983-114985] a guest brings a friend with the chance of the party that is planned
    //   giftturnkeep     [114986-114988] the order of gifts goes on when somebody leaves in his turn
    public static partial class Fixes
    {
        const int kSmpIgloo = 114980, kSmpFriend = 114983, kSmpGift = 114986;
        const uint kSmpBrickEvent = 777u;  // EA's animation event "one more brick"
        const BindingFlags kSmpAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        static readonly FieldInfo sSmpIgloo = typeof(Terrain.MakeIgloo).GetField("mIgloo", kSmpAll);
        static readonly FieldInfo sSmpReady = typeof(GiftPile).GetField("mSimsReady", kSmpAll);
        static readonly FieldInfo sSmpCurrent = typeof(GiftPile).GetField("mCurrentSim", kSmpAll);
        static readonly FieldInfo sSmpChance = typeof(PartyParams).GetField("PercentageChanceOfBringingAFriend", kSmpAll);
        static float sSmpHouse = -1f;  // the house party's own value, read before the first change

        static bool SmpHave(string sw, string name, params object[] m)
        {
            foreach (object o in m) if (o == null) { AppliedLog().Add(sw + ": not found: " + name); return false; }
            return true;
        }

        static void ApplySmallParty()
        {
            if (ShortcutOn("igloohelper") && SmpHave("igloohelper", "MakeIgloo.mIgloo", sSmpIgloo))
                Patch(typeof(Terrain.MakeIgloo), "EventCallbackUpdateState", new Type[] { typeof(StateMachineClient), typeof(IEvent) }, typeof(SmpIglooHook), "BrickHook", "BrickOrig");
            if (ShortcutOn("partyfriendodds") && SmpHave("partyfriendodds", "PartyParams.PercentageChanceOfBringingAFriend", sSmpChance))
                Patch(typeof(PartyPickerDialog), "Show", typeof(SmpPickHook), "PickHook", "PickOrig");
            if (ShortcutOn("giftturnkeep") && SmpHave("giftturnkeep", "GiftPile.mSimsReady/mCurrentSim", sSmpReady, sSmpCurrent))
                Patch(typeof(GiftPile), "RemoveSim", new Type[] { typeof(Sim) }, typeof(SmpGiftHook), "LeaveHook", "LeaveOrig");
        }

        // ---- igloohelper

        public class SmpIglooHook
        {
            public void BrickHook(StateMachineClient sender, IEvent evt)
            {
                List<Sim> helpers = null;
                Sim first = null;
                try
                {
                    if (evt.EventId == kSmpBrickEvent) helpers = SmpHelpers((InteractionInstance)(object)this, out first);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kSmpIgloo + 2]++; helpers = null; }
                BrickOrig(sender, evt);
                if (helpers == null) return;
                try { SmpCredit((InteractionInstance)(object)this, first, helpers); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kSmpIgloo + 2]++; }
            }
            public void BrickOrig(StateMachineClient sender, IEvent evt) { }
        }

        // The other builders, but only for the first one in the use list: he is the one who sends EA's events.
        static List<Sim> SmpHelpers(InteractionInstance ii, out Sim first)
        {
            first = ii.InstanceActor as Sim;
            GameObject igloo = sSmpIgloo.GetValue(ii) as GameObject;
            if (first == null || igloo == null || igloo.ActorsUsingMe.Count < 2 || igloo.ActorsUsingMe[0] != first) return null;
            List<Sim> l = new List<Sim>();
            foreach (Sim s in igloo.ActorsUsingMe) if (s != null && s != first) l.Add(s);
            return l;
        }

        static void SmpCredit(InteractionInstance ii, Sim first, List<Sim> helpers)
        {
            IIgloo igloo = sSmpIgloo.GetValue(ii) as IIgloo;
            // Adding nothing gives EA's own answer to "is it finished", the one its events have just been sent for.
            if (igloo == null || !igloo.UpdateCompletion(0f)) return;
            int[] c = PatchCounters();
            if (!ShortcutOn("igloohelper")) { c[kSmpIgloo]++; return; }
            foreach (Sim s in helpers) if (!s.HasBeenDestroyed) EventTracker.SendEvent(EventTypeId.kBuiltIgloo, s, first);
            c[kSmpIgloo + 1]++;
        }

        // ---- partyfriendodds

        // EA's class and field with the parameters of a party that has its own; null = the house party's, as in EA's code.
        static FieldInfo SmpParams(PartyPickerDialog.PartyType t)
        {
            switch (t)
            {
                case PartyPickerDialog.PartyType.kFuneral: return typeof(Funeral).GetField("kFuneralParams", kSmpAll);
                case PartyPickerDialog.PartyType.kCampaign: return typeof(CampaignFundraiser).GetField("kCampaignFundraiserParams", kSmpAll);
                case PartyPickerDialog.PartyType.kBirthday: return typeof(BirthdayParty).GetField("kBirthdayPartyParams", kSmpAll);
                case PartyPickerDialog.PartyType.kWedding: return typeof(WeddingParty).GetField("kWeddingPartyParams", kSmpAll);
                case PartyPickerDialog.PartyType.kTeenParty: return typeof(TeenParty).GetField("kTeenPartyParams", kSmpAll);
                case PartyPickerDialog.PartyType.kChildSlumberParty:
                case PartyPickerDialog.PartyType.kTeenSlumberParty: return typeof(SlumberParty).GetField("kSlumberPartyParams", kSmpAll);
                case PartyPickerDialog.PartyType.kJuiceKeggerParty: return typeof(JuiceKeggerParty).GetField("kJuiceKeggerPartyParams", kSmpAll);
                case PartyPickerDialog.PartyType.kTailgatingParty: return typeof(TailgatingParty).GetField("kTailgatingPartyParams", kSmpAll);
                case PartyPickerDialog.PartyType.kBonfire: return typeof(BonfireParty).GetField("kBonfireParams", kSmpAll);
                case PartyPickerDialog.PartyType.kVideoGameLANParty: return typeof(VideoGameLANParty).GetField("kVideoGameLANPartyParams", kSmpAll);
                case PartyPickerDialog.PartyType.kMasqueradeBall: return typeof(MasqueradeBall).GetField("kMasqueradeBallParams", kSmpAll);
                case PartyPickerDialog.PartyType.kVictoryParty: return typeof(VictoryParty).GetField("kVictoryPartyParams", kSmpAll);
            }
            return null;
        }

        public class SmpPickHook
        {
            // The phone call is the only caller; right after this dialog it draws for each guest with the house party's chance, and nothing
            // else in the game reads that number. So the number is set for the party just chosen, each time.
            public static PartyPickerDialog.PartyInfo PickHook(PartyPickerDialog.PartyType partyTypes, List<PhoneSimPicker.SimPickerInfo> sims, ThumbnailKey simThumb, bool isPartyAtHome,
                float curfewStart, float curfewEnd, float venueOpenTime, float venueCloseTime, PartyPickerDialog.ClothingType restrictClothingTypeTo, bool isHostFemale)
            {
                PartyPickerDialog.PartyInfo info = PickOrig(partyTypes, sims, simThumb, isPartyAtHome, curfewStart, curfewEnd, venueOpenTime, venueCloseTime, restrictClothingTypeTo, isHostFemale);
                try { if (info != null) SmpSetChance(info.PartyType); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kSmpFriend + 2]++; }
                return info;
            }
            public static PartyPickerDialog.PartyInfo PickOrig(PartyPickerDialog.PartyType partyTypes, List<PhoneSimPicker.SimPickerInfo> sims, ThumbnailKey simThumb, bool isPartyAtHome,
                float curfewStart, float curfewEnd, float venueOpenTime, float venueCloseTime, PartyPickerDialog.ClothingType restrictClothingTypeTo, bool isHostFemale) { return null; }
        }

        static void SmpSetChance(PartyPickerDialog.PartyType t)
        {
            PartyParams house = HouseParty.HousePartyParams;
            if (sSmpHouse < 0f) sSmpHouse = house.PercentageChanceOfBringingAFriend;
            float want = sSmpHouse;
            FieldInfo f = SmpParams(t);
            if (f != null)
            {
                PartyParams own = f.GetValue(null) as PartyParams;
                if (own != null) want = own.PercentageChanceOfBringingAFriend;
            }
            bool on = ShortcutOn("partyfriendodds");
            int[] c = PatchCounters();
            if (!on && want != sSmpHouse) c[kSmpFriend]++;
            float set = on ? want : sSmpHouse;
            if (house.PercentageChanceOfBringingAFriend != set) sSmpChance.SetValue(house, set);
            if (on && want != sSmpHouse) c[house.PercentageChanceOfBringingAFriend == want ? kSmpFriend + 1 : kSmpFriend + 2]++;
        }

        // ---- giftturnkeep

        // Pure rule (also used by the check): the place in the list that counts as "had the last turn" once the Sim at this place has
        // left. -1 = nobody, EA then begins with the first one, who is the next in that case.
        internal static int SmpBefore(int place) { return place - 1; }
        // Does EA's order differ? Without the Sim it always begins with the first; right for the first and for the last place.
        internal static bool SmpDiffers(int place, int count) { return place > 0 && place < count - 1; }

        public class SmpGiftHook
        {
            // EA's GetGift.Cleanup calls this for a Sim who breaks off, and then OpenNextGift, which looks for the one after him.
            public void LeaveHook(Sim sim)
            {
                try { SmpLeave((GiftPile)(object)this, sim); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kSmpGift + 2]++; }
                LeaveOrig(sim);
            }
            public void LeaveOrig(Sim sim) { }
        }

        static void SmpLeave(GiftPile pile, Sim sim)
        {
            if (sim == null || sSmpCurrent.GetValue(pile) as Sim != sim) return;  // not his turn
            List<Sim> ready = (List<Sim>)sSmpReady.GetValue(pile);
            int place = ready.IndexOf(sim);
            if (place < 0) return;
            bool differs = SmpDiffers(place, ready.Count);
            if (!ShortcutOn("giftturnkeep")) { if (differs) PatchCounters()[kSmpGift]++; return; }
            int before = SmpBefore(place);
            sSmpCurrent.SetValue(pile, before < 0 ? null : ready[before]);
            if (differs) PatchCounters()[kSmpGift + 1]++;
        }
    }
}
