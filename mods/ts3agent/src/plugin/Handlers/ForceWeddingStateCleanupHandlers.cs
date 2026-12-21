using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Situations;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // weddingstatecleanup-force repro (ts3fixes WeddingStateCleanup.cs, docs/2544). WeddingCeremony.GatherRound.CleanUp skips
    // base.CleanUp(), so the state ends with its forced GatherRoundInteraction entries still in Situation.mInteractions (their
    // callbacks never cleared). Three NPCs from pick_sims (picked:1 ring giver, picked:2 ring receiver, picked:3 audience;
    // DtScope: never the active household, a selectable Sim or unknown scope).
    //   weddingstatecleanup_force {op: "setup", lot?}: the setup_sims steps (teleport, motives, autonomy off) on `lot` or the
    //     active household's home lot; notes the counters.
    //   weddingstatecleanup_force {op: "trigger"}: EA's own path: new WeddingCeremony(giver, receiver, [audience], lot, null)
    //     (CallOut, or RouteToWeddingArch if the lot has an arch), SetState(new GatherRound) (EA's TimeToGatherRound step),
    //     then Exit() (EA's cancel path): GatherRound.CleanUp runs. The ended GatherRound state is kept for "read".
    //   weddingstatecleanup_force {op: "read"}: line "weddingstatecleanup force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG"
    //     (BROKEN = forced interactions still listed on the ended state, FIXED = none left) plus the counter deltas since setup.
    public static partial class Handlers
    {
        static void RegisterForceWeddingStateCleanup()
        {
            Dispatcher.Register("weddingstatecleanup_force", ForceWeddingStateCleanup);
        }

        static readonly FieldInfo sFwscList = typeof(Situation).GetField("mInteractions", BindingFlags.Instance | BindingFlags.NonPublic);
        static Lot sFwscLot;
        static int[] sFwscBase;
        static Situation sFwscState;  // the GatherRound state "trigger" ended
        static int sFwscBefore;       // its forced interactions before the end

        static object ForceWeddingStateCleanup(Args a)
        {
            RequireLive();
            if (sFwscList == null) throw new McpException("weddingstatecleanup_force: Situation.mInteractions not found");
            string op = a.Str("op", "read");
            if (op == "setup") return FwscSetup(a);
            if (op == "trigger") return FwscTrigger();
            if (op == "read") return FwscRead();
            throw new McpException("weddingstatecleanup_force: op setup, trigger or read");
        }

        static List<Sim> FwscSims()
        {
            if (Util.Picked.Count < 3) throw new McpException("weddingstatecleanup_force: " + Util.Picked.Count + " picked, needs 3 (pick_sims)");
            List<Sim> l = new List<Sim>();
            for (int i = 0; i < 3; i++)
            {
                SimDescription sd = SimDescription.Find(Util.Picked[i]);
                if (sd == null || !Util.InWorldNow(sd)) throw new McpException("weddingstatecleanup_force: picked:" + (i + 1) + " left the world");
                string why = DtScope(sd.CreatedSim);
                if (why != null) throw new McpException("weddingstatecleanup_force: refused, " + sd.FullName + " is " + why);
                l.Add(sd.CreatedSim);
            }
            return l;
        }

        static int[] FwscCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 14210) throw new McpException("weddingstatecleanup_force: ts3fixes counters missing or too short (old ts3fixes build?)");
            return (int[])c.Clone();
        }

        static int FwscLeft(Situation s)
        {
            ICollection l = sFwscList.GetValue(s) as ICollection;
            return l == null ? 0 : l.Count;
        }

        static object FwscSetup(Args a)
        {
            List<Sim> sims = FwscSims();
            Lot lot = a.Has("lot") ? FindLotByName(a.Str("lot")) : (Household.ActiveHousehold == null ? null : Household.ActiveHousehold.LotHome);
            if (lot == null) throw new McpException("weddingstatecleanup_force: no lot (no active household home lot; pass lot)");
            List<object> setup = SetupSimsAt(sims, lot, lot.GetCenterPosition(), true, true, true, false);
            foreach (Sim s in sims)
                if (s.LotCurrent != lot) throw new McpException("weddingstatecleanup_force: " + s.FullName + " is not on " + lot.Name + " after the teleport");
            sFwscLot = lot;
            sFwscBase = FwscCounters();
            sFwscState = null;
            Dictionary<string, object> r = Util.Obj();
            r["lot"] = lot.Name;
            r["setup"] = setup;
            return r;
        }

        static object FwscTrigger()
        {
            if (sFwscLot == null || sFwscBase == null) throw new McpException("weddingstatecleanup_force: run op setup first");
            List<Sim> sims = FwscSims();
            Sim giver = sims[0], receiver = sims[1];
            List<Sim> audience = new List<Sim>();
            audience.Add(sims[2]);
            WeddingCeremony w = new WeddingCeremony(giver, receiver, audience, sFwscLot, null);
            string first = w.Child == null ? "none" : w.Child.GetType().Name;
            if (!(w.Child is WeddingCeremony.GatherRound)) w.SetState(new WeddingCeremony.GatherRound(w));
            Situation g = w.Child as WeddingCeremony.GatherRound;
            if (g == null) { w.Exit(); throw new McpException("weddingstatecleanup_force: the ceremony did not reach GatherRound (state " + (w.Child == null ? "none" : w.Child.GetType().Name) + ")"); }
            int before = FwscLeft(g);
            if (before == 0) { w.Exit(); throw new McpException("weddingstatecleanup_force: GatherRound forced no interaction (audience " + sims[2].FullName + " not valid to push: other lot or filming)"); }
            w.Exit();
            foreach (Sim s in sims) s.InteractionQueue.CancelAllInteractions();  // the CallOver / GatherRound entries the ended wedding queued
            sFwscState = g;
            sFwscBefore = before;
            Dictionary<string, object> r = Util.Obj();
            r["first_state"] = first;
            r["forced_before_end"] = before;
            r["exited"] = g.SituationExited;
            return r;
        }

        static object FwscRead()
        {
            if (sFwscState == null || sFwscBase == null) throw new McpException("weddingstatecleanup_force: run op setup and trigger first");
            bool? on = ModOn("weddingstatecleanup");
            if (on == null) throw new McpException("weddingstatecleanup_force: ts3fixes not loaded");
            int[] c = FwscCounters();
            int would = c[14210] - sFwscBase[14210], fixd = c[13440] - sFwscBase[13440], errors = c[13441] - sFwscBase[13441];
            int left = FwscLeft(sFwscState);
            string verdict = left > 0 ? "BROKEN" : sFwscBefore > 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> r = Util.Obj();
            r["line"] = "weddingstatecleanup force (switch " + (on.Value ? "on" : "off") + "): GatherRound ended with " + left + " of "
                + sFwscBefore + " forced interactions still listed; would +" + would + ", fixed +" + fixd + ", errors +" + errors + "; verdict: " + verdict;
            r["would"] = would;
            r["fixed"] = fixd;
            r["errors"] = errors;
            return r;
        }
    }
}
