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
            if (k == 2) return d.Partner == null ? null : new SimDescriptionEvent(EventTypeId.kMarriage, d);
            Career job = d.CareerManager == null ? null : d.CareerManager.Occupation as Career;
            return job == null ? null : new CareerEvent(EventTypeId.kEventCareerPromotion, job);
        }

        static object ForceReasonparty(Args a)
        {
            RequireLive();
            string op = a.Str("op", "run");
            if (op != "run" && op != "control") throw new McpException("op: run | control");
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
