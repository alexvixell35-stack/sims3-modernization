using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Objects.Plumbing;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // bcastdispose_force (repro bcastdispose-forced, docs/2470): one own sink, held by reference through all three ops. The
    // generic steps (buy_object, @type:Sink, remove_objects) hit two sinks in the run of 2026-12-26: the bought one stood
    // outside the home lot, so @type:Sink took the nearest household sink for the broadcaster and the bought one was destroyed.
    //   {op: "place"}   a copy of a sink of this world on a lot that does not simulate
    //   {op: "destroy"} EA's StartDisgustEffect on it (the state a sponge bath cut short leaves), then EA's Destroy
    //   {op: "read"}    a later step, because the engine disposes the object only after the script yields:
    //                   line "bcastdispose force (switch off|on): ...; verdict: BROKEN|FIXED|VOID|UNEXPECTED"
    //                   BROKEN = sink gone, would 16350 up, the broadcaster still holds the sink;
    //                   FIXED = sink gone, ended 13080 up, the broadcaster let go of it. Errors 13081 must stay 0.
    public static partial class Handlers
    {
        const int kBcfEnded = 13080, kBcfErrors = 13081, kBcfWould = 16350;
        static Sink sBcfSink;
        static ReactionBroadcaster sBcfCast;
        static int[] sBcfBase;

        static int[] BcfRead()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kBcfWould) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return new int[] { c[kBcfEnded], c[kBcfErrors], c[kBcfWould] };
        }

        static object BcastDisposeForce(Args a)
        {
            RequireLive();
            Dictionary<string, object> r = Util.Obj();
            switch (a.Str("op"))
            {
                case "place": r["line"] = BcfPlace(); return r;
                case "destroy": r["line"] = BcfDestroy(); return r;
                case "read": r["line"] = BcfVerdict(); return r;
                default: throw new McpException("bcastdispose_force: op place | destroy | read");
            }
        }

        static string BcfPlace()
        {
            // A lot that does not simulate: on the active lot EA's full-lot Lot.UpdateReactions drops the broadcaster of a destroyed
            // object in its next pass, so the leftover is gone before a later step can read it (run of 2026-12-26).
            Lot far = null;
            foreach (object o in LotManager.AllLots)
            {
                Lot l = o as Lot;
                if (l != null && !l.IsWorldLot && !l.ShouldSimulate && l != Household.ActiveHousehold.LotHome) { far = l; break; }
            }
            if (far == null) throw new McpException("bcastdispose_force: every lot of this world simulates");
            sBcfCast = null; sBcfBase = null; sBcfSink = null;
            foreach (Sink t in Sims3.Gameplay.Queries.GetObjects<Sink>())
            {
                if (t == null || t.HasBeenDestroyed || !t.InWorld) continue;
                sBcfSink = GlobalFunctions.CreateObjectOutOfWorld(t.GetResourceKey()) as Sink;
                if (sBcfSink != null) break;
            }
            if (sBcfSink == null) throw new McpException("bcastdispose_force: no sink in this world to copy");
            sBcfSink.SetPosition(far.GetCenterPosition()); // where it stands does not matter, the lot does
            sBcfSink.AddToWorld();
            return "bcastdispose force: sink placed on a far lot " + (sBcfSink.LotCurrent == far);
        }

        static string BcfDestroy()
        {
            if (sBcfSink == null || sBcfSink.HasBeenDestroyed) throw new McpException("bcastdispose_force: no sink, run op place first");
            if (sBcfSink.LotCurrent == null) throw new McpException("bcastdispose_force: the sink is on no lot");
            const BindingFlags f = BindingFlags.Instance | BindingFlags.NonPublic;
            MethodInfo start = typeof(Sink).GetMethod("StartDisgustEffect", f);
            FieldInfo cast = typeof(Sink).GetField("mDisgustedEffectBroadcast", f);
            if (start == null || cast == null) throw new McpException("bcastdispose_force: Sink.StartDisgustEffect / mDisgustedEffectBroadcast not found");
            start.Invoke(sBcfSink, null);
            sBcfCast = cast.GetValue(sBcfSink) as ReactionBroadcaster;
            if (sBcfCast == null || sBcfCast.BroadcastingObject == null) throw new McpException("bcastdispose_force: EA made no broadcaster");
            sBcfBase = BcfRead();
            sBcfSink.Destroy();
            return "bcastdispose force: broadcaster set, sink destroyed";
        }

        static string BcfVerdict()
        {
            if (sBcfBase == null) throw new McpException("bcastdispose_force: run op destroy first");
            int[] c = BcfRead();
            int ended = c[0] - sBcfBase[0], errors = c[1] - sBcfBase[1], would = c[2] - sBcfBase[2];
            bool gone = sBcfSink.HasBeenDestroyed, holds = sBcfCast.BroadcastingObject != null, on = ModOn("bcastdispose") == true;
            string verdict = !gone ? "VOID" : errors == 0 && !on && would >= 1 && ended == 0 && holds ? "BROKEN"
                : errors == 0 && on && ended >= 1 && would == 0 && !holds ? "FIXED" : "UNEXPECTED";
            return "bcastdispose force (switch " + (on ? "on" : "off") + "): sink gone " + gone + ", broadcaster holds it " + holds
                + "; would " + would + ", ended " + ended + ", errors " + errors + "; verdict: " + verdict;
        }
    }
}
