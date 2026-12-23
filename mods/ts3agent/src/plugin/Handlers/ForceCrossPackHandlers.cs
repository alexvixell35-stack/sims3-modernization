using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.SimIFace;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Objects.Vehicles;
using Sims3.Gameplay.Pools;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace.CAS;
using Sims3.UI.Hud;

namespace Ts3Agent
{
    // Forced repros for docs/12227 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // Lot types and the outfit are changed only inside one step and put back in it.
    public static partial class Handlers
    {
        static void RegisterForceCrossPack()
        {
            Dispatcher.Register("occultbabypool_force", delegate (Args a) { return FxpRun(a, 0); });
            Dispatcher.Register("joblotep5_force", delegate (Args a) { return FxpRun(a, 1); });
            Dispatcher.Register("prefbikegroup_force", delegate (Args a) { return FxpRun(a, 2); });
            Dispatcher.Register("swimwearplaces_force", delegate (Args a) { return FxpRun(a, 3); });
        }

        static readonly string[] kFxpSwitch = { "occultbabypool", "joblotep5", "prefbikegroup", "swimwearplaces" };
        static readonly int[] kFxpWould = { 114350, 114353, 114356, 114359 };
        const BindingFlags kFxpAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFxpBase;
        static bool sFxpSet;
        delegate OccultTypes FxpDraw();
        delegate bool FxpLotFn(Lot l);
        static Lot sFxpLot;
        static Sim sFxpSim;
        static Bicycle sFxpBike;
        static IOwnableVehicle sFxpOld;
        static object sFxpType;
        static bool sFxpBug;
        static string sFxpWhat;

        static object FxpGet(object o, Type t, string f) { return t.GetField(f, kFxpAll).GetValue(o); }
        static void FxpSet(object o, Type t, string f, object v) { t.GetField(f, kFxpAll).SetValue(o, v); }

        // The lot type for a moment, inside one step; FxpLotBack puts it back.
        static void FxpType(CommercialLotSubType t)
        {
            if (sFxpType == null) sFxpType = FxpGet(sFxpLot, typeof(Lot), "mCommercialSubType");
            FxpSet(sFxpLot, typeof(Lot), "mCommercialSubType", t);
        }

        static void FxpLotBack()
        {
            if (sFxpType != null) FxpSet(sFxpLot, typeof(Lot), "mCommercialSubType", sFxpType);
            sFxpType = null;
        }

        static bool FxpBadlyDressed()
        {
            sFxpSim.ConsiderStartingClothingReactionBroadcaster();
            return (bool)FxpGet(sFxpSim, typeof(Sim), "mIsDressedInappropriately");
        }

        static object FxpRun(Args a, int part)
        {
            RequireLive();
            string sw = kFxpSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FxpUndo(); sFxpSet = true; FxpSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFxpSet; FxpUndo(); return r; }
            if (!sFxpSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 114361) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFxpBase = (int[])c.Clone(); FxpTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFxpBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFxpWould[part];
            int would = c[ws] - sFxpBase[ws], fixd = c[ws + 1] - sFxpBase[ws + 1], err = c[ws + 2] - sFxpBase[ws + 2];
            bool bug;
            string detail = FxpRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FxpSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFxpSwitch[part];
            switch (sw)
            {
                case "joblotep5":
                {
                    foreach (Lot l in LotManager.AllLots) if (l != null && l.IsCommunityLot && !l.IsWorldLot) { sFxpLot = l; break; }
                    if (sFxpLot == null) throw new McpException("no community lot");
                    break;
                }
                case "prefbikegroup":
                {
                    Sim a = Sim.ActiveActor;
                    if (a == null || a.LotHome == null || !a.IsHuman || a.SimDescription.ChildOrBelow) throw new McpException("no active Sim who can ride a bike");
                    if (a.GetReservedVehicle() != null) throw new McpException("the active Sim has a reserved vehicle");
                    sFxpBike = GlobalFunctions.CreateObjectOutOfWorld("BicycleAdultStreet") as Bicycle;
                    if (sFxpBike == null || !(sFxpBike is IOwnableVehicle)) throw new McpException("no bicycle");
                    if (!a.Inventory.TryToAdd(sFxpBike)) throw new McpException("the pocket did not take the bicycle");
                    sFxpSim = a;
                    sFxpOld = a.GetPreferredVehicle();
                    a.SetPreferredVehicle((IOwnableVehicle)sFxpBike);
                    if (!a.CanUseVehicleRightNow((IOwnableVehicle)sFxpBike, true, true)) throw new McpException("the active Sim cannot use the bicycle now");
                    break;
                }
                case "swimwearplaces":
                {
                    foreach (Lot l in LotManager.AllLots)
                    {
                        if (l == null || l.IsWorldLot || !l.IsCommunityLot || l.CountObjects<Pool>() != 0 || l.GetMetaAutonomyType == Lot.MetaAutonomyType.BeachVenue) continue;
                        foreach (Sim s in l.GetSims())
                            if (s != null && s.IsHuman && !s.IsSelectable && !s.SimDescription.ToddlerOrBelow && s.Autonomy != null && s.Autonomy.SituationComponent.Situations.TrueForAll(delegate (Sims3.Gameplay.Autonomy.Situation t) { return !(t is Sims3.Gameplay.Situations.Party); }))
                            {
                                sFxpSim = s;
                                sFxpLot = l;
                            }
                        if (sFxpSim != null) break;
                    }
                    if (sFxpSim == null) throw new McpException("no NPC on a community lot without a pool");
                    break;
                }
            }
        }

