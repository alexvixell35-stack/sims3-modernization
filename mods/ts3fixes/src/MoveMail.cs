using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.CelebritySystem;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Moving;
using Sims3.Gameplay.RealEstate;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.UI;

namespace Ts3Fixes
{
    // Mail that stays behind, a second ride home, top parties, the family's own birthday (docs/12691). Four switches, all ON by default (EA bugs; secondride
    // is a fault of our own ridehomeveh). No tuning change, nothing new in a save. Counters: would / done / errors.
    //
    //   movemail    [122660-122664] the played family moves: everything but the bills goes from the old mailbox to the new one (+ things moved / things handed over)
    //   secondride  [122670-122672] the order home in the own vehicle is given once a day for each place, not once a day (the test sits in CarpoolRides.cs)
    //   topparty    [122680-122682] a party better than great can bring the invitation to a celebrity's party, and a fundraiser has its own message for it
    //   bdayfamily  [122690-122692] the birthday talk is there when the guests are invited, also for the family's own birthday Sims
    public static partial class Fixes
    {
        const int kMvmMail = 122660, kMvmRide = 122670, kTpy = 122680, kBdf = 122690;

        static void ApplyMoveMail()
        {
            // ShortcutOn("movemail")
            // LocationHomeDeed has the same MoveHomeLot, but nothing calls it.
            Patch(typeof(GameplayMovingModel), "Apply", Type.EmptyTypes, typeof(MvmMoveHook), "DialogHook", "DialogOrig");
            Patch(typeof(RealEstateManager), "MoveHomeLot", new Type[] { typeof(Sim), typeof(Lot), typeof(Lot), typeof(bool) }, typeof(MvmMoveHook), "HomeHook", "HomeOrig");
        }

        static void ApplyTopParty()
        {
            // ShortcutOn("topparty")
            if (sTpyChance == null || sTpyAbove == null || sTpyStars == null || sTpyOver == null) AppliedLog().Add("topparty: not found: a field of HouseParty");
            else if (TwmSimler()) AppliedLog().Add("topparty: simler90's core mod draws for the invitation itself; only the fundraiser's message is replaced");
            else Patch(typeof(HouseParty), "OnStartedPartyFinishes", Type.EmptyTypes, typeof(TpyEndHook), "FinishHook", "FinishOrig");
            Patch(typeof(CampaignFundraiser), "ShowPartyEndTNS", new Type[] { typeof(Party.PartyOutcomes) }, typeof(TpyFundHook), "FundHook", "FundOrig");
        }

        static void ApplyBdayFamily()
        {
            // ShortcutOn("bdayfamily")
            if (sBdfSims == null) AppliedLog().Add("bdayfamily: not found: BirthdayParty.mBirthdaySims");
            else Patch(typeof(HouseParty.Prepare), "TimeToInviteGuests", Type.EmptyTypes, typeof(BdfHook), "FamilyHook", "FamilyOrig");
        }

        // ---- movemail ----------------------------------------------------------------------------------------------------

        static Lot MvmHome() { return Household.ActiveHousehold == null ? null : Household.ActiveHousehold.LotHome; }

        static bool MvmGoes(IGameObject o) { return o != null && !o.HasBeenDestroyed && !(o is Bill); }

        // The played family's home was "old" before the move. Not when anybody still lives there, and not for a base camp, where EA moves the mail.
        static void MvmAfter(Lot old)
        {
            int[] c = PatchCounters();
            try
            {
                Lot home = MvmHome();
                if (old == null || home == null || home == old || old.Household != null || old.IsBaseCampLotType) return;
                Mailbox from = old.FindMailbox();
                if (from == null || from.Inventory == null) return;
                List<IGameObject> hidden = from.InvisibleObjectList.FindAll(MvmGoes), shown = from.Inventory.FindAll<IGameObject>(false).FindAll(MvmGoes);
                Mailbox to = home.FindMailbox();
                if (hidden.Count + shown.Count == 0)
                {
                    if (to != null && ShortcutOn("movemail")) MvmTrip(from, to);
                    return;
                }
                if (!ShortcutOn("movemail")) { c[kMvmMail]++; return; }
                if (to == null) { home.EnsureLotObjects(); to = home.FindMailbox(); }  // EA's own step that gives a home its mailbox
                int n = to != null && to.Inventory != null ? MvmMove(from, to, hidden, shown) : MvmHand(from, Sim.ActiveActor, hidden, shown);
                c[n == hidden.Count + shown.Count ? kMvmMail + 1 : kMvmMail + 2]++;  // what could not be moved is still in the old mailbox
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kMvmMail + 2]++; }
        }

