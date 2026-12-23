using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.UI.Controller;

namespace Ts3Agent
{
    // Forced repro for docs/12382. friendparty_force op start (both arms): a friend and a stranger move house through EA's own handler; on: no, then yes.
    // op go: the guest is put on the host's lot and EA's last step before a party runs. op end: the party's time is up. op ended: who is still there.
    // op again: a second party. op cut: the host is taken out as by a move. op read: verdict. op undo clears up. The answers are given here, no window opens.
    public static partial class Handlers
    {
        static void RegisterForceFriendParty() { Dispatcher.Register("friendparty_force", FpfRun); }

        const BindingFlags kFpfAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static Sim sFpfHost, sFpfGuest; static float sFpfLiking; static bool sFpfNew, sFpfOk; static Vector3 sFpfFrom; static NpcParty sFpfParty; static string sFpfSeen = "";
        static readonly List<Sim> sFpfNpcs = new List<Sim>(); static int[] sFpfAt = new int[7];
        delegate void FpfVoid();

        static object FpfLine(string s) { Dictionary<string, object> r = Util.Obj(); r["line"] = s; return r; }
        static object FpfFix(string name, params object[] args)
        {
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = a.GetType("Ts3Fixes.Fixes"); MethodInfo m = t == null ? null : t.GetMethod(name, kFpfAll);
                if (m != null) return m.Invoke(null, args);
            }
            throw new McpException("setup: no " + name + " in ts3fixes");
        }
        static int FpfCount(int i) { return ((int[])AppDomain.CurrentDomain.GetData("ts3fixes.counters"))[118991 + i] - sFpfAt[i]; }
        static NpcParty FpfParty() { foreach (Situation s in Situation.sAllSituations) if (s is NpcParty) return (NpcParty)s; return null; }

        // EA's own handler of the event, without telling the rest of the game.
        static void FpfMoved(Household h)
        {
            Type t = typeof(NpcParty).Assembly.GetType("Sims3.Gameplay.StoryProgression.Notifications");
            object o = t.GetField("sNotifications", kFpfAll).GetValue(null);
            if (o == null) throw new McpException("setup: EA's Notifications are not running");
            ((ProcessEventDelegate)Delegate.CreateDelegate(typeof(ProcessEventDelegate), o, t.GetMethod("OnFamilyMovedInToNewHouse", kFpfAll)))(new HouseholdUpdateEvent(EventTypeId.kFamilyMovedInToNewHouse, h)); // bind-ok: a delegate on EA's step
        }

        static int FpfTell(string handler, Event e)
        {
            Type t = typeof(NpcParty).Assembly.GetType("Sims3.Gameplay.StoryProgression.Notifications"); object o = t.GetField("sNotifications", kFpfAll).GetValue(null);
            FpfFix("FriendPartyWaiting", true);
            ((ProcessEventDelegate)Delegate.CreateDelegate(typeof(ProcessEventDelegate), o, t.GetMethod(handler, kFpfAll)))(e); // bind-ok: a delegate on EA's step
            return (int)FpfFix("FriendPartyWaiting", true);
        }

        // Wedding, baby and promotion through EA's own handlers, each with a household of the town that fits. The host is made a friend for the moment.
        static object FpfTriggers()
        {
            Sim guest = Sim.ActiveActor; int[] got = { -1, -1, -1 };
            foreach (Sim s in LotManager.Actors)
            {
                if (s == null || s.HasBeenDestroyed || !s.IsHuman || s.IsSelectable || !s.SimDescription.YoungAdultOrAbove || s.Service != null || s.LotHome == null || s.Household == null || s.Household.IsSpecialHousehold) continue;
                SimDescription d = s.SimDescription, child = null;
                foreach (SimDescription c in s.Household.SimDescriptions) if (c.IsHuman && c.Genealogy != null && d.Genealogy != null && c.Genealogy.Parents.Contains(d.Genealogy)) child = c;
                bool wed = got[0] < 0 && d.IsMarried && d.Partner != null && d.SimDescriptionId < d.Partner.SimDescriptionId, baby = got[1] < 0 && child != null, job = got[2] < 0 && s.Occupation != null;
                if (!wed && !baby && !job) continue;
                Relationship r = Relationship.Get(d, guest.SimDescription, false); bool made = r == null || r.CurrentLTR == LongTermRelationshipTypes.Stranger;
                if (!made) continue;
                r = Relationship.Get(d, guest.SimDescription, true); r.LTR.ForceChangeState(LongTermRelationshipTypes.Friend); r.LTR.SetLiking(60f);
                try
                {
                    if (wed) got[0] = FpfTell("OnMarriage", new SimDescriptionEvent(EventTypeId.kMarriage, d));
                    if (baby) got[1] = FpfTell("OnNewBaby", new SimDescriptionEvent(EventTypeId.kNewBaby, child));
                    if (job) got[2] = FpfTell("OnEventCareerPromotion", new CareerEvent(EventTypeId.kEventCareerPromotion, s.Occupation));
                }
                finally { r.LTR.ForceChangeState(LongTermRelationshipTypes.Stranger); r.LTR.SetLiking(0f); }
            }
            string l = "friendparty triggers (1 = heard, -1 = nobody in town fits): wedding " + got[0] + ", baby " + got[1] + ", promotion " + got[2];
            return FpfLine(l + "; " + (got[0] != 0 && got[1] != 0 && got[2] != 0 && got[0] + got[1] + got[2] > -3 ? "ok" : "BAD"));
        }