        static void FxpTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFxpSwitch[part];
            switch (sw)
            {
                case "occultbabypool":
                {
                    FxpDraw draw = (FxpDraw)Delegate.CreateDelegate(typeof(FxpDraw), typeof(Pregnancy).GetMethod("ChooseARandomOccultMutation", kFxpAll));  // bind-ok: static
                    int bad = 0;
                    Dictionary<OccultTypes, int> seen = new Dictionary<OccultTypes, int>();
                    for (int i = 0; i < 400; i++)
                    {
                        OccultTypes t = draw();
                        seen[t] = seen.ContainsKey(t) ? seen[t] + 1 : 1;
                        if (t == OccultTypes.None || t == OccultTypes.Ghost || t == OccultTypes.Robot || t == OccultTypes.TimeTraveler) bad++;
                    }
                    string list = "";
                    foreach (KeyValuePair<OccultTypes, int> k in seen) list += (list == "" ? "" : ", ") + k.Key + " " + k.Value;
                    sFxpBug = bad > 0;
                    sFxpWhat = "400 draws, " + bad + " of them nothing a baby can be (" + list + ")";
                    break;
                }
                case "joblotep5":
                {
                    FxpLotFn known = (FxpLotFn)Delegate.CreateDelegate(typeof(FxpLotFn), typeof(Sims3.Gameplay.Careers.Occupation).GetMethod("IsLotAnActiveCareerLocation", kFxpAll));  // bind-ok: static
                    bool ep2, station, salon;
                    FxpType(CommercialLotSubType.kEP2_FireStation);
                    try
                    {
                        ep2 = known(sFxpLot);
                        FxpType(CommercialLotSubType.kEP5_FireStation);
                        station = known(sFxpLot);
                        FxpType(CommercialLotSubType.kEP5_Salon);
                        salon = known(sFxpLot);
                    }
                    finally { FxpLotBack(); }
                    if (!ep2) throw new McpException("the Ambitions fire station is not known as a job lot either");
                    sFxpBug = !station && !salon;
                    sFxpWhat = "known as job lot: Ambitions fire station " + ep2 + ", Pets fire station " + station + ", Pets salon " + salon;
                    break;
                }
                case "prefbikegroup":
                {
                    Vehicle free = sFxpSim.GetOwnedAndUsableVehicle(sFxpSim.LotCurrent, false, true, true, true);
                    Vehicle group = sFxpSim.GetOwnedAndUsableVehicle(sFxpSim.LotCurrent, false, false, true, true);
                    if (free != sFxpBike) throw new McpException("asked with bikes, EA does not answer the preferred bicycle but " + (free == null ? "nothing" : free.GetType().Name));
                    if (sFxpSim.GetPreferredVehicle() != (IOwnableVehicle)sFxpBike) throw new McpException("the preference was lost");
                    sFxpBug = group == sFxpBike;
                    sFxpWhat = "preferred vehicle is a bicycle; asked for a vehicle without bikes, as for a group: the bicycle " + sFxpBug;
                    if (group != null && group != sFxpBike && group.DestroyOnRelease) group.Destroy();
                    break;
                }
                case "swimwearplaces":
                {
                    if (sFxpSim.LotCurrent != sFxpLot) throw new McpException("the test Sim has left the lot");
                    object shown = FxpGet(sFxpSim, typeof(Sim), "mVisibleOutfitInfo"), pending = FxpGet(sFxpSim, typeof(Sim), "mPendingOutfitInfo");
                    bool plain, diving, port;
                    FxpSet(sFxpSim, typeof(Sim), "mVisibleOutfitInfo", new Sim.OutfitInfo(OutfitCategories.Swimwear, 0, 0, default(ResourceKey)));
                    FxpSet(sFxpSim, typeof(Sim), "mPendingOutfitInfo", new Sim.OutfitInfo(OutfitCategories.None, 0, 0, default(ResourceKey)));
                    try
                    {
                        FxpType(CommercialLotSubType.kMisc_NoVisitors);
                        plain = FxpBadlyDressed();
                        FxpType(CommercialLotSubType.kEP10_Diving);
                        diving = FxpBadlyDressed();
                        FxpType(CommercialLotSubType.kEP10_Port);
                        port = FxpBadlyDressed();
                    }
                    finally
                    {
                        FxpLotBack();
                        FxpSet(sFxpSim, typeof(Sim), "mVisibleOutfitInfo", shown);
                        FxpSet(sFxpSim, typeof(Sim), "mPendingOutfitInfo", pending);
                        sFxpSim.ConsiderStartingClothingReactionBroadcaster();
                    }
                    if (!plain) throw new McpException("swimwear on an ordinary lot counts as well dressed");
                    sFxpBug = diving && port;
                    sFxpWhat = "swimwear counts as badly dressed: ordinary lot " + plain + ", diving lot " + diving + ", port " + port;
                    break;
                }
            }
        }

        static string FxpRead(int part, out bool bug)
        {
            bug = sFxpBug;
            return sFxpWhat;
        }

        static void FxpUndo()
        {
            if (sFxpBike != null)
            {
                if (sFxpSim != null) sFxpSim.SetPreferredVehicle(sFxpOld);
                if (!sFxpBike.HasBeenDestroyed) sFxpBike.Destroy();
            }
            sFxpBike = null; sFxpOld = null; sFxpSim = null; sFxpLot = null; sFxpWhat = null; sFxpBug = false;
            sFxpSet = false; sFxpBase = null;
        }
    }
}
