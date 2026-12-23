using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Controllers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.StoryProgression;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Fixes
{
    // docs/12382. friendparty [118991 would / 118992 parties begun / 118993 errors, 118994 calls, 118995 refused, 118996 guests sent home, 118997 guests that
    // would have been], ON. A friend of a played Sim who marries, has a baby, is promoted or moves house invites him to a party. EA's four triggers and the
    // texts are shipped, Notifications.ThrowParty is an empty method. [verified, decompiled and IL]
    //
    // The call is EA's own InvitationPhoneCall (HouseParty), the party EA's own NpcParty: nothing of ours is needed to load the save. Occasions live in memory.
    // Only after a yes is there a party. It takes EA's one place for an NPC party (sNpcParty), so it never runs beside the daily one. The end of the pause is kept as one
    // date in EA's own list of the pair's last socials (Relationship.mSocialActionMemory) under a name EA never asks for; EA drops it itself once it is over.
    public static partial class Fixes
    {
        const int kFpy = 118991;
        // Our own numbers, not EA's: days between two calls, days an occasion is kept, hours from the call to the party at least, minutes between two looks.
        const float kFpyPauseDays = 7f, kFpyKeepDays = 3f, kFpyNotice = 1.5f, kFpyLook = 30f, kFpyRing = 30f;  // the ring time is EA's in HouseParty
        const BindingFlags kFpyAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
        const string kFpyRoot = "Gameplay/Notifications/";
        const string kFpyMemory = "Ts3Fixes.FriendParty";
        static readonly string[] sFpyKeys = { "Marriage", "NewBaby", "HouseholdMovedToHouse", "Promotion" };  // also the order when several wait

        class FpyOccasion { public int Kind; public SimDescription Who; public Household House; public DateAndTime At; public Sims3.Gameplay.Careers.Occupation Job; public int Level; }

        delegate void FpyHosts(List<SimDescription> hosts, Party.PartyType type);
        delegate bool FpyGuestTest(SimDescription guest, SimDescription host);
        delegate List<SimDescription> FpyGuests(SimDescription host);
        delegate List<SimDescription> FpyChoose(List<SimDescription> all, bool celebrity, SimDescription host);

        static readonly Type sFpyCallType = typeof(HouseParty.DeliverInvitations).GetNestedType("InvitationPhoneCall", kFpyAll);
        static readonly ConstructorInfo sFpyCallNew = sFpyCallType == null ? null : sFpyCallType.GetConstructor(kFpyAll, null, new Type[] { typeof(Sim), typeof(Sim), typeof(DateAndTime), typeof(HouseParty.PartyInvitationKeys) }, null);
        static readonly FieldInfo sFpyCallWho = sFpyCallType == null ? null : sFpyCallType.GetField("mHostDescriptionId", kFpyAll), sFpyCallStart = sFpyCallType == null ? null : sFpyCallType.GetField("mStartTime", kFpyAll),
            sFpyCallKeys = sFpyCallType == null ? null : sFpyCallType.GetField("mInvitationKeys", kFpyAll);
        static readonly ConstructorInfo sFpyPartyNew = typeof(NpcParty).GetConstructor(kFpyAll, null, new Type[] { typeof(Lot), typeof(Sim), typeof(List<SimDescription>), typeof(OutfitCategories), typeof(DateAndTime), typeof(Party.PartyType) }, null);
        static readonly FieldInfo sFpyParty = FpyField("sNpcParty"), sFpyForced = FpyField("sPendingRequestHighestCelebrityLevelForForcedNpcParty"), sFpyTimes = FpyField("kPartyTimes"),
            sFpyLength = FpyField("kPartyDurationInHours"), sFpyLead = FpyField("kHoursBeforePartyToDisplayInvitation"), sFpyCount = FpyField("kNumNpcGuests");
        static readonly MethodInfo sFpyHostsM = typeof(NpcParty).GetMethod("RemoveInvalidHosts", kFpyAll), sFpyGuestsM = typeof(NpcParty).GetMethod("GetCandidateNpcGuests", kFpyAll), sFpyChooseM = typeof(NpcParty).GetMethod("ChooseNpcGuests", kFpyAll),
            sFpyGuestTestM = typeof(NpcParty).GetMethod("NpcGuestTest", kFpyAll, null, new Type[] { typeof(SimDescription), typeof(SimDescription) }, null);

        static readonly Type sFpyNews = typeof(NpcParty).Assembly.GetType("Sims3.Gameplay.StoryProgression.Notifications");  // internal
        static readonly List<FpyOccasion> sFpyWaiting = new List<FpyOccasion>();
        static readonly FieldInfo sFpyMemory = typeof(Relationship).GetField("mSocialActionMemory", kFpyAll);
        static ulong sFpyHoldFor; static DateAndTime sFpyHoldTo;  // the pause of this session: EA empties a pair's list when one of the two is reset
        static PhoneCall sFpyCall;
        static AlarmHandle sFpyAlarm = AlarmHandle.kInvalidHandle;
        static AlarmManager sFpyAlarmOwner;
        static int sFpyTest;  // forced repro only: 1 yes, 2 no instead of EA's window; also no wait for the hour and no ringing phone

        static FieldInfo FpyField(string n) { return typeof(NpcParty).GetField(n, kFpyAll); }
        static bool FpyReady()
        {
            return sFpyNews != null && sFpyMemory != null && sFpyCallNew != null && sFpyCallWho != null && sFpyCallStart != null && sFpyCallKeys != null && sFpyPartyNew != null && sFpyParty != null && sFpyForced != null && sFpyTimes != null && sFpyLength != null
                && sFpyLead != null && sFpyCount != null && sFpyHostsM != null && sFpyGuestsM != null && sFpyChooseM != null && sFpyGuestTestM != null;
        }

        static void ApplyFriendParty()
        {
            if (!FpyReady()) { AppliedLog().Add("friendparty: not found: a member of NpcParty or HouseParty"); return; }
            Type[] e = { typeof(Event) };
            Patch(sFpyNews, "OnMarriage", e, typeof(FpyMarriageHook), "TellHook", "TellOrig");
            Patch(sFpyNews, "OnNewBaby", e, typeof(FpyBabyHook), "TellHook", "TellOrig");
            Patch(sFpyNews, "OnFamilyMovedInToNewHouse", e, typeof(FpyHouseHook), "TellHook", "TellOrig");
            Patch(sFpyNews, "OnEventCareerPromotion", e, typeof(FpyPromotionHook), "TellHook", "TellOrig");
            Patch(sFpyCallType, "GetQueryResponse", new Type[] { typeof(Sim) }, typeof(FpyCallHook), "AskHook", "AskOrig");
            Patch(typeof(HostedSituation), "OnParticipantRemoved", new Type[] { typeof(Sim) }, typeof(FpyGoneHook), "GoneHook", "GoneOrig");
            Patch(typeof(NpcParty), "Pulse", Type.EmptyTypes, typeof(FpyPulseHook), "PulseHook", "PulseOrig");
            World.OnWorldQuitEventHandler -= FpyWorldQuit;
            World.OnWorldQuitEventHandler += FpyWorldQuit;
        }

        static void FpyError(Exception e) { if (PatchCounters()[kFpy + 2]++ < 5) DiagLine("friendparty: error " + e.GetType().Name + ": " + e.Message); }
        static void FpyWorldQuit(object sender, EventArgs e) { sFpyWaiting.Clear(); sFpyCall = null; sFpyHoldFor = 0; sFpyAlarm = AlarmHandle.kInvalidHandle; sFpyAlarmOwner = null; sFpyTest = 0; }

        // ---- who

        static bool FpyFriends(SimDescription a, SimDescription b)
        {
            Relationship r = Relationship.Get(a, b, false);
            if (r == null) return false;
            LTRData d = LTRData.Get(r.CurrentLTR);
            return d != null && (d.IsFriendly || d.IsRomantic);
        }

        // At work or school now, or a shift that touches the hours from the party's beginning to the shortest party's end.
        internal static bool FpyWorks(SimDescription d, DateAndTime from, float hours)
        {
            if (d.CareerManager == null) return false;
            Sims3.Gameplay.Careers.Occupation[] all = { d.CareerManager.Occupation, d.CareerManager.School };
            foreach (Sims3.Gameplay.Careers.Occupation o in all)
            {
                if (o == null) continue;
                if (o.IsAtWork || o.ShouldBeAtWork()) return true;
                for (float h = 0f; h <= hours; h += 0.5f) if (o.IsWorkHour(SimClock.Add(from, TimeUnit.Hours, h))) return true;
            }
            return false;
        }

        static bool FpyGuestFree(SimDescription d, DateAndTime start)
        {
            Sim s = d.CreatedSim;
            return s != null && !s.HasBeenDestroyed && s.IsSelectable && NpcParty.SelectableGuestTest(d) && !s.IsSleeping && !s.SimInRabbitHolePosture && s.Inventory != null && s.Inventory.Find<IPhone>() != null
                && Party.GetPartyForSim(s) == null && !FpyWorks(d, start, ((float[])sFpyLength.GetValue(null))[0]);
        }

        // EA's own host test (alive, no role or service, a home lot, a household of the town that isn't played), and at home, free, no other party.
        static bool FpyHostFree(SimDescription d, DateAndTime start)
        {
            List<SimDescription> one = new List<SimDescription>(); one.Add(d);
            ((FpyHosts)Bind(typeof(FpyHosts), null, sFpyHostsM))(one, Party.PartyType.NpcParty);
            if (one.Count == 0) return false;
            Sim s = d.CreatedSim;
            return !s.HasBeenDestroyed && s.Service == null && s.LotCurrent == d.LotHome && Party.GetPartyForSim(s) == null && !FpyWorks(d, start, ((float[])sFpyLength.GetValue(null))[0]);
        }

        // The Sims who can give the party of an occasion: the couple, the baby's parents in the house, everybody who moved, the promoted one.
        static List<SimDescription> FpyHostsOf(int kind, SimDescription who, Household house)
        {
            List<SimDescription> r = new List<SimDescription>();
            if (kind == 2) { if (house != null) r.AddRange(house.SimDescriptions); return r; }
            if (who == null) return r;
            if (kind != 1) { r.Add(who); if (kind == 0 && who.Partner != null) r.Add(who.Partner); return r; }
            if (who.Genealogy != null && who.Household != null)
                foreach (Genealogy p in who.Genealogy.Parents) if (p.SimDescription != null && p.SimDescription.Household == who.Household) r.Add(p.SimDescription);
            return r;
        }

        static bool FpyAnyParty()
        {
            if (sFpyParty.GetValue(null) != null) return true;
            foreach (Situation s in Situation.sAllSituations) if (s is NpcParty) return true;  // after a load EA's static is empty
            return false;
        }

        static bool FpyAway() { return GameUtils.IsOnVacation() || GameUtils.IsUniversityWorld() || GameUtils.IsFutureWorld() || GameStates.IsTravelling; }

        // ---- the occasion

        static void FpyNote(int kind, SimDescription who, Household house)
        {
            try
            {
                Household played = Household.ActiveHousehold;
                if (played == null || house == null || house.IsActive || FpyAway()) return;
                bool friend = false;
                foreach (SimDescription h in FpyHostsOf(kind, who, house))
                    foreach (SimDescription g in played.SimDescriptions) if (NpcParty.SelectableGuestTest(g) && h.YoungAdultOrAbove && h.IsHuman && FpyFriends(h, g)) friend = true;
                if (!friend) return;
                if (!ShortcutOn("friendparty")) { PatchCounters()[kFpy]++; return; }
                foreach (FpyOccasion x in sFpyWaiting) if (x.Kind == kind && x.House == house) return;
                FpyOccasion o = new FpyOccasion(); o.Kind = kind; o.Who = who; o.House = house; o.At = SimClock.CurrentTime();
                if (kind == 3) { o.Job = who.Occupation; o.Level = o.Job == null ? 0 : o.Job.Level; }
                sFpyWaiting.Add(o);
                FpyStartLooking();
            }
            catch (ResetException) { throw; }
            catch (Exception e) { FpyError(e); }
        }

        static void FpyStartLooking()
        {
            if (AlarmManager.Global == null) return;
            if (sFpyAlarmOwner != AlarmManager.Global) { sFpyAlarm = AlarmHandle.kInvalidHandle; sFpyAlarmOwner = AlarmManager.Global; }
            if (sFpyAlarm == AlarmHandle.kInvalidHandle)
                sFpyAlarm = AlarmManager.Global.AddAlarmRepeating(kFpyLook, TimeUnit.Minutes, delegate { FpyLook(); }, kFpyLook, TimeUnit.Minutes, "Ts3Fixes.FriendParty", AlarmType.NeverPersisted, null);
        }

        // Every half hour while an occasion waits: is now the time to call?
        static void FpyLook()
        {
            try
            {
                for (int i = sFpyWaiting.Count - 1; i >= 0; i--) if (!ShortcutOn("friendparty") || SimClock.ElapsedTime(TimeUnit.Days, sFpyWaiting[i].At) > kFpyKeepDays) sFpyWaiting.RemoveAt(i);
                if (sFpyWaiting.Count == 0)
                {
                    if (sFpyAlarm != AlarmHandle.kInvalidHandle && AlarmManager.Global != null && AlarmManager.Global == sFpyAlarmOwner) AlarmManager.Global.RemoveAlarm(sFpyAlarm);
                    sFpyAlarm = AlarmHandle.kInvalidHandle;
                    return;
                }
                FpyInvite();
            }
            catch (ResetException) { throw; }
            catch (Exception e) { FpyError(e); }
        }

        // EA's hours: the party begins inside EA's span for this weekday, the call comes at most EA's four hours before. Ours: never so late that even the
        // shortest party ends after EA's hour from which nobody is called any more. Below 0: not now.
        internal static float FpyStartHour(int day, float now)
        {
            float[] span = ((float[][])sFpyTimes.GetValue(null))[day];
            float last = Math.Min(span[1], PhoneService.HourItsTooLateToCall - ((float[])sFpyLength.GetValue(null))[0]);
            if (now < span[0] - (float)sFpyLead.GetValue(null) || now < PhoneService.HourItsOkayToCall) return -1f;
            float start = (float)Math.Ceiling(Math.Max(span[0], now + kFpyNotice) * 2f) / 2f;
            return start <= last ? start : -1f;
        }

        // The date until which nobody calls this household. Kept with the pair of the last call, so it holds over a load and goes with the save.
        static bool FpyPaused(Household played)
        {
            DateAndTime now = SimClock.CurrentTime(); bool paused = sFpyHoldFor == played.HouseholdId && sFpyHoldFor != 0 && sFpyHoldTo > now;
            foreach (SimDescription g in played.SimDescriptions)
                foreach (Relationship r in Relationship.GetRelationships(g))
                {
                    PairedListDictionary<string, List<DateAndTime>> m = sFpyMemory.GetValue(r) as PairedListDictionary<string, List<DateAndTime>>; List<DateAndTime> until;
                    if (m == null || !m.TryGetValue(kFpyMemory, out until)) continue;
                    if (until != null && until.Count > 0 && until[0] > now) paused = true; else FpySetPause(r, false);
                }
            return paused;
        }

        static void FpySetPause(Relationship r, bool on)
        {
            PairedListDictionary<string, List<DateAndTime>> m = sFpyMemory.GetValue(r) as PairedListDictionary<string, List<DateAndTime>>;
            if (m != null) m.Remove(kFpyMemory);
            if (on)
            {
                if (m == null) { m = new PairedListDictionary<string, List<DateAndTime>>(); sFpyMemory.SetValue(r, m); }
                List<DateAndTime> until = new List<DateAndTime>(); until.Add(SimClock.Add(SimClock.CurrentTime(), TimeUnit.Days, kFpyPauseDays));
                m.Add(kFpyMemory, until);
            }
            else if (m != null && m.Count == 0) sFpyMemory.SetValue(r, null);  // as EA leaves it
        }

        static void FpyEndPause(Household played)
        {
            sFpyHoldFor = 0;
            foreach (SimDescription g in played.SimDescriptions) foreach (Relationship r in Relationship.GetRelationships(g)) FpySetPause(r, false);
        }

        // Is what the text says still so? A divorce, a demotion or a lost job within the three days ends the occasion.
        static bool FpyStillTrue(FpyOccasion o)
        {
            if (o.Kind == 0) return o.Who.IsMarried;
            return o.Kind != 3 || (o.Job != null && o.Who.Occupation == o.Job && o.Job.Level >= o.Level);
        }

        // Returns what was done (for the forced repro).
        static string FpyInvite()
        {
            Household played = Household.ActiveHousehold;
            if (played == null || FpyAway()) return "away";
            if (FpyPaused(played)) return "pause";
            if (sFpyCall != null && (sFpyCall.IsPending || sFpyCall.InProgress)) return "a call is open";
            if (FpyAnyParty() || (uint)sFpyForced.GetValue(null) != 0) return "EA has a party";
            DateAndTime now = SimClock.CurrentTime();
            float at = sFpyTest != 0 ? now.Hour + kFpyNotice : FpyStartHour(SimClock.DayToInt(SimClock.CurrentDayOfWeek), now.Hour);
            if (at < 0f) return "not the hour";
            DateAndTime start = SimClock.Add(now, TimeUnit.Hours, at - now.Hour);
            for (int kind = 0; kind < sFpyKeys.Length; kind++)
                foreach (FpyOccasion o in new List<FpyOccasion>(sFpyWaiting))
                {
                    if (o.Kind != kind) continue;
                    try
                    {
                        if (!FpyStillTrue(o)) { sFpyWaiting.Remove(o); continue; }
                        string s = FpyCall(o, played, now, start);
                        if (s != null) return s;
                    }
                    catch (ResetException) { throw; }
                    catch (Exception e) { sFpyWaiting.Remove(o); FpyError(e); }  // a Sim who is gone; not again every half hour
                }
            return "nobody can";
        }

        static string FpyCall(FpyOccasion o, Household played, DateAndTime now, DateAndTime start)
        {
            foreach (SimDescription h in FpyHostsOf(o.Kind, o.Who, o.House))
                foreach (SimDescription g in played.SimDescriptions)
                {
                    if (!NpcParty.SelectableGuestTest(g) || !FpyFriends(h, g) || !FpyGuestFree(g, start) || !FpyHostFree(h, start)) continue;
                    Sim named = o.Kind == 1 ? o.Who.CreatedSim : h.CreatedSim;  // EA's baby text names the baby
                    if (named == null) continue;
                    string k = kFpyRoot + sFpyKeys[o.Kind] + ":Party";
                    PhoneCall call = (PhoneCall)sFpyCallNew.Invoke(new object[] { named, g.CreatedSim, start, new HouseParty.PartyInvitationKeys(FpyText(o.Kind), k + "Accept", k + "Reject") });
                    sFpyCall = call;
                    if (sFpyTest == 0) { PhoneService.PlaceCall(call, kFpyRing); if (!call.IsPending) { sFpyCall = null; return "no phone rang"; } }
                    sFpyWaiting.Remove(o);
                    FpySetPause(Relationship.Get(g, h, true), true);
                    sFpyHoldFor = played.HouseholdId; sFpyHoldTo = SimClock.Add(now, TimeUnit.Days, kFpyPauseDays);
                    PatchCounters()[kFpy + 3]++;
                    return "called";
                }
            return null;
        }

        // EA's wedding text says "I'm getting married soon", but the event comes after the wedding. EA's general invitation is true then as well.
        static string FpyText(int kind) { return kind == 0 ? "Gameplay/Situations/HouseParty:InvitedToHouseParty" : kFpyRoot + sFpyKeys[kind] + ":PartyInvitation"; }

        // ---- the answer. All the party needs is in EA's call, so a call that rings through a save and a load works too.

        static int FpyKindOf(PhoneCall call)
        {
            HouseParty.PartyInvitationKeys k = sFpyCallKeys.GetValue(call) as HouseParty.PartyInvitationKeys;
            if (k != null && k.AcceptKey != null) for (int i = 0; i < sFpyKeys.Length; i++) if (k.AcceptKey == kFpyRoot + sFpyKeys[i] + ":PartyAccept") return i;
            return -1;
        }

        static SimDescription FpyHostNow(PhoneCall call, int kind, Sim guest)
        {
            SimDescription who = SimDescription.Find((ulong)sFpyCallWho.GetValue(call));
            DateAndTime start = (DateAndTime)sFpyCallStart.GetValue(call);
            if (who == null || guest == null || !ShortcutOn("friendparty") || FpyAway() || FpyAnyParty() || start.Ticks <= SimClock.CurrentTicks) return null;
            foreach (SimDescription h in FpyHostsOf(kind == 2 ? 3 : kind, who, null)) if (FpyFriends(h, guest.SimDescription) && FpyHostFree(h, start)) return h;
            return null;
        }

        static void FpyBegin(PhoneCall call, int kind, SimDescription host, Sim guest)
        {
            List<SimDescription> guests = new List<SimDescription>(); guests.Add(guest.SimDescription);
            List<SimDescription> all = ((FpyGuests)Bind(typeof(FpyGuests), null, sFpyGuestsM))(host) ?? new List<SimDescription>();
            int least = ((int[])sFpyCount.GetValue(null))[0];
            if (all.Count < least)  // EA fills up with other Sims of the town who could give a party
            {
                FpyGuestTest test = (FpyGuestTest)Bind(typeof(FpyGuestTest), null, sFpyGuestTestM);
                List<SimDescription> town = NpcParty.GetCandidateHosts(Party.PartyType.NpcParty);
                RandomUtil.RandomizeListOfObjects(town);
                foreach (SimDescription d in town) { if (all.Count >= least) break; if (d != host && !all.Contains(d) && test(d, host)) all.Add(d); }
            }
            RandomUtil.RandomizeListOfObjects(all);
            if (all.Count > 0) guests.AddRange(((FpyChoose)Bind(typeof(FpyChoose), null, sFpyChooseM))(all, false, host));
            OutfitCategories dress = OutfitCategories.Everyday;  // EA's clothes per occasion; NpcParty knows no sports clothes and takes everyday ones
            if (kind == 0) dress = OutfitCategories.Formalwear;
            else if (kind == 3 && host.CareerManager != null && host.CareerManager.Occupation != null)
            {
                Sims3.Gameplay.Careers.Occupation o = host.CareerManager.Occupation;
                if (o.IsFinalLevel && o.Level > 5 && !(o is Sims3.Gameplay.Careers.ProSports)) dress = OutfitCategories.Formalwear;
            }
            Sim giver = host.CreatedSim;
            try
            {
                NpcParty p = (NpcParty)sFpyPartyNew.Invoke(new object[] { host.LotHome, giver, guests, dress, (DateAndTime)sFpyCallStart.GetValue(call), Party.PartyType.NpcParty });
                sFpyParty.SetValue(null, p);
                p.SetState(new NpcParty.PartyStartingSoon(p));  // past EA's own invitation: he has said yes
            }
            catch
            {
                FpyDropHalf(giver);
                sFpyParty.SetValue(null, null);
                throw;
            }
            PatchCounters()[kFpy + 1]++;
        }

        // No half party that blocks EA's. Its own method: "throw;" after a foreach in the same catch raises ExecutionEngineException in the game.
        static void FpyDropHalf(Sim giver)
        {
            foreach (Situation s in new List<Situation>(Situation.sAllSituations)) { NpcParty half = s as NpcParty; if (half != null && half.Host == giver) half.Exit(); }
        }

        public class FpyCallHook
        {
            public PhoneCall.QueryResponse AskHook(Sim sim)
            {
                PhoneCall call = (PhoneCall)(object)this; int kind = -1; SimDescription host = null;
                try
                {
                    kind = FpyKindOf(call);
                    if (kind >= 0) { host = FpyHostNow(call, kind, sim); if (host == null) return PhoneCall.QueryResponse.JustHangUp; }
                }
                catch (ResetException) { throw; }
                catch (Exception e) { FpyError(e); return PhoneCall.QueryResponse.JustHangUp; }
                PhoneCall.QueryResponse r = sFpyTest == 1 ? PhoneCall.QueryResponse.RespondPositively : sFpyTest == 2 ? PhoneCall.QueryResponse.RespondNegatively : AskOrig(sim);
                if (kind < 0) return r;
                try
                {
                    if (r == PhoneCall.QueryResponse.RespondNegatively) PatchCounters()[kFpy + 4]++;
                    else if (r == PhoneCall.QueryResponse.RespondPositively) FpyBegin(call, kind, host, sim);
                }
                catch (ResetException) { throw; }
                catch (Exception e) { FpyError(e); }
                return r;
            }
            public PhoneCall.QueryResponse AskOrig(Sim sim) { return PhoneCall.QueryResponse.JustHangUp; }
        }

        // ---- the end. EA sends the guests home when the time is up and when all hosts have left. When the host is removed (dead, moved, taken out of the
        // world) EA ends the party on the spot and the guests keep standing in his house.

        static List<Sim> FpyLeftBehind(HostedSituation h, Sim gone)
        {
            NpcParty p = h as NpcParty;
            if (p == null || p.Host != gone || GameStates.IsTravelling || GameStates.IsGameShuttingDown) return null;
            List<Sim> r = new List<Sim>();
            foreach (Sim g in p.Guests) if (g != null && !g.HasBeenDestroyed && !g.IsSelectable && g.LotCurrent == p.Lot && g.LotHome != p.Lot && !VisitSituation.IsGuestAllowedToStayOver(g)) r.Add(g);
            return r;
        }

        static void FpySendHome(List<Sim> left)
        {
            if (left == null) return;
            foreach (Sim g in left)
                try
                {
                    if (g.HasBeenDestroyed || g.InteractionQueue == null) continue;
                    bool going = false;  // EA has sent him already
                    foreach (Sims3.Gameplay.Interactions.InteractionInstance i in g.InteractionQueue.InteractionList) if (i is GoHome || i is Sim.GoToVirtualHome) going = true;
                    if (going) continue;
                    if (!ShortcutOn("friendparty")) { PatchCounters()[kFpy + 6]++; continue; }
                    if (Sim.MakeSimGoHome(g, false)) PatchCounters()[kFpy + 5]++;
                }
                catch (ResetException) { throw; }
                catch (Exception e) { FpyError(e); }
        }

        public class FpyGoneHook
        {
            public void GoneHook(Sim participant)
            {
                List<Sim> left = null;
                try { left = FpyLeftBehind((HostedSituation)(object)this, participant); }
                catch (ResetException) { throw; }
                catch (Exception e) { FpyError(e); }
                try { GoneOrig(participant); }
                finally { FpySendHome(left); }  // also when EA's clean-up trips over the host who is gone
            }
            public void GoneOrig(Sim participant) { }
        }

        // EA's step every few minutes: an error in it ends the party on the spot, and the guests keep standing there too.
        public class FpyPulseHook
        {
            public void PulseHook()
            {
                List<Sim> left = null; NpcParty p = (NpcParty)(object)this;
                try { left = FpyLeftBehind(p, p.Host); }
                catch (ResetException) { throw; }
                catch (Exception e) { FpyError(e); }
                try { PulseOrig(); }
                finally { if (left != null && left.Count > 0 && !Situation.sAllSituations.Contains(p)) FpySendHome(left); }
            }
            public void PulseOrig() { }
        }

        public class FpyMarriageHook
        {
            public ListenerAction TellHook(Event e)
            {
                ListenerAction r = TellOrig(e); SimDescriptionEvent d = e as SimDescriptionEvent;
                if (d != null && d.SimDescription != null && d.SimDescription.Partner != null && d.SimDescription.SimDescriptionId < d.SimDescription.Partner.SimDescriptionId) FpyNote(0, d.SimDescription, d.SimDescription.Household);
                return r;
            }
            public ListenerAction TellOrig(Event e) { return ListenerAction.Keep; }
        }

        public class FpyBabyHook
        {
            public ListenerAction TellHook(Event e)
            {
                ListenerAction r = TellOrig(e); SimDescriptionEvent d = e as SimDescriptionEvent;
                if (d != null && d.SimDescription != null && d.SimDescription.IsHuman) FpyNote(1, d.SimDescription, d.SimDescription.Household);
                return r;
            }
            public ListenerAction TellOrig(Event e) { return ListenerAction.Keep; }
        }

        public class FpyHouseHook
        {
            public ListenerAction TellHook(Event e) { ListenerAction r = TellOrig(e); HouseholdUpdateEvent d = e as HouseholdUpdateEvent; if (d != null) FpyNote(2, null, d.Household); return r; }
            public ListenerAction TellOrig(Event e) { return ListenerAction.Keep; }
        }

        public class FpyPromotionHook
        {
            public ListenerAction TellHook(Event e)
            {
                ListenerAction r = TellOrig(e); CareerEvent d = e as CareerEvent;
                if (d != null && d.SimDescription != null) FpyNote(3, d.SimDescription, d.SimDescription.Household);
                return r;
            }
            public ListenerAction TellOrig(Event e) { return ListenerAction.Keep; }
        }

        // FriendPartyCheck run: hooks, members, and the hours of a week. result: the counters (also to ts3native.log).
        public static object FriendPartyCheck(string what)
        {
            int[] c = PatchCounters();
            if (what == "result")
            {
                string s = "friendparty result (switch " + (ShortcutOn("friendparty") ? "on" : "off") + "): would " + kFpy + "=" + c[kFpy] + ", fixed " + (kFpy + 1) + "=" + c[kFpy + 1] + ", errors " + (kFpy + 2) + "=" + c[kFpy + 2]
                    + ", calls " + c[kFpy + 3] + ", refused " + c[kFpy + 4] + ", sent home " + c[kFpy + 5] + ", would send home " + c[kFpy + 6];
                DiagLine(s); return s;
            }
            int n = EpSwapCount(typeof(FpyMarriageHook)) + EpSwapCount(typeof(FpyBabyHook)) + EpSwapCount(typeof(FpyHouseHook)) + EpSwapCount(typeof(FpyPromotionHook)) + EpSwapCount(typeof(FpyCallHook)) + EpSwapCount(typeof(FpyGoneHook)) + EpSwapCount(typeof(FpyPulseHook));
            bool hours = FpyReady(); string days = "";
            for (int i = 0; i < sFpyKeys.Length; i++) if (!Localization.HasLocalizationString(FpyText(i)) || !Localization.HasLocalizationString(kFpyRoot + sFpyKeys[i] + ":PartyAccept")) hours = false;
            for (int d = 0; d < 7 && hours; d++)
            {
                float first = -1f, late = -1f;
                for (float h = 0f; h < 24f; h += 0.5f) { float s = FpyStartHour(d, h); if (s < 0f) continue; if (first < 0f) first = h; late = s; if (s < h + kFpyNotice || s >= PhoneService.HourItsTooLateToCall) hours = false; }
                if (first < 0f || FpyStartHour(d, 3f) >= 0f || FpyStartHour(d, 23f) >= 0f) hours = false;
                days += " " + d + ":" + first + "-" + late;
            }
            return "friendparty check: hooks " + n + " of 7; members " + FpyReady() + "; hours " + hours + "; verdict: " + (n == 7 && FpyReady() && hours ? "OK" : "UNEXPECTED") + " | first call and last start per day" + days;
        }

        // Forced repro: answer 1 yes, 2 no. The same way as in play from the occasion on, without the ringing phone and without the window.
        public static string FriendPartyTest(int answer, bool again)
        {
            Household played = Household.ActiveHousehold;
            sFpyTest = answer;
            try
            {
                if (again && played != null) FpyEndPause(played);
                string s = FpyInvite();
                if (s != "called") return s;
                PhoneCall.QueryResponse r = sFpyCall.GetQueryResponse(sFpyCall.TargetSim);
                return "called, " + r;
            }
            finally { sFpyTest = 0; sFpyCall = null; }
        }
        public static int FriendPartyWaiting(bool clear) { int n = sFpyWaiting.Count; if (clear) { sFpyWaiting.Clear(); if (Household.ActiveHousehold != null) FpyEndPause(Household.ActiveHousehold); } return n; }
        // The save test: set the pause for a pair, ask for it after the load.
        public static bool FriendPartyPause(SimDescription guest, SimDescription host) { if (guest != null && host != null) FpySetPause(Relationship.Get(guest, host, true), true); return Household.ActiveHousehold != null && FpyPaused(Household.ActiveHousehold); }
        public static bool FriendPartyWorks(SimDescription d, DateAndTime from) { return FpyWorks(d, from, 0f); }
    }
}
