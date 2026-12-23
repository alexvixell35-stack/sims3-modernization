using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Scuba;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // mermaidgohome_force (repro mermaidgohome-force, docs/2164): an NPC mermaid that NPCMermaidManager.BringMermaidTowniesToDiveLot
    // instantiated outside a dive lot is left standing there for good when her GoHereAndScubaDive trip fails: the swim it pushes
    // has no failure callback, the Mermaid household has no home lot (GoHome motive 100, never chosen) and she has no role.
    //   {op: "setup"}   a dive lot of the world (CommercialLotSubType kEP10_Diving) with fewer than two mature mermaid townies on
    //                   it, and at least one Mermaid household member not in the world (EA's RefreshMermaidHousehold adds one when
    //                   none is free and the household is under its size).
    //   {op: "trigger"} counters taken; EA's BringMermaidTowniesToDiveLot(lot) called (the hooked body: it notes the trips); each
    //                   brought mermaid's GoHereAndScubaDive is cancelled at once (InteractionQueue.CancelInteraction, not
    //                   succeeded): the trip fails through EA's own failure path (CallCallbackOnFailure). The fix acts on the
    //                   next tick: read after a wait.
    //   {op: "read"}    line "mermaidgohome force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" + deltas.
    //                   BROKEN = would 28706 up, fixed 0 (she stays); FIXED = fixed trip 28704 up, would 0, and a Go To Virtual
    //                   Home in her queue or she already left.
    //   {op: "undo"}    a brought mermaid still in the world is sent home with EA's Sim.MakeSimGoHome (the off arm's stranded one).
    public static partial class Handlers
    {
        const int kMgfTrip = 28704, kMgfAdd = 28705, kMgfWould = 28706, kMgfErr = 28707, kMgfNoted = 28708;
        static Lot sMgfLot;
        static List<Sim> sMgfSims = new List<Sim>();
        static int[] sMgfBase;
        static string sMgfFacts1387;
        static int sMgfCancelled;

        static void RegisterForceMermaidGoHome() { Dispatcher.Register("mermaidgohome_force", ForceMermaidGoHome); }

        static int[] MgfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kMgfNoted) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or a package without MermaidGoHome.cs counters)");
            return c;
        }

        static object ForceMermaidGoHome(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "undo")
            {
                int sent = 0;
                foreach (Sim s in sMgfSims)
                    if (s != null && !s.HasBeenDestroyed && s.InWorld && !s.InteractionQueue.HasInteractionOfType(typeof(Sim.GoToVirtualHome)) && Sim.MakeSimGoHome(s, false)) sent++;
                sMgfSims.Clear(); sMgfBase = null;
                Dictionary<string, object> u = Util.Obj();
                u["sent_home"] = sent;
                return u;
            }
            if (op == "setup")
            {
                if (Household.MermaidHousehold == null) throw new McpException("mermaidgohome_force: this world has no Mermaid household (needs Island Paradise dive lots)");
                sMgfLot = null; sMgfSims.Clear(); sMgfBase = null; sMgfFacts1387 = null;
                int dive = 0;
                foreach (Lot lot in LotManager.AllLots)
                {
                    if (lot == null || lot.IsWorldLot || !lot.IsCommunityLotOfType(CommercialLotSubType.kEP10_Diving)) continue;
                    dive++;
                    if (lot.GetSims(NPCMermaidManager.IsMatureMermaidTownie).Count < 2) { sMgfLot = lot; break; }
                }
                if (sMgfLot == null) throw new McpException("mermaidgohome_force: no dive lot with fewer than two mermaid townies (" + dive + " dive lots)");
                bool refreshed = false;
                if (NPCMermaidManager.GetValidMermaidVisitors().Count == 0) { NPCMermaidManager.RefreshMermaidHousehold(); refreshed = true; }
                int free = NPCMermaidManager.GetValidMermaidVisitors().Count;
                if (free == 0) throw new McpException("mermaidgohome_force: every Mermaid household member is already in the world (household at its size)");
                Dictionary<string, object> r0 = Util.Obj();
                r0["lot"] = sMgfLot.Name; r0["dive_lots"] = dive; r0["free_mermaids"] = free; r0["refreshed"] = refreshed;
                return r0;
            }
            if (sMgfLot == null) throw new McpException("mermaidgohome_force: run op setup first");
            if (op == "trigger")
            {
                List<SimDescription> before = NPCMermaidManager.GetValidMermaidVisitors();
                sMgfBase = (int[])MgfCounters().Clone();
                int brought = NPCMermaidManager.BringMermaidTowniesToDiveLot(sMgfLot.LotId);
                sMgfSims.Clear(); sMgfCancelled = 0;
                foreach (SimDescription d in before)
                {
                    Sim s = d == null ? null : d.CreatedSim;
                    if (s == null) continue;
                    sMgfSims.Add(s);
                    foreach (InteractionInstance ii in new List<InteractionInstance>(s.InteractionQueue.InteractionList))
                        if (ii is GoHereAndScubaDive) { s.InteractionQueue.CancelInteraction(ii, false); sMgfCancelled++; break; }
                }
                if (sMgfSims.Count == 0) throw new McpException("mermaidgohome_force: BringMermaidTowniesToDiveLot instantiated no mermaid (returned " + brought + ")");
                sMgfFacts1387 = "lot " + sMgfLot.Name + ", brought " + brought + " (instantiated " + sMgfSims.Count + "), trips cancelled " + sMgfCancelled;
                Dictionary<string, object> tr = Util.Obj();
                tr["facts"] = sMgfFacts1387;
                return tr;
            }
            if (op != "read") throw new McpException("mermaidgohome_force: op setup|trigger|read|undo");
            if (sMgfBase == null) throw new McpException("mermaidgohome_force: run op trigger before read");
            int[] c = MgfCounters();
            int would = c[kMgfWould] - sMgfBase[kMgfWould], err = c[kMgfErr] - sMgfBase[kMgfErr], noted = c[kMgfNoted] - sMgfBase[kMgfNoted];
            int fixd = c[kMgfTrip] - sMgfBase[kMgfTrip] + c[kMgfAdd] - sMgfBase[kMgfAdd];
            int leaving = 0, standing = 0;
            foreach (Sim s in sMgfSims)
            {
                if (s == null || s.HasBeenDestroyed || !s.InWorld || s.InteractionQueue.HasInteractionOfType(typeof(Sim.GoToVirtualHome))) leaving++;
                else standing++;
            }
            bool? on = ModOn("mermaidgohome");
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 ? "BROKEN" : fixd > 0 && would == 0 && standing == 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "mermaidgohome force (switch " + (on == true ? "on" : "off") + "): " + sMgfFacts1387 + ", trips noted " + noted
                + "; left behind and would send home " + would + ", sent home " + fixd + " (leaving " + leaving + ", standing " + standing + "), errors " + err + "; verdict: " + verdict;
            res["would_" + kMgfWould] = would; res["fixed_" + kMgfTrip + "_" + kMgfAdd] = fixd; res["errors_" + kMgfErr] = err;
            return res;
        }
    }
}
