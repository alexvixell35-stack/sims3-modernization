using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Controllers;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.Gameplay.Socializing;
using Sims3.SimIFace;
using Sims3.UI.Controller;

namespace Ts3Agent
{
    // Forced repros jealousdate-* (docs/12475). jealousdate_force {op: date | swap | pda | text}: EA's own method is called on a case made for the call.
    // One command, everything is put back by it. No walk, no order that runs, no Sim is named.
    public static partial class Handlers
    {
        const BindingFlags kJldAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
        delegate void JldRunFn();
        delegate bool JldAskFn();
        delegate float JldChanceFn(SimDescription cheater, SimDescription partner);
        delegate void JldPdaFn(Sim audience, SimDescription a, bool withA, SimDescription b, bool withB);

        static void RegisterForceJealousDate() { Dispatcher.Register("jealousdate_force", JldRun); }

        static FieldInfo JldField(Type t, string name)
        {
            for (Type u = t; u != null; u = u.BaseType) { FieldInfo f = u.GetField(name, kJldAll); if (f != null) return f; }
            throw new McpException("setup: no field " + t.Name + "." + name);
        }

        static Delegate JldBind(Type d, object target, Type t, string name)
        {
            MethodInfo m = t.GetMethod(name, kJldAll);
            if (m == null) throw new McpException("setup: no method " + t.Name + "." + name);
            return target == null ? Delegate.CreateDelegate(d, m) : Delegate.CreateDelegate(d, target, m);  // bind-ok: with the object given
        }

        static object JldRun(Args a)
        {
            RequireLive();
            string op = a.Str("op", "");
            Dictionary<string, object> res = Util.Obj();
            if (op == "undo") { res["line"] = "nothing left to undo: each test puts everything back itself"; return res; }
            string line = op == "date" ? JldDate() : op == "swap" ? JldSwap() : op == "pda" ? JldPda() : op == "text" ? JldText() : null;
            if (line == null) throw new McpException("setup: op date | swap | pda | text | undo");
            res["line"] = line;
            return res;
        }

        static string JldLine(string sw, string seen, bool control, bool broken, bool mended)
        {
            bool on = ModOn(sw) == true;
            return sw + " (switch " + (on ? "on" : "off") + "): " + seen + "; control " + (control ? "ok" : "failed") + "; verdict: "
                + (!control ? "BAD" : !on && broken ? "BROKEN" : on && mended ? "FIXED" : "NOBUG");
        }

        // Neighbours who are in the world. For the date also those with a role or a service.
        static List<Sim> JldNeighbours(bool plain)
        {
            List<Sim> l = new List<Sim>();
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (s != null && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && !s.IsSelectable && s.SimDescription.YoungAdultOrAbove && !s.SimDescription.IsRobot && !s.SimDescription.IsDead
                    && s.Household != null && (!plain || !s.Household.IsSpecialHousehold) && s.BuffManager != null && s.TraitManager != null && s.LotCurrent != null) l.Add(s);
            return l;
        }

        // ---- date: the day's date alarm of an admirer who is at work, and of one who is free. The phone service is away meanwhile: nothing rings.
        static bool JldPhones(Sim caller, Sim played, out bool valid)
        {
            Relationship r = Relationship.Get(caller.SimDescription, played.SimDescription, false);
            bool made = r == null;
            if (made) r = Relationship.Get(caller.SimDescription, played.SimDescription, true);
            if (r == null) throw new McpException("setup: no relationship could be made");
            Type t = typeof(AttractionNPCBehaviorController);
            FieldInfo service = JldField(typeof(PhoneService), "sPhoneService"), next = JldField(typeof(PhoneCall), "sNextCallId"), chance = JldField(t, "kAttractionPhoneCallChance");
            object wasService = service.GetValue(null), wasChance = chance.GetValue(null);
            AttractionNPCBehaviorController was = r.AttractionNPCController, own = new AttractionNPCBehaviorController(r);
            try
            {
                r.AttractionNPCController = own;
                valid = ((JldAskFn)JldBind(typeof(JldAskFn), own, t, "IsValidRelationship"))();
                service.SetValue(null, null);
                chance.SetValue(null, 100f);
                uint before = (uint)next.GetValue(null);
                ((JldRunFn)JldBind(typeof(JldRunFn), own, t, "AttractionDateAlarm"))();
                return (uint)next.GetValue(null) != before;
            }
            finally
            {
                service.SetValue(null, wasService);
                chance.SetValue(null, wasChance);
                own.Dispose();
                r.AttractionNPCController = was;
                if (made) Relationship.RemoveRelationship(r);
            }
        }

