using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.StoryProgression;
using Sims3.SimIFace;
using Sims3.UI;

namespace Ts3Agent
{
    // Forced repros for docs/12381: EA's own callbacks are called with real Sims and a list that holds one planted piece of news.
    // towngossip_force op npcgossip | gossipwedding | gossipface | chatcallnews; op plant, then after a load op check (gossipsaved); op undo.
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG". "setup:" errors say nothing about the fix.
    public static partial class Handlers
    {
        static void RegisterForceTownGossip() { Dispatcher.Register("towngossip_force", TgoForce); }

        const BindingFlags kTgoAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static List<GossipElement> sTgoKept;  // the town's real list during a test
        delegate ListenerAction TgoReport(Event e);
        delegate void TgoChat(InteractionInstance i);

        static int TgoCount(int slot) { return ((int[])AppDomain.CurrentDomain.GetData("ts3fixes.counters"))[slot]; }
        static object TgoLine(string s) { Dictionary<string, object> r = Util.Obj(); r["line"] = s; return r; }

        static object TgoUndo()
        {
            if (sTgoKept != null) { ForgetfulList<GossipElement> l = Gossip.CurrentGossip(); l.Clear(); foreach (GossipElement e in sTgoKept) l.Add(e); sTgoKept = null; }
            return TgoLine("undone");
        }
        static void TgoOnly(GossipElement e)
        {
            ForgetfulList<GossipElement> l = Gossip.CurrentGossip();
            if (sTgoKept == null) sTgoKept = new List<GossipElement>(l);
            l.Clear(); if (e != null) l.Add(e);
        }
        static void TgoNoPause() { TgoAsk("nopause"); }
        static string TgoAsk(string what)
        {
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = a.GetType("Ts3Fixes.Fixes"); MethodInfo m = t == null ? null : t.GetMethod("TownGossipCheck");
                if (m != null) { return (string)m.Invoke(null, new object[] { what }); }
            }
            throw new McpException("setup: ts3fixes is not there");
        }

        // The portraits of the messages that are there.
        static List<ObjectGuid> TgoFaces()
        {
            object m = NotificationManager.Instance; List<ObjectGuid> r = new List<ObjectGuid>(); List<object> all = new List<object>();
            if (m == null) throw new McpException("setup: no message area");
            foreach (object o in (IEnumerable)typeof(NotificationManager).GetField("mNewPostNotifications", kTgoAll).GetValue(m)) all.Add(o);
            foreach (object l in ((IDictionary)typeof(NotificationManager).GetField("mNotifications", kTgoAll).GetValue(m)).Values) foreach (object o in (IEnumerable)l) if (!all.Contains(o)) all.Add(o);
            foreach (object o in all)
            {
                StyledNotification s = o as StyledNotification; if (s == null) continue;
                r.Add((ObjectGuid)typeof(StyledNotification).GetField("mIDOne", kTgoAll).GetValue(s));
            }
            return r;
        }
        static int TgoOf(List<ObjectGuid> l, Sim s) { int n = 0; foreach (ObjectGuid g in l) if (g == s.ObjectId) n++; return n; }

