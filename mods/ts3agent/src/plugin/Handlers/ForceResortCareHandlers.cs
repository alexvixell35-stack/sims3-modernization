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
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Utilities;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Controllers;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.Objects.Resort;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.UI.Resort;
using Sims3.UI;

namespace Ts3Agent
{
    // Forced repros for docs/9800 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // The player's household is only entered as the owner of a resort while a test needs it; no money moves.
    public static partial class Handlers
    {
        static void RegisterForceResortCare()
        {
            Dispatcher.Register("resortweddingpair_force", delegate (Args a) { return FzaRun(a, 0); });
            Dispatcher.Register("resortcrewgaps_force", delegate (Args a) { return FzaRun(a, 1); });
            Dispatcher.Register("resortcrewnotice_force", delegate (Args a) { return FzaRun(a, 2); });
            Dispatcher.Register("resortratingview_force", delegate (Args a) { return FzaRun(a, 3); });
            Dispatcher.Register("resortbubblefresh_force", delegate (Args a) { return FzaRun(a, 4); });
        }

        static readonly string[] kFzaSwitch = { "resortweddingpair", "resortcrewgaps", "resortcrewnotice", "resortratingview", "resortbubblefresh" };
        static readonly int[] kFzaWould = { 85000, 85003, 85006, 85009, 85012 };
        const BindingFlags kFzaAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFzaBase;
        static bool sFzaSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim FzaPick(params Sim[] not)
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (s != null && Array.IndexOf(not, s) < 0 && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && !s.IsSelectable && s.SimDescription.YoungAdultOrAbove && !s.SimDescription.Elder && !s.SimDescription.IsPregnant && !s.SimDescription.IsGhost
                    && !s.SimDescription.IsRobot && !s.SimDescription.IsMummy && !s.SimDescription.IsImaginaryFriend && s.Service == null && s.SimDescription.AssignedRole == null && s.LotCurrent != null && !s.LotCurrent.IsWorldLot
                    && !s.IsSleeping && s.Household != null && s.Parent == null)
                {
                    s.InteractionQueue.CancelAllInteractions();
                    return s;
                }
            throw new McpException("no idle adult NPC on a lot");
        }

