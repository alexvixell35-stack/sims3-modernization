using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Skills;

namespace Ts3Agent
{
    // repro_blogrelisten (docs/2116, forced repro blogrelisten-forced): one command, SIMULATED, everything undone in it.
    // An uncontrolled NPC (TbNpc) and the selected Sim get the Social Networking skill if they lack it. The saved listener field
    // sBlogAppEventListener is set to a fresh SmartPhoneBlogAppListener (EA's private constructor) this session's EventTracker does
    // not know: the state a loaded save leaves (the field is saved, EventTracker is rebuilt empty at world start). Then the first two
    // lines of EA's InitBlogApp (the blog app opens): ParseXMLForTopicData, AddEventListeners. AddEventListeners alone throws while
    // the topic table is empty, and EA never calls it that way.
    // A registered listener has a kGetMailSuccess registration; "mail" is their number after a second opening: 1, or the donation
    // would be paid twice. BROKEN: a blogger has none. FIXED: both have exactly one.
    public static partial class Handlers
    {
        static void RegisterReproBlogRelisten() { Dispatcher.Register("repro_blogrelisten", ReproBlogRelisten); }

        const BindingFlags kBrrInst = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        static readonly FieldInfo sBrrListener = typeof(SocialNetworkingSkill).GetField("sBlogAppEventListener", kBrrInst);
        static readonly FieldInfo sBrrTracker = typeof(EventTracker).GetField("mListeners", kBrrInst);

        static object ReproBlogRelisten(Args a)
        {
            RequireLive();
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 10304) throw new McpException("ts3fixes counters missing or too short (need slot 10304)");
            if (sBrrListener == null || sBrrTracker == null || EventTracker.Instance == null) throw new McpException("SocialNetworkingSkill.sBlogAppEventListener / EventTracker.mListeners not found");
            Sim npc = TbNpc(delegate (Sim s) { return s.SkillManager != null; }), sel = PlumbBob.SelectedActor;
            if (npc == null || sel == null || sel.SkillManager == null) throw new McpException("needs an uncontrolled NPC and a selected Sim");
            int[] c0 = (int[])c.Clone();
            int n = BrrOpenApp(npc), h = BrrOpenApp(sel);
            string verdict = n == 0 || h == 0 ? "BROKEN" : n == 1 && h == 1 ? "FIXED" : "TWICE";
            Dictionary<string, object> r = new Dictionary<string, object>();
            r["line"] = "blogrelisten forced: npc mail " + n + ", selected mail " + h + "; deltas fixed 10300=" + (c[10300] - c0[10300])
                + ", exempt 10302=" + (c[10302] - c0[10302]) + ", would 10303=" + (c[10303] - c0[10303]) + ", errors 10304=" + (c[10304] - c0[10304])
                + "; verdict: " + verdict;
            r["verdict"] = verdict;
            return r;
        }

        // The blog app opens twice for a blogger with a stale listener; returns the blogger's kGetMailSuccess registrations.
        static int BrrOpenApp(Sim s)
        {
            SocialNetworkingSkill sk = s.SkillManager.GetElement(SkillNames.SocialNetworking) as SocialNetworkingSkill;
            bool added = sk == null;
            if (added) sk = s.SkillManager.AddElement(SkillNames.SocialNetworking) as SocialNetworkingSkill;
            if (sk == null) throw new McpException("a test Sim got no Social Networking skill (University Life content missing?)");
            object saved = sBrrListener.GetValue(sk);
            List<object> ours = new List<object>();
            try
            {
                ConstructorInfo ctor = sBrrListener.FieldType.GetConstructor(kBrrInst, null, new Type[] { typeof(SocialNetworkingSkill) }, null);
                if (ctor == null) throw new McpException("SmartPhoneBlogAppListener(SocialNetworkingSkill) not found");
                object stale = ctor.Invoke(new object[] { sk });
                sBrrListener.SetValue(sk, stale);
                ours.Add(stale);
                for (int i = 0; i < 2; i++)
                {
                    sk.ParseXMLForTopicData();
                    try { sk.AddEventListeners(); }
                    finally { ours.Add(sBrrListener.GetValue(sk)); }
                }
                int mail = 0;
                foreach (EventListener l in BrrOf(ours)) if (l.EventId == EventTypeId.kGetMailSuccess) mail++;
                return mail;
            }
            finally
            {
                foreach (EventListener l in BrrOf(ours)) EventTracker.RemoveListener(l);
                sBrrListener.SetValue(sk, saved);
                if (added) s.SkillManager.RemoveElement(SkillNames.SocialNetworking);
            }
        }

        // The registrations of these listener objects in this session's EventTracker.
        static List<EventListener> BrrOf(List<object> owners)
        {
            List<EventListener> found = new List<EventListener>();
            foreach (Dictionary<ulong, List<EventListener>> byKey in ((Dictionary<ulong, Dictionary<ulong, List<EventListener>>>)sBrrTracker.GetValue(EventTracker.Instance)).Values)
                foreach (List<EventListener> list in byKey.Values)
                    foreach (EventListener l in list)
                    {
                        DelegateListener d = l as DelegateListener;
                        if (d != null && d.Delegate != null && d.Delegate.Target != null && owners.Contains(d.Delegate.Target)) found.Add(l);
                    }
            return found;
        }
    }
}
