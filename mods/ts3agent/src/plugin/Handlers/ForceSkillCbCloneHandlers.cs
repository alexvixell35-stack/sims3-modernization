using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Skills;

namespace Ts3Agent
{
    // skillcbclone_force (repro skillcbclone-force, docs/4500): EA's Skill.Clone shares the prototype's level-up registration
    // list with every copy, and Skill.OnLoadFixup wires every listed owner into each copy it runs on.
    //   {op: "setup"}   picks a skill whose class keeps EA's base Clone and OnLoadFixup (no override side effects) and an
    //                   instantiated human Sim as the copies' owner. Two detached copies come from EA's own Clone on the
    //                   prototype (as SkillManager.AddElement makes them); nothing is added to any Sim.
    //   {op: "trigger"} a test owner that listens to copy A registers there (EA's RegisterForSkillLevelUpEvent, as an instrument
    //                   does); copy B is given the same list (every save made without the fix holds one shared list); then EA's
    //                   OnLoadFixup runs on copy B and on copy A, as a load does while the action of copy A's Sim goes on.
    //                   Then the owner unregisters and both events are cleared, so nothing stays wired.
    //   {op: "read"}    line "skillcbclone force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG".
    //                   BROKEN = copies share the list and the owner got wired into copy B (another Sim's copy);
    //                   FIXED = own lists, not wired into copy B, and STILL wired on copy A (the live listener is kept).
    public static partial class Handlers
    {
        static void RegisterForceSkillCbClone() { Dispatcher.Register("skillcbclone_force", ForceSkillCbClone); }

        sealed class ScfwOwner : ISkillCallbackUser
        {
            public int Hits;
            public Skill Listens;  // as mSkill of an instrument or mSkillBeingGained of a meter: the copy it belongs to
            public void OnLevel(int level) { Hits++; }
            public Skill.SkillLevelUpCallback GetSkillCallback() { return OnLevel; }
        }