        // Save test: the pause is set, the game saved and loaded, the pause must still be there.
        static object FpfPause(bool set)
        {
            if (!set) { bool still = (bool)FpfFix("FriendPartyPause", null, null); return FpfLine("friendparty save (check): the pause is there " + still + "; " + (still ? "verdict: OK" : "BAD")); }
            Sim guest = Sim.ActiveActor; FpfFix("FriendPartyWaiting", true); bool before = (bool)FpfFix("FriendPartyPause", null, null);
            foreach (Sim s in LotManager.Actors)
                if (s != null && s.IsHuman && !s.IsSelectable && s.Service == null && s.LotHome != null && s.SimDescription.YoungAdultOrAbove)
                {
                    bool now = (bool)FpfFix("FriendPartyPause", guest.SimDescription, s.SimDescription);
                    return FpfLine("friendparty save (plant): pause before " + before + ", now " + now + "; " + (!before && now ? "verdict: OK" : "BAD"));
                }
            throw new McpException("setup: nobody in town");
        }

        static object FpfUndo()
        {
            NpcParty p = FpfParty(); if (p != null && p == sFpfParty) p.Exit();
            foreach (Sim g in sFpfNpcs) if (g != null && !g.HasBeenDestroyed && sFpfHost != null && g.LotCurrent == sFpfHost.LotHome) Sim.MakeSimGoHome(g, false);
            if (sFpfHost != null && !sFpfHost.HasBeenDestroyed && sFpfGuest != null && !sFpfGuest.HasBeenDestroyed)
            {
                Relationship r = Relationship.Get(sFpfHost, sFpfGuest, false);
                if (r != null) { if (sFpfNew) r.LTR.ForceChangeState(LongTermRelationshipTypes.Stranger); r.LTR.SetLiking(sFpfLiking); }
                if (sFpfGuest.LotCurrent == sFpfHost.LotHome) sFpfGuest.SetPosition(sFpfFrom);
            }
            FpfFix("FriendPartyWaiting", true);
            sFpfHost = sFpfGuest = null; sFpfParty = null; sFpfNpcs.Clear(); sFpfSeen = ""; sFpfOk = false;
            return FpfLine("undone");
        }

