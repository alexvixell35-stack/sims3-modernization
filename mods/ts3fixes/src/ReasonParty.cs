using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Fixes
{
    // docs/12572, EA intent, on by default. [read in decompiled code]
    // reasonparty: EA's town notifications ask for a party when townspeople move house, have a baby, marry or are promoted, each with its own
    //   invitation text in the game files; the function that should give the party (Notifications.ThrowParty) is empty. EA's daily roll for a
    //   townsperson's party (NpcParty.ScheduleTodaysParty) picks any host. Now the newest reason of somebody the family knows gives that party
    //   its host, its dress code and its text. The number of parties stays EA's. A reason is kept three days, in memory only: nothing new in
    //   a save. One occasion gives one party: a party that family gives in the meantime, or its invitation by phone (friendparty, if
    //   installed), uses the reason up; so does a divorce, a lost job or a demotion. The other way round, a town party of that family also takes
    //   its occasions off friendparty's waiting list. [120612-120614]
    // Counters: would (off) / fixed (on) / errors.
    public static partial class Fixes
    {
        const int kRpySlot = 120612;
        const float kRpyDays = 3f;  // our number: the weekend rolls (85 %) are never further away than that for most of the week

        class RpyReason { public SimDescription Host, About; public string Text; public OutfitCategories Wear; public DateAndTime Since; public int Rank; public Occupation Job; public int Level; public long Asked; }

        const string kRpyCallMark = "Ts3Fixes.FriendParty";  // the date friendparty leaves with the two Sims of its call; nobody else writes that name

        static RpyReason sRpyNext;   // waits for EA's roll
        static RpyReason sRpyAsk;    // while EA picks the host
        static RpyReason sRpyParty;  // of the party below
        static NpcParty sRpyFor;
        static FieldInfo sRpyPending, sRpyKnown, sRpyMemory;
        static FieldInfo sRpyCalls;  // friendparty's list of occasions that wait for their phone call; null = not installed

        static void ApplyReasonParty()
        {
            sRpyPending = typeof(NpcParty).GetField("sPendingRequestHighestCelebrityLevelForForcedNpcParty", kStaticAll);
            sRpyKnown = typeof(NpcParty).GetField("kLTRMinToBeConsideredKnownNpcHost", kStaticAll);
            sRpyMemory = typeof(Relationship).GetField("mSocialActionMemory", BindingFlags.Instance | BindingFlags.NonPublic);
            sRpyCalls = typeof(Fixes).GetField("sFpyWaiting", kStaticAll);
            Type town = typeof(NpcParty).Assembly.GetType("Sims3.Gameplay.StoryProgression.Notifications");
            Type card = typeof(NpcParty).GetNestedType("NpcPartyInvitationDialog", BindingFlags.Public | BindingFlags.NonPublic);
            if (sRpyPending == null || sRpyKnown == null || town == null || card == null) { AppliedLog().Add("reasonparty: Notifications or NpcParty members were not found, off"); return; }
            Patch(typeof(NpcParty), "StartNpcParty", typeof(RpyPartyHook), "StartHook", "StartOrig");
            Patch(typeof(NpcParty), "GetCandidateHosts", typeof(RpyPartyHook), "HostsHook", "HostsOrig");
            Patch(typeof(NpcParty.DisplayInvitation), "Init", new Type[] { typeof(NpcParty) }, typeof(RpyBegunHook), "InitHook", "InitOrig");
            Patch(card, "LocalizeGenderString", typeof(RpyPartyHook), "TextHook", "TextOrig");
            Patch(town, "OnFamilyMovedInToNewHouse", typeof(RpyTownHook), "HouseHook", "HouseOrig");
            Patch(town, "OnNewBaby", typeof(RpyTownHook), "BabyHook", "BabyOrig");
            Patch(town, "OnMarriage", typeof(RpyTownHook), "WedHook", "WedOrig");
            Patch(town, "OnEventCareerPromotion", typeof(RpyTownHook), "JobHook", "JobOrig");
        }

        // Can this Sim give a party the family is asked to? EA tests the rest when it picks the host.
        static bool RpyHost(SimDescription d)
        {
            if (d == null || d.CreatedSim == null || d.Household == null || d.Household.IsActive || d.Household.IsSpecialHousehold || d.LotHome == null || !d.IsHuman || !d.YoungAdultOrAbove) return false;
            Household mine = Household.ActiveHousehold;
            if (mine == null) return false;
            foreach (SimDescription s in mine.SimDescriptions)
            {
                if (!NpcParty.SelectableGuestTest(s)) continue;
                Relationship r = Relationship.Get(s, d, false);
                if (r != null && r.CurrentLTRLiking >= (float)sRpyKnown.GetValue(null)) return true;
            }
            return false;
        }

        // rank: a wedding (4) is not pushed aside by a promotion (1)
        static void RpyNote(int rank, string text, SimDescription host, SimDescription about, OutfitCategories wear)
        {
            if (GameUtils.IsOnVacation() || !RpyHost(host)) return;
            if (RpyFresh(sRpyNext) && sRpyNext.Rank > rank) return;
            sRpyNext = new RpyReason();
            sRpyNext.Host = host;
            sRpyNext.About = about;
            sRpyNext.Text = "Gameplay/Notifications/" + text + ":PartyInvitation";
            sRpyNext.Wear = wear;
            sRpyNext.Since = SimClock.CurrentTime();
            sRpyNext.Rank = rank;
            sRpyNext.Job = about.Occupation;
            sRpyNext.Level = sRpyNext.Job == null ? 0 : sRpyNext.Job.Level;
            sRpyNext.Asked = RpyAsked(sRpyNext);
        }

        // Is this the family of the occasion? After a wedding the partner's as well, while the two live apart.
        static bool RpyTheirs(RpyReason r, Household h)
        {
            if (h == null) return false;
            return r.Host.Household == h || r.Rank == 4 && r.About.Partner != null && r.About.Partner.Household == h;
        }

        // The latest date friendparty left between that family and the played one; 0 = no call (or friendparty is not installed).
        static long RpyAsked(RpyReason r)
        {
            long last = 0;
            Household mine = Household.ActiveHousehold;
            if (mine == null || sRpyMemory == null) return 0;
            foreach (SimDescription g in mine.SimDescriptions)
                foreach (Relationship k in Relationship.GetRelationships(g))
                {
                    PairedListDictionary<string, List<DateAndTime>> m = sRpyMemory.GetValue(k) as PairedListDictionary<string, List<DateAndTime>>;
                    List<DateAndTime> until;
                    if (m == null || !m.TryGetValue(kRpyCallMark, out until) || until == null || until.Count == 0 || until[0].Ticks <= last) continue;
                    SimDescription other = k.GetOtherSimDescription(g);
                    if (other != null && RpyTheirs(r, other.Household)) last = until[0].Ticks;
                }
            return last;
        }

        // Does the occasion still hold, and has that family not asked us already?
        static bool RpyStill(RpyReason r)
        {
            if (r.Rank == 4 && !r.About.IsMarried) return false;
            if (r.Rank == 1 && (r.Job == null || r.About.Occupation != r.Job || r.Job.Level < r.Level)) return false;
            return RpyAsked(r) <= r.Asked;
        }

        // A town party is planned, by EA's roll or by anybody else: its family has given the party of its occasion.
        static void RpyBegun(NpcParty party)
        {
            try
            {
                if (party == null || party.Host == null || party.Host.Household == null) return;
                if (sRpyNext != null && RpyTheirs(sRpyNext, party.Host.Household)) sRpyNext = null;
                if (ShortcutOn("reasonparty")) RpyNoCall(party.Host.Household);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kRpySlot + 2]++; }
        }

        // Nor does that family call about it later: its occasions leave friendparty's list (in memory only, kind 0 = a wedding).
        static void RpyNoCall(Household h)
        {
            System.Collections.IList wait = sRpyCalls == null ? null : sRpyCalls.GetValue(null) as System.Collections.IList;
            if (wait == null) return;
            for (int i = wait.Count - 1; i >= 0; i--)
            {
                Type t = wait[i].GetType();
                SimDescription who = t.GetField("Who").GetValue(wait[i]) as SimDescription;  // null for a new house
                bool theirs = t.GetField("House").GetValue(wait[i]) == h || who != null && who.Household == h
                    || who != null && (int)t.GetField("Kind").GetValue(wait[i]) == 0 && who.Partner != null && who.Partner.Household == h;
                if (theirs) wait.RemoveAt(i);
            }
        }

        static bool RpyFresh(RpyReason r)
        {
            if (r == null) return false;
            float days = SimClock.ElapsedTime(TimeUnit.Days, r.Since);
            return days >= 0f && days <= kRpyDays && RpyHost(r.Host) && RpyStill(r);
        }

        static void RpyEvent(int rank, Event e)
        {
            try
            {
                if (rank == 2)
                {
                    HouseholdUpdateEvent moved = e as HouseholdUpdateEvent;
                    if (moved == null || moved.Household == null) return;
                    foreach (SimDescription s in moved.Household.SimDescriptions) if (RpyHost(s)) { RpyNote(2, "HouseholdMovedToHouse", s, s, OutfitCategories.Everyday); return; }
                    return;
                }
                SimDescriptionEvent of = e as SimDescriptionEvent;
                SimDescription d = of == null ? null : of.SimDescription;
                if (d == null) return;
                if (rank == 1) RpyNote(1, "Promotion", d, d, OutfitCategories.Everyday);
                else if (rank == 4) RpyNote(4, "Marriage", d, d, OutfitCategories.Formalwear);
                else if (d.Genealogy != null && d.IsHuman)
                    foreach (Genealogy p in d.Genealogy.Parents)
                        if (p != null && p.SimDescription != null && p.SimDescription.Household == d.Household && RpyHost(p.SimDescription)) { RpyNote(3, "NewBaby", p.SimDescription, d, OutfitCategories.Everyday); return; }
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kRpySlot + 2]++; }
        }

        class RpyTownHook
        {
            public ListenerAction HouseHook(Event e) { RpyEvent(2, e); return HouseOrig(e); }
            public ListenerAction HouseOrig(Event e) { return ListenerAction.Keep; } // Notifications.OnFamilyMovedInToNewHouse
            public ListenerAction BabyHook(Event e) { RpyEvent(3, e); return BabyOrig(e); }
            public ListenerAction BabyOrig(Event e) { return ListenerAction.Keep; } // Notifications.OnNewBaby
            public ListenerAction WedHook(Event e) { RpyEvent(4, e); return WedOrig(e); }
            public ListenerAction WedOrig(Event e) { return ListenerAction.Keep; } // Notifications.OnMarriage
            public ListenerAction JobHook(Event e) { RpyEvent(1, e); return JobOrig(e); }
            public ListenerAction JobOrig(Event e) { return ListenerAction.Keep; } // Notifications.OnEventCareerPromotion
        }

        class RpyBegunHook
        {
            public void InitHook(NpcParty parent) { InitOrig(parent); RpyBegun(parent); }
            public void InitOrig(NpcParty parent) { } // NpcParty.DisplayInvitation.Init: once per party, from its constructor
        }

        class RpyPartyHook
        {
            public static bool StartHook(DateAndTime partyStartTime, OutfitCategories clothingStyle, Party.PartyType npcPartyType)
            {
                RpyReason r = sRpyNext;
                if (r == null || npcPartyType != Party.PartyType.NpcParty || NpcParty.GetScheduledNpcParty() != null || (uint)sRpyPending.GetValue(null) != 0u) return StartOrig(partyStartTime, clothingStyle, npcPartyType);
                if (!RpyFresh(r)) { sRpyNext = null; return StartOrig(partyStartTime, clothingStyle, npcPartyType); }
                if (!ShortcutOn("reasonparty"))
                {
                    PatchCounters()[kRpySlot]++;
                    sRpyNext = null;
                    return StartOrig(partyStartTime, clothingStyle, npcPartyType);
                }
                bool ok;
                sRpyAsk = r;
                try { ok = StartOrig(partyStartTime, r.Wear, npcPartyType); }
                finally { sRpyAsk = null; }
                if (!ok) return StartOrig(partyStartTime, clothingStyle, npcPartyType);  // too few guests for this host: EA's own pick, the reason waits
                sRpyNext = null;
                sRpyParty = r;
                sRpyFor = NpcParty.GetScheduledNpcParty();
                PatchCounters()[kRpySlot + 1]++;
                return true;
            }
            public static bool StartOrig(DateAndTime partyStartTime, OutfitCategories clothingStyle, Party.PartyType npcPartyType) { return false; } // NpcParty.StartNpcParty

            public static List<SimDescription> HostsHook(Party.PartyType npcPartyType)
            {
                if (sRpyAsk == null) return HostsOrig(npcPartyType);
                List<SimDescription> one = new List<SimDescription>();
                one.Add(sRpyAsk.Host);
                return one;
            }
            public static List<SimDescription> HostsOrig(Party.PartyType npcPartyType) { return null; } // NpcParty.GetCandidateHosts

            // The invitation card asks for its text with the host and the invited Sim; EA's reason texts want the invited Sim, the Sim it is about, the time.
            public static string TextHook(string name, object[] parameters)
            {
                if (name == "FlavorText" && sRpyParty != null && sRpyFor != null && NpcParty.GetScheduledNpcParty() == sRpyFor && parameters != null && parameters.Length == 2)
                {
                    Sim guest = parameters[1] as Sim;
                    if (guest != null && parameters[0] == sRpyFor.Host)
                        return Localization.LocalizeString(new bool[] { guest.IsFemale, sRpyParty.About.IsFemale }, sRpyParty.Text, guest.SimDescription, sRpyParty.About, sRpyFor.StartTime);
                }
                return TextOrig(name, parameters);
            }
            public static string TextOrig(string name, object[] parameters) { return null; } // NpcPartyInvitationDialog.LocalizeGenderString
        }
    }
}
