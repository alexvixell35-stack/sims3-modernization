using System;
using System.Collections.Generic;
using Sims3.Gameplay;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Objects.Island;
using Sims3.SimIFace;
using Sims3.SimIFace.CustomContent;
using Sims3.UI.GameEntry;

namespace Ts3Agent
{
    // portboat_force (repro portkeepsboat-force, docs/2985). Edit Town changes a port with the calls of EA's own tools. Then: does every
    // houseboat of the town still have its home and its port, and is there no extra hull?
    //   {op: "run", way: "turn"}      a port with a boat at its dock is turned on its own plot
    //   {op: "run", way: "list"}      a port is turned that still lists a boat which is docked at another port
    //   {op: "run", way: "move"}      a port with a boat moves to the plot of a port without one, which is emptied first
    //   {op: "run", way: "library"}   a port with a boat goes to the Library and replaces a port without one
    //   {op: "run", way: "bulldoze"}  a port with a boat is bulldozed: the home stays, without a port
    //   {op: "read"}                  BROKEN = a home, a port, a dock or the type of a placed port got lost, or an empty hull came in; FIXED = none of it
    public static partial class Handlers
    {
        static Dictionary<string, object> sPbf;

        static void RegisterForcePortBoat() { Dispatcher.Register("portboat_force", ForcePortBoat); }

        static bool PbfInWorldList(Houseboat b) { return Array.IndexOf(LotManager.GetWorldLot().GetObjects<Houseboat>(), b) >= 0; }

        static void PbfRun(string way, Dictionary<string, object> r)
        {
            GameStates.TransitionToEditTown();
            if (!WaitReady(delegate { return SubState() == "EditTownState"; }, 3000)) { r["error"] = "Edit Town did not open (state " + SubState() + ")"; return; }
            Ticks(60);
            IEditTownModel m = Sims3.UI.Responder.Instance.EditTownModel;
            Dictionary<ulong, ulong> ports = new Dictionary<ulong, ulong>();  // home lot -> port lot
            Dictionary<ulong, string> names = new Dictionary<ulong, string>();
            Lot from = null, to = null, played = Household.ActiveHousehold == null ? null : Household.ActiveHousehold.LotHome;
            bool fromListed = false;
            foreach (Lot l in LotManager.AllLots)
            {
                if (l.IsHouseboatLot() && l.GetHouseboat() != null)
                {
                    Lot p = l.GetHouseboat().GetPortLot();
                    ports[l.LotId] = p == null ? 0uL : p.LotId;
                    names[l.LotId] = l.Name + (l.Household == null ? "" : " (family aboard)");
                }
                if (!l.IsPortLot() || l.GetGangway() == null) continue;
                Houseboat own = l.GetPortHouseboat();
                if (way == "list")
                {
                    foreach (Houseboat b in l.GetObjects<Houseboat>())
                        if (b != own && b.GetHouseboatLot() != null && b.GetPortLot() != null && !PbfInWorldList(b) && (from == null || l.LotId < from.LotId)) from = l;
                    continue;
                }
                if (own == null || own.GetHouseboatLot() == null || own.GetHouseboatLot() == played) continue;
                bool listed = Array.IndexOf(l.GetObjects<Houseboat>(), own) >= 0 && !PbfInWorldList(own);  // EA destroys these
                if (from == null || listed && !fromListed || listed == fromListed && l.LotId < from.LotId) { from = l; fromListed = listed; }
            }
            UIBinInfo info = from == null ? null : m.FindCommunityLotBinInfo(from.LotId);
            if (info == null) { r["error"] = "no such port in this town"; return; }
            if (way == "move" || way == "library")
            {
                foreach (Lot l in LotManager.AllLots)
                    if (l != from && l.IsUnoccupiedPortLot() && l.CountObjects<Houseboat>() == 0 && m.LotContentsWillFit(info, l.LotId) && (to == null || l.LotId < to.LotId)) to = l;
                if (to == null) { r["error"] = "no free port is big enough"; return; }
                r["to"] = to.Name;
            }
            int hulls = Sims3.Gameplay.Queries.GetObjects<Houseboat>().Length, rot;
            r["port"] = from.Name;
            LotPosition pos = LotPosition.kLotPositionCenter;
            LotRotationAngle angle = way == "turn" || way == "list" ? LotRotationAngle.kLotRotate180 : LotRotationAngle.kLotRotateAuto;  // auto: as EA's place tool
            if (way == "bulldoze") m.BulldozeLot(from.LotId);
            else if (way == "library")
            {
                ulong id = m.ExportLotFromWorld(info);
                UIBinInfo entry = id == ulong.MaxValue ? null : m.FindExportBinInfo(id);
                if (entry == null) { r["error"] = "the port did not get into the Library"; return; }
                try
                {
                    if (!m.BeginPlaceLotContents(entry, to.LotId, out rot)) { r["error"] = "BeginPlaceLotContents refused"; return; }
                    m.UpdateRoutingData();
                    r["done_by_game"] = m.PlaceLotContents(ref angle, ref pos, true, true);
                    m.EndPlaceLotContents();
                }
                finally { m.DeleteFromExportBin(entry); }
            }
            else
            {
                if (to != null) { m.BulldozeLot(to.LotId); Ticks(120); }
                if (!m.BeginMoveRotateLotContents(info, to == null ? from.LotId : to.LotId, out rot)) { r["error"] = "BeginMoveRotateLotContents refused"; return; }
                r["done_by_game"] = m.RotateLotContents(ref angle, ref pos);
                m.EndMoveRotateLotContents();
            }
            Ticks(120);

            List<object> lost = new List<object>();
            foreach (KeyValuePair<ulong, ulong> k in ports)
            {
                ulong want = k.Value != from.LotId ? k.Value : way == "move" ? to.LotId : way == "bulldoze" ? 0uL : from.LotId;
                Lot home = LotManager.GetLot(k.Key);
                Houseboat b = home == null ? null : home.GetHouseboat();
                if (b == null) { lost.Add(names[k.Key] + ": the home is destroyed"); continue; }
                Gangway g = b.GetPortGangway();
                Lot p = b.GetPortLot();
                if ((p == null ? 0uL : p.LotId) != want) lost.Add(names[k.Key] + ": port " + (p == null ? "none" : p.Name));
                else if (g != null && b.CurrentStatus == Houseboat.Status.Docked)
                {
                    float gap = (b.Position - g.GetPositionOfSlot(HouseboatUtils.GetInfo(b.Size).DockingSlot)).Length();
                    if (gap > 0.1f) lost.Add(names[k.Key] + ": " + gap.ToString("F1") + " m from its dock");
                }
            }
            int now = Sims3.Gameplay.Queries.GetObjects<Houseboat>().Length;
            if (now > hulls) lost.Add((now - hulls) + " empty hull came in");
            if (way == "library" && to.CountObjects<Gangway>() == 0) lost.Add("the placed port has no gangway: the contents did not come in");
            if (way == "library" && !to.IsPortLot()) lost.Add("the placed port has the type " + to.CommercialLotSubType);
            else if (way == "library" && !to.IsUnoccupiedPortLot()) lost.Add("the placed port is not free");
            r["boats"] = ports.Count;
            r["lost"] = lost;
        }

