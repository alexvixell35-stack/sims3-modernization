using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Seasons;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Parties the neighbours give (docs/12374). Five switches, all ON by default. No tuning value changes, nothing of ours in the save.
    // [verified, decompiled]. Counters are would / fixed / errors.
    //
    //   holidayparty   [119946-119949] on a holiday the day's ordinary party waits until the holiday party has had its turn (119949: rolled afterwards)
    //   partydeclined  [119950-119952] who said no to the invitation is not called or texted about the start or about missing the party
    //   partyhosthome  [119953-119956] a host who is not at home goes home, an hour before his party and while it runs (119956: party kept on for him)
    //   partyplace     [119957-119959] a neighbour who is with a played Sim is not taken away to a party elsewhere
    //   partytiredguest [119960-119962] a played guest who gets tired or uncomfortable is not sent home, an invited one not asked out at midnight either (the user's decision, 2026-12-25)
    public static partial class Fixes
    {
        const int kNpaHoliday = 119946, kNpaRolled = 119949, kNpaDeclined = 119950, kNpaHost = 119953, kNpaKept = 119956, kNpaPlace = 119957, kNpaTired = 119960;
        const BindingFlags kNpaAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        delegate void NpaVoidFn();

        static readonly MethodInfo sNpaRollM = typeof(NpcParty).GetMethod("ScheduleTodaysParty", kNpaAll), sNpaSoonM = typeof(NpcParty.PartyStartingSoon).GetMethod("DoPartyStartingSoon", kNpaAll);
        static readonly FieldInfo sNpaAsked = typeof(NpcParty).GetField("sPendingRequestHighestCelebrityLevelForForcedNpcParty", kNpaAll), sNpaNo = typeof(NpcParty).GetField("mPlayerDeclinedInvitation", kNpaAll),
            sNpaTries = typeof(HostedSituation).GetField("mNumRouteFailures", kNpaAll), sNpaMost = typeof(HostedSituation).GetField("kMaxNumChancesToGetToLot", kNpaAll),
            sNpaPut = typeof(NpcParty.DisplayInvitation).GetField("mPlaceHostFunction", kNpaAll);
        static bool sNpaRolling;  // only during our own call of EA's roll, which cannot yield

        static bool NpaHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }

        // Always swapped; the switches are read per call.
        static void ApplyNpcParties()
        {
            if (NpaHave("holidayparty", sNpaRollM, "NpcParty.ScheduleTodaysParty") && NpaHave("holidayparty", sNpaAsked, "NpcParty.sPendingRequestHighestCelebrityLevelForForcedNpcParty"))
            {
                Patch(typeof(NpcParty), "ScheduleTodaysParty", Type.EmptyTypes, typeof(NpaRollHook), "RollHook", "RollOrig");
                Patch(typeof(NpcSeasonalPartyManager), "ScheduleNpcParty", Type.EmptyTypes, typeof(NpaSeasonHook), "SeasonHook", "SeasonOrig");
            }
            if (NpaHave("partydeclined", sNpaNo, "NpcParty.mPlayerDeclinedInvitation") && NpaHave("partydeclined", sNpaSoonM, "NpcParty+PartyStartingSoon.DoPartyStartingSoon"))
            {
                Patch(typeof(NpcParty.PartyStartingSoon), "DoNpcInvitationPhoneCall", Type.EmptyTypes, typeof(NpaCallHook), "CallHook", "CallOrig");
                Patch(typeof(NpcParty), "PlaceMissedNpcPartyPhoneCall", Type.EmptyTypes, typeof(NpaMissedHook), "MissedHook", "MissedOrig");
            }
            if (NpaHave("partyhosthome", sNpaTries, "HostedSituation.mNumRouteFailures") && NpaHave("partyhosthome", sNpaMost, "HostedSituation.kMaxNumChancesToGetToLot"))
            {
                Patch(typeof(NpcParty.PartyStartingSoon), "DoPartyStartingSoon", Type.EmptyTypes, typeof(NpaSoonHook), "SoonHook", "SoonOrig");
                Patch(typeof(NpcParty), "HaveAllHostsLeft", Type.EmptyTypes, typeof(NpaLeftHook), "LeftHook", "LeftOrig");
            }
            Patch(typeof(NpcParty), "NpcGuestTest", new Type[] { typeof(SimDescription), typeof(SimDescription) }, typeof(NpaGuestHook), "GuestHook", "GuestOrig");
            if (NpaHave("partyplace", sNpaPut, "NpcParty+DisplayInvitation.mPlaceHostFunction"))
                Patch(typeof(NpcParty.DisplayInvitation), "EnsureHostAtHome", Type.EmptyTypes, typeof(NpaPutHook), "PutHook", "PutOrig");
            Patch(typeof(NpcParty), "AddSimToGoHome", new Type[] { typeof(Sim), typeof(List<Sim>) }, typeof(NpaTiredHook), "TiredHook", "TiredOrig");
            Patch(typeof(VisitSituation), "CheckIfItsTimeToLeave", Type.EmptyTypes, typeof(NpaLateHook), "LateHook", "LateOrig");
        }

        // ---- holidayparty ------------------------------------------------------------------------------------------------

        // Pure. Does the ordinary party wait? Only on a holiday, before the hour EA plans the holiday party, and while that party is still to come:
        // EA's alarm for it is known, or (its handle is lost by a load) nobody of the house plans a party. A promised celebrity party goes first, as before.
        internal static bool NpaWaits(bool holiday, float hour, int planHour, bool alarmKnown, bool ownParty, bool promised)
        {
            return holiday && !promised && hour < planHour && (alarmKnown || !ownParty);
        }

        static int NpaPlanHour(Sims3.SimIFace.Enums.Season s)
        {
            switch (s)
            {
                case Sims3.SimIFace.Enums.Season.Fall: return NpcCostumeParty.kHourToScheduleNpcCostumeParty;
                case Sims3.SimIFace.Enums.Season.Spring: return NpcHouseParty.kHourToScheduleNpcHouseParty;
                case Sims3.SimIFace.Enums.Season.Summer: return NpcPoolParty.kHourToScheduleNpcPoolParty;
                case Sims3.SimIFace.Enums.Season.Winter: return NpcFeastParty.kHourToScheduleNpcFeastParty;
            }
            return 0;
        }

        static bool NpaHolidayAhead()
        {
            HolidayManager hm = HolidayManager.Instance;
            if (hm == null || !SeasonsManager.Enabled || !hm.IsThisDayAHoliday(SimClock.CurrentTime())) return false;
            bool own = false;
            Household house = Household.ActiveHousehold;
            if (house != null) foreach (Sim s in house.Sims) if (Party.GetPartyForSim(s) != null) own = true;
            return NpaWaits(true, SimClock.CurrentTime().Hour, NpaPlanHour(SeasonsManager.CurrentSeason), NpcSeasonalPartyManager.sStartNpcSesonalPartyAlarm != AlarmHandle.kInvalidHandle, own, (uint)sNpaAsked.GetValue(null) != 0);
        }

        public class NpaRollHook
        {
            public static void RollHook()
            {
                try
                {
                    if (!sNpaRolling && NpcParty.GetScheduledNpcParty() == null && NpaHolidayAhead())
                    {
                        bool on = ShortcutOn("holidayparty");
                        PatchCounters()[on ? kNpaHoliday + 1 : kNpaHoliday]++;
                        if (on) return;
                    }
                }
                catch (Exception) { PatchCounters()[kNpaHoliday + 2]++; }
                RollOrig();
            }
            public static void RollOrig() { }
        }

        public class NpaSeasonHook
        {
            public static void SeasonHook()
            {
                SeasonOrig();
                // no holiday party (nobody in town has a pool, or the player gave one himself): the ordinary one gets its roll now
                try
                {
                    if (!ShortcutOn("holidayparty") || NpcParty.GetScheduledNpcParty() != null) return;
                    sNpaRolling = true;
                    ((NpaVoidFn)Delegate.CreateDelegate(typeof(NpaVoidFn), sNpaRollM))();  // bind-ok: static
                    PatchCounters()[kNpaRolled]++;
                }
                catch (Exception) { PatchCounters()[kNpaHoliday + 2]++; }
                finally { sNpaRolling = false; }
            }
            public static void SeasonOrig() { }
        }

        // ---- partydeclined -----------------------------------------------------------------------------------------------

        static bool NpaSaidNo(NpcParty p) { return p != null && (bool)sNpaNo.GetValue(p); }

        public class NpaCallHook
        {
            public void CallHook()
            {
                bool step = false;
                try
                {
                    if (NpaSaidNo(((NpcParty.PartyStartingSoon)(object)this).Parent))
                    {
                        step = ShortcutOn("partydeclined");
                        PatchCounters()[step ? kNpaDeclined + 1 : kNpaDeclined]++;
                    }
                }
                catch (Exception) { PatchCounters()[kNpaDeclined + 2]++; }
                // EA's own next step, which the call would have led to: the party starts and can be visited. It shows no notice after a "No".
                if (step) ((NpaVoidFn)Bind(typeof(NpaVoidFn), this, sNpaSoonM))();
                else CallOrig();
            }
            public void CallOrig() { }
        }

        public class NpaMissedHook
        {
            public void MissedHook()
            {
                try
                {
                    if (NpaSaidNo((NpcParty)(object)this))
                    {
                        bool on = ShortcutOn("partydeclined");
                        PatchCounters()[on ? kNpaDeclined + 1 : kNpaDeclined]++;
                        if (on) return;
                    }
                }
                catch (Exception) { PatchCounters()[kNpaDeclined + 2]++; }
                MissedOrig();
            }
            public void MissedOrig() { }
        }

        // ---- partyhosthome -----------------------------------------------------------------------------------------------

        static bool NpaAway(NpcParty p)
        {
            Sim h = p.Host;
            return h != null && !h.HasBeenDestroyed && !h.IsSelectable && h.InteractionQueue != null && p.Lot != null && p.Lot == h.LotHome && h.LotCurrent != p.Lot && !h.SimDescription.IsDead;
        }

        static bool NpaComing(NpcParty p)
        {
            foreach (InteractionInstance i in p.Host.InteractionQueue.InteractionList) if (i != null && i.Target == p.Lot) return true;
            return false;
        }

        // The order EA's HouseParty gives an NPC host and its guests: leave work, go to the party's lot. As often as EA lets a guest try.
        static bool NpaCallHome(NpcParty p)
        {
            Sim h = p.Host;
            if (NpaComing(p)) return true;
            Dictionary<Sim, int> tries = (Dictionary<Sim, int>)sNpaTries.GetValue(p);
            int n;
            if (tries == null || h.SimDescription.HasActiveRole) return false;
            tries.TryGetValue(h, out n);
            if (n >= (int)sNpaMost.GetValue(null)) return false;
            tries[h] = n + 1;
            h.InteractionQueue.CancelAllInteractionsByType(WorkInRabbitHole.Singleton);
            p.ForceSituationSpecificInteraction(p.Lot, h, GoToLot.Singleton, null, null, null);
            bool there = NpaComing(p);
            PatchCounters()[there ? kNpaHost + 1 : kNpaHost + 2]++;
            return there;
        }

        public class NpaSoonHook
        {
            public void SoonHook()
            {
                NpcParty p = null;
                try { p = ((NpcParty.PartyStartingSoon)(object)this).Parent; }
                catch (Exception) { PatchCounters()[kNpaHost + 2]++; }
                SoonOrig();
                try
                {
                    if (p == null || p.SituationExited || !NpaAway(p)) return;
                    if (ShortcutOn("partyhosthome")) NpaCallHome(p);
                    else PatchCounters()[kNpaHost]++;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kNpaHost + 2]++; }
            }
            public void SoonOrig() { }
        }

        public class NpaLeftHook
        {
            public bool LeftHook()
            {
                bool coming = false;
                try
                {
                    NpcParty p = (NpcParty)(object)this;
                    if (!p.IsPartyEndTimeReached() && NpaAway(p))
                    {
                        if (ShortcutOn("partyhosthome")) coming = NpaCallHome(p);
                        else PatchCounters()[kNpaHost]++;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kNpaHost + 2]++; }
                bool left = LeftOrig();
                if (!left || !coming) return left;
                PatchCounters()[kNpaKept]++;  // nobody of the house is there yet, but the host is on his way: the guests stay
                return false;
            }
            public bool LeftOrig() { return false; }
        }

        // ---- partyplace --------------------------------------------------------------------------------------------------

        // Is this neighbour with a played Sim, somewhere else than at the party? A visitor in the played home while somebody is in, a talk, or a shared outing.
        static bool NpaWithPlayer(Sim s, Lot party)
        {
            if (s == null || s.HasBeenDestroyed || s.IsSelectable || s.LotCurrent == null || s.LotCurrent == party) return false;
            Household house = Household.ActiveHousehold;
            if (house == null) return false;
            bool visits = house.LotHome != null && s.LotCurrent == house.LotHome && VisitSituation.FindVisitSituationInvolvingGuest(s) != null;
            foreach (Sim m in house.Sims)
            {
                if (m == null || m.HasBeenDestroyed || !m.IsSelectable || m.LotCurrent == party) continue;
                if (visits && m.LotCurrent == house.LotHome) return true;
                Conversation c = m.Conversation;
                if (c != null && c.Members.Contains(s)) return true;
                GroupingSituation g = m.GetSituationOfType<GroupingSituation>();
                if (g != null) foreach (Sim x in g.Participants) if (x == s) return true;
            }
            return false;
        }

        public class NpaGuestHook
        {
            public static bool GuestHook(SimDescription guest, SimDescription host)
            {
                bool ok = GuestOrig(guest, host);
                try
                {
                    // EA also asks this while it still picks guests: then there is no party yet, and nobody is moved
                    NpcParty p = ok ? NpcParty.GetScheduledNpcParty() : null;
                    if (p != null && p.Host != null && p.Host.SimDescription == host && NpaWithPlayer(guest.CreatedSim, p.Lot))
                    {
                        bool on = ShortcutOn("partyplace");
                        PatchCounters()[on ? kNpaPlace + 1 : kNpaPlace]++;
                        if (on) return false;
                    }
                }
                catch (Exception) { PatchCounters()[kNpaPlace + 2]++; }
                return ok;
            }
            public static bool GuestOrig(SimDescription guest, SimDescription host) { return false; }
        }

        public class NpaPutHook
        {
            // The host is put at home when the party is planned, hours before it. With partyhosthome he goes there himself in time.
            public void PutHook()
            {
                try
                {
                    NpcParty p = ((NpcParty.DisplayInvitation)(object)this).Parent;
                    if (p != null && p.Host != null && NpaWithPlayer(p.Host, p.Host.LotHome))
                    {
                        bool on = ShortcutOn("partyplace") && ShortcutOn("partyhosthome");
                        PatchCounters()[on ? kNpaPlace + 1 : kNpaPlace]++;
                        if (on) { sNpaPut.SetValue(this, null); return; }
                    }
                }
                catch (Exception) { PatchCounters()[kNpaPlace + 2]++; }
                PutOrig();
            }
            public void PutOrig() { }
        }

        // ---- partytiredguest ---------------------------------------------------------------------------------------------

        // Pure. Does this guest stay? Only a played one, and only when EA's reason is Tired, Exhausted or a very bad mood: at the children's hour
        // a child and the parent who came along go home as before.
        internal static bool NpaStays(bool played, bool childrensHour, bool child, bool parentOfChild)
        {
            return played && !(childrensHour && (child || parentOfChild));
        }

        static bool NpaParentHere(NpcParty p, Sim s)
        {
            foreach (Sim g in p.Guests)
                if (g != null && g.SimDescription != null && g.SimDescription.ChildOrBelow && g.Genealogy != null)
                    foreach (Genealogy parent in g.Genealogy.Parents) if (parent != null && parent.SimDescription == s.SimDescription) return true;
            return false;
        }

        // EA's list of guests to send home now. When the party's time is over EA leaves a played guest out by itself, unless he is on this list already:
        // then he gets EA's "party is over" and is no guest any more. EA's SlumberParty leaves out played guests in the same way.
        public class NpaTiredHook
        {
            public void TiredHook(Sim sim, List<Sim> simsToGoHome)
            {
                try
                {
                    if (sim != null && sim.IsSelectable && !simsToGoHome.Contains(sim))
                    {
                        NpcParty p = (NpcParty)(object)this;
                        if (NpaStays(true, SimClock.Hours24 >= p.GetParams().HourAtWhichChildrenGoHome, sim.SimDescription.ChildOrBelow, NpaParentHere(p, sim)))
                        {
                            bool on = ShortcutOn("partytiredguest");
                            PatchCounters()[on ? kNpaTired + 1 : kNpaTired]++;
                            if (on) return;
                        }
                    }
                }
                catch (Exception) { PatchCounters()[kNpaTired + 2]++; }
                TiredOrig(sim, simsToGoHome);
            }
            public void TiredOrig(Sim sim, List<Sim> simsToGoHome) { }
        }

        // Would EA now ask this played guest out only because it is late (from midnight), while the party his household was invited to runs?
        static bool NpaLateGuest(VisitSituation v)
        {
            Sim g = v.Guest;
            if (g == null || !g.IsSelectable || v.AllowedToStayOver || !VisitSituation.IsTooLateToVisit() || (v.Child != null && v.Child.GetType().Name == "TimeForGuestToLeave")) return false;
            NpcParty p = NpcParty.TryGetNpcPartyOnLot(v.Lot);
            if (p == null || p.IsPartyEndTimeReached() || SimClock.CurrentTime().Ticks < p.StartTime.Ticks) return false;
            foreach (SimDescription d in p.InvitedGuests()) if (d != null && d.Household == g.Household) return true;  // not who came without an invitation
            return false;
        }

        // EA asks every half hour. For such a guest "it is late" is all that is left to do in this step; after the party he is asked as before.
        public class NpaLateHook
        {
            public void LateHook()
            {
                try
                {
                    if (NpaLateGuest((VisitSituation)(object)this))
                    {
                        bool on = ShortcutOn("partytiredguest");
                        PatchCounters()[on ? kNpaTired + 1 : kNpaTired]++;
                        if (on) return;
                    }
                }
                catch (Exception) { PatchCounters()[kNpaTired + 2]++; }
                LateOrig();
            }
            public void LateOrig() { }
        }
    }
}