        static readonly FieldInfo sScfwList = typeof(Skill).GetField("callbackObjects", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        static readonly FieldInfo sScfwEvent = typeof(Skill).GetField("SkillLevelUpEvent", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        static SkillNames sScfwGuid;
        static SimDescription sScfwOwnerDesc;
        static int[] sScfwBase, sScfwAfter;
        static bool sScfwShared, sScfwWiredB, sScfwWiredA;
        const int kScfwCloneFixed = 40600, kScfwCloneWould = 40601, kScfwLoadFixed = 40602, kScfwLoadWould = 40603, kScfwErr = 40604;

        static int[] ScfwCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 40605) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static bool ScfwWired(Skill s, ScfwOwner o)
        {
            Delegate d = sScfwEvent.GetValue(s) as Delegate;
            if (d == null) return false;
            foreach (Delegate x in d.GetInvocationList()) if (ReferenceEquals(x.Target, o)) return true;
            return false;
        }

        static bool ScfwBaseOnly(Type t)
        {
            const BindingFlags own = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
            for (; t != null && t != typeof(Skill); t = t.BaseType)
                foreach (MethodInfo m in t.GetMethods(own)) if (m.Name == "Clone" || m.Name == "OnLoadFixup") return false;
            return t != null;
        }

        static object ForceSkillCbClone(Args a)
        {
            RequireLive();
            if (sScfwList == null || sScfwEvent == null) throw new McpException("skillcbclone_force: Skill.callbackObjects / SkillLevelUpEvent not found");
            string op = a.Str("op", "read");
            if (op == "setup")
            {
                sScfwOwnerDesc = null;
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                    if (s != null && !s.HasBeenDestroyed && s.SimDescription != null && s.SimDescription.IsHuman) { sScfwOwnerDesc = s.SimDescription; break; }
                if (sScfwOwnerDesc == null) throw new McpException("skillcbclone_force: no instantiated human Sim");
                bool found = false;
                FieldInfo table = typeof(SkillManager).BaseType.GetField("sDictionary", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
                System.Collections.IDictionary skills = table == null ? null : table.GetValue(null) as System.Collections.IDictionary;
                if (skills == null) throw new McpException("skillcbclone_force: EA's skill table not found");
                foreach (object v in skills.Values)
                {
                    Skill p = v as Skill;
                    if (p == null || !ScfwBaseOnly(p.GetType())) continue;
                    sScfwGuid = p.Guid; found = true; break;
                }
                if (!found) throw new McpException("skillcbclone_force: no skill of " + skills.Count + " keeps EA's base Clone and OnLoadFixup");
                sScfwBase = null; sScfwAfter = null;
                Dictionary<string, object> r = Util.Obj();
                r["skill"] = sScfwGuid.ToString(); r["owner"] = sScfwOwnerDesc.FullName;
                return r;
            }
            if (sScfwOwnerDesc == null) throw new McpException("skillcbclone_force: run op setup first");
            if (op == "trigger")
            {
                Skill proto = SkillManager.GetStaticSkill(sScfwGuid);
                sScfwBase = (int[])ScfwCounters().Clone();
                Skill ca = proto.Clone(sScfwOwnerDesc), cb = proto.Clone(sScfwOwnerDesc);
                sScfwShared = ReferenceEquals(sScfwList.GetValue(ca), sScfwList.GetValue(cb));
                ScfwOwner o = new ScfwOwner();
                o.Listens = ca;
                ca.RegisterForSkillLevelUpEvent(o.OnLevel, o);
                object own = sScfwList.GetValue(cb);
                sScfwList.SetValue(cb, sScfwList.GetValue(ca));  // as in every save made without the fix
                try
                {
                    cb.OnLoadFixup();
                    ca.OnLoadFixup();
                    sScfwWiredB = ScfwWired(cb, o);
                    sScfwWiredA = ScfwWired(ca, o);
                }
                finally
                {
                    ca.UnRegisterForSkillLevelUpEvent(o.OnLevel, o);  // removes the owner from the (maybe shared) list
                    if (ReferenceEquals(sScfwList.GetValue(cb), sScfwList.GetValue(ca))) sScfwList.SetValue(cb, own);
                    sScfwEvent.SetValue(ca, null);
                    sScfwEvent.SetValue(cb, null);
                }
                sScfwAfter = (int[])ScfwCounters().Clone();
                Dictionary<string, object> t = Util.Obj();
                t["shared"] = sScfwShared; t["wired_other_copy"] = sScfwWiredB; t["wired_after_load"] = sScfwWiredA;
                return t;
            }
            if (op != "read") throw new McpException("skillcbclone_force: op setup|trigger|read");
            if (sScfwAfter == null) throw new McpException("skillcbclone_force: run op trigger before read");
            int[] c = sScfwAfter, b = sScfwBase;
            int would = c[kScfwCloneWould] - b[kScfwCloneWould] + c[kScfwLoadWould] - b[kScfwLoadWould];
            int fixd = c[kScfwCloneFixed] - b[kScfwCloneFixed] + c[kScfwLoadFixed] - b[kScfwLoadFixed];
            int err = c[kScfwErr] - b[kScfwErr];
            bool? on = ModOn("skillcbclone");
            string verdict = err > 0 ? "NOBUG" : sScfwShared && sScfwWiredB && would > 0 && fixd == 0 ? "BROKEN"
                : !sScfwShared && !sScfwWiredB && sScfwWiredA && fixd > 0 && would == 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "skillcbclone force (switch " + (on == true ? "on" : "off") + "): skill " + sScfwGuid + ", two copies from EA's Clone share the list "
                + sScfwShared + ", owner registered on copy A wired into copy B after OnLoadFixup " + sScfwWiredB + ", still on copy A " + sScfwWiredA
                + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            res["would"] = would; res["fixed"] = fixd; res["errors_40604"] = err;
            return res;
        }
    }
}