        // Two grown neighbours of different households, neither of the played one nor of the couple's.
        static List<Sim> TgoNeighbours(SimDescription a, SimDescription b)
        {
            List<Sim> r = new List<Sim>();
            foreach (Sim s in LotManager.Actors)
            {
                if (s == null || s.HasBeenDestroyed || !s.IsHuman || s.SimDescription.TeenOrBelow || s.Household == null || s.Household.IsSpecialHousehold || s.Household == Household.ActiveHousehold || s.Household == a.Household || s.Household == b.Household) continue;
                if (r.Count == 1 && r[0].Household == s.Household) continue;
                r.Add(s); if (r.Count == 2) return r;
            }
            throw new McpException("setup: fewer than two neighbours in town");
        }
        static SimDescription TgoCouple()
        {
            foreach (Household h in Household.sHouseholdList)
                if (h != Household.ActiveHousehold && !h.IsSpecialHousehold && h.LotHome != null)
                    foreach (SimDescription d in h.AllSimDescriptions) if (d.IsHuman && d.Partner != null && d.IsMarried && !d.IsDead && !d.Partner.IsDead && d.SimDescriptionId < d.Partner.SimDescriptionId && d.Partner.Household == h) return d;
            throw new McpException("setup: no married couple among the neighbours");
        }
        static void TgoTalk(Sim actor, Sim target, bool byItself)
        {
            InteractionInstance i = new SocialInteractionA.Definition("Gossip", new string[0], null, false).CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), byItself, true);
            if (i.Autonomous != byItself) throw new McpException("setup: the social is not " + (byItself ? "by free will" : "ordered"));
            SocialCallback.OnGossip(actor, target, "Gossip", null, i);
        }
        static void TgoWed(SimDescription a)
        {
            Type t = typeof(News).Assembly.GetType("Sims3.Gameplay.StoryProgression.Notifications");
            object n = t.GetField("sNotifications", kTgoAll).GetValue(null);
            TgoReport d = (TgoReport)Delegate.CreateDelegate(typeof(TgoReport), n, t.GetMethod("OnMarriage", kTgoAll)); // bind-ok: a delegate on EA's listener
            d(new SimDescriptionEvent(EventTypeId.kMarriage, a));
        }
        static bool TgoWeddingListed(SimDescription a)
        {
            foreach (GossipElement e in Gossip.CurrentGossip()) if (e.Type == GossipType.Marriage && (a == null ? SimDescription.Find(e.Arg1.SimDescriptionId) == e.Arg1 && e.Arg1.IsMarried : e.Arg1 == a && e.Arg2 == a.Partner)) return true;
            return false;
        }

        static object TgoForce(Args a)
        {
            RequireLive();
            string op = a.Str("op", "undo");
            if (op == "undo") return TgoUndo();
            if (op == "check")
            {
                bool there = TgoWeddingListed(null);
                return TgoLine("gossipsaved save (check): list " + Gossip.CurrentGossip().Count + ", the wedding is in it " + there + ", filled at load " + TgoCount(118966) + ", strangers taken off " + TgoCount(118968) + "; verdict: " + (there && TgoCount(118966) > 0 && TgoCount(118967) == 0 ? "OK" : "BAD"));
            }
            Sim me = Sim.ActiveActor; SimDescription wed = TgoCouple(), b = wed.Partner; List<Sim> two = TgoNeighbours(wed, b);
            if (op == "plant") { TgoWed(wed); return TgoLine("gossipsaved save (plant): the paper has the wedding; list has it " + TgoWeddingListed(wed) + "; verdict: " + (TgoWeddingListed(wed) ? "OK" : "BAD")); }
            int slot = op == "npcgossip" ? 118951 : op == "gossipwedding" ? 118956 : op == "gossipface" ? 118959 : op == "chatcallnews" ? 118962 : 0;
            if (slot == 0) throw new McpException("setup: no op " + op);
            GossipElement news = new GossipElement(GossipType.Marriage, wed, b), lie = new GossipElement(GossipType.SplitUp, wed, b);
            int w = TgoCount(slot), f = TgoCount(slot + 1), e0 = TgoCount(slot + 2); bool bad, good; string line, control = null;
            TgoNoPause();
            if (op == "gossipwedding")
            {
                TgoOnly(null); TgoWed(wed);
                good = TgoWeddingListed(wed); bad = !good; line = "after a wedding in town the gossip list has it " + good;
                Sim own = wed.CreatedSim;
                if (good && own != null && Gossip.GetBestGossipElementFor(two[0], own, null) != null) control = "the couple would be told of its own wedding";
            }
            else if (op == "gossipface")
            {
                TgoOnly(news); List<ObjectGuid> was = TgoFaces();
                TgoTalk(me, two[0], false);
                List<ObjectGuid> now = TgoFaces();
                int teller = TgoOf(now, two[0]) - TgoOf(was, two[0]), own = TgoOf(now, me) - TgoOf(was, me);
                if (teller + own != 1) throw new McpException("setup: the message is not on screen (teller " + teller + ", own " + own + ")");
                bad = own == 1; good = teller == 1; line = "the neighbour's news shows the neighbour " + good + ", the played Sim " + bad;
            }
            else
            {
                bool call = op == "chatcallnews"; TgoChat chat = null;
                List<ObjectGuid> was = TgoFaces();
                if (call)
                {
                    // EA's call object, but only our part of the answer: EA's chat needs a phone in the hand. An instance without a phone ends it with an exception at once.
                    object c = Activator.CreateInstance(typeof(Phone).GetNestedType("RandomChatCall", kTgoAll), kTgoAll, null, new object[] { me, two[0].SimDescription }, null);
                    chat = (TgoChat)Delegate.CreateDelegate(typeof(TgoChat), c, c.GetType().GetMethod("OnChat", kTgoAll)); // bind-ok: a delegate on EA's step
                    TgoOnly(lie); try { chat(null); } catch (NullReferenceException) { }
                    if (TgoFaces().Count != was.Count) control = "a divorce that never was is told";
                    TgoOnly(news); try { chat(null); } catch (NullReferenceException) { }
                }
                else
                {
                    TgoOnly(news); TgoTalk(two[1], two[0], true);
                    if (Gossip.CurrentGossip().Count != 1) control = "gossip between two neighbours takes the news";
                    TgoOnly(lie); TgoTalk(two[0], me, true);
                    if (TgoFaces().Count != was.Count) control = "a divorce that never was is told";
                    TgoOnly(news); TgoTalk(two[0], me, true);
                }
                List<ObjectGuid> now = TgoFaces();
                int shown = TgoOf(now, two[0]) - TgoOf(was, two[0]); bool taken = Gossip.CurrentGossip().Count == 0;
                bad = shown == 0 && !taken; good = shown == 1 && taken; line = "true news told " + shown + " time(s), taken off the list " + taken;
                if (!call && good)
                {
                    TgoOnly(news); TgoTalk(two[0], me, true);
                    if (Gossip.CurrentGossip().Count != 1) control = "a second message within the pause";
                    line += ", a second one at once: kept back";
                }
            }
            TgoUndo(); TgoNoPause();
            if (control != null) throw new McpException("control failed: " + control);
            w = TgoCount(slot) - w; f = TgoCount(slot + 1) - f; e0 = TgoCount(slot + 2) - e0;
            return TgoLine(op + " force (switch " + (ModOn(op) == true ? "on" : "off") + "): " + line + "; control ok; would " + w + ", fixed " + f + ", errors " + e0 + "; verdict: " + (op == "gossipface" && good && w == 0 && f == 0 && e0 == 0 && TgoAsk("body").StartsWith("gossip body: corrected") ? "STANDDOWN (the installed core shows the right face)" : bad && w > 0 && f == 0 && e0 == 0 ? "BROKEN" : good && f > 0 && w == 0 && e0 == 0 ? "FIXED" : "NOBUG"));
        }
    }
}
