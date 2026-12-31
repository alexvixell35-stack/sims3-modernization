// docs/handoff/clouded-situations-1228.md: is a household, selected or unknown-scope Sim part of a running situation (EA event), wherever
// that Sim stands? Such a situation is never touched. Read only. The walk is OsScopeCore (pure), the household test CloudedScope.cs.
using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.Objects.Vehicles;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.Gameplay.Situations;
using Sims3.UI.CAS;
using SC = Ts3Fixes.OsScopeCore;

namespace Ts3Fixes
{
    public static partial class Fixes
    {
        // may this event, which names the NPC, let its body go? Switch off: false with nothing read or logged. A throw reaches
        // DhKeeps, which then keeps the body.
        static bool OsSitMayGo(Situation root, Sim s)
        {
            if (!(Instantiator.kCloudedOtherSims && ShortcutOn("cloudedossituations"))) return false;
            Type t = root.GetType();
            bool ea = t.Assembly == typeof(Situation).Assembly || t.Assembly == typeof(BakeSaleTable).Assembly;
            string why = OsSituationCore.BodyMayGo(t.Name, ea) ? OsSitHousehold(root) : OsSituationCore.HoldWhy(t.Name);
            VisitSituation v = why == null ? root as VisitSituation : null;
            if (v != null && !OsSituationCore.VisitMayGo(s == v.Guest, v.Guest == null || v.Guest.HasBeenDestroyed)) why = "guest-first";
            GoHereWithSituation g = why == null ? root as GoHereWithSituation : null;
            if (g != null) why = OsSitGoHere(g, s);
            NpcParty p = why == null ? root as NpcParty : null;
            if (p != null) why = OsSitNpcParty(p, s);
            if (why == null && t.Name == "WooHooPrivacySituation") why = OsSitWooHoo(root, s);
            if (why == null) return true;
            OsSitSay(s, t.Name, why);
            return false;
        }

        // sim hour of the first ask that had to wait; minus infinity once the wait is over, so it logs once and the partner goes too
        static readonly Dictionary<Situation, float> sOsSitWooHooSince = new Dictionary<Situation, float>();

        // null = nobody the event names is in a WooHoo interaction, or the wait is over. Only reached when the household test found nobody
        static string OsSitWooHoo(Situation root, Sim s)
        {
            SC.Ask ask = delegate (object o)
            {
                Sim x = o as Sim;
                if (x != null) return OsSitInWooHoo(x) ? SC.kHold : SC.kPass;
                return o is GameObject || o is MemberInfo || o is Situation || o is InteractionInstance || o is SimDescription
                    || o is IMiniSimDescription || o is Household || o is SC.IdRef ? SC.kPass : SC.kWalk;
            };
            bool busy = OsSitInWooHoo(s);
            for (Situation c = root; c != null && !busy; c = c.Child) busy = SC.Named(c, ask) != null;
            if (!busy) { sOsSitWooHooSince.Remove(root); return null; }
            float now = SimClock.ElapsedTime(TimeUnit.Hours), since;
            if (!sOsSitWooHooSince.TryGetValue(root, out since) || now < since)
            {
                if (sOsSitWooHooSince.Count >= 256) sOsSitWooHooSince.Clear();
                sOsSitWooHooSince[root] = since = now;
            }
            if (!OsSituationCore.WooHooWaitOver(since, now)) return "woohoo";
            if (!float.IsNegativeInfinity(since)) ShortcutLog("other-sims: WooHooPrivacySituation act=go why=woohoo-wait-over");
            sOsSitWooHooSince[root] = float.NegativeInfinity;
            return null;
        }
        static bool OsSitInWooHoo(Sim s) { return OsSitLive(s) && s.CurrentInteraction != null && OsSituationCore.IsWooHoo(s.CurrentInteraction.GetType().FullName); }

        // NPC guests already sent off their party: once each, so the liking change of leaving is applied once
        static readonly Dictionary<Sim, NpcParty> sOsSitLeft = new Dictionary<Sim, NpcParty>();

