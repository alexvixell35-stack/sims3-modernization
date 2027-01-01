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

namespace Ts3Agent
{
    // Forced repro for docs/12572 (townspeople's parties with a reason).
    // reasonparty_force: run = for each reason (new house, baby, wedding, promotion) EA's own town notification hears of it for a townsperson
    //   the selected Sim knows, EA starts a townsperson's party, and the host and the text of the invitation card are read; the party is
    //   ended again. control = the same news about a Sim nobody in the household knows, then a party.
    //   twice (switch on) = one occasion gives one party: a townsperson whose reason works is told of again; then his family gives a party made
    //   by EA's constructor (as friendparty does), or friendparty's mark of a phone call is set, or he is not married, or the promotion is lost.
    //   EA's next town party must not be the reason's any more. A party of another family must leave the reason alone.
    //   With friendparty installed, a wedding put on its waiting list must stay there after the other family's party and be gone after
    //   the own one ("its waiting call: dropped"); without it the line says "its waiting call: no friendparty".
    // Lines: "reasonparty force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG", "reasonparty control, switch off|on: ...; verdict: OK|WRONG".
    public static partial class Handlers
    {
        delegate ListenerAction FrpNews(Event e);                      // Notifications.On...
        delegate string FrpText(string name, object[] parameters);     // NpcPartyInvitationDialog.LocalizeGenderString
        const BindingFlags kFrpAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static readonly string[] kFrpHear = { "OnFamilyMovedInToNewHouse", "OnNewBaby", "OnMarriage", "OnEventCareerPromotion" };
        static readonly string[] kFrpName = { "new house", "baby", "wedding", "promotion" };

        static void RegisterForceReasonParty() { Dispatcher.Register("reasonparty_force", ForceReasonparty); }

        // The news of kind k about this Sim, or null; host = who would give the party.
        static Event FrpEvent(int k, SimDescription d, out SimDescription host)
        {
            host = d;
            if (k == 0) return new HouseholdUpdateEvent(EventTypeId.kFamilyMovedInToNewHouse, d.Household);
            if (k == 1)
            {
                foreach (SimDescription c in d.Household.SimDescriptions)
                    if (c != d && c.IsHuman && c.CreatedSim != null && c.Genealogy != null && d.Genealogy != null && c.Genealogy.Parents.Contains(d.Genealogy)) return new SimDescriptionEvent(EventTypeId.kNewBaby, c);
                return null;
            }
            if (k == 2) return d.Partner == null || !d.IsMarried ? null : new SimDescriptionEvent(EventTypeId.kMarriage, d);
            Career job = d.CareerManager == null ? null : d.CareerManager.Occupation as Career;
            return job == null ? null : new CareerEvent(EventTypeId.kEventCareerPromotion, job);
        }

        static readonly string[] kFrpCase = { "the family's own party", "the family's phone call", "not married", "promotion lost" };
        static readonly int[] kFrpCaseNews = { 2, 2, 2, 3 };

        static NpcParty FrpGiven(Sim host, Sim guest)
        {
            List<SimDescription> guests = new List<SimDescription>(); guests.Add(guest.SimDescription);
            ConstructorInfo make = typeof(NpcParty).GetConstructor(kFrpAll, null, new Type[] { typeof(Lot), typeof(Sim), typeof(List<SimDescription>), typeof(OutfitCategories), typeof(DateAndTime), typeof(Party.PartyType) }, null);
            if (make == null) throw new McpException("setup: NpcParty has no such constructor");
            return (NpcParty)make.Invoke(new object[] { host.LotHome, host, guests, OutfitCategories.Everyday, FrpLater(8f), Party.PartyType.NpcParty });
        }

        static DateAndTime FrpLater(float hours) { return new DateAndTime(SimClock.CurrentTicks + SimClock.ConvertToTicks(hours, TimeUnit.Hours)); }

        // EA plans a town party: 0 = none came about, 1 = EA's ordinary one, 2 = one with this family and the invitation of its reason.
        static int FrpPlan(Sim me, SimDescription host, FrpText text)
        {
            if (!NpcParty.StartNpcParty(FrpLater(8f), OutfitCategories.Everyday, Party.PartyType.NpcParty)) return 0;
            NpcParty party = NpcParty.GetScheduledNpcParty();
            if (party == null) return 0;
            string got = text("FlavorText", new object[] { party.Host, me });
            bool own = got != null && got != Localization.LocalizeGenderString("Gameplay/Situations/NpcParty/NpcPartyInvitationDialog:FlavorText", party.Host, me);
            bool his = party.Host != null && party.Host.SimDescription.Household == host.Household;
            party.Exit();
            return own && his ? 2 : 1;
        }