        static string JldDate()
        {
            Sim played = Sim.ActiveActor;
            if (played == null || !played.SimDescription.YoungAdultOrAbove || played.LotCurrent == null) throw new McpException("setup: the played Sim must be a grown-up in the world");
            string[] names = { "kHourItsTooEarlyToCall", "kHourItsOkayToCall", "kHourItsTooLateToCall" };
            object[] was = new object[3];
            for (int i = 0; i < 3; i++) was[i] = JldField(typeof(PhoneService), names[i]).GetValue(null);
            try
            {
                // Every hour is one to phone at, so that only work decides.
                for (int i = 0; i < 3; i++) JldField(typeof(PhoneService), names[i]).SetValue(null, i == 2 ? 24 : 0);
                Sim busy = null, free = null;
                foreach (Sim s in JldNeighbours(false))
                {
                    if (s.LotCurrent == played.LotCurrent) continue;
                    int hours; float hit;
                    Phone.Call.SimAvailability a = Phone.Call.IsSimAvailableForCall(s.SimDescription, out hours, out hit);
                    if (a == Phone.Call.SimAvailability.AtWork) { if (busy == null) busy = s; }
                    else if (a == Phone.Call.SimAvailability.Available && free == null && !s.Household.IsSpecialHousehold) free = s;
                }
                if (busy == null || free == null) throw new McpException("setup: no neighbour " + (busy == null ? "at work, in a role or on service duty" : "with time") + " in the world");
                bool okBusy, okFree;
                bool work = JldPhones(busy, played, out okBusy), idle = JldPhones(free, played, out okFree);
                if (!okBusy || !okFree) throw new McpException("setup: the game refuses the made admirer (" + okBusy + ", " + okFree + ")");
                return JldLine("datecallatwork", "phones for a date: the one at work " + work + ", the one with time " + idle, idle, work, !work);
            }
            finally { for (int i = 0; i < 3; i++) JldField(typeof(PhoneService), names[i]).SetValue(null, was[i]); }
        }

        // ---- swap: EA's registration of the listener that lets a couple accuse each other, for a couple in which only A cheats -------------------
        static bool JldListens(object state, JldRunFn drop, JldRunFn register)
        {
            drop();
            register();
            return JldField(state.GetType(), "mSimAChangedLotListener").GetValue(state) != null;
        }

        static void JldGive(SimDescription d) { if (!d.TraitManager.AddElement(TraitNames.NoJealousy) || !d.TraitManager.HasElement(TraitNames.NoJealousy)) throw new McpException("setup: the reward No Jealousy could not be given"); }

        static bool JldNeutral(SimDescription d) { return !d.TraitManager.HasElement(TraitNames.NoJealousy) && !d.TraitManager.HasElement(TraitNames.StoneHearted); }

