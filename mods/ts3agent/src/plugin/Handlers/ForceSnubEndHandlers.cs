using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.ChildAndTeenUpdates;
using Sims3.Gameplay.Socializing;

namespace Ts3Agent
{
    // snubend_force (docs/2109 forced repro): an NPC starts snubbing another Sim through EA's SnubManager.StartSnubbing, then
    // EA's own NPC timeout (OnSnubTimeout, the alarm's callback) and EA's StopSnubbing (what Stop Snub and the apology call)
    // run, and EA's IsSnubbing is asked after each. Test only.
    //   {op: "setup"}    picks an instantiated human NPC that snubs nobody (a teen first) and a second human (the selected
    //                    Sim first), calls StartSnubbing(npc, other). Snapshots the counters.
    //   {op: "trigger"}  npc.mSnubManager.OnSnubTimeout(); IsSnubbing; StopSnubbing(npc, other); IsSnubbing.
    //   {op: "read"}     line "snubend force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" + counter deltas.
    //   {op: "undo"}     ends the test snub whatever the switch says (list, topic, broadcaster, start time, buff).
    // BROKEN = still snubbing after the timeout and after StopSnubbing; FIXED = the timeout ended it.
    public static partial class Handlers
    {
        static void RegisterForceSnubEnd() { Dispatcher.Register("snubend_force", ForceSnubEnd); }

        static readonly int[] kFseSlots = { 28405, 28400, 28401, 28406 };
        static readonly string[] kFseNames = { "would", "fixed", "fixed_stop", "errors" };
        static int[] sFseBase;
        static Sim sFseNpc, sFseOther;
        static bool sFseTriggered, sFseAfterTimeout, sFseStopRet, sFseAfterStop;

        static int[] FseCounters1341()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            int[] r = new int[kFseSlots.Length];
            for (int i = 0; i < r.Length; i++) r[i] = c != null && c.Length > kFseSlots[i] ? c[kFseSlots[i]] : 0;
            return r;
        }

        static bool FseHuman(Sim s)
        {
            return s != null && !s.HasBeenDestroyed && s.InWorld && s.SimDescription != null && s.IsHuman && s.InteractionQueue != null
                && s.BuffManager != null && !s.SimDescription.ToddlerOrBelow;
        }

        static void FseUndo()
        {
            Sim n = sFseNpc, o = sFseOther;
            sFseNpc = null; sFseOther = null; sFseTriggered = false;
            if (n == null || n.HasBeenDestroyed || n.mSnubManager == null) return;
            n.mSnubManager.ListOfSnubTargets = null;
            n.mSnubManager.StopSnubBroadcaster();
            ActiveTopic.RemoveTopicFromSim(n, "IsSnubbing");
            if (o == null || o.SimDescription == null) return;
            Relationship r = Relationship.Get(n.SimDescription, o.SimDescription, false);
            if (r != null) r.mSnubStartTime[r.SimDescriptionA == n.SimDescription ? 0 : 1].Ticks = 0L;
            if (!o.HasBeenDestroyed && o.BuffManager != null) o.BuffManager.RemoveElement(BuffNames.BeingIgnored, n.SimDescription.SimDescriptionId);
        }

        static object ForceSnubEnd(Args a)
        {
            string op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "undo") { bool had = sFseNpc != null; FseUndo(); r["undone"] = had; return r; }
            if (op == "setup")
            {
                FseUndo();
                Sim npc = null, other = FseHuman(Sim.ActiveActor) ? Sim.ActiveActor : null;
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                {
                    if (!FseHuman(s) || s.IsSelectable || !s.IsNPC || s == other) continue;
                    if (s.mSnubManager != null && s.mSnubManager.ListOfSnubTargets != null) continue;
                    if (npc == null || (s.SimDescription.Teen && !npc.SimDescription.Teen)) npc = s;
                    if (npc.SimDescription.Teen) break;
                }
                if (npc != null && other == null)
                    foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                        if (FseHuman(s) && s != npc) { other = s; break; }
                if (npc == null || other == null) throw new McpException("snubend_force: needs an instantiated human NPC that snubs nobody and a second human Sim");
                SnubManager.StartSnubbing(npc, other);
                if (!SnubManager.IsSnubbing(npc, other.SimDescription)) throw new McpException("snubend_force: EA's StartSnubbing did not start the snub");
                sFseNpc = npc; sFseOther = other;
                sFseBase = FseCounters1341();
                r["npc"] = npc.FullName; r["other"] = other.FullName;
                return r;
            }
            if (sFseNpc == null || sFseBase == null) throw new McpException("snubend_force: run op setup first");
            if (op == "trigger")
            {
                if (sFseNpc.HasBeenDestroyed || sFseNpc.mSnubManager == null) throw new McpException("snubend_force: the NPC is gone");
                sFseNpc.mSnubManager.OnSnubTimeout();
                sFseAfterTimeout = SnubManager.IsSnubbing(sFseNpc, sFseOther.SimDescription);
                sFseStopRet = SnubManager.StopSnubbing(sFseNpc, sFseOther.SimDescription);
                sFseAfterStop = SnubManager.IsSnubbing(sFseNpc, sFseOther.SimDescription);
                sFseTriggered = true;
                r["snubbing_after_timeout"] = sFseAfterTimeout; r["stop_returned"] = sFseStopRet; r["snubbing_after_stop"] = sFseAfterStop;
                return r;
            }
            if (op != "read") throw new McpException("snubend_force: op setup|trigger|read|undo");
            bool? on = ModOn("snubend");
            int[] now = FseCounters1341();
            string deltas = "";
            for (int i = 0; i < now.Length; i++)
            {
                int dv = now[i] - sFseBase[i];
                r[kFseNames[i] + "_delta"] = dv;
                deltas += (i > 0 ? ", " : "") + kFseNames[i] + " " + kFseSlots[i] + " +" + dv;
            }
            string verdict = !sFseTriggered ? "NOBUG" : sFseAfterTimeout && sFseAfterStop ? "BROKEN" : !sFseAfterTimeout && !sFseAfterStop ? "FIXED" : "NOBUG";
            r["line"] = "snubend force (switch " + (on == true ? "on" : "off") + "): " + sFseNpc.FullName + " snubs " + sFseOther.FullName
                + "; after EA's OnSnubTimeout IsSnubbing " + sFseAfterTimeout + ", StopSnubbing returned " + sFseStopRet + ", then IsSnubbing "
                + sFseAfterStop + "; " + deltas + "; verdict: " + verdict;
            return r;
        }
    }
}
