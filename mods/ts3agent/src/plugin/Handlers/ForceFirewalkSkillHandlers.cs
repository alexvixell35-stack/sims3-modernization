using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.Skills;

namespace Ts3Agent
{
    // firewalkskill_force (repro firewalkskill-force, docs/2118): one call of EA's FirewalkPit+Firewalk.GetSkillWeights for the
    // active Sim, through a bound delegate on a Firewalk interaction made for the call (never queued; no pit is needed:
    // the method reads only the actor's Firewalking skill). The swapped body runs as from PickOutcome.
    //   answer: line "firewalkskill force (switch on|off): <sim>, Firewalking <level> of <max>, skill weights a/b/c/d; would
    //   <n>, fixed <n>, errors <n>; verdict: BROKEN|FIXED|NOBUG", the weights and the call's counter deltas.
    //   BROKEN = EA's weights kept and would (28500) up; FIXED = fixed (28501) up. The skill EA's call adds is removed
    //   again when the Sim did not have it.
    public static partial class Handlers
    {
        const int kFwfWould = 28500, kFwfFixed = 28501, kFwfErr = 28502;
        delegate float[] FwfWeightsFn();

        static void RegisterForceFirewalkSkill() { Dispatcher.Register("firewalkskill_force", ForceFirewalkSkill); }

        static object ForceFirewalkSkill(Args a)
        {
            RequireLive();
            Sim sim = Sim.ActiveActor;
            if (sim == null || sim.HasBeenDestroyed || sim.SkillManager == null) throw new McpException("firewalkskill_force: no active Sim");
            Type t = typeof(FirewalkPit).GetNestedType("Firewalk", BindingFlags.Public | BindingFlags.NonPublic);
            MethodInfo m = t == null ? null : t.GetMethod("GetSkillWeights", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly, null, Type.EmptyTypes, null);
            if (m == null) throw new McpException("firewalkskill_force: FirewalkPit+Firewalk.GetSkillWeights not found (Island Paradise missing?)");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kFwfErr) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or a package without FirewalkSkill.cs counters)");
            bool had = sim.SkillManager.GetElement(SkillNames.Firewalking) != null;
            InteractionInstance ii = (InteractionInstance)Activator.CreateInstance(t, true);
            ii.InstanceActor = sim;
            { FieldInfo fa = ii.GetType().GetField("Actor"); if (fa != null) fa.SetValue(ii, sim); }  // EA reads the typed Actor field, which InstanceActor does not set
            FwfWeightsFn fn = (FwfWeightsFn)Delegate.CreateDelegate(typeof(FwfWeightsFn), ii, m);  // bind-ok: the class's own (DeclaredOnly) method; Invoke on the swapped body throws TargetException
            int w0 = c[kFwfWould], f0 = c[kFwfFixed], e0 = c[kFwfErr];
            float[] w = fn();
            int would = c[kFwfWould] - w0, fixd = c[kFwfFixed] - f0, err = c[kFwfErr] - e0;
            Skill sk = sim.SkillManager.GetElement(SkillNames.Firewalking);
            int level = sk == null ? -1 : sk.SkillLevel, max = sk == null ? -1 : sk.MaxSkillLevel;
            if (!had && sk != null) sim.SkillManager.RemoveElement(SkillNames.Firewalking);
            string ws = w == null ? "null" : "";
            if (w != null) for (int i = 0; i < w.Length; i++) ws += (i > 0 ? "/" : "") + w[i].ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);
            bool? on = ModOn("firewalkskill");
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 ? "BROKEN" : fixd > 0 && would == 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> r = Util.Obj();
            r["line"] = "firewalkskill force (switch " + (on == true ? "on" : "off") + "): " + sim.FullName + ", Firewalking " + level + " of " + max + ", skill weights " + ws
                + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["weights"] = ws; r["would_" + kFwfWould] = would; r["fixed_" + kFwfFixed] = fixd; r["errors_" + kFwfErr] = err; r["verdict"] = verdict;
            return r;
        }
    }
}
