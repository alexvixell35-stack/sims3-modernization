using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.UI.Controller;

namespace Ts3Agent
{
    // Forced repros invitecomeover-force, partyanimalguest-force (docs/12380). SIMULATED: "trigger" makes test Sims off the map, calls
    // EA's own private method on them and removes them, all in one call; nobody phones, walks or gives a party. "read" gives the
    // verdict line again.
    public static partial class Handlers
    {
        static void RegisterForceNpcVisits()
        {
            Dispatcher.Register("invitecomeover_force", ForceInviteComeOver);
            Dispatcher.Register("partyanimalguest_force", ForcePartyAnimalGuest);
        }

        static object ForceInviteComeOver(Args a) { RequireLive(); return NvsRun(a, "invitecomeover", 119921, a.Str("op", "read") == "homeless" ? (NvsBody)NvsHomeless : NvsInvites); }
        static object ForcePartyAnimalGuest(Args a) { RequireLive(); return NvsRun(a, "partyanimalguest", 119931, NvsParties); }

        const BindingFlags kNvsAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
        static readonly List<SimDescription> sNvsSims = new List<SimDescription>();
        static readonly Dictionary<string, string> sNvsLines = new Dictionary<string, string>();

        // What was measured, whether the control held, whether the fault shows and whether it is gone.
        delegate string NvsBody(out bool control, out bool good, out bool bad);

        // Counters: 'at' would, then fixed, then errors.
        static object NvsRun(Args a, string name, int at, NvsBody body)
        {
            string line;
            Dictionary<string, object> res = Util.Obj();
            if (a.Str("op", "read") == "read") { res["line"] = sNvsLines.TryGetValue(name, out line) ? line : name + " force: setup: no trigger ran"; return res; }
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 119945) throw new McpException("setup: ts3fixes counters missing or too short");
            bool on = NvsOn(name);
            int w0 = c[at], f0 = c[at + 1], e0 = c[at + 2];
            bool control, good, bad;
            string text;
            try { text = body(out control, out good, out bad); }
            finally { NvsUndo(); }
            int errors = c[at + 2] - e0;
            line = name + " force (switch " + (on ? "on" : "off") + "), simulated: " + text + "; control " + (control ? "ok" : "failed")
                + "; would " + (c[at] - w0) + ", fixed " + (c[at + 1] - f0) + ", errors " + errors
                + "; verdict: " + (!control || errors > 0 ? "BAD" : bad && !good ? "BROKEN" : good && !bad ? "FIXED" : "UNCLEAR");
            sNvsLines[name] = line;
            res["line"] = line;
            return res;
        }

