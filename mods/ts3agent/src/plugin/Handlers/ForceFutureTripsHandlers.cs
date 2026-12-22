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
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Opportunities;
using Sims3.UI.Hud;

namespace Ts3Agent
{
    // Forced repros for docs/11401 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // tripquestlater and portalcells give the active Sim a quest and take it away again. Nobody travels in any of them.
    public static partial class Handlers
    {
        static void RegisterForceFutureTrips()
        {
            Dispatcher.Register("tripquestlater_force", delegate (Args a) { return FtfRun(a, 0); });
            Dispatcher.Register("futurehomefallback_force", delegate (Args a) { return FtfRun(a, 1); });
            Dispatcher.Register("ridemodecarry_force", delegate (Args a) { return FtfRun(a, 2); });
            Dispatcher.Register("portalcells_force", delegate (Args a) { return FtfRun(a, 3); });
            Dispatcher.Register("portalon_force", delegate (Args a) { return FtfRun(a, 4); });
        }

        static readonly string[] kFtfSwitch = { "tripquestlater", "futurehomefallback", "ridemodecarry", "portalcells", "portalon" };
        static readonly int[] kFtfWould = { 101060, 101063, 101066, 101069, 101072 };
        const BindingFlags kFtfAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFtfBase;
        static bool sFtfSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim FtfPick(params Sim[] not)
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

        delegate bool FtfTravelFn(Sim a, TimePortal target, bool isAutonomous, ref GreyedOutTooltipCallback tip);
        const OpportunityNames kFtfQuest = OpportunityNames.EP11_Trigger_UtopiaFuture;
        static Sim sFtfSim;
        static Hoverboard sFtfRide, sFtfCopy;
        static TimePortal sFtfPortal;
        static readonly List<PowerCell> sFtfMade = new List<PowerCell>();
        static int sFtfCount;
        static bool sFtfBug, sFtfGave, sFtfNoQuest, sFtfMet, sFtfSwap;
        static string sFtfWhat;

        static MethodInfo FtfMod(string name)
        {
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = a.GetType("Ts3Fixes.Fixes");
                MethodInfo m = t != null ? t.GetMethod(name, kFtfAll) : null;
                if (m != null) return m;
            }
            throw new McpException("Ts3Fixes.Fixes." + name + " not found (an older ts3fixes package)");
        }

