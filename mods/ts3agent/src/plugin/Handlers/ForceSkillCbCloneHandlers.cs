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

        sealed class ScfOwner : ISkillCallbackUser
        {
            public int Hits;
            public Skill Listens;  // as mSkill of an instrument or mSkillBeingGained of a meter: the copy it belongs to
            public void OnLevel(int level) { Hits++; }
            public Skill.SkillLevelUpCallback GetSkillCallback() { return OnLevel; }
        }

        static readonly FieldInfo sScfList = typeof(Skill).GetField("callbackObjects", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        static readonly FieldInfo sScfEvent = typeof(Skill).GetField("SkillLevelUpEvent", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        static SkillNames sScfGuid;
        static SimDescription sScfOwnerDesc;
        static int[] sScfBase, sScfAfter;
        static bool sScfShared, sScfWiredB, sScfWiredA;
        const int kScfCloneFixed = 40600, kScfCloneWould = 40601, kScfLoadFixed = 40602, kScfLoadWould = 40603, kScfErr = 40604;

        static int[] ScfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 40605) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static bool ScfWired(Skill s, ScfOwner o)
        {
            Delegate d = sScfEvent.GetValue(s) as Delegate;
            if (d == null) return false;
            foreach (Delegate x in d.GetInvocationList()) if (ReferenceEquals(x.Target, o)) return true;
            return false;
        }

        static bool ScfBaseOnly(Type t)
        {
            MethodInfo c = t.GetMethod("Clone", new Type[] { typeof(SimDescription) }), f = t.GetMethod("OnLoadFixup", Type.EmptyTypes);
            return c != null && f != null && c.DeclaringType == typeof(Skill) && f.DeclaringType == typeof(Skill);
        }

        static object ForceSkillCbClone(Args a)
        {
            RequireLive();
            if (sScfList == null || sScfEvent == null) throw new McpException("skillcbclone_force: Skill.callbackObjects / SkillLevelUpEvent not found");
            string op = a.Str("op", "read");
            if (op == "setup")
            {
                sScfOwnerDesc = null;
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                    if (s != null && !s.HasBeenDestroyed && s.SimDescription != null && s.SimDescription.IsHuman) { sScfOwnerDesc = s.SimDescription; break; }
                if (sScfOwnerDesc == null) throw new McpException("skillcbclone_force: no instantiated human Sim");
                bool found = false;
                foreach (SkillNames g in Enum.GetValues(typeof(SkillNames)))
                {
                    Skill p = SkillManager.GetStaticSkill(g);
                    if (p == null || !ScfBaseOnly(p.GetType())) continue;
                    sScfGuid = g; found = true; break;
                }
                if (!found) throw new McpException("skillcbclone_force: no skill keeps EA's base Clone and OnLoadFixup");
                sScfBase = null; sScfAfter = null;
                Dictionary<string, object> r = Util.Obj();
                r["skill"] = sScfGuid.ToString(); r["owner"] = sScfOwnerDesc.FullName;
                return r;
            }
            if (sScfOwnerDesc == null) throw new McpException("skillcbclone_force: run op setup first");
            if (op == "trigger")
            {
                Skill proto = SkillManager.GetStaticSkill(sScfGuid);
                sScfBase = (int[])ScfCounters().Clone();
                Skill ca = proto.Clone(sScfOwnerDesc), cb = proto.Clone(sScfOwnerDesc);
                sScfShared = ReferenceEquals(sScfList.GetValue(ca), sScfList.GetValue(cb));
                ScfOwner o = new ScfOwner();
                o.Listens = ca;
                ca.RegisterForSkillLevelUpEvent(o.OnLevel, o);
                object own = sScfList.GetValue(cb);
                sScfList.SetValue(cb, sScfList.GetValue(ca));  // as in every save made without the fix
                try
                {
                    cb.OnLoadFixup();
                    ca.OnLoadFixup();
                    sScfWiredB = ScfWired(cb, o);
                    sScfWiredA = ScfWired(ca, o);
                }
                finally
                {
                    ca.UnRegisterForSkillLevelUpEvent(o.OnLevel, o);  // removes the owner from the (maybe shared) list
                    if (ReferenceEquals(sScfList.GetValue(cb), sScfList.GetValue(ca))) sScfList.SetValue(cb, own);
                    sScfEvent.SetValue(ca, null);
                    sScfEvent.SetValue(cb, null);
                }
                sScfAfter = (int[])ScfCounters().Clone();
                Dictionary<string, object> t = Util.Obj();
                t["shared"] = sScfShared; t["wired_other_copy"] = sScfWiredB; t["wired_after_load"] = sScfWiredA;
                return t;
            }
            if (op != "read") throw new McpException("skillcbclone_force: op setup|trigger|read");
            if (sScfAfter == null) throw new McpException("skillcbclone_force: run op trigger before read");
            int[] c = sScfAfter, b = sScfBase;
            int would = c[kScfCloneWould] - b[kScfCloneWould] + c[kScfLoadWould] - b[kScfLoadWould];
            int fixd = c[kScfCloneFixed] - b[kScfCloneFixed] + c[kScfLoadFixed] - b[kScfLoadFixed];
            int err = c[kScfErr] - b[kScfErr];
            bool? on = ModOn("skillcbclone");
            string verdict = err > 0 ? "NOBUG" : sScfShared && sScfWiredB && would > 0 && fixd == 0 ? "BROKEN"
                : !sScfShared && !sScfWiredB && sScfWiredA && fixd > 0 && would == 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "skillcbclone force (switch " + (on == true ? "on" : "off") + "): skill " + sScfGuid + ", two copies from EA's Clone share the list "
                + sScfShared + ", owner registered on copy A wired into copy B after OnLoadFixup " + sScfWiredB + ", still on copy A " + sScfWiredA
                + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            res["would"] = would; res["fixed"] = fixd; res["errors_40604"] = err;
            return res;
        }
    }
}
