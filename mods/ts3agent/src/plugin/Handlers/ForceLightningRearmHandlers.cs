using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Utilities;

namespace Ts3Agent
{
    // lightningrearm_force (repro lightningrearm-force, docs/2933): a Sim reset on the world lot clears the Sim's
    // DeleteOnReset alarms, so the Lightning Magnet moodlet stays and never strikes again.
    //   {op: "setup"}   picks an instantiated human NPC without the moodlet (one standing on the world lot first) and adds
    //                   Lightning Magnet with EA's BuffManager.AddElement (this arms the alarm). Snapshots the counters.
    //   {op: "trigger"} EA's own reset, Sim.SetObjectToReset (it runs on the next simulator pass). For an NPC that is not on
    //                   the world lot the step first calls EA's AlarmManager.Global.OnReset(sim), the call GameObject.DoReset
    //                   makes for a Sim on the world lot.
    //   {op: "read"}    line "lightningrearm force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" + counter deltas.
    //                   BROKEN = the moodlet is still there and its alarm is gone (would counter up);
    //                   FIXED = the alarm is armed again (fixed counter up).
    //   {op: "undo"}    removes the moodlet setup added.
    public static partial class Handlers
    {
        static void RegisterForceLightningRearm() { Dispatcher.Register("lightningrearm_force", ForceLightningRearm); }

        static Sim sLrfSim;
        static int[] sLrfBase;
        static bool sLrfArmedBefore, sLrfWorldLot, sLrfTriggered;
        const int kLrfWould = 31032, kLrfReset = 31030, kLrfErr = 31033;
        static readonly FieldInfo sLrfTimers = typeof(AlarmManager).GetField("mTimers", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);

        static int[] LrfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kLrfErr) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static BuffLightningMagnet.BuffInstanceLightningMagnet LrfBuff()
        {
            if (sLrfSim == null || sLrfSim.HasBeenDestroyed || sLrfSim.BuffManager == null) return null;
            return sLrfSim.BuffManager.GetElement(BuffNames.LightningMagnet) as BuffLightningMagnet.BuffInstanceLightningMagnet;
        }

        // Is the moodlet's alarm in the global manager (where every Sim alarm lives)?
        static bool LrfArmed()
        {
            BuffLightningMagnet.BuffInstanceLightningMagnet b = LrfBuff();
            if (b == null || b.mLightningAlarm == AlarmHandle.kInvalidHandle) return false;
            if (sLrfTimers == null || AlarmManager.Global == null) throw new McpException("lightningrearm_force: AlarmManager.mTimers not found");
            IDictionary t = sLrfTimers.GetValue(AlarmManager.Global) as IDictionary;
            return t != null && t.Contains(b.mLightningAlarm);
        }

        static bool LrfCandidate(Sim s)
        {
            return s != null && !s.HasBeenDestroyed && s.InWorld && s.SimDescription != null && s.IsHuman && s.IsNPC && !s.IsSelectable
                && s.InteractionQueue != null && s.BuffManager != null && !s.SimDescription.ToddlerOrBelow && s.LotCurrent != null
                && !s.BuffManager.HasElement(BuffNames.LightningMagnet);
        }

        static void LrfUndo()
        {
            Sim s = sLrfSim;
            sLrfSim = null; sLrfBase = null; sLrfTriggered = false;
            if (s != null && !s.HasBeenDestroyed && s.BuffManager != null) s.BuffManager.RemoveElement(BuffNames.LightningMagnet);
        }

        static object ForceLightningRearm(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "undo") { bool had = sLrfSim != null; LrfUndo(); r["undone"] = had; return r; }
            if (op == "setup")
            {
                LrfUndo();
                Sim pick = null;
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                {
                    if (!LrfCandidate(s)) continue;
                    if (pick == null) pick = s;
                    if (s.LotCurrent.IsWorldLot) { pick = s; break; }
                }
                if (pick == null) throw new McpException("lightningrearm_force: no instantiated human NPC in the world");
                if (!pick.BuffManager.AddElement(BuffNames.LightningMagnet, Origin.None))
                    throw new McpException("lightningrearm_force: EA's AddElement refused Lightning Magnet (Seasons not installed?)");
                sLrfSim = pick;
                sLrfArmedBefore = LrfArmed();
                sLrfBase = (int[])LrfCounters().Clone();
                r["npc"] = pick.FullName; r["world_lot"] = pick.LotCurrent.IsWorldLot; r["armed"] = sLrfArmedBefore;
                return r;
            }
            if (op == "buffs")
            {
                if (sLrfSim == null || sLrfSim.HasBeenDestroyed) throw new McpException("lightningrearm_force: the Sim is gone");
                foreach (BuffInstance b in sLrfSim.BuffManager.List) r[b.Guid.ToString()] = b.TimeoutCount;
                r["lot"] = sLrfSim.LotCurrent == null ? "none" : sLrfSim.LotCurrent.Name;
                return r;
            }
            if (sLrfSim == null || sLrfBase == null || sLrfSim.HasBeenDestroyed) throw new McpException("lightningrearm_force: run op setup first");
            if (op == "trigger")
            {
                sLrfWorldLot = sLrfSim.LotCurrent != null && sLrfSim.LotCurrent.IsWorldLot;
                if (!sLrfWorldLot) AlarmManager.Global.OnReset(sLrfSim);   // what GameObject.DoReset does for a Sim on the world lot
                sLrfSim.SetObjectToReset();
                sLrfTriggered = true;
                r["world_lot"] = sLrfWorldLot; r["armed_right_after"] = LrfArmed();
                return r;
            }
            if (op != "read") throw new McpException("lightningrearm_force: op setup|trigger|read|undo");
            if (!sLrfTriggered) throw new McpException("lightningrearm_force: run op trigger before read");
            int[] now = LrfCounters();
            int would = now[kLrfWould] - sLrfBase[kLrfWould], fix = now[kLrfReset] - sLrfBase[kLrfReset], err = now[kLrfErr] - sLrfBase[kLrfErr];
            bool has = LrfBuff() != null, armed = has && LrfArmed();
            bool? on = ModOn("lightningrearm");
            string verdict = err > 0 || !sLrfArmedBefore || !has ? "NOBUG"
                : !armed && would > 0 && fix == 0 ? "BROKEN"
                : armed && fix > 0 && would == 0 ? "FIXED" : "NOBUG";
            r["line"] = "lightningrearm force (switch " + (on == true ? "on" : "off") + "): " + sLrfSim.FullName + " has Lightning Magnet " + has
                + ", reset " + (sLrfWorldLot ? "on the world lot" : "with EA's world-lot alarm pass") + ", alarm armed before reset " + sLrfArmedBefore
                + ", after reset " + armed + "; left without alarm " + would + ", alarm armed again " + fix + ", errors " + err + "; verdict: " + verdict;
            r["would_31032"] = would; r["fixed_reset_31030"] = fix; r["errors_31033"] = err;
            return r;
        }
    }
}
