using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Island;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // hbnpcportreturn_force (repro hbnpcportreturn-force, docs/2651): EA's Houseboat.NpcMovePortCallback skips the at-sea
    // Return To Port when its daily move roll wins and no other port is free.
    //   {op: "setup"}   picks a houseboat of a household that is not the active one, with a port and a young-adult-or-older
    //                   household Sim aboard (EA's pick list); a Docked one is sent out with EA's own autopilot
    //                   (RequestAutopilotToLocation, 30 m out from its gangway). Remembers it and the counters.
    //   {op: "sea"}     {"at_sea": true} once the boat is StationaryAtSea.
    //   {op: "claim"}   every other free port's gangway names this boat (EA's Gangway.SetHouseboat), so EA's
    //                   GetRandomValidPortForHousehold finds no port: the "no free port" half of the bug state. Undone by undo.
    //   {op: "trigger"} EA's NpcMovePortCallback, called up to 60 times (EA's alarm removed before each call, as EA's own
    //                   callback re-arms it), until one call ends in the bug state (the roll won, kNpcMovePortDailyChance);
    //                   the Return To Port EA pushes when the roll loses is cancelled before the next call.
    //   {op: "read"}    line "hbnpcportreturn force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" + counter deltas.
    //                   BROKEN = boat at sea, nothing queued, would up; FIXED = Return To Port queued by the fix (pushed up).
    //   {op: "undo"}    releases the claimed gangways.
    public static partial class Handlers
    {
        static void RegisterForceHbNpcPortReturn() { Dispatcher.Register("hbnpcportreturn_force", ForceHbNpcPortReturn); }

        static Houseboat sHnfBoat;
        static int[] sHnfBase;
        static int sHnfCalls;
        static readonly List<Gangway> sHnfClaimed = new List<Gangway>();
        const int kHnfFixed = 28710, kHnfWould = 28711, kHnfErr = 28712, kHnfRefused = 28713;
        const BindingFlags kHnfInst = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
        delegate void HnfVoidFn();

        static int[] HnfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kHnfRefused) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static List<Sim> HnfCrew(Houseboat hb)
        {
            List<Sim> l = new List<Sim>();
            Lot lot = hb.GetHouseboatLot();
            if (lot == null || lot.Household == null) return l;
            foreach (Sim s in lot.Household.Sims)
                if (s != null && s.SimDescription.YoungAdultOrAbove && s.LotCurrent == lot) l.Add(s);
            return l;
        }

        static bool HnfQueued(List<Sim> crew, bool cancel)
        {
            bool any = false;
            foreach (Sim s in crew)
            {
                List<InteractionInstance> drop = new List<InteractionInstance>();
                foreach (InteractionInstance i in s.InteractionQueue.InteractionList)
                    if (i is Helm.MoveToPort || i is Helm.ReturnToPort) drop.Add(i);
                any |= drop.Count > 0;
                if (cancel) foreach (InteractionInstance i in drop) s.InteractionQueue.CancelInteraction(i, false);
            }
            return any;
        }

        static void HnfUnclaim()
        {
            foreach (Gangway g in sHnfClaimed)
                if (g != null && !g.HasBeenDestroyed && sHnfBoat != null && g.HouseboatId == sHnfBoat.ObjectId && sHnfBoat.GetPortGangway() != g) g.UnsetHouseboat();
            sHnfClaimed.Clear();
        }

        static object ForceHbNpcPortReturn(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "setup")
            {
                HnfUnclaim();
                sHnfBoat = null;
                Houseboat docked = null;
                foreach (Houseboat hb in Sims3.Gameplay.Queries.GetObjects<Houseboat>())
                {
                    if (hb == null || hb.HasBeenDestroyed || hb.GetPortGangway() == null) continue;
                    Lot lot = hb.GetHouseboatLot();
                    if (lot == null || lot.Household == null || lot.Household.IsActive || HnfCrew(hb).Count == 0) continue;
                    if (hb.CurrentStatus == Houseboat.Status.StationaryAtSea) { sHnfBoat = hb; break; }
                    if (docked == null && hb.CurrentStatus == Houseboat.Status.Docked) docked = hb;
                }
                bool sent = false;
                if (sHnfBoat == null && docked != null)
                {
                    sHnfBoat = docked;
                    Vector3 away = docked.Position - docked.GetPortGangway().Position;
                    away.y = 0f;
                    docked.RequestAutopilotToLocation(docked.Position + away.Normalize() * 30f);
                    sent = true;
                }
                if (sHnfBoat == null) throw new McpException("hbnpcportreturn_force: no NPC houseboat with a port and crew aboard");
                sHnfBase = (int[])HnfCounters().Clone();
                sHnfCalls = 0;
                Dictionary<string, object> r = Util.Obj();
                r["household"] = sHnfBoat.GetHouseboatLot().Household.Name; r["sent_out"] = sent; r["status"] = sHnfBoat.CurrentStatus.ToString();
                return r;
            }
            if (sHnfBoat == null || sHnfBase == null) throw new McpException("hbnpcportreturn_force: run op setup first");
            if (op == "sea")
            {
                Dictionary<string, object> s = Util.Obj(); s["at_sea"] = sHnfBoat.CurrentStatus == Houseboat.Status.StationaryAtSea; return s;
            }
            if (op == "claim")
            {
                HnfUnclaim();
                foreach (Gangway g in Sims3.Gameplay.Queries.GetObjects<Gangway>())
                    if (g != null && !g.HasBeenDestroyed && g != sHnfBoat.GetPortGangway() && g.GetHouseboat() == null) { g.SetHouseboat(sHnfBoat); sHnfClaimed.Add(g); }
                Dictionary<string, object> cl = Util.Obj();
                cl["claimed"] = sHnfClaimed.Count;
                cl["free_ports"] = Helm.GetValidPortsForHousehold(sHnfBoat.GetHouseboatLot().Household).Count;
                return cl;
            }
            if (op == "undo") { int n = sHnfClaimed.Count; HnfUnclaim(); Dictionary<string, object> u = Util.Obj(); u["released"] = n; return u; }
            if (op == "trigger")
            {
                MethodInfo cb = typeof(Houseboat).GetMethod("NpcMovePortCallback", kHnfInst);
                MethodInfo rm = typeof(Houseboat).GetMethod("RemoveNpcMovePortAlarm", kHnfInst);
                if (cb == null || rm == null) throw new McpException("hbnpcportreturn_force: EA's NpcMovePortCallback / RemoveNpcMovePortAlarm not found");
                HnfVoidFn rmFn = (HnfVoidFn)Delegate.CreateDelegate(typeof(HnfVoidFn), sHnfBoat, rm);  // bind-ok: EA's own method on the boat
                HnfVoidFn cbFn = (HnfVoidFn)Delegate.CreateDelegate(typeof(HnfVoidFn), sHnfBoat, cb);  // bind-ok: the hooked callback; MethodInfo.Invoke on a swapped body throws TargetException
                List<Sim> crew = HnfCrew(sHnfBoat);
                HnfQueued(crew, true);
                sHnfBase = (int[])HnfCounters().Clone();
                sHnfCalls = 0;
                bool hit = false;
                for (int i = 0; i < 60 && !hit; i++)
                {
                    rmFn();
                    cbFn();
                    sHnfCalls++;
                    int[] c = HnfCounters();
                    hit = c[kHnfWould] > sHnfBase[kHnfWould] || c[kHnfFixed] > sHnfBase[kHnfFixed] || c[kHnfRefused] > sHnfBase[kHnfRefused] || c[kHnfErr] > sHnfBase[kHnfErr];
                    if (!hit) HnfQueued(crew, true);  // the roll lost: EA pushed its own Return To Port; drop it, call again
                }
                Dictionary<string, object> t = Util.Obj(); t["calls"] = sHnfCalls; t["hit"] = hit; return t;
            }
            if (op != "read") throw new McpException("hbnpcportreturn_force: op setup|sea|claim|trigger|read|undo");
            int[] cc = HnfCounters();
            int would = cc[kHnfWould] - sHnfBase[kHnfWould], fixd = cc[kHnfFixed] - sHnfBase[kHnfFixed], refused = cc[kHnfRefused] - sHnfBase[kHnfRefused], err = cc[kHnfErr] - sHnfBase[kHnfErr];
            bool atSea = sHnfBoat.CurrentStatus == Houseboat.Status.StationaryAtSea;
            bool queued = HnfQueued(HnfCrew(sHnfBoat), false);
            bool? on = ModOn("hbnpcportreturn");
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && !queued ? "BROKEN" : fixd > 0 && would == 0 && queued ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "hbnpcportreturn force (switch " + (on == true ? "on" : "off") + "): " + sHnfBoat.GetHouseboatLot().Household.Name + ", " + sHnfCalls
                + " callbacks, at sea " + atSea + ", port order queued " + queued + "; would " + would + ", pushed " + fixd + ", refused " + refused + ", errors " + err + "; verdict: " + verdict;
            res["would_28711"] = would; res["fixed_28710"] = fixd; res["errors_28712"] = err;
            return res;
        }
    }
}