        static string JldSwap()
        {
            Relationship r = null;
            foreach (Sim s in JldNeighbours(true))
            {
                Sim p = s.Partner == null ? null : s.Partner.CreatedSim;
                if (p == null || p.HasBeenDestroyed || p.IsSelectable || !JldNeutral(s.SimDescription) || !JldNeutral(p.SimDescription)) continue;
                Relationship q = Relationship.Get(s, p, false);
                if (q != null && q.AreRomantic()) { r = q; break; }
            }
            if (r == null) throw new McpException("setup: no couple of neighbours in the world");
            Type t = typeof(RomanceVisibilityState);
            FieldInfo hold = JldField(typeof(Relationship), "RomanceVisibilityState"), ab = JldField(t, "mSimAToSimB"), ba = JldField(t, "mSimBToSimA"), flags = JldField(t, "mFlagField");
            object state = hold.GetValue(r);
            if (state == null) throw new McpException("setup: the couple has no romance state");
            SimDescription a = r.SimDescriptionA, b = r.SimDescriptionB;
            object wasAb = ab.GetValue(state), wasBa = ba.GetValue(state), wasFlags = flags.GetValue(state);
            JldRunFn drop = (JldRunFn)JldBind(typeof(JldRunFn), state, t, "UnRegisterToAccuseCheatingSim"), register = (JldRunFn)JldBind(typeof(JldRunFn), state, t, "RegisterToAccuseCheatingSim");
            JldChanceFn chance = (JldChanceFn)JldBind(typeof(JldChanceFn), null, t, "GetChanceOfAccusing");
            try
            {
                ab.SetValue(state, RomanceVisibilityStateType.Cheating); ba.SetValue(state, RomanceVisibilityStateType.Virtuous);
                bool plain = JldListens(state, drop, register);
                JldGive(a);
                bool cheater = JldListens(state, drop, register);
                float odds = chance(a, b);
                a.TraitManager.RemoveElement(TraitNames.NoJealousy);
                JldGive(b);
                bool partner = JldListens(state, drop, register);
                b.TraitManager.RemoveElement(TraitNames.NoJealousy);
                bool again = JldListens(state, drop, register);
                return JldLine("accusetraitswap", "A cheats, accusation armed: nobody has No Jealousy " + plain + ", only the cheater " + cheater + " (chance " + odds.ToString("0.00") + "), only the partner " + partner,
                    plain && again, cheater && !partner, !cheater && partner && odds == 0f);
            }
            finally
            {
                a.TraitManager.RemoveElement(TraitNames.NoJealousy); b.TraitManager.RemoveElement(TraitNames.NoJealousy);  // neither had it before
                ab.SetValue(state, wasAb); ba.SetValue(state, wasBa); flags.SetValue(state, wasFlags);
                drop(); register();
            }
        }

        // ---- pda: EA's second look at a kiss between A and B, with a watcher who loves both --------------------------------------------------------
        // EA drops the order to accuse unless the watcher has a romance with the accused and the accused has a second one. So all
        // three are in love with each other for the call: only the two fields EA reads are set, nobody gets a partner, a moodlet or a listener.
        class JldLove
        {
            readonly Relationship mR;
            readonly bool mMade;
            readonly object mWasState, mWasLtr;
            static readonly FieldInfo sState = JldField(typeof(Relationship), "RomanceVisibilityState"), sLtr = JldField(typeof(LongTermRelationship), "mCurrentLtr"), sParent = JldField(typeof(RomanceVisibilityState), "mParent");

            public JldLove(Sim x, Sim y)
            {
                mR = Relationship.Get(x.SimDescription, y.SimDescription, false);
                mMade = mR == null;
                if (mMade) mR = Relationship.Get(x.SimDescription, y.SimDescription, true, false);
                if (mR == null) throw new McpException("setup: no relationship could be made");
                mWasState = sState.GetValue(mR); mWasLtr = sLtr.GetValue(mR.LTR);
                object state = System.Activator.CreateInstance(typeof(RomanceVisibilityState), true);
                sParent.SetValue(state, mR);
                sState.SetValue(mR, state);
                sLtr.SetValue(mR.LTR, LongTermRelationshipTypes.RomanticInterest);
            }

            public void Undo()
            {
                sState.SetValue(mR, mWasState); sLtr.SetValue(mR.LTR, mWasLtr);
                if (mMade) Relationship.RemoveRelationship(mR);
            }
        }

        static List<JldLove> JldInLove(Sim w, Sim a, Sim b)
        {
            List<JldLove> l = new List<JldLove>();
            try { l.Add(new JldLove(w, a)); l.Add(new JldLove(w, b)); l.Add(new JldLove(a, b)); }
            catch (Exception) { JldPart(l); throw; }
            return l;
        }

        static void JldPart(List<JldLove> l) { foreach (JldLove x in l) x.Undo(); }

        // EA's own answer: would this order to accuse be taken into the watcher's queue?
        static InteractionTestResult JldMay(Sim watcher, Sim accused)
        {
            InteractionInstance ii = new SocialInteractionA.Definition("Accuse of Cheating", new string[0], null, false).CreateInstance(accused, watcher, new InteractionPriority(InteractionPriorityLevel.CriticalNPCBehavior), false, false);
            InteractionInstanceParameters p = ii.GetInteractionParameters();
            GreyedOutTooltipCallback why = null;
            return ii.InteractionDefinition.Test(ref p, ref why);
        }