        static object FpfRun(Args a)
        {
            RequireLive();
            string op = a.Str("op", "start"); bool on = ModOn("friendparty") == true;
            if (op == "undo") return FpfUndo();
            if (op == "triggers") return FpfTriggers();
            if (op == "plant" || op == "check") return FpfPause(op == "plant");
            if (op == "start")
            {
                FpfUndo();
                for (int i = 0; i < 7; i++) { sFpfAt[i] = 0; sFpfAt[i] = FpfCount(i); }
                sFpfGuest = Sim.ActiveActor; sFpfFrom = sFpfGuest.Position;
                NpcParty old = FpfParty(); if (old != null) old.Exit();
                Household stranger = null; Sim host = null; SimDescription worker = null;
                foreach (Sim s in LotManager.Actors)
                {
                    if (s == null || s.HasBeenDestroyed || !s.IsHuman || s.IsSelectable || !s.SimDescription.YoungAdultOrAbove || s.Service != null || s.SimDescription.AssignedRole != null || s.LotHome == null || s.Household == null || s.Household.IsSpecialHousehold) continue;
                    if (worker == null && s.Occupation != null && s.Occupation.StartTime >= 0f && s.Occupation.ShouldBeAtWork()) { worker = s.SimDescription; continue; }
                    bool known = false; foreach (SimDescription d in s.Household.SimDescriptions) foreach (SimDescription g in Household.ActiveHousehold.SimDescriptions) { Relationship k = Relationship.Get(d, g, false); if (k != null && (k.AreFriends() || k.AreRomantic())) known = true; }
                    if (known) continue;
                    if (host == null && s.LotCurrent == s.LotHome && !s.IsSleeping && Party.GetPartyForSim(s) == null && !(bool)FpfFix("FriendPartyWorks", s.SimDescription, SimClock.CurrentTime())) host = s;
                    else if (host == null || s.Household != host.Household) stranger = s.Household;
                }
                if (host == null || stranger == null) throw new McpException("setup: no free townie at home, or no stranger");
                sFpfHost = host;
                Relationship r = Relationship.Get(host, sFpfGuest, false); sFpfNew = r == null || r.CurrentLTR == LongTermRelationshipTypes.Stranger; sFpfLiking = r == null ? 0f : r.CurrentLTRLiking;
                r = Relationship.Get(host, sFpfGuest, true); r.LTR.ForceChangeState(LongTermRelationshipTypes.Friend); r.LTR.SetLiking(60f);
                FpfMoved(stranger); int none = (int)FpfFix("FriendPartyWaiting", false) + FpfCount(0);
                FpfMoved(host.Household); int one = (int)FpfFix("FriendPartyWaiting", false);
                string work = worker == null ? "nobody at work to try" : "a Sim at work is refused " + FpfFix("FriendPartyWorks", worker, SimClock.CurrentTime());
                bool ok = none == 0 && !work.EndsWith("False");
                if (!on) return FpfLine("friendparty force (switch off): a friend moved, invitations " + one + "; stranger 0 is " + none + ", " + work + "; control " + (ok ? "ok" : "failed") + "; would " + FpfCount(0) + ", fixed " + FpfCount(1) + "; verdict: " + (ok && one == 0 && FpfCount(0) == 1 && FpfCount(1) == 0 ? "BROKEN" : "NOBUG"));
                string no = (string)FpfFix("FriendPartyTest", 2, true); bool empty = FpfParty() == null;
                FpfMoved(host.Household); string pause = (string)FpfFix("FriendPartyTest", 1, false);
                string yes = (string)FpfFix("FriendPartyTest", 1, true); sFpfParty = FpfParty();
                if (yes != "called, RespondPositively" && no == yes) throw new McpException("setup: no call: " + yes);
                sFpfOk = ok && one == 1 && no == "called, RespondNegatively" && empty && pause == "pause" && sFpfParty != null && sFpfParty.Host == host;
                sFpfSeen = "stranger " + none + ", " + work + ", no: " + no + " and no party " + empty + ", at once again: " + pause + ", yes: " + yes + ", party " + (sFpfParty != null) + "";
                return FpfLine("friendparty start: " + sFpfSeen + "; " + (sFpfOk ? "ok" : "BAD"));
            }
            if (op == "again")
            {
                if (FpfParty() != null) throw new McpException("setup: the first party is still on");
                FpfMoved(sFpfHost.Household); string yes = (string)FpfFix("FriendPartyTest", 1, true); sFpfParty = FpfParty();
                if (sFpfParty == null) throw new McpException("setup: no second party: " + yes);
                return FpfLine("friendparty again: " + yes);
            }
            if (sFpfParty == null) throw new McpException("setup: no party");
            Lot lot = sFpfHost.LotHome;
            if (op == "go")
            {
                Vector3 pos; if (!NpcParty.TryGetPositionForSim(sFpfGuest, lot, false, out pos)) throw new McpException("setup: no place on the host's lot");
                NpcParty.ForcePlaceSim(sFpfGuest, pos, sFpfGuest.ForwardVector, lot);
                Situation leaf = sFpfParty.GetLeaf(); MethodInfo m = leaf.GetType().GetMethod("DoPartyStartingSoon", kFpfAll);
                if (m == null) throw new McpException("setup: the party is at " + leaf.GetType().Name);
                ((FpfVoid)Delegate.CreateDelegate(typeof(FpfVoid), leaf, m))(); // bind-ok: a delegate on EA's step
                return FpfLine("friendparty go: ok");
            }
            if (op == "end" || op == "cut")
            {
                if (!(sFpfParty.GetLeaf() is NpcParty.Happening)) throw new McpException("setup: the party has not begun, it is at " + sFpfParty.GetLeaf().GetType().Name);
                sFpfNpcs.Clear(); foreach (Sim g in sFpfParty.Guests) if (!g.IsSelectable) sFpfNpcs.Add(g);
                if (sFpfNpcs.Count == 0) throw new McpException("setup: the party has no guest but the played one");
                if (op == "end") { typeof(NpcParty).GetField("mEndTime", kFpfAll).SetValue(sFpfParty, SimClock.CurrentTime()); return FpfLine("friendparty end: " + sFpfNpcs.Count + " guests, the time is up"); }
                sFpfParty.OnParticipantHomeLotChanged(sFpfHost);
            }
            int there = 0, going = 0;
            foreach (Sim g in sFpfNpcs)
            {
                if (g == null || g.HasBeenDestroyed || g.LotCurrent != lot) continue;
                bool order = false; foreach (Sims3.Gameplay.Interactions.InteractionInstance i in g.InteractionQueue.InteractionList) if (i != null && (i is GoHome || i.GetType().Name.IndexOf("Home") >= 0)) order = true;
                if (order) going++; else there++;
            }
            bool gone = FpfParty() != sFpfParty;
            bool good = there == 0 && gone;
            sFpfOk = sFpfOk && good; sFpfSeen += "; " + op + ": of " + sFpfNpcs.Count + " guests " + there + " stay, " + going + " on the way home, party over " + gone;
            if (op == "ended") return FpfLine("friendparty ended: " + sFpfSeen + "; " + (good ? "ok" : "BAD"));
            return FpfLine("friendparty force (switch on): " + sFpfSeen + "; sent home " + FpfCount(5) + ", would " + FpfCount(0) + ", fixed " + FpfCount(1) + ", errors " + FpfCount(2) + "; verdict: " + (sFpfOk && FpfCount(5) > 0 && FpfCount(1) == 2 && FpfCount(2) == 0 ? "FIXED" : "NOBUG"));
        }
    }
}
