using System;
using System.Collections.Generic;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Controllers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // towerleavefallback_force (repro towerleavefallback-force, docs/2809): EA's GoToVirtualHome on a resort lot pushes
    // ResortTower.EnterTower (random tower, no callbacks); when its route fails nothing follows and the NPC stays.
    //   {op: "setup"}  the resort lot (CommercialLotSubType kEP10_Resort) with the most towers and a human child+ NPC
    //                  (not selectable, not the active household, no role, no service), set down there directly (SIMULATED;
    //                  in r43-ip22 the queued Teleport Me Here had not brought the NPC after a minute).
    //   {op: "go", fail: N}  marks the Sim's next N EnterTower runs as failed routes (AppDomain data the ts3fixes hook reads:
    //                  that run answers false without routing, EA's failed-route result; a real blocked entrance cannot be
    //                  built reliably around a resort tower offline) and pushes EA's own Sim.GoToVirtualHome on it, so the
    //                  real path runs: GoToVirtualHome.Run -> EnterTower on a random tower -> hook.
    //   {op: "read"}   counter deltas since go, "settled" (off: would up; on: walked up; or errors), line
    //                  "towerleavefallback force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG".
    //   {op: "restore"} clears the forced-failure mark.
    public static partial class Handlers
    {
        static void RegisterForceTowerLeaveFallback() { Dispatcher.Register("towerleavefallback_force", ForceTowerLeaveFallback); }

        const int kTlffWould = 30190, kTlffRetried = 30191, kTlffWalked = 30192, kTlffErrors = 30193;
        const string kTlffKey = "ts3fixes.towerleavefallback.forcefail";
        static Sim sTlffSim;
        static Lot sTlffLot;
        static int sTlffTowers;
        static int[] sTlffBase;

        static int[] TlffCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kTlffErrors) throw new McpException("ts3fixes counters missing or shorter than " + (kTlffErrors + 1) + " (is the PR build of ts3fixes loaded?)");
            return new int[] { c[kTlffWould], c[kTlffRetried], c[kTlffWalked], c[kTlffErrors] };
        }

        static bool TlffNpc(Sim s)
        {
            if (s == null || s.HasBeenDestroyed || !s.InWorld || s.IsSelectable || s == PlumbBob.SelectedActor) return false;
            SimDescription d = s.SimDescription;
            return d != null && d.IsHuman && d.ChildOrAbove && s.IsNPC && s.Household != Household.ActiveHousehold
                && d.AssignedRole == null && s.Service == null;
        }

        // Sets the test NPC down on the resort: near the lot's centre, else beside one of its towers.
        static void TlffPlace()
        {
            sTlffSim.InteractionQueue.CancelAllInteractions();
            List<Vector3> from = new List<Vector3>();
            from.Add(sTlffLot.GetCenterPosition());
            foreach (IResortTower t in sTlffLot.GetObjects<IResortTower>()) from.Add(t.Position);
            foreach (Vector3 v in from)
            {
                Vector3 p = v, fwd = sTlffSim.ForwardVector;
                if (!GlobalFunctions.FindGoodLocationNearby(sTlffSim, ref p, ref fwd)) continue;
                sTlffSim.SetPosition(p);
                if (sTlffSim.LotCurrent == sTlffLot) return;
            }
            throw new McpException("towerleavefallback_force: no place found for the NPC on " + sTlffLot.Name + " (" + from.Count + " tried)");
        }

        static object ForceTowerLeaveFallback(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "restore")
            {
                AppDomain.CurrentDomain.SetData(kTlffKey, null);
                r["restored"] = true;
                return r;
            }
            if (op == "setup")
            {
                sTlffLot = null; sTlffTowers = 0; sTlffSim = null;
                foreach (Lot l in LotManager.AllLots)
                {
                    if (l == null || l.CommercialLotSubType != CommercialLotSubType.kEP10_Resort) continue;
                    int n = l.GetObjects<IResortTower>().Length;
                    if (n > sTlffTowers) { sTlffTowers = n; sTlffLot = l; }
                }
                if (sTlffLot == null) throw new McpException("towerleavefallback_force setup: no resort lot with a tower in this world (use an Island Paradise save with a resort)");
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                {
                    if (!TlffNpc(s)) continue;
                    if (sTlffSim == null || s.LotCurrent == sTlffLot) sTlffSim = s;
                    if (s.LotCurrent == sTlffLot) break;
                }
                if (sTlffSim == null) throw new McpException("towerleavefallback_force setup: no instantiated human child+ NPC without a role or service");
                TlffPlace();
                r["lot"] = sTlffLot.Name; r["towers"] = sTlffTowers;
                return r;
            }
            if (sTlffSim == null || sTlffLot == null) throw new McpException("towerleavefallback_force: run op setup first");
            if (op == "go")
            {
                if (sTlffSim.HasBeenDestroyed || !sTlffSim.InWorld) throw new McpException("towerleavefallback_force go: the test Sim is gone (run op setup again)");
                if (sTlffSim.LotCurrent != sTlffLot) TlffPlace();
                long fail = a.Long("fail", 1);
                if (fail < 1 || fail > 2) throw new McpException("fail must be 1 or 2");
                sTlffBase = TlffCounters();
                AppDomain.CurrentDomain.SetData(kTlffKey, new ulong[] { sTlffSim.ObjectId.Value, (ulong)fail });
                InteractionInstance ia = Sim.GoToVirtualHome.Singleton.CreateInstance(sTlffSim, sTlffSim, new InteractionPriority(InteractionPriorityLevel.High), false, false);
                r["queued"] = sTlffSim.InteractionQueue.AddNext(ia);
                r["fail"] = fail; r["towers"] = sTlffTowers;
                return r;
            }
            if (op != "read") throw new McpException("towerleavefallback_force: op setup|go|read|restore");
            if (sTlffBase == null) throw new McpException("towerleavefallback_force: run op go before read");
            int[] now = TlffCounters();
            int would = now[0] - sTlffBase[0], retried = now[1] - sTlffBase[1], walked = now[2] - sTlffBase[2], err = now[3] - sTlffBase[3];
            bool? on = ModOn("towerleavefallback");
            bool settled = err > 0 || (on == true ? walked > 0 : would > 0);
            string verdict = err > 0 ? "NOBUG" : on != true && would > 0 && retried == 0 && walked == 0 ? "BROKEN"
                : on == true && would == 0 && walked > 0 && (retried > 0 || sTlffTowers < 2) ? "FIXED" : "NOBUG";
            bool gone = sTlffSim.HasBeenDestroyed || !sTlffSim.InWorld;
            r["settled"] = settled;
            r["line"] = "towerleavefallback force (switch " + (on == true ? "on" : "off") + "): an NPC on " + sTlffLot.Name + " (" + sTlffTowers
                + " towers), interaction " + (gone || sTlffSim.CurrentInteraction == null ? "none" : sTlffSim.CurrentInteraction.GetType().Name)
                + "; would " + would + ", retried " + retried + ", walked " + walked + ", errors " + err + "; verdict: " + verdict;
            r["would_30190"] = would; r["retried_30191"] = retried; r["walked_30192"] = walked; r["errors_30193"] = err;
            return r;
        }
    }
}
