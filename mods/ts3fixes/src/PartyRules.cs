using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.ActiveCareer.ActiveCareers;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.RabbitHoles;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Fixes
{
    // Parties and the prom (docs/9502). Ten switches, all ON by default. No tuning value changes. [verified, decompiled].
    // Counters are would / fixed / errors.
    //
    //   npcpartycrash     [82060-82062] with University installed, a party in town nobody of the house is invited to still takes place and can be crashed
    //   partynexthost      [82063-82065] planning a party in town goes on to the next host when one knows nobody
    //   socialiteinvite   [82066-82068] keggers and bonfires in town invite a household member with enough social group influence
    //   invitelate        [82069-82071] a guest invited after the others were called comes too, and counts
    //   poolpartylate     [82072-82074] a pool party in the evening lasts as long as a party has to
    //   partyleavecancel  [82075-82077] a guest who leaves cancels his own party actions only
    //   feastcancel       [82078-82080] guests of a feast that is called off get hungry again
    //   slumbervisitnull  [82081-82083] a slumber party starts although the first guest has no visit on record
    //   giftpilenodoor    [82084-82086] a gift party in a house without a front door calls its guests
    //   promdatenull      [82087-82089] one teen who cannot be brought into town does not keep the others from the prom
    public static partial class Fixes
    {
        const int kPtyCrash = 82060, kPtyHost = 82063, kPtySocial = 82066, kPtyLate = 82069, kPtyPool = 82072, kPtyLeave = 82075, kPtyFeast = 82078, kPtySlumber = 82081, kPtyGift = 82084, kPtyProm = 82087;
        const BindingFlags kPtyAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). PtyDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool PtyTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void PtyDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool PtyHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        static readonly MethodInfo sPtySoonM = typeof(NpcParty.PartyStartingSoon).GetMethod("DoPartyStartingSoon", kPtyAll), sPtyGuestM = typeof(NpcParty).GetMethod("TryGetSelectableInvitedGuest", kPtyAll),
            sPtyDressM = typeof(HouseParty).GetMethod("PushSwitchOutfit", kPtyAll), sPtyRentM = typeof(RentScheduler).GetMethod("InviteToLot", kPtyAll), sPtyHungerM = typeof(FeastParty).GetMethod("EnableHungerMotive", kPtyAll),
            sPtyPajamaM = typeof(SlumberParty).GetMethod("CreatePajama", kPtyAll);
        static readonly FieldInfo sPtyLevel = typeof(NpcParty).GetField("kSocialiteUnlockLevelNeededToBeInvited", kPtyAll), sPtyTries = typeof(NpcParty).GetField("kMaxCandidateHostsToConsider", kPtyAll),
            sPtyInviteA = typeof(HouseParty.Prepare).GetField("mAlarmGuestInvite", kPtyAll), sPtyCount = typeof(Party).GetField("NumberOfInvitedGuests", kPtyAll), sPtyList = typeof(HostedSituation).GetField("GuestDescriptions", kPtyAll),
            sPtyHour = typeof(PoolParty).GetField("kHourToGoHome", kPtyAll), sPtyDied = typeof(PoolParty).GetField("mHostDied", kPtyAll), sPtyForced = typeof(Situation).GetField("mForcedInteractions", kPtyAll),
            sPtyOff = typeof(Motive).GetField("mInstanceDisabled", kPtyAll), sPtyWhere = typeof(PromSituation).GetField("mLocation", kPtyAll), sPtyShot = typeof(PromSituation).GetField("mPushNpcsOneShot", kPtyAll),
            sPtyProm = typeof(PromSituation).GetField("sInstance", kPtyAll), sPtyBatch = typeof(PromSituation).GetField("kNpcsPushedPerBatch", kPtyAll), sPtyPause = typeof(PromSituation).GetField("kNpcsPushedInterval", kPtyAll);
        static readonly MethodInfo sPtyDateM = typeof(PromSituation).GetMethod("GetPromDate", kPtyAll, null, new Type[] { typeof(SimDescription) }, null);
        public static SimDescription sPtyTestSocialite;  // forced repro: this Sim has the influence
        public static bool sPtyTestHost;                 // forced repro: an NPC host counts as the player's
        static bool sPtyTestCounts;                      // check: stands in for another fix that counts the guest inside InviteNewSim
        static int sPtyInner;                            // check: how far the number had risen before invitelate looked at it
        static Sim sPtyLeaving;                          // the guest whose way home is being prepared

        static void ApplyPartyRules()
        {
            if (ShortcutOn("npcpartycrash") && PtyHave("npcpartycrash", sPtySoonM, "NpcParty+PartyStartingSoon.DoPartyStartingSoon") && PtyHave("npcpartycrash", sPtyGuestM, "NpcParty.TryGetSelectableInvitedGuest"))
                Patch(typeof(NpcParty.PartyStartingSoon), "DoNpcInvitationPhoneCall", Type.EmptyTypes, typeof(PtySoonHook), "CallHook", "CallOrig");
            if (ShortcutOn("partynexthost") && PtyHave("partynexthost", sPtyTries, "NpcParty.kMaxCandidateHostsToConsider"))
                Patch(typeof(NpcParty), "ChooseHostAndGuests", new Type[] { typeof(List<SimDescription>), typeof(Party.PartyType), typeof(SimDescription).MakeByRefType(), typeof(List<SimDescription>).MakeByRefType() }, typeof(PtyHostHook), "ChooseHook", "ChooseOrig");
            if (ShortcutOn("socialiteinvite") && PtyHave("socialiteinvite", sPtyLevel, "NpcParty.kSocialiteUnlockLevelNeededToBeInvited"))
                Patch(typeof(NpcParty), "GetGuestFromActiveHousehold", new Type[] { typeof(SimDescription), typeof(Party.PartyType) }, typeof(PtySocialHook), "GuestHook", "GuestOrig");
            if (ShortcutOn("invitelate") && PtyHave("invitelate", sPtyInviteA, "HouseParty+Prepare.mAlarmGuestInvite") && PtyHave("invitelate", sPtyCount, "Party.NumberOfInvitedGuests") && PtyHave("invitelate", sPtyList, "HostedSituation.GuestDescriptions")
                && PtyHave("invitelate", sPtyDressM, "HouseParty.PushSwitchOutfit") && PtyHave("invitelate", sPtyRentM, "RentScheduler.InviteToLot"))
            {
                Patch(typeof(HostedSituation), "InviteNewSim", new Type[] { typeof(SimDescription) }, typeof(PtyLateHook), "InviteHook", "InviteOrig");
                Patch(typeof(HouseParty.Prepare), "TimeToInviteGuests", Type.EmptyTypes, typeof(PtyRentHook), "TimeHook", "TimeOrig");
            }
            if (ShortcutOn("poolpartylate") && PtyHave("poolpartylate", sPtyHour, "PoolParty.kHourToGoHome") && PtyHave("poolpartylate", sPtyDied, "PoolParty.mHostDied"))
                Patch(typeof(PoolParty), "CheckIfGuestsNeedToGoHome", Type.EmptyTypes, typeof(PtyPoolHook), "CheckHook", "CheckOrig");
            if (ShortcutOn("partyleavecancel") && PtyHave("partyleavecancel", sPtyForced, "Situation.mForcedInteractions"))
            {
                Type[] sim = new Type[] { typeof(Sim) };
                Patch(typeof(Situation), "RemoveAllInteractionsFromThisSituation", Type.EmptyTypes, typeof(PtyCancelHook), "RemoveHook", "RemoveOrig");
                Patch(typeof(TeenParty), "OnSimGoingHome", sim, typeof(PtyTeenHook), "HomeHook", "HomeOrig");
                Patch(typeof(BonfireParty), "OnSimGoingHome", sim, typeof(PtyBonfireHook), "HomeHook", "HomeOrig");
                Patch(typeof(JuiceKeggerParty), "OnSimGoingHome", sim, typeof(PtyKegHook), "HomeHook", "HomeOrig");
                Patch(typeof(TailgatingParty), "OnSimGoingHome", sim, typeof(PtyTailHook), "HomeHook", "HomeOrig");
                Patch(typeof(VictoryParty), "OnSimGoingHome", sim, typeof(PtyVictoryHook), "HomeHook", "HomeOrig");
                Patch(typeof(VideoGameLANParty), "OnSimGoingHome", sim, typeof(PtyLanHook), "HomeHook", "HomeOrig");
                Patch(typeof(MasqueradeBall), "OnSimGoingHome", sim, typeof(PtyBallHook), "HomeHook", "HomeOrig");
            }
            if (ShortcutOn("feastcancel") && PtyHave("feastcancel", sPtyHungerM, "FeastParty.EnableHungerMotive") && PtyHave("feastcancel", sPtyOff, "Motive.mInstanceDisabled"))
                Patch(typeof(HouseParty), "CleanUp", Type.EmptyTypes, typeof(PtyFeastHook), "CleanUpHook", "CleanUpOrig");
            if (ShortcutOn("slumbervisitnull") && PtyHave("slumbervisitnull", sPtyPajamaM, "SlumberParty.CreatePajama"))
                Patch(typeof(SlumberParty), "OnGuestHasArrived", new Type[] { typeof(Sim) }, typeof(PtySlumberHook), "ArriveHook", "ArriveOrig");
            if (ShortcutOn("giftpilenodoor"))
                Patch(typeof(GiftGivingParty), "TryCreateAndPlaceGiftPile", Type.EmptyTypes, typeof(PtyGiftHook), "PileHook", "PileOrig");
            if (ShortcutOn("promdatenull") && PtyHave("promdatenull", sPtyWhere, "PromSituation.mLocation") && PtyHave("promdatenull", sPtyShot, "PromSituation.mPushNpcsOneShot") && PtyHave("promdatenull", sPtyProm, "PromSituation.sInstance")
                && PtyHave("promdatenull", sPtyDateM, "PromSituation.GetPromDate") && PtyHave("promdatenull", sPtyBatch, "PromSituation.kNpcsPushedPerBatch") && PtyHave("promdatenull", sPtyPause, "PromSituation.kNpcsPushedInterval"))
            {
                Patch(typeof(PromSituation), "OnPushDatesToActiveHousehold", Type.EmptyTypes, typeof(PtyDatesHook), "DatesHook", "DatesOrig");
                Patch(typeof(PromSituation), "PushAllNpcTeensToLocationOneShot", Type.EmptyTypes, typeof(PtyTeensHook), "TeensHook", "TeensOrig");
            }
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // Has planning stopped at a host who knows nobody? Then there are hosts left and EA's number of tries is not used up.
        internal static bool PtyStopped(bool planned, int left, int used, int most) { return !planned && left > 0 && used < most; }

        // Is the guest sent home by the hour although the shortest time of a party is not over?
        internal static bool PtyTooSoon(bool otherDay, float hour, int homeHour, long now, long leastEnd) { return (otherDay || hour >= homeHour) && now < leastEnd; }

        // ---- npcpartycrash -----------------------------------------------------------------------------------------------

        public class PtySoonHook
        {
            public void CallHook()
            {
                try
                {
                    NpcParty p = ((NpcParty.PartyStartingSoon)(object)this).Parent;
                    if (p != null && p.Host != null && p.Host.LotHome != null && ((PtyGuestFn)Bind(typeof(PtyGuestFn), p, sPtyGuestM))() == null && PtyTry("npcpartycrash", kPtyCrash))
                    {
                        // nobody to phone: EA's own step without University, which shows its notice to an invited Sim only
                        ((AlarmTimerCallback)Bind(typeof(AlarmTimerCallback), this, sPtySoonM))();
                        PtyDone(p.IsVisibleToPlayer() || p.SituationExited, kPtyCrash);
                        return;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kPtyCrash + 2]++; }
                CallOrig();
            }
            public void CallOrig() { }
        }

        delegate Sim PtyGuestFn();

        // ---- partynexthost ------------------------------------------------------------------------------------------------

        public class PtyHostHook
        {
            public static bool ChooseHook(List<SimDescription> hosts, Party.PartyType type, out SimDescription host, out List<SimDescription> guests)
            {
                int most = (int)sPtyTries.GetValue(null), start = hosts != null ? hosts.Count : 0;
                bool ok = ChooseOrig(hosts, type, out host, out guests);
                // EA takes a host with too few guests off the list and goes on, but returns when he has none at all
                while (hosts != null && PtyStopped(ok, hosts.Count, start - hosts.Count, most) && PtyTry("partynexthost", kPtyHost))
                {
                    hosts.RemoveAt(0);
                    if (hosts.Count > 0) ok = ChooseOrig(hosts, type, out host, out guests);
                    PtyDone(true, kPtyHost);
                }
                return ok;
            }
            public static bool ChooseOrig(List<SimDescription> hosts, Party.PartyType type, out SimDescription host, out List<SimDescription> guests) { host = null; guests = null; return false; }
        }

        // ---- socialiteinvite ---------------------------------------------------------------------------------------------

        static bool PtySocialite(SimDescription d)
        {
            if (d == sPtyTestSocialite) return true;
            if (!NpcParty.SelectableGuestTest(d) || d.SkillManager == null) return false;
            InfluenceSkillSocialite s = d.SkillManager.GetElement(SkillNames.InfluenceSocialite) as InfluenceSkillSocialite;
            return s != null && s.CurrentUnlockLevel >= (int)sPtyLevel.GetValue(null);
        }

        public class PtySocialHook
        {
            public static SimDescription GuestHook(SimDescription host, Party.PartyType type)
            {
                SimDescription d = GuestOrig(host, type);
                try
                {
                    // EA's rule for these parties asks for the types of the player's own parties, which never come here
                    if (d != null || type != Party.PartyType.NPCJuiceKeggerParty && type != Party.PartyType.NPCBonfire || Household.ActiveHousehold == null) return d;
                    List<SimDescription> all = new List<SimDescription>();
                    List<SimDescription> home = Household.ActiveHousehold.SimDescriptions;
                    for (int i = 0; i < home.Count; i++) if (home[i] != null && PtySocialite(home[i])) all.Add(home[i]);
                    if (sPtyTestSocialite != null && !all.Contains(sPtyTestSocialite)) all.Add(sPtyTestSocialite);
                    if (all.Count == 0 || !PtyTry("socialiteinvite", kPtySocial)) return d;
                    d = RandomUtil.GetRandomObjectFromList(all);
                    PtyDone(d != null, kPtySocial);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kPtySocial + 2]++; }
                return d;
            }
            public static SimDescription GuestOrig(SimDescription host, Party.PartyType type) { return null; }
        }

        // ---- invitelate --------------------------------------------------------------------------------------------------

        // Puts this guest on the list of a rented lot (EA copies the list when the lot is rented).
        static void PtyRent(HouseParty p, SimDescription d)
        {
            RentScheduler r = RentScheduler.Instance;
            if (r == null || p.Lot == null || p.Lot == p.Host.LotHome) return;
            DateAndTime later = SimClock.Add(p.StartTime, TimeUnit.Days, 1f);  // EA's method wants a time after the rent has begun
            ((PtyRentFn)Bind(typeof(PtyRentFn), r, sPtyRentM))(p.Host, d, p.Lot, later);
        }

        delegate bool PtyRentFn(Sim host, SimDescription guest, Lot lot, DateAndTime time);

        // The rules of EA's Prepare.SimAvailableForParty.
        static bool PtyAvailable(SimDescription d)
        {
            if (d.DeathStyle != SimDescription.DeathType.None) return d.IsPlayableGhost;
            Sim s = d.CreatedSim;
            return s == null || DaycareSituation.GetDaycareSituationForSim(s) == null && !(Sims3.Gameplay.Controllers.ResortManager.IsResortWorker(s) && s.GetSituationOfType<ServiceSituation>() != null);
        }

        // Have the guests been called? They are called once, while the party is prepared.
        static bool PtyCalled(HouseParty p)
        {
            HouseParty.Prepare w = p.Child as HouseParty.Prepare;
            if (w == null) return false;  // under way: the phone offers no more invitations (a policeman who joins a kegger comes this way too)
            AlarmHandle h = (AlarmHandle)sPtyInviteA.GetValue(w);
            return h == AlarmHandle.kInvalidHandle || AlarmManager.Global.GetTimeLeft(h, TimeUnit.Minutes) <= 0f;
        }

        public class PtyLateHook
        {
            public void InviteHook(SimDescription d)
            {
                HouseParty p = (object)this as HouseParty;
                int before = p == null ? 0 : (int)sPtyCount.GetValue(p);
                InviteOrig(d);
                try
                {
                    if (p != null && sPtyTestCounts) sPtyCount.SetValue(p, before + 1);
                    if (p != null) sPtyInner = (int)sPtyCount.GetValue(p) - before;
                    if (p == null || d == null || p.Host == null || p.Lot == null || !p.Host.IsSelectable && !sPtyTestHost) return;
                    if (ShortcutOn("invitelate"))
                    {
                        // the menu stops at EA's limit of guests. partyinvite (#2241) hooks the same method and may have counted this guest already
                        if ((int)sPtyCount.GetValue(p) == before) sPtyCount.SetValue(p, before + 1);
                        PtyRent(p, d);
                    }
                    if (!PtyCalled(p) || !PtyAvailable(d) || d.CreatedSim != null && p.Guests.Contains(d.CreatedSim) || !PtyTry("invitelate", kPtyLate)) return;
                    // EA's own steps for a guest, from the one time the list is read
                    Sim s = d.CreatedSim;
                    if (s == null) s = d.Instantiate(p.Lot);
                    if (s == null) return;
                    p.Guests.Add(s);
                    s.AssignRole(p);
                    ((PtySimFn)Bind(typeof(PtySimFn), p, BodyOn(p.GetType(), sPtyDressM)))(s);  // a bachelor party has clothes of its own
                    if (s.LotCurrent != p.Lot) p.PushComeToParty(s);
                    else p.OnRouteToPartySucceeded(s, 0f);
                    PtyDone(p.Guests.Contains(s), kPtyLate);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kPtyLate + 2]++; }
            }
            public void InviteOrig(SimDescription d) { }
        }

        delegate void PtySimFn(Sim s);

        public class PtyRentHook
        {
            public void TimeHook()
            {
                try
                {
                    // the fiancee EA adds after the lot was rented, and guests who were invited later
                    HouseParty p = ((HouseParty.Prepare)(object)this).Parent;
                    if (ShortcutOn("invitelate") && p != null && p.Host != null && p.Host.IsSelectable)
                    {
                        // No list enumerator in the hooks of this file whose loop can wait: a save made meanwhile cannot write one.
                        List<SimDescription> all = (List<SimDescription>)sPtyList.GetValue(p);
                        for (int i = 0; i < all.Count; i++) if (all[i] != null) PtyRent(p, all[i]);
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kPtyLate + 2]++; }
                TimeOrig();
            }
            public void TimeOrig() { }
        }

        // ---- poolpartylate -----------------------------------------------------------------------------------------------

        public class PtyPoolHook
        {
            public void CheckHook()
            {
                try
                {
                    PoolParty p = (PoolParty)(object)this;
                    DateAndTime now = SimClock.CurrentTime();
                    if (PtyTooSoon(now.DayOfWeek != p.StartTime.DayOfWeek, now.Hour, (int)sPtyHour.GetValue(null), now.Ticks, p.EarliestPossibleEndTime.Ticks))
                    {
                        bool any = false;
                        for (int i = 0; i < p.Guests.Count; i++) if (!p.Guests[i].IsSelectable) any = true;
                        if (any && PtyTry("poolpartylate", kPtyPool))
                        {
                            // EA's other reasons to leave stay
                            bool died = (bool)sPtyDied.GetValue(p);
                            List<Sim> all = new List<Sim>(p.Guests);
                            for (int i = 0; i < all.Count; i++) if (!all[i].IsSelectable && (died || all[i].MoodManager.IsInNegativeMood)) p.MakeGuestGoHome(all[i]);
                            PtyDone(true, kPtyPool);
                            return;
                        }
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kPtyPool + 2]++; }
                CheckOrig();
            }
            public void CheckOrig() { }
        }

        // ---- partyleavecancel --------------------------------------------------------------------------------------------

        public class PtyCancelHook
        {
            public void RemoveHook()
            {
                Sim leaving = sPtyLeaving;
                if (leaving != null && PtyCancelOne(this, leaving)) return;
                RemoveOrig();
            }
            public void RemoveOrig() { }
        }

        // Cancels the forced actions of this one guest. False: EA's method runs.
        static bool PtyCancelOne(object situation, Sim leaving)
        {
            try
            {
                List<Pair<Sim, ulong>> all = (List<Pair<Sim, ulong>>)sPtyForced.GetValue(situation);
                bool others = false;
                foreach (Pair<Sim, ulong> f in all) if (f.First != leaving && PtyWaits(f)) others = true;
                if (!others || !PtyTry("partyleavecancel", kPtyLeave)) return false;
                List<Pair<Sim, ulong>> his = new List<Pair<Sim, ulong>>();
                for (int i = all.Count - 1; i >= 0; i--)
                {
                    if (all[i].First != leaving && PtyWaits(all[i])) continue;
                    if (all[i].First == leaving) his.Add(all[i]);
                    all.RemoveAt(i);  // his, and those that are over: EA never empties this list
                }
                foreach (Pair<Sim, ulong> f in his) if (leaving.InteractionQueue != null) leaving.InteractionQueue.CancelInteraction(f.Second);
                PtyDone(true, kPtyLeave);
                return true;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kPtyLeave + 2]++; }
            return false;
        }

        static bool PtyWaits(Pair<Sim, ulong> f)
        {
            if (f.First == null || f.First.HasBeenDestroyed || f.First.InteractionQueue == null) return false;
            foreach (InteractionInstance i in f.First.InteractionQueue.InteractionList) if (i != null && i.Id == f.Second) return true;
            return false;
        }

        public class PtyTeenHook
        {
            public void HomeHook(Sim s)
            {
                Sim was = sPtyLeaving;
                sPtyLeaving = s;
                try { HomeOrig(s); }
                finally { sPtyLeaving = was; }
            }
            public void HomeOrig(Sim s) { }
        }

        public class PtyBonfireHook
        {
            public void HomeHook(Sim s)
            {
                Sim was = sPtyLeaving;
                sPtyLeaving = s;
                try { HomeOrig(s); }
                finally { sPtyLeaving = was; }
            }
            public void HomeOrig(Sim s) { }
        }

        public class PtyKegHook
        {
            public void HomeHook(Sim s)
            {
                Sim was = sPtyLeaving;
                sPtyLeaving = s;
                try { HomeOrig(s); }
                finally { sPtyLeaving = was; }
            }
            public void HomeOrig(Sim s) { }
        }

        public class PtyTailHook
        {
            public void HomeHook(Sim s)
            {
                Sim was = sPtyLeaving;
                sPtyLeaving = s;
                try { HomeOrig(s); }
                finally { sPtyLeaving = was; }
            }
            public void HomeOrig(Sim s) { }
        }

        public class PtyVictoryHook
        {
            public void HomeHook(Sim s)
            {
                Sim was = sPtyLeaving;
                sPtyLeaving = s;
                try { HomeOrig(s); }
                finally { sPtyLeaving = was; }
            }
            public void HomeOrig(Sim s) { }
        }

        public class PtyLanHook
        {
            public void HomeHook(Sim s)
            {
                Sim was = sPtyLeaving;
                sPtyLeaving = s;
                try { HomeOrig(s); }
                finally { sPtyLeaving = was; }
            }
            public void HomeOrig(Sim s) { }
        }

        public class PtyBallHook
        {
            public void HomeHook(Sim s)
            {
                Sim was = sPtyLeaving;
                sPtyLeaving = s;
                try { HomeOrig(s); }
                finally { sPtyLeaving = was; }
            }
            public void HomeOrig(Sim s) { }
        }

        // ---- feastcancel -------------------------------------------------------------------------------------------------

        delegate void PtyHungerFn(Sim s, bool makeHungry);

        public class PtyFeastHook
        {
            public void CleanUpHook()
            {
                try
                {
                    FeastParty p = (object)this as FeastParty;
                    if (p != null)
                        for (int i = 0; i < p.Guests.Count; i++)
                        {
                            Sim s = p.Guests[i];
                            Motive m = s != null && s.Motives != null ? s.Motives.GetMotive(CommodityKind.Hunger) : null;
                            if (m == null || !(bool)sPtyOff.GetValue(m) || !PtyTry("feastcancel", kPtyFeast)) continue;
                            ((PtyHungerFn)Bind(typeof(PtyHungerFn), p, sPtyHungerM))(s, false);
                            PtyDone(!(bool)sPtyOff.GetValue(m), kPtyFeast);
                        }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kPtyFeast + 2]++; }
                CleanUpOrig();
            }
            public void CleanUpOrig() { }
        }

        // ---- slumbervisitnull --------------------------------------------------------------------------------------------

        public class PtySlumberHook
        {
            public void ArriveHook(Sim s)
            {
                bool none = s != null && s.LotCurrent != null && VisitSituation.FindVisitSituationInvolvingGuest(s) == null;
                if (!none || !PtyTry("slumbervisitnull", kPtySlumber)) { ArriveOrig(s); return; }
                try { ArriveOrig(s); }  // greets him, then stops at the visit he does not have
                catch (NullReferenceException) { }
                try
                {
                    ((PtySimFn)Bind(typeof(PtySimFn), this, sPtyPajamaM))(s);
                    PtyDone(true, kPtySlumber);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kPtySlumber + 2]++; }
            }
            public void ArriveOrig(Sim s) { }
        }

        // ---- giftpilenodoor ----------------------------------------------------------------------------------------------

        public class PtyGiftHook
        {
            public bool PileHook()
            {
                try
                {
                    Lot lot = ((GiftGivingParty)(object)this).Lot;
                    bool door = lot == null || (lot.HasVirtualResidentialSlots ? lot.FindApartmentDoor() : lot.GetFrontDoor(eFrontDoorType.kFrontDoorTypeDefault)) != null;
                    if (!door && PtyTry("giftpilenodoor", kPtyGift))
                    {
                        PtyDone(true, kPtyGift);
                        return false;  // EA's "no room for the presents": it says so, and the party goes on
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kPtyGift + 2]++; }
                return PileOrig();
            }
            public bool PileOrig() { return false; }
        }

        // ---- promdatenull ------------------------------------------------------------------------------------------------

        // This teen as a Sim in town; EA's way to bring him, null when that fails.
        static Sim PtyTeen(SimDescription d)
        {
            if (d.CreatedSim == null) d.InstantiateOffScreen(d.LotHome);
            return d.CreatedSim;
        }

        delegate SimDescription PtyDateFn(SimDescription d);
        static SimDescription PtyDate(SimDescription d) { return ((PtyDateFn)Delegate.CreateDelegate(typeof(PtyDateFn), sPtyDateM))(d); }  // bind-ok: static

        public class PtyDatesHook
        {
            public void DatesHook()
            {
                if (!ShortcutOn("promdatenull") || Household.ActiveHousehold == null)
                {
                    try { DatesOrig(); }
                    catch (NullReferenceException) { PatchCounters()[kPtyProm]++; throw; }
                    return;
                }
                PromSituation p = (PromSituation)(object)this;
                List<SimDescription> all = new List<SimDescription>(Household.ActiveHousehold.SimDescriptions);
                for (int i = 0; i < all.Count; i++)
                {
                    SimDescription d = all[i];
                    try
                    {
                        SimDescription date = d.Teen ? PtyDate(d) : null;
                        if (date == null) continue;
                        Sim s = PtyTeen(date);
                        if (s != null) p.ForceSituationSpecificInteraction(Household.ActiveHousehold.LotHome, s, VisitLot.Singleton, null, null, null);
                        else PatchCounters()[kPtyProm + 1]++;
                    }
                    catch (ResetException) { throw; }
                    catch (Exception) { PatchCounters()[kPtyProm + 2]++; }
                }
            }
            public void DatesOrig() { }
        }

        public class PtyTeensHook
        {
            public void TeensHook()
            {
                if (!ShortcutOn("promdatenull"))
                {
                    try { TeensOrig(); }
                    catch (NullReferenceException) { PatchCounters()[kPtyProm]++; throw; }
                    return;
                }
                PromSituation p = (PromSituation)(object)this;
                RabbitHole where = (RabbitHole)sPtyWhere.GetValue(p);
                int n = 0;
                List<SimDescription> all = Household.EveryHumanSimDescription();
                for (int i = 0; i < all.Count; i++)
                {
                    SimDescription d = all[i];
                    if (sPtyProm.GetValue(null) == null) break;
                    if (!d.Teen || d.IsEnrolledInBoardingSchool()) continue;
                    bool fresh = d.CreatedSim == null, sent = false;
                    try
                    {
                        Sim s = PtyTeen(d);
                        if (s == null) PatchCounters()[kPtyProm + 1]++;  // EA stops here, for good
                        else if (!s.IsSelectable)
                        {
                            SimDescription date = PtyDate(s.SimDescription);
                            if (date == null || date.CreatedSim == null || !date.CreatedSim.IsSelectable)
                            {
                                p.ForceSituationSpecificInteraction(where, s, PromSituation.GoToProm.Singleton, null, null, null);
                                sent = true;
                            }
                        }
                    }
                    catch (ResetException) { throw; }
                    catch (Exception) { PatchCounters()[kPtyProm + 2]++; }
                    if (fresh) Simulator.Sleep(0u);
                    if (sent && ++n == (int)sPtyBatch.GetValue(null))
                    {
                        n = 0;
                        Simulator.Sleep((uint)SimClock.ConvertToTicks((float)sPtyPause.GetValue(null), TimeUnit.Minutes));
                    }
                }
                OneShotFunction shot = (OneShotFunction)sPtyShot.GetValue(p);
                if (shot == null) return;
                Simulator.DestroyObject(shot.ObjectId);
                shot.Dispose();
                sPtyShot.SetValue(p, null);
            }
            public void TeensOrig() { }
        }
    }
}
