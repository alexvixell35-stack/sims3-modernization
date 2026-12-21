using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Skills;

namespace Ts3Agent
{
    // repro_blogrelisten (docs/2116 forced repro blogrelisten-forced): {op: "setup"|"trigger"|"read"}.
    //   setup:   an uncontrolled NPC (TbNpc) and the selected Sim get the Social Networking skill if they lack it
    //            (SkillManager.AddElement); each skill's saved listener field sBlogAppEventListener is set to a fresh
    //            SmartPhoneBlogAppListener (EA's private constructor) that this session's EventTracker does not know:
    //            the state a loaded save leaves (the field is persisted, EventTracker is rebuilt empty at world start).
    //   trigger: EA's SocialNetworkingSkill.AddEventListeners (what InitBlogApp runs when the blog app opens).
    //   read:    "blogrelisten forced: npc registered <bool>, selected registered <bool>; deltas ...; verdict: BROKEN|FIXED"
    //            (registered: the field's current listener has a kGetMailSuccess registration; BROKEN: one has none).
    public static partial class Handlers
    {
        static void RegisterReproBlogRelisten() { Dispatcher.Register("repro_blogrelisten", ReproBlogRelisten); }

        const BindingFlags kBrrInst = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        static readonly List<SocialNetworkingSkill> sBrrSkills = new List<SocialNetworkingSkill>();
        static int[] sBrrC0;

        static object ReproBlogRelisten(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 10304) throw new McpException("ts3fixes counters missing or too short (need slot 10304)");
            FieldInfo fl = typeof(SocialNetworkingSkill).GetField("sBlogAppEventListener", kBrrInst);
            if (fl == null) throw new McpException("SocialNetworkingSkill.sBlogAppEventListener not found");
            Dictionary<string, object> r = new Dictionary<string, object>();
            if (op == "setup")
            {
                sBrrSkills.Clear();
                Sim npc = TbNpc(delegate (Sim s) { return s.SkillManager != null; }), sel = PlumbBob.SelectedActor;
                if (npc == null || sel == null || sel.SkillManager == null) throw new McpException("needs an uncontrolled NPC and a selected Sim");
                ConstructorInfo ctor = fl.FieldType.GetConstructor(kBrrInst, null, new Type[] { typeof(SocialNetworkingSkill) }, null);
                if (ctor == null) throw new McpException("SmartPhoneBlogAppListener(SocialNetworkingSkill) not found");
                string line = "blogrelisten forced setup:";
                foreach (Sim s in new Sim[] { npc, sel })
                {
                    SocialNetworkingSkill sk = s.SkillManager.GetElement(SkillNames.SocialNetworking) as SocialNetworkingSkill;
                    if (sk == null) { s.SkillManager.AddElement(SkillNames.SocialNetworking); sk = s.SkillManager.GetElement(SkillNames.SocialNetworking) as SocialNetworkingSkill; }
                    if (sk == null) throw new McpException(s.FullName + ": no Social Networking skill (University Life content missing?)");
                    fl.SetValue(sk, ctor.Invoke(new object[] { sk }));
                    sBrrSkills.Add(sk);
                    line += " " + (s == sel ? "selected " : "npc ") + s.FullName + " saved listener set, registered " + BrrRegistered(fl.GetValue(sk)) + ";";
                }
                sBrrC0 = (int[])c.Clone();
                r["line"] = line;
                return r;
            }
            if (sBrrSkills.Count == 0 || sBrrC0 == null) throw new McpException("run op setup first");
            if (op == "trigger")
            {
                foreach (SocialNetworkingSkill sk in sBrrSkills) sk.AddEventListeners();
                r["line"] = "blogrelisten forced trigger: EA's AddEventListeners for " + sBrrSkills.Count + " bloggers";
                return r;
            }
            bool n = BrrRegistered(fl.GetValue(sBrrSkills[0])), h = BrrRegistered(fl.GetValue(sBrrSkills[1]));
            string verdict = n && h ? "FIXED" : "BROKEN";
            r["line"] = "blogrelisten forced: npc registered " + n + ", selected registered " + h + "; deltas fixed 10300=" + (c[10300] - sBrrC0[10300])
                + ", exempt 10302=" + (c[10302] - sBrrC0[10302]) + ", would 10303=" + (c[10303] - sBrrC0[10303]) + ", errors 10304=" + (c[10304] - sBrrC0[10304])
                + "; verdict: " + verdict;
            r["verdict"] = verdict;
            return r;
        }

        // Is the listener object registered for kGetMailSuccess in this session's EventTracker?
        static bool BrrRegistered(object listener)
        {
            if (listener == null || EventTracker.Instance == null) return false;
            FieldInfo f = typeof(EventTracker).GetField("mListeners", kBrrInst);
            Dictionary<ulong, Dictionary<ulong, List<EventListener>>> all = f == null ? null : f.GetValue(EventTracker.Instance) as Dictionary<ulong, Dictionary<ulong, List<EventListener>>>;
            Dictionary<ulong, List<EventListener>> byKey;
            if (all == null || !all.TryGetValue((ulong)EventTypeId.kGetMailSuccess, out byKey)) return false;
            foreach (List<EventListener> list in byKey.Values)
                foreach (EventListener l in list)
                {
                    DelegateListener d = l as DelegateListener;
                    if (d != null && d.Delegate != null && ReferenceEquals(d.Delegate.Target, listener)) return true;
                }
            return false;
        }
    }
}
