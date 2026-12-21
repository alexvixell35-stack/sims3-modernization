using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.PetSystems;

namespace Ts3Agent
{
    // herdleadgender_force (docs/2623 forced repro): {op: "setup"|"trigger"|"read"}.
    //   setup: a test-only WildHorsePool (EA's constructor; not registered with PetPoolManager, no alarm) whose ids are
    //          [a male pet, a female pet] from PetHousehold (horses first), mLeadHorseId 0.
    //   trigger: EA's GetLeadHorse on it.
    //   read: the lead's gender; BROKEN = the male (EA keeps a male first pick), FIXED = the female with the switch on;
    //         counter deltas since setup.
    public static partial class Handlers
    {
        static void RegisterForceHerdLeadGender() { Dispatcher.Register("herdleadgender_force", ForceHerdLeadGender); }

        static WildHorsePool sFhlPool;
        static int[] sFhlC0;
        static SimDescription sFhlLead;
        static bool sFhlTriggered;

        static SimDescription FhlPick(bool female)
        {
            SimDescription other = null;
            foreach (SimDescription sd in Household.PetHousehold.SimDescriptions)
            {
                if (sd == null || sd.IsFemale != female) continue;
                if (sd.IsHorse) return sd;
                if (other == null) other = sd;
            }
            return other;
        }

        static object ForceHerdLeadGender(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            bool? on = ModOn("herdleadgender");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 14470) throw new McpException("ts3fixes counters missing or too short (need slot 14470)");
            string sw = "switch " + (on == true ? "on" : "off");
            Dictionary<string, object> r = new Dictionary<string, object>();
            BindingFlags inst = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            if (op == "setup")
            {
                if (Household.PetHousehold == null) throw new McpException("no PetHousehold");
                SimDescription m = FhlPick(false), f = FhlPick(true);
                if (m == null || f == null) throw new McpException("PetHousehold needs a male and a female pet (male " + (m != null) + ", female " + (f != null) + ")");
                FieldInfo fIds = typeof(PetPool).GetField("mSimDescriptionIds", inst), fLead = typeof(WildHorsePool).GetField("mLeadHorseId", inst);
                if (fIds == null || fLead == null) throw new McpException("PetPool.mSimDescriptionIds / WildHorsePool.mLeadHorseId not found");
                sFhlPool = new WildHorsePool();
                fIds.SetValue(sFhlPool, new List<ulong> { m.SimDescriptionId, f.SimDescriptionId });
                fLead.SetValue(sFhlPool, 0UL);
                sFhlC0 = (int[])c.Clone();
                sFhlLead = null; sFhlTriggered = false;
                r["line"] = "herdleadgender force setup (" + sw + "): pool [male " + m.Species + " " + m.Age + ", female " + f.Species + " " + f.Age + "], no lead";
                return r;
            }
            if (sFhlPool == null || sFhlC0 == null) throw new McpException("run op setup first");
            if (op == "trigger")
            {
                sFhlLead = sFhlPool.GetLeadHorse();
                sFhlTriggered = true;
                r["line"] = "herdleadgender force trigger (" + sw + "): GetLeadHorse ran";
                return r;
            }
            if (!sFhlTriggered) throw new McpException("run op trigger first");
            int would = c[14470] - sFhlC0[14470], diff = c[13830] - sFhlC0[13830], stale = c[13831] - sFhlC0[13831], err = c[13832] - sFhlC0[13832];
            string lead = sFhlLead == null ? "none" : sFhlLead.IsFemale ? "the female" : "the male";
            string verdict = sFhlLead == null ? "NOBUG" : !sFhlLead.IsFemale ? "BROKEN" : on == true && diff > 0 ? "FIXED" : "NOBUG";
            r["line"] = "herdleadgender force (" + sw + "): lead of [male, female] is " + lead + "; deltas would 14470=" + would + ", fixed 13830=" + diff
                + ", stale 13831=" + stale + ", errors 13832=" + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = diff; r["errors"] = err; r["verdict"] = verdict;
            return r;
        }
    }
}