        // Three of them of whom the third may accuse both others. The state of the game keeps some pairs apart (in a car, on duty, a trait).
        static void JldThree(List<Sim> l, out Sim a, out Sim b, out Sim w)
        {
            string why = "";
            foreach (Sim x in l) for (int i = 0; i < l.Count; i++) for (int j = i + 1; j < l.Count; j++)
            {
                if (l[i] == x || l[j] == x) continue;
                List<JldLove> love = JldInLove(x, l[i], l[j]);
                try
                {
                    InteractionTestResult ra = JldMay(x, l[i]), rb = JldMay(x, l[j]);
                    if (InteractionDefinitionUtilities.IsPass(ra) && InteractionDefinitionUtilities.IsPass(rb)) { a = l[i]; b = l[j]; w = x; return; }
                    why = ra + ", " + rb;
                }
                finally { JldPart(love); }
            }
            throw new McpException("setup: the game lets none of " + l.Count + " neighbours accuse two others (last answer " + why + ")");
        }

        // Whom the watcher is told to accuse; the orders are taken out again before one of them can start. His own orders are put
        // aside meanwhile: EA cancels them for the more urgent accusation.
        static void JldAccused(JldPdaFn look, Sim watcher, Sim a, Sim b, IList queue, out bool ofA, out bool ofB)
        {
            List<object> before = new List<object>();
            foreach (object o in queue) before.Add(o);
            ofA = ofB = false;
            queue.Clear();
            try
            {
                look(watcher, a.SimDescription, true, b.SimDescription, true);
                foreach (object o in queue)
                {
                    InteractionInstance ii = o as InteractionInstance;
                    SocialInteractionA.Definition d = ii == null ? null : ii.InteractionDefinition as SocialInteractionA.Definition;
                    if (d == null || d.ActionKey != "Accuse of Cheating") continue;
                    if (ii.Target == a) ofA = true; else if (ii.Target == b) ofB = true;
                }
            }
            finally
            {
                foreach (object o in queue) { InteractionInstance ii = o as InteractionInstance; if (ii != null && ii.Target != null) ii.Target.RemoveFromReferenceList(watcher); }
                queue.Clear();
                foreach (object o in before) queue.Add(o);
            }
        }

        // A rule of EA's own that says no to a friendly or romantic social.
        static SocialRuleLHS JldNo()
        {
            foreach (KeyValuePair<string, List<SocialRuleLHS>> e in (Dictionary<string, List<SocialRuleLHS>>)JldField(typeof(SocialRuleLHS), "sDictionary").GetValue(null))
                foreach (SocialRuleLHS l in e.Value) if (l != null && !l.IsSocialAccepted()) return l;
            throw new McpException("setup: no refusing rule found");
        }

        static string JldPda()
        {
            List<Sim> l = new List<Sim>();
            FieldInfo list = JldField(typeof(InteractionQueue), "mInteractionList"), live = JldField(typeof(InteractionQueue), "mIsHeadInteractionActive");
            foreach (Sim s in JldNeighbours(true))
                if (JldNeutral(s.SimDescription) && s.InteractionQueue != null && !s.IsSleeping && s.RabbitHoleCurrent == null && !s.BuffManager.HasElement(BuffNames.Betrayed) && ((IList)list.GetValue(s.InteractionQueue)).Count <= 2) { l.Add(s); if (l.Count == 8) break; }
            if (l.Count < 3) throw new McpException("setup: no three neighbours with time in the world");
            Sim a, b, w;
            JldThree(l, out a, out b, out w);
            List<JldLove> love = JldInLove(w, a, b);
            try { return JldPdaCases(a, b, w, list, live); }
            finally { JldPart(love); }
        }

