using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Controllers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Seasons;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.SimIFace.Enums;

namespace Ts3Agent
{
    // Forced repros npcparties-* (docs/12374). npcparties_force {op: holiday | declined | host | place | tired}: EA's own step is called with a prepared party, in one
    // command, and everything is put back in the same command. The answer is the verdict line. Nobody walks, nobody is waited for, no Sim is named.
    public static partial class Handlers
    {
        static void RegisterForceNpcParties() { Dispatcher.Register("npcparties_force", NpaRun); }

        const BindingFlags kNpaAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        delegate void NpaVoid();
        delegate bool NpaBool();
        delegate bool NpaGuest(SimDescription guest, SimDescription host);

        static int[] NpaCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 119970) throw new McpException("setup: ts3fixes counters missing or too short");
            return c;
        }

        static FieldInfo NpaField(Type t, string name)
        {
            FieldInfo f = t.GetField(name, kNpaAll);
            if (f == null) throw new McpException("setup: no field " + t.Name + "." + name);
            return f;
        }

        static Delegate NpaFn(Type kind, object target, Type owner, string name)
        {
            MethodInfo m = kind == typeof(NpaGuest) ? owner.GetMethod(name, kNpaAll, null, new Type[] { typeof(SimDescription), typeof(SimDescription) }, null) : owner.GetMethod(name, kNpaAll, null, Type.EmptyTypes, null);
            if (m == null) throw new McpException("setup: no method " + owner.Name + "." + name);
            return target == null ? Delegate.CreateDelegate(kind, m) : Delegate.CreateDelegate(kind, target, m); // bind-ok: a delegate on EA's step
        }

        static bool NpaTownie(Sim s)
        {
            return s != null && !s.HasBeenDestroyed && s.IsHuman && !s.IsSelectable && s.SimDescription.YoungAdultOrAbove && s.Service == null && s.SimDescription.AssignedRole == null && s.LotHome != null && s.LotCurrent != null
                && s.Household != null && !s.Household.IsSpecialHousehold && !s.Household.IsActive && s.InteractionQueue != null && Party.GetPartyForSim(s) == null;
        }

        static bool NpaHeading(Sim s, Lot lot)
        {
            foreach (InteractionInstance i in s.InteractionQueue.InteractionList) if (i != null && i.Target == lot) return true;
            return false;
        }

        // A party of EA's own class at this host's home, as EA's StartNpcParty makes it, with a host and guests of our choice.
        static NpcParty NpaParty(Sim host, params SimDescription[] guests)
        {
            FieldInfo slot = NpaField(typeof(NpcParty), "sNpcParty");
            if (slot.GetValue(null) != null) throw new McpException("setup: a party is planned in town already");
            ConstructorInfo make = null;
            foreach (ConstructorInfo k in typeof(NpcParty).GetConstructors(kNpaAll)) if (k.GetParameters().Length == 6) make = k;
            if (make == null) throw new McpException("setup: no NpcParty constructor");
            NpcParty p = (NpcParty)make.Invoke(new object[] { host.LotHome, host, new List<SimDescription>(guests), OutfitCategories.Everyday, SimClock.Add(SimClock.CurrentTime(), TimeUnit.Hours, 1f), Party.PartyType.NpcParty });
            slot.SetValue(null, p);
            return p;
        }

        static List<ulong> NpaOrders(Sim s)
        {
            List<ulong> l = new List<ulong>();
            foreach (InteractionInstance i in s.InteractionQueue.InteractionList) if (i != null) l.Add(i.Id);
            return l;
        }

        static void NpaDropNew(Sim s, List<ulong> before)
        {
            foreach (ulong id in NpaOrders(s)) if (!before.Contains(id)) s.InteractionQueue.CancelInteraction(id);
        }

        static NpcParty.PartyStartingSoon NpaSoon(NpcParty p)
        {
            NpcParty.PartyStartingSoon soon = new NpcParty.PartyStartingSoon(p);
            p.SetState(soon);
            return soon;
        }

        static string NpaVerdict(bool on, bool control, bool broken, bool good, int slot, int[] was)
        {
            int[] c = NpaCounters();
            int would = c[slot] - was[0], done = c[slot + 1] - was[1], errors = c[slot + 2] - was[2];
            string v = !control || errors != 0 ? "BAD" : !on && broken && would > 0 && done == 0 ? "BROKEN" : on && good && done > 0 && would == 0 ? "FIXED" : "NOBUG";
            return "; control " + (control ? "ok" : "failed") + "; would " + would + ", fixed " + done + ", errors " + errors + "; verdict: " + v;
        }

        static object NpaRun(Args a)
        {
            RequireLive();
            string op = a.Str("op", "");
            Dictionary<string, object> res = Util.Obj();
            // EA has one place for a neighbour's party. The one the town has planned itself (EA rolls it in the morning) is set aside for the call and put back after it.
            string[] names = { "sNpcParty", "sNpcPartyType", "sPendingRequestHighestCelebrityLevelForForcedNpcParty", "sHighestCelebrityLevelForForcedNpcParty" };
            FieldInfo[] slots = new FieldInfo[names.Length];
            object[] own = new object[names.Length];
            for (int i = 0; i < names.Length; i++) { slots[i] = NpaField(typeof(NpcParty), names[i]); own[i] = slots[i].GetValue(null); }
            try
            {
                slots[0].SetValue(null, null);
                if (op == "holiday") res["line"] = NpaHolidayTest();
                else if (op == "declined") res["line"] = NpaDeclinedTest();
                else if (op == "host") res["line"] = NpaHostTest();
                else if (op == "place") res["line"] = NpaPlaceTest();
                else if (op == "tired") res["line"] = NpaTiredTest();
                else if (op == "undo") res["line"] = "nothing left to undo: each test puts everything back itself";
                else throw new McpException("setup: op holiday | declined | host | place | tired | undo");
            }
            finally { for (int i = 0; i < names.Length; i++) slots[i].SetValue(null, own[i]); }
            if (own[0] != null) res["set_aside"] = "the town's own party, put back";
            return res;
        }

        static int[] NpaWas(int slot) { int[] c = NpaCounters(); return new int[] { c[slot], c[slot + 1], c[slot + 2] }; }

        static string NpaKind()
        {
            NpcParty p = NpcParty.GetScheduledNpcParty();
            return p == null ? "none" : p.GetType().Name;
        }

        static void NpaEnd() { NpcParty p = NpcParty.GetScheduledNpcParty(); if (p != null) p.Exit(); }

        // Today is made a holiday for the length of the call; the ordinary roll and then the holiday's own step run as EA's alarms run them. The chance is 1 for the
        // ordinary roll. A town where EA finds no host by chance is asked up to 12 times.
        static string NpaHolidayTest()
        {
            bool on = ModOn("holidayparty") == true;
            HolidayManager hm = HolidayManager.Instance;
            if (hm == null || !SeasonsManager.Enabled) throw new McpException("setup: no seasons in this game");
            if (SimClock.CurrentTime().Hour >= 11f) throw new McpException("setup: later than the hour of the holiday party");
            if (NpcParty.GetScheduledNpcParty() != null) throw new McpException("setup: a party is planned in town already");
            if (hm.IsThisDayAHoliday(SimClock.CurrentTime())) throw new McpException("setup: today is a holiday already");
            FieldInfo which = NpaField(typeof(HolidayManager), "mCurrentHoliday"), when = NpaField(typeof(HolidayManager), "mStartDateTimeOfHoliday");
            float[] chance = (float[])NpaField(typeof(NpcParty), "kChanceOfPartyForDaysOfWeek").GetValue(null);
            NpaVoid roll = (NpaVoid)NpaFn(typeof(NpaVoid), null, typeof(NpcParty), "ScheduleTodaysParty"), season = (NpaVoid)NpaFn(typeof(NpaVoid), null, typeof(NpcSeasonalPartyManager), "ScheduleNpcParty");
            object which0 = which.GetValue(hm), when0 = when.GetValue(hm);
            AlarmHandle alarm0 = NpcSeasonalPartyManager.sStartNpcSesonalPartyAlarm;
            float[] chance0 = (float[])chance.Clone();
            int[] was = NpaWas(119946);
            string plain = "none", early = "none", late = "none";
            try
            {
                for (int i = 0; i < chance.Length; i++) chance[i] = 1f;
                for (int n = 0; n < 12 && plain == "none"; n++) { roll(); plain = NpaKind(); }
                NpaEnd();
                Season s = SeasonsManager.CurrentSeason;
                which.SetValue(hm, s == Season.Summer ? (Holiday)new SummerHoliday() : s == Season.Fall ? new FallHoliday() : s == Season.Winter ? (Holiday)new WinterHoliday() : new SpringHoliday());
                when.SetValue(hm, SimClock.CurrentTime());
                NpcSeasonalPartyManager.sStartNpcSesonalPartyAlarm = AlarmHandle.kInvalidHandle;
                for (int n = 0; n < (on ? 1 : 12) && early == "none"; n++) { roll(); early = NpaKind(); }
                for (int i = 0; i < chance.Length; i++) chance[i] = 0f;  // the roll our fix makes up for afterwards must not hide the answer
                for (int n = 0; n < 12 && (late = NpaKind()) == "none"; n++) { season(); late = NpaKind(); }
            }
            finally
            {
                NpaEnd();
                chance0.CopyTo(chance, 0);
                which.SetValue(hm, which0); when.SetValue(hm, when0);
                NpcSeasonalPartyManager.sStartNpcSesonalPartyAlarm = alarm0;
            }
            if (plain == "none" || late == "none") throw new McpException("setup: EA found no host in this town (ordinary day " + plain + ", holiday " + late + ")");
            return "npcparties holiday (switch " + (on ? "on" : "off") + "): SIMULATED morning of a holiday; ordinary day: " + plain + "; holiday, after the daily roll: " + early + ", after the holiday's own step: " + late
                + NpaVerdict(on, plain == "NpcParty", early == "NpcParty" && late == "NpcParty", early == "none" && late != "NpcParty", 119946, was);
        }

        static List<IPhone> NpaPhones()
        {
            object service = NpaField(typeof(PhoneService), "sPhoneService").GetValue(null);
            if (service == null) throw new McpException("setup: no phone service");
            return (List<IPhone>)NpaField(typeof(PhoneService), "mPhones").GetValue(service);
        }

        // Calls that ring for this step plus texts put into the Sim's queue. Both are taken back without EA's "missed" step.
        static int NpaRings(Sim guest, NpaVoid step)
        {
            List<ulong> before = NpaOrders(guest);
            int calls = 0;
            step();
            foreach (IPhone p in new List<IPhone>(NpaPhones()))
            {
                PhoneCall c = p.IncomingCall;
                if (c == null) continue;
                calls = 1;
                p.StopCall(c);
            }
            foreach (InteractionInstance i in guest.InteractionQueue.InteractionList) if (i != null && !before.Contains(i.Id) && i.GetType().Name == "ViewText") calls++;
            NpaDropNew(guest, before);
            return calls;
        }

        static string NpaDeclinedTest()
        {
            bool on = ModOn("partydeclined") == true;
            Sim guest = Sim.ActiveActor, host = null;
            foreach (Sim s in LotManager.Actors) if (host == null && NpaTownie(s) && s.LotCurrent == s.LotHome) host = s;
            if (guest == null || host == null) throw new McpException("setup: no played Sim or no townie at home");
            if (guest.Inventory.Find<IPhone>() == null) throw new McpException("setup: the played Sim has no phone");
            foreach (IPhone p in NpaPhones()) if (p.IncomingCall != null) throw new McpException("setup: a phone rings already");
            FieldInfo no = NpaField(typeof(NpcParty), "mPlayerDeclinedInvitation");
            int[] was = null;
            int[] rang = new int[4];
            bool begun = false;
            for (int k = 0; k < 2; k++)  // first who did not answer, then who said no
            {
                List<ulong> hostWas = NpaOrders(host);
                NpcParty p = NpaParty(host, guest.SimDescription);
                try
                {
                    if (k == 1) was = NpaWas(119950);
                    no.SetValue(p, k == 1);
                    rang[2 * k] = NpaRings(guest, (NpaVoid)NpaFn(typeof(NpaVoid), p, typeof(NpcParty), "PlaceMissedNpcPartyPhoneCall"));
                    rang[2 * k + 1] = NpaRings(guest, (NpaVoid)NpaFn(typeof(NpaVoid), NpaSoon(p), typeof(NpcParty.PartyStartingSoon), "DoNpcInvitationPhoneCall"));
                    if (k == 1) begun = p.IsVisibleToPlayer();
                }
                finally { p.Exit(); NpaDropNew(host, hostWas); }
            }
            if (rang[0] == 0 || rang[1] == 0) throw new McpException("setup: no phone took the call (missed " + rang[0] + ", start " + rang[1] + ")");
            return "npcparties declined (switch " + (on ? "on" : "off") + "): SIMULATED party, EA's two calls; not answered: missed " + rang[0] + ", start " + rang[1] + "; said no: missed " + rang[2] + ", start " + rang[3] + ", party open to visit " + begun
                + NpaVerdict(on, true, rang[2] > 0 && rang[3] > 0, rang[2] == 0 && rang[3] == 0 && begun, 119950, was);
        }

        // One host who is out and one who is at home. EA's step an hour before the party, then EA's question whether all hosts are gone.
        static string NpaHostTest()
        {
            bool on = ModOn("partyhosthome") == true;
            Sim guest = Sim.ActiveActor, outside = null, inside = null;
            foreach (Sim s in LotManager.Actors)
            {
                if (!NpaTownie(s)) continue;
                if (s.LotCurrent == s.LotHome) { if (inside == null) inside = s; continue; }
                if (outside != null || NpaHeading(s, s.LotHome) || s.InteractionQueue.HasInteractionOfType(WorkInRabbitHole.Singleton)) continue;
                bool empty = true;
                foreach (Sim o in s.Household.Sims) if (o.LotCurrent == s.LotHome) empty = false;
                if (empty) outside = s;
            }
            if (guest == null || inside == null || outside == null) throw new McpException("setup: no townie out with nobody at his home, or none at home");
            int[] was = NpaWas(119953);
            bool[] order = new bool[2], left = new bool[2];
            Sim[] hosts = { inside, outside };
            for (int k = 0; k < 2; k++)
            {
                Sim h = hosts[k];
                List<ulong> before = NpaOrders(h);
                NpcParty p = NpaParty(h, guest.SimDescription);
                try
                {
                    ((NpaVoid)NpaFn(typeof(NpaVoid), NpaSoon(p), typeof(NpcParty.PartyStartingSoon), "DoPartyStartingSoon"))();
                    order[k] = NpaHeading(h, h.LotHome);
                    left[k] = ((NpaBool)NpaFn(typeof(NpaBool), p, typeof(NpcParty), "HaveAllHostsLeft"))();
                }
                finally { p.Exit(); NpaDropNew(h, before); }
            }
            return "npcparties host (switch " + (on ? "on" : "off") + "): SIMULATED start of a party; host at home: sent home " + order[0] + ", party ends " + left[0] + "; host out: sent home " + order[1] + ", party ends " + left[1]
                + NpaVerdict(on, !order[0] && !left[0], !order[1] && left[1], order[1] && !left[1], 119953, was);
        }

        // A talk with a played Sim, made for the length of the call. EA's own question whether a guest can be brought to the party.
        static string NpaPlaceTest()
        {
            bool on = ModOn("partyplace") == true;
            Sim played = Sim.ActiveActor, host = null, talks = null, other = null;
            if (played == null || played.Conversation != null) throw new McpException("setup: no played Sim, or he is talking");
            NpaGuest ask = (NpaGuest)NpaFn(typeof(NpaGuest), null, typeof(NpcParty), "NpcGuestTest");
            foreach (Sim s in LotManager.Actors)
            {
                if (!NpaTownie(s) || s.Conversation != null) continue;
                if (host == null) { if (s.LotHome != played.LotCurrent) host = s; continue; }
                if (s.LotCurrent == host.LotHome || s.Household == host.Household || s.LotCurrent == played.Household.LotHome || !ask(s.SimDescription, host.SimDescription)) continue;
                if (talks == null) talks = s; else if (other == null) other = s;
            }
            if (other == null) throw new McpException("setup: not enough townies in town");
            ConstructorInfo make = typeof(Conversation).GetConstructor(kNpaAll, null, Type.EmptyTypes, null);
            if (make == null) throw new McpException("setup: no Conversation constructor");
            int[] was = NpaWas(119957);
            bool alone, busy, free;
            NpcParty p = NpaParty(host, talks.SimDescription, other.SimDescription);
            try
            {
                alone = ask(talks.SimDescription, host.SimDescription);
                Conversation c = (Conversation)make.Invoke(null);
                c.Members.Add(played); c.Members.Add(talks);
                played.SocialComponent.Conversation = c;
                busy = ask(talks.SimDescription, host.SimDescription);
                free = ask(other.SimDescription, host.SimDescription);
            }
            finally { played.SocialComponent.Conversation = null; p.Exit(); }
            return "npcparties place (switch " + (on ? "on" : "off") + "): SIMULATED question who is brought to a party; the same guest before the talk " + alone + ", another guest " + free + ", in a talk with a played Sim " + busy
                + NpaVerdict(on, alone && free, busy, !busy, 119957, was);
        }

        // EA's own half-hourly question of a visit (CheckIfItsTimeToLeave), at an hour that counts as late for the length of the call. The visit is an empty one of EA's
        // class with the played Sim as guest; nobody is asked for real, because nobody of his house stands in that home.
        static bool NpaAskedOut(Sim host, Sim played, Sim npc, bool invited, bool over)
        {
            foreach (Sim s in played.Household.Sims) if (s.LotCurrent == host.LotHome) throw new McpException("setup: one of the house is at the host's home");
            FieldInfo from = NpaField(typeof(VisitSituation), "kStartUnacceptableVisitTime"), to = NpaField(typeof(VisitSituation), "kEndUnacceptableVisitTime");
            ConstructorInfo make = typeof(VisitSituation).GetConstructor(kNpaAll, null, Type.EmptyTypes, null);
            if (make == null) throw new McpException("setup: no VisitSituation constructor");
            object from0 = from.GetValue(null), to0 = to.GetValue(null);
            float hour = SimClock.HoursPassedOfDay;
            if (hour < 1f || hour > 22f) throw new McpException("setup: wrong hour for this test");
            NpcParty p = NpaParty(host, (invited ? played : npc).SimDescription);
            VisitSituation v = null;
            try
            {
                NpaField(typeof(HostedSituation), "StartTime").SetValue(p, SimClock.Subtract(SimClock.CurrentTime(), TimeUnit.Hours, 1f));
                NpaField(typeof(NpcParty), "mEndTime").SetValue(p, over ? SimClock.CurrentTime() : SimClock.Add(SimClock.CurrentTime(), TimeUnit.Hours, 1f));
                v = (VisitSituation)make.Invoke(null);
                NpaField(typeof(RootSituation), "mLot").SetValue(v, host.LotHome);
                NpaField(typeof(VisitSituation), "mGuest").SetValue(v, played);
                from.SetValue(null, hour - 1f); to.SetValue(null, hour + 1f);
                ((NpaVoid)NpaFn(typeof(NpaVoid), v, typeof(VisitSituation), "CheckIfItsTimeToLeave"))();
                return v.Child != null && v.Child.GetType().Name == "TimeForGuestToLeave";
            }
            finally
            {
                from.SetValue(null, from0); to.SetValue(null, to0);
                if (v != null) v.Exit();
                p.Exit();
            }
        }

        // EA's own check of the guests, three times at one party: as they are, with the moodlet Tired, with a very bad mood. Moodlet and mood are only set for the call.
        // A played Sim and a townie are the guests; the townie is sent home both times, on and off.
        static string NpaTiredTest()
        {
            bool on = ModOn("partytiredguest") == true;
            Sim played = Sim.ActiveActor, host = null, npc = null;
            if (played == null || Party.GetPartyForSim(played) != null) throw new McpException("setup: no played Sim, or he is at a party");
            foreach (Sim s in LotManager.Actors)
            {
                if (!NpaTownie(s)) continue;
                if (host == null) host = s; else if (npc == null && s.Household != host.Household) npc = s;
            }
            if (npc == null) throw new McpException("setup: not enough townies in town");
            FieldInfo moods = NpaField(typeof(MoodManager), "mMoodValue"), buffs = NpaField(typeof(BuffManager), "mValues"), liked = NpaField(typeof(NpcParty), "mSimsReceivedLikingChange");
            ulong[] tired = { (ulong)BuffNames.Tired, (ulong)BuffNames.Exhausted };
            Sim[] guests = { played, npc };
            bool[] stays = new bool[6], order = new bool[6];
            int[] was = NpaWas(119960);
            bool late = NpaAskedOut(host, played, npc, true, false), lateAfter = NpaAskedOut(host, played, npc, true, true), lateCrash = NpaAskedOut(host, played, npc, false, false);
            for (int k = 0; k < 3; k++)
            {
                List<ulong>[] queue = { NpaOrders(played), NpaOrders(npc) };
                object[] mood = new object[2];
                BuffInstance[] had = new BuffInstance[4];
                for (int g = 0; g < 2; g++)
                {
                    mood[g] = moods.GetValue(guests[g].MoodManager);
                    for (int b = 0; b < 2; b++) ((Dictionary<ulong, BuffInstance>)buffs.GetValue(guests[g].BuffManager)).TryGetValue(tired[b], out had[2 * g + b]);
                }
                NpcParty p = NpaParty(host, played.SimDescription, npc.SimDescription);
                try
                {
                    for (int g = 0; g < 2; g++)
                    {
                        Dictionary<ulong, BuffInstance> own = (Dictionary<ulong, BuffInstance>)buffs.GetValue(guests[g].BuffManager);
                        own.Remove(tired[0]); own.Remove(tired[1]);
                        if (k == 1) own[tired[0]] = BuffManager.BuffDictionary[tired[0]];
                        moods.SetValue(guests[g].MoodManager, k == 2 ? (int)MoodManager.MoodStrongNegativeValue : 0);
                        p.Guests.Add(guests[g].AssignRole(p));
                        ((List<SimDescription>)liked.GetValue(p)).Add(guests[g].SimDescription);  // EA's change of liking for a guest who leaves is not wanted here
                    }
                    ((NpaVoid)NpaFn(typeof(NpaVoid), p, typeof(NpcParty), "CheckIfGuestsNeedToGoHome"))();
                    for (int g = 0; g < 2; g++)
                    {
                        stays[2 * k + g] = p.Guests.Contains(guests[g]);
                        foreach (InteractionInstance i in guests[g].InteractionQueue.InteractionList) if (i != null && !queue[g].Contains(i.Id) && i is GoHome) order[2 * k + g] = true;
                    }
                }
                finally
                {
                    for (int g = 0; g < 2; g++)
                    {
                        Dictionary<ulong, BuffInstance> own = (Dictionary<ulong, BuffInstance>)buffs.GetValue(guests[g].BuffManager);
                        for (int b = 0; b < 2; b++) { own.Remove(tired[b]); if (had[2 * g + b] != null) own[tired[b]] = had[2 * g + b]; }
                        moods.SetValue(guests[g].MoodManager, mood[g]);
                    }
                    p.Exit();
                    for (int g = 0; g < 2; g++) NpaDropNew(guests[g], queue[g]);
                }
            }
            bool control = stays[0] && stays[1] && !order[0] && !order[1] && !stays[3] && !stays[5] && lateAfter && lateCrash;
            return "npcparties tired (switch " + (on ? "on" : "off") + "): SIMULATED check of the guests; still a guest: played " + stays[0] + ", townie " + stays[1] + "; when tired: played " + stays[2] + " (sent home " + order[2] + "), townie " + stays[3]
                + "; in a very bad mood: played " + stays[4] + " (sent home " + order[4] + "), townie " + stays[5]
                + "; after midnight, asked out: invited " + late + ", after the party " + lateAfter + ", not invited " + lateCrash
                + NpaVerdict(on, control, !stays[2] && !stays[4] && late, !late && stays[2] && stays[4] && !order[2] && !order[4], 119960, was);
        }
    }
}
