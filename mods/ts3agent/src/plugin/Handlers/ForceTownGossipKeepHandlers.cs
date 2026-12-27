using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.StoryProgression;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Agent
{
    // Forced repro for docs/12544. A scratch household (an adult and a child, descriptions only) goes through EA's own handler for a
    // new family, then the adult's description through EA's handler for a death, once per kind EA leaves out and once with OldAge
    // (EA's own gossip, exactly one in both arms). No event is sent, nobody dies. EA's gossip list is swapped for an empty one and
    // the newspaper is off (null, EA tests for it) during the calls; both are put back in the same command.
    // The line: "towngossipkeep force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG".
    public static partial class Handlers
    {
        const BindingFlags kTgkfAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        const int kTgkfWould = 120512;
        delegate ListenerAction TgkfReport(Event e);
        static readonly SimDescription.DeathType[] sTgkfKinds = {
            SimDescription.DeathType.Freeze, SimDescription.DeathType.Thirst, SimDescription.DeathType.MummyCurse, SimDescription.DeathType.BluntForceTrauma,
            SimDescription.DeathType.HumanStatue, SimDescription.DeathType.WateryGrave, SimDescription.DeathType.Jetpack, SimDescription.DeathType.Causality, SimDescription.DeathType.Robot };

        static void RegisterForceTownGossipKeep() { Dispatcher.Register("towngossipkeep_force", TownGossipKeepForce); }

        static TgkfReport TgkfBind(object reports, string method)
        {
            return (TgkfReport)Delegate.CreateDelegate(typeof(TgkfReport), reports, reports.GetType().GetMethod(method, kTgkfAll));  // bind-ok: the hooked EA method
        }

        // Pieces of this kind about this Sim on EA's list.
        static int TgkfCount(GossipType t, SimDescription d)
        {
            int n = 0;
            ForgetfulList<GossipElement> l = Gossip.CurrentGossip();
            for (int i = 0; i < l.Count; i++) if (l.GetElement(i).Type == t && l.GetElement(i).Arg1 == d) n++;
            return n;
        }

        static object TownGossipKeepForce(Args a)
        {
            RequireLive();
            Sim teller = PlumbBob.SelectedActor;
            if (teller == null) throw new McpException("towngossipkeep_force: no selected Sim");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kTgkfWould + 4) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            FieldInfo list = typeof(Gossip).GetField("sRecentGossip", kTgkfAll), paper = typeof(News).GetField("sNews", kTgkfAll), style = typeof(SimDescription).GetField("mDeathStyle", kTgkfAll);
            Type reportsT = typeof(News).Assembly.GetType("Sims3.Gameplay.StoryProgression.Notifications");
            if (list == null || paper == null || style == null || reportsT == null) throw new McpException("towngossipkeep_force: an EA member was not found");
            object reports = Activator.CreateInstance(reportsT, true);  // has no listeners
            TgkfReport family = TgkfBind(reports, "OnFamilyMovedToTown"), death = TgkfBind(reports, "OnSimDied");
            object oldList = list.GetValue(null), oldPaper = paper.GetValue(null);
            int[] was = new int[5];
            for (int i = 0; i < 5; i++) was[i] = c[kTgkfWould + i];
            Household h = null;
            SimDescription adult = null, child = null;
            int bodies, movedIn, aboutChild, deaths = 0, old;
            bool text = false, usable;
            try
            {
                h = Household.Create();
                h.SetName("Tgk");
                adult = Genetics.MakeSim(CASAgeGenderFlags.Adult);
                child = Genetics.MakeSim(CASAgeGenderFlags.Child);
                if (adult == null || child == null) throw new McpException("setup: the game made no Sim");
                adult.FirstName = "Tgka"; adult.LastName = "Tgk"; child.FirstName = "Tgkc"; child.LastName = "Tgk";
                h.Add(adult); h.Add(child);
                bodies = h.Sims.Count;
                usable = adult.IsValidDescription;
                paper.SetValue(null, null);
                Gossip.ClearStatics();  // a new empty list; the old one is kept above
                family(new HouseholdUpdateEvent(EventTypeId.kFamilyMovedToTown, h));
                movedIn = TgkfCount(GossipType.MovedIn, adult);
                aboutChild = TgkfCount(GossipType.MovedIn, child);
                if (movedIn == 1)
                {
                    string s = GossipManager.GetGossipText(new GossipElement(GossipType.MovedIn, adult), teller, teller);
                    text = !string.IsNullOrEmpty(s) && s.IndexOf("Tgk") >= 0;
                }
                foreach (SimDescription.DeathType t in sTgkfKinds)
                {
                    Gossip.ClearStatics();
                    style.SetValue(adult, t);
                    death(new SimDescriptionEvent(EventTypeId.kSimDied, adult));
                    deaths += TgkfCount(GossipType.Death, adult);
                }
                Gossip.ClearStatics();
                style.SetValue(adult, SimDescription.DeathType.OldAge);
                death(new SimDescriptionEvent(EventTypeId.kSimDied, adult));
                old = TgkfCount(GossipType.Death, adult);
            }
            finally
            {
                list.SetValue(null, oldList);
                paper.SetValue(null, oldPaper);
                if (adult != null) { style.SetValue(adult, SimDescription.DeathType.None); try { adult.Dispose(); } catch (Exception) { } }
                if (child != null) try { child.Dispose(); } catch (Exception) { }
                if (h != null) try { h.Destroy(); } catch (Exception) { }
            }
            int wf = c[kTgkfWould] - was[0], ff = c[kTgkfWould + 1] - was[1], wd = c[kTgkfWould + 2] - was[2], fd = c[kTgkfWould + 3] - was[3], x = c[kTgkfWould + 4] - was[4];
            int all = sTgkfKinds.Length;
            bool setUp = bodies == 0 && usable && aboutChild == 0 && old == 1 && x == 0;
            bool? on = ModOn("towngossipkeep");
            string verdict = !setUp ? "NOBUG" : on != true && wf == 1 && wd == all && ff == 0 && fd == 0 && movedIn == 0 && deaths == 0 ? "BROKEN"
                : on == true && ff == 1 && fd == all && wf == 0 && wd == 0 && movedIn == 1 && text && deaths == all ? "FIXED" : "NOBUG";
            Dictionary<string, object> r = Util.Obj();
            r["line"] = "towngossipkeep force (switch " + (on == true ? "on" : "off") + "): new family with " + bodies + " bodies: gossip " + movedIn + " (about the child " + aboutChild
                + (movedIn == 1 ? ", text " + (text ? "ok" : "missing") : "") + "); deaths EA leaves out: gossip " + deaths + " of " + all + "; death of old age: gossip " + old
                + "; would " + wf + "+" + wd + ", fixed " + ff + "+" + fd + ", errors " + x + "; verdict: " + verdict;
            r["would"] = wf + wd; r["fixed"] = ff + fd; r["errors"] = x;
            return r;
        }
    }
}