        static string JldPdaCases(Sim a, Sim b, Sim w, FieldInfo list, FieldInfo live)
        {
            Type t = typeof(RomanceVisibilityState);
            // EA's method uses nothing of the state itself, so an empty one will do.
            JldPdaFn look = (JldPdaFn)JldBind(typeof(JldPdaFn), System.Activator.CreateInstance(t, true), t, "AccuseSimForPda");
            IList queue = (IList)list.GetValue(w.InteractionQueue), kisser = (IList)list.GetValue(b.InteractionQueue);
            bool a0, b0, a1, b1, a2, b2;
            JldAccused(look, w, a, b, queue, out a0, out b0);
            try { JldGive(a.SimDescription); JldAccused(look, w, a, b, queue, out a1, out b1); }
            finally { a.SimDescription.TraitManager.RemoveElement(TraitNames.NoJealousy); }
            SocialInteractionA kiss = new SocialInteractionA.Definition("Kiss", new string[0], null, false).CreateInstance(a, b, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true) as SocialInteractionA;
            if (kiss == null) throw new McpException("setup: no kiss could be made");
            SocialRule rule = new SocialRule();
            JldField(typeof(SocialRule), "LHS").SetValue(rule, JldNo());
            JldField(typeof(SocialInteractionA), "mTargetEffect").SetValue(kiss, rule);
            object wasLive = live.GetValue(b.InteractionQueue);
            kisser.Insert(0, kiss);
            live.SetValue(b.InteractionQueue, true);
            bool there;
            try { there = b.CurrentInteraction == kiss; JldAccused(look, w, a, b, queue, out a2, out b2); }
            finally { kisser.Remove(kiss); live.SetValue(b.InteractionQueue, wasLive); }
            return JldLine("pdaaccuse", "accused after a kiss of A and B: A " + a0 + ", B " + b0 + "; A has No Jealousy: A " + a1 + ", B " + b1 + "; A refused B's kiss: A " + a2 + ", B " + b2,
                a0 && b0 && b1 && b2 && there, a1 && a2, !a1 && !a2);
        }

        // ---- text: the end of EA's break-up by text, with a partner who is listed as living in another world -------------------------------------
        static MiniSimDescription JldMini(SimDescription d, List<ulong> made)
        {
            MiniSimDescription m = MiniSimDescription.Find(d.SimDescriptionId);
            if (m != null) return m;
            MiniSimDescription.AddMiniSimLite(d);
            made.Add(d.SimDescriptionId);
            m = MiniSimDescription.Find(d.SimDescriptionId);
            if (m == null) throw new McpException("setup: no entry for a Sim from another world could be made");
            return m;
        }

        static void JldSend(Sim actor, MiniSimDescription to)
        {
            Phone.SendBreakUpText text = new Phone.SendBreakUpText();
            text.InstanceActor = actor;
            text.Actor = actor;  // a field of its own, which EA fills in Init: the end of the text reads this one
            text.mOtherSimDesc = to;
            if (!text.IsForeignText) throw new McpException("setup: not a text to another world");
            ((JldRunFn)JldBind(typeof(JldRunFn), text, typeof(Phone.SendBreakUpText), "OnCallFinished"))();
        }

        static string JldText()
        {
            // Two who do not know each other, so that no real relationship is changed.
            Sim x = null, y = null;
            foreach (Sim s in JldNeighbours(true))
            {
                if (s.SocialComponent == null) continue;
                if (x == null) { x = s; continue; }
                if (s.Household == x.Household || Relationship.Get(x, s, false) != null || x.SimDescription.GetMiniRelationship(s.SimDescription) != null) continue;
                y = s; break;
            }
            if (y == null) throw new McpException("setup: no two neighbours who are strangers in the world");
            List<ulong> made = new List<ulong>();
            try
            {
                MiniSimDescription mx = JldMini(x.SimDescription, made), my = JldMini(y.SimDescription, made);
                ulong px = mx.PartnerSimDescriptionId, py = my.PartnerSimDescriptionId;
                try
                {
                    const ulong third = 1;  // no Sim has this number
                    mx.PartnerSimDescriptionId = third; my.PartnerSimDescriptionId = third;
                    JldSend(x, my);
                    bool control = mx.PartnerSimDescriptionId == third && my.PartnerSimDescriptionId == third;
                    mx.PartnerSimDescriptionId = my.SimDescriptionId; my.PartnerSimDescriptionId = mx.SimDescriptionId;
                    JldSend(x, my);
                    bool left = mx.PartnerSimDescriptionId == my.SimDescriptionId, right = my.PartnerSimDescriptionId == mx.SimDescriptionId;
                    return JldLine("textbreakforeign", "after the text: still listed as partner by the sender " + left + ", by the one abroad " + right + "; another partner left alone " + control, control, left && right, !left && !right);
                }
                finally { mx.PartnerSimDescriptionId = px; my.PartnerSimDescriptionId = py; }
            }
            finally
            {
                foreach (ulong id in made) MiniSimDescription.RemoveMSD(id);
            }
        }
    }
}
