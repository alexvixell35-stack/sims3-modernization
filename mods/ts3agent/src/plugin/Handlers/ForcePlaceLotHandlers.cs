using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interfaces;
using Sims3.SimIFace;
using Sims3.SimIFace.CustomContent;
using Sims3.UI.GameEntry;

namespace Ts3Agent
{
    // placelot_force (repro placelotobjects-force, docs/2105). Edit Town places, turns or moves a community lot with the calls of EA's own
    // place tool and move tool; then: does the lot still have the trash can and the job board that it was saved with?
    //   {op: "run", way: "place"}   a resort of the town goes to the Library and is placed from there on an empty plot (if none is big enough: another resort is emptied first)
    //   {op: "run", way: "again"}   control: the same entry a second time (EA asks for the missing objects then)
    //   {op: "run", way: "turn"}    the resort is turned on its own plot
    //   {op: "run", way: "other"}   control: a lot whose type wants neither object is turned and gets none
    //   {op: "read"}                the counts before and after
    // The Library entry is deleted and the plot is emptied at the end.
    public static partial class Handlers
    {
        static Dictionary<string, object> sPlf;

        static void RegisterForcePlaceLot() { Dispatcher.Register("placelot_force", ForcePlaceLot); }

        static string PlfSpot(Lot lot)
        {
            foreach (IResidentialTrashCan o in lot.GetObjects<IResidentialTrashCan>())
            {
                Vector3 c = TileCorner(lot, 0, 0), ex = Minus(TileCorner(lot, 1, 0), c), ez = Minus(TileCorner(lot, 0, 1), c), d = Minus(o.Position, c);
                return (d.x * ex.x + d.z * ex.z).ToString("F1") + "," + (d.x * ez.x + d.z * ez.z).ToString("F1");
            }
            return "none";
        }

        static string PlfCount(Lot lot) { return "trash can " + lot.CountObjects<IResidentialTrashCan>() + ", job board " + lot.CountObjects<IPostBox>(); }