        static object FtfRun(Args a, int part)
        {
            RequireLive();
            string sw = kFtfSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FtfUndo(); sFtfSet = true; FtfSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFtfSet; FtfUndo(); return r; }
            if (!sFtfSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 101074) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFtfBase = (int[])c.Clone(); FtfTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFtfBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFtfWould[part];
            int would = c[ws] - sFtfBase[ws], fixd = c[ws + 1] - sFtfBase[ws + 1], err = c[ws + 2] - sFtfBase[ws + 2];
            bool bug;
            string detail = FtfRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FtfSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFtfSwitch[part];
            switch (sw)
            {
                case "tripquestlater":
                {
                    sFtfSim = Sim.ActiveActor;
                    if (sFtfSim == null || sFtfSim.OpportunityManager == null) throw new McpException("no active Sim");
                    if (sFtfSim.OpportunityManager.HasOpportunity(kFtfQuest) || !sFtfSim.OpportunityManager.AddOpportunityNow(kFtfQuest, false, false) || !sFtfSim.OpportunityManager.HasOpportunity(kFtfQuest))
                        throw new McpException("tripquestlater_force: the Sim does not get the quest (he has another special one, or Into the Future is missing)");
                    sFtfGave = true;
                    break;
                }
                case "futurehomefallback":
                {
                    sFtfSim = FtfPick();
                    if (sFtfSim.LotCurrent != sFtfSim.LotHome) { sFtfSim.SetPosition(sFtfSim.LotHome.EntryPoint()); }
                    break;
                }
                case "ridemodecarry":
                {
                    Hoverboard h = GlobalFunctions.CreateObjectOutOfWorld("hoverboard", ProductVersion.EP11) as Hoverboard;
                    if (h == null) foreach (Hoverboard o in Sims3.Gameplay.Queries.GetObjects<Hoverboard>()) { h = o; break; }
                    sFtfSim = FtfPick();
                    if (h == null) throw new McpException("ridemodecarry_force: no hoverboard (Into the Future missing?)");
                    sFtfRide = h;
                    if (!h.InInventory && !sFtfSim.Inventory.TryToAdd(h)) throw new McpException("ridemodecarry_force: the board does not fit in the pocket");
                    break;
                }
                case "portalcells":
                {
                    sFtfSim = Sim.ActiveActor;
                    if (sFtfSim == null || sFtfSim.OpportunityManager == null) throw new McpException("no active Sim");
                    if (sFtfSim.LotCurrent == null || sFtfSim.LotCurrent.IsWorldLot) throw new McpException("portalcells_force: the active Sim must be on a lot");
                    sFtfCount = PowerCell.CollectPowerCell.PowerCellsCollected;
                    PowerCell.CollectPowerCell.PowerCellsCollected = 0;
                    for (int n = 0; n < 3; n++)
                    {
                        PowerCell p = GlobalFunctions.CreateObjectOutOfWorld("powerCell", ProductVersion.EP11) as PowerCell;
                        if (p == null) throw new McpException("portalcells_force: no power cell (Into the Future missing?)");
                        sFtfMade.Add(p);
                        Vector3 at = sFtfSim.Position, to = Vector3.UnitZ;
                        if (!GlobalFunctions.FindGoodLocationNearby(p, ref at, ref to)) throw new McpException("portalcells_force: no room for the power cells");
                        p.SetPosition(at); p.SetForward(to); p.AddToWorld();
                    }
                    sFtfNoQuest = !sFtfSim.OpportunityManager.HasOpportunity(OpportunityNames.EP11_HelpingTheTimeTraveler01);
                    if (sFtfNoQuest && !sFtfSim.OpportunityManager.AddOpportunityNow(OpportunityNames.EP11_HelpingTheTimeTraveler01, false, false)) throw new McpException("portalcells_force: the Sim does not get the quest of the time traveler");
                    break;
                }
                case "portalon":
                {
                    Lot home = Sim.ActiveActor.LotHome;
                    foreach (TimePortal p in home.GetObjects<TimePortal>()) if (p != null && !p.InUse) { sFtfPortal = p; break; }
                    if (sFtfPortal == null) throw new McpException("portalon_force: no free time portal on the home lot (the repro buys one first)");
                    FieldInfo met = typeof(TimePortal).GetField("sTimeTravelerHasBeenSummoned", kFtfAll);
                    sFtfMet = (bool)met.GetValue(null); sFtfSwap = true;
                    met.SetValue(null, true);  // the time traveler has been here
                    break;
                }
            }
        }

        static void FtfTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFtfSwitch[part];
            switch (sw)
            {
                case "tripquestlater":
                {
                    object trip = FtfMod("FtpIn").Invoke(null, new object[] { sFtfSim, null });  // a trip that ends before the last check, as when there is no way to the portal
                    try { sFtfSim.OpportunityManager.CancelOpportunity(kFtfQuest); }  // EA's call before the walk
                    finally { FtfMod("FtpOut").Invoke(null, new object[] { trip }); }
                    sFtfBug = !sFtfSim.OpportunityManager.HasOpportunity(kFtfQuest);
                    sFtfWhat = "nobody travelled: the quest is gone " + sFtfBug;
                    break;
                }
                case "futurehomefallback":
                {
                    sFtfSim.SetOpacity(0f, 0f);  // as he left through the portal
                    List<SimDescription> back = new List<SimDescription>();
                    back.Add(sFtfSim.SimDescription);
                    int[] c = (int[])AppDomain.CurrentDomain.GetData("ts3fixes.counters");
                    FtfMod("FtpBring").Invoke(null, new object[] { back });  // the step after EA's method, when no portal brings the family
                    bool shown = c[101064] > sFtfBase[101064];  // a script cannot read how visible an object is, so the step that brings him back counts
                    sFtfBug = !shown;
                    sFtfWhat = "no portal at home: the traveller is brought back into view " + shown;
                    break;
                }
                case "ridemodecarry":
                {
                    Hoverboard h = sFtfRide;
                    bool was = h.UsingHoverboardAlways;
                    h.UsingHoverboardAlways = true;
                    sFtfCopy = h.Clone() as Hoverboard;  // writes the board out and reads it into another one, as a trip does
                    h.UsingHoverboardAlways = was;
                    if (sFtfCopy == null) throw new McpException("ridemodecarry_force: the board could not be written out and read back");
                    if (!sFtfSim.Inventory.TryToAdd(sFtfCopy)) throw new McpException("ridemodecarry_force: the second board does not fit in the pocket");
                    sFtfBug = !sFtfCopy.UsingHoverboardAlways;
                    sFtfWhat = "a board in use, carried over: still in use " + sFtfCopy.UsingHoverboardAlways;
                    break;
                }
                case "portalcells":
                {
                    Sim s = sFtfSim;
                    s.Motives.MaxEverything();
                    s.InteractionQueue.CancelAllInteractions();
                    InteractionInstance i = PowerCell.CollectPowerCell.PickUpSingleton.CreateInstance(sFtfMade[0], s, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                    if (!s.InteractionQueue.AddNext(i)) throw new McpException("portalcells_force: the order was refused");
                    sFtfWhat = "the first power cell has not been picked up";
                    Simulator.AddObject(new OneShotFunctionTask(delegate
                    {
                        for (int n = 0; n < 900 && !s.HasBeenDestroyed && s.InteractionQueue.HasInteraction(i); n++) Simulator.Sleep(10u);
                        bool got = sFtfMade.Count > 0 && sFtfMade[0].InInventory, on = false;
                        foreach (InteractionInstance q in s.InteractionQueue.InteractionList) on |= q != i && q is PowerCell.CollectPowerCell;
                        sFtfBug = got && !on;
                        sFtfWhat = "first power cell in the pocket " + got + ", on the way to the next one " + on;
                    }));
                    break;
                }
                case "portalon":
                {
                    if (sFtfPortal.Active) sFtfPortal.Active = false;
                    Type t = typeof(TimePortal).GetNestedType("Travel", kFtfAll);
                    object def = t.GetField("Singleton", kFtfAll).GetValue(null);
                    GreyedOutTooltipCallback tip = null;
                    FtfTravelFn ask = (FtfTravelFn)Delegate.CreateDelegate(typeof(FtfTravelFn), def, def.GetType().GetMethod("Test", kFtfAll | BindingFlags.DeclaredOnly));  // bind-ok: EA's concrete method
                    bool off = ask(Sim.ActiveActor, sFtfPortal, false, ref tip);
                    sFtfPortal.Active = true;
                    bool on = ask(Sim.ActiveActor, sFtfPortal, false, ref tip);
                    sFtfPortal.Active = false;
                    if (!on) throw new McpException("portalon_force: this Sim could not travel through a portal that is on either");
                    sFtfBug = !off;
                    sFtfWhat = "the portal is off: the menu offers to travel " + off;
                    break;
                }
            }
        }

        static string FtfRead(int part, out bool bug)
        {
            bug = sFtfBug;
            return sFtfWhat;
        }

        static void FtfUndo()
        {
            if (sFtfSim != null && !sFtfSim.HasBeenDestroyed)
            {
                if (sFtfGave && sFtfSim.OpportunityManager.HasOpportunity(kFtfQuest)) sFtfSim.OpportunityManager.CancelOpportunity(kFtfQuest);
                if (sFtfMade.Count > 0)
                {
                    sFtfSim.InteractionQueue.CancelAllInteractions();
                    if (sFtfNoQuest && sFtfSim.OpportunityManager.HasOpportunity(OpportunityNames.EP11_HelpingTheTimeTraveler01)) sFtfSim.OpportunityManager.CancelOpportunity(OpportunityNames.EP11_HelpingTheTimeTraveler01);
                    PowerCell.CollectPowerCell.PowerCellsCollected = sFtfCount;
                }
                sFtfSim.SetOpacity(1f, 0f);
            }
            foreach (PowerCell p in sFtfMade) if (p != null && !p.HasBeenDestroyed) p.Destroy();
            sFtfMade.Clear();
            foreach (Hoverboard h in new Hoverboard[] { sFtfCopy, sFtfRide }) if (h != null && !h.HasBeenDestroyed) h.Destroy();
            if (sFtfSwap) typeof(TimePortal).GetField("sTimeTravelerHasBeenSummoned", kFtfAll).SetValue(null, sFtfMet);
            sFtfSim = null; sFtfRide = null; sFtfCopy = null; sFtfPortal = null; sFtfBug = false; sFtfGave = false; sFtfNoQuest = false; sFtfSwap = false; sFtfWhat = null;
            sFtfSet = false; sFtfBase = null;
        }
    }
}
