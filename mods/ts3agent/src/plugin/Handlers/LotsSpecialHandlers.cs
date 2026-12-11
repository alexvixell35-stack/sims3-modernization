using System;
using System.Collections.Generic;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Environment;
using Sims3.Gameplay.Opportunities;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // docs/370 §59 special-lot repros (queue clouded-special-1205): the two things no op could do before. Both act as the
    // selected household Sim (or sim:) through EA's own paths, like a player's pick; nothing here changes a Sim directly.
    public static partial class Handlers
    {
        static void RegisterLotsSpecial()
        {
            Dispatcher.Register("opp_accept", OppAccept);
            Dispatcher.Register("opp_state", OppState);
            Dispatcher.Register("scuba_dive", ScubaDive);
            Dispatcher.Register("scuba_state", ScubaState);
        }

        // ---- World Adventures opportunity -----------------------------------------------------------------------------------
        static string sOppPhase = "none", sOppName = "", sOppError = "";
        static long sOppId;
        static bool sOppActive;

        // opp_accept {sim?, name?, category?}: the Sim accepts one opportunity through OpportunityManager.AddOpportunityNow (EA's own
        // accept path: SetupObjectsPreAcceptance / SetupObjectsPostAcceptance run, the key readers with them). name = an
        // OpportunityNames value; without it the first adventure of the current vacation world (category: AdventureEgypt /
        // AdventureChina / AdventureFrance, default by world) that the Sim's manager reports available. Runs as a game task
        // (an accept may open a dialog); poll opp_state. Returns {started}.
        static object OppAccept(Args a)
        {
            RequireLive();
            Sim s = a.Has("sim") ? Util.FindSim(a, "sim") : Util.ActiveSim();
            if (s.OpportunityManager == null) throw new McpException(s.FullName + " has no OpportunityManager");
            string want = a.Str("name", null);
            WorldName w = GameUtils.GetCurrentWorld();
            string cat = a.Str("category", w == WorldName.Egypt ? "AdventureEgypt" : w == WorldName.China ? "AdventureChina" : w == WorldName.France ? "AdventureFrance" : "AdventureEgypt");
            OpportunityNames pick = OpportunityNames.Undefined;
            if (want != null) pick = (OpportunityNames)Enum.Parse(typeof(OpportunityNames), want, true);
            else
            {
                List<string> tried = new List<string>();
                foreach (OpportunityNames n in Enum.GetValues(typeof(OpportunityNames)))
                {
                    Opportunity proto = OpportunityManager.GetStaticOpportunity(n);
                    if (proto == null) continue;
                    bool inCat = cat == "AdventureEgypt" ? proto.IsAdventureEgypt : cat == "AdventureChina" ? proto.IsAdventureChina : cat == "AdventureFrance" ? proto.IsAdventureFrance : proto.IsAdventure;
                    if (!inCat) continue;
                    tried.Add(n.ToString());
                    bool ok = false;
                    try { ok = s.OpportunityManager.IsOpportunityAvailable(n) && proto.IsAvailable(s) && s.OpportunityManager.GetOpportunity(n) == null; } catch (Exception) { }
                    if (ok) { pick = n; break; }
                }
                if (pick == OpportunityNames.Undefined) throw new McpException("no available " + cat + " opportunity for " + s.FullName + " in " + w + " (" + tried.Count + " of the category checked)");
            }
            sOppPhase = "running"; sOppName = pick.ToString(); sOppId = (long)pick; sOppError = ""; sOppActive = false;
            OpportunityNames name = pick;
            RunAsync("opp_accept " + name, delegate
            {
                try
                {
                    bool added = s.OpportunityManager.AddOpportunityNow(name, false, false);
                    sOppActive = s.OpportunityManager.GetOpportunity(name) != null;
                    sOppPhase = added && sOppActive ? "accepted" : "refused";
                }
                catch (Exception e) { sOppError = DescribeError(e); sOppPhase = "error"; throw; }
            });
            Dictionary<string, object> r = Util.Obj();
            r["started"] = name.ToString();
            r["id"] = (long)name;
            r["sim"] = s.FullName;
            r["world"] = w.ToString();
            return r;
        }

        // opp_state: {phase: none|running|accepted|refused|error, name, id, active, error}. accepted = the manager holds it now.
        static object OppState(Args a)
        {
            Dictionary<string, object> r = Util.Obj();
            r["phase"] = sOppPhase;
            r["name"] = sOppName;
            r["id"] = sOppId;
            r["active"] = sOppActive;
            r["error"] = sOppError;
            return r;
        }

        // ---- scuba dive (Island Paradise) ----------------------------------------------------------------------------------------
        static bool sScubaSeen;
        static string sScubaInteraction = "";

        static List<Lot> DiveLots()
        {
            List<Lot> l = new List<Lot>();
            foreach (Lot lot in LotManager.AllLots) if (lot != null && !lot.IsWorldLot && lot.IsDivingLot) l.Add(lot);
            return l;
        }

        static ScubaBuoy BuoyOn(Lot lot)
        {
            foreach (ScubaBuoy b in Sims3.Gameplay.Queries.GetObjects<ScubaBuoy>())
                if (b != null && b.InWorld && !b.HasBeenDestroyed && (lot == null || b.LotCurrent == lot)) return b;
            return null;
        }

        // scuba_dive {sim?, lot?}: phase "visit" when the dive lot is not loaded around the Sim yet (queues a player-directed GoTo to the
        // first dive lot, or lot:, so a born dive lot pages in at the destination); phase "queued" once the Sim stands on a dive lot
        // with a scuba buoy and EA's own "scuba dive here" interaction (ScubaBuoy ProxyScubaDiveHere) is on its queue. Call it again
        // after scuba_state at_dive_lot. Poll scuba_state (seen = the Sim ran a Scuba interaction).
        static object ScubaDive(Args a)
        {
            RequireLive();
            Sim s = a.Has("sim") ? Util.FindSim(a, "sim") : Util.ActiveSim();
            List<Lot> dives = DiveLots();
            if (dives.Count == 0) throw new McpException("no dive lot in " + GameUtils.GetCurrentWorld());
            Lot dest = a.Has("lot") ? FindLot(a.Str("lot")) : dives[0];
            Dictionary<string, object> r = Util.Obj();
            r["lot"] = Util.LotName(dest);
            r["lot_id"] = Util.Id(dest.LotId);
            ScubaBuoy buoy = s.LotCurrent == dest ? BuoyOn(dest) : null;
            if (buoy == null)
            {
                Dictionary<string, object> v = Util.Obj();
                v["sim"] = s.FullName;
                v["lot"] = "lot:" + dest.LotId;
                v["how"] = "goto";
                v["autonomous"] = false;
                r["phase"] = "visit";
                r["visit"] = SimVisitLot(new Args(v));
                return r;
            }
            GameObjectHit hit = HitFor(buoy, a);
            MenuEntry e = MatchEntry(BuildMenu(s, buoy, hit), "def:ProxyScubaDiveHere");
            InteractionInstanceParameters p = new InteractionInstanceParameters(e.Iop, s, new InteractionPriority(InteractionPriorityLevel.UserDirected),
                AutonomySearchType.None, InteractionFlags.UserDirected, hit, null, false);
            InteractionInstance inst = e.Iop.InteractionDefinition.CreateInstanceFromParameters(ref p);
            if (inst == null) throw new McpException("the game could not create '" + e.Label + "'");
            if (!s.InteractionQueue.Add(inst)) throw new McpException("the game refused to queue '" + e.Label + "'");
            sScubaSeen = false; sScubaInteraction = e.Label;
            r["phase"] = "queued";
            r["interaction"] = e.Label;
            r["queue"] = QueueList(s);
            return r;
        }

        // scuba_state {sim?}: at_dive_lot (the Sim stands on a dive lot that has a buoy), diving (current interaction is a Scuba one),
        // seen (sticky: a poll saw it diving, or the dive ran and left the queue), interaction, lot, dive_lots.
        static object ScubaState(Args a)
        {
            Sim s = a.Has("sim") ? Util.FindSim(a, "sim") : Util.ActiveSim();
            Dictionary<string, object> r = Util.Obj();
            Lot cur = s.LotCurrent;
            r["lot"] = cur == null ? "" : Util.LotName(cur);
            r["at_dive_lot"] = cur != null && cur.IsDivingLot && BuoyOn(cur) != null;
            InteractionInstance c = s.InteractionQueue == null ? null : s.InteractionQueue.GetCurrentInteraction();
            string cn = c == null ? "" : c.GetType().FullName;
            bool diving = cn.IndexOf("Scuba", StringComparison.OrdinalIgnoreCase) >= 0 || cn.IndexOf("Dive", StringComparison.OrdinalIgnoreCase) >= 0;
            if (diving) sScubaSeen = true;
            r["diving"] = diving;
            r["seen"] = sScubaSeen;
            r["current"] = cn;
            r["interaction"] = sScubaInteraction;
            r["dive_lots"] = DiveLots().Count;
            return r;
        }
    }
}