        // A wedding of this Sim on friendparty's list of waiting calls; null = friendparty is not installed.
        static object FrpWaiting(System.Collections.IList wait, SimDescription d)
        {
            if (wait == null) return null;
            Type t = Type.GetType("Ts3Fixes.Fixes, Ts3Fixes").GetNestedType("FpyOccasion", kFrpAll);
            if (t == null) throw new McpException("setup: FpyOccasion was not found");
            object o = Activator.CreateInstance(t, true);
            t.GetField("Kind").SetValue(o, 0);
            t.GetField("Who").SetValue(o, d);
            t.GetField("House").SetValue(o, d.Household);
            t.GetField("At").SetValue(o, SimClock.CurrentTime());
            wait.Add(o);
            return o;
        }

        static object FrpTwice(Sim me, object town, Type t, FrpText text, MethodInfo check, int[] c)
        {
            if (ModOn("reasonparty") != true) throw new McpException("setup: twice needs the switch on");
            FieldInfo memory = typeof(Relationship).GetField("mSocialActionMemory", kFrpAll);
            if (memory == null) throw new McpException("setup: Relationship.mSocialActionMemory was not found");
            const string mark = "Ts3Fixes.FriendParty";
            FieldInfo calls = Type.GetType("Ts3Fixes.Fixes, Ts3Fixes").GetField("sFpyWaiting", kFrpAll);
            System.Collections.IList wait = calls == null ? null : calls.GetValue(null) as System.Collections.IList;
            System.Collections.ArrayList waited = wait == null ? null : new System.Collections.ArrayList(wait);
            object call = null;
            string called = "no friendparty";
            FrpNews[] hear = new FrpNews[4];
            for (int k = 0; k < 4; k++) hear[k] = (FrpNews)Delegate.CreateDelegate(typeof(FrpNews), town, t.GetMethod(kFrpHear[k], kFrpAll));  // bind-ok: typed delegate on the hooked method
            int err = c[120614], good = 0;
            string said = "", missed = "", other = "not tried";
            for (int n = 0; n < 4; n++)
            {
                bool done = false;
                int tries = 0;
                string stop = "nobody fits";
                SimDescription last = null;
                foreach (SimDescription d in Household.EveryHumanSimDescription())
                {
                    if (done || tries >= 25) break;
                    if (d == null || d.CreatedSim == null || !d.YoungAdultOrAbove || d.Household == null || d.Household.IsActive || d.Household.IsSpecialHousehold || d.LotHome == null || d.AssignedRole != null) continue;
                    SimDescription stranger = last, host;
                    last = d;
                    Event news = n == 2 ? (d.IsMarried ? null : new SimDescriptionEvent(EventTypeId.kMarriage, d)) : FrpEvent(kFrpCaseNews[n], d, out host);
                    if (news == null) continue;
                    if (n == 0 && (stranger == null || stranger.Household == d.Household || d.Partner != null && d.Partner.Household == stranger.Household)) continue;
                    tries++;
                    check.Invoke(null, new object[] { "clear" });  // our own check, not a hooked method
                    Relationship r = Relationship.Get(me.SimDescription, d, true);
                    float old = r.LTR.Liking;
                    PairedListDictionary<string, List<DateAndTime>> had = memory.GetValue(r) as PairedListDictionary<string, List<DateAndTime>>;
                    r.LTR.SetLiking(40f);
                    try
                    {
                        // first the proof that a reason of this family does give a party. A Sim who is not married proves it with the new house.
                        if (n == 2) hear[0](new HouseholdUpdateEvent(EventTypeId.kFamilyMovedInToNewHouse, d.Household)); else hear[kFrpCaseNews[n]](news);
                        int before = FrpPlan(me, d, text);
                        if (before != 2) { stop = "no family could give its reason's party"; continue; }
                        check.Invoke(null, new object[] { "clear" });
                        hear[kFrpCaseNews[n]](news);
                        string noted = (string)check.Invoke(null, new object[] { "reason" });
                        if (noted == "none") { stop = "the second news was not noted"; continue; }
                        if (n == 0)
                        {
                            call = FrpWaiting(wait, d);
                            FrpGiven(stranger.CreatedSim, me).Exit();
                            other = (string)check.Invoke(null, new object[] { "reason" }) == noted ? "kept" : "LOST";
                            bool stayed = call != null && wait.Contains(call);
                            FrpGiven(d.CreatedSim, me).Exit();
                            if (call != null) called = !stayed ? "LOST" : wait.Contains(call) ? "STILL WAITS" : "dropped";
                        }
                        else if (n == 1)
                        {
                            PairedListDictionary<string, List<DateAndTime>> m = new PairedListDictionary<string, List<DateAndTime>>();
                            List<DateAndTime> until = new List<DateAndTime>(); until.Add(FrpLater(24f * 8f));  // later than any mark that is there
                            m.Add(mark, until);
                            memory.SetValue(r, m);
                        }
                        else if (n == 3) check.Invoke(null, new object[] { "demote" });
                        int after = 0;
                        for (int i = 0; i < 3 && after == 0; i++) after = FrpPlan(me, d, text);
                        if (after == 0) { stop = "EA planned no second party"; continue; }
                        done = true;
                        string left = (string)check.Invoke(null, new object[] { "reason" });
                        if (after == 1 && left == "none") good++;
                        said += kFrpCase[n] + ": " + (after == 2 ? "a second party for the same occasion" : left == "none" ? "EA's own pick" : "the reason still waits") + "; ";
                    }
                    finally
                    {
                        r.LTR.SetLiking(old);
                        if (n == 1) memory.SetValue(r, had);
                        for (int i = wait == null ? -1 : wait.Count - 1; i >= 0; i--) if (!waited.Contains(wait[i])) wait.RemoveAt(i);  // no real call about a made-up occasion
                        check.Invoke(null, new object[] { "clear" });
                    }
                }
                if (!done) missed += kFrpCase[n] + " (" + stop + ", " + tries + " tried); ";
            }
            if (missed != "") throw new McpException("setup: not shown: " + missed);
            err = c[120614] - err;
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "reasonparty twice (switch on): " + said + "another family's party: reason " + other + "; its waiting call: " + called + "; " + good + " of 4 right, errors " + err + "; verdict: " + (err != 0 ? "NOBUG" : good == 4 && other == "kept" && (wait == null || called == "dropped") ? "FIXED" : "BROKEN");
            return res;
        }

