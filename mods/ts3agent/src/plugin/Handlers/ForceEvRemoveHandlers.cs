using System;
using System.Collections.Generic;
using Sims3.Gameplay.EventSystem;

namespace Ts3Agent
{
    // evremove_force (repros evremoveskip-force and evthrowkeep-force, docs/3100). Uses only EventTracker's public
    // calls and an event id nothing in the game sends or listens for (kTextureCompositorUsed), on the global bucket.
    //   {op: "skip"}  adds three listeners A, B, C in that order; A's callback removes B (what an owner does when it is
    //                 cancelled or completed by a sibling). Sends the event once. EA: B is still called (the removal is
    //                 queued until the walk ends). Line "evremoveskip force (switch off|on): removed listener called N,
    //                 later listener called M, removed still registered X; would .., tombed .., skipped .., errors ..;
    //                 verdict: BROKEN|FIXED|NOBUG". BROKEN = B called once, would 32200 +1; FIXED = B not called, C called
    //                 once, tombed 32201 +1, skipped 32202 +1. The listeners are taken out again in every case.
    //   {op: "keep"}  adds one listener whose callback always throws and sends the event three times. EA: the listener is
    //                 gone after the first send. Line "evthrowkeep force (switch off|on): registered after sends a,b,c;
    //                 would .., kept .., dropped .., errors ..; verdict: BROKEN|FIXED|NOBUG". BROKEN = 0,0,0 and would
    //                 32208 +1; FIXED = 1,1,0 (kept twice, removed at the third throw), kept 32209 +2, dropped 32210 +1.
    public static partial class Handlers
    {
        static void RegisterForceEvRemove() { Dispatcher.Register("evremove_force", ForceEvRemove); }

        const EventTypeId kEvrId = EventTypeId.kTextureCompositorUsed;
        static EventListener sEvrB;
        static int sEvrBCalls, sEvrCCalls;

        static int[] EvrCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 32211) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return (int[])c.Clone();
        }

        static ListenerAction EvrA(Event e) { if (sEvrB != null) EventTracker.RemoveListener(sEvrB); return ListenerAction.Keep; }
        static ListenerAction EvrB(Event e) { sEvrBCalls++; return ListenerAction.Keep; }
        static ListenerAction EvrC(Event e) { sEvrCCalls++; return ListenerAction.Keep; }
        static ListenerAction EvrThrow(Event e) { throw new InvalidOperationException("evremove_force test throw"); }

        static object ForceEvRemove(Args a)
        {
            RequireLive();
            if (EventTracker.Instance == null) throw new McpException("evremove_force: no EventTracker (no world loaded)");
            string op = a.Str("op", "skip");
            Dictionary<string, object> res = Util.Obj();
            if (op == "skip")
            {
                EventListener la = null, lc = null;
                int[] before = EvrCounters(), after;
                bool still;
                sEvrBCalls = 0; sEvrCCalls = 0;
                try
                {
                    la = EventTracker.AddListener(kEvrId, EvrA);
                    sEvrB = EventTracker.AddListener(kEvrId, EvrB);
                    lc = EventTracker.AddListener(kEvrId, EvrC);
                    EventTracker.SendEvent(kEvrId);
                    still = EventTracker.ContainsListener(sEvrB);
                    after = EvrCounters();
                }
                finally
                {
                    EventListener lb = sEvrB; sEvrB = null;
                    if (la != null) EventTracker.RemoveListener(la);
                    if (lb != null) EventTracker.RemoveListener(lb);
                    if (lc != null) EventTracker.RemoveListener(lc);
                }
                int would = after[32200] - before[32200], tombed = after[32201] - before[32201], skipped = after[32202] - before[32202], err = after[32203] - before[32203];
                bool? on = ModOn("evremoveskip");
                string verdict = err > 0 || still || sEvrCCalls != 1 ? "NOBUG" : sEvrBCalls == 1 && would == 1 && tombed == 0 ? "BROKEN"
                    : sEvrBCalls == 0 && tombed == 1 && skipped == 1 && would == 0 ? "FIXED" : "NOBUG";
                res["line"] = "evremoveskip force (switch " + (on == true ? "on" : "off") + "): removed listener called " + sEvrBCalls + ", later listener called " + sEvrCCalls
                    + ", removed still registered " + still + "; would " + would + ", tombed " + tombed + ", skipped " + skipped + ", errors " + err + "; verdict: " + verdict;
                res["would_32200"] = would; res["tombed_32201"] = tombed; res["skipped_32202"] = skipped; res["errors_32203"] = err;
                return res;
            }
            if (op == "keep")
            {
                EventListener lt = null;
                int[] before = EvrCounters(), after;
                int[] reg = new int[3];
                try
                {
                    lt = EventTracker.AddListener(kEvrId, EvrThrow);
                    for (int i = 0; i < 3; i++)
                    {
                        EventTracker.SendEvent(kEvrId);
                        reg[i] = EventTracker.ContainsListener(lt) ? 1 : 0;
                    }
                    after = EvrCounters();
                }
                finally { if (lt != null) EventTracker.RemoveListener(lt); }
                int would = after[32208] - before[32208], kept = after[32209] - before[32209], dropped = after[32210] - before[32210];
                int err = after[32211] - before[32211] + after[32203] - before[32203];
                bool? on = ModOn("evthrowkeep");
                string seq = reg[0] + "," + reg[1] + "," + reg[2];
                string verdict = err > 0 ? "NOBUG" : seq == "0,0,0" && would == 1 && kept == 0 ? "BROKEN" : seq == "1,1,0" && kept == 2 && dropped == 1 && would == 0 ? "FIXED" : "NOBUG";
                res["line"] = "evthrowkeep force (switch " + (on == true ? "on" : "off") + "): registered after sends " + seq
                    + "; would " + would + ", kept " + kept + ", dropped " + dropped + ", errors " + err + "; verdict: " + verdict;
                res["would_32208"] = would; res["kept_32209"] = kept; res["dropped_32210"] = dropped; res["errors"] = err;
                return res;
            }
            throw new McpException("evremove_force: op skip|keep");
        }
    }
}