        static int MvmMove(Mailbox from, Mailbox to, List<IGameObject> hidden, List<IGameObject> shown)
        {
            int n = 0;
            foreach (IGameObject o in hidden)  // the carrier has not brought it yet: it stays hidden
            {
                if (!to.InvisibleObjectList.Contains(o)) to.InvisibleObjectList.Add(o);
                from.InvisibleObjectList.Remove(o);
                n++;
            }
            foreach (IGameObject o in shown)
            {
                if (!from.Inventory.TryToRemove(o)) continue;
                if (to.Inventory.TryToAdd(o)) n++;
                else from.Inventory.TryToAdd(o);
            }
            PatchCounters()[kMvmMail + 3] += n;
            MvmTrip(from, to);
            return n;
        }

        // Away from home (trip, University, the future) the home's mailbox gives its mail to the traveller at the end (EA, LotManager.OnMovedInVacationWorld).
        static void MvmTrip(Mailbox from, Mailbox to)
        {
            if (!GameUtils.IsAnyTravelBasedWorld()) return;
            if (from.InvisibleObjectList.Count == 0 && from.Inventory.IsEmpty) from.StopListenToReturnFromWorld();
            to.StopListenToReturnFromWorld();
            to.ListenToReturnFromWorld();
        }

        // No mailbox and no room for one: the selected Sim gets it as if he had fetched it (EA's GrabMail): a gift is opened, a doll goes to its owner.
        // EA's calls come after the pocket has taken the thing: what is refused stays in the old mailbox as it was.
        static int MvmHand(Mailbox from, Sim who, List<IGameObject> hidden, List<IGameObject> shown)
        {
            int n = 0;
            int[] c = PatchCounters();
            if (who == null || who.Inventory == null) return 0;
            List<IGameObject> all = new List<IGameObject>(hidden);
            all.AddRange(shown);
            List<IAmPutInMailbox> got = new List<IAmPutInMailbox>();
            for (int i = 0; i < all.Count; i++)
            {
                IGameObject o = all[i];
                bool wasHidden = i < hidden.Count;
                if (!(wasHidden ? from.InvisibleObjectList.Remove(o) : from.Inventory.TryToRemove(o))) continue;
                if (!who.Inventory.TryToAdd(o))
                {
                    if (wasHidden) from.InvisibleObjectList.Add(o);
                    else from.Inventory.TryToAdd(o);
                    continue;
                }
                n++;
                IAmPutInMailbox mail = o as IAmPutInMailbox;
                if (mail == null) continue;
                got.Add(mail);
                try
                {
                    if (wasHidden) mail.OnEnteringMailbox();  // the step the carrier would have made
                    mail.OnRemovalFromMailbox(who);
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kMvmMail + 2]++; }
            }
            foreach (IAmPutInMailbox mail in got)  // after all of them, as EA does it: one message for several gems
                try { mail.OnTransferComplete(who); }
                catch (ResetException) { throw; }
                catch (Exception) { c[kMvmMail + 2]++; }
            c[kMvmMail + 4] += n;
            return n;
        }

        public class MvmMoveHook
        {
            public void DialogHook()
            {
                Lot old = MvmHome();
                DialogOrig();
                MvmAfter(old);
            }
            public void DialogOrig() { } // receives GameplayMovingModel.Apply

            public void HomeHook(Sim sim, Lot oldLotHome, Lot newLotHome, bool bShowTNS)
            {
                Lot old = MvmHome();
                HomeOrig(sim, oldLotHome, newLotHome, bShowTNS);
                if (old == oldLotHome) MvmAfter(old);
            }
            public void HomeOrig(Sim sim, Lot oldLotHome, Lot newLotHome, bool bShowTNS) { } // receives RealEstateManager.MoveHomeLot
        }

        // ---- secondride (asked by CprFix in CarpoolRides.cs) -------------------------------------------------------------

        static readonly Dictionary<Sim, List<Lot>> sMvmFrom = new Dictionary<Sim, List<Lot>>();  // the places he was sent home from today; the day is in sCprSent

        static bool MvmOtherPlace(Sim s, Lot start)
        {
            List<Lot> l;
            return start != null && sMvmFrom.TryGetValue(s, out l) && !l.Contains(start);
        }

        static void MvmRideFrom(Sim s, Lot start, bool sameDay)
        {
            List<Lot> l;
            if (sMvmFrom.Count > 32 && !sMvmFrom.ContainsKey(s)) sMvmFrom.Clear();
            if (!sMvmFrom.TryGetValue(s, out l)) { l = new List<Lot>(); sMvmFrom[s] = l; }
            if (!sameDay) l.Clear();
            l.Add(start);
        }

        // ---- topparty ----------------------------------------------------------------------------------------------------

        static readonly FieldInfo sTpyChance = typeof(HouseParty).GetField("kChanceForInvitationToNpcParty", kAnyAll), sTpyAbove = typeof(HouseParty).GetField("kNpcHostMaxNumCelebrityLevelsAbove", kAnyAll),
            sTpyStars = typeof(HouseParty).GetField("mNumberOfCelebrityGuests", kInstAll), sTpyOver = typeof(HouseParty).GetField("mbPartyFinishedCalled", kInstAll),
            sTpyMoney = typeof(CampaignFundraiser).GetField("mTotalCampaignContributions", kInstAll);

        static bool TpyTop(Party.PartyOutcomes o) { return o == Party.PartyOutcomes.kAmazingParty || o == Party.PartyOutcomes.kKillerParty || o == Party.PartyOutcomes.kRagingParty; }

        // The highest level among the celebrity guests, when the party ends better than great; 0: EA's own draw, or none.
        static uint TpyLevel(HouseParty p)
        {
            uint[] stars = sTpyStars.GetValue(p) as uint[];
            if (stars == null || (bool)sTpyOver.GetValue(p) || !GameUtils.IsInstalled(ProductVersion.EP3) || !TpyTop(p.GetPartyOutcome())
                || p.GetSpecialPartyOutcome() == Party.SpecialPartyOutcome.kSpecialConditionsFailed) return 0;
            uint level = 0;
            for (int i = 0; i < stars.Length; i++) if (stars[i] != 0) level = (uint)i + 1;
            return level;
        }

        public class TpyEndHook
        {
            public void FinishHook()
            {
                int[] c = PatchCounters();
                uint level = 0;
                try { level = TpyLevel((HouseParty)(object)this); }  // before EA's end, which adds points
                catch (ResetException) { throw; }
                catch (Exception) { c[kTpy + 2]++; }
                FinishOrig();
                try
                {
                    if (level == 0) return;
                    if (!ShortcutOn("topparty")) { c[kTpy]++; return; }
                    c[kTpy + 1]++;
                    if (RandomUtil.RandomChance01((float)sTpyChance.GetValue(null))) NpcParty.ForceNpcPartyFromGreatHouseParty(Math.Min(level + (uint)sTpyAbove.GetValue(null), CelebrityManager.HighestLevel));
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kTpy + 2]++; }
            }
            public void FinishOrig() { } // receives HouseParty.OnStartedPartyFinishes
        }

        static string TpyText(Sim host, string key) { return Localization.LocalizeString(host.IsFemale, "Gameplay/Notifications/Party:" + key, host.SimDescription); }
        static string TpyText(Sim host, Party.PartyOutcomes o) { return TpyText(host, o == Party.PartyOutcomes.kRagingParty ? "GoodRaging" : o == Party.PartyOutcomes.kKillerParty ? "GoodKiller" : "GoodAmazing"); }

        // EA's notice of a fundraiser with the text HouseParty has for this result.
        static bool TpyFund(CampaignFundraiser p, Party.PartyOutcomes o)
        {
            if (!TpyTop(o)) return false;
            if (!ShortcutOn("topparty")) { PatchCounters()[kTpy]++; return false; }
            string text = TpyText(p.Host, o);
            if (p.Host.Occupation is Sims3.Gameplay.Careers.Political)
                text += "\r\n" + Localization.LocalizeString(p.Host.IsFemale, "Gameplay/Notifications/Party:CampaignCont", p.Host.SimDescription, sTpyMoney.GetValue(p));
            StyledNotification.Show(new StyledNotification.Format(text, ObjectGuid.InvalidObjectGuid, p.Host.ObjectId, StyledNotification.NotificationStyle.kGameMessagePositive), "w_party");
            PatchCounters()[kTpy + 1]++;
            return true;
        }

        public class TpyFundHook
        {
            public void FundHook(Party.PartyOutcomes partyResult)
            {
                bool shown = false;
                try { shown = TpyFund((CampaignFundraiser)(object)this, partyResult); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kTpy + 2]++; }
                if (!shown) FundOrig(partyResult);
            }
            public void FundOrig(Party.PartyOutcomes partyResult) { } // receives CampaignFundraiser.ShowPartyEndTNS
        }

        // ---- bdayfamily --------------------------------------------------------------------------------------------------

        static readonly FieldInfo sBdfSims = typeof(BirthdayParty).GetField("mBirthdaySims", kInstAll);

        // His birthday topic; live: it has not worn out (6 hours).
        static ActiveTopic BdfTopic(Sim s, out bool live)
        {
            live = false;
            ActiveTopic old = null;
            foreach (ActiveTopic t in s.SocialComponent.ActiveTopics)
                if (t != null && t.Type == "Birthday") { old = t; if (t.PassesTestFunction()) { live = true; break; } }
            return old;
        }

        // EA looks for birthdays when the party is phoned in, up to a day ahead. The guests are not touched here. An elder's "birthday" is a draw for his death: left to EA.
        static int BdfRun(BirthdayParty p, bool on)
        {
            List<Sim> list = (List<Sim>)sBdfSims.GetValue(p), sims = p.Host.Household.Sims;
            int n = 0;
            for (int i = 0; i < sims.Count; i++)
            {
                Sim s = sims[i];
                if (s == null || s.HasBeenDestroyed || s.SocialComponent == null || s.SimDescription.Elder || !s.SimDescription.IsDueToAgeUp()) continue;
                bool live;
                BdfTopic(s, out live);
                if (live && list.Contains(s)) continue;
                n++;
                if (!on) continue;
                if (!list.Contains(s)) list.Add(s);
                ActiveTopic.AddToSim(s, "Birthday");  // one that is there already is renewed
            }
            return n;
        }

        public class BdfHook
        {
            public void FamilyHook()
            {
                FamilyOrig();
                try
                {
                    BirthdayParty p = ((HouseParty.Prepare)(object)this).Parent as BirthdayParty;
                    if (p == null || p.Host == null || p.Host.Household == null || !p.Host.IsSelectable) return;
                    bool on = ShortcutOn("bdayfamily");
                    PatchCounters()[on ? kBdf + 1 : kBdf] += BdfRun(p, on);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kBdf + 2]++; }
            }
            public void FamilyOrig() { } // receives HouseParty.Prepare.TimeToInviteGuests
        }
    }
}