        // An object of this class: a new one out of the world, else one that is in town already.
        static T FzaObj<T>(params string[] names) where T : GameObject
        {
            foreach (string n in names)
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n) as GameObject;
                T t = g as T;
                if (t != null) { sFzaMade.Add(t); return t; }
                if (g != null) g.Destroy();
            }
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed && !t.InUse) return t;
            throw new McpException("no object of class " + typeof(T).Name + " (put one on a lot, or the pack is not installed)");
        }

        static readonly List<GameObject> sFzaMade = new List<GameObject>();
        delegate void FzaVoidFn();
        static object FzaGet(object o, Type t, string f) { return t.GetField(f, kFzaAll).GetValue(o); }
        static void FzaSet(object o, Type t, string f, object v) { t.GetField(f, kFzaAll).SetValue(o, v); }
        static Delegate FzaFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kFzaAll)); }  // bind-ok: EA's concrete methods
        static InteractionInstance FzaMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kFzaAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }

        // An open resort with a tower (Isla Paradiso), as if the household of the player owned it: only the entry in its list, no event, no money.
        static Lot FzaResort(bool own)
        {
            foreach (Lot l in LotManager.AllLots)
            {
                if (l == null || l.ResortManager == null || l.CommercialLotSubType != CommercialLotSubType.kEP10_Resort || l.GetObjects<IResortTower>().Length == 0 || l.ResortManager.Closed) continue;
                if (own && Household.ActiveHousehold.RealEstateManager.FindVenueProperty(l) == null)
                {
                    sFzaDeed = new Sims3.Gameplay.RealEstate.PropertyData.Venue(l, Household.ActiveHousehold.RealEstateManager);
                    FzaDeeds().Add(sFzaDeed);
                }
                return l;
            }
            throw new McpException("no open resort with a tower (Island Paradise world needed)");
        }

        static List<Sims3.Gameplay.RealEstate.PropertyData> FzaDeeds()
        {
            return (List<Sims3.Gameplay.RealEstate.PropertyData>)FzaGet(Household.ActiveHousehold.RealEstateManager, typeof(Sims3.Gameplay.RealEstate.RealEstateManager), "mAllProperties");
        }

        static void FzaGiveBack()
        {
            if (sFzaDeed != null) FzaDeeds().Remove(sFzaDeed);
            sFzaDeed = null;
        }

        static MethodInfo FzaFixes(string name)
        {
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = a.GetType("Ts3Fixes.Fixes");
                MethodInfo m = t != null ? t.GetMethod(name, kFzaAll) : null;
                if (m != null) return m;
            }
            throw new McpException("Ts3Fixes.Fixes." + name + " not found");
        }

        static Sims3.Gameplay.RealEstate.PropertyData sFzaDeed;
        static Lot sFzaLot;
        static bool sFzaBug;
        static string sFzaWhat;
        static readonly SimDescription[] sFzaFour = new SimDescription[4];
        static readonly List<Trashcan> sFzaCans = new List<Trashcan>();
        static readonly List<Vector3> sFzaAt = new List<Vector3>();
        static object sFzaActive, sFzaScore;
        delegate bool FzaWedFn();

        static object FzaRun(Args a, int part)
        {
            RequireLive();
            string sw = kFzaSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FzaUndo(); sFzaSet = true; FzaSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFzaSet; FzaUndo(); return r; }
            if (!sFzaSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 85014) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFzaBase = (int[])c.Clone(); FzaTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFzaBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFzaWould[part];
            int would = c[ws] - sFzaBase[ws], fixd = c[ws + 1] - sFzaBase[ws + 1], err = c[ws + 2] - sFzaBase[ws + 2];
            bool bug;
            string detail = FzaRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FzaSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFzaSwitch[part];
            switch (sw)
            {
                case "resortweddingpair":
                {
                    sFzaLot = null;
                    foreach (Lot l in LotManager.AllLots) if (l != null && l.ResortManager != null && l.GetObjects<IResortTower>().Length > 0 && l.GetObjects<IWeddingArch>().Length > 0) { sFzaLot = l; break; }
                    if (sFzaLot == null) throw new McpException("resortweddingpair_force: no resort with a wedding arch (Island Paradise world needed)");
                    int n = 0;
                    foreach (Household h in Household.GetTownieHouseholds())
                        if (h.AllSimDescriptions.TrueForAll(delegate (SimDescription d) { return d.IsValidDescription; }))  // EA has no relationship for a disposed one and stops there
                        foreach (SimDescription s in h.AllSimDescriptions)
                            if (n < 4 && s.CreatedSim != null && s.CreatedSim.InWorld && s.IsHuman && s.YoungAdultOrAbove && !s.IsPregnant && s.Partner == null && !s.HasActiveRole && !s.IsServicePerson) { sFzaFour[n++] = s; break; }
                    if (n < 4) throw new McpException("resortweddingpair_force: fewer than four single townies are in town");
                    sFzaFour[0].SetPartner(sFzaFour[1]);  // the couple; the other two stay single
                    break;
                }
                case "resortcrewnotice":
                {
                    sFzaLot = FzaResort(true);
                    Lot other = null;
                    foreach (Lot l in LotManager.AllLots) if (l != null && l != sFzaLot && !l.IsWorldLot && l.IsCommunityLot) { other = l; break; }
                    foreach (Trashcan t in sFzaLot.GetObjects<Trashcan>()) { sFzaCans.Add(t); sFzaAt.Add(t.Position); t.SetPosition(other.Position); }
                    TrashPile p = GlobalFunctions.CreateObjectOutOfWorld("TrashPileIndoor") as TrashPile;
                    if (p == null) throw new McpException("resortcrewnotice_force: no trash pile");
                    sFzaMade.Add(p);
                    Vector3 pos, fwd;
                    if (!GlobalFunctions.FindGoodLocation(p, new World.FindGoodLocationParams(sFzaLot.GetRandomPosition(true, true)), out pos, out fwd)) throw new McpException("resortcrewnotice_force: no room for the pile");
                    p.SetPosition(pos); p.SetForward(fwd); p.AddToWorld();
                    break;
                }
                case "resortratingview":
                {
                    sFzaLot = FzaResort(true);
                    break;
                }
                case "resortbubblefresh":
                {
                    sFzaLot = FzaResort(true);
                    sFzaActive = FzaGet(null, typeof(LotManager), "sActiveLot");
                    sFzaScore = FzaGet(sFzaLot.ResortManager, typeof(ResortManager), "mAmenityScoreData");
                    break;
                }
            }
        }

        static void FzaTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFzaSwitch[part];
            switch (sw)
            {
                case "resortweddingpair":
                {
                    sFzaWhat = "the test did not run";
                    sFzaBug = false;
                    Simulator.AddObject(new Sims3.Gameplay.OneShotFunctionTask(delegate
                    {
                        try
                        {
                            ResortManager m = sFzaLot.ResortManager;
                            Type t = typeof(ResortManager);
                            FieldInfo all = typeof(Household).GetField("sHouseholdList", kFzaAll);
                            object was = all.GetValue(null), guests = FzaGet(null, t, "kNPCWeddingPartySize");
                            FzaWedFn wed = (FzaWedFn)FzaFn(typeof(FzaWedFn), m, t, "TryHaveWedding");
                            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
                            int before = c[85000] + c[85001] + c[85002], tries = 0;
                            try
                            {
                                List<Household> few = new List<Household>();
                                foreach (SimDescription s in sFzaFour) if (!few.Contains(s.Household)) few.Add(s.Household);
                                all.SetValue(null, few);  // the draw is among the four (and who lives with them)
                                FzaSet(null, t, "kNPCWeddingPartySize", 0);
                                while (c[85000] + c[85001] + c[85002] == before && tries < 60)
                                {
                                    tries++;
                                    wed();
                                    if (sFzaFour[0].Partner == sFzaFour[1] && sFzaFour[2].Partner == sFzaFour[3]) sFzaFour[2].ClearPartner();  // the two single ones married: again
                                }
                            }
                            finally { all.SetValue(null, was); FzaSet(null, t, "kNPCWeddingPartySize", guests); }
                            sFzaBug = sFzaFour[0].Partner != sFzaFour[1] || sFzaFour[1].Partner != sFzaFour[0];
                            sFzaWhat = "after " + tries + " weddings among a couple and two single townies, the couple was broken up " + sFzaBug;
                        }
                        catch (Exception e) { sFzaBug = false; sFzaWhat = "stopped with " + e.GetType().Name; }
                    }));
                    break;
                }
                case "resortcrewgaps":
                {
                    FzaFixes("ResortCrewGapsSync").Invoke(null, null);  // as at every world load
                    InteractionTuning t = AutonomyTuning.GetTuning("Sims3.Gameplay.Objects.Decorations.FishTank+Clean+Definition", "Sims3.Gameplay.Objects.Decorations.FishTank");
                    if (t == null) throw new McpException("resortcrewgaps_force: no tuning for the fish tank");
                    sFzaBug = true;
                    foreach (CommodityChange c in t.mTradeoff.mOutputs) if (c.Commodity == CommodityKind.BeResortMaintenance) sFzaBug = false;
                    sFzaWhat = "cleaning a fish tank is no job of the crew " + sFzaBug;
                    break;
                }
                case "resortcrewnotice":
                {
                    sFzaWhat = "the test did not run";
                    sFzaBug = false;
                    Simulator.AddObject(new Sims3.Gameplay.OneShotFunctionTask(delegate
                    {
                        try
                        {
                            ((FzaVoidFn)FzaFn(typeof(FzaVoidFn), sFzaLot.ResortManager, typeof(ResortManager), "DoUpdate"))();  // the morning
                            bool can = Trashcan.IsTrashCanOnLot(sFzaLot);
                            int piles = sFzaLot.GetObjects<TrashPile>().Length;
                            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
                            sFzaBug = c[85007] == sFzaBase[85007];
                            sFzaWhat = piles + " trash piles, a trash can " + can + ", the owner is not told " + sFzaBug;
                        }
                        catch (Exception e) { sFzaBug = false; sFzaWhat = "stopped with " + e.GetType().Name; }
                    }));
                    break;
                }
                case "resortratingview":
                {
                    ResortFrontDesk[] desks = sFzaLot.GetObjects<ResortFrontDesk>();
                    if (desks.Length == 0) throw new McpException("resortratingview_force: no front desk");
                    sFzaBug = true;
                    InteractionObjectPair lot = new InteractionObjectPair(VisitCommunityLot.Singleton, sFzaLot);
                    foreach (InteractionObjectPair p in desks[0].GetProxyInteractions(lot, Sim.ActiveActor, sFzaLot)) if (p.InteractionDefinition.GetType().FullName.Contains("ZcaViewRating")) sFzaBug = false;
                    Type data = FzaFixes("ZcaName").DeclaringType.GetNestedType("ZcaRating", kFzaAll);
                    IResortData d = (IResortData)Activator.CreateInstance(data, new object[] { sFzaLot.ResortManager });
                    List<ResortRatingDialog.RatingData> rows = new List<ResortRatingDialog.RatingData>();
                    string title = d.GetRatingInfo(rows);
                    foreach (ResortRatingDialog.RatingData x in rows) if (string.IsNullOrEmpty(x.Name) || x.Name.StartsWith("has ")) throw new McpException("resortratingview_force: a row without a proper name: " + x.Name);
                    r["title"] = title; r["rows"] = rows.Count;
                    sFzaWhat = "the rating is not in the menu " + sFzaBug + ", the window would have rows " + (rows.Count > 0);
                    break;
                }
                case "resortbubblefresh":
                {
                    Type t = typeof(ResortManager);
                    ResortManager.AmenityScoreData d = (ResortManager.AmenityScoreData)sFzaScore;
                    d.BrokenDirtyScore = 100000f;  // counted this morning; the crew has cleaned since
                    FzaSet(sFzaLot.ResortManager, t, "mAmenityScoreData", d);
                    FzaSet(null, typeof(LotManager), "sActiveLot", sFzaLot);
                    try { ((FzaVoidFn)FzaFn(typeof(FzaVoidFn), sFzaLot.ResortManager, t, "ThoughtBubbleFeedbackAlarmCallback"))(); }
                    finally { FzaSet(null, typeof(LotManager), "sActiveLot", sFzaActive); }
                    sFzaBug = ((ResortManager.AmenityScoreData)FzaGet(sFzaLot.ResortManager, t, "mAmenityScoreData")).BrokenDirtyScore == 100000f;
                    sFzaWhat = "guests go by the dirt of this morning " + sFzaBug;
                    break;
                }
            }
        }

        static string FzaRead(int part, out bool bug)
        {
            bug = sFzaBug;
            return sFzaWhat;
        }

        static void FzaUndo()
        {
            if (sFzaScore != null && sFzaLot != null) FzaSet(sFzaLot.ResortManager, typeof(ResortManager), "mAmenityScoreData", sFzaScore);
            foreach (SimDescription s in sFzaFour) if (s != null)  // ClearPartner: EA's SetPartner throws for null
                { s.ClearPartner(); if (s.CreatedSim != null) s.CreatedSim.InteractionQueue.CancelAllInteractions(); }
            Array.Clear(sFzaFour, 0, 4);
            for (int i = 0; i < sFzaCans.Count; i++) if (!sFzaCans[i].HasBeenDestroyed) sFzaCans[i].SetPosition(sFzaAt[i]);
            sFzaCans.Clear(); sFzaAt.Clear();
            foreach (GameObject g in sFzaMade) if (g != null && !g.HasBeenDestroyed) g.Destroy();
            sFzaMade.Clear();
            FzaGiveBack();
            sFzaLot = null; sFzaScore = null; sFzaActive = null; sFzaWhat = null; sFzaBug = false;
            sFzaSet = false; sFzaBase = null;
        }
    }
}
