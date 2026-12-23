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
        static void RegisterForceFriendParty() { Dispatcher.Register("friendparty_force", FptyRun); }

        const BindingFlags kFptyAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static Sim sFptyHost, sFptyGuest; static float sFptyLiking; static bool sFptyNew, sFptyOk; static Vector3 sFptyFrom; static NpcParty sFptyParty; static string sFptySeen = "";
        static readonly List<Sim> sFptyNpcs = new List<Sim>(); static int[] sFptyAt = new int[7];
        delegate void FptyVoid();

        static object FptyLine(string s) { Dictionary<string, object> r = Util.Obj(); r["line"] = s; return r; }
        static object FptyFix(string name, params object[] args)
        {
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = a.GetType("Ts3Fixes.Fixes"); MethodInfo m = t == null ? null : t.GetMethod(name, kFptyAll);
                if (m != null) return m.Invoke(null, args);
            }
            throw new McpException("setup: no " + name + " in ts3fixes");
        }
        static int FptyCount(int i) { return ((int[])AppDomain.CurrentDomain.GetData("ts3fixes.counters"))[118991 + i] - sFptyAt[i]; }
        static NpcParty FptyParty() { foreach (Situation s in Situation.sAllSituations) if (s is NpcParty) return (NpcParty)s; return null; }

        // EA's own handler of the event, without telling the rest of the game.
        static void FptyMoved(Household h)
        {
            Type t = typeof(NpcParty).Assembly.GetType("Sims3.Gameplay.StoryProgression.Notifications");
            object o = t.GetField("sNotifications", kFptyAll).GetValue(null);
            if (o == null) throw new McpException("setup: EA's Notifications are not running");
            ((ProcessEventDelegate)Delegate.CreateDelegate(typeof(ProcessEventDelegate), o, t.GetMethod("OnFamilyMovedInToNewHouse", kFptyAll)))(new HouseholdUpdateEvent(EventTypeId.kFamilyMovedInToNewHouse, h)); // bind-ok: a delegate on EA's step
        }

        static int FptyTell(string handler, Event e)
        {
            Type t = typeof(NpcParty).Assembly.GetType("Sims3.Gameplay.StoryProgression.Notifications"); object o = t.GetField("sNotifications", kFptyAll).GetValue(null);
            FptyFix("FriendPartyWaiting", true);
            ((ProcessEventDelegate)Delegate.CreateDelegate(typeof(ProcessEventDelegate), o, t.GetMethod(handler, kFptyAll)))(e); // bind-ok: a delegate on EA's step
            return (int)FptyFix("FriendPartyWaiting", true);
        }

        // Wedding, baby and promotion through EA's own handlers, each with a household of the town that fits. The host is made a friend for the moment.
        static object FptyTriggers()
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
                    if (wed) got[0] = FptyTell("OnMarriage", new SimDescriptionEvent(EventTypeId.kMarriage, d));
                    if (baby) got[1] = FptyTell("OnNewBaby", new SimDescriptionEvent(EventTypeId.kNewBaby, child));
                    if (job) got[2] = FptyTell("OnEventCareerPromotion", new CareerEvent(EventTypeId.kEventCareerPromotion, s.Occupation));
                }
                finally { r.LTR.ForceChangeState(LongTermRelationshipTypes.Stranger); r.LTR.SetLiking(0f); }
            }
            string l = "friendparty triggers (1 = heard, -1 = nobody in town fits): wedding " + got[0] + ", baby " + got[1] + ", promotion " + got[2];
            return FptyLine(l + "; " + (got[0] != 0 && got[1] != 0 && got[2] != 0 && got[0] + got[1] + got[2] > -3 ? "ok" : "BAD"));
        }

        // Save test: the pause is set, the game saved and loaded, the pause must still be there.
        static object FptyPause(bool set)
        {
            if (!set) { bool still = (bool)FptyFix("FriendPartyPause", null, null); return FptyLine("friendparty save (check): the pause is there " + still + "; " + (still ? "verdict: OK" : "BAD")); }
            Sim guest = Sim.ActiveActor; FptyFix("FriendPartyWaiting", true); bool before = (bool)FptyFix("FriendPartyPause", null, null);
            foreach (Sim s in LotManager.Actors)
                if (s != null && s.IsHuman && !s.IsSelectable && s.Service == null && s.LotHome != null && s.SimDescription.YoungAdultOrAbove)
                {
                    // only a friend ever calls, and EA drops every pair of strangers at load (Sim.OnLoad)
                    Relationship r = Relationship.Get(guest, s, true);
                    sFptyGuest = guest; sFptyHost = s; sFptyFrom = guest.Position; sFptyLiking = r.CurrentLTRLiking; sFptyNew = r.CurrentLTR == LongTermRelationshipTypes.Stranger;
                    if (sFptyNew) { r.LTR.ForceChangeState(LongTermRelationshipTypes.Friend); r.LTR.SetLiking(60f); }
                    bool now = (bool)FptyFix("FriendPartyPause", guest.SimDescription, s.SimDescription);
                    return FptyLine("friendparty save (plant): pause before " + before + ", now " + now + "; " + (!before && now ? "verdict: OK" : "BAD"));
                }
            throw new McpException("setup: nobody in town");
        }

        static object FptyUndo()
        {
            NpcParty p = FptyParty(); if (p != null && p == sFptyParty) p.Exit();
            foreach (Sim g in sFptyNpcs) if (g != null && !g.HasBeenDestroyed && sFptyHost != null && g.LotCurrent == sFptyHost.LotHome) Sim.MakeSimGoHome(g, false);
            if (sFptyHost != null && !sFptyHost.HasBeenDestroyed && sFptyGuest != null && !sFptyGuest.HasBeenDestroyed)
            {
                Relationship r = Relationship.Get(sFptyHost, sFptyGuest, false);
                if (r != null) { if (sFptyNew) r.LTR.ForceChangeState(LongTermRelationshipTypes.Stranger); r.LTR.SetLiking(sFptyLiking); }
                if (sFptyGuest.LotCurrent == sFptyHost.LotHome) sFptyGuest.SetPosition(sFptyFrom);
            }
            FptyFix("FriendPartyWaiting", true);
            sFptyHost = sFptyGuest = null; sFptyParty = null; sFptyNpcs.Clear(); sFptySeen = ""; sFptyOk = false;
            return FptyLine("undone");
        }

        static object FptyRun(Args a)
        {
            RequireLive();
            string op = a.Str("op", "start"); bool on = ModOn("friendparty") == true;
            if (op == "undo") return FptyUndo();
            if (op == "triggers") return FptyTriggers();
            if (op == "plant" || op == "check") return FptyPause(op == "plant");
            if (op == "start")
            {
                FptyUndo();
                for (int i = 0; i < 7; i++) { sFptyAt[i] = 0; sFptyAt[i] = FptyCount(i); }
                // the fix asks host and guest about the hours of the party, which begins an hour and a half after the call (kFpyNotice)
                DateAndTime begins = SimClock.Add(SimClock.CurrentTime(), TimeUnit.Hours, 1.5f);
                sFptyGuest = Sim.ActiveActor;
                if (on)
                {
                    sFptyGuest = null;
                    foreach (Sim g in Household.ActiveHousehold.Sims) if (g != null && (sFptyGuest == null || g == Sim.ActiveActor) && (bool)FptyFix("FpyGuestFree", g.SimDescription, begins)) sFptyGuest = g;
                    if (sFptyGuest == null) throw new McpException("setup: nobody of the household is free for a party (asleep, at work soon, or no phone)");
                }
                sFptyFrom = sFptyGuest.Position;
                NpcParty old = FptyParty(); if (old != null) old.Exit();
                Household stranger = null; Sim host = null; SimDescription worker = null;
                foreach (Sim s in LotManager.Actors)
                {
                    if (s == null || s.HasBeenDestroyed || !s.IsHuman || s.IsSelectable || !s.SimDescription.YoungAdultOrAbove || s.Service != null || s.SimDescription.AssignedRole != null || s.LotHome == null || s.Household == null || s.Household.IsSpecialHousehold) continue;
                    if (worker == null && s.Occupation != null && s.Occupation.StartTime >= 0f && s.Occupation.ShouldBeAtWork()) { worker = s.SimDescription; continue; }
                    bool known = false; foreach (SimDescription d in s.Household.SimDescriptions) foreach (SimDescription g in Household.ActiveHousehold.SimDescriptions) { Relationship k = Relationship.Get(d, g, false); if (k != null && (k.AreFriends() || k.AreRomantic())) known = true; }
                    if (known) continue;
                    if (host == null && s.LotCurrent == s.LotHome && !s.IsSleeping && Party.GetPartyForSim(s) == null && (bool)FptyFix("FpyHostFree", s.SimDescription, begins)) host = s;
                    else if (host == null || s.Household != host.Household) stranger = s.Household;
                }
                if (host == null || stranger == null) throw new McpException("setup: no free townie at home, or no stranger");
                sFptyHost = host;
                Relationship r = Relationship.Get(host, sFptyGuest, false); sFptyNew = r == null || r.CurrentLTR == LongTermRelationshipTypes.Stranger; sFptyLiking = r == null ? 0f : r.CurrentLTRLiking;
                r = Relationship.Get(host, sFptyGuest, true); r.LTR.ForceChangeState(LongTermRelationshipTypes.Friend); r.LTR.SetLiking(60f);
                FptyMoved(stranger); int none = (int)FptyFix("FriendPartyWaiting", false) + FptyCount(0);
                FptyMoved(host.Household); int one = (int)FptyFix("FriendPartyWaiting", false);
                string work = worker == null ? "nobody at work to try" : "a Sim at work is refused " + FptyFix("FriendPartyWorks", worker, SimClock.CurrentTime());
                bool ok = none == 0 && !work.EndsWith("False");
                if (!on) return FptyLine("friendparty force (switch off): a friend moved, invitations " + one + "; stranger 0 is " + none + ", " + work + "; control " + (ok ? "ok" : "failed") + "; would " + FptyCount(0) + ", fixed " + FptyCount(1) + "; verdict: " + (ok && one == 0 && FptyCount(0) == 1 && FptyCount(1) == 0 ? "BROKEN" : "NOBUG"));
                string no = (string)FptyFix("FriendPartyTest", 2, true); bool empty = FptyParty() == null;
                FptyMoved(host.Household); string pause = (string)FptyFix("FriendPartyTest", 1, false);
                string yes = (string)FptyFix("FriendPartyTest", 1, true); sFptyParty = FptyParty();
                if (yes != "called, RespondPositively" && no == yes) throw new McpException("setup: no call: " + yes);
                sFptyOk = ok && one == 1 && no == "called, RespondNegatively" && empty && pause == "pause" && sFptyParty != null && sFptyParty.Host == host;
                sFptySeen = "stranger " + none + ", " + work + ", no: " + no + " and no party " + empty + ", at once again: " + pause + ", yes: " + yes + ", party " + (sFptyParty != null) + "";
                return FptyLine("friendparty start: " + sFptySeen + "; " + (sFptyOk ? "ok" : "BAD"));
            }
            if (op == "again")
            {
                if (FptyParty() != null) throw new McpException("setup: the first party is still on");
                FptyMoved(sFptyHost.Household); string yes = (string)FptyFix("FriendPartyTest", 1, true); sFptyParty = FptyParty();
                if (sFptyParty == null) throw new McpException("setup: no second party: " + yes);
                return FptyLine("friendparty again: " + yes);
            }
            if (sFptyParty == null) throw new McpException("setup: no party");
            Lot lot = sFptyHost.LotHome;
            if (op == "go")
            {
                Vector3 pos; if (!NpcParty.TryGetPositionForSim(sFptyGuest, lot, false, out pos)) throw new McpException("setup: no place on the host's lot");
                NpcParty.ForcePlaceSim(sFptyGuest, pos, sFptyGuest.ForwardVector, lot);
                Situation leaf = sFptyParty.GetLeaf(); MethodInfo m = leaf.GetType().GetMethod("DoPartyStartingSoon", kFptyAll);
                if (m == null) throw new McpException("setup: the party is at " + leaf.GetType().Name);
                ((FptyVoid)Delegate.CreateDelegate(typeof(FptyVoid), leaf, m))(); // bind-ok: a delegate on EA's step
                return FptyLine("friendparty go: ok");
            }
            if (op == "end" || op == "cut")
            {
                if (!(sFptyParty.GetLeaf() is NpcParty.Happening)) throw new McpException("setup: the party has not begun, it is at " + sFptyParty.GetLeaf().GetType().Name);
                sFptyNpcs.Clear(); foreach (Sim g in sFptyParty.Guests) if (!g.IsSelectable) sFptyNpcs.Add(g);
                if (sFptyNpcs.Count == 0) throw new McpException("setup: the party has no guest but the played one");
                if (op == "end") { typeof(NpcParty).GetField("mEndTime", kFptyAll).SetValue(sFptyParty, SimClock.CurrentTime()); return FptyLine("friendparty end: " + sFptyNpcs.Count + " guests, the time is up"); }
                sFptyParty.OnParticipantHomeLotChanged(sFptyHost);
            }
            int there = 0, going = 0;
            foreach (Sim g in sFptyNpcs)
            {
                if (g == null || g.HasBeenDestroyed || g.LotCurrent != lot) continue;
                bool order = false; foreach (Sims3.Gameplay.Interactions.InteractionInstance i in g.InteractionQueue.InteractionList) if (i != null && (i is GoHome || i.GetType().Name.IndexOf("Home") >= 0)) order = true;
                if (order) going++; else there++;
            }
            bool gone = FptyParty() != sFptyParty;
            bool good = there == 0 && gone;
            sFptyOk = sFptyOk && good; sFptySeen += "; " + op + ": of " + sFptyNpcs.Count + " guests " + there + " stay, " + going + " on the way home, party over " + gone;
            if (op == "ended") return FptyLine("friendparty ended: " + sFptySeen + "; " + (good ? "ok" : "BAD"));
            return FptyLine("friendparty force (switch on): " + sFptySeen + "; sent home " + FptyCount(5) + ", would " + FptyCount(0) + ", fixed " + FptyCount(1) + ", errors " + FptyCount(2) + "; verdict: " + (sFptyOk && FptyCount(5) > 0 && FptyCount(1) == 2 && FptyCount(2) == 0 ? "FIXED" : "NOBUG"));
        }
    }
}