        // null = s is no longer a guest and may go. A guest is taken off first, on a script task (RemoveGuest can yield, and this ask may
        // not), so this ask holds. Only reached when the household test found nobody in the event
        static string OsSitNpcParty(NpcParty p, Sim s)
        {
            try
            {
                int step = OsSituationCore.NpcPartyStep(s == p.Host, OsSitLive(p.Host), p.SomeGuestsHaveArrived, p.Guests.Contains(s));
                if (step == OsSituationCore.kNpcGo) return null;
                if (step == OsSituationCore.kNpcHost) return "npcparty-host";
                if (step == OsSituationCore.kNpcHold) return "npcparty-not-arrived";
                NpcParty was;
                if (sOsSitLeft.TryGetValue(s, out was) && was == p) return "npcparty-leaving";
                if (sOsSitLeft.Count >= 512) sOsSitLeft.Clear();
                sOsSitLeft[s] = p;
                Simulator.AddObject(new LoopTask(delegate
                {
                    SfWait(1741);  // the next unpaused live frame (as AptLeave.cs), so no save holds this method
                    if (SfLeaving()) return;
                    try
                    {
                        string why;   // asked again: the household may have changed since
                        if (!s.HasBeenDestroyed && !CqHousehold(s, out why) && Situation.sAllSituations.Contains(p) && p.Guests.Contains(s)) p.RemoveGuest(s, false);
                        else sOsSitLeft.Remove(s);
                    }
                    catch (Exception x) { ShortcutLog("other-sims: NpcParty act=hold why=remove-failed:" + x.GetType().Name); }   // stays listed: it holds
                }));
                return "npcparty-leaving";
            }
            catch (Exception x) { return "failed:" + x.GetType().Name; }
        }

        static readonly FieldInfo sOsSitGoDone = typeof(GoHereWithSituation).GetField("mFailureHandledSims", BindingFlags.Instance | BindingFlags.NonPublic);
        // Sim description ids of the go-here-with Sims marked below: once a body is gone, its object and object id still resolve through them.
        // shortcut: this session only (after a load such an event holds); emptied when full, which also holds
        static readonly Dictionary<Sim, ulong> sOsSitWentSim = new Dictionary<Sim, ulong>();
        static readonly Dictionary<ObjectGuid, ulong> sOsSitWentId = new Dictionary<ObjectGuid, ulong>();

        // null = s may go, and EA's own "failure already handled" mark is set for leader, owner and followers, so nobody is faded or
        // teleported when a body goes. Only reached when the household test found nobody in the event
        static string OsSitGoHere(GoHereWithSituation g, Sim s)
        {
            try
            {
                bool followers = false;
                foreach (Sim f in g.Followers) if (f != g.Leader && f != g.Owner && OsSitLive(f)) followers = true;
                if (!OsSituationCore.GoHereMayGo(s == g.Leader, s == g.Owner, g.Owner != g.Leader && OsSitLive(g.Owner), followers)) return "followers-first";
                Dictionary<ObjectGuid, bool> done = (Dictionary<ObjectGuid, bool>)sOsSitGoDone.GetValue(g);
                List<Sim> all = new List<Sim>(g.Followers);
                all.Add(g.Leader);
                all.Add(g.Owner);
                if (sOsSitWentSim.Count >= 512) { sOsSitWentSim.Clear(); sOsSitWentId.Clear(); }
                foreach (Sim x in all)
                {
                    if (!OsSitLive(x)) continue;
                    ulong d = x.SimDescription.SimDescriptionId;
                    sOsSitWentSim[x] = d;
                    sOsSitWentId[x.ObjectId] = d;
                    if (!done.ContainsKey(x.ObjectId)) done.Add(x.ObjectId, true);
                }
                return null;
            }
            catch (Exception x) { return "failed:" + x.GetType().Name; }
        }
        static bool OsSitLive(Sim s) { return s != null && !s.HasBeenDestroyed; }

        // a marked Sim whose body is gone: asked again by its description, so a household or selected one still holds
        static int OsSitWent(ulong id)
        {
            string why;
            SimDescription d = SimDescription.Find(id);
            return d != null && !CqHouseholdDesc(d, out why) ? SC.kPass : SC.kHold;
        }

        static readonly Dictionary<ulong, float> sOsSitSaid = new Dictionary<ulong, float>();
        static void OsSitSay(Sim s, string type, string why)   // one line per lot and sim-hour
        {
            try
            {
                ulong lot = s.LotCurrent == null ? 0UL : s.LotCurrent.LotId;
                float now = SimClock.ElapsedTime(TimeUnit.Hours), at;
                if (sOsSitSaid.TryGetValue(lot, out at) && now >= at && now - at < 1f) return;
                if (sOsSitSaid.Count >= 256) sOsSitSaid.Clear();
                sOsSitSaid[lot] = now;
                ShortcutLog("other-sims: " + type + " act=hold why=" + why);
            }
            catch (Exception) { }   // a log line only: the body stays either way
        }