        static object ForceReasonparty(Args a)
        {
            RequireLive();
            string op = a.Str("op", "run");
            if (op != "run" && op != "control" && op != "twice") throw new McpException("op: run | control | twice");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 120614) throw new McpException("setup: ts3fixes counters missing or too short");
            Sim me = PlumbBob.SelectedActor;
            if (me == null) throw new McpException("setup: no Sim is selected");
            // The household can hold Sims nobody invites (children, roommates, pets): take one EA would ask.
            if (!NpcParty.SelectableGuestTest(me.SimDescription))
            {
                Household mine = me.Household;
                me = null;
                foreach (SimDescription s in mine.SimDescriptions) if (s.CreatedSim != null && NpcParty.SelectableGuestTest(s)) { me = s.CreatedSim; break; }
                if (me == null) throw new McpException("setup: nobody in the household can be invited");
            }
            if (NpcParty.GetScheduledNpcParty() != null) throw new McpException("setup: a town party is already planned");
            Type t = typeof(NpcParty).Assembly.GetType("Sims3.Gameplay.StoryProgression.Notifications");
            object town = t == null ? null : t.GetField("sNotifications", kFrpAll).GetValue(null);
            Type card = typeof(NpcParty).GetNestedType("NpcPartyInvitationDialog", kFrpAll);
            Type fixes = Type.GetType("Ts3Fixes.Fixes, Ts3Fixes");
            MethodInfo check = fixes == null ? null : fixes.GetMethod("ReasonpartyCheck", kFrpAll);
            if (town == null || card == null || check == null) throw new McpException("setup: Notifications, the invitation card or the check was not found");
            MethodInfo why = fixes.GetMethod("ReasonpartyHost", kFrpAll);
            FrpText text = (FrpText)Delegate.CreateDelegate(typeof(FrpText), card.GetMethod("LocalizeGenderString", kFrpAll));  // bind-ok: typed delegate on the hooked static method
            bool on = ModOn("reasonparty") == true, control = op == "control";
            if (op == "twice") return FrpTwice(me, town, t, text, check, c);
            int would = c[120612], fix = c[120613], err = c[120614], parties = 0, right = 0;
            string missed = "", first = "";
            for (int k = 0; k < 4; k++)
            {
                FrpNews hear = (FrpNews)Delegate.CreateDelegate(typeof(FrpNews), town, t.GetMethod(kFrpHear[k], kFrpAll));  // bind-ok: typed delegate on the hooked method
                bool done = false;
                int tries = 0;
                foreach (SimDescription d in Household.EveryHumanSimDescription())
                {
                    if (done || tries >= 25) break;
                    if (d == null || d.CreatedSim == null || !d.YoungAdultOrAbove || d.Household == null || d.Household.IsActive || d.Household.IsSpecialHousehold || d.LotHome == null || d.AssignedRole != null) continue;
                    SimDescription host;
                    Event news = FrpEvent(k, d, out host);
                    if (news == null) continue;
                    tries++;
                    check.Invoke(null, new object[] { "clear" });  // our own check, not a hooked method
                    Relationship r = Relationship.Get(me.SimDescription, d, false);
                    if (control && r != null) continue;
                    float old = 0f;
                    if (!control)
                    {
                        if (r == null) r = Relationship.Get(me.SimDescription, d, true);
                        old = r.LTR.Liking;
                        r.LTR.SetLiking(40f);
                    }
                    try
                    {
                        hear(news);
                        if (first == "" && !control) first = kFrpName[k] + " noted: " + check.Invoke(null, new object[] { "reason" }) + ", host refused: '" + why.Invoke(null, new object[] { host }) + "'";
                        DateAndTime at = new DateAndTime(SimClock.CurrentTicks + SimClock.ConvertToTicks(8f, TimeUnit.Hours));
                        if (!NpcParty.StartNpcParty(at, OutfitCategories.Everyday, Party.PartyType.NpcParty)) continue;
                        NpcParty party = NpcParty.GetScheduledNpcParty();
                        if (party == null) continue;
                        string got = text("FlavorText", new object[] { party.Host, me });
                        string plain = Localization.LocalizeGenderString("Gameplay/Situations/NpcParty/NpcPartyInvitationDialog:FlavorText", party.Host, me);
                        bool own = got != null && got != plain && got.IndexOf("Gameplay/", StringComparison.Ordinal) < 0 && got.IndexOf("{", StringComparison.Ordinal) < 0;
                        bool his = party.Host != null && party.Host.SimDescription.Household == host.Household;
                        party.Exit();
                        if (on && !control && !(own && his) && tries < 25) continue;  // too few guests for this host: EA's own pick; try the next
                        done = true;
                        parties++;
                        if (own && his) right++;
                    }
                    finally
                    {
                        if (!control) r.LTR.SetLiking(old);
                        check.Invoke(null, new object[] { "clear" });
                    }
                }
                if (!done) missed += (missed == "" ? "" : ", ") + kFrpName[k];
            }
            if (missed != "") throw new McpException("setup: no party could be started for: " + missed);
            would = c[120612] - would; fix = c[120613] - fix; err = c[120614] - err;
            string tail = right + " of " + parties + " parties have the host and the invitation of their reason; would " + would + ", fixed " + fix + ", errors " + err + "; verdict: ";
            string line = control
                ? "reasonparty control, switch " + (on ? "on" : "off") + ": news about strangers, " + tail + (right == 0 && would == 0 && fix == 0 && err == 0 ? "OK" : "WRONG")
                : "reasonparty force (switch " + (on ? "on" : "off") + "): " + tail + (err != 0 ? "NOBUG" : !on && right == 0 && would > 0 && fix == 0 ? "BROKEN" : on && right == parties && would == 0 && fix > 0 ? "FIXED" : "NOBUG");
            Dictionary<string, object> res = Util.Obj();
            res["line"] = line;
            res["first"] = first;
            res["hooks"] = check.Invoke(null, new object[] { "hooks" });
            return res;
        }
    }
}