        static bool PlfLoaded(ulong id)
        {
            object entry = typeof(Lot).Assembly.GetType("Sims3.Gameplay.EditTownModel").GetMethod("FindExportBinContents", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(Sims3.UI.Responder.Instance.EditTownModel, new object[] { id });
            return ((Sims3.Gameplay.ExportBinContents)entry).IsLoaded();
        }

        static void PlfRun(string way, Dictionary<string, object> r)
        {
            GameStates.TransitionToEditTown();
            if (!WaitReady(delegate { return SubState() == "EditTownState"; }, 3000)) { r["error"] = "Edit Town did not open (state " + SubState() + ")"; return; }
            Ticks(60);
            IEditTownModel m = Sims3.UI.Responder.Instance.EditTownModel;
            CommercialLotSubType want = way == "other" ? CommercialLotSubType.kMisc_NoVisitors : CommercialLotSubType.kEP10_Resort;
            Lot from = null;
            foreach (Lot l in LotManager.AllLots)
                if (!l.IsWorldLot && l.LotType == LotType.Commercial && l.CommercialLotSubType == want && !m.LotIsEmpty(l.LotId)
                    && (want != CommercialLotSubType.kEP10_Resort || l.CountObjects<IResidentialTrashCan>() != 0) && (from == null || l.LotId < from.LotId)) from = l;
            UIBinInfo info = from == null ? null : m.FindCommunityLotBinInfo(from.LotId);
            if (info == null) { r["error"] = "no such lot in this town"; return; }
            string before = PlfCount(from), spot = PlfSpot(from), after, spotAfter;
            r["from"] = from.Name + " " + PlotSize(from) + " " + from.CommercialLotSubType;
            r["before"] = before + ", trash can at " + spot;
            int rot;
            LotPosition pos = LotPosition.kLotPositionCenter;
            if (way == "turn" || way == "other")
            {
                if (!m.BeginMoveRotateLotContents(info, from.LotId, out rot)) { r["error"] = "BeginMoveRotateLotContents refused"; return; }
                LotRotationAngle angle = LotRotationAngle.kLotRotate180;
                r["done_by_game"] = m.RotateLotContents(ref angle, ref pos);
                m.EndMoveRotateLotContents();
                Ticks(60);
                after = PlfCount(from); spotAfter = spot;  // turned: another spot is right
                r["type"] = from.CommercialLotSubType.ToString();
                r["trash can now at"] = PlfSpot(from);
            }
            else
            {
                ulong id = m.ExportLotFromWorld(info);
                UIBinInfo entry = id == ulong.MaxValue ? null : m.FindExportBinInfo(id);
                if (entry == null) { r["error"] = "the lot did not get into the Library"; return; }
                try
                {
                    Lot to = null;
                    foreach (Lot l in LotManager.AllLots)
                        if (!l.IsWorldLot && l.Household == null && !l.IsHouseboatLot() && l.CommercialLotSubType != CommercialLotSubType.kEP10_Port && m.LotIsEmpty(l.LotId)
                            && !m.LotIsOwned(l.LotId) && m.LotContentsWillFit(entry, l.LotId) && (to == null || l.LotId < to.LotId)) to = l;
                    if (to == null)  // no empty plot is big enough: the player empties another community lot
                    {
                        foreach (Lot l in LotManager.AllLots)
                            if (!l.IsWorldLot && l != from && l.LotType == LotType.Commercial && !l.IsHouseboatLot() && l.CommercialLotSubType == want
                                && !m.LotIsOwned(l.LotId) && m.LotContentsWillFit(entry, l.LotId) && (to == null || l.LotId < to.LotId)) to = l;
                        if (to == null) { r["error"] = "no plot is big enough"; return; }
                        m.BulldozeLot(to.LotId);
                        Ticks(60);
                    }
                    LotType t = to.LotType; CommercialLotSubType c = to.CommercialLotSubType; ResidentialLotSubType s = to.ResidentialLotSubType;
                    r["plot"] = Util.Id(to.LotId) + " " + PlotSize(to) + " " + t;
                    after = spotAfter = "";
                    for (int i = way == "again" ? 0 : 1; i < 2; i++)
                    {
                        if (!m.BeginPlaceLotContents(entry, to.LotId, out rot)) { r["error"] = "BeginPlaceLotContents refused"; return; }
                        m.UpdateRoutingData();
                        LotRotationAngle angle = LotRotationAngle.kLotRotateNone;
                        pos = LotPosition.kLotPositionCenter;
                        r["done_by_game"] = m.PlaceLotContents(ref angle, ref pos, true, true);
                        m.EndPlaceLotContents();
                        Ticks(60);
                        after = PlfCount(to); spotAfter = PlfSpot(to);
                        r["type"] = to.CommercialLotSubType.ToString();
                        r["trash can now at"] = spotAfter;
                        r["entry_in_memory"] = PlfLoaded(id);
                        m.BulldozeLot(to.LotId);
                        Ticks(60);
                    }
                    m.ChangeLotType(to.LotId, false, t, c, s);
                }
                finally { m.DeleteFromExportBin(entry); }
            }
            r["after"] = after;
            r["ok"] = after == before && (way == "again" || spotAfter == spot);
        }

        static object ForcePlaceLot(Args a)
        {
            string op = a.Str("op", "read");
            if (op == "run")
            {
                RequireLive();
                if (sPlf != null && !sPlf.ContainsKey("done")) throw new McpException("still running");
                string way = a.Str("way", "place");
                Dictionary<string, object> r = sPlf = Util.Obj();
                r["way"] = way;
                RunAsync("placelot_force", delegate
                {
                    try { PlfRun(way, r); }
                    catch (ResetException) { throw; }
                    catch (Exception e) { r["error"] = DescribeError(e); }
                    // not in a finally block: EA's question about saving may open here, and the game cannot wait inside one
                    if (SubState() == "EditTownState") GameStates.TransitionToLiveMode();
                    WaitReady(LiveUp, 3000);
                    r["done"] = true;
                });
                return "started";
            }
            if (sPlf == null) throw new McpException("not started");
            if (!sPlf.ContainsKey("done")) throw new McpException("still running");
            if (sPlf.ContainsKey("error")) throw new McpException((string)sPlf["error"]);
            Dictionary<string, object> o = Util.Obj();
            foreach (KeyValuePair<string, object> k in sPlf) if (k.Key != "ok" && k.Key != "done") o[k.Key] = k.Value;
            bool ok = (bool)sPlf["ok"];
            if ((string)sPlf["way"] == "again" || (string)sPlf["way"] == "other") o["control"] = ok ? "control: same objects" : "control: other objects";
            else o["line"] = "placelotobjects force (switch " + (ModOn("placelotobjects") == true ? "on" : "off") + "); verdict: " + (ok ? "FIXED" : "BROKEN");
            return o;
        }
    }
}