        static object ForcePortBoat(Args a)
        {
            if (a.Str("op", "read") == "run")
            {
                RequireLive();
                if (sPbf != null && !sPbf.ContainsKey("done")) throw new McpException("still running");
                string way = a.Str("way", "turn");
                Dictionary<string, object> r = sPbf = Util.Obj();
                r["way"] = way;
                RunAsync("portboat_force", delegate
                {
                    try { PbfRun(way, r); }
                    catch (ResetException) { throw; }
                    catch (Exception e) { r["error"] = DescribeError(e); }
                    // not in a finally block: EA's question about saving may open here, and the game cannot wait inside one
                    if (SubState() == "EditTownState") GameStates.TransitionToLiveMode();
                    WaitReady(LiveUp, 3000);
                    r["done"] = true;
                });
                return "started";
            }
            if (sPbf == null) throw new McpException("not started");
            if (!sPbf.ContainsKey("done")) throw new McpException("still running");
            if (sPbf.ContainsKey("error")) throw new McpException((string)sPbf["error"]);
            Dictionary<string, object> o = Util.Obj();
            o["line"] = "portkeepsboat force, " + sPbf["way"] + " (switch " + (ModOn("portkeepsboat") == true && ModOn("placelottype") == true ? "on" : "off") + "); verdict: " + (((List<object>)sPbf["lost"]).Count == 0 ? "FIXED" : "BROKEN");
            foreach (KeyValuePair<string, object> k in sPbf) if (k.Key != "done") o[k.Key] = k.Value;
            return o;
        }
    }
}