        static bool NvsOn(string name)
        {
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = a.GetType("Ts3Fixes.Fixes", false);
                MethodInfo m = t == null ? null : t.GetMethod("ShortcutOn", kNvsAll);
                if (m != null) return (bool)m.Invoke(null, new object[] { name });
            }
            throw new McpException("setup: Ts3Fixes.Fixes.ShortcutOn not found");
        }

        static void NvsUndo()
        {
            foreach (SimDescription d in sNvsSims)
            {
                try { if (d.CreatedSim != null) { d.CreatedSim.InteractionQueue.CancelAllInteractions(); d.CreatedSim.Destroy(); } } catch (Exception) { }
                try { Relationship.RemoveSimDescriptionRelationships(d); } catch (Exception) { }
                try { if (d.Household != null) d.Household.Remove(d); } catch (Exception) { }
                try { d.Dispose(); } catch (Exception) { }
            }
            sNvsSims.Clear();
        }

        // A grown test Sim off the map, without traits, in a family of her own that has no lot.
        static Sim NvsMake()
        {
            SimUtils.SimCreationSpec s = new SimUtils.SimCreationSpec();
            s.Age = CASAgeGenderFlags.Adult; s.Gender = CASAgeGenderFlags.Female; s.GivenName = "Made" + sNvsSims.Count; s.FamilyName = "Nvs";
            SimDescription d = s.Instantiate(GameUtils.GetCurrentWorld(), (uint)OutfitCategories.Everyday);
            if (d == null) throw new McpException("setup: the game made no Sim");
            sNvsSims.Add(d);
            Household h = Household.Create();
            h.Name = "Nvs";
            h.Add(d);
            d.TraitManager.RemoveAllElements();
            Sim m = d.Instantiate(Vector3.OutOfWorld);
            if (m == null || m.InteractionQueue == null) throw new McpException("setup: the test Sim has no body");
            m.Autonomy.IncrementAutonomyDisabled();
            m.InteractionQueue.CancelAllInteractions();
            return m;
        }

        // Delegates, because Mono refuses MethodInfo.Invoke with a target on a method ts3fixes has swapped (tools/selftest/swapinvoke).
        delegate void NvsAnswerFn();
        delegate bool NvsComesFn(SimDescription guest, Sim host, float fMaxLTR, bool bHostIsLegendary);

        // ---- invitecomeover ----

        // A grown townsperson who is at home now and whose house takes a visit from 'guest' when it is ordered directly.
        static SimDescription NvsCaller(Sim guest)
        {
            int homes = 0;
            foreach (Household h in Household.sHouseholdList)
            {
                if (h == null || h.IsActive || h.IsSpecialHousehold || h.LotHome == null || h.LotHome.IsWorldLot || !h.LotHome.IsResidentialLot) continue;
                foreach (Sim s in h.Sims)
                {
                    if (s == null || !s.IsHuman || !s.IsAtHome || !s.SimDescription.YoungAdultOrAbove) continue;
                    homes++;
                    if (guest.InteractionQueue.Add(NvsVisit(guest, h.LotHome))) { guest.InteractionQueue.CancelAllInteractions(); return s.SimDescription; }
                    break;
                }
            }
            throw new McpException("setup: no townsperson is at home in a house that takes visits now (" + homes + " asked)");
        }

        static InteractionInstance NvsVisit(Sim guest, Lot home)
        {
            return VisitLot.Singleton.CreateInstance(home, guest, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }

        // 'caller' has asked 'me' to hang out and got this answer: EA's step after the call. Gives back the number of visits to his home
        // in her queue; last: the visit stands at the end, is the player's own kind of order and can be cancelled.
        static int NvsAnswer(Sim me, SimDescription caller, bool yes, out bool last)
        {
            NvsInvite(me, caller, yes);
            int n = 0;
            last = false;
            foreach (InteractionInstance i in me.InteractionQueue.InteractionList)
            {
                last = false;
                if (!(i is VisitLot) || i.Target != caller.Household.LotHome) continue;
                n++;
                last = !i.Autonomous && i.CancellableByPlayer && i.GetPriority().Level == InteractionPriorityLevel.UserDirected;
            }
            return n;
        }

        static string NvsInvites(out bool control, out bool good, out bool bad)
        {
            FieldInfo from = typeof(VisitSituation).GetField("kStartUnacceptableVisitTime", kNvsAll), to = typeof(VisitSituation).GetField("kEndUnacceptableVisitTime", kNvsAll);
            if (from == null || to == null) throw new McpException("setup: EA's visiting hours not found");
            object was = from.GetValue(null), wasTo = to.GetValue(null);
            float now = SimClock.HoursPassedOfDay;
            from.SetValue(null, (now + 2f) % 24f); to.SetValue(null, (now + 3f) % 24f);  // it is visiting time, for this call only
            try
            {
                Sim yes = NvsMake(), no = NvsMake(), busy = NvsMake();
                SimDescription caller = NvsCaller(no);
                bool last, x, end;
                int n = NvsAnswer(yes, caller, true, out last);
                int refused = NvsAnswer(no, caller, false, out x);
                busy.InteractionQueue.Add(NvsVisit(busy, caller.Household.LotHome));  // a visit is already ordered (what simler90's core does)
                int twice = NvsAnswer(busy, caller, true, out end);
                control = refused == 0 && twice == 1;
                good = n == 1 && last; bad = n == 0;
                return "a friend at home calls, the answer is \"I'll Come Over\": visits in the queue " + n + (n > 0 ? last ? ", at the end, can be cancelled" : ", WRONG place or kind" : "")
                    + "; after \"No Thanks\" " + refused + "; with this visit already ordered " + twice + "; EA's queue takes the visit when it is ordered directly";
            }
            finally { from.SetValue(null, was); to.SetValue(null, wasTo); }
        }

        // A townsperson without a home and without a body, on good terms.
        static SimDescription NvsNoBody(Sim friend)
        {
            SimUtils.SimCreationSpec s = new SimUtils.SimCreationSpec();
            s.Age = CASAgeGenderFlags.Adult; s.Gender = CASAgeGenderFlags.Male; s.GivenName = "Made" + sNvsSims.Count; s.FamilyName = "Nvs";
            SimDescription d = s.Instantiate(GameUtils.GetCurrentWorld(), (uint)OutfitCategories.Everyday);
            if (d == null) throw new McpException("setup: the game made no Sim");
            sNvsSims.Add(d);
            Household h = Household.Create();
            h.Name = "Nvs";
            h.Add(d);
            d.TraitManager.RemoveAllElements();
            Relationship.Get(friend.SimDescription, d, true).LTR.SetLiking(60f);
            if (d.CreatedSim != null || h.LotHome != null) throw new McpException("setup: the caller has a body " + (d.CreatedSim != null) + ", a home " + (h.LotHome != null));
            return d;
        }

        // The number of EA's visits to the player's home that this caller has in his queue; -1: no body.
        static int NvsComing(SimDescription d, Lot home)
        {
            if (d.CreatedSim == null) return -1;
            int n = 0;
            foreach (InteractionInstance i in d.CreatedSim.InteractionQueue.InteractionList) if (i is VisitLot && i.Target == home) n++;
            return n;
        }

        // EA's own test of the visit, before any call: a house where nobody is at home, or a closed celebrity house, says nothing about the fix.
        static void NvsHouseOpen(Sim guest, Sim me)
        {
            if (me.LotHome.IsBaseCampLotType) throw new McpException("setup: the selected Sim lives on a base camp, which takes no VisitLot");
            InteractionInstanceParameters p = new InteractionInstanceParameters(new InteractionObjectPair(VisitLot.Singleton, me.LotHome), guest,
                new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            GreyedOutTooltipCallback why = null;
            InteractionTestResult r = VisitLot.Singleton.Test(ref p, ref why);
            if (!IUtil.IsPass(r)) throw new McpException("setup: the home of the selected Sim takes no visit now (" + r + (why == null ? "" : ", " + why())
                + "), selected Sim at home " + me.IsAtHome + ", people on the lot " + me.LotHome.GetSimsCount());
        }

        static string NvsHomeless(out bool control, out bool good, out bool bad)
        {
            FieldInfo from = typeof(VisitSituation).GetField("kStartUnacceptableVisitTime", kNvsAll), to = typeof(VisitSituation).GetField("kEndUnacceptableVisitTime", kNvsAll);
            if (from == null || to == null) throw new McpException("setup: EA's visiting hours not found");
            Sim me = PlumbBob.SelectedActor;
            if (me == null || me.LotHome == null) throw new McpException("setup: no selected Sim with a home");
            object was = from.GetValue(null), wasTo = to.GetValue(null);
            float now = SimClock.HoursPassedOfDay;
            from.SetValue(null, (now + 2f) % 24f); to.SetValue(null, (now + 3f) % 24f);  // it is visiting time, for this call only
            try
            {
                SimDescription yes = NvsNoBody(me), no = NvsNoBody(me), body = NvsNoBody(me);
                Sim b = body.Instantiate(me.LotHome);  // EA's own case: he has a body, EA queues the visit, and no second one may come
                if (b == null) throw new McpException("setup: the third caller got no body");
                NvsHouseOpen(b, me);
                NvsInvite(me, yes, true);
                NvsInvite(me, no, false);
                NvsInvite(me, body, true);
                int n = NvsComing(yes, me.LotHome), refused = NvsComing(no, me.LotHome), own = NvsComing(body, me.LotHome);
                control = refused == -1 && own == 1;
                good = n == 1; bad = n == -1;
                return "a caller without a home and without a body, the answer is yes: has a body " + (n >= 0) + ", visits to the player's home " + Math.Max(n, 0)
                    + "; after \"No Thanks\" a body " + (refused >= 0) + "; a homeless caller who has a body, EA's own visit " + own;
            }
            finally { from.SetValue(null, was); to.SetValue(null, wasTo); }
        }

        // EA's step after the call, with this answer.
        static void NvsInvite(Sim me, SimDescription caller, bool yes)
        {
            Type t = typeof(Phone).GetNestedType("RandomInvitationCall", kNvsAll);
            if (t == null) throw new McpException("setup: RandomInvitationCall not found");
            object call = Activator.CreateInstance(t, kNvsAll, null, new object[] { me, caller }, null);
            t.GetField("mbInvitationAccepted", kNvsAll).SetValue(call, yes);
            MethodInfo m = t.GetMethod("OnAnswered", kNvsAll | BindingFlags.DeclaredOnly);
            ((NvsAnswerFn)Delegate.CreateDelegate(typeof(NvsAnswerFn), call, m))();  // bind-ok: on its own sealed-in-use class, no subclass exists
        }

        // ---- partyanimalguest ----

        // How many of 200 invitations of 'host' this new guest accepts.
        static int NvsAccepts(Sim host, bool partyAnimal, LongTermRelationshipTypes t, float liking)
        {
            Sim guest = NvsMake();
            if (partyAnimal && !guest.TraitManager.AddElement(TraitNames.PartyAnimal)) throw new McpException("setup: no Party Animal trait");
            Relationship r = Relationship.Get(host, guest, true);
            r.LTR.ForceChangeState(t);
            typeof(LongTermRelationship).GetField("mLiking", kNvsAll).SetValue(r.LTR, liking);
            if (r.LTR.CurrentLTR != t || r.LTR.Liking != liking) throw new McpException("setup: the relationship did not become " + t);
            Phone.CallThrowParty call = (Phone.CallThrowParty)Activator.CreateInstance(typeof(Phone.CallThrowParty), true);
            MethodInfo m = typeof(Phone.CallThrowParty).GetMethod("WillSimComeToParty", kNvsAll);
            if (m == null) throw new McpException("setup: WillSimComeToParty not found");
            NvsComesFn comes = (NvsComesFn)Delegate.CreateDelegate(typeof(NvsComesFn), call, m);  // bind-ok: private, not virtual, on its own class
            float max = LTRData.Get(LongTermRelationshipTypes.Friend).Liking - 1;  // as EA passes it
            int n = 0;
            for (int i = 0; i < 200; i++) if (comes(guest.SimDescription, host, max, false)) n++;
            return n;
        }

        static string NvsParties(out bool control, out bool good, out bool bad)
        {
            Sim host = NvsMake();
            int fan = NvsAccepts(host, true, LongTermRelationshipTypes.Acquaintance, -15f), plain = NvsAccepts(host, false, LongTermRelationshipTypes.Acquaintance, -15f);
            int cold = NvsAccepts(host, true, LongTermRelationshipTypes.Disliked, -22f), friend = NvsAccepts(host, false, LongTermRelationshipTypes.Friend, 50f);
            control = plain < 200 && plain > 0 && cold < 200 && cold > 0 && friend == 200;
            good = fan == 200; bad = fan < 200;
            return "200 invitations each, accepted: a Party Animal who knows the host and likes her a little less than neutral " + fan + "; the same without the trait " + plain
                + "; a Party Animal who dislikes her " + cold + "; a friend " + friend;
        }
    }
}