        static readonly Dictionary<Situation, string> sOsSitWalked = new Dictionary<Situation, string>();
        static long sOsSitTick, sOsSitAt;

        // null = nobody of the household in it and all of it read; else why it holds
        static string OsSitHousehold(Situation root)
        {
            long now = CbNowUs(), tick = SimClock.CurrentTicks;
            if (!OsSituationCore.WalkReuse(tick == sOsSitTick, now - sOsSitAt)) { sOsSitWalked.Clear(); sOsSitTick = tick; sOsSitAt = now; }
            string why;
            if (!sOsSitWalked.TryGetValue(root, out why)) sOsSitWalked[root] = why = OsSitWalk(root);
            return why;
        }

        static string OsSitWalk(Situation root)
        {
            try
            {
                List<Situation> chain = new List<Situation>();
                for (Situation c = root; c != null; c = c.Child)
                {
                    if (chain.Count >= SC.kChain) return "unreadable:chain";
                    chain.Add(c);
                }
                SC.Ask ask = delegate (object o) { return OsSitAsk(o, chain); };
                foreach (Situation c in chain)
                {
                    string r = SC.Named(c, ask);
                    if (r != null) return "in-event:" + c.GetType().Name + "." + r;
                }
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                {
                    bool read = false, on = false;
                    try
                    {
                        foreach (Situation x in s.Autonomy.SituationComponent.Situations) if (chain.Contains(x)) on = true;
                        read = true;
                    }
                    catch (Exception) { }   // read stays false: a household Sim then holds
                    string why;
                    if ((on || !read) && SC.SimHolds(CqHousehold(s, out why), read, on)) return read ? "in-event:list" : "unreadable:list";
                }
                return null;
            }
            catch (Exception x) { return "unreadable:" + x.GetType().Name; }
        }

        static int OsSitAsk(object o, List<Situation> chain)
        {
            string why;
            Sim s = o as Sim;
            ulong went;
            if (s != null && s.HasBeenDestroyed && sOsSitWentSim.TryGetValue(s, out went)) return OsSitWent(went);
            if (s != null) return CqHousehold(s, out why) ? SC.kHold : SC.kPass;
            SimDescription d = o as SimDescription;
            if (d != null) return CqHouseholdDesc(d, out why) ? SC.kHold : SC.kPass;
            SC.IdRef n = o as SC.IdRef;
            if (n != null)   // a number: it must resolve, and to nobody of the household
            {
                if (n.Id is ulong) { d = SimDescription.Find((ulong)n.Id); return d != null && !CqHouseholdDesc(d, out why) ? SC.kPass : SC.kHold; }
                if (!(n.Id is ObjectGuid)) return SC.kHold;
                s = GameObject.GetObject((ObjectGuid)n.Id) as Sim;
                if (s == null && sOsSitWentId.TryGetValue((ObjectGuid)n.Id, out went)) return OsSitWent(went);
                return s != null && !CqHousehold(s, out why) ? SC.kPass : SC.kHold;
            }
            if (o is IMiniSimDescription) return SC.kHold;   // a Sim of another world: scope unknown
            Household h = o as Household;
            if (h != null) return Household.ActiveHousehold == null || h == Household.ActiveHousehold || h == GameStates.TravelHousehold ? SC.kHold : SC.kPass;
            Situation x = o as Situation;
            if (x != null) return chain.Contains(x) ? SC.kPass : SC.kHold;   // another event: not read here
            InteractionInstance i = o as InteractionInstance;
            if (i != null)
            {
                if (OsSitSide(i.InstanceActor, chain) || OsSitSide(i.Target, chain)) return SC.kHold;
                if (i.SelectedObjects != null) foreach (object p in i.SelectedObjects) if (OsSitSide(p, chain)) return SC.kHold;
                return SC.kPass;
            }
            // an object or a lot of the world: who uses it is not who is in the event
            return o is GameObject || o is MemberInfo ? SC.kPass : SC.kWalk;
        }
        static bool OsSitSide(object o, List<Situation> chain) { return o != null && OsSitAsk(o, chain) == SC.kHold; }
    }
}
